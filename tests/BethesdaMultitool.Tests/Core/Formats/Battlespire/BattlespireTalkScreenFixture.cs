using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Bsa.Index;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     Synthetic talk-screen files for the BS-DIALOGUE-SPRITE tests, written from the formats, never from BMT's
///     readers: an 8-bit FLC (the 128-byte header, one COLOR_256 chunk of all 256 entries in the first frame block, a
///     BYTE_RUN chunk in every block, and the loop-back block that redraws frame 1), a name-record XnGine BSA (count,
///     type 0x0100, the payloads from offset 4, then 18-byte records: a 12-byte NUL-padded name, a flag word, a size),
///     and an 8-bit mono RIFF WAVE as WAVES.BSA holds them (11,025 Hz). Every frame is index 0 but for the marks it is
///     given.
/// </summary>
internal static class BattlespireTalkScreenFixture
{
    /// <summary>The voice files' rate.</summary>
    public const int VoiceRate = 11_025;

    /// <summary>
    ///     An FLC of <paramref name="frames" /> frames of <paramref name="delay" /> ms: frame f is index 0 with the
    ///     marks <paramref name="marks" /> gives it (x, y, index), then the loop-back block, frame 1 again. Palette
    ///     entry i is (8 (i mod 32), 32 (i / 32), 64), so every index keeps a color of its own through the game's
    ///     shift right 3 (red i mod 32, green 4 (i / 32), blue 8), unless <paramref name="colors" /> sets it (index,
    ///     red, green, blue).
    /// </summary>
    public static byte[] Flc(int frames, uint delay, Func<int, (int X, int Y, byte Index)[]>? marks = null,
        int width = BattlespireTalkClip.ScreenWidth, int height = BattlespireTalkClip.ScreenHeight,
        IReadOnlyList<(int Index, byte Red, byte Green, byte Blue)>? colors = null)
    {
        var palette = new byte[768];
        for (var i = 0; i < 256; i++)
        {
            palette[i * 3] = (byte)((i & 31) << 3);
            palette[i * 3 + 1] = (byte)((i >> 5) << 5);
            palette[i * 3 + 2] = 64;
        }

        foreach (var (index, red, green, blue) in colors ?? [])
        {
            palette[index * 3] = red;
            palette[index * 3 + 1] = green;
            palette[index * 3 + 2] = blue;
        }

        var blocks = new List<byte[]>();
        for (var frame = 0; frame <= frames; frame++)
        {
            var image = new byte[width * height];
            if (marks is not null)
            {
                foreach (var (x, y, index) in marks(frame == frames ? 0 : frame))
                {
                    image[y * width + x] = index;
                }
            }

            var chunks = new List<byte[]>();
            if (frame == 0)
            {
                chunks.Add(Chunk(4, [1, 0, 0, 0, .. palette]));
            }

            chunks.Add(Chunk(15, ByteRun(image, width, height)));
            blocks.Add(Block(chunks));
        }

        var length = 128 + blocks.Sum(static block => block.Length);
        var flc = new byte[length];
        BinaryPrimitives.WriteUInt32LittleEndian(flc, (uint)length);
        BinaryPrimitives.WriteUInt16LittleEndian(flc.AsSpan(4), 0xAF12);
        BinaryPrimitives.WriteUInt16LittleEndian(flc.AsSpan(6), (ushort)frames);
        BinaryPrimitives.WriteUInt16LittleEndian(flc.AsSpan(8), (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(flc.AsSpan(10), (ushort)height);
        BinaryPrimitives.WriteUInt16LittleEndian(flc.AsSpan(12), 8);
        BinaryPrimitives.WriteUInt32LittleEndian(flc.AsSpan(16), delay);
        BinaryPrimitives.WriteUInt32LittleEndian(flc.AsSpan(80), 128);
        var offset = 128;
        foreach (var block in blocks)
        {
            block.CopyTo(flc, offset);
            offset += block.Length;
        }

        return flc;
    }

    /// <summary>A name-record XnGine BSA of the entries, in order.</summary>
    public static byte[] Bsa(params (string Name, byte[] Bytes)[] entries)
    {
        using var stream = new MemoryStream();
        var header = new byte[4];
        BinaryPrimitives.WriteUInt16LittleEndian(header, (ushort)entries.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(2), 0x0100);
        stream.Write(header);
        foreach (var (_, bytes) in entries)
        {
            stream.Write(bytes);
        }

        foreach (var (name, bytes) in entries)
        {
            var record = new byte[18];
            Encoding.ASCII.GetBytes(name, record.AsSpan(0, 12));
            BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(14), (uint)bytes.Length);
            stream.Write(record);
        }

        return stream.ToArray();
    }

    /// <summary>A talk screen over an in-memory FLC.BSA of the entries.</summary>
    public static BattlespireTalkScreen Screen(params (string Name, byte[] Bytes)[] entries)
    {
        return new BattlespireTalkScreen(ArchiveReader.TryOpenInMemory(Bsa(entries), "FLC.BSA") ??
                                         throw new InvalidOperationException("The synthetic FLC.BSA did not open."));
    }

    /// <summary>
    ///     A RIFF WAVE of <paramref name="frames" /> 8-bit mono samples at 11,025 Hz, each 0x80 (silence).
    /// </summary>
    public static byte[] Wave(int frames)
    {
        var wave = new byte[44 + frames];
        Encoding.ASCII.GetBytes("RIFF", wave);
        BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(4), (uint)(36 + frames));
        Encoding.ASCII.GetBytes("WAVEfmt ", wave.AsSpan(8));
        BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(16), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(20), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(22), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(24), VoiceRate);
        BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(28), VoiceRate);
        BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(32), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(34), 8);
        Encoding.ASCII.GetBytes("data", wave.AsSpan(36));
        BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(40), (uint)frames);
        wave.AsSpan(44).Fill(0x80);
        return wave;
    }

    /// <summary>
    ///     The synthetic SK set: SKTALK00 (2 frames, 100 ms), SKTALK01 (3 frames, 50 ms), SKWAIT00 (1, 200 ms), each
    ///     clip marked apart (<see cref="Marker" /> 0, 1 and 2).
    /// </summary>
    public static (string Name, byte[] Bytes)[] SkSet()
    {
        return
        [
            ("SKTALK00.FLC", Flc(2, 100, Marker(0))),
            ("SKTALK01.FLC", Flc(3, 50, Marker(1))),
            ("SKWAIT00.FLC", Flc(1, 200, Marker(2)))
        ];
    }

    /// <summary>
    ///     The marks of clip c: frame f has index <see cref="MarkIndex" /> (16 c + f + 1) at (f, 96), so it shows in
    ///     the cut's top row at column f, in a color no other clip's frame has.
    /// </summary>
    /// <param name="clip">The clip's number in the set.</param>
    /// <returns>The marks of each frame.</returns>
    public static Func<int, (int X, int Y, byte Index)[]> Marker(int clip)
    {
        return frame => [(frame, BattlespireTalkClip.CropY, MarkIndex(clip, frame))];
    }

    /// <summary>The index clip c's frame f is marked with: 16 c + f + 1.</summary>
    /// <param name="clip">The clip's number in the set.</param>
    /// <param name="frame">The frame, 0 for frame 1.</param>
    /// <returns>The index.</returns>
    public static byte MarkIndex(int clip, int frame)
    {
        return (byte)(16 * clip + frame + 1);
    }

    private static byte[] Block(List<byte[]> chunks)
    {
        var length = 16 + chunks.Sum(static chunk => chunk.Length);
        var block = new byte[length];
        BinaryPrimitives.WriteUInt32LittleEndian(block, (uint)length);
        BinaryPrimitives.WriteUInt16LittleEndian(block.AsSpan(4), 0xF1FA);
        BinaryPrimitives.WriteUInt16LittleEndian(block.AsSpan(6), (ushort)chunks.Count);
        var offset = 16;
        foreach (var chunk in chunks)
        {
            chunk.CopyTo(block, offset);
            offset += chunk.Length;
        }

        return block;
    }

    /// <summary>A chunk: a u32 size (header included, rounded up to even), a u16 type, the data.</summary>
    private static byte[] Chunk(ushort type, byte[] data)
    {
        var length = 6 + data.Length + (data.Length & 1);
        var chunk = new byte[length];
        BinaryPrimitives.WriteUInt32LittleEndian(chunk, (uint)length);
        BinaryPrimitives.WriteUInt16LittleEndian(chunk.AsSpan(4), type);
        data.CopyTo(chunk, 6);
        return chunk;
    }

    /// <summary>BYTE_RUN rows: a packet-count byte, then runs of one index (a positive count of at most 127).</summary>
    private static byte[] ByteRun(byte[] image, int width, int height)
    {
        using var stream = new MemoryStream();
        for (var y = 0; y < height; y++)
        {
            stream.WriteByte(0);
            var x = 0;
            while (x < width)
            {
                var index = image[y * width + x];
                var run = 1;
                while (run < 127 && x + run < width && image[y * width + x + run] == index)
                {
                    run++;
                }

                stream.WriteByte((byte)run);
                stream.WriteByte(index);
                x += run;
            }
        }

        return stream.ToArray();
    }
}
