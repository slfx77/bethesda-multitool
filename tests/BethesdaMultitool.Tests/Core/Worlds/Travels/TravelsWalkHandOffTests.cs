using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Worlds.Travels;
using Slfx77.Multitool.Core.Presentation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The doorway hand-off of the free 3D walk (design d20 D25): its table (<see cref="TravelsHandOffTable" />), its
///     planner (<see cref="TravelsWalkHandOff" />), the camera it carries
///     (<see cref="TravelsLensCarryRules.Carried" />, the hand-off branch of
///     <see cref="TravelsLensCarryRules.Decide" />) and the lens landing that refuses a hub corner square. Every
///     expected value was worked out by hand from the rules (and by the contract's model of them), never by a second
///     implementation in the test.
/// </summary>
/// <remarks>
///     <para>
///         <b>Fixtures</b>, in layout cells (a world point of cell (u, v)'s middle is (144 u + 72, y, 144 v + 72)).
///         The two-arm graph of <see cref="TravelsWorldTestData" />: the hub (map 1, 19 cells) at (8, 8), map 2 at
///         (0, -35), map 3 at (0, -70), map 4 at (0, -105), map 20 at (35, 0), map 21 at (35, -35), map 22 at
///         (35, -70). A map's step-rule place in a scene: flush beyond a dungeon's edge; 8 cells nearer beyond a hub
///         edge (map 2 at (0, -27) and map 20 at (27, 0) in the hub's scene, the hub at (8, 0) in map 2's and at
///         (16, 8) in map 20's). Grids are rock with the listed cells open; "column 17" is (17, 0) to (17, 34).
///     </para>
///     <para>
///         S1, map 2's scene: map 2, map 3 (column 17 each) and the hub (column 9); map 3's own scene adds map 4 north
///         (open (17, 30) to (17, 34), its return passage). S2, the hub's scene: the hub, map 2 (column 17) and map 20
///         (rock). S3, the hub's corner: map 2 open only at (26, 34) and (27, 34), every other map rock. S4, maps 2 and
///         21 side by side (map 2 open (30..34, 0), map 21 (0, 0) and (1, 0), map 22 (0, 34)). S5 to S7, a one-way map
///         3 beyond map 2's north edge whose own scene puts a synthetic map 30 across its south edge (open (17, 0), S5;
///         open (18, 0), S6) or nothing (S7).
///     </para>
/// </remarks>
public sealed class TravelsWalkHandOffTests
{
    private const string MapOne = "travels/dungeon/1";
    private const string MapTwo = "travels/dungeon/2";
    private const string MapThree = "travels/dungeon/3";
    private const string MapFive = "travels/dungeon/5";
    private const float Eye = 111.972f;

    private static readonly CameraLens Lens = CameraLens.Perspective(1, 1, 100_000);
    private static readonly CameraNavigationLimits Limits = new(0.01, 100_000, 0.01f, 100_000);

    // The neighbor records: edge, map, size, step-rule place, layout place, shift, reciprocal.
    private static readonly TravelsSceneNeighbor MapThreeNorth = new(TravelsEdge.North, 3, 35, 0, -70, 0, -70, 0, true);
    private static readonly TravelsSceneNeighbor HubSouth = new(TravelsEdge.South, 1, 19, 8, 0, 8, 8, -8, true);
    private static readonly TravelsSceneNeighbor MapTwoNorthOfHub =
        new(TravelsEdge.North, 2, 35, 0, -27, 0, -35, 8, true);
    private static readonly TravelsSceneNeighbor MapTwentyEastOfHub =
        new(TravelsEdge.East, 20, 35, 27, 0, 35, 0, 8, true);
    private static readonly TravelsSceneNeighbor OneWayMapThree = MapThreeNorth with { Reciprocal = false };

    private static readonly TravelsInteriorGrid Rock35 = Grid(35);
    private static readonly TravelsInteriorGrid Rock19 = Grid(19);
    private static readonly TravelsInteriorGrid Column17 = Grid(35, Column(17, 0, 34));
    private static readonly TravelsInteriorGrid HubColumn9 = Grid(19, Column(9, 0, 18));
    private static readonly TravelsInteriorGrid MapFourReturn = Grid(35, Column(17, 30, 34));

    /// <summary>
    ///     S1: one target per neighbor, map 3 then the hub. Map 3's trigger cells are (16, 0), (17, 0) and (18, 0),
    ///     beside its onward passage into map 4, which map 2's scene does not walk; its translation is zero (flush
    ///     dungeons), its place (0, -70), its size 35; its own scene walks map 4's (17, 34) at (17, -71) but not the
    ///     rock (16, 34) at (16, -71), walks map 2's (17, 0) at (17, -35), and the bit at (17, -72) (map 4's open
    ///     (17, 33)) lies outside the window. The hub's own scene walks nothing map 2's does not: no trigger, and a
    ///     translation of 8 cells south, (0, 0, 1152). Control that must fail: (17, 1), two cells from map 4, is no
    ///     trigger (a rule that took every cell of a neighbor would make it one).
    /// </summary>
    [Fact]
    public void Build_FindsTheTriggerCellsBesideTheOnwardPassage()
    {
        var table = MapTwoScene();

        Assert.Equal([3, 1], table.Targets.Select(static target => target.MapId));
        var mapThree = table.Targets[0];
        Assert.Equal([(16, 0), (17, 0), (18, 0)], Triggers(mapThree));
        Assert.Equal(3, mapThree.TriggerCount);
        Assert.Equal(Vector3.Zero, mapThree.Translation);
        Assert.Equal((0, -70, 35), (mapThree.OriginX, mapThree.OriginY, mapThree.Size));
        Assert.True(mapThree.IsWalked(17, -71));
        Assert.False(mapThree.IsWalked(16, -71));
        Assert.True(mapThree.IsWalked(17, -35));
        Assert.False(mapThree.IsWalked(17, -72));
        Assert.False(mapThree.IsTrigger(17, 1));

        var hub = table.Targets[1];
        Assert.Equal(0, hub.TriggerCount);
        Assert.Equal(new Vector3(0, 0, 1152), hub.Translation);
        Assert.Equal((8, 0, 19), (hub.OriginX, hub.OriginY, hub.Size));
    }

    /// <summary>
    ///     S1: an eye in map 3's (17, 0) at (2520, h, -10008) hands off to map 3 with no translation; two cells on, at
    ///     (2520, h, -9720), and in map 2 at (2520, h, -2520), nothing. S2: in the hub's scene map 2's trigger cells
    ///     are (16, 0), (17, 0) and (18, 0) (map 3 lies beyond them in map 2's own scene), map 20 has none, and an eye
    ///     in map 2's (17, 0) at (2520, h, -3816) hands off to map 2 with (0, 0, -1152), 8 cells north onto its layout
    ///     place.
    ///     Control that must fail: a translation taken as the step-rule place less the layout place gives
    ///     (0, 0, 1152).
    /// </summary>
    [Fact]
    public void Next_HandsOffAtTheOnwardPassage_WithTheTranslation()
    {
        var planner = new TravelsWalkHandOff();
        var mapTwoScene = MapTwoScene();

        AssertHandOff(3, Vector3.Zero, Walk(planner, mapTwoScene, 2520, -10008));
        Assert.Null(Walk(planner, mapTwoScene, 2520, -9720));
        Assert.Null(Walk(planner, mapTwoScene, 2520, -2520));

        var hubScene = TravelsHandOffTable.Build(
            [Part(1, 8, 8, HubColumn9), Part(2, 0, -27, Column17), Part(20, 27, 0, Rock35)],
            [
                new TravelsHandOffNeighbor(MapTwoNorthOfHub,
                    [Part(2, 0, -35, Column17), Part(3, 0, -70, Column17), Part(1, 8, 0, HubColumn9)]),
                new TravelsHandOffNeighbor(MapTwentyEastOfHub, [Part(20, 35, 0, Rock35), Part(1, 16, 8, HubColumn9)])
            ]);
        Assert.Equal([(16, 0), (17, 0), (18, 0)], Triggers(hubScene.Targets[0]));
        Assert.Equal(0, hubScene.Targets[1].TriggerCount);
        AssertHandOff(2, new Vector3(0, 0, -1152), Walk(new TravelsWalkHandOff(), hubScene, 2520, -3816));
    }

    /// <summary>
    ///     S3: the hub's scene puts map 2 and map 20 on the same 8 x 8 cells at its north-east corner (x 27 to 34, y 0
    ///     to 7), where the walk does not stand. Map 2's open (27, 34) lies there, so its own scene, which has no
    ///     overlap, walks a cell the hub's does not: map 2's cells (26, 33) and (26, 34), which map 2 alone covers,
    ///     hand off, and an eye in (26, 34) at (3816, 50, 1080) opens map 2 with (0, 0, -1152). Control that must
    ///     fail, from production output only: the same table built without map 20 (the corner then held by map 2
    ///     alone, so the hub's scene walks map 2's (27, 34) too) has no trigger cell and gives nothing there: the
    ///     overlap refusal is what makes the trigger.
    /// </summary>
    [Fact]
    public void Next_BesideAHubCornerSquare_OpensTheMapWalkedIn()
    {
        var corner = Grid(35, (26, 34), (27, 34));
        var mapTwoOwn = new TravelsHandOffNeighbor(MapTwoNorthOfHub,
            [Part(2, 0, -35, corner), Part(3, 0, -70, Rock35), Part(1, 8, 0, Rock19)]);
        var mapTwentyOwn = new TravelsHandOffNeighbor(MapTwentyEastOfHub,
            [Part(20, 35, 0, Rock35), Part(1, 16, 8, Rock19)]);
        var table = TravelsHandOffTable.Build(
            [Part(1, 8, 8, Rock19), Part(2, 0, -27, corner), Part(20, 27, 0, Rock35)], [mapTwoOwn, mapTwentyOwn]);

        Assert.Equal([(26, 33), (26, 34)], Triggers(table.Targets[0]));
        AssertHandOff(2, new Vector3(0, 0, -1152), Walk(new TravelsWalkHandOff(), table, 3816, 1080));

        var withoutMapTwenty =
            TravelsHandOffTable.Build([Part(1, 8, 8, Rock19), Part(2, 0, -27, corner)], [mapTwoOwn]);
        Assert.Equal(0, withoutMapTwenty.Targets[0].TriggerCount);
        Assert.Null(Walk(new TravelsWalkHandOff(), withoutMapTwenty, 3816, 1080));
    }

    /// <summary>
    ///     S1's eye in map 3's (17, 0): walking, Original Art hidden and nothing pending, it hands off to map 3 (the
    ///     baseline, which a planner that never answers fails); in Fly or Orbit (not walking), under Original Art,
    ///     while a hand-off or a carry is pending, without a table, and for an eye whose X is not a number, nothing.
    /// </summary>
    [Fact]
    public void Next_IsSilentInFly_UnderOriginalArt_WhileBusy()
    {
        var planner = new TravelsWalkHandOff();
        var table = MapTwoScene();
        var eye = new Vector3(2520, Eye, -10008);

        AssertHandOff(3, Vector3.Zero, planner.Next(table, eye, true, false, false));
        Assert.Null(planner.Next(table, eye, false, false, false));
        Assert.Null(planner.Next(table, eye, true, true, false));
        Assert.Null(planner.Next(table, eye, true, false, true));
        Assert.Null(planner.Next(null, eye, true, false, false));
        Assert.Null(planner.Next(table, eye with { X = float.NaN }, true, false, false));
    }

    /// <summary>
    ///     S4, hysteresis by construction: in map 2's scene, map 21's (0, 0) and (1, 0) hand off (map 22's open (0, 34)
    ///     lies beyond them in map 21's own scene), and an eye in (0, 0) at (5112, 50, -4968) opens map 21. In map 21's
    ///     scene, which shows map 2 as map 2's scene did, no target has a trigger cell, and the back-step into map 2's
    ///     (34, 0) at (4968, 50, -4968) gives nothing. Control that must fail, from production output only: that eye's
    ///     cell (34, -35) lies inside the square of map 21's scene's target for map 2, so an eager rule (any eye in a
    ///     neighbor's square hands off) would open map 2 again there.
    /// </summary>
    [Fact]
    public void Next_AfterAReciprocalHandOff_ABackStepGivesNothing()
    {
        var mapTwo = Grid(35, Row(0, 30, 34));
        var mapTwentyOne = Grid(35, (0, 0), (1, 0));
        var mapTwentyTwo = Grid(35, (0, 34));
        TravelsWalkedPart[] mapTwoScene =
            [Part(2, 0, -35, mapTwo), Part(3, 0, -70, Rock35), Part(1, 8, 0, Rock19), Part(21, 35, -35, mapTwentyOne)];
        TravelsWalkedPart[] mapTwentyOneScene =
        [
            Part(21, 35, -35, mapTwentyOne), Part(22, 35, -70, mapTwentyTwo), Part(20, 35, 0, Rock35),
            Part(2, 0, -35, mapTwo)
        ];
        var fromMapTwo = TravelsHandOffTable.Build(mapTwoScene,
        [
            new TravelsHandOffNeighbor(MapThreeNorth,
                [Part(3, 0, -70, Rock35), Part(4, 0, -105, Rock35), Part(2, 0, -35, mapTwo)]),
            new TravelsHandOffNeighbor(new TravelsSceneNeighbor(TravelsEdge.East, 21, 35, 35, -35, 35, -35, 0, true),
                mapTwentyOneScene),
            new TravelsHandOffNeighbor(HubSouth,
                [Part(1, 8, 8, Rock19), Part(2, 0, -27, mapTwo), Part(20, 27, 0, Rock35)])
        ]);
        var fromMapTwentyOne = TravelsHandOffTable.Build(mapTwentyOneScene,
        [
            new TravelsHandOffNeighbor(new TravelsSceneNeighbor(TravelsEdge.North, 22, 35, 35, -70, 35, -70, 0, true),
                [Part(22, 35, -70, mapTwentyTwo), Part(21, 35, -35, mapTwentyOne)]),
            new TravelsHandOffNeighbor(new TravelsSceneNeighbor(TravelsEdge.South, 20, 35, 35, 0, 35, 0, 0, true),
                [Part(20, 35, 0, Rock35), Part(21, 35, -35, mapTwentyOne), Part(1, 16, 8, Rock19)]),
            new TravelsHandOffNeighbor(new TravelsSceneNeighbor(TravelsEdge.West, 2, 35, 0, -35, 0, -35, 0, true),
                mapTwoScene)
        ]);

        Assert.Equal([21], fromMapTwo.Targets.Where(static target => target.TriggerCount > 0)
            .Select(static target => target.MapId));
        Assert.Equal([(0, 0), (1, 0)], Triggers(fromMapTwo.Targets[1]));
        AssertHandOff(21, Vector3.Zero, Walk(new TravelsWalkHandOff(), fromMapTwo, 5112, -4968));

        Assert.Equal([22, 20, 2], fromMapTwentyOne.Targets.Select(static target => target.MapId));
        Assert.All(fromMapTwentyOne.Targets, static target => Assert.Equal(0, target.TriggerCount));
        Assert.Null(Walk(new TravelsWalkHandOff(), fromMapTwentyOne, 4968, -4968));

        var back = fromMapTwentyOne.Targets[2];
        Assert.True(back.OriginX <= 34 && 34 < back.OriginX + back.Size);
        Assert.True(back.OriginY <= -35 && -35 < back.OriginY + back.Size);
        Assert.Null(fromMapTwentyOne.TriggerAt(34, -35));
    }

    /// <summary>
    ///     S5, a one-way map 3 compared by map and cell: map 2's scene puts map 2's (17, 0) at (17, -35); map 3's own
    ///     scene puts map 30's open (17, 0) there. So map 3's (16, 34), (17, 34) and (18, 34) hand off, and an eye 1 unit
    ///     into map 3 at (2520, 50, -5041) opens map 3 with no translation (the body stands on map 3's (17, 34) and, in
    ///     map 3's own scene, map 30's (17, 0): both walked there). Control that must fail, from production output
    ///     only: the same table with map 2 itself across map 3's south edge in its own scene (the reciprocal case, the
    ///     same positions walked) has no trigger and gives nothing, so map and cell decide, never the position alone.
    /// </summary>
    [Fact]
    public void Next_OneWay_ComparesByMapAndCell()
    {
        var table = OneWayScene([Part(3, 0, -70, Column17), Part(30, 0, -35, Grid(35, (17, 0)))]);

        Assert.Equal([(16, 34), (17, 34), (18, 34)], Triggers(table.Targets[0]));
        Assert.Equal(3, table.Targets[0].TriggerCount);
        AssertHandOff(3, Vector3.Zero, Walk(new TravelsWalkHandOff(), table, 2520, -5041));

        var sameMap = OneWayScene([Part(3, 0, -70, Column17), Part(2, 0, -35, Column17)]);
        Assert.Equal(0, sameMap.Targets[0].TriggerCount);
        Assert.Null(Walk(new TravelsWalkHandOff(), sameMap, 2520, -5041));
    }

    /// <summary>
    ///     S6, the body guard: map 30 open only at (18, 0), so map 3's (17, 34), (18, 34) and (19, 34) hand off. An eye
    ///     in (17, 34) 1 unit past the edge (Z -5041) waits: its trailing corners stand over (17, -35), map 30's rock
    ///     (17, 0) in map 3's own scene; at Z -5064 it still waits (a trailing corner exactly on the cell line counts in
    ///     row -35); at Z -5070 the whole body stands in map 3's (17, 34) and it hands off, where the body is clear in
    ///     map 3's own scene. Controls that must fail, from production output only: at Z -5041 the eye's cell is map 3's
    ///     trigger cell (the guard holds it, not the trigger rule), and in map 3's own scene a 5-unit move north from
    ///     that eye is refused whole (the body would start inside rock there).
    /// </summary>
    [Fact]
    public void Next_OneWay_WaitsUntilTheBodyClearsTheMapLeft()
    {
        var mapThirty = Grid(35, (18, 0));
        var table = OneWayScene([Part(3, 0, -70, Column17), Part(30, 0, -35, mapThirty)]);
        var planner = new TravelsWalkHandOff();

        Assert.Equal([(17, 34), (18, 34), (19, 34)], Triggers(table.Targets[0]));
        Assert.Null(Walk(planner, table, 2520, -5041));
        Assert.Null(Walk(planner, table, 2520, -5064));
        AssertHandOff(3, Vector3.Zero, Walk(planner, table, 2520, -5070));

        TravelsGridCollision[] ownParts =
        [
            new(Column17, new Vector3(0, 0, -10080), 139f),
            new(mapThirty, new Vector3(0, 0, -5040), 139f)
        ];
        var ownScene = new TravelsJoinedCollision(ownParts);
        Assert.True(ownScene.IsClear(2520, -5070));

        Assert.Same(table.Targets[0], table.TriggerAt(17, -36));
        Assert.Equal(Vector3.Zero, ownScene.ResolveHorizontal(new Vector3(2520, 50, -5041), new Vector3(0, 0, -5),
            Vector3.UnitY, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     S7: a one-way map 3 whose own scene shows nothing across its south edge has no trigger cell, and an eye 1 or
    ///     30 units into it gives nothing. Control that must fail, in the same test: S5 (map 30 across) has three trigger
    ///     cells and hands off at 1 unit.
    /// </summary>
    [Fact]
    public void Next_OneWayWithNothingAcross_GivesNothingAtThatEdge()
    {
        var table = OneWayScene([Part(3, 0, -70, Column17)]);

        Assert.Equal(0, table.Targets[0].TriggerCount);
        Assert.Null(Walk(new TravelsWalkHandOff(), table, 2520, -5041));
        Assert.Null(Walk(new TravelsWalkHandOff(), table, 2520, -5070));

        var across = OneWayScene([Part(3, 0, -70, Column17), Part(30, 0, -35, Grid(35, (17, 0)))]);
        Assert.Equal(3, across.Targets[0].TriggerCount);
        AssertHandOff(3, Vector3.Zero, Walk(new TravelsWalkHandOff(), across, 2520, -5041));
    }

    /// <summary>
    ///     S1: after a failed hand-off to map 3, the eye in map 3's (17, 0) gives nothing, asked twice there (Z -10008,
    ///     then Z -10020, the same cell, the body's corners in it too); the eye then leaves the trigger cells (two
    ///     cells on, at Z -9720) in a move that does not walk, under Original Art and while busy, and comes back
    ///     walking: map 3 again; failed again, it is silent again. The silence holds while the eye stays in the
    ///     trigger cells, and the eye's leaving ends it whatever the gates (D25: no hand-off to the same map until the
    ///     eye has left the trigger zone once). Controls that must fail: without the failure, the second ask at the
    ///     same eye gives map 3; a one-shot silence (cleared by the first ask it silences) gives map 3 at Z -10020; a
    ///     silence that only a walking, ungated move can end still holds when the eye comes back and gives nothing.
    /// </summary>
    [Fact]
    public void Failed_SilencesTheMapUntilTheEyeLeavesItsTriggerCells()
    {
        var table = MapTwoScene();
        var planner = new TravelsWalkHandOff();

        AssertHandOff(3, Vector3.Zero, Walk(planner, table, 2520, -10008));
        planner.Failed(3);
        Assert.Null(Walk(planner, table, 2520, -10008));
        Assert.Null(Walk(planner, table, 2520, -10020));
        Assert.Null(planner.Next(table, new Vector3(2520, 50, -9720), false, true, true));
        AssertHandOff(3, Vector3.Zero, Walk(planner, table, 2520, -10008));
        planner.Failed(3);
        Assert.Null(Walk(planner, table, 2520, -10008));

        var unfailed = new TravelsWalkHandOff();
        AssertHandOff(3, Vector3.Zero, Walk(unfailed, table, 2520, -10008));
        AssertHandOff(3, Vector3.Zero, Walk(unfailed, table, 2520, -10008));
    }

    /// <summary>
    ///     A hand-off names its entry through a method, never a printed property: the default value (map 0, which
    ///     names no entry) prints as a record does, with its map id, and only asking for its entry refuses it; a
    ///     hand-off to map 3 names <c>travels/dungeon/3</c>. Control that must fail: an entry held as a property, which
    ///     the record's printed form reads, makes <c>default(TravelsHandOff).ToString()</c> throw.
    /// </summary>
    [Fact]
    public void TheDefaultHandOff_PrintsWithoutThrowing()
    {
        var text = default(TravelsHandOff).ToString();

        Assert.Contains("MapId = 0", text, StringComparison.Ordinal);
        Assert.Throws<ArgumentOutOfRangeException>(() => default(TravelsHandOff).EntryId());
        Assert.Equal(MapThree, new TravelsHandOff(3, Vector3.Zero).EntryId());
    }

    /// <summary>
    ///     S1: in map 3's own scene (map 3 at (0, -70), map 4 at (0, -105), map 2 at (0, -35), world Z 144 times the
    ///     row), the eye handed off at (2520, h, -10008), moved by the hand-off's translation, stands clear, and a body on
    ///     the line between map 3's (17, 0) and map 4's (17, 34) walks on through the onward doorway. Control that must
    ///     fail: a body one column west, against map 4's rock (16, 34), is refused.
    /// </summary>
    [Fact]
    public void TheEnteredScene_WalksOnThroughItsOnwardDoorway()
    {
        var handOff = AssertHandOff(3, Vector3.Zero, Walk(new TravelsWalkHandOff(), MapTwoScene(), 2520, -10008));
        TravelsGridCollision[] parts =
        [
            new(Column17, new Vector3(0, 0, -10080), 139f),
            new(MapFourReturn, new Vector3(0, 0, -15120), 139f),
            new(Column17, new Vector3(0, 0, -5040), 139f)
        ];
        var mapThreeScene = new TravelsJoinedCollision(parts);

        var eye = new Vector3(2520, Eye, -10008) + handOff.Translation;
        Assert.True(mapThreeScene.IsClear(eye.X, eye.Z));
        Assert.True(mapThreeScene.IsClear(2520, -10080));
        Assert.False(mapThreeScene.IsClear(2376, -10080));
    }

    /// <summary>
    ///     The camera through the doorway: a camera at (2520, h, -3816) looking north 100 units, carried across the
    ///     hub's north edge (0, 0, -1152), stands at (2520, h, -4968) with its pivot at (2520, h, -5068), on the entered
    ///     camera's own lens and limits. Under limits of at most 50 its eye stays and its pivot comes within 50 (the
    ///     margin is 2^-22 x (4968 + 50), about 0.0012), still looking north. A camera looking straight down converts
    ///     too (its own roll). At zero translation the camera's own eye and pivot come back; no camera gives none.
    ///     Controls that must fail: a conversion that kept the left camera's limits gives distance 100 and other limits;
    ///     one built with the world's up refuses the camera looking down.
    /// </summary>
    [Fact]
    public void Carried_MovesEyeAndPivot_OnTheEnteredLensAndLimits()
    {
        var left = new CameraNavigationState(new Vector3(2520, Eye, -3816), new Vector3(2520, Eye, -3916),
            Vector3.UnitY, Lens, Limits);
        var translation = new Vector3(0, 0, -1152);
        var current = new CameraNavigationState(Vector3.Zero, Vector3.UnitX * 10, Vector3.UnitY,
            CameraLens.Perspective(1, 1, 50_000), new CameraNavigationLimits(0.01, 1000, 0.01f, 100_000));

        var carried = TravelsLensCarryRules.Carried(left, translation, current);
        Assert.NotNull(carried);
        Assert.Equal(new Vector3(2520, Eye, -4968), carried.Pose.Position);
        Assert.Equal(new Vector3(2520, Eye, -5068), carried.Pivot);
        Assert.Same(current.Lens, carried.Lens);
        Assert.Same(current.Limits, carried.Limits);

        var near = new CameraNavigationState(Vector3.Zero, Vector3.UnitX * 10, Vector3.UnitY, current.Lens,
            new CameraNavigationLimits(0.01, 50, 0.01f, 100_000));
        var clamped = TravelsLensCarryRules.Carried(left, translation, near);
        Assert.NotNull(clamped);
        Assert.Equal(new Vector3(2520, Eye, -4968), clamped.Pose.Position);
        Assert.Equal(50, clamped.Distance, 0.01);
        Assert.Equal(0f, clamped.Pose.Forward.X, 1e-5f);
        Assert.Equal(-1f, clamped.Pose.Forward.Z, 1e-5f);

        var down = new CameraNavigationState(new Vector3(2520, 300, -3816), new Vector3(2520, 200, -3816),
            -Vector3.UnitZ, Lens, Limits);
        var looking = TravelsLensCarryRules.Carried(down, translation, current);
        Assert.NotNull(looking);
        Assert.Equal(-Vector3.UnitY, looking.Pose.Forward);
        Assert.Equal(new Vector3(2520, 200, -4968), looking.Pivot);

        var unmoved = TravelsLensCarryRules.Carried(left, Vector3.Zero, current);
        Assert.NotNull(unmoved);
        Assert.Equal(left.Pose.Position, unmoved.Pose.Position);
        Assert.Equal(left.Pivot, unmoved.Pivot);
        Assert.Null(TravelsLensCarryRules.Carried(null, translation, current));
        Assert.Throws<ArgumentNullException>(() => TravelsLensCarryRules.Carried(left, translation, null!));
    }

    /// <summary>
    ///     A hand-off's carry into map 3 from map 2, made on source generation 4 with the translation (0, 0, -1152): it
    ///     waits while the presenter is not ready, while it still shows map 2 (the host has not retired it), while it
    ///     shows an older generation, and on map 3 while no camera is read; it is dropped on another entry (map 5) and
    ///     when the source is no longer the one the walk crossed in (5); on map 3 of generation 4 it applies the carried
    ///     camera moved by the translation, lens on or off (no snapshot is needed). Controls that must fail: the same
    ///     carry without the map left (the lens switch's rule) waits on generation 4 of 4, since that rule never applies
    ///     on the source it closed; and, made one generation earlier, it drops on map 2, where the hand-off waits.
    /// </summary>
    [Fact]
    public void Decide_AHandOffCarry_WaitsOnTheMapLeft_AppliesOnTheEnteredMap()
    {
        var left = new CameraNavigationState(new Vector3(2520, Eye, -3816), new Vector3(2520, Eye, -3916),
            Vector3.UnitY, Lens, Limits);
        var current = new CameraNavigationState(Vector3.Zero, Vector3.UnitX * 100, Vector3.UnitY, Lens, Limits);
        var carry = new TravelsLensCarry(MapThree, 4, false, left, CameraMotionMode.Walk, false, false, null)
        {
            LeftEntryId = MapTwo,
            Translation = new Vector3(0, 0, -1152)
        };

        Assert.Equal(TravelsCarryVerdict.Wait, Verdict(carry, false, MapThree, 4, 4, current));
        Assert.Equal(TravelsCarryVerdict.Wait, Verdict(carry, true, MapTwo, 4, 4, current));
        Assert.Equal(TravelsCarryVerdict.Wait, Verdict(carry, true, MapThree, 3, 4, current));
        Assert.Equal(TravelsCarryVerdict.Wait, Verdict(carry, true, MapThree, 4, 4, null));
        Assert.Equal(TravelsCarryVerdict.Drop, Verdict(carry, true, MapFive, 4, 4, current));
        Assert.Equal(TravelsCarryVerdict.Drop, Verdict(carry, true, MapThree, 4, 5, current));

        var applied = TravelsLensCarryRules.Decide(carry, true, MapThree, 4, 4, null, current);
        Assert.Equal(TravelsCarryVerdict.Apply, applied.Verdict);
        Assert.NotNull(applied.Camera);
        Assert.Equal(new Vector3(2520, Eye, -4968), applied.Camera.Pose.Position);
        Assert.Equal(new Vector3(2520, Eye, -5068), applied.Camera.Pivot);

        var lensOn = TravelsLensCarryRules.Decide(carry with { LensOn = true }, true, MapThree, 4, 4, null, current);
        Assert.Equal(TravelsCarryVerdict.Apply, lensOn.Verdict);
        Assert.NotNull(lensOn.Camera);
        Assert.Equal(new Vector3(2520, Eye, -4968), lensOn.Camera.Pose.Position);

        Assert.Equal(TravelsCarryVerdict.Wait,
            Verdict(carry with { LeftEntryId = null }, true, MapThree, 4, 4, current));
        var older = carry with
        {
            LeftEntryId = null,
            FromGeneration = 3
        };
        Assert.Equal(TravelsCarryVerdict.Drop, Verdict(older, true, MapTwo, 4, 4, current));

        static TravelsCarryVerdict Verdict(TravelsLensCarry carried, bool ready, string entry, long presented,
            long source, CameraNavigationState? camera)
        {
            return TravelsLensCarryRules.Decide(carried, ready, entry, presented, source, null, camera).Verdict;
        }
    }

    /// <summary>
    ///     The table refuses what no scene holds: null lists, a null neighbor, record, own scene or grid
    ///     (<see cref="ArgumentNullException" />); an empty scene, an empty own scene, an own scene that does not start
    ///     with the neighbor at its layout place with a grid of its size, and a neighbor the scene does not place
    ///     (<see cref="ArgumentException" />, exactly). Control that must fail: S1 itself builds, with two targets.
    /// </summary>
    [Fact]
    public void Build_RefusesWhatNoSceneHolds()
    {
        Assert.Equal(2, MapTwoScene().Targets.Count);
        TravelsWalkedPart[] scene = [Part(2, 0, -35, Column17), Part(3, 0, -70, Column17)];
        TravelsWalkedPart[] own = [Part(3, 0, -70, Column17)];

        Assert.Throws<ArgumentNullException>(() => TravelsHandOffTable.Build(null!, []));
        Assert.Throws<ArgumentNullException>(() => TravelsHandOffTable.Build(scene, null!));
        Assert.Throws<ArgumentNullException>(() => TravelsHandOffTable.Build(scene, [null!]));
        Assert.Throws<ArgumentNullException>(() =>
            TravelsHandOffTable.Build(scene, [new TravelsHandOffNeighbor(null!, own)]));
        Assert.Throws<ArgumentNullException>(() =>
            TravelsHandOffTable.Build(scene, [new TravelsHandOffNeighbor(MapThreeNorth, null!)]));
        Assert.Throws<ArgumentNullException>(() =>
            TravelsHandOffTable.Build([new TravelsWalkedPart(2, 0, -35, null!)], []));

        Assert.Throws<ArgumentException>(() => TravelsHandOffTable.Build([], []));
        Assert.Throws<ArgumentException>(() =>
            TravelsHandOffTable.Build(scene, [new TravelsHandOffNeighbor(MapThreeNorth, [])]));
        Assert.Throws<ArgumentException>(() =>
            TravelsHandOffTable.Build(scene,
                [new TravelsHandOffNeighbor(MapThreeNorth, [Part(3, 0, -105, Column17)])]));
        Assert.Throws<ArgumentException>(() =>
            TravelsHandOffTable.Build(scene, [new TravelsHandOffNeighbor(MapThreeNorth, [Part(3, 0, -70, Rock19)])]));
        Assert.Throws<ArgumentException>(() =>
            TravelsHandOffTable.Build([Part(2, 0, -35, Column17)], [new TravelsHandOffNeighbor(MapThreeNorth, own)]));
    }

    /// <summary>
    ///     The lens landing never stands where two maps of the hub's scene overlap (design d20 D17: the walk does not
    ///     stand there, so a landing there would hold the walk still). The hub's scene with map 2 (rock) north and map
    ///     20 east, open at its (0, 7), layout (27, 7), inside the north-east corner square that map 2 also holds, and
    ///     at its (8, 7), layout (35, 7), held by map 20 alone. A carried eye at (3960, 500, 1127) looking north, over
    ///     (27, 7), lands on map 20's (8, 7): the lens pose 47 units behind the cell's middle, (5112, h, 1127). Control
    ///     that must fail, from production output only: the same snapshot without map 2's part lands on map 20's (0, 7),
    ///     (3960, h, 1127), the corner cell then held once.
    /// </summary>
    [Fact]
    public void LensOn_NeverLandsWhereTwoMapsOfTheHubOverlap()
    {
        var hub = TravelsDungeonLayout.Build(TravelsWorldTestData.Graph()).Map(1);
        Assert.NotNull(hub);
        Assert.Equal((8, 8, 19), (hub.OriginX, hub.OriginY, hub.Size));
        var snapshot = new TravelsSceneSnapshot(hub, Rock19, Eye, "floor3.png",
        [
            new TravelsScenePart(MapTwoNorthOfHub, Rock35, 139f, Eye, "floor3.png"),
            new TravelsScenePart(MapTwentyEastOfHub, Grid(35, (0, 7), (8, 7)), 139f, Eye, "floor3.png")
        ]);
        var camera = new CameraNavigationState(new Vector3(3960, 500, 1127), new Vector3(3960, 500, 1027),
            Vector3.UnitY, Lens, Limits);
        var carry = new TravelsLensCarry(MapOne, 2, true, camera, CameraMotionMode.Fly, false, false, null);
        var current = new CameraNavigationState(Vector3.Zero, Vector3.UnitX * 100, Vector3.UnitY, Lens, Limits);

        var landed = TravelsLensCarryRules.Decide(carry, true, MapOne, 3, 3, snapshot, current);
        Assert.Equal(TravelsCarryVerdict.Apply, landed.Verdict);
        Assert.NotNull(landed.Camera);
        Assert.Equal(new Vector3(5112, Eye, 1127), landed.Camera.Pose.Position);

        var alone = snapshot with { Parts = [snapshot.Parts[1]] };
        var once = TravelsLensCarryRules.Decide(carry, true, MapOne, 3, 3, alone, current);
        Assert.NotNull(once.Camera);
        Assert.Equal(new Vector3(3960, Eye, 1127), once.Camera.Pose.Position);
    }

    /// <summary>S1: map 2's scene (map 2, map 3 and the hub) with map 3's and the hub's own scenes.</summary>
    private static TravelsHandOffTable MapTwoScene()
    {
        return TravelsHandOffTable.Build(
            [Part(2, 0, -35, Column17), Part(3, 0, -70, Column17), Part(1, 8, 0, HubColumn9)],
            [
                new TravelsHandOffNeighbor(MapThreeNorth,
                    [Part(3, 0, -70, Column17), Part(4, 0, -105, MapFourReturn), Part(2, 0, -35, Column17)]),
                new TravelsHandOffNeighbor(HubSouth,
                    [Part(1, 8, 8, HubColumn9), Part(2, 0, -27, Column17), Part(20, 27, 0, Rock35)])
            ]);
    }

    /// <summary>S5 to S7: map 2's scene with a one-way map 3 north, given map 3's own scene.</summary>
    private static TravelsHandOffTable OneWayScene(TravelsWalkedPart[] mapThreeOwn)
    {
        return TravelsHandOffTable.Build([Part(2, 0, -35, Column17), Part(3, 0, -70, Column17)],
            [new TravelsHandOffNeighbor(OneWayMapThree, mapThreeOwn)]);
    }

    /// <summary>The hand-off a walking eye at (x, 50, z) asks for, Original Art hidden and nothing pending.</summary>
    private static TravelsHandOff? Walk(TravelsWalkHandOff planner, TravelsHandOffTable table, float x, float z)
    {
        return planner.Next(table, new Vector3(x, 50, z), true, false, false);
    }

    /// <summary>Asserts a hand-off to a map with a translation, and returns it.</summary>
    private static TravelsHandOff AssertHandOff(int mapId, Vector3 translation, TravelsHandOff? actual)
    {
        Assert.True(actual.HasValue, "The planner gave no hand-off.");
        var handOff = actual.Value;
        Assert.Equal(mapId, handOff.MapId);
        Assert.Equal(translation, handOff.Translation);
        Assert.Equal("travels/dungeon/" + mapId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            handOff.EntryId());
        return handOff;
    }

    /// <summary>A target's trigger cells, row by row from the north, each row from the west.</summary>
    private static IEnumerable<(int X, int Y)> Triggers(TravelsHandOffTarget target)
    {
        for (var y = 0; y < target.Size; y++)
        {
            for (var x = 0; x < target.Size; x++)
            {
                if (target.IsTrigger(x, y))
                {
                    yield return (x, y);
                }
            }
        }
    }

    /// <summary>A map of a scene: its id, the layout cell of its cell (0, 0), and its grid.</summary>
    private static TravelsWalkedPart Part(int mapId, int originX, int originY, TravelsInteriorGrid grid)
    {
        return new TravelsWalkedPart(mapId, originX, originY, grid);
    }

    /// <summary>The cells of a column from one row to another, both included.</summary>
    private static (int X, int Y)[] Column(int x, int fromY, int toY)
    {
        return [.. Enumerable.Range(fromY, toY - fromY + 1).Select(y => (x, y))];
    }

    /// <summary>The cells of a row from one column to another, both included.</summary>
    private static (int X, int Y)[] Row(int y, int fromX, int toX)
    {
        return [.. Enumerable.Range(fromX, toX - fromX + 1).Select(x => (x, y))];
    }

    /// <summary>A square grid of rock with the given cells open, in the engine's order.</summary>
    private static TravelsInteriorGrid Grid(int size, params (int X, int Y)[] open)
    {
        var cells = new byte[size * size];
        Array.Fill(cells, (byte)TravelsCellBits.Rock);
        foreach (var (x, y) in open)
        {
            cells[TravelsInteriorGrid.Offset(size, x, y)] = (byte)TravelsCellBits.Open;
        }

        return new TravelsInteriorGrid(size, cells);
    }
}
