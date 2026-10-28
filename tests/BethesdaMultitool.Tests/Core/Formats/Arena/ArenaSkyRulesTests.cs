using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Tests.Core.Worlds.Arena;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     ACD.EXE's exterior sky rules (<see cref="ArenaSkyRules" />, <see cref="ArenaSkyTrig" />, <see cref="ArenaSkyStars" />,
///     <see cref="ArenaSkyLoader" />) over the synthetic data alone (the planted sine table and the synthetic files of
///     <see cref="ArenaSkyTestData" />): each value the game's own arithmetic gives, with the near miss that fails it
///     (TestOutput/arena-exterior-sky-20261026, design checks D5 and D10, staging s_numbers.py).
/// </summary>
public sealed class ArenaSkyRulesTests
{
    /// <summary>
    ///     CCFE = ((minutes mod 1,440) &lt;&lt; 10) / 1,440 truncated and the date byte (minutes / 1,440) &amp; 31: the new
    ///     game's 346,320 is 0x200 and 16. ⛔ Near miss: rounding instead of truncating gives 1 at minute 1.
    /// </summary>
    [Fact]
    public void Ccfe_AndDate()
    {
        Assert.Equal((0x200, 16), (ArenaSkyRules.Ccfe(346_320), ArenaSkyRules.Date(346_320)));
        Assert.Equal((0, 0), (ArenaSkyRules.Ccfe(0), ArenaSkyRules.Date(0)));
        Assert.Equal(0, ArenaSkyRules.Ccfe(1));
        Assert.Equal((1023, 0), (ArenaSkyRules.Ccfe(1439), ArenaSkyRules.Date(1439)));
        Assert.Equal((0, 1), (ArenaSkyRules.Ccfe(1440), ArenaSkyRules.Date(1440)));
        Assert.Equal((450, 1), (ArenaSkyRules.Ccfe(2073), ArenaSkyRules.Date(2073)));
        Assert.Equal(0, ArenaSkyRules.Date(32 * 1440));
    }

    /// <summary>
    ///     The window k = (CCFE - 0x100) &gt;&gt; 1 strictly inside 0x100 and 0x300, else 0. ⛔ Near miss: no halving gives
    ///     256 at noon, past the strip.
    /// </summary>
    [Fact]
    public void Window_IsHalvedAndBounded()
    {
        Assert.Equal(0, ArenaSkyRules.Window(0x100));
        Assert.Equal(0, ArenaSkyRules.Window(0x101));
        Assert.Equal(1, ArenaSkyRules.Window(0x102));
        Assert.Equal(128, ArenaSkyRules.Window(0x200));
        Assert.Equal(255, ArenaSkyRules.Window(0x2FF));
        Assert.Equal(0, ArenaSkyRules.Window(0x300));
        Assert.Equal(0, ArenaSkyRules.Window(0x080));
    }

    /// <summary>
    ///     The schedule's light row: 10 at night, the ramp at dawn from CCFE 0x100 and at dusk to 0x300, none by full day.
    ///     ⛔ Near miss: the ramp read one entry on (D3's "ramp one step late") gives 6 at 0x103 where the game takes 7.
    /// </summary>
    [Fact]
    public void LightRow_FollowsTheSchedule()
    {
        var tables = ArenaSkyTestData.Tables;

        Assert.Equal(10, ArenaSkyRules.LightRow(0x0FF, tables));
        Assert.Equal(10, ArenaSkyRules.LightRow(0x100, tables));
        Assert.Equal(7, ArenaSkyRules.LightRow(0x103, tables));
        Assert.Equal(0, ArenaSkyRules.LightRow(0x10F, tables));
        Assert.Null(ArenaSkyRules.LightRow(0x110, tables));
        Assert.Null(ArenaSkyRules.LightRow(0x2F0, tables));
        Assert.Equal(0, ArenaSkyRules.LightRow(0x2F1, tables));
        Assert.Equal(6, ArenaSkyRules.LightRow(0x2FC, tables));
        Assert.Equal(10, ArenaSkyRules.LightRow(0x300, tables));
        Assert.Equal(10, ArenaSkyRules.LightRow(0x301, tables));
        Assert.True(ArenaSkyRules.IsFullDay(0x110) && ArenaSkyRules.IsFullDay(0x2F0));
        Assert.False(ArenaSkyRules.IsFullDay(0x10F) || ArenaSkyRules.IsFullDay(0x2F1));
    }

    /// <summary>
    ///     The window color 0x71: (0, 0, 0) by a clear full day, (34, 34, 37) by a full day in fog, (63, 41, 0) at night,
    ///     the window ramp's entry at dawn and dusk. ⛔ Near miss: a fog color keyed by the weather byte: the rule reads the
    ///     fog flag, so an overcast full day without fog stays (0, 0, 0).
    /// </summary>
    [Fact]
    public void WindowColor_FollowsTheClockAndTheFogFlag()
    {
        var tables = ArenaSkyTestData.Tables;

        Assert.Equal(((byte)0, (byte)0, (byte)0), ArenaSkyRules.WindowColor(0x200, false, tables));
        Assert.Equal(((byte)34, (byte)34, (byte)37), ArenaSkyRules.WindowColor(0x200, true, tables));
        Assert.Equal(((byte)63, (byte)41, (byte)0), ArenaSkyRules.WindowColor(0x080, false, tables));
        Assert.Equal(tables.WindowRamp[3], ArenaSkyRules.WindowColor(0x103, false, tables));
        Assert.Equal(tables.WindowRamp[4], ArenaSkyRules.WindowColor(0x2FC, true, tables));
    }

    /// <summary>
    ///     The horizon family by climate and the file names it gives. ⛔ Near miss (review R-21): climate 4 read as a desert
    ///     (it is mountains, as climate 1).
    /// </summary>
    [Fact]
    public void HorizonFamily_ByClimate()
    {
        foreach (var climate in new[] { 1, 4 })
        {
            Assert.Equal((ArenaSkyRules.MountainPattern, 11), ArenaSkyRules.HorizonFamily(climate));
        }

        foreach (var climate in new[] { 3, 5 })
        {
            Assert.Equal((ArenaSkyRules.DesertPattern, 4), ArenaSkyRules.HorizonFamily(climate));
        }

        foreach (var climate in new[] { 0, 2, 6, 7 })
        {
            Assert.Equal((ArenaSkyRules.TemperatePattern, 10), ArenaSkyRules.HorizonFamily(climate));
        }

        Assert.Equal("MOUNT007.IMG", ArenaSkyRules.FamilyFileName(ArenaSkyRules.MountainPattern, 7));
        Assert.Equal("DESERT3.IMG", ArenaSkyRules.FamilyFileName(ArenaSkyRules.DesertPattern, 3));
        Assert.Equal("TEMP10.IMG", ArenaSkyRules.FamilyFileName(ArenaSkyRules.TemperatePattern, 10));
        Assert.Equal("CLOUD17.IMG", ArenaSkyRules.FamilyFileName(ArenaSkyRules.CloudPattern, 17));
        Assert.Equal(("DITHER.IMG", "DITHER2.IMG"), (ArenaSkyRules.DitherName(0x1FF), ArenaSkyRules.DitherName(0x200)));
        Assert.Equal(("DAYTIME.COL", "DREARY.COL"), (ArenaSkyRules.StripName(0), ArenaSkyRules.StripName(0x81)));
    }

    /// <summary>
    ///     Morrowind's volcano (design d5_vectors.json): (100, 50) d 32 VOLCANO2 angle 388; (247, 190) d 166 VOLCANO3 202;
    ///     (132, 52) d 0 angle 0 (the arctangent's divisor 0 taken as 1); (60, 30) d 77 VOLCANO2 403; none outside province
    ///     3. ⛔ Near misses: VOLCANO1 below 80 would take (60, 30) (d 77); the reversed direction gives (132 - x, ...) the
    ///     opposite octant, 511 - 388 = 123 at (100, 50).
    /// </summary>
    [Fact]
    public void Volcano_ChoiceAndAngle()
    {
        Assert.Equal<(string FileName, int Distance, int Angle)?>((ArenaSkyRules.Volcano2FileName, 32, 388),
            ArenaSkyRules.Volcano(3, 100, 50));
        Assert.Equal<(string FileName, int Distance, int Angle)?>((ArenaSkyRules.Volcano3FileName, 166, 202),
            ArenaSkyRules.Volcano(3, 247, 190));
        Assert.Equal<(string FileName, int Distance, int Angle)?>((ArenaSkyRules.Volcano2FileName, 0, 0),
            ArenaSkyRules.Volcano(3, 132, 52));
        Assert.Equal<(string FileName, int Distance, int Angle)?>((ArenaSkyRules.Volcano2FileName, 77, 403),
            ArenaSkyRules.Volcano(3, 60, 30));
        Assert.Null(ArenaSkyRules.Volcano(2, 100, 50));
        var trig = new ArenaSkyTrig(ArenaSkyTestData.Tables);
        Assert.Equal(((short)-9988, (short)490), trig.Ring(388));
        Assert.Equal(((short)0, (short)9998), trig.Ring(0));
    }

    /// <summary>
    ///     The sun through 0000:E51B's fixed point over the planted table (design D10): at CCFE 0x200, latitude word 87,
    ///     heading 0x100 it projects to (0, -57); at CCFE 0x104, 87, heading 0x054 to (101, -1). ⛔ Near miss: exact float
    ///     trigonometry truncated at the end gives (100, -1) there (100.998, computed here).
    /// </summary>
    [Fact]
    public void SkyPoint_IsTheGamesFixedPoint()
    {
        var trig = new ArenaSkyTrig(ArenaSkyTestData.Tables);

        Assert.Equal((0, -57, false), trig.SkyPoint(0, ArenaSkyRules.SunY, 0, 0x200, 87, ArenaSkyRules.SunTilt, 0x100));
        Assert.Equal((101, -1, false), trig.SkyPoint(0, ArenaSkyRules.SunY, 0, 0x104, 87, ArenaSkyRules.SunTilt, 0x054));
        Assert.Equal((0, -994, false), trig.SkyPoint(0, ArenaSkyRules.SunY, 0, 0x200, 0, ArenaSkyRules.SunTilt, 0x100));
        Assert.Equal(100, FloatSunColumn(0x104, 87, 0x054));
    }

    /// <summary>
    ///     The moons' points (design D10): at noon of date 16, latitude 87, heading 0x100, moon 1 at (0, -21); at 02:00 of
    ///     date 8 (CCFE 0x080), heading 0, (0, -1179). Moon 2's x is 0000:9388's leftover low word, w16(2z C): 0 on dates 8
    ///     and 16, -24,512 on date 5 (V-3). ⛔ Near miss: moon 2 at x 0 regardless of the leftover would sit on its plane.
    /// </summary>
    [Fact]
    public void Moons_TurnByTheDate()
    {
        var trig = new ArenaSkyTrig(ArenaSkyTestData.Tables);

        var (y16, z16, _) = trig.RotateYz(ArenaSkyRules.Moon1Y, 0, 16 << 4);
        Assert.Equal((0, -21, false), trig.SkyPoint(0, y16, z16, 0x200, 87, ArenaSkyRules.Moon1Tilt, 0x100));
        var (y8, z8, _) = trig.RotateYz(ArenaSkyRules.Moon1Y, 0, 8 << 4);
        Assert.Equal((0, -1179, false), trig.SkyPoint(0, y8, z8, 0x080, 87, ArenaSkyRules.Moon1Tilt, 0));
        Assert.Equal(0, trig.RotateYz(-12_000, 3_000, 8 << 4).Leftover);
        Assert.Equal(0, trig.RotateYz(-12_000, 3_000, 16 << 4).Leftover);
        Assert.Equal(-24_512, trig.RotateYz(-12_000, 3_000, 5 << 4).Leftover);
    }

    /// <summary>
    ///     The star field of the synthetic seed: 9 images, 31 clusters of 103 pixels, the first entry (-2611, 3601, 4520),
    ///     and its text digest (review R-9: per entry "x,y,z,n" with n the image's 0-based number, or "x,y,z,c" and the
    ///     pixels "dx:dy:color" joined by '/'; entries joined by ';'; ASCII). ⛔ Near miss: the offsets shifted unsigned
    ///     (r &gt;&gt; 9 of the unsigned word), digest 86792c44..., which retail matches on 36 of its 112 pixels.
    /// </summary>
    [Fact]
    public void Stars_FromTheSeed()
    {
        var stars = ArenaSkyStars.Build(ArenaSkyTestData.Tables.StarSeed);

        Assert.Equal(ArenaSkyStars.Count, stars.Count);
        Assert.Equal(9, stars.Count(static star => !star.IsCluster));
        Assert.Equal(31, stars.Count(static star => star.IsCluster));
        Assert.Equal(103, stars.Sum(static star => star.Cluster.Count));
        Assert.Equal(((short)-2611, (short)3601, (short)4520), (stars[0].X, stars[0].Y, stars[0].Z));
        Assert.True(stars.Where(static star => star.Image >= ArenaSkyStars.FirstSingleImage)
            .GroupBy(static star => star.Image).All(static group => group.Count() == 1));
        Assert.Equal("71d96bee8f22661b5ed241b7087e7cdb2e28ed635178e9d205944f8dcccee8ec", TextSha256(stars));
    }

    /// <summary>
    ///     The retail star field (ACD.EXE's seed 0x12345679 at DGROUP:CB6E, a constant, so no game data): 9 images (STAR6,
    ///     STAR7 and STAR8 once each, 0-based 5 to 7), 31 clusters of 112 pixels, the first entry (3256, -4290, -5927) with
    ///     image 2, and the text digest of the investigator's table, which equals the game's emulated one (re-12, CONFIRMED:
    ///     40 of 40 entries, 112 of 112 cluster pixels). ⛔ Near miss: the offsets shifted unsigned match 36 of the 112 pixels.
    /// </summary>
    [Fact]
    public void Stars_FromTheRetailSeed()
    {
        var stars = ArenaSkyStars.Build(ArenaSkyTables.RetailStarSeed);

        Assert.Equal(9, stars.Count(static star => !star.IsCluster));
        Assert.Equal(31, stars.Count(static star => star.IsCluster));
        Assert.Equal(112, stars.Sum(static star => star.Cluster.Count));
        Assert.Equal(((short)3256, (short)-4290, (short)-5927, 2), (stars[0].X, stars[0].Y, stars[0].Z, stars[0].Image));
        Assert.Equal(new[] { 1, 1, 2, 2, 2, 4, 5, 6, 7 },
            stars.Where(static star => !star.IsCluster).Select(static star => star.Image).Order());
        Assert.Equal("9cb35776a7252a049cc0f15af6289222ee908b38d5f0d2f5609ab13f2e12578b", TextSha256(stars));
    }

    /// <summary>
    ///     The loader's page limit (design D10; climate 1, province 0, noon of date 16): seed 0xF1BBCD88 makes 5 horizon
    ///     attempts of which 3 fit the page, then all 7 clouds; seed 0x81AF14C1 fits 5 horizon images and then 2 of the 7
    ///     clouds. ⛔ Near miss: without the page limit (every file fits) both load 5 and 7, computed here.
    /// </summary>
    [Fact]
    public void Loader_PageLimit()
    {
        var trig = new ArenaSkyTrig(ArenaSkyTestData.Tables);
        int? Length(string name) => ArenaSkyTestData.ReadFile(name)?.Length;

        var first = ArenaSkyLoader.Load(trig, 0xF1BBCD88, 1, 0, 40, 40, 0, 16, Length);
        Assert.Null(first.Volcano);
        Assert.Equal(new[] { "MOUNT006.IMG", "MOUNT007.IMG", "MOUNT007.IMG" }, first.Horizon.Select(static o => o.FileName));
        Assert.Equal(new[]
        {
            "CLOUD05.IMG", "CLOUD13.IMG", "CLOUD04.IMG", "CLOUD06.IMG", "CLOUD06.IMG", "CLOUD05.IMG", "CLOUD09.IMG"
        }, first.Clouds.Select(static o => o.FileName));
        Assert.Equal(new[] { 31, 0, 30, 2, 38, 16, 16 }, first.Clouds.Select(static o => o.Row!.Value));
        var second = ArenaSkyLoader.Load(trig, 0x81AF14C1, 1, 0, 40, 40, 0, 16, Length);
        Assert.Equal(new[] { "MOUNT001.IMG", "MOUNT010.IMG", "MOUNT007.IMG", "MOUNT001.IMG", "MOUNT009.IMG" },
            second.Horizon.Select(static o => o.FileName));
        Assert.Equal(new[] { "CLOUD09.IMG", "CLOUD03.IMG" }, second.Clouds.Select(static o => o.FileName));

        foreach (var seed in new[] { 0xF1BBCD88u, 0x81AF14C1u })
        {
            var unbounded = ArenaSkyLoader.Load(trig, seed, 1, 0, 40, 40, 0, 16, static _ => 0);
            Assert.Equal((5, 7), (unbounded.Horizon.Count, unbounded.Clouds.Count));
        }

        Assert.Throws<FileNotFoundException>(() => ArenaSkyLoader.Load(trig, 1, 1, 0, 40, 40, 0, 16, static _ => null));
    }

    /// <summary>
    ///     A seed of 0 (every High Rock location, V-7) keeps the generator at 0 until the date is added: two copies of the
    ///     family's last image due south at angle 0 (direction (0, 9998)); on date 0 the clouds are CLOUD17 at row 0 and
    ///     angle 0. Outside clear weather no cloud is drawn. ⛔ Near miss: the date never added would draw the date-0 clouds
    ///     on date 16 too.
    /// </summary>
    [Fact]
    public void Loader_SeedZero()
    {
        var trig = new ArenaSkyTrig(ArenaSkyTestData.Tables);
        int? Length(string name) => ArenaSkyTestData.ReadFile(name)?.Length;

        var day16 = ArenaSkyLoader.Load(trig, 0, 1, 0, 40, 40, 0, 16, Length);
        Assert.Equal(new[] { "MOUNT011.IMG", "MOUNT011.IMG" }, day16.Horizon.Select(static o => o.FileName));
        Assert.All(day16.Horizon, static o => Assert.Equal(((short)0, (short)9998), (o.Dx, o.Dz)));
        Assert.Equal("CLOUD10.IMG", day16.Clouds[0].FileName);
        var day0 = ArenaSkyLoader.Load(trig, 0, 1, 0, 40, 40, 0, 0, Length);
        Assert.Equal(7, day0.Clouds.Count);
        Assert.All(day0.Clouds, static o => Assert.Equal(("CLOUD17.IMG", 0, (short)0, (short)9998),
            (o.FileName, o.Row!.Value, o.Dx, o.Dz)));
        Assert.Empty(ArenaSkyLoader.Load(trig, 0, 1, 0, 40, 40, 1, 16, Length).Clouds);
    }

    /// <summary>The weather bytes the roll writes, and their names. ⛔ Near miss: 3 (a daily code, not a weather byte).</summary>
    [Fact]
    public void IsValidWeather_IsTheRollsFive()
    {
        Assert.All(new byte[] { 0, 1, 2, 0x81, 0x82 }, static weather => Assert.True(ArenaSkyRules.IsValidWeather(weather)));
        Assert.All(new byte[] { 3, 4, 0x80, 0x83, 0xFF }, static weather => Assert.False(ArenaSkyRules.IsValidWeather(weather)));
        Assert.Equal("rain", ArenaSkyRules.WeatherName(0x81));
    }

    /// <summary>
    ///     The noon sun's elevation with CB66 + 13 read as a signed 9-bit value (review R-17): latitude word 0 80.86 degrees
    ///     north, 76 (Solitude) 27.42 north, 87 19.69 north, 438 (Senchal) 47.11 south. ⛔ Near miss: the unsigned reading
    ///     gives Senchal 90 - 451 x 360 / 512 = -227 degrees.
    /// </summary>
    [Fact]
    public void NoonElevation_SignExtendsTheLatitude()
    {
        AssertElevation(0, 80.859375, true);
        AssertElevation(76, 27.421875, true);
        AssertElevation(87, 19.6875, true);
        AssertElevation(438, 47.109375, false);
    }

    private static void AssertElevation(int skyWord, double degrees, bool north)
    {
        var (actual, actualNorth) = ArenaSkyRules.NoonElevation(skyWord);
        Assert.Equal(degrees, actual, 9);
        Assert.Equal(north, actualNorth);
    }

    /// <summary>The near miss of <see cref="SkyPoint_IsTheGamesFixedPoint" />: exact trigonometry truncated at the end.</summary>
    private static int FloatSunColumn(int ccfe, int skyWord, int heading)
    {
        static double Angle(int steps) => (steps & 0x1FF) * 2 * Math.PI / 512;
        var (t, d, h) = (Angle(ccfe >> 1), Angle(-(skyWord + ArenaSkyRules.SunTilt)), Angle(heading));
        var x1 = ArenaSkyRules.SunY * Math.Sin(t);
        var y1 = ArenaSkyRules.SunY * Math.Cos(t);
        var z2 = -y1 * Math.Sin(d);
        var x3 = x1 * Math.Cos(h) - z2 * Math.Sin(h);
        var z3 = x1 * Math.Sin(h) + z2 * Math.Cos(h);
        return (int)(x3 * 160 / z3);
    }

    /// <summary>The star table's text (see <see cref="Stars_FromTheSeed" />) hashed.</summary>
    private static string TextSha256(IReadOnlyList<ArenaSkyStar> stars)
    {
        var text = string.Join(";", stars.Select(static star => FormattableString.Invariant(
            $"{star.X},{star.Y},{star.Z},") + (star.IsCluster
            ? "c" + string.Join("/", star.Cluster.Select(static p => FormattableString.Invariant($"{p.Dx}:{p.Dy}:{p.Color}")))
            : star.Image.ToString(CultureInfo.InvariantCulture))));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(text)));
    }
}
