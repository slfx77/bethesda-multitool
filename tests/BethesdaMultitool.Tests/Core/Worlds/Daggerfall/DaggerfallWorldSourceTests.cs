using System.Numerics;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     The Daggerfall world source over a synthetic install (<see cref="DaggerfallWorldTestData.CreateInstall" />): the
///     catalog's groups, entries, identities, order, details and reasons; the world map shared by the world, region and
///     location entries; a dungeon's map, scene and model end to end through the MAPS.BSA dungeon container, the block
///     resolution, the dungeon scene reader and the classic companions; refusals and disposal.
/// </summary>
public sealed class DaggerfallWorldSourceTests
{
    private const string Hold = "daggerfall/location/17/0";
    private const string HoldDungeon = "daggerfall/location/17/0/dungeon";
    private const string RuinDungeon = "daggerfall/location/0/1/dungeon";

    /// <summary>
    ///     The first entries, in catalog order: the world, region 0 with its two locations, each followed by its exterior,
    ///     the ruin's dungeon after its exterior, and each location's wilderness last.
    /// </summary>
    private static readonly string[] LeadingEntries =
    [
        "daggerfall/world", "daggerfall/region/0", "daggerfall/location/0/0", "daggerfall/location/0/0/exterior",
        "daggerfall/location/0/0/wilderness", "daggerfall/location/0/1", "daggerfall/location/0/1/exterior", RuinDungeon,
        "daggerfall/location/0/1/wilderness", "daggerfall/region/1"
    ];

    /// <summary>
    ///     Region 17's entries in catalog order: the region, Test Hold, its exterior, its dungeon, its wilderness, Test City,
    ///     its exterior, its wilderness.
    /// </summary>
    private static readonly string[] HoldRegionEntries =
    [
        "daggerfall/region/17", Hold, Hold + "/exterior", HoldDungeon, Hold + "/wilderness", "daggerfall/location/17/1",
        "daggerfall/location/17/1/exterior", "daggerfall/location/17/1/wilderness"
    ];

    /// <summary>Test City's children: its exterior, then its wilderness.</summary>
    private static readonly string[] CityChildren =
        ["daggerfall/location/17/1/exterior", "daggerfall/location/17/1/wilderness"];

    private static readonly string[] RootGroups = [DaggerfallWorldIds.WorldGroup, DaggerfallWorldIds.RegionsGroup];

    /// <summary>
    ///     The catalog: the world map, then the 62 regions in index order, each followed by its locations in MAPNAMES order,
    ///     each followed by its exterior, its dungeon and its wilderness: 1 + 62 + 4 + 4 + 2 + 4 = 77 entries in two root
    ///     groups (the wildernesses listed with no view: this install holds no WOODS.WLD). The world,
    ///     region and location entries offer the world map only; Test Hold's dungeon both views, framed on its three blocks;
    ///     Test Ruin's dungeon, whose record uses no slot, nothing, with the scene probe's reason; an empty region names itself
    ///     authored empty; Test City has its exterior and its wilderness as its children (the exteriors themselves:
    ///     <see cref="DaggerfallExteriorWorldTests" />; the wildernesses: <see cref="DaggerfallWildernessWorldTests" />).
    /// </summary>
    [Fact]
    public async Task Catalog_ListsTheWorldRegionsLocationsAndDungeons()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldSource.Open(install.Root, 5);

        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        Assert.Equal(5, catalog.SourceGeneration);
        Assert.Equal(77, catalog.Entries.Count);
        Assert.Equal(RootGroups, catalog.RootGroups.Select(static group => group.Id));
        Assert.Equal(LeadingEntries, catalog.Entries.Take(LeadingEntries.Length).Select(static entry => entry.Id));
        var regionStart = catalog.Entries.ToList().FindIndex(static entry => entry.Id == "daggerfall/region/17");
        Assert.Equal(HoldRegionEntries,
            catalog.Entries.Skip(regionStart).Take(HoldRegionEntries.Length).Select(static entry => entry.Id));
        Assert.Equal(62, catalog.Entries.Count(static entry => entry.Kind == WorldEntryKind.Zone));

        var world = Entry(catalog, "daggerfall/world");
        Assert.Equal("Iliac Bay", world.Label);
        Assert.Equal(WorldEntryKind.Wilderness, world.Kind);
        Assert.Equal(WorldCapabilities.Map2D, world.Capabilities);
        Assert.Equal(4L, world.ContentCount);
        Assert.Contains("62 regions, 4 locations, 2 with a dungeon", world.Detail, StringComparison.Ordinal);
        Assert.Null(world.DefaultFrame);

        var region = Entry(catalog, "daggerfall/region/17");
        Assert.Equal("Daggerfall", region.Label);
        Assert.Equal(DaggerfallWorldIds.RegionsGroup, region.GroupId);
        Assert.Equal(WorldCapabilities.Map2D, region.Capabilities);
        Assert.Equal("region 17, 2 locations, 1 with a dungeon, DREG 0x10000012", region.Detail);
        Assert.Equal(new MapRectangle(105, 154, 10, 11), region.DefaultFrame);
        var empty = Entry(catalog, "daggerfall/region/2");
        Assert.Equal("Glenpoint Foothills", empty.Label);
        Assert.Contains("authored empty", empty.Detail, StringComparison.Ordinal);
        Assert.Null(empty.DefaultFrame);
        Assert.Empty(catalog.GetChildren(empty.Id));

        var hold = Entry(catalog, Hold);
        Assert.Equal("Test Hold", hold.Label);
        Assert.Equal(WorldEntryKind.Exterior, hold.Kind);
        Assert.Equal(WorldCapabilities.Map2D, hold.Capabilities);
        Assert.Equal("daggerfall/region/17", hold.ParentId);
        Assert.Equal("Keep, DLOC 0x11110000", hold.Detail);
        Assert.Equal(new MapGridCell(109, 158), hold.GridCell);
        Assert.Equal(new MapRectangle(97, 146, 25, 25), hold.DefaultFrame);
        Assert.True(hold.Coordinates!.HasSameFrame(DaggerfallWorldFrame.WorldCoordinates));

        var dungeon = Entry(catalog, HoldDungeon);
        Assert.Equal("Dungeon", dungeon.Label);
        Assert.Equal(WorldEntryKind.Interior, dungeon.Kind);
        Assert.True(dungeon.HasMap2D && dungeon.HasScene3D);
        Assert.Equal(Hold, dungeon.ParentId);
        Assert.Equal("Test Hold: Human stronghold, 3 RDB blocks, start N0000000.RDB", dungeon.Detail);
        Assert.Equal(3L, dungeon.ContentCount);
        Assert.Equal(HoldDungeon, dungeon.Coordinates?.WorldId);
        Assert.Equal(new MapRectangle(-128, -2176, 4352, 6400), dungeon.DefaultFrame);

        var ruin = Entry(catalog, RuinDungeon);
        Assert.Equal(WorldCapabilities.None, ruin.Capabilities);
        Assert.Equal(DaggerfallDungeonSceneModelProbe.EmptyReason, ruin.UnavailableReason);
        Assert.Equal("Test Ruin: Crypt, 0 RDB blocks", ruin.Detail);
        Assert.True(source.TryGetTarget(RuinDungeon, out var ruinTarget));
        Assert.Null(ruinTarget.Document);
        Assert.Equal(CityChildren, catalog.GetChildren("daggerfall/location/17/1").Select(static entry => entry.Id));
    }

    /// <summary>
    ///     Identities come from MAPS.BSA's own keys: a second install written the same way yields the same entries, a second
    ///     load of one install is the same catalog object, and browsed files open their entries by name whatever their
    ///     spelling or separator.
    /// </summary>
    [Fact]
    public async Task Catalog_IsStable_AndAssetsOpenTheirEntries()
    {
        using var first = DaggerfallWorldTestData.CreateInstall();
        using var second = DaggerfallWorldTestData.CreateInstall();
        await using var a = DaggerfallWorldSource.Open(first.Root);
        await using var b = DaggerfallWorldSource.Open(second.Arena2);
        var token = TestContext.Current.CancellationToken;

        var left = await a.LoadCatalogAsync(token);
        var right = await b.LoadCatalogAsync(token);

        Assert.Equal(left.Entries.Select(static entry => entry.Id), right.Entries.Select(static entry => entry.Id));
        Assert.Same(left, await a.LoadCatalogAsync(token));
        Assert.Equal("daggerfall/world", DaggerfallWorldDocumentSource.EntryForAsset(@"ARENA2\MAPS.BSA"));
        Assert.Equal("daggerfall/world", DaggerfallWorldDocumentSource.EntryForAsset("arena2/climate.pak"));
        Assert.Equal("daggerfall/world", DaggerfallWorldDocumentSource.EntryForAsset("WOODS.WLD"));
        Assert.Equal("daggerfall/region/17",
            DaggerfallWorldDocumentSource.EntryForAsset(@"ARENA2\MAPS.BSA\mapditem.017"));
        Assert.Equal("daggerfall/region/0", DaggerfallWorldDocumentSource.EntryForAsset("MAPNAMES.000"));
        Assert.Null(DaggerfallWorldDocumentSource.EntryForAsset("MAPNAMES.062"));
        Assert.Null(DaggerfallWorldDocumentSource.EntryForAsset("MAPNAMES.17"));
        Assert.Null(DaggerfallWorldDocumentSource.EntryForAsset(@"ARENA2\BLOCKS.BSA\N0000000.RDB"));
        Assert.Null(DaggerfallWorldDocumentSource.EntryForAsset(@"ARENA2\"));
    }

    /// <summary>
    ///     The world, a region and a location open one world map document (the same object), each presented for its own
    ///     entry; a listing opens nothing, and a world entry has no scene.
    /// </summary>
    [Fact]
    public async Task WorldEntries_ShareOneWorldMap()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldSource.Open(install.Root, 1);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var world = await source.LoadMapAsync(Entry(catalog, "daggerfall/world"), token);
        var region = await source.LoadMapAsync(Entry(catalog, "daggerfall/region/17"), token);
        var hold = await source.LoadMapAsync(Entry(catalog, Hold), token);

        Assert.NotNull(world);
        Assert.NotNull(region);
        Assert.NotNull(hold);
        Assert.Same(world.Document, region.Document);
        Assert.Same(world.Document, hold.Document);
        Assert.Same(world.Elements, hold.Elements);
        Assert.Equal(Hold, hold.Entry.Id);
        Assert.Null(await source.LoadMapAsync(Entry(catalog, RuinDungeon), token));
        Assert.Null(await source.LoadSceneAsync(Entry(catalog, Hold), token));
    }

    /// <summary>
    ///     Test Hold's dungeon end to end: its map and scene share one frame; the scene's one instance is the dungeon's model
    ///     at the identity transform; the model, composed by the dungeon scene reader through the companions, keeps the
    ///     start marker (block:0/flat:2) as a marker row, no node (B5: FALL.EXE draws TEXTURE.199 only with the marker
    ///     option), at document 256 (1,000, 64, 1,448), the point its map marker's map position maps to at its height, and
    ///     places the other block's action model (block:1/object:0) at map point (2,248, 2,196); the absent block places
    ///     nothing. The other block's list-2 model, which FALL.EXE never loads, is no object node but the one member of the
    ///     model's default-off editor layer (owner ruling 2026-10-14), block:1/unloaded:2 at map point (500 + 2,048,
    ///     2,048 - 500 + 2,048) = (2,548, 3,596), the set the Daggerfall adapter opens the scene with turned off.
    /// </summary>
    [Fact]
    public async Task HoldDungeon_MapSceneAndModel_ShareTheFrame()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var entry = Entry(catalog, HoldDungeon);

        var map = await source.LoadMapAsync(entry, token);
        var scene = await source.LoadSceneAsync(entry, token);

        Assert.NotNull(map);
        Assert.NotNull(scene);
        var coordinates = map.Document.Coordinates;
        Assert.True(scene.Document.Coordinates.HasSameFrame(coordinates));
        Assert.Equal(DaggerfallSceneUnits.Units, scene.Document.Units);
        var instance = Assert.Single(scene.Document.Instances);
        Assert.Equal(HoldDungeon, instance.ModelKey);
        Assert.Equal(Matrix4x4.Identity, instance.Transform);
        Assert.Equal(DaggerfallDungeonLegend.GeometryElement, instance.Id);

        var model = await scene.Document.Content!.LoadModelAsync(instance.ModelKey, token);

        Assert.NotNull(model);
        Assert.Equal("Test Hold", model.Name);
        var start = Assert.Single(map.Document.Layers.SelectMany(static layer => layer.Markers),
            static marker => marker.CategoryIndex == DaggerfallDungeonLegend.StartMarker);
        Assert.DoesNotContain(model.Nodes, static node => node.Name == "block:0/flat:2");
        var (startPosition, startRole) = DaggerfallSceneTestSupport.Marker(model, 0, 2);
        Assert.Equal("Start", startRole);
        Assert.Equal(new Vector3(256_000, 16_384, 370_688), startPosition);
        Assert.True(coordinates.TryFromWorld(startPosition, out var startPoint));
        Assert.Equal(start.Position, startPoint);
        var action = Assert.Single(model.Nodes, static node => node.Name == "block:1/object:0");
        Assert.True(coordinates.TryFromWorld(action.LocalTransform.Translation, out var actionPoint));
        Assert.Equal(new MapPoint(2248, 2196), actionPoint);
        Assert.DoesNotContain(model.Nodes, static node => node.Name.StartsWith("block:2/", StringComparison.Ordinal));
        Assert.DoesNotContain(model.Nodes, static node => node.Name == "block:1/object:2");
        var editor = Assert.Single(model.LayerSets,
            static set => set.Id == DaggerfallDungeonSceneBuilder.EditorLayerSet);
        Assert.False(editor.DefaultOn);
        var unloaded = model.Nodes[Assert.Single(editor.Members)];
        Assert.Equal("block:1/unloaded:2", unloaded.Name);
        Assert.True(coordinates.TryFromWorld(unloaded.LocalTransform.Translation, out var unloadedPoint));
        Assert.Equal(new MapPoint(2548, 3596), unloadedPoint);
        Assert.Equal([DaggerfallDungeonSceneBuilder.EditorLayerSet], DaggerfallWorldDocumentSource.HiddenLayerSets);
        Assert.Null(await source.Content.LoadModelAsync(RuinDungeon, token));
        Assert.Null(await source.Content.LoadModelAsync("daggerfall/world", token));
        Assert.Null(await source.Content.LoadModelAsync("daggerfall/location/17/9/dungeon", token));
        Assert.Null(await source.Content.LoadSpriteAsync("anything", token));
    }

    /// <summary>
    ///     An entry of another generation, or one the catalog does not hold, is refused; a source whose install lacks
    ///     MAPS.BSA reports it from the catalog load; a missing directory is refused when opened.
    /// </summary>
    [Fact]
    public async Task Loads_RefuseForeignEntries_AndMissingFiles()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldSource.Open(install.Root, 2);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var hold = Entry(catalog, HoldDungeon);
        var stale = new WorldEntry(hold.Id, hold.Label, hold.Kind, hold.GroupId, hold.Capabilities, 3);
        await Assert.ThrowsAsync<ArgumentException>(async () => await source.LoadMapAsync(stale, token));
        var foreign = new WorldEntry("daggerfall/location/40/4", "Elsewhere", WorldEntryKind.Exterior,
            DaggerfallWorldIds.RegionsGroup, WorldCapabilities.Map2D, 2);
        await Assert.ThrowsAsync<ArgumentException>(async () => await source.LoadSceneAsync(foreign, token));

        using var bare = new DaggerfallWorldTestData.Install();
        bare.Write("ARENA2/BLOCKS.BSA", [0]);
        await using var empty = DaggerfallWorldSource.Open(bare.Root);
        await Assert.ThrowsAsync<FileNotFoundException>(async () => await empty.LoadCatalogAsync(token));
        Assert.Throws<DirectoryNotFoundException>(() => DaggerfallWorldSource.Open(
            Path.Combine(Path.GetTempPath(), "bmt-no-daggerfall-" + Guid.NewGuid().ToString("N"))));
    }

    /// <summary>A disposed source refuses every later load, however often it is disposed.</summary>
    [Fact]
    public async Task Dispose_RefusesLaterLoads()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.NotNull(await source.LoadSceneAsync(Entry(catalog, HoldDungeon), token));

        await source.DisposeAsync();
        await source.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await source.LoadCatalogAsync(token));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
            await source.LoadMapAsync(Entry(catalog, HoldDungeon), token));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
            await source.Content.LoadModelAsync(HoldDungeon, token));
    }

    private static WorldEntry Entry(WorldCatalog catalog, string id)
    {
        Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
        return entry;
    }
}
