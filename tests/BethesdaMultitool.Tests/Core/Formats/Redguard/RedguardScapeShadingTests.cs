using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Tests.Core.Worlds.Redguard;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
///     RG.EXE's scape shading (B6) on synthetic inputs: the row arithmetic, the normal, the wrap, the polygon census, the
///     SHADE table remap and the WORLD.INI light. Every expected value is hand-derived or computed by an independent Python
///     walk of the same rule (TestOutput/redguard-lit-terrain-20261010/scripts/synthetic.py and wall.py), never by the code
///     under test; each test also names the near miss it rejects.
/// </summary>
/// <remarks>
///     The lights are the retail ones of ISLAND's worlds 1 and 28: ambient 36, sun (-63000, 30000, -10000), brightness 28,
///     SHADE.000; and ambient 22, sun (-63000, 10000, -10000), brightness 16, SHADE.028.
/// </remarks>
public sealed class RedguardScapeShadingTests
{
    private static readonly RedguardScapeLight World1 = new(1, 36, -63000, 30000, -10000, 28, 0);

    private static readonly RedguardScapeLight World28 = new(28, 22, -63000, 10000, -10000, 16, 28);

    /// <summary>A flat cell's normal: (0, -65,536, 0) in world units, Y down.</summary>
    private static readonly (long X, long Y, long Z) Flat = (0, -65_536, 0);

    /// <summary>
    ///     Flat ground lands on ambient plus the floored sun term: 30,000 x 65,536 x 28 / 2^31 = 25.63, so world 1's row is
    ///     36 + 25 = 61 where rounding would give 62; world 28's term is 4.88, row 22 + 4 = 26 where rounding gives 27. Both
    ///     are the rows the B6 verifier's emulation put every flat ISLAND polygon on (2,174 and 2,209 of them).
    /// </summary>
    [Fact]
    public void FlatGround_LandsOnAmbientPlusTheFlooredSunTerm()
    {
        var day = RedguardScapeShading.Shade(World1, Flat);
        var dusk = RedguardScapeShading.Shade(World28, Flat);

        Assert.Equal(new RedguardScapeShade(61, true, false), day);
        Assert.Equal(new RedguardScapeShade(26, true, false), dusk);
        Assert.Equal(61, day.VariantRow);
        Assert.False(day.IsUnshaded);
    }

    /// <summary>
    ///     A ramp falling 160 units toward +x across one cell: corners a = (0, -160, 65,536), d = (0, -160, 65,280) and
    ///     c = (256, 0, 65,280) give n = (d - a) x (c - d) = (40,960, -65,536, 0), unnormalized. Under world 28 the term is
    ///     3,235,840,000 x 16 / 2^31 = 24.1, row 46; the normalized-Lambert near miss (n scaled to length 65,536) gives 42.
    /// </summary>
    [Fact]
    public void SlopedCell_UsesTheUnnormalizedRightHandNormal()
    {
        var normal = RedguardScapeShading.Normal((0, -160, 65_536), (0, -160, 65_280), (256, 0, 65_280));

        Assert.Equal((40_960L, -65_536L, 0L), normal);
        Assert.Equal(46, RedguardScapeShading.Shade(World28, normal).Row);
        Assert.Equal((-40_960L, 65_536L, 0L),
            RedguardScapeShading.Normal((0, -160, 65_536), (256, 0, 65_280), (0, -160, 65_280)));
    }

    /// <summary>
    ///     A polygon facing away from the sun (sun . n = 1,925,120,000 under world 28) stays at the ambient row and gets no
    ///     sun term; so does every polygon when the sun's brightness is not positive (RG.EXE adds no sun light then).
    /// </summary>
    [Fact]
    public void FacingAway_OrNoSun_StaysAtTheAmbientRow()
    {
        Assert.Equal(new RedguardScapeShade(22, false, false),
            RedguardScapeShading.Shade(World28, (-40_960, -65_536, 0)));
        Assert.Equal(new RedguardScapeShade(22, false, false),
            RedguardScapeShading.Shade(World28 with { Brightness = 0 }, Flat));
        Assert.Equal(new RedguardScapeShade(36, false, false),
            RedguardScapeShading.Shade(World1, (0, 0, 0)));
    }

    /// <summary>
    ///     One raised corner (height index 10, 160 units, at grid point (11, 21)) makes cell (11, 21) nonplanar, so RG.EXE
    ///     draws it as two triangles: (a, d, c) with n = (0, -65,536, -40,960) on row 23 and (a, c, b) with n = (40,960,
    ///     -65,536, 0) on row 46 under world 28. One normal per quad (the two averaged, (20,480, -65,536, -20,480)) puts
    ///     both on row 34, which neither triangle is. A flat cell is one planar polygon.
    /// </summary>
    [Fact]
    public void SplitCell_ShadesEachTriangle_NotTheQuad()
    {
        var world = RedguardWldFile.Parse(RedguardWorldTestData.Wld(static (x, z) => (x, z) is (11, 21) ? (byte)10 : (byte)0,
            static (_, _) => 0), "CORNER.WLD");

        var adc = RedguardScapeShading.NormalAdc(world, 11, 21);
        var acb = RedguardScapeShading.NormalAcb(world, 11, 21);
        var quad = ((adc.X + acb.X) / 2, (adc.Y + acb.Y) / 2, (adc.Z + acb.Z) / 2);

        Assert.True(RedguardScapeShading.IsSplit(world, 11, 21));
        Assert.False(RedguardScapeShading.IsSplit(world, 40, 40));
        Assert.Equal((0L, -65_536L, -40_960L), adc);
        Assert.Equal((40_960L, -65_536L, 0L), acb);
        Assert.Equal(23, RedguardScapeShading.Shade(World28, adc).Row);
        Assert.Equal(46, RedguardScapeShading.Shade(World28, acb).Row);
        Assert.Equal(34, RedguardScapeShading.Shade(World28, quad).Row);
        Assert.Equal(Flat, RedguardScapeShading.NormalAdc(world, 40, 40));
    }

    /// <summary>
    ///     The wrap: the cx = 0 border wall's normal (450,560, -65,536, 0) under world 1 gives -(sun . n) b =
    ///     849,838,080,000, past 2^39, where RG.EXE's 32-bit product wraps: restated here, the engine's product
    ///     3,319,680,000 is -975,287,296 as an int32, the handler adds ((p &gt;&gt; 15) &amp; ~0xFF) = -29,952 to 36 x 256, and
    ///     the row is -81, below the table. BMT keeps the product whole: row 36 + 395 = 431, unshaded, reported wrapped.
    ///     The boundary is exact: 2^39 wraps, 2^39 - 1 does not.
    /// </summary>
    [Fact]
    public void WrappedProduct_IsReported_AndDrawnUnshaded()
    {
        var wall = RedguardScapeShading.Shade(World1, (450_560, -65_536, 0));

        Assert.Equal(new RedguardScapeShade(431, true, true), wall);
        Assert.True(wall.IsUnshaded);
        Assert.Equal(RedguardScapeShading.UnshadedRow, wall.VariantRow);
        var engineProduct = unchecked((int)(849_838_080_000L / 256));
        Assert.Equal(-975_287_296, engineProduct);
        Assert.Equal(-81, (36 * 256 + ((engineProduct >> 15) & ~0xFF)) >> 8);

        var edge = new RedguardScapeLight(0, 0, 0, 1, 0, 1, 0);
        Assert.Equal(new RedguardScapeShade(256, true, true), RedguardScapeShading.Shade(edge, (0, -(1L << 39), 0)));
        Assert.Equal(new RedguardScapeShade(255, true, false),
            RedguardScapeShading.Shade(edge, (0, -((1L << 39) - 1), 0)));
    }

    /// <summary>
    ///     The census counts polygons as RG.EXE draws them: the world test terrain (two raised corners, eight nonplanar cells)
    ///     is 65,017 planar polygons plus 16 triangles, 65,033 (two triangles per cell would be 130,050). Under world 1:
    ///     61 x 65,021, 56 x 2, 36 x 4 (facing away) and 6 unshaded; under world 28: 26 x 65,021, 22 x 4, 23, 29, 46 and 49
    ///     twice each. The same WLD, two worlds, two censuses.
    /// </summary>
    [Fact]
    public void Census_CountsPolygonsTheEnginesWay_UnderEachWorldsLight()
    {
        var world = RedguardWldFile.Parse(RedguardWorldTestData.Terrain(), "TEST.WLD");
        var token = TestContext.Current.CancellationToken;

        var day = RedguardScapeShadeCensus.Measure(world, World1, token);
        var dusk = RedguardScapeShadeCensus.Measure(world, World28, token);

        Assert.Equal(65_033, day.Polygons);
        Assert.Equal(65_029, day.FacingSun);
        Assert.Equal(0, day.Wrapped);
        Assert.Equal(6, day.Unshaded);
        Assert.Equal(Rows((61, 65_021), (56, 2), (36, 4), (63, 6)), day.Rows);
        Assert.Equal(65_033, dusk.Polygons);
        Assert.Equal(Rows((26, 65_021), (22, 4), (23, 2), (29, 2), (46, 2), (49, 2)), dusk.Rows);
        Assert.Equal("22: 4; 23: 2; 26: 65,021; 29: 2; 46: 2; 49: 2; unshaded 0", dusk.DescribeRows());
    }

    /// <summary>
    ///     A wall of height index 85 (1,760 units) along column 0 makes the 255 cells (0, z) planar ramps with RG.EXE's
    ///     border-wall normal (450,560, -65,536, 0): under world 1 all 255 wrap (and draw unshaded); under world 28 the same
    ///     cells stay below 2^39 (row 238, unshaded) and none wraps, as the verifier found 107 on ISLAND world 1 and none on
    ///     world 28.
    /// </summary>
    [Fact]
    public void Census_CountsTheWrappedBorderWall_OnlyUnderTheWorldThatWrapsIt()
    {
        var world = RedguardWldFile.Parse(RedguardWorldTestData.Wld(static (x, _) => x == 0 ? (byte)85 : (byte)0,
            static (_, _) => 0), "WALL.WLD");
        var token = TestContext.Current.CancellationToken;

        var day = RedguardScapeShadeCensus.Measure(world, World1, token);
        var dusk = RedguardScapeShadeCensus.Measure(world, World28, token);

        Assert.Equal(1760, RedguardWldFile.HeightTable[85]);
        Assert.Equal(65_025, day.Polygons);
        Assert.Equal(255, day.Wrapped);
        Assert.Equal(Rows((61, 64_770), (63, 255)), day.Rows);
        Assert.Equal(0, dusk.Wrapped);
        Assert.Equal(Rows((26, 64_770), (63, 255)), dusk.Rows);
    }

    /// <summary>
    ///     A synthetic table whose row r maps index i to (i + r + 1) mod 256 (so row 63 is NOT the identity): row 26 turns
    ///     10, 20 and 250 into 37, 47 and 21; any row from 63 on draws the raw texels 10, 20, 250, where reading the table's
    ///     row 63 would give 74, 84 and 58. A table must be exactly 64 x 256 bytes; its file name is SHADE. and three digits.
    /// </summary>
    [Fact]
    public void ShadeTable_RemapsBelowRow63_AndDrawsTheRawTexelsFrom63()
    {
        var table = RedguardShadeTable.Parse(ShadeBytes(static (row, index) => (byte)((index + row + 1) & 0xFF)), "SHADE.000");
        byte[] texels = [10, 20, 250];

        Assert.Equal(new byte[] { 37, 47, 21 }, table.Remap(texels, 26));
        Assert.Equal(texels, table.Remap(texels, 63));
        Assert.Equal(texels, table.Remap(texels, 431));
        Assert.Equal(74, table.Row(63)[10]);
        Assert.Throws<InvalidDataException>(() => RedguardShadeTable.Parse(new byte[16_383], "SHADE.001"));
        Assert.Equal("SHADE.000", RedguardShadeTable.FileName(0));
        Assert.Equal("SHADE.028", RedguardShadeTable.FileName(28));
        Assert.Throws<ArgumentOutOfRangeException>(() => RedguardShadeTable.FileName(1000));
    }

    /// <summary>
    ///     WORLD.INI's keys, as retail writes them (spaces after the commas, a zero-padded SHADE number): world 1 reads as
    ///     ambient 36, sun (-63000, 30000, -10000) x 28, SHADE.000; world 7's "028" names SHADE.028; a world without an
    ///     ambient, with a three-value sun or with a negative ambient has no light, and says why.
    /// </summary>
    [Fact]
    public void Light_ReadsTheWorldsKeys_AndRefusesIncompleteOnes()
    {
        var ini = RedguardWorldIni.Parse(
            "[world]\r\nworld_ambient[1]=36\r\nworld_sun[1]=-63000, 30000, -10000, 28\r\nworld_shade[1]=0\r\n" +
            "world_ambient[7]=22\r\nworld_sun[7]=-63000,10000,-10000,16\r\nworld_shade[7]=028\r\n" +
            "world_sun[9]=-63000, 30000, -10000, 28\r\nworld_shade[9]=0\r\n" +
            "world_ambient[11]=20\r\nworld_sun[11]=1, 2, 3\r\nworld_shade[11]=0\r\n" +
            "world_ambient[12]=-1\r\nworld_sun[12]=1, 2, 3, 4\r\nworld_shade[12]=0\r\n");
        RedguardScapeLight? Read(int index, out string? reason)
        {
            return RedguardScapeLight.TryRead(ini.Worlds.Single(world => world.Index == index), out reason);
        }

        Assert.Equal(World1, Read(1, out var none));
        Assert.Null(none);
        Assert.Equal("SHADE.000", World1.ShadeFileName);
        Assert.Equal("SHADE.028", Read(7, out _)!.ShadeFileName);
        Assert.Equal("WORLD.INI world 1: ambient 36, sun (-63000, 30000, -10000) brightness 28, SHADE.000",
            World1.Describe());
        Assert.Null(Read(9, out var noAmbient));
        Assert.Equal("WORLD.INI world 9 declares no world_ambient", noAmbient);
        Assert.Null(Read(11, out var threeValues));
        Assert.Contains("not four integers", threeValues, StringComparison.Ordinal);
        Assert.Null(Read(12, out var negative));
        Assert.Contains("not a nonnegative row", negative, StringComparison.Ordinal);
    }

    /// <summary>A 64-entry row histogram with the given counts.</summary>
    private static int[] Rows(params (int Row, int Count)[] counts)
    {
        var rows = new int[64];
        foreach (var (row, count) in counts)
        {
            rows[row] = count;
        }

        return rows;
    }

    /// <summary>A 16,384-byte SHADE table whose row r maps index i to <paramref name="map" />(r, i).</summary>
    internal static byte[] ShadeBytes(Func<int, int, byte> map)
    {
        var bytes = new byte[64 * 256];
        for (var row = 0; row < 64; row++)
        {
            for (var index = 0; index < 256; index++)
            {
                bytes[row * 256 + index] = map(row, index);
            }
        }

        return bytes;
    }
}
