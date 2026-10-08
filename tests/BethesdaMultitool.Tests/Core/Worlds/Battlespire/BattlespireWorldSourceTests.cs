using System.Numerics;
using BethesdaMultitool.Core.Worlds.Battlespire;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Battlespire;

/// <summary>
///     The Battlespire world source over a synthetic install (<see cref="BattlespireWorldTestData.CreateInstall" />): the
///     catalog's entries, identities, groups, order, details and reasons, and a level's map, scene and model end to end
///     through BS6.BSA, the scene reader and the classic companions.
/// </summary>
public sealed class BattlespireWorldSourceTests
{
    private static readonly string[] CatalogOrder =
    [
        "battlespire/level/ONE", "battlespire/level/TWO", "battlespire/levels-txt/2", "battlespire/levels-txt/3",
        "battlespire/level/DMXX", "battlespire/levels-txt/5", "battlespire/level/EMPTY", "battlespire/level/OTHER",
        "battlespire/level/TAIL", "battlespire/bs6-entry/3"
    ];

    private static readonly string[] Groups = ["battlespire.levels-txt", "battlespire.other-levels"];

    private static readonly string[] TwoLines = ["battlespire/levels-txt/2", "battlespire/levels-txt/3"];

    private static readonly string[] WithoutTableOrder =
    [
        "battlespire/level/DMXX", "battlespire/level/EMPTY", "battlespire/level/ONE", "battlespire/level/OTHER",
        "battlespire/level/TAIL", "battlespire/level/TWO", "battlespire/bs6-entry/3"
    ];

    /// <summary>ONE's placed triangle on the map: native (0, 0, 0), (25,600, 0, 0), (0, 0, 25,600) at POSI (100, -20, 300).</summary>
    private static readonly MapPoint[] TriangleCorners = [new(100, -300), new(200, -300), new(100, -400)];

    /// <summary>
    ///     The levels LEVELS.TXT names come first, in its line order: ONE (line 1, labeled by its code and name), TWO
    ///     (lines 2 and 3, labeled by its stem with a child per line), DMXX (line 4, a loose level), then line 5, which names
    ///     a level the install lacks; then the other levels by name (EMPTY, OTHER, TAIL) and BS6.BSA entry 3, which opens
    ///     with GNRL but does not read. NOTE.TXT (entry 1, no GNRL) and the loose 3D.BS6 (a BSA) are no levels and are not
    ///     listed. Details name the source, the BLVL FormID (0x22 domain, directory position), the LEVELS.TXT line with the
    ///     settings GAME.EXE reads, the row counts and, for EMPTY and TAIL, why they have no 3D view.
    /// </summary>
    [Fact]
    public async Task Catalog_ListsLevelsInTheGamesOrder_WithReasons()
    {
        using var install = BattlespireWorldTestData.CreateInstall();
        await using var source = BattlespireWorldSource.Open(install.Root, 6);

        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        Assert.Equal(6, catalog.SourceGeneration);
        Assert.Equal(CatalogOrder, catalog.Entries.Select(static entry => entry.Id));
        Assert.Equal(Groups, catalog.RootGroups.Select(static group => group.Id));
        Assert.Equal(BattlespireWorldCatalogBuilder.TableGroupLabel, catalog.RootGroups[0].Label);
        Assert.Equal(BattlespireWorldCatalogBuilder.OtherGroupLabel, catalog.RootGroups[1].Label);

        var one = Entry(catalog, "battlespire/level/ONE");
        Assert.Equal("Lv1 The First Hall", one.Label);
        Assert.Equal(WorldEntryKind.Level, one.Kind);
        Assert.True(one.HasMap2D && one.HasScene3D);
        Assert.Equal(8L, one.ContentCount);
        Assert.Equal(
            "ONE.BS6 in BS6.BSA (entry 0, BLVL 0x22000000), LEVELS.TXT line 1 (Lv1: far 1336, flags NNF, haze 555, " +
            "ambient 1024), 3 OBJD, 1 LITD, 5 FLAD (1 drawn, 4 markers)", one.Detail);
        Assert.Equal("battlespire/level/ONE", one.Coordinates?.WorldId);
        Assert.Equal(new MapRectangle(-462, -1412, 1874, 1874), one.DefaultFrame);

        var two = Entry(catalog, "battlespire/level/TWO");
        Assert.Equal("TWO", two.Label);
        Assert.Contains("LEVELS.TXT lines 2, 3", two.Detail, StringComparison.Ordinal);
        Assert.Equal(TwoLines, catalog.GetChildren(two.Id).Select(static child => child.Id));
        var foggy = Entry(catalog, "battlespire/levels-txt/2");
        Assert.Equal("Cf1 Two halls (foggy)", foggy.Label);
        Assert.Equal("LEVELS.TXT line 2 (Cf1: far 2000, flags CNC, haze 444, ambient 31000); opens TWO.BS6",
            foggy.Detail);
        Assert.True(foggy.HasMap2D && foggy.HasScene3D);
        Assert.True(foggy.Coordinates!.HasSameFrame(two.Coordinates!));
        Assert.True(source.TryGetTarget(foggy.Id, out var foggyTarget));
        Assert.Equal("battlespire/level/TWO", foggyTarget.Level?.DocumentId);
        Assert.Equal(2, foggyTarget.Row?.Line);

        var loose = Entry(catalog, "battlespire/level/DMXX");
        Assert.Equal("Dm9 Loose arena", loose.Label);
        Assert.StartsWith("DMXX.BS6, loose in GAMEDATA, LEVELS.TXT line 4 (Dm9:", loose.Detail, StringComparison.Ordinal);

        var gone = Entry(catalog, "battlespire/levels-txt/5");
        Assert.Equal("Lv9 Missing level", gone.Label);
        Assert.Equal(WorldCapabilities.None, gone.Capabilities);
        Assert.Equal("LEVELS.TXT line 5 names gone.bs6, which the install does not hold", gone.UnavailableReason);

        var empty = Entry(catalog, "battlespire/level/EMPTY");
        Assert.Equal(WorldCapabilities.Map2D, empty.Capabilities);
        Assert.Contains("not in LEVELS.TXT", empty.Detail, StringComparison.Ordinal);
        Assert.EndsWith("no 3D: it places no mesh and no drawn flat", empty.Detail, StringComparison.Ordinal);
        var tail = Entry(catalog, "battlespire/level/TAIL");
        Assert.Equal(WorldCapabilities.Map2D, tail.Capabilities);
        Assert.Contains("no 3D: its GNRL chunk spans 396 of its 400 bytes", tail.Detail, StringComparison.Ordinal);
        var other = Entry(catalog, "battlespire/level/OTHER");
        Assert.True(other.HasMap2D && other.HasScene3D);
        Assert.StartsWith("OTHER.BS6 in BS6.BSA (entry 6, BLVL 0x22000006)", other.Detail, StringComparison.Ordinal);

        var bad = Entry(catalog, "battlespire/bs6-entry/3");
        Assert.Equal("BAD.BS6", bad.Label);
        Assert.Equal(WorldCapabilities.None, bad.Capabilities);
        Assert.Equal("BS6.BSA entry 3", bad.Detail);
        Assert.StartsWith("BS6.BSA entry 3 does not read as a level: ", bad.UnavailableReason, StringComparison.Ordinal);
        Assert.DoesNotContain(catalog.Entries, static entry => entry.Label is "NOTE.TXT" or "3D" or "3D.BS6");
    }

    /// <summary>
    ///     The catalog does not depend on where the install is opened: GAMEDATA itself lists the same entries; a second
    ///     install written the same way does too, and a second load of one source is the same catalog object. Without
    ///     LEVELS.TXT there is one group, "Levels", every level labeled by its stem in name order.
    /// </summary>
    [Fact]
    public async Task Catalog_IsStable_AndFallsBackToNameOrderWithoutTheTable()
    {
        var token = TestContext.Current.CancellationToken;
        using var first = BattlespireWorldTestData.CreateInstall();
        using var second = BattlespireWorldTestData.CreateInstall();
        await using var atRoot = BattlespireWorldSource.Open(first.Root);
        await using var atGameData = BattlespireWorldSource.Open(second.GameData);

        var left = await atRoot.LoadCatalogAsync(token);
        var right = await atGameData.LoadCatalogAsync(token);

        Assert.Equal(left.Entries.Select(static entry => entry.Id), right.Entries.Select(static entry => entry.Id));
        Assert.Same(left, await atRoot.LoadCatalogAsync(token));

        File.Delete(Path.Combine(second.GameData, "LEVELS.TXT"));
        await using var untabled = BattlespireWorldSource.Open(second.Root);
        var catalog = await untabled.LoadCatalogAsync(token);
        var group = Assert.Single(catalog.RootGroups);
        Assert.Equal(BattlespireWorldCatalogBuilder.LevelsGroupLabel, group.Label);
        Assert.Equal(WithoutTableOrder, catalog.Entries.Select(static entry => entry.Id));
        var one = Entry(catalog, "battlespire/level/ONE");
        Assert.Equal("ONE", one.Label);
        Assert.DoesNotContain("LEVELS.TXT", one.Detail, StringComparison.Ordinal);
    }

    /// <summary>
    ///     ONE end to end: its map and scene share one frame; the scene's one instance is the level's model, which the scene
    ///     reader composes with the companions under GAMEDATA into scene "ONE" holding the block placement (object:0) and the
    ///     torch billboard (flat:2), never the unresolved or out-of-range placements or the markers. The block's corners land
    ///     where GAME.EXE's rule puts them, map (100, -300), (200, -300) and (100, -400) at height 20, as the map's frame reads
    ///     the composed document.
    /// </summary>
    [Fact]
    public async Task One_MapSceneAndModel_ShareTheFrame()
    {
        using var install = BattlespireWorldTestData.CreateInstall();
        await using var source = BattlespireWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var entry = Entry(catalog, "battlespire/level/ONE");

        var map = await source.LoadMapAsync(entry, token);
        var scene = await source.LoadSceneAsync(entry, token);

        Assert.NotNull(map);
        Assert.NotNull(scene);
        var coordinates = map.Document.Coordinates;
        Assert.True(scene.Document.Coordinates.HasSameFrame(coordinates));
        var instance = Assert.Single(scene.Document.Instances);
        Assert.Equal("battlespire/level/ONE", instance.ModelKey);
        Assert.Equal(Matrix4x4.Identity, instance.Transform);
        Assert.Equal(BattlespireWorldLegend.GeometryElement, instance.Id);

        var model = await scene.Document.Content!.LoadModelAsync(instance.ModelKey, token);

        Assert.NotNull(model);
        Assert.Equal("ONE", model.Scenes[model.DefaultSceneIndex].Name);
        Assert.Contains(model.Nodes, static node => node.Name == "object:0");
        Assert.Contains(model.Nodes, static node => node.Name == "flat:2");
        Assert.DoesNotContain(model.Nodes, static node => node.Name is "object:1" or "object:2" or "flat:0" or "flat:1");
        var root = Assert.Single(model.Nodes, static node => node.Name == "object:0");
        var child = model.Nodes[Assert.Single(root.Children)];
        var transform = child.LocalTransform * root.LocalTransform;
        var corners = new HashSet<MapPoint>();
        foreach (var vertex in model.Meshes[child.MeshIndex!.Value].Primitives.SelectMany(static p => p.Vertices))
        {
            var world = Vector3.Transform(vertex.Position, transform);
            Assert.True(coordinates.TryFromWorld(world, out var point));
            Assert.Equal(20f * 256f, world.Y, 0.01f);
            corners.Add(new MapPoint(Math.Round(point.X, 3), Math.Round(point.Y, 3)));
        }

        Assert.True(corners.SetEquals(TriangleCorners),
            "the block's corners land at " + string.Join("; ", corners.Select(static corner => corner.ToString())));
    }

    /// <summary>
    ///     A 2D-only level offers no scene and no model, but its map (whose floor plan layer says why it has none); an entry
    ///     with no view opens nothing; a stale entry or one the catalog does not hold is refused; an unknown model or sprite
    ///     key resolves to nothing.
    /// </summary>
    [Fact]
    public async Task Loads_HonorCapabilities_AndRefuseForeignEntries()
    {
        using var install = BattlespireWorldTestData.CreateInstall();
        await using var source = BattlespireWorldSource.Open(install.Root, 2);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var empty = Entry(catalog, "battlespire/level/EMPTY");

        Assert.Null(await source.LoadSceneAsync(empty, token));
        var map = await source.LoadMapAsync(empty, token);
        Assert.NotNull(map);
        Assert.Null(map.Plan);
        var plan = map.Document.Layers[0];
        Assert.Equal(BattlespireWorldMapBuilder.PlanLayerId, plan.Id);
        Assert.False(plan.Visible);
        Assert.Equal(
            BattlespireWorldMapBuilder.PlanUnavailablePrefix +
            "the scene reader declines the level: it places no mesh and no drawn flat", plan.Label);
        Assert.Null(await source.LoadMapAsync(Entry(catalog, "battlespire/bs6-entry/3"), token));
        Assert.Null(await source.LoadMapAsync(Entry(catalog, "battlespire/levels-txt/5"), token));
        Assert.Null(await source.Content.LoadModelAsync("battlespire/level/EMPTY", token));
        Assert.Null(await source.Content.LoadModelAsync("battlespire/level/NOPE", token));
        Assert.Null(await source.Content.LoadSpriteAsync("anything", token));

        var one = Entry(catalog, "battlespire/level/ONE");
        var stale = new WorldEntry(one.Id, one.Label, one.Kind, one.GroupId, one.Capabilities, 3);
        await Assert.ThrowsAsync<ArgumentException>(async () => await source.LoadMapAsync(stale, token));
        var foreign = new WorldEntry("battlespire/level/ELSEWHERE", "ELSEWHERE", WorldEntryKind.Level,
            BattlespireWorldIds.OtherGroup, WorldCapabilities.Map2D, 2);
        await Assert.ThrowsAsync<ArgumentException>(async () => await source.LoadSceneAsync(foreign, token));
    }

    /// <summary>
    ///     OTHER, stored LZSS-compressed in BS6.BSA, reads like any level: its map places its bstart marker at map (5, -7)
    ///     and its model composes the block.
    /// </summary>
    [Fact]
    public async Task CompressedEntry_ReadsLikeAnyLevel()
    {
        using var install = BattlespireWorldTestData.CreateInstall();
        await using var source = BattlespireWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var map = await source.LoadMapAsync(Entry(catalog, "battlespire/level/OTHER"), token);
        var model = await source.Content.LoadModelAsync("battlespire/level/OTHER", token);

        Assert.NotNull(map);
        var marker = Assert.Single(map.Document.Layers.SelectMany(static layer => layer.Markers),
            static marker => marker.Label == "bstart");
        Assert.Equal(new MapPoint(5, -7), marker.Position);
        Assert.NotNull(model);
        Assert.Contains(model.Nodes, static node => node.Name == "object:0");
    }

    /// <summary>A missing directory is refused when opened; a disposed source refuses every later load.</summary>
    [Fact]
    public async Task Open_RefusesAMissingDirectory_AndDisposalRefusesLaterLoads()
    {
        Assert.Throws<DirectoryNotFoundException>(() => BattlespireWorldSource.Open(
            Path.Combine(Path.GetTempPath(), "bmt-no-battlespire-" + Guid.NewGuid().ToString("N"))));
        using var install = BattlespireWorldTestData.CreateInstall();
        await using var source = BattlespireWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        await source.DisposeAsync();
        await source.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await source.LoadCatalogAsync(token));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
            await source.LoadMapAsync(Entry(catalog, "battlespire/level/ONE"), token));
    }

    private static WorldEntry Entry(WorldCatalog catalog, string id)
    {
        Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
        return entry;
    }
}
