using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

namespace BethesdaMultitool;

public sealed partial class BethesdaSceneViewerControl
{
    private SpeechAttachment? _speechAttachment;

    /// <summary>Attaches one prepared actor to this exact scene and the caller's current native audio position.</summary>
    /// <remarks>Use the preview dispatcher. The caller retains source owners and returns null after source retirement.</remarks>
    internal void AttachSpeechPlayback(BethesdaViewerScene expectedScene, ActorSpeechPlayback playback,
        IReadOnlyDictionary<int, ActorSpeechGeometryBinding> bindings, Func<TimeSpan?> audioPosition,
        ActorSpeechHeadTarget? headTarget = null, ActorSpeechTransportState? transport = null)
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
        headTarget?.ValidateSource(expectedScene, playback.SourceGeneration);
        var attachment = new SpeechAttachment(expectedScene, playback,
            new Dictionary<int, ActorSpeechGeometryBinding>(bindings), audioPosition, headTarget, transport)
        {
            InitialFramingApplied = _speechAttachment is { InitialFramingApplied: true } current &&
                                    ReferenceEquals(current.Scene, expectedScene)
        };
        if (_sessionInitialized)
        {
            TryFrameSpeechPortrait(attachment);
            _renderSession!.AttachSpeechPlayback(expectedScene, playback, attachment.Bindings, audioPosition, headTarget, transport);
        }
        _speechAttachment = attachment;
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
            InvalidateViewport();
        }
    }

    /// <summary>Applies the retained scene attachment after native initialization without repeating a successful camera fit.</summary>
    private void ApplyPendingSpeechAttachment()
    {
        if (_speechAttachment is { } attachment && ReferenceEquals(attachment.Scene, _scene))
        {
            TryFrameSpeechPortrait(attachment);
            _renderSession!.AttachSpeechPlayback(attachment.Scene, attachment.Playback,
                attachment.Bindings, attachment.AudioPosition, attachment.HeadTarget, attachment.Transport);
        }
    }

    /// <summary>Centers the qualified initial head region while retaining the complete actor and its depth range.</summary>
    /// <param name="attachment">The exact current scene and source-bound speech target, before renderer attachment.</param>
    /// <remarks>A missing or mismatched region retains the full-scene camera and does not mark framing successful.</remarks>
    private void TryFrameSpeechPortrait(SpeechAttachment attachment)
    {
        if (attachment.InitialFramingApplied || !ReferenceEquals(attachment.Scene, _scene) ||
            attachment.Scene.Bounds is not { IsFinite: true } sceneBounds ||
            attachment.Scene.ActorPortrait is not { } portrait ||
            _renderSession is not BethesdaViewerRenderSession12 renderer)
        {
            return;
        }
        attachment.HeadTarget?.ValidateSource(attachment.Scene, attachment.Playback.SourceGeneration);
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
    private sealed record SpeechAttachment(BethesdaViewerScene Scene, ActorSpeechPlayback Playback,
        IReadOnlyDictionary<int, ActorSpeechGeometryBinding> Bindings, Func<TimeSpan?> AudioPosition,
        ActorSpeechHeadTarget? HeadTarget, ActorSpeechTransportState? Transport)
    {
        /// <summary>Whether this scene's qualified portrait has already replaced its initial full-body camera.</summary>
        internal bool InitialFramingApplied { get; set; }
    }
}
