using System.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Microsoft.UI.Xaml;
using Vortice.Direct3D12;
using Vortice.Mathematics;

namespace BethesdaMultitool;

public sealed partial class BethesdaSceneViewerControl
{
    /// <summary>Reattaches existing input handlers while the shared host mounts its surface.</summary>
    /// <param name="sender">Current control or exact subscribed backend.</param>
    /// <param name="e">Native event notification.</param>
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_disposed || _inputEventsAttached) { return; }
        _inputEventsAttached = true;
        SubscribePanelEvents();
        Viewport.Refresh();
        // Remount must reread current backend readiness after any old surface-generation callback
        // was retired during unload. This preserves the donor's existing remount synchronization.
        SynchronizeRenderState();
        SynchronizeAnimationControls();
    }

    /// <summary>Detaches input handlers while the shared host releases only the surface.</summary>
    /// <param name="sender">Current control or exact subscribed backend.</param>
    /// <param name="e">Native event notification.</param>
    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (!_inputEventsAttached) { return; }
        _inputEventsAttached = false;
        UnsubscribePanelEvents();
        ResetPointerGesture();
    }

    /// <summary>Attaches camera gestures to the shared panel and keyboard gestures to its focusable viewport.</summary>
    private void SubscribePanelEvents()
    {
        RenderPanel.PointerPressed += OnRenderPanelPointerPressed;
        RenderPanel.PointerMoved += OnRenderPanelPointerMoved;
        RenderPanel.PointerReleased += OnRenderPanelPointerReleased;
        RenderPanel.PointerCaptureLost += OnRenderPanelPointerCaptureLost;
        RenderPanel.PointerWheelChanged += OnRenderPanelPointerWheelChanged;
        Viewport.KeyDown += OnRenderPanelKeyDown;
        RenderPanel.DoubleTapped += OnRenderPanelDoubleTapped;
        ViewerBackdropState.Changed += OnViewerBackdropChanged;
        if (MainWindow.Instance is { } window) window.DisplayLanguage.Changed += OnPlaybackLanguageChanged;
    }

    /// <summary>Detaches the same gesture handlers before unmount or final disposal.</summary>
    private void UnsubscribePanelEvents()
    {
        RenderPanel.PointerPressed -= OnRenderPanelPointerPressed;
        RenderPanel.PointerMoved -= OnRenderPanelPointerMoved;
        RenderPanel.PointerReleased -= OnRenderPanelPointerReleased;
        RenderPanel.PointerCaptureLost -= OnRenderPanelPointerCaptureLost;
        RenderPanel.PointerWheelChanged -= OnRenderPanelPointerWheelChanged;
        Viewport.KeyDown -= OnRenderPanelKeyDown;
        RenderPanel.DoubleTapped -= OnRenderPanelDoubleTapped;
        ViewerBackdropState.Changed -= OnViewerBackdropChanged;
        if (MainWindow.Instance is { } window) window.DisplayLanguage.Changed -= OnPlaybackLanguageChanged;
    }

    private void OnPlaybackLanguageChanged(object? sender, EventArgs e) => SynchronizeAnimationControls();

    /// <summary>Draws one more frame after the Viewer background changed (raised on the UI thread).</summary>
    /// <param name="sender">The state.</param>
    /// <param name="e">Nothing.</param>
    private void OnViewerBackdropChanged(object? sender, EventArgs e)
    {
        if (!_disposed)
        {
            InvalidateViewport();
        }
    }

    private void InitializeRenderSession()
    {
        if (_sessionInitialized || _renderSession is null || _graphicsLease is null)
        {
            return;
        }

        try
        {
            _renderSession.Initialize(_graphicsLease.Context);
            _sessionInitialized = true;
            _renderSession.SetScene(_scene);
            FrameDialogueIfAvailable();
            ApplyPendingSpeechAttachment();
        }
        catch (Exception ex)
        {
            if (!TryRejectSceneReplacement("The native Bethesda render session failed to initialize.", ex))
            {
                SetFaulted("The native Bethesda render session failed to initialize.", ex);
            }
        }
    }

    /// <summary>Rejects stale backend notifications before dispatching current native readiness.</summary>
    /// <param name="sender">Current control or exact subscribed backend.</param>
    /// <param name="e">Native event notification.</param>
    private void OnRenderSessionStateChanged(object? sender, EventArgs e)
    {
        if (_disposed || !ReferenceEquals(sender, _renderSession)) { return; }
        if (!DispatcherQueue.HasThreadAccess)
        {
            var generation = Viewport.Session?.Generation;
            _ = DispatcherQueue.TryEnqueue(() =>
            {
                if (!_disposed && ReferenceEquals(sender, _renderSession) && generation == Viewport.Session?.Generation)
                {
                    OnRenderSessionStateChanged(sender, e);
                }
            });
            return;
        }

        // A session may finish streaming (or fault) synchronously inside Render. Defer teardown or
        // promotion until the open command list has been submitted/aborted; releasing its surface in
        // the middle of recording would invalidate the target still referenced by that list.
        if (_renderingFrame)
        {
            return;
        }

        SynchronizeRenderState();
        if (_renderState == BethesdaSceneViewerRenderState.Ready && _scene is not null)
        {
            InvalidateViewport();
        }
    }

    private void SynchronizeRenderState()
    {
        AdvanceSceneReplacement();
        if (_hostFaultMessage is not null)
        {
            PublishRenderState(BethesdaSceneViewerRenderState.Faulted, _hostFaultMessage);
            return;
        }

        BethesdaSceneViewerRenderState state;
        string? message;
        try
        {
            state = _renderSession is not null && _sessionInitialized
                ? _renderSession.State
                : BethesdaSceneViewerRenderState.Initializing;
            message = _sessionInitialized ? _renderSession?.StatusMessage : null;
        }
        catch (Exception ex)
        {
            if (!TryRejectSceneReplacement("The native Bethesda render session failed while reporting its state.", ex))
            {
                SetFaulted("The native Bethesda render session failed while reporting its state.", ex);
            }
            else if (!SceneReplacementOperationActive)
            {
                AdvanceSceneReplacement();
                SynchronizeRenderState();
            }
            return;
        }

        if (string.IsNullOrWhiteSpace(message))
        {
            message = state switch
            {
                BethesdaSceneViewerRenderState.Initializing =>
                    _renderSession is null
                        ? "Waiting for the native Bethesda renderer session."
                        : "Preparing native Bethesda renderer…",
                BethesdaSceneViewerRenderState.Faulted => "The native Bethesda renderer is unavailable.",
                _ => null
            };
        }

        if (state == BethesdaSceneViewerRenderState.Faulted && _sceneReplacement is not null)
        {
            if (!TryRejectSceneReplacement(message!))
            {
                SetFaulted(message!);
            }
            else if (!SceneReplacementOperationActive)
            {
                AdvanceSceneReplacement();
                SynchronizeRenderState();
            }
            return;
        }

        PublishRenderState(state, message);
    }

    private void PublishRenderState(BethesdaSceneViewerRenderState state, string? message)
    {
        var changed = _renderState != state || !string.Equals(_renderStatusMessage, message, StringComparison.Ordinal);
        _renderState = state;
        _renderStatusMessage = message;
        ApplyRenderStateVisuals();
        if (changed)
        {
            SynchronizeAnimationControls();
        }

        if (state != BethesdaSceneViewerRenderState.Ready || _scene is null)
        {
            CancelPendingCapture(
                "The native Bethesda scene stopped being ready before capture could run.");
        }

        // A non-null scene commonly moves Ready -> Initializing -> Ready while the session replaces
        // its GPU graph. Keep the already-bound SwapChainPanel surface across that transient state:
        // no frames are recorded while the loop is detached, and destroying/recreating a composition
        // swap chain for every mesh/NPC selection is both unnecessary and unsafe on the live 4x-MSAA
        // path. No-scene, terminal fault, unload, and control disposal remain real ownership
        // boundaries and still release the surface.
        if (_scene is null || state == BethesdaSceneViewerRenderState.Faulted)
        {
            ReleasePanelSurface();
        }

        NotifyObservableRenderStateChanged();
        if (changed) { _viewportAdapter?.NotifyStateChanged(); }
    }

    private void NotifyObservableRenderStateChanged()
    {
        if (_sceneReplacement is { } replacement)
        {
            if (_renderState == BethesdaSceneViewerRenderState.Ready && _surface is not null && _hasPresentedFrame)
            {
                replacement.Lifetime.Presented();
            }
            return;
        }

        // Session Ready is intentionally internal before the first CompositionTarget frame so the
        // control can allocate and render without a readiness deadlock. Hosts must not promote the
        // native path until this scene has actually survived its first Present: surface
        // creation alone cannot detect a first-frame shader/state/material failure.
        if (_renderState == BethesdaSceneViewerRenderState.Ready &&
            _scene is not null &&
            (_surface is null || !_hasPresentedFrame))
        {
            return;
        }

        if (_lastNotifiedRenderState == _renderState &&
            string.Equals(
                _lastNotifiedRenderStatusMessage,
                _renderStatusMessage,
                StringComparison.Ordinal))
        {
            return;
        }

        _lastNotifiedRenderState = _renderState;
        _lastNotifiedRenderStatusMessage = _renderStatusMessage;
        RenderStateChanged?.Invoke(
            this,
            new BethesdaSceneViewerRenderStateChangedEventArgs(_renderState, _renderStatusMessage));
    }

    private void ApplyRenderStateVisuals()
    {
        if (StatusPanel is null || StatusText is null) return;

        if (_renderState == BethesdaSceneViewerRenderState.Ready && _scene is not null)
        {
            StatusPanel.Visibility = Visibility.Collapsed;
            return;
        }

        StatusText.Text = _scene is null && _renderState != BethesdaSceneViewerRenderState.Faulted
            ? _emptySceneMessage
            : _renderStatusMessage ?? "Preparing native Bethesda renderer…";
        StatusPanel.Visibility = Visibility.Visible;
    }

    private void SetFaulted(string message, Exception? exception = null)
    {
        _hostFaultMessage = exception is null ? message : $"{message} {exception.Message}";
        AbandonSceneReplacement(_hostFaultMessage);
        if (exception is null)
        {
            Log.Warn("BethesdaSceneViewer: {0}", message);
        }
        else
        {
            Log.Error("BethesdaSceneViewer: {0} {1}", message, exception);
        }

        PublishRenderState(BethesdaSceneViewerRenderState.Faulted, _hostFaultMessage);
    }

    private void TryEnsureSurface()
    {
        try { Viewport.EnsureSurface(); }
        catch (Exception exception) { SetFaulted("The native Bethesda renderer could not create or resize its surface.", exception); }
    }

    private bool IsEffectivelyVisible() => Viewport.IsEffectivelyVisible();

    private void RenderNativeFrame(
        BethesdaSceneViewerGraphicsContext12 graphics,
        GpuSwapChainSurface12 surface,
        IBethesdaSceneViewerRenderSession12 session,
        Core.Formats.Nif.Rendering.Viewer.BethesdaViewerScene scene,
        float deltaSeconds,
        bool presentFrame)
    {
        if (session.RequiresGpuIdleBeforeFrame)
        {
            // Async texture promotion rewrites a stable slot in the shader-visible bindless heap.
            // BeginFrame waits only this ring slot; the other frame can still sample the placeholder
            // descriptor. Drain every earlier direct submission before allowing that rewrite.
            var drainStarted = Stopwatch.GetTimestamp();
            graphics.WaitForGpuIdle();
            var drainMilliseconds = Stopwatch.GetElapsedTime(drainStarted).TotalMilliseconds;
            _streamingGpuIdleDrainCount++;
            _streamingGpuIdleDrainMilliseconds += drainMilliseconds;
            Log.Debug(
                "BethesdaSceneViewer: texture-streaming descriptor drain #{0} completed in {1:F2} ms (cumulative {2:F2} ms).",
                _streamingGpuIdleDrainCount,
                drainMilliseconds,
                _streamingGpuIdleDrainMilliseconds);
        }

        var capture = presentFrame ? TryPrepareCapture(graphics, surface) : null;
        if (_inputTrace is not null) _traceFrameSerial++;
        var submitted = false;
        var unfencedCaptureLifetimeTransferred = false;
        ulong submittedFenceValue = 0;
        Exception? frameException = null;
        try
        {
            using var recording = graphics.BeginFrame();
            var commandList = graphics.Recorder.CommandList;
            var (backBuffer, _) = surface.AcquireBackBufferRtv();
            var sceneRtv = surface.MsaaColorRtv;
            var sceneDsv = surface.DepthStencilView;

            var backdrop = ViewerBackdropState.Effective;
            // The scene's display transform, set every frame (BethesdaViewerDisplayTransformPolicy: the plain clamp
            // for a Fallout 3 or New Vegas actor, GammaAces otherwise). The backdrop follows the canonical transform,
            // not the resolved one, so a FALLOUT_VIEWER_TONEMAP override never changes the backdrop's scene values.
            var canonical = BethesdaViewerDisplayTransformPolicy.Canonical(scene.Game, scene.Purpose);
            surface.TonemapSettings = BethesdaViewerDisplayTransformPolicy.Resolve(scene.Game, scene.Purpose);
            var sceneClear =
                BethesdaViewerPresentationPolicy.ResolveSceneClearColor(scene.Purpose, backdrop, canonical);
            commandList.ClearRenderTargetView(
                sceneRtv,
                new Color4(sceneClear.X, sceneClear.Y, sceneClear.Z, sceneClear.W));
            commandList.ClearDepthStencilView(sceneDsv, ClearFlags.Depth, 0f, 0);
            commandList.OMSetRenderTargets(sceneRtv, sceneDsv);
            commandList.RSSetViewport(new Viewport(0f, 0f, surface.Width, surface.Height, 0f, 1f));
            commandList.RSSetScissorRect((int)surface.Width, (int)surface.Height);
            if (BethesdaViewerPresentationPolicy.TakesViewerBackdrop(scene.Purpose) &&
                ViewerBackdropState.Picture is { } picture)
            {
                try
                {
                    graphics.Backdrop.Draw(
                        commandList,
                        graphics.Recorder.FrameIndex,
                        graphics.RingBuffer,
                        picture,
                        surface.Width,
                        surface.Height,
                        BethesdaViewerPresentationPolicy.InvertsGammaAces(canonical));
                }
                catch (Exception backdropError) when (backdropError is not OutOfMemoryException)
                {
                    // The clear above is already the navy for the image kind; the state drops the picture.
                    ViewerBackdropState.ReportDrawFailure(backdropError);
                }
            }

            BethesdaViewerFrameConstants12.Bind(
                commandList,
                graphics.Recorder.FrameIndex,
                graphics.RingBuffer);

            var traceCameraBeforeFit = capture is not null ? TraceCameraState() : null;
            var camera = _camera.GetFrame(surface.Width / (float)surface.Height);
            var frame = new BethesdaSceneViewerFrame12(
                scene,
                graphics,
                commandList,
                camera,
                graphics.Recorder.FrameIndex,
                deltaSeconds, WireframeToggle.IsChecked == true, surface);
            TraceCaptureFrame(capture, camera, scene, graphics.Recorder.FrameIndex, deltaSeconds, traceCameraBeforeFit);
            session.Render(frame);
            if (capture is not null) TraceCapturePhase(capture, "capture-render-return");

            surface.ResolveTo(graphics.Recorder, backBuffer);
            if (capture is not null)
            {
                capture.RecordCopy(commandList, backBuffer);
                TraceCapturePhase(capture, "capture-copy-recorded");
            }
            else
            {
                GpuSwapChainSurface12.FinishBackBuffer(commandList, backBuffer);
            }

            var submission = recording.Submit(capture);
            if (!submission.Succeeded)
            {
                // EndFrame has already transferred a prepared capture to recorder-owned teardown
                // storage when Execute may have reached the queue but Signal produced no waitable
                // fence. Surface the frame failure without releasing that possibly in-flight buffer.
                unfencedCaptureLifetimeTransferred =
                    capture is not null && submission.CommandListMayHaveReachedQueue;
                if (submission.CommandListMayHaveReachedQueue)
                {
                    // The same list references the surface, depth/MSAA targets, descriptor/ring
                    // allocations, textures, and session geometry—not only the optional readback.
                    // Establish a device-terminal boundary before SetFaulted can release that graph.
                    graphics.TerminalizeDeviceAfterUnfencedSubmission();
                }

                submission.ThrowIfFailed();
            }

            submitted = true;
            submittedFenceValue = submission.FenceValue;
            if (capture is not null) TraceCapturePhase(capture, "capture-queue-submitted", submittedFenceValue);
            // Upload frames still submit and fence their resources. Leave the last visible frame on
            // screen until a whole actor frame has been drawn with its settled materials.
            if (!presentFrame) return;
            surface.Present();
            if (capture is not null) TraceCapturePhase(capture, "capture-present-return", submittedFenceValue);
            if (!_streamingGpuIdleDrainSummaryLogged &&
                _streamingGpuIdleDrainCount > 0 &&
                !session.RequiresGpuIdleBeforeFrame)
            {
                _streamingGpuIdleDrainSummaryLogged = true;
                Log.Info(
                    "BethesdaSceneViewer: texture streaming settled after {0} descriptor-safety drain(s), {1:F2} ms total GPU-idle wait.",
                    _streamingGpuIdleDrainCount,
                    _streamingGpuIdleDrainMilliseconds);
            }
        }
        catch (Exception ex)
        {
            frameException = ex;
            throw;
        }
        finally
        {
            if (capture is not null)
            {
                if (submitted)
                {
                    SubmitCaptureReadback(capture, submittedFenceValue);
                }
                else if (unfencedCaptureLifetimeTransferred)
                {
                    FailUnfencedCaptureRequest(
                        capture,
                        frameException ?? new InvalidOperationException(
                            "The native Bethesda frame reached the GPU queue without a completion fence."));
                }
                else
                {
                    AbandonCaptureRequest(
                        capture,
                        frameException ?? new InvalidOperationException(
                            "The native Bethesda frame was abandoned before capture submission."));
                }
            }
        }
    }

    private void ReleasePanelSurface()
    {
        try { Viewport.ReleaseSurface(); }
        catch (Exception exception)
        {
            Log.Warn("BethesdaSceneViewer: presentation retirement is incomplete: {0}", exception.Message);
        }
    }

    private void ResetPresentedFrameGate()
    {
        Viewport.ResetPresentation();
        // A later successful first Present must be observable even when the state/message tuple is
        // textually identical to the prior surface or prior scene.
        if (_lastNotifiedRenderState == BethesdaSceneViewerRenderState.Ready)
        {
            _lastNotifiedRenderState = null;
            _lastNotifiedRenderStatusMessage = null;
        }
    }

    /// <summary>Retires capture and input before retryable disposal of the shared native owner.</summary>
    private void DisposeControlResources()
    {
        try { CancelCaptureForControlDisposal(); }
        finally
        {
            if (_inputEventsAttached)
            {
                _inputEventsAttached = false;
                UnsubscribePanelEvents();
            }
            ResetPointerGesture();
            Viewport.StateChanged -= OnViewportStateChanged;
            Viewport.FrameCompleted -= OnViewportFrameCompleted;
            Viewport.PresentationSuspended -= OnViewportPresentationSuspended;
            Viewport.SurfaceRetiring -= OnViewportSurfaceRetiring;
            Viewport.Failed -= OnViewportFailed;
            try { Viewport.Dispose(); }
            finally { _scene = null; }
        }
    }
}
