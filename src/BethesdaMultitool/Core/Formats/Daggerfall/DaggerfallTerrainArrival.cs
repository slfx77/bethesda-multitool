namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>One RMB block the arrival stamps: its placement origin and its ground grids.</summary>
/// <param name="X0">The block's X0, the location's X + 4,096 column.</param>
/// <param name="Z0">The block's Z0, the location's Z + 4,096 (row + 1).</param>
/// <param name="Tiles">The block's 256 ground tiles.</param>
/// <param name="Scenery">The block's 256 scenery bytes.</param>
internal sealed record DaggerfallTerrainStamp(
    long X0,
    long Z0,
    IReadOnlyList<DaggerfallRmbGroundTile> Tiles,
    IReadOnlyList<DaggerfallRmbGroundScenery> Scenery);

/// <summary>The inputs of one arrival (<see cref="DaggerfallTerrainArrival.Run" />).</summary>
/// <param name="Woods">WOODS.WLD.</param>
/// <param name="ArrivalColumn">The arrival pixel's column (the location's MAPTABLE pixel).</param>
/// <param name="ArrivalRow">The arrival pixel's row, row 0 north.</param>
/// <param name="RegionTable">
///     The MAPTABLE in memory during the location pass: the travel target's region, which the travel code loads before
///     the pass (Read, review WR-01).
/// </param>
/// <param name="NatureTable">The 129-byte nature table sub_88A68 last copied (the departure climate's).</param>
/// <param name="Stamps">The arrival location's RMB blocks, in load_city_blocks' order.</param>
internal sealed record DaggerfallTerrainArrivalInputs(
    DaggerfallWoodsFile Woods,
    int ArrivalColumn,
    int ArrivalRow,
    IReadOnlyList<DaggerfallLocation> RegionTable,
    ReadOnlyMemory<byte> NatureTable,
    IReadOnlyList<DaggerfallTerrainStamp> Stamps);

/// <summary>The terrain an arrival leaves resident, and how it got there.</summary>
/// <param name="Maps">The resident memory after the stamps.</param>
/// <param name="Order">The full reload's build order and last record.</param>
/// <param name="Passes">The location pass, one entry per slot visited.</param>
/// <param name="StampCounts">What each stamp wrote, in stamp order.</param>
/// <param name="LoadDraws">The generator's draws during the full reload.</param>
/// <param name="PassDraws">The generator's draws during the location pass.</param>
/// <param name="FinalState">The generator's state after the pass.</param>
internal sealed record DaggerfallTerrainArrivalResult(
    DaggerfallTerrainMaps Maps,
    DaggerfallTerrainBuildOrder Order,
    IReadOnlyList<DaggerfallTerrainSlotPass> Passes,
    IReadOnlyList<DaggerfallTerrainStampCount> StampCounts,
    long LoadDraws,
    long PassDraws,
    uint FinalState)
{
    /// <summary>The cells the stamps wrote: tile bytes, scenery bytes and cleared scenery bytes together.</summary>
    public int StampedCells => StampCounts.Sum(static count => count.Tiles + count.Scenery + count.Cleared);

    /// <summary>The arrival slot's plateau, or null when the region table holds no location at the arrival pixel.</summary>
    public DaggerfallTerrainPlateau? ArrivalPlateau =>
        Passes.FirstOrDefault(pass => pass.Slot == Order.Order[0].Slot)?.Plateau;

    /// <summary>Whether any slot's search read one entry past the region table (approximation A12).</summary>
    public bool AnySearchReadPastEnd => Passes.Any(static pass => pass.SearchReadPastEnd);
}

/// <summary>
///     The terrain a fast travel to a location leaves resident, as FALL.EXE builds it (scenario S0, owner decision O-W2:
///     a fresh process, a fast travel from a pixel of the same climate, the state after the travel's location pass and
///     city stamp and before any streaming; docs/formats/daggerfall-fall-exe-wilderness-20261027.md section 8).
/// </summary>
/// <remarks>
///     The travel code (0x87750..0x877DF) loads the target region's MAPTABLE and sets the player's X and Z from the
///     target's entry; then sub_C2FF5 (the full reload at that pixel), the 16-byte memsets of the slot flags and the marks
///     (0x1A94B0, 0x1A94A0), and sub_866B4: sub_88732 first (0x866D2, flatten and scenery with the nature table sub_88A68
///     last copied, the departure's), then the region and climate lookups and sub_88A68 (the arrival's sets), then the
///     city load through sub_88551 per block (sub_86560's "inside the location" test was not read; Assumed true for an
///     arrival at a location). This function runs exactly that on plain inputs: the reload, the marks zeroed, the pass
///     (window = the last record's set), the stamps (player pixel = the arrival pixel). Assumed (approximation A1): fresh
///     memory (heights 0xFF Read, the rest 0), a departure of the same climate.
/// </remarks>
internal static class DaggerfallTerrainArrival
{
    /// <summary>The rule.</summary>
    public const string RuleId = "bmt.daggerfall.wilderness-arrival/1";

    /// <summary>The scenario every wilderness document shows (owner decision O-W2).</summary>
    public const string ScenarioS0 =
        "S0: a fresh process, a fast travel to the location from a pixel of the same climate, the state after the travel's " +
        "location pass and city stamp and before any streaming (owner decision O-W2, 2026-10-27)";

    /// <summary>The evidence of <see cref="RuleId" />.</summary>
    public const string Evidence =
        "read from FALL.EXE 1.07 (surface-15, RE-31; the travel-target load read by the design review, WR-01 and WR-12, " +
        "not independently verified): the travel code loads the target region's " +
        "MAPTABLE (0x87750..0x87766 compares [0x196268] with the target region and calls sub_1FF3F, which stores it at " +
        "0x1FF52 and reaches sub_1DD39 through sub_1DF7F at 0x1FF84), sets the player's X and Z from the target's entry " +
        "(0x8779C..0x877DF), calls sub_C2FF5, zeroes the slot flags and marks, and calls sub_866B4, whose sub_88732 (0x866D2) " +
        "runs before the POLITIC lookup sub_1FF92 (0x86715) and sub_88A68, then the city load stamps each block with " +
        "sub_88551; after it the travel code copies [0x195AC4]'s X and Z into the player (0x87828..0x87847, the object's " +
        "content not established) and sets the player's Y from sub_14B45B there (0x87867..0x8788D)";

    /// <summary>Runs one arrival (see the type remarks).</summary>
    /// <param name="inputs">The inputs.</param>
    /// <param name="cancellationToken">Cancels between pixels and passes.</param>
    /// <returns>The resident terrain.</returns>
    public static DaggerfallTerrainArrivalResult Run(DaggerfallTerrainArrivalInputs inputs,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        if (inputs.NatureTable.Length < DaggerfallTerrainBuilder.NatureTableLength)
        {
            throw new ArgumentException("A nature table holds 129 bytes.", nameof(inputs));
        }

        var maps = DaggerfallTerrainMaps.Fresh();
        var random = new DaggerfallTerrainRandom(1);
        var order = DaggerfallTerrainBuilder.FullReload(maps, inputs.Woods, inputs.ArrivalColumn, inputs.ArrivalRow,
            random, cancellationToken);
        var loadDraws = random.Calls;
        Array.Clear(maps.Marks);
        cancellationToken.ThrowIfCancellationRequested();
        var window = inputs.Woods.ThresholdSet(order.Last.ThresholdSetIndex);
        var passes = DaggerfallTerrainLocations.LocationPass(maps, inputs.RegionTable, inputs.NatureTable.Span, window,
            random);
        var passDraws = random.Calls - loadDraws;
        var playerPixel = DaggerfallWoodsFile.PixelIndex(inputs.ArrivalColumn, inputs.ArrivalRow);
        var counts = new List<DaggerfallTerrainStampCount>(inputs.Stamps.Count);
        foreach (var stamp in inputs.Stamps)
        {
            cancellationToken.ThrowIfCancellationRequested();
            counts.Add(DaggerfallTerrainLocations.StampBlock(maps, playerPixel, stamp.X0, stamp.Z0, stamp.Tiles,
                stamp.Scenery));
        }

        return new DaggerfallTerrainArrivalResult(maps, order, passes, counts, loadDraws, passDraws, random.State);
    }
}
