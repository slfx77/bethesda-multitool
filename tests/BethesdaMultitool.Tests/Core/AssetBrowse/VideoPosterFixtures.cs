using System.Buffers.Binary;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Writes small FLC movies from format words, with an independently known picture per frame: display frame
///     <c>i</c> fills its whole canvas with palette index <c>i</c>, and palette entry <c>i</c> is
///     <c>(i, 255 - i, 3i mod 256)</c>, opaque. The file meets the strict FLC profile (exact encoded length,
///     a positive delay, one palette packet, in-row runs, and a loop-back block equal to frame 0), so both the
///     native decoder and the permissive parser accept it.
/// </summary>
internal static class VideoPosterFixtures
{
    private const int HeaderLength = 128;

    /// <summary>An FLC with <paramref name="frames" /> display frames and its loop-back block.</summary>
    /// <param name="frames">Display frames, 1 to 127 (frame values are palette indices).</param>
    /// <param name="milliseconds">The header delay; zero writes a movie that states no rate.</param>
    /// <param name="width">Canvas width, at most 127 so one run packet fills a row.</param>
    /// <param name="height">Canvas height.</param>
    internal static byte[] Flic(int frames, uint milliseconds, int width = 2, int height = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(frames, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(frames, 127);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(width, 127);
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(new byte[HeaderLength]);
        writer.Write(Frame(Chunk(4, Palette()), Chunk(15, Fill(width, height, 0))));
        for (var index = 1; index < frames; index++)
        {
            writer.Write(Frame(Chunk(15, Fill(width, height, (byte)index))));
        }

        // The loop-back block returns to frame 0's palette and pixels, as every retail FLC's does.
        writer.Write(Frame(Chunk(4, Palette()), Chunk(15, Fill(width, height, 0))));
        writer.Flush();
        var bytes = stream.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, (uint)bytes.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), 0xAF12);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(6), (ushort)frames);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(8), (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(10), (ushort)height);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(12), 8);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), milliseconds);
        return bytes;
    }

    /// <summary>The RGBA a canvas of <paramref name="pixels" /> pixels shows when every pixel is palette index <paramref name="index" />.</summary>
    internal static byte[] SolidRgba(int index, int pixels)
    {
        var rgba = new byte[pixels * 4];
        for (var pixel = 0; pixel < pixels; pixel++)
        {
            rgba[pixel * 4] = (byte)index;
            rgba[pixel * 4 + 1] = (byte)(255 - index);
            rgba[pixel * 4 + 2] = unchecked((byte)(index * 3));
            rgba[pixel * 4 + 3] = 255;
        }

        return rgba;
    }

    /// <summary>A COLOR_256 body: one packet, skip 0, count 0 (all 256), then the documented entries.</summary>
    private static byte[] Palette()
    {
        var body = new byte[4 + 768];
        body[0] = 1;
        for (var index = 0; index < 256; index++)
        {
            body[4 + index * 3] = (byte)index;
            body[5 + index * 3] = (byte)(255 - index);
            body[6 + index * 3] = unchecked((byte)(index * 3));
        }

        return body;
    }

    /// <summary>A BYTE_RUN body: each row is one packet repeating <paramref name="value" /> across the row.</summary>
    private static byte[] Fill(int width, int height, byte value)
    {
        var body = new byte[height * 3];
        for (var row = 0; row < height; row++)
        {
            body[row * 3] = 1;
            body[row * 3 + 1] = (byte)width;
            body[row * 3 + 2] = value;
        }

        return body;
    }

    /// <summary>Wraps a chunk body in its six-byte framing.</summary>
    private static byte[] Chunk(ushort type, byte[] body)
    {
        var chunk = new byte[6 + body.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(chunk, (uint)chunk.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(chunk.AsSpan(4), type);
        body.CopyTo(chunk, 6);
        return chunk;
    }

    /// <summary>Wraps chunks in a display block with a zero frame-header extension.</summary>
    private static byte[] Frame(params byte[][] chunks)
    {
        var length = 16 + chunks.Sum(chunk => chunk.Length);
        var block = new byte[length];
        BinaryPrimitives.WriteUInt32LittleEndian(block, (uint)length);
        BinaryPrimitives.WriteUInt16LittleEndian(block.AsSpan(4), 0xF1FA);
        BinaryPrimitives.WriteUInt16LittleEndian(block.AsSpan(6), (ushort)chunks.Length);
        var offset = 16;
        foreach (var chunk in chunks)
        {
            chunk.CopyTo(block, offset);
            offset += chunk.Length;
        }

        return block;
    }
}
