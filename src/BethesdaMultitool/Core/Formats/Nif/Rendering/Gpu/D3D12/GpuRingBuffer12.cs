using BethesdaMultitool.Core.Diagnostics;
using SharpGen.Runtime;
using Slfx77.Multitool.Core.Lifetime;
using Vortice.Direct3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>
///     v3 Pass 4 — per-frame upload-heap ring allocator. Replaces D3D11's
///     <c>Map(WriteDiscard)</c> with a deterministic offset model: each frame-in-flight slot
///     gets its own persistent-mapped upload buffer; per-draw CB data is bumped into the
///     current frame's region; the GPU consumes via <c>GpuVirtualAddress</c>.
///     <para>
///         Pattern follows AZDO (GDC 2014) persistent-mapped buffer guidance — the
///         documented win at our draw-call density. The N-slot ring prevents CPU/GPU
///         contention: while the GPU drains slot N, the CPU writes slot N+1.
///     </para>
///     <para>
///         Allocations are aligned to <see cref="CbAlignment" /> (256 bytes) by default —
///         the D3D12 spec requirement for CBV addresses. Vertex/index buffers can pass a
///         smaller alignment.
///     </para>
///     <para>
///         A slot commits little at first and grows, up to <see cref="BytesPerFrame" />, when a frame needs more. The
///         buffer it outgrows stays alive until the slot's next <see cref="ResetFrame" />, so what the frame already
///         recorded keeps its addresses; offsets go on where they were, so a frame's offsets never repeat.
///     </para>
/// </summary>
internal sealed unsafe class GpuRingBuffer12 : IDisposable
{
    /// <summary>D3D12 spec: CBV addresses MUST be 256-byte aligned. The ring's default.</summary>
    public const uint CbAlignment = 256;

    /// <summary>What a slot commits before a frame asks for more. A frame of central Boston uses about 14 MB.</summary>
    internal const uint InitialBytesPerFrame = 32u * 1024 * 1024;

    private static readonly Logger Log = Logger.Instance;

    private readonly SlotBuffer[] _buffers;
    private readonly GpuDevice12 _gpu;
    private readonly List<SlotBuffer>[] _outgrown;
    private bool _growthRefused;
    private RetiredResourceDisposal? _retiredResources;

    /// <summary>Commits the first buffer of every slot.</summary>
    /// <param name="gpu">The device.</param>
    /// <param name="framesInFlight">The slots.</param>
    /// <param name="bytesPerFrame">The most a slot may grow to.</param>
    /// <param name="initialBytesPerFrame">What a slot commits at first, at most <paramref name="bytesPerFrame" />.</param>
    public GpuRingBuffer12(GpuDevice12 gpu, int framesInFlight, uint bytesPerFrame,
        uint initialBytesPerFrame = InitialBytesPerFrame)
    {
        if (framesInFlight <= 0)
            throw new ArgumentOutOfRangeException(nameof(framesInFlight), "Must be > 0.");
        if (bytesPerFrame == 0)
            throw new ArgumentOutOfRangeException(nameof(bytesPerFrame), "Must be > 0.");
        if (initialBytesPerFrame == 0)
            throw new ArgumentOutOfRangeException(nameof(initialBytesPerFrame), "Must be > 0.");

        _gpu = gpu;
        BytesPerFrame = bytesPerFrame;
        _buffers = new SlotBuffer[framesInFlight];
        _outgrown = new List<SlotBuffer>[framesInFlight];
        for (var i = 0; i < framesInFlight; i++)
        {
            _buffers[i] = new SlotBuffer(gpu, Math.Min(initialBytesPerFrame, bytesPerFrame));
            _outgrown[i] = [];
        }
    }

    /// <summary>
    ///     The most bytes a frame slot may hold; allocations beyond this throw. Lowered, between frames, to what the
    ///     slots already hold once the device refuses to commit more.
    /// </summary>
    public uint BytesPerFrame { get; private set; }

    /// <summary>The bytes committed now, over every slot and every buffer not yet released.</summary>
    internal long CommittedBytes =>
        _buffers.Sum(static buffer => (long)buffer.Capacity) +
        _outgrown.Sum(static slot => slot.Sum(static buffer => (long)buffer.Capacity));

    public uint CurrentFrameBytes { get; private set; }

    /// <summary>
    ///     Bytes protected at the end of the current frame slot. Ordinary allocations stop before
    ///     this tail until <see cref="ReleaseTailReservation()" /> is called. This lets a late pass
    ///     guarantee its small constant-buffer budget before dense scene draws consume the ring.
    /// </summary>
    public uint ReservedTailBytes { get; private set; }

    /// <summary>Exclusive upper bound currently available to ordinary bump allocations.</summary>
    public uint AllocationLimitBytes => BytesPerFrame - ReservedTailBytes;

    /// <summary>Releases idle upload buffers once each, retaining failed unmap/disposal progress for retry.</summary>
    public void Dispose()
    {
        if (_retiredResources is null)
        {
            _retiredResources = new RetiredResourceDisposal();
            foreach (var buffer in _outgrown.SelectMany(static slot => slot).Concat(_buffers))
            {
                _retiredResources.Add(buffer, "upload buffer");
            }
        }
        _retiredResources.Dispose();
    }

    /// <summary>
    ///     Adds a protected tail to the current frame slot without advancing the bump pointer.
    ///     Returns false, leaving the prior reservation unchanged, when already-recorded allocations
    ///     leave too little room. Call <see cref="ReleaseTailReservation()" /> immediately before the
    ///     protected pass starts allocating.
    /// </summary>
    public bool TryReserveTail(uint size)
    {
        if (!TryPlanTailReservation(
                CurrentFrameBytes, BytesPerFrame, ReservedTailBytes, size, out var plannedReserved))
        {
            return false;
        }

        ReservedTailBytes = plannedReserved;
        return true;
    }

    /// <summary>Makes the entire protected tail available to subsequent allocations.</summary>
    public void ReleaseTailReservation()
    {
        ReservedTailBytes = 0;
    }

    /// <summary>
    ///     Releases <paramref name="bytes" /> from the protected tail (clamped at the current
    ///     reservation), exposing that much of it to subsequent allocations while leaving any
    ///     remainder reserved. Unwinds a STACKED reservation one pass at a time: e.g. the water pass
    ///     frees its own guaranteed sub-budget just before it draws while the shadow pass's
    ///     reservation, reserved beneath it, stays protected for the frame-end replay.
    /// </summary>
    public void ReleaseTailReservation(uint bytes)
    {
        ReservedTailBytes = PlanTailRelease(ReservedTailBytes, bytes);
    }

    /// <summary>
    ///     Pure release arithmetic (testable without a device): the tail after freeing
    ///     <paramref name="releaseBytes" /> from <paramref name="reservedTailBytes" />, clamped at zero
    ///     so over-releasing a partial reservation simply empties it.
    /// </summary>
    internal static uint PlanTailRelease(uint reservedTailBytes, uint releaseBytes)
    {
        return reservedTailBytes - Math.Min(releaseBytes, reservedTailBytes);
    }

    internal static bool TryPlanTailReservation(
        uint currentOffset,
        uint totalBytes,
        uint reservedTailBytes,
        uint additionalBytes,
        out uint plannedReservedTailBytes)
    {
        plannedReservedTailBytes = reservedTailBytes;
        if (currentOffset > totalBytes || reservedTailBytes > totalBytes ||
            additionalBytes > totalBytes - reservedTailBytes)
        {
            return false;
        }

        var candidate = reservedTailBytes + additionalBytes;
        if (currentOffset > totalBytes - candidate)
        {
            return false;
        }

        plannedReservedTailBytes = candidate;
        return true;
    }

    /// <summary>
    ///     Reserves <paramref name="size" /> bytes in the current frame slot
    ///     (<paramref name="frameIndex" />), advances the bump pointer, and returns
    ///     CPU + GPU pointers to the start of the reservation. Caller writes directly into
    ///     <c>CpuPtr</c>; the GPU reads via <c>GpuAddress</c> or <c>(Buffer, ByteOffset)</c>.
    /// </summary>
    public RingAllocation Allocate(int frameIndex, uint size, uint alignment = CbAlignment)
    {
        if (!TryAllocate(frameIndex, size, out var allocation, alignment))
        {
            var aligned = (CurrentFrameBytes + alignment - 1) & ~(alignment - 1);
            throw new InvalidOperationException(
                $"GpuRingBuffer12: frame slot exhausted (requested {size}B at +{aligned}, " +
                $"slot size {BytesPerFrame}B, reserved tail {ReservedTailBytes}B). " +
                "Increase bytesPerFrame at construction or split this draw across frames.");
        }

        return allocation;
    }

    /// <summary>
    ///     Non-throwing variant of <see cref="Allocate" />. Returns <c>false</c> when the current
    ///     frame slot can't fit the request (leaving the bump pointer untouched), so a per-draw loop
    ///     can stop adding draws and present what already fits instead of abandoning the whole frame.
    ///     Use this for per-draw allocations in dense scenes; keep <see cref="Allocate" /> for the
    ///     small per-frame / per-pass CBs that must succeed early in the frame.
    /// </summary>
    public bool TryAllocate(int frameIndex, uint size, out RingAllocation allocation, uint alignment = CbAlignment)
    {
        if ((uint)frameIndex >= (uint)_buffers.Length)
            throw new ArgumentOutOfRangeException(nameof(frameIndex));

        if (!TryPlanAllocation(
                CurrentFrameBytes, BytesPerFrame, ReservedTailBytes, size, alignment,
                out var byteOffset, out var nextOffset) ||
            (nextOffset > _buffers[frameIndex].Capacity && !TryGrow(frameIndex, nextOffset)))
        {
            allocation = default;
            return false;
        }

        CurrentFrameBytes = nextOffset;

        var buffer = _buffers[frameIndex];
        allocation = new RingAllocation(
            buffer.CpuPointer + checked((int)byteOffset),
            buffer.GpuAddress + byteOffset,
            size,
            byteOffset) { Buffer = buffer.Resource };
        return true;
    }

    /// <summary>
    ///     The next size of a slot that must reach <paramref name="needed" /> bytes: doubled until it does, so a growing
    ///     scene settles after a few steps, and never above <paramref name="maximum" />.
    /// </summary>
    internal static uint PlanCapacity(uint capacity, uint maximum, uint needed)
    {
        var planned = (ulong)Math.Max(capacity, 1);
        while (planned < needed)
        {
            planned *= 2;
        }

        return (uint)Math.Min(planned, maximum);
    }

    /// <summary>
    ///     Gives a slot a larger buffer, keeping the one it outgrew for the draws already recorded from it. Returns
    ///     false when the device has no memory for it; the slot then stays as it is and is not asked for more again.
    /// </summary>
    private bool TryGrow(int frameIndex, uint needed)
    {
        if (_growthRefused)
        {
            return false;
        }

        var outgrown = _buffers[frameIndex];
        var capacity = PlanCapacity(outgrown.Capacity, BytesPerFrame, needed);
        try
        {
            _buffers[frameIndex] = new SlotBuffer(_gpu, capacity);
        }
        catch (SharpGenException exception)
        {
            _growthRefused = true;
            Log.Warn("GpuRingBuffer12: a frame slot stays at {0:N0} bytes; {1:N0} were refused: {2}",
                outgrown.Capacity, capacity, exception.Message);
            return false;
        }

        _outgrown[frameIndex].Add(outgrown);
        Log.Info("GpuRingBuffer12: frame slot {0} grew from {1:N0} to {2:N0} bytes.",
            frameIndex, outgrown.Capacity, capacity);
        return true;
    }

    internal static bool TryPlanAllocation(
        uint currentOffset,
        uint totalBytes,
        uint reservedTailBytes,
        uint size,
        uint alignment,
        out uint byteOffset,
        out uint nextOffset)
    {
        byteOffset = 0;
        nextOffset = currentOffset;
        if (alignment == 0 || (alignment & (alignment - 1)) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(alignment), "Alignment must be a power of two.");
        }

        if (reservedTailBytes > totalBytes)
        {
            return false;
        }

        var allocationLimit = (ulong)(totalBytes - reservedTailBytes);
        var aligned = ((ulong)currentOffset + alignment - 1) & ~((ulong)alignment - 1);
        var plannedNext = aligned + size;
        if (plannedNext > allocationLimit)
        {
            return false;
        }

        byteOffset = checked((uint)aligned);
        nextOffset = checked((uint)plannedNext);
        return true;
    }

    /// <summary>
    ///     Call at the top of every frame (after <see cref="GpuCommandRecorder12.BeginFrame" />
    ///     so the prior frame's GPU work targeting this slot is known complete). Resets the
    ///     bump pointer so the slot can be reused, brings the slot to the size another one grew to, and releases the
    ///     buffers this slot has outgrown.
    /// </summary>
    /// <param name="frameIndex">The slot the frame records into.</param>
    public void ResetFrame(int frameIndex)
    {
        if ((uint)frameIndex >= (uint)_buffers.Length)
            throw new ArgumentOutOfRangeException(nameof(frameIndex));

        CurrentFrameBytes = 0;
        ReservedTailBytes = 0;
        var largest = _buffers.Max(static buffer => buffer.Capacity);
        if (_buffers[frameIndex].Capacity < largest)
        {
            _ = TryGrow(frameIndex, largest);
        }

        if (_growthRefused)
        {
            BytesPerFrame = _buffers.Min(static buffer => buffer.Capacity);
        }

        var outgrown = _outgrown[frameIndex];
        while (outgrown.Count > 0)
        {
            outgrown[^1].Dispose();
            outgrown.RemoveAt(outgrown.Count - 1);
        }
    }

    /// <summary>Result of a single <see cref="Allocate" /> call — CPU write target + GPU read address.</summary>
    /// <param name="ByteOffset">
    ///     Offset of the allocation within <see cref="Buffer" />. Same allocation, two addressing views: the
    ///     <see cref="GpuAddress" /> is virtual-address form for CBV/VBV/IBV; the
    ///     <c>(Buffer, ByteOffset)</c> pair is the form ExecuteIndirect needs.
    /// </param>
    public readonly record struct RingAllocation(IntPtr CpuPtr, ulong GpuAddress, uint Size, uint ByteOffset)
    {
        /// <summary>
        ///     The buffer this allocation lies in, for APIs that take a resource and an offset
        ///     (<see cref="ID3D12GraphicsCommandList.ExecuteIndirect" />). A slot can change buffers within a frame, so
        ///     only the allocation knows its own. Null on a part cut out of an allocation.
        /// </summary>
        public ID3D12Resource? Buffer { get; init; }
    }

    /// <summary>One persistently mapped upload buffer, counted while it exists.</summary>
    private sealed class SlotBuffer : IDisposable
    {
        private readonly IDisposable _footprint;
        private bool _mapped;

        internal SlotBuffer(GpuDevice12 gpu, uint capacity)
        {
            Capacity = capacity;
            Resource = gpu.Device.CreateCommittedResource<ID3D12Resource>(
                HeapProperties.UploadHeapProperties,
                HeapFlags.None,
                ResourceDescription.Buffer(capacity),
                ResourceStates.GenericRead);
            try
            {
                // Persistent map. UPLOAD heap resources can stay mapped for their entire life;
                // no per-frame Map/Unmap pair needed. CPU writes are visible to the GPU
                // immediately upon DrawIndexed (write-combined memory; no explicit flush).
                void* mapped = null;
                Resource.Map(0, &mapped).CheckError();
                _mapped = true;
                CpuPointer = (IntPtr)mapped;
                GpuAddress = Resource.GPUVirtualAddress;
            }
            catch
            {
                Resource.Dispose();
                throw;
            }

            // UPLOAD heap = system RAM the GPU reads over the bus, hence the NonLocal tracker.
            _footprint = GpuFixedFootprintTracker12.NonLocalInstance.Add("upload-ring", capacity);
        }

        internal uint Capacity { get; }

        internal IntPtr CpuPointer { get; }

        internal ulong GpuAddress { get; }

        internal ID3D12Resource Resource { get; }

        /// <summary>Unmaps once and releases; a repeated call goes on where a failed one stopped.</summary>
        public void Dispose()
        {
            if (_mapped)
            {
                Resource.Unmap(0);
                _mapped = false;
            }

            Resource.Dispose();
            _footprint.Dispose();
        }
    }
}
