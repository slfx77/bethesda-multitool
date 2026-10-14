using System.Buffers.Binary;

namespace BethesdaMultitool.Tests.Core.Formats.Xngine.Flic;

/// <summary>
///     A 4 x 1 FLC of ten 100 ms display frames whose frame 1 holds the one packet shape Arena's player draws differently
///     from the format, for tests that follow a FLIC through the browser's player, the gallery's poster and the CLI.
/// </summary>
/// <remarks>
///     Frame 0 is index 7 throughout. Frame 1 repeats the pair (1, 2) once from canvas offset 0: the format draws 1 2 7 7,
///     Arena's player 1 1 7 7 (ACD.EXE 0000:77CE ends an odd pair count from an even offset with the pair's first value).
///     Frames 2 to 9 hold frame 1, and the loop-back block repaints frame 0 whole, so the strict route accepts the file
///     under either playback. The palette maps index i to the gray (i, i, i). The movie runs 1 s, so Shared's poster
///     position, a tenth of it, falls in frame 1.
/// </remarks>
internal static class FlicPairFillFixture
{
    /// <summary>The movie's bytes.</summary>
    internal static byte[] Create()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(new byte[128]);
        writer.Write(Frame(Chunk(4, Palette()), Chunk(15, [1, 4, 7])));
        writer.Write(Frame(Chunk(7, [1, 0, 1, 0, 0, 0xFF, 1, 2])));
        for (var hold = 2; hold < 10; hold++)
        {
            writer.Write(Frame());
        }

        writer.Write(Frame(Chunk(15, [1, 4, 7])));
        writer.Flush();
        var bytes = stream.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, (uint)bytes.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), 0xAF12);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(6), 10);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(8), 4);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(10), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(12), 8);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), 100);
        return bytes;
    }

    /// <summary>Frame 0's RGBA.</summary>
    internal static byte[] Frame0() => [7, 7, 7, 255, 7, 7, 7, 255, 7, 7, 7, 255, 7, 7, 7, 255];

    /// <summary>Frame 1's RGBA as the format draws it: the pair repeated.</summary>
    internal static byte[] FormatFrame1() => [1, 1, 1, 255, 2, 2, 2, 255, 7, 7, 7, 255, 7, 7, 7, 255];

    /// <summary>Frame 1's RGBA as Arena's player draws it: the pair's first value twice.</summary>
    internal static byte[] ArenaFrame1() => [1, 1, 1, 255, 1, 1, 1, 255, 7, 7, 7, 255, 7, 7, 7, 255];

    /// <summary>One COLOR_256 packet writing all 256 entries as grays.</summary>
    private static byte[] Palette()
    {
        var bytes = new byte[4 + 768];
        bytes[0] = 1; // one packet; skip 0, count 0 = 256
        for (var index = 0; index < 256; index++)
        {
            bytes[4 + index * 3] = (byte)index;
            bytes[5 + index * 3] = (byte)index;
            bytes[6 + index * 3] = (byte)index;
        }

        return bytes;
    }

    /// <summary>Wraps an encoded chunk body with its six-byte framing.</summary>
    private static byte[] Chunk(ushort type, byte[] body)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((uint)(body.Length + 6));
        writer.Write(type);
        writer.Write(body);
        writer.Flush();
        return stream.ToArray();
    }

    /// <summary>Wraps chunks in one 0xF1FA frame block with zero reserved bytes.</summary>
    private static byte[] Frame(params byte[][] chunks)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((uint)(16 + chunks.Sum(static chunk => chunk.Length)));
        writer.Write((ushort)0xF1FA);
        writer.Write((ushort)chunks.Length);
        writer.Write(new byte[8]);
        foreach (var chunk in chunks)
        {
            writer.Write(chunk);
        }

        writer.Flush();
        return stream.ToArray();
    }
}
