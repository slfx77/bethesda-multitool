using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using BethesdaMultitool.Core.Formats.Zip;
using BethesdaMultitool.Core.Imaging;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     The palette pairs of a China 2007-9-10 atlas entry
///     (<see cref="OblivionMobileAtlasSheet.ApplyPalettePairs" />), as that build's image loader applies them (Read,
///     javap <c>e.a(String, int[])</c>): every PLTE entry whose STORED RGB equals a pair's find takes its replace, the
///     last matching pair wins, pairs never chain, and tRNS is untouched.
///     <para>
///         The fixture is a 4 x 1 indexed PNG, pixel k showing palette entry k: entries 20 20 30, 50 80 90, 20 20 30
///         (again) and 70 90 A0, with tRNS FF FF 80 (entry 2 alpha 128, entry 3 opaque by omission). A decoded pixel
///         is the palette RGB of its index with the tRNS alpha (<see cref="PngImageDecoder.Decode" />). Every
///         expected value is derived by hand from those bytes and the rule.
///     </para>
/// </summary>
public sealed class OblivionMobilePalettePairTests
{
    /// <summary>The fixture palette: entries 0 and 2 share the RGB 20 20 30.</summary>
    private static readonly byte[] SheetPalette =
        [0x20, 0x20, 0x30, 0x50, 0x80, 0x90, 0x20, 0x20, 0x30, 0x70, 0x90, 0xA0];

    /// <summary>The fixture tRNS: entry 2 alpha 128; entry 3 is opaque by omission.</summary>
    private static readonly byte[] Alpha = [0xFF, 0xFF, 0x80];

    /// <summary>One pixel per palette entry, in index order.</summary>
    private static readonly byte[] Indices = [0, 1, 2, 3];

    /// <summary>The chunk type <c>PLTE</c>.</summary>
    private static readonly byte[] PlteType = "PLTE"u8.ToArray();

    /// <summary>P1: pairs 202030 to 1C2B33 and 508090 to 459B77.</summary>
    private static readonly byte[] ReplacedPixels =
        [28, 43, 51, 255, 69, 155, 119, 255, 28, 43, 51, 128, 112, 144, 160, 255];

    /// <summary>P2: pairs 202030 to 7090A0, 7090A0 to FFFFFF and 202030 to 010203.</summary>
    private static readonly byte[] LastPairPixels =
        [1, 2, 3, 255, 80, 128, 144, 255, 1, 2, 3, 128, 255, 255, 255, 255];

    /// <summary>P3: two truecolor RGB pixels, 20 20 30 and 50 80 90.</summary>
    private static readonly byte[] TruecolorPixels = [0x20, 0x20, 0x30, 0x50, 0x80, 0x90];

    /// <summary>P3: the suggested palette inserted into the truecolor file, one entry 20 20 30.</summary>
    private static readonly byte[] SuggestedPalette = [0x20, 0x20, 0x30];

    /// <summary>P5: the fixture palette after the pair 202030 to 1C2B33.</summary>
    private static readonly byte[] RecoloredPalette =
        [0x1C, 0x2B, 0x33, 0x50, 0x80, 0x90, 0x1C, 0x2B, 0x33, 0x70, 0x90, 0xA0];

    /// <summary>
    ///     P1. Pairs 202030 to 1C2B33 and 508090 to 459B77: entries 0 and 2 both take 1C2B33, entry 1 takes 459B77,
    ///     entry 3 keeps 7090A0, and each pixel keeps its index's alpha: (28, 43, 51, 255), (69, 155, 119, 255),
    ///     (28, 43, 51, 128), (112, 144, 160, 255). Near misses: a replace on the decoded RGBA that writes an opaque
    ///     pixel gives pixel 2 alpha 255; one that matches only opaque pixels, or only the first palette entry equal
    ///     to the find, leaves pixel 2 (32, 32, 48, 128).
    /// </summary>
    [Fact]
    public void PalettePairs_ReplaceEveryMatchingPaletteEntry_AndKeepItsAlpha()
    {
        var result = Entry(0x202030, 0x1C2B33, 0x508090, 0x459B77).ApplyPalettePairs(Sheet());

        Assert.Equal(ReplacedPixels, Pixels(result));
    }

    /// <summary>
    ///     P2. Pairs 202030 to 7090A0, 7090A0 to FFFFFF, 202030 to 010203. Entry 0 matches pairs 1 and 3 by its
    ///     stored color and the last wins (1, 2, 3); entry 3 (7090A0) matches pair 2 (255, 255, 255); entry 1 matches
    ///     nothing. Expected: (1, 2, 3, 255), (80, 128, 144, 255), (1, 2, 3, 128), (255, 255, 255, 255). Near misses:
    ///     first match wins, or the pairs in reverse order, give pixel 0 (112, 144, 160, 255); chaining (each pair
    ///     applied to the running color) gives pixel 0 (255, 255, 255, 255); find and replace swapped gives pixel 3
    ///     (32, 32, 48, 255).
    /// </summary>
    [Fact]
    public void PalettePairs_CompareTheStoredColor_AndTheLastMatchingPairWins()
    {
        var result = Entry(0x202030, 0x7090A0, 0x7090A0, 0xFFFFFF, 0x202030, 0x010203).ApplyPalettePairs(Sheet());

        Assert.Equal(LastPairPixels, Pixels(result));
    }

    /// <summary>
    ///     P3. (a) The <c>oh_emperor.cml</c> pair 78988E to FFCCCC matches no palette entry: the same array comes
    ///     back. (b) A truecolor PNG with a suggested palette (<c>PLTE 20 20 30</c> inserted after IHDR) and the pair
    ///     202030 to 1C2B33: the same array comes back, and pixel 0 decodes (32, 32, 48, 255). Near misses: a rewrite
    ///     that skips the color-type check writes the suggested palette into a new array (<c>Assert.Same</c> fails);
    ///     a replace on decoded pixels gives (28, 43, 51, 255). The engine would rewrite the suggested palette, which
    ///     changes no truecolor pixel (Inferred from the PNG specification); no retail sheet with pairs is truecolor
    ///     (Measured).
    /// </summary>
    [Fact]
    public void PalettePairs_ThatMatchNoEntry_OrMeetATruecolorSheet_LeaveTheBytes()
    {
        var sheet = Sheet();
        Assert.Same(sheet, Entry(0x78988E, 0xFFCCCC).ApplyPalettePairs(sheet));

        var truecolor = TruecolorPngEncoder.Encode(2, 1, TruecolorPixels, alpha: false);
        byte[] png = [.. truecolor[..33], .. Chunk(PlteType, SuggestedPalette), .. truecolor[33..]];
        var result = Entry(0x202030, 0x1C2B33).ApplyPalettePairs(png);

        Assert.Same(png, result);
        var pixels = Pixels(result);
        Assert.Equal(((byte)32, (byte)32, (byte)48, (byte)255), (pixels[0], pixels[1], pixels[2], pixels[3]));
    }

    /// <summary>
    ///     P4. An entry without pairs returns the sheet itself and is cached under its path; the entry with the pair
    ///     202030 to 1C2B33 is keyed by the path, a bar and the pair bytes. Near miss: a key by path alone gives
    ///     "/s.png" for both (the shared cache the 2D source test D1 shows on a picture).
    /// </summary>
    [Fact]
    public void AnEntryWithoutPairs_KeepsItsSheetAndItsPathAsKey()
    {
        var sheet = Sheet();
        var plain = Entry();

        Assert.Same(sheet, plain.ApplyPalettePairs(sheet));
        Assert.Equal("/s.png", plain.ImageKey);
        Assert.Equal("/s.png|2020301C2B33", Entry(0x202030, 0x1C2B33).ImageKey);
    }

    /// <summary>
    ///     P5. Four chunk layouts, pair 202030 to 1C2B33. <see cref="IndexedPngEncoder" /> writes IHDR then PLTE, so
    ///     the PLTE data is bytes 41 to 52 and its CRC bytes 53 to 56. (a) The fixture followed by four zero bytes
    ///     after IEND, (b) the fixture with a second PLTE (the stored palette) inserted at byte 57, right after the
    ///     first, and (c) the fixture without its IEND: no throw, the input's length, bytes 41 to 52
    ///     <c>1C 2B 33 50 80 90 1C 2B 33 70 90 A0</c>, bytes 53 to 56 the big-endian CRC-32 of <c>PLTE</c> and those
    ///     12 bytes, every other byte as input. (d) The first 55 bytes of the fixture (the PLTE data whole, its CRC
    ///     cut to two bytes): no throw and the same array back. Near misses: <c>IndexedPngPalette.Replace</c> throws
    ///     <see cref="InvalidDataException" /> (bytes after IEND); keeping the old CRC leaves bytes 53 to 56 as they
    ///     were; a rewrite that drops the trailing bytes is 4 bytes short; one that recolors the last PLTE, or every
    ///     PLTE, changes bytes from 57 on in (b); a bounds check that forgets the 4 CRC bytes finds the PLTE in (d)
    ///     and throws writing its CRC.
    /// </summary>
    [Fact]
    public void PalettePairs_OnOddChunkLayouts_RewriteOnlyTheFirstWholePaletteChunk()
    {
        var entry = Entry(0x202030, 0x1C2B33);
        var sheet = Sheet();
        byte[] afterIend = [.. sheet, 0, 0, 0, 0];
        byte[] secondPalette = [.. sheet[..57], .. Chunk(PlteType, SheetPalette), .. sheet[57..]];
        var noIend = sheet[..^12];
        var cutCrc = sheet[..55];

        AssertOnlyThePaletteChunkChanged(afterIend, entry.ApplyPalettePairs(afterIend));
        AssertOnlyThePaletteChunkChanged(secondPalette, entry.ApplyPalettePairs(secondPalette));
        AssertOnlyThePaletteChunkChanged(noIend, entry.ApplyPalettePairs(noIend));
        Assert.Same(cutCrc, entry.ApplyPalettePairs(cutCrc));
    }

    /// <summary>
    ///     P5's check: the input's length, bytes 41 to 52 the recolored palette, bytes 53 to 56 the big-endian CRC-32
    ///     of <c>PLTE</c> and those 12 bytes (not the old CRC), every other byte as input.
    /// </summary>
    private static void AssertOnlyThePaletteChunkChanged(byte[] input, byte[] result)
    {
        Assert.Equal(input.Length, result.Length);
        Assert.Equal(RecoloredPalette, result[41..53]);
        byte[] body = [.. PlteType, .. RecoloredPalette];
        Assert.Equal(PkZipParser.ComputeCrc32(body), BinaryPrimitives.ReadUInt32BigEndian(result.AsSpan(53, 4)));
        Assert.NotEqual(input[53..57], result[53..57]);
        Assert.Equal(input[..41], result[..41]);
        Assert.Equal(input[57..], result[57..]);
    }

    /// <summary>The fixture sheet (see the type remarks).</summary>
    private static byte[] Sheet()
    {
        return IndexedPngEncoder.Encode(4, 1, Indices, SheetPalette, Alpha);
    }

    /// <summary>An image entry of <c>/s.png</c> with the given find and replace colors, in pair order.</summary>
    private static OblivionMobileAtlasSheet Entry(params int[] findReplace)
    {
        return new OblivionMobileAtlasSheet(1, "/s.png", default, Pairs(findReplace), []);
    }

    /// <summary>Each value as 3 big-endian bytes: find, replace, find, replace, and so on.</summary>
    private static byte[] Pairs(int[] values)
    {
        var bytes = new byte[values.Length * 3];
        for (var k = 0; k < values.Length; k++)
        {
            bytes[k * 3] = (byte)(values[k] >> 16);
            bytes[k * 3 + 1] = (byte)(values[k] >> 8);
            bytes[k * 3 + 2] = (byte)values[k];
        }

        return bytes;
    }

    /// <summary>One PNG chunk: big-endian length, type, data and the CRC-32 of type and data.</summary>
    private static byte[] Chunk(byte[] type, byte[] data)
    {
        byte[] body = [.. type, .. data];
        var chunk = new byte[body.Length + 8];
        BinaryPrimitives.WriteInt32BigEndian(chunk, data.Length);
        body.CopyTo(chunk, 4);
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(4 + body.Length), PkZipParser.ComputeCrc32(body));
        return chunk;
    }

    /// <summary>The decoded RGBA bytes.</summary>
    private static byte[] Pixels(byte[] png)
    {
        return PngImageDecoder.Decode(png).Pixels;
    }
}
