using System.Numerics;
using BethesdaMultitool.Core.Worlds.Redguard;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Redguard;

/// <summary>
///     The Redguard world source over a synthetic install (<see cref="RedguardWorldTestData.CreateInstall" />): the
///     catalog's entries, identities, order and reasons, and an entry's map, scene and model end to end through the RGM and
///     WLD readers, the scene reader and the classic companions.
/// </summary>
public sealed class RedguardWorldSourceTests
{
    /// <summary>The worlds that open TEST.</summary>
    private static readonly string[] TestWorlds = ["redguard/world/1", "redguard/world/7"];

    /// <summary>The scenes composition keeps after TEST's composed map: one per placed model, in placement order.</summary>
    private static readonly string[] TestPlacementScenes = ["WALL", "DOOR", "TEXTURE.352#1", "TEST.WLD"];

    /// <summary>The map-unit x edges of the fixture's one four-corner terrain cell.</summary>
    private static readonly double[] CellXs = [768.0, 1024.0];

    /// <summary>The map-unit y edges of the fixture's one four-corner terrain cell.</summary>
    private static readonly double[] CellYs = [1280.0, 1536.0];

    private static readonly string[] CatalogOrder =
    [
        "redguard/map/TEST", "redguard/world/1", "redguard/world/7", "redguard/map/HALL", "redguard/map/BROKEN",
        "redguard/map/LOOSE", "redguard/world/9", "redguard/world/11"
    ];

    /// <summary>
    ///     Maps come in WORLD.INI order (TEST by world 1, HALL by world 5), then the unregistered ones by name (BROKEN, LOOSE),
    ///     then the worlds whose map is missing or undeclared (9, 11). TEST, registered by worlds 1 and 7, lists both as
    ///     children: world 1 opens the map's own document, world 7 its own, with night.COL named and the 3D palette caveat.
    ///     TEST is an exterior (its plan's TEST.WLD exists) with both views; HALL an interior with both; LOOSE a 2D-only
    ///     interior that says why; BROKEN and the two worlds open nothing and say why.
    /// </summary>
    [Fact]
    public async Task Catalog_ListsMapsAndWorlds_InRegistryOrder_WithReasons()
    {
        using var install = RedguardWorldTestData.CreateInstall();
        await using var source = RedguardWorldSource.Open(install.Root, 6);

        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        Assert.Equal(6, catalog.SourceGeneration);
        Assert.Equal(CatalogOrder, catalog.Entries.Select(static entry => entry.Id));
        Assert.Equal(new[] { RedguardWorldIds.MapsGroup }, catalog.RootGroups.Select(static group => group.Id));

        var test = Entry(catalog, "redguard/map/TEST");
        Assert.Equal(WorldEntryKind.Exterior, test.Kind);
        Assert.True(test.HasMap2D && test.HasScene3D);
        Assert.Equal(10L, test.ContentCount);
        Assert.Contains(@"maps\TEST.RGM", test.Detail, StringComparison.Ordinal);
        Assert.Contains("worlds 1, 7", test.Detail, StringComparison.Ordinal);
        Assert.Contains("terrain TEST.WLD", test.Detail, StringComparison.Ordinal);
        Assert.Contains("RMAP 0x31D78B32", test.Detail, StringComparison.Ordinal);
        Assert.Equal("redguard/map/TEST", test.Coordinates?.WorldId);
        Assert.NotNull(test.DefaultFrame);
        Assert.Equal(TestWorlds,
            catalog.GetChildren(test.Id).Select(static child => child.Id));
        Assert.True(source.TryGetTarget("redguard/world/1", out var one));
        Assert.Equal("redguard/map/TEST", one.Document?.Id);
        Assert.True(source.TryGetTarget("redguard/world/7", out var seven));
        Assert.Equal("redguard/map/TEST/world/7", seven.Document?.Id);
        Assert.Equal(7, seven.Document?.WorldIndex);
        var world7 = Entry(catalog, "redguard/world/7");
        Assert.Equal("World 7", world7.Label);
        Assert.Contains("palette night.COL", world7.Detail, StringComparison.Ordinal);
        Assert.Contains("RWLD 0x30000007", world7.Detail, StringComparison.Ordinal);
        Assert.Contains("3D drawn through world 1's test.COL", world7.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("3D drawn", Entry(catalog, "redguard/world/1").Detail, StringComparison.Ordinal);
        Assert.True(test.Coordinates!.HasSameFrame(world7.Coordinates!));

        var hall = Entry(catalog, "redguard/map/HALL");
        Assert.Equal(WorldEntryKind.Interior, hall.Kind);
        Assert.True(hall.HasMap2D && hall.HasScene3D);
        Assert.Contains("world 5 (RWLD 0x30000005)", hall.Detail, StringComparison.Ordinal);
        Assert.Empty(catalog.GetChildren(hall.Id));

        var loose = Entry(catalog, "redguard/map/LOOSE");
        Assert.Equal(WorldEntryKind.Interior, loose.Kind);
        Assert.Equal(WorldCapabilities.Map2D, loose.Capabilities);
        Assert.Contains("unregistered (no WORLD.INI world names it)", loose.Detail, StringComparison.Ordinal);
        Assert.Contains("no 3D: the map places no mesh, flat or terrain", loose.Detail, StringComparison.Ordinal);

        var broken = Entry(catalog, "redguard/map/BROKEN");
        Assert.Equal(WorldCapabilities.None, broken.Capabilities);
        Assert.Contains("does not read", broken.UnavailableReason, StringComparison.Ordinal);
        Assert.Equal(@"maps\BROKEN.RGM", broken.Detail);

        var gone = Entry(catalog, "redguard/world/9");
        Assert.Equal(WorldCapabilities.None, gone.Capabilities);
        Assert.Equal(@"WORLD.INI world 9 names maps\GONE.RGM, which the install does not hold", gone.UnavailableReason);
        Assert.Equal("WORLD.INI world 11 declares no map (world_map)",
            Entry(catalog, "redguard/world/11").UnavailableReason);
    }

    /// <summary>
    ///     Identities and order come from names and registry keys: a second install written the same way yields the same
    ///     entries, a second load of one install is the same catalog object, and a browsed RGM opens its map whatever its
    ///     spelling or separator while a WLD or any other file opens nothing.
    /// </summary>
    [Fact]
    public async Task Catalog_IsStable_AndAssetsOpenTheirMaps()
    {
        using var first = RedguardWorldTestData.CreateInstall();
        using var second = RedguardWorldTestData.CreateInstall();
        await using var a = RedguardWorldSource.Open(first.Root);
        await using var b = RedguardWorldSource.Open(second.Root);
        var token = TestContext.Current.CancellationToken;

        var left = await a.LoadCatalogAsync(token);
        var right = await b.LoadCatalogAsync(token);

        Assert.Equal(left.Entries.Select(static entry => entry.Id), right.Entries.Select(static entry => entry.Id));
        Assert.Same(left, await a.LoadCatalogAsync(token));
        Assert.Equal("redguard/map/ISLAND", RedguardWorldDocumentSource.EntryForAsset(@"maps\island.rgm"));
        Assert.Equal("redguard/map/TEST", RedguardWorldDocumentSource.EntryForAsset("maps/TEST.RGM"));
        Assert.Null(RedguardWorldDocumentSource.EntryForAsset(@"maps\ISLAND.WLD"));
        Assert.Null(RedguardWorldDocumentSource.EntryForAsset(@"3dart\ISLAND.ROB"));
        Assert.Null(RedguardWorldDocumentSource.EntryForAsset(".RGM"));
    }

    /// <summary>
    ///     TEST end to end: its map and scene share one frame; the scene's terrain instance is keyed below the
    ///     document's identity because the world view shades the terrain under the document's world (B6): the map's own key
    ///     for world 1, its world-7 document's for world 7, and nothing for a world that has no document; and the model,
    ///     composed by the scene reader with the companions under the data root, is one scene named TEST holding the
    ///     terrain, whose corner vertex (0, 0) lands at map (0, 0) and whose only record-42 quad covers map cell (3, 5), the
    ///     pixel the surface raster draws record 42 at (this registry declares no light, so the raw texels are drawn).
    /// </summary>
    [Fact]
    public async Task Test_MapSceneAndModel_ShareTheFrame()
    {
        using var install = RedguardWorldTestData.CreateInstall();
        await using var source = RedguardWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var entry = Entry(catalog, "redguard/map/TEST");

        var map = await source.LoadMapAsync(entry, token);
        var scene = await source.LoadSceneAsync(entry, token);
        var night = await source.LoadSceneAsync(Entry(catalog, "redguard/world/7"), token);

        Assert.NotNull(map);
        Assert.NotNull(scene);
        Assert.NotNull(night);
        var coordinates = map.Document.Coordinates;
        Assert.True(scene.Document.Coordinates.HasSameFrame(coordinates));
        Assert.True(night.Document.Coordinates.HasSameFrame(coordinates));
        var instance = Assert.Single(scene.Document.Instances, static value => value.Id == RedguardWorldLegend.GeometryElement);
        Assert.Equal("redguard/map/TEST#part/terrain", instance.ModelKey);
        Assert.Equal(Matrix4x4.Identity, instance.Transform);
        Assert.Equal(RedguardWorldLegend.GeometryElement, instance.Id);
        Assert.Equal("redguard/map/TEST/world/7#part/terrain",
            Assert.Single(night.Document.Instances, static value => value.Id == RedguardWorldLegend.GeometryElement).ModelKey);

        // The older scene's part still resolves after world 7 replaced the source's one retained parts set.
        var dayTerrain = await scene.Document.Content!.LoadModelAsync(instance.ModelKey, token);
        Assert.NotNull(dayTerrain);
        Assert.Contains(dayTerrain.LayerSets, static layer => layer.Id == "scene.terrain" && layer.Members.Count > 0);
        var model = await scene.Document.Content.LoadModelAsync("redguard/map/TEST", token);

        Assert.NotNull(model);
        // Composition keeps each placed model's own scene after the composed map (scene 0), so the default scene is
        // the whole map and holds every placement root.
        var whole = model.Scenes[model.DefaultSceneIndex];
        Assert.Equal("TEST", whole.Name);
        Assert.Equal(TestPlacementScenes, model.Scenes.Skip(1).Select(static s => s.Name));
        Assert.All(model.Scenes.Skip(1), part => Assert.Subset(whole.RootNodeIndices.ToHashSet(),
            part.RootNodeIndices.ToHashSet()));
        var helper = Assert.Single(model.Nodes, static node => node.Name == "terrain");
        Assert.Equal(Matrix4x4.Identity, helper.LocalTransform);
        var ground = model.Nodes[Assert.Single(helper.Children)];
        Assert.Equal(Matrix4x4.Identity, ground.LocalTransform);
        var primitives = model.Meshes[ground.MeshIndex!.Value].Primitives;
        var corners = primitives.SelectMany(static primitive => primitive.Vertices)
            .Select(static vertex => vertex.Position).ToList();
        var first = corners.MinBy(static position => position.X + position.Z);
        Assert.True(coordinates.TryFromWorld(first, out var origin));
        Assert.Equal(new MapPoint(0, 0), origin);
        var cell = Assert.Single(primitives, static primitive => primitive.Vertices.Count == 4);
        foreach (var vertex in cell.Vertices)
        {
            Assert.True(coordinates.TryFromWorld(vertex.Position, out var point));
            Assert.Contains(point.X, CellXs);
            Assert.Contains(point.Y, CellYs);
        }

        Assert.Null(await source.Content.LoadModelAsync("redguard/map/LOOSE", token));
        Assert.Null(await source.Content.LoadModelAsync("redguard/map/NOPE", token));
        Assert.NotNull(await source.Content.LoadModelAsync("redguard/map/TEST/world/7", token));
        Assert.Null(await source.Content.LoadModelAsync("redguard/map/TEST/world/9", token));
        Assert.Null(await source.Content.LoadSpriteAsync("anything", token));
    }

    /// <summary>
    ///     HALL's model reads too (an interior: statics only, no terrain), so the companions resolve a second map's own ROB;
    ///     LOOSE offers no scene; an entry of another generation, or one the catalog does not hold, is refused.
    /// </summary>
    [Fact]
    public async Task Loads_ReadInteriors_AndRefuseForeignEntries()
    {
        using var install = RedguardWorldTestData.CreateInstall();
        await using var source = RedguardWorldSource.Open(install.Root, 2);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var hall = await source.LoadSceneAsync(Entry(catalog, "redguard/map/HALL"), token);
        Assert.NotNull(hall);
        Assert.Null(hall.Document.Collision);
        Assert.NotEmpty(hall.Document.Instances);
        var model = await source.Content.LoadModelAsync("redguard/map/HALL", token);
        Assert.NotNull(model);
        Assert.DoesNotContain(model.Nodes, static node => node.Name == "terrain");
        Assert.Null(await source.LoadSceneAsync(Entry(catalog, "redguard/map/LOOSE"), token));
        Assert.NotNull(await source.LoadMapAsync(Entry(catalog, "redguard/map/LOOSE"), token));
        Assert.Null(await source.LoadMapAsync(Entry(catalog, "redguard/map/BROKEN"), token));

        var test = Entry(catalog, "redguard/map/TEST");
        var stale = new WorldEntry(test.Id, test.Label, test.Kind, test.GroupId, test.Capabilities, 3);
        await Assert.ThrowsAsync<ArgumentException>(async () => await source.LoadMapAsync(stale, token));
        var foreign = new WorldEntry("redguard/map/ELSEWHERE", "ELSEWHERE", WorldEntryKind.Interior,
            RedguardWorldIds.MapsGroup, WorldCapabilities.Map2D, 2);
        await Assert.ThrowsAsync<ArgumentException>(async () => await source.LoadSceneAsync(foreign, token));
    }

    /// <summary>A missing directory is refused when opened; a disposed source refuses every later load.</summary>
    [Fact]
    public async Task Open_RefusesAMissingDirectory_AndDisposalRefusesLaterLoads()
    {
        Assert.Throws<DirectoryNotFoundException>(() =>
            RedguardWorldSource.Open(Path.Combine(Path.GetTempPath(), "bmt-no-redguard-" + Guid.NewGuid().ToString("N"))));
        using var install = RedguardWorldTestData.CreateInstall();
        await using var source = RedguardWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        await source.DisposeAsync();
        await source.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await source.LoadCatalogAsync(token));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
            await source.LoadMapAsync(Entry(catalog, "redguard/map/TEST"), token));
    }

    private static WorldEntry Entry(WorldCatalog catalog, string id)
    {
        Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
        return entry;
    }
}
