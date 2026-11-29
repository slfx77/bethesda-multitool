using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     The arrival history a Daggerfall wilderness shows (owner decision O-W2, 2026-10-27): FALL.EXE builds the same pixel
///     differently with the arrival pixel, the walk and the memory left by the previous location, so every wilderness
///     names the one it shows (docs/formats/daggerfall-fall-exe-wilderness-20261027.md section 11).
/// </summary>
/// <param name="ArrivalColumn">The arrival pixel's column (the location's MAPTABLE pixel).</param>
/// <param name="ArrivalRow">The arrival pixel's row, row 0 north.</param>
/// <param name="Clock">The game clock in minutes (the moment whose sets the ground and nature draw).</param>
/// <param name="ZoneWeather">The weather byte of the climate's zone.</param>
/// <param name="DepartureClimate">
///     The climate of the pixel the travel departed from, whose nature table the location pass uses; null for the arrival's
///     own climate (scenario S0).
/// </param>
internal sealed record DaggerfallWildernessScenario(
    int ArrivalColumn,
    int ArrivalRow,
    uint Clock,
    byte ZoneWeather,
    int? DepartureClimate)
{
    /// <summary>Where <see cref="Recommended" /> comes from, for the Inspection panel and the native rows.</summary>
    public const string RecommendedProvenance =
        DaggerfallTerrainArrival.ScenarioS0 + "; the moment of owner decision O1 (noon of day 363, clear weather), whose " +
        "winter sets classes 1, 3 and 5 draw (owner decision O-W4)";

    /// <summary>The scenario S0 at a location's pixel, at the owner's default moment (O1).</summary>
    /// <param name="column">The arrival pixel's column.</param>
    /// <param name="row">The arrival pixel's row.</param>
    /// <returns>The scenario.</returns>
    public static DaggerfallWildernessScenario Recommended(int column, int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, DaggerfallWoodsFile.RetailWidth);
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, DaggerfallWoodsFile.RetailHeight);
        return new DaggerfallWildernessScenario(column, row, DaggerfallSkyRules.RecommendedClock, 0, null);
    }

    /// <summary>Where the scenario came from.</summary>
    public string Provenance => DepartureClimate is null && Clock == DaggerfallSkyRules.RecommendedClock && ZoneWeather == 0
        ? RecommendedProvenance
        : "a stated arrival scenario";

    /// <summary>
    ///     The scenario's model-key token: <c>&lt;column&gt;,&lt;row&gt;</c>, followed by <c>,from-&lt;climate&gt;</c> when a
    ///     departure climate is stated.
    /// </summary>
    public string Token => DepartureClimate is { } departure
        ? string.Create(CultureInfo.InvariantCulture, $"{ArrivalColumn},{ArrivalRow},from-{departure}")
        : string.Create(CultureInfo.InvariantCulture, $"{ArrivalColumn},{ArrivalRow}");

    /// <summary>
    ///     The sky state of the scenario's moment under a climate: the one moment that also picks the ground and nature sets
    ///     (<see cref="DaggerfallSkyState.GroundVariant" />, design W18), so the sky, the ground and the nature move together.
    ///     The owner's default moment gives <see cref="DaggerfallSkyState.Recommended" /> itself.
    /// </summary>
    /// <param name="climate">The arrival's climate value.</param>
    /// <returns>The state.</returns>
    public DaggerfallSkyState SkyState(int climate)
    {
        return Clock == DaggerfallSkyRules.RecommendedClock && ZoneWeather == 0
            ? DaggerfallSkyState.Recommended(climate)
            : new DaggerfallSkyState(Clock, climate, ZoneWeather, 0, DaggerfallSkyView.Full, DaggerfallRandom.InitialState)
            {
                Provenance = "the wilderness's stated arrival scenario"
            };
    }

    /// <summary>A one-line description for the Inspection panel.</summary>
    /// <returns>The description.</returns>
    public string Describe()
    {
        var departure = DepartureClimate is { } climate
            ? string.Create(CultureInfo.InvariantCulture, $"from a pixel of climate {climate}")
            : "from a pixel of the same climate";
        return string.Create(CultureInfo.InvariantCulture,
            $"a fast travel to map pixel ({ArrivalColumn}, {ArrivalRow}) {departure} in a fresh process, after the location pass and the city stamp, before any streaming; clock {Clock:N0} ({DaggerfallGameTime.FromMinutes(Clock)}), zone weather {ZoneWeather} ({Provenance})");
    }
}
