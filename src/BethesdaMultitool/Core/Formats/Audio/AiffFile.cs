// Written from the published Audio Interchange File Format specification (Apple Computer, AIFF 1.3, 1989) and the
// EA IFF 85 chunk rules it builds on: big-endian chunk lengths, even-length padding, the COMM and SSND chunks and the
// 80-bit IEEE 754 extended sample rate. No third-party source was consulted or ported.

using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Audio;

/// <summary>
///     An Audio Interchange File Format sound (<c>FORM</c> ... <c>AIFF</c>): the <c>COMM</c> chunk's channels, frames,
///     sample width and 80-bit extended sample rate, and the <c>SSND</c> chunk's samples, which AIFF stores big-endian
///     and signed, converted to what a RIFF/WAVE data chunk holds (little-endian, and unsigned at 8 bits).
///     <para>
///         The Morrowind Xbox discs (2002 and Game of the Year) hold one, FOOT\dirtFOOT\runl2.wav: named .wav, laid out
///         FORM/AIFF with COMM, INST, SSND and APPL chunks; 1 channel, 12,722 frames, 16-bit, 44,100 Hz. Its PC twin is
///         a 22,050 Hz PCM .wav whose samples match every second one of these at lag 0 with r 0.99884 read big-endian;
///         read little-endian, r is 0.041 at lag 0 (0.050 at its best lag, 16). Windows Media Foundation opens no AIFF
///         under any name (0xC00D36C4), so the Assets pane converts this as it converts a VOC, and
///         <c>audio decode</c> writes a PCM .wav.
///     </para>
///     <para>
///         Plain AIFF only: an AIFF-C file (<c>AIFC</c>) names a compression type and is refused, as is a sample width
///         outside 1 to 32 bits. A width that is not whole bytes is kept in its container (AIFF and WAVE both
///         left-justify it), so 12-bit samples come out as 16-bit. The rate is rounded to whole hertz for the WAVE header;
///         <see cref="DeclaredSampleRate" /> keeps the stored value. A sound chunk holding fewer frames than COMM declares
///         gives the frames it holds.
///     </para>
/// </summary>
internal sealed class AiffFile
{
    private AiffFile(string name, Comm comm, int sampleRate, int frames, byte[] samples, List<string> chunkTags)
    {
        Name = name;
        Channels = comm.Channels;
        DeclaredFrameCount = comm.Frames;
        DeclaredBitsPerSample = comm.Bits;
        DeclaredSampleRate = comm.Rate;
        SampleRate = sampleRate;
        BitsPerSample = (comm.Bits + 7) / 8 * 8;
        FrameCount = frames;
        Samples = samples;
        ChunkTags = chunkTags;
    }

    /// <summary>Source name, for messages and the output file's stem.</summary>
    public string Name { get; }

    /// <summary>Channel count, from COMM.</summary>
    public int Channels { get; }

    /// <summary>Sample frames COMM declares.</summary>
    public long DeclaredFrameCount { get; }

    /// <summary>Sample frames the sound chunk holds of them.</summary>
    public int FrameCount { get; }

    /// <summary>The sample width COMM declares, in bits.</summary>
    public int DeclaredBitsPerSample { get; }

    /// <summary>The width of each sample's container in <see cref="Samples" />: whole bytes, 8 to 32 bits.</summary>
    public int BitsPerSample { get; }

    /// <summary>The sample rate COMM stores (an 80-bit extended number), in Hz.</summary>
    public double DeclaredSampleRate { get; }

    /// <summary><see cref="DeclaredSampleRate" /> rounded to whole hertz, as a WAVE header needs it.</summary>
    public int SampleRate { get; }

    /// <summary>The samples as a RIFF/WAVE data chunk holds them: little-endian, unsigned at 8 bits, interleaved.</summary>
    public byte[] Samples { get; }

    /// <summary>The chunk tags after <c>AIFF</c>, in file order (<c>COMM</c>, <c>SSND</c>, ...).</summary>
    public IReadOnlyList<string> ChunkTags { get; }

    /// <summary>Seconds of audio, from the frames held and the rounded rate.</summary>
    public double DurationSeconds => (double)FrameCount / SampleRate;

    /// <summary>True when the bytes open an IFF <c>FORM</c> of type <c>AIFF</c> or <c>AIFC</c>.</summary>
    public static bool IsAiff(ReadOnlySpan<byte> bytes)
    {
        return bytes.Length >= 12
               && bytes[..4].SequenceEqual("FORM"u8)
               && (bytes.Slice(8, 4).SequenceEqual("AIFF"u8) || bytes.Slice(8, 4).SequenceEqual("AIFC"u8));
    }

    /// <summary>Reads COMM and SSND and converts the samples.</summary>
    /// <exception cref="InvalidDataException">Not AIFF, or a chunk is missing or malformed.</exception>
    /// <exception cref="NotSupportedException">An AIFF-C file, or a sample width outside 1 to 32 bits.</exception>
    public static AiffFile Parse(ReadOnlySpan<byte> bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!IsAiff(bytes))
        {
            throw new InvalidDataException($"'{name}' is not an AIFF file.");
        }

        if (bytes.Slice(8, 4).SequenceEqual("AIFC"u8))
        {
            throw new NotSupportedException($"'{name}' is AIFF-C, whose samples may be compressed; only plain AIFF is read.");
        }

        // The FORM length bounds the walk; a file shorter than it declares is walked as far as it goes.
        var end = (int)Math.Min(8L + BinaryPrimitives.ReadUInt32BigEndian(bytes[4..]), bytes.Length);
        Comm? comm = null;
        var sound = ReadOnlySpan<byte>.Empty;
        var hasSound = false;
        var tags = new List<string>();
        long position = 12;
        while (position + 8 <= end)
        {
            var at = (int)position;
            var tag = bytes.Slice(at, 4);
            var length = BinaryPrimitives.ReadUInt32BigEndian(bytes[(at + 4)..]);
            var body = at + 8;
            var held = (int)Math.Min(length, (uint)(end - body));
            tags.Add(Encoding.Latin1.GetString(tag));
            if (comm is null && tag.SequenceEqual("COMM"u8))
            {
                comm = ReadComm(bytes.Slice(body, held), name);
            }
            else if (!hasSound && tag.SequenceEqual("SSND"u8))
            {
                sound = ReadSound(bytes.Slice(body, held), name);
                hasSound = true;
            }

            position = body + length + (length & 1);
        }

        if (comm is not { } common)
        {
            throw new InvalidDataException($"'{name}' has no COMM chunk.");
        }

        if (!hasSound)
        {
            throw new InvalidDataException($"'{name}' has no SSND chunk.");
        }

        var bytesPerSample = (common.Bits + 7) / 8;
        var frameBytes = bytesPerSample * common.Channels;
        var frames = (int)Math.Min(common.Frames, sound.Length / frameBytes);
        var samples = sound[..(frames * frameBytes)].ToArray();
        ToWaveOrder(samples, bytesPerSample);
        return new AiffFile(name, common, WholeHertz(common.Rate, name), frames, samples, tags);
    }

    /// <summary>COMM: i16 channels, u32 frames, i16 sample width, 80-bit extended sample rate.</summary>
    private static Comm ReadComm(ReadOnlySpan<byte> body, string name)
    {
        if (body.Length < 18)
        {
            throw new InvalidDataException($"'{name}' has a truncated COMM chunk ({body.Length} bytes; it needs 18).");
        }

        var channels = BinaryPrimitives.ReadInt16BigEndian(body);
        var frames = BinaryPrimitives.ReadUInt32BigEndian(body[2..]);
        var bits = BinaryPrimitives.ReadInt16BigEndian(body[6..]);
        if (channels <= 0)
        {
            throw new InvalidDataException($"'{name}' declares {channels} channels.");
        }

        if (bits is < 1 or > 32)
        {
            throw new NotSupportedException($"'{name}' declares {bits}-bit samples; AIFF PCM is read from 1 to 32 bits.");
        }

        return new Comm(channels, frames, bits, ReadExtended(body.Slice(8, 10)));
    }

    /// <summary>SSND: u32 offset to the first sample, u32 block size, then the samples.</summary>
    private static ReadOnlySpan<byte> ReadSound(ReadOnlySpan<byte> body, string name)
    {
        if (body.Length < 8)
        {
            throw new InvalidDataException($"'{name}' has a truncated SSND chunk ({body.Length} bytes; it needs 8).");
        }

        var offset = BinaryPrimitives.ReadUInt32BigEndian(body);
        return offset > (uint)(body.Length - 8) ? ReadOnlySpan<byte>.Empty : body[(8 + (int)offset)..];
    }

    /// <summary>
    ///     An IEEE 754 80-bit extended number: a sign bit and a 15-bit exponent biased by 16,383, then a 64-bit
    ///     mantissa whose top bit is the integer bit. 44,100 Hz is stored 40 0E AC 44 00 00 00 00 00 00.
    /// </summary>
    private static double ReadExtended(ReadOnlySpan<byte> bytes)
    {
        var exponentWord = BinaryPrimitives.ReadUInt16BigEndian(bytes);
        var mantissa = BinaryPrimitives.ReadUInt64BigEndian(bytes[2..]);
        var exponent = (exponentWord & 0x7FFF) - 16383 - 63;
        var value = Math.ScaleB(mantissa, exponent);
        return (exponentWord & 0x8000) != 0 ? -value : value;
    }

    /// <summary>The rate rounded to whole hertz; refused unless it lands from 1 Hz to <see cref="int.MaxValue" />.</summary>
    private static int WholeHertz(double rate, string name)
    {
        var rounded = Math.Round(rate, MidpointRounding.AwayFromZero);
        if (!double.IsFinite(rounded) || rounded < 1 || rounded > int.MaxValue)
        {
            throw new InvalidDataException($"'{name}' declares a sample rate of {rate} Hz.");
        }

        return (int)rounded;
    }

    /// <summary>Big-endian signed samples to WAVE's order in place: each sample's bytes reversed, 8-bit made unsigned.</summary>
    private static void ToWaveOrder(Span<byte> samples, int bytesPerSample)
    {
        if (bytesPerSample == 1)
        {
            for (var i = 0; i < samples.Length; i++)
            {
                samples[i] ^= 0x80;
            }

            return;
        }

        for (var start = 0; start + bytesPerSample <= samples.Length; start += bytesPerSample)
        {
            samples.Slice(start, bytesPerSample).Reverse();
        }
    }

    /// <summary>The COMM fields as stored.</summary>
    private readonly record struct Comm(int Channels, uint Frames, int Bits, double Rate);
}
