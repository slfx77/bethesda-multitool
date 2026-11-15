using Slfx77.Multitool.Core.Lifetime;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Resources;
using Vortice.Direct3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>
///     Bounded, persistently-mapped UPLOAD-heap staging for the geometry arena's optional DEFAULT-heap
///     backing mode. Regions are reclaimed in copy-submission order through
///     <see cref="GpuDeletionQueue12" />, using the same <see cref="StagingRingAllocator" /> invariant
///     as terrain uploads.
///     <para>
///         The ring is an optimisation, not an admission limit. If a burst fills it, or one mesh is
///         larger than the cap, <see cref="GpuGeometryArena12" /> uses a transient staging resource
///         for that upload. The permanent staging footprint therefore remains bounded while an
///         unusual mesh still makes progress.
///     </para>
/// </summary>
internal sealed unsafe class GpuGeometryStagingRing12 : ITrackableResource, IDisposable
{
    /// <summary>
    ///     Floor for ordinary reference streaming. This holds four generations of the default
    ///     4-MiB/frame byte budget without paying the full ceiling on every scene.
    /// </summary>
    public const long MinCapacityBytes = 16L * 1024 * 1024;

    /// <summary>
    ///     Hard cap on permanently committed geometry staging. Larger or temporarily overlapping
    ///     uploads use the arena's transient overflow path rather than growing resident system RAM.
    /// </summary>
    public const long MaxCapacityBytes = 64L * 1024 * 1024;

    /// <summary>
    ///     The deletion queue holds submitted regions for the recorder's in-flight frames; include
    ///     the frame currently being recorded so normal steady-state traffic can recycle safely.
    /// </summary>
    public const int GenerationsHeld = GpuCommandRecorder12.FramesInFlight + 1;

    private readonly GpuDevice12 _gpu;
    private readonly GeometryMemoryAdmission _memoryAdmission;
    private readonly Func<long> _backingBytes;
    private StagingRingAllocator? _allocator;
    private ID3D12Resource? _buffer;
    private GeometryMemoryAdmission.Allocation? _allocation;
    private bool _mapped;
    private byte* _cpu;
    private bool _disposed;
    private RetiredResourceDisposal? _retiredResources;
    private IDisposable? _footprint;
    private ResourceRegistration? _registration;

    /// <summary>Creates lazy staging under the arena's existing render-thread admission domain.</summary>
    /// <param name="gpu">Device whose allocation sizes and native resources are used.</param>
    /// <param name="memoryAdmission">Owner retaining measured staging charges.</param>
    /// <param name="backingBytes">Reads Shared's current physical geometry backing charge.</param>
    public GpuGeometryStagingRing12(GpuDevice12 gpu, GeometryMemoryAdmission memoryAdmission, Func<long> backingBytes)
    {
        _gpu = gpu;
        _memoryAdmission = memoryAdmission;
        _backingBytes = backingBytes;
    }

    /// <summary>Committed ring bytes, or 0 until the first DEFAULT-heap upload creates it.</summary>
    public long CapacityBytes => _allocator?.Capacity ?? 0;

    /// <summary>Bytes in regions whose recorded copies may still be reading them.</summary>
    public long LiveBytes => _allocator?.LiveBytes ?? 0;

    /// <summary>Gets the revision of successfully returned FIFO regions, including retryable staging-only releases.</summary>
    public ulong ReclamationGeneration { get; private set; }

    /// <summary>Checks reusable mapped space without creating backing or taking a FIFO reservation.</summary>
    /// <param name="bytes">Requested contiguous byte count.</param>
    /// <returns>Whether an already-created ring can serve this upload without a native birth.</returns>
    internal bool CanReserveExisting(long bytes) => !_disposed && _allocator?.CanAllocate(bytes) == true;

    /// <summary>Gets whether failed initialization retains an unusable native owner or its accounting cleanup.</summary>
    internal bool HasFailedInitialization => !_disposed && _allocator is null &&
        (_allocation is not null || _footprint is not null);

    /// <summary>Retries only failed initialization, independently of new upload admission or visibility.</summary>
    internal void RetryFailedInitialization()
    {
        if (HasFailedInitialization)
        {
            ReleaseNativeBuffer();
        }
    }

    public long ServedCount { get; private set; }

    public long OverflowCount { get; private set; }

    /// <summary>Retires staging allocation state while retaining each incomplete child release for retry.</summary>
    public void Dispose()
    {
        if (_retiredResources is null)
        {
            var retired = new RetiredResourceDisposal();
            retired.Add(ReleaseNativeBuffer, "staging buffer");
            retired.Add(_registration, "resource registration", 1);
            _retiredResources = retired;
            _disposed = true;
            _registration = null;
            _allocation?.MarkRetiring();
        }
        _retiredResources.Dispose();
    }

    public string ResourceName => nameof(GpuGeometryStagingRing12);

    /// <summary>
    ///     The fixed tracker owns the ring's committed-byte accounting; this row reports live staging
    ///     and overflow behaviour without double-counting the same UPLOAD resource.
    /// </summary>
    public ResourceCategory Category => ResourceCategory.GpuAttributed;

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

    public GpuGeometryStagingRing12 RegisterWith(ResourceRegistry registry, string? instanceTag = null)
    {
        _registration?.Dispose();
        _registration = registry.Register(this, instanceTag);
        return this;
    }

    /// <summary>
    ///     Plans a first-use ring from the first mesh seen. Three generations keep the first request's
    ///     copy traffic recyclable; the floor covers many small meshes and the ceiling prevents one
    ///     pathological mesh from permanently reserving an equally pathological staging buffer.
    /// </summary>
    public static long PlanCapacityBytes(long firstRequestBytes)
    {
        if (firstRequestBytes <= 0)
        {
            return 0;
        }

        var perGeneration = Math.Min(firstRequestBytes, MaxCapacityBytes);
        var wanted = perGeneration > MaxCapacityBytes / GenerationsHeld
            ? MaxCapacityBytes
            : perGeneration * GenerationsHeld;
        return Math.Clamp(wanted, MinCapacityBytes, MaxCapacityBytes);
    }

    /// <summary>
    ///     Reserves mapped staging. After recording the copy, the caller must enqueue
    ///     <paramref name="region" />.<see cref="StagedRegion.Release" /> on the same FIFO deletion
    ///     queue used by the frame submission. A false result is routine and selects transient staging.
    /// </summary>
    public bool TryReserve(long bytes, out StagedRegion region)
    {
        region = default;
        if (_disposed || bytes <= 0)
        {
            return false;
        }

        // Allocate the release owner before taking a FIFO range: failure to allocate this small
        // wrapper must not strand a ring reservation that the caller never receives.
        var release = new ReleaseHandle(this);
        if (!EnsureCreated(bytes) || !_allocator!.TryAllocate(bytes, out var offset, out _, out var sequence))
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
    ///     Lazily commits the bounded ring. Commit failure is recoverable: this upload falls back to
    ///     transient staging and a later upload retries after memory pressure changes.
    /// </summary>
    private bool EnsureCreated(long firstRequestBytes)
    {
        if (_allocator is not null)
        {
            return true;
        }

        var capacity = PlanCapacityBytes(firstRequestBytes);
        if (capacity <= 0)
        {
            return false;
        }
        if (firstRequestBytes > capacity)
        {
            // This upload can only use transient staging. Do not create a cold ring that cannot
            // serve it, including exact passes that bypass the live growth hold.
            return false;
        }

        // Finish managed preparation before reserving or creating the native child. A failed
        // earlier initialization keeps its owner here until this exact cleanup succeeds.
        ReleaseNativeBuffer();
        var allocator = new StagingRingAllocator(capacity)
        {
            StrictValidation = GeometryArenaDiagnostics.Enabled
        };
        var description = ResourceDescription.Buffer((ulong)capacity);
        var allocationBytes = _gpu.Device.GetResourceAllocationInfo(0, description).SizeInBytes;
        if (allocationBytes is 0 or ulong.MaxValue)
        {
            throw new InvalidOperationException("The adapter rejected the geometry staging-ring allocation.");
        }
        var physicalBytes = checked((long)allocationBytes);
        if (!_memoryAdmission.TryReserveStaging(_backingBytes(), physicalBytes, out var allocation))
        {
            return false;
        }
        _allocation = allocation;
        try
        {
            var buffer = _gpu.Device.CreateCommittedResource<ID3D12Resource>(
                HeapProperties.UploadHeapProperties,
                HeapFlags.None,
                description,
                ResourceStates.GenericRead);
            allocation.Attach(buffer);
            _buffer = buffer;
            void* mapped = null;
            buffer.Map(0, &mapped).CheckError();
            _mapped = true;
            _cpu = (byte*)mapped;
            _footprint = GpuFixedFootprintTracker12.NonLocalInstance.Add("geometry-staging-ring", physicalBytes);
            _allocator = allocator;
            return true;
        }
        catch (Exception failure)
        {
            allocation.MarkRetiring();
            try
            {
                ReleaseNativeBuffer();
            }
            catch (Exception cleanupFailure)
            {
                throw new AggregateException("Geometry staging initialization and retained cleanup failed.",
                    failure, cleanupFailure);
            }
            return false;
        }
    }

    /// <summary>Unmaps and disposes native backing before returning its charge; failed steps retain their exact owner.</summary>
    private void ReleaseNativeBuffer()
    {
        if (_mapped)
        {
            _buffer!.Unmap(0);
            _mapped = false;
        }
        _allocation?.Dispose();
        _allocation = null;
        _buffer = null;
        _cpu = null;
        _allocator = null;
        _footprint?.Dispose();
        _footprint = null;
    }

    private void Release(ulong sequence)
    {
        if (!_disposed)
        {
            var released = _allocator?.Release(sequence) ?? 0;
            if (released > 0 && ReclamationGeneration != ulong.MaxValue)
            {
                ReclamationGeneration++;
            }
        }
    }

    internal readonly record struct StagedRegion(
        ID3D12Resource Resource,
        ulong Offset,
        IntPtr CpuPtr,
        IDisposable Release);

    private sealed class ReleaseHandle(GpuGeometryStagingRing12 ring) : IDisposable
    {
        private bool _released;

        /// <summary>Gets or sets the exact reservation immediately after allocation, before exposing this handle.</summary>
        internal ulong Sequence { get; set; }

        /// <summary>Returns the captured FIFO reservation once; failure remains retryable.</summary>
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
