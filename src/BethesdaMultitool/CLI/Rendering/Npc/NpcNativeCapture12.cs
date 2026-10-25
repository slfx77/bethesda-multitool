#if WINDOWS_GUI
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Slfx77.Multitool.Core.Lifetime;
using Spectre.Console;
using Vortice.Mathematics;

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
    private readonly int _size;
    private NpcBrowserService? _source;
    private BethesdaSceneViewerGraphicsContext12.BethesdaSceneViewerGraphicsLease12? _lease;
    private BethesdaViewerRenderSession12? _session;
    private GpuOffscreenSceneTarget12? _target;
    private RetiredResourceDisposal? _retiredResources;
    private bool _running;
    private bool _unfencedSubmission;
    private bool _nativeUseUnproven;
    private bool _retirementProven;
    private bool _disposed;

    /// <summary>Creates an allocation-free owner that can be retained before source or native construction.</summary>
    /// <param name="size">Previously validated square output dimension.</param>
    private NpcNativeCapture12(int size)
    {
        _size = size;
    }

    /// <summary>True only while native uses are retired and a source or output error can leave this batch reusable.</summary>
    internal bool CanContinue => !_disposed && !_unfencedSubmission && !_nativeUseUnproven;

    /// <summary>Runs one serialized command batch and retires its native dependents before releasing source inputs.</summary>
    /// <param name="settings">Admitted native render options.</param>
    /// <param name="resolver">Already decoded, source-aware actor records; no ESM reread occurs.</param>
    /// <param name="texturePaths">Validated texture sources in their existing resolution order.</param>
    /// <param name="render">Synchronous batch body; it must not retain or move the capture owner to another thread.</param>
    internal static void Run(NpcRenderSettings settings, NpcAppearanceResolver resolver, string[] texturePaths,
        Action<NpcNativeCapture12> render)
    {
        NpcNativeCapturePolicy.Validate(settings);
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentNullException.ThrowIfNull(texturePaths);
        ArgumentNullException.ThrowIfNull(render);
        NpcNativeCapture12 owner;
        lock (CaptureGate)
        {
            if (_retained is { } previous)
            {
                previous.VerifyAccess();
                if (previous._running)
                {
                    throw new InvalidOperationException("A native actor capture batch is already active.");
                }
                previous.Dispose();
            }
            owner = new NpcNativeCapture12(settings.SpriteSize) { _running = true };
            _retained = owner;
        }

        Exception? failure = null;
        try
        {
            using var preparation = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            owner.Initialize(settings, resolver, texturePaths, preparation.Token);
            render(owner);
        }
        catch (Exception exception)
        {
            failure = exception;
        }
        finally
        {
            owner._running = false;
            try
            {
                owner.Dispose();
            }
            catch (Exception exception)
            {
                failure = failure is null ? exception : new AggregateException(
                    "Native actor capture failed and resource retirement remains pending.", failure, exception);
            }
        }
        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    /// <summary>Opens the established actor source service and the existing native viewport graphics stack.</summary>
    private void Initialize(NpcRenderSettings settings, NpcAppearanceResolver resolver, string[] texturePaths,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var archives = new BsaDiscoveryResult(
            [settings.MeshesBsaPath, .. (settings.ExtraMeshesBsaPaths ?? [])], texturePaths, false);
        _source = NpcBrowserService.TryCreateFromResolver(resolver, settings.EsmPath, archives,
            cancellationToken: cancellationToken) ?? throw new InvalidOperationException("Actor source preparation failed.");
        cancellationToken.ThrowIfCancellationRequested();
        _lease = BethesdaSceneViewerGraphicsContext12.TryAcquire(out var error) ??
            throw new InvalidOperationException($"Native actor graphics initialization failed: {error}");
        cancellationToken.ThrowIfCancellationRequested();
        _session = new BethesdaViewerRenderSession12();
        _session.Initialize(_lease.Context);
        GpuOffscreenSceneTarget12.CreateRetained(_lease.Context.Gpu, _size, _size, target => _target = target);
        cancellationToken.ThrowIfCancellationRequested();
        AnsiConsole.MarkupLine("Native actor capture: [cyan]{0}[/], {1}x{1}, live viewer presentation",
            _lease.Context.IsSoftwareAdapter ? "D3D12 WARP" : "D3D12 hardware", _size);
    }

    /// <summary>Composes and captures one actor at its existing initial pose after requested textures settle.</summary>
    /// <param name="formId">Actor identity in the retained source view.</param>
    /// <param name="options">Existing composition options, including equipment, morphs, and animation selection.</param>
    /// <returns>Owned RGBA pixels, or null when source composition produces no drawable geometry.</returns>
    /// <exception cref="TimeoutException">Requested textures do not settle within thirty seconds.</exception>
    internal SpriteResult? Capture(uint formId, NpcCompositionOptions options)
    {
        VerifyAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!CanContinue)
        {
            throw new InvalidOperationException("The previous native actor operation has not established safe reuse.");
        }
        var source = _source ?? throw new InvalidOperationException("Actor sources are unavailable.");
        var session = _session ?? throw new InvalidOperationException("Native actor renderer is unavailable.");
        var target = _target ?? throw new InvalidOperationException("Native actor target is unavailable.");
        var graphics = _lease?.Context ?? throw new InvalidOperationException("Native actor graphics are unavailable.");
        using var preparation = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var token = preparation.Token;
        var scene = source.BuildViewerScene(formId, options, cancellationToken: token);
        if (scene is null)
        {
            return null;
        }
        token.ThrowIfCancellationRequested();
        // Source composition failures above have not changed native ownership. From scene replacement
        // until the final fence succeeds, an exception must prevent another actor from reusing it.
        _nativeUseUnproven = true;
        session.SetScene(scene);
        token.ThrowIfCancellationRequested();
        RequireReady(session);
        session.SetAnimationPlaying(false);
        session.SeekAnimation(0f);
        var camera = new BethesdaSceneViewerCamera();
        camera.Frame(scene.Bounds, scene.Game, scene.Purpose);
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
            using (var recording = graphics.BeginFrame())
            {
                var commandList = graphics.Recorder.CommandList;
                var clear = BethesdaViewerPresentationPolicy.ResolveSceneClearColor(scene.Purpose);
                target.Bind(commandList, new Color4(clear.X, clear.Y, clear.Z, clear.W));
                BethesdaViewerFrameConstants12.Bind(commandList, graphics.Recorder.FrameIndex, graphics.RingBuffer);
                session.Render(new BethesdaSceneViewerFrame12(scene, graphics, commandList, camera.GetFrame(1f),
                    graphics.Recorder.FrameIndex, 0f));
                RequireReady(session);
                captured = session.TexturesSettled;
                if (captured)
                {
                    target.RecordReadback(graphics.Recorder);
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
            if (captured)
            {
                graphics.WaitForGpuIdle();
                _nativeUseUnproven = false;
                token.ThrowIfCancellationRequested();
                var pixels = target.ReadbackToBytes();
                for (var offset = 0; offset < pixels.Length; offset += 4)
                {
                    (pixels[offset], pixels[offset + 2]) = (pixels[offset + 2], pixels[offset]);
                }
                var size = scene.Bounds?.Size ?? default;
                return new SpriteResult
                {
                    Pixels = pixels, Width = _size, Height = _size,
                    BoundsWidth = size.X, BoundsHeight = size.Z,
                    HasTexture = scene.MeshParts.Any(static part => part.Submesh.DiffuseTexturePath is not null)
                };
            }
            // Independent texture workers can progress without advancing the actor's playback clock.
            token.WaitHandle.WaitOne(10);
        }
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
        _disposed = true;
        if (!_retirementProven && _lease is { } lease)
        {
            var graphics = lease.Context;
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
        if (_retiredResources is null)
        {
            var retired = new RetiredResourceDisposal();
            retired.Add(_session, "native actor render session");
            retired.Add(_target, "native actor offscreen target");
            retired.Add(_lease, "native actor graphics lease", 1);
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
