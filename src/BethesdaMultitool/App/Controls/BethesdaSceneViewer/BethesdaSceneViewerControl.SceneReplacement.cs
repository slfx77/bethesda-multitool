using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

namespace BethesdaMultitool;

public sealed partial class BethesdaSceneViewerControl
{
    private readonly List<BethesdaSceneReplacement> _sceneReplacementRetirements = [];
    private SceneReplacement? _sceneReplacement;
    private int _sceneReplacementMutationDepth;
    private bool _publishingSceneReplacement;
    private bool _retiringSceneReplacementSessions;
    private bool _sceneReplacementRestored;

    private bool SceneReplacementOperationActive => _sceneReplacementMutationDepth != 0 ||
        (_renderingFrame && !_retiringSceneReplacementSessions);

    /// <summary>Owns a candidate while retaining the exact accepted camera, evaluator and GPU session.</summary>
    /// <remarks>Precondition failures leave candidate ownership with the caller. After admission,
    /// initialization and rendering failures are returned through the handle, never by throwing.</remarks>
    internal SceneReplacement BeginSceneReplacement(
        BethesdaViewerScene scene, IBethesdaSceneViewerRenderSession12 candidateSession)
    {
        VerifyUiThread();
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(candidateSession);
        if (_sceneReplacement is not null || SceneReplacementOperationActive ||
            _scene is null || _renderSession is null || !_sessionInitialized || !_hasPresentedFrame ||
            _renderState != BethesdaSceneViewerRenderState.Ready || _hostFaultMessage is not null ||
            _graphicsLease is not { Context.IsDeviceTerminal: false } ||
            ReferenceEquals(_renderSession, candidateSession) || ReferenceEquals(_scene, scene))
        {
            throw new InvalidOperationException("A scene replacement requires an available, presented native scene and a new session.");
        }

        var replacement = new SceneReplacement(this, scene, candidateSession);
        _sceneReplacement = replacement;
        _sceneReplacementMutationDepth++;
        _publishingSceneReplacement = true;
        try
        {
            _renderSession.StateChanged -= OnRenderSessionStateChanged;
            _renderSession = candidateSession;
            _renderSession.StateChanged += OnRenderSessionStateChanged;
            _sessionInitialized = false;
            _camera = new BethesdaSceneViewerCamera();
            _speechAttachment = null;
            _hostFaultMessage = null;
            ResetPointerGesture();
            SetScene(scene);
            if (!replacement.Lifetime.RollbackRequested)
            {
                InitializeRenderSession();
                if (!replacement.Lifetime.RollbackRequested && ReferenceEquals(_sceneReplacement, replacement))
                {
                    FrameScene();
                }
            }
        }
        catch (Exception error)
        {
            if (CanRecoverSceneReplacement())
            {
                replacement.Lifetime.Reject(error.Message);
            }
            else
            {
                replacement.Lifetime.Abandon(error.Message);
                _sceneReplacement = null;
                _hostFaultMessage = error.Message;
                _renderState = BethesdaSceneViewerRenderState.Faulted;
            }
        }
        finally
        {
            _publishingSceneReplacement = false;
            _sceneReplacementMutationDepth--;
        }

        // Do not let a WinUI notification after ownership transfer make the caller dispose the
        // candidate a second time. The handle remains the only authority for admission outcome.
        try
        {
            if (replacement.Lifetime.IsSettled)
            {
                RetainSceneReplacementRetirement(replacement.Lifetime);
            }
            AdvanceSceneReplacement();
            SynchronizeRenderState();
            InvalidateViewport();
        }
        catch (Exception error)
        {
            replacement.Lifetime.Reject(error.Message);
        }

        return replacement;
    }

    private bool TryRejectSceneReplacement(string message, Exception? error = null)
    {
        if (_sceneReplacement is not { } replacement || !CanRecoverSceneReplacement())
        {
            return false;
        }

        var diagnostic = error is null ? message : $"{message} {error.Message}";
        replacement.Lifetime.Reject(diagnostic);
        ReportSceneReplacementDiagnostic("replacement refused", diagnostic);
        return true;
    }

    private bool CanRecoverSceneReplacement()
    {
        try
        {
            return _graphicsLease is { } lease && !lease.Context.IsDeviceTerminal &&
                !lease.Context.Gpu.Device.DeviceRemovedReason.Failure;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void AbandonSceneReplacement(string message)
    {
        if (_sceneReplacement is not { } replacement)
        {
            return;
        }

        _sceneReplacement = null;
        replacement.Lifetime.Abandon(message);
        RetainSceneReplacementRetirement(replacement.Lifetime);
    }

    private void AdvanceSceneReplacement()
    {
        if (_sceneReplacement is { } replacement)
        {
            replacement.Lifetime.Advance();
            if (replacement.Lifetime.IsSettled)
            {
                RetainSceneReplacementRetirement(replacement.Lifetime);
            }
        }

        if (_sceneReplacementRestored)
        {
            _sceneReplacementRestored = false;
            ResetPresentedFrameGate();
            SynchronizeAnimationControls();
            InvalidateViewport();
        }
    }

    private void RetainSceneReplacementRetirement(BethesdaSceneReplacement lifetime)
    {
        if (!lifetime.HasPendingRetirement)
        {
            _sceneReplacementRetirements.Remove(lifetime);
            return;
        }
        if (_sceneReplacementRetirements.Contains(lifetime))
        {
            return;
        }

        _sceneReplacementRetirements.Add(lifetime);
        if (lifetime.RetirementFailure is { } error)
        {
            ReportSceneReplacementDiagnostic("replaced session remains owned for cleanup retry", error.Message);
        }
    }

    private static void ReportSceneReplacementDiagnostic(string operation, string message)
    {
        try
        {
            Log.Warn("BethesdaSceneViewer: {0}: {1}", operation, message);
        }
#pragma warning disable RCS1075 // Diagnostic sinks cannot invalidate an already-transferred native session.
        catch (Exception)
        {
            // A diagnostic sink must not change an already-transferred session's ownership.
        }
#pragma warning restore RCS1075
    }

    private void DisposeSceneReplacementSessions()
    {
        // Shared calls the adapter only after its current operation and GPU retirement proof.
        // Its cleanup scope itself counts as an operation, so permit retirement at this boundary.
        _retiringSceneReplacementSessions = true;
        try
        {
            AbandonSceneReplacement("The native viewer was closed.");
            var session = _renderSession;
            if (session is not null)
            {
                session.StateChanged -= OnRenderSessionStateChanged;
                session.Dispose();
                _renderSession = null;
                _sessionInitialized = false;
            }

            List<Exception>? failures = null;
            for (var index = _sceneReplacementRetirements.Count - 1; index >= 0; index--)
            {
                var lifetime = _sceneReplacementRetirements[index];
                lifetime.Advance();
                if (lifetime.HasPendingRetirement)
                {
                    (failures ??= []).Add(lifetime.RetirementFailure ??
                        new InvalidOperationException("A replaced native session is still in use."));
                }
                else
                {
                    _sceneReplacementRetirements.RemoveAt(index);
                }
            }

            if (failures is not null)
            {
                throw new AggregateException("Replaced native sessions could not be retired.", failures);
            }
        }
        finally
        {
            _retiringSceneReplacementSessions = false;
        }
    }

    /// <summary>Identity-bound native admission; callers retain source authority until commit.</summary>
    internal sealed class SceneReplacement
    {
        private readonly BethesdaSceneViewerControl _owner;
        private readonly BethesdaViewerScene _scene;
        private readonly IBethesdaSceneViewerRenderSession12 _candidate;

        internal SceneReplacement(BethesdaSceneViewerControl owner, BethesdaViewerScene scene,
            IBethesdaSceneViewerRenderSession12 candidate)
        {
            _owner = owner;
            _scene = scene;
            _candidate = candidate;
            var previousSession = owner._renderSession!;
            var previousScene = owner._scene;
            var previousCamera = owner._camera;
            var previousSpeech = owner._speechAttachment;
            var previousAnimationStatus = owner._animationLoadStatus;
            var previousStatus = owner._renderStatusMessage;
            Lifetime = new BethesdaSceneReplacement(previousSession, candidate,
                () => owner.SceneReplacementOperationActive, () =>
                {
                    if (!ReferenceEquals(owner._sceneReplacement, this))
                    {
                        throw new InvalidOperationException("A retired replacement cannot restore a previous scene.");
                    }

                    candidate.StateChanged -= owner.OnRenderSessionStateChanged;
                    owner._renderSession = previousSession;
                    previousSession.StateChanged += owner.OnRenderSessionStateChanged;
                    owner._scene = previousScene;
                    owner._camera = previousCamera;
                    owner._speechAttachment = previousSpeech;
                    owner._animationLoadStatus = previousAnimationStatus;
                    owner._sessionInitialized = true;
                    owner._hostFaultMessage = null;
                    owner._renderState = BethesdaSceneViewerRenderState.Ready;
                    owner._renderStatusMessage = previousStatus;
                    owner._sceneReplacement = null;
                    owner._sceneReplacementRestored = true;
                });
        }

        internal BethesdaSceneReplacement Lifetime { get; }
        internal Task<BethesdaSceneReplacementOutcome> Completion => Lifetime.Completion;

        internal bool TryCommit()
        {
            _owner.VerifyUiThread();
            if (_owner._disposed || !ReferenceEquals(_owner._sceneReplacement, this) ||
                !ReferenceEquals(_owner._scene, _scene) || !ReferenceEquals(_owner._renderSession, _candidate) ||
                _owner._renderState != BethesdaSceneViewerRenderState.Ready || !_owner._hasPresentedFrame ||
                !_owner.CanRecoverSceneReplacement() ||
                !Lifetime.TryCommit())
            {
                return false;
            }

            _owner._sceneReplacement = null;
            _owner.RetainSceneReplacementRetirement(Lifetime);
            _owner._lastNotifiedRenderState = null;
            _owner._lastNotifiedRenderStatusMessage = null;
            // Publish outside the caller's adjacent native/options commits. A readiness handler
            // may change the source; it must not interleave those two authority decisions.
            try
            {
                _owner.DispatcherQueue.TryEnqueue(() =>
                {
                    if (!_owner._disposed && ReferenceEquals(_owner._scene, _scene) &&
                        ReferenceEquals(_owner._renderSession, _candidate))
                    {
                        _owner.SynchronizeRenderState();
                    }
                });
            }
            catch (Exception error)
            {
                ReportSceneReplacementDiagnostic("accepted scene notification could not be queued", error.Message);
            }
            return true;
        }

        internal Task RollbackAsync()
        {
            _owner.VerifyUiThread();
            var completion = Lifetime.RollbackAsync();
            if (Lifetime.IsSettled)
            {
                _owner.RetainSceneReplacementRetirement(Lifetime);
            }
            _owner.AdvanceSceneReplacement();
            if (!_owner._disposed)
            {
                _owner.SynchronizeRenderState();
                _owner.InvalidateViewport();
            }

            return completion;
        }
    }
}
