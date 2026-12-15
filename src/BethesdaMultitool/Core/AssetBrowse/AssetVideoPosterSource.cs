using BethesdaMultitool.Core.Formats.Smacker;
using BethesdaMultitool.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Core.Media.Video;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Media.Video;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     One movie opened for its gallery poster through the player's own decoder: what the movie is (stored size,
///     display frames, duration, audio tracks) and the frame the player shows at the poster position, decoded on
///     request.
///     <para>
///         The decoder is the strict adapter <see cref="ClassicDecodedMediaDecoders" /> opens for the browser's player,
///         so the poster's duration and timestamps are the player's: a Daggerfall VID's frames sit on its measured
///         (header delay + frame delay) x 185-sample clock at 11,025 Hz, an Interplay MVE's duration includes the audio
///         that outlasts its last tick, and a Bink movie's rational rate is exact. The position is Shared's rule,
///         <see cref="VideoPosterPosition.GetDefaultPosition" /> over the decoder's duration: one tenth of it, never more
///         than one second. A near-black, low-contrast frame can advance within the finite BMT gallery policy in
///         <see cref="VideoPosterFrameReader" />; ordinary useful frames keep that position.
///     </para>
///     <para>
///         A movie the strict decoder declines has no poster: a decline outside the strict profile reports the
///         decoder's own reason, and bytes that are not the format open nothing. Opening costs what the player's
///         preparation costs: FLC/CEL and VID materialize every frame, an MVE decodes its audio.
///     </para>
///     <para>
///         The whole file is read first (the VFS has no range reads), so the caller bounds the source size;
///         see <see cref="VideoPosterProducer" />. Dispose the poster source to retire its decoder.
///     </para>
/// </summary>
internal sealed class AssetVideoPosterSource : IDisposable
{
    /// <summary>The occurrence identity the poster's decoder names its tracks with; never shown or persisted.</summary>
    private const string OccurrenceId = "gallery-poster";

    private IClassicMovieDecoder? _decoder;

    private AssetVideoPosterSource(IClassicMovieDecoder decoder, VideoPosterDescription description, bool seekable)
    {
        Description = description;
        Seekable = seekable;
        PosterPosition = VideoPosterPosition.GetDefaultPosition(description.Duration, seekable);
        _decoder = decoder;
    }

    /// <summary>
    ///     What the tile says beside the poster, read off the decoder at opening; the poster producer stores it beside the
    ///     poster so a later hit need not open the movie again.
    /// </summary>
    internal VideoPosterDescription Description { get; }

    /// <summary>Stored frame width in pixels, as the player presents it.</summary>
    internal int Width => Description.Width;

    /// <summary>
    ///     Stored frame height in pixels, as the player presents it (a Smacker movie's height as its game shows it,
    ///     doubled or not by <see cref="SmackerPresentation" />).
    /// </summary>
    internal int Height => Description.Height;

    /// <summary>Display frames, the count the player steps through.</summary>
    internal int FrameCount => Description.FrameCount;

    /// <summary>Audio tracks the decoder describes, played or not.</summary>
    internal int AudioTrackCount => Description.AudioTrackCount;

    /// <summary>The player's running time, or null when the decoder states none.</summary>
    internal TimeSpan? Duration => Description.Duration;

    /// <summary>Whether the decoder can seek, which Shared's rule needs to place the poster past the first frame.</summary>
    internal bool Seekable { get; }

    /// <summary>Where the poster sits on the timeline: Shared's default poster position for <see cref="Duration" />.</summary>
    internal TimeSpan PosterPosition { get; }

    /// <summary>The actual selected frame's start after a successful decode; null before decoding or on failure.</summary>
    internal TimeSpan? SelectedFrameTimestamp { get; private set; }

    /// <summary>The caption's description: the stored frame size and the frame count.</summary>
    internal AssetImageInfo ImageInfo => Description.ImageInfo;

    /// <summary>The browse metadata a gallery tile keeps beside the poster: one video track, its size and duration.</summary>
    internal MediaFileMetadata Metadata => Description.Metadata;

    /// <summary>True for a movie this build plays, judged by the tree's kind and name without reading a byte.</summary>
    internal static bool CanRender(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);

        return node.Kind == AssetNodeKind.Video && ClassicDecodedMediaDecoders.IsMovie(node);
    }

    /// <summary>
    ///     Opens a movie's bytes through the player's strict decoder, decoding no poster yet; a FLIC decodes as the format
    ///     reads it and a Smacker movie under RAD's header rule.
    /// </summary>
    /// <param name="bytes">The whole file; a Smacker, Bink or MVE decoder retains it until disposal.</param>
    /// <param name="fileName">The node's name; its extension and the content select the decoder, as for the player.</param>
    /// <param name="cancellationToken">Cancels the decoder's preparation.</param>
    /// <param name="declineReason">
    ///     The decoder's reason when it declines a movie outside its strict profile; null when it opens, and when the bytes
    ///     are not a movie of the format the name selects.
    /// </param>
    /// <returns>The opened movie, or null when it is declined, not a movie of that format, or holds no frame.</returns>
    internal static AssetVideoPosterSource? TryOpen(byte[] bytes, string fileName, CancellationToken cancellationToken,
        out string? declineReason) =>
        TryOpen(bytes, fileName, FlicPlayback.Format, SmackerPlayback.Format, cancellationToken, out declineReason);

    /// <summary>
    ///     Opens a movie's bytes through the player's strict decoder, decoding no poster yet; a Smacker movie decodes under
    ///     RAD's header rule.
    /// </summary>
    /// <param name="bytes">The whole file; a Smacker, Bink or MVE decoder retains it until disposal.</param>
    /// <param name="fileName">The node's name; its extension and the content select the decoder, as for the player.</param>
    /// <param name="flicPlayback">
    ///     Whose drawing a FLIC's frames reproduce, the one the browser's player uses for the same occurrence
    ///     (<see cref="FlicPlaybackRouting" />); every other format ignores it.
    /// </param>
    /// <param name="cancellationToken">Cancels the decoder's preparation.</param>
    /// <param name="declineReason">
    ///     The decoder's reason when it declines a movie outside its strict profile; null when it opens, and when the bytes
    ///     are not a movie of the format the name selects.
    /// </param>
    /// <returns>The opened movie, or null when it is declined, not a movie of that format, or holds no frame.</returns>
    internal static AssetVideoPosterSource? TryOpen(byte[] bytes, string fileName, FlicPlayback flicPlayback,
        CancellationToken cancellationToken, out string? declineReason) =>
        TryOpen(bytes, fileName, flicPlayback, SmackerPlayback.Format, cancellationToken, out declineReason);

    /// <summary>
    ///     Opens a movie's bytes through the player's strict decoder, decoding no poster yet.
    /// </summary>
    /// <param name="bytes">The whole file; a Smacker, Bink or MVE decoder retains it until disposal.</param>
    /// <param name="fileName">The node's name; its extension and the content select the decoder, as for the player.</param>
    /// <param name="flicPlayback">
    ///     Whose drawing a FLIC's frames reproduce, the one the browser's player uses for the same occurrence
    ///     (<see cref="FlicPlaybackRouting" />); every other format ignores it.
    /// </param>
    /// <param name="smackerPlayback">
    ///     Whose player shows a Smacker movie's rows, the one the browser's player uses for the same occurrence
    ///     (<see cref="Formats.Classic.SmackerPlaybackRouting" />); every other format ignores it.
    /// </param>
    /// <param name="cancellationToken">Cancels the decoder's preparation.</param>
    /// <param name="declineReason">
    ///     The decoder's reason when it declines a movie outside its strict profile; null when it opens, and when the bytes
    ///     are not a movie of the format the name selects.
    /// </param>
    /// <returns>The opened movie, or null when it is declined, not a movie of that format, or holds no frame.</returns>
    internal static AssetVideoPosterSource? TryOpen(byte[] bytes, string fileName, FlicPlayback flicPlayback,
        SmackerPlayback smackerPlayback, CancellationToken cancellationToken, out string? declineReason)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(smackerPlayback);
        cancellationToken.ThrowIfCancellationRequested();
        declineReason = null;
        if (bytes.Length == 0 || !(ClassicDecodedMediaDecoders.IsMovieName(fileName) ||
                                   ClassicDecodedMediaDecoders.IsNamelessMovie(fileName, bytes)))
        {
            return null;
        }

        IClassicMovieDecoder decoder;
        try
        {
            decoder = ClassicDecodedMediaDecoders.Open(bytes, fileName, OccurrenceId, flicPlayback, smackerPlayback,
                null, cancellationToken);
        }
        catch (NotSupportedException decline)
        {
            declineReason = decline.Message;
            return null;
        }
        catch (Exception failure) when (IsDecodeFailure(failure))
        {
            return null;
        }

        var selected = decoder.Selection.VideoTrackId;
        var description = decoder.Description;
        var video = description.Tracks
            .FirstOrDefault(track => string.Equals(track.Id, selected, StringComparison.Ordinal))?.Video;
        if (video is not { StoredWidth: > 0, StoredHeight: > 0 } || decoder.FrameCount <= 0 ||
            description.Duration < TimeSpan.Zero)
        {
            Retire(decoder);
            return null;
        }

        var described = new VideoPosterDescription(video.StoredWidth, video.StoredHeight, decoder.FrameCount,
            description.Duration, description.Tracks.Count(track => track.Kind == DecodedMediaKind.Audio));
        return new AssetVideoPosterSource(decoder, described, description.SeekKind != DecodedMediaSeekKind.None);
    }

    /// <summary>
    ///     Decodes a bounded poster beginning at <see cref="PosterPosition" />, or returns null when the decoder rejects
    ///     the stream or no frame reaches that position. A failed search never conceals a decoder error with a fallback.
    /// </summary>
    /// <param name="cancellationToken">Cancels the seek and the frame reads.</param>
    /// <returns>The frame at its stored size, copied out of the decoder.</returns>
    internal RgbaThumbnail? TryDecodePoster(CancellationToken cancellationToken)
    {
        SelectedFrameTimestamp = null;
        cancellationToken.ThrowIfCancellationRequested();
        var decoder = _decoder ?? throw new ObjectDisposedException(nameof(AssetVideoPosterSource));
        try
        {
            // The decoders adapt in-memory movies and complete every call synchronously; the poster worker is synchronous.
            if (Seekable && Duration > TimeSpan.Zero)
            {
                var seek = decoder.SeekAsync(new DecodedMediaSeekRequest(PosterPosition, decoder.Selection),
                    cancellationToken);
                seek.AsTask().GetAwaiter().GetResult();
            }

            if (VideoPosterFrameReader.Read(decoder, PosterPosition, cancellationToken) is { } selected)
            {
                SelectedFrameTimestamp = selected.Timestamp;
                return selected.Image;
            }

            return null;
        }
        catch (Exception failure) when (IsDecodeFailure(failure))
        {
            return null;
        }
    }

    /// <summary>Retires the decoder; the poster source holds no other resource.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _decoder, null) is { } decoder)
        {
            Retire(decoder);
        }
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
    ///     Disposes a decoder that holds no retained input, whose retirement therefore completes synchronously.
    /// </summary>
    private static void Retire(IClassicMovieDecoder decoder) => decoder.DisposeAsync().AsTask().GetAwaiter().GetResult();
}
