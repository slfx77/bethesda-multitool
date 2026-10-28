using System.Globalization;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>
///     The ACD.EXE state an exterior's background is drawn from (docs/formats/arena-acd-exe-exterior-sky-20261026.md
///     section 2.2): the game clock in minutes, the weather byte BB09 and the fog flag F81, and the location the player
///     entered (the record at DGROUP:0A22: the latitude word, the climate, the province, the province-local point and the
///     +0x34 seed), with what the background derives from them (<see cref="ArenaSkyRules" />).
/// </summary>
/// <remarks>
///     <para>
///         BMT draws the steady state of one such moment: the picture ACD.EXE shows once an exterior has settled, not its
///         entry frames (the roll's PAL.COL in DAC 1 to 8 until the sky reset, V-9; a stale C39A bit 0x20 costing one
///         frame, V-10), and no running clock. <see cref="Recommended" /> is the default moment.
///     </para>
///     <para>
///         The constructor refuses a weather byte the roll never writes (<see cref="ArenaSkyRules.IsValidWeather" />), the
///         fog flag with clear weather (the roll sets fog only with an overcast, rain or snow byte, re-17; review R-26), and
///         fog outside full day (CCFE 0x110 to 0x2F0): there the light-row remaps read the light table the game holds,
///         FOG.LGT's rows while fog holds (2294:032E reads [CCC2]), which no golden state reached, and after nightfall the
///         water can keep FOG.LGT's row (Inferred), so BMT draws fog by full day only (review R-3).
///     </para>
/// </remarks>
internal sealed record ArenaSkyState
{
    /// <summary>Where <see cref="Recommended" /> comes from, for the Inspection panel and receipts.</summary>
    public const string RecommendedProvenance =
        "owner decision O1, 2026-10-27: 12:00 on the new game's first day, Tirdas, 1st of Hearthfire 3E 389 (minute " +
        "346,320, ACD.EXE's own new-game moment), clear weather";

    /// <summary>Creates a validated state.</summary>
    /// <param name="minutes">The game clock [05CC] in minutes.</param>
    /// <param name="weather">The weather byte BB09: 0, 1, 2, 0x81 or 0x82.</param>
    /// <param name="fog">The fog flag F81 (bit 0).</param>
    /// <param name="skyWord">The latitude word CB66 = record +0x2C, 0 to 511.</param>
    /// <param name="climate">The climate [A50] = record +0x2E, 0 to 7.</param>
    /// <param name="province">The province [A46] = record +0x24, 0 to 8.</param>
    /// <param name="localX">The province-local x [A48] = record +0x26.</param>
    /// <param name="localY">The province-local y [A4A] = record +0x28.</param>
    /// <param name="seed">The record's +0x34 dword [A56], the horizon and cloud loader's seed.</param>
    /// <exception cref="ArgumentOutOfRangeException">An argument is outside its domain (see the type remarks).</exception>
    public ArenaSkyState(uint minutes, byte weather, bool fog, int skyWord, int climate, int province, int localX,
        int localY, uint seed)
    {
        if (!ArenaSkyRules.IsValidWeather(weather))
        {
            throw new ArgumentOutOfRangeException(nameof(weather), weather,
                "ACD.EXE's weather roll writes 0 (clear), 1 (overcast), 2 (snowy overcast), 0x81 (rain) or 0x82 (snow).");
        }

        if (fog && weather == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(fog), fog,
                "The weather roll sets the fog flag only with an overcast, rain or snow weather byte (re-17).");
        }

        if (fog && !ArenaSkyRules.IsFullDay(ArenaSkyRules.Ccfe(minutes)))
        {
            throw new ArgumentOutOfRangeException(nameof(fog), fog,
                "Fog outside full day (CCFE 0x110 to 0x2F0) is not drawn: the remaps read FOG.LGT's rows there, which " +
                "were read but not emulated (review R-3).");
        }

        ArgumentOutOfRangeException.ThrowIfNegative(skyWord);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(skyWord, 511);
        ArgumentOutOfRangeException.ThrowIfNegative(climate);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(climate, 7);
        ArgumentOutOfRangeException.ThrowIfNegative(province);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(province, 8);
        ArgumentOutOfRangeException.ThrowIfNegative(localX);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(localX, ushort.MaxValue);
        ArgumentOutOfRangeException.ThrowIfNegative(localY);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(localY, ushort.MaxValue);
        Minutes = minutes;
        Weather = weather;
        Fog = fog;
        SkyWord = skyWord;
        Climate = climate;
        Province = province;
        LocalX = localX;
        LocalY = localY;
        Seed = seed;
    }

    /// <summary>The game clock in minutes.</summary>
    public uint Minutes { get; }

    /// <summary>The weather byte BB09.</summary>
    public byte Weather { get; }

    /// <summary>The fog flag F81.</summary>
    public bool Fog { get; }

    /// <summary>The latitude word CB66.</summary>
    public int SkyWord { get; }

    /// <summary>The climate.</summary>
    public int Climate { get; }

    /// <summary>The province.</summary>
    public int Province { get; }

    /// <summary>The province-local x.</summary>
    public int LocalX { get; }

    /// <summary>The province-local y.</summary>
    public int LocalY { get; }

    /// <summary>The loader's seed.</summary>
    public uint Seed { get; }

    /// <summary>Where the state came from; the Inspection panel and receipts quote it.</summary>
    public string Provenance { get; init; } = "a stated sky state";

    /// <summary>The clock word CCFE.</summary>
    public int Ccfe => ArenaSkyRules.Ccfe(Minutes);

    /// <summary>The date byte CCA8.</summary>
    public int Date => ArenaSkyRules.Date(Minutes);

    /// <summary>The window k.</summary>
    public int Window => ArenaSkyRules.Window(Ccfe);

    /// <summary>Whether the sun is up (by day; drawn in clear weather only).</summary>
    public bool IsSunUp => ArenaSkyRules.IsSunUp(Ccfe);

    /// <summary>Whether the hook fills the band with 0x64: the fog flag by day.</summary>
    public bool IsFogBand => Fog && ArenaSkyRules.IsFogBand(Ccfe);

    /// <summary>Whether the sky objects (stars, sun, moon 1) and the clouds are drawn: clear weather.</summary>
    public bool IsClear => Weather == 0;

    /// <summary>
    ///     The default moment (<see cref="RecommendedProvenance" />): minute 346,320, the clock the one-time set-up gives a
    ///     new game (CCFE 0x200, date 16), clear weather, no fog, at the location's own latitude word, climate, province,
    ///     point and seed.
    /// </summary>
    /// <param name="record">The location record the player enters (a wilderness window keeps its city's).</param>
    /// <returns>The state.</returns>
    public static ArenaSkyState Recommended(ArenaLocationRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return new ArenaSkyState(ArenaSkyRules.NewGameMinutes, 0, false, record.SkyWord, record.Climate,
            record.Province, record.X, record.Y, ArenaWildernessDungeonSeed.CityWord(record))
        {
            Provenance = RecommendedProvenance
        };
    }

    /// <summary>
    ///     A one-line description: the moment (with ACD.EXE's own text at the new game's minute), the weather and fog, the
    ///     latitude word with the noon sun's elevation, the climate, province, point and seed, and where the state came from.
    /// </summary>
    /// <returns>The description.</returns>
    public string Describe()
    {
        var culture = CultureInfo.InvariantCulture;
        var minuteOfDay = (int)(Minutes % ArenaSkyRules.MinutesPerDay);
        var moment = Minutes == ArenaSkyRules.NewGameMinutes
            ? string.Create(culture, $"12:00 on {ArenaSkyRules.NewGameText}")
            : string.Create(culture, $"{minuteOfDay / 60:D2}:{minuteOfDay % 60:D2} of day {Minutes / ArenaSkyRules.MinutesPerDay:N0}");
        var (degrees, north) = ArenaSkyRules.NoonElevation(SkyWord);
        return string.Create(culture,
            $"{moment} (minute {Minutes:N0}, CCFE 0x{Ccfe:X3}, date {Date}), {ArenaSkyRules.WeatherName(Weather)} " +
            $"weather (BB09 0x{Weather:X2}), {(Fog ? "fog" : "no fog")}, latitude word {SkyWord} (noon sun " +
            $"{degrees:0.0} degrees up, {(north ? "north" : "south")}), climate {Climate}, province {Province}, local " +
            $"({LocalX}, {LocalY}), seed 0x{Seed:X8} ({Provenance})");
    }
}
