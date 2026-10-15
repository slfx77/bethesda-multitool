using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Imaging;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Imaging;

/// <summary>
///     The streaming PNG writer (<see cref="TruecolorPngStreamWriter" />, design section 10): what it writes decodes, through
///     the existing <see cref="PngImageDecoder" />, to the rows it was given whatever the strips, its chunks carry valid
///     CRC-32s (checked by an independent bitwise CRC) and its IDAT chunks stay within 1 MiB, a row that repeats the row
///     above takes filter Up and every other row filter None (DR9), and it refuses rows that do not fit the image.
/// </summary>
public sealed class TruecolorPngStreamWriterTests
{
    /// <summary>
    ///     Odd sizes written in strips of 1, 4 and 5 rows decode to exactly the pixels written, which equal the in-memory
    ///     encoder's (<see cref="TruecolorPngEncoder" />), the rows on both sides of every strip boundary included.
    /// </summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="stripRows">The rows each write carries.</param>
    [Theory]
    [InlineData(1, 1, 1)]
    [InlineData(7, 5, 1)]
    [InlineData(33, 17, 4)]
    [InlineData(65, 9, 5)]
    public void Decodes_ToTheRowsWritten_InAnyStrips(int width, int height, int stripRows)
    {
        var pixels = Noise(width, height, width * 31 + height);

        var decoded = PngImageDecoder.Decode(Write(pixels, width, height, stripRows));

        Assert.Equal((width, height), (decoded.Width, decoded.Height));
        Assert.Equal(pixels, decoded.Pixels);
        Assert.Equal(PngImageDecoder.Decode(TruecolorPngEncoder.Encode(width, height, pixels, true)).Pixels,
            decoded.Pixels);
    }

    /// <summary>
    ///     A 700 x 700 image of noise (1.96 MB of incompressible rows) streams as several IDAT chunks of at most 1 MiB each,
    ///     between IHDR and IEND, every chunk's CRC-32 correct, and still decodes to its pixels.
    /// </summary>
    [Fact]
    public void LargeImages_SpanSeveralIdatChunks()
    {
        const int side = 700;
        var pixels = Noise(side, side, 7);

        var png = Write(pixels, side, side, 512);
        var chunks = Chunks(png);

        Assert.Equal("IHDR", chunks[0].Type);
        Assert.Equal("IEND", chunks[^1].Type);
        Assert.True(chunks.Count(static chunk => chunk.Type == "IDAT") >= 2, "the image data should span several chunks");
        Assert.All(chunks, static chunk => Assert.InRange(chunk.Length, 0, TruecolorPngStreamWriter.MaximumChunkBytes));
        Assert.All(chunks, static chunk => Assert.True(chunk.CrcMatches, chunk.Type + " carries a wrong CRC-32"));
        Assert.Equal(pixels, PngImageDecoder.Decode(png).Pixels);
    }

    /// <summary>
    ///     DR9: an 8,192-pixel-wide image whose rows repeat in pairs, written in strips of three rows (so pairs straddle strip
    ///     boundaries), carries filter Up (2) on exactly the rows equal to the row above and filter None (0) on every other
    ///     row. Near miss: filter None everywhere, which the inflated bytes are not.
    /// </summary>
    [Fact]
    public void RowsRepeatingTheRowAbove_TakeFilterUp()
    {
        const int width = 8192;
        const int height = 8;
        var pixels = Noise(width, height, 3);
        for (var row = 1; row < height; row += 2)
        {
            pixels.AsSpan((row - 1) * width * 4, width * 4).CopyTo(pixels.AsSpan(row * width * 4, width * 4));
        }

        var png = Write(pixels, width, height, 3);
        var filters = FilterBytes(png, width, height);

        Assert.Equal([0, 2, 0, 2, 0, 2, 0, 2], filters);
        Assert.NotEqual(new byte[height], filters);
        Assert.Equal(pixels, PngImageDecoder.Decode(png).Pixels);
    }

    /// <summary>
    ///     The writer refuses bytes that are not whole rows, rows past the image's height, and completing before every row is
    ///     written.
    /// </summary>
    [Fact]
    public void Rows_MustFitTheImage()
    {
        using var output = new MemoryStream();
        using var writer = new TruecolorPngStreamWriter(output, 2, 2);

        Assert.Throws<ArgumentException>(() => writer.WriteRows(new byte[7]));
        writer.WriteRows(new byte[8]);
        Assert.Throws<InvalidOperationException>(() => writer.Complete());
        Assert.Throws<InvalidOperationException>(() => writer.WriteRows(new byte[16]));
        writer.WriteRows(new byte[8]);
        writer.Complete();
        Assert.Throws<InvalidOperationException>(() => writer.WriteRows(new byte[8]));
    }

    /// <summary>Writes an image in strips of <paramref name="stripRows" /> rows.</summary>
    private static byte[] Write(byte[] pixels, int width, int height, int stripRows)
    {
        using var output = new MemoryStream();
        using (var writer = new TruecolorPngStreamWriter(output, width, height))
        {
            for (var first = 0; first < height; first += stripRows)
            {
                var rows = Math.Min(stripRows, height - first);
                writer.WriteRows(pixels.AsSpan(first * width * 4, rows * width * 4));
            }

            writer.Complete();
        }

        return output.ToArray();
    }

    /// <summary>Seeded noise, RGBA.</summary>
    private static byte[] Noise(int width, int height, int seed)
    {
        var pixels = new byte[width * height * 4];
        new Random(seed).NextBytes(pixels);
        return pixels;
    }

    /// <summary>The chunks after the signature: type, data length and whether the stored CRC-32 matches.</summary>
    private static List<(string Type, int Length, bool CrcMatches)> Chunks(byte[] png)
    {
        Assert.Equal([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], png.AsSpan(0, 8).ToArray());
        var chunks = new List<(string Type, int Length, bool CrcMatches)>();
        var offset = 8;
        while (offset < png.Length)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(offset));
            var type = Encoding.ASCII.GetString(png, offset + 4, 4);
            var stored = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(offset + 8 + length));
            chunks.Add((type, length, stored == Crc32(png.AsSpan(offset + 4, 4 + length))));
            offset += 12 + length;
        }

        Assert.Equal(png.Length, offset);
        return chunks;
    }

    /// <summary>Each row's filter byte, from the inflated image data of every IDAT chunk in order.</summary>
    private static byte[] FilterBytes(byte[] png, int width, int height)
    {
        using var data = new MemoryStream();
        var offset = 8;
        while (offset < png.Length)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(offset));
            if (Encoding.ASCII.GetString(png, offset + 4, 4) == "IDAT")
            {
                data.Write(png, offset + 8, length);
            }

            offset += 12 + length;
        }

        data.Position = 0;
        using var inflated = new MemoryStream();
        using (var zlib = new ZLibStream(data, CompressionMode.Decompress, true))
        {
            zlib.CopyTo(inflated);
        }

        var stride = 1 + width * 4;
        var bytes = inflated.ToArray();
        Assert.Equal(stride * height, bytes.Length);
        var filters = new byte[height];
        for (var row = 0; row < height; row++)
        {
            filters[row] = bytes[row * stride];
        }

        return filters;
    }

    /// <summary>The CRC-32 of PNG and zlib (reflected polynomial 0xEDB88320), bit by bit: an oracle sharing no table.</summary>
    private static uint Crc32(ReadOnlySpan<byte> bytes)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var value in bytes)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return ~crc;
    }
}
