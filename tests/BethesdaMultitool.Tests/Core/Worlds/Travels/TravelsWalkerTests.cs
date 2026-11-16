using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The steps of the Faithful walk (<see cref="TravelsWalker" />) over hand-written grids on the two-arm graph of
///     <see cref="TravelsWorldTestData" />: the hub links north to map 2 and east to map 20, map 2 north to map 3 and
///     south to the hub, map 20 west to the hub (rows N, E, S, W: hub 2, 20, -1, -1; map 2 3, 21, 1, -1; map 20 21, -1,
///     -1, 1).
/// </summary>
/// <remarks>
///     <para>
///         <b>The grids</b> (every cell rock but those named): the hub (19 x 19) open on column 9 and row 9 and at
///         (10, 2), (12, 14) and (13, 6), a person (32) at (8, 14), its object grid its walls' grid; map 2 open on
///         column 17 rows 26 to 34 and at (16, 27), (16, 28), (18, 30) and (17, 0), the special cell (8) at (16, 30),
///         its object grid adding a monster (2) at (17, 27) and a chest (16) at (18, 30); map 3 open at (17, 34) only;
///         map 20 open on row 17 columns 0 to 4 and at (0, 3). Asymmetric: (10, 2) mirrored is (8, 2) and transposed
///         (2, 10), both rock; (8, 14) mirrored is (10, 14), rock.
///     </para>
///     <para>
///         <b>Expected values</b>, worked by hand from the specifications (TestOutput/mobile-20261111/TRAVELS-3D/spec/
///         S5-edges-gates.md 2.1, 2.3 and 5; S7-walk.md 1.2, 2.1, 2.2 and 3.3), each test naming its cases (E1 to
///         E25): a forward step one cell along the facing (north y - 1), a back step one cell
///         against it with the facing kept, a right turn facing + 1 (4 wraps to 1); across an edge the row's map, the
///         crossed coordinate 0 or the last, the other moved by +8 into a dungeon from the hub and -8 into the hub; rock
///         always refuses, a person and a monster only while the objects are shown; bit 8 sends a forward or back step
///         to Stormhold's camp (12, 14) north or Dawnstar's town (13, 6) west.
///     </para>
/// </remarks>
public sealed class TravelsWalkerTests
{
    private const bool Shown = true;
    private const bool Hidden = false;
    private const int Dungeon = TravelsDungeonLayout.DungeonSize;
    private const int Hub = TravelsDungeonLayout.HubSize;

    // The right turn and the left turn from facings 1 to 4 (S5 2.3 item 1: right is facing + 1, 4 wraps to 1).
    private static readonly int[] RightTurns = [2, 3, 4, 1];
    private static readonly int[] LeftTurns = [4, 1, 2, 3];

    private static readonly (int X, int Y, TravelsCellBits Value)[] MapThreeCells = [(17, 34, TravelsCellBits.Open)];
    private static readonly (int X, int Y, TravelsCellBits Value)[] NoCells = [];

    private static readonly TravelsDungeonLayout Layout = TravelsDungeonLayout.Build(TravelsWorldTestData.Graph());

    /// <summary>
    ///     E4: from (9, 9) a right turn goes N, E, S, W round to N, a left turn the other way, the cell kept. Control: a
    ///     right turn as facing - 1 gives W from N.
    /// </summary>
    [Fact]
    public void Turns_GoClockwiseForTheRightTurn()
    {
        var walker = Walker(BethesdaGame.Stormhold);
        for (var facing = 1; facing <= 4; facing++)
        {
            AssertStep(walker.Step(S(1, 9, 9, facing), TravelsWalkAction.TurnRight, Shown),
                S(1, 9, 9, RightTurns[facing - 1]), TravelsWalkRefusal.None);
            AssertStep(walker.Step(S(1, 9, 9, facing), TravelsWalkAction.TurnLeft, Shown),
                S(1, 9, 9, LeftTurns[facing - 1]), TravelsWalkRefusal.None);
        }
    }

    /// <summary>
    ///     E5: (9, 9) north: forward (9, 8), back (9, 10); east: forward (10, 9), back (8, 9); south forward (9, 10);
    ///     west forward (8, 9); the facing kept every time. Control: forward and back swapped gives (9, 10) for the first.
    /// </summary>
    [Fact]
    public void ForwardAndBack_MoveAlongTheFacing()
    {
        var walker = Walker(BethesdaGame.Stormhold);
        AssertMoved(walker.Step(S(1, 9, 9, 1), TravelsWalkAction.Forward, Shown), S(1, 9, 8, 1));
        AssertMoved(walker.Step(S(1, 9, 9, 1), TravelsWalkAction.Back, Shown), S(1, 9, 10, 1));
        AssertMoved(walker.Step(S(1, 9, 9, 2), TravelsWalkAction.Forward, Shown), S(1, 10, 9, 2));
        AssertMoved(walker.Step(S(1, 9, 9, 2), TravelsWalkAction.Back, Shown), S(1, 8, 9, 2));
        AssertMoved(walker.Step(S(1, 9, 9, 3), TravelsWalkAction.Forward, Shown), S(1, 9, 10, 3));
        AssertMoved(walker.Step(S(1, 9, 9, 4), TravelsWalkAction.Forward, Shown), S(1, 8, 9, 4));
    }

    /// <summary>
    ///     (9, 2) east forward enters (10, 2); (10, 2) east forward meets (11, 2), rock: refused, nothing moves; (9, 2)
    ///     west forward meets (8, 2), rock: refused. Controls: a step into rock accepted; a mirrored grid accepts the west
    ///     step and refuses the east one.
    /// </summary>
    [Fact]
    public void Rock_RefusesAndNothingMoves()
    {
        var walker = Walker(BethesdaGame.Stormhold);
        AssertMoved(walker.Step(S(1, 9, 2, 2), TravelsWalkAction.Forward, Shown), S(1, 10, 2, 2));
        AssertStep(walker.Step(S(1, 10, 2, 2), TravelsWalkAction.Forward, Shown), S(1, 10, 2, 2),
            TravelsWalkRefusal.Rock);
        AssertStep(walker.Step(S(1, 9, 2, 4), TravelsWalkAction.Forward, Shown), S(1, 9, 2, 4),
            TravelsWalkRefusal.Rock);
    }

    /// <summary>
    ///     E13 and E13h: (9, 14) west forward meets the person at (8, 14): refused while the objects are shown, entered
    ///     while they are hidden (an app choice: the picture draws no person then). Controls: a person blocking while
    ///     hidden stays at (9, 14); a person accepted while shown gives (8, 14).
    /// </summary>
    [Fact]
    public void Person_BlocksOnlyWhileTheObjectsAreShown()
    {
        var walker = Walker(BethesdaGame.Stormhold);
        AssertStep(walker.Step(S(1, 9, 14, 4), TravelsWalkAction.Forward, Shown), S(1, 9, 14, 4),
            TravelsWalkRefusal.Person);
        AssertStep(walker.Step(S(1, 9, 14, 4), TravelsWalkAction.Forward, Hidden), S(1, 8, 14, 4),
            TravelsWalkRefusal.None);
    }

    /// <summary>
    ///     E25: standing on the monster's cell (17, 27) of map 2 facing north with the objects shown, a forward step to
    ///     (17, 26), open, is accepted: a step tests its target, not its own cell. Control: a step that tested its own
    ///     cell (the turn's rule) would be refused as a monster and stay at (17, 27).
    /// </summary>
    [Fact]
    public void Step_LeavesAMonstersCell()
    {
        var walker = Walker(BethesdaGame.Stormhold);
        AssertStep(walker.Step(S(2, 17, 27, 1), TravelsWalkAction.Forward, Shown), S(2, 17, 26, 1),
            TravelsWalkRefusal.None);
    }

    /// <summary>
    ///     E9 to E12: from (17, 28) of map 2 north, forward meets the monster at (17, 27): refused while shown, entered
    ///     while hidden; on (17, 27) a right turn tests the own cell (S7 2.2 finding K7): refused while shown, E while
    ///     hidden. Controls: a monster accepted while shown gives (17, 27) for E9; refused while hidden stays for E10.
    /// </summary>
    [Fact]
    public void Monster_BlocksOnlyWhileTheObjectsAreShown()
    {
        var walker = Walker(BethesdaGame.Stormhold);
        AssertStep(walker.Step(S(2, 17, 28, 1), TravelsWalkAction.Forward, Shown), S(2, 17, 28, 1),
            TravelsWalkRefusal.Monster);
        AssertStep(walker.Step(S(2, 17, 28, 1), TravelsWalkAction.Forward, Hidden), S(2, 17, 27, 1),
            TravelsWalkRefusal.None);
        AssertStep(walker.Step(S(2, 17, 27, 1), TravelsWalkAction.TurnRight, Shown), S(2, 17, 27, 1),
            TravelsWalkRefusal.Monster);
        AssertStep(walker.Step(S(2, 17, 27, 1), TravelsWalkAction.TurnRight, Hidden), S(2, 17, 27, 2),
            TravelsWalkRefusal.None);
    }

    /// <summary>
    ///     E14: from (17, 30) of map 2 east, forward enters the chest's cell (18, 30) with the objects shown (S7 2.1: a
    ///     chest does not block). Control: a chest that blocked stays at (17, 30).
    /// </summary>
    [Fact]
    public void Chest_IsEntered()
    {
        var walker = Walker(BethesdaGame.Stormhold);
        AssertStep(walker.Step(S(2, 17, 30, 2), TravelsWalkAction.Forward, Shown), S(2, 18, 30, 2),
            TravelsWalkRefusal.None);
    }

    /// <summary>
    ///     The hub's edges: E18 (9, 0) north forward: map 2 (9 + 8, 35 - 1) = (17, 34) north; E2 (18, 9) east forward:
    ///     map 20 (0, 9 + 8) = (0, 17) east; E20 (9, 18) south forward and (0, 9) west forward: the row names no map,
    ///     refused; (9, 0) south back: map 2 (17, 34) facing south. Controls: the shift left out gives map 20 (0, 9),
    ///     rock; the wrong sign (0, 1), rock; a missing neighbor accepted.
    /// </summary>
    [Fact]
    public void TheHubsEdges_TakeTheShift()
    {
        var walker = Walker(BethesdaGame.Stormhold);
        AssertStep(walker.Step(S(1, 9, 0, 1), TravelsWalkAction.Forward, Shown), S(2, 17, 34, 1),
            TravelsWalkRefusal.None);
        AssertStep(walker.Step(S(1, 18, 9, 2), TravelsWalkAction.Forward, Shown), S(20, 0, 17, 2),
            TravelsWalkRefusal.None);
        AssertStep(walker.Step(S(1, 9, 18, 3), TravelsWalkAction.Forward, Shown), S(1, 9, 18, 3),
            TravelsWalkRefusal.NoMapBeyond);
        AssertStep(walker.Step(S(1, 0, 9, 4), TravelsWalkAction.Forward, Shown), S(1, 0, 9, 4),
            TravelsWalkRefusal.NoMapBeyond);
        AssertStep(walker.Step(S(1, 9, 0, 3), TravelsWalkAction.Back, Shown), S(2, 17, 34, 3),
            TravelsWalkRefusal.None);
    }

    /// <summary>
    ///     A dungeon's edges into the hub: E1 (S5 probe P10) map 20 (0, 17) west forward: the hub (19 - 1, 17 - 8) =
    ///     (18, 9) west; E19 map 2 (17, 34) north, two right turns, then forward: the hub (17 - 8, 0) = (9, 0) south; E21
    ///     map 20 (0, 3) west forward: the hub's (18, -5), outside it: refused. Control: +8 into the hub gives (18, 25),
    ///     outside the hub, refused instead of (18, 9).
    /// </summary>
    [Fact]
    public void ADungeonsEdges_TakeTheShift()
    {
        var walker = Walker(BethesdaGame.Stormhold);
        AssertStep(walker.Step(S(20, 0, 17, 4), TravelsWalkAction.Forward, Shown), S(1, 18, 9, 4),
            TravelsWalkRefusal.None);

        var turned = walker.Step(S(2, 17, 34, 1), TravelsWalkAction.TurnRight, Shown);
        AssertStep(turned, S(2, 17, 34, 2), TravelsWalkRefusal.None);
        turned = walker.Step(turned.State, TravelsWalkAction.TurnRight, Shown);
        AssertStep(turned, S(2, 17, 34, 3), TravelsWalkRefusal.None);
        AssertStep(walker.Step(turned.State, TravelsWalkAction.Forward, Shown), S(1, 9, 0, 3),
            TravelsWalkRefusal.None);

        AssertStep(walker.Step(S(20, 0, 3, 4), TravelsWalkAction.Forward, Shown), S(20, 0, 3, 4),
            TravelsWalkRefusal.NoCellBeyond);
    }

    /// <summary>
    ///     E24: map 2 (17, 0) north forward: map 2's row names map 3 there, two dungeons, so no shift (S5 2.1): map 3
    ///     (17, 34) north. Control: a shift of +8 whenever the map entered is a dungeon gives (25, 34), rock, and stays.
    /// </summary>
    [Fact]
    public void TwoDungeons_CrossWithoutTheShift()
    {
        var walker = Walker(BethesdaGame.Stormhold);
        AssertStep(walker.Step(S(2, 17, 0, 1), TravelsWalkAction.Forward, Shown), S(3, 17, 34, 1),
            TravelsWalkRefusal.None);
    }

    /// <summary>
    ///     E3: (17, 9) of the hub east, three forward steps: (18, 9); map 20 (0, 17); map 20 (1, 17), each accepted, in
    ///     both games. A consistency check, labeled so: no plain implementation of the one-cell rule ends elsewhere. The
    ///     sampler's own reading at distance 2 (Stormhold clamps to (0, 17), S5 probe P8) is told apart by the refusals
    ///     of <see cref="TheHubsEdges_TakeTheShift" /> and <see cref="ADungeonsEdges_TakeTheShift" />, where the sampler
    ///     reads rock and refuses nothing.
    /// </summary>
    /// <param name="dawnstar">The game.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThreeStepsEast_WalkIntoTheNeighbor(bool dawnstar)
    {
        var game = Game(dawnstar);
        var walker = Walker(game);
        var first = walker.Step(new TravelsWalkState(game, 1, 17, 9, 2), TravelsWalkAction.Forward, Shown);
        AssertStep(first, new TravelsWalkState(game, 1, 18, 9, 2), TravelsWalkRefusal.None);
        var second = walker.Step(first.State, TravelsWalkAction.Forward, Shown);
        AssertStep(second, new TravelsWalkState(game, 20, 0, 17, 2), TravelsWalkRefusal.None);
        var third = walker.Step(second.State, TravelsWalkAction.Forward, Shown);
        AssertStep(third, new TravelsWalkState(game, 20, 1, 17, 2), TravelsWalkRefusal.None);
    }

    /// <summary>
    ///     E6 (9, 2) north, sidestep right: turn E, (10, 2) open, turn back N: (10, 2) north. E7 (9, 5) north, sidestep
    ///     left: turn W, (8, 5) rock, turn back: (9, 5) north, refused as rock. E8 the same to the right. Map 2 (17, 30)
    ///     north, sidestep right with the objects shown: turn E, the chest's (18, 30), turn back: (18, 30) north. E23
    ///     (9, 2) south, sidestep left: a left turn from S is E, (10, 2), the right turn back to S: (10, 2) south.
    ///     Controls: a sidestep without its turn back ends E (E6) or W (E7); a sidestep in world directions (key 4
    ///     always x - 1) tries (8, 2) in E23, rock, and stays.
    /// </summary>
    [Fact]
    public void Sidesteps_KeepTheFacing()
    {
        var walker = Walker(BethesdaGame.Stormhold);
        AssertStep(walker.Step(S(1, 9, 2, 1), TravelsWalkAction.SidestepRight, Shown), S(1, 10, 2, 1),
            TravelsWalkRefusal.None);
        AssertStep(walker.Step(S(1, 9, 5, 1), TravelsWalkAction.SidestepLeft, Shown), S(1, 9, 5, 1),
            TravelsWalkRefusal.Rock);
        AssertStep(walker.Step(S(1, 9, 5, 1), TravelsWalkAction.SidestepRight, Shown), S(1, 9, 5, 1),
            TravelsWalkRefusal.Rock);
        AssertStep(walker.Step(S(2, 17, 30, 1), TravelsWalkAction.SidestepRight, Shown), S(2, 18, 30, 1),
            TravelsWalkRefusal.None);
        AssertStep(walker.Step(S(1, 9, 2, 3), TravelsWalkAction.SidestepLeft, Shown), S(1, 10, 2, 3),
            TravelsWalkRefusal.None);
    }

    /// <summary>
    ///     Map 2's (17, 27) north with the objects shown, sidestep right: the first turn tests its own cell, the
    ///     monster's, and is refused, so the walk still faces north; the forward step enters (17, 26), open; the left
    ///     turn back from north faces west: (17, 26) west, reported as the first turn's refusal (Monster), since the
    ///     forward step and the turn back refused nothing. Inferred, as the design reads S7 2.2: the composite runs on
    ///     after a refused first turn (design Open 17). Controls: a sidestep that stops after a refused first turn
    ///     stays at (17, 27) north; one that reports only the forward step's refusal gives None.
    /// </summary>
    [Fact]
    public void Sidestep_WhoseFirstTurnIsRefused_RunsOn()
    {
        var walker = Walker(BethesdaGame.Stormhold);
        AssertStep(walker.Step(S(2, 17, 27, 1), TravelsWalkAction.SidestepRight, Shown), S(2, 17, 26, 4),
            TravelsWalkRefusal.Monster);
    }

    /// <summary>
    ///     E15 and E16: map 2 (17, 30) west forward, and east back, both target the special cell (16, 30): Stormhold
    ///     ends in the camp (12, 14) north, Dawnstar in the town (13, 6) west, warped (S7 3.3). A turn on the special cell
    ///     itself, (16, 30) north turning right, warps nothing. Controls: a warp on turns; the other game's destination.
    /// </summary>
    /// <param name="dawnstar">The game.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Warp_SendsTheWalkToTheHub(bool dawnstar)
    {
        var game = Game(dawnstar);
        var walker = Walker(game);
        var expected = new TravelsWalkState(game, 1, 12, 14, 1);
        if (dawnstar)
        {
            expected = new TravelsWalkState(game, 1, 13, 6, 4);
        }

        var forward = walker.Step(new TravelsWalkState(game, 2, 17, 30, 4), TravelsWalkAction.Forward, Shown);
        AssertStep(forward, expected, TravelsWalkRefusal.None);
        Assert.True(forward.Warped);
        var back = walker.Step(new TravelsWalkState(game, 2, 17, 30, 2), TravelsWalkAction.Back, Shown);
        AssertStep(back, expected, TravelsWalkRefusal.None);
        Assert.True(back.Warped);

        var turn = walker.Step(new TravelsWalkState(game, 2, 16, 30, 1), TravelsWalkAction.TurnRight, Shown);
        AssertStep(turn, new TravelsWalkState(game, 2, 16, 30, 2), TravelsWalkRefusal.None);
        Assert.False(turn.Warped);
    }

    /// <summary>
    ///     E17: map 2 (17, 30) north, sidestep left: the left turn faces W and the forward step enters the special cell.
    ///     Stormhold then runs the right turn at the camp (its own cell (12, 14) open): (12, 14) east; Dawnstar skips it
    ///     (S7 1.2 finding K1): (13, 6) west. Control: Dawnstar's skip applied to Stormhold gives (12, 14) north.
    /// </summary>
    /// <param name="dawnstar">The game.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SidestepOntoTheWarp_EndsAsEachGameEnds(bool dawnstar)
    {
        var game = Game(dawnstar);
        var walker = Walker(game);
        var expected = new TravelsWalkState(game, 1, 12, 14, 2);
        if (dawnstar)
        {
            expected = new TravelsWalkState(game, 1, 13, 6, 4);
        }

        var step = walker.Step(new TravelsWalkState(game, 2, 17, 30, 1), TravelsWalkAction.SidestepLeft, Shown);
        AssertStep(step, expected, TravelsWalkRefusal.None);
        Assert.True(step.Warped);
    }

    /// <summary>
    ///     E22: around map 2's (17, 27) with the objects shown its own cell holds the monster; at distance 1 lie (17, 26),
    ///     (16, 27) and (17, 28), and rows before columns take (17, 26) of row 26 first; with the objects hidden the cell
    ///     itself (distance 0). Map 4, every cell rock, has no cell to stand in: refused. Controls: a column-first
    ///     scan gives (16, 27); a scan that returns its start when it finds nothing gives (4, 0, 0), no refusal.
    /// </summary>
    [Fact]
    public void Nearest_ScansRowsBeforeColumns()
    {
        var walker = Walker(BethesdaGame.Stormhold);
        Assert.Equal<TravelsWalkState>(S(2, 17, 26, 1), walker.Nearest(S(2, 17, 27, 1), Shown));
        Assert.Equal<TravelsWalkState>(S(2, 17, 27, 1), walker.Nearest(S(2, 17, 27, 1), Hidden));
        var none = Assert.Throws<InvalidDataException>(() => walker.Nearest(S(4, 0, 0, 1), Shown));
        Assert.StartsWith("Map 4 has no cell to stand in", none.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A 35-cell grid for the hub, 36 grids, a layout that does not place (the hub's row naming map 40 beyond its
    ///     north edge, past the 37 maps) and another game are refused. Control: a constructor without the size check
    ///     accepts the 35-cell hub.
    /// </summary>
    [Fact]
    public void Constructor_RefusesWhatTheRulesCannotUse()
    {
        var wrongHub = Walls();
        wrongHub[0] = Grid(Dungeon, NoCells);
        Assert.Throws<ArgumentException>(() => new TravelsWalker(BethesdaGame.Stormhold, Layout, wrongHub, Objects()));

        var extra = Walls();
        extra.Add(Grid(Dungeon, NoCells));
        Assert.Throws<ArgumentException>(() => new TravelsWalker(BethesdaGame.Stormhold, Layout, extra, Objects()));

        var rows = TravelsWorldTestData.TwoArmRows();
        rows[0][0] = 40;
        var unplaced = TravelsDungeonLayout.Build(TravelsWorldTestData.Graph(rows));
        Assert.False(unplaced.IsPlaced);
        var notPlaced = Assert.Throws<ArgumentException>(() =>
            new TravelsWalker(BethesdaGame.Stormhold, unplaced, Walls(), Objects()));
        Assert.StartsWith("The layout does not place on one plane", notPlaced.Message, StringComparison.Ordinal);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new TravelsWalker(BethesdaGame.Arena, Layout, Walls(), Objects()));
    }

    /// <summary>
    ///     A state outside its map ((19, 0) of the 19-cell hub), a facing of 5 and a Dawnstar state on a Stormhold walker
    ///     are refused (argument checks).
    /// </summary>
    [Fact]
    public void Step_RefusesAStateOutsideItsMap()
    {
        var walker = Walker(BethesdaGame.Stormhold);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            walker.Step(S(1, 19, 0, 1), TravelsWalkAction.Forward, Shown));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            walker.Step(S(1, 9, 9, 5), TravelsWalkAction.Forward, Shown));
        Assert.Throws<ArgumentException>(() =>
            walker.Step(new TravelsWalkState(BethesdaGame.Dawnstar, 1, 9, 9, 1), TravelsWalkAction.Forward, Shown));
    }

    /// <summary>A Stormhold state.</summary>
    private static TravelsWalkState S(int mapId, int x, int y, int facing)
    {
        return new TravelsWalkState(BethesdaGame.Stormhold, mapId, x, y, facing);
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

    /// <summary>A step's state and refusal.</summary>
    private static void AssertStep(TravelsWalkStep step, TravelsWalkState expected, TravelsWalkRefusal refusal)
    {
        Assert.Equal<TravelsWalkState>(expected, step.State);
        Assert.Equal(refusal, step.Refusal);
    }

    /// <summary>An accepted step's state.</summary>
    private static void AssertMoved(TravelsWalkStep step, TravelsWalkState expected)
    {
        AssertStep(step, expected, TravelsWalkRefusal.None);
    }

    /// <summary>A walker of a game over the fixture's grids.</summary>
    private static TravelsWalker Walker(BethesdaGame game)
    {
        return new TravelsWalker(game, Layout, Walls(), Objects());
    }

    /// <summary>Every map's walls' grid (see the type remarks).</summary>
    private static List<TravelsInteriorGrid> Walls()
    {
        var grids = new List<TravelsInteriorGrid>(TravelsGeometryTable.RowCount);
        for (var id = 1; id <= TravelsGeometryTable.RowCount; id++)
        {
            grids.Add(id switch
            {
                1 => Grid(Hub, HubCells()),
                2 => Grid(Dungeon, MapTwoWalls()),
                3 => Grid(Dungeon, MapThreeCells),
                20 => Grid(Dungeon, MapTwentyCells()),
                _ => Grid(Dungeon, NoCells)
            });
        }

        return grids;
    }

    /// <summary>Every map's object grid: map 2's with its monster and chest, every other map's walls' grid.</summary>
    private static List<TravelsInteriorGrid> Objects()
    {
        var grids = Walls();
        grids[1] = Grid(Dungeon, MapTwoObjects());
        return grids;
    }

    /// <summary>The hub's open cells and its person.</summary>
    private static (int X, int Y, TravelsCellBits Value)[] HubCells()
    {
        var cells = new List<(int X, int Y, TravelsCellBits Value)>();
        for (var k = 0; k < Hub; k++)
        {
            cells.Add((9, k, TravelsCellBits.Open));
            cells.Add((k, 9, TravelsCellBits.Open));
        }

        cells.Add((10, 2, TravelsCellBits.Open));
        cells.Add((12, 14, TravelsCellBits.Open));
        cells.Add((13, 6, TravelsCellBits.Open));
        cells.Add((8, 14, TravelsCellBits.Person));
        return [.. cells];
    }

    /// <summary>Map 2's open cells and its special cell.</summary>
    private static (int X, int Y, TravelsCellBits Value)[] MapTwoWalls()
    {
        var cells = new List<(int X, int Y, TravelsCellBits Value)>();
        for (var y = 26; y < Dungeon; y++)
        {
            cells.Add((17, y, TravelsCellBits.Open));
        }

        cells.Add((16, 27, TravelsCellBits.Open));
        cells.Add((16, 28, TravelsCellBits.Open));
        cells.Add((18, 30, TravelsCellBits.Open));
        cells.Add((17, 0, TravelsCellBits.Open));
        cells.Add((16, 30, TravelsCellBits.Warp));
        return [.. cells];
    }

    /// <summary>Map 2's walls with its monster and its chest.</summary>
    private static (int X, int Y, TravelsCellBits Value)[] MapTwoObjects()
    {
        var cells = new List<(int X, int Y, TravelsCellBits Value)>(MapTwoWalls())
        {
            (17, 27, TravelsCellBits.Monster),
            (18, 30, TravelsCellBits.Chest)
        };
        return [.. cells];
    }

    /// <summary>Map 20's open cells.</summary>
    private static (int X, int Y, TravelsCellBits Value)[] MapTwentyCells()
    {
        var cells = new List<(int X, int Y, TravelsCellBits Value)>();
        for (var x = 0; x <= 4; x++)
        {
            cells.Add((x, 17, TravelsCellBits.Open));
        }

        cells.Add((0, 3, TravelsCellBits.Open));
        return [.. cells];
    }

    /// <summary>A square grid of rock with the given cells written, in the engine's order (byte size x + y).</summary>
    private static TravelsInteriorGrid Grid(int size, (int X, int Y, TravelsCellBits Value)[] cells)
    {
        var bytes = new byte[size * size];
        Array.Fill(bytes, (byte)TravelsCellBits.Rock);
        foreach (var (x, y, value) in cells)
        {
            bytes[TravelsInteriorGrid.Offset(size, x, y)] = (byte)value;
        }

        return new TravelsInteriorGrid(size, bytes);
    }
}
