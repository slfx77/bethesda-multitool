using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>
///     ACD.EXE v1.07's exterior background as rules and constants (docs/formats/arena-acd-exe-exterior-sky-20261026.md;
///     binding verifier TestOutput/arena-exterior-sky-20261026/verify/VERDICT.txt, claims re-1 to re-29 and V-1 to
///     V-12): every exterior frame, before the floor and the scene, 0000:D4B4 copies a WATERANI.RCI frame below the
///     horizon (0000:DEA8), fills the sky band through an 8-entry window of a time-of-day strip (0000:DF2F), draws the
///     stars, the sun and moon 1 in clear weather (0000:E41A) and then runs the hook 2294:0A5D (fog by day, or the
///     volcano, the clouds and the horizon images).
/// </summary>
/// <remarks>
///     The file names are ACD.EXE's own strings, cited by DGROUP address (v1.07). The clock words: CCFE =
///     ((minutes mod 1,440) &lt;&lt; 10) / 1,440 (0000:16F7) and the date byte CCA8 = (minutes / 1,440) &amp; 31 (0000:1714).
/// </remarks>
internal static class ArenaSkyRules
{
    /// <summary>The rule identity the renderer's receipts and native rows name.</summary>
    public const string RuleId = "bmt.arena.sky/1";

    /// <summary>Where the rule comes from.</summary>
    public const string Evidence =
        "TestOutput/arena-exterior-sky-20261026 (verify/VERDICT.txt binding; design D3: 57 of 57 states, every pixel of " +
        "rows 0 to 145, equal to ACD.EXE's own frame); docs/formats/arena-acd-exe-exterior-sky-20261026.md";

    /// <summary>The play view's width (columns 0 to 319).</summary>
    public const int ViewWidth = 320;

    /// <summary>The play view's rows, 0 to 146 (A916 0, A91A 146).</summary>
    public const int ViewRows = 147;

    /// <summary>The play view's last column.</summary>
    public const int ViewRight = ViewWidth - 1;

    /// <summary>The play view's last row.</summary>
    public const int ViewBottom = ViewRows - 1;

    /// <summary>The horizon row C3D8 (0000:A5D1); the game has no pitch.</summary>
    public const int Horizon = 73;

    /// <summary>The sky fill's table row at view row 0: 100 - 73 (0000:DF2F).</summary>
    public const int FillRowOffset = 27;

    /// <summary>The dither table's width: 8 columns.</summary>
    public const int DitherWidth = 8;

    /// <summary>The dither table's rows: 100.</summary>
    public const int DitherRows = 100;

    /// <summary>A water frame's width.</summary>
    public const int WaterWidth = 320;

    /// <summary>A water frame's rows; the game shows rows 0 to 72 of frame 0 on rows 73 to 145.</summary>
    public const int WaterRows = 100;

    /// <summary>A water frame's bytes (WATERANI.RCI holds five, 160,000 bytes).</summary>
    public const int WaterFrameLength = WaterWidth * WaterRows;

    /// <summary>The strip entries the dark test reads: 256 and the 8 the 24-byte wrap copy repeats.</summary>
    public const int StripEntries = 264;

    /// <summary>The strip entry past which BMT counts a star's dark test as failed (stated rule; the game reads heap memory).</summary>
    public const int LastStripEntry = StripEntries - 1;

    /// <summary>The first of the eight palette entries the window writes (DAC 1 to 8).</summary>
    public const int FirstSkyEntry = 1;

    /// <summary>The window's entries.</summary>
    public const int SkyEntries = 8;

    /// <summary>The window color's palette entry, which the schedule rewrites (0x71).</summary>
    public const int WindowColorIndex = 0x71;

    /// <summary>The fog by day fill index C3C7 (0x64, as the weather roll sets it with fog).</summary>
    public const byte FogIndex = 0x64;

    /// <summary>The light-table row at night (3C87 = 0x0A00).</summary>
    public const int NightLightRow = 10;

    /// <summary>The sun's vector (0000:E41A).</summary>
    public const int SunY = 15_000;

    /// <summary>Moon 1's y before the date turn (0000:E557).</summary>
    public const int Moon1Y = -8_000;

    /// <summary>The tilt E052 of the sun and the stars.</summary>
    public const int SunTilt = 13;

    /// <summary>Moon 1's tilt E052.</summary>
    public const int Moon1Tilt = 30;

    /// <summary>The stars in the field (0000:E77A).</summary>
    public const int StarCount = 40;

    /// <summary>The cloud attempts in clear weather (2294:09BA).</summary>
    public const int CloudAttempts = 7;

    /// <summary>The cloud files (CLOUD01 to CLOUD17).</summary>
    public const int CloudFiles = 17;

    /// <summary>The mask of a cloud's header row (r &amp; 63).</summary>
    public const int CloudRowMask = 63;

    /// <summary>The bytes of the shared page the loader allocates the volcano, horizon images and clouds in.</summary>
    public const int PageBytes = 0xFFFF;

    /// <summary>The new game's clock (0000:13FC from the one-time set-up 21EE:016C): 12:00 of day 240.</summary>
    public const uint NewGameMinutes = 346_320;

    /// <summary>How ACD.EXE prints the new game's moment (0000:1508).</summary>
    public const string NewGameText = "Tirdas, 1st of Hearthfire in the year 3E 389";

    /// <summary>Minutes in a day.</summary>
    public const int MinutesPerDay = 1_440;

    /// <summary>Morrowind's province, the only one with a volcano (292B:029A).</summary>
    public const int VolcanoProvince = 3;

    /// <summary>The volcano's province-local point (Red Mountain's spot on the province map, Inferred).</summary>
    public const int VolcanoX = 132;

    /// <summary>The volcano's province-local y.</summary>
    public const int VolcanoY = 52;

    /// <summary>The distance below which the near volcano draws.</summary>
    public const int VolcanoNearDistance = 150;

    /// <summary>SUN.IMG (DGROUP:D869 "sun.img").</summary>
    public const string SunFileName = "SUN.IMG";

    /// <summary>MOON01.DFA (DGROUP:D871 "moon01.dfa").</summary>
    public const string Moon1FileName = "MOON01.DFA";

    /// <summary>MOON02.DFA (DGROUP:D87C "moon02.dfa"): loaded, but never drawn from its own frame (re-11).</summary>
    public const string Moon2FileName = "MOON02.DFA";

    /// <summary>DITHER.IMG (DGROUP:428B "dither.img"), before noon.</summary>
    public const string DitherFileName = "DITHER.IMG";

    /// <summary>DITHER2.IMG (DGROUP:4296 "dither2.img"), from noon.</summary>
    public const string Dither2FileName = "DITHER2.IMG";

    /// <summary>DAYTIME.COL (DGROUP:42AD "daytime.col"), the strip in clear weather.</summary>
    public const string DaytimeFileName = "DAYTIME.COL";

    /// <summary>DREARY.COL (DGROUP:42A2 "dreary.col"), the strip in any other weather.</summary>
    public const string DrearyFileName = "DREARY.COL";

    /// <summary>WATERANI.RCI (DGROUP:BA17 "waterani.rci", loaded at exterior entry, 0000:A4BF).</summary>
    public const string WaterFileName = "WATERANI.RCI";

    /// <summary>NORMAL.LGT (DGROUP:1A6D "normal.lgt").</summary>
    public const string NormalLightFileName = "NORMAL.LGT";

    /// <summary>The near volcano, VOLCANO2.DFA (DGROUP:7BE0 "volcano2.dfa").</summary>
    public const string Volcano2FileName = "VOLCANO2.DFA";

    /// <summary>The far volcano, VOLCANO3.IMG (DGROUP:7BED "volcano3.img"); VOLCANO1.DFA (7BD3) is never chosen.</summary>
    public const string Volcano3FileName = "VOLCANO3.IMG";

    /// <summary>The cloud name pattern (DGROUP:4302 "cloud00.img" with its digits written).</summary>
    public const string CloudPattern = "CLOUD{0:D2}.IMG";

    /// <summary>The mountain family (DGROUP:42DE "mount000.img"), climates 1 and 4.</summary>
    public const string MountainPattern = "MOUNT0{0:D2}.IMG";

    /// <summary>The desert family (DGROUP:42EB "desert0.img"), climates 3 and 5.</summary>
    public const string DesertPattern = "DESERT{0}.IMG";

    /// <summary>The temperate family (DGROUP:42F7 "temp00.img"), every other climate.</summary>
    public const string TemperatePattern = "TEMP{0:D2}.IMG";

    /// <summary>The clock word CCFE of a game minute count (0000:16F7).</summary>
    /// <param name="minutes">The game clock [05CC].</param>
    /// <returns>0 to 1,023: 0x100 is 06:00, 0x200 noon, 0x300 18:00.</returns>
    public static int Ccfe(uint minutes)
    {
        return (int)(((minutes % MinutesPerDay) << 10) / MinutesPerDay);
    }

    /// <summary>The date byte CCA8 (0000:1714): the day count modulo 32.</summary>
    /// <param name="minutes">The game clock.</param>
    /// <returns>0 to 31.</returns>
    public static int Date(uint minutes)
    {
        return (int)((minutes / MinutesPerDay) & 31);
    }

    /// <summary>The window k (2294:0341): (CCFE - 0x100) &gt;&gt; 1 when 0x100 &lt; CCFE &lt; 0x300, else 0.</summary>
    /// <param name="ccfe">The clock word.</param>
    /// <returns>0 to 255; DAC entries 1 to 8 hold strip entries k to k + 7.</returns>
    public static int Window(int ccfe)
    {
        return ccfe is > 0x100 and < 0x300 ? (ccfe - 0x100) >> 1 : 0;
    }

    /// <summary>Whether the sun is drawn (in clear weather): 0x100 &lt;= CCFE &lt; 0x300 (0000:E41A).</summary>
    /// <param name="ccfe">The clock word.</param>
    /// <returns>True by day.</returns>
    public static bool IsSunUp(int ccfe)
    {
        return ccfe is >= 0x100 and < 0x300;
    }

    /// <summary>Whether the fog switch fills the band (with the fog flag set): 0x100 &lt;= CCFE &lt;= 0x300 (2294:0B01).</summary>
    /// <param name="ccfe">The clock word.</param>
    /// <returns>True by day, both ends included.</returns>
    public static bool IsFogBand(int ccfe)
    {
        return ccfe is >= 0x100 and <= 0x300;
    }

    /// <summary>Whether the clock is full day, 0x110 &lt;= CCFE &lt;= 0x2F0, where the schedule picks no light row.</summary>
    /// <param name="ccfe">The clock word.</param>
    /// <returns>True by full day.</returns>
    public static bool IsFullDay(int ccfe)
    {
        return ccfe is >= 0x110 and <= 0x2F0;
    }

    /// <summary>
    ///     The light-table row the schedule 0000:0390 picks (0000:039F..04ED): row 10 at night (CCFE below 0x100 or above
    ///     0x300), the ramp's entry CCFE - 0x100 at dawn (0x100 to 0x10F) and 0x300 - CCFE at dusk (0x2F1 to 0x300), none by
    ///     full day (0x110 to 0x2F0). The remaps 0000:027A (the horizon and cloud lists) and 0000:02F2 (the water) apply it.
    /// </summary>
    /// <param name="ccfe">The clock word.</param>
    /// <param name="tables">The executable's ramp.</param>
    /// <returns>The row, or null by full day.</returns>
    public static int? LightRow(int ccfe, ArenaSkyTables tables)
    {
        ArgumentNullException.ThrowIfNull(tables);
        if (ccfe is < 0x100 or > 0x300)
        {
            return NightLightRow;
        }

        if (ccfe < 0x110)
        {
            return tables.LightRamp[ccfe - 0x100];
        }

        return ccfe > 0x2F0 ? tables.LightRamp[0x300 - ccfe] : null;
    }

    /// <summary>
    ///     The window color the schedule writes to palette entry 0x71, 6-bit: (63, 41, 0) at night, the window ramp's entry
    ///     at dawn and dusk (the same steps as <see cref="LightRow" />), and by full day (0x22, 0x22, 0x25) in fog, else
    ///     (0, 0, 0).
    /// </summary>
    /// <param name="ccfe">The clock word.</param>
    /// <param name="fog">The fog flag F81.</param>
    /// <param name="tables">The executable's window ramp.</param>
    /// <returns>The 6-bit color.</returns>
    public static (byte Red, byte Green, byte Blue) WindowColor(int ccfe, bool fog, ArenaSkyTables tables)
    {
        ArgumentNullException.ThrowIfNull(tables);
        if (ccfe is < 0x100 or > 0x300)
        {
            return ArenaSkyTables.NightWindowColor;
        }

        if (ccfe < 0x110)
        {
            return tables.WindowRamp[ccfe - 0x100];
        }

        if (ccfe > 0x2F0)
        {
            return tables.WindowRamp[0x300 - ccfe];
        }

        return fog ? ((byte)0x22, (byte)0x22, (byte)0x25) : ((byte)0, (byte)0, (byte)0);
    }

    /// <summary>The dither table (2294:037B): DITHER.IMG when CCFE &lt; 0x200, else DITHER2.IMG.</summary>
    /// <param name="ccfe">The clock word.</param>
    /// <returns>The file name.</returns>
    public static string DitherName(int ccfe)
    {
        return ccfe < 0x200 ? DitherFileName : Dither2FileName;
    }

    /// <summary>The strip (2294:0428): DAYTIME.COL when the weather byte BB09 is 0, else DREARY.COL.</summary>
    /// <param name="weather">BB09.</param>
    /// <returns>The file name.</returns>
    public static string StripName(byte weather)
    {
        return weather == 0 ? DaytimeFileName : DrearyFileName;
    }

    /// <summary>The horizon image family by climate [A50] (2294:08B9): 1 or 4 mountains, 3 or 5 deserts, else temperate.</summary>
    /// <param name="climate">The climate, 0 to 7.</param>
    /// <returns>The name pattern (a composite format) and the family's file count.</returns>
    public static (string Pattern, int Count) HorizonFamily(int climate)
    {
        return climate switch
        {
            1 or 4 => (MountainPattern, 11),
            3 or 5 => (DesertPattern, 4),
            _ => (TemperatePattern, 10)
        };
    }

    /// <summary>One file of a family.</summary>
    /// <param name="pattern">The family's pattern.</param>
    /// <param name="number">The file's number, 1 to the family's count.</param>
    /// <returns>The file name.</returns>
    public static string FamilyFileName(string pattern, int number)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        return string.Format(CultureInfo.InvariantCulture, pattern, number);
    }

    /// <summary>
    ///     Morrowind's volcano (292B:029A): over the province-local point, d = max(c, e) + min(c, e) / 4 with c = |x - 132|
    ///     and e = |52 - y|; VOLCANO2.DFA when d &lt; 150, else VOLCANO3.IMG (VOLCANO1.DFA is never chosen); its direction
    ///     0000:E06A's octant arctangent toward (132, 52): a = 64 c / e when c &lt;= e (a divisor of 0 taken as 1), else
    ///     127 - 64 e / c; 255 - a when y &gt; 52; then 511 - that when x &lt; 132.
    /// </summary>
    /// <param name="province">The province [A46].</param>
    /// <param name="x">The province-local x [A48].</param>
    /// <param name="y">The province-local y [A4A].</param>
    /// <returns>The file, the distance and the ring angle, or null outside Morrowind.</returns>
    public static (string FileName, int Distance, int Angle)? Volcano(int province, int x, int y)
    {
        if (province != VolcanoProvince)
        {
            return null;
        }

        var c = Math.Abs(x - VolcanoX);
        var e = Math.Abs(VolcanoY - y);
        var distance = Math.Max(c, e) + Math.Min(c, e) / 4;
        var angle = c <= e ? 64 * c / Math.Max(e, 1) : 127 - 64 * e / c;
        if (y > VolcanoY)
        {
            angle = 255 - angle;
        }

        if (x < VolcanoX)
        {
            angle = 511 - angle;
        }

        return (distance < VolcanoNearDistance ? Volcano2FileName : Volcano3FileName, distance, angle & 0x1FF);
    }

    /// <summary>Whether a weather byte is one the weather roll 0000:0F05 writes: 0 clear, 1 overcast, 2 snowy overcast, 0x81 rain, 0x82 snow.</summary>
    /// <param name="weather">BB09.</param>
    /// <returns>True for the five values.</returns>
    public static bool IsValidWeather(byte weather)
    {
        return weather is 0 or 1 or 2 or 0x81 or 0x82;
    }

    /// <summary>A weather byte's name.</summary>
    /// <param name="weather">BB09.</param>
    /// <returns>The name.</returns>
    public static string WeatherName(byte weather)
    {
        return weather switch
        {
            0 => "clear",
            1 => "overcast",
            2 => "snowy overcast",
            0x81 => "rain",
            0x82 => "snow",
            _ => "not a weather byte"
        };
    }

    /// <summary>
    ///     The sun's noon elevation at a latitude word (the geometry of 0000:E51B at CCFE 0x200): with s = (CB66 + 13) &amp;
    ///     0x1FF read as a signed 9-bit value (s - 512 when s &gt;= 256), 90 - |s| x 360 / 512 degrees, leaning north when
    ///     s &gt; 0 and south when s &lt; 0 (review R-17).
    /// </summary>
    /// <param name="skyWord">CB66, 0 to 511.</param>
    /// <returns>The elevation in degrees and whether the sun leans north (false: south, or overhead when s is 0).</returns>
    public static (double Degrees, bool North) NoonElevation(int skyWord)
    {
        var s = (skyWord + SunTilt) & 0x1FF;
        if (s >= 256)
        {
            s -= 512;
        }

        return (90 - Math.Abs(s) * 360.0 / 512, s > 0);
    }
}
