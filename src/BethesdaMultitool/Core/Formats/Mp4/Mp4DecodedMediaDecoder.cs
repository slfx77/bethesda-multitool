using BethesdaMultitool.Core.Media.Video;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Formats.Mp4;

/// <summary>
///     Plays an MP4 file through <see cref="Mp4VideoDecoder" />: one H.264 video track, each picture at its stored
///     composition time, and its AAC sound decoded by FFmpeg when the player first asks for it.
/// </summary>
/// <remarks>
///     <para>
///         Admission is <see cref="Mp4File" />'s strict profile and the limits, decided before FFmpeg starts. An error
///         inside a picture surfaces while that picture decodes, as a read failure.
///     </para>
///     <para>
///         Seeking is Replay: a seek starts at the key picture before the frame and decodes up to it. The remaster's
///         loading screen movie has key pictures at 0, 250 and 500, so a jump decodes at most 249 pictures.
///     </para>
///     <para>The encoded array is retained, not copied, until retirement; the caller must not change it.</para>
/// </remarks>
internal sealed class Mp4DecodedMediaDecoder : ClassicDecodedMediaDecoder
{
    private readonly Mp4VideoDecoder _decoder;

    /// <summary>Validates and prepares a file before taking ownership of the optional retained input.</summary>
    /// <param name="encoded">The whole file; retained until retirement and never changed by the caller.</param>
    /// <param name="name">The source label used in diagnostics and the track label.</param>
    /// <param name="occurrenceId">The caller's stable identity of this movie occurrence.</param>
    /// <param name="limits">Admission limits, or the defaults.</param>
    /// <param name="retainedInput">A source lease transferred only when construction succeeds.</param>
    /// <param name="cancellationToken">Cancels preparation before ownership is transferred.</param>
    /// <exception cref="InvalidDataException">The bytes are not an MP4 file.</exception>
    /// <exception cref="NotSupportedException">
    ///     The file or a limit is outside the strict profile, or FFmpeg is not installed.
    /// </exception>
    internal Mp4DecodedMediaDecoder(byte[] encoded, string name, string occurrenceId,
        ClassicVideoDecodeLimits? limits = null, IAsyncDisposable? retainedInput = null,
        CancellationToken cancellationToken = default)
        : this(Prepare(encoded, name, occurrenceId, limits ?? new ClassicVideoDecodeLimits(), cancellationToken),
            retainedInput)
    {
    }

    private Mp4DecodedMediaDecoder(Prepared prepared, IAsyncDisposable? retainedInput)
        : base(prepared.Layout, retainedInput)
    {
        _decoder = new Mp4VideoDecoder(prepared.File);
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
            throw new NotSupportedException($"'{name}' exceeds the encoded MP4 limit.");
        }

        var file = Mp4File.Parse(encoded, name, cancellationToken);
        var stream = file.Video;
        if (file.PictureCount > limits.MaximumFrames || (long)stream.Width * stream.Height > limits.MaximumCanvasPixels)
        {
            throw new NotSupportedException($"'{name}' exceeds the MP4 frame or canvas limit.");
        }

        // Each picture shows from its composition time to the next one's, counted in the video's time scale.
        var timeline = ClassicFrameTimeline.FromSamplePositions([.. file.PictureStarts], (int)stream.Timescale);
        var video = new DecodedMediaTrack(ClassicVideoTrackIds.Video(occurrenceId), DecodedMediaKind.Video,
            "MP4." + stream.Codec, true, NativeIndex: 0, Label: name,
            Video: new DecodedVideoFormat(stream.Width, stream.Height, stream.Width, stream.Height,
                NominalFrameRate: timeline.NominalFrameRate));
        var (audio, pcm) = PrepareSound(file, occurrenceId, limits);
        cancellationToken.ThrowIfCancellationRequested();
        return new Prepared(new ClassicVideoLayout(video, audio is null ? [] : [audio], pcm is null ? null : audio?.Id,
            pcm, timeline, DecodedMediaSeekKind.Replay), file);
    }

    /// <summary>The sound track's entry, and its deferred PCM when it can play.</summary>
    private static (DecodedMediaTrack? Track, DeferredPcmTrack? Pcm) PrepareSound(Mp4File file, string occurrenceId,
        ClassicVideoDecodeLimits limits)
    {
        if (file.Sound is not { } sound)
        {
            return (null, null);
        }

        const string codec = "MP4.AAC";
        var id = ClassicVideoTrackIds.Audio(occurrenceId, 0);
        var bytes = sound.SampleFrames * sizeof(short) * sound.Channels;
        var reason = sound.UnavailableReason ?? (bytes > limits.MaximumAudioBytes
            ? $"'{file.Name}': its sound exceeds the movie audio limit."
            : null);
        if (reason is not null)
        {
            return (new DecodedMediaTrack(id, DecodedMediaKind.Audio, codec, false, UnsupportedReason: reason,
                NativeIndex: 0), null);
        }

        var track = new DeferredPcmTrack(sound.SampleRate, sound.Channels, bytes,
            () => Mp4Soundtrack.DecodePcmAsync(file, CancellationToken.None));
        return (new DecodedMediaTrack(id, DecodedMediaKind.Audio, codec, true, NativeIndex: 0,
            Audio: new DecodedAudioFormat(sound.SampleRate, sound.Channels)), track);
    }

    /// <summary>The prepared layout and the file its decoder reads.</summary>
    private sealed record Prepared(ClassicVideoLayout Layout, Mp4File File);
}
