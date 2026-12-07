using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

namespace BethesdaMultitool;

public sealed partial class BethesdaSceneViewerControl
{
    private SpeechAttachment? _speechAttachment;
    private bool dialogueFaceFramed;

    private void FrameDialogueIfAvailable()
    {
        if (UsesDialogueTransport && _scene is { Bounds: { IsFinite: true } bounds } scene &&
            _renderSession is BethesdaViewerRenderSession12 renderer && renderer.DialogueFace(scene) is { } face)
            dialogueFaceFramed = _camera.FrameDialogue(bounds, face, scene.Game);
    }

    /// <summary>Attaches one prepared actor to this exact scene and the caller's current native audio position.</summary>
    /// <remarks>Use the preview dispatcher. The caller retains source owners and returns null after source retirement.</remarks>
    internal void AttachSpeechPlayback(BethesdaViewerScene expectedScene, ActorSpeechPlayback playback,
        IReadOnlyDictionary<int, ActorSpeechGeometryBinding> bindings, Func<TimeSpan?> audioPosition,
        ActorSpeechHeadTarget? headTarget = null, ActorSpeechTransportState? transport = null,
        BethesdaViewerAnimationClip? responseIdle = null, Action<string>? reportIssue = null)
    {
        VerifyUiThread();
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(playback);
        ArgumentNullException.ThrowIfNull(bindings);
        ArgumentNullException.ThrowIfNull(audioPosition);
        if (expectedScene is null || !ReferenceEquals(expectedScene, _scene))
        {
            throw new InvalidOperationException("Speech playback belongs to a different actor scene.");
        }
        if (reportIssue is null) headTarget?.ValidateSource(expectedScene, playback.SourceGeneration);
        var attachment = new SpeechAttachment(expectedScene, playback,
            new Dictionary<int, ActorSpeechGeometryBinding>(bindings), audioPosition, headTarget, transport, responseIdle, reportIssue)
        {
            InitialFramingApplied = _speechAttachment is { InitialFramingApplied: true } current &&
                                    ReferenceEquals(current.Scene, expectedScene)
        };
        PublishAttachment(attachment);
    }

    internal void AttachResponseIdle(BethesdaViewerScene expectedScene, BethesdaViewerAnimationClip responseIdle,
        Func<TimeSpan?> audioPosition, ActorSpeechTransportState transport, Action<string> reportIssue)
    {
        VerifyUiThread();
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!ReferenceEquals(expectedScene, _scene))
            throw new InvalidOperationException("The response gesture belongs to a different actor scene.");
        PublishAttachment(new SpeechAttachment(expectedScene, null, new Dictionary<int, ActorSpeechGeometryBinding>(),
            audioPosition, null, transport, responseIdle, reportIssue));
    }

    private void PublishAttachment(SpeechAttachment attachment)
    {
        if (_sessionInitialized) ApplyAttachment(attachment);
        _speechAttachment = attachment;
        SynchronizeAnimationControls();
        InvalidateViewport();
    }

    /// <summary>Restores facial rest/body pose before the caller retires the original audio/source owners.</summary>
    internal void DetachSpeechPlayback()
    {
        VerifyUiThread();
        _speechAttachment = null;
        if (!_disposed)
        {
            _renderSession?.DetachSpeechPlayback();
            SynchronizeAnimationControls();
            InvalidateViewport();
        }
    }

    /// <summary>Applies the retained scene attachment after native initialization without repeating a successful camera fit.</summary>
    private void ApplyPendingSpeechAttachment()
    {
        if (_speechAttachment is { } attachment && ReferenceEquals(attachment.Scene, _scene))
        {
            ApplyAttachment(attachment);
        }
    }

    private void ApplyAttachment(SpeechAttachment attachment)
    {
        var session = _renderSession!;
        if (attachment.Playback is { } face)
        {
            try
            {
                attachment.HeadTarget?.ValidateSource(attachment.Scene, face.SourceGeneration);
                TryFrameSpeechPortrait(attachment);
                session.AttachSpeechPlayback(attachment.Scene, face, attachment.Bindings, attachment.AudioPosition,
                    attachment.HeadTarget, attachment.Transport, attachment.ResponseIdle);
                return;
            }
            catch (Exception failure) when (attachment.ReportIssue is not null &&
                CanRetainScene(failure, attachment))
            {
                attachment.ReportIssue(failure.Message);
                if (attachment.ResponseIdle is not null)
                {
                    try
                    {
                        session.AttachSpeechPlayback(attachment.Scene, face, attachment.Bindings, attachment.AudioPosition,
                            attachment.HeadTarget, attachment.Transport);
                        return;
                    }
                    catch (Exception faceFailure) when (CanRetainScene(faceFailure, attachment))
                    {
                        attachment.ReportIssue(faceFailure.Message);
                    }
                }
            }
        }
        if (attachment.ResponseIdle is { } idle && attachment.Transport is { } clock)
        {
            try
            {
                session.AttachResponseIdle(attachment.Scene, idle, attachment.AudioPosition, clock);
                return;
            }
            catch (Exception failure) when (attachment.ReportIssue is not null &&
                CanRetainScene(failure, attachment))
            {
                attachment.ReportIssue(failure.Message);
            }
        }
        session.DetachSpeechPlayback();
    }

    private bool CanRetainScene(Exception error, SpeechAttachment attachment) => !_disposed &&
        ReferenceEquals(attachment.Scene, _scene) && error is not ObjectDisposedException &&
        error is InvalidDataException or NotSupportedException or InvalidOperationException or ArgumentException or OverflowException;

    /// <summary>Centers the qualified initial head region while retaining the complete actor and its depth range.</summary>
    /// <param name="attachment">The exact current scene and source-bound speech target, before renderer attachment.</param>
    /// <remarks>A missing or mismatched region retains the full-scene camera and does not mark framing successful.</remarks>
    private void TryFrameSpeechPortrait(SpeechAttachment attachment)
    {
        if (dialogueFaceFramed || attachment.InitialFramingApplied || !ReferenceEquals(attachment.Scene, _scene) ||
            attachment.Scene.Bounds is not { IsFinite: true } sceneBounds ||
            attachment.Scene.ActorPortrait is not { } portrait ||
            _renderSession is not BethesdaViewerRenderSession12 renderer)
        {
            return;
        }
        if (attachment.Playback is { } face) attachment.HeadTarget?.ValidateSource(attachment.Scene, face.SourceGeneration);
        if (attachment.HeadTarget is { } head && head.NodeIndex != portrait.HeadNode)
        {
            return;
        }
        if (!renderer.TryGetActorPortraitBounds(out var portraitBounds))
        {
            return;
        }
        _camera.FrameActorPortrait(sceneBounds, portraitBounds, attachment.Scene.Game);
        attachment.InitialFramingApplied = true;
    }

    /// <summary>Retains source-bound speech state and one successful initial camera fit across native reinitialization.</summary>
    private sealed record SpeechAttachment(BethesdaViewerScene Scene, ActorSpeechPlayback? Playback,
        IReadOnlyDictionary<int, ActorSpeechGeometryBinding> Bindings, Func<TimeSpan?> AudioPosition,
        ActorSpeechHeadTarget? HeadTarget, ActorSpeechTransportState? Transport, BethesdaViewerAnimationClip? ResponseIdle,
        Action<string>? ReportIssue)
    {
        /// <summary>Whether this scene's qualified portrait has already replaced its initial full-body camera.</summary>
        internal bool InitialFramingApplied { get; set; }
    }
}
