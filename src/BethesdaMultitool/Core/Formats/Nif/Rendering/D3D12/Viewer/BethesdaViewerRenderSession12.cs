#if WINDOWS_GUI
using Slfx77.Multitool.Core.Lifetime;
using System.Diagnostics;
using System.Numerics;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Water;
using BethesdaMultitool.Core.Games;
using Vortice.Direct3D12;

namespace BethesdaMultitool;

/// <summary>
///     Direct Bethesda-scene render session shared by Mesh Viewer and NPC/Creature Viewer. GLB is
///     never involved: the renderer-neutral contract is posed in CPU memory, materialized through
///     the placed-reference cache path, and recorded with the established reference/water shaders.
/// </summary>
internal sealed class BethesdaViewerRenderSession12 : IBethesdaSceneViewerRenderSession12
{
    private readonly RetiredResourceDisposal _retiredSceneResources = new(
        (name, exception) => Log.Warn("BethesdaSceneViewer: {0} teardown failed: {1}", name, exception.Message));
    private bool _sceneRetirementProven;

    private const int AtmosphereClipPlaneFloat4Slot = AtmosphereConstantBufferLayout.ClipPlaneFloat4Slot;
    private const uint AtmosphereBytes = AtmosphereConstantBufferLayout.ByteSize;
    private const float RawSkyPreviewHour = 12f;
    private static readonly Logger Log = Logger.Instance;

    // Capture once for this session. The app-wide pipeline cache owns resources, never this switch.
    private readonly bool _classicSkinFactorOneRequested =
        BethesdaViewerClassicSkinDiagnosticPolicy.IsRequested(Environment.GetEnvironmentVariable(
            BethesdaViewerClassicSkinDiagnosticPolicy.EnvironmentVariable));
    private readonly List<RawSkyCandidate> _rawSkyCandidates = [];
    private readonly List<GpuTextureCache12.Entry> _waterTextureEntries = [];
    private readonly bool _independentSkinAlbedoRequested =
        BethesdaViewerClassicSkinAlbedoPolicy.IsRequested(Environment.GetEnvironmentVariable(
            BethesdaViewerClassicSkinAlbedoPolicy.EnvironmentVariable));
    private readonly Dictionary<int, ClassicSkinIndependentGpuBinding12> _independentSkinBindings = [];
    private readonly bool _oblivionEyesRequested = BethesdaViewerOblivionEyePolicy.IsRequested(
        Environment.GetEnvironmentVariable(BethesdaViewerOblivionEyePolicy.EnvironmentVariable));
    private OblivionEyeGpuBinding12? _eyeBinding;
    private BethesdaViewerGhostLayer12? _ghostLayer;
    private BethesdaViewerScene? _scene;
    private DecodedBethesdaViewerScene12? _decodedScene;
    private BethesdaViewerPosedScene12? _posedScene;
    private BethesdaSceneViewerGraphicsContext12? _graphics;
    private NifGpuTextureResolver? _textureResolver;
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CA2213", Justification =
        "The captured scope alias is retained in retirement stage 3 until texture workers and their sources have drained; failures retain it for same-thread retry.")]
    private AssetSelectionSession.AssetReadScope? _textureReads;
    private IReadOnlyList<AssetSelectionReceipt>? _capturedTextureReads;
    private GpuTextureCache12? _textureCache;
    private GpuGeometryArena12? _geometryArena;
    private CachedNifMesh12? _mesh;
    private ReferencePipelineFactory12? _pipelines;
    private BethesdaViewerStaticRenderer12? _staticRenderer;
    private BethesdaViewerAnimatedPose12? _animatedPose;
    private BethesdaViewerSpeechPose12? _speech;
    private ActorSpeechPlayback? _attachedSpeechPlayback;
    private BethesdaViewerSpeechPose12? _uploadedSpeech;
    private TimeSpan _uploadedSpeechPosition;
    private SkyGeometryRenderer12? _skyGeometry;
    private WaterRenderer12? _waterRenderer;
    private AtmosphereState.Resolved _rawSkyAtmosphere;
    private int _rawSkyClassifiedPartCount;
    private int _rawSkyMissingAuthoredTextureCount;
    private int _rawSkyResidentLayerCount = -1;
    private int _rawSkyPendingTextureCount;
    private int _rawSkyUnavailableTextureCount;
    private bool _rawSkyRequiresContinuousFrames;
    private BethesdaSceneViewerRenderState _state = BethesdaSceneViewerRenderState.Initializing;
    private string? _statusMessage = "Waiting for a Bethesda viewer scene.";
    private float _elapsedSeconds;
    private float _animationClockSeconds;
    private BethesdaViewerAnimationClip? _selectedNeutralClip;
    private const string NeutralPoseClipName = "original-skyrim-neutral";
    private bool _animationPlaybackEnded;
    private BethesdaViewerAnimationClockPolicy.Window _animationClockWindow;
    private string[] _animationClipNames = [];
    private int _selectedAnimationClipIndex = -1;
    private BethesdaViewerMeshFrame? _visibleMeshFrame;
    private bool _animationPlaying;
    private bool _animationLooping = true;
    private bool _meshFrameLooping;
    private float _animationStopClockSeconds;
    private int _animationUploadFallbackCount;
    private bool _animationPoseFailed;
    private bool _ordinarySpecularLogged;
    private bool _disposed;

    public event EventHandler? StateChanged;

    public BethesdaSceneViewerRenderState State => _state;

    public string? StatusMessage => _statusMessage;

    /// <summary>Captures native texture inputs from resolver creation through its drained retirement.</summary>
    internal bool CaptureTextureReads { get; init; }

    /// <summary>Complete native reads after drained retirement; null if a resolve/upload failed or capture was disabled.</summary>
    internal IReadOnlyList<AssetSelectionReceipt>? CapturedTextureReads => _capturedTextureReads;

    /// <summary>
    ///     Whether the static composed pose retained the canonical presentation without live deformation or coverage
    ///     fallback, and no Starfield layer stack of the scene was refused by the texture budget (SF-LAYERS B21: such a
    ///     tile is shown but not stored).
    /// </summary>
    internal bool HasDefaultTilePresentation => !_classicSkinFactorOneRequested &&
        !_independentSkinAlbedoRequested && !_oblivionEyesRequested &&
        _scene?.AnimationClips.Count == 0 && _speech is null && _animationUploadFallbackCount == 0 &&
        (_staticRenderer?.AlphaToCoverageFallbackCount ?? 0) == 0 &&
        !(_mesh?.Submeshes.Any(s => s.StarfieldLayerBudgetRefused) ?? false);

    /// <summary>
    ///     The model-tile twin of <see cref="HasDefaultTilePresentation" /> (actor tiles keep that gate): an
    ///     embedded clip is admitted when it is the first, paused (the capture seeks it to display time zero),
    ///     with no neutral or Havok pose, and its pose neither failed nor fell back to the static pose.
    /// </summary>
    internal bool HasDefaultModelTilePresentation => !_classicSkinFactorOneRequested &&
        !_independentSkinAlbedoRequested && !_oblivionEyesRequested && _speech is null &&
        _selectedNeutralClip is null && EffectiveHavokPose is null && !_animationPoseFailed &&
        (_scene?.AnimationClips.Count == 0 || (_selectedAnimationClipIndex == 0 && !_animationPlaying)) &&
        _animationUploadFallbackCount == 0 &&
        (_staticRenderer?.AlphaToCoverageFallbackCount ?? 0) == 0 &&
        !(_mesh?.Submeshes.Any(s => s.StarfieldLayerBudgetRefused) ?? false);

    /// <summary>Whether every active draw has admitted opacity semantics for straight-alpha actor capture.</summary>
    internal bool SupportsStraightAlphaCapture => StraightAlphaCaptureUnsupportedReason is null;

    /// <summary>Whether an active draw adds light; its capture then takes the display step for added light.</summary>
    internal bool CaptureAddsLight => _staticRenderer?.CaptureAddsLight == true;

    /// <summary>Explicit reason the caller must retain the existing capture path and report its alpha limitation.</summary>
    internal string? StraightAlphaCaptureUnsupportedReason
    {
        get
        {
            if (_state != BethesdaSceneViewerRenderState.Ready || _staticRenderer is null)
            {
                return "The native actor draw set is not ready.";
            }
            if (_rawSkyCandidates.Count > 0 || _skyGeometry?.HasLayers == true)
            {
                return "Dedicated sky rendering is outside the transparent actor capture contract.";
            }
            if (_mesh?.WaterPlanesLocal.Count > 0)
            {
                return "Water rendering is outside the transparent actor capture contract.";
            }
            return _staticRenderer.StraightAlphaCaptureUnsupportedReason;
        }
    }

    /// <summary>Why the scene cannot be captured even over the stated model-tile backdrop; null admits it.</summary>
    internal string? StatedBackdropCaptureUnsupportedReason
    {
        get
        {
            if (_state != BethesdaSceneViewerRenderState.Ready || _staticRenderer is null)
            {
                return "The native actor draw set is not ready.";
            }
            if (_rawSkyCandidates.Count > 0 || _skyGeometry?.HasLayers == true)
            {
                return "Dedicated sky rendering is outside the transparent actor capture contract.";
            }
            if (_mesh?.WaterPlanesLocal.Count > 0)
            {
                return "Water rendering is outside the transparent actor capture contract.";
            }
            return _staticRenderer.StatedBackdropCaptureUnsupportedReason;
        }
    }

    public bool RequiresContinuousFrames =>
        _state == BethesdaSceneViewerRenderState.Ready &&
        (_waterRenderer is not null ||
         _rawSkyRequiresContinuousFrames ||
         _speech?.IsAttached == true ||
         (_animationPlaying && HasPlayableGeometry) ||
         _staticRenderer?.RequiresContinuousFrames == true ||
         !TexturesSettled);

    public bool RequiresGpuIdleBeforeFrame =>
        BethesdaViewerFrameSynchronizationPolicy.RequiresGpuIdleBeforeFrame(
            _state == BethesdaSceneViewerRenderState.Ready,
            TexturesSettled);

    public IReadOnlyList<string> AnimationClipNames => _speech is not null && HasPreparedNeutralPlayback
        ? Array.Empty<string>() : _animationClipNames;

    public int SelectedAnimationClipIndex => _selectedAnimationClipIndex;

    public bool IsAnimationPlaying => _animationPlaying;

    public bool IsAnimationLooping => SelectedClip?.MeshFrames is null ? _animationLooping : _meshFrameLooping;

    public bool CanSeekAnimation => _selectedNeutralClip is null && SelectedClip is not null;

    public string? GetAnimationClipResourceKey(int clipIndex) => HasNeutralPlayback &&
        clipIndex == _decodedScene!.AnimationClips.Count ? "Viewer_NeutralPoseClip" : null;

    public string? AnimationStatusResourceKey => _speech is not null && HasPreparedNeutralPlayback
        ? "Viewer_NeutralPoseSpeechUnavailable" : null;

    public float AnimationTimeSeconds => _animationPlaybackEnded && _selectedNeutralClip is null
        ? AnimationDurationSeconds : SelectedClip is { } clip
        ? BethesdaViewerAnimationClockPolicy.GetDisplayTime(
            clip,
            _animationClockWindow,
            _animationClockSeconds)
        : 0f;

    public float AnimationDurationSeconds =>
        MathF.Max(_animationClockWindow.PresentationDurationSeconds, 0f);

    public void Initialize(BethesdaSceneViewerGraphicsContext12 graphics)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(graphics);
        if (_graphics is not null)
        {
            if (!ReferenceEquals(_graphics, graphics))
            {
                throw new InvalidOperationException(
                    "A Bethesda viewer render session cannot move between graphics contexts.");
            }

            return;
        }

        _graphics = graphics;
        if (_posedScene is not null)
        {
            BuildGpuScene();
        }
        else
        {
            PublishState(
                BethesdaSceneViewerRenderState.Initializing,
                "Waiting for a Bethesda viewer scene.");
        }
    }

    public void SetScene(BethesdaViewerScene? scene)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (ReferenceEquals(_scene, scene))
        {
            return;
        }

        _speech?.Detach();
        _speech = null;
        _attachedSpeechPlayback = null;
        _uploadedSpeech = null;

        PublishState(
            BethesdaSceneViewerRenderState.Initializing,
            scene is null ? "No Bethesda scene selected." : "Preparing native Bethesda scene…");
        ReleaseGpuScene(waitForIdle: true);
        _scene = scene;
        _decodedScene = null;
        _posedScene = null;
        _elapsedSeconds = 0f;
        ClearAnimationCatalog();

        if (scene is null)
        {
            return;
        }

        try
        {
            _decodedScene = BethesdaViewerSceneDecoder12.Decode(scene);
            _animationClipNames = _decodedScene.AnimationClips.Select(static clip => clip.Name)
                .Concat(HasNeutralPlayback ? [NeutralPoseClipName] : Array.Empty<string>()).ToArray();
            _selectedAnimationClipIndex = _decodedScene.AnimationClips.Count > 0 ? 0 : -1;
            if (SelectedClip is { MeshFrames: not null } meshClip) _meshFrameLooping = meshClip.Loops;
            _animationClockWindow = SelectedClip is { } selectedClip
                ? BethesdaViewerAnimationClockPolicy.Resolve(selectedClip)
                : default;
            _animationClockSeconds = _animationClockWindow.RawOriginSeconds;
            _animationStopClockSeconds = SelectedClip is { } initialClip
                ? BethesdaViewerAnimationClockPolicy.GetPlaybackStopClock(
                    initialClip, _animationClockWindow, _animationClockSeconds)
                : 0f;
            _animationPlaying = _selectedAnimationClipIndex >= 0 &&
                                _animationClockWindow.PresentationDurationSeconds > 0f;
            _posedScene = BethesdaViewerScenePoseMaterializer12.Materialize(_decodedScene);
            // The source bounds precede rigid/current-skin pose application. Publish the aggregate
            // posed bounds synchronously so the host's post-SetScene FrameScene call frames exactly
            // the geometry this session uploads (including authored water geometry).
            scene.Bounds = _posedScene.Bounds;
            if (_graphics is not null)
            {
                BuildGpuScene();
            }
            else
            {
                PublishState(
                    BethesdaSceneViewerRenderState.Initializing,
                    BuildPreparationStatus(_posedScene));
            }
        }
        catch (Exception ex)
        {
            _decodedScene = null;
            _posedScene = null;
            ClearAnimationCatalog();
            PublishState(
                BethesdaSceneViewerRenderState.Faulted,
                $"Native scene validation failed: {ex.Message}");
        }
    }

    /// <summary>Measure the actual initial render vertices of the selected base head; hair and equipment are separate.</summary>
    internal DialogueFaceFraming? DialogueFace(BethesdaViewerScene expected)
    {
        if (!ReferenceEquals(expected, _scene) || _posedScene is not { } posed || expected.DialogueBaseHeadParts.Length == 0)
            return null;
        return DialogueFaceFraming.Measure(Positions);

        IEnumerable<Vector3> Positions()
        {
            foreach (var i in expected.DialogueBaseHeadParts)
            {
                if ((uint)i >= (uint)posed.Mesh.Submeshes.Count || !posed.IsPartVisible(i)) continue;
                var part = posed.Mesh.Submeshes[i];
                foreach (var index in part.Indices) yield return part.Vertices[index].Position;
            }
        }
    }

    /// <summary>Returns an initial-pose portrait only when its vertices and joints are the actual uploaded pose.</summary>
    /// <param name="bounds">The qualified region in the current materialized world space.</param>
    /// <returns>False when anatomy or dynamic deformation cannot be represented by the retained pose.</returns>
    internal bool TryGetActorPortraitBounds(out BethesdaViewerBounds bounds)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        bounds = default;
        // A still actor with no skeleton states its region outright (BethesdaViewerScene.ActorPortraitRegion).
        if (_scene is { ActorPortrait: null, ActorPortraitRegion: { } region } && _speech is null &&
            _scene.AnimationClips.Count == 0)
        {
            bounds = region;
            return true;
        }

        if (_scene?.ActorPortrait is not { } binding || _posedScene is not { } posed ||
            _speech is not null)
        {
            return false;
        }
        if (EffectiveHavokPose is not null && !_animationPlaying && _animatedPose is { } animated)
        {
            animated.PreparePose(_animationClockSeconds);
            return BethesdaActorPortraitPolicy.TryResolveBounds(binding,
                animated.GetPreparedNodeWorld, animated.PreparedPositions(posed), out bounds);
        }
        if (posed.Source.AnimationClips.Count != 0)
        {
            return false;
        }
        return BethesdaActorPortraitPolicy.TryResolveBounds(binding,
            index => posed.InitialNodeWorlds?[index] ?? posed.Source.Nodes[index].WorldTransform, Positions(), out bounds);

        IEnumerable<(int Part, System.Numerics.Vector3 Position)> Positions()
        {
            for (var part = 0; part < posed.Mesh.Submeshes.Count; part++)
            {
                if (!posed.IsPartVisible(part)) continue;
                var submesh = posed.Mesh.Submeshes[part];
                foreach (var index in submesh.Indices)
                {
                    yield return (part, submesh.Vertices[index].Position);
                }
            }
        }
    }

    /// <summary>Samples the requested pose and optional native material clock before fixed-time capture framing.</summary>
    /// <param name="timeSeconds">Explicit nonnegative sample time; the command validates it against the selected clip.</param>
    /// <param name="includeKeyframePoseBounds">Frame an explicitly selected KF sample; ordinary thumbnail framing remains unchanged.</param>
    /// <param name="materialTimeSeconds">Finite nonnegative UV/alpha/flipbook clock, or null to retain the current material clock.</param>
    /// <returns>Bounds of the geometry that the same fixed-clock native frame will draw.</returns>
    /// <exception cref="InvalidOperationException">An explicit clip cannot produce a complete drawable native pose.</exception>
    internal BethesdaViewerBounds? PrepareCaptureBounds(float timeSeconds, bool includeKeyframePoseBounds = false,
        float? materialTimeSeconds = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (materialTimeSeconds is { } materialSeconds)
        {
            if (!float.IsFinite(materialSeconds) || materialSeconds < 0)
                throw new ArgumentOutOfRangeException(nameof(materialTimeSeconds));
            // SetScene has already reset this clock; zero-delta texture-settlement frames retain the sample.
            _elapsedSeconds = materialSeconds;
        }
        SetAnimationPlaying(false);
        SeekAnimation(timeSeconds);
        if (includeKeyframePoseBounds && _posedScene is { } frameScene && SelectedClip?.MeshFrames is { } frames)
        {
            return frameScene.GetFrameBounds(frames.FrameAt(_animationClockSeconds));
        }
        if (EffectiveHavokPose is null && (!includeKeyframePoseBounds || _decodedScene?.AnimationClips.Count is not > 0))
        {
            return _scene?.Bounds;
        }
        if (_animatedPose is not { } animated || _posedScene is not { } posed || _speech is not null)
        {
            throw new InvalidOperationException("Animation capture requires its complete native pose without speech overrides.");
        }
        return PrepareAnimatedBounds(animated, posed, _animationClockSeconds);
    }

    private static BethesdaViewerBounds PrepareAnimatedBounds(BethesdaViewerAnimatedPose12 animated,
        BethesdaViewerPosedScene12 posed, float clockSeconds)
    {
        animated.PreparePose(clockSeconds);
        var minimum = new Vector3(float.PositiveInfinity);
        var maximum = new Vector3(float.NegativeInfinity);
        foreach (var (_, position) in animated.PreparedPositions(posed))
        {
            minimum = Vector3.Min(minimum, position);
            maximum = Vector3.Max(maximum, position);
        }
        var bounds = new BethesdaViewerBounds(minimum, maximum);
        if (!bounds.IsFinite)
        {
            throw new InvalidOperationException("The animation sample has no finite visible complete geometry.");
        }
        return bounds;
    }

    /// <summary>Exclusive first unhandled event boundary of the source-prepared neutral generator.</summary>
    internal float NeutralPosePlaybackEndExclusive => _decodedScene?.InitialHavokPose?.NeutralPosePlaybackEndExclusive ?? float.NaN;

    /// <summary>Finite authored leaf-period horizon used by transport, without resetting the source composition.</summary>
    private float NeutralPosePlaybackDuration => _decodedScene?.InitialHavokPose?.NeutralPosePlaybackDuration ?? float.NaN;

    /// <summary>Elapsed explicit update history of the selected neutral evaluator.</summary>
    internal double NeutralPosePlaybackElapsedSeconds => _animatedPose?.NeutralPosePlaybackElapsedSeconds ?? 0;

    private bool HasNeutralPlayback => _speech is null && HasPreparedNeutralPlayback;

    private bool HasPreparedNeutralPlayback => _decodedScene?.AnimationClips.Count == 0 &&
        float.IsFinite(NeutralPosePlaybackDuration) && NeutralPosePlaybackDuration > 0;

    private BethesdaViewerAnimationClip CreateNeutralPlaybackClip()
    {
        if (!HasNeutralPlayback || _decodedScene?.InitialHavokPose is not { } initial || _speech is not null)
            throw new NotSupportedException("Neutral playback requires its qualified original actor composition without another clip or speech override. " +
                _decodedScene?.InitialHavokPose?.NeutralPosePlaybackUnavailableReason);
        var source = initial.SelectNeutralPosePlayback();
        return new(NeutralPoseClipName, 0, source.Duration, float.IsPositiveInfinity(NeutralPosePlaybackEndExclusive),
            [], [], [], HavokAnimation: source);
    }

    /// <summary>Explicitly selects bounded source-generator playback; default portrait presentation remains static.</summary>
    internal void SelectNeutralPosePlayback()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var clip = CreateNeutralPlaybackClip();
        _selectedNeutralClip = clip;
        _animationPlaybackEnded = false;
        _selectedAnimationClipIndex = _decodedScene!.AnimationClips.Count;
        _animationClockWindow = BethesdaViewerAnimationClockPolicy.Resolve(clip);
        _animationClockSeconds = 0;
        _animationStopClockSeconds = BethesdaViewerAnimationClockPolicy.GetPlaybackStopClock(
            clip, _animationClockWindow, _animationClockSeconds);
        _animationPlaying = true;
        ConfigureAnimationPlayer();
    }

    /// <summary>Replays an explicit history once, publishes the complete result, and leaves settlement draws paused.</summary>
    /// <remarks>Invalid histories cannot replace the prior displayed evaluator or partially advance its clocks.</remarks>
    internal BethesdaViewerBounds? PrepareNeutralPoseCaptureBounds(IReadOnlyList<float> updateDeltas, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(updateDeltas);
        var clip = CreateNeutralPlaybackClip();
        if (_decodedScene is null || _mesh is null || _posedScene is not { } posed)
            throw new InvalidOperationException("Neutral capture requires a complete ready native actor scene.");
        cancellationToken.ThrowIfCancellationRequested();
        var candidate = new BethesdaViewerAnimatedPose12(_decodedScene, _mesh, clip);
        candidate.ReplaySourceHistory(updateDeltas, cancellationToken);
        var elapsed = (float)candidate.NeutralPosePlaybackElapsedSeconds;
        var bounds = PrepareAnimatedBounds(candidate, posed, elapsed);
        cancellationToken.ThrowIfCancellationRequested();
        ClearAnimatedVertexBufferViews();
        _selectedNeutralClip = clip;
        _animationPlaybackEnded = false;
        _selectedAnimationClipIndex = _decodedScene.AnimationClips.Count;
        _animationClockWindow = BethesdaViewerAnimationClockPolicy.Resolve(clip);
        _animationClockSeconds = elapsed;
        _animationStopClockSeconds = BethesdaViewerAnimationClockPolicy.GetPlaybackStopClock(
            clip, _animationClockWindow, _animationClockSeconds);
        _animationPlaying = false;
        _animatedPose = candidate;
        return bounds;
    }

    /// <summary>Applies one ordered source update to a paused capture without recreating its evaluator.</summary>
    /// <remarks>
    /// The existing source playback commits only complete updates. Refusal and cancellation propagate to the
    /// capture caller; subsequent zero-delta settlement draws cannot consume the update a second time.
    /// </remarks>
    /// <param name="deltaSeconds">One finite nonnegative Float32 update from the caller's ordered history.</param>
    /// <param name="cancellationToken">Cancels source sampling and composition before its transactional commit.</param>
    /// <exception cref="InvalidOperationException">The current session has no complete paused neutral capture.</exception>
    /// <exception cref="NotSupportedException">The update reaches an unqualified source event or clock state.</exception>
    internal void AdvanceNeutralPoseCapture(float deltaSeconds, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_state != BethesdaSceneViewerRenderState.Ready || _animationPlaying || _speech is not null ||
            _selectedNeutralClip is null || _animatedPose is not { } animated ||
            !ReferenceEquals(animated.Clip, _selectedNeutralClip))
        {
            throw new InvalidOperationException("An ordered update requires the current paused neutral capture.");
        }
        // ReplaySourceHistory validates this one update, then advances the existing playback transactionally.
        // It does not reset its clocks; Advance also checks the accumulated exclusive event boundary.
        animated.ReplaySourceHistory([deltaSeconds], cancellationToken);
        _animationClockSeconds = (float)animated.NeutralPosePlaybackElapsedSeconds;
    }

    public void SelectAnimationClip(int clipIndex)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_decodedScene is not null && HasNeutralPlayback && clipIndex == _decodedScene.AnimationClips.Count)
        {
            SelectNeutralPosePlayback();
            return;
        }
        if (_decodedScene is null || (uint)clipIndex >= (uint)_decodedScene.AnimationClips.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(clipIndex));
        }

        _selectedNeutralClip = null;
        _selectedAnimationClipIndex = clipIndex;
        if (SelectedClip is { MeshFrames: not null } meshClip) _meshFrameLooping = meshClip.Loops;
        _animationClockWindow = BethesdaViewerAnimationClockPolicy.Resolve(
            _decodedScene.AnimationClips[clipIndex]);
        _animationClockSeconds = _animationClockWindow.RawOriginSeconds;
        _animationPlaybackEnded = false;
        _animationStopClockSeconds = BethesdaViewerAnimationClockPolicy.GetPlaybackStopClock(
            _decodedScene.AnimationClips[clipIndex], _animationClockWindow, _animationClockSeconds);
        _animationPlaying = _animationClockWindow.PresentationDurationSeconds > 0f;
        ConfigureAnimationPlayer();
    }

    public void SetAnimationLooping(bool looping)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (SelectedClip?.MeshFrames is null) _animationLooping = looping;
        else _meshFrameLooping = looping;
        if (SelectedClip is { } clip)
            _animationStopClockSeconds = BethesdaViewerAnimationClockPolicy.GetPlaybackStopClock(
                clip, _animationClockWindow, _animationClockSeconds);
    }

    public void SetAnimationPlaying(bool playing)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (playing && _selectedNeutralClip is not null && _animationPlaybackEnded)
        {
            SelectNeutralPosePlayback();
            return;
        }
        if (playing && _selectedNeutralClip is null && HasPlayableGeometry && SelectedClip is { } clip &&
            (_animationPlaybackEnded || ((!clip.Loops || clip.MeshFrames is not null) &&
                _animationClockSeconds >= _animationClockWindow.ClampEndClockSeconds)))
        {
            _animationClockSeconds = _animationClockWindow.RawOriginSeconds;
            _animationPlaybackEnded = false;
            _animationStopClockSeconds = BethesdaViewerAnimationClockPolicy.GetPlaybackStopClock(
                clip, _animationClockWindow, _animationClockSeconds);
        }
        _animationPlaying = playing &&
                            _animationClockWindow.PresentationDurationSeconds > 0f &&
                            HasPlayableGeometry;
    }

    public void SeekAnimation(float timeSeconds)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_selectedNeutralClip is not null)
        {
            if (timeSeconds != 0)
                throw new NotSupportedException("Neutral source clocks require explicit update history; absolute-time seeking is not equivalent.");
            var wasPlaying = _animationPlaying;
            SelectNeutralPosePlayback();
            _animationPlaying = wasPlaying;
            return;
        }
        if (SelectedClip is null)
        {
            return;
        }

        _animationClockSeconds = BethesdaViewerAnimationClockPolicy.GetSeekClock(
            _animationClockWindow,
            timeSeconds);
        _animationPlaybackEnded = false;
        _animationStopClockSeconds = BethesdaViewerAnimationClockPolicy.GetPlaybackStopClock(
            SelectedClip, _animationClockWindow, _animationClockSeconds);
    }

    public void AttachSpeechPlayback(BethesdaViewerScene expectedScene, ActorSpeechPlayback playback,
        IReadOnlyDictionary<int, ActorSpeechGeometryBinding> bindings, Func<TimeSpan?> audioPosition,
        ActorSpeechHeadTarget? headTarget = null, ActorSpeechTransportState? transport = null,
        BethesdaViewerAnimationClip? responseIdle = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!ReferenceEquals(expectedScene, _scene) || _decodedScene is null)
        {
            throw new InvalidOperationException("Speech preparation belongs to a different native scene.");
        }
        if (_selectedNeutralClip is not null)
            throw new NotSupportedException("Speech overrides have not been qualified with composed neutral playback.");
        var speech = new BethesdaViewerSpeechPose12(expectedScene, _decodedScene, playback, bindings, audioPosition, headTarget, transport, responseIdle);
        SetSpeechPose(speech, playback);
    }

    public void AttachResponseIdle(BethesdaViewerScene expectedScene, BethesdaViewerAnimationClip responseIdle,
        Func<TimeSpan?> audioPosition, ActorSpeechTransportState transport)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!ReferenceEquals(expectedScene, _scene) || _decodedScene is null)
            throw new InvalidOperationException("The response animation belongs to a different native scene.");
        if (_selectedNeutralClip is not null)
            throw new NotSupportedException("A response animation cannot replace composed neutral playback.");
        SetSpeechPose(new BethesdaViewerSpeechPose12(_decodedScene, responseIdle, audioPosition, transport), null);
    }

    private void SetSpeechPose(BethesdaViewerSpeechPose12 speech, ActorSpeechPlayback? playback)
    {
        var animator = _mesh is null ? null : new BethesdaViewerAnimatedPose12(_decodedScene!, _mesh, speech.ResponseIdle ?? SelectedClip, speech);
        if (playback is null && animator is { HasAnimatedGeometry: false })
            throw new NotSupportedException("The response animation has no renderable body destinations.");
        _speech?.Detach();
        ClearAnimatedVertexBufferViews();
        _speech = speech;
        _attachedSpeechPlayback = playback;
        _uploadedSpeech = null;
        _animatedPose = animator;
    }

    /// <summary>Requires this frame's actual speech upload, never a Ready-state static fallback.</summary>
    internal void RequireSpeechCaptureSubmission(ActorSpeechPlayback playback, TimeSpan position)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!ReferenceEquals(playback, _attachedSpeechPlayback) || _speech is not { IsAttached: true } ||
            !ReferenceEquals(_speech, _uploadedSpeech) || _uploadedSpeechPosition != position)
        {
            throw new InvalidOperationException("The requested speech pose was not uploaded for this native frame.");
        }
    }

    public void DetachSpeechPlayback()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _speech?.Detach();
        _speech = null;
        _attachedSpeechPlayback = null;
        _uploadedSpeech = null;
        ConfigureAnimationPlayer();
    }

    public void Render(in BethesdaSceneViewerFrame12 frame) => Render(frame, null);

    /// <summary>Records admitted capture passes while leaving the live interface on its existing output contract.</summary>
    /// <param name="frame">The host's prepared frame and borrowed command list.</param>
    /// <param name="coverageCaptureTarget">Offscreen target for associated capture color, or null for the live contract.</param>
    internal void Render(in BethesdaSceneViewerFrame12 frame, GpuOffscreenSceneTarget12? coverageCaptureTarget)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _uploadedSpeech = null;
        if (coverageCaptureTarget is not null && StraightAlphaCaptureUnsupportedReason is { } unsupported)
        {
            throw new InvalidOperationException(unsupported);
        }
        if (_state != BethesdaSceneViewerRenderState.Ready ||
            _mesh is null ||
            _textureCache is null ||
            _graphics is null ||
            !ReferenceEquals(frame.Scene, _scene))
        {
            return;
        }

        // Controllers consume one session clock, not the current frame delta. Reset only when the
        // selected scene changes so UV scroll and alpha keys advance continuously across frames.
        var deltaSeconds = Math.Clamp(frame.DeltaSeconds, 0f, 0.1f);
        _elapsedSeconds += deltaSeconds;
        if (_animationPlaying && _selectedNeutralClip is not null && _animatedPose is { } neutralPose)
        {
            try
            {
                if (float.IsFinite(frame.DeltaSeconds) && frame.DeltaSeconds >= 0 &&
                    (neutralPose.NeutralPosePlaybackElapsedSeconds + frame.DeltaSeconds >= NeutralPosePlaybackEndExclusive ||
                     (!_animationLooping && neutralPose.NeutralPosePlaybackElapsedSeconds + frame.DeltaSeconds >= _animationStopClockSeconds)))
                {
                    // Unhandled events stop playback. A display-cycle boundary never reactivates the composed graph.
                    _animationPlaying = false;
                    _animationPlaybackEnded = true;
                }
                else
                {
                    // One actual accepted frame delta. Never infer or subdivide history from total presentation time.
                    neutralPose.AdvanceSource(frame.DeltaSeconds);
                    _animationClockSeconds = (float)neutralPose.NeutralPosePlaybackElapsedSeconds;
                }
            }
            catch (Exception error) when (error is NotSupportedException or ArgumentOutOfRangeException)
            {
                _animationPlaying = false;
                _animationPlaybackEnded = true;
                PublishState(BethesdaSceneViewerRenderState.Ready, error.Message);
            }
        }
        else if (_animationPlaying && SelectedClip is { } selectedClip)
        {
            // Authored looping tracks retain their unwrapped clock; only the viewer's repeat setting changes transport.
            _animationClockSeconds = BethesdaViewerAnimationClockPolicy.AdvancePlayback(
                selectedClip, _animationClockWindow, _animationClockSeconds, deltaSeconds,
                IsAnimationLooping, _animationStopClockSeconds, out _animationPlaybackEnded);
            if (_animationPlaybackEnded) _animationPlaying = false;
        }
        _visibleMeshFrame = SelectedClip?.MeshFrames?.FrameAt(_animationClockSeconds);
        _textureCache.ResetFrameStats();
        LogSettledOrdinarySpecular();
        BindViewerAtmosphere(
            frame.CommandList,
            frame.FrameIndex,
            frame.Graphics.RingBuffer,
            frame.Camera.Position,
            BethesdaViewerPreviewLightPolicy.Resolve(_scene?.Purpose ?? BethesdaViewerScenePurpose.Unspecified,
                _scene?.ActorPortrait is not null || _scene?.ActorPortraitRegion is not null));
        var speechFrame = SampleSpeechFrame();
        if (_animatedPose is { } animatedPose)
        {
            try
            {
                var animationUploaded = animatedPose.Update(
                    frame.FrameIndex,
                    frame.Graphics.RingBuffer,
                    _speech?.BodyClock(_animationClockSeconds) ?? _animationClockSeconds,
                    enabled: true,
                    speechFrame: speechFrame);
                if (animationUploaded && speechFrame is not null && _speech is { IsAttached: true } uploadedSpeech)
                {
                    _uploadedSpeech = uploadedSpeech;
                    _uploadedSpeechPosition = uploadedSpeech.AudioPosition;
                }
                if (!animationUploaded)
                {
                    if (animatedPose.HasHavokPose)
                    {
                        throw new InvalidOperationException("The explicit HKX pose did not fit the native frame upload budget.");
                    }
                    _animationUploadFallbackCount++;
                    if (_animationUploadFallbackCount == 1 ||
                        (_animationUploadFallbackCount & (_animationUploadFallbackCount - 1)) == 0)
                    {
                        Log.Warn(
                            "BethesdaSceneViewer: animation upload did not fit the frame ring; using the coherent static pose (fallback frames for this clip: {0}).",
                            _animationUploadFallbackCount);
                    }
                }
            }
            catch (Exception ex) when (!animatedPose.HasHavokPose && ex is not OutOfMemoryException and
                                       not StackOverflowException and
                                       not OperationCanceledException)
            {
                // Animation is optional. A pathological key/pose must not tear down an otherwise
                // valid material scene after it has already reached Ready.
                _animationPoseFailed = true;
                ClearAnimatedVertexBufferViews();
                _animatedPose = null;
                var failedSpeech = _speech is not null;
                _speech?.Detach();
                _speech = null;
                _attachedSpeechPlayback = null;
                _uploadedSpeech = null;
                if (failedSpeech)
                {
                    ConfigureAnimationPlayer();
                }
                else
                {
                    _animationPlaying = false;
                }
                var warning =
                    failedSpeech
                        ? $"Speech playback was detached after a pose error: {ex.Message}"
                        : $"Animation clip '{animatedPose.Clip?.Name}' was disabled after a pose error: {ex.Message}";
                Log.Warn("BethesdaSceneViewer: {0}", warning);
                PublishState(
                    BethesdaSceneViewerRenderState.Ready,
                    string.IsNullOrWhiteSpace(_statusMessage)
                        ? warning
                        : $"{_statusMessage} {warning}");
            }
        }

        // The dedicated route owns only exact RawNif Sky/Stars/Clouds layers. Refreshing while
        // texture placeholders settle prevents a missing baked star/cloud texture from becoming a
        // fabricated white sheet; the stable bindless index is admitted only after it is resident.
        if (frame.Wireframe)
        {
            _staticRenderer?.RenderWireframe(frame, _elapsedSeconds);
            return;
        }
        var rawSkyAvailabilityChanged = RefreshRawSkyLayers();
        if (rawSkyAvailabilityChanged)
        {
            RefreshRawSkyReadyState();
            if (_state != BethesdaSceneViewerRenderState.Ready)
            {
                return;
            }
        }
        if (_skyGeometry?.HasLayers == true)
        {
            var game = _posedScene?.Source.Game ?? BethesdaGame.Unknown;
            _skyGeometry.Render(
                frame.Camera.ViewProjection,
                frame.Camera.Position,
                _rawSkyAtmosphere.SkyTopColor,
                _rawSkyAtmosphere.SkyLowerColor,
                _rawSkyAtmosphere.AuthoredHorizonColor,
                _rawSkyAtmosphere.SkyHorizonColor,
                cloudTint: Vector3.One,
                cloudOpacity: 1f,
                starTint: Vector3.One,
                starFade: 1f,
                gameHour: RawSkyPreviewHour,
                cloudTiming: null,
                game: game,
                animationTimeSeconds: _elapsedSeconds,
                radiusOverride: ResolveRawSkyRadius(frame.Camera));
        }

        _staticRenderer?.RenderDepthWriting(
            frame.CommandList,
            frame.FrameIndex,
            frame.Camera.ViewProjection,
            frame.Camera.Position,
            frame.Camera.Forward,
            frame.Camera.Right,
            frame.Camera.Up,
            _elapsedSeconds,
            coverageCaptureTarget);

        using var softEffects = BethesdaViewerSoftEffects12.Begin(frame, _staticRenderer);
        var partitionedAroundWater = false;
        if (_waterRenderer is not null && _mesh.WaterPlanesLocal.Count > 0)
        {
            _waterRenderer.SetNifWaterPlanes(_mesh.WaterPlanesLocal);
            var waterVisibility = new VisibilityCylinder(
                frame.Camera.Target,
                MathF.Max(frame.Camera.FarPlane, 1f));
            partitionedAroundWater = _waterRenderer.HasVisibleWaterToPartition(waterVisibility);
            if (partitionedAroundWater)
            {
                _staticRenderer?.RenderTransparentBelowWater(
                    frame.CommandList,
                    frame.FrameIndex,
                    frame.Camera.ViewProjection,
                    frame.Camera.Position,
                    frame.Camera.Forward,
                    frame.Camera.Right,
                    frame.Camera.Up,
                    _elapsedSeconds,
                    _waterRenderer);
            }
            _waterRenderer.Render(
                frame.Camera.ViewProjection,
                waterVisibility,
                Vector3.Zero,
                isPerspectiveProjection: true);
        }

        if (partitionedAroundWater)
        {
            _staticRenderer?.RenderTransparentAtOrAboveWater(
                frame.CommandList,
                frame.FrameIndex,
                frame.Camera.ViewProjection,
                frame.Camera.Position,
                frame.Camera.Forward,
                frame.Camera.Right,
                frame.Camera.Up,
                _elapsedSeconds,
                _waterRenderer!);
        }
        else
        {
            _staticRenderer?.RenderTransparent(
                frame.CommandList,
                frame.FrameIndex,
                frame.Camera.ViewProjection,
                frame.Camera.Position,
                frame.Camera.Forward,
                frame.Camera.Right,
                frame.Camera.Up,
                _elapsedSeconds,
                straightAlphaCapture: coverageCaptureTarget is not null);
        }
    }

    private void LogSettledOrdinarySpecular()
    {
        if (_ordinarySpecularLogged || _mesh is null || !TexturesSettled)
        {
            return;
        }

        _ordinarySpecularLogged = true;
        foreach (var submesh in _mesh.Submeshes)
        {
            if (submesh.OblivionHairLayer is { } layer)
            {
                Log.Info(
                    "BethesdaSceneViewer: TES4 hair LayerMap sourceBlock={0} texture='{1}' " +
                    "format={2} resident={3} active={4}.",
                    submesh.SourceBlockIndex, layer.CacheKey, layer.Format, layer.IsResident,
                    submesh.HasResidentOblivionHairLayer);
            }
            if (!submesh.UsesOblivionOrdinarySpecularPolicy)
            {
                continue;
            }

            Log.Info(
                "BethesdaSceneViewer: ordinary TES4 specular sourceBlock={0} normal='{1}' " +
                "format={2} resident={3} hasBump={4} candidateExponent={5} effectiveExponent={6}.",
                submesh.SourceBlockIndex, submesh.Normal.CacheKey ?? "(fallback)",
                submesh.Normal.Format, submesh.Normal.IsResident, submesh.HasBump,
                submesh.Specular.W, submesh.EffectiveSpecular.W);
        }
    }

    public void Dispose()
    {
        if (_disposed && _graphics is null && !_retiredSceneResources.HasPending) { return; }
        _disposed = true;
        _speech?.Detach();
        _speech = null;
        _attachedSpeechPlayback = null;
        _uploadedSpeech = null;
        ReleaseGpuScene(waitForIdle: true);
        _scene = null;
        _decodedScene = null;
        _posedScene = null;
        ClearAnimationCatalog();
        _graphics = null;
    }

    /// <summary>True after all requested textures have reached the live viewer's resident or unavailable terminal state.</summary>
    public bool AppearanceTexturesSettled => TexturesSettled;

    internal bool TexturesSettled =>
        _mesh?.TexturesReady == true &&
        _waterTextureEntries.All(static entry => entry.IsReady) &&
        _independentSkinBindings.Values.All(static binding => binding.IsReady) &&
        (_eyeBinding?.IsReady ?? true) &&
        (_ghostLayer?.IsReady ?? true) &&
        _textureCache is
        {
            PendingResolveCount: 0,
            PendingUploadCount: 0,
            PendingUploadDispatch: 0,
        };

    /// <summary>
    ///     Completes all validation and UPLOAD-heap materialization before publishing Ready. The
    ///     host does not call Render until Ready, so deferring this transition to a first frame would
    ///     deadlock the control and session permanently.
    /// </summary>
    private void BuildGpuScene()
    {
        var graphics = _graphics ??
                       throw new InvalidOperationException("The D3D12 graphics context is unavailable.");
        var posed = _posedScene ??
                    throw new InvalidOperationException("The Bethesda scene pose is unavailable.");

        var buildStarted = Stopwatch.GetTimestamp();
#pragma warning disable S1854 // definite-assignment seed for the finally-block read; every reachable path overwrites it
        var outcome = "faulted";
#pragma warning restore S1854
        var meshUploadMilliseconds = 0d;
        var rawSkyMilliseconds = 0d;
        var referencePipelineMilliseconds = 0d;
        var staticRendererMilliseconds = 0d;
        var waterRendererMilliseconds = 0d;
        Log.Debug(
            "BethesdaSceneViewer: GPU-scene construction started game={0} purpose={1} parts={2}.",
            posed.Source.Game,
            posed.Source.Purpose,
            posed.Source.MeshParts.Count);

        try
        {
            _textureResolver = posed.Source.TexturePlan is { } texturePlan
                ? new NifGpuTextureResolver(texturePlan, posed.Source.GeneratedTextures)
                : new NifGpuTextureResolver(posed.Source.TextureSourcePaths, posed.Source.GeneratedTextures);
            if (CaptureTextureReads)
            {
                // Legacy source-only scenes still draw; absent receipts keep their pixels memory-only.
                _textureReads = _textureResolver.AssetSelection?.CaptureReads();
            }
            _textureCache = new GpuTextureCache12(
                    graphics.Gpu,
                    graphics.Recorder,
                    graphics.DescriptorHeap,
                    _textureResolver,
                    graphics.DeletionQueue)
                .RegisterWith(ResourceRegistry.Instance, "bethesda-scene-viewer");
            // Synchronous mapped UPLOAD backing is intentional for the first asset-viewer session:
            // materialization can finish before Ready without borrowing the host's closed command
            // list, and the static scene pays no recurring upload cost.
            _geometryArena = new GpuGeometryArena12(
                    graphics.Gpu,
                    backingMode: GpuGeometryArenaBackingMode.UploadHeap)
                .RegisterWith(ResourceRegistry.Instance, "bethesda-scene-viewer");

            var sourceLabel = string.IsNullOrWhiteSpace(posed.Source.SourceLabel)
                ? "Bethesda viewer scene"
                : posed.Source.SourceLabel;
            var meshUploadStarted = Stopwatch.GetTimestamp();
            var materialization = ReferenceMeshCache12.UploadDecodedMesh(
                null,
                sourceLabel,
                posed.Mesh,
                _geometryArena,
                graphics.DeletionQueue,
                _textureCache,
                starfieldLayerDiagnostics: StarfieldLayerStackDiagnostics.Viewer);
            meshUploadMilliseconds = Stopwatch.GetElapsedTime(meshUploadStarted).TotalMilliseconds;
            if (materialization.Status is MeshMaterializationStatus.RetryableFailure or
                MeshMaterializationStatus.PhysicalBudgetDeferred)
            {
                throw new InvalidOperationException("GPU mesh materialization failed.");
            }

            _mesh = materialization.Mesh;
            if (_mesh is null)
            {
                outcome = "empty-materialization";
                PublishState(
                    BethesdaSceneViewerRenderState.Faulted,
                    BuildEmptySceneStatus(posed));
                ReleaseGpuScene(waitForIdle: false);
                return;
            }

            ConfigureAnimationPlayer();

            var rawSkyStarted = Stopwatch.GetTimestamp();
            ConfigureRawSkyRenderer(graphics, posed);
            rawSkyMilliseconds = Stopwatch.GetElapsedTime(rawSkyStarted).TotalMilliseconds;
            var hasRawSkyCandidates = _rawSkyCandidates.Count > 0;
            var hasOrdinaryGeometry = _mesh.Submeshes.Any(submesh =>
                submesh.IndexCount > 0 &&
                !IsDedicatedRawSkySubmesh(posed, submesh));
            var hasWater = _mesh.WaterPlanesLocal.Count > 0;
            var alphaToCoverageFallbackCount = 0;
            string? alphaToCoverageFallbackReason = null;
            if (!hasOrdinaryGeometry && !hasRawSkyCandidates && !hasWater)
            {
                outcome = "no-drawable-content";
                PublishState(
                    BethesdaSceneViewerRenderState.Faulted,
                    BuildEmptySceneStatus(posed));
                ReleaseGpuScene(waitForIdle: false);
                return;
            }

            var hasGeometry = false;
            if (hasOrdinaryGeometry)
            {
                // The Mesh and NPC viewers share one app-scoped D3D12 context. Their reference
                // PSOs are scene-invariant within one game, so borrow the context's game-keyed
                // factory instead of paying driver pipeline creation on every selected mesh/NPC scene.
                Log.Debug(
                    "BethesdaSceneViewer: reference-pipeline acquisition started game={0}.",
                    posed.Source.Game);
                var referencePipelineStarted = Stopwatch.GetTimestamp();
                _pipelines = graphics.GetOrCreateReferencePipelines(posed.Source.Game);
                referencePipelineMilliseconds =
                    Stopwatch.GetElapsedTime(referencePipelineStarted).TotalMilliseconds;
                Log.Debug(
                    "BethesdaSceneViewer: reference-pipeline acquisition completed game={0} elapsed={1:F2} ms.",
                    posed.Source.Game,
                    referencePipelineMilliseconds);
                var staticRendererStarted = Stopwatch.GetTimestamp();
                if (posed.Source.GhostLook is { } ghostLook)
                {
                    _ghostLayer = new BethesdaViewerGhostLayer12(_textureCache, ghostLook);
                }

                _staticRenderer = new BethesdaViewerStaticRenderer12(
                    _mesh,
                    posed,
                    _pipelines,
                    graphics.RingBuffer,
                    graphics.DescriptorHeap,
                    _textureCache.WhitePixel.BindlessIndex,
                    _classicSkinFactorOneRequested,
                    _independentSkinAlbedoRequested,
                    AcquireIndependentSkinAlbedo,
                    _oblivionEyesRequested,
                    AcquireEyeCube,
                    part => _animatedPose?.IsPartVisible(part) ?? posed.IsPartVisible(part, _visibleMeshFrame),
                    part => _animatedPose?.GetPreparedPartCenter(part),
                    part => _animatedPose?.GetPreparedPartFront(part),
                    part => _animatedPose?.GetPreparedPartMove(part),
                    _ghostLayer);
                staticRendererMilliseconds =
                    Stopwatch.GetElapsedTime(staticRendererStarted).TotalMilliseconds;
                Log.Info(
                    "BethesdaSceneViewer: skin-factor-one diagnostic game={0} requested={1} " +
                    "eligibleDraws={2} selectedDraws={3}",
                    posed.Source.Game,
                    _classicSkinFactorOneRequested,
                    _staticRenderer.ClassicSkinEligibleDrawCount,
                    _staticRenderer.ClassicSkinFactorOneDrawCount);
                Log.Info("BethesdaSceneViewer: independent-skin diagnostic game={0} requested={1} selectedDraws={2}",
                    posed.Source.Game, _independentSkinAlbedoRequested, _staticRenderer.IndependentSkinAlbedoDrawCount);
                hasGeometry = _staticRenderer.DrawableCount > 0;
                alphaToCoverageFallbackCount = _staticRenderer.AlphaToCoverageFallbackCount;
                alphaToCoverageFallbackReason = _staticRenderer.AlphaToCoverageFallbackReason;
                if (_staticRenderer.DescribeOpaqueSpecialization() is { } specializationCensus)
                {
                    // The Ready text is transient UI state. Persist the same route census so a
                    // successful native Actors/Mesh capture can prove that eligible draws selected
                    // the direct shader, rather than proving only that its PSO was available.
                    Log.Info(
                        "BethesdaSceneViewer: opaque-specialization census game={0} " +
                        "classicSkinRequested={1} classicSkinDirectAvailable={2} detail={3}",
                        posed.Source.Game,
                        _pipelines.DirectClassicSkinRequested,
                        _pipelines.DirectClassicSkinAvailable,
                        specializationCensus);
                }
            }

            if (hasWater)
            {
                var waterRendererStarted = Stopwatch.GetTimestamp();
                ConfigureWaterRenderer(graphics, posed);
                waterRendererMilliseconds =
                    Stopwatch.GetElapsedTime(waterRendererStarted).TotalMilliseconds;
            }

            if (!hasGeometry && !hasRawSkyCandidates && _waterRenderer is null)
            {
                outcome = "no-materialized-draws";
                PublishState(
                    BethesdaSceneViewerRenderState.Faulted,
                    BuildEmptySceneStatus(posed));
                ReleaseGpuScene(waitForIdle: false);
                return;
            }

            outcome = "ready";
            PublishState(
                BethesdaSceneViewerRenderState.Ready,
                BuildReadyStatus(
                    posed,
                    hasGeometry,
                    _rawSkyClassifiedPartCount > 0,
                    hasWater,
                    alphaToCoverageFallbackCount,
                    alphaToCoverageFallbackReason));
        }
        catch (Exception ex)
        {
            outcome = $"exception:{ex.GetType().Name}";
            ReleaseGpuScene(waitForIdle: false);
            PublishState(
                BethesdaSceneViewerRenderState.Faulted,
                $"Native Bethesda renderer setup failed: {ex.Message}");
        }
        finally
        {
            var totalMilliseconds = Stopwatch.GetElapsedTime(buildStarted).TotalMilliseconds;
            Log.Info(
                "BethesdaSceneViewer: GPU-scene construction timing game={0} outcome={1} total={2:F2} ms " +
                "meshUpload={3:F2} ms rawSky={4:F2} ms referencePipelines={5:F2} ms " +
                "staticRenderer={6:F2} ms waterRenderer={7:F2} ms.",
                posed.Source.Game,
                outcome,
                totalMilliseconds,
                meshUploadMilliseconds,
                rawSkyMilliseconds,
                referencePipelineMilliseconds,
                staticRendererMilliseconds,
                waterRendererMilliseconds);
            RendererProfilerTrace.Event("bethesda-viewer-gpu-scene-construction", new Dictionary<string, object?>
            {
                ["game"] = posed.Source.Game.ToString(),
                ["purpose"] = posed.Source.Purpose.ToString(),
                ["outcome"] = outcome,
                ["totalMilliseconds"] = totalMilliseconds,
                ["meshUploadMilliseconds"] = meshUploadMilliseconds,
                ["rawSkyMilliseconds"] = rawSkyMilliseconds,
                ["referencePipelineMilliseconds"] = referencePipelineMilliseconds,
                ["staticRendererMilliseconds"] = staticRendererMilliseconds,
                ["waterRendererMilliseconds"] = waterRendererMilliseconds,
            });
        }
    }

    private BethesdaViewerAnimationClip? SelectedClip => _selectedNeutralClip ?? (
        _decodedScene is not null &&
        (uint)_selectedAnimationClipIndex < (uint)_decodedScene.AnimationClips.Count
            ? _decodedScene.AnimationClips[_selectedAnimationClipIndex]
            : null);

    private bool HasPlayableGeometry => SelectedClip?.MeshFrames is not null || _animatedPose?.HasAnimatedGeometry == true;

    /// <summary>A manually selected clip, including a non-HKX clip, takes precedence over the static default.</summary>
    private BethesdaViewerHavokAnimation? EffectiveHavokPose => SelectedClip is { } clip
        ? clip.HavokAnimation : _decodedScene?.InitialHavokPose;

    /// <summary>Retires a stale audio opening without allowing a later provider revival to animate another source.</summary>
    private ActorSpeechFrame? SampleSpeechFrame()
    {
        if (_speech is not { } speech)
        {
            return null;
        }
        try
        {
            if (speech.TrySample(out var frame))
            {
                return frame;
            }
        }
        catch (Exception failure) when (failure is not OutOfMemoryException and not StackOverflowException)
        {
            PublishSpeechWarning(failure.Message);
        }
        speech.Detach();
        _speech = null;
        _attachedSpeechPlayback = null;
        _uploadedSpeech = null;
        ConfigureAnimationPlayer();
        return null;
    }

    private void PublishSpeechWarning(string reason)
    {
        var warning = $"Speech playback was detached: {reason}";
        Log.Warn("BethesdaSceneViewer: {0}", warning);
        PublishState(BethesdaSceneViewerRenderState.Ready,
            string.IsNullOrWhiteSpace(_statusMessage) ? warning : $"{_statusMessage} {warning}");
    }

    private void ConfigureAnimationPlayer()
    {
        ClearAnimatedVertexBufferViews();
        _animatedPose = null;
        _animationUploadFallbackCount = 0;
        _animationPoseFailed = false;
        var clip = _speech?.ResponseIdle ?? SelectedClip;
        _visibleMeshFrame = clip?.MeshFrames?.FrameAt(_animationClockSeconds);
        if (_visibleMeshFrame.HasValue) return; // Each frame already owns static geometry and material bindings.
        var strictHavok = EffectiveHavokPose is not null;
        if (_decodedScene is null || _mesh is null || (clip is null && !strictHavok && _speech is null))
        {
            _animationPlaying = false;
            return;
        }

        try
        {
            if (clip is { MorphWeightTracks.Length: > 0 })
            {
                Log.Warn(
                    "BethesdaSceneViewer: clip '{0}' retains {1} morph-weight track(s), but sampled-weight tracks have no authored geometry binding.",
                    clip.Name,
                    clip.MorphWeightTracks.Length);
            }
            var animatedPose = new BethesdaViewerAnimatedPose12(_decodedScene, _mesh, clip, _speech);
            if (!animatedPose.HasAnimatedGeometry)
            {
                if (strictHavok)
                {
                    throw new NotSupportedException("The explicit HKX clip has no complete native actor geometry route.");
                }
                _animationPlaying = false;
                return;
            }

            _animatedPose = animatedPose;
            if (clip?.GeometryMorphTracks is { Length: > 0 } geometryMorphs)
            {
                Log.Info("BethesdaSceneViewer: clip '{0}' evaluates {1} authored relative geometry morph track(s).",
                    clip.Name, geometryMorphs.Length);
            }
        }
        catch (Exception ex) when (!strictHavok && ex is not OutOfMemoryException and
                                   not StackOverflowException and
                                   not OperationCanceledException)
        {
            _animationPoseFailed = true;
            if (_speech is not null)
            {
                _speech.Detach();
                _speech = null;
                _attachedSpeechPlayback = null;
                _uploadedSpeech = null;
                ConfigureAnimationPlayer();
                PublishSpeechWarning(ex.Message);
                return;
            }
            _animationPlaying = false;
            Log.Warn(
                "BethesdaSceneViewer: animation clip '{0}' was disabled: {1}",
                clip?.Name ?? "Speech",
                ex.Message);
        }
    }

    private void ClearAnimatedVertexBufferViews()
    {
        if (_mesh is null)
        {
            return;
        }

        // A ring-buffer view belongs only to the animator that published it. Clip changes can
        // select a morph-only or otherwise unsupported clip, so clear the old override before
        // constructing the replacement; otherwise later frames keep drawing stale ring memory.
        foreach (var submesh in _mesh.Submeshes)
        {
            submesh.AnimatedVertexBufferView = null;
        }
    }

    private void ConfigureRawSkyRenderer(
        BethesdaSceneViewerGraphicsContext12 graphics,
        BethesdaViewerPosedScene12 posed)
    {
        var mesh = _mesh ??
                   throw new InvalidOperationException("The viewer mesh is unavailable.");

        _rawSkyCandidates.Clear();
        _rawSkyClassifiedPartCount = 0;
        _rawSkyMissingAuthoredTextureCount = 0;
        _rawSkyResidentLayerCount = -1;
        _rawSkyPendingTextureCount = 0;
        _rawSkyUnavailableTextureCount = 0;
        _rawSkyRequiresContinuousFrames = false;
        _rawSkyAtmosphere = AtmosphereState.Resolve(
            RawSkyPreviewHour,
            game: posed.Source.Game);

        foreach (var cached in mesh.Submeshes
                     .Where(static submesh => submesh.IndexCount > 0)
                     .OrderBy(submesh => ResolveNativeSemantics(posed, submesh).RenderOrder)
                     .ThenBy(static submesh => submesh.MaterializationSourceIndex))
        {
            var sourceIndex = cached.MaterializationSourceIndex;
            var native = ResolveNativeSemantics(posed, cached);
            if (!BethesdaViewerNativeSkyPolicy.IsDedicatedRawNifLayer(
                    posed.Source.Purpose,
                    native.SkyType))
            {
                continue;
            }

            _rawSkyClassifiedPartCount++;
            var type = native.SkyType!.Value;
            var decoded = posed.Mesh.Submeshes[sourceIndex];
            GpuTextureCache12.Entry? authoredTexture = null;
            if (type is SkyObjectType.Stars or SkyObjectType.Clouds)
            {
                // A null/empty texture path materializes as the cache's pinned white fallback.
                // Admitting it here would fabricate a star field or opaque cloud sheet, so omit the
                // layer instead. A non-empty but unresolved path remains a candidate and is admitted
                // only if its stable descriptor eventually becomes resident.
                if (string.IsNullOrWhiteSpace(decoded.DiffuseTexturePath))
                {
                    _rawSkyMissingAuthoredTextureCount++;
                    continue;
                }

                authoredTexture = cached.Diffuse;
            }

            var layer = BuildRawSkyLayer(
                decoded,
                native,
                type,
                sourceIndex,
                authoredTexture?.BindlessIndex ?? uint.MaxValue);
            _rawSkyCandidates.Add(new RawSkyCandidate(layer, authoredTexture));
        }

        if (_rawSkyCandidates.Count == 0)
        {
            return;
        }

        // Construct before Ready. Any shader/PSO failure is caught by BuildGpuScene, released, and
        // reported as Faulted; Render never owns lazy construction or a first-frame exception.
        _skyGeometry = new SkyGeometryRenderer12(
            graphics.Gpu,
            graphics.Recorder,
            graphics.RingBuffer,
            graphics.RootSignature,
            graphics.DescriptorHeap);
        RefreshRawSkyLayers();
    }

    private bool RefreshRawSkyLayers()
    {
        if (_skyGeometry is null)
        {
            return false;
        }

        var activeLayerCount = 0;
        var pendingTextureCount = 0;
        var unavailableTextureCount = 0;
        foreach (var candidate in _rawSkyCandidates)
        {
            if (candidate.AuthoredTexture is null || candidate.AuthoredTexture.IsResident)
            {
                activeLayerCount++;
            }
            else if (candidate.AuthoredTexture.IsReady)
            {
                // IsReady without IsResident is the cache's terminal missing/failed state. Keep the
                // layer withheld permanently rather than sampling the white placeholder descriptor.
                unavailableTextureCount++;
            }
            else
            {
                pendingTextureCount++;
            }
        }

        var activeLayersChanged = activeLayerCount != _rawSkyResidentLayerCount;
        var availabilityChanged = activeLayersChanged ||
                                  pendingTextureCount != _rawSkyPendingTextureCount ||
                                  unavailableTextureCount != _rawSkyUnavailableTextureCount;
        if (activeLayersChanged)
        {
            _skyGeometry.SetLayers(_rawSkyCandidates
                .Where(static candidate =>
                    candidate.AuthoredTexture is null || candidate.AuthoredTexture.IsResident)
                .Select(static candidate => candidate.Layer)
                .ToArray());
        }

        _rawSkyResidentLayerCount = activeLayerCount;
        _rawSkyPendingTextureCount = pendingTextureCount;
        _rawSkyUnavailableTextureCount = unavailableTextureCount;
        // Pending texture work already keeps frames flowing through !TexturesSettled. Once a
        // missing path settles as unavailable, do not burn frames animating a layer that was never
        // admitted; only a resident authored cloud sheet can require a persistent session clock.
        _rawSkyRequiresContinuousFrames = _rawSkyCandidates.Any(static candidate =>
            (candidate.AuthoredTexture is null || candidate.AuthoredTexture.IsResident) &&
            candidate.Layer.Type == SkyObjectType.Clouds &&
            candidate.Layer.ScrollSpeed != Vector2.Zero);
        return availabilityChanged;
    }

    private void RefreshRawSkyReadyState()
    {
        if (_state != BethesdaSceneViewerRenderState.Ready || _posedScene is not { } posed)
        {
            return;
        }

        var hasGeometry = _staticRenderer?.DrawableCount > 0;
        var hasRawSkyCandidates = _rawSkyCandidates.Count > 0;
        var hasRawSky = _rawSkyClassifiedPartCount > 0;
        var hasWater = _waterRenderer is not null;
        if (hasRawSkyCandidates &&
            _rawSkyResidentLayerCount == 0 &&
            _rawSkyPendingTextureCount == 0 &&
            _rawSkyUnavailableTextureCount > 0 &&
            !hasGeometry &&
            !hasWater)
        {
            PublishState(
                BethesdaSceneViewerRenderState.Faulted,
                BuildTerminalRawSkyFailureStatus(posed));
            return;
        }

        PublishState(
            BethesdaSceneViewerRenderState.Ready,
            BuildReadyStatus(
                posed,
                hasGeometry,
                hasRawSky,
                hasWater,
                _staticRenderer?.AlphaToCoverageFallbackCount ?? 0,
                _staticRenderer?.AlphaToCoverageFallbackReason));
    }

    private static SkyGeometryLayer BuildRawSkyLayer(
        DecodedSubmesh12 decoded,
        DecodedBethesdaViewerSubmeshSemantics12 native,
        SkyObjectType type,
        int sourceIndex,
        uint textureIndex)
    {
        var positions = new float[decoded.Vertices.Length * 3];
        var uvs = new float[decoded.Vertices.Length * 2];
        for (var vertexIndex = 0; vertexIndex < decoded.Vertices.Length; vertexIndex++)
        {
            var vertex = decoded.Vertices[vertexIndex];
            var positionOffset = vertexIndex * 3;
            positions[positionOffset] = vertex.Position.X;
            positions[positionOffset + 1] = vertex.Position.Y;
            positions[positionOffset + 2] = vertex.Position.Z;
            var uvOffset = vertexIndex * 2;
            uvs[uvOffset] = vertex.TexCoord.X;
            uvs[uvOffset + 1] = vertex.TexCoord.Y;
        }

        var vertexColors = native.AuthoredSkyVertexColors is { } colors &&
                           colors.Length == decoded.Vertices.Length * 4
            ? colors
            : null;
        return new SkyGeometryLayer
        {
            Positions = positions,
            Uvs = uvs,
            VertexColors = vertexColors,
            Indices = decoded.Indices,
            Type = type,
            TextureIndex = textureIndex,
            ScrollSpeed = type == SkyObjectType.Clouds
                ? decoded.UvScrollVelocity
                : Vector2.Zero,
            CloudSourceIndex = type == SkyObjectType.Clouds ? sourceIndex : -1,
        };
    }

    private static float ResolveRawSkyRadius(BethesdaSceneViewerCameraFrame camera)
    {
        // The asset viewer uses a much tighter far plane than the world renderer. Keep the
        // camera-centred authored sky inside that frustum while retaining the renderer's world
        // default for every existing call site.
        var insideFarPlane = camera.FarPlane * 0.9f;
        if (float.IsFinite(insideFarPlane) && insideFarPlane > camera.NearPlane)
        {
            return insideFarPlane;
        }

        return MathF.Max(camera.NearPlane * 2f, 1f);
    }

    private static bool IsDedicatedRawSkySubmesh(
        BethesdaViewerPosedScene12 posed,
        CachedSubmesh12 submesh)
    {
        var native = ResolveNativeSemantics(posed, submesh);
        return BethesdaViewerNativeSkyPolicy.IsDedicatedRawNifLayer(
            posed.Source.Purpose,
            native.SkyType);
    }

    private static DecodedBethesdaViewerSubmeshSemantics12 ResolveNativeSemantics(
        BethesdaViewerPosedScene12 posed,
        CachedSubmesh12 submesh)
    {
        var sourceIndex = submesh.MaterializationSourceIndex;
        if ((uint)sourceIndex >= (uint)posed.Source.MeshParts.Count ||
            (uint)sourceIndex >= (uint)posed.Mesh.Submeshes.Count)
        {
            throw new InvalidDataException(
                $"Materialized submesh has no matching native viewer source (index {sourceIndex}).");
        }

        return posed.Source.MeshParts[sourceIndex].NativeSemantics;
    }

    private void ConfigureWaterRenderer(
        BethesdaSceneViewerGraphicsContext12 graphics,
        BethesdaViewerPosedScene12 posed)
    {
        var textureCache = _textureCache ??
                           throw new InvalidOperationException("The viewer texture cache is unavailable.");
        var mesh = _mesh ??
                   throw new InvalidOperationException("The viewer mesh is unavailable.");

        _waterRenderer = new WaterRenderer12(
            graphics.Gpu,
            graphics.Recorder,
            graphics.RingBuffer,
            graphics.RootSignature,
            graphics.DescriptorHeap,
            graphics.DeletionQueue);
        _waterRenderer.SetGame(posed.Source.Game);
        _waterRenderer.LoadData(
            new Dictionary<(int gx, int gy), CellRecord>(),
            (float?)null);
        _waterRenderer.SetNifWaterPlanes(mesh.WaterPlanesLocal);
        _waterRenderer.FlatNormalBindlessIndex = textureCache.FlatNormal.BindlessIndex;

        var normalPaths = new List<string>(posed.WaterNormalTexturePaths);
        if (posed.Source.Game == BethesdaGame.Starfield)
        {
            foreach (var path in StarfieldWaterApproximation.InferredGlobalTexturePaths)
            {
                if (!normalPaths.Contains(path, StringComparer.OrdinalIgnoreCase))
                {
                    normalPaths.Add(path);
                }
            }
        }

        var normalIndices = new List<uint?>(3);
        foreach (var path in normalPaths.Take(3))
        {
            var entry = textureCache.GetOrUpload(path, isNormalMap: true);
            _waterTextureEntries.Add(entry);
            normalIndices.Add(entry.BindlessIndex);
        }

        _waterRenderer.SetAppearance(
            appearance: null,
            normalMapBindlessIndices: normalIndices.Count == 0 ? null : normalIndices);
    }

    private ClassicSkinIndependentGpuBinding12 AcquireIndependentSkinAlbedo(int sourceIndex, ClassicSkinAuthoredAlbedo albedo)
    {
        if (_independentSkinBindings.TryGetValue(sourceIndex, out var existing)) return existing;
        var binding = ClassicSkinIndependentGpuBinding12.Acquire(
            _textureCache ?? throw new InvalidOperationException("The scene texture cache is unavailable."), albedo);
        try { _independentSkinBindings.Add(sourceIndex, binding); }
        catch { binding.Dispose(); throw; }
        return binding;
    }

    private OblivionEyeGpuBinding12 AcquireEyeCube() => _eyeBinding ??= new OblivionEyeGpuBinding12(
        _textureCache ?? throw new InvalidOperationException("The scene texture cache is unavailable."));

    private void ReleaseGpuScene(bool waitForIdle)
    {
        if (waitForIdle && !_sceneRetirementProven &&
            _graphics is not null &&
            (_mesh is not null ||
             _textureCache is not null ||
             _pipelines is not null ||
             _skyGeometry is not null ||
             _waterRenderer is not null || _retiredSceneResources.HasPending))
        {
            try
            {
                _graphics.WaitForGpuIdle();
                _sceneRetirementProven = true;
            }
            catch (Exception exception)
            {
                Log.Warn("BethesdaSceneViewer: GPU idle wait before scene release failed: {0}", exception.Message);
                if (!_graphics.IsDeviceTerminal) { throw; }
                _sceneRetirementProven = true;
            }
        }

        var skyGeometry = _skyGeometry;
        _skyGeometry = null;
        QueueRetiredSceneResource(skyGeometry, "raw sky renderer");
        _rawSkyCandidates.Clear();
        _rawSkyClassifiedPartCount = 0;
        _rawSkyMissingAuthoredTextureCount = 0;
        _rawSkyResidentLayerCount = -1;
        _rawSkyPendingTextureCount = 0;
        _rawSkyUnavailableTextureCount = 0;
        _rawSkyRequiresContinuousFrames = false;
        _rawSkyAtmosphere = default;

        _animatedPose = null;

        var mesh = _mesh;
        _mesh = null;
        _ordinarySpecularLogged = false;
        QueueRetiredSceneResource(mesh, "mesh cache entry");

        var textureCache = _textureCache;
        if (textureCache is not null)
        {
            foreach (var entry in _waterTextureEntries)
            {
                _retiredSceneResources.Add(() => textureCache.Release(entry), "water texture lease");
            }
        }
        _waterTextureEntries.Clear();
        foreach (var binding in _independentSkinBindings.Values)
            QueueRetiredSceneResource(binding, "independent skin textures");
        _independentSkinBindings.Clear();
        QueueRetiredSceneResource(_eyeBinding, "eye reflection cube");
        _eyeBinding = null;
        QueueRetiredSceneResource(_ghostLayer, "glow over a ghost");
        _ghostLayer = null;

        var waterRenderer = _waterRenderer;
        _waterRenderer = null;
        QueueRetiredSceneResource(waterRenderer, "water renderer");
        _staticRenderer = null;
        // Borrowed from BethesdaSceneViewerGraphicsContext12's game-keyed cache; the context owns
        // and disposes it before its root signature. A scene switch only drops this reference.
        _pipelines = null;
        _textureCache = null;
        QueueRetiredSceneResource(textureCache, "texture cache", 1);
        var textureResolver = _textureResolver;
        _textureResolver = null;
        QueueRetiredSceneResource(textureResolver, "texture resolver", 2);
        var textureReads = _textureReads;
        _textureReads = null;
        if (textureReads is not null)
        {
            // Stage 1 drains all resolve/upload workers; stage 2 releases the source. Keep the scope and
            // its async children retained across a failed drain, and restore its parent on this owner thread.
            _retiredSceneResources.Add(() =>
            {
                _capturedTextureReads = textureResolver?.HasCompleteReadReceipts == true &&
                    textureCache?.HasUploadFailure == false ? textureReads.Receipts : null;
                textureReads.Dispose();
            }, "native tile texture receipts", 3);
        }
        var geometryArena = _geometryArena;
        _geometryArena = null;
        QueueRetiredSceneResource(geometryArena, "geometry arena", 1);
        _retiredSceneResources.Dispose();
        _sceneRetirementProven = false;
    }

    /// <summary>Transfers a retired scene resource while preserving its later-stage prerequisites.</summary>
    /// <param name="resource">Owned resource whose GPU use has already been retired.</param>
    /// <param name="resourceName">Diagnostic label.</param>
    /// <param name="stage">Dependency order: bindings, caches/arena, then resolver.</param>
    private void QueueRetiredSceneResource(IDisposable? resource, string resourceName, int stage = 0)
    {
        _retiredSceneResources.Add(resource, resourceName, stage);
    }

    private void PublishState(BethesdaSceneViewerRenderState state, string? message)
    {
        if (state == BethesdaSceneViewerRenderState.Faulted)
        {
            ClearAnimatedVertexBufferViews();
            _animatedPose = null;
            _animationPlaying = false;
            _animationUploadFallbackCount = 0;
        }

        if (_state == state && string.Equals(_statusMessage, message, StringComparison.Ordinal))
        {
            return;
        }

        _state = state;
        _statusMessage = message;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ClearAnimationCatalog()
    {
        _selectedNeutralClip = null;
        _animationPlaybackEnded = false;
        ClearAnimatedVertexBufferViews();
        _animatedPose = null;
        _animationClipNames = [];
        _visibleMeshFrame = null;
        _selectedAnimationClipIndex = -1;
        _animationClockSeconds = 0f;
        _animationClockWindow = default;
        _animationPlaying = false;
        _animationUploadFallbackCount = 0;
        _animationPoseFailed = false;
    }

    private static string BuildPreparationStatus(BethesdaViewerPosedScene12 posed)
    {
        var message = posed.UnsupportedMeshParts.Count == 0
            ? "Native Bethesda scene validated; waiting for D3D12 initialization."
            : $"Native Bethesda scene validated with {posed.UnsupportedMeshParts.Count} unsupported mesh part(s); waiting for D3D12 initialization.";
        var rawSkyCount = posed.Source.MeshParts.Count(part =>
            BethesdaViewerNativeSkyPolicy.IsDedicatedRawNifLayer(
                posed.Source.Purpose,
                part.NativeSemantics.SkyType));
        if (rawSkyCount > 0)
        {
            message +=
                $" {rawSkyCount} exact raw-NIF Sky/Stars/Clouds part(s) are reserved for the dedicated camera-centered preview.";
        }
        return posed.Warnings.Count == 0
            ? message
            : $"{message} {string.Join(" ", posed.Warnings.Take(2))}";
    }

    private string BuildEmptySceneStatus(BethesdaViewerPosedScene12 posed)
    {
        var message = "The scene contains no drawable native geometry or authored water pass.";
        if (_rawSkyClassifiedPartCount > 0)
        {
            message +=
                $" {_rawSkyClassifiedPartCount} exact raw-NIF sky part(s) were classified, but no drawable layer retained an authored texture/geometry payload.";
        }
        return posed.UnsupportedMeshParts.Count == 0
            ? message
            : $"{message} {FormatUnsupported(posed.UnsupportedMeshParts)}";
    }

    private string BuildReadyStatus(
        BethesdaViewerPosedScene12 posed,
        bool hasGeometry,
        bool hasRawSky,
        bool hasWater,
        int alphaToCoverageFallbackCount,
        string? alphaToCoverageFallbackReason)
    {
        var routes = new List<string>(3);
        if (hasRawSky && _rawSkyResidentLayerCount > 0)
        {
            routes.Add("camera-centered authored raw-NIF sky");
        }
        if (hasGeometry)
        {
            routes.Add("native material geometry");
        }
        if (hasWater)
        {
            routes.Add("authored water");
        }
        var message = routes.Count > 0
            ? $"Ready: rendering {string.Join(", ", routes)} directly from '{posed.Source.SourceLabel}'."
            : $"Ready: preparing camera-centered raw-NIF sky from '{posed.Source.SourceLabel}' while authored textures resolve.";
        if (posed.StitchedVertexCount > 0)
        {
            message += $" {posed.StitchedVertexCount} posed boundary vertices stitched.";
        }
        if (posed.UnsupportedMeshParts.Count > 0)
        {
            message += $" {FormatUnsupported(posed.UnsupportedMeshParts)}";
        }
        if (hasGeometry)
        {
            message +=
                " Material/specular response uses neutral studio lighting; record-level weather and local lights are unavailable.";
            if (_staticRenderer?.DescribeOpaqueSpecialization() is { } specialization)
            {
                message += $" {specialization}";
            }
        }
        if (hasRawSky)
        {
            message +=
                " Resident Raw-NIF Sky/Stars/Clouds layers use their authored geometry and type-specific blending with a neutral clear-noon atmosphere; cloud tint/opacity and star visibility are held at neutral inspection strength, and baked star/cloud textures draw only when authored and resolved. Record weather, climate, and time are unavailable.";
            if (_rawSkyPendingTextureCount > 0)
            {
                message +=
                    $" {_rawSkyPendingTextureCount} authored star/cloud texture layer(s) are still resolving; those layers remain withheld until resident.";
            }
            if (_rawSkyUnavailableTextureCount > 0)
            {
                message +=
                    $" {_rawSkyUnavailableTextureCount} authored star/cloud texture layer(s) resolved unavailable and were omitted; no white placeholder was substituted.";
            }
            if (_rawSkyMissingAuthoredTextureCount > 0)
            {
                message +=
                    $" {_rawSkyMissingAuthoredTextureCount} textured sky part(s) were omitted because no baked texture was authored.";
            }
        }
        if (hasWater)
        {
            message +=
 " Standalone water has no record-level WATR context; the existing game-profile fallback is explicit.";
        }
        if (SelectedClip is { MeshFrames: not null } meshClip)
        {
            message += $" Playing native clip '{meshClip.Name}'.";
        }
        else if (_animatedPose?.HasAnimatedGeometry == true && SelectedClip is { } clip)
        {
            message +=
                $" Playing native clip '{clip.Name}' ({_animationClipNames.Length} available) through per-frame native pose buffers.";
            if (clip.MorphWeightTracks.Length > 0)
            {
                message +=
                    $" {clip.MorphWeightTracks.Length} retained morph-weight track(s) have no authored geometry binding and are not evaluated.";
            }
        }
        else if (_animationClipNames.Length > 0)
        {
            message +=
                $" {_animationClipNames.Length} animation clip(s) are retained, but the selected clip has no supported native deformed geometry.";
        }
        if (alphaToCoverageFallbackCount > 0)
        {
            var reason = string.IsNullOrWhiteSpace(alphaToCoverageFallbackReason)
                ? "native A2C is unavailable"
                : alphaToCoverageFallbackReason;
            message +=
                $" {alphaToCoverageFallbackCount} alpha-to-coverage part(s) use blend fallback because {reason}.";
        }
        if (posed.Warnings.Count > 0)
        {
            message += $" {string.Join(" ", posed.Warnings.Take(2))}";
        }

        return message;
    }

    private string BuildTerminalRawSkyFailureStatus(BethesdaViewerPosedScene12 posed)
    {
        var message =
            $"Native raw-NIF sky preview for '{posed.Source.SourceLabel}' has no drawable layer: " +
            $"{_rawSkyUnavailableTextureCount} authored star/cloud texture layer(s) resolved unavailable, and no placeholder was substituted.";
        if (_rawSkyMissingAuthoredTextureCount > 0)
        {
            message +=
                $" {_rawSkyMissingAuthoredTextureCount} additional textured sky part(s) had no baked texture authored.";
        }
        if (posed.UnsupportedMeshParts.Count > 0)
        {
            message += $" {FormatUnsupported(posed.UnsupportedMeshParts)}";
        }

        return message;
    }

    private static string FormatUnsupported(
        IReadOnlyList<BethesdaViewerUnsupportedMeshPart12> unsupported)
    {
        var first = unsupported[0];
        var suffix = unsupported.Count == 1 ? string.Empty : $" (+{unsupported.Count - 1} more)";
        return $"Skipped unsupported part {first.MeshPartIndex} ('{first.Name}'): {first.Reason}{suffix}.";
    }

    private sealed record RawSkyCandidate(
        SkyGeometryLayer Layer,
        GpuTextureCache12.Entry? AuthoredTexture);

    private static unsafe void BindViewerAtmosphere(
        ID3D12GraphicsCommandList commandList,
        int frameIndex,
        GpuRingBuffer12 ringBuffer,
        Vector3 cameraPosition,
        BethesdaViewerPreviewLightRig rig)
    {
        if (!ringBuffer.TryAllocate(
                frameIndex,
                AtmosphereBytes,
                out var allocation,
                GpuRingBuffer12.CbAlignment))
        {
            // The host already bound a complete neutral b3. A saturated ring loses only exact
            // camera-dependent specular/falloff for this frame, never the whole scene pass.
            return;
        }

        new Span<byte>((void*)allocation.CpuPtr, (int)AtmosphereBytes).Clear();
        var constants = (float*)allocation.CpuPtr;
        // A standalone asset has no CELL/WTHR lighting context. The rig is ours, not a game's
        // (BethesdaViewerPreviewLightPolicy): raw NIFs take the brighter model rig, qualified actors their studio
        // rig, other scenes the earlier neutral key and fill. Enabling any rig also activates authored specular and
        // environment maps, unlike the reference shader's flat-mode fallback.
        var studioSun = rig.KeyDirection;
        var keyStrength = rig.KeyStrength;
        var ambientStrength = rig.AmbientStrength;
        constants[(0 * 4) + 0] = studioSun.X;
        constants[(0 * 4) + 1] = studioSun.Y;
        constants[(0 * 4) + 2] = studioSun.Z;
        constants[(0 * 4) + 3] = 1f;
        constants[(1 * 4) + 0] = keyStrength;
        constants[(1 * 4) + 1] = keyStrength;
        constants[(1 * 4) + 2] = keyStrength;
        constants[(1 * 4) + 3] = 1f; // lighting enabled; shadow cascades remain disabled.
        constants[(2 * 4) + 0] = ambientStrength;
        constants[(2 * 4) + 1] = ambientStrength;
        constants[(2 * 4) + 2] = ambientStrength;
        constants[(2 * 4) + 3] = 1f; // neutral per-game ambient scale.
        constants[(4 * 4) + 3] = 1f; // HDR active for authored Lighting30.
        constants[(7 * 4) + 0] = cameraPosition.X;
        constants[(7 * 4) + 1] = cameraPosition.Y;
        constants[(7 * 4) + 2] = cameraPosition.Z;
        constants[(7 * 4) + 3] = 1f; // neutral fog power (fog stays disabled).
        constants[(9 * 4) + 3] = 1f; // neutral emissive multiplier.
        constants[(AtmosphereClipPlaneFloat4Slot * 4) + 3] = 1f;
        commandList.SetGraphicsRootConstantBufferView(
            GpuRootSignature12.Slots.AtmosphereCbv,
            allocation.GpuAddress);
    }
}
#endif
