using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     FALL.EXE's exterior sky rules (<see cref="DaggerfallSkyRules" />, <see cref="DaggerfallRandom" />) against values
///     emulated from FALL.EXE 1.07's own code (TestOutput/daggerfall-exterior-sky-20261026: the investigator's re/out/
///     loader.txt, the verifier's claims S3, S9, S11, S12 and S18, the design's out/d_checks.txt and d_anchor.txt), each
///     against the near miss that would draw another sky.
/// </summary>
public sealed class DaggerfallSkyRulesTests
{
    /// <summary>
    ///     ⚑ The loader's time step changes exactly where FALL.EXE's does over a day (the investigator called sub_35476 for
    ///     2,880 minutes, every seek asserted; re/out/loader.txt "frame changes on day 0"): 0 from 00:00, then 1 at 06:04
    ///     and one step every 4 minutes to 31 at 08:04 (t 484); 30 at 15:57 (t 957) and down every 4 minutes to 0 at 17:57
    ///     (t 1,077); 63 changes in all. f 31 shows from 08:04 to 15:56 (C2). ⛔ Near miss: the rounded linear ramp
    ///     round(31 (t - 360) / 128) gives 30 at 08:04.
    /// </summary>
    [Fact]
    public void TimeStep_ChangesWhereTheLoaderDoes()
    {
        var expected = new List<(int Minute, int Step)> { (0, 0) };
        for (var step = 1; step <= 31; step++)
        {
            expected.Add((364 + 4 * (step - 1), step));
        }

        for (var step = 30; step >= 0; step--)
        {
            expected.Add((957 + 4 * (30 - step), step));
        }

        var changes = new List<(int Minute, int Step)>();
        var previous = -1;
        for (var minute = 0; minute < DaggerfallSkyRules.MinutesPerDay; minute++)
        {
            var step = DaggerfallSkyRules.TimeStep(minute);
            if (step != previous)
            {
                changes.Add((minute, step));
                previous = step;
            }
        }

        Assert.Equal(expected, changes);
        Assert.Equal(63, changes.Count);
        Assert.Equal((30, 31, 31, 30), (DaggerfallSkyRules.TimeStep(483), DaggerfallSkyRules.TimeStep(484),
            DaggerfallSkyRules.TimeStep(956), DaggerfallSkyRules.TimeStep(957)));
        Assert.Equal(30, (int)Math.Round((484 - 360) * 31 / 128.0));
    }

    /// <summary>
    ///     The day flag has strict bounds (S3): minutes 359, 360, 361, 1,079, 1,080 and 1,081 are night, night, day, day,
    ///     night, night. ⛔ Near miss: inclusive bounds agree on 4 of the 6.
    /// </summary>
    [Fact]
    public void IsDay_HasStrictBounds()
    {
        int[] minutes = [359, 360, 361, 1079, 1080, 1081];
        bool[] expected = [false, false, true, true, false, false];

        Assert.Equal(expected, minutes.Select(DaggerfallSkyRules.IsDay));
        Assert.Equal(4, minutes.Where((minute, k) => (minute >= 360 && minute <= 1080) == expected[k]).Count());
        Assert.Throws<ArgumentOutOfRangeException>(() => DaggerfallSkyRules.IsDay(1440));
    }

    /// <summary>
    ///     ⚑ The sun's quarter switches at noon (S9: 0 when t &lt; 720, else 2): 719 is 0 and 720 is 2, 0 is 0 and 1,439 is
    ///     2. The default moment, 12:00, is the first minute of quarter 2. ⛔ Near miss (review F07): a switch at the ramp's
    ///     constant 700 (11:40) fails no golden state, since none lies in 700 to 719; this pins it.
    /// </summary>
    [Fact]
    public void SunQuarter_SwitchesAtNoon()
    {
        Assert.Equal((0, 0, 2, 2), (DaggerfallSkyRules.SunQuarter(0), DaggerfallSkyRules.SunQuarter(719),
            DaggerfallSkyRules.SunQuarter(720), DaggerfallSkyRules.SunQuarter(1439)));
        Assert.Equal(0, DaggerfallSkyRules.SunQuarter(700));
        Assert.Equal(2, DaggerfallSkyRules.SunQuarter((int)(DaggerfallSkyRules.RecommendedClock % 1440)));
    }

    /// <summary>
    ///     ⚑ Entry 255 reads the time table (S18): (18, 3, 0), row 32 shifted right 2, at t 488 and 952 alone; (22, 38, 44)
    ///     at 487, 489, 951, 953 and noon; (63, 45, 14) at night (00:00, 06:00, 18:00, 23:59); and the investigator's
    ///     emulated rows at 06:20 (row 5), 08:00 (row 30), 16:40 (row 20) and 17:50 (row 2). ⛔ Near miss: the loader's
    ///     inclusive window gives row 31, (22, 38, 44), at 488.
    /// </summary>
    [Fact]
    public void Entry255_ReadsRow32ForOneMinute()
    {
        Assert.Equal(((byte)18, (byte)3, (byte)0), DaggerfallSkyRules.Entry255(488));
        Assert.Equal(((byte)18, (byte)3, (byte)0), DaggerfallSkyRules.Entry255(952));
        foreach (var minute in (int[])[487, 489, 720, 951, 953])
        {
            Assert.Equal(((byte)22, (byte)38, (byte)44), DaggerfallSkyRules.Entry255(minute));
        }

        foreach (var minute in (int[])[0, 360, 1080, 1439])
        {
            Assert.Equal(((byte)63, (byte)45, (byte)14), DaggerfallSkyRules.Entry255(minute));
        }

        Assert.Equal(((byte)57, (byte)44, (byte)19), DaggerfallSkyRules.Entry255(380));
        Assert.Equal(((byte)23, (byte)39, (byte)43), DaggerfallSkyRules.Entry255(480));
        Assert.Equal(((byte)32, (byte)41, (byte)33), DaggerfallSkyRules.Entry255(1000));
        Assert.Equal(((byte)61, (byte)44, (byte)16), DaggerfallSkyRules.Entry255(1070));
        Assert.Equal(32, DaggerfallSkyRules.Entry255Row(488));
        Assert.Equal(31, DaggerfallSkyRules.TimeStep(488));
    }

    /// <summary>
    ///     ⚑ The day's variant is Watcom's rand_range(0, 2) right after srand(day) (S12): days 0 to 999 give 332, 333 and
    ///     335 of variants 0, 1 and 2; days 3, 77, 363 and 364 give 2, 0, 0 and 0 (363 the new-game day, its first
    ///     picture); 217 of the pairs (d, d + 1), d 1 to 399, share a variant (V1's figure). ⛔ Near miss: day mod 3
    ///     agrees on 333 of the 1,000 days.
    /// </summary>
    [Fact]
    public void Variant_IsWatcomsRandAfterSrandOfTheDay()
    {
        var counts = new int[3];
        var modThree = 0;
        for (var day = 0u; day < 1000; day++)
        {
            var variant = DaggerfallSkyRules.Variant(day);
            counts[variant]++;
            modThree += variant == day % 3 ? 1 : 0;
        }

        Assert.Equal([332, 333, 335], counts);
        Assert.Equal((2, 0, 0, 0), (DaggerfallSkyRules.Variant(3), DaggerfallSkyRules.Variant(77),
            DaggerfallSkyRules.Variant(363), DaggerfallSkyRules.Variant(364)));
        Assert.Equal(217, Enumerable.Range(1, 399)
            .Count(day => DaggerfallSkyRules.Variant((uint)day) == DaggerfallSkyRules.Variant((uint)day + 1)));
        Assert.Equal(333, modThree);
    }

    /// <summary>
    ///     Watcom's rand from the C runtime's initial state 1 (0x1889F0): 16,838, 5,758 and 10,113, the state then
    ///     662,824,084; rand_range(0, 2) adds the remainder of 3 to its low bound.
    /// </summary>
    [Fact]
    public void Random_IsWatcomsRand()
    {
        var random = new DaggerfallRandom(DaggerfallRandom.InitialState);

        Assert.Equal((16838, 5758, 10113), (random.Next(), random.Next(), random.Next()));
        Assert.Equal(662_824_084u, random.State);
        Assert.Equal(0, new DaggerfallRandom(363).Range(0, 2));
        Assert.Equal(2 + 16838 % 3, new DaggerfallRandom(1).Range(2, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => new DaggerfallRandom(1).Range(3, 2));
    }

    /// <summary>
    ///     ⚑ The set by class and weather on day 3 (variant 2) at noon is FALL.EXE's (re/out/loader.txt, every climate):
    ///     weathers 0, 1, 2, 4, 5, 6 load 10 11 11 12 14 15 (class 0), 02 03 03 04 06 07 (1), 26 27 27 28 30 31 (2, 3, 4)
    ///     and 18 19 19 20 22 23 (5); the default moment (woods, day 363, clear) loads SKY16.DAT. The ocean 223 is class 3
    ///     (FALL.EXE stores 228 for it), so it loads the swamp's SKY26 on day 3. ⛔ Near miss: 223 indexed raw
    ///     (0x179D74[223] = 0) loads the desert's SKY10. A fog weather (3, or bit 7) and 7 to 127 load no set and are
    ///     refused.
    /// </summary>
    [Fact]
    public void SkyFileNumber_IsTheEmulatedTable()
    {
        byte[] weathers = [0, 1, 2, 4, 5, 6];
        int[][] expected =
        [
            [10, 11, 11, 12, 14, 15], [2, 3, 3, 4, 6, 7], [26, 27, 27, 28, 30, 31], [26, 27, 27, 28, 30, 31],
            [26, 27, 27, 28, 30, 31], [18, 19, 19, 20, 22, 23]
        ];
        for (var zone = 0; zone < 6; zone++)
        {
            var row = zone;
            Assert.Equal(expected[row], weathers.Select(weather => DaggerfallSkyRules.SkyFileNumber(row, weather, 3)));
        }

        int[] climates = [224, 225, 226, 227, 228, 229, 230, 231, 232];
        Assert.Equal([0, 0, 1, 2, 3, 4, 5, 5, 5], climates.Select(DaggerfallSkyRules.ZoneOf));
        Assert.Equal(3, DaggerfallSkyRules.ZoneOf(223));
        Assert.Equal(26, DaggerfallSkyRules.SkyFileNumber(DaggerfallSkyRules.ZoneOf(223), 0, 3));
        Assert.Equal(10, DaggerfallSkyRules.SkyFileNumber(0, 0, 3));
        Assert.Equal(16, DaggerfallSkyRules.SkyFileNumber(DaggerfallSkyRules.ZoneOf(231), 0, 363));
        Assert.Equal("SKY16.DAT", DaggerfallSkyRules.SkyFileName(16));
        Assert.Equal("SKY00.DAT", DaggerfallSkyRules.SkyFileName(0));
        foreach (var weather in (byte[])[3, 0x83, 0x84, 0x85, 7, 0x7F])
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => DaggerfallSkyRules.SkyFileNumber(5, weather, 3));
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => DaggerfallSkyRules.SkyFileNumber(6, 0, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => DaggerfallSkyRules.SkyFileName(32));
        Assert.Throws<ArgumentOutOfRangeException>(() => DaggerfallSkyRules.ZoneOf(222));
    }

    /// <summary>
    ///     The weather tests (S14, S20): fog is 3 or bit 7 (0x83, 0x84, 0x85 all fog), never 4; a weather is 0 to 6 or has
    ///     bit 7 set (7 and 0x7F index past FALL.EXE's table); the night images are NITE01 (desert), NITE03 (mountain),
    ///     NITE00 (rainforest, swamp), NITE02 (subtropical, woods); the star colors run 137 to 101.
    /// </summary>
    [Fact]
    public void Weather_Fog_NightImagesAndStars()
    {
        Assert.Equal((true, true, true, true, false, false), (DaggerfallSkyRules.IsFog(3), DaggerfallSkyRules.IsFog(0x83),
            DaggerfallSkyRules.IsFog(0x84), DaggerfallSkyRules.IsFog(0x85), DaggerfallSkyRules.IsFog(4),
            DaggerfallSkyRules.IsFog(0)));
        Assert.Equal((true, false, false, true, true), (DaggerfallSkyRules.IsValidWeather(6),
            DaggerfallSkyRules.IsValidWeather(7), DaggerfallSkyRules.IsValidWeather(0x7F),
            DaggerfallSkyRules.IsValidWeather(0x80), DaggerfallSkyRules.IsValidWeather(0xFF)));
        Assert.Equal("rain with fog (bit 7)", DaggerfallSkyRules.WeatherName(0x84));
        Assert.Equal("clear", DaggerfallSkyRules.WeatherName(0));
        Assert.Equal(["NITE01I0.IMG", "NITE03I0.IMG", "NITE00I0.IMG", "NITE00I0.IMG", "NITE02I0.IMG", "NITE02I0.IMG"],
            Enumerable.Range(0, 6).Select(DaggerfallSkyRules.NightImageName));
        Assert.Equal(((byte)137, (byte)96, (byte)101), (DaggerfallSkyRules.StarColor(0), DaggerfallSkyRules.StarColor(9),
            DaggerfallSkyRules.StarColor(15)));
        Assert.Throws<ArgumentOutOfRangeException>(() => DaggerfallSkyRules.StarColor(16));
    }

    /// <summary>
    ///     ⚑ The anchor equals FALL.EXE's for every pitch word (S6; the design's D1 over FALL.EXE's own sine table, found by
    ///     content at file offset 0x197800): the SHA-256 of h(p) for p = 0 to 2,047 as little-endian int16 is 6fa846e7...
    ///     (full view) and 331292cb... (reduced); spot values h(0) 27, h(186) -74, h(187) -75 (the steep threshold), h(1,792)
    ///     146 (looking up 256) full, h(0) 8, h(154) -74, h(155) -75 reduced. BMT's sine table differs from FALL.EXE's at
    ///     entry 1,718 (-227,665,572 against -227,665,571), which no anchor sees. ⛔ Near misses over the 513 look pitches
    ///     -256 to 256: the truncated pinhole 180 (Y / 3,000 - tan p) agrees on 115 (full) and 104 (reduced); rotating the
    ///     depth too (y and z both rotated, h = trunc(180 y / z)) on 130 and 110.
    /// </summary>
    [Fact]
    public void Anchor_EqualsFallExeForEveryPitchWord()
    {
        Assert.Equal("6fa846e7da052f028033b1409e5ac037b4e53df97814b4ddb994e31ef04e5f83",
            AnchorDigest(DaggerfallSkyView.Full));
        Assert.Equal("331292cbcb7ba4b5086efd10aca55af689dfebf2c2a2867d5edc211788fa8c85",
            AnchorDigest(DaggerfallSkyView.Reduced));
        Assert.Equal((27, -74, -75, 146), (DaggerfallSkyRules.Anchor(0, DaggerfallSkyView.Full),
            DaggerfallSkyRules.Anchor(186, DaggerfallSkyView.Full), DaggerfallSkyRules.Anchor(187, DaggerfallSkyView.Full),
            DaggerfallSkyRules.Anchor(1792, DaggerfallSkyView.Full)));
        Assert.Equal((8, -74, -75), (DaggerfallSkyRules.Anchor(0, DaggerfallSkyView.Reduced),
            DaggerfallSkyRules.Anchor(154, DaggerfallSkyView.Reduced),
            DaggerfallSkyRules.Anchor(155, DaggerfallSkyView.Reduced)));
        Assert.Equal(DaggerfallSkyRules.Anchor(1792, DaggerfallSkyView.Full),
            DaggerfallSkyRules.Anchor(-256, DaggerfallSkyView.Full));
        Assert.Equal((0, 189_812_531, 268_435_456, -268_435_456, -227_665_572), (DaggerfallSkyRules.Sine(0),
            DaggerfallSkyRules.Sine(256), DaggerfallSkyRules.Sine(512), DaggerfallSkyRules.Sine(1536),
            DaggerfallSkyRules.Sine(1718)));

        Assert.Equal((115, 104), (Pinhole(DaggerfallSkyView.Full), Pinhole(DaggerfallSkyView.Reduced)));
        Assert.Equal((130, 110), (RotatedDepth(DaggerfallSkyView.Full), RotatedDepth(DaggerfallSkyView.Reduced)));
    }

    /// <summary>The SHA-256 of h(p), p = 0 to 2,047, as little-endian int16.</summary>
    private static string AnchorDigest(DaggerfallSkyView view)
    {
        var bytes = new byte[2048 * 2];
        for (var pitch = 0; pitch < 2048; pitch++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(2 * pitch),
                (short)DaggerfallSkyRules.Anchor(pitch, view));
        }

        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    /// <summary>The look pitches -256 to 256 where the truncated pinhole horizon equals the anchor.</summary>
    private static int Pinhole(DaggerfallSkyView view)
    {
        var eye = DaggerfallSkyViews.EyeOffset(view);
        return Enumerable.Range(-256, 513).Count(pitch =>
            (int)(180 * (eye / 3000.0 - Math.Tan(2 * Math.PI * pitch / 2048))) == DaggerfallSkyRules.Anchor(pitch, view));
    }

    /// <summary>The look pitches -256 to 256 where rotating the depth with the eye offset gives the anchor.</summary>
    private static int RotatedDepth(DaggerfallSkyView view)
    {
        long eye = DaggerfallSkyViews.EyeOffset(view);
        return Enumerable.Range(-256, 513).Count(pitch =>
        {
            long sine = DaggerfallSkyRules.Sine(pitch);
            long cosine = DaggerfallSkyRules.Sine(pitch + 512);
            var y = ((16 * eye * cosine) >> 32) + ((48_000 * -sine) >> 32);
            var z = ((48_000 * cosine) >> 32) + ((16 * eye * sine) >> 32);
            return (int)(180 * y / z) == DaggerfallSkyRules.Anchor(pitch, view);
        });
    }
}
