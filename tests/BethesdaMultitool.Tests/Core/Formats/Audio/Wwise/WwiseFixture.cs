using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Audio.Wwise;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Audio.Wwise;

/// <summary>
///     Hand-built Wwise sounds and a hand-built program that holds codebooks for them. The codebooks and setup headers
///     are written field by field from the Vorbis I specification and the measured packed form, with a bit list of
///     this file's own, so nothing here goes through the code under test. Only the first codebook's eight bytes, the
///     mark the app looks for, are Starfield's.
/// </summary>
internal static class WwiseFixture
{
    /// <summary>Codebooks in a program.</summary>
    public const int BookCount = 598;

    /// <summary>What a program's codebooks start with.</summary>
    private static readonly byte[] FirstBook = [0x91, 0x00, 0x58, 0x53, 0x55, 0x75, 0x75, 0x00];

    /// <summary>
    ///     A program: <paramref name="before" /> other bytes, the codebooks, then more bytes. Book 1 has ordered
    ///     lengths, book 2 plain ones and a lookup table, book 3 sparse ones and 32 bits in all, which take five bytes;
    ///     every later one is book 1 again.
    /// </summary>
    /// <param name="before">How many bytes come first.</param>
    /// <param name="books">How many of the codebooks are there; fewer than all make a broken run.</param>
    public static byte[] Program(int before = 1_000, int books = BookCount)
    {
        var program = new List<byte>(Enumerable.Repeat((byte)0x91, before));
        program.AddRange(FirstBook);
        for (var book = 1; book < books; book++)
        {
            program.AddRange(Packed(book));
        }

        program.AddRange(Enumerable.Repeat((byte)0xFF, 500));
        return [.. program];
    }

    /// <summary>The codebooks of <see cref="Program" />, read by the code under test.</summary>
    public static WwiseCodebookLibrary Library(CancellationToken token)
    {
        return Assert.IsType<WwiseCodebookLibrary>(
            WwiseCodebookLibrary.TryRead(new MemoryStream(Program()), token));
    }

    /// <summary>A codebook as a program holds it, for any number but zero.</summary>
    private static byte[] Packed(int book)
    {
        var bits = new BitList();
        switch (book)
        {
            case 2:
                // Two dimensions, four entries of two bits each; a lookup table of two 2-bit values.
                bits.Add(2, 4).Add(4, 14).Add(0, 1).Add(2, 3).Add(0, 1).Add(1, 2).Add(1, 2).Add(1, 2).Add(1, 2);
                bits.Add(1, 1).Add(0xE1200000, 32).Add(0x61800000, 32).Add(1, 4).Add(1, 1).Add(2, 2).Add(1, 2);
                break;
            case 3:
                // One dimension, six entries, the first and the last in use, at one bit each.
                bits.Add(1, 4).Add(6, 14).Add(0, 1).Add(1, 3).Add(1, 1);
                bits.Add(1, 1).Add(0, 1).Add(0, 4).Add(1, 1).Add(0, 1).Add(0, 1);
                break;
            default:
                // One dimension, two entries, ordered: both at one bit.
                bits.Add(1, 4).Add(2, 14).Add(1, 1).Add(0, 5).Add(2, 2).Add(0, 1);
                break;
        }

        return bits.ToBytes(bits.Count / 8 + 1);
    }

    /// <summary>The same three codebooks as a standard setup header holds them.</summary>
    public static void AddStandard(BitList bits, int book)
    {
        bits.Add(0x564342, 24);
        switch (book)
        {
            case 2:
                bits.Add(2, 16).Add(4, 24).Add(0, 1).Add(0, 1).Add(1, 5).Add(1, 5).Add(1, 5).Add(1, 5);
                bits.Add(1, 4).Add(0xE1200000, 32).Add(0x61800000, 32).Add(1, 4).Add(1, 1).Add(2, 2).Add(1, 2);
                break;
            case 3:
                bits.Add(1, 16).Add(6, 24).Add(0, 1).Add(1, 1);
                bits.Add(1, 1).Add(0, 5).Add(0, 4).Add(1, 1).Add(0, 5).Add(0, 4);
                break;
            default:
                bits.Add(1, 16).Add(2, 24).Add(1, 1).Add(0, 5).Add(2, 2).Add(0, 4);
                break;
        }
    }

    /// <summary>
    ///     A setup packet over codebooks 1, 2 and 3: one floor, one residue, one mapping and a short and a long mode.
    ///     Stereo couples its two channels and gives each a submap of its own.
    /// </summary>
    public static byte[] Setup(int channels)
    {
        var bits = new BitList().Add(2, 8).Add(1, 10).Add(2, 10).Add(3, 10);
        AddFloor(bits.Add(0, 6));
        bits.Add(0, 6).Add(1, 2);
        AddResidue(bits);
        AddMapping(bits.Add(0, 6), channels);
        bits.Add(1, 6).Add(0, 1).Add(0, 8).Add(1, 1).Add(0, 8);
        return bits.ToBytes();
    }

    /// <summary>The standard setup header that packet stands for, spelled out.</summary>
    public static byte[] StandardSetup(int channels)
    {
        var bits = new BitList().Add(5, 8);
        foreach (var letter in "vorbis"u8)
        {
            bits.Add(letter, 8);
        }

        bits.Add(2, 8);
        AddStandard(bits, 1);
        AddStandard(bits, 2);
        AddStandard(bits, 3);
        AddFloor(bits.Add(0, 6).Add(0, 16).Add(0, 6).Add(1, 16));
        bits.Add(0, 6).Add(1, 16);
        AddResidue(bits);
        AddMapping(bits.Add(0, 6).Add(0, 16), channels);
        bits.Add(1, 6).Add(0, 1).Add(0, 16).Add(0, 16).Add(0, 8).Add(1, 1).Add(0, 16).Add(0, 16).Add(0, 8).Add(1, 1);
        return bits.ToBytes();
    }

    /// <summary>Two partitions of one class: one dimension, a master book and two subclass books, one unused.</summary>
    private static void AddFloor(BitList bits)
    {
        bits.Add(2, 5).Add(0, 4).Add(0, 4).Add(0, 3).Add(1, 2).Add(0, 8).Add(0, 8).Add(1, 8);
        bits.Add(1, 2).Add(7, 4).Add(64, 7).Add(32, 7);
    }

    /// <summary>Two classifications: the first with a book in its lowest pass, the second in its fourth.</summary>
    private static void AddResidue(BitList bits)
    {
        bits.Add(0, 24).Add(16, 24).Add(7, 24).Add(1, 6).Add(0, 8);
        bits.Add(1, 3).Add(0, 1).Add(0, 3).Add(1, 1).Add(1, 5).Add(1, 8).Add(1, 8);
    }

    private static void AddMapping(BitList bits, int channels)
    {
        if (channels == 1)
        {
            bits.Add(0, 1).Add(0, 1).Add(0, 2).Add(0, 8).Add(0, 8).Add(0, 8);
            return;
        }

        bits.Add(1, 1).Add(1, 4).Add(1, 1).Add(0, 8).Add(0, 1).Add(1, 1).Add(0, 2).Add(0, 4).Add(1, 4);
        bits.Add(0, 8).Add(0, 8).Add(0, 8).Add(0, 8).Add(0, 8).Add(0, 8);
    }

    /// <summary>
    ///     A Vorbis <c>.wem</c>: blocks of 256 and 2,048 samples, a six-byte seek table, the setup packet, then
    ///     <paramref name="packets" />, with a <c>JUNK</c> chunk between the format and the data.
    /// </summary>
    /// <param name="channels">One or two.</param>
    /// <param name="frames">The frames the header states.</param>
    /// <param name="drop">The frames it drops from the last packet.</param>
    /// <param name="packets">The audio packets.</param>
    public static byte[] Vorbis(int channels, int frames, int drop, params byte[][] packets)
    {
        var setup = Setup(channels);
        var data = new List<byte>([9, 9, 9, 9, 9, 9]);
        AddPacket(data, setup);
        var first = data.Count;
        foreach (var packet in packets)
        {
            AddPacket(data, packet);
        }

        var format = new byte[66];
        Format(format, 0xFFFF, channels, 48_000, 0, 0, 48);
        BinaryPrimitives.WriteInt32LittleEndian(format.AsSpan(24), frames);
        BinaryPrimitives.WriteInt32LittleEndian(format.AsSpan(40), 6);
        BinaryPrimitives.WriteInt32LittleEndian(format.AsSpan(44), first);
        BinaryPrimitives.WriteUInt16LittleEndian(format.AsSpan(48), (ushort)packets.Max(static one => one.Length));
        BinaryPrimitives.WriteUInt16LittleEndian(format.AsSpan(50), (ushort)drop);
        format[64] = 8;
        format[65] = 11;
        return Riff(("fmt ", format), ("JUNK", [1, 2, 3]), ("data", [.. data]));
    }

    /// <summary>A PCM <c>.wem</c> whose samples count up from zero.</summary>
    public static byte[] Pcm(int channels, int sampleRate, int frames, int bits = 16)
    {
        var format = new byte[24];
        Format(format, 0xFFFE, channels, sampleRate, 2 * channels, bits, 6);
        return Riff(("fmt ", format), ("smpl", [1, 2, 3, 4]), ("data", PcmData(channels * frames)));
    }

    /// <summary>The samples <see cref="Pcm" /> stores.</summary>
    public static byte[] PcmData(int samples)
    {
        var data = new byte[2 * samples];
        for (var sample = 0; sample < samples; sample++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(2 * sample), (short)sample);
        }

        return data;
    }

    /// <summary>A RIFF WAVE of the given chunks, an odd one padded.</summary>
    public static byte[] Riff(params (string Id, byte[] Data)[] chunks)
    {
        var file = new List<byte>([.. "RIFF"u8, 0, 0, 0, 0, .. "WAVE"u8]);
        foreach (var (id, data) in chunks)
        {
            file.AddRange(Encoding.ASCII.GetBytes(id));
            file.AddRange(BitConverter.GetBytes(data.Length));
            file.AddRange(data);
            if (data.Length % 2 == 1)
            {
                file.Add(0);
            }
        }

        var bytes = file.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), bytes.Length - 8);
        return bytes;
    }

    private static void Format(byte[] format, int tag, int channels, int sampleRate, int blockAlign, int bits,
        int extra)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(format, (ushort)tag);
        BinaryPrimitives.WriteUInt16LittleEndian(format.AsSpan(2), (ushort)channels);
        BinaryPrimitives.WriteInt32LittleEndian(format.AsSpan(4), sampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(format.AsSpan(8), blockAlign * sampleRate);
        BinaryPrimitives.WriteUInt16LittleEndian(format.AsSpan(12), (ushort)blockAlign);
        BinaryPrimitives.WriteUInt16LittleEndian(format.AsSpan(14), (ushort)bits);
        BinaryPrimitives.WriteUInt16LittleEndian(format.AsSpan(16), (ushort)extra);
    }

    private static void AddPacket(List<byte> data, byte[] packet)
    {
        data.Add((byte)packet.Length);
        data.Add((byte)(packet.Length >> 8));
        data.AddRange(packet);
    }

    /// <summary>Bits in Vorbis order, one list entry each.</summary>
    internal sealed class BitList
    {
        private readonly List<bool> _bits = [];

        /// <summary>How many bits were added.</summary>
        public int Count => _bits.Count;

        /// <summary>Adds a field, its lowest bit first.</summary>
        public BitList Add(uint value, int width)
        {
            for (var bit = 0; bit < width; bit++)
            {
                _bits.Add(((value >> bit) & 1) != 0);
            }

            return this;
        }

        /// <summary>The bits as bytes, zero bits filling <paramref name="length" /> or the last byte.</summary>
        public byte[] ToBytes(int? length = null)
        {
            var bytes = new byte[length ?? (_bits.Count + 7) / 8];
            for (var bit = 0; bit < _bits.Count; bit++)
            {
                bytes[bit / 8] |= (byte)(_bits[bit] ? 1 << (bit % 8) : 0);
            }

            return bytes;
        }
    }
}
