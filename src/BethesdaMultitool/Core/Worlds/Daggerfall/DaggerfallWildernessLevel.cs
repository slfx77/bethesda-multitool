using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>One city block of a wilderness: the exterior slot, its objects-only model key and its transform.</summary>
/// <param name="Block">The exterior slot, resolved.</param>
/// <param name="ModelKey">The objects-only block model's key (<see cref="DaggerfallWorldIds.BlockObjectsModel" />).</param>
/// <param name="Transform">The block document's transform in the wilderness frame.</param>
/// <param name="GroundUnits">The height the block stands at, in block units up.</param>
/// <param name="OnPlateau">Whether that height is the plateau's level (else approximation A13).</param>
internal sealed record DaggerfallWildernessCityBlock(
    DaggerfallExteriorBlock Block,
    string ModelKey,
    Matrix4x4 Transform,
    int GroundUnits,
    bool OnPlateau);

/// <summary>Where a wilderness's scene opens: the engine position, the feet's height and how it was chosen.</summary>
/// <param name="X">The engine X.</param>
/// <param name="Z">The engine Z.</param>
/// <param name="Feet">The terrain's height there (FALL.EXE's height query, block units up).</param>
/// <param name="Rule">How the position was chosen.</param>
internal readonly record struct DaggerfallWildernessStart(int X, int Z, int Feet, string Rule)
{
    /// <summary>The eye's height above the feet, in block units: the exteriors' 64 (the World tab's 1.6 m, Assumed).</summary>
    public const int EyeHeight = (int)DaggerfallExteriorSceneBuilder.EyeHeight;

    /// <summary>A one-line description for the Inspection panel.</summary>
    /// <returns>The description.</returns>
    public string Describe()
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"{Rule}: engine ({X}, {Z}), the feet at height {Feet} (FALL.EXE's height query, sub_14B45B), the eye {EyeHeight} block units above, facing north (a presentation choice, not read from FALL.EXE)");
    }
}

/// <summary>
///     One loaded Daggerfall wilderness, the input of both of its views: the location, the scenario it shows, the climate set
///     its ground and nature draw from, and the terrain FALL.EXE leaves resident after the arrival
///     (<see cref="DaggerfallTerrainArrival" />), in the frame both views share (<see cref="DaggerfallWildernessFrame" />).
/// </summary>
/// <remarks>
///     The level keeps, for the world source that loaded it, the ground document and the scenery chunks it built the first
///     time a view asked (<see cref="Ground" />, <see cref="Scenery" />): the source sets them under its gate, so one sprite
///     decode serves all sixteen chunks; a level evicted from the source's cache takes them with it, and a later request
///     rebuilds the level from its model key (review WR-06).
/// </remarks>
internal sealed class DaggerfallWildernessLevel
{
    private DaggerfallWildernessLevel(DaggerfallWorldDocument document, DaggerfallRegion region,
        DaggerfallLocation location, DaggerfallExteriorLevel? exterior, DaggerfallWildernessScenario scenario,
        DaggerfallRmbClimate climate, string climateSource, DaggerfallTerrainArrivalResult arrival,
        DaggerfallWoodsFile woods, int natureRecord, byte storedDensity)
    {
        Document = document;
        Region = region;
        Location = location;
        Exterior = exterior;
        Scenario = scenario;
        Climate = climate;
        ClimateSource = climateSource;
        Arrival = arrival;
        Woods = woods;
        NatureRecord = natureRecord;
        StoredDensity = storedDensity;
        (X0, Ztop0) = DaggerfallWildernessUnits.BlockOrigin(scenario.ArrivalColumn, scenario.ArrivalRow);
        CityBlocks = BuildCityBlocks();
        Start = BuildStart();
    }

    /// <summary>The wilderness document.</summary>
    public DaggerfallWorldDocument Document { get; }

    /// <summary>The location's region (its MAPTABLE is the region table the arrival's location pass searched).</summary>
    public DaggerfallRegion Region { get; }

    /// <summary>The arrival location.</summary>
    public DaggerfallLocation Location { get; }

    /// <summary>The location's exterior (its city blocks), or null when the catalog holds no exterior document for it.</summary>
    public DaggerfallExteriorLevel? Exterior { get; }

    /// <summary>The arrival scenario.</summary>
    public DaggerfallWildernessScenario Scenario { get; }

    /// <summary>The climate set at the scenario's moment (<see cref="DaggerfallRmbClimate.AtMoment" />).</summary>
    public DaggerfallRmbClimate Climate { get; }

    /// <summary>Where <see cref="Climate" /> came from.</summary>
    public string ClimateSource { get; }

    /// <summary>The resident terrain after the arrival.</summary>
    public DaggerfallTerrainArrivalResult Arrival { get; }

    /// <summary>WOODS.WLD, whose records the four pixels were built from.</summary>
    public DaggerfallWoodsFile Woods { get; }

    /// <summary>The REGFLAT.BIN record whose nature table the location pass used (the departure's climate index).</summary>
    public int NatureRecord { get; }

    /// <summary>That record's density byte as stored, before sub_88A68's clamp to 50.</summary>
    public byte StoredDensity { get; }

    /// <summary>The block's north-west corner X0 in engine units.</summary>
    public long X0 { get; }

    /// <summary>The block's north-west corner Ztop0 in engine units.</summary>
    public long Ztop0 { get; }

    /// <summary>The resident maps.</summary>
    public DaggerfallTerrainMaps Maps => Arrival.Maps;

    /// <summary>The arrival slot's plateau, or null when the region table held no location at the arrival pixel.</summary>
    public DaggerfallTerrainPlateau? Plateau => Arrival.ArrivalPlateau;

    /// <summary>The arrival location's resolved city blocks, in slot order.</summary>
    public IReadOnlyList<DaggerfallWildernessCityBlock> CityBlocks { get; }

    /// <summary>Where the scene opens.</summary>
    public DaggerfallWildernessStart Start { get; }

    /// <summary>The ground document, once the world source built it (set under its gate).</summary>
    internal DaggerfallWildernessGroundResult? Ground { get; set; }

    /// <summary>The scenery chunks, once the world source built them (set under its gate).</summary>
    internal DaggerfallWildernessSceneryResult? Scenery { get; set; }

    /// <summary>
    ///     Builds a location's wilderness (see the type remarks): the arrival at the location's pixel with the location's
    ///     region table (Read: the travel code loads the target's region before the pass, review WR-01), the nature table
    ///     of the departure climate (the arrival's own under S0), and the location's resolved exterior blocks as the stamps.
    /// </summary>
    /// <param name="document">The wilderness document.</param>
    /// <param name="region">The location's region.</param>
    /// <param name="location">The location.</param>
    /// <param name="exterior">The location's exterior, or null.</param>
    /// <param name="scenario">The scenario.</param>
    /// <param name="climate">The climate set at the scenario's moment.</param>
    /// <param name="climateSource">Where the climate came from.</param>
    /// <param name="woods">WOODS.WLD.</param>
    /// <param name="regFlat">REGFLAT.BIN.</param>
    /// <param name="cancellationToken">Cancels the build.</param>
    /// <returns>The level.</returns>
    /// <exception cref="ArgumentException">
    ///     WOODS.WLD declares a size other than retail's 1,000 x 500 (the 1996 demos' 28 x 25): the terrain build is
    ///     FALL.EXE 1.07's over the retail map and is not modeled at another size (the world source lists such an
    ///     install's wildernesses with that reason and never asks).
    /// </exception>
    public static DaggerfallWildernessLevel Load(DaggerfallWorldDocument document, DaggerfallRegion region,
        DaggerfallLocation location, DaggerfallExteriorLevel? exterior, DaggerfallWildernessScenario scenario,
        DaggerfallRmbClimate climate, string climateSource, DaggerfallWoodsFile woods, DaggerfallRegFlatFile regFlat,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(region);
        ArgumentNullException.ThrowIfNull(location);
        ArgumentNullException.ThrowIfNull(scenario);
        ArgumentNullException.ThrowIfNull(climate);
        ArgumentNullException.ThrowIfNull(climateSource);
        ArgumentNullException.ThrowIfNull(woods);
        ArgumentNullException.ThrowIfNull(regFlat);
        if (!woods.Dimensions.IsRetail)
        {
            throw new ArgumentException(
                "The wilderness is FALL.EXE 1.07's terrain build over the 1,000 x 500 WOODS.WLD; '" + woods.Name +
                "' declares " + woods.Dimensions.ToString() + ", which is not modeled.", nameof(woods));
        }

        var natureRecord = DaggerfallTextureVariants.ClimateIndex(scenario.DepartureClimate ?? climate.Climate);
        var stamps = new List<DaggerfallTerrainStamp>();
        if (exterior is not null)
        {
            foreach (var block in exterior.Blocks)
            {
                if (block.Block is not { } parsed)
                {
                    continue;
                }

                var (x0, z0) = exterior.Layout.BlockOrigin(block.Slot.Column, block.Slot.Row);
                stamps.Add(new DaggerfallTerrainStamp(x0, z0, parsed.Block.GroundTiles, parsed.Block.GroundScenery));
            }
        }

        var inputs = new DaggerfallTerrainArrivalInputs(woods, scenario.ArrivalColumn, scenario.ArrivalRow,
            region.Locations, regFlat.NatureTable(natureRecord), stamps);
        var arrival = DaggerfallTerrainArrival.Run(inputs, cancellationToken);
        return new DaggerfallWildernessLevel(document, region, location, exterior, scenario, climate, climateSource,
            arrival, woods, natureRecord, regFlat.StoredDensity(natureRecord));
    }

    /// <summary>The engine height of the terrain at an engine position (FALL.EXE's height query, block units up).</summary>
    /// <param name="x">The engine X.</param>
    /// <param name="z">The engine Z.</param>
    /// <returns>The height.</returns>
    public int HeightAt(long x, long z)
    {
        return DaggerfallTerrainQuery.Height(Maps, (int)x, (int)z);
    }

    /// <summary>
    ///     The arrival location's resolved blocks, each at the plateau's level (A4: FALL.EXE evaluates its height query at a
    ///     misc model's or flat's own position and at a sub-block's slot, and every such point of every retail location lies
    ///     on a quad whose four corners are plateau vertices, 1,272,720 of 1,272,720, so the query returns the level there;
    ///     review WR-08, package receipt p01), or, without a plateau (no retail location: every one is found at its own
    ///     pixel), at the terrain's height under the block's center (approximation A13).
    /// </summary>
    private IReadOnlyList<DaggerfallWildernessCityBlock> BuildCityBlocks()
    {
        if (Exterior is not { } exterior)
        {
            return [];
        }

        var plateau = Plateau is { IsFlattened: true } flattened ? flattened : null;
        var blocks = new List<DaggerfallWildernessCityBlock>();
        foreach (var block in exterior.Blocks.Where(static candidate => candidate.IsResolved))
        {
            var slot = block.Slot;
            int ground;
            if (plateau is not null)
            {
                ground = plateau.LevelUnits;
            }
            else
            {
                var (blockX, blockZ) = exterior.Layout.BlockOrigin(slot.Column, slot.Row);
                var half = DaggerfallExteriorLayout.BlockSide / 2;
                ground = HeightAt(blockX + half, blockZ - half);
            }

            blocks.Add(new DaggerfallWildernessCityBlock(block,
                DaggerfallWorldIds.BlockObjectsModel(slot.EntryName!, Climate),
                DaggerfallWildernessUnits.CityBlockTransform(exterior.Layout, slot.Column, slot.Row, ground, X0, Ztop0),
                ground, plateau is not null));
        }

        return blocks.AsReadOnly();
    }

    /// <summary>
    ///     Where the scene opens: for a location with an exterior, the exterior scene's start (the open automap pixel nearest
    ///     the grid's center) at its engine position, else the arrival pixel's center; the feet on FALL.EXE's height query
    ///     there (as the travel code sets the player's Y from sub_14B45B, 0x87867..0x8788D).
    /// </summary>
    private DaggerfallWildernessStart BuildStart()
    {
        int x, z;
        string rule;
        if (Exterior is { } exterior && exterior.Layout.Slots.Count > 0)
        {
            var start = DaggerfallExteriorSceneBuilder.Start(exterior);
            var (engineX, engineZ) = DaggerfallExteriorFrame.EnginePosition(exterior.Layout, start.Position);
            x = (int)Math.Floor(engineX);
            z = (int)Math.Floor(engineZ);
            rule = "the exterior scene's start (" + start.Describe() + ")";
        }
        else
        {
            x = Scenario.ArrivalColumn * DaggerfallTerrainTables.PixelUnits + DaggerfallTerrainTables.PixelUnits / 2;
            z = (DaggerfallWoodsFile.RetailHeight - Scenario.ArrivalRow) * DaggerfallTerrainTables.PixelUnits -
                DaggerfallTerrainTables.PixelUnits / 2;
            rule = "the arrival pixel's center (the location has no exterior block)";
        }

        return new DaggerfallWildernessStart(x, z, DaggerfallTerrainQuery.Height(Maps, x, z), rule);
    }

    /// <summary>The map point of an engine position in the wilderness frame (<see cref="DaggerfallWildernessFrame.Point" />).</summary>
    /// <param name="x">The engine X.</param>
    /// <param name="z">The engine Z.</param>
    /// <returns>The map point.</returns>
    public MapPoint MapPointOf(double x, double z)
    {
        return DaggerfallWildernessFrame.Point(x, z, X0, Ztop0);
    }

    /// <summary>The resident pixel of a slot: its column and row.</summary>
    /// <param name="slot">The slot, 0 to 3.</param>
    /// <returns>(column, row).</returns>
    public (int Column, int Row) PixelOf(int slot)
    {
        var pixel = Maps.Resident[slot];
        return (pixel % DaggerfallWoodsFile.RetailWidth, pixel / DaggerfallWoodsFile.RetailWidth);
    }

    /// <summary>The name the level's documents carry: the location's name and "(wilderness)".</summary>
    public string Name => Location.Name + " (wilderness)";
}
