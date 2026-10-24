using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

namespace BethesdaMultitool;

public sealed partial class BethesdaSceneViewerControl
{
    private SpeechAttachment? _speechAttachment;

    /// <summary>Attaches one prepared actor to this exact scene and the caller's current native audio position.</summary>
    /// <remarks>Use the preview dispatcher. The caller retains source owners and returns null after source retirement.</remarks>
    internal void AttachSpeechPlayback(BethesdaViewerScene expectedScene, ActorSpeechPlayback playback,
        IReadOnlyDictionary<int, ActorSpeechGeometryBinding> bindings, Func<TimeSpan?> audioPosition)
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
        var attachment = new SpeechAttachment(expectedScene, playback,
            new Dictionary<int, ActorSpeechGeometryBinding>(bindings), audioPosition);
        if (_sessionInitialized)
        {
            _renderSession!.AttachSpeechPlayback(expectedScene, playback, attachment.Bindings, audioPosition);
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

    private void ApplyPendingSpeechAttachment()
    {
        if (_speechAttachment is { } attachment && ReferenceEquals(attachment.Scene, _scene))
        {
            _renderSession!.AttachSpeechPlayback(attachment.Scene, attachment.Playback,
                attachment.Bindings, attachment.AudioPosition);
        }
    }

    private sealed record SpeechAttachment(BethesdaViewerScene Scene, ActorSpeechPlayback Playback,
        IReadOnlyDictionary<int, ActorSpeechGeometryBinding> Bindings, Func<TimeSpan?> AudioPosition);
}
