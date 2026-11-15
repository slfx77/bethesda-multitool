using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.Travels.View;
using BethesdaMultitool.Tests.Core.Worlds.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Generation;

/// <summary>
///     The engine's cell read past a map's edges (TRAVELS-3D S5 1.1 to 1.4 for Dawnstar, 3.1 and 3.2 for Stormhold), on
///     world W: every expected value worked out by hand from the specification, none computed by the code under test.
/// </summary>
/// <remarks>
///     <para>
///         <b>World W.</b> Map 1, the town, 19 x 19, all rock but row 9, with (18, 9) = 8, (17, 9) = 0, (9, 0) = 8 and
///         (9, 1) = 0. Links: the town's north 9, east 2, west 3; map 2 west 1; map 3 east 1; map 4 west 5; map 5 east 4;
///         map 6 north 0; map 7 west 7 (itself); map 8 east 40; map 9 south 1. Map 2 all rock but (0, 17) = 8 and
///         (1, 17) = 0; map 3 (34, 7) = 8; map 5 (33, 17) = 0, (33, 16) = 8, (5, 17) = 8; map 6 all open; map 7
///         (34, 5) = 8; map 9 (17, 34) = 8, (17, 33) = 0; every other cell rock.
///     </para>
/// </remarks>
public sealed class TravelsCellSamplerTests
{
    private static readonly IReadOnlyList<(int Id, TravelsEdge Edge, sbyte Neighbor)> WorldLinks =
    [
        (1, TravelsEdge.North, 9),
        (1, TravelsEdge.East, 2),
        (1, TravelsEdge.West, 3),
        (2, TravelsEdge.West, 1),
        (3, TravelsEdge.East, 1),
        (4, TravelsEdge.West, 5),
        (5, TravelsEdge.East, 4),
        (6, TravelsEdge.North, 0),
        (7, TravelsEdge.West, 7),
        (8, TravelsEdge.East, 40),
        (9, TravelsEdge.South, 1)
    ];

    private static readonly IReadOnlyList<(int X, int Y, TravelsCellBits Value)> MapTwoCells =
    [
        (0, 17, TravelsCellBits.Warp),
        (1, 17, TravelsCellBits.Open)
    ];

    private static readonly IReadOnlyList<(int X, int Y, TravelsCellBits Value)> MapThreeCells =
    [
        (34, 7, TravelsCellBits.Warp)
    ];

    private static readonly IReadOnlyList<(int X, int Y, TravelsCellBits Value)> MapFiveCells =
    [
        (33, 17, TravelsCellBits.Open),
        (33, 16, TravelsCellBits.Warp),
        (5, 17, TravelsCellBits.Warp)
    ];

    private static readonly IReadOnlyList<(int X, int Y, TravelsCellBits Value)> MapSevenCells =
    [
        (34, 5, TravelsCellBits.Warp)
    ];

    private static readonly IReadOnlyList<(int X, int Y, TravelsCellBits Value)> MapNineCells =
    [
        (17, 34, TravelsCellBits.Warp),
        (17, 33, TravelsCellBits.Open)
    ];

    private static readonly IReadOnlyList<(int X, int Y, TravelsCellBits Value)> NoCells = [];

    /// <summary>
    ///     One step west of map 2 reads the town shifted by (19 - 35) / 2 = -8: (-1, 17) is town (18, 9) = 8 (P1).
    ///     Control: no shift reads town (18, 17), rock.
    /// </summary>
    [Fact]
    public void Dawnstar_OneStepWestOfADungeon_ReadsTheTownShifted()
    {
        Assert.Equal(TravelsCellBits.Warp, World(BethesdaGame.Dawnstar).Sample(2, -1, 17));
    }

    /// <summary>
    ///     Two steps west of map 2 land on town x 17 = 19 - 2, whose stored 0 is shown as the gate (P2). Control: the gate
    ///     tested one step past the edge (x' = 18) answers 0 here, not 64.
    /// </summary>
    [Fact]
    public void Dawnstar_TwoStepsPastTheEdge_IsTheGate()
    {
        Assert.Equal(TravelsCellBits.Gate, World(BethesdaGame.Dawnstar).Sample(2, -2, 17));
    }

    /// <summary>
    ///     The gate needs a cell that holds nothing: with town (17, 9) = 32 the same read gives 32 (S5 1.4 item 7).
    ///     Control: a gate on any cell that is not rock gives 64.
    /// </summary>
    [Fact]
    public void Dawnstar_TheGateNeedsAnEmptyCell()
    {
        Assert.Equal(TravelsCellBits.Person, World(BethesdaGame.Dawnstar, personAtTheGate: true).Sample(2, -2, 17));
    }

    /// <summary>
    ///     From the town east: (20, 9) is map 2 (1, 17), stored 0, the gate; (19, 9) is map 2 (0, 17) = 8 (P3). Control: an
    ///     east offset of the width plus 2 reads (0, 17) = 8 at (20, 9).
    /// </summary>
    [Fact]
    public void Dawnstar_FromTheTownEast_IsTheGate()
    {
        var sampler = World(BethesdaGame.Dawnstar);
        Assert.Equal(TravelsCellBits.Gate, sampler.Sample(1, 20, 9));
        Assert.Equal(TravelsCellBits.Warp, sampler.Sample(1, 19, 9));
    }

    /// <summary>
    ///     A diagonal cell takes its x edge: town (-1, -1) is map 3 (34, 7) = 8 (P4). Control: the north edge first reads
    ///     map 9 (7, 34), rock.
    /// </summary>
    [Fact]
    public void Dawnstar_ADiagonalTakesItsXEdge()
    {
        Assert.Equal(TravelsCellBits.Warp, World(BethesdaGame.Dawnstar).Sample(1, -1, -1));
    }

    /// <summary>
    ///     Map 2 (-1, 3) maps to town (18, -5), outside the town: rock (P5). Control: an unchecked read throws or wraps.
    /// </summary>
    [Fact]
    public void Dawnstar_OutsideTheNeighbor_IsRock()
    {
        Assert.Equal(TravelsCellBits.Rock, World(BethesdaGame.Dawnstar).Sample(2, -1, 3));
    }

    /// <summary>
    ///     Between two dungeons there is no gate: map 4 (-2, 17) is map 5 (33, 17) = 0, not 64; (-2, 16) is map 5 (33, 16)
    ///     = 8 (P6). Control: a gate without the hub answers 64 at (-2, 17). (A shift cannot be seen between two 35-cell
    ///     maps: it is 0.)
    /// </summary>
    [Fact]
    public void Dawnstar_BetweenDungeons_NoShiftAndNoGate()
    {
        var sampler = World(BethesdaGame.Dawnstar);
        Assert.Equal(TravelsCellBits.Open, sampler.Sample(4, -2, 17));
        Assert.Equal(TravelsCellBits.Warp, sampler.Sample(4, -2, 16));
    }

    /// <summary>
    ///     A link of 0 names no neighbor: map 6 (5, -1) is rock in both games (P7). Control: reading the own grid gives 0
    ///     (map 6 is all open).
    /// </summary>
    /// <param name="dawnstar">The game.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingNeighbor_IsRock(bool dawnstar)
    {
        Assert.Equal(TravelsCellBits.Rock, World(Game(dawnstar)).Sample(6, 5, -1));
    }

    /// <summary>
    ///     Stormhold clamps to the town's east column at every distance: map 2 (-1, 17), (-2, 17) and (-4, 17) all read
    ///     town (18, 9) = 8 (P8). Control: Dawnstar's continuation reads town (17, 9) = 0 at (-2, 17).
    /// </summary>
    [Fact]
    public void Stormhold_Clamps_AtEveryDistance()
    {
        var sampler = World(BethesdaGame.Stormhold);
        Assert.Equal(TravelsCellBits.Warp, sampler.Sample(2, -1, 17));
        Assert.Equal(TravelsCellBits.Warp, sampler.Sample(2, -2, 17));
        Assert.Equal(TravelsCellBits.Warp, sampler.Sample(2, -4, 17));
    }

    /// <summary>
    ///     Stormhold has no gate: town (20, 9) is map 2 (0, 17) = 8 (S5 3.2). Control: Dawnstar's rule gives 64.
    /// </summary>
    [Fact]
    public void Stormhold_HasNoGate()
    {
        Assert.Equal(TravelsCellBits.Warp, World(BethesdaGame.Stormhold).Sample(1, 20, 9));
    }

    /// <summary>
    ///     The crossed coordinate is cut to a signed byte: map 4 (-286, 17) gives 35 - 286 = -251, cut to 5, so map 5
    ///     (5, 17) = 8 (S5 1.2 "Byte cut"). Control: no cut leaves -251 outside, rock.
    /// </summary>
    [Fact]
    public void Dawnstar_CutsTheCrossedCoordinateToAByte()
    {
        Assert.Equal(TravelsCellBits.Warp, World(BethesdaGame.Dawnstar).Sample(4, -286, 17));
    }

    /// <summary>
    ///     The shifted coordinate is cut too: map 2 (-1, 273) gives 273 - 8 = 265, cut to 9, so town (18, 9) = 8. Control:
    ///     no cut leaves 265 outside, rock.
    /// </summary>
    [Fact]
    public void Dawnstar_CutsTheShiftedCrossCoordinate()
    {
        Assert.Equal(TravelsCellBits.Warp, World(BethesdaGame.Dawnstar).Sample(2, -1, 273));
    }

    /// <summary>
    ///     A self link reads the own grid mapped: map 7 (-1, 5) is its own (34, 5) = 8 (S5 1.3 item 1). A consistency
    ///     check only: the outside-the-neighbor test applied first would also read 8; the refusal below discriminates.
    /// </summary>
    [Fact]
    public void Dawnstar_ASelfLink_ReadsTheOwnGridMapped()
    {
        Assert.Equal(TravelsCellBits.Warp, World(BethesdaGame.Dawnstar).Sample(7, -1, 5));
    }

    /// <summary>
    ///     A self link whose read falls outside the own grid is refused: Dawnstar's map 7 (-1, 40) reads (34, 40);
    ///     Stormhold reads the original (-1, 5). Control: answering rock.
    /// </summary>
    [Fact]
    public void SelfLink_OutsideTheGrid_IsRefused()
    {
        var dawnstar = Assert.Throws<InvalidDataException>(() => World(BethesdaGame.Dawnstar).Sample(7, -1, 40));
        Assert.Equal(
            "Map 7's west link names map 7 itself, and the game reads its own grid at (34, 40), outside it; the " +
            "game's read fails there.", dawnstar.Message);
        var stormhold = Assert.Throws<InvalidDataException>(() => World(BethesdaGame.Stormhold).Sample(7, -1, 5));
        Assert.Equal(
            "Map 7's west link names map 7 itself, and the game reads its own grid at (-1, 5), outside it; the " +
            "game's read fails there.", stormhold.Message);
    }

    /// <summary>
    ///     A link above the 37 maps is refused in both games: map 8 (35, 5). Control: answering rock.
    /// </summary>
    /// <param name="dawnstar">The game.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALinkAboveTheMapCount_IsRefused(bool dawnstar)
    {
        var error = Assert.Throws<InvalidDataException>(() => World(Game(dawnstar)).Sample(8, 35, 5));
        Assert.Equal(
            "Map 8's east link names map 40; the game holds 37 maps, so its view cannot read past that edge.",
            error.Message);
    }

    /// <summary>
    ///     A cell inside the grid is the stored one: map 2 (0, 17) = 8 in both games. Control: a transposed read
    ///     ([y, x]) gives (17, 0), rock.
    /// </summary>
    /// <param name="dawnstar">The game.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Inside_ReturnsTheStoredCell(bool dawnstar)
    {
        Assert.Equal(TravelsCellBits.Warp, World(Game(dawnstar)).Sample(2, 0, 17));
    }

    /// <summary>
    ///     The constructor refuses a world that is not the games': 36 grids, a 35 x 35 hub, another game. Control: a
    ///     constructor that accepts each and lets <see cref="TravelsCellSampler.Sample" /> fail later (no exception at
    ///     construction).
    /// </summary>
    [Fact]
    public void Constructor_RefusesAWorldThatIsNotTheGames()
    {
        var graph = TravelsWorldTestData.Graph(EmptyRows());
        var grids = new List<TravelsInteriorGrid>();
        grids.Add(TravelsViewTestWorlds.Grid(TravelsDungeonLayout.HubSize, TravelsCellBits.Rock, NoCells));
        for (var id = 2; id <= 36; id++)
        {
            grids.Add(TravelsViewTestWorlds.Grid(TravelsDungeonLayout.DungeonSize, TravelsCellBits.Rock, NoCells));
        }

        var tooFew = Assert.Throws<ArgumentException>(() => new TravelsCellSampler(BethesdaGame.Dawnstar, graph, grids));
        Assert.Contains("A Travels world has 37 maps; 36 grids were given.", tooFew.Message, StringComparison.Ordinal);

        grids.Add(TravelsViewTestWorlds.Grid(TravelsDungeonLayout.DungeonSize, TravelsCellBits.Rock, NoCells));
        var wideHub = new List<TravelsInteriorGrid>(grids);
        wideHub[0] = TravelsViewTestWorlds.Grid(TravelsDungeonLayout.DungeonSize, TravelsCellBits.Rock, NoCells);
        var hub = Assert.Throws<ArgumentException>(() => new TravelsCellSampler(BethesdaGame.Stormhold, graph, wideHub));
        Assert.Contains("Map 1's grid is 35 x 35 cells; the game's map 1 is 19 x 19.", hub.Message,
            StringComparison.Ordinal);

        var other = Assert.Throws<ArgumentOutOfRangeException>(
            () => new TravelsCellSampler(BethesdaGame.Morrowind, graph, grids));
        Assert.Contains("Only Stormhold and Dawnstar share this engine.", other.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     North of the town: (9, -1) is map 9 (17, 34) = 8 (y' = 35 - 1, x' = 9 + 8); (9, -2) is map 9 (17, 33), stored
    ///     0, the gate (S5 1.2 row North, 1.4). Control: no x shift reads map 9 (9, 34), rock; the north gate tested at
    ///     y' = 1 answers 0 at (9, -2).
    /// </summary>
    [Fact]
    public void Dawnstar_NorthOfTheTown_ShiftsAndGates()
    {
        var sampler = World(BethesdaGame.Dawnstar);
        Assert.Equal(TravelsCellBits.Warp, sampler.Sample(1, 9, -1));
        Assert.Equal(TravelsCellBits.Gate, sampler.Sample(1, 9, -2));
    }

    /// <summary>
    ///     South into the town: map 9 (17, 35) is town (9, 0) = 8 (y' = 35 - 35, x' = 17 - 8); (17, 36) is town (9, 1),
    ///     stored 0, the gate (S5 1.2 row South, 1.4). Control: no x shift reads town (17, 0), rock; the south gate tested
    ///     at y' = 17 answers 0 at (17, 36).
    /// </summary>
    [Fact]
    public void Dawnstar_SouthIntoTheTown_ShiftsAndGates()
    {
        var sampler = World(BethesdaGame.Dawnstar);
        Assert.Equal(TravelsCellBits.Warp, sampler.Sample(9, 17, 35));
        Assert.Equal(TravelsCellBits.Gate, sampler.Sample(9, 17, 36));
    }

    /// <summary>
    ///     Stormhold south into the town clamps to its north row with x shifted: map 9 (17, 36) is town (9, 0) = 8
    ///     (S5 3.1, 3.2). Control: Dawnstar's continuation and gate give 64.
    /// </summary>
    [Fact]
    public void Stormhold_SouthIntoTheTown_Clamps()
    {
        Assert.Equal(TravelsCellBits.Warp, World(BethesdaGame.Stormhold).Sample(9, 17, 36));
    }

    /// <summary>The game of a theory case.</summary>
    private static BethesdaGame Game(bool dawnstar)
    {
        if (dawnstar)
        {
            return BethesdaGame.Dawnstar;
        }

        return BethesdaGame.Stormhold;
    }

    /// <summary>37 rows of -1.</summary>
    private static sbyte[][] EmptyRows()
    {
        var rows = new sbyte[TravelsGeometryTable.RowCount][];
        for (var i = 0; i < rows.Length; i++)
        {
            rows[i] = [-1, -1, -1, -1, -1, -1];
        }

        return rows;
    }

    /// <summary>World W (see the type remarks), optionally with town (17, 9) = 32.</summary>
    private static TravelsCellSampler World(BethesdaGame game, bool personAtTheGate = false)
    {
        var town = new List<(int X, int Y, TravelsCellBits Value)>();
        for (var x = 0; x < TravelsDungeonLayout.HubSize; x++)
        {
            town.Add((x, 9, TravelsCellBits.Open));
        }

        town.Add((18, 9, TravelsCellBits.Warp));
        town.Add((9, 0, TravelsCellBits.Warp));
        town.Add((9, 1, TravelsCellBits.Open));
        if (personAtTheGate)
        {
            town.Add((17, 9, TravelsCellBits.Person));
        }

        var grids = new Dictionary<int, TravelsInteriorGrid>
        {
            [1] = TravelsViewTestWorlds.Grid(TravelsDungeonLayout.HubSize, TravelsCellBits.Rock, town),
            [2] = TravelsViewTestWorlds.Grid(TravelsDungeonLayout.DungeonSize, TravelsCellBits.Rock, MapTwoCells),
            [3] = TravelsViewTestWorlds.Grid(TravelsDungeonLayout.DungeonSize, TravelsCellBits.Rock, MapThreeCells),
            [5] = TravelsViewTestWorlds.Grid(TravelsDungeonLayout.DungeonSize, TravelsCellBits.Rock, MapFiveCells),
            [6] = TravelsViewTestWorlds.Grid(TravelsDungeonLayout.DungeonSize, TravelsCellBits.Open, NoCells),
            [7] = TravelsViewTestWorlds.Grid(TravelsDungeonLayout.DungeonSize, TravelsCellBits.Rock, MapSevenCells),
            [9] = TravelsViewTestWorlds.Grid(TravelsDungeonLayout.DungeonSize, TravelsCellBits.Rock, MapNineCells)
        };
        return TravelsViewTestWorlds.Sampler(game, grids, WorldLinks);
    }
}
