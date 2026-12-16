using System.Globalization;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Media.Video;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>
///     Plays a Bink 2 movie (<c>.bk2</c>: Fallout 4, Fallout 76, Starfield and Oblivion Remastered) through
///     <see cref="Bink2PictureDecoder" />, with the sound of the track the movie plays by default.
/// </summary>
/// <remarks>
///     <para>
///         Every sound track is described, by its id, and one is decoded
///         (<see cref="Bink2AudioDecoder.DefaultTrack" />), when its first sample is wanted. What the other ids stand
///         for, most likely languages, is not known.
///     </para>
///     <para>
///         Seeking is Replay: a picture is coded against the one before it, so a seek replays from the key frame at or
///         before the target, with cancellation between pictures. Most movies have one key frame, the first.
///     </para>
///     <para>The encoded array is retained, not copied, until retirement; the caller must not change it.</para>
/// </remarks>
internal sealed class Bink2DecodedMediaDecoder : ClassicDecodedMediaDecoder
{
    /// <summary>
    ///     The limits a Bink 2 movie is admitted under. The largest of the 78 measured movies has 812,881,948 bytes
    ///     (Fallout 76's MainMenuLoop), and the largest picture 3840 x 2160.
    /// </summary>
    private static readonly ClassicVideoDecodeLimits DefaultLimits = new()
    {
        MaximumEncodedBytes = 1024 * 1024 * 1024,
        MaximumCanvasPixels = 4096 * 2304
    };

    private Bink2File? _movie;
    private Bink2PictureDecoder? _decoder;
    private byte[] _picture = [];
    private byte[] _rgba = [];
    private int _decodedFrame = -1;

    /// <summary>Validates and prepares a Bink 2 movie before taking ownership of the optional retained input.</summary>
    /// <param name="encoded">The whole file; retained until retirement and never changed by the caller.</param>
    /// <param name="name">The source label used in diagnostics and the track label.</param>
    /// <param name="occurrenceId">The caller's stable identity of this movie occurrence.</param>
    /// <param name="limits">Admission limits, or the Bink 2 defaults.</param>
    /// <param name="retainedInput">A source lease transferred only when construction succeeds.</param>
    /// <param name="cancellationToken">Cancels preparation before ownership is transferred.</param>
    /// <exception cref="InvalidDataException">The bytes are not a Bink 2 movie or a frame does not tile.</exception>
    /// <exception cref="NotSupportedException">The version, the rate or a limit is outside the profile.</exception>
    internal Bink2DecodedMediaDecoder(byte[] encoded, string name, string occurrenceId,
        ClassicVideoDecodeLimits? limits = null, IAsyncDisposable? retainedInput = null,
        CancellationToken cancellationToken = default)
        : this(Prepare(encoded, name, occurrenceId, limits ?? DefaultLimits, cancellationToken), retainedInput)
    {
    }

    private Bink2DecodedMediaDecoder(Prepared prepared, IAsyncDisposable? retainedInput)
        : base(prepared.Layout, retainedInput)
    {
        _movie = prepared.Movie;
        _decoder = prepared.Decoder;
    }

    /// <summary>The live movie; retirement has not happened while the base calls in.</summary>
    private Bink2File Movie => _movie ?? throw new ObjectDisposedException(nameof(Bink2DecodedMediaDecoder));

    /// <summary>The live picture decoder.</summary>
    private Bink2PictureDecoder Decoder =>
        _decoder ?? throw new ObjectDisposedException(nameof(Bink2DecodedMediaDecoder));

    /// <inheritdoc />
    protected override ReadOnlyMemory<byte> RenderFrame(int frame, CancellationToken cancellationToken)
    {
        Prime(frame, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        DecodePicture(frame);
        var length = Movie.Width * Movie.Height * 4;
        if (_rgba.Length != length)
        {
            _rgba = new byte[length];
        }

        Bink2ColorConverter.ToRgba(Decoder, _rgba);
        return _rgba;
    }

    /// <inheritdoc />
    protected override void Reposition(int frame, bool discardState, CancellationToken cancellationToken)
    {
        if (discardState)
        {
            Decoder.Reset();
            _decodedFrame = -1;
        }

        Prime(frame, cancellationToken);
    }

    /// <inheritdoc />
    protected override void ReleaseDecoder()
    {
        _decoder = null;
        _movie = null;
        _picture = [];
        _rgba = [];
    }

    /// <summary>
    ///     Leaves the decoder one picture short of <paramref name="target" />: forward from where it is, or from the
    ///     key frame at or before the target when that is nearer or the decoder is past it.
    /// </summary>
    private void Prime(int target, CancellationToken cancellationToken)
    {
        var key = Movie.FindKeyFrame(target);
        var first = _decodedFrame >= target ? key : Math.Max(key, _decodedFrame + 1);
        for (var frame = first; frame < target; frame++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            DecodePicture(frame);
        }
    }

    /// <summary>Decodes one picture over the one before it, without a stop inside it.</summary>
    private void DecodePicture(int frame)
    {
        // After a failure only a key frame starts the decoder again.
        _decodedFrame = -1;
        Decoder.Decode(Movie.ReadPicture(frame, ref _picture), Movie.IsKeyFrame(frame), CancellationToken.None);
        _decodedFrame = frame;
    }

    /// <summary>Applies the strict profile and builds the tracks, the timeline and the decoder.</summary>
    private static Prepared Prepare(byte[] encoded, string name, string occurrenceId, ClassicVideoDecodeLimits limits,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(encoded);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(occurrenceId);
        ArgumentNullException.ThrowIfNull(limits);
        limits.Validate();
        cancellationToken.ThrowIfCancellationRequested();
        if (encoded.Length > limits.MaximumEncodedBytes)
        {
            throw new NotSupportedException($"'{name}' exceeds the encoded Bink 2 limit.");
        }

        var movie = Bink2File.Parse(encoded, name);
        if (movie.FrameCount > limits.MaximumFrames || (long)movie.Width * movie.Height > limits.MaximumCanvasPixels)
        {
            throw new NotSupportedException($"'{name}' exceeds the Bink 2 frame or canvas limit.");
        }

        var decoder = new Bink2PictureDecoder(movie.Format);

        // One frame lasts divisor / dividend seconds: that many ticks times 10,000,000, over the dividend.
        var timeline = ClassicFrameTimeline.Uniform(movie.FrameCount,
            movie.FrameRateDivisor * TimeSpan.TicksPerSecond, movie.FrameRateDividend);
        var video = new DecodedMediaTrack(ClassicVideoTrackIds.Video(occurrenceId), DecodedMediaKind.Video, "RAD.Bink2",
            true, NativeIndex: 0, Label: name, Revision: movie.Magic,
            Video: new DecodedVideoFormat(movie.Width, movie.Height, movie.Width, movie.Height,
                NominalFrameRate: timeline.NominalFrameRate));

        var playing = Bink2AudioDecoder.DefaultTrack(movie);
        DeferredPcmTrack? sound = null;
        var audio = new DecodedMediaTrack[movie.SoundTracks.Count];
        for (var index = 0; index < audio.Length; index++)
        {
            var inspected = Bink2AudioDecoder.Inspect(movie, index, cancellationToken);
            var reason = inspected.UnsupportedReason
                         ?? (inspected.PcmBytes > limits.MaximumAudioBytes
                             ? $"The sound of '{name}' exceeds the movie audio limit."
                             : null);
            var header = movie.SoundTracks[index];
            if (index == playing && reason is null)
            {
                sound = new DeferredPcmTrack(header.SampleRate, header.Channels, inspected.PcmBytes,
                    () => Bink2AudioDecoder.DecodePcmAsync(movie, inspected, CancellationToken.None));
            }

            var id = header.Id.ToString(CultureInfo.InvariantCulture);
            audio[index] = new DecodedMediaTrack(ClassicVideoTrackIds.Audio(occurrenceId, index),
                DecodedMediaKind.Audio, "RAD.BinkAudio", reason is null, UnsupportedReason: reason,
                NativeIndex: index, NativeId: id, Label: "Track " + id,
                Audio: reason is null ? new DecodedAudioFormat(header.SampleRate, header.Channels) : null);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var layout = new ClassicVideoLayout(video, audio, sound is null ? null : audio[playing].Id, sound, timeline,
            DecodedMediaSeekKind.Replay);
        return new Prepared(layout, movie, decoder);
    }

    /// <summary>The prepared layout, the movie it describes and the decoder that renders it.</summary>
    private sealed record Prepared(ClassicVideoLayout Layout, Bink2File Movie, Bink2PictureDecoder Decoder);
}
