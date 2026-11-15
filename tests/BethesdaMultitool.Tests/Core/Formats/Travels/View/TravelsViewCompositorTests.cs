using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.View;

/// <summary>
///     The view area of the scenes of TRAVELS-3D S6 10 (and the chirality cases of S6 4.2 and 5.5): every scene checks
///     its ten columns (row number, piece, gate, half, picture, source start, mirrored) against the list quoted from the
///     specification, and every pixel against <see cref="TravelsViewTestPictures.ExpectedFrame" />, the test's own
///     reading of the copy rule.
/// </summary>
/// <remarks>
///     <para>
///         Each control names the mutation of S6 11 the scene catches. The expected frames are a second reading of the
///         same specification, not a comparison with the game.
///     </para>
/// </remarks>
public sealed class TravelsViewCompositorTests
{
    private const string Brick = "wallsr.png";
    private const string Ice = "wallsi.png";
    private const string Gate = "gate.png";
    private const string Sheet = "newwallsnok.png";
    private const string TownFloor = "floor3.png";
    private const string DungeonFloor = "floorIce.png";

    private static readonly IReadOnlyList<(int Id, TravelsEdge Edge, sbyte Neighbor)> NoLinks = [];

    private static readonly IReadOnlyList<(int Id, TravelsEdge Edge, sbyte Neighbor)> MapTwoWestIsTown =
    [
        (2, TravelsEdge.West, 1)
    ];

    private static readonly IReadOnlyList<(int Id, TravelsEdge Edge, sbyte Neighbor)> TownEastIsMapTwo =
    [
        (1, TravelsEdge.East, 2),
        (2, TravelsEdge.West, 1)
    ];

    private static readonly IReadOnlyList<(int Id, TravelsEdge Edge, sbyte Neighbor)> MapFiveWestIsMapSix =
    [
        (5, TravelsEdge.West, 6)
    ];

    private static readonly IReadOnlyList<(int Id, TravelsEdge Edge, sbyte Neighbor)> TownNorthIsMapTwo =
    [
        (1, TravelsEdge.North, 2)
    ];

    private static readonly IReadOnlyList<(int X, int Y)> TownRowNine = RowNine();

    private static readonly IReadOnlyList<(int X, int Y)> CorridorCells =
        [(10, 10), (11, 10), (12, 10), (13, 10), (14, 10), (12, 11)];

    private static readonly IReadOnlyList<(int X, int Y)> DeadEndCells = [(5, 5), (5, 6), (6, 5), (6, 6)];

    private static readonly IReadOnlyList<(int X, int Y)> ShallowDeadEndCells = [(5, 5), (6, 5), (6, 6)];

    private static readonly IReadOnlyList<(int X, int Y)> TownCornerCells = [(14, 6), (14, 5), (14, 4), (13, 4)];

    private static readonly IReadOnlyList<(int X, int Y)> SideOpeningCells =
        [(0, 17), (1, 17), (2, 17), (3, 17), (4, 17), (0, 16), (1, 16)];

    private static readonly IReadOnlyList<(int X, int Y)> GateAheadCells =
        [(0, 17), (1, 17), (2, 17), (3, 17), (4, 17), (0, 18)];

    private static readonly IReadOnlyList<(int X, int Y)> EastPassageCells =
        [(0, 17), (1, 17), (2, 17), (3, 17), (4, 17)];

    private static readonly IReadOnlyList<(int X, int Y)> MapFiveCells = [(0, 16), (0, 17), (0, 18), (1, 17)];

    private static readonly IReadOnlyList<(int X, int Y)> MapSixCells = [(34, 16), (34, 18)];

    private static readonly IReadOnlyList<(int X, int Y)> StormholdTownCells =
        [(9, 5), (9, 6), (9, 7), (9, 8), (8, 8), (10, 8), (8, 9), (9, 9), (10, 9), (11, 9), (12, 9)];

    private static readonly IReadOnlyList<(int X, int Y, TravelsCellBits Value)> PersonAheadCells =
    [
        (12, 14, TravelsCellBits.Open),
        (12, 13, TravelsCellBits.Person)
    ];

    private static readonly IReadOnlyList<(int X, int Y)> TownNorthEdgeCells = [(9, 0)];

    private static readonly IReadOnlyList<(int X, int Y)> MapTwoSouthEdgeCells = [(17, 34), (18, 34)];

    private static readonly IReadOnlyList<(int X, int Y)> StormholdDeadEndCells = [(10, 10), (11, 10), (11, 9)];

    private static readonly IReadOnlyList<(int X, int Y)> LongCorridorCells =
    [
        (20, 5), (20, 6), (20, 7), (20, 8), (20, 9), (20, 10), (20, 11), (20, 12), (19, 7), (18, 7)
    ];

    private static readonly Dictionary<(int L, int F), TravelsCellBits> NoSamples = new();

    private static readonly Dictionary<(int L, int F), TravelsCellBits> SideGateSamples = new()
    {
        [(0, 1)] = TravelsCellBits.Monster,
        [(1, 1)] = TravelsCellBits.Bag,
        [(-1, 2)] = TravelsCellBits.Gate,
        [(1, 2)] = TravelsCellBits.Person,
        [(-1, 3)] = TravelsCellBits.Rock,
        [(0, 3)] = TravelsCellBits.Rock,
        [(1, 3)] = TravelsCellBits.Rock
    };

    private static readonly Dictionary<(int L, int F), TravelsCellBits> PhaseSamples = new()
    {
        [(0, 4)] = TravelsCellBits.Rock,
        [(-1, 1)] = TravelsCellBits.Rock,
        [(-1, 3)] = TravelsCellBits.Rock,
        [(1, 1)] = TravelsCellBits.Rock,
        [(1, 3)] = TravelsCellBits.Rock
    };

    /// <summary>Scene A (S6 10.1): map 2, (10, 10), facing east.</summary>
    private static readonly Hit?[] CorridorColumns =
    [
        W(2, 8, Ice, 158), W(3, 9, Ice, 176), W(4, 10, Ice, 194), W(5, 11, Ice, 212), null, null,
        W(5, 4, Ice, 90), W(4, 5, Ice, 108), W(4, 2, Ice, 36), W(2, 7, Ice, 144)
    ];

    /// <summary>Scene B: map 2, (5, 5), facing south.</summary>
    private static readonly Hit?[] DeadEndColumns =
    [
        W(3, 1, Ice, 0), W2(2, 1, Ice, 18), W(2, 1, Ice, 0), W2(2, 1, Ice, 18), W(2, 1, Ice, 0),
        W2(2, 1, Ice, 18), W(2, 1, Ice, 0), W2(2, 1, Ice, 18), W(2, 1, Ice, 0), W(2, 7, Ice, 144)
    ];

    /// <summary>Scene B2: as B with (5, 6) rock.</summary>
    private static readonly Hit?[] ShallowDeadEndColumns =
    [
        W(1, 0, Ice, 0), W2(1, 0, Ice, 18), W(1, 0, Ice, 0), W2(1, 0, Ice, 18), W(1, 0, Ice, 0),
        W2(1, 0, Ice, 18), W(1, 0, Ice, 0), W2(1, 0, Ice, 18), W(1, 0, Ice, 0), W2(1, 0, Ice, 18)
    ];

    /// <summary>Scene C: map 1, (14, 6), facing north.</summary>
    private static readonly Hit?[] TownColumns =
    [
        W(2, 8, Brick, 158), W(4, 2, Brick, 36), W2(3, 2, Brick, 54), W(3, 2, Brick, 36), W2(3, 2, Brick, 54),
        W(3, 2, Brick, 36), W2(3, 2, Brick, 54), W(3, 2, Brick, 36), W(3, 6, Brick, 126), W(2, 7, Brick, 144)
    ];

    /// <summary>Scene D: map 2, (1, 16), facing west.</summary>
    private static readonly Hit?[] SideOpeningColumns =
    [
        G(4, 2, 36), W(2, 1, Ice, 0), W2(2, 1, Ice, 18), W(2, 1, Ice, 0), W2(2, 1, Ice, 18), W(2, 1, Ice, 0),
        W2(2, 1, Ice, 18), W(2, 1, Ice, 0), W2(2, 1, Ice, 18), W(2, 7, Ice, 144)
    ];

    /// <summary>Scene D2: map 2, (1, 17), facing west.</summary>
    private static readonly Hit?[] GateAheadColumns =
    [
        W(3, 1, Ice, 0), W(3, 9, Ice, 176), G(3, 2, 36), G2(3, 2, 54), G(3, 2, 36), G2(3, 2, 54), G(3, 2, 36),
        G2(3, 2, 54), W(3, 6, Ice, 126), W(2, 7, Ice, 144)
    ];

    /// <summary>Scene E: a window, map 7.</summary>
    private static readonly Hit?[] SideGateColumns =
    [
        G(3, 1, 0), G(3, 9, 176), W(3, 2, Ice, 36), W2(3, 2, Ice, 54), W(3, 2, Ice, 36), W2(3, 2, Ice, 54),
        W(3, 2, Ice, 36), W2(3, 2, Ice, 54), W(4, 2, Ice, 36), W2(4, 2, Ice, 54)
    ];

    /// <summary>Scene X-E: map 1, (16, 9), facing east, into map 2.</summary>
    private static readonly Hit?[] ViewerSheetColumns =
    [
        W(2, 8, Brick, 158), W(3, 9, Brick, 176), W(4, 10, Brick, 194), G(4, 3, 72), G(4, 3, 72), G(4, 3, 72),
        G(4, 3, 72), W(4, 5, Brick, 108), W(3, 6, Brick, 126), W(2, 7, Brick, 144)
    ];

    /// <summary>Scene X-W: map 5, (1, 17), facing west, into map 6.</summary>
    private static readonly Hit?[] TwoDungeonsColumns =
    [
        W(4, 2, Ice, 36), W(2, 1, Ice, 0), W2(2, 1, Ice, 18), W(2, 1, Ice, 0), W2(2, 1, Ice, 18), W(2, 1, Ice, 0),
        W2(2, 1, Ice, 18), W(2, 1, Ice, 0), W2(2, 1, Ice, 18), W(4, 2, Ice, 36)
    ];

    /// <summary>Scene Z: a window, map 7.</summary>
    private static readonly Hit?[] PhaseColumns =
    [
        W(2, 8, Ice, 158), W(4, 2, Ice, 36), W(4, 10, Ice, 194), W(4, 3, Ice, 72), W(4, 3, Ice, 72),
        W(4, 3, Ice, 72), W(4, 3, Ice, 72), W(4, 5, Ice, 108), W2(4, 2, Ice, 54), W(2, 7, Ice, 144)
    ];

    /// <summary>Stormhold scene 1 (S6 10.2): map 1, (10, 9), facing north.</summary>
    private static readonly Hit?[] StormholdTownColumns =
    [
        M(5, 10, 107), S(2, 1, 18), S(2, 1, 18), S(2, 1, 18), S(2, 1, 18), S(2, 1, 18), S(2, 1, 18), S(2, 1, 18),
        S(2, 1, 18), S(2, 7, 126)
    ];

    /// <summary>Stormhold scene 5: map 1, (12, 14), facing north, a person ahead.</summary>
    private static readonly Hit?[] PersonAheadColumns =
    [
        M(2, 8, 143), S(2, 1, 18), S(2, 1, 18), S(2, 1, 18), S(2, 1, 18), S(2, 1, 18), S(2, 1, 18), S(2, 1, 18),
        S(2, 1, 18), S(2, 7, 126)
    ];

    /// <summary>Stormhold scene 2: map 1, (9, 0), facing north, into map 2.</summary>
    private static readonly Hit?[] TownEdgeColumns =
    [
        M(2, 8, 143), M(3, 9, 125), M(4, 10, 107), M(5, 11, 89), null, null, null, null, null, S(5, 5, 90)
    ];

    /// <summary>Stormhold scene 3: map 2, (10, 10), facing east.</summary>
    private static readonly Hit?[] StormholdDeadEndColumns =
    [
        S(3, 1, 18), S(2, 1, 18), S(2, 1, 18), S(2, 1, 18), S(2, 1, 18), S(2, 1, 18), S(2, 1, 18), S(2, 1, 18),
        S(2, 1, 18), S(2, 7, 126)
    ];

    /// <summary>Stormhold scene 3b: map 2, (11, 10), facing east.</summary>
    private static readonly Hit?[] StormholdWallAheadColumns =
    [
        S(1, 0, 0), S(1, 0, 0), S(1, 0, 0), S(1, 0, 0), S(1, 0, 0), S(1, 0, 0), S(1, 0, 0), S(1, 0, 0), S(1, 0, 0),
        S(1, 0, 0)
    ];

    /// <summary>Stormhold scene 4: map 2, (20, 5), facing south.</summary>
    private static readonly Hit?[] LongCorridorColumns =
    [
        M(2, 8, 143), M(3, 9, 125), M(4, 10, 107), M(5, 11, 89), null, null, S(5, 4, 72), S(4, 5, 90), S(4, 2, 36),
        S(2, 7, 126)
    ];

    private static readonly Hit?[] NoColumns = [null, null, null, null, null, null, null, null, null, null];

    /// <summary>
    ///     Scene A, a long corridor east. Controls: mutation 1 (the right half's offset not negated), 5 (near and far
    ///     swapped: column 0 draws piece 3), 6 (left and right swapped: column 0 shows 144), 12, 16.
    /// </summary>
    [Fact]
    public void Dawnstar_ALongCorridor()
    {
        var sampler = Dungeon(BethesdaGame.Dawnstar, CorridorCells);
        Scene(TravelsViewGame.Dawnstar, Bind(sampler, 2), 2, 10, 10, 2, DungeonFloor, CorridorColumns);
    }

    /// <summary>
    ///     Scenes B and B2, dead ends: the tile halves alternate across all ten columns, carried across the middle.
    ///     Controls: mutation 2, 3 (the halves reset at the middle: columns 5 to 8 flip), 15 (no per-column clip: the
    ///     transparent pixels of column c show the spill of column c - 1).
    /// </summary>
    [Fact]
    public void Dawnstar_ADeadEnd_AlternatesTheTileHalves()
    {
        var deep = Dungeon(BethesdaGame.Dawnstar, DeadEndCells);
        Scene(TravelsViewGame.Dawnstar, Bind(deep, 2), 2, 5, 5, 3, DungeonFloor, DeadEndColumns);
        var shallow = Dungeon(BethesdaGame.Dawnstar, ShallowDeadEndCells);
        Scene(TravelsViewGame.Dawnstar, Bind(shallow, 2), 2, 5, 5, 3, DungeonFloor, ShallowDeadEndColumns);
    }

    /// <summary>
    ///     Scene C in the town, from a hand grid and from the town of <see cref="TravelsHubPattern" />: brick walls over
    ///     floor3.png. Controls: mutation 4 (the half by column parity), 10, 11.
    /// </summary>
    [Fact]
    public void Dawnstar_TheTown_TakesBrickAndItsFloor()
    {
        var hand = TravelsViewTestWorlds.Sampler(BethesdaGame.Dawnstar,
            new Dictionary<int, TravelsInteriorGrid> { [1] = TravelsViewTestWorlds.RockExcept(19, TownCornerCells) },
            NoLinks);
        Scene(TravelsViewGame.Dawnstar, Bind(hand, 1), 1, 14, 6, 1, TownFloor, TownColumns);
        var hub = TravelsViewTestWorlds.Sampler(BethesdaGame.Dawnstar,
            new Dictionary<int, TravelsInteriorGrid> { [1] = TravelsHubPattern.For(BethesdaGame.Dawnstar).Grid! },
            NoLinks);
        Scene(TravelsViewGame.Dawnstar, Bind(hub, 1), 1, 14, 6, 1, TownFloor, TownColumns);
    }

    /// <summary>
    ///     Scene D, a gate seen through a side opening, two cells past the town's edge, drawn at y 8. Controls: mutation 7,
    ///     8 (the gate at y 0: screen (0, 7) would show gate (36, 7) instead of floorIce (0, 7); screen (0, 8) is gate
    ///     (36, 0)); one game's rule applied to the other (no gate: column 0 goes on to row 5).
    /// </summary>
    [Fact]
    public void Dawnstar_AGateThroughASideOpening()
    {
        var sampler = TownEdge(SideOpeningCells);
        var frame = Scene(TravelsViewGame.Dawnstar, Bind(sampler, 2), 2, 1, 16, 4, DungeonFloor, SideOpeningColumns);
        Assert.Equal(((byte)0, (byte)7, (byte)11, (byte)255), Pixel(frame, 0, 7));
        Assert.Equal(((byte)36, (byte)0, (byte)14, (byte)255), Pixel(frame, 0, 8));
    }

    /// <summary>
    ///     Scene D2, the gate straight ahead across six columns. Control: mutation 9 (the gate drawn from the wall sheet:
    ///     columns 2 to 7 show tag 13).
    /// </summary>
    [Fact]
    public void Dawnstar_TheGateStraightAhead()
    {
        var sampler = TownEdge(GateAheadCells);
        Scene(TravelsViewGame.Dawnstar, Bind(sampler, 2), 2, 1, 17, 4, DungeonFloor, GateAheadColumns);
    }

    /// <summary>
    ///     Scene E: a side gate ends its column although it draws nothing (its start 176 lies past the gate's 90
    ///     columns); a monster, a bag and a person stop nothing. Controls: mutations 13, 14 (column 1 goes on to piece 2).
    /// </summary>
    [Fact]
    public void Dawnstar_ASideGateEndsTheColumn()
    {
        Scene(TravelsViewGame.Dawnstar, TravelsViewTestWorlds.Window(SideGateSamples), 7, 0, 0, 1, DungeonFloor,
            SideGateColumns);
    }

    /// <summary>
    ///     Scene X-E: standing in the town and looking into map 2, every wall is brick and the floor floor3.png. Control:
    ///     mutation 19 (the cell's own map picks the sheet: columns 2 and 7 in ice).
    /// </summary>
    [Fact]
    public void Dawnstar_TheViewerPicksTheSheet()
    {
        var sampler = TravelsViewTestWorlds.Sampler(BethesdaGame.Dawnstar,
            new Dictionary<int, TravelsInteriorGrid>
            {
                [1] = TravelsViewTestWorlds.RockExcept(19, TownRowNine),
                [2] = TravelsViewTestWorlds.RockExcept(35, EastPassageCells)
            },
            TownEastIsMapTwo);
        Scene(TravelsViewGame.Dawnstar, Bind(sampler, 1), 1, 16, 9, 2, TownFloor, ViewerSheetColumns);
    }

    /// <summary>
    ///     Scenes X-W (map 5 into map 6, continued without a shift) and Z (a window). Controls: mutation 20 (column 9 of
    ///     X-W shows 54), 21 (column 8 of Z shows 36), 22 (Stormhold's clamp in Dawnstar: column 0 of X-W draws piece 10).
    /// </summary>
    [Fact]
    public void Dawnstar_TwoDungeonsAndThePhaseControl()
    {
        var sampler = TravelsViewTestWorlds.Sampler(BethesdaGame.Dawnstar,
            new Dictionary<int, TravelsInteriorGrid>
            {
                [5] = TravelsViewTestWorlds.RockExcept(35, MapFiveCells),
                [6] = TravelsViewTestWorlds.RockExcept(35, MapSixCells)
            },
            MapFiveWestIsMapSix);
        Scene(TravelsViewGame.Dawnstar, Bind(sampler, 5), 5, 1, 17, 4, DungeonFloor, TwoDungeonsColumns);
        Scene(TravelsViewGame.Dawnstar, TravelsViewTestWorlds.Window(PhaseSamples), 7, 0, 0, 1, DungeonFloor,
            PhaseColumns);
    }

    /// <summary>
    ///     Stormhold scenes 1 and 5 in the town; in scene 5 a person's cell (32) stops nothing. Controls: mutation 27
    ///     (stop on any nonzero: scene 5 draws piece 0 in every column); Dawnstar's tile halves applied to Stormhold
    ///     (scene 1's columns 2, 4, 6 and 8 would start at sheet x 36 instead of 18).
    /// </summary>
    [Fact]
    public void Stormhold_TheTown()
    {
        var town = TravelsViewTestWorlds.Sampler(BethesdaGame.Stormhold,
            new Dictionary<int, TravelsInteriorGrid> { [1] = TravelsViewTestWorlds.RockExcept(19, StormholdTownCells) },
            NoLinks);
        Scene(TravelsViewGame.Stormhold, Bind(town, 1), 1, 10, 9, 1, TownFloor, StormholdTownColumns);
        var person = TravelsViewTestWorlds.Sampler(BethesdaGame.Stormhold,
            new Dictionary<int, TravelsInteriorGrid>
            {
                [1] = TravelsViewTestWorlds.Grid(19, TravelsCellBits.Rock, PersonAheadCells)
            },
            NoLinks);
        Scene(TravelsViewGame.Stormhold, Bind(person, 1), 1, 12, 14, 1, TownFloor, PersonAheadColumns);
    }

    /// <summary>
    ///     Stormhold scene 2 at the town's north edge: map 2's south row, clamped, with no gate. Control: mutation 35
    ///     (Dawnstar's continuation reads map 2's row 33 at F 2, a gate in Dawnstar).
    /// </summary>
    [Fact]
    public void Stormhold_TheTownEdge_ClampsAndHasNoGate()
    {
        var sampler = TravelsViewTestWorlds.Sampler(BethesdaGame.Stormhold,
            new Dictionary<int, TravelsInteriorGrid>
            {
                [1] = TravelsViewTestWorlds.RockExcept(19, TownNorthEdgeCells),
                [2] = TravelsViewTestWorlds.RockExcept(35, MapTwoSouthEdgeCells)
            },
            TownNorthIsMapTwo);
        Scene(TravelsViewGame.Stormhold, Bind(sampler, 1), 1, 9, 0, 1, TownFloor, TownEdgeColumns);
    }

    /// <summary>
    ///     Stormhold scenes 3 and 3b, dead ends east. Controls: mutation 28 (a front face draws d + 1), 30 (the sign of
    ///     the sideways offset facing east or west).
    /// </summary>
    [Fact]
    public void Stormhold_ADeadEnd()
    {
        var sampler = Dungeon(BethesdaGame.Stormhold, StormholdDeadEndCells);
        Scene(TravelsViewGame.Stormhold, Bind(sampler, 2), 2, 10, 10, 2, TownFloor, StormholdDeadEndColumns);
        Scene(TravelsViewGame.Stormhold, Bind(sampler, 2), 2, 11, 10, 2, TownFloor, StormholdWallAheadColumns);
    }

    /// <summary>
    ///     Stormhold scene 4, a long corridor south: the left side walls are strips 7 to 4 read right to left. Controls:
    ///     mutations 23, 24 and 25 (the mirror left out: columns 0 to 3 show strips 0 to 3, or 7 to 4 unreversed), 26,
    ///     29, 31, 33 (column 8's screen x 161 shows sheet x 53), 34, 36; and S6 7.2's check values: screen (0, 50) is
    ///     sheet (143, 50) and screen (17, 50) sheet (126, 50).
    /// </summary>
    [Fact]
    public void Stormhold_ALongCorridor_MirrorsTheLeftWalls()
    {
        var sampler = Dungeon(BethesdaGame.Stormhold, LongCorridorCells);
        var frame = Scene(TravelsViewGame.Stormhold, Bind(sampler, 2), 2, 20, 5, 3, TownFloor, LongCorridorColumns);
        Assert.Equal(((byte)143, (byte)50, (byte)21, (byte)255), Pixel(frame, 0, 50));
        Assert.Equal(((byte)126, (byte)50, (byte)21, (byte)255), Pixel(frame, 17, 50));
        Assert.Equal(((byte)53, (byte)50, (byte)21, (byte)255), Pixel(frame, 161, 50));
    }

    /// <summary>
    ///     A window of open cells draws the background only: every pixel is the floor's (X mod 36, Y). Control: mutation
    ///     32 (one floor copy leaves x 36 to 175 black).
    /// </summary>
    /// <param name="dawnstar">The game.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Compositor_DrawsBlackThenFiveFloorCopies(bool dawnstar)
    {
        var game = TravelsViewGame.Stormhold;
        var floor = TownFloor;
        if (dawnstar)
        {
            game = TravelsViewGame.Dawnstar;
            floor = DungeonFloor;
        }

        Scene(game, TravelsViewTestWorlds.Window(NoSamples), 7, 0, 0, 1, floor, NoColumns);
    }

    /// <summary>
    ///     One rock at the front-left cell, (-1, 1), for each facing on an open map 2 with the player at (17, 20) (S6 4.2
    ///     by hand: north (16, 19), east (18, 19), south (18, 21), west (16, 21)) shows only in column 0, row 2, piece 8
    ///     (S6 5.5): Dawnstar wallsi.png from 158, Stormhold newwallsnok.png from 143 mirrored. Controls: the mirrored
    ///     grid (rock at the front right) gives column 9 piece 7 and nothing in column 0; the transposed grid puts the
    ///     north case's rock at (19, 16), (+2, 4), column 9 piece 3; a facing turned the wrong way reads it as (+1, 1).
    /// </summary>
    /// <param name="facing">The facing, 1 to 4.</param>
    /// <param name="dawnstar">The game.</param>
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(4, false)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    public void Chirality_EveryFacing(int facing, bool dawnstar)
    {
        (int X, int Y) rock = facing switch
        {
            1 => (16, 19),
            2 => (18, 19),
            3 => (18, 21),
            _ => (16, 21)
        };
        var cells = new List<(int X, int Y, TravelsCellBits Value)> { (rock.X, rock.Y, TravelsCellBits.Rock) };
        var gameId = BethesdaGame.Stormhold;
        var game = TravelsViewGame.Stormhold;
        var floor = TownFloor;
        var first = M(2, 8, 143);
        if (dawnstar)
        {
            gameId = BethesdaGame.Dawnstar;
            game = TravelsViewGame.Dawnstar;
            floor = DungeonFloor;
            first = W(2, 8, Ice, 158);
        }

        var sampler = TravelsViewTestWorlds.Sampler(gameId,
            new Dictionary<int, TravelsInteriorGrid> { [2] = TravelsViewTestWorlds.Grid(35, TravelsCellBits.Open, cells) },
            NoLinks);
        var expected = new Hit?[TravelsViewTable.ColumnCount];
        expected[0] = first;
        Scene(game, Bind(sampler, 2), 2, 17, 20, facing, floor, expected);
    }

    /// <summary>A Dawnstar wall, the first half where it has two.</summary>
    private static Hit W(int row, int piece, string picture, int start)
    {
        return new Hit(row, piece, picture, start, false, false, false);
    }

    /// <summary>A Dawnstar wall, the second half of a tile.</summary>
    private static Hit W2(int row, int piece, string picture, int start)
    {
        return new Hit(row, piece, picture, start, true, false, false);
    }

    /// <summary>A Dawnstar gate, the first half where it has two.</summary>
    private static Hit G(int row, int piece, int start)
    {
        return new Hit(row, piece, Gate, start, false, true, false);
    }

    /// <summary>A Dawnstar gate, the second half of a tile.</summary>
    private static Hit G2(int row, int piece, int start)
    {
        return new Hit(row, piece, Gate, start, true, true, false);
    }

    /// <summary>A Stormhold wall read left to right.</summary>
    private static Hit S(int row, int piece, int start)
    {
        return new Hit(row, piece, Sheet, start, false, false, false);
    }

    /// <summary>A Stormhold wall read right to left.</summary>
    private static Hit M(int row, int piece, int start)
    {
        return new Hit(row, piece, Sheet, start, false, false, true);
    }

    /// <summary>The town's row 9.</summary>
    private static List<(int X, int Y)> RowNine()
    {
        var cells = new List<(int X, int Y)>();
        for (var x = 0; x < 19; x++)
        {
            cells.Add((x, 9));
        }

        return cells;
    }

    /// <summary>A world whose map 2 is rock but the given cells, without links.</summary>
    private static TravelsCellSampler Dungeon(BethesdaGame game, IReadOnlyList<(int X, int Y)> open)
    {
        return TravelsViewTestWorlds.Sampler(game,
            new Dictionary<int, TravelsInteriorGrid> { [2] = TravelsViewTestWorlds.RockExcept(35, open) }, NoLinks);
    }

    /// <summary>A Dawnstar world: map 2 rock but the given cells, the town to its west, open along row 9.</summary>
    private static TravelsCellSampler TownEdge(IReadOnlyList<(int X, int Y)> open)
    {
        return TravelsViewTestWorlds.Sampler(BethesdaGame.Dawnstar,
            new Dictionary<int, TravelsInteriorGrid>
            {
                [1] = TravelsViewTestWorlds.RockExcept(19, TownRowNine),
                [2] = TravelsViewTestWorlds.RockExcept(35, open)
            },
            MapTwoWestIsTown);
    }

    /// <summary>The cell read of one map.</summary>
    private static Func<int, int, TravelsCellBits> Bind(TravelsCellSampler sampler, int mapId)
    {
        return (x, y) => sampler.Sample(mapId, x, y);
    }

    /// <summary>
    ///     Composes a scene with the pattern pictures and checks its floor, its ten columns and every pixel.
    /// </summary>
    private static TravelsViewFrame Scene(TravelsViewGame game, Func<int, int, TravelsCellBits> sample, int viewer,
        int x, int y, int facing, string floor, IReadOnlyList<Hit?> expected)
    {
        var pictures = TravelsViewTestPictures.For(game);
        var frame = TravelsViewCompositor.Compose(pictures, sample, viewer, x, y, facing);
        Assert.Equal(floor, frame.FloorPicture);
        Assert.Equal(TravelsViewTable.ColumnCount, frame.Columns.Length);
        var columns = new List<TravelsViewTestPictures.ExpectedColumn?>();
        for (var column = 0; column < TravelsViewTable.ColumnCount; column++)
        {
            var draw = frame.Columns[column];
            Assert.Equal(column, draw.Column);
            Assert.Equal(18 * column, draw.X);
            Assert.Equal(Math.Min(18, 176 - 18 * column), draw.VisibleWidth);
            var want = expected[column];
            if (want is null)
            {
                if (draw.Hit is not null)
                {
                    Assert.Fail($"Column {column}: expected nothing, drew {draw.Hit}.");
                }

                columns.Add(null);
                continue;
            }

            var hit = draw.Hit;
            Assert.NotNull(hit);
            var drawn = new Hit(hit.RowNumber, hit.Piece, hit.Picture, hit.SourceStart, hit.SecondHalf, hit.Gate,
                hit.Mirrored);
            if (drawn != want)
            {
                Assert.Fail($"Column {column}: expected {want}, drew {drawn}.");
            }

            var top = 0;
            if (want.Gate)
            {
                top = 8;
            }

            Assert.Equal(top, hit.Top);
            columns.Add(new TravelsViewTestPictures.ExpectedColumn(want.Picture, want.Start, want.Mirrored, top));
        }

        var expectedFrame = TravelsViewTestPictures.ExpectedFrame(pictures, floor, columns);
        var actual = frame.Rgba.Span;
        Assert.Equal(expectedFrame.Length, actual.Length);
        for (var i = 0; i < expectedFrame.Length; i++)
        {
            if (expectedFrame[i] != actual[i])
            {
                var pixel = i / 4;
                Assert.Fail($"Pixel ({pixel % 176}, {pixel / 176}) byte {i % 4}: expected {expectedFrame[i]}, " +
                            $"drew {actual[i]}.");
            }
        }

        return frame;
    }

    /// <summary>One pixel of a frame.</summary>
    private static (byte R, byte G, byte B, byte A) Pixel(TravelsViewFrame frame, int x, int y)
    {
        var at = 4 * (y * 176 + x);
        var rgba = frame.Rgba.Span;
        return (rgba[at], rgba[at + 1], rgba[at + 2], rgba[at + 3]);
    }

    /// <summary>One expected column: the row number, piece, picture, source start, half, gate and direction.</summary>
    /// <param name="Row">The row number, 1 to 6.</param>
    /// <param name="Piece">The piece.</param>
    /// <param name="Picture">The picture.</param>
    /// <param name="Start">The source start.</param>
    /// <param name="Second">Whether the second half is drawn.</param>
    /// <param name="Gate">Whether it is a gate.</param>
    /// <param name="Mirrored">Whether it is read right to left.</param>
    private sealed record Hit(int Row, int Piece, string Picture, int Start, bool Second, bool Gate, bool Mirrored);
}
