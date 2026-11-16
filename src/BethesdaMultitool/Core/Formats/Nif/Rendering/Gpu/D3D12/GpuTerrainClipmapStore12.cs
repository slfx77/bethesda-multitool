using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Resources;
using BethesdaMultitool.Core.WorldData.TerrainClipmap;
using Slfx77.Multitool.Core.Lifetime;
using Vortice.Direct3D12;
using Vortice.DXGI;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>
///     The passes that each build their own instance list in one frame (design r2 R2-30;
///     <see cref="TerrainClipmapMemoryPlan.ListPasses" /> of them).
/// </summary>
internal enum GpuTerrainClipmapPass
{
    /// <summary>The live color pass.</summary>
    LiveColor = 0,

    /// <summary>The water mirror pass (the mirrored camera).</summary>
    Mirror = 1,

    /// <summary>The sun shadow pass.</summary>
    Shadow = 2,

    /// <summary>The GUI scene capture.</summary>
    GuiCapture = 3,

    /// <summary>The profiler capture.</summary>
    ProfilerCapture = 4
}

/// <summary>The three K2 planes of a level (design r2 3.1).</summary>
internal enum GpuTerrainClipmapPlane
{
    /// <summary>Height, R16_UNORM.</summary>
    Height = 0,

    /// <summary>Normal, R8G8_SNORM.</summary>
    Normal = 1,

    /// <summary>The stored land-texture word, R16_UNORM.</summary>
    LandTexture = 2
}

/// <summary>The outcome of a request for a set wider than the game's (addendum B1.5, part B C3).</summary>
internal enum GpuTerrainClipmapGrowth
{
    /// <summary>The set was admitted and created.</summary>
    Created,

    /// <summary>The live hold refused the set: pending, nothing created, nothing failed (B3.4, B6.3).</summary>
    Held,

    /// <summary>A native creation failed (a device error); what was created retires with its charges kept.</summary>
    Failed
}

/// <summary>
///     All of the GPU memory of Fallout 76's terrain grids (FO76-CLIPMAP-DRAW, addendum of November 15 B1 to B6 with
///     part B C1 to C4): the level textures of every set, the per-pass instance lists, the patch index buffer, the
///     quadrant map and texture-set table, and ONE <see cref="GpuTerrainStagingRing12" /> built on the store's own
///     <see cref="GeometryMemoryAdmission" />. Not GUI-gated, so its admission and retirement run on WARP in the test
///     project; the GUI-gated renderer draws from it and creates no native resource itself (B1.1).
///     <para>
///         Charges (B1.3): every native child is charged at its device-reported size
///         (<c>GetResourceAllocationInfo</c>) from just before its creation until its native release succeeds.
///         <see cref="NativeBackingBytes" /> is those charges plus the ring's backing (retiring rings included), the
///         number the admission and the ring see.
///     </para>
///     <para>
///         The floor (part B, C1): <see cref="Bootstrap" /> creates, with live admission OFF, the ring at the memory
///         plan's minimum capacity (its FIRST reservation is
///         <see cref="TerrainClipmapMemoryPlan.RingPlanningRequestBytes" />, and the ring plans its capacity from its
///         first request), the game-width set (levels 0 to 4 at 1,024 texels and its lists), the patch index buffer,
///         the quadrant map and the texture-set table; only then is the live policy published last restored, so the
///         hold's ceiling includes the floor. A creation that fails there is a FAILURE (C4): reported once through
///         <see cref="HasFailedBootstrap" /> and <see cref="BootstrapFailure" />, never held or pending; what was
///         created retires through the deletion queue with its charges kept until release; only a new world load
///         retries.
///     </para>
///     <para>
///         Growth (B1.5, C2, C3): a set wider than the game's is EXTRA memory beside the game-width set, created only
///         by <see cref="TryCreateSet" /> when <c>CanAdmit</c> passes for its device-reported bytes; the game-width
///         set is never retired while the world is loaded. No path creates a resource because it is smaller than one
///         it replaces: a smaller replacement is a new growth, admitted under the hold as it stands.
///     </para>
///     <para>
///         Uploads (B3): a band is copied only from the ring's EXISTING capacity, as one reservation of
///         <see cref="TerrainClipmapBand.StagingBytes" /> (511 bytes of placement room, then three planes, each on a
///         512-byte boundary with rows pitched to 256 bytes). Never a transient staging buffer, never a ring birth or
///         regrowth after the bootstrap. A full ring is pending (false), never a failure.
///         <see cref="ReservableBytes" /> is what the residency's <c>Release</c> may be given.
///     </para>
///     <para>
///         Retirement (B5): every region, texture, buffer and ring retires through <see cref="GpuDeletionQueue12" />
///         after the recording that used it; <see cref="ReleaseRetiredGeometry" /> runs every frame.
///         <see cref="MemoryRetirementPending" /> is true while anything awaits retirement;
///         <see cref="MemoryChargeRetirementPending" /> only while a retirement that returns a charge does (not for
///         ring regions alone). Render thread only.
///     </para>
/// </summary>
internal sealed unsafe class GpuTerrainClipmapStore12 : IDisposable
{
    /// <summary>The height plane's format (design 3.1, as the game).</summary>
    public const Format HeightFormat = Format.R16_UNorm;

    /// <summary>The normal plane's format (design 3.1, as the game).</summary>
    public const Format NormalFormat = Format.R8G8_SNorm;

    /// <summary>The land-texture word plane's format (design 3.1, as the game).</summary>
    public const Format LandTextureFormat = Format.R16_UNorm;

    /// <summary>The quadrant map's and the texture-set table's format (design 3.1).</summary>
    public const Format TableFormat = Format.R32_Float;

    /// <summary>Vertices a side of the fixed patch: 17 (16 texels, every texel a vertex; design 3.1, D1).</summary>
    public const int PatchVerticesPerSide = TerrainClipmapLayout.PatchTexels + 1;

    /// <summary>Indices of the fixed patch: 16 x 16 quads, two triangles each (1,536; design 3.1).</summary>
    public const int PatchIndexCount = TerrainClipmapLayout.PatchTexels * TerrainClipmapLayout.PatchTexels * 6;

    /// <summary>
    ///     The ring's region alignment: <see cref="GpuTerrainStagingRing12" /> builds its
    ///     <see cref="StagingRingAllocator" /> with the default 16 (Read).
    /// </summary>
    public const int RingRegionAlignment = 16;

    private const ResourceStates ShaderRead = ResourceStates.PixelShaderResource |
                                              ResourceStates.NonPixelShaderResource;

    private const int TableTexelBytes = sizeof(float);

    private static readonly Logger Log = Logger.Instance;

    private static readonly ushort[] PatchIndexData = BuildPatchIndices();

    // The smallest band (one texel, one row): the bound on the 16-byte alignment a run of bands can lose.
    private static readonly long SmallestBandBytes = TerrainClipmapMemoryPlan.BandStagingBytes(1, 1);

    private readonly Dictionary<int, long> _deviceSetBytes = new();
    private readonly GeometryMemoryDenial _growthDenial = new();
    private readonly Dictionary<int, object> _growthKeys = new();
    private readonly GpuDeletionQueue12 _deletionQueue;
    private readonly PlacedSubresourceFootPrint[] _footprint = new PlacedSubresourceFootPrint[1];
    private readonly ulong[] _footprintRowBytes = new ulong[1];
    private readonly uint[] _footprintRows = new uint[1];
    private readonly GpuDevice12 _gpu;
    private readonly GpuDescriptorHeapAllocator12 _heap;
    private readonly GeometryMemoryAdmission _memoryAdmission = new();
    private readonly List<GpuTerrainStagingRing12> _retiringRings = new();
    private readonly List<ClipmapSet> _sets = new();
    private readonly int _threadId = Environment.CurrentManagedThreadId;

    private long _chargedBytes;
    private bool _disposed;
    private int _failedGrowthWidth;
    private int _failedReleases;
    private bool _indicesStaged;
    private bool _liveEnabled;
    private bool _liveGrowthBlocked;
    [SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed",
        Justification = "Dispose transfers this field into _retiredResources, which retains and retries failed releases.")]
    private ChargedResource? _patchIndices;
    private int _pendingCopies;
    [SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed",
        Justification = "Dispose transfers this field into _retiredResources, which retains and retries failed releases.")]
    private ChargedResource? _quadrantMap;
    private float[] _quadrantTexels = [];
    private int _quadrantRowsStaged;
    private bool _releaseWarningLogged;
    private RetiredResourceDisposal? _retiredResources;
    private int _retiringCount;
    [SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed",
        Justification = "Dispose transfers this field into _retiredResources, which retains and retries failed releases.")]
    private GpuTerrainStagingRing12? _ring;
    [SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed",
        Justification = "Dispose transfers this field into _retiredResources, which retains and retries failed releases.")]
    private ChargedResource? _setTable;
    private int _tableRows;
    private int _tableRowsStaged;
    private float[] _tableTexels = [];

    /// <summary>Creates an empty store: no native resource until <see cref="Bootstrap" />.</summary>
    /// <param name="gpu">Borrowed device that outlives every release.</param>
    /// <param name="cbvSrvUavHeap">Borrowed world descriptor allocator (persistent bindless slots).</param>
    /// <param name="deletionQueue">Borrowed frame retirement queue every release rides.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public GpuTerrainClipmapStore12(GpuDevice12 gpu, GpuDescriptorHeapAllocator12 cbvSrvUavHeap,
        GpuDeletionQueue12 deletionQueue)
    {
        ArgumentNullException.ThrowIfNull(gpu);
        ArgumentNullException.ThrowIfNull(cbvSrvUavHeap);
        ArgumentNullException.ThrowIfNull(deletionQueue);
        _gpu = gpu;
        _heap = cbvSrvUavHeap;
        _deletionQueue = deletionQueue;
    }

    /// <summary>True once a <see cref="Bootstrap" /> succeeded, until <see cref="UnloadWorld" />.</summary>
    public bool IsWorldLoaded { get; private set; }

    /// <summary>
    ///     True after a <see cref="Bootstrap" /> whose native creation failed (part B, C4), until
    ///     <see cref="UnloadWorld" />. Never set by a hold; never cleared by waiting.
    /// </summary>
    public bool HasFailedBootstrap { get; private set; }

    /// <summary>The failed bootstrap's reason (the exception's message), for the renderer's one log line.</summary>
    public string? BootstrapFailure { get; private set; }

    /// <summary>
    ///     The width of the last set whose creation failed on the device (0: none), until the next world.
    /// </summary>
    public int FailedGrowthWidth => _failedGrowthWidth;

    /// <summary>The game-width set (the floor's), while a world is loaded.</summary>
    public ClipmapSet? GameWidthSet { get; private set; }

    /// <summary>The store's staging ring (the floor's), while a world is loaded. For tests and diagnostics.</summary>
    public GpuTerrainStagingRing12? StagingRing => _ring;

    /// <summary>The bindless index of the quadrant map (R32_FLOAT, a set index a texel).</summary>
    public uint QuadrantMapIndex => RequireLoaded(_quadrantMap).BindlessIndex;

    /// <summary>The bindless index of the texture-set table (R32_FLOAT, 8 wide, a set a row).</summary>
    public uint SetTableIndex => RequireLoaded(_setTable).BindlessIndex;

    /// <summary>The quadrant map's texels on X.</summary>
    public int QuadrantsX { get; private set; }

    /// <summary>The quadrant map's texels on Y.</summary>
    public int QuadrantsY { get; private set; }

    /// <summary>The fixed patch's index buffer view (R16_UINT, <see cref="PatchIndexCount" /> indices).</summary>
    public IndexBufferView PatchIndexBufferView
    {
        get
        {
            var buffer = RequireLoaded(_patchIndices).Resource;
            return new IndexBufferView
            {
                BufferLocation = buffer.GPUVirtualAddress,
                SizeInBytes = PatchIndexCount * sizeof(ushort),
                Format = Format.R16_UInt
            };
        }
    }

    /// <summary>
    ///     True while the patch indices, the quadrant map or the table are not yet copied: the renderer draws
    ///     nothing before <see cref="StageWorldUploads" /> has completed them.
    /// </summary>
    public bool WorldUploadsPending => IsWorldLoaded &&
                                       (!_indicesStaged || _quadrantRowsStaged < QuadrantsY ||
                                        _tableRowsStaged < _tableRows);

    /// <summary>Device-reported charges of every living native child, the ring excluded.</summary>
    internal long ChargedBytes => _chargedBytes;

    /// <summary>
    ///     The physical charge the admission and the ring see (B1.3): <see cref="ChargedBytes" /> plus the ring's
    ///     backing and every retiring ring's, including failed native releases retained for retry.
    /// </summary>
    internal long NativeBackingBytes
    {
        get
        {
            var total = checked(_chargedBytes + (_ring?.BackingBytes ?? 0));
            foreach (var ring in _retiringRings)
            {
                total = checked(total + ring.BackingBytes);
            }

            return total;
        }
    }

    /// <summary>
    ///     True while any staging region, texture, buffer or ring awaits retirement, while the admission's own
    ///     staging awaits it, while the ring holds a failed initialization, or while a failed native release waits
    ///     for retry (B5.3). The every-frame sweep reads this one; the memory policies read
    ///     <see cref="MemoryChargeRetirementPending" />.
    /// </summary>
    internal bool MemoryRetirementPending => _pendingCopies != 0 || MemoryChargeRetirementPending;

    /// <summary>
    ///     True while a retirement that returns a CHARGE is pending (review BEH-4): a texture, a list buffer, the
    ///     patch indices or a table, the ring itself (a retiring ring's backing or a failed ring initialization), the
    ///     admission's own staging, or a failed native release waiting for retry. NOT while only ring regions (staged
    ///     band copies) are pending: their retirement returns no charge, so a memory policy may step down meanwhile.
    /// </summary>
    internal bool MemoryChargeRetirementPending
    {
        get
        {
            if (_retiringCount != 0 || _failedReleases != 0 || _memoryAdmission.RetirementPending ||
                _ring?.HasFailedInitialization == true)
            {
                return true;
            }

            foreach (var ring in _retiringRings)
            {
                if (ring.BackingBytes != 0)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Whether the published live policy holds growth now.</summary>
    internal bool IsHeld => _memoryAdmission.Held;

    /// <summary>Advanced by every successful native release and every retired staging region.</summary>
    internal ulong ReclamationGeneration { get; private set; }

    /// <summary>The admission inputs a recorded denial is compared against (B4).</summary>
    internal GeometryMemoryAdmissionStamp MemoryAdmissionStamp =>
        new(_memoryAdmission.Revision, ReclamationGeneration, _ring?.ReclamationGeneration ?? 0, NativeBackingBytes);

    /// <summary>
    ///     The staging bytes a run of bands can be promised this frame from the ring's EXISTING capacity (the number
    ///     the renderer passes to <c>TerrainClipmapResidency.Release</c>). Derived (Ours; the ring exposes no
    ///     free-byte count): the largest single reservation the ring would serve now (<c>CanReserveExisting</c>, which
    ///     is monotonic in the size, by bisection), less the 16-byte alignment a run of bands can lose, at most 15
    ///     bytes after each band of at least <see cref="TerrainClipmapMemoryPlan.BandStagingBytes" />(1, 1) bytes. Any
    ///     run of bands whose staging bytes sum to this fits the ring in order (from its head, or from its start
    ///     after one wrap, which the single reservation proves). 0 before the floor exists. The store's own world
    ///     uploads (<see cref="StageWorldUploads" />) must be staged before this is read.
    /// </summary>
    internal long ReservableBytes
    {
        get
        {
            var ring = _ring;
            if (_disposed || ring is null || ring.CapacityBytes == 0)
            {
                return 0;
            }

            long low = 0;
            var high = ring.CapacityBytes - ring.LiveBytes;
            while (low < high)
            {
                var middle = low + ((high - low + 1) / 2);
                if (ring.CanReserveExisting(middle))
                {
                    low = middle;
                }
                else
                {
                    high = middle - 1;
                }
            }

            return low * SmallestBandBytes / (SmallestBandBytes + RingRegionAlignment - 1);
        }
    }

    /// <summary>Releases every living native child; the caller has proved GPU completion.</summary>
    /// <remarks>Children already handed to the deletion queue stay its own. Failed releases remain retryable.</remarks>
    public void Dispose()
    {
        VerifyAccess();
        if (_retiredResources is null)
        {
            var retired = new RetiredResourceDisposal();
            foreach (var set in _sets)
            {
                foreach (var resource in set.Resources)
                {
                    retired.Add(resource, resource.Label);
                }
            }

            retired.Add(_patchIndices, "terrain grid patch indices");
            retired.Add(_quadrantMap, "terrain grid quadrant map");
            retired.Add(_setTable, "terrain grid texture-set table");
            retired.Add(_ring, "terrain grid staging ring", 1);
            _retiredResources = retired;
            _memoryAdmission.Close();
            _disposed = true;
            _sets.Clear();
            GameWidthSet = null;
            _patchIndices = null;
            _quadrantMap = null;
            _setTable = null;
            _ring = null;
            IsWorldLoaded = false;
        }

        _retiredResources.Dispose();
    }

    /// <summary>
    ///     Publishes the live physical hold, as <c>GpuTerrainArena12.SetLiveMemoryAdmission</c> (B2.1): once per live
    ///     frame before any copy is recorded; exact passes call it with <paramref name="enabled" /> false.
    /// </summary>
    /// <param name="enabled">False for exact or nonadaptive passes.</param>
    /// <param name="growthBlocked">Whether current pressure requests no new physical growth.</param>
    internal void SetLiveMemoryAdmission(bool enabled, bool growthBlocked)
    {
        VerifyAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        _liveEnabled = enabled;
        _liveGrowthBlocked = growthBlocked;
        _memoryAdmission.SetLiveMemoryAdmission(enabled, growthBlocked, NativeBackingBytes);
    }

    /// <summary>
    ///     Creates a world's floor (part B, C1) with live admission off: the ring (first reservation
    ///     <see cref="TerrainClipmapMemoryPlan.RingPlanningRequestBytes" />, released at once), the game-width set,
    ///     the patch index buffer, the quadrant map and the table; then restores the last published live policy.
    ///     Their contents are copied by <see cref="StageWorldUploads" /> (the patch indices and the tables) and by
    ///     <see cref="TryStageBand(ID3D12GraphicsCommandList, ClipmapSet, in TerrainClipmapBand, TerrainClipmapBandData)" />
    ///     (the levels). Takes ownership of both arrays.
    /// </summary>
    /// <param name="quadrantsX">The quadrant map's texels on X (<c>TerrainClipmapTextureSets.QuadrantsX</c>).</param>
    /// <param name="quadrantsY">The quadrant map's texels on Y.</param>
    /// <param name="quadrantMapTexels">The map, row-major south to north (<c>QuadrantMapTexels()</c>).</param>
    /// <param name="tableTexels">The table, a set's 8 entries a row (<c>TableTexels()</c>).</param>
    /// <returns>True when the floor exists; false after a creation failure (<see cref="HasFailedBootstrap" />).
    /// </returns>
    /// <exception cref="InvalidOperationException">A world is loaded or failed: unload it first.</exception>
    /// <exception cref="ArgumentException">The arrays do not match the sizes.</exception>
    internal bool Bootstrap(int quadrantsX, int quadrantsY, float[] quadrantMapTexels, float[] tableTexels)
    {
        VerifyAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quadrantsX);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quadrantsY);
        ArgumentNullException.ThrowIfNull(quadrantMapTexels);
        ArgumentNullException.ThrowIfNull(tableTexels);
        if (IsWorldLoaded || HasFailedBootstrap)
        {
            throw new InvalidOperationException("The terrain grid store holds a world: unload it first.");
        }

        if (quadrantMapTexels.LongLength != (long)quadrantsX * quadrantsY)
        {
            throw new ArgumentException("The quadrant map holds one texel per quadrant.", nameof(quadrantMapTexels));
        }

        if (tableTexels.Length % TerrainClipmapTextureSets.EntriesPerSet != 0)
        {
            throw new ArgumentException("The table holds 8 entries a set.", nameof(tableTexels));
        }

        _memoryAdmission.SetLiveMemoryAdmission(false, false, NativeBackingBytes);
        try
        {
            CreateFloor(quadrantsX, quadrantsY, quadrantMapTexels, tableTexels);
            IsWorldLoaded = true;
            return true;
        }
        catch (Exception failure)
        {
            RetireWorld();
            HasFailedBootstrap = true;
            BootstrapFailure = failure.Message;
            return false;
        }
        finally
        {
            _memoryAdmission.SetLiveMemoryAdmission(_liveEnabled, _liveGrowthBlocked, NativeBackingBytes);
        }
    }

    /// <summary>
    ///     Retires the world's every resource through the deletion queue (charges kept until each release, B5.3) and
    ///     clears the bootstrap state and the denials (a world replacement resets denial identity, never charges).
    /// </summary>
    internal void UnloadWorld()
    {
        VerifyAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        RetireWorld();
        HasFailedBootstrap = false;
        BootstrapFailure = null;
    }

    /// <summary>
    ///     Copies what the floor's patch index buffer, quadrant map and table still lack, from the ring's existing
    ///     capacity (B3.1). Call in the live frame's upload phase before any band.
    /// </summary>
    /// <param name="cmd">The live frame's command list.</param>
    /// <returns>True when nothing is pending afterwards; false while the ring has no room (pending).</returns>
    internal bool StageWorldUploads(ID3D12GraphicsCommandList cmd)
    {
        VerifyAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(cmd);
        if (!IsWorldLoaded)
        {
            return false;
        }

        if (!_indicesStaged)
        {
            const int indexBytes = PatchIndexCount * sizeof(ushort);
            if (!TryReserveRegion(indexBytes, out var region))
            {
                return false;
            }

            MemoryMarshal.AsBytes(PatchIndexData.AsSpan())
                .CopyTo(new Span<byte>((void*)region.CpuPtr, indexBytes));
            var indices = _patchIndices!.Resource;
            cmd.CopyBufferRegion(indices, 0, region.Resource, region.Offset, indexBytes);
            cmd.ResourceBarrierTransition(indices, ResourceStates.CopyDest, ResourceStates.Common);
            _indicesStaged = true;
        }

        if (!StageTableRows(cmd, _quadrantMap!, _quadrantTexels, QuadrantsX, QuadrantsY, ref _quadrantRowsStaged))
        {
            return false;
        }

        return StageTableRows(cmd, _setTable!, _tableTexels, TerrainClipmapTextureSets.EntriesPerSet, _tableRows,
            ref _tableRowsStaged);
    }

    /// <summary>
    ///     The pure admission check of a set wider than the game's (the width plan's <c>canAdmitRequestedSet</c>):
    ///     whether its device-reported bytes fit the live hold now.
    /// </summary>
    /// <param name="level0Width">A power of two from 2,048 to 16,384.</param>
    /// <returns>
    ///     Whether <see cref="TryCreateSet" /> would be admitted; false for a width the device refuses (then
    ///     <see cref="FailedGrowthWidth" /> names it: a failure, not a hold).
    /// </returns>
    internal bool CanAdmitSet(int level0Width)
    {
        VerifyAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        ValidateWiderWidth(level0Width);
        RequireWorld();
        return _failedGrowthWidth != level0Width && TryDeviceSetBytes(level0Width, out var bytes) &&
               _memoryAdmission.CanAdmit(NativeBackingBytes, bytes);
    }

    /// <summary>
    ///     Creates a set wider than the game's when the live hold admits its device-reported bytes (B1.5); a refusal is
    ///     recorded as a denial and retried only when the admission stamp changes (B4).
    /// </summary>
    /// <param name="level0Width">A power of two from 2,048 to 16,384.</param>
    /// <param name="set">The new set when created.</param>
    /// <returns>Created, Held (pending) or Failed (a device error; not retried at this width this world).</returns>
    internal GpuTerrainClipmapGrowth TryCreateSet(int level0Width, out ClipmapSet? set)
    {
        VerifyAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        ValidateWiderWidth(level0Width);
        RequireWorld();
        set = null;
        if (_failedGrowthWidth == level0Width)
        {
            return GpuTerrainClipmapGrowth.Failed;
        }

        if (!_growthKeys.TryGetValue(level0Width, out var key))
        {
            key = new object();
            _growthKeys.Add(level0Width, key);
        }

        var stamp = MemoryAdmissionStamp;
        if (_growthDenial.IsCurrent(key, stamp))
        {
            return GpuTerrainClipmapGrowth.Held;
        }

        if (!TryDeviceSetBytes(level0Width, out var bytes))
        {
            return GpuTerrainClipmapGrowth.Failed;
        }

        if (!_memoryAdmission.CanAdmit(NativeBackingBytes, bytes))
        {
            _growthDenial.Record(key, stamp);
            return GpuTerrainClipmapGrowth.Held;
        }

        _growthDenial.Clear();
        try
        {
            set = CreateSet(level0Width);
            return GpuTerrainClipmapGrowth.Created;
        }
        catch (Exception failure)
        {
            _failedGrowthWidth = level0Width;
            Log.Warn("GpuTerrainClipmapStore12: the ground set at {0} texels could not be created: {1}",
                level0Width, failure.Message);
            return GpuTerrainClipmapGrowth.Failed;
        }
    }

    /// <summary>
    ///     Retires a wider set through the deletion queue, its charges kept until each release (part B, C3 step 2).
    /// </summary>
    /// <param name="set">A set of this store wider than the game's.</param>
    /// <exception cref="InvalidOperationException">The game-width set, while the world is loaded (C2).</exception>
    internal void RetireSet(ClipmapSet set)
    {
        VerifyAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(set);
        RequireOwn(set);
        if (ReferenceEquals(set, GameWidthSet))
        {
            throw new InvalidOperationException(
                "The game-width terrain grid set is the floor: it is kept while the world is loaded.");
        }

        RetireSetCore(set);
    }

    /// <summary>
    ///     Stages one band (a <c>TerrainClipmapResidency</c> band) into its set's three level textures from the
    ///     ring's existing capacity, as one reservation of <see cref="TerrainClipmapBand.StagingBytes" />, and records
    ///     the three copies. False when the ring cannot serve it now (pending: the residency hides that level, design
    ///     D8 as corrected; never a transient buffer, never a failure).
    /// </summary>
    /// <param name="cmd">The live frame's command list (upload phase).</param>
    /// <param name="set">The set the band fills.</param>
    /// <param name="band">The band.</param>
    /// <param name="heights">Width x Height raw heights, rows south to north.</param>
    /// <param name="normals">2 x Width x Height SNORM bytes (x then y).</param>
    /// <param name="landTextureWords">Width x Height stored words.</param>
    /// <returns>True when the copies are recorded.</returns>
    /// <exception cref="ArgumentException">The band does not belong to the set's level or crosses the wrap.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The band is larger than any ring reservation.</exception>
    internal bool TryStageBand(ID3D12GraphicsCommandList cmd, ClipmapSet set, in TerrainClipmapBand band,
        ReadOnlySpan<ushort> heights, ReadOnlySpan<byte> normals, ReadOnlySpan<ushort> landTextureWords)
    {
        VerifyAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(cmd);
        ArgumentNullException.ThrowIfNull(set);
        RequireOwn(set);
        ValidateBand(set, band);
        var texels = band.Width * band.Height;
        if (heights.Length < texels || landTextureWords.Length < texels || normals.Length < 2 * texels)
        {
            throw new ArgumentException("The band's planes hold Width x Height texels each.", nameof(heights));
        }

        var bytes = band.StagingBytes;
        if (bytes > TerrainClipmapMemoryPlan.RingPlanningRequestBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(band), bytes,
                string.Create(CultureInfo.InvariantCulture,
                    $"a band stages at most {TerrainClipmapMemoryPlan.RingPlanningRequestBytes} bytes: the planner's " +
                    $"RowsPerBand must cut it"));
        }

        if (!TryReserveRegion(bytes, out var region))
        {
            return false;
        }

        var planeBytes = TerrainClipmapMemoryPlan.PlaneStagingBytes(band.Width, band.Height);
        var placement = PlacementOffset(region.Offset);
        var cpu = (byte*)region.CpuPtr + (long)(placement - region.Offset);
        var heightPlane = PlaneFootprint(HeightFormat, band.Width, band.Height, placement, planeBytes);
        WriteRows(MemoryMarshal.AsBytes(heights[..texels]), band.Width * sizeof(ushort), band.Height, cpu,
            heightPlane.Footprint.RowPitch);
        RecordTextureCopy(cmd, set.Texture(band.Level, GpuTerrainClipmapPlane.Height), heightPlane, region.Resource,
            band.TextureX, band.TextureY);

        var normalPlane = PlaneFootprint(NormalFormat, band.Width, band.Height, placement + (ulong)planeBytes,
            planeBytes);
        WriteRows(normals[..(2 * texels)], band.Width * 2, band.Height, cpu + planeBytes,
            normalPlane.Footprint.RowPitch);
        RecordTextureCopy(cmd, set.Texture(band.Level, GpuTerrainClipmapPlane.Normal), normalPlane, region.Resource,
            band.TextureX, band.TextureY);

        var wordPlane = PlaneFootprint(LandTextureFormat, band.Width, band.Height,
            placement + (2UL * (ulong)planeBytes), planeBytes);
        WriteRows(MemoryMarshal.AsBytes(landTextureWords[..texels]), band.Width * sizeof(ushort), band.Height,
            cpu + (2 * planeBytes), wordPlane.Footprint.RowPitch);
        RecordTextureCopy(cmd, set.Texture(band.Level, GpuTerrainClipmapPlane.LandTexture), wordPlane,
            region.Resource, band.TextureX, band.TextureY);
        return true;
    }

    /// <summary>
    ///     The span overload of <c>TryStageBand</c> fed from a band's level data (K2-1b's
    ///     <see cref="TerrainClipmapBandData" />, read for exactly this band).
    /// </summary>
    /// <exception cref="ArgumentException">The data was read for another rectangle or level.</exception>
    internal bool TryStageBand(ID3D12GraphicsCommandList cmd, ClipmapSet set, in TerrainClipmapBand band,
        TerrainClipmapBandData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Level != band.Level || data.TexelX0 != band.TexelX || data.TexelY0 != band.TexelY ||
            data.Width != band.Width || data.Height != band.Height)
        {
            throw new ArgumentException("The level data was read for another band.", nameof(data));
        }

        var texels = data.TexelCount;
        return TryStageBand(cmd, set, band, data.Heights.AsSpan(0, texels), data.Normals.AsSpan(0, 2 * texels),
            data.LandTextureWords.AsSpan(0, texels));
    }

    /// <summary>
    ///     Every frame on the render thread after the deletion queue's tick, hidden or unloaded or not (B5.2): retries
    ///     a failed ring initialization, drops rings whose backing returned, and logs a failed native release once per
    ///     streak.
    /// </summary>
    internal void ReleaseRetiredGeometry()
    {
        VerifyAccess();
        if (_disposed)
        {
            return;
        }

        try
        {
            _ring?.RetryFailedInitialization();
        }
        catch (Exception failure)
        {
            WarnReleaseOnce(failure.Message);
        }

        _retiringRings.RemoveAll(static ring => ring.BackingBytes == 0);
        if (_failedReleases != 0)
        {
            WarnReleaseOnce("a native release failed and is retried by the deletion queue");
        }
        else
        {
            _releaseWarningLogged = false;
        }
    }

    /// <summary>
    ///     The fixed patch's triangles: vertex (i, j) is j x 17 + i, counter-clockwise from +Z as the near terrain's
    ///     (<c>TerrainMeshBuilder</c>), each quad split on the diagonal that points at the patch's center (diagonals
    ///     mirrored about the patch's center lines: design D2, Inferred from the D3D11 reference tessellator, R10).
    /// </summary>
    /// <returns>A new array of <see cref="PatchIndexCount" /> indices.</returns>
    internal static ushort[] BuildPatchIndices()
    {
        const int quads = TerrainClipmapLayout.PatchTexels;
        const int half = quads / 2;
        var indices = new ushort[PatchIndexCount];
        var k = 0;
        for (var j = 0; j < quads; j++)
        {
            for (var i = 0; i < quads; i++)
            {
                var v00 = (ushort)((j * PatchVerticesPerSide) + i);
                var v10 = (ushort)(v00 + 1);
                var v01 = (ushort)(v00 + PatchVerticesPerSide);
                var v11 = (ushort)(v01 + 1);
                if (i < half == j < half)
                {
                    // South-west to north-east.
                    indices[k++] = v00;
                    indices[k++] = v10;
                    indices[k++] = v11;
                    indices[k++] = v00;
                    indices[k++] = v11;
                    indices[k++] = v01;
                }
                else
                {
                    // South-east to north-west.
                    indices[k++] = v00;
                    indices[k++] = v10;
                    indices[k++] = v01;
                    indices[k++] = v01;
                    indices[k++] = v10;
                    indices[k++] = v11;
                }
            }
        }

        return indices;
    }

    /// <summary>
    ///     The 512-byte placement of a band inside its 16-aligned ring region (addendum B3.3): the region offset
    ///     rounded up to <see cref="TerrainClipmapMemoryPlan.PlacementAlignment" />; plane p starts p x
    ///     <see cref="TerrainClipmapMemoryPlan.PlaneStagingBytes" /> later.
    /// </summary>
    /// <param name="regionOffset">The ring region's offset.</param>
    /// <returns>The first plane's offset in the ring buffer.</returns>
    internal static ulong PlacementOffset(ulong regionOffset)
    {
        const ulong alignment = TerrainClipmapMemoryPlan.PlacementAlignment;
        return (regionOffset + alignment - 1) / alignment * alignment;
    }

    /// <summary>The level texture's side of a set: level 0 its width, the others 1,024.</summary>
    internal static int TextureSide(int level0Width, int level)
    {
        return level == 0 ? level0Width : TerrainClipmapLayout.WindowTexels;
    }

    private static void WriteRows(ReadOnlySpan<byte> source, int rowBytes, int rows, byte* destination, uint pitch)
    {
        for (var row = 0; row < rows; row++)
        {
            source.Slice(row * rowBytes, rowBytes).CopyTo(new Span<byte>(destination + ((long)row * pitch), rowBytes));
        }
    }

    private static void ValidateWiderWidth(int level0Width)
    {
        _ = TerrainClipmapMemoryPlan.CellsFromLevel0Width(level0Width);
        if (level0Width == TerrainClipmapFrame.GameLevel0Width)
        {
            throw new ArgumentOutOfRangeException(nameof(level0Width), level0Width,
                "the game-width set is the floor's: Bootstrap creates it, growth never does");
        }
    }

    private static int TableRowsPerReservation(int width)
    {
        var pitch = AlignUp((long)width * TableTexelBytes, TerrainClipmapMemoryPlan.RowPitchAlignment);
        var limit = TerrainClipmapMemoryPlan.RingPlanningRequestBytes -
                    (TerrainClipmapMemoryPlan.PlacementAlignment - 1);
        var rows = (int)Math.Min(limit / pitch, int.MaxValue);
        while (rows > 0 && AlignUp(pitch * rows, TerrainClipmapMemoryPlan.PlacementAlignment) > limit)
        {
            rows--;
        }

        return rows;
    }

    private static long AlignUp(long value, int alignment)
    {
        return (value + alignment - 1) / alignment * alignment;
    }

    private static ResourceDescription TextureDescription(Format format, int width, int height)
    {
        return ResourceDescription.Texture2D(format, (uint)width, (uint)height, 1, 1);
    }

    private void CreateFloor(int quadrantsX, int quadrantsY, float[] quadrantMapTexels, float[] tableTexels)
    {
        // The ring first, born from its FIRST request at the plan's minimum capacity (part B, C1), then the rest.
        var ring = new GpuTerrainStagingRing12(_gpu, _memoryAdmission, () => NativeBackingBytes);
        _ring = ring;
        if (!ring.TryReserve(TerrainClipmapMemoryPlan.RingPlanningRequestBytes, out var first))
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"the staging ring of {TerrainClipmapMemoryPlan.RingCapacityBytes} bytes could not be created"));
        }

        // The first and only region, used by no copy: its release is in order.
        first.Release.Dispose();
        GameWidthSet = CreateSet(TerrainClipmapFrame.GameLevel0Width);
        _patchIndices = CreateCharged(ResourceDescription.Buffer(PatchIndexCount * sizeof(ushort)), false,
            ResourceStates.Common, "terrain grid patch indices", null);
        QuadrantsX = quadrantsX;
        QuadrantsY = quadrantsY;
        _quadrantTexels = quadrantMapTexels;
        _tableTexels = tableTexels;
        _tableRows = Math.Max(1, tableTexels.Length / TerrainClipmapTextureSets.EntriesPerSet);
        if (_tableTexels.Length == 0)
        {
            // A world with no set still binds a table: one row of "no texture".
            _tableTexels = new float[TerrainClipmapTextureSets.EntriesPerSet];
            Array.Fill(_tableTexels, TerrainClipmapTextureSets.NoTexture);
        }

        // The device decides the largest texture side: a refusal is a creation failure (C4).
        _quadrantMap = CreateCharged(TextureDescription(TableFormat, quadrantsX, quadrantsY), false, ShaderRead,
            "terrain grid quadrant map", TableFormat);
        _setTable = CreateCharged(TextureDescription(TableFormat, TerrainClipmapTextureSets.EntriesPerSet, _tableRows),
            false, ShaderRead, "terrain grid texture-set table", TableFormat);
        if (TableRowsPerReservation(quadrantsX) == 0)
        {
            throw new InvalidOperationException("a quadrant map row is larger than any ring reservation");
        }
    }

    private ClipmapSet CreateSet(int level0Width)
    {
        var textures = new ChargedResource?[TerrainClipmapLayout.LevelCount * TerrainClipmapMemoryPlan.PlaneCount];
        var lists = new ChargedResource?[TerrainClipmapMemoryPlan.ListsPerFrameSet];
        try
        {
            for (var level = 0; level < TerrainClipmapLayout.LevelCount; level++)
            {
                if (!TerrainClipmapMemoryPlan.IsDrawn(level, level0Width))
                {
                    continue;
                }

                var side = TextureSide(level0Width, level);
                for (var plane = 0; plane < TerrainClipmapMemoryPlan.PlaneCount; plane++)
                {
                    var format = PlaneFormat((GpuTerrainClipmapPlane)plane);
                    textures[(level * TerrainClipmapMemoryPlan.PlaneCount) + plane] = CreateCharged(
                        TextureDescription(format, side, side), false, ShaderRead,
                        string.Create(CultureInfo.InvariantCulture,
                            $"terrain grid {level0Width} level {level} {(GpuTerrainClipmapPlane)plane}"), format);
                }
            }

            var listBytes = TerrainClipmapMemoryPlan.InstanceListBytes(level0Width);
            for (var list = 0; list < lists.Length; list++)
            {
                lists[list] = CreateCharged(ResourceDescription.Buffer((ulong)listBytes), true,
                    ResourceStates.GenericRead,
                    string.Create(CultureInfo.InvariantCulture, $"terrain grid {level0Width} list {list}"), null);
            }
        }
        catch
        {
            foreach (var resource in textures)
            {
                if (resource is not null)
                {
                    Retire(resource);
                }
            }

            foreach (var resource in lists)
            {
                if (resource is not null)
                {
                    Retire(resource);
                }
            }

            throw;
        }

        var set = new ClipmapSet(this, level0Width, textures, Array.ConvertAll(lists, static list => list!));
        _sets.Add(set);
        return set;
    }

    private static Format PlaneFormat(GpuTerrainClipmapPlane plane)
    {
        return plane switch
        {
            GpuTerrainClipmapPlane.Height => HeightFormat,
            GpuTerrainClipmapPlane.Normal => NormalFormat,
            GpuTerrainClipmapPlane.LandTexture => LandTextureFormat,
            _ => throw new ArgumentOutOfRangeException(nameof(plane), plane, "a terrain grid plane")
        };
    }

    private ChargedResource CreateCharged(ResourceDescription description, bool upload, ResourceStates state,
        string label, Format? srvFormat)
    {
        var size = _gpu.Device.GetResourceAllocationInfo(0, description).SizeInBytes;
        if (size == 0 || size > long.MaxValue)
        {
            throw new InvalidOperationException(
                string.Create(CultureInfo.InvariantCulture, $"the device refuses the {label}"));
        }

        // Charged from just before the birth until the native release succeeds (B1.3).
        var owner = new ChargedResource(this, (long)size, label);
        try
        {
            var resource = _gpu.Device.CreateCommittedResource<ID3D12Resource>(
                upload ? HeapProperties.UploadHeapProperties : HeapProperties.DefaultHeapProperties,
                HeapFlags.None,
                description,
                state);
            owner.Attach(resource);
            resource.Name = label;
            if (srvFormat is { } format)
            {
                var slot = _heap.AllocatePersistent();
                owner.BindlessIndex = slot.BindlessIndex;
                owner.HoldsSlot = true;
                _gpu.Device.CreateShaderResourceView(resource, GpuTextureFormatHelpers12.MakeSrvDesc(1, format),
                    slot.Cpu);
            }

            if (upload)
            {
                void* cpu = null;
                resource.Map(0, &cpu).CheckError();
                owner.CpuPointer = (IntPtr)cpu;
            }

            return owner;
        }
        catch
        {
            if (owner.HasResource)
            {
                Retire(owner);
            }
            else
            {
                owner.ReturnUnusedCharge();
            }

            throw;
        }
    }

    private bool TryDeviceSetBytes(int level0Width, out long bytes)
    {
        try
        {
            bytes = DeviceSetBytes(level0Width);
            return true;
        }
        catch (InvalidOperationException failure)
        {
            // The device refuses one of the set's resources (a texture side or size past its limits): a failure.
            _failedGrowthWidth = level0Width;
            Log.Warn("GpuTerrainClipmapStore12: the ground set at {0} texels is refused by the device: {1}",
                level0Width, failure.Message);
            bytes = 0;
            return false;
        }
    }

    private long DeviceSetBytes(int level0Width)
    {
        if (_deviceSetBytes.TryGetValue(level0Width, out var cached))
        {
            return cached;
        }

        long total = 0;
        for (var level = 0; level < TerrainClipmapLayout.LevelCount; level++)
        {
            if (!TerrainClipmapMemoryPlan.IsDrawn(level, level0Width))
            {
                continue;
            }

            var side = TextureSide(level0Width, level);
            for (var plane = 0; plane < TerrainClipmapMemoryPlan.PlaneCount; plane++)
            {
                total = checked(total + AllocationBytes(TextureDescription(PlaneFormat((GpuTerrainClipmapPlane)plane),
                    side, side)));
            }
        }

        var list = AllocationBytes(ResourceDescription.Buffer(
            (ulong)TerrainClipmapMemoryPlan.InstanceListBytes(level0Width)));
        total = checked(total + (list * TerrainClipmapMemoryPlan.ListsPerFrameSet));
        _deviceSetBytes.Add(level0Width, total);
        return total;
    }

    private long AllocationBytes(ResourceDescription description)
    {
        var size = _gpu.Device.GetResourceAllocationInfo(0, description).SizeInBytes;
        if (size == 0 || size > long.MaxValue)
        {
            throw new InvalidOperationException("the device refuses a terrain grid resource");
        }

        return (long)size;
    }

    private bool TryReserveRegion(long bytes, out GpuTerrainStagingRing12.StagedRegion region)
    {
        region = default;
        var ring = _ring;
        if (ring is null || !ring.CanReserveExisting(bytes))
        {
            // B3.1: existing capacity only; a ring that is full (or not born) is pending, never grown here.
            return false;
        }

        // The ticket is queued BEFORE the reservation (as the arena's upload ticket), so the region's release keeps
        // the ring's FIFO order whatever fails later. After the deletion queue is disposed (shutdown only) the queue
        // completes the ticket at once, before Own: the region it takes over is then never released until the ring
        // itself is disposed (review C-6, kept as it is).
        var nextPendingCopies = checked(_pendingCopies + 1);
        CopyTicket? unqueued = null;
        CopyTicket ticket;
        try
        {
            unqueued = new CopyTicket(this);
            _pendingCopies = nextPendingCopies;
            ticket = unqueued;
            _deletionQueue.EnqueueDispose(ticket);
            unqueued = null;
        }
        finally
        {
            // Rejected admission leaves this ticket caller-owned, before any ring region was reserved.
            unqueued?.Dispose();
        }

        if (!ring.TryReserve(bytes, out region))
        {
            return false;
        }

        ticket.Own(region.Release);
        return true;
    }

    private PlacedSubresourceFootPrint PlaneFootprint(Format format, int width, int rows, ulong offset,
        long planeBytes)
    {
        _gpu.Device.GetCopyableFootprints(TextureDescription(format, width, rows), 0, 1, offset, _footprint,
            _footprintRows, _footprintRowBytes, out _);
        var footprint = _footprint[0];
        if (footprint.Offset != offset || (long)footprint.Footprint.RowPitch * rows > planeBytes)
        {
            throw new InvalidOperationException("The device's copy footprint does not fit the planned band plane.");
        }

        return footprint;
    }

    private static void RecordTextureCopy(ID3D12GraphicsCommandList cmd, ID3D12Resource destination,
        PlacedSubresourceFootPrint source, ID3D12Resource staging, int textureX, int textureY)
    {
        cmd.ResourceBarrierTransition(destination, ShaderRead, ResourceStates.CopyDest);
        cmd.CopyTextureRegion(new TextureCopyLocation(destination, 0), (uint)textureX, (uint)textureY, 0,
            new TextureCopyLocation(staging, source));
        cmd.ResourceBarrierTransition(destination, ResourceStates.CopyDest, ShaderRead);
    }

    private bool StageTableRows(ID3D12GraphicsCommandList cmd, ChargedResource table, float[] texels, int width,
        int rows, ref int staged)
    {
        var perReservation = TableRowsPerReservation(width);
        while (staged < rows)
        {
            var count = Math.Min(perReservation, rows - staged);
            var pitch = AlignUp((long)width * TableTexelBytes, TerrainClipmapMemoryPlan.RowPitchAlignment);
            var planeBytes = AlignUp(pitch * count, TerrainClipmapMemoryPlan.PlacementAlignment);
            if (!TryReserveRegion(TerrainClipmapMemoryPlan.PlacementAlignment - 1 + planeBytes, out var region))
            {
                return false;
            }

            var placement = PlacementOffset(region.Offset);
            var footprint = PlaneFootprint(TableFormat, width, count, placement, planeBytes);
            var cpu = (byte*)region.CpuPtr + (long)(placement - region.Offset);
            WriteRows(MemoryMarshal.AsBytes(texels.AsSpan(staged * width, count * width)), width * TableTexelBytes,
                count, cpu, footprint.Footprint.RowPitch);
            RecordTextureCopy(cmd, table.Resource, footprint, region.Resource, 0, staged);
            staged += count;
        }

        return true;
    }

    private static void ValidateBand(ClipmapSet set, in TerrainClipmapBand band)
    {
        if (!set.Holds(band.Level))
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture,
                    $"the set of {set.Level0Width} texels holds no level {band.Level}"), nameof(band));
        }

        var side = TextureSide(set.Level0Width, band.Level);
        var mask = side - 1;
        if (band.Width <= 0 || band.Height <= 0 || band.TextureX != (band.TexelX & mask) ||
            band.TextureY != (band.TexelY & mask) || band.TextureX + band.Width > side ||
            band.TextureY + band.Height > side)
        {
            throw new ArgumentException("A band lies inside its texture and never crosses the wrap.", nameof(band));
        }
    }

    private void RetireWorld()
    {
        foreach (var set in _sets.ToArray())
        {
            RetireSetCore(set);
        }

        GameWidthSet = null;
        RetireOptional(ref _patchIndices);
        RetireOptional(ref _quadrantMap);
        RetireOptional(ref _setTable);
        if (_ring is { } ring)
        {
            // Queued after every region release it served, so the queue's FIFO order releases those first.
            _ring = null;
            _retiringRings.Add(ring);
            _deletionQueue.EnqueueDispose(ring);
        }

        IsWorldLoaded = false;
        QuadrantsX = 0;
        QuadrantsY = 0;
        _quadrantTexels = [];
        _tableTexels = [];
        _tableRows = 0;
        _quadrantRowsStaged = 0;
        _tableRowsStaged = 0;
        _indicesStaged = false;
        _failedGrowthWidth = 0;
        _growthDenial.Clear();
    }

    private void RetireOptional(ref ChargedResource? resource)
    {
        if (resource is not null)
        {
            Retire(resource);
            resource = null;
        }
    }

    private void RetireSetCore(ClipmapSet set)
    {
        if (set.IsRetired)
        {
            return;
        }

        set.IsRetired = true;
        _sets.Remove(set);
        foreach (var resource in set.Resources)
        {
            Retire(resource);
        }
    }

    private void Retire(ChargedResource resource)
    {
        resource.MarkRetiring();
        _deletionQueue.EnqueueDispose(resource);
    }

    private void RequireOwn(ClipmapSet set)
    {
        if (!ReferenceEquals(set.Store, this) || set.IsRetired)
        {
            throw new InvalidOperationException("The terrain grid set is not a living set of this store.");
        }
    }

    private void RequireWorld()
    {
        if (!IsWorldLoaded)
        {
            throw new InvalidOperationException("No terrain grid world is loaded.");
        }
    }

    private static ChargedResource RequireLoaded(ChargedResource? resource)
    {
        return resource ?? throw new InvalidOperationException("No terrain grid world is loaded.");
    }

    private void WarnReleaseOnce(string message)
    {
        if (!_releaseWarningLogged)
        {
            Log.Warn("GpuTerrainClipmapStore12: terrain grid releases remain pending: {0}", message);
            _releaseWarningLogged = true;
        }
    }

    private void AdvanceReclamation()
    {
        if (ReclamationGeneration != ulong.MaxValue)
        {
            ReclamationGeneration++;
        }
    }

    private void CompleteCopy()
    {
        _pendingCopies--;
        AdvanceReclamation();
    }

    private void VerifyAccess()
    {
        if (Environment.CurrentManagedThreadId != _threadId)
        {
            throw new InvalidOperationException("The terrain grid store belongs to its creating render thread.");
        }
    }

    /// <summary>
    ///     One set of level textures at one level-0 width (the game's 1,024, or a wider set), with its per-pass
    ///     instance lists (UPLOAD heap, persistently mapped; one per pass and frame in flight, design 3.1 and 5.6).
    /// </summary>
    internal sealed class ClipmapSet
    {
        private readonly ChargedResource[] _lists;
        private readonly ChargedResource?[] _textures;

        internal ClipmapSet(GpuTerrainClipmapStore12 store, int level0Width, ChargedResource?[] textures,
            ChargedResource[] lists)
        {
            Store = store;
            Level0Width = level0Width;
            _textures = textures;
            _lists = lists;
        }

        /// <summary>Level 0's width of this set.</summary>
        public int Level0Width { get; }

        /// <summary>True for the game-width set (the floor's).</summary>
        public bool IsGameWidth => Level0Width == TerrainClipmapFrame.GameLevel0Width;

        /// <summary>True once retired: no copy, no draw.</summary>
        public bool IsRetired { get; internal set; }

        /// <summary>Entries one list holds (<see cref="TerrainClipmapMemoryPlan.InstanceListEntries" />).</summary>
        public int ListCapacity => TerrainClipmapMemoryPlan.InstanceListEntries(Level0Width);

        internal GpuTerrainClipmapStore12 Store { get; }

        internal IEnumerable<ChargedResource> Resources
        {
            get
            {
                foreach (var texture in _textures)
                {
                    if (texture is not null)
                    {
                        yield return texture;
                    }
                }

                foreach (var list in _lists)
                {
                    yield return list;
                }
            }
        }

        /// <summary>Whether the set holds a level (design 5.6: 0 and 4 always, 1 to 3 while 2^L &gt; W0 / 1,024).
        /// </summary>
        public bool Holds(int level)
        {
            TerrainClipmapLayout.ValidateLevel(level);
            return TerrainClipmapMemoryPlan.IsDrawn(level, Level0Width);
        }

        /// <summary>A held level's texture side.</summary>
        public int TextureSide(int level)
        {
            TerrainClipmapLayout.ValidateLevel(level);
            return GpuTerrainClipmapStore12.TextureSide(Level0Width, level);
        }

        /// <summary>The bindless index of a held level's plane.</summary>
        /// <exception cref="ArgumentException">The set does not hold the level.</exception>
        public uint BindlessIndex(int level, GpuTerrainClipmapPlane plane)
        {
            return Owner(level, plane).BindlessIndex;
        }

        /// <summary>A held level's plane texture (the store records its copies; tests read it back).</summary>
        internal ID3D12Resource Texture(int level, GpuTerrainClipmapPlane plane)
        {
            return Owner(level, plane).Resource;
        }

        /// <summary>The GPU address of a pass's list in a frame slot (the root SRV of slot 5, t8).</summary>
        /// <param name="pass">The pass.</param>
        /// <param name="frameIndex">The recorder's frame index, 0 to FramesInFlight - 1.</param>
        public ulong ListGpuAddress(GpuTerrainClipmapPass pass, int frameIndex)
        {
            return List(pass, frameIndex).Resource.GPUVirtualAddress;
        }

        /// <summary>A pass's list in a frame slot, written in place by the CPU (ListCapacity entries).</summary>
        /// <param name="pass">The pass.</param>
        /// <param name="frameIndex">The recorder's frame index, 0 to FramesInFlight - 1.</param>
        public Span<uint> ListEntries(GpuTerrainClipmapPass pass, int frameIndex)
        {
            return new Span<uint>((void*)List(pass, frameIndex).CpuPointer, ListCapacity);
        }

        private ChargedResource List(GpuTerrainClipmapPass pass, int frameIndex)
        {
            ObjectDisposedException.ThrowIf(IsRetired, this);
            if ((uint)pass >= TerrainClipmapMemoryPlan.ListPasses)
            {
                throw new ArgumentOutOfRangeException(nameof(pass), pass, "a terrain grid pass");
            }

            ArgumentOutOfRangeException.ThrowIfNegative(frameIndex);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(frameIndex, GpuCommandRecorder12.FramesInFlight);
            return _lists[((int)pass * GpuCommandRecorder12.FramesInFlight) + frameIndex];
        }

        private ChargedResource Owner(int level, GpuTerrainClipmapPlane plane)
        {
            ObjectDisposedException.ThrowIf(IsRetired, this);
            TerrainClipmapLayout.ValidateLevel(level);
            if ((uint)plane >= TerrainClipmapMemoryPlan.PlaneCount)
            {
                throw new ArgumentOutOfRangeException(nameof(plane), plane, "a terrain grid plane");
            }

            return _textures[(level * TerrainClipmapMemoryPlan.PlaneCount) + (int)plane] ??
                   throw new ArgumentException(
                       string.Create(CultureInfo.InvariantCulture,
                           $"the set of {Level0Width} texels holds no level {level}"), nameof(level));
        }
    }

    /// <summary>
    ///     One native child and its device-reported charge, returned only after its native release succeeds
    ///     (B1.3, B5.1). A failed release keeps the charge; the deletion queue retries it.
    /// </summary>
    internal sealed class ChargedResource : IDisposable
    {
        private readonly GpuTerrainClipmapStore12 _store;
        private bool _failed;
        private bool _released;
        private ID3D12Resource? _resource;
        private bool _retiring;

        internal ChargedResource(GpuTerrainClipmapStore12 store, long bytes, string label)
        {
            _store = store;
            Bytes = bytes;
            Label = label;
            store._chargedBytes = checked(store._chargedBytes + bytes);
        }

        /// <summary>The device-reported charge.</summary>
        internal long Bytes { get; }

        /// <summary>The debug name.</summary>
        internal string Label { get; }

        /// <summary>The bindless slot of a texture (0 for a buffer).</summary>
        internal uint BindlessIndex { get; set; }

        /// <summary>Whether a bindless slot is held.</summary>
        internal bool HoldsSlot { get; set; }

        /// <summary>The persistently mapped CPU address of an UPLOAD buffer.</summary>
        internal IntPtr CpuPointer { get; set; }

        /// <summary>Whether a native resource is attached and not yet released.</summary>
        internal bool HasResource => _resource is not null;

        /// <summary>The native resource.</summary>
        internal ID3D12Resource Resource => _resource ?? throw new ObjectDisposedException(Label);

        internal void Attach(ID3D12Resource resource)
        {
            _resource = resource;
        }

        internal void MarkRetiring()
        {
            if (!_retiring && !_released)
            {
                _retiring = true;
                _store._retiringCount++;
            }
        }

        /// <summary>Returns the charge of a birth that never happened (nothing native exists).</summary>
        internal void ReturnUnusedCharge()
        {
            if (!_released && _resource is null)
            {
                _store._chargedBytes -= Bytes;
                _released = true;
            }
        }

        /// <summary>Releases the native child first; its charge returns only after success.</summary>
        public void Dispose()
        {
            if (_released)
            {
                return;
            }

            try
            {
                _resource?.Dispose();
            }
            catch
            {
                if (!_failed)
                {
                    _failed = true;
                    _store._failedReleases++;
                }

                throw;
            }

            _resource = null;
            CpuPointer = IntPtr.Zero;
            if (HoldsSlot)
            {
                HoldsSlot = false;
                try
                {
                    _store._heap.FreePersistent(BindlessIndex);
                }
                catch (ObjectDisposedException)
                {
                    // The world heap was torn down first: its slots went with it.
                }
            }

            _store._chargedBytes -= Bytes;
            if (_retiring)
            {
                _store._retiringCount--;
            }

            if (_failed)
            {
                _store._failedReleases--;
            }

            _released = true;
            _store.AdvanceReclamation();
        }
    }

    /// <summary>One staged region's release, queued before its reservation (B5.1).</summary>
    private sealed class CopyTicket(GpuTerrainClipmapStore12 store) : IDisposable
    {
        private bool _done;
        private IDisposable? _release;

        internal void Own(IDisposable release)
        {
            _release = release;
        }

        public void Dispose()
        {
            if (_done)
            {
                return;
            }

            _release?.Dispose();
            _release = null;
            _done = true;
            store.CompleteCopy();
        }
    }
}
