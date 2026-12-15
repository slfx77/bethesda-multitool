using BethesdaMultitool.Core.Media.Video;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Media.Audio;

namespace BethesdaMultitool.Core.Formats.Mpeg2;

/// <summary>
///     Plays an MPEG-2 video elementary stream through <see cref="Mpeg2VideoDecoder" />: one video track at the
///     header's exact rational rate, and the sound the caller found for it, since the stream holds none.
/// </summary>
/// <remarks>
///     <para>
///         Admission is <see cref="Mpeg2VideoFile" />'s strict profile, the limits and a 4:3 or square-pixel picture,
///         all decided before FFmpeg starts. An error inside a picture surfaces while that picture decodes, as a read
///         failure.
///     </para>
///     <para>
///         A 4:3 picture is shown at its stored width and three quarters of it high, with the stored pixels untouched:
///         Brotherhood of Steel's 640 x 448 movies fill the television's 4:3 screen, 640 x 480 in square pixels. The
///         sequence display extension is not applied; 11 of that disc's headers name a 720 x 480 display around the
///         same 640 x 448 picture, which the game has no border to show.
///     </para>
///     <para>
///         Seeking is Replay: a seek starts at the segment that holds the frame and decodes up to it, at most 459
///         frames on that disc and at most 90 in its movies of several segments.
///     </para>
///     <para>The encoded array is retained, not copied, until retirement; the caller must not change it.</para>
/// </remarks>
internal sealed class Mpeg2DecodedMediaDecoder : ClassicDecodedMediaDecoder
{
    /// <summary>The track's codec name: the caller decoded the sound, whatever the disc stores it as.</summary>
    private const string SoundCodec = "Mpeg2Video.Companion";

    private readonly Mpeg2VideoDecoder _decoder;

    /// <summary>Validates and prepares a stream before taking ownership of the optional retained input.</summary>
    /// <param name="encoded">The whole file; retained until retirement and never changed by the caller.</param>
    /// <param name="name">The source label used in diagnostics and the track label.</param>
    /// <param name="occurrenceId">The caller's stable identity of this movie occurrence.</param>
    /// <param name="limits">Admission limits, or the defaults.</param>
    /// <param name="sound">
    ///     The sound that plays with the movie, or null. One longer than the picture stops with it; one that cannot
    ///     play is listed with its reason.
    /// </param>
    /// <param name="retainedInput">A source lease transferred only when construction succeeds.</param>
    /// <param name="cancellationToken">Cancels preparation before ownership is transferred.</param>
    /// <exception cref="InvalidDataException">The bytes are not an MPEG-2 video stream.</exception>
    /// <exception cref="NotSupportedException">
    ///     The stream or a limit is outside the strict profile, or FFmpeg is not installed.
    /// </exception>
    internal Mpeg2DecodedMediaDecoder(byte[] encoded, string name, string occurrenceId,
        ClassicVideoDecodeLimits? limits = null, Mpeg2MovieSound? sound = null,
        IAsyncDisposable? retainedInput = null, CancellationToken cancellationToken = default)
        : this(Prepare(encoded, name, occurrenceId, limits ?? new ClassicVideoDecodeLimits(), sound,
            cancellationToken), retainedInput)
    {
    }

    private Mpeg2DecodedMediaDecoder(Prepared prepared, IAsyncDisposable? retainedInput)
        : base(prepared.Layout, retainedInput)
    {
        _decoder = new Mpeg2VideoDecoder(prepared.File);
    }

    /// <summary>The size a stream's picture is shown at, in square pixels.</summary>
    /// <param name="file">The indexed stream.</param>
    /// <returns>The stored size, or for a 4:3 picture the stored width and three quarters of it.</returns>
    /// <exception cref="NotSupportedException">The header states another shape.</exception>
    internal static (int Width, int Height) DisplaySize(Mpeg2VideoFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return file.AspectCode switch
        {
            1 => (file.Width, file.Height),
            2 when file.Width % 4 == 0 => (file.Width, file.Width / 4 * 3),
            _ => throw new NotSupportedException(
                $"'{file.Name}' states aspect code {file.AspectCode} for a {file.Width}x{file.Height} picture; " +
                "only a square-pixel or 4:3 picture is shown.")
        };
    }

    /// <inheritdoc />
    protected override ReadOnlyMemory<byte> RenderFrame(int frame, CancellationToken cancellationToken) =>
        _decoder.DecodeFrameRgba(frame, cancellationToken);

    /// <inheritdoc />
    protected override void Reposition(int frame, bool discardState, CancellationToken cancellationToken)
    {
        if (discardState)
        {
            _decoder.Reset();
        }

        _decoder.Seek(frame, cancellationToken);
    }

    /// <inheritdoc />
    protected override void ReleaseDecoder() => _decoder.Dispose();

    /// <summary>Applies the strict profile and builds the tracks and the timeline.</summary>
    private static Prepared Prepare(byte[] encoded, string name, string occurrenceId, ClassicVideoDecodeLimits limits,
        Mpeg2MovieSound? sound, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(encoded);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(occurrenceId);
        ArgumentNullException.ThrowIfNull(limits);
        limits.Validate();
        cancellationToken.ThrowIfCancellationRequested();
        if (encoded.Length > limits.MaximumEncodedBytes)
        {
            throw new NotSupportedException($"'{name}' exceeds the encoded MPEG-2 limit.");
        }

        var file = Mpeg2VideoFile.Parse(encoded, name, cancellationToken);
        if (file.FrameCount > limits.MaximumFrames || (long)file.Width * file.Height > limits.MaximumCanvasPixels)
        {
            throw new NotSupportedException($"'{name}' exceeds the MPEG-2 frame or canvas limit.");
        }

        var (displayWidth, displayHeight) = DisplaySize(file);

        // One frame lasts denominator / numerator seconds: that many ticks times 10,000,000, over the numerator.
        var timeline = ClassicFrameTimeline.Uniform(file.FrameCount,
            file.FrameRateDenominator * TimeSpan.TicksPerSecond, file.FrameRateNumerator);
        var video = new DecodedMediaTrack(ClassicVideoTrackIds.Video(occurrenceId), DecodedMediaKind.Video,
            "ISO.Mpeg2Video", true, NativeIndex: 0, Label: name,
            Video: new DecodedVideoFormat(file.Width, file.Height, displayWidth, displayHeight,
                NominalFrameRate: timeline.NominalFrameRate));
        var (audio, pcm) = PrepareSound(sound, file, occurrenceId, limits);
        cancellationToken.ThrowIfCancellationRequested();
        return new Prepared(new ClassicVideoLayout(video, audio is null ? [] : [audio], pcm is null ? null : audio?.Id,
            pcm, timeline, DecodedMediaSeekKind.Replay), file);
    }

    /// <summary>The sound's track, and its PCM up to the end of the picture when it can play.</summary>
    private static (DecodedMediaTrack? Track, MaterializedPcmTrack? Pcm) PrepareSound(Mpeg2MovieSound? sound,
        Mpeg2VideoFile file, string occurrenceId, ClassicVideoDecodeLimits limits)
    {
        if (sound is null)
        {
            return (null, null);
        }

        var id = ClassicVideoTrackIds.Audio(occurrenceId, 0);
        var pcm = sound.UnavailableReason is null ? sound.PcmFor(file) : [];
        var reason = sound.UnavailableReason ?? pcm.Length switch
        {
            0 => $"{sound.Name} ends before the movie's first picture.",
            _ when pcm.Length > limits.MaximumAudioBytes => $"{sound.Name} exceeds the movie audio limit.",
            _ => null
        };
        if (reason is not null)
        {
            return (new DecodedMediaTrack(id, DecodedMediaKind.Audio, SoundCodec, false, UnsupportedReason: reason,
                NativeIndex: 0, Label: sound.Name), null);
        }

        var track = new MaterializedPcmTrack(pcm, sound.SampleRate, sound.Channels,
            PcmSampleEncoding.Signed16LittleEndian);
        return (new DecodedMediaTrack(id, DecodedMediaKind.Audio, SoundCodec, true, NativeIndex: 0, Label: sound.Name,
            Revision: "pcm/16-bit", Audio: track.Format), track);
    }

    /// <summary>The prepared layout and the stream its decoder reads.</summary>
    private sealed record Prepared(ClassicVideoLayout Layout, Mpeg2VideoFile File);
}
