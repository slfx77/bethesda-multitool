using BethesdaMultitool.Core.Formats.Bink;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Interplay;
using BethesdaMultitool.Core.Formats.Smacker;
using BethesdaMultitool.Core.Formats.Xngine.Flic;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Media.Video;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     One movie opened for its gallery poster: what the movie is (stored size, frames, duration, audio tracks)
///     and which frame the poster shows, decoded on request.
///     <para>
///         The poster position is Shared's rule, <see cref="VideoPosterPosition.GetDefaultPosition" />: one tenth
///         of the duration, never more than one second. The poster is the frame on screen at that position, the one
///         whose display slot <c>[k x T, (k + 1) x T)</c> contains it, which is how the FLC player's indexed seek
///         and the frame-timer player both resolve a position.
///     </para>
///     <para>
///         Every pixel comes from the decoder the player uses, through the same palette conversion, so the
///         tile and the player cannot disagree on palettes or transparency. Bink, Smacker and Interplay MVE open
///         through <see cref="ClassicVideoClip.TryOpenOnDemand" /> and decode forward to the poster frame exactly
///         as playback does. FLC/CEL and Daggerfall VID would decode EVERY frame at open on the player's path, so
///         the poster stops their own decoders early instead: <see cref="FlicFile.ParseThrough" /> and
///         <see cref="DaggerfallVidFile.DecodeFrame" />, the same codecs, equal to a full decode's frame bit for
///         bit. A FLIC must still walk every frame block once to learn its frame count, but decodes no chunk
///         doing so.
///     </para>
///     <para>
///         ⚠ The whole file is read first (the VFS has no range reads), so the caller bounds the source size;
///         see <see cref="VideoPosterProducer" />.
///     </para>
/// </summary>
internal sealed class AssetVideoPosterSource
{
    private readonly Func<int, CancellationToken, RgbaThumbnail> _decodeFrame;

    private AssetVideoPosterSource(int width, int height, int frameCount, long frameTicks, int audioTrackCount,
        Func<int, CancellationToken, RgbaThumbnail> decodeFrame)
    {
        Width = width;
        Height = height;
        FrameCount = frameCount;
        FrameTicks = frameTicks;
        AudioTrackCount = audioTrackCount;
        _decodeFrame = decodeFrame;
        var poster = SelectPoster(frameCount, frameTicks);
        Duration = poster.Duration;
        PosterPosition = poster.Position;
        PosterFrame = poster.Frame;
    }

    /// <summary>Displayed frame width in pixels.</summary>
    internal int Width { get; }

    /// <summary>Displayed frame height in pixels (Smacker's doubled height, as its player shows it).</summary>
    internal int Height { get; }

    /// <summary>Display frames, the count the player steps through.</summary>
    internal int FrameCount { get; }

    /// <summary>Ticks each frame is shown for, or zero when the movie states no rate.</summary>
    internal long FrameTicks { get; }

    /// <summary>Audio tracks the container declares.</summary>
    internal int AudioTrackCount { get; }

    /// <summary>The running time, or null when the movie states no rate.</summary>
    internal TimeSpan? Duration { get; }

    /// <summary>Where the poster sits on the timeline: Shared's default poster position for <see cref="Duration" />.</summary>
    internal TimeSpan PosterPosition { get; }

    /// <summary>The frame on screen at <see cref="PosterPosition" />.</summary>
    internal int PosterFrame { get; }

    /// <summary>The caption's description: the stored frame size and the frame count.</summary>
    internal AssetImageInfo ImageInfo => new(Width, Height, FrameCount);

    /// <summary>The browse metadata a gallery tile keeps beside the poster: one video track, its size and duration.</summary>
    internal MediaFileMetadata Metadata => new(Duration, AudioTrackCount, 1, Width, Height);

    /// <summary>True for a movie this build plays, judged by kind and name without reading a byte.</summary>
    internal static bool CanRender(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);

        return node.Kind == AssetNodeKind.Video && ClassicVideoClip.CanOpenAnyVideo(node);
    }

    /// <summary>
    ///     Opens a movie from its bytes and chooses its poster frame, decoding no picture yet, or returns null when
    ///     no decoder accepts the bytes or the movie has no frame. The content decision is the player's: the
    ///     on-demand names go to <see cref="ClassicVideoClip.TryOpenOnDemand" />, and an <c>.flc</c>/<c>.cel</c>/
    ///     <c>.vid</c> name is a FLIC when its magic says so and a VID otherwise.
    /// </summary>
    /// <param name="bytes">The whole file, retained for <see cref="TryDecodePoster" />.</param>
    /// <param name="fileName">The node's name; its extension selects the decoders asked.</param>
    /// <param name="cancellationToken">Cancels before and during the FLIC block walk.</param>
    internal static AssetVideoPosterSource? TryOpen(byte[] bytes, string fileName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(fileName);
        cancellationToken.ThrowIfCancellationRequested();
        if (bytes.Length == 0)
        {
            return null;
        }

        try
        {
            if (ClassicVideoClip.IsOnDemandName(fileName))
            {
                return ClassicVideoClip.TryOpenOnDemand(bytes, fileName) is { FrameCount: > 0 } clip
                    ? FromClip(clip)
                    : null;
            }

            if (!ClassicVideoClip.CanOpen(fileName))
            {
                return null;
            }

            return FlicFile.IsFlic(bytes) ? FromFlic(bytes, fileName, cancellationToken) : FromVid(bytes, fileName);
        }
        catch (Exception failure) when (IsDecodeFailure(failure))
        {
            return null;
        }
    }

    /// <summary>
    ///     Decodes <see cref="PosterFrame" /> at its displayed size, or returns null when the decoder rejects the
    ///     stream on the way there.
    /// </summary>
    /// <param name="cancellationToken">Cancels before the decode and inside the FLIC decode.</param>
    internal RgbaThumbnail? TryDecodePoster(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return _decodeFrame(PosterFrame, cancellationToken);
        }
        catch (Exception failure) when (IsDecodeFailure(failure))
        {
            return null;
        }
    }

    /// <summary>
    ///     Chooses the poster by Shared's rule and returns the frame on screen there. A movie with no rate, or one
    ///     whose duration does not fit a <see cref="TimeSpan" />, has no known duration and shows its first frame,
    ///     as Shared's first-frame branch does.
    /// </summary>
    /// <param name="frameCount">Display frames; must be positive.</param>
    /// <param name="frameTicks">Ticks each frame is shown for, or zero when the movie states no rate.</param>
    /// <returns>The duration (null when unknown), the poster position and the frame index at it.</returns>
    internal static (TimeSpan? Duration, TimeSpan Position, int Frame) SelectPoster(int frameCount, long frameTicks)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frameCount);
        ArgumentOutOfRangeException.ThrowIfNegative(frameTicks);

        TimeSpan? duration = frameTicks > 0 && frameTicks <= TimeSpan.MaxValue.Ticks / frameCount
            ? TimeSpan.FromTicks(frameTicks * frameCount)
            : null;
        var position = VideoPosterPosition.GetDefaultPosition(duration, canSeek: true);
        var frame = duration is null ? 0 : (int)Math.Min(position.Ticks / frameTicks, frameCount - 1L);
        return (duration, position, frame);
    }

    /// <summary>
    ///     Converts a decoder's seconds per frame to whole ticks, rounding to the nearest, or zero when the rate
    ///     is missing, not positive, not finite or too long to count in ticks. A positive rate never rounds to zero.
    /// </summary>
    internal static long TicksPerFrame(double secondsPerFrame)
    {
        if (!double.IsFinite(secondsPerFrame) || secondsPerFrame <= 0)
        {
            return 0;
        }

        var ticks = Math.Round(secondsPerFrame * TimeSpan.TicksPerSecond, MidpointRounding.AwayFromZero);
        return ticks >= long.MaxValue ? 0 : Math.Max(1L, (long)ticks);
    }

    /// <summary>
    ///     The duration a caption shows: rounded UP to a tenth of a second, so a clip shorter than that still
    ///     reads as a tenth rather than as zero, and a caption never shortens a movie by more than it rounds.
    /// </summary>
    internal static TimeSpan CaptionDuration(TimeSpan duration)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(duration, TimeSpan.Zero);

        const long tenth = TimeSpan.TicksPerSecond / 10;
        var remainder = duration.Ticks % tenth;
        if (remainder == 0)
        {
            return duration;
        }

        return duration.Ticks > TimeSpan.MaxValue.Ticks - tenth
            ? TimeSpan.FromTicks(duration.Ticks - remainder)
            : TimeSpan.FromTicks(duration.Ticks - remainder + tenth);
    }

    /// <summary>The failures a malformed movie raises, which make "no poster" rather than a failed gallery.</summary>
    private static bool IsDecodeFailure(Exception failure) =>
        failure is InvalidDataException or NotSupportedException or IOException or ArgumentException
            or OverflowException or IndexOutOfRangeException;

    /// <summary>
    ///     A FLIC: one block walk that decodes nothing learns the display count, then the poster decode stops at
    ///     the poster frame. Timed by the header's whole milliseconds, exactly as the FLC player times it.
    /// </summary>
    private static AssetVideoPosterSource FromFlic(byte[] bytes, string fileName, CancellationToken cancellationToken)
    {
        var outline = FlicFile.ParseThrough(bytes, fileName, -1, cancellationToken);
        return new AssetVideoPosterSource(outline.Width, outline.Height, outline.FrameCount,
            outline.MillisecondsPerFrame * TimeSpan.TicksPerMillisecond, audioTrackCount: 0,
            (frame, token) =>
            {
                var decoded = FlicFile.ParseThrough(bytes, fileName, frame, token).Frames[frame];
                return ToThumbnail(decoded.Image.ToDecodedTexture(decoded.Palette));
            });
    }

    /// <summary>A Daggerfall VID: its block walk counts the frames, and the poster replay stops at the poster frame.</summary>
    private static AssetVideoPosterSource? FromVid(byte[] bytes, string fileName)
    {
        var vid = DaggerfallVidFile.Parse(bytes, fileName);
        if (vid.FrameCount == 0)
        {
            return null;
        }

        return new AssetVideoPosterSource(vid.Width, vid.Height, vid.FrameCount,
            TicksPerFrame(ClassicVideoClip.VidSecondsPerFrame(vid)), vid.Audio.Length > 0 ? 1 : 0,
            (frame, _) =>
            {
                var decoded = vid.DecodeFrame(frame);
                return ToThumbnail(decoded.Bitmap.ToDecodedTexture(decoded.Palette));
            });
    }

    /// <summary>An on-demand clip: the player's own frame source, asked for the poster frame.</summary>
    private static AssetVideoPosterSource FromClip(IVideoFrameSource clip) =>
        new(clip.Width, clip.Height, clip.FrameCount, TicksPerFrame(clip.SecondsPerFrame), AudioTracks(clip),
            (frame, _) => ToThumbnail(clip.GetFrame(frame)));

    /// <summary>The audio tracks an on-demand container declares.</summary>
    private static int AudioTracks(IVideoFrameSource clip) => clip switch
    {
        BinkVideoClip bink => bink.File.AudioTracks.Count,
        SmackerVideoClip smacker => smacker.File.AudioTracks.Count(track => track.IsPresent),
        InterplayMveVideoClip mve => mve.Audio is null ? 0 : 1,
        _ => throw new NotSupportedException($"No audio description for {clip.GetType().Name} movies.")
    };

    private static RgbaThumbnail ToThumbnail(DecodedTexture texture) => new(texture.Width, texture.Height, texture.Pixels);
}
