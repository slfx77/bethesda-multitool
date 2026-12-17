using BethesdaMultitool.Core.Media.Video;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Media.Audio;

namespace BethesdaMultitool.Core.Formats.Avi;

/// <summary>
///     Plays an AVI file through <see cref="AviVideoDecoder" />: one video track at the stream header's exact rational
///     rate, and its PCM sound stream as stored.
/// </summary>
/// <remarks>
///     <para>
///         Admission is <see cref="AviFile" />'s strict profile and the limits, decided before FFmpeg starts. An error
///         inside a picture surfaces while that picture decodes, as a read failure.
///     </para>
///     <para>
///         The sound plays whole: where it outlasts the pictures (the 1.0 CD's <c>SKYNET.AVI</c> by 4.1 seconds) the
///         last picture stays, as a media player holds it. A sound that is not 8- or 16-bit PCM is listed with its
///         reason.
///     </para>
///     <para>
///         Seeking is Replay: a seek starts at the key picture before the frame and decodes up to it. Every picture
///         of the 1.0 CD's trailer and of <c>xcar.avi</c> is a key picture; the 1997 re-press's two other trailers
///         decode at most 6 pictures before the one wanted.
///     </para>
///     <para>The encoded array is retained, not copied, until retirement; the caller must not change it.</para>
/// </remarks>
internal sealed class AviDecodedMediaDecoder : ClassicDecodedMediaDecoder
{
    private readonly AviVideoDecoder _decoder;

    /// <summary>Validates and prepares a file before taking ownership of the optional retained input.</summary>
    /// <param name="encoded">The whole file; retained until retirement and never changed by the caller.</param>
    /// <param name="name">The source label used in diagnostics and the track label.</param>
    /// <param name="occurrenceId">The caller's stable identity of this movie occurrence.</param>
    /// <param name="limits">Admission limits, or the defaults.</param>
    /// <param name="retainedInput">A source lease transferred only when construction succeeds.</param>
    /// <param name="cancellationToken">Cancels preparation before ownership is transferred.</param>
    /// <exception cref="InvalidDataException">The bytes are not an AVI file.</exception>
    /// <exception cref="NotSupportedException">
    ///     The file or a limit is outside the strict profile, or FFmpeg is not installed.
    /// </exception>
    internal AviDecodedMediaDecoder(byte[] encoded, string name, string occurrenceId,
        ClassicVideoDecodeLimits? limits = null, IAsyncDisposable? retainedInput = null,
        CancellationToken cancellationToken = default)
        : this(Prepare(encoded, name, occurrenceId, limits ?? new ClassicVideoDecodeLimits(), cancellationToken),
            retainedInput)
    {
    }

    private AviDecodedMediaDecoder(Prepared prepared, IAsyncDisposable? retainedInput)
        : base(prepared.Layout, retainedInput)
    {
        _decoder = new AviVideoDecoder(prepared.File);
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
            throw new NotSupportedException($"'{name}' exceeds the encoded AVI limit.");
        }

        var file = AviFile.Parse(encoded, name, cancellationToken);
        var stream = file.Video;
        if (file.FrameCount > limits.MaximumFrames || (long)stream.Width * stream.Height > limits.MaximumCanvasPixels)
        {
            throw new NotSupportedException($"'{name}' exceeds the AVI frame or canvas limit.");
        }

        // One frame lasts scale / rate seconds: that many ticks times 10,000,000, over the rate.
        var timeline = ClassicFrameTimeline.Uniform(file.FrameCount, stream.Scale * TimeSpan.TicksPerSecond,
            stream.Rate);
        var video = new DecodedMediaTrack(ClassicVideoTrackIds.Video(occurrenceId), DecodedMediaKind.Video,
            "AVI." + stream.Compression, true, NativeIndex: 0, Label: name,
            Video: new DecodedVideoFormat(stream.Width, stream.Height, stream.Width, stream.Height,
                NominalFrameRate: timeline.NominalFrameRate));
        var (audio, pcm) = PrepareSound(file, occurrenceId, limits);
        cancellationToken.ThrowIfCancellationRequested();
        return new Prepared(new ClassicVideoLayout(video, audio is null ? [] : [audio], pcm is null ? null : audio?.Id,
            pcm, timeline, DecodedMediaSeekKind.Replay), file);
    }

    /// <summary>The sound stream's track, and its PCM when it can play.</summary>
    private static (DecodedMediaTrack? Track, MaterializedPcmTrack? Pcm) PrepareSound(AviFile file,
        string occurrenceId, ClassicVideoDecodeLimits limits)
    {
        if (file.Sound is not { } sound)
        {
            return (null, null);
        }

        const string codec = "AVI.PCM";
        var id = ClassicVideoTrackIds.Audio(occurrenceId, 0);
        var revision = sound.BitsPerSample == 8 ? "pcm/8-bit" : "pcm/16-bit";
        var reason = sound.UnavailableReason ?? sound.ByteCount switch
        {
            0 => "its sound stream holds no data.",
            > int.MaxValue => "its sound exceeds the movie audio limit.",
            _ when sound.ByteCount > limits.MaximumAudioBytes => "its sound exceeds the movie audio limit.",
            _ => null
        };
        if (reason is not null)
        {
            return (new DecodedMediaTrack(id, DecodedMediaKind.Audio, codec, false,
                UnsupportedReason: $"'{file.Name}': {reason}", NativeIndex: 0, Revision: revision), null);
        }

        var encoding = sound.BitsPerSample == 8 ? PcmSampleEncoding.Unsigned8 : PcmSampleEncoding.Signed16LittleEndian;
        var track = new MaterializedPcmTrack(file.ReadSoundBytes(), sound.SampleRate, sound.Channels, encoding);
        return (new DecodedMediaTrack(id, DecodedMediaKind.Audio, codec, true, NativeIndex: 0, Revision: revision,
            Audio: track.Format), track);
    }

    /// <summary>The prepared layout and the file its decoder reads.</summary>
    private sealed record Prepared(ClassicVideoLayout Layout, AviFile File);
}
