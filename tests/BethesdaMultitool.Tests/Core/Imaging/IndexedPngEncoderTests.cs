using System.Buffers.Binary;
using System.IO.Compression;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Imaging;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Imaging;

/// <summary>
///     The indexed PNG encoder (cut-1c plan section 8, slice 7): a round trip through BMT's own
///     <see cref="PngImageDecoder" /> (Magick.NET, which checks every chunk's CRC) gives back each index's palette color,
///     with the control that one changed PLTE entry changes exactly the pixels that name it; the chunk layout is read back
///     independently (IHDR fields, PLTE bytes, the IDAT rows inflated with filter 0, the fixed IEND bytes), tRNS appears only
///     when declared, and an index outside the palette is refused.
/// </summary>
public sealed class IndexedPngEncoderTests
{
    private static readonly byte[] Indices = [0, 1, 2, 3, 3, 2, 1, 0, 2, 2, 1, 1];

    private static readonly byte[] PaletteRgb = [10, 20, 30, 40, 50, 60, 70, 80, 90, 200, 150, 100];

    [Fact]
    public void RoundTrip_ThroughBmtsPngDecoder_GivesEachIndexItsPaletteColor_AndAChangedPlteEntryIsSeen()
    {
        var png = IndexedPngEncoder.Encode(4, 3, Indices, PaletteRgb);

        var info = Assert.NotNull(PngImageDecoder.ReadInfo(png));
        Assert.Equal((4, 3, 8, 3, false, false),
            (info.Width, info.Height, info.BitDepth, info.ColourType, info.Interlaced, info.HasTransparencyChunk));
        var decoded = PngImageDecoder.Decode(png);
        Assert.Equal(Expected(Indices, PaletteRgb, null), decoded.Pixels.ToArray());

        // Control: entry 2 changed. The pixels naming entry 2 change and no other does, so the round trip compares colors.
        var changed = (byte[])PaletteRgb.Clone();
        changed[6] = 71;
        var changedPixels = PngImageDecoder.Decode(IndexedPngEncoder.Encode(4, 3, Indices, changed)).Pixels.ToArray();
        Assert.NotEqual(Expected(Indices, PaletteRgb, null), changedPixels);
        Assert.Equal(Expected(Indices, changed, null), changedPixels);
        var differing = Enumerable.Range(0, Indices.Length).Where(i => changedPixels[i * 4] != decoded.Pixels[i * 4]).ToArray();
        Assert.Equal(Enumerable.Range(0, Indices.Length).Where(i => Indices[i] == 2).ToArray(), differing);
    }

    [Fact]
    public void Chunks_AreTheLayoutTheSpecificationStates()
    {
        var png = IndexedPngEncoder.Encode(4, 3, Indices, PaletteRgb);
        var chunks = Chunks(png);

        Assert.Equal(new[] { "IHDR", "PLTE", "IDAT", "IEND" }, chunks.Select(static c => c.Type).ToArray());
        Assert.Equal(new byte[] { 0, 0, 0, 4, 0, 0, 0, 3, 8, 3, 0, 0, 0 }, chunks[0].Data);
        Assert.Equal(PaletteRgb, chunks[1].Data);

        // The image data is every row prefixed with filter type 0, one zlib stream.
        using var inflated = new MemoryStream();
        using (var zlib = new ZLibStream(new MemoryStream(chunks[2].Data), CompressionMode.Decompress))
        {
            zlib.CopyTo(inflated);
        }

        Assert.Equal(new byte[] { 0, 0, 1, 2, 3, 0, 3, 2, 1, 0, 0, 2, 2, 1, 1 }, inflated.ToArray());

        // IEND: zero length, the type and the well-known CRC-32 of "IEND" (AE 42 60 82).
        Assert.Equal(new byte[] { 0, 0, 0, 0, 0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82 }, png[^12..]);
    }

    [Fact]
    public void Transparency_IsWrittenOnlyWhenDeclared()
    {
        var opaque = IndexedPngEncoder.Encode(4, 3, Indices, PaletteRgb);
        Assert.DoesNotContain(Chunks(opaque), static c => c.Type == "tRNS");

        byte[] alpha = [255, 0];
        var transparent = IndexedPngEncoder.Encode(4, 3, Indices, PaletteRgb, alpha);
        var trns = Assert.Single(Chunks(transparent), static c => c.Type == "tRNS");
        Assert.Equal(alpha, trns.Data);
        Assert.True(PngImageDecoder.ReadInfo(transparent)!.Value.HasTransparencyChunk);
        Assert.Equal(Expected(Indices, PaletteRgb, alpha), PngImageDecoder.Decode(transparent).Pixels.ToArray());
    }

    [Fact]
    public void Refuses_AnIndexOutsideThePalette_AndInconsistentSizes()
    {
        byte[] outside = [0, 1, 4, 0];
        Assert.Throws<ArgumentOutOfRangeException>(() => IndexedPngEncoder.Encode(2, 2, outside, PaletteRgb));
        Assert.Throws<ArgumentException>(() => IndexedPngEncoder.Encode(3, 3, Indices, PaletteRgb));
        Assert.Throws<ArgumentException>(() => IndexedPngEncoder.Encode(4, 3, Indices, PaletteRgb.AsSpan(0, 11)));
        Assert.Throws<ArgumentException>(() => IndexedPngEncoder.Encode(4, 3, Indices, PaletteRgb, new byte[5]));

        // Control: the same indices within a larger palette encode.
        Assert.NotEmpty(IndexedPngEncoder.Encode(2, 2, outside, new byte[15]));
    }

    /// <summary>The RGBA the decoder must give: each index's RGB, alpha from the tRNS bytes or 255.</summary>
    private static byte[] Expected(byte[] indices, byte[] palette, byte[]? alpha)
    {
        var rgba = new byte[indices.Length * 4];
        for (var i = 0; i < indices.Length; i++)
        {
            var index = indices[i];
            rgba[i * 4] = palette[index * 3];
            rgba[i * 4 + 1] = palette[index * 3 + 1];
            rgba[i * 4 + 2] = palette[index * 3 + 2];
            rgba[i * 4 + 3] = alpha is not null && index < alpha.Length ? alpha[index] : (byte)255;
        }

        return rgba;
    }

    /// <summary>The chunks after the signature, read with the spec's framing (length, type, data, CRC).</summary>
    private static List<(string Type, byte[] Data)> Chunks(byte[] png)
    {
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, png[..8]);
        var chunks = new List<(string, byte[])>();
        var offset = 8;
        while (offset < png.Length)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(offset));
            var type = System.Text.Encoding.ASCII.GetString(png, offset + 4, 4);
            chunks.Add((type, png.AsSpan(offset + 8, length).ToArray()));
            offset += 12 + length;
        }

        Assert.Equal(png.Length, offset);
        return chunks;
    }
}
