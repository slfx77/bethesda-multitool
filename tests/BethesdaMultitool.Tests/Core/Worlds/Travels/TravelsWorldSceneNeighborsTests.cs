using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     A Stormhold or Dawnstar map's 3D scene with the maps beyond its passages (TRAVELS-3D D6): the builder's
///     instances, keys, places, bounds and walk over hand-written grids, and the world source's scenes, models and
///     Inspection over the synthetic pictured installs (<see cref="TravelsSceneTestInstalls" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Positions.</b> A map at layout cell (u, v) stands at world (144 u, 0, 144 v). On the two-arm
///         graph (<see cref="TravelsWorldTestData.TwoArmRows" />) map 2's origin is (0, -35), world
///         (0, 0, -5040); by the step rule (<c>TravelsSceneNeighborsTests</c>) map 3 beyond its north edge
///         stands at (0, -70), world (0, 0, -10080), and the hub beyond its south edge at (8, 0), world
///         (1152, 0, 0), 8 cells north of the hub's layout place (8, 8), world (1152, 0, 1152). From the hub,
///         map 2 stands at (0, -27), world (0, 0, -3888), and map 20 at (27, 0), world (3888, 0, 0). A dungeon
///         is 35 x 144 = 5040 units across, the hub 19 x 144 = 2736. The synthetic Stormhold art: walls 139
///         high, the eye at 111.972.
///     </para>
/// </remarks>
public sealed class TravelsWorldSceneNeighborsTests
{
    private const int DungeonSize = 35;

    private const string NeighborCategory =
        "Map beyond a passage: placed where the game's step across the edge enters it (this app's presentation)";

    private const string MapTwoText =
        "map 3 beyond the north edge; map 1 beyond the south edge, 8 cells north of its place on the layout map, " +
        "where the game's step enters it. The walk crosses into each map beyond; near a passage of that map that " +
        "leads where this view does not walk, the viewer opens that map, and the walk goes on.";

    private const string HubPlaced =
        "its cell (0, 0) at layout cell (8, 0), 8 cells north of its place on the layout map (8, 8): on the layout " +
        "map 8 cells lie between the hub and its neighbor, and the game's step crosses none";

    // Map 2's return passage (S2 4.2: five cells from the south edge's middle cell 17) and one side cell.
    private static readonly (int X, int Y)[] ReturnPassage =
        [(17, 30), (17, 31), (17, 32), (17, 33), (17, 34), (16, 30)];

    private static readonly (int X, int Y)[] SouthEdgeCell = [(17, 34)];

    // Map 2 beside the hub: its south edge cell (17, 34) and, at the hub's north-east corner, its (26, 34) and (27, 34)
    // (layout (26, 7) and (27, 7)).
    private static readonly (int X, int Y)[] MapTwoCornerCells = [(17, 34), (26, 34), (27, 34)];

    // Map 20 beside the hub: its west edge cell (0, 17) and its (0, 7), layout (27, 7), which map 2 also holds.
    private static readonly (int X, int Y)[] MapTwentyCornerCells = [(0, 17), (0, 7)];

    // Map 2's onward passage at its north edge: (17, 0) and (17, 1).
    private static readonly (int X, int Y)[] NorthEdgeCells = [(17, 0), (17, 1)];

    // Map 3's south edge cell (17, 34) and its west neighbor (16, 34).
    private static readonly (int X, int Y)[] SouthEdgePair = [(17, 34), (16, 34)];

    private static readonly TravelsSceneNeighbor MapThreeNeighbor =
        new(TravelsEdge.North, 3, 35, 0, -70, 0, -70, 0, true);

    private static readonly TravelsSceneNeighbor HubBelowMapTwo =
        new(TravelsEdge.South, 1, 19, 8, 0, 8, 8, -8, true);

    private static readonly TravelsSceneNeighbor MapTwoAboveHub =
        new(TravelsEdge.North, 2, 35, 0, -27, 0, -35, 8, true);

    private static readonly TravelsSceneNeighbor MapTwentyBesideHub =
        new(TravelsEdge.East, 20, 35, 27, 0, 35, 0, 8, true);

    private static readonly ulong[] MapTwoIds = [0x0100000000000002UL, 0x0100000000000003UL, 0x0100000000000001UL];

    private static readonly string[] MapTwoKeys =
        ["travels/dungeon/2/open/5/0", "travels/dungeon/3/open/4/4", "travels/dungeon/1/open/1/1"];

    private static readonly Vector3[] MapTwoPlaces =
        [new(0, 0, -5040), new(0, 0, -10080), new(1152, 0, 0)];

    private static readonly ulong[] HubIds = [0x0100000000000001UL, 0x0100000000000002UL, 0x0100000000000014UL];

    private static readonly string[] HubKeys =
        ["travels/dungeon/1/open/3/0", "travels/dungeon/2/open/4/4", "travels/dungeon/20/open/8/8"];

    private static readonly Vector3[] HubPlaces = [new(1152, 0, 1152), new(0, 0, -3888), new(3888, 0, 0)];

    private static readonly string[] WallsOnly = ["walls"];

    private static readonly string[] RefusedKeys =
        ["travels/dungeon/2/open/0/0", "travels/dungeon/2/open/16/0", "travels/dungeon/38/open/1/0"];

    private static readonly string[] OneWayKeys =
        ["travels/dungeon/2/open/1/0", "travels/dungeon/3/open/4/4/from/2"];

    // The two bandit mid pictures of TravelsSceneCardsTests.WorldSource_TheTownsPeopleStandAsCards.
    private static readonly (string Name, int Width, int Height)[] TownPictures =
        [("ban_male_mid.png", 20, 30), ("ban_fem_mid.png", 18, 40)];

    private static readonly string[] CardedVariantCodes =
    [
        "bmt.travels.generated-map", "bmt.travels.geometry-assumed", "bmt.travels.derived-floor-ceiling",
        "bmt.travels.object-cards", "bmt.travels.neighbor-openings"
    ];

    /// <summary>
    ///     Map 2 with map 3 beyond its north edge and the hub beyond its south edge: three instances in order,
    ///     map 2 (id 0x0100000000000002, key <c>travels/dungeon/2/open/5/0</c>, at (0, 0, -5040), local maximum
    ///     (5040, 139, 5040)), map 3 (<c>travels/dungeon/3/open/4/4</c>, (0, 0, -10080), (5040, 139, 5040)) and
    ///     the hub (<c>travels/dungeon/1/open/1/1</c>, (1152, 0, 0), (2736, 120, 2736): the hub part is given walls
    ///     120 high, its own); the document's bounds (0, 0, -10080) to (5040, 139, 2736); a joined collision of 3
    ///     parts; the start (17, 34) facing north at (2520, 111.972, -25), 25 units inside its south edge, looking
    ///     down (the slope 0.1570169 of the synthetic art) and turned 0.43 degrees left (forward X -sin 0.0074818
    ///     x cos 0.1557452 = -0.0073912); two neighbors in the result; no model asked for. The walk:
    ///     from the start a move of (0, 0, 144) is taken whole (the corners at Z 95 and 143 lie in the hub's row 0,
    ///     X 2496 and 2544 in its column floor((2496 - 1152) / 144) = 9: the camp's (9, 0), open); the ceiling at
    ///     (2520, 50, 72), the hub's (9, 0), is 120 and at the start 139.
    ///     With the hub part not reciprocal (its north edge leads elsewhere; design d20 D17) it is shown under the key
    ///     <c>travels/dungeon/1/open/1/1/from/2</c> and walked all the same: the walk joins 3 parts and the move is
    ///     taken whole. Controls that must fail: the hub at its layout place (1152, 0, 1152) refuses that move; the
    ///     six-argument build places one instance.
    /// </summary>
    [Fact]
    public void Build_MapTwo_PlacesItsNeighborsAndWalksIntoThem()
    {
        var token = TestContext.Current.CancellationToken;
        var (layout, map) = Map(2);
        var hubGrid = TravelsHubPattern.For(BethesdaGame.Stormhold).Grid;
        Assert.NotNull(hubGrid);
        var content = new RecordingContent();
        TravelsScenePart[] parts =
        [
            Part(MapThreeNeighbor, Grid(DungeonSize, SouthEdgeCell), 139f),
            Part(HubBelowMapTwo, hubGrid, 120f)
        ];

        var result = TravelsWorldSceneBuilder.Build(BethesdaGame.Stormhold, map, Grid(DungeonSize, ReturnPassage),
            layout, StormholdArt(2), content, parts);
        var document = result.Document;

        Assert.Equal(MapTwoIds, document.Instances.Select(static instance => instance.Id));
        Assert.Equal(MapTwoKeys, document.Instances.Select(static instance => instance.ModelKey));
        Assert.Equal(MapTwoPlaces, document.Instances.Select(static instance => instance.Transform.Translation));
        AssertLocalMaximum(document.Instances[0], new Vector3(5040, 139, 5040));
        AssertLocalMaximum(document.Instances[1], new Vector3(5040, 139, 5040));
        AssertLocalMaximum(document.Instances[2], new Vector3(2736, 120, 2736));
        Assert.Equal(new Vector3(0, 0, -10080), document.Bounds.Minimum);
        Assert.Equal(new Vector3(5040, 139, 2736), document.Bounds.Maximum);
        var walk = Assert.IsType<TravelsJoinedCollision>(document.Collision);
        Assert.Equal(3, walk.Parts.Count);
        var pose = document.StartPose;
        Assert.NotNull(pose);
        Assert.Equal(2520f, pose.Position.X);
        Assert.Equal(111.972, pose.Position.Y, 1e-3);
        Assert.Equal(-25f, pose.Position.Z);
        Assert.Equal(-0.0073912, pose.Forward.X, 1e-6);
        Assert.True(pose.Forward.Z < 0, "the start looks north");
        Assert.Equal(0.1570169, -pose.Forward.Y / MathF.Sqrt(1 - pose.Forward.Y * pose.Forward.Y), 1e-6);
        Assert.Equal(2, result.Neighbors.Count);
        Assert.Empty(content.Keys);
        Assert.Equal(new Vector3(0, 0, 144),
            walk.ResolveHorizontal(pose.Position, new Vector3(0, 0, 144), Vector3.UnitY, token));
        Assert.Equal(120f, walk.SampleCeiling(new Vector3(2520, 50, 72), Vector3.UnitY, token));
        Assert.Equal(139f, walk.SampleCeiling(pose.Position, Vector3.UnitY, token));

        TravelsScenePart[] oneWayHub =
        [
            Part(MapThreeNeighbor, Grid(DungeonSize, SouthEdgeCell), 139f),
            Part(HubBelowMapTwo with { Reciprocal = false }, hubGrid, 120f)
        ];
        var oneWay = TravelsWorldSceneBuilder.Build(BethesdaGame.Stormhold, map,
            Grid(DungeonSize, ReturnPassage), layout, StormholdArt(2), new RecordingContent(), oneWayHub).Document;
        Assert.Equal("travels/dungeon/1/open/1/1/from/2", oneWay.Instances[2].ModelKey);
        var threeParts = Assert.IsType<TravelsJoinedCollision>(oneWay.Collision);
        Assert.Equal(3, threeParts.Parts.Count);
        Assert.Equal(new Vector3(0, 0, 144),
            threeParts.ResolveHorizontal(pose.Position, new Vector3(0, 0, 144), Vector3.UnitY, token));

        List<TravelsGridCollision> atLayoutPlace =
        [
            new(Grid(DungeonSize, ReturnPassage), new Vector3(0, 0, -5040), 139f),
            new(hubGrid, new Vector3(1152, 0, 1152), 139f)
        ];
        Assert.Equal(Vector3.Zero, new TravelsJoinedCollision(atLayoutPlace)
            .ResolveHorizontal(pose.Position, new Vector3(0, 0, 144), Vector3.UnitY, token));
        var alone = TravelsWorldSceneBuilder.Build(BethesdaGame.Stormhold, map, Grid(DungeonSize, ReturnPassage),
            layout, StormholdArt(2), new RecordingContent());
        Assert.Single(alone.Document.Instances);
    }

    /// <summary>
    ///     The hub with map 2 beyond its north edge and map 20 beyond its east edge: keys
    ///     <c>travels/dungeon/1/open/3/0</c> at (1152, 0, 1152), <c>travels/dungeon/2/open/4/4</c> at
    ///     (0, 0, -3888) and <c>travels/dungeon/20/open/8/8</c> at (3888, 0, 0); the bounds (0, 0, -3888) to
    ///     (3888 + 5040 = 8928, 139, 5040); the start (9, 10) facing north at (2520, 111.972, 2711). The walk joins
    ///     the hub and both neighbors (design d20 D17: walls block, doorways never), 3 parts. Map 2 (layout columns 0
    ///     to 34, rows -27 to 7) is open at (17, 34), (26, 34) and (27, 34), map 20 (columns 27 to 61, rows 0 to 34) at
    ///     (0, 17) and (0, 7), so layout (27, 7) is map 2's (27, 34) and map 20's (0, 7), both open, in the 8 x 8
    ///     square both cover. From the camp's (9, 0) at (2520, 50, 1224) a move of (0, 0, -144) is taken whole: the
    ///     corners at X 2496 and 2544, Z 1056 and 1104 lie in layout (17, 7), map 2's (17, 34) alone. From map 2's
    ///     (26, 34) at (3816, 50, 1080) a move of (144, 0, 0) gives zero: a body at (3960, 1080) has every corner in
    ///     layout (27, 7), which two parts hold (the X slide is the same move; the Z slide of 0 stays). Controls that
    ///     must fail, production code only: the hub's own grid collision, the committed walk of the hub's scene,
    ///     resolves the first move to zero (its row -1 lies outside its grid); the hub and map 2 joined without map 20
    ///     admit the body at (3960, 1080) and take the corner move whole (layout (27, 7) is then map 2's (27, 34)
    ///     alone, open; map 20's (0, 7) is open too, so only the overlap refuses it in the three-part walk).
    /// </summary>
    [Fact]
    public void Build_TheHub_ShowsItsNeighborsAndWalksIntoThem()
    {
        var token = TestContext.Current.CancellationToken;
        var (layout, hub) = Map(1);
        var hubGrid = TravelsHubPattern.For(BethesdaGame.Stormhold).Grid;
        Assert.NotNull(hubGrid);
        TravelsScenePart[] parts =
        [
            Part(MapTwoAboveHub, Grid(DungeonSize, MapTwoCornerCells), 139f),
            Part(MapTwentyBesideHub, Grid(DungeonSize, MapTwentyCornerCells), 139f)
        ];

        var result = TravelsWorldSceneBuilder.Build(BethesdaGame.Stormhold, hub, hubGrid, layout, StormholdArt(1),
            new RecordingContent(), parts);
        var document = result.Document;

        Assert.Equal(HubIds, document.Instances.Select(static instance => instance.Id));
        Assert.Equal(HubKeys, document.Instances.Select(static instance => instance.ModelKey));
        Assert.Equal(HubPlaces, document.Instances.Select(static instance => instance.Transform.Translation));
        Assert.Equal(new Vector3(0, 0, -3888), document.Bounds.Minimum);
        Assert.Equal(new Vector3(8928, 139, 5040), document.Bounds.Maximum);
        var pose = document.StartPose;
        Assert.NotNull(pose);
        Assert.Equal(2520f, pose.Position.X);
        Assert.Equal(2711f, pose.Position.Z);
        Assert.Equal(2, result.Neighbors.Count);
        var walk = Assert.IsType<TravelsJoinedCollision>(document.Collision);
        Assert.Equal(3, walk.Parts.Count);
        var camp = new Vector3(2520, 50, 1224);
        var north = new Vector3(0, 0, -144);
        Assert.Equal(north, walk.ResolveHorizontal(camp, north, Vector3.UnitY, token));
        var besideCorner = new Vector3(3816, 50, 1080);
        var east = new Vector3(144, 0, 0);
        Assert.False(walk.IsClear(3960, 1080));
        Assert.Equal(Vector3.Zero, walk.ResolveHorizontal(besideCorner, east, Vector3.UnitY, token));

        var hubAlone = new TravelsGridCollision(hubGrid, new Vector3(1152, 0, 1152), 139f);
        Assert.Equal(Vector3.Zero, hubAlone.ResolveHorizontal(camp, north, Vector3.UnitY, token));
        List<TravelsGridCollision> hubAndMapTwo = [walk.Parts[0], walk.Parts[1]];
        var withoutMapTwenty = new TravelsJoinedCollision(hubAndMapTwo);
        Assert.True(withoutMapTwenty.IsClear(3960, 1080));
        Assert.Equal(east, withoutMapTwenty.ResolveHorizontal(besideCorner, east, Vector3.UnitY, token));
    }

    /// <summary>
    ///     The world source over the pictured Stormhold JAR: map 2's scene places ids 2, 3 and 1 in that order
    ///     with the keys and places of <see cref="Build_MapTwo_PlacesItsNeighborsAndWalksIntoThem" />, the camp's
    ///     ids 1, 2 and 20 with those of <see cref="Build_TheHub_ShowsItsNeighborsAndWalksIntoThem" /> (only
    ///     those passages: the generator's rooms lie within cells 3 to 31, so map 2's east edge holds no open cell,
    ///     Inferred as in <c>TravelsWorldSceneSourceTests</c>). Its models: <c>travels/dungeon/2/open/5/0</c> holds
    ///     only the walls primitive (its two closing faces left out), is the same object on a second load and
    ///     another object than the plain map's; map 2 as a neighbor, <c>travels/dungeon/2/open/4/4</c>, is another
    ///     object again and keeps one closing quad, its north one, A (2448, 0, 0) and B (2592, 0, 0) (the committed
    ///     corners of <c>TravelsWorldSceneSourceTests.Model_IsBuiltOnceAndClosesItsPassages</c>; a cache keyed by
    ///     the map id alone fails it); <c>travels/dungeon/1/open/1/1</c> holds one closing quad, A
    ///     (2736, 0, 1296) and B (2736, 0, 1440), the east side of the camp's (18, 9); a key with both masks 0,
    ///     with a mask of 16 or of map 38 gives none. Its Inspection: the hub in map 2's scene is "Map 1" with the
    ///     six neighbor rows; map 2's row "Beyond its passages" names map 3 and the hub; an id the scene does not
    ///     place (map 4) gives none.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Source_MapTwo_ShowsMapThreeAndTheCamp()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = TravelsSceneTestInstalls.StormholdJar();
        await using var source = TravelsWorldDocumentSource.OpenStormhold(install.Root, 1);
        var catalog = await source.LoadCatalogAsync(token);

        var scene = await source.LoadSceneAsync(Entry(catalog, "travels/dungeon/2"), token);
        Assert.NotNull(scene);
        var instances = scene.Document.Instances;
        Assert.Equal(MapTwoIds, instances.Select(static instance => instance.Id));
        Assert.Equal(MapTwoKeys, instances.Select(static instance => instance.ModelKey));
        Assert.Equal(MapTwoPlaces, instances.Select(static instance => instance.Transform.Translation));
        var camp = await source.LoadSceneAsync(Entry(catalog, "travels/dungeon/1"), token);
        Assert.NotNull(camp);
        Assert.Equal(HubIds, camp.Document.Instances.Select(static instance => instance.Id));
        Assert.Equal(HubKeys, camp.Document.Instances.Select(static instance => instance.ModelKey));
        Assert.Equal(HubPlaces, camp.Document.Instances.Select(static instance => instance.Transform.Translation));

        var content = scene.Document.Content;
        Assert.NotNull(content);
        var variant = await content.LoadModelAsync("travels/dungeon/2/open/5/0", token);
        Assert.NotNull(variant);
        Assert.Equal(WallsOnly, variant.Meshes[0].Primitives.Select(static primitive => primitive.Name));
        Assert.Same(variant, await content.LoadModelAsync("travels/dungeon/2/open/5/0", token));
        Assert.NotSame(variant, await content.LoadModelAsync("travels/dungeon/2", token));
        var asNeighbor = await content.LoadModelAsync("travels/dungeon/2/open/4/4", token);
        Assert.NotNull(asNeighbor);
        Assert.NotSame(variant, asNeighbor);
        var northClosing = Assert.Single(Quads(Primitive(asNeighbor, TravelsSceneDocuments.ClosingPrimitiveName)));
        Assert.Equal(new Vector3(2448, 0, 0), northClosing.A);
        Assert.Equal(new Vector3(2592, 0, 0), northClosing.B);
        var campVariant = await content.LoadModelAsync("travels/dungeon/1/open/1/1", token);
        Assert.NotNull(campVariant);
        var closing = Assert.Single(Quads(Primitive(campVariant, TravelsSceneDocuments.ClosingPrimitiveName)));
        Assert.Equal(new Vector3(2736, 0, 1296), closing.A);
        Assert.Equal(new Vector3(2736, 0, 1440), closing.B);
        foreach (var key in RefusedKeys)
        {
            Assert.Null(await content.LoadModelAsync(key, token));
        }

        Assert.NotNull(scene.DescribeElement);
        var hub = scene.DescribeElement(0x0100000000000001UL);
        Assert.NotNull(hub);
        Assert.Equal("Map 1", hub.DisplayName);
        KeyValuePair<string, string>[] expected =
        [
            new("Category", NeighborCategory),
            new("Map id", "1"),
            new("Beyond", "map 2's south edge"),
            new("Placed", HubPlaced),
            new("Facing edge", "its north edge leads back to map 2: neither a closing face nor a gate stands there"),
            new("Element ID", "0x0100000000000001")
        ];
        Assert.Equal(expected, hub.Properties);
        var own = scene.DescribeElement(0x0100000000000002UL);
        Assert.NotNull(own);
        Assert.Contains(new KeyValuePair<string, string>("Beyond its passages", MapTwoText), own.Properties);
        Assert.Null(scene.DescribeElement(0x0100000000000004UL));
    }

    /// <summary>
    ///     The world source over the pictured Dawnstar JAR: map 2's variant <c>travels/dungeon/2/open/5/0</c> holds
    ///     no closing faces and keeps the gate of its south side, corners (2592, 3, 5040), (2448, 3, 5040),
    ///     (2448, 131, 5040), (2592, 131, 5040) (the committed values: the shown map's gate stays); the town's
    ///     variant <c>travels/dungeon/1/open/1/1</c> holds one gate, whose A has X 2736 and Z 1296: the east side of
    ///     (18, 9), where one past is map 20's (0, 17) and two past its (1, 17), stored 0 on its return passage, so
    ///     a gate (S5 1.4); its north gate is left out. Control that must fail: the plain town model holds two
    ///     gates.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Source_Dawnstar_KeepsTheGateAndOpensTheTown()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = TravelsSceneTestInstalls.DawnstarJar();
        await using var source = TravelsWorldDocumentSource.OpenDawnstar(install.Root, 1);
        var catalog = await source.LoadCatalogAsync(token);
        var scene = await source.LoadSceneAsync(Entry(catalog, "travels/dungeon/2"), token);
        Assert.NotNull(scene);
        var content = scene.Document.Content;
        Assert.NotNull(content);

        var variant = await content.LoadModelAsync("travels/dungeon/2/open/5/0", token);
        Assert.NotNull(variant);
        Assert.DoesNotContain(variant.Meshes[0].Primitives,
            static primitive => primitive.Name == TravelsSceneDocuments.ClosingPrimitiveName);
        var gate = Assert.Single(Quads(Primitive(variant, "gates")));
        Assert.Equal(new Vector3(2592, 3, 5040), gate.A);
        Assert.Equal(new Vector3(2448, 3, 5040), gate.B);
        Assert.Equal(new Vector3(2448, 131, 5040), gate.C);
        Assert.Equal(new Vector3(2592, 131, 5040), gate.D);

        var town = await content.LoadModelAsync("travels/dungeon/1/open/1/1", token);
        Assert.NotNull(town);
        var townGate = Assert.Single(Quads(Primitive(town, "gates")));
        Assert.Equal(2736f, townGate.A.X);
        Assert.Equal(1296f, townGate.A.Z);
        var plainTown = await content.LoadModelAsync("travels/dungeon/1", token);
        Assert.NotNull(plainTown);
        Assert.Equal(2, Quads(Primitive(plainTown, "gates")).Count);
    }

    /// <summary>
    ///     The world source over the pictured Dawnstar JAR: the town's scene joins the town, map 2 and map 20 into its
    ///     walk (design d20 D17: walls block, doorways never), 3 parts. From the town's (18, 9), layout (26, 17), at
    ///     (3816, 50, 2520), a move of (144, 0, 0) through the gate on its east side
    ///     (<see cref="Source_Dawnstar_KeepsTheGateAndOpensTheTown" />) is taken whole: the corners at X 3936 and 3984,
    ///     Z 2496 and 2544 lie in layout (27, 17), map 20's (0, 17) alone, open on its return passage. Control that
    ///     must fail, production code only: the town's own grid collision at its layout place, the committed walk of
    ///     the hub's scene, gives zero (its column 19 lies outside its grid).
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Source_Dawnstar_TheTownWalksThroughItsGate()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = TravelsSceneTestInstalls.DawnstarJar();
        await using var source = TravelsWorldSource.Open(TravelsWorldGame.Dawnstar, install.Root);
        var catalog = await source.LoadCatalogAsync(token);

        var scene = await source.LoadSceneResultAsync(Entry(catalog, "travels/dungeon/1"), token);

        Assert.NotNull(scene);
        var walk = Assert.IsType<TravelsJoinedCollision>(scene.Document.Collision);
        Assert.Equal(3, walk.Parts.Count);
        var gateCell = new Vector3(3816, 50, 2520);
        var east = new Vector3(144, 0, 0);
        Assert.Equal(east, walk.ResolveHorizontal(gateCell, east, Vector3.UnitY, token));

        var snapshot = scene.Snapshot;
        Assert.NotNull(snapshot);
        var townAlone = new TravelsGridCollision(snapshot.Grid, TravelsWorldSceneBuilder.Origin(snapshot.Map),
            scene.Art.WallHeight);
        Assert.Equal(Vector3.Zero, townAlone.ResolveHorizontal(gateCell, east, Vector3.UnitY, token));
    }

    /// <summary>
    ///     A part list holding a null part is refused with <see cref="ArgumentNullException" /> before any part is
    ///     read. Control that must fail: a build that read each part's neighbor for the shown map's openings before
    ///     checking would end in a <see cref="NullReferenceException" />.
    /// </summary>
    [Fact]
    public void Build_ANullPart_ThrowsArgumentNullException()
    {
        var (layout, map) = Map(2);
        var parts = new TravelsScenePart[1];

        Assert.Throws<ArgumentNullException>(() => TravelsWorldSceneBuilder.Build(BethesdaGame.Stormhold, map,
            Grid(DungeonSize, ReturnPassage), layout, StormholdArt(2), new RecordingContent(), parts));
    }

    /// <summary>
    ///     Map 2 with map 3 beyond its north edge as a one-way neighbor (its south edge does not lead back; design d20
    ///     D17: walked and drawn open): map 2's key opens its north closing faces only (1, no gate) and map 3's key
    ///     opens its south edge and names map 2 (<c>/from/2</c>), so the keys are <c>travels/dungeon/2/open/1/0</c> and
    ///     <c>travels/dungeon/3/open/4/4/from/2</c>; the walk joins 2 parts. Map 2 (world Z -5040 to 0) is open at
    ///     (17, 0) and (17, 1), map 3 (Z -10080 to -5040) at (17, 34) and (16, 34). From map 2's (17, 0) at
    ///     (2520, 50, -4968) a move of (0, 0, -144) is taken whole (the corners at Z -5136 and -5088 lie in map 3's
    ///     row 34, X 2496 and 2544 in its column 17: open). From map 3's (16, 34) at (2376, 50, -5112) a move of
    ///     (0, 0, 144) gives zero: a body at (2376, -4968) stands in map 2's (16, 0), rock (the Z slide is the same
    ///     move; the X slide of 0 stays). Control that must fail, production code only: map 2's own grid collision,
    ///     the committed walk of a scene whose only neighbor does not lead back, resolves the first move to zero.
    /// </summary>
    [Fact]
    public void Build_AOneWayNeighbor_IsWalkedAndDrawnOpen()
    {
        var token = TestContext.Current.CancellationToken;
        var (layout, map) = Map(2);
        var mapTwoGrid = Grid(DungeonSize, NorthEdgeCells);
        TravelsScenePart[] parts =
        [
            Part(MapThreeNeighbor with { Reciprocal = false }, Grid(DungeonSize, SouthEdgePair), 139f)
        ];

        var document = TravelsWorldSceneBuilder.Build(BethesdaGame.Stormhold, map, mapTwoGrid, layout,
            StormholdArt(2), new RecordingContent(), parts).Document;

        Assert.Equal(OneWayKeys, document.Instances.Select(static instance => instance.ModelKey));
        var walk = Assert.IsType<TravelsJoinedCollision>(document.Collision);
        Assert.Equal(2, walk.Parts.Count);
        var inMapTwo = new Vector3(2520, 50, -4968);
        var north = new Vector3(0, 0, -144);
        Assert.Equal(north, walk.ResolveHorizontal(inMapTwo, north, Vector3.UnitY, token));
        Assert.False(walk.IsClear(2376, -4968));
        Assert.Equal(Vector3.Zero,
            walk.ResolveHorizontal(new Vector3(2376, 50, -5112), new Vector3(0, 0, 144), Vector3.UnitY, token));

        var mapTwoAlone = new TravelsGridCollision(mapTwoGrid, new Vector3(0, 0, -5040), 139f);
        Assert.Equal(Vector3.Zero, mapTwoAlone.ResolveHorizontal(inMapTwo, north, Vector3.UnitY, token));
    }

    /// <summary>
    ///     A variant model with a card set (TRAVELS-3D D6 with D5): Dawnstar's town in an install that holds the two
    ///     bandit mid pictures, loaded as a neighbor (<c>travels/dungeon/1/open/1/1</c>), holds five diagnostics in
    ///     the order generated map, geometry, floor and ceiling, object cards, neighbor openings, so the cards'
    ///     diagnostic stays the fourth (index 3, which committed tests read). Controls that must fail: the committed
    ///     loader, which gives no model for an open key; the openings diagnostic added before the cards'.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Source_ACardedVariant_KeepsTheCardsDiagnosticFourth()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = TravelsSceneTestInstalls.DawnstarDirectoryWithObjectPictures(TownPictures);
        await using var source = TravelsWorldSource.Open(TravelsWorldGame.Dawnstar, install.Root);
        _ = await source.LoadCatalogAsync(token);

        var model = await source.LoadModelAsync("travels/dungeon/1/open/1/1", token);

        Assert.NotNull(model);
        Assert.Equal(CardedVariantCodes, model.Diagnostics.Select(static diagnostic => diagnostic.Code));
    }

    /// <summary>The placed two-arm layout and one of its maps.</summary>
    private static (TravelsDungeonLayout Layout, TravelsPlacedMap Map) Map(int id)
    {
        var layout = TravelsDungeonLayout.Build(TravelsWorldTestData.Graph());
        var map = layout.Map(id);
        Assert.NotNull(map);
        return (layout, map);
    }

    /// <summary>
    ///     A shown neighbor with its wall height; its eye height and picture are the synthetic art's (the builder reads
    ///     neither: only the lens's snapshot does).
    /// </summary>
    private static TravelsScenePart Part(TravelsSceneNeighbor neighbor, TravelsInteriorGrid grid, float wallHeight)
    {
        var art = StormholdArt(neighbor.MapId);
        return new TravelsScenePart(neighbor, grid, wallHeight, art.EyeHeight, art.FloorPicture);
    }

    /// <summary>The synthetic Stormhold art of a map (every map cuts the same).</summary>
    private static TravelsSceneArt StormholdArt(int mapId)
    {
        return TravelsSceneArt.Cut(TravelsSceneTestPictures.Stormhold(), mapId);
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

    private static void AssertLocalMaximum(WorldSceneInstance instance, Vector3 maximum)
    {
        Assert.NotNull(instance.LocalBounds);
        Assert.Equal(Vector3.Zero, instance.LocalBounds.Minimum);
        Assert.Equal(maximum, instance.LocalBounds.Maximum);
    }

    private static WorldEntry Entry(WorldCatalog catalog, string id)
    {
        Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
        return entry;
    }

    /// <summary>The walls mesh's primitive of a name.</summary>
    private static ScenePrimitive Primitive(ModelDocument model, string name)
    {
        return Assert.Single(model.Meshes[0].Primitives, primitive => primitive.Name == name);
    }

    /// <summary>A primitive's quads: four vertices each, in a, b, c, d order.</summary>
    private static List<(Vector3 A, Vector3 B, Vector3 C, Vector3 D)> Quads(ScenePrimitive primitive)
    {
        var vertices = primitive.Vertices;
        Assert.Equal(0, vertices.Count % 4);
        var quads = new List<(Vector3 A, Vector3 B, Vector3 C, Vector3 D)>(vertices.Count / 4);
        for (var at = 0; at < vertices.Count; at += 4)
        {
            quads.Add((vertices[at].Position, vertices[at + 1].Position, vertices[at + 2].Position,
                vertices[at + 3].Position));
        }

        return quads;
    }

    /// <summary>A content provider that records every key it is asked for and resolves none.</summary>
    private sealed class RecordingContent : IWorldSceneContentProvider
    {
        /// <summary>The keys asked for, in order.</summary>
        public List<string> Keys { get; } = [];

        /// <inheritdoc />
        public ValueTask<ModelDocument?> LoadModelAsync(string modelKey, CancellationToken cancellationToken)
        {
            Keys.Add(modelKey);
            return ValueTask.FromResult<ModelDocument?>(null);
        }

        /// <inheritdoc />
        public ValueTask<DecodedImage?> LoadSpriteAsync(string spriteKey, CancellationToken cancellationToken)
        {
            Keys.Add(spriteKey);
            return ValueTask.FromResult<DecodedImage?>(null);
        }
    }
}
