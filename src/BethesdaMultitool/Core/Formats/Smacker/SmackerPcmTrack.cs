// Adapts the ORIGINAL CLEAN-ROOM Smacker audio decoder in this directory (SmackerAudioDecoder) to a PCM cursor. It
// decodes nothing itself, and NO FFmpeg- or libav-derived code or other third-party Smacker implementation was
// consulted, read, copied or paraphrased for it.

using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Media.Video;
using Slfx77.Multitool.Media.Audio;

namespace BethesdaMultitool.Core.Formats.Smacker;

/// <summary>
///     One Smacker audio track decoded a chunk at a time: an index of every non-empty chunk's place in the track,
///     built from the chunks' own headers, and <see cref="SmackerAudioDecoder.Decode" /> run on the one chunk a read
///     needs. Each chunk carries its own trees and base sample, so any chunk decodes alone and seeking is indexed.
/// </summary>
/// <remarks>
///     The track starts at the movie's origin and runs through the chunks in frame order with no gaps: the first frame
///     carries the lead (about a second on every retail movie) and the next frames carry none, which is how its total
///     comes to within a millisecond of the video's end on all 16 retail tracks.
/// </remarks>
internal sealed class SmackerPcmTrack : ClassicPcmTrack
{
    private readonly bool _compressed;
    private byte[] _bytes;
    private SmackerByteRange[] _chunks;
    private long[] _starts;
    private int _cachedChunk = -1;
    private byte[] _cached = [];

    private SmackerPcmTrack(byte[] bytes, SmackerAudioTrack descriptor, SmackerByteRange[] chunks, long[] starts)
        : base(descriptor.SampleRate, descriptor.Channels,
            descriptor.Is16Bit ? PcmSampleEncoding.Signed16LittleEndian : PcmSampleEncoding.Unsigned8, starts[^1])
    {
        _bytes = bytes;
        _compressed = descriptor.IsCompressed;
        _chunks = chunks;
        _starts = starts;
    }

    /// <summary>
    ///     Indexes a present track, or explains why it is not decoded. A compressed chunk's PCM length is its own
    ///     unpacked-size word, and its first three bits say whether it holds data and in what layout; a raw chunk's PCM is
    ///     the bytes after its length word. Every chunk must keep the header's layout and hold whole sample frames.
    /// </summary>
    /// <param name="file">The parsed movie.</param>
    /// <param name="track">The track slot, 0 to 6.</param>
    /// <param name="limits">The admission limits; the track's total PCM bytes are bounded by the audio limit.</param>
    /// <param name="cancellationToken">Cancels indexing.</param>
    /// <param name="unsupportedReason">Why the track is not decoded, when the result is null.</param>
    /// <returns>The indexed track, or null with a reason.</returns>
    internal static SmackerPcmTrack? TryIndex(SmackerFile file, int track, ClassicVideoDecodeLimits limits,
        CancellationToken cancellationToken, out string? unsupportedReason)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(limits);
        var descriptor = file.AudioTracks[track];
        if (descriptor.SampleRate <= 0)
        {
            unsupportedReason = "The track states no sample rate.";
            return null;
        }

        var frameBytes = descriptor.Channels * descriptor.BitsPerSample / 8;
        var chunks = new List<SmackerByteRange>();
        var starts = new List<long> { 0 };
        long totalBytes = 0;
        for (var frame = 0; frame < file.FrameCount; frame++)
        {
            if ((frame & 1023) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            if (!file.HasAudio(frame, track))
            {
                continue;
            }

            var range = file.GetFrameLayout(frame).Audio[track];
            var pcmBytes = ChunkPcmBytes(file, descriptor, range, frame, out unsupportedReason);
            if (unsupportedReason is not null)
            {
                return null;
            }

            if (pcmBytes % frameBytes != 0)
            {
                unsupportedReason = Invariant($"Frame {frame}'s audio chunk holds {pcmBytes} bytes, not whole {frameBytes}-byte sample frames.");
                return null;
            }

            totalBytes += pcmBytes;
            if (totalBytes > limits.MaximumAudioBytes)
            {
                unsupportedReason = "The track exceeds the decoded audio limit.";
                return null;
            }

            if (pcmBytes > 0)
            {
                chunks.Add(range);
                starts.Add(starts[^1] + pcmBytes / frameBytes);
            }
        }

        unsupportedReason = null;
        return new SmackerPcmTrack(file.Bytes, descriptor, [.. chunks], [.. starts]);
    }

    /// <inheritdoc />
    internal override void Release()
    {
        _bytes = [];
        _chunks = [];
        _starts = [0];
        _cached = [];
        _cachedChunk = -1;
    }

    /// <inheritdoc />
    protected override ReadOnlySpan<byte> Encoded(long firstFrame, int maximumFrames, CancellationToken cancellationToken)
    {
        var found = Array.BinarySearch(_starts, firstFrame);
        var chunk = found >= 0 ? found : ~found - 1;
        if (chunk < 0 || chunk >= _chunks.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(firstFrame), firstFrame, "The sample frame lies outside the track.");
        }

        if (chunk != _cachedChunk)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _cached = DecodeChunk(chunk);
            _cachedChunk = chunk;
        }

        var offset = firstFrame - _starts[chunk];
        var frames = (int)Math.Min(maximumFrames, _starts[chunk + 1] - firstFrame);
        return _cached.AsSpan(checked((int)(offset * FrameBytes)), frames * FrameBytes);
    }

    /// <summary>The PCM a chunk yields, read from its header, or a reason the track is not decoded.</summary>
    private static int ChunkPcmBytes(SmackerFile file, SmackerAudioTrack descriptor, SmackerByteRange range, int frame,
        out string? unsupportedReason)
    {
        unsupportedReason = null;
        if (!descriptor.IsCompressed)
        {
            return range.Length - 4;
        }

        if (range.Length < 8)
        {
            unsupportedReason = Invariant($"Frame {frame}'s compressed audio chunk is shorter than its two length words.");
            return 0;
        }

        var unpacked = BinaryPrimitives.ReadUInt32LittleEndian(file.Bytes.AsSpan(range.Offset + 4));
        if (unpacked > 1 << 26)
        {
            unsupportedReason = Invariant($"Frame {frame}'s audio chunk declares an implausible {unpacked} unpacked bytes.");
            return 0;
        }

        // The decoder's first three bits: data present, then stereo, then 16-bit (SmackerAudioDecoder.Decode).
        var reader = new SmackerBitReader(file.Bytes, range.Offset + 8, range.Length - 8);
        if (reader.ReadBit() == 0)
        {
            return 0;
        }

        var stereo = reader.ReadBit() == 1;
        var is16Bit = reader.ReadBit() == 1;
        if (stereo != descriptor.IsStereo || is16Bit != descriptor.Is16Bit)
        {
            unsupportedReason = Invariant($"Frame {frame}'s audio chunk changes the header's channel layout or sample depth.");
            return 0;
        }

        return (int)unpacked;
    }

    /// <summary>Formats a reason without the current culture.</summary>
    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    /// <summary>Decodes one indexed chunk exactly as the legacy whole-track decode does, checking it against the index.</summary>
    private byte[] DecodeChunk(int chunk)
    {
        var range = _chunks[chunk];
        var expected = (_starts[chunk + 1] - _starts[chunk]) * FrameBytes;
        if (!_compressed)
        {
            return _bytes.AsSpan(range.Offset + 4, range.Length - 4).ToArray();
        }

        var decoded = SmackerAudioDecoder.Decode(_bytes, range);
        if (decoded.Pcm.Length != expected || decoded.IsStereo != (Channels == 2) ||
            decoded.Is16Bit != (Encoding == PcmSampleEncoding.Signed16LittleEndian))
        {
            throw new InvalidDataException("A Smacker audio chunk decoded to a different length or layout than its header states.");
        }

        return decoded.Pcm;
    }
}
