#if WINDOWS_GUI
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.ExceptionServices;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using Slfx77.Multitool.Core.Lifetime;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Rendering.Npc;

/// <summary>Owns one windowless actor batch using the live Bethesda renderer and source-bound scene preparation.</summary>
/// <remarks>
///     All GPU access and disposal stay on the creating thread. A failed retirement retains the entire
///     ownership graph in one process slot; another batch must finish that retirement before allocating.
///     Preparation observes a two-minute cooperative deadline, and texture settlement is limited to thirty
///     seconds. Native driver calls and existing fence waits retain their own failure semantics.
/// </remarks>
internal sealed class NpcNativeCapture12 : IDisposable
{
    private static readonly object CaptureGate = new();

    private static NpcNativeCapture12? _retained;
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private const int LargestDrawnSize = 4096;

    private readonly int _size;

    /// <summary>
    ///     The size of the target, twice the picture's where it fits. Hair, leaves and fences are cut out once per pixel,
    ///     which the target's samples cannot smooth; shrinking the larger picture does.
    /// </summary>
    private readonly int _drawnSize;
    private CancellationToken _commandCancellationToken;
    private bool _portrait;
    private bool _modelThumbnail;
    // The model tile's stated eye (a classic mesh tile's octant); null keeps the fixed model tile eye.
    private System.Numerics.Vector3? _modelEyeDirection;
    private bool _straightAlphaCapture;
    private bool _statedBackdropCapture;
    // The stated backdrop's scene value under the current scene's canonical display transform, set by SetCaptureScene.
    private float _statedBackdropSceneValue;
    private float _animationTime;
    private float? _idleAnimationTime;
    private float? _materialTime;
    private bool _modelAnimationSample;
    private float[]? _animationSteps;
    private string? _havokAnimation;
    private string? _havokSkeleton;
    private NpcBrowserService? _source;
    private BethesdaSceneViewerGraphicsContext12.BethesdaSceneViewerGraphicsLease12? _lease;
    [SuppressMessage("Usage", "CA2213", Justification =
        "Dispose transfers graphics to RetiredResourceDisposal stage 1 after GPU retirement; failed child disposal retains this prerequisite.")]
    private BethesdaSceneViewerGraphicsContext12? _independentGraphics;
    [SuppressMessage("Usage", "CA2213", Justification =
        "Dispose transfers the session to RetiredResourceDisposal stage 0 after GPU retirement and retains failed release actions for retry.")]
    private BethesdaViewerRenderSession12? _session;
    private GpuOffscreenSceneTarget12? _target;
    private RetiredResourceDisposal? _retiredResources;
    private bool _running;
    private bool _unfencedSubmission;
    private bool _nativeUseUnproven;
    private bool _recording;
    private bool _sequenceActive;
    private bool _retirementProven;
    private bool _disposed;

    /// <summary>Creates an allocation-free owner that can be retained before source or native construction.</summary>
    /// <param name="size">Previously validated square output dimension.</param>
    private NpcNativeCapture12(int size)
    {
        _size = size;
        _drawnSize = size <= LargestDrawnSize / 2 ? size * 2 : size;
    }

    /// <summary>True only while native uses are retired and a source or output error can leave this batch reusable.</summary>
    internal bool CanContinue => !_disposed && !_unfencedSubmission && !_nativeUseUnproven && !_sequenceActive;

    /// <summary>
    ///     The opaque clear of a model tile drawn over the stated backdrop: the gray scene value the scene's canonical
    ///     display transform shows as 128 (BethesdaViewerDisplayTransformPolicy.StatedBackdropSceneValue), set with
    ///     each scene.
    /// </summary>
    private Vortice.Mathematics.Color4 StatedBackdropClear =>
        new(_statedBackdropSceneValue, _statedBackdropSceneValue, _statedBackdropSceneValue, 1f);

    /// <summary>Retries only the stopped capture owned by this calling thread; other owners remain untouched.</summary>
    internal static void RetryRetirementOnCurrentThread()
    {
        lock (CaptureGate)
        {
            if (_retained is not { } owner || owner._threadId != Environment.CurrentManagedThreadId)
            {
                return;
            }
            owner.VerifyAccess();
            if (owner._running)
            {
                throw new InvalidOperationException("A running native actor capture cannot be retired by a callback.");
            }
            owner.Dispose();
        }
    }

    /// <summary>Runs one serialized command batch and retires its native dependents before releasing source inputs.</summary>
    /// <param name="settings">Admitted native render options.</param>
    /// <param name="resolver">Already decoded, source-aware actor records; no ESM reread occurs.</param>
    /// <param name="texturePaths">Validated texture sources in their existing resolution order.</param>
    /// <param name="render">Synchronous batch body; it must not retain or move the capture owner to another thread.</param>
    /// <param name="cancellationToken">The command cancellation signal, linked to the existing preparation deadline.</param>
    /// <param name="selectedSources">Retained original GMST inventories from the same actor source preparation.</param>
    internal static void Run(NpcRenderSettings settings, NpcAppearanceResolver resolver, string[] texturePaths,
        Action<NpcNativeCapture12> render, CancellationToken cancellationToken = default,
        LoadOrderSelectionView? selectedSources = null)
    {
        NpcNativeCapturePolicy.Validate(settings);
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentNullException.ThrowIfNull(texturePaths);
        ArgumentNullException.ThrowIfNull(render);
        RunOwned(settings.SpriteSize, owner =>
        {
            owner._commandCancellationToken = cancellationToken;
            owner._portrait = settings.Portrait;
            owner._animationTime = settings.IdleAnimationTime ?? settings.AnimationTime ?? 0;
            owner._idleAnimationTime = settings.IdleAnimationTime;
            owner._animationSteps = settings.AnimationSteps?.ToArray();
            owner._havokAnimation = settings.HavokAnimation;
            owner._havokSkeleton = settings.HavokSkeleton;
            using var preparation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            preparation.CancelAfter(TimeSpan.FromMinutes(2));
            owner.Initialize(settings, resolver, texturePaths, preparation.Token, selectedSources);
            render(owner);
        }, cancellationToken: cancellationToken);
    }

    /// <summary>Captures an owned full-actor scene on the calling thumbnail worker, without borrowing the UI graphics stack.</summary>
    /// <param name="scene">Prepared geometry, generated textures and the immutable source plan owned by this scene.</param>
    /// <param name="size">Square output dimension between 1 and 4096.</param>
    /// <param name="portrait">Frames qualified humanoids as portraits; all other scenes retain the complete frame.</param>
    /// <param name="cancellationToken">The existing tile scheduler's cancellation and source-generation token.</param>
    /// <returns>Detached RGBA pixels only after native retirement has completed.</returns>
    internal static SpriteResult CapturePrepared(BethesdaViewerScene scene, int size, bool portrait,
        CancellationToken cancellationToken)
    {
        return CapturePreparedCore(scene, size, portrait, captureDependencies: false, cancellationToken).Sprite;
    }

    /// <summary>Captures a complete model in an orthographic prop view using the existing native owner.</summary>
    /// <remarks>
    ///     Sky, water or other unsupported transparency is refused rather than saved with a false backdrop. A model
    ///     whose only obstacle is a blend other than SRC_ALPHA/INV_SRC_ALPHA is drawn opaque over the stated backdrop
    ///     with the live blend pipelines, and the result says so.
    /// </remarks>
    /// <param name="scene">Prepared scene whose source owner remains alive through capture.</param>
    /// <param name="size">Square output dimension.</param>
    /// <param name="cancellationToken">Caller cancellation observed during preparation and capture.</param>
    /// <param name="animationTime">Optional selected skeletal clip sample; null keeps initial-pose framing.</param>
    /// <param name="materialTime">Optional native material-controller sample; null retains the static poster clock.</param>
    /// <param name="eyeDirection">
    ///     Optional direction from the bounds' center toward the eye (a classic mesh tile's
    ///     <c>ClassicMeshTilePreparation.Eye</c>); null keeps
    ///     <see cref="BethesdaSceneViewerCamera.ModelThumbnailEyeDirection" />.
    /// </param>
    /// <returns>Pixels after native retirement, and whether they were drawn over the stated backdrop.</returns>
    internal static NativeModelCaptureResult CapturePreparedModel(BethesdaViewerScene scene, int size,
        CancellationToken cancellationToken, float? animationTime = null, float? materialTime = null,
        System.Numerics.Vector3? eyeDirection = null) =>
        CapturePreparedCore(scene, size, portrait: false, captureDependencies: false, cancellationToken,
            modelThumbnail: true, animationTime: animationTime, materialTime: materialTime,
            modelEyeDirection: eyeDirection);

    /// <summary>Captures the same model framing, retaining native texture dependencies after graphics retirement.</summary>
    /// <param name="scene">Prepared scene whose source owner remains alive through capture.</param>
    /// <param name="size">Square output dimension.</param>
    /// <param name="cancellationToken">Caller cancellation observed during preparation and capture.</param>
    /// <param name="eyeDirection">As <see cref="CapturePreparedModel" /> takes it; null keeps the fixed eye.</param>
    internal static NativeModelCaptureResult
        CapturePreparedModelWithDependencies(BethesdaViewerScene scene, int size, CancellationToken cancellationToken,
            System.Numerics.Vector3? eyeDirection = null) =>
        CapturePreparedCore(scene, size, portrait: false, captureDependencies: true, cancellationToken,
            modelThumbnail: true, modelEyeDirection: eyeDirection);

    /// <summary>Captures one exact full-actor speech pose and returns pixels only after native retirement.</summary>
    /// <remarks>The fixed audio position is reused during texture settlement; detached or unuploaded speech refuses output.</remarks>
    internal static SpriteResult CapturePreparedSpeech(ActorSpeechScenePreparation prepared, ActorSpeechPlayback playback,
        TimeSpan position, int size, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prepared);
        ArgumentNullException.ThrowIfNull(playback);
        var admittedProfile = prepared.Scene.Game is (BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas) &&
                prepared.HeadTarget is { } head && playback.FnvHeadSettings is { } settings &&
                playback.HeadTrackProfileId == (prepared.Scene.Game == BethesdaGame.Fallout3
                    ? LipSpeechSchedule.Fallout3PcHeadTrackProfileId : settings.ProfileId) &&
                prepared.Scene.ActorPortrait?.HeadNode == head.NodeIndex ||
            prepared.Scene.Game == BethesdaGame.Skyrim && prepared.Rig.UsesBakedNeutral && prepared.HeadTarget is null &&
                playback.HeadTrackProfileId == LipSpeechSchedule.OriginalSkyrimHeadTrackProfileId;
        if (!admittedProfile || prepared.SourceGeneration != playback.SourceGeneration ||
            !ReferenceEquals(prepared.Rig, playback.Rig) || prepared.Scene.ActorPortrait is null)
        {
            throw new InvalidOperationException("Native speech requires the exact prepared actor, qualified portrait and witnessed FO3/FNV or original Skyrim profile.");
        }
        ArgumentOutOfRangeException.ThrowIfLessThan(position, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 32);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size, 4096);
        SpriteResult? image = null;
        RunOwned(size, owner =>
        {
            using var preparation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            preparation.CancelAfter(TimeSpan.FromMinutes(2));
            owner._portrait = true;
            owner.InitializeIndependent(false, preparation.Token);
            image = owner.CaptureScene(prepared.Scene, prepared, playback, position, preparation.Token);
        }, cancellationToken: cancellationToken);
        return image ?? throw new InvalidOperationException("Native speech capture completed without pixels.");
    }

    /// <summary>Captures the same complete scene and its native texture reads, publishing only after native retirement.</summary>
    /// <param name="scene">The source-bound composed actor scene.</param>
    /// <param name="size">Validated square tile dimension.</param>
    /// <param name="portrait">Whether qualified humanoids receive the camera-only crop.</param>
    /// <param name="cancellationToken">The tile scheduler's cancellation token.</param>
    /// <returns>Pixels, native reads (null if a resolve/upload was incomplete), and effective-profile admission.</returns>
    internal static (SpriteResult Sprite, IReadOnlyList<AssetSelectionReceipt>? TextureReads, bool ProfileAdmitted)
        CapturePreparedWithDependencies(BethesdaViewerScene scene, int size, bool portrait,
            CancellationToken cancellationToken)
    {
        var capture = CapturePreparedCore(scene, size, portrait, captureDependencies: true, cancellationToken);
        return (capture.Sprite, capture.TextureReads, capture.ProfileAdmitted);
    }

    /// <summary>Preserves the one capture and retirement body for ordinary and dependency-stated captures.</summary>
    private static NativeModelCaptureResult
        CapturePreparedCore(BethesdaViewerScene scene, int size, bool portrait, bool captureDependencies,
            CancellationToken cancellationToken, bool modelThumbnail = false, float? animationTime = null,
            float? materialTime = null, System.Numerics.Vector3? modelEyeDirection = null)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size, 4096);
        if (animationTime is { } seconds && (!float.IsFinite(seconds) || seconds < 0))
            throw new ArgumentOutOfRangeException(nameof(animationTime));
        if (materialTime is { } materialSeconds && (!float.IsFinite(materialSeconds) || materialSeconds < 0))
            throw new ArgumentOutOfRangeException(nameof(materialTime));
        // A stated eye belongs to a model tile only, and is refused before any native work when the tile camera could
        // not use it (the same test BethesdaSceneViewerCamera.CreateModelThumbnailFrame makes).
        if (modelEyeDirection is { } eye)
        {
            if (!modelThumbnail)
            {
                throw new ArgumentException("Only a model tile takes a stated eye.", nameof(modelEyeDirection));
            }

            if (!float.IsFinite(eye.X) || !float.IsFinite(eye.Y) || !float.IsFinite(eye.Z) ||
                (eye.X == 0f && eye.Y == 0f))
            {
                throw new ArgumentOutOfRangeException(nameof(modelEyeDirection));
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        SpriteResult? image = null;
        BethesdaViewerRenderSession12? receiptSession = null;
        var profileAdmitted = false;
        var statedBackdrop = false;
        RunOwned(size, owner =>
        {
            using var preparation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            preparation.CancelAfter(TimeSpan.FromMinutes(2));
            var token = preparation.Token;
            owner._portrait = portrait;
            owner._modelThumbnail = modelThumbnail;
            owner._modelEyeDirection = modelEyeDirection;
            owner._animationTime = animationTime ?? 0;
            owner._materialTime = materialTime;
            owner._modelAnimationSample = animationTime.HasValue;
            owner.InitializeIndependent(captureDependencies, token);
            receiptSession = owner._session;
            image = owner.CaptureScene(scene, token);
            profileAdmitted = (owner._straightAlphaCapture || owner._statedBackdropCapture) &&
                owner._target is { } target && receiptSession is { } session &&
                NativeActorTilePersistencePolicy.AdmitsTarget(target.SampleCount,
                    GpuSceneFormats.SceneColor == Vortice.DXGI.Format.R16G16B16A16_Float,
                    NativeActorTilePersistencePolicy.HasCanonicalDisplayTransform(target.TonemapSettings, scene.Game,
                        scene.Purpose),
                    modelThumbnail ? session.HasDefaultModelTilePresentation : session.HasDefaultTilePresentation);
            statedBackdrop = owner._statedBackdropCapture;
        }, waitForCapture: true, cancellationToken);
        return new NativeModelCaptureResult(
            image ?? throw new InvalidOperationException("Native actor capture completed without pixels."),
            receiptSession?.CapturedTextureReads, profileAdmitted, statedBackdrop);
    }

    /// <summary>Retains the complete native graph before initialization and retires it on the same calling thread.</summary>
    /// <remarks>
    /// A failed retirement remains retained. Only its creating thread can retry disposal on a later capture;
    /// other capture owners refuse admission. The actor producer's fixed thread retries cleanup during its drain.
    /// </remarks>
    private static void RunOwned(int size, Action<NpcNativeCapture12> render, bool waitForCapture = false,
        CancellationToken cancellationToken = default)
    {
        NpcNativeCapture12 owner;
        lock (CaptureGate)
        {
            // The two existing gallery workers wait at this existing ownership gate; no second work queue is added.
            // Keep cancellation observable while another worker finishes its capture and native retirement.
            while (waitForCapture && _retained is { _running: true })
            {
                cancellationToken.ThrowIfCancellationRequested();
                Monitor.Wait(CaptureGate, 50);
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (_retained is { } previous)
            {
                previous.VerifyAccess();
                if (previous._running)
                {
                    throw new InvalidOperationException("A native actor capture batch is already active.");
                }
                previous.Dispose();
            }
            owner = new NpcNativeCapture12(size) { _running = true };
            _retained = owner;
        }

        Exception? failure = null;
        try
        {
            render(owner);
        }
        catch (Exception exception)
        {
            failure = exception;
        }
        finally
        {
            try
            {
                owner.Dispose();
            }
            catch (Exception exception)
            {
                failure = failure is null ? exception : new AggregateException(
                    "Native actor capture failed and resource retirement remains pending.", failure, exception);
            }
            finally
            {
                lock (CaptureGate)
                {
                    owner._running = false;
                    Monitor.PulseAll(CaptureGate);
                }
            }
        }
        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    /// <summary>Creates the existing native stack independently so a gallery worker cannot mutate live-viewer descriptors.</summary>
    private void InitializeIndependent(bool captureDependencies, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _independentGraphics = BethesdaSceneViewerGraphicsContext12.CreateIndependent();
        cancellationToken.ThrowIfCancellationRequested();
        _session = new BethesdaViewerRenderSession12 { CaptureTextureReads = captureDependencies };
        _session.Initialize(_independentGraphics);
        // The callback retains partial construction; the assignment also states successful ownership explicitly.
        _target = GpuOffscreenSceneTarget12.CreateRetained(_independentGraphics.Gpu, _drawnSize, _drawnSize,
            target => _target = target);
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>Opens the established actor source service and the existing native viewport graphics stack.</summary>
    private void Initialize(NpcRenderSettings settings, NpcAppearanceResolver resolver, string[] texturePaths,
        CancellationToken cancellationToken, LoadOrderSelectionView? selectedSources)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var archives = new BsaDiscoveryResult(
            [settings.MeshesBsaPath, .. (settings.ExtraMeshesBsaPaths ?? [])], texturePaths, false);
        _source = NpcBrowserService.TryCreateFromResolver(resolver, settings.EsmPath, archives,
            cancellationToken: cancellationToken, selectedSources: selectedSources) ??
            throw new InvalidOperationException("Actor source preparation failed.");
        cancellationToken.ThrowIfCancellationRequested();
        _lease = BethesdaSceneViewerGraphicsContext12.TryAcquire(out var error) ??
            throw new InvalidOperationException($"Native actor graphics initialization failed: {error}");
        cancellationToken.ThrowIfCancellationRequested();
        _session = new BethesdaViewerRenderSession12();
        _session.Initialize(_lease.Context);
        // Retain the target before allocation so failed initialization remains reachable for retirement.
        _target = GpuOffscreenSceneTarget12.CreateRetained(_lease.Context.Gpu, _drawnSize, _drawnSize,
            target => _target = target);
        cancellationToken.ThrowIfCancellationRequested();
        AnsiConsole.MarkupLine("Native actor capture: [cyan]{0}[/], {1}x{1}, live viewer presentation",
            _lease.Context.IsSoftwareAdapter ? "D3D12 WARP" : "D3D12 hardware", _size);
    }

    /// <summary>Composes and captures one actor at its existing initial pose after requested textures settle.</summary>
    /// <param name="formId">Actor identity in the retained source view.</param>
    /// <param name="options">Existing composition options, including equipment, morphs, and animation selection.</param>
    /// <param name="previewPlayerLevel">Explicit preview level shared with appearance resolution.</param>
    /// <param name="generation">The once-generated concrete inventory from the retained plugin source.</param>
    /// <returns>Owned RGBA pixels, or null when source composition produces no drawable geometry.</returns>
    /// <exception cref="TimeoutException">Requested textures do not settle within thirty seconds.</exception>
    internal SpriteResult? Capture(uint formId, NpcCompositionOptions options, ushort? previewPlayerLevel = null,
        ActorInventoryGeneration? generation = null)
    {
        VerifyAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!CanContinue)
        {
            throw new InvalidOperationException("The previous native actor operation has not established safe reuse.");
        }
        var source = _source ?? throw new InvalidOperationException("Actor sources are unavailable.");
        using var preparation = CancellationTokenSource.CreateLinkedTokenSource(_commandCancellationToken);
        preparation.CancelAfter(TimeSpan.FromMinutes(2));
        var token = preparation.Token;
        var havokSelection = _havokAnimation is null ? null :
            new BethesdaViewerHavokSelection(_havokAnimation, _havokSkeleton!, _animationTime);
        var scene = source.BuildViewerScene(formId, options, previewPlayerLevel, generation, token, havokSelection);
        if (scene is null)
        {
            return null;
        }
        if (_havokAnimation is not null)
        {
            var clip = scene.AnimationClips.Select(static animation => animation.HavokAnimation)
                .Single(static binding => binding is not null)!;
            AnsiConsole.MarkupLine(CliText.Format("Cli_HavokSample", clip.SourceDigest, _animationTime));
        }
        if (_idleAnimationTime is { } idleSeconds)
        {
            AttachIdleForCapture(source, scene, idleSeconds, token);
        }
        return CaptureAndRelease(scene, token);
    }

    /// <summary>Streams the initial neutral pose and one frame for each ordered update through one native session.</summary>
    /// <remarks>
    /// The initial camera and bounds remain fixed. Texture settlement never advances source clocks. Each callback
    /// receives detached pixels after GPU retirement; a later refusal preserves earlier delivered frames.
    /// </remarks>
    /// <param name="formId">Actor identity in the retained source view.</param>
    /// <param name="options">The same source-qualified composition options used by ordinary actor capture.</param>
    /// <param name="onFrame">Synchronous consumer of frame zero, then each ordered update's owned RGBA result.</param>
    /// <param name="previewPlayerLevel">Explicit preview level shared with appearance resolution.</param>
    /// <param name="generation">The once-generated concrete inventory from the retained plugin source.</param>
    /// <returns>True after all frames are delivered, or false when composition produces no drawable geometry.</returns>
    /// <exception cref="NotSupportedException">The source has no qualified neutral playback or an update reaches its exclusive event boundary.</exception>
    /// <exception cref="ArgumentException">The ordered update history is absent, empty, too long or contains an invalid delta.</exception>
    /// <exception cref="TimeoutException">Requested textures do not settle within thirty seconds for a frame.</exception>
    internal bool CaptureSequence(uint formId, NpcCompositionOptions options, Action<int, SpriteResult> onFrame,
        ushort? previewPlayerLevel = null, ActorInventoryGeneration? generation = null)
    {
        VerifyAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(onFrame);
        if (!CanContinue)
        {
            throw new InvalidOperationException("The previous native actor operation has not established safe reuse.");
        }
        if (_animationSteps is not { Length: > 0 and <= 100_000 } steps ||
            steps.Any(static delta => !float.IsFinite(delta) || delta < 0))
        {
            throw new ArgumentException(CliText.Get("Cli_AnimationStepsInvalid"));
        }
        var source = _source ?? throw new InvalidOperationException("Actor sources are unavailable.");
        using var preparation = CancellationTokenSource.CreateLinkedTokenSource(_commandCancellationToken);
        preparation.CancelAfter(TimeSpan.FromMinutes(2));
        var token = preparation.Token;
        var scene = source.BuildViewerScene(formId, options, previewPlayerLevel, generation, token);
        if (scene is null)
        {
            return false;
        }
        SetCaptureScene(scene, token);
        var session = _session!;
        var bounds = session.PrepareNeutralPoseCaptureBounds(Array.Empty<float>(), token);
        var cameraFrame = CreateCaptureCamera(scene, bounds, requirePortrait: false);
        _sequenceActive = true;
        try
        {
            for (var frameIndex = 0; frameIndex <= steps.Length; frameIndex++)
            {
                token.ThrowIfCancellationRequested();
                if (frameIndex > 0)
                {
                    session.AdvanceNeutralPoseCapture(steps[frameIndex - 1], token);
                }
                onFrame(frameIndex, CaptureSettledFrame(scene, bounds, cameraFrame, null, null, default, token));
                token.ThrowIfCancellationRequested();
            }
            LogAnimationHistory(scene, session);
            return true;
        }
        finally
        {
            _sequenceActive = false;
        }
    }

    /// <summary>Composes a complete creature with the requested authored pose and weapon options.</summary>
    internal SpriteResult? CaptureCreature(uint formId, CreatureCompositionOptions options)
    {
        VerifyAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!CanContinue)
        {
            throw new InvalidOperationException("The previous native actor operation has not established safe reuse.");
        }
        var source = _source ?? throw new InvalidOperationException("Actor sources are unavailable.");
        using var preparation = CancellationTokenSource.CreateLinkedTokenSource(_commandCancellationToken);
        preparation.CancelAfter(TimeSpan.FromMinutes(2));
        var token = preparation.Token;
        var scene = source.BuildCreatureViewerScene(formId, options, token);
        if (scene is null)
        {
            return null;
        }
        if (_idleAnimationTime is { } idleSeconds)
        {
            AttachIdleForCapture(source, scene, idleSeconds, token);
        }
        return CaptureAndRelease(scene, token);
    }

    /// <summary>Binds the authored idle for one fixed-time sample, refusing any static substitute.</summary>
    /// <exception cref="NotSupportedException">No authored idle plays for this actor.</exception>
    /// <exception cref="ArgumentException">The sample time lies beyond the idle clip.</exception>
    private static void AttachIdleForCapture(NpcBrowserService source, BethesdaViewerScene scene, float seconds,
        CancellationToken token)
    {
        var report = source.AttachAuthoredIdleAnimation(scene, token);
        if (report.Outcome != BethesdaViewerActorIdleOutcome.Playing)
        {
            throw new NotSupportedException(CliText.Format("Cli_IdleAnimationUnavailable", report.Outcome,
                report.SourcePath ?? "-", report.Detail));
        }
        BethesdaMultitool.CLI.Commands.Render.NativeModelCaptureCommand.ValidateAnimationTimeWithinClip(seconds,
            report.DurationSeconds);
        AnsiConsole.MarkupLine(Markup.Escape(CliText.Format("Cli_IdleAnimationSample", report.SourcePath,
            report.ClipName, seconds, report.DurationSeconds, report.FollowingRigidPartCount,
            report.StillRigidPartCount)));
    }

    /// <summary>Captures one actor of a batch; if that fails, the renderer lets go of it so that the next one can follow.</summary>
    private SpriteResult CaptureAndRelease(BethesdaViewerScene scene, CancellationToken token)
    {
        try
        {
            return CaptureScene(scene, token);
        }
        catch
        {
            ReleaseFailedActor();
            throw;
        }
    }

    /// <summary>
    ///     Takes a failed actor out of the renderer. A frame that broke off while it was recorded, or that may have reached
    ///     the device without its fence, leaves the batch stopped as before.
    /// </summary>
    private void ReleaseFailedActor()
    {
        if (!_nativeUseUnproven || _recording || _unfencedSubmission || _session is not { } session ||
            (_independentGraphics ?? _lease?.Context) is not { IsDeviceTerminal: false } graphics)
        {
            return;
        }
        graphics.WaitForGpuIdle();
        session.SetScene(null);
        _nativeUseUnproven = false;
    }

    /// <summary>Uses the same settled initial-pose rendering for command captures and full-actor gallery thumbnails.</summary>
    private SpriteResult CaptureScene(BethesdaViewerScene scene, CancellationToken token) =>
        CaptureScene(scene, null, null, default, token);

    /// <summary>Records the existing capture, optionally requiring one exact prepared speech submission.</summary>
    private SpriteResult CaptureScene(BethesdaViewerScene scene, ActorSpeechScenePreparation? speech,
        ActorSpeechPlayback? playback, TimeSpan speechPosition, CancellationToken token)
    {
        SetCaptureScene(scene, token);
        var session = _session!;
        // Replay the caller's update history once; texture-settlement frames retain the resulting paused pose.
        var captureBounds = _animationSteps is { } steps
            ? session.PrepareNeutralPoseCaptureBounds(steps, _commandCancellationToken)
            : session.PrepareCaptureBounds(_animationTime, includeKeyframePoseBounds: _modelAnimationSample,
                materialTimeSeconds: _materialTime);
        var cameraFrame = CreateCaptureCamera(scene, captureBounds, speech is not null);
        if (speech is not null)
        {
            session.AttachSpeechPlayback(scene, playback!, speech.Bindings, () => speechPosition, speech.HeadTarget);
        }
        var result = CaptureSettledFrame(scene, captureBounds, cameraFrame, speech, playback, speechPosition, token);
        LogAnimationHistory(scene, session);
        return result;
    }

    /// <summary>Installs one complete scene and establishes the existing capture alpha contract.</summary>
    /// <param name="scene">Source-owned geometry retained throughout native use.</param>
    /// <param name="token">Cancellation observed before and after scene replacement.</param>
    private void SetCaptureScene(BethesdaViewerScene scene, CancellationToken token)
    {
        VerifyAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!CanContinue)
        {
            throw new InvalidOperationException("The previous native actor operation has not established safe reuse.");
        }
        var session = _session ?? throw new InvalidOperationException("Native actor renderer is unavailable.");
        var target = _target ?? throw new InvalidOperationException("Native actor target is unavailable.");
        token.ThrowIfCancellationRequested();
        // Source composition failures above have not changed native ownership. From scene replacement
        // until the final fence succeeds, an exception must prevent another actor from reusing it.
        _nativeUseUnproven = true;
        session.SetScene(scene);
        // The scene's display transform (BethesdaViewerDisplayTransformPolicy: the plain clamp for a Fallout 3 or New
        // Vegas actor, GammaAces otherwise), set for every scene, since one batch owner captures actor after actor.
        target.TonemapSettings = BethesdaViewerDisplayTransformPolicy.Resolve(scene.Game, scene.Purpose);
        var canonical = BethesdaViewerDisplayTransformPolicy.Canonical(scene.Game, scene.Purpose);
        token.ThrowIfCancellationRequested();
        RequireReady(session);
        var tonemapAdmitted = target.TonemapSettings.Mode is GpuTonemapMode.LegacyClamp or GpuTonemapMode.GammaAces;
        // A model tile with added light keeps its stated backdrop; an actor's picture stays transparent.
        _straightAlphaCapture = session.SupportsStraightAlphaCapture && tonemapAdmitted &&
            !(_modelThumbnail && session.CaptureAddsLight);
        // MODEL-PREVIEWS: a model tile whose only obstacle is a blend other than SRC_ALPHA/INV_SRC_ALPHA is drawn
        // opaque over the stated backdrop with the live blend pipelines; every other obstacle still refuses it. Only
        // the scene's canonical transform with the HDR tonemap pass shows the gray as stated: under a tonemap override
        // that changes the settings, or FALLOUT_VIEWER_HDR=0, the model keeps its refusal.
        _statedBackdropSceneValue = BethesdaViewerDisplayTransformPolicy.StatedBackdropSceneValue(canonical);
        _statedBackdropCapture = !_straightAlphaCapture && _modelThumbnail &&
            BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(target.TonemapSettings, canonical,
                GpuSceneFormats.SceneColor == Vortice.DXGI.Format.R16G16B16A16_Float) &&
            session.StatedBackdropCaptureUnsupportedReason is null;
        if (!_straightAlphaCapture && !_statedBackdropCapture)
        {
            if (_modelThumbnail)
            {
                throw new NotSupportedException(session.StraightAlphaCaptureUnsupportedReason ??
                    "The active display transform cannot produce a transparent model tile.");
            }
            Core.Diagnostics.Logger.Instance.Warn(
                "Native actor capture retains legacy alpha: {0}. Transparent-edge normalization is not qualified; disk persistence is disabled.",
                session.StraightAlphaCaptureUnsupportedReason ?? "adaptive or bloom display operator");
        }
    }

    /// <summary>Frames the existing actor presentation once from its initial capture bounds.</summary>
    /// <param name="scene">Prepared actor or model whose purpose controls camera framing.</param>
    /// <param name="captureBounds">Complete geometry bounds for the selected pose.</param>
    /// <param name="requirePortrait">Whether speech requires a qualified portrait instead of a full-body frame.</param>
    /// <returns>The fixed native camera frame used by every settlement attempt.</returns>
    private BethesdaSceneViewerCameraFrame CreateCaptureCamera(BethesdaViewerScene scene,
        BethesdaViewerBounds? captureBounds, bool requirePortrait)
    {
        var session = _session!;
        var camera = new BethesdaSceneViewerCamera();
        if (_portrait && captureBounds is { IsFinite: true } sceneBounds && session.TryGetActorPortraitBounds(out var portraitBounds))
        {
            if (scene.SupinePortrait)
                return BethesdaSceneViewerCamera.CreateSupinePortraitFrame(sceneBounds, portraitBounds, scene.Game);
            camera.FrameActorPortrait(sceneBounds, portraitBounds, scene.Game);
        }
        else
        {
            if (requirePortrait)
            {
                throw new InvalidOperationException("The requested speech portrait has no qualified initial region; no full-body fallback was captured.");
            }
            camera.Frame(captureBounds, scene.Game, scene.Purpose);
        }
        // Only a model tile can state an eye (CapturePreparedCore refuses one elsewhere); actor tiles, portraits and
        // speech keep their camera.
        return _modelThumbnail
            ? BethesdaSceneViewerCamera.CreateModelThumbnailFrame(captureBounds,
                _modelEyeDirection ?? BethesdaSceneViewerCamera.ModelThumbnailEyeDirection)
            : camera.GetFrame(1f);
    }

    /// <summary>Captures the current paused pose, retrying texture settlement without advancing animation.</summary>
    /// <param name="scene">The exact scene installed in the retained session.</param>
    /// <param name="captureBounds">Fixed framing bounds copied into the result metadata.</param>
    /// <param name="cameraFrame">The camera retained across sequence frames and settlement retries.</param>
    /// <param name="speech">Optional speech preparation requiring an exact submitted pose.</param>
    /// <param name="playback">The speech playback bound to that preparation.</param>
    /// <param name="speechPosition">Exact audio position required by a speech capture.</param>
    /// <param name="token">Cancellation observed during settlement and after retirement.</param>
    /// <returns>Detached RGBA pixels only after the submitted frame has retired.</returns>
    private SpriteResult CaptureSettledFrame(BethesdaViewerScene scene, BethesdaViewerBounds? captureBounds,
        BethesdaSceneViewerCameraFrame cameraFrame, ActorSpeechScenePreparation? speech,
        ActorSpeechPlayback? playback, TimeSpan speechPosition, CancellationToken token)
    {
        VerifyAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        var session = _session ?? throw new InvalidOperationException("Native actor renderer is unavailable.");
        var target = _target ?? throw new InvalidOperationException("Native actor target is unavailable.");
        var graphics = _independentGraphics ?? _lease?.Context ??
            throw new InvalidOperationException("Native actor graphics are unavailable.");
        _nativeUseUnproven = true;
        var settlementStarted = Stopwatch.GetTimestamp();
        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (Stopwatch.GetElapsedTime(settlementStarted) >= TimeSpan.FromSeconds(30))
            {
                throw new TimeoutException("Native actor textures did not settle within thirty seconds.");
            }
            if (session.RequiresGpuIdleBeforeFrame)
            {
                graphics.WaitForGpuIdle();
            }
            bool captured;
            _recording = true;
            using (var recording = graphics.BeginFrame())
            {
                var commandList = graphics.Recorder.CommandList;
                // Exported actor images retain coverage alpha; the viewer supplies its own background. A model tile
                // over the stated backdrop clears to that opaque gray, which its blends add to or multiply.
                target.Bind(commandList, _statedBackdropCapture ? StatedBackdropClear : null);
                BethesdaViewerFrameConstants12.Bind(commandList, graphics.Recorder.FrameIndex, graphics.RingBuffer);
                session.Render(new BethesdaSceneViewerFrame12(scene, graphics, commandList, cameraFrame,
                    graphics.Recorder.FrameIndex, 0f, SceneDepth: target), _straightAlphaCapture ? target : null);
                RequireReady(session);
                if (speech is not null)
                {
                    session.RequireSpeechCaptureSubmission(playback!, speechPosition);
                }
                captured = session.TexturesSettled;
                if (captured)
                {
                    target.RecordReadback(graphics.Recorder, straightAlpha: _straightAlphaCapture, session.CaptureAddsLight);
                }
                else
                {
                    target.FinishFrameWithoutReadback(commandList);
                }
                var submission = recording.Submit();
                if (!submission.Succeeded)
                {
                    _unfencedSubmission = submission.CommandListMayHaveReachedQueue;
                    if (_unfencedSubmission)
                    {
                        graphics.TerminalizeDeviceAfterUnfencedSubmission();
                    }
                    submission.ThrowIfFailed();
                }
            }
            _recording = false;
            if (captured)
            {
                graphics.WaitForGpuIdle();
                _nativeUseUnproven = false;
                token.ThrowIfCancellationRequested();
                var pixels = target.ReadbackToBytes();
                for (var offset = 0; offset < pixels.Length; offset += 4)
                {
                    (pixels[offset], pixels[offset + 2]) = (pixels[offset + 2], pixels[offset]);
                    // The stated backdrop is opaque: the tile is a picture of the model over it.
                    if (_statedBackdropCapture) pixels[offset + 3] = 255;
                }
                var size = captureBounds?.Size ?? default;
                return new SpriteResult
                {
                    Pixels = _drawnSize == _size
                        ? pixels
                        : HalfSizePicture.Create(pixels, _drawnSize, _drawnSize,
                            _straightAlphaCapture || _statedBackdropCapture),
                    Width = _size,
                    Height = _size,
                    BoundsWidth = size.X,
                    BoundsHeight = size.Z,
                    HasTexture = scene.MeshParts.Any(static part => part.Submesh.DiffuseTexturePath is not null)
                };
            }
            // Independent texture workers can progress without advancing the actor's playback clock.
            token.WaitHandle.WaitOne(10);
        }
    }

    /// <summary>Reports the once-consumed ordered history after a still capture or complete frame sequence.</summary>
    /// <param name="scene">The original source identity and qualification trace.</param>
    /// <param name="session">The session retaining the final accepted elapsed clock.</param>
    private void LogAnimationHistory(BethesdaViewerScene scene, BethesdaViewerRenderSession12 session)
    {
        if (_animationSteps is not { } history)
        {
            return;
        }
        var pose = scene.InitialHavokPose ?? throw new InvalidOperationException(
            CliText.Get("Cli_AnimationStepsPoseUnavailable"));
        AnsiConsole.MarkupLine(CliText.Format("Cli_AnimationStepsSample",
            Markup.Escape(pose.SourceDigest),
            Markup.Escape(string.Join(",", history.Select(static delta => delta.ToString("R", CultureInfo.InvariantCulture)))),
            session.NeutralPosePlaybackElapsedSeconds.ToString("R", CultureInfo.InvariantCulture),
            session.NeutralPosePlaybackEndExclusive.ToString("R", CultureInfo.InvariantCulture)));
        AnsiConsole.MarkupLine(CliText.Format("Cli_AnimationStepsSelection",
            Markup.Escape(string.Join("; ", pose.NeutralPoseSelectionTrace))));
        AnsiConsole.MarkupLine(CliText.Format("Cli_AnimationStepsExclusions",
            Markup.Escape(string.Join("; ", pose.NeutralPoseExclusions))));
    }

    /// <summary>Rejects a missing or faulted native scene before publishing any image.</summary>
    private static void RequireReady(BethesdaViewerRenderSession12 session)
    {
        if (session.State != BethesdaSceneViewerRenderState.Ready)
        {
            throw new InvalidOperationException(session.StatusMessage ?? "Native actor scene is not ready.");
        }
    }

    /// <summary>Rejects thread changes before accessing a native owner or attempting release.</summary>
    private void VerifyAccess()
    {
        if (Environment.CurrentManagedThreadId != _threadId)
        {
            throw new InvalidOperationException("Native actor capture must remain on its creating thread.");
        }
    }

    /// <summary>Retires GPU use, releases independent native children, then releases graphics and source prerequisites.</summary>
    /// <remarks>Failures retain this owner in the process slot for a later creating-thread retry.</remarks>
    public void Dispose()
    {
        VerifyAccess();
        if (_sequenceActive)
        {
            throw new InvalidOperationException("A native actor sequence cannot be disposed by its frame callback.");
        }
        _disposed = true;
        if (!_retirementProven)
        {
            var graphics = _independentGraphics ?? _lease?.Context;
            if (graphics is not null)
            {
                if (!graphics.IsDeviceTerminal)
                {
                    if (_unfencedSubmission)
                    {
                        graphics.TerminalizeDeviceAfterUnfencedSubmission();
                    }
                    else
                    {
                        graphics.WaitForGpuIdle();
                    }
                }
                _retirementProven = true;
            }
        }
        if (_retiredResources is null)
        {
            var retired = new RetiredResourceDisposal();
            retired.Add(_session, "native actor render session");
            retired.Add(_target, "native actor offscreen target");
            retired.Add(_lease, "native actor graphics lease", 1);
            retired.Add(_independentGraphics, "independent actor thumbnail graphics", 1);
            retired.Add(_source, "actor source archives and generated textures", 2);
            _retiredResources = retired;
        }
        _retiredResources.Dispose();
        lock (CaptureGate)
        {
            if (ReferenceEquals(_retained, this))
            {
                _retained = null;
            }
        }
    }
}
#endif
