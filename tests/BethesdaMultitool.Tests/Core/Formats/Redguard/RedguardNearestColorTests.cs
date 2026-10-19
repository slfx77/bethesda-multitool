using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
///     RG.EXE's nearest-color search (<see cref="RedguardNearestColor" />, 0x4C09FA with its fallback 0x4C080E), on
///     palettes built so that each rule of the 2026-10-15 verifier's reading ([V] A4) decides the answer; RG.EXE's own
///     answers for necrosky.gxa's 256 entries are pinned in Bucket-B (RedguardSkyRetailTests).
/// </summary>
/// <remarks>
///     Every test palette is white (63, 63, 63) except the entries under test, so white's skip keeps every other entry out
///     of both passes. The luma pass accepts a difference of at most 0x18, and within 9 of the target per channel only six
///     offsets reach it (c - t = (1, -2, 8), (7, -3, -3), (8, -5, 5) and their negatives: 1, 2 and 3 luma units), so
///     those offsets build the luma-pass cases. Outside the window many more reach it (266 of the 272 offsets within 63
///     per channel that do, for example (5, 1, -19) at a difference of 0), so the window test decides answers.
/// </remarks>
public sealed class RedguardNearestColorTests
{
    private static readonly (byte R, byte G, byte B) Target = (20, 30, 40);

    /// <summary>The palette entries the remap test's image uses.</summary>
    private static readonly int[] UsedEntries = [0, 7, 8];

    /// <summary>
    ///     The luma tables were read from RG.EXE's image at 0x370679 + 0x100 t + 4 i (2026-10-19, all 192 entries linear):
    ///     entries 0, 1, 31 and 63 of each are 0, 19661, 609491, 1238643; 0, 38666, 1198646, 2435958; 0, 7209, 223479,
    ///     454167.
    /// </summary>
    [Fact]
    public void Luma_IsRgExesTables()
    {
        Assert.Equal(0, RedguardNearestColor.Luma(0, 0, 0));
        Assert.Equal((19_661, 609_491, 1_238_643), (RedguardNearestColor.Luma(1, 0, 0), RedguardNearestColor.Luma(31, 0, 0),
            RedguardNearestColor.Luma(63, 0, 0)));
        Assert.Equal((38_666, 1_198_646, 2_435_958), (RedguardNearestColor.Luma(0, 1, 0),
            RedguardNearestColor.Luma(0, 31, 0), RedguardNearestColor.Luma(0, 63, 0)));
        Assert.Equal((7_209, 223_479, 454_167), (RedguardNearestColor.Luma(0, 0, 1), RedguardNearestColor.Luma(0, 0, 31),
            RedguardNearestColor.Luma(0, 0, 63)));
    }

    /// <summary>
    ///     An exact match returns at once, so the EARLIEST equal entry wins (5, not 9), entry 0 is never a candidate, and the
    ///     target is masked to 6 bits first.
    /// </summary>
    [Fact]
    public void ExactMatch_ReturnsTheEarliestEntry_FromEntry1()
    {
        var palette = White();
        Set(palette, 0, Target);
        Set(palette, 5, Target);
        Set(palette, 9, Target);

        Assert.Equal(5, Nearest(palette, Target));
        Assert.Equal(5, RedguardNearestColor.Nearest(palette, (byte)(Target.R + 64), (byte)(Target.G + 128),
            (byte)(Target.B + 192)));

        var onlyZero = White();
        Set(onlyZero, 0, Target);
        Set(onlyZero, 50, Offset(Target, 1, -2, 8));
        Assert.Equal(50, Nearest(onlyZero, Target));
    }

    /// <summary>
    ///     The luma pass: the smallest luma difference wins (entry 20, one unit, before entry 30, two units, though 30 is
    ///     later), and an equal difference goes to the LATER entry (40 over 20 when both are one unit away).
    /// </summary>
    [Fact]
    public void LumaPass_TakesTheSmallestDifference_TiesToTheLaterEntry()
    {
        var palette = White();
        Set(palette, 20, Offset(Target, 1, -2, 8));
        Set(palette, 30, Offset(Target, 7, -3, -3));
        Assert.Equal(20, Nearest(palette, Target));

        Set(palette, 40, Offset(Target, -1, 2, -8));
        Assert.Equal(40, Nearest(palette, Target));
    }

    /// <summary>
    ///     The window keeps an equal luma out: (5, 1, -19) from the target has a luma difference of 0 but a blue difference
    ///     of 19, so the luma pass takes the in-window entry two luma units away; without the window, entry 10 would win.
    /// </summary>
    [Fact]
    public void LumaPass_IgnoresAnEqualLumaOutsideTheWindow()
    {
        var palette = White();
        Set(palette, 10, Offset(Target, 5, 1, -19));
        Set(palette, 20, Offset(Target, 7, -3, -3));
        Assert.Equal(RedguardNearestColor.Luma(Target.R, Target.G, Target.B), RedguardNearestColor.Luma(25, 31, 21));

        Assert.Equal(20, Nearest(palette, Target));
    }

    /// <summary>
    ///     When nothing is within 0x18 luma units the fallback ranks by the ones'-complement L1 distance: an entry one above
    ///     the target in a channel counts 0 and one below counts 1, so (21, 30, 40) at entry 40 beats (19, 30, 40) at entry
    ///     41, where a plain L1 distance would tie them and hand the later entry the answer.
    /// </summary>
    [Fact]
    public void Fallback_CountsANegativeDifferenceOneLess()
    {
        var palette = White();
        Set(palette, 40, Offset(Target, 1, 0, 0));
        Set(palette, 41, Offset(Target, -1, 0, 0));
        Assert.Equal(40, Nearest(palette, Target));

        Set(palette, 42, Offset(Target, 1, 0, 0));
        Assert.Equal(42, Nearest(palette, Target));
    }

    /// <summary>White (63, 63, 63) is skipped by both passes, but an exact white target still matches it.</summary>
    [Fact]
    public void White_IsSkipped_UnlessItIsTheTarget()
    {
        var palette = White();
        Set(palette, 9, (40, 40, 40));
        Assert.Equal(9, Nearest(palette, (62, 62, 62)));
        Assert.Equal(1, Nearest(palette, (63, 63, 63)));
    }

    /// <summary>
    ///     The remap table is <see cref="RedguardNearestColor.Nearest" /> of every image palette entry over the world palette;
    ///     the tables apply it only when the stored image palette differs from the world palette shifted right 2, and count
    ///     the used entries it changed.
    /// </summary>
    [Fact]
    public void RemapTable_AppliesOnlyWhenThePalettesDiffer()
    {
        var world = RedguardSkyTestData.DistinctRgb();
        var world6 = RedguardSkyTestData.SixBit(world);
        var image = (byte[])world6.Clone();
        image[3 * 7] ^= 1;
        var table = RedguardNearestColor.RemapTable(image, world6);
        Assert.Equal(256, table.Length);
        for (var entry = 0; entry < 256; entry++)
        {
            Assert.Equal(RedguardNearestColor.Nearest(world6, image[3 * entry], image[3 * entry + 1],
                image[3 * entry + 2]), table[entry]);
        }

        var pixels = new byte[512 * 512];
        pixels[0] = 7;
        pixels[1] = 8;
        var haze = Enumerable.Repeat((byte)0, 16_384).Select(static (_, k) => (byte)k).ToArray();
        var palette = Palette.LoadDaggerfallCol(XnGineTestTextureBuilder.ColFile(world));
        var hazeTable = RedguardShadeTable.Parse(haze, "HAZE.000");
        var same = RedguardSkyTables.TryLoad(RedguardGxaFile.Parse(RedguardSkyTestData.Gxa(512, 512, pixels, world6),
            "same.gxa"), palette, hazeTable, out var reason);
        Assert.NotNull(same);
        Assert.Null(reason);
        Assert.False(same.LoadRemap);
        Assert.Equal(7, same.TextureRow(0)[0]);

        var remapped = RedguardSkyTables.TryLoad(RedguardGxaFile.Parse(RedguardSkyTestData.Gxa(512, 512, pixels, image),
            "remapped.gxa"), palette, hazeTable, out reason);
        Assert.NotNull(remapped);
        Assert.True(remapped.LoadRemap);
        Assert.Equal(table[7], remapped.TextureRow(0)[0]);
        Assert.Equal(table[8], remapped.TextureRow(0)[1]);
        Assert.Equal(table[0], remapped.TextureRow(1)[0]);
        Assert.Equal(UsedEntries.Count(entry => table[entry] != entry), remapped.RemappedEntries);
    }

    private static byte Nearest(byte[] palette, (byte R, byte G, byte B) target)
    {
        return RedguardNearestColor.Nearest(palette, target.R, target.G, target.B);
    }

    private static byte[] White()
    {
        var palette = new byte[768];
        palette.AsSpan(3).Fill(63);
        return palette;
    }

    private static void Set(byte[] palette, int entry, (byte R, byte G, byte B) color)
    {
        palette[3 * entry] = color.R;
        palette[3 * entry + 1] = color.G;
        palette[3 * entry + 2] = color.B;
    }

    private static (byte R, byte G, byte B) Offset((byte R, byte G, byte B) color, int red, int green, int blue)
    {
        return ((byte)(color.R + red), (byte)(color.G + green), (byte)(color.B + blue));
    }
}
