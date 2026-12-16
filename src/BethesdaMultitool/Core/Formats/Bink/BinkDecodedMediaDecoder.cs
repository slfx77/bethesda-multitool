// Adapts the ORIGINAL CLEAN-ROOM Bink decoder in this directory (BinkFile, BinkVideoDecoder) to Shared's decoded-media
// contract. It decodes nothing itself (the sound goes to the FFmpeg program), and NO FFmpeg- or libav-derived code or
// other third-party Bink implementation was consulted, read, copied or paraphrased for it.

using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Media.Video;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Formats.Bink;

/// <summary>
///     Plays a <c>BIKi</c> movie: the pictures through the clean-room <see cref="BinkVideoDecoder" /> at the header's
///     exact rational rate, and the first sound track through <see cref="BinkSoundtrack" />.
/// </summary>
/// <remarks>
///     <para>
///         Admission is strict and decided before anything is decoded: the content probe and the header, the
///         <c>BIKi</c> coding without alpha or grayscale planes (what the decoder implements), a positive rate, the
///         limits, and on every frame the container arithmetic the decoder later relies on (the audio packets and the
///         Y-plane length land inside the frame). A bitstream error inside a plane can still only surface while that
///         frame decodes, as a read failure.
///     </para>
///     <para>
///         A track this build does not decode keeps its place in the list with the reason, and the pictures play. The
///         sound is decoded whole when its first sample is wanted, so a poster costs none.
///     </para>
///     <para>
///         Seeking is Replay: Bink frames are coded against their predecessor, so a seek replays from the keyframe at or
///         before the target, exactly as the decoder's own <see cref="BinkVideoDecoder.DecodeFrame" /> does, but one
///         frame at a time so cancellation lands between frames. Every retail movie flags only frame 0.
///     </para>
///     <para>
///         The encoded array is retained, not copied, until retirement; the caller must not change it.
///     </para>
/// </remarks>
internal sealed class BinkDecodedMediaDecoder : ClassicDecodedMediaDecoder
{
    private BinkVideoDecoder? _decoder;
    private int _decodedFrame = -1;

    /// <summary>Validates and prepares a Bink movie before taking ownership of the optional retained input.</summary>
    /// <param name="encoded">The whole file; retained until retirement and never changed by the caller.</param>
    /// <param name="name">The source label used in diagnostics and the track label.</param>
    /// <param name="occurrenceId">The caller's stable identity of this movie occurrence.</param>
    /// <param name="limits">Admission limits, or the defaults.</param>
    /// <param name="retainedInput">A source lease transferred only when construction succeeds.</param>
    /// <param name="cancellationToken">Cancels preparation before ownership is transferred.</param>
    /// <exception cref="InvalidDataException">The bytes are not a Bink movie or a frame does not tile.</exception>
    /// <exception cref="NotSupportedException">The coding, the rate or a limit is outside the strict profile.</exception>
    internal BinkDecodedMediaDecoder(byte[] encoded, string name, string occurrenceId,
        ClassicVideoDecodeLimits? limits = null, IAsyncDisposable? retainedInput = null,
        CancellationToken cancellationToken = default)
        : this(Prepare(encoded, name, occurrenceId, limits ?? new ClassicVideoDecodeLimits(), cancellationToken),
            retainedInput)
    {
    }

    private BinkDecodedMediaDecoder(Prepared prepared, IAsyncDisposable? retainedInput)
        : base(prepared.Layout, retainedInput)
    {
        _decoder = prepared.Decoder;
    }

    /// <summary>The live decoder; retirement has not happened while the base calls in.</summary>
    private BinkVideoDecoder Decoder => _decoder ?? throw new ObjectDisposedException(nameof(BinkDecodedMediaDecoder));

    /// <inheritdoc />
    protected override ReadOnlyMemory<byte> RenderFrame(int frame, CancellationToken cancellationToken)
    {
        Prime(frame, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var rgba = Decoder.DecodeFrameRgba(frame);
        _decodedFrame = frame;
        return rgba;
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
    }

    /// <summary>
    ///     Leaves the decoder one frame short of <paramref name="target" />: forward from where it is when that is at or
    ///     before the target, else reset and replay from the keyframe at or before the target. This is the decoder's own
    ///     policy in <see cref="BinkVideoDecoder.DecodeFrame" />, run one frame per call with cancellation between frames.
    /// </summary>
    private void Prime(int target, CancellationToken cancellationToken)
    {
        var decoder = Decoder;
        if (_decodedFrame >= 0 && _decodedFrame == target - 1)
        {
            return;
        }

        var first = _decodedFrame + 1;
        if (_decodedFrame < 0 || _decodedFrame >= target)
        {
            decoder.Reset();
            _decodedFrame = -1;
            first = decoder.PrecedingKeyFrame(target);
        }

        for (var frame = first; frame < target; frame++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            decoder.DecodeFrame(frame);
            _decodedFrame = frame;
        }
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
            throw new NotSupportedException($"'{name}' exceeds the encoded Bink limit.");
        }

        if (!BinkFile.IsBink(encoded))
        {
            throw new InvalidDataException($"'{name}' is not a Bink movie: its header and frame table do not tile the file.");
        }

        var file = BinkFile.Parse(encoded, name);
        if (!file.IsDecodableVideo)
        {
            throw new NotSupportedException(
                $"'{name}' is {file.Magic} with flags 0x{file.Flags:X8}; only BIKi without alpha or grayscale planes decodes.");
        }

        if (file.FrameCount > limits.MaximumFrames || (long)file.Width * file.Height > limits.MaximumCanvasPixels)
        {
            throw new NotSupportedException($"'{name}' exceeds the Bink frame or canvas limit.");
        }

        if (file.FrameRateDividend == 0 || file.FrameRateDivisor == 0)
        {
            throw new NotSupportedException($"'{name}' states no positive frame rate.");
        }

        for (var frame = 0; frame < file.FrameCount; frame++)
        {
            if ((frame & 1023) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var start = file.VideoStart(frame);
            var end = file.FrameEnd(frame);
            if (start + 4 > end)
            {
                throw new InvalidDataException($"'{name}' frame {frame} has no video payload.");
            }

            var lumaLength = BinaryPrimitives.ReadUInt32LittleEndian(encoded.AsSpan(start));
            if (lumaLength < 4 || lumaLength > (uint)(end - start))
            {
                throw new InvalidDataException($"'{name}' frame {frame}'s Y plane length ({lumaLength}) leaves the frame.");
            }
        }

        // One frame lasts divisor / dividend seconds: that many ticks times 10,000,000, over the dividend.
        var timeline = ClassicFrameTimeline.Uniform(file.FrameCount,
            (long)file.FrameRateDivisor * TimeSpan.TicksPerSecond, file.FrameRateDividend);
        var video = new DecodedMediaTrack(ClassicVideoTrackIds.Video(occurrenceId), DecodedMediaKind.Video, "RAD.Bink",
            true, NativeIndex: 0, Label: name, Revision: file.Magic,
            Video: new DecodedVideoFormat(file.Width, file.Height, file.Width, file.Height,
                NominalFrameRate: timeline.NominalFrameRate));
        DeferredPcmTrack? sound = null;
        var audio = new DecodedMediaTrack[file.AudioTracks.Count];
        for (var index = 0; index < audio.Length; index++)
        {
            var header = file.AudioTracks[index];
            var inspected = BinkSoundtrack.Inspect(file, index, cancellationToken);
            var reason = inspected.UnsupportedReason
                         ?? (inspected.PcmBytes > limits.MaximumAudioBytes
                             ? $"The sound of '{name}' exceeds the movie audio limit."
                             : null);
            if (index == BinkSoundtrack.PlayedTrack && reason is null)
            {
                sound = new DeferredPcmTrack(header.SampleRate, header.Channels, inspected.PcmBytes,
                    () => BinkSoundtrack.DecodePcmAsync(file, inspected, CancellationToken.None));
            }

            var id = header.Id.ToString(CultureInfo.InvariantCulture);
            audio[index] = new DecodedMediaTrack(ClassicVideoTrackIds.Audio(occurrenceId, index),
                DecodedMediaKind.Audio, "RAD.BinkAudio", reason is null, UnsupportedReason: reason,
                NativeIndex: index, NativeId: id, Label: "Track " + id,
                Audio: reason is null ? new DecodedAudioFormat(header.SampleRate, header.Channels) : null);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var decoder = new BinkVideoDecoder(file);
        cancellationToken.ThrowIfCancellationRequested();
        var selected = sound is null ? null : audio[BinkSoundtrack.PlayedTrack].Id;
        return new Prepared(
            new ClassicVideoLayout(video, audio, selected, sound, timeline, DecodedMediaSeekKind.Replay), decoder);
    }

    /// <summary>The prepared layout and the decoder that renders it.</summary>
    private sealed record Prepared(ClassicVideoLayout Layout, BinkVideoDecoder Decoder);
}
