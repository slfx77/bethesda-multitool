using System.Numerics;
using BethesdaMultitool.CLI.Commands.Classic;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds.VanBuren;
using BethesdaMultitool.Tests.Core.Formats.VanBuren;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;
using static BethesdaMultitool.Tests.Core.Worlds.VanBuren.VanBurenWorldTestData;

namespace BethesdaMultitool.Tests.Core.Worlds.VanBuren;

/// <summary>
///     What a Van Buren install's levels are, where everything in one lies and what its map and its PNG export show,
///     over a synthetic install with one complete level, one test level without a scene, a scene that no map names and
///     a map that does not read.
/// </summary>
public sealed class VanBurenWorldSourceTests
{
    /// <summary>Two cells a world unit: an 8 x 8 grid over the level's 4 x 4 units.</summary>
    private const int Cells = 8;

    private const uint Green = 0xFF00_FF00;
    private const uint Black = 0xFF00_0000;

    /// <summary>
    ///     The catalog lists every map under the stem its header states, in the order of the maps' own names, the
    ///     developers' tests apart, then the scenes no map names. A level without a scene says so and still opens; a
    ///     map that does not read is listed with its reason and opens nothing.
    /// </summary>
    [Fact]
    public async Task Catalog_ListsMapsByTheirStemAndLooseScenes()
    {
        using var data = Install();
        await using var source = data.Open(7);

        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        Assert.Equal(7, catalog.SourceGeneration);
        Assert.Equal([("van-buren/levels", "Levels"), ("van-buren/test-levels", "Test levels"),
            ("van-buren/scenes", "Scenes that no map uses")], catalog.Groups.Select(group => (group.Id, group.Label)));
        Assert.Equal(
            [
                ("van-buren/level/02_bunker", "02 Bunker", "van-buren/levels", "Maps.grp, 00_Bunker; 3 placed objects"),
                ("van-buren/level/01_broken", "01 Broken", "van-buren/levels", "Maps.grp, 01_Broken; 0 placed objects"),
                ("van-buren/level/loose_scene", "Loose Scene", "van-buren/scenes", "Maps.grp"),
                ("van-buren/level/test_room", "Test Room", "van-buren/test-levels",
                    "Maps.grp, zz_TestMapsRoom; 1 placed object; no scene in this build: markers only")
            ],
            catalog.Entries.Select(entry => (entry.Id, entry.Label, entry.GroupId, entry.Detail!)));
        var broken = catalog.Entries[1];
        Assert.Equal((WorldEntryKind.Other, WorldCapabilities.None), (broken.Kind, broken.Capabilities));
        Assert.NotNull(broken.UnavailableReason);
        Assert.Null(broken.Coordinates);
        Assert.All(catalog.Entries.Where(entry => entry != broken), entry =>
        {
            // Only a level whose scene the build holds has a 3D view.
            Assert.Equal((WorldEntryKind.Level, entry.Id == "van-buren/level/test_room"
                ? WorldCapabilities.Map2D
                : WorldCapabilities.Map2D | WorldCapabilities.Scene3D), (entry.Kind, entry.Capabilities));
            Assert.NotNull(entry.Coordinates);
            Assert.Null(entry.UnavailableReason);
        });
        Assert.Null(await source.LoadMapAsync(broken, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     The map's y runs against the world's Z, so north (high Z) is up; the scene's box frames the level and the
    ///     walk grid's first row lies on its low Z edge.
    /// </summary>
    [Fact]
    public async Task Level_LiesWhereItsSceneAndGridSay()
    {
        using var data = Install();
        await using var source = data.Open();

        var level = await LevelAsync(source, "02_Bunker");

        Assert.Equal(new MapPoint(2, -5), VanBurenWorldFrame.ToMap(new VanBurenVector3(2, 9, 5)));
        Assert.Equal(new MapRectangle(-1, -2, 4, 4), level.Bounds);
        Assert.Equal(level.Bounds, level.GridBounds);
        Assert.Equal(new Vector3(51, 102, 255) / 255f, level.Ambient);
        Assert.False(level.AmbientAssumed);
        Assert.NotNull(level.AreaMap);
        Assert.Equal(["Cow", null, null], level.EntityNames);
        Assert.Equal((Cells, Cells), (level.WalkGrid!.Width, level.WalkGrid.Height));
    }

    /// <summary>
    ///     A map without a scene is framed by what it places, with a margin; a scene without a map has no placements
    ///     and takes white light for what would stand in it. An area map of another size than the walk grid is left
    ///     out, since it would not lie on the level.
    /// </summary>
    [Fact]
    public async Task Levels_WithHalfTheirFilesStillRead()
    {
        using var data = Install();
        await using var source = data.Open();

        var room = await LevelAsync(source, "Test_Room");
        var loose = await LevelAsync(source, "Loose_Scene");

        Assert.Null(room.Scene);
        Assert.Equal(new MapRectangle(6, -24, 8, 8), room.Bounds);
        Assert.Null(room.AreaMap);
        Assert.NotNull(room.WalkGrid);
        Assert.Null(loose.Map);
        Assert.Empty(loose.EntityNames);
        Assert.Equal((Vector3.One, true), (loose.Ambient, loose.AmbientAssumed));
        Assert.Null(loose.GridBounds);
    }

    /// <summary>
    ///     The map offers its pictures one at a time, the top view without roofs first, then a layer for each kind of
    ///     placement the level has and none for the kinds it lacks.
    /// </summary>
    [Fact]
    public async Task Map_OffersItsPicturesInTurnsAndAMarkerLayerAKind()
    {
        using var data = Install();
        await using var source = data.Open();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var map = (await source.LoadMapAsync(catalog.Entries[0], token))!;

        var layers = map.Document.Layers;
        Assert.Equal(
            [
                (VanBurenWorldMapBuilder.LiftedLayerId, true), (VanBurenWorldMapBuilder.RoofsLayerId, false),
                (VanBurenWorldMapBuilder.HeightLayerId, false), (VanBurenWorldMapBuilder.AreaMapLayerId, false),
                (VanBurenWorldMapBuilder.WalkGridLayerId, false), (VanBurenWorldMarkers.TriggersLayerId, false),
                (VanBurenWorldMarkers.PathsLayerId, false), (VanBurenWorldMarkers.NavPointsLayerId, false),
                (VanBurenWorldMarkers.EntryPointsLayerId, true), (VanBurenWorldMarkers.EntitiesLayerId, true)
            ], layers.Select(layer => (layer.Id, layer.Visible)));
        Assert.All(layers.Take(5),
            layer => Assert.Equal(VanBurenWorldMapBuilder.PictureGroupId, layer.ExclusiveGroupId));
        Assert.All(layers.Skip(5), layer => Assert.Null(layer.ExclusiveGroupId));
        Assert.All(layers.Take(3), layer => Assert.NotNull(layer.TileSource));
        Assert.Equal(map.Level.Bounds, map.Document.Bounds);

        var loose = (await source.LoadMapAsync(catalog.Entries[2], token))!;
        Assert.Equal(3, loose.Document.Layers.Count);
        var room = (await source.LoadMapAsync(catalog.Entries[3], token))!;
        Assert.Equal((VanBurenWorldMapBuilder.WalkGridLayerId, true), (room.Document.Layers[0].Id,
            room.Document.Layers[0].Visible));
    }

    /// <summary>
    ///     Every marker stands at its stored place with a name a reader knows: the English one where the template has
    ///     one, else the template's. The unused entry point slots, stored at zero, make no marker, and two navigation
    ///     points that name each other share one line.
    /// </summary>
    [Fact]
    public async Task Markers_StandWhereTheMapPutsThem()
    {
        using var data = Install();
        await using var source = data.Open();
        var token = TestContext.Current.CancellationToken;
        var map = (await source.LoadMapAsync((await source.LoadCatalogAsync(token)).Entries[0], token))!;

        Assert.Equal(
            [
                ("Cow", new MapPoint(1, -1), VanBurenWorldLegend.Critter),
                ("Metal Door", new MapPoint(2, 1), VanBurenWorldLegend.Door),
                ("Stimpak", new MapPoint(0, 0), VanBurenWorldLegend.Item)
            ], Markers(VanBurenWorldMarkers.EntitiesLayerId));
        Assert.Equal([("Entry point 1", new MapPoint(1, 1), VanBurenWorldLegend.EntryPoint)],
            Markers(VanBurenWorldMarkers.EntryPointsLayerId));
        Assert.Equal([("To 04_Tutorial_Vault", new MapPoint(1, -1), VanBurenWorldLegend.Trigger)],
            Markers(VanBurenWorldMarkers.TriggersLayerId));
        Assert.Equal([("Patrol", new MapPoint(0, 0), VanBurenWorldLegend.Path)],
            Markers(VanBurenWorldMarkers.PathsLayerId));
        Assert.Equal([1, 2, 3],
            Markers(VanBurenWorldMarkers.NavPointsLayerId).Select(marker => marker.Label[^1] - '0'));
        Assert.Equal((MapShapeKind.Polygon, 4), Shape(VanBurenWorldMarkers.TriggersLayerId));
        Assert.Equal((MapShapeKind.Polygon, 3), Shape(VanBurenWorldMarkers.PathsLayerId));
        Assert.Equal((MapShapeKind.Polyline, 2), Shape(VanBurenWorldMarkers.NavPointsLayerId));

        IEnumerable<(string Label, MapPoint Position, int Category)> Markers(string layer)
        {
            return map.Document.Layers.Single(candidate => candidate.Id == layer).Markers
                .Select(marker => (marker.Label, marker.Position, marker.CategoryIndex));
        }

        (MapShapeKind, int) Shape(string layer)
        {
            var shape = Assert.Single(map.Document.Layers.Single(candidate => candidate.Id == layer).Shapes);
            return (shape.Kind, shape.Points.Count);
        }
    }

    /// <summary>A marker's card says what the map stores about it, angles in degrees.</summary>
    [Fact]
    public async Task Card_TellsWhatTheMapStores()
    {
        using var data = Install();
        await using var source = data.Open();
        var token = TestContext.Current.CancellationToken;
        var entry = (await source.LoadCatalogAsync(token)).Entries[0];
        var map = (await source.LoadMapAsync(entry, token))!;

        var cow = Card(VanBurenWorldMarkers.EntitiesLayerId);
        var exit = Card(VanBurenWorldMarkers.TriggersLayerId);

        Assert.Equal("Creatures and people", cow["Category"]);
        Assert.Equal("Cow", cow["Name"]);
        Assert.Equal("CrittersCow.CRT", cow["Template"]);
        Assert.Equal("1, 0, 1", cow["Position (x, height, z)"]);
        Assert.StartsWith("90", cow["Rotation (degrees)"], StringComparison.Ordinal);
        Assert.Equal("1, -1", cow["Map position"]);
        Assert.Equal("04_Tutorial_Vault", exit["Leads to"]);
        Assert.Equal("4", exit["Corners"]);

        Dictionary<string, string> Card(string layer)
        {
            var marker = map.Document.Layers.Single(candidate => candidate.Id == layer).Markers[0];
            return VanBurenWorldInspection.DescribeMarker(map, marker).Properties
                .ToDictionary(static pair => pair.Key, static pair => pair.Value);
        }
    }

    /// <summary>A template's extension is its category.</summary>
    [Theory]
    [InlineData("CrittersCow.CRT", VanBurenWorldLegend.Critter)]
    [InlineData("Gate.dor", VanBurenWorldLegend.Door)]
    [InlineData("Locker.CON", VanBurenWorldLegend.Container)]
    [InlineData("Computer.USE", VanBurenWorldLegend.Usable)]
    [InlineData("Rock.ITM", VanBurenWorldLegend.Item)]
    [InlineData("Pistol.WEA", VanBurenWorldLegend.Item)]
    [InlineData("Robe.ARM", VanBurenWorldLegend.Item)]
    [InlineData("Shells.AMO", VanBurenWorldLegend.Item)]
    [InlineData("Scenery.INT", VanBurenWorldLegend.OtherEntity)]
    [InlineData("Nothing", VanBurenWorldLegend.OtherEntity)]
    public void Category_FollowsTheTemplatesExtension(string template, int category)
    {
        Assert.Equal(category, VanBurenWorldLegend.Category(template));
    }

    /// <summary>An element's id gives back its kind and place in the list; a stranger's id gives nothing.</summary>
    [Fact]
    public void ElementIds_ReadBack()
    {
        for (var family = VanBurenWorldLegend.EntityFamily; family <= VanBurenWorldLegend.NavPointFamily; family++)
        {
            Assert.True(VanBurenWorldLegend.TryDecode(VanBurenWorldLegend.Element(family, 4321), out var kind,
                out var ordinal));
            Assert.Equal((family, 4321), (kind, ordinal));
        }

        Assert.False(VanBurenWorldLegend.TryDecode(5, out _, out _));
        Assert.False(VanBurenWorldLegend.TryDecode(9UL << 56, out _, out _));
        Assert.False(VanBurenWorldLegend.TryDecode((1UL << 56) | 0x8000_0000UL, out _, out _));
    }

    /// <summary>An entry of another generation is refused, and a closed source opens nothing more.</summary>
    [Fact]
    public async Task Source_RefusesStrangersAndClosesForGood()
    {
        using var data = Install();
        var source = data.Open(3);
        await using var other = VanBurenWorldSource.Open(data.Root, 4);
        var token = TestContext.Current.CancellationToken;
        var entry = (await source.LoadCatalogAsync(token)).Entries[0];
        var stranger = (await other.LoadCatalogAsync(token)).Entries[0];

        source.Validate(entry);
        Assert.Throws<ArgumentException>(() => source.Validate(stranger));
        var map = (await source.LoadMapAsync(entry, token))!;
        Assert.NotNull(map);

        await source.DisposeAsync();
        await source.DisposeAsync();
        await Assert.ThrowsAnyAsync<ObjectDisposedException>(async () => await source.LoadMapAsync(entry, token));
        Assert.Throws<DirectoryNotFoundException>(() => VanBurenWorldSource.Open(data.Root + "-missing"));
    }

    /// <summary>
    ///     The export writes the level's five pictures, and the walk grid's first row lies at the bottom of its
    ///     picture as of the top view. ⚠ Near miss: the grid in its stored order, which is the level upside down.
    ///     The level is named as the game spells it, which is not how its id does.
    /// </summary>
    [Fact]
    public void Export_WritesEveryPictureTheSameWayUp()
    {
        using var data = Install();
        data.Write();
        var output = Path.Combine(data.Root, "out");

        var written = VanBurenTopViewCommandSupport.Export(data.Root, "van-buren/level/02_Bunker", null, "textures",
            null, output, TestContext.Current.CancellationToken);

        Assert.Equal(["02_Bunker_top.png", "02_Bunker_height.png", "02_Bunker_roofs.png", "02_Bunker_area.png",
            "02_Bunker_walk.png"], written.Select(static layer => Path.GetFileName(layer.Path)));
        // Every picture states what it shows; none falls back to Arena's count of voxel ids.
        Assert.All(written, static layer => Assert.False(string.IsNullOrEmpty(layer.Report)));
        Assert.Contains(" of 64 cells blocked", written[4].Report, StringComparison.Ordinal);
        var top = TopDownImage.Decode(File.ReadAllBytes(written[0].Path));
        var walk = TopDownImage.Decode(File.ReadAllBytes(written[4].Path));
        Assert.Equal((64, 64), (top.Width, top.Height));
        Assert.Equal((Cells, Cells), (walk.Width, walk.Height));
        // The red quarter of the floor is the low X, low Z one, and the grid blocks the same cells (47). The map's
        // color, (51, 102, 255), does not darken the level's own surfaces.
        Assert.Equal((255u, 0u, 0u), Color(top, 8, 56));
        Assert.Equal((0u, 255u, 0u), Color(top, 8, 8));
        Assert.Equal(Color(walk, 0, 7), Color(walk, 3, 4));
        Assert.NotEqual(Color(walk, 0, 7), Color(walk, 0, 0));
        Assert.NotEqual(Color(walk, 0, 7), Color(walk, 7, 7));
    }

    /// <summary>The export refuses what a level does not have, naming it, and an unknown level.</summary>
    [Theory]
    [InlineData("van-buren/level/02_bunker", "0", "textures", "--storey")]
    [InlineData("van-buren/level/02_bunker", null, "diagnostic", "--colors")]
    [InlineData("van-buren/level/nowhere", null, "textures", "nowhere")]
    [InlineData("van-buren/level/01_broken", null, "textures", "01_broken")]
    public void Export_RefusesWhatALevelLacks(string entry, string? storey, string colors, string named)
    {
        using var data = Install();
        data.Write();
        var output = Path.Combine(data.Root, "out");

        var failure = Assert.Throws<InvalidOperationException>(() => VanBurenTopViewCommandSupport.Export(data.Root,
            entry, storey, colors, null, output, TestContext.Current.CancellationToken));

        Assert.Contains(named, failure.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(output));
    }

    private static (uint Red, uint Green, uint Blue) Color(TopDownImage image, int column, int row)
    {
        var texel = image.Texel(column, row);
        return (texel & 0xFF, (texel >> 8) & 0xFF, (texel >> 16) & 0xFF);
    }

    private static VanBurenWorldTestData Install()
    {
        var data = new VanBurenWorldTestData();
        data.Strings.AddRange(["Unused", "Cow"]);
        data.AddTemplate("_CRT", "CrittersCow", 2);
        data.AddTemplate("_DOR", "Metal_Door", 0);
        var scene = new VanBurenTestScene { Box = (new Vector3(-1, 0, -2), new Vector3(3, 4, 2)) };
        var plain = scene.AddMaterial("BASE_LM");
        scene.Textures.Add("White.tga");
        scene.LightMaps.Add("02_Bunker_0.ctx");
        scene.AddFloor((-1, -2, 1, 0), 0, (plain, 1, 0), color: 0xFFFF_0000);
        scene.AddFloor((-1, 0, 1, 2), 0, (plain, 1, 0), color: 0xFF00_FF00);
        var loose = new VanBurenTestScene();
        loose.AddFloor((0, 0, 4, 4), 0, (loose.AddMaterial("NO_TEXTURE"), 0, 0));
        // Low columns and low rows are blocked: the low X, low Z quarter.
        var grid = Grid(Cells, Cells, static (x, y) => x < 4 && y < 4 ? (byte)47 : (byte)1);
        return data
            .Add(Types.Map, "zz_TestMapsRoom", Map("Test_Room", (0, 0, 0), Entity("Chair.USE", new Vector3(10, 0, 20))))
            .Add(Types.Map, "01_Broken", [.. "EMAP"u8, 5, 0, 0, 0])
            .Add(Types.Map, "00_Bunker", Map("02_Bunker", (51, 102, 255),
                Entity("CrittersCow.CRT", new Vector3(1, 0, 1), MathF.PI / 2),
                Entity("Metal_Door.DOR", new Vector3(2, 0, -1)), Entity("Stimpak.ITM", Vector3.Zero),
                Exit("04_Tutorial_Vault", new Vector3(0, 0, 0), new Vector3(0, 0, 2), new Vector3(2, 0, 2),
                    new Vector3(2, 0, 0)), EntryPoints(new Vector3(1, 0, -1)),
                PathOf("Patrol", Vector3.Zero, new Vector3(1, 0, 0), new Vector3(1, 0, 1)),
                NavPoints((Vector3.Zero, [1]), (new Vector3(1, 0, 1), [0]), (new Vector3(2, 0, 1), []))))
            .Add(Types.Scene, "Loose_Scene", loose.Build()).Add(Types.Scene, "02_Bunker", scene.Build())
            .Add(Types.Grid, "02_Bunker", grid).Add(Types.Grid, "Test_Room", grid)
            .Add(Types.Texture, "02_Bunker_AM", Picture(Cells, Cells, static (x, y) => x < 4 && y >= 4 ? Green : Black))
            .Add(Types.Texture, "Test_Room_AM", Picture(2, 2, static (_, _) => Green))
            .Add(Types.Texture, "02_Bunker_0", Picture(0xFFFF_FFFF));
    }
}
