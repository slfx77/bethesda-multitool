#if WINDOWS_GUI
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Land.Btd;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Orchestration;
using BethesdaMultitool.Core.Resources;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Core.WorldData.ObjectLod;
using BethesdaMultitool.Core.WorldData.TerrainLod;
using Slfx77.Multitool.Core.Lifetime;
using Slfx77.Multitool.WinUI.Direct3D12.Shaders;
using Vortice.Direct3D;
using Vortice.Direct3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     The Fallout 76 distant terrain (FO76-TERRLOD 4.11): the ground beyond the near terrain's render distance, drawn
///     from the BTD's own coarser levels (T1 to T7). Only Fallout 76 exterior worlds with a loose BTD and a parsable
///     <c>.lod</c> construct and load it; every other game, interiors, the projection modes, shadows, the water mirror,
///     the 3D export and the 2D map never reach it (T9).
///     <list type="bullet">
///         <item>
///             Which nodes and patches: <see cref="TerrainLodSelection" /> (Fallout 4's terrain split rule with Fallout 76's
///             defaults, Read-FO4, Inferred for Fallout 76, SA-1; the level map H2, Inferred, owner call 8.4, O-1) and
///             <see cref="TerrainLodRingPlan" /> (BMT's own cut against the near terrain, SA-4), every frame in
///             <see cref="Update" />.
///         </item>
///         <item>
///             What is drawn, pinned, evicted and built next: <see cref="TerrainLodDrawnSet" /> (Core, tested headless).
///             This class holds only the D3D12 resources and the calls.
///         </item>
///         <item>
///             Look (2.3, SA-5): the near terrain's land-texture blend at the patch's own level, through the near
///             terrain's pixel shader; no vertex colors, detail normal or noise textures (O-3). The owner's choices on
///             the card (8.1 to 8.5) are unanswered: this stages the recommended ones as provisional and adjustable, not
///             as owner-approved and not as parity with the game. Distant water (T8, SA-6), the fade between levels
///             (SA-7) and shadows (SA-8) stay OPEN: none is drawn here.
///         </item>
///         <item>
///             The fold (T5, BMT's own drawing choice; what the game does at this seam is Open, O-2): runs of covered
///             cells whose near mesh is resident draw with the folded per-mode block (the vertex shader lowers vertices
///             strictly inside the fold rectangle to the BTD's MinHeight less 2,048), every other run with the unfolded
///             block (an empty rectangle); the fold rectangle's SW and NE corner cells draw from the level's SW-NE index
///             buffer (R2-M1).
///         </item>
///         <item>
///             Streaming: patch builds on <see cref="InFlightTaskTracker" /> tasks, each over its own
///             <see cref="BtdFile" /> (the reader is thread-affine) and tagged with the load generation; uploads on the
///             render thread under a <see cref="FrameTimeBudget" /> scaled like <c>TerrainRenderer12</c>'s. A worker's
///             exception is logged once per world load and never reaches the render thread; an exception while a patch
///             uploads on the render thread is caught per patch and logged once per world load too; either way that
///             patch is failed (not pending, not drawn) and not built again in that load. <see cref="Unload" /> and <see cref="LoadWorld" /> bump the generation, so in-flight builds
///             outlive them and drop their results, and <see cref="Dispose" /> drains them, as
///             <c>TerrainRenderer12</c> does.
///         </item>
///         <item>
///             Memory: the resident patches (GPU geometry) are capped at <see cref="TerrainLodDrawnSet.ResidentByteCap" />
///             (256 MiB, Assumed), on top of the near terrain's planned share, not taken from it (N7).
///         </item>
///     </list>
///     Thread use: construction, <see cref="LoadWorld" />, <see cref="Update" />, <see cref="Render" /> and
///     <see cref="Dispose" /> run on the world rendering thread; only the patch builds run elsewhere.
/// </summary>
internal sealed class TerrainLodRenderer12 : IDisposable
{
    private const uint PerFrameByteSize = 64; // float4x4 viewProj

    // The near terrain's b1 layout (TerrainRenderer12.PerDrawByteSize): uint4[4] diffuse + uint4[4] normal + uint4 metadata.
    private const uint PerDrawByteSize = 144;

    // b2 of the fold permutation (TerrainPipelineFactory12.CompileLodVertexShader): the near terrain's 16 bytes, then
    // the fold rectangle (byte 16) and the fold parameters (byte 32, x = the fold floor).
    private const uint PerModeByteSize = 48;

    // Wall-clock ceiling on render-thread patch uploads per frame (FO76-TERRLOD 4.11), scaled by the measured frame
    // duration exactly as TerrainRenderer12 scales its own 3 ms.
    private const double MaxUploadMillisecondsPerFrame = 2.0;

    // Terrain diffuse repeats per exterior cell: TerrainRenderer12's DiffuseTileRepeatsPerCell, so the distant ground
    // tiles its textures exactly as the near ground does.
    private const float DiffuseTileRepeatsPerCell = 8f;

    // Entry backstop of the patch cache. The drawn set's byte cap evicts long before it: 256 MiB holds at most about 360
    // patches of the largest kind (732,204 bytes, FO76-TERRLOD 2.3), and the pinned set is about two rings (R2-N4).
    private const int CacheCapacity = 2048;

    private const int IndexBufferCount =
        (TerrainLodPatchKey.CoarsestBtdLevel - TerrainLodPatchKey.FinestBtdLevel + 1) * 2;

    private static readonly Logger Log = Logger.Instance;

    private readonly GpuDevice12 _gpu;
    private readonly GpuCommandRecorder12 _recorder;
    private readonly GpuRingBuffer12 _ringBuffer;
    private readonly GpuDescriptorHeapAllocator12 _cbvSrvUavHeap;
    private readonly GpuDeletionQueue12 _deletionQueue;
    private readonly TerrainTextureResolver12 _textureResolver;
    private readonly ShaderPipelineResources _pipelineResources;
    private readonly GpuTerrainArena12 _terrainArena;
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private RetiredResourceDisposal? _retiredResources;
    private ulong _lastArenaSweepReclamationGeneration;
    private bool _arenaReleaseWarningLogged;

    // Color PSOs by blend-quad count (1..MaxBlendQuads; slot 0 stays null), built on the first upload of that width.
    private readonly ID3D12PipelineState?[] _colorPsoByQuads =
        new ID3D12PipelineState?[TerrainVertexLayout.MaxBlendQuads + 1];

    // The eight cell-major index buffers (levels 1 to 4, each SE-NW then SW-NE; FO76-TERRLOD 4.9, R2-M1), CPU data built
    // once at construction, GPU buffers created on the first Render (that needs a command list).
    private readonly ushort[][] _indexData = new ushort[IndexBufferCount][];
    private readonly ID3D12Resource?[] _indexBuffers = new ID3D12Resource?[IndexBufferCount];
    private readonly IndexBufferView[] _indexViews = new IndexBufferView[IndexBufferCount];
    private readonly IDisposable?[] _indexFootprints = new IDisposable?[IndexBufferCount];

    // Render-thread state of one world load.
    private GpuTerrainCellCache12<CachedCellMesh12> _cache;
    private readonly List<GpuTerrainCellCache12<CachedCellMesh12>> _retiringCaches = [];
    private readonly Dictionary<TerrainLodPatchKey, long> _resident = new();
    private readonly Dictionary<TerrainLodPatchKey, TerrainLodPatch> _ready = new();
    private readonly Dictionary<TerrainLodPatchKey, GeometryMemoryDenial> _memoryDenials = new();
    private readonly HashSet<TerrainLodPatchKey> _inFlightKeys = new();
    private readonly HashSet<TerrainLodPatchKey> _failed = new();
    private readonly TerrainLodDrawnSet _drawnSet = new();
    private readonly Func<TerrainLodPatchKey, bool> _isFailed;
    private readonly Func<TerrainLodPatchKey, bool> _isUnavailable;
    private readonly List<TerrainLodRun> _runs = [];
    private readonly List<TerrainLodPatchKey> _keyScratch = [];
    private readonly HashSet<TerrainLodPatchKey> _plannedScratch = new();
    private readonly List<(TerrainLodPatchKey Key, TerrainLodPatch? Patch)> _drainScratch = [];
    private readonly ushort[] _blendWeightScratch =
        new ushort[TerrainLodPatchKey.GridSize * TerrainLodPatchKey.GridSize * CellTerrainTextureSet.MaxSlots];
    private string? _btdPath;
    private ObjectLodSettings _settings;
    private Func<int, int, bool>? _hasFullResolutionCell;
    private TerrainLodExtent _extent;
    private float _foldFloor;
    private TerrainLodRingPlan? _plan;
    private bool _loaded;
    private bool _uploadFailureLogged; // render thread: one upload-failure line per world load

    // Shared with the build tasks: guarded as marked.
    private readonly InFlightTaskTracker _buildTasks = new(nameof(TerrainLodRenderer12));
    private readonly Lock _completedLock = new(); // guards _completed + _loadGeneration
    private readonly Dictionary<TerrainLodPatchKey, TerrainLodPatch?> _completed = new(); // null: the build failed
    private int _loadGeneration;
    private int _activeBuildTasks; // Interlocked: every running build, a previous load's included
    private int _workerFailureLogged; // Interlocked: one log line per world load

    private bool _showTextures = true;
    private bool _showVertexColors = true;
    private double _frameBudgetScale = 1.0;
    private long _lastFrameTimestamp;
    private double _smoothedFrameSeconds;
    private bool _disposed;

    /// <summary>Creates the distant terrain's pipeline family, arena and patch cache on the world rendering thread.</summary>
    /// <param name="gpu">Borrowed device retained until disposal succeeds.</param>
    /// <param name="recorder">Borrowed recorder whose submissions the caller retires before disposal.</param>
    /// <param name="ringBuffer">Borrowed per-frame constant buffer allocator.</param>
    /// <param name="rootSignature">World root shared with the other renderers; this lane owns its own pipeline family.</param>
    /// <param name="cbvSrvUavHeap">Borrowed world descriptor allocator.</param>
    /// <param name="deletionQueue">Borrowed deferred geometry-release queue.</param>
    /// <param name="textureResolver">The near terrain's texture resolver, borrowed and shared.</param>
    /// <remarks>Creation, native pipeline access and disposal use the same managed thread.</remarks>
    public TerrainLodRenderer12(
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
        _isFailed = _failed.Contains;
        _isUnavailable = IsUnavailable;
        try
        {
            // Its own family, as TerrainRenderer12 sizes its own: BuildColorPipelineStates writes the fixed slots
            // 2 + 2 x (quads - 1) and the next; slots 0 and 1 stay empty (no depth or shadow PSO here, T9).
            _pipelineResources = rootSignature.CreatePipelineResources(2 + 2 * TerrainVertexLayout.MaxBlendQuads);
            for (var level = TerrainLodPatchKey.FinestBtdLevel; level <= TerrainLodPatchKey.CoarsestBtdLevel; level++)
            {
                _indexData[IndexBufferSlot(level, southwestNortheast: false)] =
                    TerrainLodIndexBuffers.BuildCellMajor(level, southwestNortheast: false);
                _indexData[IndexBufferSlot(level, southwestNortheast: true)] =
                    TerrainLodIndexBuffers.BuildCellMajor(level, southwestNortheast: true);
            }

            _terrainArena = new GpuTerrainArena12(gpu);
            _terrainArena.RegisterWith(ResourceRegistry.Instance, "terrain-lod-geometry");
            _cache = CreateCache();
        }
        catch
        {
            // No command recording occurs during construction. Roll back unpublished resources in dependency order.
            var rollback = new RetiredResourceDisposal();
            rollback.Add(_cache, "terrain LOD construction cache");
            rollback.Add(_terrainArena, "terrain LOD construction arena", 1);
            rollback.Add(_pipelineResources, "terrain LOD construction pipeline family", 2);
            rollback.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     The renderer's counters, reset by every <see cref="Update" />: <c>NewUploads</c> (patches uploaded this frame),
    ///     <c>TerrainLodPatchesPending</c> (planned patches not resident after this frame's uploads, failed ones excluded,
    ///     <see cref="TerrainLodDrawnSet.PendingCount" />), <c>CellsEvictedForBudget</c>; <see cref="Render" /> adds
    ///     <c>TerrainDraws</c> (patches drawn), <c>TerrainQuadrantDraws</c> (draw calls), <c>TerrainFrustumRejected</c>
    ///     and <c>TerrainDrawsTruncated</c>. Read by the HUD, the capture gate and the census.
    /// </summary>
    public WorldRenderStats LastStats { get; } = new();

    /// <summary>When true, <see cref="Update" /> and <see cref="Render" /> time their segments into <see cref="LastStats" />.</summary>
    public bool DetailedProfilingEnabled { get; set; }

    /// <summary>True between a successful <see cref="LoadWorld" /> and the next <see cref="Unload" />.</summary>
    public bool IsLoaded => _loaded;

    /// <summary>Whether patch or arena ownership is still waiting for retirement or a release retry.</summary>
    public bool MemoryRetirementPending => _cache.RetirementPending ||
        _retiringCaches.Any(static cache => cache.EstimatedBytes != 0) ||
        _terrainArena.MemoryRetirementPending ||
        _terrainArena.ReclamationGeneration != _lastArenaSweepReclamationGeneration;

    /// <summary>
    ///     The distance in the XY plane from the camera point of the last <see cref="Update" /> to the farthest corner of
    ///     a drawn patch, fallback patches included (T7, R2-N3); 0 when nothing is drawn. The far plane is
    ///     max(2R, Reach) + |z| + 2 cells.
    /// </summary>
    public float Reach => _loaded ? _drawnSet.Reach : 0f;

    /// <summary>The patches the last <see cref="Update" /> planned.</summary>
    public int PlannedPatchCount => _plan?.Patches.Count ?? 0;

    /// <summary>The patches drawn this frame (planned and fallback).</summary>
    public int DrawnPatchCount => _drawnSet.Drawn.Count;

    /// <summary>The GPU bytes of the resident patches.</summary>
    public long ResidentBytes
    {
        get
        {
            long total = 0;
            foreach (var bytes in _resident.Values)
            {
                total += bytes;
            }

            return total;
        }
    }

    /// <summary>The drawn patches of one BTD level (2, 3 and 4 serve L8, L16 and L32 under H2).</summary>
    /// <param name="btdLevel">A BTD level, 1 to 4.</param>
    /// <returns>The count.</returns>
    public int DrawnPatchCountAt(int btdLevel) => _drawnSet.DrawnCountAt(btdLevel);

    /// <summary>
    ///     True when a drawn patch draws this in-BTD cell this frame (<see cref="TerrainLodDrawnSet.DrawsCell" />). The
    ///     live frame and the GUI capture hand it to the near terrain as its exit-margin predicate (revision 2 S2,
    ///     revision 2a R2-M2), only in a frame that also renders this lane.
    /// </summary>
    /// <param name="x">The cell X.</param>
    /// <param name="y">The cell Y.</param>
    /// <returns>True when the distant terrain draws the cell.</returns>
    public bool DrawsCell(int x, int y) => _loaded && _drawnSet.DrawsCell(x, y);

    /// <summary>The near terrain's debug toggles, applied to the distant terrain's per-mode lanes alike.</summary>
    /// <param name="showTextures">Diffuse textures on.</param>
    /// <param name="showVertexColors">The VCLR lane on (Fallout 76 terrain carries the untinted color).</param>
    public void SetDebugModes(bool showTextures, bool showVertexColors)
    {
        _showTextures = showTextures;
        _showVertexColors = showVertexColors;
    }

    /// <summary>
    ///     Loads a world: reads the BTD header (extent and MinHeight), counts the BTD cells the caller gives no
    ///     full-resolution cell (logged once, O-5), and starts empty. Any earlier world is unloaded first (generation
    ///     bump). When the BTD cannot be opened, or <see cref="TerrainLodWorldSupport.Refusal" /> refuses the grid and the
    ///     BTD (a level the map H2 cannot draw, which would make every <see cref="Update" /> throw on the render thread,
    ///     or a Starfield-style BTD), the lane stays unloaded and the reason is logged.
    /// </summary>
    /// <param name="btdPath">The loose <c>Data\Terrain\&lt;EditorID&gt;.btd</c>.</param>
    /// <param name="settings">The world's <c>.lod</c> grid.</param>
    /// <param name="hasFullResolutionCell">
    ///     Whether the near terrain has a cell there (the world view: a CELL record not known unusable). Asked for
    ///     admitted in-BTD cells every frame, on the render thread.
    /// </param>
    public void LoadWorld(string btdPath, ObjectLodSettings settings, Func<int, int, bool> hasFullResolutionCell)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrEmpty(btdPath);
        ArgumentNullException.ThrowIfNull(hasFullResolutionCell);
        Unload();

        TerrainLodExtent extent;
        float foldFloor;
        string? refusal;
        try
        {
            using var btd = new BtdFile(btdPath);
            refusal = TerrainLodWorldSupport.Refusal(settings, btd.IsStarfield);
            extent = TerrainLodExtent.FromBtd(btd);
            foldFloor = TerrainLodRingPlan.FoldFloor(btd);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Log.Warn("TerrainLodRenderer12: distant terrain off, the terrain file {0} could not be read: {1}",
                btdPath, ex.Message);
            return;
        }

        if (refusal is not null)
        {
            Log.Warn("TerrainLodRenderer12: distant terrain off for {0}: {1}", btdPath, refusal);
            return;
        }

        _btdPath = btdPath;
        _settings = settings;
        _hasFullResolutionCell = hasFullResolutionCell;
        _extent = extent;
        _foldFloor = foldFloor;
        _loaded = true;

        var withoutFullResolution = 0;
        for (var y = extent.CellMinY; y <= extent.CellMaxY; y++)
        {
            for (var x = extent.CellMinX; x <= extent.CellMaxX; x++)
            {
                if (!hasFullResolutionCell(x, y))
                {
                    withoutFullResolution++;
                }
            }
        }

        Log.Info(
            "TerrainLodRenderer12: distant terrain from {0}: cells ({1}, {2}) to ({3}, {4}), fold floor {5:F1}; " +
            "{6:N0} BTD cells have no full-resolution cell at load (their LOD draws unfolded inside the near square, " +
            "FO76-TERRLOD O-5).",
            btdPath, extent.CellMinX, extent.CellMinY, extent.CellMaxX, extent.CellMaxY, foldFloor,
            withoutFullResolution);
    }

    /// <summary>
    ///     Forgets the world: bumps the generation (in-flight builds keep running and drop their results, as in
    ///     <c>TerrainRenderer12</c>), retires every resident patch through the deferred queues and clears the drawn set.
    ///     A no-op after <see cref="Dispose" />.
    /// </summary>
    public void Unload()
    {
        if (_disposed)
        {
            return;
        }

        lock (_completedLock)
        {
            _loadGeneration++;
            _completed.Clear();
        }

        Interlocked.Exchange(ref _workerFailureLogged, 0);
        _uploadFailureLogged = false;
        if (!_retiringCaches.Contains(_cache))
        {
            // The replacement cache must not hide the old world's delayed range ownership.
            _retiringCaches.Add(_cache);
        }
        _cache.Dispose();
        _cache = CreateCache();
        _resident.Clear();
        _ready.Clear();
        _memoryDenials.Clear();
        _terrainArena.SetLiveMemoryAdmission(enabled: false, growthBlocked: false);
        _inFlightKeys.Clear();
        _failed.Clear();
        _drawnSet.Reset();
        _plan = null;
        _btdPath = null;
        _hasFullResolutionCell = null;
        _loaded = false;
        LastStats.Reset();
    }

    /// <summary>
    ///     This frame's plan, uploads, drawn set, evictions and build starts (T1, T3; 4.11). Called every perspective
    ///     frame that draws terrain, before the near terrain renders (so the near terrain's exit margin asks
    ///     <see cref="DrawsCell" /> about this frame's drawn set) and before the far plane is set (<see cref="Reach" />).
    ///     Records patch uploads on the current command list.
    /// </summary>
    /// <param name="cameraXY">The camera point (XY, world units).</param>
    /// <param name="renderDistance">The near terrain's render distance R in world units.</param>
    /// <param name="isNearResident">
    ///     The near terrain's <c>IsCellResident</c>, asked before this frame's near uploads (last frame's residency): a
    ///     patch drawn last frame stays drawn while a covered cell it hands back is not yet held there
    ///     (<see cref="TerrainLodDrawnSet.Update" />).
    /// </param>
    /// <param name="liveMemoryPolicy">Whether this adaptive live pass participates in physical admission.</param>
    /// <param name="liveMemoryGrowthBlocked">Whether existing pressure holds new physical births.</param>
    public void Update(Vector2 cameraXY, float renderDistance, Func<int, int, bool> isNearResident,
        bool liveMemoryPolicy = false, bool liveMemoryGrowthBlocked = false)
    {
        ArgumentNullException.ThrowIfNull(isNearResident);
        _terrainArena.SetLiveMemoryAdmission(liveMemoryPolicy, liveMemoryGrowthBlocked);
        LastStats.Reset();
        ReleaseRetiredGeometry();
        if (!_loaded || _hasFullResolutionCell is null)
        {
            return;
        }

        var started = StartTiming();
        var now = Stopwatch.GetTimestamp();
        if (_lastFrameTimestamp == 0)
        {
            _frameBudgetScale = 1.0;
        }
        else
        {
            _smoothedFrameSeconds = Core.Resources.StreamingFrameBudgetScaler.SmoothFrameSeconds(
                _smoothedFrameSeconds, Stopwatch.GetElapsedTime(_lastFrameTimestamp, now).TotalSeconds);
            _frameBudgetScale = Core.Resources.StreamingFrameBudgetScaler.Scale(_smoothedFrameSeconds);
        }

        _lastFrameTimestamp = now;

        var selection = TerrainLodSelection.Select(_settings, _extent, cameraXY, ObjectLodDistanceSettings.Default,
            WorldGridConstants.CellSize);
        var plan = TerrainLodRingPlan.Build(selection, _extent, cameraXY, renderDistance, _hasFullResolutionCell,
            WorldGridConstants.CellSize);
        _plan = plan;

        _buildTasks.PruneCompleted();
        DrainCompletedBuilds();
        PruneResident();

        var uploadStarted = StartTiming();
        LastStats.NewUploads = UploadReady(plan);
        LastStats.MeshBuildUploadMilliseconds = ElapsedMilliseconds(uploadStarted);

        _drawnSet.Update(plan, _resident, _isFailed, isNearResident);

        var evictions = _drawnSet.SelectEvictions(_resident, TerrainLodDrawnSet.ResidentByteCap,
            out var firstPinnedOverflow);
        foreach (var key in evictions)
        {
            _cache.Evict(key.CacheKey);
            _resident.Remove(key);
        }

        LastStats.CellsEvictedForBudget = evictions.Count;
        if (firstPinnedOverflow)
        {
            Log.Info(
                "TerrainLodRenderer12: the pinned distant-terrain patches ({0:N0} MB) exceed the {1:N0} MB cap; " +
                "keeping them all and evicting nothing pinned (FO76-TERRLOD R2-N4).",
                ResidentBytes / (1024 * 1024), TerrainLodDrawnSet.ResidentByteCap / (1024 * 1024));
        }

        foreach (var key in _drawnSet.BuildOrder(_resident, _isUnavailable, Volatile.Read(ref _activeBuildTasks)))
        {
            StartBuildTask(key);
        }

        LastStats.TerrainLodPatchesPending = _drawnSet.PendingCount;
        LastStats.CpuFrameMilliseconds = ElapsedMilliseconds(started);
    }

    /// <summary>
    ///     Draws this frame's drawn set after the near terrain's color render: b0 the view-projection, b2 one of two
    ///     48-byte per-mode blocks per run (folded: the fold rectangle and floor; unfolded: an empty rectangle), the
    ///     bindless tables, and per drawn patch (finest level first) a frustum test, the PSO by blend quads, vertex slots
    ///     0 and 1, the grid root constants, the texture indices, and one <c>DrawIndexedInstanced</c> per run of
    ///     <see cref="TerrainLodRingPlan.BuildRuns" /> from the level's SE-NW index buffer, or its SW-NE buffer for a
    ///     corner run.
    /// </summary>
    /// <param name="viewProj">Camera-relative view-projection.</param>
    /// <param name="renderOrigin">The absolute world origin the vertex shader subtracts.</param>
    /// <param name="isCellResident">
    ///     The near terrain's <c>IsCellResident</c>, asked only after this frame's near color render has uploaded its
    ///     cells, so a covered cell is folded exactly when the near terrain holds its mesh (T3, revision 2 M4). Holding
    ///     is not drawing: in a frame where the near color pass skips draws for lack of ring space, a held cell it did
    ///     not draw is still folded here and shows a hole in the live view (stated, SA-4 and SA-7; a capture is kept
    ///     from it because the near truncation dirties the census).
    /// </param>
    /// <returns>The patches drawn.</returns>
    public int Render(Matrix4x4 viewProj, Vector3 renderOrigin, Func<int, int, bool> isCellResident)
    {
        ArgumentNullException.ThrowIfNull(isCellResident);
        // This call's counters only: a capture renders again without Update (prime and real passes), so they are not
        // carried over from an earlier pass; the gate and the census read this pass's truncation.
        LastStats.TerrainDraws = 0;
        LastStats.TerrainQuadrantDraws = 0;
        LastStats.TerrainFrustumRejected = 0;
        LastStats.TerrainDrawsTruncated = 0;
        if (!_loaded || _plan is not { } plan || _drawnSet.Drawn.Count == 0)
        {
            return 0;
        }

        var started = StartTiming();
        var cmd = _recorder.CommandList;
        var frameIndex = _recorder.FrameIndex;

        // Soft-fail on ring exhaustion, as the near terrain does: skip the lane this frame instead of throwing.
        if (!_ringBuffer.TryAllocate(frameIndex, PerFrameByteSize, out var perFrameAlloc, GpuRingBuffer12.CbAlignment) ||
            !_ringBuffer.TryAllocate(frameIndex, PerModeByteSize, out var foldedAlloc, GpuRingBuffer12.CbAlignment) ||
            !_ringBuffer.TryAllocate(frameIndex, PerModeByteSize, out var unfoldedAlloc, GpuRingBuffer12.CbAlignment))
        {
            LastStats.TerrainDrawsTruncated++;
            return 0;
        }

        // Bytes 0 to 15: the near terrain's lanes (TerrainRenderer12.RenderInternal): textures on/off, the diffuse UV
        // scale, VCLR on/off, FNV terrain normals on/off. Bytes 16 to 47: the fold (T5).
        var lanes = new Vector4(
            _showTextures ? 1f : 0f,
            DiffuseUvScale,
            _showVertexColors ? 1f : 0f,
            _textureResolver.LandscapeNormalMappingEnabled ? 1f : 0f);
        var foldParameters = new Vector4(_foldFloor, 0f, 0f, 0f);
        unsafe
        {
            *(Matrix4x4*)perFrameAlloc.CpuPtr = viewProj;
            var folded = (Vector4*)foldedAlloc.CpuPtr;
            folded[0] = lanes;
            folded[1] = plan.FoldRectangle;
            folded[2] = foldParameters;
            var unfolded = (Vector4*)unfoldedAlloc.CpuPtr;
            unfolded[0] = lanes;
            unfolded[1] = TerrainLodRingPlan.EmptyFoldRectangle;
            unfolded[2] = foldParameters;
        }

        EnsureIndexBuffers(cmd);
        cmd.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        cmd.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerFrameCbv, perFrameAlloc.GpuAddress);
        GpuRootSignature12.SetGraphicsBindlessTables(cmd, _cbvSrvUavHeap.BindlessHeapStartGpu);

        var drawFrustum = TerrainCellDrawCulling.CreateFrustum(viewProj, renderOrigin);
        LastStats.TerrainFrustumCullingActive = drawFrustum.HasValue;

        // Folded: covered (admitted, with a full-resolution cell) and resident in the near terrain this frame.
        bool IsFolded(int x, int y) => plan.IsCovered(x, y) && isCellResident(x, y);
        Func<int, int, bool> isFolded = IsFolded;

        var boundQuads = -1;
        var boundIndexBuffer = -1;
        var boundFolded = -1;
        var patchesDrawn = 0;
        var draws = 0;
        foreach (var patch in _drawnSet.Drawn)
        {
            if (!_cache.TryPeek(patch.Key.CacheKey, out var entry))
            {
                continue; // evicted or abandoned since Update; the drawn set never holds such a patch on purpose
            }

            if (!TerrainCellDrawCulling.ShouldDraw(drawFrustum, entry.Grid, entry.HeightBounds))
            {
                LastStats.TerrainFrustumRejected++;
                continue;
            }

            if (!_ringBuffer.TryAllocate(frameIndex, PerDrawByteSize, out var perDrawAlloc, GpuRingBuffer12.CbAlignment))
            {
                LastStats.TerrainDrawsTruncated++;
                continue;
            }

            var textureIndices = entry.TextureIndices;
            unsafe
            {
                textureIndices.NormalDecodeMetadata[0] =
                    TerrainDrawBindings12.BuildNormalBc5Mask(entry.NormalTextureEntries);
                textureIndices.NormalDecodeMetadata[1] =
                    TerrainDrawBindings12.BuildNormalBc5SignedMask(entry.NormalTextureEntries);
                *(TerrainTextureIndices*)perDrawAlloc.CpuPtr = textureIndices;
            }

            cmd.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerDrawCbv, perDrawAlloc.GpuAddress);

            if (boundQuads != entry.BlendQuadCount)
            {
                boundQuads = entry.BlendQuadCount;
                cmd.SetPipelineState(EnsurePipeline(boundQuads));
            }

            cmd.IASetVertexBuffers(0, entry.VertexView());
            cmd.IASetVertexBuffers(1, entry.BlendWeightView());
            TerrainDrawBindings12.BindCellGrid(cmd, entry);

            _runs.Clear();
            plan.BuildRuns(patch, isFolded, _runs);
            foreach (var run in _runs)
            {
                var foldedRun = run.Folded ? 1 : 0;
                if (foldedRun != boundFolded)
                {
                    boundFolded = foldedRun;
                    cmd.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerModeCbv,
                        run.Folded ? foldedAlloc.GpuAddress : unfoldedAlloc.GpuAddress);
                }

                var indexBuffer = IndexBufferSlot(patch.Key.BtdLevel, run.SouthwestNortheast);
                if (indexBuffer != boundIndexBuffer)
                {
                    boundIndexBuffer = indexBuffer;
                    cmd.IASetIndexBuffer(_indexViews[indexBuffer]);
                }

                cmd.DrawIndexedInstanced((uint)run.Count, 1, (uint)run.Start, 0, 0);
                draws++;
            }

            patchesDrawn++;
        }

        LastStats.TerrainDraws = patchesDrawn;
        LastStats.TerrainQuadrantDraws = draws;
        LastStats.DrawLoopMilliseconds = ElapsedMilliseconds(started);
        return patchesDrawn;
    }

    /// <summary>Returns empty native blocks after actual range and copy retirement, even for an unloaded world.</summary>
    /// <remarks>Call on the creating thread after advancing the existing GPU retirement queues.</remarks>
    public void ReleaseRetiredGeometry()
    {
        VerifyAccess();
        if (_disposed)
        {
            return;
        }
        _retiringCaches.RemoveAll(static cache => cache.EstimatedBytes == 0);
        var generation = _terrainArena.ReclamationGeneration;
        if (generation == _lastArenaSweepReclamationGeneration &&
            !_terrainArena.HasFailedStagingInitialization)
        {
            return;
        }
        try
        {
            _terrainArena.ReleaseEmptyBlocks();
            _lastArenaSweepReclamationGeneration = generation;
            _arenaReleaseWarningLogged = false;
        }
        catch (Exception ex)
        {
            // Failed native disposal retains its charge. Leave this generation pending for retry.
            if (!_arenaReleaseWarningLogged)
            {
                Log.Warn("TerrainLodRenderer12: arena block releases remain pending: {0}", ex.Message);
                _arenaReleaseWarningLogged = true;
            }
        }
    }

    /// <summary>Drains the patch builds and releases caller-retired resources before their pipeline family.</summary>
    /// <remarks>The caller must prove GPU completion or device removal before calling on the creating thread.</remarks>
    /// <exception cref="InvalidOperationException">Called outside the creating thread, before any resource is retired.</exception>
    /// <exception cref="AggregateException">A release failed; retain this renderer and retry disposal.</exception>
    public void Dispose()
    {
        VerifyAccess();
        if (!_disposed)
        {
            var retired = new RetiredResourceDisposal();
            retired.Add(DrainBuildTasksForDispose, "terrain LOD background builds");
            retired.Add(_cache.ReleaseAfterRetirement, "terrain LOD patch cache", 1);
            foreach (var cache in _retiringCaches)
            {
                if (!ReferenceEquals(cache, _cache))
                {
                    retired.Add(cache.ReleaseAfterRetirement, "prior terrain LOD patch cache", 1);
                }
            }
            retired.Add(RetireIndexBuffers, "terrain LOD index buffers", 1);
            retired.Add(DisposeIndexFootprints, "terrain LOD index footprints", 1);
            // Cache eviction enqueues each patch's deferred arena free, so the arena outlives that cascade.
            retired.Add(_terrainArena, "terrain LOD geometry arena", 2);
            retired.Add(_pipelineResources, "terrain LOD pipeline family", 3);
            _retiredResources = retired;
            _disposed = true;
        }

        // The stopped marker prevents rebuilding the release list, but never suppresses a retry.
        _retiredResources!.Dispose();
        _retiringCaches.Clear();
        Array.Clear(_colorPsoByQuads);
    }

    /// <summary>Texture-space scale for the active game's cell size, as the near terrain computes it.</summary>
    private float DiffuseUvScale
    {
        get
        {
            var cellSize = _textureResolver.CellWorldSize;
            return cellSize > 0f ? DiffuseTileRepeatsPerCell / cellSize : TerrainRenderer12.DefaultDiffuseUvScale;
        }
    }

    private static int IndexBufferSlot(int btdLevel, bool southwestNortheast) =>
        (btdLevel - TerrainLodPatchKey.FinestBtdLevel) * 2 + (southwestNortheast ? 1 : 0);

    /// <summary>The patch cache of one world load: no byte bound of its own (the drawn set enforces the cap).</summary>
    private GpuTerrainCellCache12<CachedCellMesh12> CreateCache() =>
        new GpuTerrainCellCache12<CachedCellMesh12>(CacheCapacity, 0, _terrainArena.Free,
                new GpuTerrainCellCacheLifetime12(_recorder.EnqueueDisposeAfterCurrentFrame,
                    _recorder.EnlistCurrentFrame, _deletionQueue.EnqueueDispose),
                static () => { /* no shadow or mirror pass reads this lane (T9): nothing to invalidate */ })
            .RegisterWith(ResourceRegistry.Instance);

    private bool IsUnavailable(TerrainLodPatchKey key) =>
        _inFlightKeys.Contains(key) || _ready.ContainsKey(key) || _failed.Contains(key);

    /// <summary>Moves finished builds of this load to the ready set (or the failed set) on the render thread.</summary>
    private void DrainCompletedBuilds()
    {
        _drainScratch.Clear();
        lock (_completedLock)
        {
            if (_completed.Count == 0)
            {
                return;
            }

            foreach (var (key, patch) in _completed)
            {
                _drainScratch.Add((key, patch));
            }

            _completed.Clear();
        }

        foreach (var (key, patch) in _drainScratch)
        {
            _inFlightKeys.Remove(key);
            if (patch is null)
            {
                _failed.Add(key);
            }
            else
            {
                _ready[key] = patch;
            }
        }

        _drainScratch.Clear();
    }

    /// <summary>Drops resident records whose cache entry is gone (an abandoned candidate the cache retired).</summary>
    private void PruneResident()
    {
        _keyScratch.Clear();
        foreach (var key in _resident.Keys)
        {
            if (!_cache.ContainsKey(key.CacheKey))
            {
                _keyScratch.Add(key);
            }
        }

        foreach (var key in _keyScratch)
        {
            _resident.Remove(key);
        }

        _keyScratch.Clear();
    }

    /// <summary>
    ///     Uploads ready patches of this frame's plan, nearest first, until the scaled time budget is spent or the cache
    ///     refuses admission (pending retirements); ready patches the plan no longer holds are dropped.
    /// </summary>
    /// <returns>The patches uploaded.</returns>
    private int UploadReady(TerrainLodRingPlan plan)
    {
        if (_ready.Count == 0)
        {
            return 0;
        }

        _plannedScratch.Clear();
        foreach (var patch in plan.Patches)
        {
            _plannedScratch.Add(patch.Key);
        }

        _keyScratch.Clear();
        foreach (var key in _ready.Keys)
        {
            if (!_plannedScratch.Contains(key) || _resident.ContainsKey(key))
            {
                _keyScratch.Add(key);
            }
        }

        foreach (var key in _keyScratch)
        {
            _ready.Remove(key);
            _memoryDenials.Remove(key);
        }

        _keyScratch.Clear();
        _keyScratch.AddRange(_ready.Keys);
        _keyScratch.Sort((a, b) =>
            TerrainLodDrawnSet.DistanceSquared(plan, a).CompareTo(TerrainLodDrawnSet.DistanceSquared(plan, b)));

        var budget = new FrameTimeBudget(MaxUploadMillisecondsPerFrame * _frameBudgetScale);
        var uploads = 0;
        foreach (var key in _keyScratch)
        {
            if (budget.IsExpired)
            {
                break;
            }

            bool uploaded;
            bool memoryHeld;
            try
            {
                uploaded = UploadPatch(_ready[key], out memoryHeld);
            }
            catch (Exception ex)
            {
                // A render-thread failure (the fold PSO, the arena upload, a texture resolve) fails this patch only, as
                // a worker failure does (BMT's own): UploadPatch has aborted its cache candidate; the patch is failed
                // (not pending, not drawn, not built again in this load) and the frame goes on, so the capture gate
                // settles and the render loop never sees the exception.
                _ready.Remove(key);
                _memoryDenials.Remove(key);
                _failed.Add(key);
                LogUploadFailureOnce(key, ex);
                continue;
            }

            if (!uploaded)
            {
                if (memoryHeld)
                {
                    // Another patch may reuse an existing hole or ring region without a birth.
                    continue;
                }
                break; // pending retirements hold the cache's admission; retry next frame
            }

            _ready.Remove(key);
            _memoryDenials.Remove(key);
            uploads++;
        }

        _keyScratch.Clear();
        return uploads;
    }

    /// <summary>
    ///     Uploads one built patch into one arena range and resolves its texture descriptors, as
    ///     <c>TerrainRenderer12.UploadBuiltCell</c> uploads a cell. Records on the current command list.
    /// </summary>
    /// <param name="patch">Exact completed patch from the current world generation.</param>
    /// <param name="memoryHeld">True for routine physical backpressure, allowing later zero-birth patches a turn.</param>
    /// <returns>False while physical policy or pending retirements prevent admission.</returns>
    private bool UploadPatch(TerrainLodPatch patch, out bool memoryHeld)
    {
        memoryHeld = false;
        ResourceResidencyEntry<(int gx, int gy), GpuTerrainCellResources12>? candidate = null;
        try
        {
            var quads = patch.BlendQuadCount;
            var blendUshorts = checked(patch.Vertices.Length * quads * TerrainBlendWeightPacking.SlotsPerQuad);
            var vertexBytes = checked(patch.Vertices.Length * TerrainVertex.SizeInBytes);
            var blendBytes = checked(blendUshorts * sizeof(ushort));
            if (!CanPrepareGeometry(patch, vertexBytes, blendBytes))
            {
                memoryHeld = true;
                return false;
            }
            // Physical admission precedes pipeline work, packing and the cache candidate.
            EnsurePipeline(patch.BlendQuadCount);
            TerrainCellCpuBuilder.PopulateBlendWeights(patch.TextureSet, _blendWeightScratch, TerrainLodPatchKey.GridSize,
                quads);
            var bytes = GpuResourceFootprint.ArenaSubAllocationBytes(vertexBytes, blendBytes);
            if (!_cache.TryReserve(patch.Key.CacheKey, bytes, out candidate))
            {
                return false;
            }

            var geometry = candidate.Resource.AcquireGeometry(retain => _terrainArena.Upload(
                _recorder.CommandList,
                _deletionQueue,
                MemoryMarshal.AsBytes<TerrainVertex>(patch.Vertices),
                MemoryMarshal.AsBytes<ushort>(_blendWeightScratch.AsSpan(0, blendUshorts)),
                debugTag: null, retainAllocation: retain));

            var textureIndices = TerrainDrawBindings12.ResolveSlotTextureIndices(
                _textureResolver, patch.TextureSet, out var diffuseTextureEntries, out var normalTextureEntries);

            var entry = new CachedCellMesh12
            {
                Geometry = geometry,
                Grid = patch.Grid,
                HeightBounds = patch.HeightBounds,
                BlendQuadCount = quads,
                TextureIndices = textureIndices,
                DiffuseTextureEntries = diffuseTextureEntries,
                NormalTextureEntries = normalTextureEntries,
            };
            _cache.Complete(candidate, entry);
            _resident[patch.Key] = bytes;
            return true;
        }
        catch (GpuGeometryMemoryHeldException)
        {
            if (candidate is not null)
            {
                _cache.Abort(candidate);
            }
            memoryHeld = true;
            return false;
        }
        catch
        {
            if (candidate is not null)
            {
                _cache.Abort(candidate);
            }

            throw;
        }
    }

    /// <summary>Defers one exact completed patch without repeating an unchanged physical plan.</summary>
    /// <param name="patch">Current world patch whose identity owns this pending upload.</param>
    /// <param name="vertexBytes">Packed vertex stream length.</param>
    /// <param name="blendBytes">Packed blend stream length.</param>
    /// <returns>Whether existing reuse or measured new births fit the current hold.</returns>
    private bool CanPrepareGeometry(TerrainLodPatch patch, long vertexBytes, long blendBytes)
    {
        if (_memoryDenials.TryGetValue(patch.Key, out var denial) &&
            denial.IsCurrent(patch, _terrainArena.MemoryAdmissionStamp))
        {
            return false;
        }
        if (_terrainArena.CanUpload(vertexBytes, blendBytes))
        {
            _memoryDenials.Remove(patch.Key);
            return true;
        }
        if (denial is null)
        {
            denial = new GeometryMemoryDenial();
            _memoryDenials.Add(patch.Key, denial);
        }
        denial.Record(patch, _terrainArena.MemoryAdmissionStamp);
        return false;
    }

    /// <summary>The color PSO for a patch of <paramref name="blendQuadCount" /> weight quads, built on first use.</summary>
    private ID3D12PipelineState EnsurePipeline(int blendQuadCount)
    {
        var quads = Math.Clamp(blendQuadCount, 1, TerrainVertexLayout.MaxBlendQuads);
        if (_colorPsoByQuads[quads] is { } existing)
        {
            return existing;
        }

        // The mirror twin BuildColorPipelineStates also makes is never bound: this lane has no mirror pass (T9).
        var (pso, _) = TerrainPipelineFactory12.BuildColorPipelineStates(
            _gpu,
            _pipelineResources,
            quads,
            TerrainPipelineFactory12.CompileLodVertexShader(quads),
            TerrainPipelineFactory12.CompilePixelShader(quads),
            TerrainVertexLayout.ElementsFor(quads));
        _colorPsoByQuads[quads] = pso;
        Log.Info("TerrainLodRenderer12: built distant terrain pipeline for {0}-quad patches.", quads);
        return pso;
    }

    /// <summary>Starts one patch build on a worker that owns its own reader over the BTD.</summary>
    private void StartBuildTask(TerrainLodPatchKey key)
    {
        var path = _btdPath!;
        int generation;
        lock (_completedLock)
        {
            generation = _loadGeneration;
        }

        _inFlightKeys.Add(key);
        Interlocked.Increment(ref _activeBuildTasks);
        var task = Task.Run(() =>
        {
            try
            {
                TerrainLodPatch patch;
                // BtdFile is thread-affine (its tile cache): one reader per build, memory-mapped, so a second mapping
                // of the same file costs address space only. The injector's BtdHeightSource is never touched.
                using (var btd = new BtdFile(path))
                {
                    patch = TerrainLodPatchBuilder.Build(btd, key, WorldGridConstants.CellSize, CancellationToken.None);
                }

                // Warm this width's bytecode here, off the render thread, as TerrainRenderer12's builds do.
                TerrainPipelineFactory12.CompileLodVertexShader(patch.BlendQuadCount);
                TerrainPipelineFactory12.CompilePixelShader(patch.BlendQuadCount);
                StoreBuildResult(key, generation, patch);
            }
            catch (Exception ex)
            {
                // Never rethrown: the render thread sees only a failed patch (not pending, not drawn).
                LogWorkerFailureOnce(key, generation, ex);
                StoreBuildResult(key, generation, null);
            }
            finally
            {
                Interlocked.Decrement(ref _activeBuildTasks);
            }
        });

        _buildTasks.Add(task);
    }

    private void StoreBuildResult(TerrainLodPatchKey key, int generation, TerrainLodPatch? patch)
    {
        lock (_completedLock)
        {
            if (generation != _loadGeneration)
            {
                return; // built for a previous world load: drop
            }

            _completed[key] = patch;
        }
    }

    private void LogUploadFailureOnce(TerrainLodPatchKey key, Exception ex)
    {
        if (_uploadFailureLogged)
        {
            return;
        }

        _uploadFailureLogged = true;
        Log.Warn("TerrainLodRenderer12: distant terrain patch {0} failed to upload ({1}); failed patches are not " +
                 "drawn in this world load and further upload failures are not logged: {2}",
            key, ex.GetType().Name, ex.Message);
    }

    private void LogWorkerFailureOnce(TerrainLodPatchKey key, int generation, Exception ex)
    {
        lock (_completedLock)
        {
            if (generation != _loadGeneration)
            {
                return;
            }
        }

        if (Interlocked.Exchange(ref _workerFailureLogged, 1) == 0)
        {
            Log.Warn("TerrainLodRenderer12: distant terrain patch {0} failed to build ({1}); failed patches are not " +
                     "drawn in this world load and further failures are not logged: {2}",
                key, ex.GetType().Name, ex.Message);
        }
    }

    /// <summary>Creates the eight index buffers on the first draw (a command list is needed).</summary>
    private void EnsureIndexBuffers(ID3D12GraphicsCommandList cmd)
    {
        for (var slot = 0; slot < IndexBufferCount; slot++)
        {
            if (_indexBuffers[slot] is not null)
            {
                continue;
            }

            var buffer = GpuMeshBufferFactory12.CreateDefaultBuffer(
                _gpu,
                cmd,
                _deletionQueue,
                new ReadOnlySpan<ushort>(_indexData[slot]),
                ResourceStates.IndexBuffer);
            _indexBuffers[slot] = buffer;
            _indexViews[slot] = GpuMeshBufferFactory12.IndexBufferViewOf(buffer);
            _indexFootprints[slot]?.Dispose();
            _indexFootprints[slot] = GpuFixedFootprintTracker12.LocalInstance.Add(
                "terrain-lod-ib",
                GpuResourceFootprint.CommittedBufferBytes((long)buffer.Description.Width));
        }
    }

    /// <summary>Transfers each index buffer once to the deferred-release queue; a failed transfer stays retryable.</summary>
    private void RetireIndexBuffers()
    {
        for (var slot = 0; slot < IndexBufferCount; slot++)
        {
            if (_indexBuffers[slot] is { } buffer)
            {
                _deletionQueue.EnqueueDispose(buffer);
                _indexBuffers[slot] = null;
            }
        }
    }

    private void DisposeIndexFootprints()
    {
        for (var slot = 0; slot < IndexBufferCount; slot++)
        {
            _indexFootprints[slot]?.Dispose();
            _indexFootprints[slot] = null;
        }
    }

    /// <summary>Observes all outstanding patch builds without pumping the UI message loop.</summary>
    private void DrainBuildTasksForDispose()
    {
        var pending = _buildTasks.PendingCount;
        if (pending > 0)
        {
            Log.Info("TerrainLodRenderer12: waiting for {0} build task(s) during dispose.", pending);
        }

        // Non-pumping drain (dispose runs on the UI thread); faulted tasks are observed and logged.
        _buildTasks.WaitForDrainLogged();
    }

    /// <summary>Rejects foreign-thread disposal before stopping workers or releasing native resources.</summary>
    private void VerifyAccess()
    {
        if (Environment.CurrentManagedThreadId != _threadId)
        {
            throw new InvalidOperationException("Distant terrain resources belong to their creating thread.");
        }
    }

    private long StartTiming() => DetailedProfilingEnabled ? Stopwatch.GetTimestamp() : 0;

    private static double ElapsedMilliseconds(long started) =>
        started == 0 ? 0 : Stopwatch.GetElapsedTime(started).TotalMilliseconds;
}
#endif
