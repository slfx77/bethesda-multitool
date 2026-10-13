using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Media.Video;

/// <summary>What a classic movie adapter prepared before it takes ownership: its tracks, timing and selected PCM.</summary>
/// <param name="Video">The one supported video track; its stored geometry is the size of every rendered frame.</param>
/// <param name="Audio">Every audio occurrence the container declares, supported or not, in native order.</param>
/// <param name="SelectedAudioTrackId">The supported audio track played with the video, or null for none.</param>
/// <param name="SelectedAudio">The PCM behind <paramref name="SelectedAudioTrackId" />, or null for none.</param>
/// <param name="Timeline">The video frames' exact times; the movie starts at zero.</param>
/// <param name="SeekKind">How the adapter reaches another position: Indexed when every frame is addressable, else Replay.</param>
internal sealed record ClassicVideoLayout(
    DecodedMediaTrack Video,
    IReadOnlyList<DecodedMediaTrack> Audio,
    string? SelectedAudioTrackId,
    ClassicPcmTrack? SelectedAudio,
    ClassicFrameTimeline Timeline,
    DecodedMediaSeekKind SeekKind);
