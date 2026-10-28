using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     The FALL.EXE state an exterior's sky is drawn from (docs/formats/daggerfall-fall-exe-exterior-sky-20261026.md): the
///     game clock in minutes, the location's climate value, its zone's weather byte, the region's weather override byte,
///     the view and the star seed, with what the sky pass derives from them (<see cref="DaggerfallSkyRules" />).
/// </summary>
/// <remarks>
///     <para>
///         BMT draws the steady state of one such moment: the picture FALL.EXE shows after a load has settled, not the
///         dawn quirk (V1: a morning repeating the evening's last set and step keeps the night picture until 06:04) and not
///         a running clock (V2: one game minute per 4.94 s). <see cref="Recommended" /> is the default moment.
///     </para>
///     <para>
///         The constructor refuses a clock of 2^31 minutes or more (V3: FALL.EXE's loader takes its minute with a signed
///         divide and loads time step 0 at any hour there; owner call O10), a climate outside 223 to 232, and a weather
///         byte FALL.EXE neither writes nor reads safely (7 to 127, <see cref="DaggerfallSkyRules.IsValidWeather" />).
///     </para>
/// </remarks>
internal sealed record DaggerfallSkyState
{
    /// <summary>Where <see cref="Recommended" /> comes from, for the Inspection panel and receipts.</summary>
    public const string RecommendedProvenance =
        "owner decision O1, 2026-10-26: noon of the new-game day 363 (4 Morning Star 3E405), clear weather, the first of " +
        "the day's three pictures";

    /// <summary>Creates a validated state.</summary>
    /// <param name="clock">The game clock in minutes, 0 to <see cref="DaggerfallSkyRules.MaximumClock" />.</param>
    /// <param name="climate">The location's climate value, 223 to 232 (the ocean 223 is read as 228).</param>
    /// <param name="zoneWeather">The weather byte of the climate's zone, 0 to 6 or bit 7 set.</param>
    /// <param name="regionOverride">The region's weather override byte (0 for none).</param>
    /// <param name="view">The view.</param>
    /// <param name="starSeed">The C runtime state the night drawer starts from when it places its stars.</param>
    /// <exception cref="ArgumentOutOfRangeException">An argument is outside its domain (see the type remarks).</exception>
    public DaggerfallSkyState(uint clock, int climate, byte zoneWeather, byte regionOverride, DaggerfallSkyView view,
        uint starSeed)
    {
        if (clock > DaggerfallSkyRules.MaximumClock)
        {
            throw new ArgumentOutOfRangeException(nameof(clock), clock,
                "FALL.EXE's sky loader divides a clock of 2^31 minutes or more as a negative number (V3); BMT draws clocks " +
                "below 2^31.");
        }

        if (climate is < 223 or > 232)
        {
            throw new ArgumentOutOfRangeException(nameof(climate), climate, "A Daggerfall climate value is 223 to 232.");
        }

        if (!DaggerfallSkyRules.IsValidWeather(zoneWeather))
        {
            throw new ArgumentOutOfRangeException(nameof(zoneWeather), zoneWeather,
                "A zone weather is 0 to 6, or has bit 7 set; FALL.EXE indexes past its weather table for 7 to 127.");
        }

        if (!Enum.IsDefined(view))
        {
            throw new ArgumentOutOfRangeException(nameof(view), view, "Not a FALL.EXE view.");
        }

        Clock = clock;
        Climate = climate;
        ZoneWeather = zoneWeather;
        RegionOverride = regionOverride;
        View = view;
        StarSeed = starSeed;
    }

    /// <summary>The game clock in minutes.</summary>
    public uint Clock { get; }

    /// <summary>The climate value (CLIMATE.PAK at the location, as FALL.EXE reads it).</summary>
    public int Climate { get; }

    /// <summary>The weather byte of the climate's zone.</summary>
    public byte ZoneWeather { get; }

    /// <summary>The region's weather override byte: nonzero replaces the night test's weather by the byte minus 1.</summary>
    public byte RegionOverride { get; }

    /// <summary>The view.</summary>
    public DaggerfallSkyView View { get; }

    /// <summary>The star seed (night only).</summary>
    public uint StarSeed { get; }

    /// <summary>Where the state came from; the Inspection panel and receipts quote it.</summary>
    public string Provenance { get; init; } = "a stated sky state";

    /// <summary>The sky zone, 0x179D74[climate] (<see cref="DaggerfallSkyRules.ZoneOf" />).</summary>
    public int Zone => DaggerfallSkyRules.ZoneOf(Climate);

    /// <summary>The day, the clock / 1,440 (unsigned).</summary>
    public uint Day => Clock / DaggerfallSkyRules.MinutesPerDay;

    /// <summary>The minute of the day t, the clock mod 1,440.</summary>
    public int Minute => (int)(Clock % DaggerfallSkyRules.MinutesPerDay);

    /// <summary>Whether FALL.EXE draws the day sky (360 &lt; t &lt; 1,080).</summary>
    public bool IsDay => DaggerfallSkyRules.IsDay(Minute);

    /// <summary>The loader's time step f.</summary>
    public int TimeStep => DaggerfallSkyRules.TimeStep(Minute);

    /// <summary>The sun's quarter: 0 before 12:00, 2 from 12:00.</summary>
    public int SunQuarter => DaggerfallSkyRules.SunQuarter(Minute);

    /// <summary>The day's variant.</summary>
    public int Variant => DaggerfallSkyRules.Variant(Day);

    /// <summary>Whether the zone weather is fog (by day: no set loads, the view is 0x77).</summary>
    public bool IsFog => DaggerfallSkyRules.IsFog(ZoneWeather);

    /// <summary>weather': the override minus 1 (8-bit) when the override is nonzero, else the zone weather (S16).</summary>
    public byte NightWeather => RegionOverride != 0 ? unchecked((byte)(RegionOverride - 1)) : ZoneWeather;

    /// <summary>The set a day view loads, or null in fog.</summary>
    public int? SkyFileNumber => IsFog ? null : DaggerfallSkyRules.SkyFileNumber(Zone, ZoneWeather, Day);

    /// <summary>
    ///     The ground and nature variant FALL.EXE's sub_88A68 picks at this moment (<see cref="DaggerfallRmbClimate.VariantAt" />):
    ///     one moment drives the sky, the ground and the nature, the zone weather being the same byte 0x195E2A[class] (owner
    ///     decision O-W4, 2026-10-27). <see cref="Recommended" /> gives winter for climate classes 1, 3 and 5.
    /// </summary>
    public DaggerfallRmbGroundVariant GroundVariant => DaggerfallRmbClimate.VariantAt(Climate, Clock, ZoneWeather);

    /// <summary>
    ///     The default moment (<see cref="RecommendedProvenance" />): clock 523,440 (12:00 of the new-game day 363,
    ///     variant 0, time step 31, the sun's quarter 2), zone weather 0, no override, the full view, star seed 1, at the
    ///     location's own climate. It draws the same picture as the new-game clock 523,530 (13:30).
    /// </summary>
    /// <param name="climate">The location's climate value.</param>
    /// <returns>The state.</returns>
    public static DaggerfallSkyState Recommended(int climate)
    {
        return new DaggerfallSkyState(DaggerfallSkyRules.RecommendedClock, climate, 0, 0, DaggerfallSkyView.Full,
            DaggerfallRandom.InitialState)
        {
            Provenance = RecommendedProvenance
        };
    }

    /// <summary>A one-line description: the moment, the weather, the climate, the view and where the state came from.</summary>
    /// <returns>The description.</returns>
    public string Describe()
    {
        var culture = CultureInfo.InvariantCulture;
        var regionOverride = RegionOverride == 0
            ? "no region override"
            : string.Create(culture, $"region override {RegionOverride} (night weather {NightWeather})");
        return string.Create(culture,
            $"{DaggerfallGameTime.FromMinutes(Clock)} (clock {Clock:N0}, day {Day:N0}), zone weather {ZoneWeather} " +
            $"({DaggerfallSkyRules.WeatherName(ZoneWeather)}), {regionOverride}, climate {Climate} (zone {Zone}), " +
            $"{DaggerfallSkyViews.Describe(View)}, star seed {StarSeed} ({Provenance})");
    }
}
