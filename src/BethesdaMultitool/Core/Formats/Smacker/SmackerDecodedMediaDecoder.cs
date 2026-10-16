// Adapts the ORIGINAL CLEAN-ROOM Smacker decoder in this directory (SmackerFile, SmackerVideoDecoder,
// SmackerAudioDecoder) to Shared's decoded-media contract. It decodes nothing itself, and NO FFmpeg- or libav-derived
// code or other third-party Smacker implementation was consulted, read, copied or paraphrased for it.

using System.Globalization;
using BethesdaMultitool.Core.Media.Video;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Formats.Smacker;

/// <summary>
///     Plays a Smacker movie through the clean-room <see cref="SmackerVideoDecoder" /> and, for its first present audio
///     track the strict profile admits, <see cref="SmackerAudioDecoder" />.
/// </summary>
/// <remarks>
///     <para>
///         Frames are the persistent indexed canvas shown as the movie's player shows it (<see cref="Presentation" />,
///         resolved once from the <see cref="SmackerPlayback" /> the caller passes and the header): as stored,
///         line-doubled, or black-line interlaced with palette index 0 on the odd lines, through
///         <see cref="SmackerPresentation.ExpandRows" />, the expansion <c>video export</c> and the gallery's poster use
///         too, and then through the persistent palette with opaque alpha. Redguard's retail install shows its 640x240
///         movies at 640x480 with black lines, the Steam install line-doubled; a caller that names no source gets RAD's
///         header rule (<see cref="SmackerPlayback.Format" />).
///     </para>
///     <para>
///         Timing is the header's rate field exactly: a negative field is -field x 100 ticks per frame (100,000 / -field
///         frames per second), a positive one field milliseconds. A zero field, which states no rate (the retired
///         frame-timer clip assumed a conventional 10 fps), is declined, as is <c>SMK4</c>, which no retail movie verifies.
///     </para>
///     <para>
///         The first admitted audio track plays from the movie's origin through its chunks in frame order (see
///         <see cref="SmackerPcmTrack" />); any other present track is described with the reason it is not played.
///         Seeking is Replay: no retail frame is a keyframe and every frame inherits the palette, so a backward seek
///         replays from frame 0, one frame at a time with cancellation between frames, while the audio cursor moves
///         through its chunk index.
///     </para>
///     <para>
///         The encoded array is retained, not copied, until retirement; the caller must not change it.
///     </para>
/// </remarks>
internal sealed class SmackerDecodedMediaDecoder : ClassicDecodedMediaDecoder
{
    private SmackerFile? _file;
    private SmackerVideoDecoder? _decoder;
    private byte[] _rgba;

    /// <summary>
    ///     Validates and prepares a Smacker movie under RAD's header rule (<see cref="SmackerPlayback.Format" />), for a
    ///     caller that names no source, before taking ownership of the optional retained input.
    /// </summary>
    /// <param name="encoded">The whole file; retained until retirement and never changed by the caller.</param>
    /// <param name="name">The source label used in diagnostics and the track label.</param>
    /// <param name="occurrenceId">The caller's stable identity of this movie occurrence.</param>
    /// <param name="limits">Admission limits, or the defaults.</param>
    /// <param name="retainedInput">A source lease transferred only when construction succeeds.</param>
    /// <param name="cancellationToken">Cancels preparation before ownership is transferred.</param>
    /// <exception cref="InvalidDataException">The bytes are not a Smacker movie or a frame's chunks overrun it.</exception>
    /// <exception cref="NotSupportedException">The revision, the rate or a limit is outside the strict profile.</exception>
    internal SmackerDecodedMediaDecoder(byte[] encoded, string name, string occurrenceId,
        ClassicVideoDecodeLimits? limits = null, IAsyncDisposable? retainedInput = null,
        CancellationToken cancellationToken = default)
        : this(encoded, name, occurrenceId, SmackerPlayback.Format, limits, retainedInput, cancellationToken)
    {
    }

    /// <summary>
    ///     Validates and prepares a Smacker movie shown as <paramref name="playback" />'s player shows it, before taking
    ///     ownership of the optional retained input.
    /// </summary>
    /// <param name="encoded">The whole file; retained until retirement and never changed by the caller.</param>
    /// <param name="name">The source label used in diagnostics and the track label.</param>
    /// <param name="occurrenceId">The caller's stable identity of this movie occurrence.</param>
    /// <param name="playback">The player the movie's source chose (<c>SmackerPlaybackRouting</c>, Core/Formats/Classic).</param>
    /// <param name="limits">Admission limits, or the defaults.</param>
    /// <param name="retainedInput">A source lease transferred only when construction succeeds.</param>
    /// <param name="cancellationToken">Cancels preparation before ownership is transferred.</param>
    /// <exception cref="InvalidDataException">The bytes are not a Smacker movie or a frame's chunks overrun it.</exception>
    /// <exception cref="NotSupportedException">The revision, the rate or a limit is outside the strict profile.</exception>
    internal SmackerDecodedMediaDecoder(byte[] encoded, string name, string occurrenceId, SmackerPlayback playback,
        ClassicVideoDecodeLimits? limits = null, IAsyncDisposable? retainedInput = null,
        CancellationToken cancellationToken = default)
        : this(Prepare(encoded, name, occurrenceId, playback, limits ?? new ClassicVideoDecodeLimits(),
            cancellationToken), retainedInput)
    {
    }

    private SmackerDecodedMediaDecoder(Prepared prepared, IAsyncDisposable? retainedInput)
        : base(prepared.Layout, retainedInput)
    {
        _file = prepared.File;
        _decoder = prepared.Decoder;
        Presentation = prepared.Presentation;
        _rgba = new byte[checked(prepared.File.Width * prepared.Presentation.DisplayHeight(prepared.File.Height) * 4)];
    }

    /// <summary>How the frames are shown, and why: kept after retirement, since it holds no movie data.</summary>
    internal SmackerPresentation Presentation { get; }

    /// <summary>The live decoder; retirement has not happened while the base calls in.</summary>
    private SmackerVideoDecoder Decoder => _decoder ?? throw new ObjectDisposedException(nameof(SmackerDecodedMediaDecoder));

    /// <summary>The live container; retirement has not happened while the base calls in.</summary>
    private SmackerFile File => _file ?? throw new ObjectDisposedException(nameof(SmackerDecodedMediaDecoder));

    /// <inheritdoc />
    protected override ReadOnlyMemory<byte> RenderFrame(int frame, CancellationToken cancellationToken)
    {
        Advance(frame, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var decoder = Decoder;
        var file = File;
        decoder.DecodeNext();
        var indices = SmackerPresentation.ExpandRows(decoder.GetFrameIndices(), file.Width, file.Height,
            Presentation.Mode);
        var palette = decoder.PaletteRgb;
        for (var pixel = 0; pixel < indices.Length; pixel++)
        {
            var entry = indices[pixel] * 3;
            var at = pixel * 4;
            _rgba[at] = palette[entry];
            _rgba[at + 1] = palette[entry + 1];
            _rgba[at + 2] = palette[entry + 2];
            _rgba[at + 3] = 255;
        }

        return _rgba;
    }

    /// <inheritdoc />
    protected override void Reposition(int frame, bool discardState, CancellationToken cancellationToken)
    {
        if (discardState)
        {
            Decoder.Reset();
        }

        Advance(frame, cancellationToken);
    }

    /// <inheritdoc />
    protected override void ReleaseDecoder()
    {
        _decoder = null;
        _file = null;
        _rgba = [];
    }

    /// <summary>
    ///     Leaves the decoder about to decode <paramref name="target" />: forward from its position, or from frame 0 after
    ///     a reset when the target lies behind it, as <see cref="SmackerVideoDecoder.DecodeFrame" /> does.
    /// </summary>
    private void Advance(int target, CancellationToken cancellationToken)
    {
        var decoder = Decoder;
        if (decoder.NextFrame > target)
        {
            decoder.Reset();
        }

        while (decoder.NextFrame < target)
        {
            cancellationToken.ThrowIfCancellationRequested();
            decoder.DecodeNext();
        }
    }

    /// <summary>Applies the strict profile and builds the tracks, the timeline, the audio index and the decoder.</summary>
    private static Prepared Prepare(byte[] encoded, string name, string occurrenceId, SmackerPlayback playback,
        ClassicVideoDecodeLimits limits, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(encoded);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(occurrenceId);
        ArgumentNullException.ThrowIfNull(playback);
        ArgumentNullException.ThrowIfNull(limits);
        limits.Validate();
        cancellationToken.ThrowIfCancellationRequested();
        if (encoded.Length > limits.MaximumEncodedBytes)
        {
            throw new NotSupportedException($"'{name}' exceeds the encoded Smacker limit.");
        }

        if (!SmackerFile.IsSmacker(encoded))
        {
            throw new InvalidDataException($"'{name}' is not a Smacker movie: bad magic, or its frames do not tile the file.");
        }

        var file = SmackerFile.Parse(encoded, name);
        if (!string.Equals(file.Magic, "SMK2", StringComparison.Ordinal))
        {
            throw new NotSupportedException($"'{name}' is {file.Magic}; only SMK2, the revision the retail movies verify, is admitted.");
        }

        if (file.FrameRateField == 0)
        {
            throw new NotSupportedException($"'{name}' states no frame rate (its rate field is zero).");
        }

        var presentation = SmackerPresentation.Resolve(playback, file.Flags);
        var displayHeight = presentation.DisplayHeight(file.Height);
        if (file.FrameCount > limits.MaximumFrames || (long)file.Width * displayHeight > limits.MaximumCanvasPixels)
        {
            throw new NotSupportedException($"'{name}' exceeds the Smacker frame or canvas limit.");
        }

        // The palette and audio chunks of every playable frame must tile inside it, as each decode requires.
        for (var frame = 0; frame < file.FrameCount; frame++)
        {
            if ((frame & 1023) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            _ = file.GetFrameLayout(frame);
        }

        var timeline = file.FrameRateField < 0
            ? ClassicFrameTimeline.Uniform(file.FrameCount, -(long)file.FrameRateField * 100, 1)
            : ClassicFrameTimeline.Uniform(file.FrameCount, (long)file.FrameRateField * TimeSpan.TicksPerMillisecond, 1);
        var video = new DecodedMediaTrack(ClassicVideoTrackIds.Video(occurrenceId), DecodedMediaKind.Video, "RAD.Smacker",
            true, NativeIndex: 0, Label: name, Revision: file.Magic,
            Video: new DecodedVideoFormat(file.Width, displayHeight, file.Width, displayHeight,
                NominalFrameRate: timeline.NominalFrameRate));
        var audio = new List<DecodedMediaTrack>();
        string? selectedId = null;
        SmackerPcmTrack? selected = null;
        for (var slot = 0; slot < SmackerFile.TrackCount; slot++)
        {
            var descriptor = file.AudioTracks[slot];
            if (!descriptor.IsPresent)
            {
                continue;
            }

            var id = ClassicVideoTrackIds.Audio(occurrenceId, slot);
            var revision = string.Create(CultureInfo.InvariantCulture,
                $"{(descriptor.IsCompressed ? "huffman-dpcm" : "raw")}/{descriptor.BitsPerSample}-bit");
            string? reason = "One Smacker audio track plays with the video, and an earlier track is selected.";
            var pcm = selectedId is null ? SmackerPcmTrack.TryIndex(file, slot, limits, cancellationToken, out reason) : null;
            if (pcm is not null)
            {
                selectedId = id;
                selected = pcm;
                audio.Add(new DecodedMediaTrack(id, DecodedMediaKind.Audio, "RAD.SmackerAudio", true, NativeIndex: slot,
                    Revision: revision, Audio: pcm.Format));
            }
            else
            {
                audio.Add(new DecodedMediaTrack(id, DecodedMediaKind.Audio, "RAD.SmackerAudio", false, UnsupportedReason: reason,
                    NativeIndex: slot, Revision: revision));
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var decoder = new SmackerVideoDecoder(file);
        return new Prepared(
            new ClassicVideoLayout(video, [.. audio], selectedId, selected, timeline, DecodedMediaSeekKind.Replay),
            file, decoder, presentation);
    }

    /// <summary>The prepared layout, the container, the decoder that renders it and how its frames are shown.</summary>
    private sealed record Prepared(ClassicVideoLayout Layout, SmackerFile File, SmackerVideoDecoder Decoder,
        SmackerPresentation Presentation);
}
