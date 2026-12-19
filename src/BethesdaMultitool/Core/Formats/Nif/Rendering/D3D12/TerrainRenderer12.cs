#if WINDOWS_GUI
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Abstractions;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Orchestration;
using BethesdaMultitool.Core.Resources;
using Slfx77.Multitool.Core.Lifetime;
using Slfx77.Multitool.WinUI.Direct3D12.Shaders;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.DXGI;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     v3 Pass 4 Step 2c — D3D12 port of <c>TerrainRenderer</c>. Renders textured
///     heightmap terrain via per-cell vertex buffers + per-quadrant draws against a shared
///     index buffer.
///     <para>
///         The render loop gathers visible cells via the spatial index, sorts closest-first,
///         lazily builds + uploads per-cell vertex buffers under a per-
///         frame budget, then issue 4 quadrant draws per cell with per-quadrant constants
///         + 7 SRVs (4 diffuse + 3 opacity) bound through the shared root signature.
///     </para>
/// </summary>
internal sealed class TerrainRenderer12 : Abstractions.ITerrainRenderer
{
    private const uint PerFrameByteSize = 64;     // float4x4 viewProj
    // b1 preserves the original 16 diffuse indices at byte 0, then appends 16 FNV normal indices
    // and a uint4 of decode metadata (x = 16-slot BC5 mask). Both the old 64 bytes and the new
    // 144 bytes occupy one 256-byte-aligned ring slot, so draw capacity is unchanged.
    private const uint PerDrawByteSize = 144;     // uint4[4] diffuse + uint4[4] normal + uint4 metadata
    private const uint PerModeByteSize = 16;      // float4 (textures, uvScale, VCLR, FNV normals)
    // No per-frame COUNT cap by default — the wall-clock time budget below is the pacer, so the
    // per-frame build cost is bounded by frame-TIME rather than a fixed cell count (a count cap
    // couples terrain load rate to FPS; time-budgeting keeps the per-frame cost FPS-independent).
    private const int MaxNewUploadsPerFrame = int.MaxValue;

    // An unthrottled pass (the 2D map's overlay, a 3D export tile, a CLI capture) has no frame rate to keep, but each
    // cell it uploads enlists one submission participant in the pass's single recording, and Shared's recorder allows
    // 4,096 a recording (SubmissionResourceRetirement). A zoomed-out WastelandNV overlay asked for more and the pass
    // failed ("The submission participant registration limit has been reached", owner session of December 18). Half
    // the limit leaves the other half to every other participant of the recording; the remaining cells upload on the
    // next pass, which the overlay requests anyway while the pass reports itself incomplete.
    internal const int UnthrottledMaxNewUploadsPerPass = 2048;

    // Wall-clock ceiling on render-thread cell build/upload work per frame. The primary pacer:
    // bounds the movement-stutter spike when many new cells enter view at high render distance by
    // capping *how long* building may take. Tuned against MeshBuildUploadMilliseconds. Raised from
    // 2.0 → 3.0 so a zoomed-out view (hundreds of visible cells) fills its edges noticeably faster
    // without a perceptible per-frame hitch.
    private const double MaxMeshBuildMillisecondsPerFrame = 3.0;

    // Async cell build runs off the render thread, but it still allocates enough to compete with
    // mesh decode and trigger visible GC pauses. Default scales gently with cores (cores/4, clamped
    // 4..8): terrain builds are the binding constraint on whole-map fills (~4 workers × 100-250ms
    // per cell), so high-core machines get a bit more parallelism while staying GC-guarded. Tune
    // via env (down on GC-bound machines, up to 16).
    private static readonly int MaxConcurrentBuildTasks =
        Core.Orchestration.ConcurrencyPolicy
            .Fixed(Core.Orchestration.CpuBudget.Interactive()
                .Claim(Core.Orchestration.CpuWorkload.TerrainCellBuild))
            .WithEnvironmentOverride(EnvironmentVariables.Viewer.TerrainBuildConcurrency, 1, 16)
            .Resolve();

    private static readonly int MaxBuildStartsPerFrame = EnvironmentVariables.GetClampedInt(
        EnvironmentVariables.Viewer.TerrainBuildStartsPerFrame,
        defaultValue: MaxConcurrentBuildTasks,
        min: 1,
        max: MaxConcurrentBuildTasks);

    private const int MinCacheCapacity = 1024;
    private const int CacheHeadroom = 256;

    /// <summary>
    ///     Retain radius the byte-budget PLAN sizes its floor for. Deliberately modest: the plan
    ///     floor is a sizing aid, not the correctness guarantee — the per-frame sweep pins the LIVE
    ///     retain + shadow rings whatever their size, and when the live ring outgrows the plan the
    ///     sweep simply stops short of its target (over budget, logged) rather than evict anything
    ///     visible. Planning for the largest configurable radius instead would let the floor
    ///     swallow the whole budget and the bound would never engage.
    /// </summary>
    private const int PlanRetainRadiusCells = 10;

    public const float DefaultDiffuseUvScale = 1f / 512f;

    private float DiffuseUvScale => _textureResolver.DiffuseUvScale;

    private static readonly Comparison<VisibleCell> ByDistanceAscending =
        (a, b) => a.DistSq.CompareTo(b.DistSq);

    private static readonly Logger Log = Logger.Instance;

    private readonly GpuDevice12 _gpu;
    private readonly GpuCommandRecorder12 _recorder;
    private readonly GpuRingBuffer12 _ringBuffer;
    private readonly GpuDescriptorHeapAllocator12 _cbvSrvUavHeap;
    private readonly GpuDeletionQueue12 _deletionQueue;
    private readonly TerrainTextureResolver12 _textureResolver;
    private readonly ShaderPipelineResources _pipelineResources;
    private RetiredResourceDisposal? _retiredResources;
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    // Colour PSOs indexed by the cell's blend-quad count (1..MaxBlendQuads; slot 0 stays null). A
    // cell uploads only the layer-weight quads its slot count reaches, and the vertex shader has to
    // declare exactly that many inputs, so the permutation is a property of the CELL rather than of
    // the pass. Created on demand — a worldspace typically uses one or two widths, and building all
    // four up front would put three or four unnecessary shader compiles into every startup.
    private readonly ID3D12PipelineState?[] _colorPsoByQuads =
        new ID3D12PipelineState?[TerrainVertexLayout.MaxBlendQuads + 1];
    // Mirror-winding twins of the above for the water-reflection pass (a mirrored viewProj flips
    // screen-space winding; without the twin every terrain triangle would back-face cull).
    private readonly ID3D12PipelineState?[] _mirrorPsoByQuads =
        new ID3D12PipelineState?[TerrainVertexLayout.MaxBlendQuads + 1];
    // Depth-only variant (same VS path + depth state, no pixel shader, no render targets). Used by
    // the 2D map's top-down overlay to lay down terrain depth so placed references are occluded by
    // the ground without painting terrain color over the 2D map's own terrain layer. Built from the
    // ZERO-quad permutation: it discards the layer weights, so it now fetches none.
    private readonly ID3D12PipelineState _depthOnlyPso;
    // Sun-shadow variant: depth-only like above but single-sample (the shadow map is never MSAA),
    // no culling (back faces of grazing slopes must still occlude), and negatively depth-biased
    // for the reversed-Z acne fix — matching the reference renderer's shadow PSOs. Zero-quad too,
    // which matters most here: the cascades redraw the caster ring several times a frame.
    private readonly ID3D12PipelineState _shadowDepthPso;
    // Per-worldspace LAND grid resolution. Defaults to 33×33 (Fallout/Oblivion/Skyrim + runtime DMP);
    // a Morrowind worldspace load bumps this to 65×65. The shared index buffer + scratch arrays are
    // rebuilt in LoadData when the grid size changes, and DrawCell draws each cell's visible share of _indexCount.
    private int _gridSize = TerrainConstants.LandGridSize;
    private TerrainTriangleTopology _triangleTopology = TerrainTriangleTopology.FixedSouthEastNorthWest;
    private int _indexCount = TerrainMeshBuilder.IndexCount;
    private ushort[] _sharedIndexData;
    private ID3D12Resource? _sharedIndexBuffer;
    private IDisposable? _sharedIndexFootprint;

    // Per-cell geometry lives here rather than in two committed buffers per cell: D3D12's 64 KiB
    // committed-buffer rounding is 43% of a 33-grid cell, and the arena pays it once per 16 MiB
    // block instead. DEFAULT heap (device-local) because terrain is re-read by the IA in the colour,
    // depth-only, shadow and mirror passes every frame.
    private readonly GpuTerrainArena12 _terrainArena;
    private ulong _lastArenaSweepReclamationGeneration;
    private bool _arenaReleasePending;

    // Planned terrain byte budget (0 = no bound: VRAM unknown), enforced by EnforceCellByteBudget.
    private long _cellByteBudget;
    // Caster ring of the most recent shadow replay (+1 cell margin) — pinned by the sweep because
    // shadow draws deliberately never bump recency.
    private VisibilityCylinder? _shadowPinCylinder;
    // True while the budget sweep evicts, so onEvicted defers its ContentVersion bump to one
    // per-burst increment instead of laddering the shadow re-render per cell.
    private bool _suppressEvictionContentBump;
    // Scratch for the sweep's farthest-first ranking (render-thread only, reused across frames).
    private readonly List<((int gx, int gy) Key, int Distance)> _evictScratch = [];
    // One log line per worldspace when the visible set alone exceeds the budget.
    private bool _budgetUnreachableWarned;
    private bool _liveMemoryPolicy;
    private long _liveAdmissionGeneration;
    private long? _liveGrowthByteCeiling;
    private readonly Dictionary<(int gx, int gy), GeometryMemoryDenial> _memoryDenials = new();
    private Func<(int gx, int gy), bool>? _liveCanEvict;
    private Comparison<(int gx, int gy)>? _liveCompareVictims;

    /// <summary>Whether the latest live cell demand could not fit without evicting retained or shadow-pinned cells.</summary>
    public bool MemoryBudgetUnreachable { get; private set; }

    /// <summary>Whether prepared work in the latest completed live demand was held by Watch.</summary>
    public bool MemoryAdmissionHeld { get; private set; }

    /// <summary>Whether terrain victims, recorded copies or unswept/failed physical releases still await retirement.</summary>
    public bool MemoryRetirementPending => _meshCache.RetirementPending ||
        _retiringMeshCaches.Any(static cache => cache.EstimatedBytes != 0) ||
        _terrainArena.MemoryRetirementPending || _arenaReleasePending ||
        _terrainArena.ReclamationGeneration != _lastArenaSweepReclamationGeneration;

    /// <summary>World-unit radius of the latest successfully completed live cell demand.</summary>
    public float MemoryDemandRadius { get; private set; }

    /// <summary>Whether the latest live pass completed its full cell-candidate enumeration.</summary>
    public bool MemoryDemandComplete { get; private set; }
    private IndexBufferView _sharedIbv;

    private GpuTerrainCellCache12<CachedCellMesh12> _meshCache;
    private readonly List<GpuTerrainCellCache12<CachedCellMesh12>> _retiringMeshCaches = new();
    private readonly HashSet<(int gx, int gy)> _knownUnusableCells = new();

    // Transient build/upload failures get retried before a cell is permanently blacklisted for
    // the worldspace session — one BSA/IO hiccup must not hole a cell until reload.
    private readonly Dictionary<(int gx, int gy), int> _cellBuildFailures = new();
    private const int MaxCellBuildFailures = 3;

    // Camera cell + retain radius snapshot from the current frame's gather: completed CPU builds
    // and queue entries within this Chebyshev band survive a one-frame boundary exit under fast
    // movement instead of being pruned and rebuilt from scratch.
    private (int gx, int gy) _retainCameraCell;
    private int _retainRadiusCells;
    private readonly List<VisibleCell> _visibleScratch = new();
    private readonly List<VisibleCell> _missingVisibleScratch = new();
    private readonly HashSet<(int gx, int gy)> _missingVisibleKeys = new();
    private readonly List<global::BethesdaMultitool.Core.WorldData.WorldSpatialCell> _candidateScratch = new();
    private TerrainVertex[] _vertexScratch =
        new TerrainVertex[TerrainMeshBuilder.VertexCount];
    // UNORM16 layer weights, MaxSlots per vertex — the wire format, which the input assembler
    // presents to the shader as four float4s. Not Vector4[]: that is the CPU-side authoring model.
    private ushort[] _blendWeightScratch =
        new ushort[TerrainMeshBuilder.VertexCount * CellTerrainTextureSet.MaxSlots];

    // Async cell-build bookkeeping. _buildQueue / _queuedOrBuilding / _frameBuildStarts and the
    // whole upload path are touched ONLY on the render thread (LoadData and Render run on the same
    // UI/composition thread). _buildResults, _loadGeneration, _activeBuildTasks and _buildTasks are
    // shared with background build tasks and guarded as marked.
    private readonly Queue<(int gx, int gy)> _buildQueue = new();
    private readonly HashSet<(int gx, int gy)> _queuedOrBuilding = new();
    private readonly List<(int gx, int gy)> _pruneScratch = new();
    private readonly InFlightTaskTracker _buildTasks = new(nameof(TerrainRenderer12));
    private readonly object _buildResultsLock = new();             // guards _buildResults + _loadGeneration
    private readonly Dictionary<(int gx, int gy), BuiltCellCpuData> _buildResults = new();
    private int _activeBuildTasks;
    private int _frameBuildStarts;
    private int _loadGeneration;

    private Dictionary<(int gx, int gy), CellRecord>? _cells;
    private global::BethesdaMultitool.Core.WorldData.WorldSpatialIndex? _spatialIndex;
    private global::BethesdaMultitool.Core.WorldData.WorldRenderCache? _renderCache;
    private bool _showTextures = true;
    private bool _showVertexColors = true;
    private bool _disposed;

    /// <summary>Creates the terrain pipeline family and cache on the world rendering thread.</summary>
    /// <param name="gpu">Borrowed device retained until terrain disposal succeeds.</param>
    /// <param name="recorder">Borrowed recorder whose submissions the caller retires before disposal.</param>
    /// <param name="ringBuffer">Borrowed per-frame constant buffer allocator.</param>
    /// <param name="rootSignature">World root shared with other renderers and retained by this pipeline family.</param>
    /// <param name="cbvSrvUavHeap">Borrowed world descriptor allocator.</param>
    /// <param name="deletionQueue">Borrowed deferred geometry-release queue.</param>
    /// <param name="textureResolver">Borrowed terrain texture resolver retained throughout rendering.</param>
    /// <remarks>Creation, native pipeline access and disposal use the same managed thread.</remarks>
    public TerrainRenderer12(
        GpuDevice12 gpu,
        GpuCommandRecorder12 recorder,
        GpuRingBuffer12 ringBuffer,
        GpuRootSignature12 rootSignature,
        GpuDescriptorHeapAllocator12 cbvSrvUavHeap,
        GpuDeletionQueue12 deletionQueue,
        TerrainTextureResolver12 textureResolver)
    {
        _gpu = gpu;
        _recorder = recorder;
        _ringBuffer = ringBuffer;
        _cbvSrvUavHeap = cbvSrvUavHeap;
        _deletionQueue = deletionQueue;
        _textureResolver = textureResolver;
        try
        {
            // Retain the family before compilation or native allocation can fail. Its root is
            // shared with the world, while every terrain PSO has exactly one owner here.
            _pipelineResources = rootSignature.CreatePipelineResources(2 + 2 * TerrainVertexLayout.MaxBlendQuads);

            // The two depth passes are the only PSOs built eagerly: they are quad-count 0, so one vertex
            // shader covers every cell no matter how many layers it paints, and both are wanted before
            // the first cell exists. The color and mirror PSOs arrive with their first cell.
            var depthVsBytecode = TerrainPipelineFactory12.CompileVertexShader(0);
            var depthElements = TerrainVertexLayout.ElementsFor(0);
            _depthOnlyPso = TerrainPipelineFactory12.BuildDepthOnlyPipelineState(
                gpu, _pipelineResources, depthVsBytecode, depthElements);
            _shadowDepthPso = TerrainPipelineFactory12.BuildShadowPipelineState(
                _pipelineResources, depthVsBytecode, depthElements);

            _sharedIndexData = TerrainMeshBuilder.BuildSharedIndexBufferData();
            _terrainArena = new GpuTerrainArena12(gpu);
            _terrainArena.RegisterWith(ResourceRegistry.Instance, "terrain-geometry");
            _meshCache = CreateMeshCache(MinCacheCapacity, byteBudget: 0); // re-created with a plan at LoadData
        }
        catch
        {
            // No command recording occurs during construction. Roll back unpublished resources
            // in dependency order without separately releasing the borrowed pipeline handles.
            var rollback = new RetiredResourceDisposal();
            rollback.Add(_meshCache, "terrain construction cache");
            rollback.Add(_terrainArena, "terrain construction arena", 1);
            rollback.Add(_pipelineResources, "terrain construction pipeline family", 2);
            rollback.Dispose();
            throw;
        }
    }

    /// <summary>Drains CPU builds and releases caller-retired terrain resources before their pipeline family.</summary>
    /// <remarks>The caller must prove GPU completion or device removal before calling on the creating thread.</remarks>
    /// <exception cref="InvalidOperationException">Called outside the creating thread, before any resource is retired.</exception>
    /// <exception cref="AggregateException">A release failed; retain this renderer and retry disposal.</exception>
    public void Dispose()
    {
        VerifyAccess();
        if (!_disposed)
        {
            var retired = new RetiredResourceDisposal();
            retired.Add(DrainBuildTasksForDispose, "terrain background builds");
            retired.Add(_meshCache.ReleaseAfterRetirement, "terrain cell cache", 1);
            foreach (var cache in _retiringMeshCaches)
            {
                if (!ReferenceEquals(cache, _meshCache))
                {
                    retired.Add(cache.ReleaseAfterRetirement, "previous terrain cell cache", 1);
                }
            }
            retired.Add(RetireSharedIndexBuffer, "terrain shared index buffer", 1);
            retired.Add(_sharedIndexFootprint, "terrain shared index footprint", 1);
            // Cache eviction enqueues each cell's deferred arena free, so the arena must outlive
            // that cascade. Its blocks are released only after the caller has retired GPU use.
            retired.Add(_terrainArena, "terrain geometry arena", 2);
            retired.Add(_pipelineResources, "terrain pipeline family", 3);
            _retiredResources = retired;
            _disposed = true;
            _retiringMeshCaches.Clear();
        }

        // The stopped marker prevents rebuilding the release list, but never suppresses a retry.
        _retiredResources!.Dispose();
        _sharedIndexFootprint = null;
        Array.Clear(_colorPsoByQuads);
        Array.Clear(_mirrorPsoByQuads);
    }

    /// <summary>Rejects foreign-thread disposal before stopping workers or releasing native resources.</summary>
    private void VerifyAccess()
    {
        if (Environment.CurrentManagedThreadId != _threadId)
            throw new InvalidOperationException("Terrain resources belong to their creating thread.");
    }

    /// <summary>Transfers the shared index buffer once to the existing deferred-release queue.</summary>
    /// <remarks>The field remains owned here if transfer fails, allowing the disposal stage to retry.</remarks>
    private void RetireSharedIndexBuffer()
    {
        if (_sharedIndexBuffer is not null)
        {
            _deletionQueue.EnqueueDispose(_sharedIndexBuffer);
            _sharedIndexBuffer = null;
        }
    }

    /// <summary>
    ///     The colour PSO for a cell of <paramref name="blendQuadCount" /> layer-weight quads,
    ///     building it (and its mirror twin) on first use.
    ///     <para>
    ///         Reached from cell upload rather than from the draw loop, so the compile lands on the
    ///         path that is already time-budgeted and never mid-draw. The FXC compile itself has
    ///         usually already happened on the background build task that produced the cell — see
    ///         <see cref="TerrainPipelineFactory12.PrecompileBlendPermutation" /> — leaving only
    ///         <c>CreateGraphicsPipelineState</c> here.
    ///     </para>
    /// </summary>
    /// <param name="blendQuadCount">Requested layer-weight width, clamped to the supported terrain range.</param>
    /// <returns>A borrowed color handle whose matching mirror handle is also ready.</returns>
    private ID3D12PipelineState EnsureBlendPipelines(int blendQuadCount)
    {
        var quads = Math.Clamp(blendQuadCount, 1, TerrainVertexLayout.MaxBlendQuads);
        if (_colorPsoByQuads[quads] is { } existing)
        {
            return existing;
        }

        var elements = TerrainVertexLayout.ElementsFor(quads);
        var (pso, mirrorPso) = TerrainPipelineFactory12.BuildColorPipelineStates(
            _gpu,
            _pipelineResources,
            quads,
            TerrainPipelineFactory12.CompileVertexShader(quads),
            TerrainPipelineFactory12.CompilePixelShader(quads),
            elements);
        _colorPsoByQuads[quads] = pso;
        _mirrorPsoByQuads[quads] = mirrorPso;
        Log.Info("TerrainRenderer12: built terrain pipeline for {0}-quad cells ({1} layer weights).",
            quads, quads * TerrainBlendWeightPacking.SlotsPerQuad);
        return pso;
    }

    /// <summary>Observes all outstanding CPU terrain builds without pumping the UI message loop.</summary>
    private void DrainBuildTasksForDispose()
    {
        var pending = _buildTasks.PendingCount;
        if (pending > 0)
        {
            Log.Info("TerrainRenderer12: waiting for {0} build task(s) during dispose.", pending);
        }

        // Non-pumping drain (dispose runs on the UI thread); faulted tasks are observed + logged.
        _buildTasks.WaitForDrainLogged();
    }

    public int CellCount => _spatialIndex?.CellCount ?? _cells?.Count ?? 0;
    public global::BethesdaMultitool.Core.WorldData.WorldRenderStats LastStats { get; } = new();
    public bool DetailedProfilingEnabled { get; set; }

    /// <summary>
    ///     True when the cell's full-resolution mesh is GPU-resident now. Read by the Fallout 76 distant terrain
    ///     (FO76-TERRLOD T3, revision 2 M4) after this frame's near color render has uploaded, to fold only the
    ///     cells the near terrain draws. Does not bump cache recency.
    /// </summary>
    /// <param name="gx">The cell X.</param>
    /// <param name="gy">The cell Y.</param>
    /// <returns>True for a resident cell.</returns>
    internal bool IsCellResident(int gx, int gy) => _meshCache.ContainsKey((gx, gy));

    /// <summary>
    ///     True when the cell is never drawn at full resolution in this worldspace: its build failed
    ///     <see cref="MaxCellBuildFailures" /> times, or it has no usable heights. The Fallout 76 distant terrain treats
    ///     such a cell as having no full-resolution cell (FO76-TERRLOD T3), so its LOD draws unfolded instead of
    ///     leaving a pit.
    /// </summary>
    /// <param name="gx">The cell X.</param>
    /// <param name="gy">The cell Y.</param>
    /// <returns>True for a cell known unusable.</returns>
    internal bool IsCellKnownUnusable(int gx, int gy) => _knownUnusableCells.Contains((gx, gy));

    // Concurrency ceiling used when streaming is unthrottled (the on-demand top-down overlay
    // depth pre-pass, which has no framerate target).
    private static readonly int UnthrottledMaxConcurrentBuildTasks =
        Core.Orchestration.CpuBudget.Bulk().Claim(Core.Orchestration.CpuWorkload.TerrainCellBuild);

    /// <summary>
    ///     When <c>false</c>, the per-frame cell build/upload budget (count + time + build starts +
    ///     concurrency) is lifted so a few back-to-back renders build the whole visible terrain — used
    ///     by the top-down overlay's depth pre-pass so ground occlusion converges in lockstep with the
    ///     (also-unthrottled) reference meshes. The live 60fps loop leaves this <c>true</c>.
    /// </summary>
    public bool StreamingThrottled { get; set; } = true;

    // Time-based pace (StreamingFrameBudgetScaler): per-frame allowances are calibrated for 60fps,
    // so a heavy whole-map frame (10-20fps once thousands of cells draw) otherwise collapses the
    // fill rate exactly when the most cells are pending — the "terrain loads slower and slower the
    // further out it gets" compounding crawl. Scaling by measured frame duration keeps the fill
    // THROUGHPUT constant; the reference streaming path already paces this way.
    private double _frameBudgetScale = 1.0;
    private long _lastFrameTimestamp;

    /// <summary>EMA of the observed frame duration that drives the streaming budget scale. Smoothed
    /// because the raw previous frame is partly a RESULT of this budget — see StreamingFrameBudgetScaler.</summary>
    private double _smoothedFrameSeconds;

    private int EffectiveMaxBuildStartsPerFrame =>
        StreamingThrottled
            ? Core.Resources.StreamingFrameBudgetScaler.ScaleCount(MaxBuildStartsPerFrame, _frameBudgetScale)
            : int.MaxValue;

    private int EffectiveMaxConcurrentBuildTasks =>
        StreamingThrottled ? MaxConcurrentBuildTasks : Math.Max(MaxConcurrentBuildTasks, UnthrottledMaxConcurrentBuildTasks);

    public void SetDebugModes(bool showTextures, bool showVertexColors)
    {
        _showTextures = showTextures;
        _showVertexColors = showVertexColors;
    }

    /// <summary>
    ///     Preserves terrain LRU/distance policy while Shared owns each candidate and retiring range.
    ///     The backstop includes unreleased charges; it does not infer GPU completion from eviction.
    /// </summary>
    private GpuTerrainCellCache12<CachedCellMesh12> CreateMeshCache(int capacity, long byteBudget) =>
        new GpuTerrainCellCache12<CachedCellMesh12>(capacity,
                byteBudget > 0 ? checked((long)(byteBudget * TerrainCellResidencyPolicy.BackstopHeadroom)) : 0,
                _terrainArena.Free,
                new GpuTerrainCellCacheLifetime12(_recorder.EnqueueDisposeAfterCurrentFrame,
                    _recorder.EnlistCurrentFrame, _deletionQueue.EnqueueDispose),
                () =>
                {
                    // A cell leaving residency changes what the shadow pass can draw: bump the
                    // content version so the throttled shadow re-render heals the vanished
                    // caster instead of the published cascades keeping its stale depth. The
                    // budget sweep suppresses this and bumps ONCE per burst — hundreds of
                    // per-evict bumps in one frame would ladder the cascade re-render storm.
                    if (!_suppressEvictionContentBump)
                    {
                        unchecked { ContentVersion++; }
                    }
                })
            .RegisterWith(ResourceRegistry.Instance);

    public void LoadData(Dictionary<(int gx, int gy), CellRecord> cells)
        => LoadData(cells, spatialIndex: null, renderCache: null);

    /// <summary>
    ///     Loads cells without a render cache, drawn with <paramref name="topology" />. The windowless world capture
    ///     has no cache to name its game, so it passes the live view's <see cref="TerrainSurfaceTopology.ForGame" />.
    /// </summary>
    internal void LoadData(Dictionary<(int gx, int gy), CellRecord> cells, TerrainTriangleTopology topology)
        => LoadCells(cells, spatialIndex: null, renderCache: null, topology);

    public void LoadData(
        Dictionary<(int gx, int gy), CellRecord> cells,
        global::BethesdaMultitool.Core.WorldData.WorldSpatialIndex? spatialIndex,
        global::BethesdaMultitool.Core.WorldData.WorldRenderCache? renderCache)
        => LoadCells(cells, spatialIndex, renderCache, TerrainSurfaceTopology.ForRenderCache(renderCache));

    private void LoadCells(
        Dictionary<(int gx, int gy), CellRecord> cells,
        global::BethesdaMultitool.Core.WorldData.WorldSpatialIndex? spatialIndex,
        global::BethesdaMultitool.Core.WorldData.WorldRenderCache? renderCache,
        TerrainTriangleTopology topology)
    {
        LastStats.Reset();
        LastStats.TerrainDemandIncomplete = true;
        // Retain the exact old cache before fallible disposal or replacement. Its queued charges
        // outlive the current-world field; a failed/retried load must not retain it twice.
        if (!_retiringMeshCaches.Contains(_meshCache))
        {
            _retiringMeshCaches.Add(_meshCache);
        }
        _meshCache.Dispose();
        _liveGrowthByteCeiling = null;
        _terrainArena.SetLiveMemoryAdmission(enabled: false, growthBlocked: false);
        _memoryDenials.Clear();
        MemoryDemandComplete = false;
        MemoryBudgetUnreachable = false;
        MemoryAdmissionHeld = false;
        _cells = cells;
        _spatialIndex = spatialIndex;
        _renderCache = renderCache;

        // Adopt this worldspace's LAND grid resolution (33×33 Fallout-family, 65×65 Morrowind,
        // 129×129 FO76/Starfield) BEFORE sizing the cache: the byte budget is a function of the
        // per-cell GPU cost, which is a function of the grid. When it changes, rebuild the shared
        // index buffer + per-cell scratch so the index/vertex/blend stream lengths all match the
        // new grid. All cells of one worldspace share a single grid size.
        EnsureGridSize(cells, topology);

        // Plan the terrain byte budget from the adapter's REAL local budget. 0 (unknown VRAM —
        // WARP/iGPU, failed query) means no byte bound, i.e. exactly the pre-budget behaviour;
        // treating an unknown budget as zero would evict everything on the machines least able to
        // afford the rebuild churn. Entry capacity alone bounds nothing: it is sized at or above
        // the worldspace's cell count, which on Appalachia makes ~90 GiB of terrain eligible.
        _cellByteBudget = _gpu.TryQueryLocalVideoMemoryMb(out _, out var vramBudgetMb) && vramBudgetMb > 0
            ? TerrainCellResidencyPolicy.PlanBudgetBytes(
                vramBudgetMb * 1024L * 1024L, _gridSize, _triangleTopology, cells.Count, PlanRetainRadiusCells)
            : 0;
        if (_cellByteBudget > 0)
        {
            Log.Info(
                "TerrainRenderer12: cell byte budget {0:N0} MB for {1:N0} cells at grid {2} (VRAM budget {3:N0} MB)",
                _cellByteBudget / (1024 * 1024), cells.Count, _gridSize, vramBudgetMb);
        }

        var capacity = Math.Max(MinCacheCapacity, cells.Count + CacheHeadroom);
        _meshCache = CreateMeshCache(capacity, _cellByteBudget);
        _knownUnusableCells.Clear();
        _cellBuildFailures.Clear();

        // Bump the build generation so any in-flight task started against the previous worldspace
        // drops its result instead of inserting a cell built from the old _cells/_meshCache. Clear
        // the render-thread queue state too; in-flight tasks keep running but become no-ops.
        lock (_buildResultsLock)
        {
            _loadGeneration++;
            _buildResults.Clear();
        }
        _buildQueue.Clear();
        _queuedOrBuilding.Clear();

        // Warm the per-cell texture-set cache up front so the cold-cell mesh-build burst
        // (16 cells/frame budget) does not pay the 4 neighbor lookups + per-quadrant
        // layer-weight sort per cell. Costs ~0.05 ms × cells.Count at LoadData (~250 ms
        // for a 5000-cell worldspace), folded into the existing ~1–2 s worldspace load.
        // Only when the resulting resident set fits the budget — see TerrainTextureSetWarmPolicy;
        // a 129-grid worldspace the size of Appalachia would want ~42 GB of it.
        if (_renderCache is not null &&
            !TerrainTextureSetWarmPolicy.ShouldWarm(_gridSize, _triangleTopology, cells.Count))
        {
            Log.Info(
                "TerrainRenderer12: texture-set warm skipped for {0:N0} cells at grid {1} " +
                "({2:N0} MB > {3:N0} MB budget) — sets build on demand.",
                cells.Count, _gridSize,
                TerrainTextureSetWarmPolicy.EstimateWarmBytes(_gridSize, _triangleTopology, cells.Count) / (1024 * 1024),
                TerrainTextureSetWarmPolicy.MaxWarmBytes / (1024 * 1024));
        }
        else if (_renderCache is not null)
        {
            if (cells.Count >= 512)
            {
                var gridSize = _gridSize;
                // NOT Parallel.ForEach: LoadData runs on the STA UI thread during a worldspace
                // switch, and Parallel blocks the caller through a COM PUMPING wait that can
                // fail-fast the process via XAML reentrancy (0xc000027b) — the same mechanism that
                // crashed the per-frame reference cull. Bounded worker count also stops the warm
                // from claiming every core while the UI thread is trying to paint.
                Core.Orchestration.NonPumpingParallel.ForEach(
                    [.. cells],
                    Core.Orchestration.ConcurrencyPolicy.CoresMinusOne.Resolve(),
                    pair =>
                    {
                        var captured = pair;
                        _renderCache.GetOrBuildTerrainTextureSet(
                            captured.Value,
                            () => TerrainCellCpuBuilder.BuildCellTextureSet(
                                captured.Key, captured.Value, cells, gridSize, topology));
                    });
            }
            else
            {
                foreach (var pair in cells)
                {
                    var captured = pair;
                    _renderCache.GetOrBuildTerrainTextureSet(
                        captured.Value,
                        () => TerrainCellCpuBuilder.BuildCellTextureSet(
                            captured.Key, captured.Value, cells, _gridSize, _triangleTopology));
                }
            }
        }
    }

    /// <summary>
    ///     Determine the worldspace's LAND grid resolution and adopt the loader's triangle topology
    ///     (<see cref="TerrainSurfaceTopology.ForRenderCache" /> for the live view, the game's for the windowless
    ///     capture). When either differs, rebuild the shared index buffer lazily from new CPU data; grid-size
    ///     changes also resize the per-cell build scratch arrays.
    /// </summary>
    private void EnsureGridSize(Dictionary<(int gx, int gy), CellRecord> cells, TerrainTriangleTopology topology)
    {
        var gridSize = TerrainConstants.LandGridSize;
        foreach (var cell in cells.Values)
        {
            if (cell.Heightmap?.ExactHeights is { } exact)
            {
                gridSize = exact.GetLength(0);
                break;
            }
        }

        var gridChanged = gridSize != _gridSize;
        var topologyChanged = topology != _triangleTopology;
        if (!gridChanged && !topologyChanged)
        {
            return;
        }

        _gridSize = gridSize;
        _triangleTopology = topology;
        _indexCount = TerrainMeshBuilder.IndexCountFor(gridSize);
        _sharedIndexData = TerrainMeshBuilder.BuildSharedIndexBufferData(gridSize, topology);

        // Drop the GPU index buffer so EnsureSharedIndexBuffer recreates it from the new data on the
        // next render (we have no command list here). Route the old one through the deletion queue.
        if (_sharedIndexBuffer is not null)
        {
            _deletionQueue.EnqueueDispose(_sharedIndexBuffer);
            _sharedIndexBuffer = null;
            _sharedIndexFootprint?.Dispose();
            _sharedIndexFootprint = null;
        }

        // Morrowind's square-by-square layout has more vertices than its grid, so the topology sizes the scratch too.
        var vertexCount = TerrainMeshBuilder.VertexCountFor(gridSize, topology);
        if (vertexCount != _vertexScratch.Length)
        {
            _vertexScratch = new TerrainVertex[vertexCount];
            _blendWeightScratch = new ushort[vertexCount * CellTerrainTextureSet.MaxSlots];
        }
    }

    public int Render(Matrix4x4 viewProj, VisibilityCylinder cylinder)
        => RenderInternal(viewProj, cylinder, colorPass: true, renderOrigin: Vector3.Zero);

    /// <summary>
    ///     Camera-relative main color render. <paramref name="renderOrigin" /> is the exact absolute
    ///     world origin subtracted by the terrain vertex shader before <paramref name="viewProj" />;
    ///     carrying it here keeps CPU world-space cell bounds in the same coordinate frame.
    /// </summary>
    /// <param name="viewProj">Camera-relative view-projection.</param>
    /// <param name="cylinder">The streaming square's camera and radius.</param>
    /// <param name="renderOrigin">The absolute world origin the vertex shader subtracts.</param>
    /// <param name="exitMarginDrawnElsewhere">
    ///     Null for every caller but the two perspective color renders that also draw the Fallout 76 distant terrain in
    ///     the same frame (the live frame and the GUI capture; FO76-TERRLOD T3, revision 2 S2 and revision 2a R2-M2):
    ///     a cell of the one-cell exit margin is then skipped when this returns true for it, because a resident
    ///     distant-terrain patch draws that cell this frame. Cells inside the streaming square are never asked.
    /// </param>
    /// <param name="liveMemoryPolicy">Opt in only for an adaptive live perspective frame; exact captures retain their policy.</param>
    /// <param name="liveMemoryGrowthBlocked">Freeze admitted bytes while the existing pressure signal is Watch or worse.</param>
    /// <returns>The cells drawn.</returns>
    public int Render(
        Matrix4x4 viewProj,
        VisibilityCylinder cylinder,
        Vector3 renderOrigin,
        Func<int, int, bool>? exitMarginDrawnElsewhere = null,
        bool liveMemoryPolicy = false, bool liveMemoryGrowthBlocked = false)
    {
        _terrainArena.SetLiveMemoryAdmission(liveMemoryPolicy, liveMemoryGrowthBlocked);
        _liveMemoryPolicy = liveMemoryPolicy;
        if (liveMemoryPolicy)
        {
            _liveAdmissionGeneration++;
            MemoryDemandComplete = false;
            MemoryBudgetUnreachable = false;
            _liveGrowthByteCeiling = liveMemoryGrowthBlocked
                ? _liveGrowthByteCeiling ?? _meshCache.EstimatedBytes
                : null;
        }
        try
        {
            return RenderInternal(viewProj, cylinder, colorPass: true, renderOrigin, exitMarginDrawnElsewhere);
        }
        finally
        {
            // Shadow/mirror/export calls must not inherit the live admission predicate.
            _liveMemoryPolicy = false;
        }
    }

    /// <summary>
    ///     Depth-only render: lays terrain depth into the bound depth buffer without writing color.
    ///     Used by the 2D map's top-down "Rendered models" overlay so placed references depth-test
    ///     against the ground and partially-buried meshes are clipped, while the 2D map keeps its
    ///     own terrain layer underneath. Shares the cell mesh cache + async build path with the
    ///     main color render.
    /// </summary>
    public int RenderDepthOnly(Matrix4x4 viewProj, VisibilityCylinder cylinder)
    {
        // This exact projection path can upload cells independently of the regular Render entry.
        _terrainArena.SetLiveMemoryAdmission(enabled: false, growthBlocked: false);
        return RenderInternal(viewProj, cylinder, colorPass: false, renderOrigin: Vector3.Zero);
    }

    /// <summary>Bumped whenever a terrain cell mesh becomes newly GPU-resident — part of the sun
    /// shadow map's cache key, so streamed-in hills re-render the map (terrain CASTS shadows).</summary>
    public int ContentVersion { get; private set; }

    /// <summary>
    ///     True when the latest <see cref="RenderShadowDepth" /> reached an authoritative result,
    ///     including the valid zero-cell cases where no terrain is loaded at all or no RESIDENT cell
    ///     intersects the cascade's cylinder. False only when the gather could not run (ring
    ///     allocation failed).
    ///     <para>
    ///         The <c>int</c> return alone cannot carry this: "0 cells" is emitted by three different
    ///         paths and only two of them are answers. Without the distinction the host cannot tell an
    ///         empty cascade it may CACHE from a failed one it must RETRY — the twin of
    ///         <c>ReferenceRenderer12.LastShadowReplayCompleted</c> on the reference side.
    ///     </para>
    /// </summary>
    public bool LastShadowReplayCompleted { get; private set; }

    /// <summary>
    ///     Sun-shadow depth pass: draws the ALREADY-RESIDENT terrain cells into the (already bound)
    ///     shadow map from the light's view with the 1-sample no-cull shadow PSO — terrain casts
    ///     shadows onto itself and onto placed references (hillsides shading valleys).
    ///     <para>
    ///         Deliberately streaming-free, unlike <see cref="RenderInternal" />: it never builds or
    ///         uploads cells (missing casters heal via <see cref="ContentVersion" /> once the MAIN
    ///         pass streams them in), never touches the self-measured frame timestamp (per-cascade
    ///         calls at frame end made the main pass measure a near-zero "frame duration", flooring
    ///         its time-based streaming budget — the "terrain loads slower with shadows on" report),
    ///         never overwrites <see cref="LastStats" />, and peeks the mesh cache without bumping
    ///         recency (shadow reads of far cells must not push the camera's own cells toward
    ///         eviction).
    ///     </para>
    ///     Returns the count of resident cells drawn. See <see cref="LastShadowReplayCompleted" /> to
    ///     distinguish an authoritative zero from a gather that could not run.
    /// </summary>
    public int RenderShadowDepth(Matrix4x4 lightViewProj, VisibilityCylinder cylinder)
    {
        LastShadowReplayCompleted = false;
        // Record the caster ring (plus a one-cell margin) so the byte-budget sweep pins it. Shadow
        // draws deliberately never bump recency — without this pin, actively-shadowing up-sun cells
        // outside the camera cylinder would be the sweep's FIRST victims, and an evicted caster
        // cannot rebuild until the camera turns toward it (build admission is camera-strict).
        _shadowPinCylinder = new VisibilityCylinder(
            cylinder.Position, cylinder.Radius + WorldGridConstants.CellSize);
        if ((_spatialIndex is null || _spatialIndex.CellCount == 0) &&
            (_cells is null || _cells.Count == 0))
        {
            // No terrain exists to draw — an authoritative zero, not a failure.
            LastShadowReplayCompleted = true;
            return 0;
        }

        var cmd = _recorder.CommandList;
        if (!_ringBuffer.TryAllocate(
                _recorder.FrameIndex, PerFrameByteSize, out var perFrameAlloc, GpuRingBuffer12.CbAlignment) ||
            !_ringBuffer.TryAllocate(
                _recorder.FrameIndex, PerModeByteSize, out var perModeAlloc, GpuRingBuffer12.CbAlignment))
        {
            return 0; // the host disables this cleared cascade and retries without a lit coverage hole
        }
        unsafe
        {
            *(Matrix4x4*)perFrameAlloc.CpuPtr = lightViewProj;
            // b2 is read by the terrain VS (UV scale feeds an output the null-PS pass ignores,
            // but the register must still be validly bound — earlier passes rebind this slot).
            *(Vector4*)perModeAlloc.CpuPtr = new Vector4(0f, DiffuseUvScale, 0f, 0f);
        }

        cmd.SetPipelineState(_shadowDepthPso);
        cmd.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        EnsureSharedIndexBuffer(cmd);
        cmd.IASetIndexBuffer(_sharedIbv);
        cmd.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerFrameCbv, perFrameAlloc.GpuAddress);
        cmd.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerModeCbv, perModeAlloc.GpuAddress);

        var drawn = 0;
        foreach (var key in EnumerateCellKeysInCylinder(cylinder))
        {
            if (!_meshCache.TryPeek(key, out var entry))
            {
                continue;
            }

            if (LandQuadrants.AllHidden(entry.HiddenQuadrants))
            {
                continue; // the engine culls every quad node of this LAND, so none casts a shadow (Inferred)
            }

            // Slot 1 stays unbound: this PSO's zero-quad vertex shader declares no layer weights.
            // The cascades redraw the caster ring several times a frame, so the weights this pass
            // used to fetch and discard were the largest single piece of wasted IA bandwidth here.
            cmd.IASetVertexBuffers(0, entry.VertexView());
            TerrainDrawBindings12.BindCellGrid(cmd, entry);
            // No per-draw CB: b1 carries the PS's texture indices and this PSO has no PS — skipping
            // it saves one ring allocation per cell per cascade (the old streaming path's real ring
            // pressure) and keeps LastStats untouched.
            DrawVisibleQuadrants(cmd, entry);
            drawn++;
        }

        // The gather ran to completion; `drawn == 0` here means no RESIDENT cell intersected the
        // cylinder, which is an answer the host may cache.
        LastShadowReplayCompleted = true;
        return drawn;
    }

    /// <summary>
    ///     Water-reflection mirror render: draws the ALREADY-RESIDENT terrain cells in full color
    ///     with the mirrored view-projection and the winding-flipped PSO. Streaming-free like
    ///     <see cref="RenderShadowDepth" /> (never builds/uploads cells, never touches the frame
    ///     timestamp or <c>LastStats</c>, peeks the mesh cache without bumping recency) — missing
    ///     mirror content heals as the MAIN pass streams cells in. The caller has already bound the
    ///     reflection RTV/DSV and the mirror-pass b3 atmosphere CB (clip plane + mirrored shading
    ///     camera). Returns the resident cells drawn.
    /// </summary>
    public int RenderMirror(Matrix4x4 mirrorViewProj, VisibilityCylinder cylinder)
    {
        if ((_spatialIndex is null || _spatialIndex.CellCount == 0) &&
            (_cells is null || _cells.Count == 0))
        {
            return 0;
        }

        var cmd = _recorder.CommandList;
        if (!_ringBuffer.TryAllocate(
                _recorder.FrameIndex, PerFrameByteSize, out var perFrameAlloc, GpuRingBuffer12.CbAlignment) ||
            !_ringBuffer.TryAllocate(
                _recorder.FrameIndex, PerModeByteSize, out var perModeAlloc, GpuRingBuffer12.CbAlignment))
        {
            return 0; // soft-skip: the reflection keeps its sky content this frame
        }
        unsafe
        {
            *(Matrix4x4*)perFrameAlloc.CpuPtr = mirrorViewProj;
            // Same per-mode lanes as the main color pass: textures on, UV scale, vertex colors on,
            // FNV normals off (the mirror is a lighting-faithful but detail-light view).
            *(Vector4*)perModeAlloc.CpuPtr = new Vector4(1f, DiffuseUvScale, 1f, 0f);
        }

        cmd.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        EnsureSharedIndexBuffer(cmd);
        cmd.IASetIndexBuffer(_sharedIbv);
        cmd.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerFrameCbv, perFrameAlloc.GpuAddress);
        cmd.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerModeCbv, perModeAlloc.GpuAddress);

        var boundQuads = -1;
        var drawn = 0;
        foreach (var key in EnumerateCellKeysInCylinder(cylinder))
        {
            if (!_meshCache.TryPeek(key, out var entry))
            {
                continue;
            }

            if (LandQuadrants.AllHidden(entry.HiddenQuadrants))
            {
                continue; // nothing of this LAND is drawn, so nothing of it reflects (Inferred)
            }

            // Mirror PSOs are built alongside their colour twins, so a cell that has been drawn in
            // colour already has one; EnsureBlendPipelines covers the case where the mirror pass
            // reaches a cell first (a reflection can see terrain the camera cannot).
            if (boundQuads != entry.BlendQuadCount)
            {
                boundQuads = entry.BlendQuadCount;
                EnsureBlendPipelines(boundQuads);
                cmd.SetPipelineState(_mirrorPsoByQuads[Math.Clamp(
                    boundQuads, 1, TerrainVertexLayout.MaxBlendQuads)]!);
            }

            cmd.IASetVertexBuffers(0, entry.VertexView());
            cmd.IASetVertexBuffers(1, entry.BlendWeightView());
            TerrainDrawBindings12.BindCellGrid(cmd, entry);
            if (!DrawTexturedCell(cmd, entry)) break;
            drawn++;
        }

        return drawn;
    }

    /// <summary>Cell keys within the cylinder, via the spatial index when present (matching the
    /// gather in <see cref="RenderInternal" />) or the raw cell dictionary otherwise.</summary>
    private IEnumerable<(int gx, int gy)> EnumerateCellKeysInCylinder(VisibilityCylinder cylinder)
    {
        if (_spatialIndex is not null)
        {
            _spatialIndex.QueryCellsInRadius(
                cylinder.Position.X, -cylinder.Position.Y, cylinder.Radius, _candidateScratch);
            foreach (var candidate in _candidateScratch)
            {
                yield return candidate.Key;
            }
        }
        else
        {
            foreach (var key in _cells!.Keys)
            {
                if (cylinder.ContainsCell(key.gx, key.gy))
                {
                    yield return key;
                }
            }
        }
    }

    /// <summary>Reclaims drained terrain backing after existing frame retirement, even when terrain is hidden or empty.</summary>
    /// <exception cref="InvalidOperationException">Access is outside the creating render thread.</exception>
    /// <remarks>Pruning costs O(retained old caches); unchanged arena generations otherwise cost O(1).
    /// Changed generations scan arena slots. Failed native releases
    /// retain their owners and charges, log once per failure streak and retry without advancing the observed generation.</remarks>
    public void ReleaseRetiredGeometry()
    {
        VerifyAccess();
        if (_disposed)
        {
            return;
        }
        // Queue advancement updates each retained cache's actual charge. Never infer completion
        // merely from replacing the world or successfully transferring entries to the queue.
        _retiringMeshCaches.RemoveAll(static cache => cache.EstimatedBytes == 0);
        var generation = _terrainArena.ReclamationGeneration;
        if (!_arenaReleasePending && generation == _lastArenaSweepReclamationGeneration &&
            !_terrainArena.HasFailedStagingInitialization)
        {
            return;
        }

        try
        {
            _terrainArena.ReleaseEmptyBlocks();
            _lastArenaSweepReclamationGeneration = generation;
            _arenaReleasePending = false;
        }
        catch (Exception failure)
        {
            var firstFailure = !_arenaReleasePending;
            _arenaReleasePending = true;
            if (firstFailure)
            {
                Log.Warn("TerrainRenderer12: arena block releases remain pending: {0}", failure.Message);
            }
        }
    }

    private int RenderInternal(
        Matrix4x4 viewProj,
        VisibilityCylinder cylinder,
        bool colorPass,
        Vector3 renderOrigin,
        Func<int, int, bool>? exitMarginDrawnElsewhere = null)
    {
        ReleaseRetiredGeometry();
        MemoryAdmissionHeld = false;
        if (!_liveMemoryPolicy)
        {
            MemoryDemandComplete = false;
        }
        if ((_spatialIndex is null || _spatialIndex.CellCount == 0) &&
            (_cells is null || _cells.Count == 0))
        {
            LastStats.Reset();
            if (_liveMemoryPolicy && (_spatialIndex is not null || _cells is not null))
            {
                // A loaded empty terrain source is a complete empty demand, not a failed gather.
                MemoryDemandRadius = cylinder.Radius;
                MemoryDemandComplete = true;
            }
            return 0;
        }

        var started = StartTiming();
        LastStats.Reset();
        LastStats.TerrainDemandIncomplete = true;
        _textureResolver.ResetFrameStats();

        // Self-measured frame duration → this frame's time-based streaming scale. A back-to-back
        // second call in the same frame (depth prepass) measures ~0 and floors at 1.0 — allowances
        // never shrink below the 60fps calibration.
        // Driven from a SMOOTHED frame time so one hitch cannot license the burst that sustains it.
        var nowTimestamp = Stopwatch.GetTimestamp();
        if (_lastFrameTimestamp == 0)
        {
            _frameBudgetScale = 1.0;
        }
        else
        {
            _smoothedFrameSeconds = Core.Resources.StreamingFrameBudgetScaler.SmoothFrameSeconds(
                _smoothedFrameSeconds,
                Stopwatch.GetElapsedTime(_lastFrameTimestamp, nowTimestamp).TotalSeconds);
            _frameBudgetScale = Core.Resources.StreamingFrameBudgetScaler.Scale(_smoothedFrameSeconds);
        }

        _lastFrameTimestamp = nowTimestamp;

        var cmd = _recorder.CommandList;
        var frameIndex = _recorder.FrameIndex;
        // Main color/depth draw rejection only. A malformed matrix produces null and therefore
        // fails open for every cell; streaming admission below remains cylinder-driven.
        var drawFrustum = TerrainCellDrawCulling.CreateFrustum(viewProj, renderOrigin);
        LastStats.TerrainFrustumCullingActive = drawFrustum.HasValue;

        var segmentStarted = StartTiming();

        // Per-frame CB (b0) — viewProj. Soft-fail on ring exhaustion (dense whole-map frames):
        // skip the terrain pass this frame instead of throwing and killing the render loop.
        if (!_ringBuffer.TryAllocate(frameIndex, PerFrameByteSize, out var perFrameAlloc, GpuRingBuffer12.CbAlignment))
        {
            LastStats.CpuFrameMilliseconds = ElapsedMilliseconds(started);
            return 0;
        }
        unsafe { *(Matrix4x4*)perFrameAlloc.CpuPtr = viewProj; }

        // Per-mode CB (b2): x = show diffuse textures (1/0), y = diffuse UV scale (carried
        // per-frame rather than per-quadrant because every cell shares one scale), z = apply VCLR
        // tint (1/0), w = FNV terrain normals (1/0). Textures off + VCLR on gives a VCLR-only
        // debug view and leaves the geometric LAND normal untouched.
        if (!_ringBuffer.TryAllocate(frameIndex, PerModeByteSize, out var perModeAlloc, GpuRingBuffer12.CbAlignment))
        {
            LastStats.CpuFrameMilliseconds = ElapsedMilliseconds(started);
            return 0;
        }
        unsafe
        {
            *(Vector4*)perModeAlloc.CpuPtr = new Vector4(
                _showTextures ? 1f : 0f,
                DiffuseUvScale,
                _showVertexColors ? 1f : 0f,
                _textureResolver.LandscapeNormalMappingEnabled ? 1f : 0f);
        }

        // The depth-only pass runs one zero-quad PSO for every cell. The colour pass cannot: each
        // cell's PSO is chosen by its own blend-quad count, inside the draw loop below.
        if (!colorPass)
        {
            cmd.SetPipelineState(_depthOnlyPso);
        }

        cmd.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        EnsureSharedIndexBuffer(cmd);
        cmd.IASetIndexBuffer(_sharedIbv);
        cmd.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerFrameCbv, perFrameAlloc.GpuAddress);
        cmd.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerModeCbv, perModeAlloc.GpuAddress);
        GpuRootSignature12.SetGraphicsBindlessTables(cmd, _cbvSrvUavHeap.BindlessHeapStartGpu);

        LastStats.StateSetupMilliseconds = ElapsedMilliseconds(segmentStarted);
        segmentStarted = StartTiming();

        // Pass 1a — gather visible cells.
        _visibleScratch.Clear();
        _missingVisibleScratch.Clear();
        _missingVisibleKeys.Clear();
        var camX = cylinder.Position.X;
        var camY = cylinder.Position.Y;
        // Exit hysteresis: gather one extra cell ring beyond the streaming square, but cells in
        // that margin draw ONLY when already cached — new builds are admitted strictly inside the
        // un-margined radius. Without this, the draw set is recomputed from scratch each frame
        // with a strict boundary test while the far plane extends PAST the square, so any camera
        // motion away from a boundary cell popped that fully visible cell off screen in a single
        // frame (the "cell unloads while moving" report; the mesh stays cached throughout).
        var gatherRadius = cylinder.Radius + WorldGridConstants.CellSize;
        _retainCameraCell = (
            (int)MathF.Floor(camX / WorldGridConstants.CellSize),
            (int)MathF.Floor(camY / WorldGridConstants.CellSize));
        _retainRadiusCells = (int)MathF.Ceiling(cylinder.Radius / WorldGridConstants.CellSize) + 2;
        if (_spatialIndex is not null)
        {
            var half = WorldGridConstants.CellSize * 0.5f;
            _spatialIndex.QueryCellsInRadius(camX, -camY, gatherRadius, _candidateScratch);
            foreach (var candidate in _candidateScratch)
            {
                var center = candidate.CenterCanvas;
                // Same closest-point Chebyshev test as QueryCellsInRadius, at the strict radius.
                var closestX = Math.Clamp(camX, center.X - half, center.X + half);
                var closestY = Math.Clamp(-camY, center.Y - half, center.Y + half);
                var insideAdmit = MathF.Abs(camX - closestX) < cylinder.Radius &&
                                  MathF.Abs(-camY - closestY) < cylinder.Radius;
                if (!insideAdmit && !_meshCache.ContainsKey(candidate.Key))
                {
                    continue; // margin ring is draw-only: never admits new builds
                }
                if (!insideAdmit && exitMarginDrawnElsewhere is not null &&
                    exitMarginDrawnElsewhere(candidate.Key.gx, candidate.Key.gy))
                {
                    continue; // FO76-TERRLOD (S2, R2-M2): a resident distant-terrain patch draws this margin cell
                }
                var dx = camX - center.X;
                var dy = -camY - center.Y;
                _visibleScratch.Add(new VisibleCell(candidate.Key, candidate.Cell, dx * dx + dy * dy));
            }
        }
        else
        {
            var marginCylinder = new VisibilityCylinder(cylinder.Position, gatherRadius);
            foreach (var (key, cell) in _cells!)
            {
                var insideAdmit = cylinder.ContainsCell(key.gx, key.gy);
                if (!insideAdmit &&
                    !(marginCylinder.ContainsCell(key.gx, key.gy) && _meshCache.ContainsKey(key)))
                {
                    continue;
                }
                if (!insideAdmit && exitMarginDrawnElsewhere is not null &&
                    exitMarginDrawnElsewhere(key.gx, key.gy))
                {
                    continue; // FO76-TERRLOD (S2, R2-M2): a resident distant-terrain patch draws this margin cell
                }
                var cellCenterX = (key.gx + 0.5f) * WorldGridConstants.CellSize;
                var cellCenterY = (key.gy + 0.5f) * WorldGridConstants.CellSize;
                var dx = camX - cellCenterX;
                var dy = camY - cellCenterY;
                _visibleScratch.Add(new VisibleCell(key, cell, dx * dx + dy * dy));
            }
        }

        if (_liveMemoryPolicy)
        {
            // Soft exits above this point did not gather the current retain/shadow demand.
            MemoryDemandRadius = cylinder.Radius;
            MemoryDemandComplete = true;
        }
        LastStats.VisibleCandidates = _visibleScratch.Count;
        LastStats.VisibleGatherMilliseconds = ElapsedMilliseconds(segmentStarted);

        // Enforce the planned byte budget now that this frame's retain state is fresh. Runs BEFORE
        // this frame's builds, so residency can exceed the plan by at most one frame of uploads —
        // well inside the LRU cascade's 1.25× backstop headroom.
        EnforceCellByteBudget();

        segmentStarted = StartTiming();
        foreach (var vc in _visibleScratch)
        {
            if (_meshCache.ContainsKey(vc.Key) || _knownUnusableCells.Contains(vc.Key))
            {
                continue;
            }

            _missingVisibleScratch.Add(vc);
            _missingVisibleKeys.Add(vc.Key);
        }

        // Count the admitted demand, not this frame's upload activity. A quiet frame between CPU
        // build completions is still pending. Keep this pre-upload count through the pass: uploads
        // can evict another demanded cell, and the next gather must confirm residency before the
        // scene may settle. Terminal-unusable cells were excluded above; stale-world workers and
        // retained work outside this pass's demand cannot affect the count.
        LastStats.TerrainCellsPending = _missingVisibleScratch.Count;

        if (_missingVisibleScratch.Count > 1)
        {
            _missingVisibleScratch.Sort(ByDistanceAscending);
        }
        LastStats.VisibleSortMilliseconds = ElapsedMilliseconds(segmentStarted);

        // Pass 1b — drain ready async builds + draw. Missing cells whose CPU build is ready get
        // their GPU buffers created here (render thread); the rest are enqueued for background
        // build. Only missing cells are distance-sorted so the upload budget is spent nearest-first.
        segmentStarted = StartTiming();
        _frameBuildStarts = 0;
        PruneCompletedBuildTasks();
        var throttled = StreamingThrottled;
        var uploadBudget = throttled ? MaxNewUploadsPerFrame : UnthrottledMaxNewUploadsPerPass;
        // Wall-clock build/upload slice, scaled by the measured frame duration (see
        // _frameBudgetScale): a fixed 3ms inside a 100ms whole-map frame was a 3% duty cycle,
        // throttling the fill hardest exactly when the frame is busiest.
        var uploadTimeBudget = new FrameTimeBudget(MaxMeshBuildMillisecondsPerFrame * _frameBudgetScale);
        // Last blend-quad width bound on this pass, so a run of same-width cells (the normal case —
        // neighbouring cells paint the same land textures) costs one SetPipelineState, not one each.
        var boundQuads = -1;
        var drawn = 0;
        if (_missingVisibleScratch.Count > 0)
        {
            foreach (var vc in _missingVisibleScratch)
            {
                // Stop building new cells once the per-frame time budget is spent. uploadBudget
                // is captured by TryDrawVisibleCell, so zeroing it makes GetOrUploadMesh skip the
                // build for the remaining misses; already-cached cells (the second loop) still draw.
                if (throttled && uploadBudget > 0 && uploadTimeBudget.IsExpired)
                {
                    uploadBudget = 0;
                }
                TryDrawVisibleCell(vc);
            }

            foreach (var vc in _visibleScratch)
            {
                if (!_missingVisibleKeys.Contains(vc.Key))
                {
                    TryDrawVisibleCell(vc);
                }
            }
        }
        else
        {
            foreach (var vc in _visibleScratch)
            {
                TryDrawVisibleCell(vc);
            }
        }

        // Kick off background builds for cells enqueued this frame (nearest-first via the
        // distance-sorted missing loop), then drop any completed results for cells that have
        // since left view so _buildResults stays bounded. Both read _missingVisibleKeys, so they
        // must run before it is cleared.
        StartQueuedBuilds();
        PruneInvisibleBuildResults();

        _missingVisibleKeys.Clear();
        LastStats.DrawLoopMilliseconds = ElapsedMilliseconds(segmentStarted);

        LastStats.TerrainDraws = drawn;
        LastStats.TextureCacheMisses = _textureResolver.FrameCacheMisses;
        LastStats.TextureCompressedUploads = _textureResolver.FrameCompressedTextureUploads;
        LastStats.TextureRgbaFallbackUploads = _textureResolver.FrameRgbaTextureUploads;
        LastStats.TextureQueuedResolves = _textureResolver.FrameQueuedTextureResolves;
        LastStats.TextureActiveResolves = _textureResolver.FrameActiveTextureResolves;
        LastStats.TexturePendingResolves = _textureResolver.PendingTextureResolves;
        LastStats.TexturePendingUploads = _textureResolver.PendingTextureUploads;
        LastStats.TerrainDemandIncomplete = false;
        LastStats.CpuFrameMilliseconds = ElapsedMilliseconds(started);
        return drawn;

        void TryDrawVisibleCell(VisibleCell vc)
        {
            var entry = GetOrUploadMesh(vc.Key, vc.Cell, ref uploadBudget);
            if (entry is null) return;

            // Built and resident like any cell (the engine loads its LAND and builds its collision), but the
            // engine culls every quad node of it, so nothing is drawn.
            if (LandQuadrants.AllHidden(entry.HiddenQuadrants)) return;

            if (_liveMemoryPolicy && _liveGrowthByteCeiling is not null && !MemoryAdmissionHeld)
            {
                MemoryAdmissionHeld = entry.HasLiveTextureAdmissionHold(_textureResolver, _showTextures);
            }

            // Deliberately AFTER GetOrUploadMesh: every cylinder-admitted cell keeps exactly the
            // same build/upload/cache-recency behavior. This rejects only the main color/depth draw;
            // RenderShadowDepth and RenderMirror retain their own cylinder semantics.
            if (!TerrainCellDrawCulling.ShouldDraw(drawFrustum, entry.Grid, entry.HeightBounds))
            {
                LastStats.TerrainFrustumRejected++;
                return;
            }

            // Slot 0 = TerrainVertex; slot 1 = per-cell blend weights for the engine-accurate
            // weighted sum. Vortice doesn't expose a 2-buffer IASetVertexBuffers overload directly;
            // the per-slot calls below are cheap and stay readable. The depth-only pass reads no
            // weights at all, so it binds neither slot 1 nor a per-width PSO.
            if (colorPass && boundQuads != entry.BlendQuadCount)
            {
                boundQuads = entry.BlendQuadCount;
                cmd.SetPipelineState(EnsureBlendPipelines(boundQuads));
            }

            cmd.IASetVertexBuffers(0, entry.VertexView());
            if (colorPass)
            {
                cmd.IASetVertexBuffers(1, entry.BlendWeightView());
            }

            TerrainDrawBindings12.BindCellGrid(cmd, entry);

            var cellDrawStarted = StartTiming();
            if (colorPass)
                DrawCell(cmd, entry);
            else
            {
                DrawVisibleQuadrants(cmd, entry);
                LastStats.TerrainQuadrantDraws++;
            }
            LastStats.QuadrantDrawMilliseconds += ElapsedMilliseconds(cellDrawStarted);
            drawn++;
        }
    }

    private void EnsureSharedIndexBuffer(ID3D12GraphicsCommandList cmd)
    {
        if (_sharedIndexBuffer is not null)
        {
            return;
        }

        _sharedIndexBuffer = GpuMeshBufferFactory12.CreateDefaultBuffer(
            _gpu,
            cmd,
            _deletionQueue,
            _sharedIndexData,
            ResourceStates.IndexBuffer);
        _sharedIbv = GpuMeshBufferFactory12.IndexBufferViewOf(_sharedIndexBuffer);
        // One per worldspace (replaced on grid-size change); small but device-local and previously
        // uncounted like every other fixed allocation.
        _sharedIndexFootprint?.Dispose();
        _sharedIndexFootprint = Gpu.D3D12.GpuFixedFootprintTracker12.LocalInstance.Add(
            "terrain-shared-ib",
            Gpu.GpuResourceFootprint.CommittedBufferBytes((long)_sharedIndexBuffer.Description.Width));
    }

    /// <summary>
    ///     Engine-accurate per-cell draw: binds the cell's diffuse and FNV normal bindless indices
    ///     (resolved once at mesh-build time via <see cref="CellTerrainTextureSet" />) and draws the cell's
    ///     visible quadrants (<see cref="DrawVisibleQuadrants" />): one DrawIndexedInstanced over the full
    ///     mesh when none is hidden. The per-vertex blend weights
    ///     bound at vertex slot 1 carry all per-cell variation, so the prior 4-quadrant
    ///     sub-draws + per-quadrant constant buffer are gone.
    /// </summary>
    private void DrawCell(ID3D12GraphicsCommandList cmd, CachedCellMesh12 entry)
    {
        if (DrawTexturedCell(cmd, entry))
            LastStats.TerrainQuadrantDraws++; // completion statistic is per visible cell
        else
            LastStats.TerrainDrawsTruncated++;
    }

    private bool DrawTexturedCell(ID3D12GraphicsCommandList cmd, CachedCellMesh12 entry) =>
        DrawMaterials(cmd, _ringBuffer, _recorder.FrameIndex, _indexCount, entry.HiddenQuadrants, entry.Materials);

    internal static unsafe bool DrawMaterials(ID3D12GraphicsCommandList cmd, GpuRingBuffer12 ring,
        int frameIndex, int indexCount, byte hiddenQuadrants, TerrainMaterial12[] materials)
    {
        // Reserve every binding up front so a full ring cannot leave half a cell in the frame.
        var size = (uint)(materials.Length - 1) * GpuRingBuffer12.CbAlignment + PerDrawByteSize;
        if (!ring.TryAllocate(frameIndex, size, out var perDrawAlloc, GpuRingBuffer12.CbAlignment))
            return false;

        for (var binding = 0; binding < materials.Length; binding++)
        {
            if (materials.Length == 4 && LandQuadrants.IsHidden(hiddenQuadrants, binding)) continue;
            var material = materials[binding];
            var textureIndices = material.Indices;
            // Cold ATI2/BC5 entries can change decode mode while their bindless indices stay stable.
            textureIndices.NormalDecodeMetadata[0] = TerrainDrawBindings12.BuildNormalBc5Mask(material.NormalTextureEntries);
            textureIndices.NormalDecodeMetadata[1] = TerrainDrawBindings12.BuildNormalBc5SignedMask(material.NormalTextureEntries);
            var offset = (uint)binding * GpuRingBuffer12.CbAlignment;
            *(TerrainTextureIndices*)((byte*)perDrawAlloc.CpuPtr + offset) = textureIndices;
            cmd.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerDrawCbv, perDrawAlloc.GpuAddress + offset);

            if (materials.Length == 1)
                DrawVisibleQuadrants(cmd, indexCount, hiddenQuadrants);
            else
            {
                var count = (uint)(indexCount / 4);
                cmd.DrawIndexedInstanced(count, 1, (uint)binding * count, 0, 0);
            }
        }
        return true;
    }

    /// <summary>
    ///     Draws <paramref name="entry" />'s visible LAND quadrants. The shared index buffer holds the four
    ///     quadrants as contiguous ranges in quadrant order (TerrainMeshBuilder), so a hidden quadrant
    ///     (<see cref="CachedCellMesh12.HiddenQuadrants" />) is a gap in the drawn ranges, as the engine culls
    ///     that quad's node: one call for a cell with nothing hidden, at most two otherwise.
    /// </summary>
    private void DrawVisibleQuadrants(ID3D12GraphicsCommandList cmd, CachedCellMesh12 entry) =>
        DrawVisibleQuadrants(cmd, _indexCount, entry.HiddenQuadrants);

    private static void DrawVisibleQuadrants(ID3D12GraphicsCommandList cmd, int indexCount, byte hiddenQuadrants)
    {
        var ranges = LandQuadrants.VisibleIndexRanges(
            hiddenQuadrants, indexCount, out var first, out var second);
        if (ranges > 0)
        {
            cmd.DrawIndexedInstanced((uint)first.Count, 1, (uint)first.Start, 0, 0);
        }

        if (ranges > 1)
        {
            cmd.DrawIndexedInstanced((uint)second.Count, 1, (uint)second.Start, 0, 0);
        }
    }

    private CachedCellMesh12? GetOrUploadMesh((int gx, int gy) key, CellRecord cell, ref int uploadBudget)
    {
        if (_meshCache.TryGet(key, out var existing)) return existing;
        if (_knownUnusableCells.Contains(key)) return null;

        // No WorldRenderCache (tests / standalone) → keep the simple synchronous build. The async
        // path needs the cache both for the warm texture-set lookups and as the thread-safe
        // dependency the background build tasks read.
        if (_renderCache is null)
        {
            if (uploadBudget <= 0) return null;
            var builtSync = TryBuildAndCacheSync(key, cell);
            if (builtSync is null) return null;
            uploadBudget--;
            LastStats.NewUploads++;
            unchecked { ContentVersion++; } // new resident cell → sun shadow map re-renders
            return builtSync;
        }

        // Background build ready? Peek (don't remove) so a budget-deferred result survives to the
        // next frame instead of being discarded.
        if (TryPeekBuildResult(key, out var cpu))
        {
            if (cpu.Unusable)
            {
                RemoveBuildResult(key);
                _queuedOrBuilding.Remove(key);
                MarkCellBuildFailure(key);
                return null;
            }
            if (uploadBudget <= 0) return null; // keep the result; upload on a later frame

            var entry = UploadBuiltCell(key, cpu);
            // Pending GPU retirement is backpressure, not a corrupt cell. Retain the completed
            // CPU build and its queue identity until a later frame can admit the upload.
            if (entry is null) return null;
            RemoveBuildResult(key);
            _queuedOrBuilding.Remove(key);
            uploadBudget--;
            LastStats.NewUploads++;
            unchecked { ContentVersion++; } // new resident cell → sun shadow map re-renders
            return entry;
        }

        // Not built yet — make sure it's queued for a background build.
        EnqueueBuild(key);
        return null;
    }

    private void EnqueueBuild((int gx, int gy) key)
    {
        if (_queuedOrBuilding.Contains(key)) return;
        _buildQueue.Enqueue(key);
        _queuedOrBuilding.Add(key);
    }

    /// <summary>Counts a failed build/upload; the cell is blacklisted for the worldspace session
    /// only after <see cref="MaxCellBuildFailures" /> attempts, so a transient BSA/IO exception
    /// gets retried on a later frame instead of permanently holing the cell.</summary>
    private void MarkCellBuildFailure((int gx, int gy) key)
    {
        var failures = _cellBuildFailures.GetValueOrDefault(key) + 1;
        _cellBuildFailures[key] = failures;
        if (failures >= MaxCellBuildFailures)
        {
            _knownUnusableCells.Add(key);
        }
    }

    private bool WithinRetainMargin((int gx, int gy) key) =>
        ChebyshevFromCamera(key) <= _retainRadiusCells;

    private int ChebyshevFromCamera((int gx, int gy) key) =>
        Math.Max(Math.Abs(key.gx - _retainCameraCell.gx), Math.Abs(key.gy - _retainCameraCell.gy));

    /// <summary>
    ///     True when <paramref name="key" /> is inside the most recent shadow replay's caster ring.
    ///     Those cells cast into the published cascades but are read via <c>TryPeek</c> (no recency
    ///     bump by design — shadow reads of far cells must not push the camera's own cells toward
    ///     eviction), so LRU order alone would rank an actively-shadowing caster as coldest.
    /// </summary>
    private bool WithinShadowPin((int gx, int gy) key) =>
        TerrainCellResidencyPolicy.IsShadowPinned(_shadowPinCylinder, key.gx, key.gy);

    /// <summary>
    ///     Evicts resident cells FARTHEST-FIRST until the planned byte budget is met, never touching
    ///     a cell inside the retain ring or the shadow-caster ring.
    ///     <para>
    ///         Distance rather than LRU because recency is only a proxy for "will be needed again",
    ///         and it fails on the most ordinary motion there is: face one way for a while, then turn
    ///         around — the cells you are about to look at are precisely the LRU tail. Chebyshev
    ///         distance from the camera cell is the actual predictor for terrain.
    ///     </para>
    ///     <para>
    ///         Falling short of the target is a legitimate outcome: if everything left is pinned, the
    ///         visible world is simply larger than the budget, and under a no-LOD policy the answer
    ///         is to run over budget (logged once per worldspace) rather than punch a hole in what
    ///         the camera can see.
    ///     </para>
    /// </summary>
    private void EnforceCellByteBudget()
    {
        if (_cellByteBudget <= 0 || _meshCache.ResidentBytes <= _cellByteBudget)
        {
            return;
        }

        _evictScratch.Clear();
        foreach (var key in _meshCache.SnapshotKeys())
        {
            if (WithinRetainMargin(key) || WithinShadowPin(key))
            {
                continue; // pinned: visible, or casting into the published cascades
            }

            _evictScratch.Add((key, ChebyshevFromCamera(key)));
        }

        if (_evictScratch.Count == 0)
        {
            WarnBudgetUnreachable();
            return;
        }

        _evictScratch.Sort(static (a, b) => b.Distance.CompareTo(a.Distance)); // farthest first
        var evicted = 0;
        _suppressEvictionContentBump = true;
        try
        {
            foreach (var (key, _) in _evictScratch)
            {
                if (_meshCache.ResidentBytes <= _cellByteBudget)
                {
                    break;
                }

                _meshCache.Evict(key);
                evicted++;
            }
        }
        finally
        {
            _suppressEvictionContentBump = false;
        }

        if (evicted > 0)
        {
            // ONE bump for the whole burst: the published cascades need re-rendering once, and a
            // per-cell bump would ladder the throttled shadow re-render into a storm.
            unchecked { ContentVersion++; }
            LastStats.CellsEvictedForBudget += evicted;
        }

        if (_meshCache.ResidentBytes > _cellByteBudget)
        {
            WarnBudgetUnreachable();
        }
    }

    /// <summary>Retires cells outside the completed live retain/shadow demand after a pressure-driven radius change.</summary>
    public void RetireInactiveMemoryDemand()
    {
        if (!MemoryDemandComplete)
        {
            return;
        }
        _evictScratch.Clear();
        foreach (var key in _meshCache.SnapshotKeys())
        {
            if (CanEvictForLiveAdmission(key))
            {
                _evictScratch.Add((key, ChebyshevFromCamera(key)));
            }
        }
        _evictScratch.Sort(static (a, b) => b.Distance.CompareTo(a.Distance));
        _suppressEvictionContentBump = true;
        try
        {
            foreach (var (key, _) in _evictScratch)
            {
                _meshCache.Evict(key);
            }
        }
        finally
        {
            _suppressEvictionContentBump = false;
        }
        if (_evictScratch.Count > 0)
        {
            unchecked { ContentVersion++; }
        }
    }

    /// <summary>Preserves exact/capture admission and adds complete live retain/shadow protection.</summary>
    /// <param name="key">World-generation cell identity.</param>
    /// <param name="bytes">Exact aligned range charge.</param>
    /// <param name="entry">The ownership candidate on success, null while admission is blocked.</param>
    /// <returns>Whether the hard ceiling and actual retirement allow the complete cell.</returns>
    private bool TryReserveCell((int gx, int gy) key, long bytes,
        [NotNullWhen(true)] out ResourceResidencyEntry<(int gx, int gy), GpuTerrainCellResources12>? entry)
    {
        if (!_liveMemoryPolicy)
        {
            return _meshCache.TryReserve(key, bytes, out entry);
        }
        var admitted = _meshCache.TryReserve(key, bytes, out entry,
            _liveCanEvict ??= CanEvictForLiveAdmission,
            _liveCompareVictims ??= CompareLiveAdmissionVictims,
            _liveAdmissionGeneration, _liveGrowthByteCeiling);
        MemoryBudgetUnreachable |= _meshCache.LastLiveAdmissionBudgetUnreachable;
        MemoryAdmissionHeld |= !admitted && _liveGrowthByteCeiling is { } ceiling &&
                               bytes > ceiling - _meshCache.EstimatedBytes;
        return admitted;
    }

    /// <summary>Protects every retained cell and every caster needed by the currently published shadows.</summary>
    /// <param name="key">Candidate resident cell.</param>
    /// <returns>True only for a cell outside both active pins.</returns>
    private bool CanEvictForLiveAdmission((int gx, int gy) key) =>
        !WithinRetainMargin(key) && !WithinShadowPin(key);

    /// <summary>Orders safe terrain victims farthest-first, then by coordinates for stable ties.</summary>
    /// <param name="left">First safe cell.</param>
    /// <param name="right">Second safe cell.</param>
    /// <returns>The farthest-first comparison.</returns>
    private int CompareLiveAdmissionVictims((int gx, int gy) left, (int gx, int gy) right)
    {
        var distance = ChebyshevFromCamera(right).CompareTo(ChebyshevFromCamera(left));
        if (distance != 0)
        {
            return distance;
        }
        var x = left.gx.CompareTo(right.gx);
        return x != 0 ? x : left.gy.CompareTo(right.gy);
    }

    private void WarnBudgetUnreachable()
    {
        if (_liveMemoryPolicy)
        {
            MemoryBudgetUnreachable = true;
        }
        if (_budgetUnreachableWarned)
        {
            return;
        }

        _budgetUnreachableWarned = true;
        Log.Info(
            "TerrainRenderer12: visible terrain ({0:N0} MB resident) exceeds the {1:N0} MB budget — " +
            "every remaining cell is inside the retain or shadow-caster ring. Running over budget " +
            "rather than evicting visible terrain.",
            _meshCache.ResidentBytes / (1024 * 1024), _cellByteBudget / (1024 * 1024));
    }

    private void StartQueuedBuilds()
    {
        if (!StreamingThrottled)
        {
            StartChainedBuilds();
            return;
        }

        while (_frameBuildStarts < EffectiveMaxBuildStartsPerFrame &&
               Volatile.Read(ref _activeBuildTasks) < EffectiveMaxConcurrentBuildTasks &&
               _buildQueue.Count > 0)
        {
            var key = _buildQueue.Dequeue();
            if (!TryTakeQueuedBuild(key, out var cell))
            {
                continue;
            }

            StartBuildTask(key, cell);
            _frameBuildStarts++;
        }
    }

    /// <summary>
    ///     Unthrottled passes (the top-down overlay, rendered on demand with no frame rate to keep) hand the whole queue to
    ///     the workers: a worker that finishes a cell takes the next one itself instead of idling until the next pass
    ///     starts it. Started one cell per worker per pass, the ground of a whole-map overlay arrived fifteen cells a pass
    ///     (WastelandNV: 256 cells over 18 passes, about 6 seconds).
    /// </summary>
    private void StartChainedBuilds()
    {
        var idleWorkers = EffectiveMaxConcurrentBuildTasks - Volatile.Read(ref _activeBuildTasks);
        if (idleWorkers <= 0 || _buildQueue.Count == 0)
        {
            return;
        }

        var work = new ConcurrentQueue<((int gx, int gy) Key, CellRecord Cell)>();
        while (_buildQueue.Count > 0)
        {
            var key = _buildQueue.Dequeue();
            if (TryTakeQueuedBuild(key, out var cell))
            {
                work.Enqueue((key, cell));
            }
        }

        var workers = Math.Min(idleWorkers, work.Count);
        for (var i = 0; i < workers; i++)
        {
            StartBuildWorker(work);
        }
        _frameBuildStarts += work.Count;
    }

    /// <summary>
    ///     Drops a stale queue entry: the cell got cached or unusable some other way, was already dequeued, or has
    ///     scrolled well out of view since it was enqueued (a prior frame). The retain margin keeps entries that merely
    ///     oscillated across the streaming-square boundary for a frame under fast movement: dropping those forced full
    ///     rebuilds exactly when build throughput was scarcest.
    /// </summary>
    private bool TryTakeQueuedBuild((int gx, int gy) key, [MaybeNullWhen(false)] out CellRecord cell)
    {
        cell = null;
        if (!_queuedOrBuilding.Contains(key) ||
            _meshCache.ContainsKey(key) ||
            _knownUnusableCells.Contains(key) ||
            (!_missingVisibleKeys.Contains(key) && !WithinRetainMargin(key)) ||
            _cells is null || !_cells.TryGetValue(key, out cell))
        {
            _queuedOrBuilding.Remove(key);
            cell = null;
            return false;
        }

        return true;
    }

    private void StartBuildTask((int gx, int gy) key, CellRecord cell)
    {
        var context = CaptureBuildContext();
        Interlocked.Increment(ref _activeBuildTasks);
        var task = Task.Run(() =>
        {
            try
            {
                BuildAndStoreCell(key, cell, context);
            }
            finally
            {
                Interlocked.Decrement(ref _activeBuildTasks);
            }
        });

        _buildTasks.Add(task);
    }

    private void StartBuildWorker(ConcurrentQueue<((int gx, int gy) Key, CellRecord Cell)> work)
    {
        var context = CaptureBuildContext();
        Interlocked.Increment(ref _activeBuildTasks);
        var task = Task.Run(() =>
        {
            try
            {
                // A worldspace switch or disposal ends the chain; the cells left in it are dropped with their world.
                while (!Volatile.Read(ref _disposed) && CurrentLoadGeneration() == context.Generation &&
                       work.TryDequeue(out var item))
                {
                    BuildAndStoreCell(item.Key, item.Cell, context);
                }
            }
            finally
            {
                Interlocked.Decrement(ref _activeBuildTasks);
            }
        });

        _buildTasks.Add(task);
    }

    /// <summary>
    ///     Snapshots the worldspace-scoped dependencies so a concurrent LoadData can't swap them out from under a running
    ///     task; the generation tag makes the result a no-op if it does.
    /// </summary>
    private TerrainCellBuildContext CaptureBuildContext()
        => new(_cells, _renderCache, _gridSize, _triangleTopology, CurrentLoadGeneration());

    private int CurrentLoadGeneration()
    {
        lock (_buildResultsLock)
        {
            return _loadGeneration;
        }
    }

    private void BuildAndStoreCell((int gx, int gy) key, CellRecord cell, TerrainCellBuildContext context)
    {
        try
        {
            var built = TerrainCellCpuBuilder.BuildCellCpu(
                key, cell, context.Cells, context.RenderCache, context.GridSize, context.Topology, context.Generation);
            if (!built.Unusable)
            {
                // Warm the bytecode for this cell's blend width here, off the render thread. The
                // render thread then only has to create the pipeline object when the cell
                // uploads, instead of running FXC inside a frame.
                TerrainPipelineFactory12.PrecompileBlendPermutation(built.BlendQuadCount);
            }

            StoreBuildResult(key, built);
        }
        catch (Exception ex)
        {
            Log.Warn("TerrainRenderer12: cell build failed for {0},{1}: {2}", key.gx, key.gy, ex.Message);
            StoreBuildResult(key, BuiltCellCpuData.Failed(context.Generation));
        }
    }

    private void StoreBuildResult((int gx, int gy) key, BuiltCellCpuData data)
    {
        lock (_buildResultsLock)
        {
            if (data.Generation != _loadGeneration) return; // result built against a prior worldspace — drop
            _buildResults[key] = data;
        }
    }

    private bool TryPeekBuildResult((int gx, int gy) key, [MaybeNullWhen(false)] out BuiltCellCpuData data)
    {
        lock (_buildResultsLock)
        {
            return _buildResults.TryGetValue(key, out data);
        }
    }

    private void RemoveBuildResult((int gx, int gy) key)
    {
        lock (_buildResultsLock)
        {
            _buildResults.Remove(key);
        }
        _memoryDenials.Remove(key);
    }

    private void PruneCompletedBuildTasks()
    {
        _buildTasks.PruneCompleted();
    }

    /// <summary>
    ///     Drop completed CPU builds for cells no longer visible-missing this frame so a fast
    ///     flythrough can't accumulate built-but-never-uploaded results. Budget-deferred cells stay
    ///     in <see cref="_missingVisibleKeys" /> and are preserved; they upload on a later frame.
    /// </summary>
    private void PruneInvisibleBuildResults()
    {
        _pruneScratch.Clear();
        foreach (var key in _memoryDenials.Keys)
        {
            if (!_missingVisibleKeys.Contains(key) && !WithinRetainMargin(key))
            {
                _pruneScratch.Add(key);
            }
        }
        foreach (var key in _pruneScratch)
        {
            _memoryDenials.Remove(key);
        }
        lock (_buildResultsLock)
        {
            if (_buildResults.Count == 0) return;
            _pruneScratch.Clear();
            foreach (var k in _buildResults.Keys)
            {
                // Retain completed builds within the margin band of the camera: a one-frame
                // boundary exit under fast/diagonal movement must not discard a finished CPU
                // build (memory stays bounded by the margin band).
                if (!_missingVisibleKeys.Contains(k) && !WithinRetainMargin(k))
                {
                    _pruneScratch.Add(k);
                }
            }
            foreach (var k in _pruneScratch)
            {
                _buildResults.Remove(k);
                _queuedOrBuilding.Remove(k);
            }
        }
    }

    /// <summary>
    ///     Uploads a completed CPU cell into one retained arena range and resolves texture descriptors
    ///     on the rendering thread. Actual command submission publishes the prepared cache entry.
    /// </summary>
    /// <param name="key">Cell identity in the current world.</param>
    /// <param name="cpu">Completed vertices, weights and texture interpretation.</param>
    /// <returns>Prepared draw metadata, or null while pending releases prevent admission.</returns>
    private CachedCellMesh12? UploadBuiltCell((int gx, int gy) key, BuiltCellCpuData cpu)
    {
        var started = StartTiming();
        var success = false;
        ResourceResidencyEntry<(int gx, int gy), GpuTerrainCellResources12>? candidate = null;
        try
        {
            // Before the arena range exists, so a PSO failure cannot strand an allocation — and
            // because a cell must never enter the cache without the pipeline its width needs.
            var vertexBytes = checked(cpu.Vertices!.Length * TerrainVertex.SizeInBytes);
            var blendBytes = checked(cpu.BlendWeights!.Length * sizeof(ushort));
            if (!CanPrepareGeometry(key, cpu, vertexBytes, blendBytes))
            {
                return null;
            }
            EnsureBlendPipelines(cpu.BlendQuadCount);
            var bytes = GpuResourceFootprint.ArenaSubAllocationBytes(vertexBytes, blendBytes);
            if (!TryReserveCell(key, bytes, out candidate)) return null;
            var geometry = candidate.Resource.AcquireGeometry(retain => _terrainArena.Upload(
                _recorder.CommandList,
                _deletionQueue,
                MemoryMarshal.AsBytes<TerrainVertex>(cpu.Vertices!),
                MemoryMarshal.AsBytes<ushort>(cpu.BlendWeights!),
                debugTag: null, retainAllocation: retain));

            var materials = TerrainDrawBindings12.ResolveMaterials(_textureResolver, cpu.TextureSet);

            var entry = new CachedCellMesh12
            {
                Geometry = geometry,
                Grid = cpu.Grid,
                HeightBounds = cpu.HeightBounds,
                BlendQuadCount = cpu.BlendQuadCount,
                Materials = materials,
                HiddenQuadrants = cpu.HiddenQuadrants,
            };
            _meshCache.Complete(candidate, entry);
            success = true;
            return entry;
        }
        catch (GpuGeometryMemoryHeldException)
        {
            MemoryAdmissionHeld |= _liveMemoryPolicy;
            if (candidate is not null)
            {
                _meshCache.Abort(candidate);
            }
            return null;
        }
        catch
        {
            if (candidate is not null) _meshCache.Abort(candidate);
            throw;
        }
        finally
        {
            var elapsed = ElapsedMilliseconds(started);
            LastStats.MeshBuildUploadMilliseconds += elapsed;
            if (RendererProfilerTrace.IsEnabled)
            {
                RendererProfilerTrace.Event("resource-event", new Dictionary<string, object?>
                {
                    ["resource"] = "terrain-mesh",
                    ["phase"] = "upload",
                    ["source"] = "async-built-cell",
                    ["gridX"] = key.gx,
                    ["gridY"] = key.gy,
                    ["elapsedMs"] = elapsed,
                    ["success"] = success
                });
            }
        }
    }

    /// <summary>
    ///     Synchronous build retained for the no-WorldRenderCache case (tests / standalone). Uses
    ///     the shared single-threaded scratch arrays; never runs concurrently with a build task.
    /// </summary>
    private CachedCellMesh12? TryBuildAndCacheSync((int gx, int gy) key, CellRecord cell)
    {
        if (_memoryDenials.TryGetValue(key, out var denial) &&
            denial.IsCurrent(cell, _terrainArena.MemoryAdmissionStamp))
        {
            MemoryAdmissionHeld |= _liveMemoryPolicy;
            return null;
        }
        var started = StartTiming();
        var success = false;
        ResourceResidencyEntry<(int gx, int gy), GpuTerrainCellResources12>? candidate = null;
        try
        {
            if (!TerrainMeshBuilder.TryBuildVertices(cell, _vertexScratch, _renderCache, _triangleTopology, out var grid))
            {
                _knownUnusableCells.Add(key);
                return null;
            }

            var textureSet = _renderCache is not null
                ? _renderCache.GetOrBuildTerrainTextureSet(cell,
                    () => TerrainCellCpuBuilder.BuildCellTextureSet(key, cell, _cells, _gridSize, _triangleTopology))
                : TerrainCellCpuBuilder.BuildCellTextureSet(key, cell, _cells, _gridSize, _triangleTopology);
            // The scratch array is sized for the widest cell; this cell uploads only the prefix its
            // own quad count occupies, so the tail from a previously-built wider cell is not sent.
            var blendQuadCount = TerrainBlendWeightPacking.QuadCountFor(textureSet?.ActiveSlotCount ?? 0);
            var blendUshorts = _vertexScratch.Length * blendQuadCount * TerrainBlendWeightPacking.SlotsPerQuad;
            var vertexBytes = checked(_vertexScratch.Length * TerrainVertex.SizeInBytes);
            var blendBytes = checked(blendUshorts * sizeof(ushort));
            if (!CanPrepareGeometry(key, cell, vertexBytes, blendBytes))
            {
                return null;
            }
            TerrainCellCpuBuilder.PopulateBlendWeights(textureSet, _blendWeightScratch, _gridSize, blendQuadCount);
            EnsureBlendPipelines(blendQuadCount);
            // One arena range for both streams — so the blend weights must be populated BEFORE the
            // upload (the old code created the vertex buffer first, then built the weights).
            var bytes = GpuResourceFootprint.ArenaSubAllocationBytes(vertexBytes, blendBytes);
            if (!TryReserveCell(key, bytes, out candidate)) return null;
            var geometry = candidate.Resource.AcquireGeometry(retain => _terrainArena.Upload(
                _recorder.CommandList,
                _deletionQueue,
                MemoryMarshal.AsBytes<TerrainVertex>(_vertexScratch),
                MemoryMarshal.AsBytes<ushort>(_blendWeightScratch.AsSpan(0, blendUshorts)),
                debugTag: null, retainAllocation: retain));

            var materials = TerrainDrawBindings12.ResolveMaterials(_textureResolver, textureSet);
            var heightBounds = TerrainCellHeightBounds.FromVertices(_vertexScratch);

            var entry = new CachedCellMesh12
            {
                Geometry = geometry,
                Grid = grid,
                HeightBounds = heightBounds,
                BlendQuadCount = blendQuadCount,
                Materials = materials,
                HiddenQuadrants = cell.HiddenLandQuadrants,
            };
            _meshCache.Complete(candidate, entry);
            success = true;
            return entry;
        }
        catch (GpuGeometryMemoryHeldException)
        {
            MemoryAdmissionHeld |= _liveMemoryPolicy;
            if (candidate is not null)
            {
                _meshCache.Abort(candidate);
            }
            return null;
        }
        catch
        {
            if (candidate is not null) _meshCache.Abort(candidate);
            throw;
        }
        finally
        {
            var elapsed = ElapsedMilliseconds(started);
            LastStats.MeshBuildUploadMilliseconds += elapsed;
            if (RendererProfilerTrace.IsEnabled)
            {
                RendererProfilerTrace.Event("resource-event", new Dictionary<string, object?>
                {
                    ["resource"] = "terrain-mesh",
                    ["phase"] = "build-upload",
                    ["source"] = "sync-cell",
                    ["gridX"] = key.gx,
                    ["gridY"] = key.gy,
                    ["elapsedMs"] = elapsed,
                    ["success"] = success
                });
            }
        }
    }

    /// <summary>Defers one exact world payload without retaining it or repeating unchanged physical plans.</summary>
    /// <param name="key">Current world cell identity.</param>
    /// <param name="payload">Completed CPU result, or the synchronous source cell.</param>
    /// <param name="vertexBytes">Packed vertex stream length.</param>
    /// <param name="blendBytes">Packed blend stream length.</param>
    /// <returns>Whether existing reuse or measured new births can proceed.</returns>
    private bool CanPrepareGeometry((int gx, int gy) key, object payload, long vertexBytes, long blendBytes)
    {
        if (_memoryDenials.TryGetValue(key, out var denial) &&
            denial.IsCurrent(payload, _terrainArena.MemoryAdmissionStamp))
        {
            MemoryAdmissionHeld |= _liveMemoryPolicy;
            return false;
        }
        if (_terrainArena.CanUpload(vertexBytes, blendBytes))
        {
            _memoryDenials.Remove(key);
            return true;
        }
        if (denial is null)
        {
            denial = new GeometryMemoryDenial();
            _memoryDenials.Add(key, denial);
        }
        denial.Record(payload, _terrainArena.MemoryAdmissionStamp);
        MemoryAdmissionHeld |= _liveMemoryPolicy;
        return false;
    }

    private long StartTiming() => DetailedProfilingEnabled ? Stopwatch.GetTimestamp() : 0;

    private static double ElapsedMilliseconds(long started) =>
        started == 0 ? 0 : Stopwatch.GetElapsedTime(started).TotalMilliseconds;


    private readonly record struct VisibleCell((int gx, int gy) Key, CellRecord Cell, float DistSq);
}
#endif
