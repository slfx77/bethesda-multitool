using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Imaging;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Imaging;

/// <summary>
///     Replacing an indexed PNG's palette (<see cref="IndexedPngPalette" />, plan slice B10): every chunk but PLTE is kept
///     byte for byte (so every pixel keeps its index), the new PLTE carries a valid CRC (BMT's own Magick.NET decoder
///     checks it), the same palette gives the same file, and a palette of another length or bytes that are not an indexed
///     PNG are refused.
/// </summary>
public sealed class IndexedPngPaletteTests
{
    private static readonly byte[] Indices = [0, 1, 2, 3, 3, 2, 1, 0, 2, 2, 1, 1];

    private static readonly byte[] PaletteRgb = [10, 20, 30, 40, 50, 60, 70, 80, 90, 200, 150, 100];

    private static readonly byte[] OtherRgb = [1, 2, 3, 4, 5, 6, 7, 8, 9, 250, 240, 230];

    /// <summary>The same palette gives the same file; that is what makes a full-light variant the unlit image.</summary>
    [Fact]
    public void SamePalette_GivesTheSameFile()
    {
        var png = IndexedPngEncoder.Encode(4, 3, Indices, PaletteRgb);

        Assert.Equal(png, IndexedPngPalette.Replace(png, PaletteRgb));
    }

    /// <summary>
    ///     Another palette: IHDR, IDAT and IEND unchanged, PLTE replaced, its CRC the CRC-32 of type and data (computed here
    ///     independently), and the decoded pixels are the new palette's colours at the same indices.
    /// </summary>
    [Fact]
    public void OtherPalette_KeepsEveryOtherChunk_AndDecodesThroughTheNewColours()
    {
        var png = IndexedPngEncoder.Encode(4, 3, Indices, PaletteRgb);

        var replaced = IndexedPngPalette.Replace(png, OtherRgb);

        var before = Chunks(png);
        var after = Chunks(replaced);
        Assert.Equal(before.Select(static chunk => chunk.Type), after.Select(static chunk => chunk.Type));
        for (var i = 0; i < before.Count; i++)
        {
            if (before[i].Type == "PLTE")
            {
                Assert.Equal(OtherRgb, after[i].Data);
                Assert.Equal(Crc32([.. Encoding.ASCII.GetBytes("PLTE"), .. OtherRgb]), after[i].Crc);
            }
            else
            {
                Assert.Equal(before[i].Data, after[i].Data);
                Assert.Equal(before[i].Crc, after[i].Crc);
            }
        }

        var pixels = PngImageDecoder.Decode(replaced).Pixels.ToArray();
        for (var i = 0; i < Indices.Length; i++)
        {
            Assert.Equal(OtherRgb[Indices[i] * 3], pixels[i * 4]);
            Assert.Equal(OtherRgb[Indices[i] * 3 + 2], pixels[i * 4 + 2]);
        }

        Assert.NotEqual(png, replaced);
    }

    /// <summary>A palette of another length, and bytes that are not an indexed PNG, are refused.</summary>
    [Fact]
    public void Mismatches_AreRefused()
    {
        var png = IndexedPngEncoder.Encode(4, 3, Indices, PaletteRgb);

        Assert.Throws<ArgumentException>(() => IndexedPngPalette.Replace(png, OtherRgb.AsSpan(0, 9)));
        Assert.Throws<InvalidDataException>(() => IndexedPngPalette.Replace(new byte[16], PaletteRgb));
        Assert.Throws<InvalidDataException>(() => IndexedPngPalette.Replace(png.AsSpan(0, png.Length - 12), PaletteRgb));
        Assert.Throws<InvalidDataException>(() => IndexedPngPalette.Replace([.. png, 0], PaletteRgb));
    }

    private static List<(string Type, byte[] Data, uint Crc)> Chunks(byte[] png)
    {
        var chunks = new List<(string, byte[], uint)>();
        var position = 8;
        while (position < png.Length)
        {
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(position));
            var type = Encoding.ASCII.GetString(png, position + 4, 4);
            var data = png.AsSpan(position + 8, length).ToArray();
            var crc = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(position + 8 + length));
            chunks.Add((type, data, crc));
            position += 12 + length;
        }

        return chunks;
    }

    /// <summary>CRC-32 (ISO 3309, reflected 0xEDB88320), written here from the PNG specification.</summary>
    private static uint Crc32(byte[] bytes)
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
