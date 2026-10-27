using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     FALL.EXE 1.07's exterior sky rules, the sky pass sub_3478D (<see cref="Evidence" />;
///     docs/formats/daggerfall-fall-exe-exterior-sky-20261026.md): which SKYnn.DAT set and time step a moment loads, the
///     day flag, the sun's quarter, palette entry 255, the day variant, the weather tests, the night image and star colors,
///     and the band's anchor. FALL.EXE's tables are restated here as constants, as <see cref="DaggerfallTextureVariants" />
///     restates its own (the 1.0 CD's tables are byte-identical, S23).
/// </summary>
/// <remarks>
///     <para>
///         The minute t is the clock mod 1,440 and the day the clock / 1,440. The day flag, the sun quarter, entry 255 and
///         srand(day) divide unsigned; the loader takes its minute with a signed divide (V3), so a clock of 2^31 minutes or
///         more loads time step 0 at any hour: BMT refuses such a clock (<see cref="MaximumClock" />, owner call O10).
///     </para>
///     <para>
///         The anchor h: FALL.EXE rotates (0, Y, 3000) about X by the pitch and projects it at the constant depth 3,000
///         with Fy = 180 and no center row (S6): h = trunc(180 (hi(16 Y C(p)) + hi(48,000 (-S(p)))) / 3,000), hi the high
///         dword of the 64-bit product, S and C the 2^28 sine table at 0x150200. BMT computes the table as round(2^28 sin(2
///         pi a / 2,048)); it differs from FALL.EXE's at one entry, 1,718, by 1, and h is the same under both tables for
///         every pitch word in both views (the design's D1).
///     </para>
/// </remarks>
internal static class DaggerfallSkyRules
{
    /// <summary>The rule.</summary>
    public const string RuleId = "bmt.daggerfall.sky/1";

    /// <summary>The evidence of <see cref="RuleId" />.</summary>
    public const string Evidence =
        "read and emulated from FALL.EXE 1.07 (Steam, sha256 0c89487d...1bea) under unicorn by an investigator and a " +
        "binding verifier with its own loader, rig and model, 2026-10-26 (TestOutput/daggerfall-exterior-sky-20261026; " +
        "docs/formats/daggerfall-fall-exe-exterior-sky-20261026.md): the pass sub_3478D (main loop 0x10345, before the " +
        "scene sub_10B11), the loader sub_35476, the day drawer sub_356EF, the night drawer sub_35B3A and its stars " +
        "sub_35CE5, entry 255 sub_359B4; the tables T 0x17A39C, W 0x17A3D8, C 0x17A3DF, N 0x17A3E5, S 0x17A3EB, entry " +
        "255 0x17A294 and the zones 0x179D74; the verifier's model equals FALL.EXE's view bytes, DAC writes and anchor on " +
        "3,000 of 3,000 random states, each of 18 near misses failing on both seeds; the 1.0 CD's sky code, tables and " +
        "files are identical (S23)";

    /// <summary>The default moment's clock: 12:00 on 4 Morning Star 3E405, day 363 (owner decision O1, 2026-10-26).</summary>
    public const uint RecommendedClock = 523_440;

    /// <summary>The largest clock BMT draws: 2^31 - 1 minutes (see the type remarks).</summary>
    public const uint MaximumClock = int.MaxValue;

    /// <summary>Minutes in a day.</summary>
    public const int MinutesPerDay = 1_440;

    /// <summary>Time steps in a set (and palette records, haze tables and frames per image).</summary>
    public const int TimeSteps = 32;

    /// <summary>The largest time step: the full daytime picture, shown from 08:04 to 15:56.</summary>
    public const int FullDayStep = 31;

    /// <summary>Rows the band covers beyond the anchor: n = h + 75; a view with n &lt;= 0 is steep.</summary>
    public const int BandRowsBelowAnchor = 75;

    /// <summary>The image row the anchor's screen row shows: screen row s shows image row max(0, 139 - h) + s.</summary>
    public const int AnchorImageRow = 139;

    /// <summary>The yaw the panorama's column 0 is offset by: y' = (B - 705) &amp; 2,047.</summary>
    public const int YawOffset = 705;

    /// <summary>The columns of one panorama quarter shown: 511 (column 511 is never shown).</summary>
    public const int QuarterColumns = 511;

    /// <summary>The index FALL.EXE fills a day fog view with (PAL.RAW (29, 29, 29)).</summary>
    public const byte FogIndex = 0x77;

    /// <summary>The index below the night band and over a steep night view (NIGHTSKY.COL's entry 15 by night).</summary>
    public const byte NightFillIndex = 0x0F;

    /// <summary>The index of a night view whose weather is above cloudy (PAL.RAW (3, 3, 3)): all 64,000 bytes.</summary>
    public const byte NightOvercastIndex = 0xDF;

    /// <summary>The stars the night drawer tries to place on each night load.</summary>
    public const int StarTries = 300;

    /// <summary>A night image's length: 512 x 219, headerless.</summary>
    public const int NightImageLength = 512 * 219;

    /// <summary>The first DAC entry the sky palette writes.</summary>
    public const int FirstSkyEntry = 1;

    /// <summary>The last DAC entry the sky palette writes.</summary>
    public const int LastSkyEntry = 31;

    /// <summary>The DAC entry the time table writes every exterior frame.</summary>
    public const int Entry255Index = 255;

    /// <summary>T, 0x17A39C: the set number by W[weather] x 3 + C[zone] x 15 + variant.</summary>
    private static readonly byte[] SetTable =
    [
        0, 1, 2, 3, 3, 3, 4, 5, 4, 6, 6, 6, 7, 7, 7, 8, 9, 10, 11, 11, 11, 12, 13, 12, 14, 14, 14, 15, 15, 15,
        16, 17, 18, 19, 19, 19, 20, 21, 20, 22, 22, 22, 23, 23, 23, 24, 25, 26, 27, 27, 27, 28, 29, 28, 30, 30, 30, 31,
        31, 31
    ];

    /// <summary>W, 0x17A3D8: the weather row by weather 0 to 6.</summary>
    private static readonly byte[] WeatherRows = [0, 1, 1, 1, 2, 3, 4];

    /// <summary>C, 0x17A3DF: the group by zone (desert SKY08, mountain SKY00, zones 2 to 4 SKY24, woods SKY16).</summary>
    private static readonly byte[] Groups = [1, 0, 3, 3, 3, 2];

    /// <summary>N, 0x17A3E5: the night image NITEnnI0.IMG by zone.</summary>
    private static readonly byte[] NightImages = [1, 3, 0, 0, 2, 2];

    /// <summary>S, 0x17A3EB: the star colors.</summary>
    private static readonly byte[] StarColors =
        [137, 135, 112, 110, 109, 108, 107, 103, 101, 96, 110, 109, 108, 107, 103, 101];

    /// <summary>
    ///     The entry-255 table, 0x17A294: 33 rows of 6-bit (red, green, blue); rows 0 to 31 as stored (start-up multiplies
    ///     them by 4 and the upload shifts them right 2), row 32 the weather table's first bytes, shifted right 2 on upload.
    /// </summary>
    private static readonly byte[] TimeTable =
    [
        63, 45, 14, 62, 45, 15, 61, 44, 16, 60, 44, 17, 58, 44, 18, 57, 44, 19, 56, 44, 20, 45, 44, 21, 53, 43, 22, 52, 43,
        23, 50, 43, 24, 49, 43, 25, 47, 42, 26, 46, 42, 27, 45, 42, 28, 43, 42, 29, 42, 42, 30, 41, 42, 31, 40, 41, 31, 38,
        41, 32, 32, 41, 33, 35, 40, 34, 34, 40, 35, 33, 40, 36, 31, 40, 37, 30, 40, 38, 29, 39, 39, 27, 39, 40, 26, 39, 41,
        25, 39, 42, 23, 39, 43, 22, 38, 44, 75, 15, 0
    ];

    /// <summary>round(2^28 sin(2 pi a / 2,048)) for a = 0 to 2,047 (see the type remarks).</summary>
    private static readonly int[] SineTable = BuildSine();

    /// <summary>The sky zone of a climate value: 0x179D74[climate], the ocean 223 stored as 228 (zone 3).</summary>
    /// <param name="climate">A climate value, 223 to 232.</param>
    /// <returns>0 desert, 1 mountain, 2 rainforest, 3 swamp, 4 subtropical, 5 woods.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The value is no climate.</exception>
    public static int ZoneOf(int climate)
    {
        return DaggerfallTextureVariants.ClassOf(climate);
    }

    /// <summary>The day flag [0x199808]: 360 &lt; t &lt; 1,080 (S3).</summary>
    /// <param name="minute">t, 0 to 1,439.</param>
    /// <returns>True by day.</returns>
    public static bool IsDay(int minute)
    {
        RequireMinute(minute);
        return minute > 360 && minute < 1080;
    }

    /// <summary>
    ///     The loader's time step f (S11): 0 when t &lt; 360 or t &gt; 1,080, 31 when 488 &lt;= t &lt;= 952, else
    ///     (t - 360) &gt;&gt; 2 below 700 and (1,080 - t) &gt;&gt; 2 from 700; f 31 shows from 08:04 to 15:56.
    /// </summary>
    /// <param name="minute">t, 0 to 1,439.</param>
    /// <returns>0 to 31.</returns>
    public static int TimeStep(int minute)
    {
        RequireMinute(minute);
        if (minute < 360 || minute > 1080)
        {
            return 0;
        }

        if (minute >= 488 && minute <= 952)
        {
            return FullDayStep;
        }

        return minute < 700 ? (minute - 360) >> 2 : (1080 - minute) >> 2;
    }

    /// <summary>The sun's quarter of the panorama (S9): 0 before 12:00, 2 from 12:00.</summary>
    /// <param name="minute">t, 0 to 1,439.</param>
    /// <returns>0 or 2.</returns>
    public static int SunQuarter(int minute)
    {
        RequireMinute(minute);
        return minute < 720 ? 0 : 2;
    }

    /// <summary>
    ///     The entry-255 table's row (S18): the loader's ramp, but its full-day window is strict (488 &lt; t &lt; 952), so
    ///     t = 488 and t = 952 read row 32.
    /// </summary>
    /// <param name="minute">t, 0 to 1,439.</param>
    /// <returns>0 to 32.</returns>
    public static int Entry255Row(int minute)
    {
        RequireMinute(minute);
        if (minute < 360 || minute > 1080)
        {
            return 0;
        }

        if (minute > 488 && minute < 952)
        {
            return FullDayStep;
        }

        return minute < 700 ? (minute - 360) >> 2 : (1080 - minute) >> 2;
    }

    /// <summary>The 6-bit DAC value entry 255 takes at a minute: its table row as stored, row 32 shifted right 2.</summary>
    /// <param name="minute">t, 0 to 1,439.</param>
    /// <returns>The 6-bit red, green and blue.</returns>
    public static (byte Red, byte Green, byte Blue) Entry255(int minute)
    {
        var row = Entry255Row(minute);
        var shift = row == 32 ? 2 : 0;
        return ((byte)(TimeTable[row * 3] >> shift), (byte)(TimeTable[row * 3 + 1] >> shift),
            (byte)(TimeTable[row * 3 + 2] >> shift));
    }

    /// <summary>The day's variant (S12): rand_range(0, 2) right after srand(day).</summary>
    /// <param name="day">The clock / 1,440.</param>
    /// <returns>0, 1 or 2.</returns>
    public static int Variant(uint day)
    {
        return new DaggerfallRandom(day).Range(0, 2);
    }

    /// <summary>Whether a zone weather is fog (S14, S20): (w &amp; 0x7F) == 3, or bit 7 set (fog over rain or snow).</summary>
    /// <param name="weather">The zone weather byte.</param>
    /// <returns>True for fog: no set loads and a day view is 0x77.</returns>
    public static bool IsFog(byte weather)
    {
        return (weather & 0x7F) == 3 || (weather & 0x80) != 0;
    }

    /// <summary>
    ///     Whether a zone weather is one FALL.EXE's generator writes or reads safely: 0 to 6, or bit 7 set (fog, which reads
    ///     no table); any other value would index past W.
    /// </summary>
    /// <param name="weather">The zone weather byte.</param>
    /// <returns>True for 0 to 6 and 0x80 to 0xFF.</returns>
    public static bool IsValidWeather(byte weather)
    {
        return weather <= 6 || (weather & 0x80) != 0;
    }

    /// <summary>
    ///     A weather byte's name: 0 clear, 1 cloudy, 2 overcast, 3 fog, 4 rain; 5 snow and 6 thunder Inferred (S14).
    /// </summary>
    /// <param name="weather">The zone weather byte.</param>
    /// <returns>The name.</returns>
    public static string WeatherName(byte weather)
    {
        if ((weather & 0x80) != 0)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{WeatherName((byte)(weather & 0x7F))} with fog (bit 7)");
        }

        return weather switch
        {
            0 => "clear",
            1 => "cloudy",
            2 => "overcast",
            3 => "fog",
            4 => "rain",
            5 => "snow (the name Inferred)",
            6 => "thunder (the name Inferred)",
            _ => "not a weather FALL.EXE writes"
        };
    }

    /// <summary>
    ///     The set a day view of a weather other than fog loads (S12): T[W[w] x 3 + C[zone] x 15 + variant(day)].
    /// </summary>
    /// <param name="zone">The sky zone, 0 to 5.</param>
    /// <param name="weather">The zone weather, 0 to 6 other than fog (3).</param>
    /// <param name="day">The clock / 1,440.</param>
    /// <returns>The set number, 0 to 31 (SKYnn.DAT).</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     The zone is outside 0 to 5, or the weather is fog (FALL.EXE loads no set for it) or no weather.
    /// </exception>
    public static int SkyFileNumber(int zone, byte weather, uint day)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(zone);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(zone, Groups.Length);
        if (!IsValidWeather(weather) || IsFog(weather))
        {
            throw new ArgumentOutOfRangeException(nameof(weather), weather,
                "FALL.EXE loads no sky set for a fog weather (3, or bit 7 set), and 7 to 127 index past its weather table.");
        }

        return SetTable[WeatherRows[weather] * 3 + Groups[zone] * 15 + Variant(day)];
    }

    /// <summary>A set's file name: SKY%02d.DAT.</summary>
    /// <param name="number">The set number, 0 to 31.</param>
    /// <returns>For example <c>SKY16.DAT</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The number is outside 0 to 31.</exception>
    public static string SkyFileName(int number)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(number);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(number, TimeSteps);
        return string.Create(CultureInfo.InvariantCulture, $"SKY{number:D2}.DAT");
    }

    /// <summary>The night image of a zone: NITE%02dI0.IMG of N[zone] (S19).</summary>
    /// <param name="zone">The sky zone, 0 to 5.</param>
    /// <returns>For example <c>NITE02I0.IMG</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The zone is outside 0 to 5.</exception>
    public static string NightImageName(int zone)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(zone);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(zone, NightImages.Length);
        return string.Create(CultureInfo.InvariantCulture, $"NITE{NightImages[zone]:D2}I0.IMG");
    }

    /// <summary>A star's color: S[k] (the night drawer takes k = rand() &amp; 15).</summary>
    /// <param name="k">0 to 15.</param>
    /// <returns>The palette index.</returns>
    public static byte StarColor(int k)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(k);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(k, StarColors.Length);
        return StarColors[k];
    }

    /// <summary>The sine table's entry: round(2^28 sin(2 pi a / 2,048)) of the angle's low 11 bits.</summary>
    /// <param name="angle">The angle word.</param>
    /// <returns>The entry.</returns>
    public static int Sine(int angle)
    {
        return SineTable[angle & 2047];
    }

    /// <summary>The band's anchor h for a pitch word (see the type remarks; S6).</summary>
    /// <param name="pitch">The pitch word p (A &gt; 0 looks down); its low 11 bits are used.</param>
    /// <param name="view">The view, which gives Y.</param>
    /// <returns>h: -180 to 181 over every pitch word.</returns>
    public static int Anchor(int pitch, DaggerfallSkyView view)
    {
        long eye = DaggerfallSkyViews.EyeOffset(view);
        long sine = Sine(pitch);
        long cosine = Sine(pitch + 512);
        var sum = ((16 * eye * cosine) >> 32) + ((48_000 * -sine) >> 32);
        return (int)(180 * sum / 3_000);
    }

    private static void RequireMinute(int minute)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(minute);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(minute, MinutesPerDay);
    }

    private static int[] BuildSine()
    {
        var table = new int[2048];
        for (var angle = 0; angle < table.Length; angle++)
        {
            table[angle] = (int)Math.Round(Math.Sin(2 * Math.PI * angle / 2048) * (1 << 28));
        }

        return table;
    }
}
