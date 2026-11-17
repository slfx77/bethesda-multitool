using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Shadowkey;

/// <summary>
///     The 3D form of a Shadowkey sprite against its 2D form, on synthetic blobs written from the literal layout
///     (<see cref="ShadowkeySpriteTestData.Sprite" />), never by a production writer. The main sprite has the shape of the
///     second reader's synthetic sprite (VERIFY.md section 2 of the billboard reading): 16 x 4, palette entry n = 0x0100 + n
///     (so no entry is the 0x0F0F key), row 0 the span [3, 13) holding indices 10 to 19, row 1 [0, 16) holding 30 to 45,
///     row 2 the one-pixel span [7, 8) holding 50, row 3 empty. The expected pixels are written here from the rule (each
///     4-bit channel of the entry times 17; the 3D form leaves out the stored pixel at column X0 of each row), not taken
///     from the code under test.
/// </summary>
public sealed class ShadowkeyBillboardPictureTests
{
    /// <summary>The main sprite's width.</summary>
    private const int Width = 16;

    /// <summary>The main sprite's height.</summary>
    private const int Height = 4;

    /// <summary>The palette entry 0x0F0F, which the game never draws.</summary>
    private const ushort Key = 0x0F0F;

    /// <summary>A palette of 256 entries, entry n = 0x0100 + n: all distinct and none the key.</summary>
    private static readonly ushort[] Ramp = Enumerable.Range(0, 256).Select(static n => (ushort)(0x0100 + n)).ToArray();

    /// <summary>The 2D form's row 0 indices with transparent index 0: columns 3 to 12 hold 10 to 19.</summary>
    private static readonly byte[] BlitRowZeroIndices = [0, 0, 0, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 0, 0, 0];

    /// <summary>
    ///     Row 0 of the 3D form, columns 3 to 12, by index (-1 transparent): the span's first pixel (index 10) is left out
    ///     and every other column shows its own index (VERIFY.md section 2, the 1x row).
    /// </summary>
    private static readonly int[] BillboardRowZero = [-1, 11, 12, 13, 14, 15, 16, 17, 18, 19];

    /// <summary>
    ///     Row 0 at twice the size, destination columns 6 to 25 (each samples source column j / 2): 6 and 7 sample the
    ///     left-out column 3, then 11, 11, 12, 12, ... 19, 19 (VERIFY.md section 2, the 2x row).
    /// </summary>
    private static readonly int[] TwiceRowZero =
        [-1, -1, 11, 11, 12, 12, 13, 13, 14, 14, 15, 15, 16, 16, 17, 17, 18, 18, 19, 19];

    /// <summary>Row 0 at half the size, destination columns 2 to 6 (each samples source column 2 j): 11, 13, 15, 17, 19.</summary>
    private static readonly int[] HalfRowZero = [11, 13, 15, 17, 19];

    /// <summary>
    ///     The 3D form leaves out each row span's first stored pixel: row 0 is transparent at column 3 and shows indices 11
    ///     to 19 at columns 4 to 12; row 1 is transparent at column 0 and shows 31 to 45 at 1 to 15; the one-pixel row 2 and
    ///     the empty row 3 show nothing. Control: the 2D form differs at exactly the three first pixels, which is
    ///     BillboardSkippedPixelCount. Catches the last pixel dropped instead of the first, image column 0 dropped instead of
    ///     the span's first, pixels of index 0 dropped, and a one-pixel span drawn.
    /// </summary>
    [Fact]
    public void TheFirstStoredPixelOfEachRow_IsLeftOut()
    {
        var sprite = MainSprite();

        var billboard = sprite.ToBillboardRgba();
        var blit = sprite.ToBlitRgba();

        Assert.Equal(Width * Height * 4, billboard.Length);
        for (var x = 0; x < Width; x++)
        {
            var expected = x is >= 4 and <= 12 ? Color(10 + x - 3) : Transparent;
            Assert.Equal(expected, Pixel(billboard, x, 0));
            Assert.Equal(x == 0 ? Transparent : Color(30 + x), Pixel(billboard, x, 1));
            Assert.Equal(Transparent, Pixel(billboard, x, 2));
            Assert.Equal(Transparent, Pixel(billboard, x, 3));
        }

        Assert.Equal(3, sprite.BillboardSkippedPixelCount);
        Assert.Equal(3, DifferingPixels(blit, billboard));
        Assert.Equal(Color(10), Pixel(blit, 3, 0));
        Assert.Equal(Color(30), Pixel(blit, 0, 1));
        Assert.Equal(Color(50), Pixel(blit, 7, 2));
    }

    /// <summary>
    ///     No column is shifted: row 0 column 4 shows index 11's color. Catches the mesh skin's one-word shift (a span moved
    ///     one column, which would show index 10 there).
    /// </summary>
    [Fact]
    public void NoColumnIsShifted()
    {
        var billboard = MainSprite().ToBillboardRgba();

        Assert.Equal(Color(11), Pixel(billboard, 4, 0));
        Assert.NotEqual(Color(10), Pixel(billboard, 4, 0));
    }

    /// <summary>
    ///     The source-texel rule at twice and half the size, sampled here from the 1x picture (destination column j shows
    ///     source column floor(j / scale)). It holds by construction once the 1x picture is right; it records VERIFY.md
    ///     section 2's 2x and 0.5x rows and tells nothing apart that the first test does not.
    /// </summary>
    [Fact]
    public void TheSourceTexelRule_GivesTheEmulatedRowsAtTwiceAndHalfSize()
    {
        var billboard = MainSprite().ToBillboardRgba();

        Assert.Equal(BillboardRowZero, Enumerable.Range(3, 10).Select(x => IndexAt(billboard, x)));
        Assert.Equal(TwiceRowZero, Enumerable.Range(6, 20).Select(j => IndexAt(billboard, j / 2)));
        Assert.Equal(HalfRowZero, Enumerable.Range(2, 5).Select(j => IndexAt(billboard, 2 * j)));
    }

    /// <summary>
    ///     A first stored pixel whose palette ENTRY is 0x0F0F is transparent in both forms, so the two forms differ in one
    ///     pixel fewer than BillboardSkippedPixelCount (0 against 1); a keyed entry at the second column is transparent in
    ///     both forms too. Control: the same row whose first pixel names another
    ///     entry differs in that pixel. Catches the key confused with the skip (a skip that only blanks keyed pixels, or a
    ///     key that is drawn in one form).
    /// </summary>
    [Fact]
    public void AKeyedEntry_IsTransparentInBothForms()
    {
        var keyedPalette = (ushort[])Ramp.Clone();
        keyedPalette[5] = Key;
        var keyed = Parse(ShadowkeySpriteTestData.Sprite(4, 1, keyedPalette, [Row(0, 5, 1, 2, 3)]));
        var plain = Parse(ShadowkeySpriteTestData.Sprite(4, 1, Ramp, [Row(0, 6, 1, 2, 3)]));

        Assert.Equal(Transparent, Pixel(keyed.ToBlitRgba(), 0, 0, 4));
        Assert.Equal(Transparent, Pixel(keyed.ToBillboardRgba(), 0, 0, 4));
        Assert.Equal(1, keyed.BillboardSkippedPixelCount);
        Assert.Equal(0, DifferingPixels(keyed.ToBlitRgba(), keyed.ToBillboardRgba()));
        Assert.Equal(1, DifferingPixels(plain.ToBlitRgba(), plain.ToBillboardRgba()));
        var inner = Parse(ShadowkeySpriteTestData.Sprite(4, 1, keyedPalette, [Row(0, 6, 5, 2, 3)]));
        Assert.Equal(Transparent, Pixel(inner.ToBlitRgba(), 1, 0, 4));
        Assert.Equal(Transparent, Pixel(inner.ToBillboardRgba(), 1, 0, 4));
        Assert.Equal(Color(2), Pixel(inner.ToBillboardRgba(), 2, 0, 4));
        Assert.Equal(1, DifferingPixels(inner.ToBlitRgba(), inner.ToBillboardRgba()));
    }

    /// <summary>
    ///     A 256 x 1 sprite whose row uses every index (as retail slots 1 and 154 do): no index is free, so
    ///     ToBillboardImage is null, and both RGBA forms keep the pixel of index 255. Control: ToImage, which fills with
    ///     index 255 here, blanks it and says so. Catches index 255 blanked in the exact forms.
    /// </summary>
    [Fact]
    public void ASpriteUsingEveryIndex_IsExact()
    {
        var indices = Enumerable.Range(0, 256).Select(static n => (byte)n).ToArray();
        var sprite = Parse(ShadowkeySpriteTestData.Sprite(256, 1, Ramp, [(0, 256, indices)]));

        Assert.Null(sprite.ToBillboardImage());
        Assert.Equal(Color(255), Pixel(sprite.ToBillboardRgba(), 255, 0, 256));
        Assert.Equal(Color(255), Pixel(sprite.ToBlitRgba(), 255, 0, 256));
        Assert.Equal(Transparent, Pixel(sprite.ToBillboardRgba(), 0, 0, 256));
        var image = sprite.ToImage();
        Assert.True(image.TransparentIndexAliasesPixels);
        Assert.Equal(0, image.ToDecodedTexture().Pixels[255 * 4 + 3]);
    }

    /// <summary>
    ///     A span of length 0 (x0 = x1 = 5; the parser admits it) has no first pixel: BillboardSkippedPixelCount counts only
    ///     the one-pixel row of the second line, and neither form paints anything on the first. Catches a count of rows that
    ///     are not empty markers instead of rows with a stored pixel.
    /// </summary>
    [Fact]
    public void AZeroLengthSpan_HasNoFirstPixel()
    {
        var sprite = Parse(ShadowkeySpriteTestData.Sprite(8, 2, Ramp, [(5, 5, Array.Empty<byte>()), Row(2, 1)]));

        Assert.Equal(1, sprite.BillboardSkippedPixelCount);
        for (var x = 0; x < 8; x++)
        {
            Assert.Equal(Transparent, Pixel(sprite.ToBlitRgba(), x, 0, 8));
            Assert.Equal(Transparent, Pixel(sprite.ToBillboardRgba(), x, 0, 8));
        }

        Assert.Equal(Color(1), Pixel(sprite.ToBlitRgba(), 2, 1, 8));
        Assert.Equal(Transparent, Pixel(sprite.ToBillboardRgba(), 2, 1, 8));
    }

    /// <summary>
    ///     ToBlitRgba is the 2D form: equal to ToImage resolved through its palette (alpha everywhere, color where a pixel
    ///     shows), and different from the 3D form at the three first pixels. Catches the billboard rule applied to both forms.
    /// </summary>
    [Fact]
    public void TheBlitForm_KeepsTheFirstPixel()
    {
        var sprite = MainSprite();
        var blit = sprite.ToBlitRgba();
        var image = sprite.ToImage().ToDecodedTexture().Pixels;

        Assert.False(sprite.ToImage().TransparentIndexAliasesPixels);
        Assert.Equal(Visible(image), Visible(blit));
        Assert.Equal(3, DifferingPixels(blit, sprite.ToBillboardRgba()));
    }

    /// <summary>
    ///     The 2D form ToImage is not changed: transparent index 0 (the lowest free one), row 0's indices with the span's
    ///     first pixel, index 10, at column 3. Guards the decision that the 3D form is a new decode beside it.
    /// </summary>
    [Fact]
    public void ToImage_IsUnchanged()
    {
        var image = MainSprite().ToImage();

        Assert.Equal(0, image.TransparentIndex);
        Assert.False(image.TransparentIndexAliasesPixels);
        Assert.Equal(BlitRowZeroIndices, image.Bitmap.Indices.Take(Width));
    }

    /// <summary>
    ///     The 3D form as indices: the free slot (0) fills the transparent pixels and the left-out first pixels, so it
    ///     resolves to the RGBA form wherever a pixel shows; no painted pixel is blanked. Catches the indexed form keeping
    ///     the first pixel while the RGBA form drops it.
    /// </summary>
    [Fact]
    public void TheIndexedBillboard_ResolvesToTheRgbaForm()
    {
        var sprite = MainSprite();
        var image = sprite.ToBillboardImage();

        Assert.NotNull(image);
        Assert.Equal(0, image.TransparentIndex);
        Assert.False(image.TransparentIndexAliasesPixels);
        Assert.Equal(Visible(sprite.ToBillboardRgba()), Visible(image.ToDecodedTexture().Pixels));
    }

    /// <summary>The main sprite (see the type remarks).</summary>
    private static ShadowkeySprite MainSprite()
    {
        (int X0, int X1, byte[] Indices)[] rows =
        [
            (3, 13, Enumerable.Range(10, 10).Select(static n => (byte)n).ToArray()),
            (0, 16, Enumerable.Range(30, 16).Select(static n => (byte)n).ToArray()),
            Row(7, 50),
            (ShadowkeySpriteTestData.EmptyRowMarker, ShadowkeySpriteTestData.EmptyRowMarker, Array.Empty<byte>())
        ];
        return Parse(ShadowkeySpriteTestData.Sprite(Width, Height, Ramp, rows));
    }

    /// <summary>A row whose span starts at <paramref name="x0" /> and holds <paramref name="indices" />.</summary>
    private static (int X0, int X1, byte[] Indices) Row(int x0, params ReadOnlySpan<byte> indices)
    {
        return (x0, x0 + indices.Length, indices.ToArray());
    }

    private static ShadowkeySprite Parse(byte[] blob)
    {
        return ShadowkeySpritePack.ParseSprite(blob, 0, "test.spr[0]");
    }

    /// <summary>The transparent pixel of both RGBA forms.</summary>
    private static (byte R, byte G, byte B, byte A) Transparent => (0, 0, 0, 0);

    /// <summary>Index n's color by the rule: entry 0x0100 + n, each 4-bit channel times 17, alpha 255.</summary>
    private static (byte R, byte G, byte B, byte A) Color(int index)
    {
        var entry = 0x0100 + index;
        return ((byte)(((entry >> 8) & 0xF) * 17), (byte)(((entry >> 4) & 0xF) * 17), (byte)((entry & 0xF) * 17), 255);
    }

    private static (byte R, byte G, byte B, byte A) Pixel(byte[] rgba, int x, int y, int width = Width)
    {
        var at = (y * width + x) * 4;
        return (rgba[at], rgba[at + 1], rgba[at + 2], rgba[at + 3]);
    }

    /// <summary>The palette index a row-0 pixel of the main sprite shows (the inverse of <see cref="Color" />), or -1.</summary>
    private static int IndexAt(byte[] rgba, int x)
    {
        var (r, g, b, a) = Pixel(rgba, x, 0);
        return a == 0 ? -1 : (((r / 17) << 8) | ((g / 17) << 4) | (b / 17)) - 0x0100;
    }

    /// <summary>The number of pixels whose four bytes differ.</summary>
    private static int DifferingPixels(byte[] first, byte[] second)
    {
        Assert.Equal(first.Length, second.Length);
        var count = 0;
        for (var at = 0; at < first.Length; at += 4)
        {
            if (!first.AsSpan(at, 4).SequenceEqual(second.AsSpan(at, 4)))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>RGBA with the color of every transparent pixel cleared, so two encodings of transparency compare equal.</summary>
    private static byte[] Visible(byte[] rgba)
    {
        var copy = (byte[])rgba.Clone();
        for (var at = 0; at < copy.Length; at += 4)
        {
            if (copy[at + 3] == 0)
            {
                copy[at] = 0;
                copy[at + 1] = 0;
                copy[at + 2] = 0;
            }
        }

        return copy;
    }
}
