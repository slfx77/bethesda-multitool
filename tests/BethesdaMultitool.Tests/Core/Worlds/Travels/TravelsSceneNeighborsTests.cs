using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using BethesdaMultitool.Core.Worlds.Travels;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The maps a Stormhold or Dawnstar scene shows beyond a map's passages (<see cref="TravelsSceneNeighbors" />,
///     TRAVELS-3D D6): which edges, where each stands by the game's step, the open-edge model keys and the Inspection
///     texts, over the two-arm graph (<see cref="TravelsWorldTestData.TwoArmRows" />) and hand-written grids.
/// </summary>
/// <remarks>
///     <para>
///         <b>The hand grids</b> (<see cref="Grids" />): 37 grids in id order, the hub 19 x 19 and the others 35 x 35,
///         all rock but the hub's (9, 0), (18, 9) and (9, 18); map 2's (5, 0), (17, 0), (17, 34) and (34, 20); map 3's
///         (17, 34); map 20's (0, 17); map 21's (0, 20). Map 2's (5, 0) faces map 3's (5, 34), which is rock: an open
///         border cell without a passage, met before (17, 0) on the north edge, so an edge test that stopped at the
///         first open border cell loses map 2's north record. The layout is asymmetric (map 2 in slot (0, -1), map 20
///         in (1, 0), map 21 in (1, -1)), so a transposed or mirrored placement lands elsewhere.
///     </para>
///     <para>
///         <b>Expected places</b>, worked by hand from the step rule (S5 2.1: the crossed coordinate becomes 0
///         or the last, the cross coordinate moves by (size beyond - size) / 2 when the hub is one of the two) and
///         the layout's origins (map 2 (0, -35), map 3 (0, -70), map 20 (35, 0), map 21 (35, -35), the hub
///         (8, 8)): from map 2, map 3 north at (0 - 0, -35 - 35) = (0, -70), map 21 east at (0 + 35, -35 - 0) =
///         (35, -35), the hub south at (0 - (-8), -35 + 35) = (8, 0); from the hub, map 2 north at
///         (8 - 8, 8 - 35) = (0, -27), map 20 east at (8 + 19, 8 - 8) = (27, 0); from map 20, the hub west at
///         (35 - 19, 0 - (-8)) = (16, 8).
///     </para>
/// </remarks>
public sealed class TravelsSceneNeighborsTests
{
    private const string MapTwoText =
        "map 3 beyond the north edge; map 1 beyond the south edge, 8 cells north of its place on the layout map, " +
        "where the game's step enters it. The walk crosses into a map beyond whose edge leads back to this one, and " +
        "stops at that map's other edges.";

    private const string HubText =
        "map 2 beyond the north edge, 8 cells south of its place on the layout map, where the game's step enters " +
        "it; map 20 beyond the east edge, 8 cells west of its place on the layout map, where the game's step enters " +
        "it. The walk stops at this map's edge: where the game's step puts them, maps 2 and 20 cover the same 8 x 8 " +
        "cells at its north-east corner (the game's own view from this map reads the east or west map there), so " +
        "no walk could agree with both.";

    private const string OppositeHubText =
        "map 2 beyond the north edge, 8 cells south of its place on the layout map, where the game's step enters " +
        "it; map 9 beyond the south edge, 8 cells north of its place on the layout map, where the game's step " +
        "enters it. The walk stops at this map's edge.";

    private static readonly (int X, int Y)[] HubCells = [(9, 0), (18, 9), (9, 18)];

    private static readonly (int X, int Y)[] MapTwoCells = [(5, 0), (17, 0), (17, 34), (34, 20)];

    private static readonly (int X, int Y)[] MapTwoWithoutEast = [(5, 0), (17, 0), (17, 34)];

    private static readonly (int X, int Y)[] MapThreeCells = [(17, 34)];

    private static readonly (int X, int Y)[] MapTwentyCells = [(0, 17)];

    private static readonly (int X, int Y)[] MapTwentyOneCells = [(0, 20)];

    private static readonly (int X, int Y)[] NorthFacingRockOnly = [(5, 0)];

    private static readonly (int X, int Y)[] NoCells = [];

    private static readonly string[] RefusedKeys =
    [
        "travels/dungeon/2/open/0/0",
        "travels/dungeon/2/open/16/0",
        "travels/dungeon/2/open/05/0",
        "travels/dungeon/2/open/+5/0",
        "travels/dungeon/2/open/5",
        "travels/dungeon/2/open/5/0/0",
        "travels/dungeon/02/open/5/0",
        "travels/dungeon/2"
    ];

    private static readonly TravelsSceneNeighbor[] MapTwoNeighbors =
    [
        new(TravelsEdge.North, 3, 35, 0, -70, 0, -70, 0, true),
        new(TravelsEdge.East, 21, 35, 35, -35, 35, -35, 0, true),
        new(TravelsEdge.South, 1, 19, 8, 0, 8, 8, -8, true)
    ];

    private static readonly string[] MapTwoKeys =
        ["travels/dungeon/3/open/4/4", "travels/dungeon/21/open/8/8", "travels/dungeon/1/open/1/1"];

    private static readonly TravelsSceneNeighbor[] MapTwoWithoutEastNeighbors =
    [
        new(TravelsEdge.North, 3, 35, 0, -70, 0, -70, 0, true),
        new(TravelsEdge.South, 1, 19, 8, 0, 8, 8, -8, true)
    ];

    private static readonly TravelsSceneNeighbor[] HubNeighbors =
    [
        new(TravelsEdge.North, 2, 35, 0, -27, 0, -35, 8, true),
        new(TravelsEdge.East, 20, 35, 27, 0, 35, 0, 8, true)
    ];

    private static readonly TravelsSceneNeighbor[] MapTwentyNeighbors =
    [
        new(TravelsEdge.West, 1, 19, 16, 8, 8, 8, -8, true)
    ];

    // A hub with neighbors on opposite edges only (no corner shared): map 2 north as above, a map 9 south at
    // (8 - 8, 8 + 19) = (0, 27) against a layout place (0, 35).
    private static readonly TravelsSceneNeighbor[] OppositeHubNeighbors =
    [
        new(TravelsEdge.North, 2, 35, 0, -27, 0, -35, 8, true),
        new(TravelsEdge.South, 9, 35, 0, 27, 0, 35, 8, true)
    ];

    // The longest text the code can give: four neighbors with two-digit ids, both offsets of ten digits, and the
    // four corners of a hub at (8, 8) shared.
    private static readonly TravelsSceneNeighbor[] WorstNeighbors =
    [
        new(TravelsEdge.North, 37, 35, 0, -27, int.MinValue, int.MaxValue, 8, true),
        new(TravelsEdge.East, 36, 35, 27, 0, int.MinValue, int.MaxValue, 8, true),
        new(TravelsEdge.South, 35, 35, 0, 27, int.MinValue, int.MaxValue, 8, true),
        new(TravelsEdge.West, 34, 35, -27, 0, int.MinValue, int.MaxValue, 8, true)
    ];

    /// <summary>
    ///     The keys: map 2 without its north and south closing faces is <c>travels/dungeon/2/open/5/0</c>, which parses
    ///     back to 2 and (north and south, none); the hub with its north closing faces and gates opened is
    ///     <c>travels/dungeon/1/open/1/1</c>. Refused (false, with 0 and null): both masks 0, a mask of 16, "05", "+5",
    ///     one mask, three masks, the map id "02" and the plain key. The plain key parses as map 2; the open key is no
    ///     plain key; a key without openings is refused by <see cref="TravelsWorldIds.OpenMap" />. Control that must
    ///     fail: a parser without the round trip through <see cref="TravelsWorldIds.OpenMap" /> accepts "05" and "02".
    /// </summary>
    [Fact]
    public void Keys_NameTheMapAndItsOpenedEdges()
    {
        var northSouth = new TravelsSceneOpenings(TravelsSceneEdges.North | TravelsSceneEdges.South,
            TravelsSceneEdges.None);
        Assert.Equal("travels/dungeon/2/open/5/0", TravelsWorldIds.OpenMap(2, northSouth));
        Assert.True(TravelsWorldIds.TryParseOpenMap("travels/dungeon/2/open/5/0", out var mapId, out var parsed));
        Assert.Equal(2, mapId);
        Assert.Equal(northSouth, parsed);
        Assert.Equal("travels/dungeon/1/open/1/1",
            TravelsWorldIds.OpenMap(1, new TravelsSceneOpenings(TravelsSceneEdges.North, TravelsSceneEdges.North)));

        foreach (var key in RefusedKeys)
        {
            Assert.False(TravelsWorldIds.TryParseOpenMap(key, out var refusedId, out var refused), key);
            Assert.Equal(0, refusedId);
            Assert.Null(refused);
        }

        Assert.True(TravelsWorldIds.TryParseMap("travels/dungeon/2", out var plain));
        Assert.Equal(2, plain);
        Assert.False(TravelsWorldIds.TryParseMap("travels/dungeon/2/open/5/0", out _));
        Assert.Throws<ArgumentException>(() => TravelsWorldIds.OpenMap(2, TravelsSceneOpenings.None));
    }

    /// <summary>
    ///     Map 2 (Stormhold) gives exactly, in order, map 3 north at (0, -70), map 21 east at (35, -35) and the hub
    ///     south at (8, 0) with its layout place (8, 8) and shift -8, all reciprocal (records compared whole); the
    ///     keys <c>travels/dungeon/3/open/4/4</c>, <c>travels/dungeon/21/open/8/8</c>,
    ///     <c>travels/dungeon/1/open/1/1</c>; the shown map's openings north, east and south (7), no gate. East
    ///     worked: (34, 20) is open, one past
    ///     (35, 20) reads map 21's (0, 20), open; map 21's west byte is 2. Controls that must fail: the shift with the
    ///     wrong sign places the hub at (-8, 0); a transposed placement of map 3 would be (-70, 0), which the whole
    ///     record refuses; an edge test that stops at the first open border cell finds no passage on a north edge
    ///     whose open cells are (5, 0) and (17, 0), while (5, 0) alone holds none.
    /// </summary>
    [Fact]
    public void Find_MapTwo_TakesEachPassageByTheStepRule()
    {
        var (layout, sampler, grids) = World(BethesdaGame.Stormhold, MapTwoCells, TravelsWorldTestData.TwoArmRows());
        var map = Placed(layout, 2);

        var found = TravelsSceneNeighbors.Find(map, grids[1], layout, (x, y) => sampler.Sample(2, x, y));

        Assert.Equal(MapTwoNeighbors, found);
        Assert.Equal(MapTwoKeys, found.Select(static neighbor => neighbor.ModelKey));
        Assert.Equal(new TravelsSceneOpenings((TravelsSceneEdges)7, TravelsSceneEdges.None),
            TravelsSceneNeighbors.ShownOpenings(found));
        Assert.Equal((-8, 0), TravelsSceneNeighbors.Place(map, TravelsEdge.South, 19, 8));
        var (_, onlyFiveSampler, onlyFive) =
            World(BethesdaGame.Stormhold, NorthFacingRockOnly, TravelsWorldTestData.TwoArmRows());
        Assert.False(TravelsSceneNeighbors.HasPassage(onlyFive[1], TravelsEdge.North,
            (x, y) => onlyFiveSampler.Sample(2, x, y)));
        Assert.True(TravelsSceneNeighbors.HasPassage(grids[1], TravelsEdge.North, (x, y) => sampler.Sample(2, x, y)));
    }

    /// <summary>
    ///     The hub (Stormhold) gives exactly map 2 north at (0, -27), 8 south of its layout place (0, -35), and map
    ///     20 east at (27, 0), 8 west of (35, 0), both with shift +8; its open (9, 18) gives nothing (its south byte
    ///     is -1, a missing neighbor); the hub's openings are north and east (3). North worked: (9, 0) is open, one
    ///     past (9, -1) reads map 2's (9 + 8, 34) = (17, 34), open. By the two records the maps cover the same
    ///     columns 27 to 34 and rows 0 to 7. Control that must fail: the layout's place of map 2 (0, -35) is not the
    ///     step's.
    /// </summary>
    [Fact]
    public void Find_TheHub_ShiftsItsNeighborsByEight()
    {
        var (layout, sampler, grids) = World(BethesdaGame.Stormhold, MapTwoCells, TravelsWorldTestData.TwoArmRows());
        var hub = Placed(layout, 1);

        var found = TravelsSceneNeighbors.Find(hub, grids[0], layout, (x, y) => sampler.Sample(1, x, y));

        Assert.Equal(HubNeighbors, found);
        Assert.Equal(new TravelsSceneOpenings((TravelsSceneEdges)3, TravelsSceneEdges.None),
            TravelsSceneNeighbors.ShownOpenings(found));
        var (north, east) = (found[0], found[1]);
        Assert.Equal((27, 34), (Math.Max(north.OriginX, east.OriginX),
            Math.Min(north.OriginX + north.Size, east.OriginX + east.Size) - 1));
        Assert.Equal((0, 7), (Math.Max(north.OriginY, east.OriginY),
            Math.Min(north.OriginY + north.Size, east.OriginY + east.Size) - 1));
        Assert.NotEqual((north.LayoutOriginX, north.LayoutOriginY), (north.OriginX, north.OriginY));
    }

    /// <summary>
    ///     Dawnstar's sampler gives the same records for map 2 and the hub: at distance 1 both games read the cell the
    ///     step enters (S5 2.2), Dawnstar's north and west branches giving H_N - 1 and W_N - 1 there (S5 1.2), and no
    ///     cell one past an edge is a gate (a gate is two past).
    /// </summary>
    [Fact]
    public void Find_Dawnstar_PlacesAsStormhold()
    {
        var (layout, sampler, grids) = World(BethesdaGame.Dawnstar, MapTwoCells, TravelsWorldTestData.TwoArmRows());

        Assert.Equal(MapTwoNeighbors,
            TravelsSceneNeighbors.Find(Placed(layout, 2), grids[1], layout, (x, y) => sampler.Sample(2, x, y)));
        Assert.Equal(HubNeighbors,
            TravelsSceneNeighbors.Find(Placed(layout, 1), grids[0], layout, (x, y) => sampler.Sample(1, x, y)));
    }

    /// <summary>
    ///     With map 21's west byte -1 (its row [22, -1, 20, -1, 1, 3]; the layout still places map 21 in slot (1, -1)
    ///     through map 20's north link and map 2's east link), map 2's east record is not reciprocal: no openings, the
    ///     plain key <c>travels/dungeon/21</c>; the shown map's openings stay north, east and south (7). Control that
    ///     must fail: the two-arm rows make the same record reciprocal (the previous test).
    /// </summary>
    [Fact]
    public void Find_ANonReciprocalNeighbor_KeepsItsOwnFaces()
    {
        var rows = TravelsWorldTestData.TwoArmRows();
        rows[20] = [22, -1, 20, -1, 1, 3];
        var (layout, sampler, grids) = World(BethesdaGame.Stormhold, MapTwoCells, rows);
        Assert.True(layout.IsPlaced);

        var found = TravelsSceneNeighbors.Find(Placed(layout, 2), grids[1], layout,
            (x, y) => sampler.Sample(2, x, y));

        Assert.Equal(3, found.Count);
        var east = found[1];
        Assert.Equal(new TravelsSceneNeighbor(TravelsEdge.East, 21, 35, 35, -35, 35, -35, 0, false), east);
        Assert.True(east.Openings.IsNone);
        Assert.Equal("travels/dungeon/21", east.ModelKey);
        Assert.Equal(new TravelsSceneOpenings((TravelsSceneEdges)7, TravelsSceneEdges.None),
            TravelsSceneNeighbors.ShownOpenings(found));
    }

    /// <summary>
    ///     With map 2's (34, 20) rock, its east edge holds no passage: two records, north and south, though its row
    ///     links map 21 (a link with no doorway, <see cref="TravelsWorldTestData" />).
    /// </summary>
    [Fact]
    public void Find_AnEdgeWithoutAPassage_ShowsNothing()
    {
        var (layout, sampler, grids) =
            World(BethesdaGame.Stormhold, MapTwoWithoutEast, TravelsWorldTestData.TwoArmRows());

        var found = TravelsSceneNeighbors.Find(Placed(layout, 2), grids[1], layout,
            (x, y) => sampler.Sample(2, x, y));

        Assert.Equal(MapTwoWithoutEastNeighbors, found);
    }

    /// <summary>
    ///     The Inspection texts: map 2's records without map 21's give the map 2 text whole; the hub's records give
    ///     the hub text whole, whose corner sentence names maps 2 and 20 at the north-east corner and 8 x 8 cells (from
    ///     the two placements); a hub with neighbors on opposite edges only says that the walk stops and names no
    ///     corner; no neighbor gives "none: no passage of this map leads into another map". The offsets: the hub in map
    ///     2's scene "8 cells north of its place on the layout map", map 20 in the hub's "8 cells west of ...", map 3
    ///     "". Control that must fail: dy read the other way round would give "8 cells south" for the hub record.
    /// </summary>
    [Fact]
    public void Describe_SaysWhereEachStandsAndWhetherTheWalkCrosses()
    {
        Assert.Equal(MapTwoText, TravelsSceneNeighbors.Describe(MapTwoWithoutEastNeighbors, false));
        Assert.Equal(HubText, TravelsSceneNeighbors.Describe(HubNeighbors, true));
        Assert.Equal(OppositeHubText, TravelsSceneNeighbors.Describe(OppositeHubNeighbors, true));
        Assert.Equal(TravelsSceneNeighbors.NoneText,
            TravelsSceneNeighbors.Describe(Array.Empty<TravelsSceneNeighbor>(), false));
        Assert.Equal("none: no passage of this map leads into another map", TravelsSceneNeighbors.NoneText);
        Assert.Equal("8 cells north of its place on the layout map",
            TravelsSceneNeighbors.Offset(MapTwoNeighbors[2]));
        Assert.Equal("8 cells west of its place on the layout map", TravelsSceneNeighbors.Offset(HubNeighbors[1]));
        Assert.Empty(TravelsSceneNeighbors.Offset(MapTwoNeighbors[0]));
    }

    /// <summary>
    ///     A bound check: the longest "Beyond its passages" text the code can give (four neighbors, both offsets of ten
    ///     digits, the four corners of the hub shared) stays within a map text's limit,
    ///     <see cref="MapLimits.MaximumTextLength" /> (4,096), is 1,019 characters (by hand: 142 + 141 + 142 + 141 for
    ///     the four parts, 6 for their separators, 1 for the period, then 69 + 4 x 66 + 9 + 104 for the hub's tail),
    ///     and names all four corners, each by its two maps (east (27, 0) and south (0, 27) share the south-east
    ///     square, south and west (-27, 0) the south-west one). A text that listed cells without a bound would fail
    ///     it, and so would one that swapped "south-east" and "south-west".
    /// </summary>
    [Fact]
    public void Describe_TheLongestText_StaysWithinTheMapTextLimit()
    {
        var text = TravelsSceneNeighbors.Describe(WorstNeighbors, true);

        Assert.InRange(text.Length, 1, MapLimits.MaximumTextLength);
        Assert.Equal(1019, text.Length);
        Assert.Contains("maps 37 and 36 cover the same 8 x 8 cells at its north-east corner", text,
            StringComparison.Ordinal);
        Assert.Contains("maps 36 and 35 cover the same 8 x 8 cells at its south-east corner", text,
            StringComparison.Ordinal);
        Assert.Contains("maps 35 and 34 cover the same 8 x 8 cells at its south-west corner", text,
            StringComparison.Ordinal);
        Assert.Contains("and maps 34 and 37 cover the same 8 x 8 cells at its north-west corner", text,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     Map 20 (slot (1, 0), origin (35, 0), row [21, -1, -1, 1, 1, 4]) in both games: its north edge holds no
    ///     open cell, so no record there; west, (0, 17) is open and one past, (-1, 17), reads the hub's (18, 9)
    ///     (Stormhold clamps to x 19 - 1, Dawnstar continues to 19 + (-1); y 17 + (19 - 35) / 2 = 9), open: exactly
    ///     one record, the hub at (35 - 19, 0 - (-8)) = (16, 8) against its layout place (8, 8), shift -8,
    ///     reciprocal (the hub's east byte is 20); its key <c>travels/dungeon/1/open/2/2</c> (the hub's facing edge
    ///     is east); map 20's openings west (8), so its key <c>travels/dungeon/20/open/8/0</c>; the offset "8 cells
    ///     east of its place on the layout map". Flush: the hub's (18, 9) is layout (16 + 18, 8 + 9) = (34, 17), map
    ///     20's (0, 17) is (35, 17). Controls that must fail: the west row with map 20's own size places the hub at
    ///     (0, 8); the shift with the wrong sign at (16, -8); the layout place is (8, 8).
    /// </summary>
    /// <param name="dawnstar">Dawnstar, else Stormhold.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Find_MapTwenty_PlacesTheHubWestOfIt(bool dawnstar)
    {
        var game = dawnstar ? BethesdaGame.Dawnstar : BethesdaGame.Stormhold;
        var (layout, sampler, grids) = World(game, MapTwoCells, TravelsWorldTestData.TwoArmRows());
        var map = Placed(layout, 20);

        var found = TravelsSceneNeighbors.Find(map, grids[19], layout, (x, y) => sampler.Sample(20, x, y));

        Assert.Equal(MapTwentyNeighbors, found);
        var hub = found[0];
        Assert.Equal("travels/dungeon/1/open/2/2", hub.ModelKey);
        Assert.Equal("travels/dungeon/20/open/8/0",
            TravelsWorldIds.OpenMap(20, TravelsSceneNeighbors.ShownOpenings(found)));
        Assert.Equal("8 cells east of its place on the layout map", TravelsSceneNeighbors.Offset(hub));
        Assert.Equal((34, 17), (hub.OriginX + 18, hub.OriginY + 9));
        Assert.Equal((34, 17), (map.OriginX - 1, map.OriginY + 17));
        Assert.Equal((0, 8), TravelsSceneNeighbors.Place(map, TravelsEdge.West, 35, -8));
        Assert.Equal((16, -8), TravelsSceneNeighbors.Place(map, TravelsEdge.West, 19, 8));
        Assert.NotEqual((hub.LayoutOriginX, hub.LayoutOriginY), (hub.OriginX, hub.OriginY));
    }

    /// <summary>The placed layout, the engine's sampler and the hand grids of a set of rows.</summary>
    private static (TravelsDungeonLayout Layout, TravelsCellSampler Sampler, List<TravelsInteriorGrid> Grids) World(
        BethesdaGame game, (int X, int Y)[] mapTwo, sbyte[][] rows)
    {
        var graph = TravelsWorldTestData.Graph(rows);
        var grids = Grids(mapTwo);
        return (TravelsDungeonLayout.Build(graph), new TravelsCellSampler(game, graph, grids), grids);
    }

    /// <summary>The hand grids (see the type remarks), with map 2's open cells given.</summary>
    private static List<TravelsInteriorGrid> Grids((int X, int Y)[] mapTwo)
    {
        var grids = new List<TravelsInteriorGrid>(TravelsWorldTestData.MapCount);
        for (var id = 1; id <= TravelsWorldTestData.MapCount; id++)
        {
            var open = id switch
            {
                1 => HubCells,
                2 => mapTwo,
                3 => MapThreeCells,
                20 => MapTwentyCells,
                21 => MapTwentyOneCells,
                _ => NoCells
            };
            grids.Add(Grid(id == 1 ? TravelsDungeonLayout.HubSize : TravelsDungeonLayout.DungeonSize, open));
        }

        return grids;
    }

    /// <summary>A square grid of rock with the given cells open, in the engine's order (byte size x + y).</summary>
    private static TravelsInteriorGrid Grid(int size, (int X, int Y)[] open)
    {
        var cells = new byte[size * size];
        Array.Fill(cells, (byte)TravelsCellBits.Rock);
        foreach (var (x, y) in open)
        {
            cells[TravelsInteriorGrid.Offset(size, x, y)] = (byte)TravelsCellBits.Open;
        }

        return new TravelsInteriorGrid(size, cells);
    }

    private static TravelsPlacedMap Placed(TravelsDungeonLayout layout, int id)
    {
        var map = layout.Map(id);
        Assert.NotNull(map);
        return map;
    }
}
