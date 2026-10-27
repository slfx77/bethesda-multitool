using System.Numerics;
using BethesdaMultitool.Core.Worlds.Shadowkey;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Shadowkey;

/// <summary>
///     The Shadowkey world source over a synthetic application directory (<see cref="ShadowkeyWorldTestData.CreateInstall" />):
///     the catalog's entries, identities, order, details and reasons, and a zone's map, scene and model end to end through
///     the zone file readers, the classic 2D pane's rasters and the zone reader.
/// </summary>
public sealed class ShadowkeyWorldSourceTests
{
    private static readonly string[] RootGroups = [ShadowkeyWorldIds.ZonesGroup];

    private static readonly string[] CatalogOrder =
        ["shadowkey/zone/alpha", "shadowkey/zone/beta", "shadowkey/zone/delta", "shadowkey/zone/gamma"];

    /// <summary>The placement helper roots alpha's model holds: every row but 3, whose id entities.txt lacks.</summary>
    private static readonly string[] AlphaPlacementRoots = ["ent:0", "ent:1", "ent:2", "ent:4", "ent:5"];

    /// <summary>The map-unit x edges of alpha's interior cells (1, 1) and (2, 1).</summary>
    private static readonly double[] InteriorXs = [256.0, 512.0, 768.0];

    /// <summary>The map-unit y edges of alpha's interior row 1.</summary>
    private static readonly double[] InteriorYs = [-512.0, -256.0];

    /// <summary>
    ///     Zones come in natural stem order. alpha (labeled by its <c>.zmp</c> header, "Alpha") offers both views and its
    ///     detail counts its files and names its SZON FormID (0x48026849, computed in Python by the record source's
    ///     documented hash); beta offers a map only and says the reader lacks its <c>.zsk</c>; delta (a <c>.zon</c> only)
    ///     and gamma (a <c>.zmp</c> that is no grid) open nothing and say why. The subdirectory's script is not a zone.
    /// </summary>
    [Fact]
    public async Task Catalog_ListsZonesInStemOrder_WithDetailsAndReasons()
    {
        using var install = ShadowkeyWorldTestData.CreateInstall();
        await using var source = ShadowkeyWorldSource.Open(install.Root, 6);

        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        Assert.Equal(6, catalog.SourceGeneration);
        Assert.Equal(CatalogOrder, catalog.Entries.Select(static entry => entry.Id));
        Assert.Equal(RootGroups, catalog.RootGroups.Select(static group => group.Id));

        var alpha = Entry(catalog, "shadowkey/zone/alpha");
        Assert.Equal("Alpha", alpha.Label);
        Assert.Equal(WorldEntryKind.Zone, alpha.Kind);
        Assert.True(alpha.HasMap2D && alpha.HasScene3D);
        Assert.Equal(6L, alpha.ContentCount);
        Assert.Equal(
            "alpha.zmp, 4 x 3 tiles, placements 6, triggers 3, surfaces 2, meshes 2, sprites 3, SZON 0x48026849",
            alpha.Detail);
        Assert.Equal("shadowkey/zone/alpha", alpha.Coordinates?.WorldId);
        Assert.Equal(new MapRectangle(-256, -1024, 1536, 1280), alpha.DefaultFrame);

        var beta = Entry(catalog, "shadowkey/zone/beta");
        Assert.Equal("beta", beta.Label);
        Assert.Equal(WorldCapabilities.Map2D, beta.Capabilities);
        Assert.Equal(
            "beta.zmp, 2 x 2 tiles, placements 0, triggers 1, surfaces 2, meshes 1, SZON 0x489C0C9B, " +
            "no 3D: the zone reader needs beta.zsk beside the zone, which the install lacks", beta.Detail);

        var delta = Entry(catalog, "shadowkey/zone/delta");
        Assert.Equal(WorldCapabilities.None, delta.Capabilities);
        Assert.Equal("the install holds no delta.zmp", delta.UnavailableReason);
        Assert.Equal("delta.zon, SZON 0x48ED082C", delta.Detail);

        var gamma = Entry(catalog, "shadowkey/zone/gamma");
        Assert.Equal(WorldCapabilities.None, gamma.Capabilities);
        Assert.Equal("gamma.zmp does not read as a Shadowkey zone grid (the zone reader's probe refuses it)",
            gamma.UnavailableReason);
        Assert.Null(gamma.Coordinates);
    }

    /// <summary>
    ///     Identities come from stems: a second install written the same way yields the same entries, a second load of one
    ///     install is the same catalog object, and a browsed zone file opens its zone whatever its case or separator, while a
    ///     zone's model or sprite list, a script, the packs and the executable open nothing.
    /// </summary>
    [Fact]
    public async Task Catalog_IsStable_AndZoneFilesOpenTheirZones()
    {
        using var first = ShadowkeyWorldTestData.CreateInstall();
        using var second = ShadowkeyWorldTestData.CreateInstall();
        await using var a = ShadowkeyWorldSource.Open(first.Root);
        await using var b = ShadowkeyWorldSource.Open(second.Root);
        var token = TestContext.Current.CancellationToken;

        var left = await a.LoadCatalogAsync(token);
        var right = await b.LoadCatalogAsync(token);

        Assert.Equal(left.Entries.Select(static entry => entry.Id), right.Entries.Select(static entry => entry.Id));
        Assert.Same(left, await a.LoadCatalogAsync(token));
        Assert.Equal("shadowkey/zone/azra", ShadowkeyWorldDocumentSource.EntryForAsset("azra.zmp"));
        Assert.Equal("shadowkey/zone/crypt3", ShadowkeyWorldDocumentSource.EntryForAsset(@"6R51\CRYPT3.ENT"));
        Assert.Equal("shadowkey/zone/alpha", ShadowkeyWorldDocumentSource.EntryForAsset("apps/alpha.zon"));
        Assert.Equal("shadowkey/zone/alpha", ShadowkeyWorldDocumentSource.EntryForAsset("alpha.pal"));
        Assert.Null(ShadowkeyWorldDocumentSource.EntryForAsset("alpha_models.txt"));
        Assert.Null(ShadowkeyWorldDocumentSource.EntryForAsset("alpha_sprites.txt"));
        Assert.Null(ShadowkeyWorldDocumentSource.EntryForAsset("azra.s"));
        Assert.Null(ShadowkeyWorldDocumentSource.EntryForAsset("models.huge"));
        Assert.Null(ShadowkeyWorldDocumentSource.EntryForAsset("6R51.APP"));
        Assert.Null(ShadowkeyWorldDocumentSource.EntryForAsset(".zmp"));
    }

    /// <summary>
    ///     alpha end to end: its map and scene share one frame; the scene's one instance is the zone's model at the identity;
    ///     and the model, composed by the zone reader from the files beside the <c>.zmp</c>, places one helper root per
    ///     resident placement (not row 3), puts row 1's root at its raw position, the point the map's door marker stands at,
    ///     and draws the raised cell's floor quad over exactly map cell (1, 0).
    /// </summary>
    [Fact]
    public async Task Alpha_MapSceneAndModel_ShareTheFrame()
    {
        using var install = ShadowkeyWorldTestData.CreateInstall();
        await using var source = ShadowkeyWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var entry = Entry(catalog, "shadowkey/zone/alpha");

        var map = await source.LoadMapAsync(entry, token);
        var scene = await source.LoadSceneAsync(entry, token);

        Assert.NotNull(map);
        Assert.NotNull(scene);
        var coordinates = map.Document.Coordinates;
        Assert.True(scene.Document.Coordinates.HasSameFrame(coordinates));
        var instance = Assert.Single(scene.Document.Instances);
        Assert.Equal("shadowkey/zone/alpha", instance.ModelKey);
        Assert.Equal(Matrix4x4.Identity, instance.Transform);
        Assert.Equal(ShadowkeyWorldLegend.GeometryElement, instance.Id);

        var model = await scene.Document.Content!.LoadModelAsync(instance.ModelKey, token);

        Assert.NotNull(model);
        Assert.Equal("Alpha", model.Name);
        Assert.Equal(AlphaPlacementRoots,
            model.Nodes.Select(static node => node.Name).Where(static name => name.StartsWith("ent:", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal));
        var door = Assert.Single(model.Nodes, static node => node.Name == "ent:1");
        Assert.True(coordinates.TryFromWorld(door.LocalTransform.Translation, out var doorPoint));
        var doorMarker = Assert.Single(map.Document.Layers.SelectMany(static layer => layer.Markers),
            static marker => marker.Id == ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.PlacementFamily, 1));
        Assert.Equal(new MapPoint(640, -128), doorPoint);
        Assert.Equal(doorMarker.Position, doorPoint);

        var terrain = Assert.Single(model.Nodes, static node => node.Name == "terrain");
        Assert.Equal(Matrix4x4.Identity, terrain.LocalTransform);
        var ground = model.Nodes[Assert.Single(terrain.Children)];
        var floors = model.Meshes[ground.MeshIndex!.Value].Primitives
            .Where(static primitive => primitive.Name.StartsWith("floor/", StringComparison.Ordinal))
            .SelectMany(static primitive => primitive.Vertices).ToList();
        // The face rule draws interior cells only (6r51.app's caster never lists a border cell): the floors of (1, 1) and
        // (2, 1), two drawer triangles each, at height 0. Control: the raised border cell (1, 0), whose floor stands at
        // 0x100, draws no floor of its own, so no floor vertex is raised.
        Assert.Equal(2 * 2 * 3, floors.Count);
        Assert.DoesNotContain(floors, static vertex => vertex.Position.Z > 128);
        foreach (var vertex in floors)
        {
            Assert.True(coordinates.TryFromWorld(vertex.Position, out var point));
            Assert.Contains(point.X, InteriorXs);
            Assert.Contains(point.Y, InteriorYs);
        }

        Assert.Null(await source.Content.LoadModelAsync("shadowkey/zone/beta", token));
        Assert.Null(await source.Content.LoadModelAsync("shadowkey/zone/nope", token));
        Assert.Null(await source.Content.LoadModelAsync("shadowkey/zone/alpha/extra", token));
        Assert.Null(await source.Content.LoadSpriteAsync("anything", token));
    }

    /// <summary>
    ///     beta shows its map but no scene (the zone reader would lack its sky); delta and gamma open nothing; an entry of
    ///     another generation, or one the catalog does not hold, is refused.
    /// </summary>
    [Fact]
    public async Task Loads_FollowTheCapabilities_AndRefuseForeignEntries()
    {
        using var install = ShadowkeyWorldTestData.CreateInstall();
        await using var source = ShadowkeyWorldSource.Open(install.Root, 2);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        Assert.NotNull(await source.LoadMapAsync(Entry(catalog, "shadowkey/zone/beta"), token));
        Assert.Null(await source.LoadSceneAsync(Entry(catalog, "shadowkey/zone/beta"), token));
        Assert.Null(await source.LoadMapAsync(Entry(catalog, "shadowkey/zone/delta"), token));
        Assert.Null(await source.LoadMapAsync(Entry(catalog, "shadowkey/zone/gamma"), token));

        var alpha = Entry(catalog, "shadowkey/zone/alpha");
        var stale = new WorldEntry(alpha.Id, alpha.Label, alpha.Kind, alpha.GroupId, alpha.Capabilities, 3);
        await Assert.ThrowsAsync<ArgumentException>(async () => await source.LoadMapAsync(stale, token));
        var foreign = new WorldEntry("shadowkey/zone/elsewhere", "elsewhere", WorldEntryKind.Zone,
            ShadowkeyWorldIds.ZonesGroup, WorldCapabilities.Map2D, 2);
        await Assert.ThrowsAsync<ArgumentException>(async () => await source.LoadSceneAsync(foreign, token));
    }

    /// <summary>A missing directory is refused when opened; a disposed source refuses every later load.</summary>
    [Fact]
    public async Task Open_RefusesAMissingDirectory_AndDisposalRefusesLaterLoads()
    {
        Assert.Throws<DirectoryNotFoundException>(() =>
            ShadowkeyWorldSource.Open(Path.Combine(Path.GetTempPath(), "bmt-no-shadowkey-" + Guid.NewGuid().ToString("N"))));
        using var install = ShadowkeyWorldTestData.CreateInstall();
        await using var source = ShadowkeyWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        await source.DisposeAsync();
        await source.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await source.LoadCatalogAsync(token));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
            await source.LoadMapAsync(Entry(catalog, "shadowkey/zone/alpha"), token));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
            await source.Content.LoadModelAsync("shadowkey/zone/alpha", token));
    }

    private static WorldEntry Entry(WorldCatalog catalog, string id)
    {
        Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
        return entry;
    }
}
