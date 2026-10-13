// Adapts the ORIGINAL CLEAN-ROOM Interplay MVE decoder in this directory (InterplayMveDecoder) to Shared's
// decoded-media contract. It decodes nothing itself, and NO FFmpeg- or libav-derived code or other third-party MVE
// implementation was consulted, read, copied or paraphrased for it.

using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Media.Video;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Media.Audio;

namespace BethesdaMultitool.Core.Formats.Interplay;

/// <summary>
///     Plays a Fallout or Fallout 2 Interplay MVE through the clean-room <see cref="InterplayMveDecoder" />: one frame
///     per display tick (send-buffer opcode) at the timer's exact period, and the default audio stream as its decoder
///     produces it.
/// </summary>
/// <remarks>
///     <para>
///         The video frames are the legacy clip's display ticks: a tick shows the frame most recently decoded, so a
///         repeated tick repeats it, and a tick before the first decode shows the decoder's blank buffer through its black
///         palette, here opaque black (the legacy clip returns zero alpha there; no retail movie has such a tick).
///     </para>
///     <para>
///         Timing: one tick lasts rate x subdivision microseconds from the timer opcode, which is ten times that many
///         100-nanosecond ticks, exactly. Audio starts with the first display: the player buffers the audio-only preroll
///         chunks and starts audio (0x04) in the same chunk as the first display (0x07), so audio sample frame 0 plays at
///         time zero. Measured on all 25 retail movies with audio (11 in Fallout's MASTER.DAT, 13 in Fallout 2's
///         master.dat and the Fallout CD's ENGAGE.MVE): the preroll before the first display is exactly the 0x03
///         opcode's buffer size (88,280 bytes, 88,196 for CATHEXP.MVE, one second), 0x04 precedes that display in its
///         chunk every time, and the track ends 0.93 seconds after the last tick.
///     </para>
///     <para>
///         The strict profile declines a stream this decoder cannot represent: no display tick, no timer or a timer that
///         changes, a video buffer whose size changes, or a palette opcode between a decode and a later display with no
///         decode between them (the decoder applies palettes only when it decodes). None occurs on retail. Audio that
///         is re-initialized (two retail movies, ENGAGE.MVE and OVRINTRO.MVE, carry two 0x03 opcodes and so two prerolls
///         whose alignment is not established), DPCM that is not 16-bit, or a frame of partial samples is described as
///         unsupported instead, and the video still plays.
///     </para>
///     <para>
///         Seeking is Replay: frames are coded against their predecessors with no keyframes, so a backward seek replays
///         from the first decode, one decode at a time with cancellation between them; the audio, decoded whole before
///         playback within the audio limit, is indexed. The encoded array is retained until retirement.
///     </para>
/// </remarks>
internal sealed class InterplayMveDecodedMediaDecoder : ClassicDecodedMediaDecoder
{
    /// <summary>The second half of the reason a re-initialized soundtrack is not decoded.</summary>
    private const string LaterPreroll = "the alignment of a later preroll is not established.";

    private InterplayMveDecoder? _decoder;
    private int[] _ticks;
    private byte[]? _black;
    private byte[]? _rendered;
    private int _renderedFrame = -1;

    /// <summary>Validates and prepares an Interplay MVE before taking ownership of the optional retained input.</summary>
    /// <param name="encoded">The whole file; retained until retirement and never changed by the caller.</param>
    /// <param name="name">The source label used in diagnostics and the track label.</param>
    /// <param name="occurrenceId">The caller's stable identity of this movie occurrence.</param>
    /// <param name="limits">Admission limits, or the defaults.</param>
    /// <param name="retainedInput">A source lease transferred only when construction succeeds.</param>
    /// <param name="cancellationToken">Cancels preparation before ownership is transferred.</param>
    /// <exception cref="InvalidDataException">The bytes are not an Interplay MVE or its container does not walk.</exception>
    /// <exception cref="NotSupportedException">The stream or a limit is outside the strict profile.</exception>
    internal InterplayMveDecodedMediaDecoder(byte[] encoded, string name, string occurrenceId,
        ClassicVideoDecodeLimits? limits = null, IAsyncDisposable? retainedInput = null,
        CancellationToken cancellationToken = default)
        : this(Prepare(encoded, name, occurrenceId, limits ?? new ClassicVideoDecodeLimits(), cancellationToken),
            retainedInput)
    {
    }

    private InterplayMveDecodedMediaDecoder(Prepared prepared, IAsyncDisposable? retainedInput)
        : base(prepared.Layout, retainedInput)
    {
        _decoder = prepared.Decoder;
        _ticks = prepared.Ticks;
    }

    /// <summary>The live decoder; retirement has not happened while the base calls in.</summary>
    private InterplayMveDecoder Decoder =>
        _decoder ?? throw new ObjectDisposedException(nameof(InterplayMveDecodedMediaDecoder));

    /// <inheritdoc />
    protected override ReadOnlyMemory<byte> RenderFrame(int frame, CancellationToken cancellationToken)
    {
        var decoded = _ticks[frame];
        var decoder = Decoder;
        if (decoded < 0)
        {
            return _black ??= Black(decoder.Width, decoder.Height);
        }

        if (decoded == _renderedFrame && _rendered is { } repeated)
        {
            return repeated;
        }

        Advance(decoded, cancellationToken);
        _rendered = decoder.CurrentFrameRgba();
        _renderedFrame = decoded;
        return _rendered;
    }

    /// <inheritdoc />
    protected override void Reposition(int frame, bool discardState, CancellationToken cancellationToken)
    {
        if (discardState)
        {
            Decoder.Reset();
            _rendered = null;
            _renderedFrame = -1;
        }

        var decoded = _ticks[frame];
        if (decoded >= 0)
        {
            Advance(decoded, cancellationToken);
        }
    }

    /// <inheritdoc />
    protected override void ReleaseDecoder()
    {
        _decoder = null;
        _ticks = [];
        _black = null;
        _rendered = null;
        _renderedFrame = -1;
    }

    /// <summary>Opaque black at the buffer's size: the blank buffer through the decoder's black initial palette.</summary>
    private static byte[] Black(int width, int height)
    {
        var rgba = new byte[checked(width * height * 4)];
        for (var alpha = 3; alpha < rgba.Length; alpha += 4)
        {
            rgba[alpha] = 255;
        }

        return rgba;
    }

    /// <summary>
    ///     Leaves the decoder on decoded frame <paramref name="target" />: forward from where it is, or from the start
    ///     after a reset when the target lies behind it, as <see cref="InterplayMveDecoder.SeekToFrame" /> does.
    /// </summary>
    private void Advance(int target, CancellationToken cancellationToken)
    {
        var decoder = Decoder;
        if (decoder.CurrentFrame > target)
        {
            decoder.Reset();
        }

        while (decoder.CurrentFrame < target)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!decoder.DecodeNextFrame())
            {
                throw new InvalidDataException($"'{decoder.Name}' ended before decoded frame {target}.");
            }
        }
    }

    /// <summary>Applies the strict profile and builds the tracks, the timeline, the PCM and the decoder.</summary>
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
            throw new NotSupportedException($"'{name}' exceeds the encoded MVE limit.");
        }

        if (!InterplayMveFile.IsMveFile(encoded))
        {
            throw new InvalidDataException($"'{name}' does not open with the '{InterplayMveFile.Signature}' signature.");
        }

        var decoder = new InterplayMveDecoder(encoded, name);
        cancellationToken.ThrowIfCancellationRequested();
        var ticks = decoder.DisplayTicks.ToArray();
        if (ticks.Length == 0)
        {
            throw new NotSupportedException($"'{name}' sends no buffer to the screen.");
        }

        if (ticks.Length > limits.MaximumFrames || (long)decoder.Width * decoder.Height > limits.MaximumCanvasPixels)
        {
            throw new NotSupportedException($"'{name}' exceeds the MVE frame or canvas limit.");
        }

        var census = Census(encoded, name, decoder, cancellationToken);
        var timeline = ClassicFrameTimeline.Uniform(ticks.Length, census.TickTicks, 1);
        var video = new DecodedMediaTrack(ClassicVideoTrackIds.Video(occurrenceId), DecodedMediaKind.Video,
            "Interplay.MVE", true, NativeIndex: 0, Label: name, Revision: "8-bit/v3",
            Video: new DecodedVideoFormat(decoder.Width, decoder.Height, decoder.Width, decoder.Height,
                NominalFrameRate: timeline.NominalFrameRate));
        DecodedMediaTrack[] audio = [];
        string? selectedId = null;
        MaterializedPcmTrack? selected = null;
        if (decoder.Audio is { } format)
        {
            var id = ClassicVideoTrackIds.Audio(occurrenceId, 0);
            var revision = string.Create(CultureInfo.InvariantCulture,
                $"{(format.Compressed ? "dpcm" : "pcm")}/{format.BitsPerSample}-bit");
            var reason = AudioUnsupportedReason(format, census, limits);
            if (reason is null)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var pcm = decoder.DecodeAudioPcm();
                if (pcm.LongLength != census.AudioBytes)
                {
                    throw new InvalidDataException($"'{name}' decoded {pcm.LongLength} audio bytes where its opcodes declare {census.AudioBytes}.");
                }

                selected = new MaterializedPcmTrack(pcm, format.SampleRate, format.Channels,
                    format.BitsPerSample == 16 ? PcmSampleEncoding.Signed16LittleEndian : PcmSampleEncoding.Unsigned8);
                selectedId = id;
                audio = [new DecodedMediaTrack(id, DecodedMediaKind.Audio, "Interplay.MVE.Audio", true, NativeIndex: 0,
                    Revision: revision, Audio: selected.Format)];
            }
            else
            {
                audio = [new DecodedMediaTrack(id, DecodedMediaKind.Audio, "Interplay.MVE.Audio", false,
                    UnsupportedReason: reason, NativeIndex: 0, Revision: revision)];
            }
        }

        return new Prepared(new ClassicVideoLayout(video, audio, selectedId, selected, timeline, DecodedMediaSeekKind.Replay),
            decoder, ticks);
    }

    /// <summary>Why the default audio stream is not decoded, or null when it is.</summary>
    private static string? AudioUnsupportedReason(MveAudioFormat format, StreamCensus census, ClassicVideoDecodeLimits limits)
    {
        if (census.AudioInitializations != 1 || census.AudioInitializedAfterDisplay)
        {
            return Invariant(
                $"The movie initializes its audio {census.AudioInitializations} times or after its first display; {LaterPreroll}");
        }

        if (format.SampleRate <= 0)
        {
            return "The audio states no sample rate.";
        }

        if (format.Compressed && format.BitsPerSample != 16)
        {
            return "The audio is DPCM but not 16-bit, which the decoder's DPCM does not produce.";
        }

        if (census.PartialAudioFrames)
        {
            return "An audio opcode holds a partial interleaved sample frame.";
        }

        return census.AudioBytes > limits.MaximumAudioBytes ? "The audio exceeds the decoded audio limit." : null;
    }

    /// <summary>
    ///     Reads the stream's timing, geometry, palette order and default-stream audio lengths through the decoder's own
    ///     opcode walk, declining what the decoder cannot represent.
    /// </summary>
    private static StreamCensus Census(byte[] encoded, string name, InterplayMveDecoder decoder,
        CancellationToken cancellationToken)
    {
        uint? rate = null;
        ushort subdivision = 0;
        (ushort Width, ushort Height)? buffer = null;
        var frameBytes = decoder.Audio is { } format ? format.Channels * format.BitsPerSample / 8 : 0;
        var audioInitializations = 0;
        var audioInitializedAfterDisplay = false;
        var displays = 0;
        var decoded = false;
        var palettePending = false;
        var partialAudioFrames = false;
        long audioBytes = 0;
        var visited = 0;
        foreach (var (opcode, _, offset, length) in decoder.EnumerateOpcodes())
        {
            if ((++visited & 4095) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            switch (opcode)
            {
                case InterplayMveDecoder.TimerOpcode when length >= 6:
                {
                    var tickRate = BinaryPrimitives.ReadUInt32LittleEndian(encoded.AsSpan(offset));
                    var tickSubdivision = BinaryPrimitives.ReadUInt16LittleEndian(encoded.AsSpan(offset + 4));
                    if (rate is null)
                    {
                        (rate, subdivision) = (tickRate, tickSubdivision);
                    }
                    else if (rate != tickRate || subdivision != tickSubdivision)
                    {
                        throw new NotSupportedException($"'{name}' changes its timer mid-stream.");
                    }

                    break;
                }

                case InterplayMveDecoder.AudioInitOpcode when length >= 8:
                    audioInitializations++;
                    audioInitializedAfterDisplay |= displays > 0;
                    break;
                case InterplayMveDecoder.VideoBuffersOpcode when length >= 4:
                {
                    var size = (BinaryPrimitives.ReadUInt16LittleEndian(encoded.AsSpan(offset)),
                        BinaryPrimitives.ReadUInt16LittleEndian(encoded.AsSpan(offset + 2)));
                    if (buffer is { } first && first != size)
                    {
                        throw new NotSupportedException($"'{name}' changes its video buffer size mid-stream.");
                    }

                    buffer = size;
                    break;
                }

                case InterplayMveDecoder.AudioDataOpcode or InterplayMveDecoder.AudioSilenceOpcode when length >= 6:
                {
                    var mask = BinaryPrimitives.ReadUInt16LittleEndian(encoded.AsSpan(offset + 2));
                    if ((mask & InterplayMveDecoder.DefaultAudioStreamMask) != 0 && frameBytes > 0)
                    {
                        var pcmLength = BinaryPrimitives.ReadUInt16LittleEndian(encoded.AsSpan(offset + 4));
                        audioBytes += pcmLength;
                        partialAudioFrames |= pcmLength % frameBytes != 0;
                    }

                    break;
                }

                case InterplayMveFile.PaletteOpcode:
                    palettePending = decoded;
                    break;
                case InterplayMveDecoder.VideoDataOpcode:
                    decoded = true;
                    palettePending = false;
                    break;
                case InterplayMveDecoder.SendBufferOpcode:
                    if (palettePending)
                    {
                        throw new NotSupportedException(
                            $"'{name}' changes its palette between a decode and a display, which the decoder does not show.");
                    }

                    displays++;
                    break;
            }
        }

        if (rate is not { } period || (long)period * subdivision == 0)
        {
            throw new NotSupportedException($"'{name}' states no positive timer period.");
        }

        // A tick is rate x subdivision microseconds; one microsecond is ten 100-nanosecond ticks.
        return new StreamCensus((long)period * subdivision * 10, audioInitializations, audioInitializedAfterDisplay,
            audioBytes, partialAudioFrames);
    }

    /// <summary>Formats a reason without the current culture.</summary>
    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    /// <summary>The stream facts the timing and audio admission depend on.</summary>
    private sealed record StreamCensus(long TickTicks, int AudioInitializations, bool AudioInitializedAfterDisplay,
        long AudioBytes, bool PartialAudioFrames);

    /// <summary>The prepared layout, the decoder that renders it and the decoded frame each display tick shows.</summary>
    private sealed record Prepared(ClassicVideoLayout Layout, InterplayMveDecoder Decoder, int[] Ticks);
}
