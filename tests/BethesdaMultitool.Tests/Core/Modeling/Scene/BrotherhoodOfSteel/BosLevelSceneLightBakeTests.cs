using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The S11 lowering of the vertex color into the images (<see cref="BosLevelSceneLightBake" />): the palette bake of a
///     constant element (MODULATE then the alpha class, exact, above 0x80 too), and the truecolor bake of a lit element at
///     texel centers (interpolation inside the triangles, the one-texel ring, the unreached texels, the first of two
///     triangles reusing a texel, a cutout's coverage decided per texel by its own Af). Expected values are written out here
///     from the GS arithmetic, never read back from the code under test.
/// </summary>
public sealed class BosLevelSceneLightBakeTests
{
    /// <summary>Three palette entries (R | G &lt;&lt; 8 | B &lt;&lt; 16 | A &lt;&lt; 24, PS2 alpha 0..0x80).</summary>
    private static readonly uint[] Entries = [Pack(200, 100, 50, 0x40), Pack(10, 255, 128, 0), Pack(255, 255, 255, 0x80)];

    /// <summary>BRDG_1's vertex color (180, 140, 120), above 0x80 on R and G, with Af 0x80.</summary>
    private static readonly BosWorldVertexColor Bright = new(180, 140, 120, 0x80);

    private static readonly byte[] BrightModulated = [255, 109, 46, 14, 255, 120, 255, 255, 239];

    private static readonly byte[] BrightDarkened = [127, 54, 23, 14, 255, 120, 0, 0, 0];

    private static readonly byte[] BrightCoverage = [0, 255, 0];

    /// <summary>
    ///     ⚑ A constant element's palette: each entry modulated by Cf (200 x 180 >> 7 = 281 saturates to 255, 100 x 140 >> 7
    ///     = 109, 50 x 120 >> 7 = 46; 255 x 120 >> 7 = 239), then its class: a flag-0x10 element keeps it, a plain element
    ///     darkens it by As = (At x 0x80) >> 7 (entry 0, At 0x40: 255 to 127, 109 to 54, 46 to 23; entry 2, At 0x80: to 0),
    ///     a cutout keeps the modulated RGB with a coverage of 255 only where As is below 0x2F (entry 1, At 0).
    ///     ⛔ Control: at the neutral 0x80 the bake is S10's lowering byte for byte (BosWorldAlpha's stored, darkened and
    ///     coverage palettes), which differs from the bright bake.
    /// </summary>
    [Fact]
    public void Palette_ModulatesEachEntryThenLowersItsClass()
    {
        Assert.Equal(BrightModulated,
            BosLevelSceneLightBake.Palette(Entries, BosPlatform.Ps2, BosWorldAlphaClass.Environment, Bright).Rgb);
        Assert.Equal(BrightDarkened,
            BosLevelSceneLightBake.Palette(Entries, BosPlatform.Ps2, BosWorldAlphaClass.Plain, Bright).Rgb);
        var (rgb, coverage) = BosLevelSceneLightBake.Palette(Entries, BosPlatform.Ps2, BosWorldAlphaClass.Cutout, Bright);
        Assert.Equal(BrightModulated, rgb);
        Assert.Equal(BrightCoverage, coverage);

        // ⛔ Control: the neutral color reproduces S10.
        var neutral = new BosWorldVertexColor(0x80, 0x80, 0x80, 0x80);
        Assert.Equal(BosWorldAlpha.StoredRgb(Entries),
            BosLevelSceneLightBake.Palette(Entries, BosPlatform.Ps2, BosWorldAlphaClass.Environment, neutral).Rgb);
        Assert.Equal(BosWorldAlpha.DarkenedRgb(Entries, BosPlatform.Ps2, 0x80),
            BosLevelSceneLightBake.Palette(Entries, BosPlatform.Ps2, BosWorldAlphaClass.Plain, neutral).Rgb);
        Assert.Equal(BosWorldAlpha.CutoutCoverage(Entries, BosPlatform.Ps2, 0x80),
            BosLevelSceneLightBake.Palette(Entries, BosPlatform.Ps2, BosWorldAlphaClass.Cutout, neutral).Transparency);
        Assert.NotEqual(BosWorldAlpha.StoredRgb(Entries), BrightModulated);
    }

    /// <summary>
    ///     ⚑ A lit 4 x 4 element of two triangles over the square, corner colors (128, 0, 0), (0, 128, 0), (0, 0, 128) and
    ///     (0, 0, 0): each texel center (x + 0.5, y + 0.5) takes the barycentric mix of its triangle's corners, rounded to
    ///     nearest, and a white texel modulated by it (min(255, 255 x c >> 7)); every texel is inside, none conflicts (the
    ///     four on the shared edge mix the same two corners in both triangles).
    ///     ⛔ Control: one color for every texel (a palette bake) cannot hold the 16 distinct colors.
    /// </summary>
    [Fact]
    public void Texels_InterpolateTheCornerColorsAtTexelCenters()
    {
        var image = White(4, 4);
        BosLevelSceneLitTriangle[] triangles =
        [
            new(Corner(0, 0, 128, 0, 0), Corner(4, 0, 0, 128, 0), Corner(0, 4, 0, 0, 128)),
            new(Corner(4, 0, 0, 128, 0), Corner(0, 4, 0, 0, 128), Corner(4, 4, 0, 0, 0))
        ];

        var baked = BosLevelSceneLightBake.Texels(image, BosWorldAlphaClass.Environment, triangles,
            new BosWorldVertexColor(1, 2, 3, 0x80));

        Assert.False(baked.HasAlpha);
        Assert.Equal((16L, 0L, 0L, 0L), (baked.Inside, baked.Extended, baked.Unreached, baked.Conflicting));
        for (var y = 0; y < 4; y++)
        {
            for (var x = 0; x < 4; x++)
            {
                var (r, g, b) = ExpectedSquare(x + 0.5, y + 0.5);
                var at = 3 * (y * 4 + x);
                Assert.Equal((White(r), White(g), White(b)), (baked.Pixels[at], baked.Pixels[at + 1], baked.Pixels[at + 2]));
            }
        }

        // ⛔ Control: one color for the whole element (a palette bake) cannot hold the 16 texels' 16 distinct colors.
        Assert.Equal(16, baked.Pixels.Chunk(3).Select(static p => (p[0], p[1], p[2])).Distinct().Count());
    }

    /// <summary>
    ///     ⚑ One triangle (0, 0)-(2, 0)-(0, 2) on an 8 x 8 texture: 3 texel centers lie inside (two on its edge), the other
    ///     13 texels of the box extended by one texel take its (constant) color, and the 48 beyond keep the unlit color.
    ///     ⛔ Control: the unlit color differs from the triangle's, so the counts are visible in the pixels.
    /// </summary>
    [Fact]
    public void Texels_ExtendOneTexelAndLeaveTheRestUnlit()
    {
        var image = White(8, 8);
        BosLevelSceneLitTriangle[] triangle =
            [new(Corner(0, 0, 200, 200, 200), Corner(2, 0, 200, 200, 200), Corner(0, 2, 200, 200, 200))];

        var baked = BosLevelSceneLightBake.Texels(image, BosWorldAlphaClass.Environment, triangle,
            new BosWorldVertexColor(64, 64, 64, 0x80));

        Assert.Equal((3L, 13L, 48L), (baked.Inside, baked.Extended, baked.Unreached));
        Assert.Equal(255, baked.Pixels[3 * (3 * 8 + 3)]);
        Assert.Equal(127, baked.Pixels[3 * (4 * 8 + 4)]);

        // ⛔ Control.
        Assert.NotEqual(White(200), White(64));
    }

    /// <summary>
    ///     ⚑ Two triangles reusing the same texels in different colors: every covered texel keeps the FIRST triangle's color
    ///     and is counted as conflicting.
    ///     ⛔ Control: the second triangle's color is another.
    /// </summary>
    [Fact]
    public void Texels_KeepTheFirstOfTwoTrianglesReusingATexel()
    {
        var image = White(2, 2);
        BosLevelSceneLitTriangle[] triangles =
        [
            new(Corner(0, 0, 100, 0, 0), Corner(4, 0, 100, 0, 0), Corner(0, 4, 100, 0, 0)),
            new(Corner(0, 0, 0, 100, 0), Corner(4, 0, 0, 100, 0), Corner(0, 4, 0, 100, 0))
        ];

        var baked = BosLevelSceneLightBake.Texels(image, BosWorldAlphaClass.Environment, triangles,
            new BosWorldVertexColor(0, 0, 0, 0x80));

        Assert.Equal((4L, 4L), (baked.Inside, baked.Conflicting));
        Assert.Equal((White(100), (byte)0), (baked.Pixels[0], baked.Pixels[1]));

        // ⛔ Control.
        Assert.NotEqual((byte)0, White(100));
    }

    /// <summary>
    ///     ⚑ A cutout decides each texel with its own Af: a texture of At 50 everywhere; a triangle whose Af runs from 100
    ///     at x = 0 to 128 at x = 4: As = (50 x Af) >> 7 is 39 (kept, below 0x2F) near x = 0 and 50 (discarded) near x = 4.
    ///     ⛔ Control: the level's one Af (128) would discard every texel.
    /// </summary>
    [Fact]
    public void Texels_DecideACutoutPerTexelWithItsOwnAlpha()
    {
        var image = new BosLevelSceneBakeSource(4, 1, new byte[4], [.. Enumerable.Repeat(Pack(128, 128, 128, 50), 256)],
            BosPlatform.Ps2);
        BosLevelSceneLitTriangle[] triangles =
        [
            new(Corner(0, -4, 128, 128, 128, 100), Corner(4, -4, 128, 128, 128, 128), Corner(0, 4, 128, 128, 128, 100)),
            new(Corner(4, -4, 128, 128, 128, 128), Corner(0, 4, 128, 128, 128, 100), Corner(4, 4, 128, 128, 128, 128))
        ];

        var baked = BosLevelSceneLightBake.Texels(image, BosWorldAlphaClass.Cutout, triangles,
            new BosWorldVertexColor(128, 128, 128, 128));

        Assert.True(baked.HasAlpha);
        Assert.Equal(255, baked.Pixels[3]);
        Assert.Equal(0, baked.Pixels[4 * 3 + 3]);

        // ⛔ Control: the level's Af.
        Assert.False(BosWorldAlpha.CutoutKeeps(50, 128));
        Assert.True(BosWorldAlpha.CutoutKeeps(50, 103));
    }

    /// <summary>The expected mix at (u, v) on the 4 x 4 square of <see cref="Texels_InterpolateTheCornerColorsAtTexelCenters" />.</summary>
    /// <remarks>
    ///     First triangle (u + v &lt;= 4): weights 1 - u/4 - v/4, u/4, v/4 on the red, green and blue corners. Second: with c
    ///     = (u + v) / 4 - 1 on the black corner, u/4 - c on green and v/4 - c on blue.
    /// </remarks>
    private static (int R, int G, int B) ExpectedSquare(double u, double v)
    {
        if (u + v <= 4)
        {
            return (Round(128 * (1 - u / 4 - v / 4)), Round(128 * u / 4), Round(128 * v / 4));
        }

        var black = (u + v) / 4 - 1;
        return (0, Round(128 * (u / 4 - black)), Round(128 * (v / 4 - black)));
    }

    private static int Round(double value)
    {
        return (int)Math.Floor(value + 0.5);
    }

    /// <summary>A white texel modulated by one channel: min(255, 255 x c >> 7).</summary>
    private static byte White(int channel)
    {
        return (byte)Math.Min(255, (255 * channel) >> 7);
    }

    /// <summary>A texture of one opaque white entry everywhere.</summary>
    private static BosLevelSceneBakeSource White(int width, int height)
    {
        return new BosLevelSceneBakeSource(width, height, new byte[width * height],
            [.. Enumerable.Repeat(Pack(255, 255, 255, 0), 256)], BosPlatform.Ps2);
    }

    private static BosLevelSceneLitCorner Corner(double u, double v, byte r, byte g, byte b, byte a = 0x80)
    {
        return new BosLevelSceneLitCorner(u, v, new BosWorldVertexColor(r, g, b, a));
    }

    private static uint Pack(int r, int g, int b, int a)
    {
        return (uint)(r | (g << 8) | (b << 16) | (a << 24));
    }
}
