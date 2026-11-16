#if WINDOWS_GUI
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Land.Btd;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Orchestration;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Core.WorldData.ObjectLod;
using BethesdaMultitool.Core.WorldData.TerrainClipmap;
using BethesdaMultitool.Core.WorldData.TerrainLod;
using Slfx77.Multitool.Core.Lifetime;
using Slfx77.Multitool.WinUI.Direct3D12.Shaders;
using Vortice.Direct3D;
using Vortice.Direct3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     Fallout 76's ground as the game draws it (FO76-CLIPMAP-DRAW K2, design r2 3.1, 4.1, 5.6 to 5.8, 6.2): five
///     nested grids of ground drawn from textures by one fixed patch, in every Fallout 76 perspective frame where they
///     are loaded, in place of the near terrain (the projection modes, the 3D export, the 2D map and the command-line
///     captures keep the near ground). This class records the passes; it creates no native resource itself: every
///     texture, list, staging region and index buffer is <see cref="GpuTerrainClipmapStore12" />'s (addendum B1), and
///     every decision that can run headless is the pure classes' (<see cref="TerrainClipmapResidency" />,
///     <see cref="TerrainClipmapWidthPlan" />, <see cref="TerrainClipmapViewCut" />,
///     <see cref="TerrainClipmapViewPolicy" />, <see cref="TerrainClipmapLevelData" />).
///     <list type="bullet">
///         <item>
///             A live frame (<see cref="Update" />, part C R2 and R3): the store's world uploads first; then the
///             game-width set's residency, EVERY frame and first (plan, release with the bytes the store's ring can
///             still serve, copy every released band, switch); then the width plan; then the wider set's residency and
///             the candidate's, each offered the ring bytes that are left. A band whose reservation fails stops the
///             copies of that residency for the frame (its level is hidden by the residency, never torn and never a
///             failure). Then ONE set is chosen for the frame by <see cref="TerrainClipmapViewPolicy.DrawsWiderSet" />
///             (the wider set only once it has drawn whole for
///             <see cref="TerrainClipmapViewPolicy.WiderSetSettleFrames" /> live frames in a row, review BEH-6), and
///             every pass of the frame (color, shadow, mirror) draws that set.
///         </item>
///         <item>
///             Passes (R2-30): each builds its own instance list with <see cref="TerrainClipmapViewCut.Cut" /> from
///             its own camera, aspect and far plane into its own upload list (the live color pass in
///             <see cref="PrepareLivePass" />, the mirror, the GUI and profiler captures; the shadow pass passes no
///             outline: the ring and the level-4 clamp only, the light's frustum clips on the GPU). A list is written
///             at most once a recording (the GPU reads it in place); the shadow pass's cascades reuse theirs.
///         </item>
///         <item>
///             Reads: the bands of a released level are read on the render thread with the world's own
///             <see cref="BtdFile" /> in the frame that copies them (part C R2 releases a strip level only for that
///             frame; the residency exposes no band before its release, so a worker cannot read ahead). The bands of
///             PROGRESSIVE (hidden) levels stop when the frame's time budget is spent and continue next frame
///             (<see cref="TerrainClipmapBandPacing" />: the near terrain's 2.0 ms, scaled by the frame time); a strip
///             level released for the frame is always copied whole in it (review BEH-1).
///         </item>
///         <item>
///             Memory (addendum B7, part B C5): <see cref="MemoryDemandComplete" />,
///             <see cref="MemoryAdmissionHeld" />, <see cref="MemoryBudgetUnreachable" /> (always false),
///             <see cref="MemoryRetirementPending" />, <see cref="MemoryChargeRetirementPending" /> (the one the
///             memory policies read, review BEH-4) and <see cref="MemoryDemandRevision" />, read by the window's
///             ground policy only. Settlement (B8):
///             <see cref="LastStats" /> and <see cref="StatsFor" />.
///         </item>
///     </list>
///     Thread use: construction, <see cref="LoadWorld" />, every pass and <see cref="Dispose" /> run on the world
///     rendering thread that created the renderer.
/// </summary>
internal sealed class TerrainClipmapRenderer12 : IDisposable
{
    private const uint PerFrameByteSize = 64; // float4x4 viewProj (b0)

    private const uint DrawBlockBytes = TerrainPipelineFactory12.ClipmapDrawConstantsBytes; // b1, 1,392 bytes

    // Terrain diffuse repeats per exterior cell: TerrainRenderer12's DiffuseTileRepeatsPerCell, so the grids tile
    // their land textures as the near ground does.
    private const float DiffuseTileRepeatsPerCell = 8f;

    private const int LevelCount = TerrainClipmapLayout.LevelCount;

    private const int GameWidth = TerrainClipmapFrame.GameLevel0Width;

    private const int PassCount = (int)GpuTerrainClipmapPass.ProfilerCapture + 1;

    private static readonly Logger Log = Logger.Instance;

    private readonly GpuCommandRecorder12 _recorder;
    private readonly GpuRingBuffer12 _ringBuffer;
    private readonly GpuDescriptorHeapAllocator12 _cbvSrvUavHeap;
    private readonly TerrainTextureResolver12 _textureResolver;
    [SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed",
        Justification = "Dispose transfers this owner to _retiredResources after the store; failed releases remain retryable.")]
    private readonly ShaderPipelineResources _pipelineResources;
    private readonly ID3D12PipelineState _colorPso;
    private readonly ID3D12PipelineState _mirrorPso;
    [SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed",
        Justification = "Borrowed from _pipelineResources; the pipeline family owns and retires this PSO.")]
    private readonly ID3D12PipelineState _shadowPso;
    [SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed",
        Justification = "Dispose transfers this owner to _retiredResources, which retains and retries failed releases.")]
    private readonly GpuTerrainClipmapStore12 _store;
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private readonly TerrainClipmapBandData _bandData = new();

    // One list per pass and frame slot (the store's); a recording writes each at most once.
    private readonly bool[] _cutRecorded = new bool[PassCount];
    private readonly ulong[] _cutRecording = new ulong[PassCount];
    private readonly TerrainClipmapCutResult[] _cutResults = new TerrainClipmapCutResult[PassCount];
    private readonly SetState?[] _cutStates = new SetState?[PassCount];
    private readonly bool[] _repeatPassLogged = new bool[PassCount];

    private RetiredResourceDisposal? _retiredResources;
    private bool _disposed;

    // One world load (render thread).
    private bool _worldLoaded;
    [SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed",
        Justification = "Unload disposes the reader; Dispose transfers it to _retiredResources for retryable cleanup.")]
    private BtdFile? _btd;
    private TerrainClipmapLayout? _layout;
    private TerrainClipmapTextureSets? _sets;
    private TerrainClipmapTextureEntries<GpuTextureCache12.Entry>? _entries;
    private uint[] _slotDiffuse = [];
    private float _minHeight;
    private float _maxHeight;
    private TerrainClipmapWidthPlan _widthPlan = new();
    private SetState? _game;
    private SetState? _wider;
    private SetState? _candidate;
    private bool _blockFailureLogged;

    // The wider set's consecutive live frames drawn whole (review BEH-6), for the set counted.
    private SetState? _widerCounted;
    private int _widerWholeFrames;

    // The progressive bands' per-frame time budget (review BEH-1), scaled as TerrainLodRenderer12 scaled its own.
    private FrameTimeBudget _progressiveBudget;
    private long _lastFrameTimestamp;
    private double _smoothedFrameSeconds;

    // The last live frame's choice (every pass draws it) and its live color pass.
    private SetState? _liveChoice;
    private int _liveChoiceVersion = -1;
    private int _liveChoiceHidden = -1;
    private TerrainClipmapFrame? _liveFrame;
    private double _cameraX;
    private double _cameraY;
    private SetState? _livePassState;
    private TerrainClipmapFrame? _livePassFrame;
    private int _livePassWritten;
    private ulong _livePassRecording;
    private bool _livePassReady;

    private int _requestedLevel0Width;
    private bool _showTextures = true;

    /// <summary>
    ///     Creates the grids' pipeline family (color, mirror, shadow) and their empty store on the world rendering
    ///     thread, with the same borrowed objects as the near terrain, whose texture resolver it shares.
    /// </summary>
    /// <param name="gpu">Borrowed device retained until disposal succeeds.</param>
    /// <param name="recorder">Borrowed recorder whose submissions the caller retires before disposal.</param>
    /// <param name="ringBuffer">Borrowed per-frame constant buffer allocator.</param>
    /// <param name="rootSignature">World root shared with the other renderers; the grids own their family.</param>
    /// <param name="cbvSrvUavHeap">Borrowed world descriptor allocator.</param>
    /// <param name="deletionQueue">Borrowed deferred release queue (the store's retirements ride it).</param>
    /// <param name="textureResolver">The near terrain's texture resolver, borrowed and shared.</param>
    /// <param name="level0Width">Level 0's requested width (Ground detail; 1,024 is the game's).</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The width is not a power of two from 1,024 to 16,384.</exception>
    public TerrainClipmapRenderer12(
        GpuDevice12 gpu,
        GpuCommandRecorder12 recorder,
        GpuRingBuffer12 ringBuffer,
        GpuRootSignature12 rootSignature,
        GpuDescriptorHeapAllocator12 cbvSrvUavHeap,
        GpuDeletionQueue12 deletionQueue,
        TerrainTextureResolver12 textureResolver,
        int level0Width = GameWidth)
    {
        ArgumentNullException.ThrowIfNull(gpu);
        ArgumentNullException.ThrowIfNull(recorder);
        ArgumentNullException.ThrowIfNull(ringBuffer);
        ArgumentNullException.ThrowIfNull(rootSignature);
        ArgumentNullException.ThrowIfNull(cbvSrvUavHeap);
        ArgumentNullException.ThrowIfNull(deletionQueue);
        ArgumentNullException.ThrowIfNull(textureResolver);
        _ = TerrainClipmapMemoryPlan.CellsFromLevel0Width(level0Width);
        _recorder = recorder;
        _ringBuffer = ringBuffer;
        _cbvSrvUavHeap = cbvSrvUavHeap;
        _textureResolver = textureResolver;
        _requestedLevel0Width = level0Width;
        try
        {
            _pipelineResources =
                rootSignature.CreatePipelineResources(TerrainPipelineFactory12.ClipmapPipelineCapacity);
            (_colorPso, _mirrorPso) = TerrainPipelineFactory12.BuildClipmapColorPipelineStates(gpu, _pipelineResources);
            _shadowPso = TerrainPipelineFactory12.BuildClipmapShadowPipelineState(_pipelineResources);
            _store = new GpuTerrainClipmapStore12(gpu, cbvSrvUavHeap, deletionQueue);
        }
        catch
        {
            // No command recording occurs during construction. Roll back in dependency order.
            var rollback = new RetiredResourceDisposal();
            rollback.Add(_store, "terrain grid construction store");
            rollback.Add(_pipelineResources, "terrain grid construction pipeline family", 1);
            rollback.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     The grids' counters (addendum B8), reset by every <see cref="Update" />: <c>NewUploads</c> (bands copied
    ///     this frame), <c>TerrainClipmapLevelsPending</c> (<see cref="LevelsPendingFor" /> of the live camera),
    ///     <c>TerrainDemandIncomplete</c>, the three texture terms of the shared resolver; the live color pass adds
    ///     <c>TerrainDraws</c> (patches listed), <c>TerrainQuadrantDraws</c> (draw calls) and
    ///     <c>TerrainDrawsTruncated</c>. A capture pass sets its own draws and truncation.
    /// </summary>
    public WorldRenderStats LastStats { get; } = new();

    /// <summary>When true, <see cref="Update" /> and <see cref="Render" /> time their segments.</summary>
    public bool DetailedProfilingEnabled { get; set; }

    /// <summary>
    ///     True while a world is loaded and its game-width floor exists
    ///     (<see cref="TerrainClipmapViewPolicy.ClipmapLoaded" />; part B C4: a failed bootstrap is not loaded).
    /// </summary>
    public bool IsLoaded =>
        !_disposed && TerrainClipmapViewPolicy.ClipmapLoaded(_worldLoaded, _store.HasFailedBootstrap);

    /// <summary>
    ///     The farthest drawn patch corner from the last live camera in the XY plane (the drawn frame's
    ///     <see cref="TerrainClipmapFrame.Reach" />); 0 while nothing is drawn. The far plane takes it through
    ///     <see cref="TerrainClipmapViewPolicy.PerspectiveFarPlane" />.
    /// </summary>
    public float Reach => _liveFrame is null ? 0f : (float)_liveFrame.Reach;

    /// <summary>
    ///     The sun shadow map's content version (design 11): advanced when the drawn set changes, when one of its
    ///     levels switches or is hidden or shown, and at every world load and unload.
    /// </summary>
    public int ContentVersion { get; private set; }

    /// <summary>The level-0 width of the set the last live frame drew (the effective width; 1,024 otherwise).</summary>
    public int Level0Width => _liveChoice?.Set.Level0Width ?? GameWidth;

    /// <summary>
    ///     The level-0 width last asked for (<see cref="SetLevel0Width" />: the policy's effective cells through
    ///     <see cref="TerrainClipmapMemoryPlan.Level0WidthFromCells" />).
    /// </summary>
    public int RequestedLevel0Width => _requestedLevel0Width;

    /// <summary>The levels the last live frame's set draws (hidden and absent levels left out).</summary>
    public int DrawnLevelCount => _liveFrame?.DrawnLevels.Count ?? 0;

    /// <summary>The last live color pass's cut: patches kept per level, written and truncated.</summary>
    public TerrainClipmapCutResult LastLiveCut { get; private set; }

    /// <summary>The far value the last live color pass cut with ("BMT's far plane", design 5.7, until R-FAR).</summary>
    public float LastFarPlane { get; private set; }

    /// <summary>The "vertex colors" debug toggle; the grids carry no color before the tint (K3).</summary>
    public bool ShowVertexColors { get; private set; } = true;

    /// <summary>
    ///     True once the last live <see cref="Update" /> enumerated the whole demand at the current width: the floor
    ///     exists, its land textures are resolved and the wider set's admission was checked. Independent of the
    ///     full-detail radius.
    /// </summary>
    public bool MemoryDemandComplete { get; private set; }

    /// <summary>
    ///     True when the last live frame's prepared work was refused by the live hold: a wider set the store did not
    ///     admit, or a land texture the texture cache holds (addendum B7, A9). A band waiting for ring space under no
    ///     hold is ordinary progress, not held.
    /// </summary>
    public bool MemoryAdmissionHeld { get; private set; }

    /// <summary>
    ///     Always false: the store has no hard byte cap (the near terrain's comes from its planned cell budget; the
    ///     grids' sets are fixed by their width), so no demand is ever unreachable (addendum B7).
    /// </summary>
    [SuppressMessage("Performance", "CA1822:Mark members as static",
        Justification = "Keeps the renderer's instance memory-status contract; clipmap stores have no hard budget and always report false.")]
    public bool MemoryBudgetUnreachable => false;

    /// <summary>Whether a texture, list, staging region or ring still awaits retirement (the store's, B5.3).</summary>
    public bool MemoryRetirementPending => !_disposed && _store.MemoryRetirementPending;

    /// <summary>
    ///     Whether a retirement that returns a charge is pending: a texture, list, table or the ring itself, or a
    ///     failed native release, NOT staged band copies alone (the store's, review BEH-4). The memory policies read
    ///     this one, so a filling or moving set does not keep them from stepping down.
    /// </summary>
    public bool MemoryChargeRetirementPending => !_disposed && _store.MemoryChargeRetirementPending;

    /// <summary>
    ///     The grids' own demand revision (part B C5): advanced at every world load and unload, when the width asked
    ///     for changes, and when the residency of the set asked for adopts a camera step that changes a target. The
    ///     ground policy is observed with it and shares no revision with the radius policy.
    /// </summary>
    public long MemoryDemandRevision { get; private set; }

    /// <summary>
    ///     True when the latest <see cref="RenderShadowDepth" /> reached an authoritative answer (nothing to draw
    ///     included); false only when its constant buffers could not be allocated.
    /// </summary>
    public bool LastShadowReplayCompleted { get; private set; }

    /// <summary>The near terrain's debug toggles, applied to the grids alike.</summary>
    /// <param name="showTextures">Diffuse land textures on (off: BMT's untextured terrain color).</param>
    /// <param name="showVertexColors">The vertex-color lane (no effect before the tint, K3).</param>
    public void SetDebugModes(bool showTextures, bool showVertexColors)
    {
        _showTextures = showTextures;
        ShowVertexColors = showVertexColors;
    }

    /// <summary>
    ///     Asks for a level-0 width (the window's Ground detail policy: its effective cells through
    ///     <see cref="TerrainClipmapMemoryPlan.Level0WidthFromCells" />, review C-5). Applied by the next
    ///     live <see cref="Update" /> through <see cref="TerrainClipmapWidthPlan" /> (part B C3); the game-width set
    ///     stays loaded whatever the width.
    /// </summary>
    /// <param name="level0Width">A power of two from 1,024 to 16,384.</param>
    /// <exception cref="ArgumentOutOfRangeException">The width is out of range.</exception>
    public void SetLevel0Width(int level0Width)
    {
        _ = TerrainClipmapMemoryPlan.CellsFromLevel0Width(level0Width);
        if (level0Width != _requestedLevel0Width)
        {
            Log.Info("TerrainClipmapRenderer12: Fallout 76 ground asked at a level 0 of {0} texels ({1} cells).",
                level0Width, level0Width / TerrainClipmapMemoryPlan.TexelsPerFullDetailCell);
        }

        _requestedLevel0Width = level0Width;
    }

    /// <summary>
    ///     Publishes the live physical hold to the store (addendum B2.1, from the window's texture admission update):
    ///     <paramref name="enabled" /> false for every exact pass.
    /// </summary>
    /// <param name="enabled">Adaptive live perspective frame.</param>
    /// <param name="growthBlocked">Whether current pressure holds new physical growth.</param>
    public void SetLiveMemoryAdmission(bool enabled, bool growthBlocked)
    {
        VerifyAccess();
        if (_disposed)
        {
            return;
        }

        _store.SetLiveMemoryAdmission(enabled, growthBlocked);
    }

    /// <summary>
    ///     Loads a world: opens its terrain file (kept open for the band reads), refuses a Starfield-style file
    ///     (<see cref="TerrainLodWorldSupport.Refusal" />) or a <c>.lod</c> grid the layout cannot use, builds the
    ///     quadrant map and texture-set table, and bootstraps the store's game-width floor with live admission off
    ///     (part B C1). A refusal or a failed bootstrap logs one line and leaves <see cref="IsLoaded" /> false, so the
    ///     near ground draws. Any earlier world is unloaded first.
    /// </summary>
    /// <param name="btdPath">The loose <c>Data\Terrain\&lt;EditorID&gt;.btd</c>.</param>
    /// <param name="settings">The world's <c>.lod</c> grid.</param>
    public void LoadWorld(string btdPath, ObjectLodSettings settings)
    {
        VerifyAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrEmpty(btdPath);
        Unload();

        BtdFile? btd = null;
        TerrainClipmapLayout layout;
        TerrainClipmapTextureSets sets;
        BtdFile opened;
        try
        {
            btd = new BtdFile(btdPath);
            var refusal = TerrainLodWorldSupport.Refusal(btd.IsStarfield);
            if (refusal is not null)
            {
                Log.Warn("TerrainClipmapRenderer12: Fallout 76 ground off for {0}: {1}; the near ground draws instead.",
                    btdPath, refusal);
                btd.Dispose();
                return;
            }

            layout = new TerrainClipmapLayout(settings, btd.SampleResolutionX, btd.SampleResolutionY);
            sets = TerrainClipmapTextureSets.Build(btd);
            opened = btd;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                                       or ArgumentOutOfRangeException or NotSupportedException)
        {
            Log.Warn("TerrainClipmapRenderer12: Fallout 76 ground off, the terrain file {0} could not be used: {1}; " +
                     "the near ground draws instead.", btdPath, ex.Message);
            btd?.Dispose();
            return;
        }

        if (sets.TextureSlotCount > TerrainPipelineFactory12.ClipmapTextureSlotLimit)
        {
            Log.Warn("TerrainClipmapRenderer12: Fallout 76 ground off for {0}: {1} texture slots, the grids map at " +
                     "most {2}; the near ground draws instead.", btdPath, sets.TextureSlotCount,
                TerrainPipelineFactory12.ClipmapTextureSlotLimit);
            opened.Dispose();
            return;
        }

        _worldLoaded = true;
        unchecked
        {
            MemoryDemandRevision++;
            ContentVersion++;
        }

        if (!_store.Bootstrap(sets.QuadrantsX, sets.QuadrantsY, sets.QuadrantMapTexels(), sets.TableTexels()))
        {
            // Part B C4: a failure, never held or pending; only a new world load retries. Logged once, here.
            Log.Error(
                "Fallout 76 ground: the game-width grids could not be created ({0}); the near ground draws instead",
                _store.BootstrapFailure);
            opened.Dispose();
            return;
        }

        _btd = opened;
        _layout = layout;
        _sets = sets;
        _minHeight = opened.MinHeight;
        _maxHeight = opened.MaxHeight;
        _widthPlan = new TerrainClipmapWidthPlan();
        _game = CreateSetState(_store.GameWidthSet!);
        LastStats.Reset();
        LastStats.TerrainDemandIncomplete = true;
        LastStats.TerrainClipmapLevelsPending = LevelCount;
        Log.Info("TerrainClipmapRenderer12: Fallout 76 ground from {0}: five grids, BMT's per-texel texture mix " +
                 "(the game's height blend not read), no color tint yet", btdPath);
    }

    /// <summary>
    ///     Forgets the world: the store retires every set, list, table and its ring through the deletion queue (charges
    ///     kept until each release, B5.3), the terrain file closes and the stats reset. A no-op after
    ///     <see cref="Dispose" />.
    /// </summary>
    public void Unload()
    {
        VerifyAccess();
        if (_disposed)
        {
            return;
        }

        _store.UnloadWorld();
        _btd?.Dispose();
        _btd = null;
        _layout = null;
        _sets = null;
        _entries = null;
        _slotDiffuse = [];
        _game = null;
        _wider = null;
        _candidate = null;
        _widerCounted = null;
        _widerWholeFrames = 0;
        _widthPlan = new TerrainClipmapWidthPlan();
        _liveChoice = null;
        _liveChoiceVersion = -1;
        _liveChoiceHidden = -1;
        _liveFrame = null;
        _livePassState = null;
        _livePassFrame = null;
        _livePassReady = false;
        Array.Clear(_cutRecorded);
        Array.Clear(_cutStates);
        _blockFailureLogged = false;
        _worldLoaded = false;
        MemoryDemandComplete = false;
        MemoryAdmissionHeld = false;
        LastLiveCut = default;
        LastStats.Reset();
        unchecked
        {
            MemoryDemandRevision++;
            ContentVersion++;
        }
    }

    /// <summary>
    ///     The live color frame's refill (part C R2 and R3): called once in every Fallout 76 perspective frame that
    ///     draws the grids, before the far plane takes <see cref="Reach" /> and before any pass. Records the store's
    ///     copies on the frame's open command list; nothing else ever refills (B6.4).
    /// </summary>
    /// <param name="cameraXY">The live camera point (XY, world units).</param>
    /// <param name="liveMemoryPolicy">Whether this adaptive live pass participates in physical admission.</param>
    /// <param name="liveMemoryGrowthBlocked">Whether existing pressure holds new physical births.</param>
    public void Update(Vector2 cameraXY, bool liveMemoryPolicy = false, bool liveMemoryGrowthBlocked = false)
    {
        VerifyAccess();
        if (_disposed)
        {
            return;
        }

        ReleaseRetiredGeometry();
        _store.SetLiveMemoryAdmission(liveMemoryPolicy, liveMemoryPolicy && liveMemoryGrowthBlocked);
        LastStats.Reset();
        MemoryDemandComplete = false;
        MemoryAdmissionHeld = false;
        _livePassReady = false;
        if (!IsLoaded || _btd is null || _game is null)
        {
            return;
        }

        var started = StartTiming();
        LastStats.TerrainDemandIncomplete = true;
        _textureResolver.ResetFrameStats();
        _cameraX = cameraXY.X;
        _cameraY = cameraXY.Y;
        var entries = _entries ??= ResolveTextureEntries();
        ApplyRequestedWidth();

        var cmd = _recorder.CommandList;
        var uploadStarted = StartTiming();
        StartProgressiveBudget();
        var uploads = 0;
        var growthHeld = false;
        var demandEnumerated = false;
        if (_store.StageWorldUploads(cmd))
        {
            demandEnumerated = true;
            uploads += RunResidency(cmd, _game);
            growthHeld = AdvanceWidths();
            if (_wider is { } wider)
            {
                uploads += RunResidency(cmd, wider);
            }

            if (_candidate is { } candidate)
            {
                uploads += RunResidency(cmd, candidate);
            }
        }

        LastStats.MeshBuildUploadMilliseconds = ElapsedMilliseconds(uploadStarted);
        LastStats.NewUploads = uploads;
        ChooseSet();

        var texturesHeld = liveMemoryPolicy && liveMemoryGrowthBlocked && _showTextures &&
                           entries.AnyHeld(_textureResolver.IsLiveAdmissionHeld);
        MemoryAdmissionHeld = liveMemoryPolicy && (growthHeld || texturesHeld);

        // Review C-4: complete only in a frame whose width plan ran (the world uploads staged, AdvanceWidths checked
        // the wider set's admission).
        MemoryDemandComplete = demandEnumerated;

        LastStats.TextureCacheMisses = _textureResolver.FrameCacheMisses;
        LastStats.TextureCompressedUploads = _textureResolver.FrameCompressedTextureUploads;
        LastStats.TextureRgbaFallbackUploads = _textureResolver.FrameRgbaTextureUploads;
        LastStats.TextureQueuedResolves = _textureResolver.FrameQueuedTextureResolves;
        LastStats.TextureActiveResolves = _textureResolver.FrameActiveTextureResolves;
        LastStats.TexturePendingResolves = _textureResolver.PendingTextureResolves;
        LastStats.TexturePendingUploads = _textureResolver.PendingTextureUploads;
        LastStats.TerrainClipmapLevelsPending = LevelsPendingFor(cameraXY);
        LastStats.TerrainDemandIncomplete = _store.WorldUploadsPending || RequestedState() is null;
        LastStats.CpuFrameMilliseconds = ElapsedMilliseconds(started);
    }

    /// <summary>
    ///     The live color pass's cut (design 5.7, R2-30): the set this frame drew, its drawn frame for the camera, the
    ///     outline of the live camera with the window's aspect and the frame's far plane, written into the live list.
    ///     Call after the projection is set and before <see cref="Render" />.
    /// </summary>
    /// <param name="camera">The live camera.</param>
    /// <param name="aspect">The live frame's aspect (width / height).</param>
    /// <param name="farPlane">The live frame's far plane ("BMT's far plane").</param>
    public void PrepareLivePass(CameraState camera, float aspect, float farPlane)
    {
        ArgumentNullException.ThrowIfNull(camera);
        VerifyAccess();
        _livePassReady = false;
        _livePassWritten = 0;
        LastStats.TerrainDraws = 0;
        LastStats.TerrainDrawsTruncated = 0;
        LastFarPlane = farPlane;
        if (!TryGetDrawable(out var state) || !IsUsableAspect(aspect))
        {
            return;
        }

        var frame = state.Residency.DrawnFrame(camera.Position.X, camera.Position.Y);
        var outline = BuildOutline(camera.Position, camera.Forward, camera.Up, camera.Right, camera.FovYRadians,
            aspect, farPlane);
        if (!TryCut(GpuTerrainClipmapPass.LiveColor, state, frame, outline, out var cut))
        {
            return;
        }

        LastLiveCut = cut;
        LastStats.TerrainDraws = cut.Written;
        LastStats.TerrainDrawsTruncated = cut.Truncated;
        _livePassState = state;
        _livePassFrame = frame;
        _livePassWritten = cut.Written;
        _livePassRecording = _recorder.RecordingGeneration;
        _livePassReady = true;
    }

    /// <summary>
    ///     Draws the live color pass prepared by <see cref="PrepareLivePass" /> in this recording: b0 the
    ///     view-projection, b1 the grids' per-draw block (the drawn frame's levels, each with the next coarser DRAWN
    ///     level, part C R4), the live list at t8, the store's patch index buffer, one instanced draw.
    /// </summary>
    /// <param name="viewProj">Camera-relative view-projection.</param>
    /// <param name="renderOrigin">The absolute world origin the levels' origins are taken against.</param>
    /// <returns>The patches drawn.</returns>
    public int Render(Matrix4x4 viewProj, Vector3 renderOrigin)
    {
        VerifyAccess();
        if (!_livePassReady || _livePassRecording != _recorder.RecordingGeneration ||
            _livePassState is not { Set.IsRetired: false } state || _livePassFrame is not { } frame)
        {
            return 0;
        }

        _livePassReady = false;
        var started = StartTiming();
        var drawn = DrawPass(GpuTerrainClipmapPass.LiveColor, state, frame, _livePassWritten, viewProj, renderOrigin,
            _colorPso);
        if (drawn < 0)
        {
            // Ring exhaustion: the listed patches are not drawn this frame (counted, so the census sees it).
            LastStats.TerrainDrawsTruncated += _livePassWritten;
            LastStats.TerrainDraws = 0;
            return 0;
        }

        LastStats.TerrainQuadrantDraws = drawn > 0 ? 1 : 0;
        LastStats.DrawLoopMilliseconds = ElapsedMilliseconds(started);
        return drawn;
    }

    /// <summary>
    ///     A GUI or profiler capture's color pass (design 4.1, R2-30): the set and textures the last live frame left,
    ///     cut with the capture's OWN camera, aspect and far plane into the capture's own list. Never refills.
    /// </summary>
    /// <param name="viewProj">The capture's camera-relative view-projection.</param>
    /// <param name="renderOrigin">The capture's render origin.</param>
    /// <param name="camera">The capture's camera.</param>
    /// <param name="aspect">The capture's aspect (<c>w / (float)h</c>).</param>
    /// <param name="farPlane">The capture's far plane.</param>
    /// <param name="profilerCapture">True for the profiler's capture (its own list).</param>
    /// <returns>The patches drawn.</returns>
    public int RenderCapture(Matrix4x4 viewProj, Vector3 renderOrigin, CameraState camera, float aspect,
        float farPlane, bool profilerCapture = false)
    {
        ArgumentNullException.ThrowIfNull(camera);
        VerifyAccess();
        LastStats.TerrainDraws = 0;
        LastStats.TerrainDrawsTruncated = 0;
        if (!TryGetDrawable(out var state) || !IsUsableAspect(aspect))
        {
            return 0;
        }

        var pass = profilerCapture ? GpuTerrainClipmapPass.ProfilerCapture : GpuTerrainClipmapPass.GuiCapture;
        var frame = state.Residency.DrawnFrame(camera.Position.X, camera.Position.Y);
        var outline = BuildOutline(camera.Position, camera.Forward, camera.Up, camera.Right, camera.FovYRadians,
            aspect, farPlane);
        if (!TryCut(pass, state, frame, outline, out var cut))
        {
            return 0;
        }

        LastStats.TerrainDrawsTruncated = cut.Truncated;
        var drawn = DrawPass(pass, state, frame, cut.Written, viewProj, renderOrigin, _colorPso);
        if (drawn < 0)
        {
            LastStats.TerrainDrawsTruncated += cut.Written;
            return 0;
        }

        LastStats.TerrainDraws = drawn;
        return drawn;
    }

    /// <summary>
    ///     The water mirror's pass (design D10, R2-30): the frame's set with the mirror-winding pipeline, cut with the
    ///     MIRRORED camera (position and view vectors reflected about the water plane) and the mirror target's aspect.
    ///     The caller has bound the mirror target and the mirror's b3 (clip plane). Never refills.
    /// </summary>
    /// <param name="mirrorViewProj">The mirrored camera-relative view-projection.</param>
    /// <param name="renderOrigin">The pass's render origin.</param>
    /// <param name="camera">The unmirrored camera of the frame or capture.</param>
    /// <param name="mirrorPlaneHeight">The water plane's absolute height.</param>
    /// <param name="aspect">The mirror target's aspect.</param>
    /// <param name="farPlane">The pass's far plane.</param>
    /// <returns>The patches drawn.</returns>
    public int RenderMirror(Matrix4x4 mirrorViewProj, Vector3 renderOrigin, CameraState camera,
        float mirrorPlaneHeight, float aspect, float farPlane)
    {
        ArgumentNullException.ThrowIfNull(camera);
        VerifyAccess();
        if (!TryGetDrawable(out var state) || !IsUsableAspect(aspect) || !float.IsFinite(mirrorPlaneHeight))
        {
            return 0;
        }

        var position = camera.Position;
        var forward = camera.Forward;
        var up = camera.Up;
        var mirroredPosition = new Vector3(position.X, position.Y, (2f * mirrorPlaneHeight) - position.Z);
        var mirroredForward = new Vector3(forward.X, forward.Y, -forward.Z);
        var mirroredUp = new Vector3(up.X, up.Y, -up.Z);
        var frame = state.Residency.DrawnFrame(position.X, position.Y);
        var outline = BuildOutline(mirroredPosition, mirroredForward, mirroredUp, camera.Right, camera.FovYRadians,
            aspect, farPlane);
        if (!TryCut(GpuTerrainClipmapPass.Mirror, state, frame, outline, out var cut))
        {
            return 0;
        }

        var drawn = DrawPass(GpuTerrainClipmapPass.Mirror, state, frame, cut.Written, mirrorViewProj, renderOrigin,
            _mirrorPso);
        return Math.Max(drawn, 0);
    }

    /// <summary>
    ///     One sun-shadow cascade (design D10): the frame's set with the shadow pipeline, from a list with no outline
    ///     (the ring and the level-4 clamp; the light's own frustum clips on the GPU), written once a recording and
    ///     reused by every cascade of it. Never refills. <see cref="LastShadowReplayCompleted" /> tells an
    ///     authoritative zero from a cascade that could not be recorded.
    /// </summary>
    /// <param name="lightViewProj">The cascade's camera-relative light view-projection.</param>
    /// <param name="renderOrigin">The render origin the light view-projection is relative to.</param>
    /// <returns>The patches drawn.</returns>
    public int RenderShadowDepth(Matrix4x4 lightViewProj, Vector3 renderOrigin)
    {
        VerifyAccess();
        LastShadowReplayCompleted = false;
        if (!TryGetDrawable(out var state))
        {
            // Nothing is drawn yet (or not loaded): an authoritative zero; ContentVersion re-renders it later.
            LastShadowReplayCompleted = true;
            return 0;
        }

        var frame = state.Residency.DrawnFrame(_cameraX, _cameraY);
        if (!TryCut(GpuTerrainClipmapPass.Shadow, state, frame, null, out var cut))
        {
            return 0;
        }

        var drawn = DrawPass(GpuTerrainClipmapPass.Shadow, state, frame, cut.Written, lightViewProj, renderOrigin,
            _shadowPso);
        if (drawn < 0)
        {
            return 0;
        }

        LastShadowReplayCompleted = true;
        return drawn;
    }

    /// <summary>
    ///     The levels of the set ASKED for whose drawn center differs from the target a camera would give, plus every
    ///     level of it whose textures do not exist yet (design 4.1, addendum B8, part C R3: the gate waits for the
    ///     width asked for, it does not accept the game-width fallback); at least 1 while a wider width is asked for
    ///     and the last live frame drew another set (<see cref="TerrainClipmapGatePending" />). StatsFor and the live
    ///     stats read it. <see cref="TerrainClipmapLayout.LevelCount" /> while no world is loaded.
    /// </summary>
    /// <param name="cameraXY">The camera point (the capture's, for the gate).</param>
    /// <returns>The pending level count.</returns>
    public int LevelsPendingFor(Vector2 cameraXY)
    {
        if (!IsLoaded || _game is null)
        {
            return LevelCount;
        }

        if (RequestedState() is { } state)
        {
            // At least 1 while a wider width is asked for and the live frame still draws another set (the settle
            // frames of review BEH-6): a capture waits for the wide ground, never the fallback (part C R3).
            return TerrainClipmapGatePending.LevelsPending(state.Residency.LevelsPendingFor(cameraXY.X, cameraXY.Y),
                _widthPlan.RequestedWidth > GameWidth, ReferenceEquals(_liveChoice, state));
        }

        // The set asked for is not created yet (awaiting admission): all of its levels are pending.
        var held = 0;
        for (var level = 0; level < LevelCount; level++)
        {
            held += TerrainClipmapMemoryPlan.IsDrawn(level, _widthPlan.RequestedWidth) ? 1 : 0;
        }

        return held;
    }

    /// <summary>
    ///     A snapshot of <see cref="LastStats" /> with <c>TerrainClipmapLevelsPending</c> recomputed for a camera (the
    ///     capture gate's, addendum B9.1).
    /// </summary>
    /// <param name="cameraXY">The capture camera's point.</param>
    /// <returns>A new stats object.</returns>
    public WorldRenderStats StatsFor(Vector2 cameraXY)
    {
        var stats = LastStats.Snapshot();
        stats.TerrainClipmapLevelsPending = LevelsPendingFor(cameraXY);
        return stats;
    }

    /// <summary>
    ///     The reach of the drawn frame for another camera (the capture's far plane, through
    ///     <see cref="TerrainClipmapViewPolicy.PerspectiveFarPlane" />); 0 while nothing is drawn.
    /// </summary>
    /// <param name="cameraXY">The camera point.</param>
    /// <returns>The farthest drawn patch corner in the XY plane.</returns>
    public float ReachFor(Vector2 cameraXY)
    {
        return _liveChoice is { Residency.HasDrawn: true } state
            ? (float)state.Residency.DrawnFrame(cameraXY.X, cameraXY.Y).Reach
            : 0f;
    }

    /// <summary>
    ///     Returns retired native children after the deletion queue's tick, every frame, hidden, unloaded or not
    ///     (addendum B5.2; the store's own sweep).
    /// </summary>
    /// <remarks>Call on the creating thread after advancing the existing GPU retirement queues.</remarks>
    public void ReleaseRetiredGeometry()
    {
        VerifyAccess();
        if (_disposed)
        {
            return;
        }

        _store.ReleaseRetiredGeometry();
    }

    /// <summary>Closes the terrain file and releases the store before the pipeline family.</summary>
    /// <remarks>The caller must prove GPU completion or device removal before calling on the creating thread.</remarks>
    /// <exception cref="InvalidOperationException">Called outside the creating thread.</exception>
    /// <exception cref="AggregateException">A release failed; retain this renderer and retry disposal.</exception>
    public void Dispose()
    {
        VerifyAccess();
        if (!_disposed)
        {
            var retired = new RetiredResourceDisposal();
            retired.Add(_btd, "terrain grid reader");
            retired.Add(_store, "terrain grid store");
            retired.Add(_pipelineResources, "terrain grid pipeline family", 1);
            _retiredResources = retired;
            _disposed = true;
            _btd = null;
            _game = null;
            _wider = null;
            _candidate = null;
            _liveChoice = null;
            _liveFrame = null;
            _livePassState = null;
            _livePassFrame = null;
            _livePassReady = false;
        }

        // The stopped marker prevents rebuilding the release list, but never suppresses a retry.
        _retiredResources!.Dispose();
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

    private static bool IsUsableAspect(float aspect) => float.IsFinite(aspect) && aspect > 0f;

    /// <summary>
    ///     One residency's frame (part C R2): plan, release with the bytes the store's ring can still serve, copy every
    ///     released band (read on this thread, staged by the store, applied and completed), then switch.
    /// </summary>
    /// <returns>The bands copied.</returns>
    private int RunResidency(ID3D12GraphicsCommandList cmd, SetState state)
    {
        var residency = state.Residency;
        if (residency.Plan(_cameraX, _cameraY) && state.Set.Level0Width == _widthPlan.RequestedWidth)
        {
            unchecked
            {
                MemoryDemandRevision++;
            }
        }

        residency.Release(_store.ReservableBytes);
        var copied = 0;
        while (residency.TryPeekBand(out var band))
        {
            // A progressive level is copied as the ring and the frame's time budget allow: stop before reading a band
            // it cannot take now (it continues next frame). A strip level's band never stops here (review BEH-1).
            var progressive = residency.IsProgressive(band.Level);
            if (progressive && TerrainClipmapBandPacing.StopsBefore(progressive, band.StagingBytes,
                    _store.ReservableBytes, _progressiveBudget.IsExpired, StripReleasedPending(residency)))
            {
                break;
            }

            var levelData = state.LevelData[band.Level]!;
            levelData.ReadBand(_btd!, band.TexelX, band.TexelY, band.Width, band.Height, _bandData);
            NoteFailedBlocks(_bandData.Read);
            if (!_store.TryStageBand(cmd, state.Set, band, _bandData))
            {
                // Pending, never a failure: the residency hides the level at its switch (part C R2).
                break;
            }

            levelData.Apply(_bandData);
            residency.CompleteBand();
            copied++;
        }

        var hadDrawn = residency.HasDrawn;
        Span<int> beforeX = stackalloc int[LevelCount];
        Span<int> beforeY = stackalloc int[LevelCount];
        if (hadDrawn)
        {
            foreach (var level in residency.Levels)
            {
                beforeX[level] = residency.DrawnCenter(level, TerrainClipmapAxis.X);
                beforeY[level] = residency.DrawnCenter(level, TerrainClipmapAxis.Y);
            }
        }

        if (residency.TrySwitch())
        {
            LogSwitch(state, beforeX, beforeY, hadDrawn);
        }

        return copied;
    }

    /// <summary>
    ///     Starts the frame's progressive band budget (review BEH-1, design r2 3.1): the near terrain's 2.0 ms scaled
    ///     by the smoothed frame time, exactly as <c>TerrainLodRenderer12.Update</c> scaled its own (HEAD 513b9fd84).
    /// </summary>
    private void StartProgressiveBudget()
    {
        var now = Stopwatch.GetTimestamp();
        if (_lastFrameTimestamp != 0)
        {
            _smoothedFrameSeconds = Core.Resources.StreamingFrameBudgetScaler.SmoothFrameSeconds(
                _smoothedFrameSeconds, Stopwatch.GetElapsedTime(_lastFrameTimestamp, now).TotalSeconds);
        }

        _lastFrameTimestamp = now;
        _progressiveBudget = new FrameTimeBudget(TerrainClipmapBandPacing.BudgetMilliseconds(_smoothedFrameSeconds));
    }

    /// <summary>Whether a released strip level of the residency still has bands to copy this frame.</summary>
    private static bool StripReleasedPending(TerrainClipmapResidency residency)
    {
        foreach (var level in residency.Levels)
        {
            if (residency.IsReleased(level) && !residency.IsProgressive(level) && !residency.IsReady(level))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     One frame of the width plan (part B C3): the store's admission for a wider set, then the plan's actions.
    /// </summary>
    /// <returns>True when a wider set's growth was refused by the live hold this frame.</returns>
    private bool AdvanceWidths()
    {
        var plan = _widthPlan;
        var requested = plan.RequestedWidth;
        var needsAdmission = requested > GameWidth && requested > plan.DrawnWidth && plan.CandidateWidth == 0;
        var canAdmit = needsAdmission && _store.CanAdmitSet(requested);
        var held = needsAdmission && !canAdmit && _store.IsHeld && _store.FailedGrowthWidth != requested;
        var actions = plan.Advance(IsCurrent(_game!), _candidate is { } filling && IsCurrent(filling), canAdmit);

        if ((actions & TerrainClipmapWidthActions.RetireCandidateSet) != 0 && _candidate is { } stale)
        {
            _store.RetireSet(stale.Set);
            _candidate = null;
        }

        if ((actions & TerrainClipmapWidthActions.RetireDrawnWiderSet) != 0 && _wider is { } retired)
        {
            _store.RetireSet(retired.Set);
            _wider = null;
        }

        if ((actions & TerrainClipmapWidthActions.SwitchToRequestedSet) != 0 && _candidate is { } promoted)
        {
            _wider = promoted;
            _candidate = null;
            Log.Info("TerrainClipmapRenderer12: the ground set at {0} texels is drawn from now on.",
                promoted.Set.Level0Width);
        }

        if ((actions & TerrainClipmapWidthActions.CreateRequestedSet) != 0)
        {
            var growth = _store.TryCreateSet(requested, out var set);
            if (growth == GpuTerrainClipmapGrowth.Created && set is not null)
            {
                _candidate = CreateSetState(set);
            }
            else
            {
                // Held: pending, retried next frame. Failed: the store logged it; the width falls back next frame.
                // The plan drops the candidate whose set was not created, keeping the drawn set and the request, so a
                // later Advance may ask for it again (the explicit member of the fix pass, not the old workaround).
                held |= growth == GpuTerrainClipmapGrowth.Held;
                _widthPlan.AbandonCandidate();
            }
        }

        return held;
    }

    /// <summary>The width the plan should want: the one asked for, or the drawn width when that one failed.</summary>
    private void ApplyRequestedWidth()
    {
        var failed = _store.FailedGrowthWidth;
        var wanted = failed != 0 && failed == _requestedLevel0Width ? _widthPlan.DrawnWidth : _requestedLevel0Width;
        if (wanted != _widthPlan.RequestedWidth)
        {
            _widthPlan.Request(wanted);
            unchecked
            {
                MemoryDemandRevision++;
            }
        }
    }

    /// <summary>
    ///     The frame's one set (part C R3, <see cref="TerrainClipmapViewPolicy.DrawsWiderSet" />), its drawn frame for
    ///     the live camera, and the shadow key's content version.
    /// </summary>
    private void ChooseSet()
    {
        var wider = _wider;

        // Review BEH-6: the consecutive live frames, this one included, in which the wider set had drawn with no
        // hidden level; reset when the wider set changes or is retired (null) and whenever a level of it is hidden.
        if (!ReferenceEquals(wider, _widerCounted))
        {
            _widerCounted = wider;
            _widerWholeFrames = 0;
        }

        if (wider is not { Residency.HasDrawn: true, Residency.HiddenLevels: 0 })
        {
            _widerWholeFrames = 0;
        }
        else if (_widerWholeFrames < int.MaxValue)
        {
            _widerWholeFrames++;
        }

        var drawsWider = TerrainClipmapViewPolicy.DrawsWiderSet(_widthPlan.DrawnWidth,
            wider?.Residency.HasDrawn == true, wider?.Residency.HiddenLevels ?? 0, _widerWholeFrames);
        var choice = drawsWider ? wider : _game;
        if (choice is { Residency.HasDrawn: false })
        {
            choice = null;
        }

        var version = choice?.Residency.ContentVersion ?? -1;
        var hidden = choice?.Residency.HiddenLevels ?? -1;
        if (!ReferenceEquals(choice, _liveChoice) || version != _liveChoiceVersion || hidden != _liveChoiceHidden)
        {
            unchecked
            {
                ContentVersion++;
            }
        }

        _liveChoice = choice;
        _liveChoiceVersion = version;
        _liveChoiceHidden = hidden;
        _liveFrame = choice?.Residency.DrawnFrame(_cameraX, _cameraY);
    }

    private bool IsCurrent(SetState state) =>
        state.Residency.HasDrawn && state.Residency.LevelsPendingFor(_cameraX, _cameraY) == 0;

    /// <summary>The state of the set at the width the plan wants, or null while it is not created.</summary>
    private SetState? RequestedState()
    {
        var width = _widthPlan.RequestedWidth;
        if (width == GameWidth)
        {
            return _game;
        }

        if (_wider?.Set.Level0Width == width)
        {
            return _wider;
        }

        return _candidate?.Set.Level0Width == width ? _candidate : null;
    }

    /// <summary>The last live frame's set, when anything of it can be drawn now.</summary>
    private bool TryGetDrawable(out SetState state)
    {
        state = _liveChoice!;
        return IsLoaded && !_store.WorldUploadsPending && _entries is not null &&
               _liveChoice is { Set.IsRetired: false, Residency.HasDrawn: true };
    }

    private TerrainClipmapViewOutline BuildOutline(Vector3 position, Vector3 forward, Vector3 up, Vector3 right,
        float fovYRadians, float aspect, float farPlane)
    {
        return TerrainClipmapViewCut.BuildOutline(position, forward, up, right, fovYRadians, aspect, farPlane,
            _minHeight, _maxHeight);
    }

    /// <summary>
    ///     A pass's instance list (design 5.7 steps 3 to 6): <see cref="TerrainClipmapViewCut.Cut" /> into the store's
    ///     list of that pass and frame slot, the only writer of a list. The GPU reads the list in place, so a recording
    ///     writes it once: the shadow cascades of a recording reuse theirs; any other repeat is not drawn.
    /// </summary>
    private bool TryCut(GpuTerrainClipmapPass pass, SetState state, TerrainClipmapFrame frame,
        TerrainClipmapViewOutline? outline, out TerrainClipmapCutResult cut)
    {
        var index = (int)pass;
        var recording = _recorder.RecordingGeneration;
        if (_cutRecorded[index] && _cutRecording[index] == recording)
        {
            cut = _cutResults[index];
            if (pass == GpuTerrainClipmapPass.Shadow && ReferenceEquals(_cutStates[index], state))
            {
                return true;
            }

            if (!_repeatPassLogged[index])
            {
                _repeatPassLogged[index] = true;
                Log.Warn("TerrainClipmapRenderer12: a second {0} pass in one recording is not drawn (its list is " +
                         "read in place by the first).", pass);
            }

            return false;
        }

        cut = TerrainClipmapViewCut.Cut(frame, outline, state.Set.ListEntries(pass, _recorder.FrameIndex));
        _cutRecorded[index] = true;
        _cutRecording[index] = recording;
        _cutResults[index] = cut;
        _cutStates[index] = state;
        return true;
    }

    /// <summary>Records one pass's draw from its list; -1 when the constant buffers could not be allocated.</summary>
    private int DrawPass(GpuTerrainClipmapPass pass, SetState state, TerrainClipmapFrame frame, int written,
        Matrix4x4 viewProj, Vector3 renderOrigin, ID3D12PipelineState pipeline)
    {
        if (written == 0)
        {
            return 0;
        }

        var cmd = _recorder.CommandList;
        var frameIndex = _recorder.FrameIndex;
        if (!_ringBuffer.TryAllocate(frameIndex, PerFrameByteSize, out var perFrame, GpuRingBuffer12.CbAlignment) ||
            !_ringBuffer.TryAllocate(frameIndex, DrawBlockBytes, out var perDraw, GpuRingBuffer12.CbAlignment))
        {
            return -1;
        }

        unsafe
        {
            *(Matrix4x4*)perFrame.CpuPtr = viewProj;
            WriteDrawBlock(new Span<byte>((void*)perDraw.CpuPtr, (int)DrawBlockBytes), state, frame, renderOrigin);
        }

        cmd.SetPipelineState(pipeline);
        cmd.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        cmd.IASetIndexBuffer(_store.PatchIndexBufferView);
        cmd.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerFrameCbv, perFrame.GpuAddress);
        cmd.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerDrawCbv, perDraw.GpuAddress);
        cmd.SetGraphicsRootShaderResourceView(
            (uint)GpuRootSignature12.Slots.ReferenceInstanceSrv, state.Set.ListGpuAddress(pass, frameIndex));
        GpuRootSignature12.SetGraphicsBindlessTables(cmd, _cbvSrvUavHeap.BindlessHeapStartGpu);
        cmd.DrawIndexedInstanced(GpuTerrainClipmapStore12.PatchIndexCount, (uint)written, 0, 0, 0);
        return written;
    }

    /// <summary>
    ///     The grids' per-draw block for a pass (K2-2's layout): per DRAWN level of the frame its window origin in
    ///     world units less the render origin (in double), its spacing, first texel, patches a side, the next drawn
    ///     coarser level and the finer level whose window it clips per sample (FinerClipLevel: only where its ring hole
    ///     is off its patch grid; never "level + 1": part C R4) and its three planes; the world's terms; the slots'
    ///     diffuse indices.
    /// </summary>
    private void WriteDrawBlock(Span<byte> destination, SetState state, TerrainClipmapFrame frame,
        Vector3 renderOrigin)
    {
        var layout = _layout!;
        var halfX = layout.HalfResolution(TerrainClipmapAxis.X);
        var halfY = layout.HalfResolution(TerrainClipmapAxis.Y);
        Span<TerrainClipmapLevelConstants> levels = stackalloc TerrainClipmapLevelConstants[LevelCount];
        for (var level = 0; level < LevelCount; level++)
        {
            if (!frame.IsDrawn(level) || !state.Set.Holds(level))
            {
                levels[level] = new TerrainClipmapLevelConstants(0f, 0f, 0f, 0, 0, 0, -1, -1, false, 0, 0, 0, 0);
                continue;
            }

            var texelX = frame.TexelOrigin(level, TerrainClipmapAxis.X);
            var texelY = frame.TexelOrigin(level, TerrainClipmapAxis.Y);
            var scale = 1 << level;
            var originX = (TerrainClipmapLayout.UnitsPerSample * (((double)texelX * scale) - halfX)) - renderOrigin.X;
            var originY = (TerrainClipmapLayout.UnitsPerSample * (((double)texelY * scale) - halfY)) - renderOrigin.Y;
            levels[level] = new TerrainClipmapLevelConstants(
                (float)originX,
                (float)originY,
                TerrainClipmapLayout.UnitsPerSample * scale,
                texelX,
                texelY,
                frame.PatchesPerSide(level),
                TerrainClipmapRings.NextDrawnLevel(frame, level) ?? -1,
                frame.FinerClipLevel(level),
                true,
                state.Set.BindlessIndex(level, GpuTerrainClipmapPlane.Height),
                state.Set.BindlessIndex(level, GpuTerrainClipmapPlane.Normal),
                state.Set.BindlessIndex(level, GpuTerrainClipmapPlane.LandTexture),
                (uint)(state.Set.TextureSide(level) - 1));
        }

        var world = new TerrainClipmapDrawWorld(
            (float)(_minHeight - (double)renderOrigin.Z),
            _maxHeight - _minHeight,
            DiffuseUvScale,
            _showTextures,
            _store.QuadrantMapIndex,
            _store.SetTableIndex,
            _store.QuadrantsX,
            _store.QuadrantsY,
            _slotDiffuse.Length,
            _sets!.DefaultTextureSlot,
            halfX,
            halfY);
        TerrainPipelineFactory12.WriteClipmapDrawConstants(destination, levels, world, _slotDiffuse);
    }

    /// <summary>
    ///     The land textures of every slot, resolved once a world through the near terrain's resolver, inside the first
    ///     live frame (the engine default uploads on the frame's command list).
    /// </summary>
    private TerrainClipmapTextureEntries<GpuTextureCache12.Entry> ResolveTextureEntries()
    {
        var entries = new TerrainClipmapTextureEntries<GpuTextureCache12.Entry>(_sets!.LandTextureFormIds,
            _textureResolver.Resolve, _textureResolver.ResolveLandscapeNormal, _textureResolver.EngineDefault,
            _textureResolver.EngineDefaultNormal);
        _slotDiffuse = new uint[entries.Diffuse.Count];
        for (var slot = 0; slot < _slotDiffuse.Length; slot++)
        {
            _slotDiffuse[slot] = entries.Diffuse[slot].BindlessIndex;
        }

        return entries;
    }

    /// <summary>A set's residency and per-level band data (each level's patch grid phase from a probe frame).</summary>
    private SetState CreateSetState(GpuTerrainClipmapStore12.ClipmapSet set)
    {
        var layout = _layout!;
        var residency = new TerrainClipmapResidency(layout, set.Level0Width);
        var probe = new TerrainClipmapFrame(layout, 0.0, 0.0, set.Level0Width);
        var levelData = new TerrainClipmapLevelData?[LevelCount];
        var notFilled = new StringBuilder();
        for (var level = 0; level < LevelCount; level++)
        {
            if (!set.Holds(level))
            {
                notFilled.Append(CultureInfo.InvariantCulture, $" {level}");
                continue;
            }

            levelData[level] = new TerrainClipmapLevelData(level, residency.WindowTexels(level),
                probe.TexelOrigin(level, TerrainClipmapAxis.X), probe.TexelOrigin(level, TerrainClipmapAxis.Y));
        }

        Log.Info("TerrainClipmapRenderer12: the ground set at {0} texels ({1} cells of full detail) holds levels " +
                 "{2}; not filled at this width:{3}.", set.Level0Width,
            set.Level0Width / TerrainClipmapMemoryPlan.TexelsPerFullDetailCell,
            string.Join(", ", residency.Levels), notFilled.Length == 0 ? " none" : notFilled.ToString());
        return new SetState(set, residency, levelData);
    }

    /// <summary>One line per switch (design 10 checks 3 and 8): the levels switched, their past-file patches.</summary>
    private void LogSwitch(SetState state, ReadOnlySpan<int> beforeX, ReadOnlySpan<int> beforeY, bool hadDrawn)
    {
        var residency = state.Residency;
        var frame = residency.DrawnFrame(_cameraX, _cameraY);
        var text = new StringBuilder();
        foreach (var level in residency.Levels)
        {
            var x = residency.DrawnCenter(level, TerrainClipmapAxis.X);
            var y = residency.DrawnCenter(level, TerrainClipmapAxis.Y);
            if (hadDrawn && x == beforeX[level] && y == beforeY[level])
            {
                continue;
            }

            text.Append(CultureInfo.InvariantCulture, $" level {level} to center ({x}, {y})");
            if (frame.IsDrawn(level))
            {
                text.Append(CultureInfo.InvariantCulture,
                    $", {frame.Census(level).WhollyPast} patches wholly past the file;");
            }
            else
            {
                text.Append(" (hidden);");
            }
        }

        Log.Info("TerrainClipmapRenderer12: the ground set at {0} texels switched at camera ({1:F0}, {2:F0}):{3} " +
                 "last far {4:F0} (BMT's far plane); after-load windows (walk freeze not modeled).",
            state.Set.Level0Width, _cameraX, _cameraY, text.ToString(), LastFarPlane);
    }

    /// <summary>A block that fails to decode is drawn as zeros and logged once a world (design R2-17).</summary>
    private void NoteFailedBlocks(BtdWindowReadResult read)
    {
        if (read.FailedBlockCount == 0 || _blockFailureLogged)
        {
            return;
        }

        _blockFailureLogged = true;
        Log.Warn("TerrainClipmapRenderer12: terrain blocks that fail to decode are drawn as height 0 in this world " +
                 "load (further failures are not logged); first: {0}", read.FirstFailureMessage);
    }

    /// <summary>Rejects foreign-thread use before any native work.</summary>
    private void VerifyAccess()
    {
        if (Environment.CurrentManagedThreadId != _threadId)
        {
            throw new InvalidOperationException("The terrain grids belong to their creating render thread.");
        }
    }

    private long StartTiming() => DetailedProfilingEnabled ? Stopwatch.GetTimestamp() : 0;

    private static double ElapsedMilliseconds(long started) =>
        started == 0 ? 0 : Stopwatch.GetElapsedTime(started).TotalMilliseconds;

    /// <summary>One set of the store with its residency and its levels' band data (render thread).</summary>
    private sealed class SetState
    {
        internal SetState(GpuTerrainClipmapStore12.ClipmapSet set, TerrainClipmapResidency residency,
            TerrainClipmapLevelData?[] levelData)
        {
            Set = set;
            Residency = residency;
            LevelData = levelData;
        }

        internal GpuTerrainClipmapStore12.ClipmapSet Set { get; }

        internal TerrainClipmapResidency Residency { get; }

        internal TerrainClipmapLevelData?[] LevelData { get; }
    }
}
#endif
