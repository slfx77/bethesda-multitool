using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Resources;
using Slfx77.Multitool.Core.Lifetime;
using Slfx77.Multitool.WinUI.Direct3D12.Shaders;
using Vortice.Direct3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>
///     One persistently-mapped UPLOAD-heap buffer that terrain cell uploads stage through, replacing
///     a freshly committed staging resource per cell.
///     <para>
///         The cost this removes is not bytes but <b>churn</b>. Every cell upload used to call
///         <c>CreateCommittedResource</c> (a kernel transition that allocates and page-maps
///         GPU-visible system memory), <c>Map</c>, <c>Unmap</c>, and then queue a deferred
///         <c>Release</c> — per cell, at up to the terrain build-start budget per frame, for the
///         whole time a flythrough is filling the view. The transient buffers also each carried
///         D3D12's 64 KiB rounding and stayed committed until the deletion queue drained, so their
///         combined peak was comparable to a ring that simply stays put.
///     </para>
///     <para>
///         <b>Reclamation rides <see cref="GpuDeletionQueue12" />, not a frame index.</b> A staging
///         region may be reused only once the GPU has finished the copy reading it, which is exactly
///         the question the deletion queue already answers; enqueueing a release handle per region
///         reuses that fence discipline instead of inventing a second one. Because the queue is a
///         frame-stamped <c>Queue</c>, handles retire in submission order, which is the FIFO
///         invariant <see cref="StagingRingAllocator" /> needs.
///     </para>
///     <para>
///         ⚠ The failure mode is quieter than the one it replaces, and worth knowing: a transient
///         staging buffer retired too early is <i>disposed</i> too early, which faults loudly; a ring
///         region retired too early is <i>reused</i> too early, which corrupts the next cell's
///         geometry silently. That is not new exposure — the arena's own range frees ride the same
///         queue with the same reuse semantics — but it does mean the deletion queue's hold is
///         load-bearing here, and any path that ticks it more than once per submitted frame breaks
///         this class before it breaks anything visible.
///     </para>
///     <para>
///         <b>Exhaustion is routine, not an error.</b> When a burst outruns the ring the caller
///         falls back to the transient committed buffer it used before — so the worst case is
///         today's behaviour rather than a dropped or corrupted cell. That is what lets the ring be
///         sized for the common case instead of the peak.
///     </para>
/// </summary>
internal sealed unsafe class GpuTerrainStagingRing12 : ITrackableResource, IDisposable
{
    /// <summary>Smallest ring worth committing. Covers a full frame of 33-grid cells many times over.</summary>
    public const long MinCapacityBytes = 4L * 1024 * 1024;

    /// <summary>
    ///     Ceiling on permanently-resident staging. Above this the ring stops paying for itself: it
    ///     would hold more than the transient buffers it replaces ever peaked at, and the overflow
    ///     path costs only what today already costs.
    /// </summary>
    public const long MaxCapacityBytes = 32L * 1024 * 1024;

    /// <summary>
    ///     Cell uploads the ring aims to absorb per frame — the terrain build-start ceiling, since a
    ///     frame cannot upload more cells than it started builds for plus its carried backlog.
    /// </summary>
    public const int UploadsPerFrameAllowance = 8;

    /// <summary>
    ///     Frames of uploads that can be outstanding at once: the deletion queue holds regions for
    ///     <see cref="GpuCommandRecorder12.FramesInFlight" /> frames, plus the frame being recorded.
    /// </summary>
    public const int GenerationsHeld = GpuCommandRecorder12.FramesInFlight + 1;

    private readonly NativeBufferBlocks _backing;
    private readonly GeometryMemoryAdmission _memoryAdmission;
    private readonly Func<long> _nativeBackingBytes;
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private StagingRingAllocator? _allocator;
    private ID3D12Resource? _buffer;
    private byte* _cpu;
    private bool _disposed;
    private IDisposable? _footprint;
    private ResourceRegistration? _registration;
    private RetiredResourceDisposal? _retiredResources;
    private long _plannedCapacity;

    /// <summary>Creates a lazy native owner under the existing staging-capacity ceiling.</summary>
    /// <param name="gpu">Borrowed device that outlives every staging release.</param>
    /// <param name="memoryAdmission">Existing render-thread hold and transient-staging ledger; null retains standalone exact admission.</param>
    /// <param name="nativeBackingBytes">Current Shared terrain and ring physical charge; null reads this standalone ring.</param>
    public GpuTerrainStagingRing12(GpuDevice12 gpu, GeometryMemoryAdmission? memoryAdmission = null,
        Func<long>? nativeBackingBytes = null)
    {
        ArgumentNullException.ThrowIfNull(gpu);
        _backing = new NativeBufferBlocks(gpu.Device, HeapType.Upload, MaxCapacityBytes, maximumBlocks: 1);
        _memoryAdmission = memoryAdmission ?? new GeometryMemoryAdmission();
        _nativeBackingBytes = nativeBackingBytes ?? (() => _backing.AllocatedBytes);
    }

    /// <summary>Committed ring bytes, or 0 before the first upload sizes it.</summary>
    public long CapacityBytes => _allocator?.Capacity ?? 0;

    /// <summary>Bytes held by regions whose copies the GPU may still be reading.</summary>
    public long LiveBytes => _allocator?.LiveBytes ?? 0;

    /// <summary>Gets measured reserved, resident and retained ring backing until actual release.</summary>
    internal long BackingBytes => _backing.AllocatedBytes;

    /// <summary>Gets actual FIFO return generation, independent of frame and demand changes.</summary>
    internal ulong ReclamationGeneration { get; private set; }

    /// <summary>Gets whether an unusable initialization still owns native backing or footprint cleanup.</summary>
    internal bool HasFailedInitialization => !_disposed && _allocator is null &&
        (_backing.AllocatedBytes != 0 || _footprint is not null);

    /// <summary>Checks already-mapped ring space without a new native birth or FIFO reservation.</summary>
    /// <param name="bytes">Contiguous requested stream bytes.</param>
    /// <returns>Whether the existing ring can serve the upload.</returns>
    internal bool CanReserveExisting(long bytes) => !_disposed && _allocator?.CanAllocate(bytes) == true;

    /// <summary>Releases only failed initialization independently of new upload admission.</summary>
    internal void RetryFailedInitialization()
    {
        VerifyAccess();
        if (!HasFailedInitialization)
        {
            return;
        }
        if (_backing.AllocatedBytes != 0)
        {
            _backing.ReleaseBlockAfterRetirement(0);
        }
        _footprint?.Dispose();
        _footprint = null;
        _buffer = null;
        _cpu = null;
    }

    /// <summary>Uploads served from the ring since construction.</summary>
    public long ServedCount { get; private set; }

    /// <summary>
    ///     Uploads that fell back to a transient committed staging buffer. A count that climbs
    ///     steadily (rather than only during the initial fill) says the ring is undersized for this
    ///     worldspace's grid.
    /// </summary>
    public long OverflowCount { get; private set; }

    /// <summary>Stops new reservations and releases GPU-retired backing; failed cleanup remains retryable.</summary>
    /// <remarks>The caller must prove that all copies have retired before disposal.</remarks>
    public void Dispose()
    {
        VerifyAccess();
        if (_retiredResources is null)
        {
            var retired = new RetiredResourceDisposal();
            retired.Add(_backing, "terrain staging backing");
            retired.Add(_footprint, "terrain staging footprint", 1);
            retired.Add(_registration, "terrain staging registration", 1);
            _retiredResources = retired;
            _disposed = true;
            _footprint = null;
            _registration = null;
            _buffer = null;
            _cpu = null;
        }
        _retiredResources.Dispose();
        _allocator = null;
    }

    public string ResourceName => nameof(GpuTerrainStagingRing12);

    /// <summary>
    ///     <see cref="ResourceCategory.GpuAttributed" />, not <c>GpuResident</c>: the ring's committed
    ///     capacity is already charged by <see cref="GpuFixedFootprintTracker12" />, and this row
    ///     reports the live portion of it. Counting both into one total would inflate every VRAM
    ///     figure the residency governor steers on.
    /// </summary>
    public ResourceCategory Category => ResourceCategory.GpuAttributed;

    /// <summary>
    ///     <see cref="ResourceStats.Misses" /> is the reason this row exists. Overflow is a legal
    ///     outcome, so an undersized ring costs memory and silently buys nothing — a hit rate that
    ///     stays low outside the initial fill says so out loud.
    ///     <para>
    ///         Read without the render thread's cooperation, per the cheap/lock-free contract. Every
    ///         field is an independently atomic 64-bit read, so the worst case is a snapshot whose
    ///         counters are a few uploads apart — never a torn value.
    ///     </para>
    /// </summary>
    public ResourceStats GetStats()
    {
        var allocator = _allocator;
        return new ResourceStats
        {
            EstimatedBytes = allocator?.LiveBytes ?? 0,
            EntryCount = allocator?.OutstandingCount ?? 0,
            Hits = ServedCount,
            Misses = OverflowCount,
            Segment = GpuMemorySegment.NonLocal
        };
    }

    /// <summary>
    ///     Registers the ring with <paramref name="registry" /> (unregistered again on
    ///     <see cref="Dispose" />). Returns the ring for fluent construction.
    /// </summary>
    public GpuTerrainStagingRing12 RegisterWith(ResourceRegistry registry, string? instanceTag = null)
    {
        VerifyAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        _registration?.Dispose();
        _registration = registry.Register(this, instanceTag);
        return this;
    }

    /// <summary>
    ///     Ring size for a worldspace whose largest single upload is
    ///     <paramref name="largestUploadBytes" />. Pure so the sizing can be pinned without a device,
    ///     and derived from the upload size rather than configured, so it re-scales on its own when
    ///     the terrain vertex format shrinks. Returns 0 for a degenerate request.
    /// </summary>
    public static long PlanCapacityBytes(long largestUploadBytes)
    {
        if (largestUploadBytes <= 0)
        {
            return 0;
        }

        // Clamp the input first: the multiply below must not overflow on a nonsense request, and
        // anything at or above the ceiling is going to the overflow path regardless.
        var perUpload = Math.Min(largestUploadBytes, MaxCapacityBytes);
        var want = perUpload * UploadsPerFrameAllowance * GenerationsHeld;
        return Math.Clamp(want, MinCapacityBytes, MaxCapacityBytes);
    }

    /// <summary>
    ///     Reserves <paramref name="bytes" /> of staging. On success the caller writes its payload to
    ///     <paramref name="region" />'s <c>CpuPtr</c>, copies from
    ///     <c>(region.Resource, region.Offset)</c>, and enqueues <c>region.Release</c> on the deletion
    ///     queue so the region is reclaimed only after the copy has drained. Returns false — routinely
    ///     — when the ring is full or the request exceeds it; the caller then stages transiently.
    /// </summary>
    public bool TryReserve(long bytes, out StagedRegion region)
    {
        VerifyAccess();
        region = default;
        if (_disposed || bytes <= 0)
        {
            return false;
        }

        if (!EnsureCreated(bytes))
        {
            OverflowCount++;
            return false;
        }

        // Allocate the owner before reserving FIFO space. After admission only field/value writes
        // remain, so allocation failure cannot strand a reservation without a release handle.
        var release = new ReleaseHandle(this);
        if (!_allocator!.TryAllocate(bytes, out var offset, out _, out var sequence))
        {
            OverflowCount++;
            return false;
        }

        release.Sequence = sequence;
        ServedCount++;
        region = new StagedRegion(
            _buffer!,
            (ulong)offset,
            (IntPtr)(_cpu + offset),
            release);
        return true;
    }

    /// <summary>
    ///     Commits and persistently maps the ring on first use, sized from the first upload seen.
    ///     A failed commit or map takes the transient path; Shared retains any failed native cleanup.
    ///     Later requests retry that cleanup before reusing the stable slot and original planned size.
    /// </summary>
    private bool EnsureCreated(long firstRequestBytes)
    {
        if (_allocator is not null)
        {
            return true;
        }

        var capacity = _plannedCapacity == 0 ? PlanCapacityBytes(firstRequestBytes) : _plannedCapacity;
        if (capacity <= 0 || firstRequestBytes > capacity)
        {
            return false;
        }

        RetryFailedInitialization();
        if (!_memoryAdmission.CanAdmit(_nativeBackingBytes(), _backing.GetAllocationSize(capacity)))
        {
            return false;
        }
        _plannedCapacity = capacity;
        try
        {
            var allocator = new StagingRingAllocator(capacity)
            {
                StrictValidation = GeometryArenaDiagnostics.Enabled
            };
            var block = _backing.EnsureBlock(0, capacity);
            // Capture borrowed aliases before publication. Shared already owns the native resource
            // even if footprint registration or later managed allocation fails.
            var buffer = block.Resource;
            var cpu = (byte*)block.MappedPointer;
            _footprint ??= GpuFixedFootprintTracker12.NonLocalInstance.Add(
                "terrain-staging-ring", _backing.AllocatedBytes);
            _buffer = buffer;
            _cpu = cpu;
            _allocator = allocator;
            return true;
        }
        catch
        {
            // The stable native owner retains partial initialization and failed releases. Do not
            // discard it merely because this upload must fall back to independent staging.
            return false;
        }
    }

    /// <summary>Returns the oldest retired reservation; a failed shutdown cannot consume its retry handle.</summary>
    /// <param name="sequence">Exact FIFO reservation identity.</param>
    private void Release(ulong sequence)
    {
        VerifyAccess();
        if (_disposed)
        {
            if (_retiredResources!.HasPending)
                throw new InvalidOperationException("Terrain staging cleanup must complete before a late reservation is released.");
            return;
        }

        var released = _allocator?.Release(sequence) ?? 0;
        if (released > 0 && ReclamationGeneration != ulong.MaxValue)
        {
            ReclamationGeneration++;
        }
    }

    /// <summary>Rejects native and FIFO ownership changes outside the creating render thread.</summary>
    private void VerifyAccess()
    {
        if (Environment.CurrentManagedThreadId != _threadId)
            throw new InvalidOperationException("Terrain staging lifetime belongs to its creating render thread.");
    }

    /// <summary>
    ///     A reserved staging region: where to write it (<paramref name="CpuPtr" />), where to copy
    ///     it from (<paramref name="Resource" /> + <paramref name="Offset" />), and the handle that
    ///     returns it to the ring once the GPU is done.
    /// </summary>
    internal readonly record struct StagedRegion(
        ID3D12Resource Resource,
        ulong Offset,
        IntPtr CpuPtr,
        IDisposable Release);

    /// <summary>Returns one FIFO reservation once, retaining its identity when release fails.</summary>
    /// <param name="ring">Exact ring owning the reservation.</param>
    private sealed class ReleaseHandle(GpuTerrainStagingRing12 ring) : IDisposable
    {
        private bool _released;

        /// <summary>Gets or sets the sequence captured immediately after successful reservation.</summary>
        public ulong Sequence { get; set; }

        /// <summary>Returns the reservation, marking this handle complete only after successful release.</summary>
        public void Dispose()
        {
            if (_released)
            {
                return;
            }

            ring.Release(Sequence);
            _released = true;
        }
    }
}
