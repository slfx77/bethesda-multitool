using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using Windows.Graphics;
using Windows.UI;
using BethesdaMultitool;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Localization;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Slfx77.Multitool.WinUI.Localization;
using Slfx77.Multitool.WinUI.Shell;
using GpuShaderCompiler12 = BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12.GpuShaderCompiler12;

namespace BethesdaRendererProfiler;

internal sealed partial class MainWindow : Window, IDisposable, IAsyncDisposable
{
    private static readonly Logger Log = Logger.Instance;

    /// <summary>How long the back-buffer epilogue waits for the live loop to present the frame it reads back.</summary>
    private static readonly TimeSpan ProfileEndBackBufferTimeout = TimeSpan.FromSeconds(10);

    private readonly RendererProfilerOptions _options;
    private readonly LocalizationController _localization = RuntimeLocalization.CreateProfilerOwner();
    private readonly ProgressBar _progressBar;

    /// <summary>The scene-load milestones of this run, on the clock whose origin <c>Program.Main</c> captured.</summary>
    private readonly ProfileSceneLoadTimeline _sceneLoad;

    private readonly TextBlock _statusText;
    private readonly WorldView3DControl _worldView;
    private readonly WindowLifetime _lifetime;
    private readonly CancellationTokenSource _shutdownCancellation = new();
    private Task _startupTask = Task.CompletedTask;
    private Task _timedCompletionTask = Task.CompletedTask;
    private Task? _profileEndReadbackTask;
    private string _exitReason = "window-closed";
    private int _exitCode;
    private bool _completionReported;
    private CancellationTokenSource? _acceptanceScenarioCancellation;
    private bool _disposed;
    private bool _exiting;
    private float _profileEndCaptureFovDegrees;
    private RendererProfilerCameraPose? _profileEndCapturePose;
    private (int Width, int Height)? _profileEndCaptureViewport;
    private Renderer3DScenario? _scenario;

    /// <summary>The loaded data's game, repeated on the scene-load summary so a comparison can check it.</summary>
    private string? _sceneLoadGame;

    private bool _started;
    private bool _timedExitCompletionStarted;
    private DispatcherQueueTimer? _timedExitTimer;
    private bool _traceClosed;

    public MainWindow(RendererProfilerOptions options, ProfileClockOrigin clockOrigin)
    {
        _options = options;
        _sceneLoad = new ProfileSceneLoadTimeline(clockOrigin);
        Title = "Fallout Renderer Profiler";

        _worldView = RuntimeLocalization.CreateProfilerControl(_localization, static () => new WorldView3DControl());
        _worldView.Profiler_SetAdaptiveRenderDistance(false);
        if (_options.ProfileSettleTimeoutSeconds is not null)
        {
            // The renderer must remain live to warm the scene, but its scored sinks must not write
            // cold-streaming aggregates before the asynchronous Loaded handler reaches the gate.
            _worldView.Profiler_PauseProfileWindow();
        }

        _worldView.Loaded += OnWorldViewLoaded;

        _statusText = new TextBlock
        {
            Text = "Starting...",
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        _progressBar = new ProgressBar
        {
            IsIndeterminate = true,
            Height = 2,
            VerticalAlignment = VerticalAlignment.Top
        };

        Content = BuildLayout();
        _lifetime = new WindowLifetime(this, _worldView, ReleaseWindowOwnersAsync, ReportShutdownFailure,
            () => _disposed, ReleaseWindowOwnersAsync);
        Closed += OnClosed;
        ConfigureWindow();
    }

    /// <summary>Starts observed asynchronous shutdown without destroying the mounted native window.</summary>
    public void Dispose() => _ = DisposeAndReportAsync();

    /// <summary>Awaits the same owner retirement used by programmatic and system close requests.</summary>
    public ValueTask DisposeAsync() => _lifetime.DisposeAsync();

    private async Task DisposeAndReportAsync()
    {
        try { await DisposeAsync(); }
        catch (Exception exception) { ReportShutdownFailure(exception); }
    }

    /// <summary>Stops producers, drains accepted work, then retires the viewer while its window remains mounted.</summary>
    private async Task ReleaseWindowOwnersAsync()
    {
        if (_disposed)
        {
            return;
        }
        _exiting = true;
        _worldView.Loaded -= OnWorldViewLoaded;
        List<Exception> failures = [];
        Attempt(() => { _timedExitTimer?.Stop(); _timedExitTimer = null; });
        Attempt(_shutdownCancellation.Cancel);
        Attempt(() => _acceptanceScenarioCancellation?.Cancel());
        var stoppedScenario = _scenario;
        Attempt(() => { _scenario?.Dispose(); _scenario = null; });
        // An unrecorded request can be canceled now. A recorded request belongs to its frame/readback worker,
        // whose actual completion is retained below even if the user-facing epilogue timed out.
        Attempt(() => _worldView.Profiler_CancelBackBufferReadback());
        var renderBoundary = _worldView.Profiler_StopRenderingAsync();
        await DrainAsync(_startupTask);
        await DrainAsync(_timedCompletionTask);
        // A producer already on the stack when close reentered may have published its timer after the first stop.
        if (_scenario is not null && !ReferenceEquals(_scenario, stoppedScenario))
        {
            Attempt(() => { _scenario?.Dispose(); _scenario = null; });
        }
        await DrainAsync(renderBoundary);
        if (_profileEndReadbackTask is { } readback)
        {
            await DrainAsync(readback);
        }
        try { await _worldView.DisposeAsync(); }
        catch (Exception exception) { failures.Add(exception); }
        _disposed = _worldView.RenderResourcesRetired && _scenario is null;
        if (_disposed)
        {
            Attempt(() => { _acceptanceScenarioCancellation?.Dispose(); _acceptanceScenarioCancellation = null; });
            Attempt(_shutdownCancellation.Dispose);
            Attempt(_localization.Dispose);
        }
        GC.SuppressFinalize(this);
        if (failures.Count > 0)
        {
            throw new AggregateException("Profiler shutdown failed.", failures);
        }

        void Attempt(Action action)
        {
            try { action(); }
            catch (Exception exception) { failures.Add(exception); }
        }

        async Task DrainAsync(Task task)
        {
            try { await task; }
            catch (OperationCanceledException) when (_shutdownCancellation.IsCancellationRequested) { }
            catch (Exception exception) { failures.Add(exception); }
        }
    }

    private Grid BuildLayout()
    {
        var root = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition { Height = new GridLength(1, GridUnitType.Star) },
                new RowDefinition { Height = GridLength.Auto }
            }
        };

        Grid.SetRow(_worldView, 0);
        root.Children.Add(_worldView);

        var statusPanel = new Grid
        {
            MinHeight = 28,
            Padding = new Thickness(10, 4, 10, 4),
            Background = new SolidColorBrush(Color.FromArgb(0xDD, 0x20, 0x20, 0x20)),
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto }
            }
        };
        statusPanel.Children.Add(_progressBar);
        Grid.SetRow(_statusText, 1);
        statusPanel.Children.Add(_statusText);

        Grid.SetRow(statusPanel, 1);
        root.Children.Add(statusPanel);
        return root;
    }

    private void ConfigureWindow()
    {
        var appWindow = AppWindow;
        appWindow.Resize(new SizeInt32(_options.WindowWidth, _options.WindowHeight));

        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
        if (File.Exists(iconPath))
        {
            appWindow.SetIcon(iconPath);
        }

        var displayArea = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Nearest);
        if (displayArea is not null)
        {
            appWindow.Move(new PointInt32(
                Math.Max(0, (displayArea.WorkArea.Width - appWindow.Size.Width) / 2),
                Math.Max(0, (displayArea.WorkArea.Height - appWindow.Size.Height) / 2)));
        }
    }

    private async void OnClosed(object sender, WindowEventArgs args)
    {
        Closed -= OnClosed;
        try { await _lifetime.DisposeAsync(); }
        catch (Exception exception) { ReportShutdownFailure(exception); }
        if (!_disposed)
        {
            return;
        }
        CompleteProfilerExit();
    }

    private async void OnWorldViewLoaded(object sender, RoutedEventArgs e)
    {
        if (_started || _exiting || _disposed)
        {
            return;
        }

        _started = true;
        // Publish the task before startup can synchronously request close. Close awaits this task but startup
        // merely requests close; it never awaits that request and therefore cannot wait on itself.
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _startupTask = completion.Task;
        await CompleteStartupAsync(completion);
    }

    private async Task CompleteStartupAsync(TaskCompletionSource completion)
    {
        try { await RunProfilerAsync(); completion.SetResult(); }
        catch (Exception exception)
        {
            completion.SetException(exception);
            ExitProfiler("startup-exception", 1);
        }
    }

    private async Task RunProfilerAsync()
    {
        try
        {
            SetStatus("Loading renderer data...");
            var progress = new Progress<string>(message =>
            {
                if (_exiting || _disposed)
                {
                    return;
                }

                SetStatus(message);
                Log.Info(message);
            });

            // scene-load zero: stamped on the UI thread immediately before the loader is queued, so the load time
            // covers the whole parse plus everything the World tab does with its result.
            EmitSceneLoad(_sceneLoad.MarkDataLoadStart(Stopwatch.GetTimestamp()));
            var data = await Task.Run(async () =>
                await RendererProfilerDataLoader.LoadAsync(_options, progress));
            await Task.Run(WorldLoadMemory.ReleaseLeftovers);
            if (_exiting || _disposed)
            {
                return;
            }

            MarkSceneLoadDataLoaded(data);
            SetStatus("Opening 3D viewer...");
            _worldView.LoadData(data);
            _progressBar.IsIndeterminate = false;
            _progressBar.Visibility = Visibility.Collapsed;

            var summary = string.Format(
                CultureInfo.InvariantCulture,
                "Profiling {0:N0} cells, {1:N0} worldspace(s), {2:N0} placed refs. Log: {3}",
                data.AllCells.Count,
                data.Worldspaces.Count,
                data.PlacedRefs.Count,
                _options.ProfileOutputPath);
            SetStatus(summary);
            Log.Info(summary);

            if (!TrySelectCaptureInterior(data))
            {
                ExitProfiler("capture-bad-interior", 2);
                return;
            }

            var sceneReady = await WaitForProfileSceneReadyAsync();
            if (_exiting || _disposed)
            {
                return;
            }

            if (!sceneReady)
            {
                Log.Error("Renderer profiler scene did not become ready before the 30-second timeout.");
                ExitProfiler("scene-ready-timeout", 1);
                return;
            }

            MarkSceneLoadCellGridBuilt();

            if (!string.IsNullOrWhiteSpace(_options.ScenarioName))
            {
                _acceptanceScenarioCancellation = CancellationTokenSource.CreateLinkedTokenSource(_shutdownCancellation.Token);
                var result = await RunAcceptanceScenarioAsync(_acceptanceScenarioCancellation.Token);
                if (_exiting || _disposed)
                {
                    return;
                }

                ExitProfiler(result.Reason, result.ExitCode);
                return;
            }

            if (!string.IsNullOrWhiteSpace(_options.CaptureTopDownBatchDirectory))
            {
                // Autonomous batch top-down capture: render every worldspace + every interior in
                // this source, one PNG each, then exit.
                await RunTopDownBatchCaptureAsync();
                return;
            }

            if (!string.IsNullOrWhiteSpace(_options.CaptureTopDownPath))
            {
                // Autonomous top-down overlay capture: render the 2D-map "Rendered models" overlay
                // for a window around the camera, save a PNG + log coverage, then exit. No live
                // scenario / timed exit in this mode.
                await RunTopDownCaptureAsync();
                return;
            }

            if (!string.IsNullOrWhiteSpace(_options.CaptureFramePath))
            {
                // Autonomous perspective capture: stream the scene, point the camera up, render one live
                // perspective frame (sky included) to a PNG, then exit. Verifies the sky/sun renders.
                await RunSceneCaptureAsync();
                return;
            }

            // Frame the live profile exactly as the capture path does — position AND orientation.
            // This used to apply only --capture-center-x/y/z, silently dropping --capture-yaw/pitch/fov,
            // so a P-key pose replayed as a live session pointed somewhere else entirely. That makes a
            // live session useless for reproducing anything view-dependent (water flicker, grazing-angle
            // shading), which is the main reason to run one at a recorded pose in the first place.
            ApplyRequestedFraming("Profiler");

            // Render distance is normally applied by Renderer3DScenario.Start. A settled profile
            // must stream against that same distance before its window opens, while automation is
            // still stopped at the exact requested pose.
            if (_options.RenderDistanceCells is { } renderDistanceCells)
            {
                var pose = _worldView.Profiler_CameraPose with
                {
                    RenderDistance = renderDistanceCells * _worldView.Profiler_CellWorldSize
                };
                _worldView.Profiler_SetCameraPose(pose);
            }

            _worldView.Profiler_SetAdaptiveRenderDistance(_options.AdaptiveRenderDistance);

            if (_options.CaptureExportTilePath is not null)
            {
                _worldView.Profiler_SetGameHour(_options.CaptureHour);
            }

            var liveSettleTimeoutSeconds = _options.ProfileSettleTimeoutSeconds;
            if (liveSettleTimeoutSeconds is { } settleSeconds)
            {
                var settled = await WaitForProfileSceneSettledAsync(
                    TimeSpan.FromSeconds(settleSeconds));
                if (_exiting || _disposed)
                {
                    return;
                }

                if (!settled)
                {
                    ExitProfiler("profile-settle-timeout", 3);
                    return;
                }
            }

            if (_options.CaptureExportTilePath is not null)
            {
                // The Export tab settles each tile against its own visibility cylinder. Once the scene is
                // ready, only an explicit live-settle timeout makes the surrounding perspective view a prerequisite.
                var exportExitCode = await new ExportTileCapture(_worldView, _options).RunAsync();
                if (_exiting || _disposed)
                {
                    return;
                }

                ExitProfiler("export-tile-complete", exportExitCode);
                return;
            }

            if (liveSettleTimeoutSeconds is { } profileSettleTimeoutSeconds)
            {
                var firstScoredFrame = _worldView.Profiler_BeginProfileWindow();
                var fields = RendererProfilerTrace.CameraPoseFields(_worldView.Profiler_CameraPose);
                fields["phase"] = "start";
                fields["firstScoredFrame"] = firstScoredFrame;
                fields["settleTimeoutSeconds"] = profileSettleTimeoutSeconds;
                fields["worldspaceFormId"] = _worldView.Profiler_SelectedWorldspaceFormId;
                fields["worldspaceEditorId"] = _worldView.Profiler_SelectedWorldspaceEditorId;
                fields["cameraFovDegrees"] = _worldView.Profiler_CameraFovDegrees;
                fields["requestedRenderDistanceCells"] = _worldView.Profiler_RequestedRenderDistance / _worldView.Profiler_CellWorldSize;
                fields["effectiveRenderDistanceCells"] = _worldView.Profiler_CameraPose.RenderDistance / _worldView.Profiler_CellWorldSize;
                fields["adaptiveRenderDistance"] = _options.AdaptiveRenderDistance;
                RendererProcessMemorySampler.Sample().AddTo(fields);
                RendererProfilerTrace.Event("profile-window", fields);
                Log.Info(
                    "Profiler: settled scoring window starts at frame {0} after a clean, stable scene fixpoint.",
                    firstScoredFrame);
            }

            if (_options.ProfileEndCapturePath is not null || _options.ProfileEndBackBufferPath is not null)
            {
                // Snapshot the scored configuration before camera automation starts. The option parser
                // restricts this verification mode to Static, but retaining and reasserting the values
                // here also makes incidental input/window-layout changes fail closed instead of changing
                // the A/B evidence. Read the D3D12 surface, not XAML DIPs, for the exact scored viewport.
                _profileEndCapturePose = _worldView.Profiler_CameraPose;
                _profileEndCaptureFovDegrees = _worldView.Profiler_CameraFovDegrees;
                _profileEndCaptureViewport = _worldView.Profiler_ViewportPixelSize ??
                                             throw new InvalidOperationException(
                                                 "The scored D3D12 viewport was unavailable for --profile-end-capture.");
                Log.Info(
                    "Profiler: deterministic end capture armed at {0}x{1}, animation={2:0.###}s -> {3}",
                    _profileEndCaptureViewport.Value.Width,
                    _profileEndCaptureViewport.Value.Height,
                    _options.CaptureAnimationTimeSeconds,
                    _options.ProfileEndCapturePath);
            }

            _scenario = Renderer3DScenario.Start(_worldView, DispatcherQueue, _options);

            StartTimedExitIfRequested();
        }
        catch (Exception ex)
        {
            if (_exiting || _disposed)
            {
                return;
            }

            _progressBar.IsIndeterminate = false;
            SetStatus($"Failed: {ex.GetType().Name}: {ex.Message}");
            Log.Error("Renderer profiler startup failed: {0}", ex);
            ExitProfiler("startup-exception", 1);
        }
    }

    /// <summary>
    ///     Applies the requested camera framing — position, yaw, pitch and FOV — to the live camera.
    ///     Shared by the live-profile and frame-capture paths so the two can never diverge: the live
    ///     path previously honoured only <c>--capture-center-x/y/z</c> and silently dropped the
    ///     orientation, so replaying a recorded P-key pose as a live session pointed the camera
    ///     somewhere else and could not reproduce anything view-dependent.
    ///     <para>
    ///         A null yaw/pitch preserves the selected scene's own framing (an interior's bounds
    ///         framing, or the worldspace bookmark) rather than forcing a value.
    ///     </para>
    /// </summary>
    private RendererProfilerCameraPose ApplyRequestedFraming(string logPrefix)
    {
        return ApplyRequestedFraming(logPrefix, out _);
    }

    private RendererProfilerCameraPose ApplyRequestedFraming(string logPrefix, out bool movedCamera)
    {
        var pose = _worldView.Profiler_CameraPose;
        movedCamera = false;
        if (_options.CaptureCenterX is float aimX && _options.CaptureCenterY is float aimY)
        {
            var aimZ = _options.CaptureZ ?? pose.Position.Z;
            pose = pose with { Position = new Vector3(aimX, aimY, aimZ) };
            movedCamera = true;
        }

        if (_options.CapturePitchDegrees is float pitchDegrees)
        {
            pose = pose with { Pitch = pitchDegrees * (MathF.PI / 180f) };
        }

        if (_options.CaptureYawDegrees is float yawDegrees)
        {
            pose = pose with { Yaw = yawDegrees * (MathF.PI / 180f) };
        }

        _worldView.Profiler_SetCameraPose(pose);

        // FOV is not part of the pose record; apply it explicitly so a P-key pose reproduces the live
        // zoom (a non-default live FOV otherwise renders at the camera's 60° default → wrong framing).
        if (_options.CaptureFovDegrees is float fovDegrees)
        {
            _worldView.Profiler_SetCameraFov(fovDegrees);
        }

        Log.Info(
            "{0}: framed at ({1:0}, {2:0}, {3:0}) yaw={4:0.#} pitch={5:0.#}.",
            logPrefix,
            pose.Position.X, pose.Position.Y, pose.Position.Z,
            pose.Yaw * (180f / MathF.PI), pose.Pitch * (180f / MathF.PI));
        return pose;
    }

    private async Task<bool> WaitForProfileSceneReadyAsync()
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (!_exiting && !_disposed && !_worldView.Profiler_IsSceneReady && DateTime.UtcNow < deadline)
        {
            // Yield the UI thread so WorldspaceComboBox_SelectionChanged can resume after its
            // deliberate Task.Yield, build the spatial index, reset the camera, and apply the
            // requested stress bookmark before the scenario captures its initial pose.
            await Task.Delay(25, _shutdownCancellation.Token);
        }

        return !_exiting && !_disposed && _worldView.Profiler_IsSceneReady;
    }

    private async Task<bool> WaitForProfileSceneSettledAsync(TimeSpan timeout)
    {
        var timer = Stopwatch.StartNew();
        var tracker = new SceneSettlementTracker();
        var nextProgressLog = TimeSpan.Zero;
        var lastObservedFrame = _worldView.Profiler_FrameIndex;

        var settlingFields = new Dictionary<string, object?>
        {
            ["phase"] = "settling",
            ["timeoutSeconds"] = timeout.TotalSeconds,
            ["requiredConsecutiveCensuses"] = tracker.RequiredConsecutive
        };
        RendererProcessMemorySampler.Sample().AddTo(settlingFields);
        RendererProfilerTrace.Event("profile-window", settlingFields);

        while (timer.Elapsed < timeout)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(250), _shutdownCancellation.Token);
            if (_exiting || _disposed)
            {
                return false;
            }

            var frame = _worldView.Profiler_FrameIndex;
            if (frame > lastObservedFrame)
            {
                lastObservedFrame = frame;
                var census = _worldView.Profiler_CaptureSceneCensus;
                if (tracker.Observe(in census))
                {
                    // Stamp quiescence before anything else in this branch: the memory sample and the trace writes
                    // that follow are bookkeeping, not load.
                    var quiescentTimestamp = Stopwatch.GetTimestamp();
                    var settledFields = new Dictionary<string, object?>
                    {
                        ["phase"] = "settled",
                        ["elapsedSeconds"] = timer.Elapsed.TotalSeconds,
                        ["frame"] = frame,
                        ["consecutiveCensuses"] = tracker.Consecutive
                    };
                    RendererProcessMemorySampler.Sample().AddTo(settledFields);
                    RendererProfilerTrace.Event("profile-window", settledFields);
                    MarkSceneLoadStreamingQuiescent(quiescentTimestamp, frame, tracker.Consecutive);
                    return true;
                }
            }

            if (timer.Elapsed >= nextProgressLog)
            {
                nextProgressLog = timer.Elapsed + TimeSpan.FromSeconds(5);
                Log.Info(
                    "Profiler: settling scene ({0:0.0}/{1:0}s, stable={2}/{3}) {4}",
                    timer.Elapsed.TotalSeconds,
                    timeout.TotalSeconds,
                    tracker.Consecutive,
                    tracker.RequiredConsecutive,
                    tracker.LastDirt.Length == 0 ? "waiting for a repeated census" : tracker.LastDirt);
            }
        }

        var dirt = tracker.LastDirt.Length == 0 ? "no stable census" : tracker.LastDirt;
        Log.Error("Profiler: scene did not settle within {0:0}s: {1}", timeout.TotalSeconds, dirt);
        Console.Error.WriteLine($"[Profiler] scene did not settle within {timeout.TotalSeconds:0}s: {dirt}");
        var timeoutFields = new Dictionary<string, object?>
        {
            ["phase"] = "timeout",
            ["elapsedSeconds"] = timer.Elapsed.TotalSeconds,
            ["frame"] = _worldView.Profiler_FrameIndex,
            ["lastDirt"] = dirt
        };
        RendererProcessMemorySampler.Sample().AddTo(timeoutFields);
        RendererProfilerTrace.Event("profile-window", timeoutFields);
        return false;
    }

    /// <summary>
    ///     Drives <see cref="TopDownBatchCapture" /> over every subject in the loaded source, then
    ///     exits. Exit code is non-zero when nothing was produced, so a corpus driver can tell an
    ///     empty dump from a broken run.
    /// </summary>
    private async Task RunTopDownBatchCaptureAsync()
    {
        try
        {
            var batch = new TopDownBatchCapture(_worldView, _options);
            var result = await batch.RunAsync(_shutdownCancellation.Token);
            if (result.AbortReason is { } reason)
            {
                ExitProfiler($"batch-{reason}", 1);
                return;
            }

            // Written == 0 with nothing skipped means every subject failed; that is a run failure,
            // not an empty source (an empty source aborts with "no-subjects" above).
            ExitProfiler("batch-complete", result.Written == 0 && result.Skipped == 0 ? 1 : 0);
        }
        catch (Exception ex)
        {
            Log.Error("Batch capture failed: {0}", ex);
            Console.Error.WriteLine($"[Batch] EXCEPTION: {ex.GetType().Name}: {ex.Message}");
            ExitProfiler("batch-exception", 1);
        }
    }

    private async Task RunTopDownCaptureAsync()
    {
        var path = _options.CaptureTopDownPath!;
        try
        {
            if (_worldView is not ITopDownSceneRenderer provider || !provider.CanRenderTopDown)
            {
                Log.Warn("Capture: top-down provider unavailable (D3D12 down or no Meshes BSA).");
                Console.WriteLine("[Capture] UNAVAILABLE: top-down provider not ready (no D3D12 / no Meshes BSA).");
                ExitProfiler("capture-unavailable", 1);
                return;
            }

            // Collapse the live 3D view so its render loop idles — mirrors production (the 3D control
            // is collapsed while the 2D map shows) and avoids sharing the command recorder with live
            // frames during the offscreen capture.
            _worldView.Visibility = Visibility.Collapsed;
            await Task.Delay(800, _shutdownCancellation.Token); // let the worldspace bookmark + initial cell grid settle

            // Center on a specific worldspace's centroid (to exercise the top-down worldspace sync)
            // or, by default, on the camera position. targetFormId drives the sync param so the
            // overlay renders the requested worldspace, not whichever the 3D view currently holds.
            float cx, cy;
            uint? targetFormId;
            // --capture-worldspace-name is the stable way to target a world; the raw index shifts with
            // load order and silently captures a different one. Resolve the name to an index here so
            // the top-down path accepts the same flag the lit-frame path does.
            var resolvedIndex = _options.CaptureWorldspaceIndex;
            if (resolvedIndex is null && !string.IsNullOrWhiteSpace(_options.CaptureWorldspaceName))
            {
                resolvedIndex = _worldView.Profiler_TryFindWorldspaceIndexByName(_options.CaptureWorldspaceName);
                if (resolvedIndex is null)
                {
                    Console.WriteLine(
                        $"[Capture] UNAVAILABLE: no worldspace named '{_options.CaptureWorldspaceName}' " +
                        $"(count={_worldView.Profiler_ExteriorWorldspaceCount}).");
                    ExitProfiler("capture-bad-worldspace", 2);
                    return;
                }
            }

            if (resolvedIndex is int wsIdx)
            {
                var center = _worldView.Profiler_GetWorldspaceCenter(wsIdx);
                if (center is null)
                {
                    Console.WriteLine(
                        $"[Capture] UNAVAILABLE: worldspace index {wsIdx} out of range / empty (count={_worldView.Profiler_ExteriorWorldspaceCount}).");
                    ExitProfiler("capture-bad-worldspace", 2);
                    return;
                }

                cx = center.Value.CenterX;
                cy = center.Value.CenterY;
                targetFormId = center.Value.FormId;
                Log.Info("Capture: worldspace[{0}] '{1}' formId=0x{2:X8} center=({3:F0},{4:F0})",
                    wsIdx, center.Value.Name, center.Value.FormId, cx, cy);
            }
            else
            {
                var pose = _worldView.Profiler_CameraPose;
                cx = pose.Position.X;
                cy = pose.Position.Y;
                targetFormId = _worldView.Profiler_SelectedWorldspaceFormId;
            }

            // Explicit center override (e.g. aim the capture at a landmark like Camp McCarran).
            // Keeps the selected/worldspace FormId for the overlay sync; only the window moves.
            if (_options.CaptureCenterX is float overrideX)
            {
                cx = overrideX;
            }

            if (_options.CaptureCenterY is float overrideY)
            {
                cy = overrideY;
            }

            // Cells → world units through the LOADED worldspace's cell size (see
            // Profiler_CellWorldSize): the Fallout-family constant made --capture-span-cells 40.96×
            // too wide on Starfield, so the capture framed hundreds of empty cells.
            var half = Math.Max(1, _options.CaptureSpanCells) * 0.5f * _worldView.Profiler_CellWorldSize;
            float minX = cx - half, maxX = cx + half, minY = cy - half, maxY = cy + half;
            // Square capture window → square pixels; sized from the capture flags (default 1920 per
            // the 2026-09-01 resolution ruling — the old hardcoded 512 was ruled far too small).
            // Mirror the batch path's max-final-dimension lift or anything above the renderer's
            // 2048 default clamp silently comes back smaller. Below the 3072 supersample-drop the
            // offscreen target renders at 2× per side (1920 → 3840² HDR+depth+readback, ~300 MB
            // GPU), and very large explicit --capture-width values scale that quadratically — the
            // 16384 flag ceiling is the D3D12 texture limit, not a fits-in-VRAM promise.
            var px = Math.Max(_options.CaptureWidth, _options.CaptureHeight);
            _worldView.TopDownMaxFinalDimension = Math.Max(px, _worldView.TopDownMaxFinalDimension);

            TopDownRender? render = null;
            // IsComplete alone is not trusted (same reasoning as TopDownBatchCapture's
            // RenderUntilSettledAsync): quiescence can report true in the window between one stream
            // stage finishing and the next being requested. Measured 2026-09-02 on a 1-cell colored-
            // terrain capture: complete=True at attempt 18 with the terrain colour not yet resident,
            // so the worldspace water plane drew unoccluded and a dry cell captured as water. Settle
            // here = two consecutive complete passes that agree on the drawn count AND on the pixels
            // (the overlay pins its water clock, so a settled scene renders pixel-stable, while a
            // mid-stream pass cannot repeat its image because the next pass draws what streamed in).
            var lastCompleteDrawn = -1;
            var lastCompleteHash = 0UL;
            for (var attempt = 0; attempt < 200; attempt++)
            {
                _shutdownCancellation.Token.ThrowIfCancellationRequested();
                render = await provider.RenderTopDownAsync(
                    minX, maxX, minY, maxY, px, px, true,
                    true,
                    targetFormId,
                    Array.Empty<PlacedObjectCategory>(),
                    false, 12f,
                    null, // profiler top-down capture is exterior worldspaces only
                    // Default reproduces the 2D map's overlay exactly (transparent depth-only
                    // ground), so it stays comparable with what the map shows;
                    // --capture-topdown-terrain-color opts into the batch path's self-contained
                    // colored-terrain image for evidence captures of specific cells.
                    _options.CaptureTopDownTerrainColor,
                    TopDownProjection.Straight,
                    null,
                    TrimetricViewProjBuilder.YawDegrees,
                    _shutdownCancellation.Token);
                if (render is null)
                {
                    await Task.Delay(250, _shutdownCancellation.Token);
                    continue;
                }

                Log.Info("Capture attempt {0}: {1}x{2} complete={3} coverage={4:P2}",
                    attempt, render.Width, render.Height, render.IsComplete, Coverage(render.Bgra));
                if (render.IsComplete)
                {
                    var hash = HashPixels(render.Bgra);
                    if (render.ReferenceDrawn == lastCompleteDrawn && hash == lastCompleteHash)
                    {
                        break;
                    }

                    lastCompleteDrawn = render.ReferenceDrawn;
                    lastCompleteHash = hash;
                }
                else
                {
                    lastCompleteDrawn = -1;
                }

                await Task.Delay(300, _shutdownCancellation.Token);
            }

            if (render is null)
            {
                Console.WriteLine("[Capture] FAILED: render returned null.");
                ExitProfiler("capture-null", 1);
                return;
            }

            var rgba = BgraToRgba(render.Bgra);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            PngWriter.SaveRgba(rgba, render.Width, render.Height, path);

            var msg = string.Format(
                CultureInfo.InvariantCulture,
                "[Capture] saved {0} ({1}x{2}) coverage={3:P2} complete={4} window={5}cells center=({6:F0},{7:F0})",
                path, render.Width, render.Height, Coverage(render.Bgra), render.IsComplete,
                _options.CaptureSpanCells, cx, cy);
            Log.Info(msg);
            Console.WriteLine(msg);
        }
        catch (Exception ex)
        {
            Log.Error("Capture failed: {0}", ex);
            Console.Error.WriteLine($"[Capture] EXCEPTION: {ex.GetType().Name}: {ex.Message}");
            ExitProfiler("capture-exception", 1);
        }
        finally
        {
            ExitProfiler("capture-complete");
        }
    }

    private async Task RunSceneCaptureAsync()
    {
        var path = _options.CaptureFramePath!;
        var px = _options.CaptureWidth;
        var pyh = _options.CaptureHeight;
        try
        {
            if (!_worldView.CanRenderProjectionExport)
            {
                Console.WriteLine("[Capture] UNAVAILABLE: D3D12 scene renderer not ready (no GPU / no Meshes BSA).");
                ExitProfiler("capture-unavailable", 1);
                return;
            }

            // An interior selection already ran through NavigateToCell during startup, which clears the
            // worldspace combo. Re-selecting a worldspace here would tear that single-cell scene back down
            // and strand the capture in the exterior, so an interior capture owns the scene outright.
            var capturingInterior = !string.IsNullOrWhiteSpace(_options.CaptureInterior);
            if (capturingInterior && !string.IsNullOrWhiteSpace(_options.CaptureWorldspaceName))
            {
                Console.WriteLine(
                    "[Capture] FAILED: --capture-interior and --capture-worldspace-name are mutually " +
                    "exclusive (selecting a worldspace discards the interior scene).");
                ExitProfiler("capture-interior-worldspace-conflict", 2);
                return;
            }

            if (!capturingInterior && !string.IsNullOrWhiteSpace(_options.CaptureWorldspaceName))
            {
                _worldView.Profiler_TrySelectWorldspaceByName(_options.CaptureWorldspaceName);
            }

            // Setting the ComboBox starts an async-void rebuild which yields before constructing the
            // target spatial index and resetting its camera. Starting the fixed-pose scenario sooner
            // captures the old pose and then restores it every 16 ms over the target-world reset.
            if (!await WaitForProfileSceneReadyAsync())
            {
                Console.WriteLine("[Capture] FAILED: selected scene did not become ready within 30 seconds.");
                ExitProfiler("capture-scene-ready-timeout", 1);
                return;
            }

            if (!capturingInterior &&
                !ValidateCaptureSelection(
                    "worldspace",
                    _options.CaptureWorldspaceName,
                    _worldView.Profiler_SelectedWorldspaceEditorId))
            {
                return;
            }

            // Phase 1 — settle the worldspace FIRST. Selecting a worldspace kicks off async cell streaming
            // AND an atmosphere refresh that resets the active weather back to the climate default; doing it
            // before that refresh lands would just get overwritten. So let the worldspace stabilize first.
            _scenario = Renderer3DScenario.Start(_worldView, DispatcherQueue, _options);
            await Task.Delay(7000, _shutdownCancellation.Token);
            _scenario.Dispose();
            _scenario = null;

            // NOW select the weather + hour (worldspace stable → the selection sticks).
            if (!string.IsNullOrWhiteSpace(_options.CaptureWeatherName))
            {
                _worldView.Profiler_TrySelectWeatherByName(_options.CaptureWeatherName);
            }

            if (!ValidateCaptureSelection(
                    "weather",
                    _options.CaptureWeatherName,
                    _worldView.Profiler_ActiveWeatherEditorId))
            {
                return;
            }

            _worldView.Profiler_SetGameHour(_options.CaptureHour);
            _worldView.Profiler_SetGameDay(_options.CaptureDay);
            if (_options.CaptureNoFog)
            {
                _worldView.Profiler_SetFogEnabled(false);
            }

            // Apply the ENTIRE capture framing — position, yaw, pitch and FOV — before the phase-2 settle.
            // These used to be split: position here, orientation moments before the offscreen render. That
            // split caused two real defects. (1) Cell/mesh streaming settled against the pre-capture
            // orientation, so the frustum culled away exactly the content the final frame would need.
            // (2) The live window showed a different angle from the saved PNG for the whole run, so the
            // window was not a preview of the capture and could not be used to sanity-check framing —
            // which is precisely how an interior capture aimed at a ceiling got read as "renders nothing".
            // Applying the pose first also lets the phase-2 scenario snapshot it and pin it against
            // incidental input for the rest of the run.
            var framedPose = ApplyRequestedFraming("Capture", out var movedCamera);
            var captureScopeChanged = false;
            if (_options.CaptureLocalRadiusCells is { } localRadiusCells)
            {
                var scopedPose = framedPose with
                {
                    RenderDistance = localRadiusCells * _worldView.Profiler_CellWorldSize
                };
                captureScopeChanged = scopedPose.RenderDistance != framedPose.RenderDistance;
                SetPerspectiveCapturePose(scopedPose);
                framedPose = _worldView.Profiler_CameraPose;
                LogCaptureScopeState(
                    "activated",
                    _worldView.Profiler_CaptureSceneCensus,
                    "",
                    _worldView.Profiler_ReferenceStats?.ReferenceBatchBuildTrigger ?? 0,
                    false);
            }

            Console.WriteLine(
                $"[Capture] framing pos=({framedPose.Position.X:0},{framedPose.Position.Y:0}," +
                $"{framedPose.Position.Z:0}) yaw={framedPose.Yaw * (180f / MathF.PI):0.#}° " +
                $"pitch={framedPose.Pitch * (180f / MathF.PI):0.#}° " +
                $"fov={(_options.CaptureFovDegrees is float f ? $"{f:0.#}" : "scene")}° " +
                $"(pitch/yaw {(_options.CapturePitchDegrees is null ? "from scene" : "requested")}).");

            CaptureWorkingSetTrimSession? workingSetTrimSession = null;
            if (_options.TrimWorkingSetBeforeSettle)
            {
                workingSetTrimSession = CaptureWorkingSetTrimDiagnostic.RunBeforeSettle();
            }

            // Phase 2 — run the loop again so the SELECTED weather's cloud textures stream in + upload to
            // the GPU before the single (render-loop-paused) capture frame. A moved camera needs the
            // longer settle: the target location's cells/meshes start streaming only now. The fixed delay
            // alone races cold texture resolution (first-touch leaf-atlas mip rebuilds bake placeholder-
            // white cards into the capture), so afterwards poll reference-streaming quiescence while the
            // scenario keeps driving frames — time-boxed so a permanently-missing asset can't hang us.
            _scenario = Renderer3DScenario.Start(_worldView, DispatcherQueue, _options);
            await Task.Delay(movedCamera || captureScopeChanged ? 7000 : 3000, _shutdownCancellation.Token);
            // Pure delay-polling is valid here because the scenario keeps driving frames (stats only
            // advance when frames render). Time-boxed: a permanently-missing asset can pin the counter.
            var quiesceTimer = Stopwatch.StartNew();
            var settleTimeout = TimeSpan.FromSeconds(_options.CaptureSettleTimeoutSeconds);
            // COMPLETION, not quiescence: the scene is done when a CLEAN census (no pending decode/
            // upload/texture work, no truncated terrain draw) repeats UNCHANGED for 4 consecutive
            // samples (~1s). Stability is the half a zero-counter check cannot provide — streaming
            // EXPANDS the demand set (decoded radii admit more refs; arriving textures un-withhold
            // submeshes that then stream their own textures), and a single-poll zero on the gap
            // between waves baked half-streamed terrain into gallery captures (user 2026-08-10).
            // The timeout is only a backstop for wedged states; on firing, lastDirt names exactly
            // which terms never settled.
            var quiesceTimerInterval = TimeSpan.FromMilliseconds(250);
            var census = _worldView.Profiler_CaptureSceneCensus;
            var settlementTracker = new SceneSettlementTracker();
            settlementTracker.ObserveForCapture(
                census,
                _worldView.Profiler_ReferenceStats?.ReferenceBatchBuildTrigger ?? 0);
            var quiesced = false;
            while (quiesceTimer.Elapsed < settleTimeout)
            {
                await Task.Delay(quiesceTimerInterval, _shutdownCancellation.Token);
                var next = _worldView.Profiler_CaptureSceneCensus;
                census = next;
                if (settlementTracker.ObserveForCapture(
                        next,
                        _worldView.Profiler_ReferenceStats?.ReferenceBatchBuildTrigger ?? 0))
                {
                    quiesced = true;
                    break;
                }
            }

            var lastDirt = settlementTracker.LastDirt;
            var finalReferenceBatchTrigger =
                _worldView.Profiler_ReferenceStats?.ReferenceBatchBuildTrigger ?? 0;
            LogCaptureScopeState(
                quiesced ? "settled" : "timeout",
                census,
                lastDirt,
                finalReferenceBatchTrigger,
                quiesced);

            if (workingSetTrimSession is { } trimSession)
            {
                CaptureWorkingSetTrimDiagnostic.ObserveAfterSettle(
                    trimSession,
                    quiesced,
                    quiesceTimer.Elapsed);
            }

            if (!quiesced && lastDirt.Length > 0)
            {
                Log.Error($"[Capture] scene never completed; unsettled terms: {lastDirt}");
                Console.Error.WriteLine($"[Capture] unsettled terms: {lastDirt}");
            }

            _scenario.Dispose();
            _scenario = null;

            if (!CaptureReadinessGuard.TryValidateStreamingQuiesced(
                    quiesced,
                    settleTimeout,
                    out var streamingError))
            {
                Log.Error(streamingError!);
                Console.Error.WriteLine(streamingError);
                var timeoutFields = BuildCaptureScopeFields(
                    "timeout",
                    census,
                    lastDirt,
                    finalReferenceBatchTrigger,
                    false);
                timeoutFields["timeoutSeconds"] = _options.CaptureSettleTimeoutSeconds;
                timeoutFields["elapsedMilliseconds"] = quiesceTimer.ElapsedMilliseconds;
                timeoutFields["requestedWorldspace"] = _options.CaptureWorldspaceName;
                timeoutFields["actualWorldspace"] = _worldView.Profiler_SelectedWorldspaceEditorId;
                timeoutFields["requestedWeather"] = _options.CaptureWeatherName;
                timeoutFields["actualWeather"] = _worldView.Profiler_ActiveWeatherEditorId;
                RendererProfilerTrace.Event("capture-streaming-timeout", timeoutFields);
                ExitProfiler("capture-streaming-timeout", 1);
                return;
            }

            Console.WriteLine(
                $"[Capture] reference streaming quiesced after +{quiesceTimer.ElapsedMilliseconds} ms.");

            // Verify again after the settle loop. A late climate/worldspace refresh must not silently
            // replace the authored weather requested by an unattended parity capture.
            if (!capturingInterior &&
                !ValidateCaptureSelection(
                    "worldspace",
                    _options.CaptureWorldspaceName,
                    _worldView.Profiler_SelectedWorldspaceEditorId))
            {
                return;
            }

            if (!ValidateCaptureSelection(
                    "weather",
                    _options.CaptureWeatherName,
                    _worldView.Profiler_ActiveWeatherEditorId))
            {
                return;
            }

            // The settled census is valid only for the pose that produced it. A late atmosphere/worldspace
            // refresh or incidental input can move the camera after phase 2; silently restoring the requested
            // framing here would capture a different demand footprint without settling it. Fail closed instead
            // and require a fresh run. Compare framing only: RenderDistance is also part of the pose record and
            // phase 2 legitimately rewrites it from --render-distance.
            var settledPose = _worldView.Profiler_CameraPose;
            var expectedPose = settledPose with
            {
                Position = framedPose.Position, Yaw = framedPose.Yaw, Pitch = framedPose.Pitch
            };
            if (settledPose != expectedPose)
            {
                var driftError =
                    $"[Capture] FAILED: camera drifted after the streaming fixpoint; settled pos=" +
                    $"({settledPose.Position.X:0},{settledPose.Position.Y:0},{settledPose.Position.Z:0}) " +
                    $"yaw={settledPose.Yaw * (180f / MathF.PI):0.#}° " +
                    $"pitch={settledPose.Pitch * (180f / MathF.PI):0.#}°, requested pos=" +
                    $"({framedPose.Position.X:0},{framedPose.Position.Y:0},{framedPose.Position.Z:0}) " +
                    $"yaw={framedPose.Yaw * (180f / MathF.PI):0.#}° " +
                    $"pitch={framedPose.Pitch * (180f / MathF.PI):0.#}°. No image was written; " +
                    "the requested footprint must settle again.";
                Log.Error(driftError);
                Console.Error.WriteLine(driftError);
                var driftFields = BuildCaptureScopeFields(
                    "pose-drift",
                    census,
                    lastDirt,
                    finalReferenceBatchTrigger,
                    false);
                driftFields["requestedCameraX"] = framedPose.Position.X;
                driftFields["requestedCameraY"] = framedPose.Position.Y;
                driftFields["requestedCameraZ"] = framedPose.Position.Z;
                driftFields["requestedCameraYaw"] = framedPose.Yaw;
                driftFields["requestedCameraPitch"] = framedPose.Pitch;
                driftFields["actualCameraX"] = settledPose.Position.X;
                driftFields["actualCameraY"] = settledPose.Position.Y;
                driftFields["actualCameraZ"] = settledPose.Position.Z;
                driftFields["actualCameraYaw"] = settledPose.Yaw;
                driftFields["actualCameraPitch"] = settledPose.Pitch;
                RendererProfilerTrace.Event("capture-pose-drift-after-settle", driftFields);
                ExitProfiler("capture-pose-drift-after-settle", 1);
                return;
            }

            var capturePose = settledPose;

            // Collapse the live view so the capture frame doesn't share the command recorder with a live one.
            _worldView.Visibility = Visibility.Collapsed;
            await Task.Delay(400, _shutdownCancellation.Token);
            var motionLiveFrames = _options.CaptureMotionLiveFrames;

            // MOTION frames. A single static frame reproduces nothing that lives in frame-to-frame
            // renderer state — snapshot prepare/restore pairing, cloud scroll, batch reuse, cascade
            // throttles — which is precisely the class of artefact a user can only describe as
            // "it happens while I pan". Each iteration is a full capture, so the renderer advances
            // exactly as it does between live frames; only the trailing frame is compared/saved to
            // the requested path, with the whole run written alongside it for inspection.
            byte[]? bgra = null;
            var motionFrames = Math.Max(1, _options.CaptureMotionFrames);
            var capturePose0 = capturePose;
            for (var motionFrame = 0; motionFrame < motionFrames; motionFrame++)
            {
                _shutdownCancellation.Token.ThrowIfCancellationRequested();
                if (motionFrame > 0)
                {
                    const float deg = MathF.PI / 180f;
                    var previous = _worldView.Profiler_CameraPose;
                    // Linear steps accumulate off the PREVIOUS frame; the circular sweep is absolute
                    // off the ORIGINAL pose, so one revolution lands exactly back where it started
                    // (which is what makes same-pose frames comparable for flicker detection).
                    var yaw = previous.Yaw + _options.CaptureMotionYawStepDegrees * deg;
                    var pitch = previous.Pitch + _options.CaptureMotionPitchStepDegrees * deg;
                    if (_options.CaptureMotionOrbitDegrees != 0f)
                    {
                        var radius = _options.CaptureMotionOrbitDegrees * deg;
                        var theta = MathF.Tau * motionFrame / motionFrames;
                        yaw = capturePose0.Yaw + radius * MathF.Sin(theta) +
                              _options.CaptureMotionYawStepDegrees * deg * motionFrame;
                        // cos(theta) - 1 keeps frame 0 ON the requested pose rather than a radius
                        // above it, so the circle passes through the pose the report cited.
                        pitch = capturePose0.Pitch + radius * (MathF.Cos(theta) - 1f) +
                                _options.CaptureMotionPitchStepDegrees * deg * motionFrame;
                    }

                    var position = previous.Position;
                    if (_options.CaptureMotionForwardStep != 0f)
                    {
                        var forward = new Vector3(
                            MathF.Sin(yaw) * MathF.Cos(pitch),
                            MathF.Cos(yaw) * MathF.Cos(pitch),
                            MathF.Sin(pitch));
                        position += forward * _options.CaptureMotionForwardStep;
                    }

                    SetPerspectiveCapturePose(
                        previous with { Yaw = yaw, Pitch = pitch, Position = position });
                    capturePose = _worldView.Profiler_CameraPose;

                    // Run the LIVE render loop at the new pose before capturing it. Without this the
                    // "motion" was a series of isolated offscreen frames — the live path never ran
                    // with a moving camera at all, which is precisely the path a "it only happens
                    // while I move the mouse" report is about. Frame-to-frame state the live loop
                    // owns (snapshot latches, cloud scroll, batch reuse, cascade throttles) now
                    // advances the same way it does for a user, and whatever it leaves behind is
                    // what the following capture reads. The window is un-collapsed for these frames
                    // so the motion is also VISIBLE while the harness runs.
                    if (motionLiveFrames > 0)
                    {
                        _worldView.Visibility = Visibility.Visible;
                        for (var live = 0; live < motionLiveFrames; live++)
                        {
                            await Task.Delay(16, _shutdownCancellation.Token);
                        }

                        _worldView.Visibility = Visibility.Collapsed;
                        await Task.Delay(32, _shutdownCancellation.Token);
                    }
                }

                bgra = await _worldView.Profiler_CaptureSceneAsync(
                    px, pyh, _options.CaptureAnimationTimeSeconds);
                if (bgra is null) break;
                if (motionFrames > 1)
                {
                    var framePath = Path.ChangeExtension(path, null) +
                                    string.Create(CultureInfo.InvariantCulture, $".{motionFrame:000}.png");
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(framePath))!);
                    PngWriter.SaveRgba(
                        BgraToRgba(bgra), px, pyh, framePath);
                    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                        $"[Capture] motion frame {motionFrame:000} yaw={capturePose.Yaw * (180f / MathF.PI):0.#}° " +
                        $"pitch={capturePose.Pitch * (180f / MathF.PI):0.#}° " +
                        $"-> {framePath} sha={CaptureImageFingerprint.Compute(bgra)[..16]}"));
                }
            }

            if (bgra is null)
            {
                Console.WriteLine("[Capture] FAILED: capture returned null.");
                ExitProfiler("capture-null", 1);
                return;
            }

            var expectedByteCount = checked(px * pyh * 4);
            if (bgra.Length != expectedByteCount)
            {
                var sizeError = $"[Capture] FAILED: renderer returned {bgra.Length:N0} bytes for " +
                                $"a {px}×{pyh} BGRA frame; expected {expectedByteCount:N0}.";
                Log.Error(sizeError);
                Console.Error.WriteLine(sizeError);
                ExitProfiler("capture-size-mismatch", 1);
                return;
            }

            var rgba = BgraToRgba(bgra);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            PngWriter.SaveRgba(rgba, px, pyh, path);
            var pixelSha256 = CaptureImageFingerprint.Compute(bgra);
            string pngSha256;
            using (var pngStream = File.OpenRead(path))
            {
                pngSha256 = CaptureImageFingerprint.Compute(pngStream);
            }

            var targetDescription = !string.IsNullOrWhiteSpace(_options.CaptureInterior)
                ? $"interior='{_options.CaptureInterior}'"
                : $"ws='{_worldView.Profiler_SelectedWorldspaceEditorId ?? "(none)"}'";
            var msg = string.Format(
                CultureInfo.InvariantCulture,
                "[Capture] saved {0} ({1}x{2}) {3} weather='{4}' hour={5:0.#} pitch={6:0.###}deg yaw={7:0.###}deg animation={8:0.###}s coverage={9:P1} pixelSha256={10} pngSha256={11}",
                path, px, pyh, targetDescription, _worldView.Profiler_ActiveWeatherEditorId ?? "(none)",
                _options.CaptureHour,
                capturePose.Pitch * (180f / MathF.PI),
                capturePose.Yaw * (180f / MathF.PI),
                _options.CaptureAnimationTimeSeconds ?? 0f,
                Coverage(bgra),
                pixelSha256,
                pngSha256);
            Log.Info(msg);
            Console.WriteLine(msg);

            var captureFields = RendererProfilerTrace.CameraPoseFields(capturePose);
            captureFields["path"] = Path.GetFullPath(path);
            captureFields["pixelWidth"] = px;
            captureFields["pixelHeight"] = pyh;
            captureFields["pixelFormat"] = "BGRA8";
            captureFields["pixelByteCount"] = bgra.Length;
            captureFields["pixelSha256"] = pixelSha256;
            captureFields["pngSha256"] = pngSha256;
            captureFields["animationClockPinned"] = true;
            captureFields["animationClockSeconds"] = _options.CaptureAnimationTimeSeconds;
            captureFields["animationClockPinned"] = _options.CaptureAnimationTimeSeconds is not null;
            captureFields["worldspace"] = _worldView.Profiler_SelectedWorldspaceEditorId;
            captureFields["weather"] = _worldView.Profiler_ActiveWeatherEditorId;
            captureFields["gameHour"] = _options.CaptureHour;
            captureFields["gameDay"] = _options.CaptureDay;
            captureFields["requestedFogEnabled"] = !_options.CaptureNoFog;
            captureFields["effectiveFogEnabled"] = _worldView.Profiler_PostProcessState.FogEnabled;
            foreach (var (key, value) in BuildCaptureScopeFields(
                         "image",
                         census,
                         lastDirt,
                         finalReferenceBatchTrigger,
                         true))
            {
                captureFields[key] = value;
            }

            RendererProfilerTrace.Event("capture-image", captureFields);
        }
        catch (Exception ex)
        {
            Log.Error("Scene capture failed: {0}", ex);
            Console.Error.WriteLine($"[Capture] EXCEPTION: {ex.GetType().Name}: {ex.Message}");
            ExitProfiler("capture-exception", 1);
        }
        finally
        {
            ExitProfiler("capture-complete");
        }
    }

    private void SetPerspectiveCapturePose(RendererProfilerCameraPose pose)
    {
        if (_options.CaptureLocalRadiusCells is not null)
        {
            _worldView.Profiler_SetCaptureCameraPose(pose);
        }
        else
        {
            _worldView.Profiler_SetCameraPose(pose);
        }
    }

    private void LogCaptureScopeState(
        string phase,
        in CaptureSceneCensus census,
        string lastUnsettledTerms,
        int referenceBatchBuildTrigger,
        bool gateAccepted)
    {
        var fields = BuildCaptureScopeFields(
            phase,
            census,
            lastUnsettledTerms,
            referenceBatchBuildTrigger,
            gateAccepted);
        RendererProfilerTrace.Event("capture-scope", fields);

        if (_options.CaptureLocalRadiusCells is { } requestedCells)
        {
            var stats = _worldView.Profiler_ReferenceStats;
            var pending = census.DescribeDirt(census);
            Console.WriteLine(
                $"[Capture] scope={phase} BOUNDED-LOCAL requested={requestedCells:0.###}c " +
                $"effective={_worldView.Profiler_CameraPose.RenderDistance / _worldView.Profiler_CellWorldSize:0.###}c; " +
                $"outside-square-footprint content EXCLUDED BY DESIGN (count not enumerated); " +
                $"cells={stats?.ReferenceCellsVisited ?? 0} candidates={stats?.ReferenceCandidates ?? 0} " +
                $"drawn={stats?.ReferenceDrawn ?? 0} pending={(pending.Length == 0 ? "none" : pending)}.");
        }
    }

    private Dictionary<string, object?> BuildCaptureScopeFields(
        string phase,
        in CaptureSceneCensus census,
        string lastUnsettledTerms,
        int referenceBatchBuildTrigger,
        bool gateAccepted)
    {
        var requestedCells = _options.CaptureLocalRadiusCells;
        var local = requestedCells is not null;
        var referenceStats = _worldView.Profiler_ReferenceStats;
        var rawPending = census.DescribeDirt(census);
        var frameCeilingMaintenanceAccepted =
            !census.IsClean && census.IsCleanOrFrameCeilingMaintenance(referenceBatchBuildTrigger);
        return new Dictionary<string, object?>
        {
            ["captureScopePhase"] = phase,
            ["captureScopeMode"] = local ? "bounded-local-radius" : "interactive-radius",
            ["captureScopeShape"] = "axis-aligned-square-xy-footprint",
            ["captureScopeDistanceMetric"] = "xy-chebyshev",
            ["captureScopeCellAdmission"] = "cell-aabb-intersects-footprint",
            ["captureScopeIsPartialByDesign"] = local,
            ["captureScopeRequestedRadiusCells"] = requestedCells,
            ["captureScopeEffectiveRadiusCells"] =
                _worldView.Profiler_CameraPose.RenderDistance / _worldView.Profiler_CellWorldSize,
            ["captureScopeInteractiveMinimumRadiusCells"] =
                WorldView3DControl.Profiler_InteractiveMinimumRenderDistanceCells,
            ["captureScopeEffectiveFarPlaneWorldUnits"] = _worldView.Profiler_CameraFarPlane,
            ["captureScopeFarPlanePolicy"] = "expanded-vertical-coverage-for-in-scope-square-footprint",
            ["captureScopeOutsideRadiusExcluded"] = local,
            ["captureScopeOutsideRadiusExcludedCount"] = null,
            ["captureScopeOutsideRadiusCountStatus"] = local ? "not-enumerated" : "not-applicable",
            ["captureScopeGateAccepted"] = gateAccepted,
            ["captureScopeRawCensusClean"] = census.IsClean,
            ["captureScopeFrameCeilingMaintenanceAccepted"] = frameCeilingMaintenanceAccepted,
            ["captureScopePendingTerms"] = rawPending.Length == 0 ? "none" : rawPending,
            ["captureScopeLastUnsettledTerms"] =
                lastUnsettledTerms.Length == 0 ? "none" : lastUnsettledTerms,
            ["captureScopeReferenceCellsVisited"] = referenceStats?.ReferenceCellsVisited,
            ["captureScopeReferenceCandidates"] = referenceStats?.ReferenceCandidates,
            ["captureScopeReferenceInstances"] = census.ReferenceInstances,
            ["captureScopeReferenceDrawn"] = census.ReferenceDrawn,
            ["captureScopeReferenceSubmeshDraws"] = census.ReferenceSubmeshDraws,
            ["captureScopeReferenceBatchBuildInProgress"] = census.ReferenceBatchBuildInProgress,
            ["captureScopeReferenceBatchBuildTrigger"] = referenceBatchBuildTrigger,
            ["captureScopeQueuedDecodes"] = census.QueuedDecodes,
            ["captureScopeActiveDecodes"] = census.ActiveDecodes,
            ["captureScopeGpuUploads"] = census.GpuUploads,
            ["captureScopeTextureActiveResolves"] = census.TextureActiveResolves,
            ["captureScopeTexturePendingResolves"] = census.TexturePendingResolves,
            ["captureScopeTexturePendingUploads"] = census.TexturePendingUploads,
            ["captureScopeTexturesWithheld"] = census.TexturesWithheld,
            ["captureScopeTerrainUploads"] = census.TerrainUploads,
            ["captureScopeTerrainTextureActiveResolves"] = census.TerrainTextureActiveResolves,
            ["captureScopeTerrainTextureResolves"] = census.TerrainTextureResolves,
            ["captureScopeTerrainTextureUploads"] = census.TerrainTextureUploads,
            ["captureScopeTerrainDrawsTruncated"] = census.TerrainDrawsTruncated
        };
    }

    private bool ValidateCaptureSelection(string selectorKind, string? requested, string? actual)
    {
        if (CaptureSelectionGuard.TryValidate(selectorKind, requested, actual, out var error))
        {
            return true;
        }

        Log.Error(error!);
        Console.Error.WriteLine(error);
        RendererProfilerTrace.Event("capture-selection-mismatch", new Dictionary<string, object?>
        {
            ["selectorKind"] = selectorKind,
            ["requested"] = requested,
            ["actual"] = actual
        });
        ExitProfiler($"capture-{selectorKind}-mismatch", 2);
        return false;
    }

    /// <summary>
    ///     Resolves the profiler-only interior selector after semantic data is loaded, then reuses
    ///     the same navigation path as an interior-cell activation in the production UI. That path
    ///     builds the single-cell scene, frames its placed-object bounds, and refreshes its atmosphere.
    /// </summary>
    private bool TrySelectCaptureInterior(WorldViewData data)
    {
        var selector = _options.CaptureInterior;
        if (string.IsNullOrWhiteSpace(selector))
        {
            return true;
        }

        var isFormIdSelector = selector.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
        var formId = 0u;
        if (isFormIdSelector &&
            !uint.TryParse(
                selector.AsSpan(2),
                NumberStyles.AllowHexSpecifier,
                CultureInfo.InvariantCulture,
                out formId))
        {
            var message = $"[Capture] FAILED: interior selector '{selector}' is not a valid 0xFormID.";
            Log.Error(message);
            Console.WriteLine(message);
            return false;
        }

        var interior = isFormIdSelector
            ? data.InteriorCells.FirstOrDefault(cell => cell.FormId == formId)
            : data.InteriorCells.FirstOrDefault(cell =>
                string.Equals(cell.EditorId, selector, StringComparison.OrdinalIgnoreCase));

        if (interior is null)
        {
            var message = $"[Capture] FAILED: interior '{selector}' not found by " +
                          (selector.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                              ? "0xFormID."
                              : "EditorID.");
            Log.Error(message);
            Console.WriteLine(message);
            return false;
        }

        _worldView.NavigateToCell(interior);
        Log.Info(
            "Capture: selected interior '{0}' ({1}) formId=0x{2:X8}.",
            interior.EditorId ?? "(no EditorID)",
            interior.FullName ?? "(no name)",
            interior.FormId);
        Console.WriteLine(
            $"[Capture] selected interior '{interior.EditorId ?? "(no EditorID)"}' " +
            $"formId=0x{interior.FormId:X8}.");
        return true;
    }

    /// <summary>Writes one <c>scene-load</c> event; <see langword="null" /> (a milestone already written) writes nothing.</summary>
    private static void EmitSceneLoad(Dictionary<string, object?>? fields)
    {
        if (fields is not null)
        {
            RendererProfilerTrace.Event(ProfileSceneLoadTimeline.EventName, fields);
        }
    }

    /// <summary>
    ///     scene-load <c>data-loaded</c>: the loader returned, before <see cref="WorldView3DControl.LoadData" /> sees the
    ///     data. Splits the parse, which the renderer merge does not touch, from the World tab's share of the load.
    /// </summary>
    private void MarkSceneLoadDataLoaded(WorldViewData data)
    {
        _sceneLoadGame = data.Game.ToString();
        var fields = _sceneLoad.MarkDataLoaded(Stopwatch.GetTimestamp());
        if (fields is null)
        {
            return;
        }

        fields["game"] = _sceneLoadGame;
        fields["cells"] = data.AllCells.Count;
        fields["worldspaces"] = data.Worldspaces.Count;
        fields["placedRefs"] = data.PlacedRefs.Count;
        EmitSceneLoad(fields);
    }

    /// <summary>
    ///     scene-load <c>cell-grid-built</c>, once the World tab reports its scene ready. The time is the control's own
    ///     stamp from <c>MarkSceneSelectionReady</c> (after <c>TryBuildCellGrid</c>, the camera framing and the
    ///     atmosphere refresh), not this method's, which runs up to one 25 ms readiness poll later. Also writes
    ///     <c>first-presented-frame</c> when the control has already latched it.
    /// </summary>
    private void MarkSceneLoadCellGridBuilt()
    {
        var stamps = _worldView.Profiler_SceneLoadStamps;
        if (stamps.ReadyTimestamp != 0)
        {
            var fields = _sceneLoad.MarkCellGridBuilt(stamps.ReadyTimestamp, stamps.Generation);
            if (fields is not null)
            {
                AddSceneLoadSelectionFields(fields);
                EmitSceneLoad(fields);
            }
        }

        MarkSceneLoadFirstPresentedFrame(stamps.FirstPresentedFrame, stamps.FirstPresentedTimestamp, stamps.Generation);
    }

    /// <summary>
    ///     scene-load <c>first-presented-frame</c> from the control's latch (the post-Present stamp of the first frame
    ///     after its selection became ready), when the latch is set and the milestone not yet written.
    /// </summary>
    private void MarkSceneLoadFirstPresentedFrame(long frame, long presentedTimestamp, int generation)
    {
        if (presentedTimestamp != 0)
        {
            EmitSceneLoad(_sceneLoad.MarkFirstPresentedFrame(presentedTimestamp, frame, generation));
        }
    }

    /// <summary>
    ///     scene-load <c>streaming-quiescent</c> at the live profile's settle point, then the summary. Writes
    ///     <c>first-presented-frame</c> first if it was not latched yet when the scene became ready (it is by now: the
    ///     settle loop observes only frames rendered after that point).
    /// </summary>
    private void MarkSceneLoadStreamingQuiescent(long quiescentTimestamp, long frame, int consecutiveCensuses)
    {
        var stamps = _worldView.Profiler_SceneLoadStamps;
        MarkSceneLoadFirstPresentedFrame(stamps.FirstPresentedFrame, stamps.FirstPresentedTimestamp, stamps.Generation);
        var fields = _sceneLoad.MarkStreamingQuiescent(quiescentTimestamp, frame, stamps.Generation);
        if (fields is not null)
        {
            fields["consecutiveCensuses"] = consecutiveCensuses;
            EmitSceneLoad(fields);
        }

        var summary = _sceneLoad.BuildSummary();
        if (summary is not null)
        {
            summary["game"] = _sceneLoadGame;
            AddSceneLoadSelectionFields(summary);
            EmitSceneLoad(summary);
        }
    }

    /// <summary>The scene a scene-load event belongs to: the selected worldspace, or the requested interior.</summary>
    private void AddSceneLoadSelectionFields(Dictionary<string, object?> fields)
    {
        fields["worldspaceEditorId"] = _worldView.Profiler_SelectedWorldspaceEditorId;
        fields["worldspaceFormId"] = _worldView.Profiler_SelectedWorldspaceFormId;
        fields["interior"] = _options.CaptureInterior;
    }

    private static double Coverage(byte[] bgra)
    {
        if (bgra.Length < 4) return 0;
        var total = bgra.Length / 4;
        long opaque = 0;
        for (var i = 3; i < bgra.Length; i += 4)
        {
            if (bgra[i] > 0) opaque++;
        }

        return (double)opaque / total;
    }

    /// <summary>
    ///     FNV-1a over the readback, 8 bytes at a time — the pixel-stability half of the single-shot
    ///     top-down settle rule (two consecutive complete passes must agree byte-for-byte).
    /// </summary>
    private static ulong HashPixels(byte[] bgra)
    {
        const ulong prime = 1099511628211UL;
        var hash = 14695981039346656037UL;
        var words = MemoryMarshal.Cast<byte, ulong>(bgra.AsSpan());
        foreach (var word in words)
        {
            hash = (hash ^ word) * prime;
        }

        for (var i = words.Length * 8; i < bgra.Length; i++)
        {
            hash = (hash ^ bgra[i]) * prime;
        }

        return hash;
    }

    private static byte[] BgraToRgba(byte[] bgra)
    {
        var rgba = new byte[bgra.Length];
        for (var i = 0; i + 3 < bgra.Length; i += 4)
        {
            rgba[i] = bgra[i + 2]; // R
            rgba[i + 1] = bgra[i + 1]; // G
            rgba[i + 2] = bgra[i]; // B
            rgba[i + 3] = bgra[i + 3]; // A
        }

        return rgba;
    }

    private void StartTimedExitIfRequested()
    {
        if (_options.DurationSeconds is not { } seconds)
        {
            return;
        }

        _timedExitTimer?.Stop();
        _timedExitTimer = DispatcherQueue.CreateTimer();
        _timedExitTimer.Interval = TimeSpan.FromSeconds(seconds);
        _timedExitTimer.IsRepeating = false;
        _timedExitTimer.Tick += OnTimedExitTimerTick;
        _timedExitTimer.Start();
        Log.Info("BethesdaRendererProfiler: timed exit armed for {0}s.", seconds);
    }

    /// <summary>
    ///     The live-frame epilogue of a timed profile (<c>--profile-end-backbuffer</c>). Validates the scored state at
    ///     the duration boundary exactly as <see cref="CaptureProfileEndFrameAsync" /> does, closes the scored window,
    ///     re-asserts the retained pose, then reads back the swap chain's back buffer of the next frame the live loop
    ///     presents and writes it with the same artifact writer and hashes as the offscreen end capture. It runs first:
    ///     the end capture collapses the view, after which no live frame presents.
    /// </summary>
    private async Task<int> CaptureProfileEndBackBufferAsync()
    {
        var path = _options.ProfileEndBackBufferPath!;
        long? scoringEndFrame = null;
        try
        {
            scoringEndFrame = _worldView.Profiler_FrameIndex;
            if (_profileEndCapturePose is not { } benchmarkPose ||
                _profileEndCaptureViewport is not { } benchmarkViewport)
            {
                throw new InvalidOperationException("The benchmark camera/viewport was not retained.");
            }

            var currentPose = _worldView.Profiler_CameraPose;
            var requestedRadius = _worldView.Profiler_RequestedRenderDistance;
            var currentFovDegrees = _worldView.Profiler_CameraFovDegrees;
            var currentViewport = _worldView.Profiler_ViewportPixelSize;
            var currentCensus = _worldView.Profiler_CaptureSceneCensus;
            if (!ProfileEndCaptureStateGuard.TryValidate(
                    benchmarkPose,
                    currentPose,
                    _profileEndCaptureFovDegrees,
                    currentFovDegrees,
                    benchmarkViewport,
                    currentViewport,
                    currentCensus,
                    out var validationError,
                    allowAdaptiveReduction: _options.AdaptiveRenderDistance))
            {
                throw new InvalidOperationException(
                    $"Profile end back-buffer duration-boundary validation failed: {validationError}.");
            }

            // The duration boundary closes the scored window before any further live frame presents, so the frame
            // read back and its neighbours add no scored rows. Then stop the 16 ms camera owner and re-assert the
            // retained pose and FOV as the end capture does, but keep the view visible: this reads a LIVE frame.
            if (_options.AdaptiveRenderDistance)
            {
                benchmarkPose = benchmarkPose with { RenderDistance = currentPose.RenderDistance };
            }
            _worldView.Profiler_SetAdaptiveRenderDistance(false);
            _worldView.Profiler_PauseProfileWindow();
            _scenario?.Dispose();
            _scenario = null;
            _worldView.Profiler_ClearInputState();
            _worldView.Profiler_SetCameraPose(benchmarkPose);
            _worldView.Profiler_SetCameraFov(_profileEndCaptureFovDegrees);
            var capturePose = _worldView.Profiler_CameraPose;

            var readback = _worldView.Profiler_ReadBackNextPresentedFrameAsync(_options.ProfileEndBackBufferClockSeconds);
            _profileEndReadbackTask = readback;
            var finished = await Task.WhenAny(readback, Task.Delay(ProfileEndBackBufferTimeout, _shutdownCancellation.Token));
            if (!ReferenceEquals(finished, readback))
            {
                _worldView.Profiler_CancelBackBufferReadback();
                _shutdownCancellation.Token.ThrowIfCancellationRequested();
                throw new TimeoutException(string.Format(
                    CultureInfo.InvariantCulture,
                    "No live frame presented within {0:0} s of the back-buffer request.",
                    ProfileEndBackBufferTimeout.TotalSeconds));
            }

            var frame = await readback;
            if (frame.Width != benchmarkViewport.Width || frame.Height != benchmarkViewport.Height)
            {
                throw new InvalidOperationException(string.Format(
                    CultureInfo.InvariantCulture,
                    "The live frame read back is {0}x{1}; the scored viewport was {2}x{3}.",
                    frame.Width,
                    frame.Height,
                    benchmarkViewport.Width,
                    benchmarkViewport.Height));
            }

            // Two hashes: the raw back buffer (alpha as the frame wrote it; the swap chain ignores alpha) and the
            // display image with alpha forced opaque, the convention every capture-image pixelSha256 follows.
            var rawPixelSha256 = CaptureImageFingerprint.Compute(frame.Bgra);
            ForceOpaqueAlpha(frame.Bgra);
            var artifact = ProfileEndCaptureArtifactWriter.Save(path, frame.Bgra, frame.Width, frame.Height);

            var fields = RendererProfilerTrace.CameraPoseFields(capturePose);
            fields["success"] = true;
            fields["source"] = "swap-chain-back-buffer";
            fields["requestedRenderDistanceCells"] = requestedRadius / _worldView.Profiler_CellWorldSize;
            fields["effectiveRenderDistanceCells"] = capturePose.RenderDistance / _worldView.Profiler_CellWorldSize;
            fields["adaptiveRenderDistance"] = _options.AdaptiveRenderDistance;
            fields["path"] = artifact.Path;
            fields["pixelWidth"] = artifact.PixelWidth;
            fields["pixelHeight"] = artifact.PixelHeight;
            fields["pixelFormat"] = "BGRA8";
            fields["pixelByteCount"] = artifact.PixelByteCount;
            fields["pixelSha256"] = artifact.PixelSha256;
            fields["pngSha256"] = artifact.PngSha256;
            fields["rawPixelSha256"] = rawPixelSha256;
            fields["alphaForcedOpaque"] = true;
            fields["frame"] = frame.FrameNumber;
            fields["fenceValue"] = frame.FenceValue;
            fields["scoringEndFrame"] = scoringEndFrame;
            fields["animationClockPinned"] = _options.ProfileEndBackBufferClockSeconds is not null;
            fields["cameraFovDegrees"] = _profileEndCaptureFovDegrees;
            fields["durationSeconds"] = _options.DurationSeconds;
            fields["worldspace"] = _worldView.Profiler_SelectedWorldspaceEditorId;
            if (frame.Annotations is { } annotations)
            {
                foreach (var (key, value) in annotations)
                {
                    fields.TryAdd(key, value);
                }
            }

            RendererProfilerTrace.Event("profile-end-backbuffer", fields);

            var message = string.Format(
                CultureInfo.InvariantCulture,
                "[ProfileEndBackBuffer] saved {0} ({1}x{2}) frame={3} pixelSha256={4} rawPixelSha256={5} pngSha256={6}",
                artifact.Path,
                artifact.PixelWidth,
                artifact.PixelHeight,
                frame.FrameNumber,
                artifact.PixelSha256,
                rawPixelSha256,
                artifact.PngSha256);
            Log.Info(message);
            Console.WriteLine(message);
            return 0;
        }
        catch (Exception ex)
        {
            // Same isolated diagnostics as the end capture: a broken log or trace sink must not escape this Task.
            try
            {
                Log.Error("Profile end back-buffer readback failed: {0}", ex);
            }
            catch (Exception diagnosticException)
            {
                TryWriteTimedExitFailure("profile-end-backbuffer log failure", diagnosticException);
            }

            TryWriteTimedExitFailure("profile end back-buffer readback failed", ex);
            try
            {
                RendererProfilerTrace.Event("profile-end-backbuffer", new Dictionary<string, object?>
                {
                    ["success"] = false,
                    ["phase"] = "duration-boundary-or-readback",
                    ["path"] = path,
                    ["scoringEndFrame"] = scoringEndFrame,
                    ["errorType"] = ex.GetType().FullName,
                    ["error"] = ex.Message
                });
            }
            catch (Exception diagnosticException)
            {
                TryWriteTimedExitFailure("profile-end-backbuffer failure-trace failure", diagnosticException);
            }

            return 1;
        }
    }

    /// <summary>Sets every pixel's alpha to 255 in a tightly packed BGRA buffer (the display-image convention).</summary>
    private static void ForceOpaqueAlpha(byte[] bgra)
    {
        for (var i = 3; i < bgra.Length; i += 4)
        {
            bgra[i] = 255;
        }
    }

    private async void OnTimedExitTimerTick(DispatcherQueueTimer sender, object args)
    {
        if (_exiting || _timedExitCompletionStarted)
        {
            return;
        }

        _timedExitCompletionStarted = true;
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _timedCompletionTask = completion.Task;
        await CompleteTimedExitAsync(sender, completion);
    }

    private async Task CompleteTimedExitAsync(DispatcherQueueTimer sender, TaskCompletionSource completion)
    {
        var seconds = _options.DurationSeconds!.Value;
        // Keep this text byte-for-byte identical to the historical timed-exit reason. Existing
        // profile consumers key shutdown lifecycle validation on it; the capture is an awaited
        // epilogue to the scored window, not a new completion mode.
        var reason = string.Format(
            CultureInfo.InvariantCulture,
            "BethesdaRendererProfiler: duration elapsed ({0}s); exiting.",
            seconds);
        var exitCode = 0;
        try
        {
            sender.Stop();
            _timedExitTimer = null;
            // The live-frame epilogue runs first: the end capture collapses the view, after which no live frame
            // presents. Either failure fails the run; the end capture still runs after a failed readback.
            var backBufferExitCode = 0;
            if (_options.ProfileEndBackBufferPath is not null)
            {
                backBufferExitCode = await CaptureProfileEndBackBufferAsync();
            }

            if (!_exiting && _options.ProfileEndCapturePath is not null)
            {
                _scenario?.Dispose();
                _scenario = null;
                await _worldView.Profiler_StopRenderingAsync();
                if (!_exiting)
                {
                    exitCode = await CaptureProfileEndFrameAsync();
                }
            }

            exitCode = Math.Max(exitCode, backBufferExitCode);
        }
        catch (Exception ex)
        {
            // The timer handler retains this epilogue task before starting it. Contain
            // diagnostics and capture failures so every path completes that owner and requests close.
            exitCode = 1;
            TryWriteTimedExitFailure("unexpected timed-exit completion failure", ex);
            TryTraceTimedExitFailure("unexpected timed-exit completion failure", ex);
        }
        finally
        {
            completion.TrySetResult();
            ExitProfilerAfterTimedBoundary(reason, exitCode);
        }
    }

    private async Task<int> CaptureProfileEndFrameAsync()
    {
        var path = _options.ProfileEndCapturePath!;
        long? scoringEndFrame = null;
        try
        {
            scoringEndFrame = _worldView.Profiler_FrameIndex;
            if (!_worldView.CanRenderProjectionExport)
            {
                throw new InvalidOperationException("D3D12 scene capture is unavailable.");
            }

            if (_profileEndCapturePose is not { } benchmarkPose ||
                _profileEndCaptureViewport is not { } benchmarkViewport)
            {
                throw new InvalidOperationException("The benchmark camera/viewport was not retained.");
            }

            if (_options.CaptureAnimationTimeSeconds is not { } animationClockSeconds)
            {
                throw new InvalidOperationException("The profile end-capture animation clock was not pinned.");
            }

            // Inspect the live state BEFORE disposing automation, reasserting the retained values,
            // collapsing the view, or entering the offscreen renderer. Restoring first would erase
            // evidence that the scored window drifted and let mismatched A/B runs emit plausible PNGs.
            var currentPose = _worldView.Profiler_CameraPose;
            var currentFovDegrees = _worldView.Profiler_CameraFovDegrees;
            var currentViewport = _worldView.Profiler_ViewportPixelSize;
            var currentCensus = _worldView.Profiler_CaptureSceneCensus;
            if (!ProfileEndCaptureStateGuard.TryValidate(
                    benchmarkPose,
                    currentPose,
                    _profileEndCaptureFovDegrees,
                    currentFovDegrees,
                    benchmarkViewport,
                    currentViewport,
                    currentCensus,
                    out var validationError))
            {
                throw new InvalidOperationException(
                    $"Profile end-capture duration-boundary validation failed: {validationError}.");
            }

            // The duration boundary is the scoring boundary. Stop the 16-ms camera owner before the
            // first await, then reassert the exact pose/FOV retained at scoring start. Collapsing the
            // live control prevents any additional scored Present while the offscreen capture owns the
            // shared command recorder; Profiler_CaptureSceneAsync also drains the GPU before recording.
            _scenario?.Dispose();
            _scenario = null;
            _worldView.Profiler_ClearInputState();
            _worldView.Profiler_SetCameraPose(benchmarkPose);
            _worldView.Profiler_SetCameraFov(_profileEndCaptureFovDegrees);
            var capturePose = _worldView.Profiler_CameraPose;
            _worldView.Visibility = Visibility.Collapsed;

            var bgra = await _worldView.Profiler_CaptureSceneAsync(
                benchmarkViewport.Width,
                benchmarkViewport.Height,
                animationClockSeconds);
            if (bgra is null)
            {
                throw new InvalidOperationException("Renderer returned no pixels.");
            }

            var artifact = ProfileEndCaptureArtifactWriter.Save(
                path,
                bgra,
                benchmarkViewport.Width,
                benchmarkViewport.Height);

            var fields = RendererProfilerTrace.CameraPoseFields(capturePose);
            fields["success"] = true;
            fields["path"] = artifact.Path;
            fields["pixelWidth"] = artifact.PixelWidth;
            fields["pixelHeight"] = artifact.PixelHeight;
            fields["pixelFormat"] = "BGRA8";
            fields["pixelByteCount"] = artifact.PixelByteCount;
            fields["pixelSha256"] = artifact.PixelSha256;
            fields["pngSha256"] = artifact.PngSha256;
            fields["animationClockPinned"] = true;
            fields["animationClockSeconds"] = animationClockSeconds;
            fields["cameraFovDegrees"] = _profileEndCaptureFovDegrees;
            fields["durationSeconds"] = _options.DurationSeconds;
            fields["scoringEndFrame"] = scoringEndFrame;
            fields["worldspace"] = _worldView.Profiler_SelectedWorldspaceEditorId;
            RendererProfilerTrace.Event("profile-end-capture", fields);

            var message = string.Format(
                CultureInfo.InvariantCulture,
                "[ProfileEndCapture] saved {0} ({1}x{2}) pixelSha256={3} pngSha256={4}",
                artifact.Path,
                artifact.PixelWidth,
                artifact.PixelHeight,
                artifact.PixelSha256,
                artifact.PngSha256);
            Log.Info(message);
            Console.WriteLine(message);
            return 0;
        }
        catch (Exception ex)
        {
            // Diagnostics are deliberately isolated from one another. A broken log file or trace
            // sink must not escape this Task and strand an async-void timer callback before shutdown.
            try
            {
                Log.Error("Profile end capture failed: {0}", ex);
            }
            catch (Exception diagnosticException)
            {
                TryWriteTimedExitFailure("profile-end-capture log failure", diagnosticException);
            }

            TryWriteTimedExitFailure("profile end capture failed", ex);
            try
            {
                RendererProfilerTrace.Event("profile-end-capture", new Dictionary<string, object?>
                {
                    ["success"] = false,
                    ["phase"] = "duration-boundary-or-capture",
                    ["path"] = path,
                    ["scoringEndFrame"] = scoringEndFrame,
                    ["errorType"] = ex.GetType().FullName,
                    ["error"] = ex.Message
                });
            }
            catch (Exception diagnosticException)
            {
                TryWriteTimedExitFailure("profile-end-capture failure-trace failure", diagnosticException);
            }

            return 1;
        }
    }

    /// <summary>Requests the same awaited shutdown for a completed timed epilogue, preserving its historical reason.</summary>
    private void ExitProfilerAfterTimedBoundary(string reason, int exitCode) => ExitProfiler(reason, exitCode);

    /// <summary>Records cleanup failure while WindowLifetime retains unresolved native owners for a later retry.</summary>
    private void ReportShutdownFailure(Exception exception)
    {
        _exitCode = 1;
        Environment.ExitCode = 1;
        TryWriteTimedExitFailure("profiler shutdown failure", exception);
        TryTraceTimedExitFailure("profiler shutdown failure", exception);
    }

    /// <summary>Closes diagnostics only after native owner retirement and window closure have both completed.</summary>
    private void CompleteProfilerExit()
    {
        if (_completionReported)
        {
            return;
        }
        _completionReported = true;
        Attempt("trace-close failure", () => CloseProfilerTrace(_exitReason));
        Attempt("log-close failure", Log.CloseLogFile);
        Attempt("completion-console failure", () => Console.WriteLine(
            $"[BethesdaRendererProfiler] Complete (exit code {_exitCode}). Profile log: {_options.ProfileOutputPath}"));
        Environment.ExitCode = _exitCode;
        Attempt("application shutdown failure", () => Application.Current.Exit());
        Environment.ExitCode = _exitCode;

        void Attempt(string operation, Action action)
        {
            try { action(); }
            catch (Exception exception)
            {
                _exitCode = 1;
                TryWriteTimedExitFailure(operation, exception);
            }
        }
    }

    private static void TryWriteTimedExitFailure(string operation, Exception exception)
    {
        try
        {
            Console.Error.WriteLine(
                $"[ProfileEndCapture] FAILED: {operation}: {exception.GetType().Name}: {exception.Message}");
        }
        catch
        {
            // Console diagnostics are best effort; the caller still sets a non-zero exit code.
        }
    }

    private static void TryTraceTimedExitFailure(string operation, Exception exception)
    {
        try
        {
            RendererProfilerTrace.Event("timed-exit-failure", new Dictionary<string, object?>
            {
                ["operation"] = operation,
                ["errorType"] = exception.GetType().FullName,
                ["error"] = exception.Message
            });
        }
        catch
        {
            // The trace may itself be the failing component or already be closed. Console and the
            // non-zero process code remain independent fallbacks.
        }
    }

    /// <summary>Requests closure without awaiting it from work that the shutdown owner itself must drain.</summary>
    private void ExitProfiler(string message, int exitCode = 0)
    {
        if (_exiting || _disposed)
        {
            return;
        }
        _exiting = true;
        _exitReason = message;
        _exitCode = exitCode;
        Environment.ExitCode = exitCode;
        try { SetStatus(message); }
        catch (Exception exception) { ReportShutdownFailure(exception); }
        try { Log.Info(message); }
        catch (Exception exception) { ReportShutdownFailure(exception); }
        _ = _lifetime.CloseAsync();
    }

    private void CloseProfilerTrace(string reason)
    {
        if (_traceClosed)
        {
            return;
        }

        _traceClosed = true;
        try
        {
            // Renderer design v3, R0 instrument 4: the shader permutations this launch drew with.
            var shaderKeys = GpuShaderCompiler12.KeysInUse();
            RendererProfilerTrace.Event("shader-keys", new Dictionary<string, object?>
            {
                ["count"] = shaderKeys.Length,
                ["shippedPackHits"] = GpuShaderCompiler12.PrecompiledHitCount,
                ["sourceCompiles"] = GpuShaderCompiler12.CompileCount,
                ["missingFromShippedPack"] = GpuShaderCompiler12.MissingShippedKeyCount,
                ["keys"] = shaderKeys
            });
            RendererProfilerTrace.Event("shutdown", new Dictionary<string, object?>
            {
                ["reason"] = reason,
                ["profileOutput"] = _options.ProfileOutputPath,
                ["profileJsonl"] = _options.ProfileJsonlOutputPath
            });
        }
        finally
        {
            // A failed final Event must not leave the underlying trace stream open during shutdown.
            RendererProfilerTrace.Close();
        }
    }

    private void SetStatus(string message)
    {
        _statusText.Text = message;
    }
}
