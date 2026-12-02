using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     A map shown beyond a passage whose edge facing the shown map does not lead back (design d20 D17): the neighbor a
///     one-way key names (<see cref="TravelsSceneNeighbors.OneWay" />), its read past that edge
///     (<see cref="TravelsSceneNeighbors.OneWayOutside" />), its model under the key that names the shown map
///     (<see cref="TravelsWorldIds.OpenMapFrom" />, <see cref="TravelsWorldSource.LoadModelAsync" />) and its
///     Inspection text.
/// </summary>
/// <remarks>
///     <para>
///         <b>The one-way install</b> (<see cref="TravelsSceneTestInstalls.StormholdOneWayDirectory" />): the two-arm
///         rows with map 3's south link removed (map 3's row [4, -1, -1, -1, 1, 3]). The layout still places map 3 in
///         slot (0, -2) through map 2's north link, origin (0, -70); map 2 stands at (0, -35). By the step rule map 3
///         beyond map 2's north edge stands at (0 - 0, -35 - 35) = (0, -70), shift 0, its layout place too. Map 3's
///         return code 3 still carves its south passage (17, 30) to (17, 34), and map 2's exit code 1 its north passage
///         (17, 0) to (17, 4) (layout rule 4: the generator takes the row's codes, not its links).
///     </para>
///     <para>
///         <b>The hub one-way install</b> (<see cref="TravelsSceneTestInstalls.StormholdHubOneWayDirectory" />): the
///         two-arm rows with map 2's south link removed (map 2's row [3, 21, -1, -1, 1, 3]). The layout still places
///         map 2 in slot (0, -1) through the hub's north link, origin (0, -35); the hub stands at (8, 8). By the step
///         rule map 2 beyond the hub's north edge stands at (8 - 8, 8 - 35) = (0, -27), shift +8: 8 cells south of
///         its layout place, the one case among this class's fixtures where a one-way neighbor's step-rule place and
///         its layout place differ (this class's dungeon-to-dungeon case is flush; a one-way hub beyond a dungeon's
///         edge stands 8 cells north of its own layout place, as <c>TravelsWorldSceneNeighborsTests</c> builds it).
///         Map 2's return code 3 still carves its south passage (17, 30) to (17, 34), and the hub is open across its
///         middle column (9) to every edge (layout rule 5).
///     </para>
///     <para>
///         <b>Model corners.</b> A model's cell (x, y) spans X 144 x to 144 (x + 1) and Z 144 y to 144 (y + 1), so the
///         south side of a map's (17, 34) is the quad with all four corners at Z 5040 and X 2448 or 2592.
///     </para>
/// </remarks>
public sealed class TravelsOneWayNeighborTests
{
    private const string FromKey = "travels/dungeon/3/open/4/4/from/2";

    private const string HubFromKey = "travels/dungeon/2/open/4/4/from/1";

    private const string MapTwoEntry = "travels/dungeon/2";

    private const string HubEntry = "travels/dungeon/1";

    private const ulong MapTwoElement = 0x0100000000000002UL;

    private const ulong MapThreeElement = 0x0100000000000003UL;

    private const string OneWayFacing =
        "its south edge does not lead back to map 2: neither a closing face nor a gate stands there, and past it the " +
        "model reads map 2's cells, so a wall stands only where map 2's cell is rock";

    private const string MapTwoOneWayText =
        "map 3 beyond the north edge; map 1 beyond the south edge, 8 cells north of its place on the layout map, " +
        "where the game's step enters it. The walk crosses into each map beyond; near a passage of that map that " +
        "leads where this view does not walk, the viewer opens that map, and the walk goes on. Map 3 does not lead " +
        "back here: the walk enters it, and its own edge leads where the game's step from it does once the viewer " +
        "opens map 3.";

    private const string OldFacingText = "so the faces its own rule gives";

    private static readonly string[] OneWaySceneKeys =
        ["travels/dungeon/2/open/5/0", FromKey, "travels/dungeon/1/open/1/1"];

    // The hub's scene over the hub one-way rows: the hub opens its north and east closing faces, map 2 (one way) names
    // the hub, map 20 leads back.
    private static readonly string[] HubOneWaySceneKeys =
        ["travels/dungeon/1/open/3/0", HubFromKey, "travels/dungeon/20/open/8/8"];

    // Keys the scene never writes: map 20's north names map 21, not map 3; gates not opened with the closing faces;
    // two edges' closing faces and gates.
    private static readonly string[] RefusedFromKeys =
    [
        "travels/dungeon/3/open/4/4/from/20",
        "travels/dungeon/3/open/4/0/from/2",
        "travels/dungeon/3/open/5/5/from/2"
    ];

    // Map 2 beyond the hub's north edge on the hub one-way rows: the step rule's place (0, -27), its layout place
    // (0, -35), shift +8, not reciprocal.
    private static readonly TravelsSceneNeighbor MapTwoAboveTheHub =
        new(TravelsEdge.North, 2, 35, 0, -27, 0, -35, 8, false);

    private static readonly (int X, int Y)[] NeighborCells = [(16, 34), (17, 34), (18, 34)];

    private static readonly (int X, int Y)[] ShownCells = [(16, 0), (17, 0)];

    // The hub's row 0 open at its two ends and its middle column: (0, 0), (9, 0) and (18, 0).
    private static readonly (int X, int Y)[] HubRowCells = [(0, 0), (9, 0), (18, 0)];

    private static readonly int[] OnlyEighteen = [18];

    private static readonly int[] SixteenToEighteen = [16, 17, 18];

    private static readonly int[] SixteenAndEighteen = [16, 18];

    private static readonly (int X, int Y)[] OnlyTheNorthRead = [(17, -1)];

    /// <summary>
    ///     On the one-way layout, the key's openings (south, south) with shown map 2 rebuild the record
    ///     <see cref="TravelsSceneNeighbors.Find" /> gives in map 2's scene: (North, 3, 35, 0, -70, 0, -70, 0, false).
    ///     Null, never a throw: openings (south, none), two edges (north and south, both), shown map 20 (whose north
    ///     names map 21), map 3 from itself, and map 38, which the layout does not place. Control that must fail: on
    ///     the two-arm layout map 3's south names map 2, so the neighbor leads back and a key naming map 2 for it is
    ///     one the scene never writes: null there, where a rule without that check returns the record.
    /// </summary>
    [Fact]
    public void OneWay_RebuildsTheNeighborOfAFromKey()
    {
        var layout = TravelsDungeonLayout.Build(TravelsWorldTestData.Graph(TravelsSceneTestInstalls.OneWayRows()));
        Assert.True(layout.IsPlaced);
        var southSouth = new TravelsSceneOpenings(TravelsSceneEdges.South, TravelsSceneEdges.South);
        var northSouth = TravelsSceneEdges.North | TravelsSceneEdges.South;

        Assert.Equal(new TravelsSceneNeighbor(TravelsEdge.North, 3, 35, 0, -70, 0, -70, 0, false),
            TravelsSceneNeighbors.OneWay(layout, 3, southSouth, 2));
        Assert.Null(TravelsSceneNeighbors.OneWay(layout, 3,
            new TravelsSceneOpenings(TravelsSceneEdges.South, TravelsSceneEdges.None), 2));
        Assert.Null(TravelsSceneNeighbors.OneWay(layout, 3, new TravelsSceneOpenings(northSouth, northSouth), 2));
        Assert.Null(TravelsSceneNeighbors.OneWay(layout, 3, southSouth, 20));
        Assert.Null(TravelsSceneNeighbors.OneWay(layout, 3, southSouth, 3));
        Assert.Null(TravelsSceneNeighbors.OneWay(layout, 38, southSouth, 2));

        var twoArm = TravelsDungeonLayout.Build(TravelsWorldTestData.Graph());
        Assert.Null(TravelsSceneNeighbors.OneWay(twoArm, 3, southSouth, 2));
    }

    /// <summary>
    ///     Across a hub edge, on the hub one-way layout: the key's openings (south, south) with shown map 1 rebuild the
    ///     record by the step rule, (North, 2, 35, 0, -27, 0, -35, 8, false), the hub's scene's place for map 2 (the hub
    ///     at (8, 8), map 2 at (8 - 8, 8 - 35)), 8 cells south of its layout place (0, -35). Controls that must fail: a
    ///     rebuild at the layout place gives OriginY -35, which every dungeon-to-dungeon case of
    ///     <see cref="OneWay_RebuildsTheNeighborOfAFromKey" /> cannot see (their step-rule place is their layout place);
    ///     on the two-arm layout map 2's south names the hub, so the key is one the scene never writes: null.
    /// </summary>
    [Fact]
    public void OneWay_AcrossAHubEdge_RebuildsTheStepRulePlace()
    {
        var layout = TravelsDungeonLayout.Build(TravelsWorldTestData.Graph(TravelsSceneTestInstalls.HubOneWayRows()));
        Assert.True(layout.IsPlaced);
        var southSouth = new TravelsSceneOpenings(TravelsSceneEdges.South, TravelsSceneEdges.South);

        Assert.Equal(MapTwoAboveTheHub, TravelsSceneNeighbors.OneWay(layout, 2, southSouth, 1));

        var twoArm = TravelsDungeonLayout.Build(TravelsWorldTestData.Graph());
        Assert.Null(TravelsSceneNeighbors.OneWay(twoArm, 2, southSouth, 1));
    }

    /// <summary>
    ///     The read of map 3 beyond the two-arm map 2's north edge (map 2's origin (0, -35); the neighbor
    ///     (North, 3, 35, 0, -70, 0, -70, 0, false)), map 3's cells (16, 34), (17, 34) and (18, 34) open, map 2's
    ///     (16, 0) and (17, 0) open, map 3's own read always rock: past map 3's south edge it reads map 2's stored cell
    ///     at (x + 0 - 0, y - 70 + 35), so (17, 35) is map 2's (17, 0), open; (18, 35) its (18, 0), rock; (17, 36) its
    ///     (17, 1), rock (two past the edge reads the next row, not the border row again); (40, 35) lies outside map 2,
    ///     rock; (17, -1) is past map 3's north edge, which is not its facing edge, so map 3's own read gives it, and
    ///     that is the only point the own read is asked for. Built with (south, south) openings over this read, the
    ///     model's south walls on row 34 stand at x 18 only (where map 2's cell is rock), and no closing face or gate
    ///     stands on a south side. Control that must fail: the own read with the same openings walls x 16, 17 and 18.
    /// </summary>
    [Fact]
    public void OneWayOutside_OpensWhereTheShownCellIsOpen_WallsWhereRock()
    {
        var layout = TravelsDungeonLayout.Build(TravelsWorldTestData.Graph());
        var shown = layout.Map(2);
        Assert.NotNull(shown);
        Assert.Equal((0, -35), (shown.OriginX, shown.OriginY));
        var neighbor = new TravelsSceneNeighbor(TravelsEdge.North, 3, 35, 0, -70, 0, -70, 0, false);
        var grid = Grid(TravelsDungeonLayout.DungeonSize, NeighborCells);
        var shownGrid = Grid(TravelsDungeonLayout.DungeonSize, ShownCells);
        var ownReads = new List<(int X, int Y)>();
        var read = TravelsSceneNeighbors.OneWayOutside(neighbor, shown, shownGrid, (x, y) =>
        {
            ownReads.Add((x, y));
            return TravelsCellBits.Rock;
        });

        Assert.Equal(TravelsCellBits.Open, read(17, 35));
        Assert.Equal(TravelsCellBits.Rock, read(18, 35));
        Assert.Equal(TravelsCellBits.Rock, read(17, 36));
        Assert.Equal(TravelsCellBits.Rock, read(40, 35));
        Assert.Equal(TravelsCellBits.Rock, read(17, -1));
        Assert.Equal(OnlyTheNorthRead, ownReads);

        var metrics = TravelsSceneArt.Cut(TravelsSceneTestPictures.Stormhold(), 3).Metrics;
        var southSouth = new TravelsSceneOpenings(TravelsSceneEdges.South, TravelsSceneEdges.South);
        var faces = TravelsSceneGeometry.Build(grid, read, metrics, southSouth);
        Assert.Equal(OnlyEighteen, SouthWallColumns(faces));
        Assert.DoesNotContain(faces.Closings, static quad => quad.Side == TravelsEdge.South);
        Assert.DoesNotContain(faces.Gates, static quad => quad.Side == TravelsEdge.South);

        var own = TravelsSceneGeometry.Build(grid, static (_, _) => TravelsCellBits.Rock, metrics, southSouth);
        Assert.Equal(SixteenToEighteen, SouthWallColumns(own));
    }

    /// <summary>
    ///     The read of map 2 beyond the hub's north edge, one way (the record of
    ///     <see cref="OneWay_AcrossAHubEdge_RebuildsTheStepRulePlace" />; the hub at its layout place (8, 8), open on
    ///     its row 0 only at (0, 0), (9, 0) and (18, 0); map 2's own read always rock): past map 2's south edge it reads
    ///     the hub's stored cell at (x + 0 - 8, y - 27 - 8), so (17, 35) is the hub's (9, 0), open; (8, 35) its (0, 0)
    ///     and (26, 35) its (18, 0), open; (16, 35) its (8, 0) and (18, 35) its (10, 0), rock; (17, 36) its (9, 1),
    ///     rock; (7, 35) and (27, 35) lie past the hub's west and east sides (x -1 and 19), rock. Built with (south,
    ///     south) openings over map 2's open (16, 34), (17, 34) and (18, 34), the model's south walls on row 34 stand at
    ///     x 16 and 18 only. Controls that must fail: a read placed by the layout origin, (x - 8, y - 43), reads (17, 35)
    ///     at the hub's (9, -8), rock, and walls x 16, 17 and 18; a read that left out the shown map's origin, (x,
    ///     y - 27), reads (17, 35) at the hub's (17, 8), rock. The dungeon read of
    ///     <see cref="OneWayOutside_OpensWhereTheShownCellIsOpen_WallsWhereRock" /> cannot tell the first from the right
    ///     rule (its step-rule origin is its layout origin).
    /// </summary>
    [Fact]
    public void OneWayOutside_AcrossAHubEdge_ReadsWhereTheSceneShowsTheHub()
    {
        var layout = TravelsDungeonLayout.Build(TravelsWorldTestData.Graph(TravelsSceneTestInstalls.HubOneWayRows()));
        var hub = layout.Map(1);
        Assert.NotNull(hub);
        Assert.Equal((8, 8, 19), (hub.OriginX, hub.OriginY, hub.Size));
        var hubGrid = Grid(TravelsDungeonLayout.HubSize, HubRowCells);
        var read = TravelsSceneNeighbors.OneWayOutside(MapTwoAboveTheHub, hub, hubGrid,
            static (_, _) => TravelsCellBits.Rock);

        Assert.Equal(TravelsCellBits.Open, read(17, 35));
        Assert.Equal(TravelsCellBits.Open, read(8, 35));
        Assert.Equal(TravelsCellBits.Open, read(26, 35));
        Assert.Equal(TravelsCellBits.Rock, read(16, 35));
        Assert.Equal(TravelsCellBits.Rock, read(18, 35));
        Assert.Equal(TravelsCellBits.Rock, read(17, 36));
        Assert.Equal(TravelsCellBits.Rock, read(7, 35));
        Assert.Equal(TravelsCellBits.Rock, read(27, 35));

        var metrics = TravelsSceneArt.Cut(TravelsSceneTestPictures.Stormhold(), 2).Metrics;
        var southSouth = new TravelsSceneOpenings(TravelsSceneEdges.South, TravelsSceneEdges.South);
        var faces = TravelsSceneGeometry.Build(Grid(TravelsDungeonLayout.DungeonSize, NeighborCells), read, metrics,
            southSouth);
        Assert.Equal(SixteenAndEighteen, SouthWallColumns(faces));
    }

    /// <summary>
    ///     The world source over the one-way install: map 2's scene shows map 3 first, not reciprocal (a guard), its
    ///     instance keys <c>travels/dungeon/2/open/5/0</c>, <c>travels/dungeon/3/open/4/4/from/2</c> and
    ///     <c>travels/dungeon/1/open/1/1</c>, its walk a joined collision of 3 parts (map 3 walked too). The from key's
    ///     model loads, is the same object on a second load and another object than the plain open key's
    ///     <c>travels/dungeon/3/open/4/4</c>; its walls mesh holds no quad on the south side of map 3's (17, 34), since
    ///     past it map 2's (17, 0) is open (map 2's exit code 1 carves it, Inferred from layout rule 4). Null for keys
    ///     the scene never writes: shown map 20, gates not opened, two edges; and on the two-arm install, where map 3's
    ///     south leads back to map 2, for the same from key. Control that must fail: the plain <c>travels/dungeon/3</c>
    ///     model, which reads its own row past that edge (it names no map there, so rock), holds a wall quad there.
    ///     This install cannot tell the shown map's grid from the neighbor's own (map 3's (17, 0) is open too): see
    ///     <see cref="Source_AFromKeyAcrossTheHub_ReadsTheHubsCells" />.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Source_AFromKey_BuildsTheOneWayModelOpenOnTheShownMap()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = TravelsSceneTestInstalls.StormholdOneWayDirectory();
        await using var source = TravelsWorldSource.Open(TravelsWorldGame.Stormhold, install.Root);
        var catalog = await source.LoadCatalogAsync(token);

        var scene = await source.LoadSceneResultAsync(TravelsWorldFadeSourceTests.Entry(catalog, MapTwoEntry), token);

        Assert.NotNull(scene);
        Assert.Equal(3, scene.Neighbors[0].MapId);
        Assert.False(scene.Neighbors[0].Reciprocal);
        Assert.Equal(OneWaySceneKeys, scene.Document.Instances.Select(static instance => instance.ModelKey));
        var walk = Assert.IsType<TravelsJoinedCollision>(scene.Document.Collision);
        Assert.Equal(3, walk.Parts.Count);

        var oneWay = await source.LoadModelAsync(FromKey, token);
        Assert.NotNull(oneWay);
        Assert.Same(oneWay, await source.LoadModelAsync(FromKey, token));
        var opened = await source.LoadModelAsync("travels/dungeon/3/open/4/4", token);
        Assert.NotNull(opened);
        Assert.NotSame(oneWay, opened);
        Assert.False(HoldsTheSouthSideOfSeventeen(oneWay));
        var plain = await source.LoadModelAsync("travels/dungeon/3", token);
        Assert.NotNull(plain);
        Assert.True(HoldsTheSouthSideOfSeventeen(plain));
        foreach (var key in RefusedFromKeys)
        {
            Assert.Null(await source.LoadModelAsync(key, token));
        }

        using var twoArmInstall = TravelsSceneTestInstalls.StormholdDirectory();
        await using var twoArm = TravelsWorldSource.Open(TravelsWorldGame.Stormhold, twoArmInstall.Root);
        _ = await twoArm.LoadCatalogAsync(token);
        Assert.Null(await twoArm.LoadModelAsync(FromKey, token));
    }

    /// <summary>
    ///     The world source over the hub one-way install: the hub's scene shows map 2 beyond its north edge first, at
    ///     its step-rule place, not reciprocal (the record of <see cref="OneWay_AcrossAHubEdge_RebuildsTheStepRulePlace" />,
    ///     so the scene's find and the key's rebuild agree), with the instance keys <c>travels/dungeon/1/open/3/0</c>,
    ///     <c>travels/dungeon/2/open/4/4/from/1</c> and <c>travels/dungeon/20/open/8/8</c>. The from key's model holds no
    ///     quad on the south side of map 2's (17, 34) (open: its return code 3 carves its south passage, layout rule 4):
    ///     past it, at (17, 35), the model reads the HUB's stored cell where the hub's scene places it, (9, 0), open
    ///     (layout rule 5: the hub is open across its middle column). Controls that must fail: the plain open key
    ///     <c>travels/dungeon/2/open/4/4</c>, whose own read past a south link of -1 is rock, holds a wall quad there;
    ///     so does a model that read map 2's own grid at the translated cell (its (9, 0), rock: the generator's rooms
    ///     lie within cells 3 to 31, Inferred as in <c>TravelsWorldSceneNeighborsTests</c>) or placed map 2 by its
    ///     layout origin (the hub's (9, -8), outside it), neither of which
    ///     <see cref="Source_AFromKey_BuildsTheOneWayModelOpenOnTheShownMap" /> can see.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Source_AFromKeyAcrossTheHub_ReadsTheHubsCells()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = TravelsSceneTestInstalls.StormholdHubOneWayDirectory();
        await using var source = TravelsWorldSource.Open(TravelsWorldGame.Stormhold, install.Root);
        var catalog = await source.LoadCatalogAsync(token);

        var hub = await source.LoadSceneResultAsync(TravelsWorldFadeSourceTests.Entry(catalog, HubEntry), token);

        Assert.NotNull(hub);
        Assert.Equal(MapTwoAboveTheHub, hub.Neighbors[0]);
        Assert.Equal(HubOneWaySceneKeys, hub.Document.Instances.Select(static instance => instance.ModelKey));

        var oneWay = await source.LoadModelAsync(HubFromKey, token);
        Assert.NotNull(oneWay);
        Assert.False(HoldsTheSouthSideOfSeventeen(oneWay));
        var opened = await source.LoadModelAsync("travels/dungeon/2/open/4/4", token);
        Assert.NotNull(opened);
        Assert.NotSame(oneWay, opened);
        Assert.True(HoldsTheSouthSideOfSeventeen(opened));
    }

    /// <summary>
    ///     The Inspection of map 2's scene over the one-way install: map 3's "Facing edge" says its south edge does not
    ///     lead back to map 2, that neither a closing face nor a gate stands there and that past it the model reads
    ///     map 2's cells; map 2's "Beyond its passages" names map 3 and the hub, says the walk crosses into each and
    ///     ends with map 3's one-way sentence (map 2's east edge holds no open cell in a generated grid). Control that
    ///     must fail: the old one-way text "so the faces its own rule gives stand there" is not in map 3's rows.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Source_OneWayInspection_SaysTheEdgeIsOpen()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = TravelsSceneTestInstalls.StormholdOneWayDirectory();
        await using var source = TravelsWorldDocumentSource.OpenStormhold(install.Root, 1);
        var catalog = await source.LoadCatalogAsync(token);

        var scene = await source.LoadSceneAsync(TravelsWorldFadeSourceTests.Entry(catalog, MapTwoEntry), token);

        Assert.NotNull(scene);
        Assert.NotNull(scene.DescribeElement);
        var mapThree = scene.DescribeElement(MapThreeElement);
        Assert.NotNull(mapThree);
        Assert.Contains(new KeyValuePair<string, string>("Facing edge", OneWayFacing), mapThree.Properties);
        Assert.DoesNotContain(mapThree.Properties,
            static row => row.Value.Contains(OldFacingText, StringComparison.Ordinal));
        var own = scene.DescribeElement(MapTwoElement);
        Assert.NotNull(own);
        Assert.Contains(new KeyValuePair<string, string>("Beyond its passages", MapTwoOneWayText), own.Properties);
    }

    /// <summary>The columns of the south-side walls on row 34, in build order.</summary>
    private static List<int> SouthWallColumns(TravelsSceneFaces faces)
    {
        return faces.Walls.Where(static quad => quad.Side == TravelsEdge.South && quad.Y == 34)
            .Select(static quad => quad.X).ToList();
    }

    /// <summary>
    ///     Whether the walls mesh (walls, closing faces and gates) holds a quad whose four corners have Z 5040 and X
    ///     from 2448 to 2592: the south side of cell (17, 34).
    /// </summary>
    private static bool HoldsTheSouthSideOfSeventeen(ModelDocument model)
    {
        foreach (var primitive in model.Meshes[0].Primitives)
        {
            var vertices = primitive.Vertices;
            Assert.Equal(0, vertices.Count % 4);
            for (var at = 0; at < vertices.Count; at += 4)
            {
                var all = true;
                for (var corner = at; corner < at + 4; corner++)
                {
                    var position = vertices[corner].Position;
                    all &= position.Z == 5040f && position.X >= 2448f && position.X <= 2592f;
                }

                if (all)
                {
                    return true;
                }
            }
        }

        return false;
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
}
