using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Imaging;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout;

/// <summary>
///     The palette Fallout's screens show (COLOR.PAL as FALLOUTW.EXE and fallout2.exe load it, with the palette cycle
///     at its first step) and the part of a save's thumbnail each game draws. Expected colors are worked by hand from
///     the programs' tables (FalloutScreenPalette's summary), each 6-bit part shown as (v &lt;&lt; 2) | (v &gt;&gt; 4).
/// </summary>
public sealed class FalloutScreenPaletteTests
{
    [Theory]
    [InlineData(100, 146, 32, 178)] // an ordinary entry, (36, 8, 44)
    [InlineData(0, 0, 0, 0)] // a sentinel: the loader's black
    [InlineData(50, 0, 0, 0)] // one part over 63 is enough
    [InlineData(255, 0, 0, 0)] // a sentinel the cycle never fills
    [InlineData(229, 0, 109, 0)] // slime's first color
    [InlineData(232, 40, 130, 24)] // slime's fourth
    [InlineData(233, 105, 105, 109)] // monitors' first
    [InlineData(237, 105, 186, 255)] // monitors' fifth
    [InlineData(238, 255, 0, 0)] // slow fire's first
    [InlineData(243, 69, 0, 0)] // fast fire's first
    [InlineData(248, 81, 60, 40)] // shoreline's first
    [InlineData(253, 48, 40, 32)] // shoreline's sixth
    [InlineData(254, 16, 0, 0)] // the alarm's first step, red 4 of 63
    public void EachEntryShowsAsTheProgramSetsIt(int entry, byte red, byte green, byte blue)
    {
        var palette = FalloutScreenPalette.FromColorPal(ColorPal());

        var rgba = palette.Rgba;
        Assert.Equal((red, green, blue, (byte)255),
            (rgba[entry * 4], rgba[entry * 4 + 1], rgba[entry * 4 + 2], rgba[entry * 4 + 3]));
    }

    [Fact]
    public void AShortPaletteFileIsRefused()
    {
        Assert.Throws<InvalidDataException>(() => FalloutScreenPalette.FromColorPal(new byte[767]));
    }

    [Fact]
    public void AFallout1SaveShowsAllOfItsThumbnail()
    {
        var picture = Save(FalloutSaveFile.Fallout1Version).DrawPreview(Recoverable());

        Assert.NotNull(picture);
        Assert.Equal((224, 133), (picture.Width, picture.Height));
        AssertPixel(picture.Rgb, picture.Width, 223, 132, StoredIndex(223, 132));
        AssertPixel(picture.Rgb, picture.Width, 0, 1, StoredIndex(0, 1));
    }

    [Fact]
    public void AFallout2SaveShowsTheTopLeft223By132AtTheStoredPitch()
    {
        var picture = Save(FalloutSaveFile.Fallout2Version).DrawPreview(Recoverable());

        Assert.NotNull(picture);
        Assert.Equal((223, 132), (picture.Width, picture.Height));
        AssertPixel(picture.Rgb, picture.Width, 222, 0, StoredIndex(222, 0));
        // Row 1 starts at stored byte 224, not 223.
        AssertPixel(picture.Rgb, picture.Width, 0, 1, StoredIndex(0, 1));
        AssertPixel(picture.Rgb, picture.Width, 222, 131, StoredIndex(222, 131));
    }

    private static byte StoredIndex(int x, int y) => (byte)(x * 3 + y * 5);

    /// <summary>A palette each pixel's index can be read back from: entry i is (i, 255 - i, i XOR 0x5A).</summary>
    private static Palette Recoverable()
    {
        var rgb = new byte[Palette.RgbByteCount];
        for (var i = 0; i < 256; i++)
        {
            (rgb[i * 3], rgb[i * 3 + 1], rgb[i * 3 + 2]) = ((byte)i, (byte)(255 - i), (byte)(i ^ 0x5A));
        }

        return Palette.FromRgb8(rgb);
    }

    private static void AssertPixel(byte[] rgb, int width, int x, int y, byte index)
    {
        var at = (y * width + x) * 3;
        Assert.Equal((index, (byte)(255 - index), (byte)(index ^ 0x5A)), (rgb[at], rgb[at + 1], rgb[at + 2]));
    }

    private static FalloutSaveFile Save(uint version)
    {
        var bytes = new byte[FalloutSaveFile.PreviewOffset + FalloutSaveFile.PreviewLength + 16];
        Encoding.ASCII.GetBytes(FalloutSaveFile.Magic).CopyTo(bytes, 0);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(FalloutSaveFile.VersionOffset), version);
        Encoding.ASCII.GetBytes("V13ENT.SAV").CopyTo(bytes, FalloutSaveFile.MapNameOffset);
        for (var y = 0; y < FalloutSaveFile.PreviewHeight; y++)
        {
            for (var x = 0; x < FalloutSaveFile.PreviewWidth; x++)
            {
                bytes[FalloutSaveFile.PreviewOffset + y * FalloutSaveFile.PreviewWidth + x] = StoredIndex(x, y);
            }
        }

        return FalloutSaveFile.Parse(bytes, "SAVE.DAT");
    }

    /// <summary>
    ///     A COLOR.PAL shaped like the retail file: entry i is (i % 64, 2i % 64, 3i % 64), entries 0 and 229 to 255 the
    ///     FF FF FF sentinels, entry 50 one part over 63, then the 32 KB lookup cube.
    /// </summary>
    private static byte[] ColorPal()
    {
        var file = new byte[FalloutPalette.RetailFileLength];
        for (var i = 0; i < 256; i++)
        {
            var sentinel = i == 0 || i >= FalloutPalette.CycleStart;
            file[i * 3] = sentinel ? (byte)0xFF : (byte)(i % 64);
            file[i * 3 + 1] = sentinel ? (byte)0xFF : (byte)(i * 2 % 64);
            file[i * 3 + 2] = sentinel ? (byte)0xFF : (byte)(i * 3 % 64);
        }

        file[50 * 3 + 1] = 64;
        return file;
    }
}
