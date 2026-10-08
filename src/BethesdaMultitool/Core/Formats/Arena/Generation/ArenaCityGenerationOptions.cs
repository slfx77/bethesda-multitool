namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     Game state a city's generation depends on beyond the location itself. The defaults are a
///     freshly started game in clear weather, the state the generation vectors were measured in.
/// </summary>
internal sealed record ArenaCityGenerationOptions
{
    /// <summary>The defaults.</summary>
    public static ArenaCityGenerationOptions Default { get; } = new();

    /// <summary>
    ///     The region weather byte at DGROUP:0A5A for the location's quadrant (0-7; 0 clear). It picks
    ///     the weather byte (<see cref="ArenaWeather.InfWeatherByte" />), hence the city and
    ///     wilderness .INF, and enables the snow pass of 1194:05A9.
    /// </summary>
    public int RegionWeather { get; init; } = ArenaWeather.Clear;

    /// <summary>
    ///     The five flats the snow pass removes: ITEM[17..20] and ITEM[29] of the .INF loaded BEFORE
    ///     the city (<see cref="ArenaInfMenuTables.SnowRemovableFlats" /> of that .INF). Empty removes
    ///     nothing, as does any weather but snow.
    /// </summary>
    public IReadOnlyList<byte> SnowRemovableFlats { get; init; } = [];

    /// <summary>
    ///     For the Imperial City's building pass: the plan cells still at 1 from the previous
    ///     location's plan (1194:3EC3 replays a 6x6 plan over the array as it was left). Empty, a
    ///     fresh game, reproduces the measured counts.
    /// </summary>
    public IReadOnlyList<int> ImperialPlanCells { get; init; } = [];

    /// <summary>The EMS page frame segment the game adds to FLOR words in memory (DGROUP:9030; 0xE000 under DOSBox).</summary>
    public ushort FrameSegment { get; init; } = ArenaMemoryPlanes.DefaultFrameSegment;
}
