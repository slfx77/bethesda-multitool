using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.Fallout;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Fallout;

/// <summary>
///     The Fallout world source over synthetic installs (<see cref="FalloutWorldTestData" />): the catalog's groups,
///     entries, order, labels, details and elevation children for both games' map tables, which elevation each entry
///     opens (a flags-0x2 map's first stored grid being elevation 1), the refusals, and disposal.
/// </summary>
public sealed class FalloutWorldSourceTests
{
    private static readonly string[] Fallout1Order =
    [
        "fallout/map/alpha", "fallout/map/alpha/elevation/0", "fallout/map/alpha/elevation/1", "fallout/map/gamma",
        "fallout/map/gamma/elevation/1", "fallout/map/gamma/elevation/2", "fallout/map/beta", "fallout/map/broken",
        "fallout/map/epsilon"
    ];

    private static readonly string[] Fallout1Groups = ["fallout.area/testville", FalloutWorldIds.OtherGroup];

    private static readonly string[] Fallout2Order =
    [
        "fallout/map/desert1", "fallout/map/desert2", "fallout/map/arcaves", "fallout/map/arcaves/elevation/0",
        "fallout/map/arcaves/elevation/1", "fallout/map/newr1a", "fallout/map/newr1a/elevation/1",
        "fallout/map/newr1a/elevation/2"
    ];

    private static readonly string[] Fallout2GroupLabels = ["Random", "Arroyo", FalloutWorldCatalogBuilder.OtherGroupLabel];

    /// <summary>
    ///     Fallout 1: MAP.MSG's automap name groups ALPHA (map 0) and GAMMA (map 1) under Testville, first; the maps it does
    ///     not name follow under "Other maps" in natural order. ALPHA lists its two elevations as children named by MAP.MSG,
    ///     the player's marked; GAMMA (flags 0x2) stores elevations 1 and 2 and opens 1; BROKEN (version 21) opens nothing and
    ///     says why; the readme and the save's ALPHA.SAV are not maps. No entry offers a scene.
    /// </summary>
    [Fact]
    public async Task Fallout1_Catalog_GroupsByAutomapName_WithElevationChildren()
    {
        using var install = FalloutWorldTestData.CreateFallout1Install();
        await using var source = FalloutWorldSource.Open(BethesdaGame.Fallout1, install.Root, 4);

        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        Assert.Equal(4, catalog.SourceGeneration);
        Assert.Equal(Fallout1Order, catalog.Entries.Select(static entry => entry.Id));
        Assert.Equal(Fallout1Groups, catalog.RootGroups.Select(static group => group.Id));
        Assert.Equal("Testville", catalog.RootGroups[0].Label);
        Assert.Equal(FalloutWorldCatalogBuilder.OtherGroupLabel, catalog.RootGroups[1].Label);
        Assert.DoesNotContain(catalog.Entries, static entry => entry.HasScene3D);

        var alpha = Entry(catalog, "fallout/map/alpha");
        Assert.Equal("ALPHA", alpha.Label);
        Assert.Equal(WorldEntryKind.Other, alpha.Kind);
        Assert.Equal(WorldCapabilities.Map2D, alpha.Capabilities);
        Assert.Equal("ALPHA.MAP, loose DATA, map 0 in MAP.MSG, elevations 0, 1, opens elevation 0", alpha.Detail);
        Assert.Equal(2L, alpha.ContentCount);
        Assert.Equal("fallout/map/alpha", alpha.Coordinates?.WorldId);
        // Tiles (4800, -662) to (4976, -542), widened by 40.
        Assert.Equal(new MapRectangle(4760, -702, 256, 200), alpha.DefaultFrame);

        var ground = Entry(catalog, "fallout/map/alpha/elevation/0");
        Assert.Equal("Elevation 0: Ground", ground.Label);
        Assert.Equal(WorldEntryKind.Level, ground.Kind);
        Assert.Equal("fallout/map/alpha", ground.ParentId);
        Assert.Equal("floor tiles 2, roof tiles 1, the player starts here", ground.Detail);
        Assert.Equal("Elevation 1: Cellar", Entry(catalog, "fallout/map/alpha/elevation/1").Label);
        Assert.Equal("floor tiles 1, roof tiles 0", Entry(catalog, "fallout/map/alpha/elevation/1").Detail);

        var gamma = Entry(catalog, "fallout/map/gamma");
        Assert.Equal("GAMMA.MAP, loose DATA, map 1 in MAP.MSG, elevations 1, 2, opens elevation 1", gamma.Detail);
        Assert.Equal("Elevation 1: Upper", Entry(catalog, "fallout/map/gamma/elevation/1").Label);
        Assert.Equal("Elevation 2", Entry(catalog, "fallout/map/gamma/elevation/2").Label);
        // Elevation 1's one tile (5, 5) at (4656, -1010), widened by 40.
        Assert.Equal(new MapRectangle(4616, -1050, 160, 116), gamma.DefaultFrame);

        var beta = Entry(catalog, "fallout/map/beta");
        Assert.Equal("BETA.MAP, loose DATA, elevations 0, opens elevation 0", beta.Detail);
        Assert.Null(beta.ContentCount);
        Assert.Empty(catalog.GetChildren(beta.Id));

        var broken = Entry(catalog, "fallout/map/broken");
        Assert.Equal(WorldCapabilities.None, broken.Capabilities);
        Assert.Equal("BROKEN.MAP: version 21 is neither Fallout 1's 19 nor Fallout 2's 20.", broken.UnavailableReason);
        Assert.Equal("BROKEN.MAP, loose DATA", broken.Detail);
        Assert.Null(broken.Coordinates);
    }

    /// <summary>
    ///     Fallout 2: MAPS.TXT indexes the maps and names them; CITY.TXT groups them. desert2 is named by abbey (one
    ///     entrance) and Random (two), so it groups under Random beside desert1 and names abbey in its detail; Random holds
    ///     map 0 and comes first. arcaves' elevations take MAP.MSG 206 and 207 (index 2 x 3 + 200); MAP.MSG's message 100,
    ///     a Fallout 1 leftover, names no area. NewR1a, which MAPS.TXT does not name, stores elevations 1 and 2 (flags 0x2)
    ///     and opens elevation 1, though its header starts the player on 0.
    /// </summary>
    [Fact]
    public async Task Fallout2_Catalog_GroupsByCityArea_AndOpensAFlags2MapOnElevationOne()
    {
        using var install = FalloutWorldTestData.CreateFallout2Install();
        await using var source = FalloutWorldSource.Open(BethesdaGame.Fallout2, install.Root, 1);

        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        Assert.Equal(Fallout2Order, catalog.Entries.Select(static entry => entry.Id));
        Assert.Equal(Fallout2GroupLabels, catalog.RootGroups.Select(static group => group.Label));
        Assert.Equal("Desert Encounter 1", Entry(catalog, "fallout/map/desert1").Label);
        var desert2 = Entry(catalog, "fallout/map/desert2");
        Assert.Equal("fallout.area/random", desert2.GroupId);
        Assert.Equal("desert2.map, loose data, map 1 in MAPS.TXT, also named by abbey, elevations 0, opens elevation 0",
            desert2.Detail);
        Assert.Equal("Arroyo Caves", Entry(catalog, "fallout/map/arcaves").Label);
        Assert.Equal("Elevation 0: Temple: Foyer", Entry(catalog, "fallout/map/arcaves/elevation/0").Label);
        Assert.Equal("Elevation 1: Temple: Hallway", Entry(catalog, "fallout/map/arcaves/elevation/1").Label);

        var newR1A = Entry(catalog, "fallout/map/newr1a");
        Assert.Equal("NEWR1A", newR1A.Label);
        Assert.Equal(FalloutWorldIds.OtherGroup, newR1A.GroupId);
        Assert.Equal("NewR1a.map, loose data, elevations 1, 2, opens elevation 1", newR1A.Detail);
        Assert.True(source.TryGetTarget(newR1A.Id, out var target));
        Assert.Equal(1, target.Elevation);
        Assert.DoesNotContain("player", Entry(catalog, "fallout/map/newr1a/elevation/1").Detail,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     Identities come from stems: a second install written the same way yields the same entries, a second load is the
    ///     same catalog, and a browsed map opens its map entry whatever its case or separator, while a save sidecar, the
    ///     patch's edge file and a list open nothing.
    /// </summary>
    [Fact]
    public async Task Catalog_IsStable_AndMapFilesOpenTheirMaps()
    {
        using var first = FalloutWorldTestData.CreateFallout1Install();
        using var second = FalloutWorldTestData.CreateFallout1Install();
        await using var a = FalloutWorldSource.Open(BethesdaGame.Fallout1, first.Root);
        await using var b = FalloutWorldSource.Open(BethesdaGame.Fallout1, second.Root);
        var token = TestContext.Current.CancellationToken;

        var left = await a.LoadCatalogAsync(token);
        var right = await b.LoadCatalogAsync(token);

        Assert.Equal(left.Entries.Select(static entry => entry.Id), right.Entries.Select(static entry => entry.Id));
        Assert.Same(left, await a.LoadCatalogAsync(token));
        Assert.Equal("fallout/map/alpha", FalloutWorldDocumentSource.EntryForAsset(@"MAPS\ALPHA.MAP"));
        Assert.Equal("fallout/map/newr1a", FalloutWorldDocumentSource.EntryForAsset("maps/NewR1a.map"));
        Assert.Null(FalloutWorldDocumentSource.EntryForAsset(@"SAVEGAME\SLOT01\ALPHA.SAV"));
        Assert.Null(FalloutWorldDocumentSource.EntryForAsset(@"MAPS\ALPHA.edg"));
        Assert.Null(FalloutWorldDocumentSource.EntryForAsset(@"MAPS\.MAP"));
        Assert.Null(FalloutWorldDocumentSource.EntryForAsset(@"PROTO\ITEMS\ITEMS.LST"));
    }

    /// <summary>
    ///     A map entry opens its default elevation's document and a child its own: ALPHA's entry and its elevation-0 child
    ///     share one document identity; GAMMA's entry opens elevation 1 (its first stored grid, tile (5, 5)) and its
    ///     elevation-2 child tile (6, 6); every elevation of a map shares the map's frame.
    /// </summary>
    [Fact]
    public async Task Entries_OpenTheirElevations()
    {
        using var install = FalloutWorldTestData.CreateFallout1Install();
        await using var source = FalloutWorldSource.Open(BethesdaGame.Fallout1, install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var alpha = await source.LoadMapAsync(Entry(catalog, "fallout/map/alpha"), token);
        var ground = await source.LoadMapAsync(Entry(catalog, "fallout/map/alpha/elevation/0"), token);
        var cellar = await source.LoadMapAsync(Entry(catalog, "fallout/map/alpha/elevation/1"), token);
        var gamma = await source.LoadMapAsync(Entry(catalog, "fallout/map/gamma"), token);
        var upper = await source.LoadMapAsync(Entry(catalog, "fallout/map/gamma/elevation/2"), token);

        Assert.NotNull(alpha);
        Assert.NotNull(ground);
        Assert.NotNull(cellar);
        Assert.NotNull(gamma);
        Assert.NotNull(upper);
        Assert.Equal("fallout/map/alpha/elevation/0", alpha.Document.Domain.CatalogIdentity);
        Assert.Equal(alpha.Document.Domain.CatalogIdentity, ground.Document.Domain.CatalogIdentity);
        Assert.Equal("fallout/map/alpha/elevation/1", cellar.Document.Domain.CatalogIdentity);
        Assert.True(alpha.Document.Coordinates.HasSameFrame(cellar.Document.Coordinates));
        Assert.Equal([new MapGridCell(50, 50)], cellar.Cells);
        Assert.Equal(1, gamma.Content.Elevation);
        Assert.Equal([new MapGridCell(5, 5)], gamma.Cells);
        Assert.Equal(2, upper.Content.Elevation);
        Assert.Equal([new MapGridCell(6, 6)], upper.Cells);
        // The header starts the player on elevation 0, which GAMMA does not store: no start marker anywhere.
        Assert.Empty(gamma.Document.Layers.Single(static layer => layer.Id == FalloutWorldMapBuilder.StartLayerId)
            .Markers);
    }

    /// <summary>
    ///     BROKEN opens nothing; an entry of another generation or one the catalog does not hold is refused for a map and
    ///     for a scene; a valid entry has no scene. Fallout 2's install has no COLOR.PAL, so its map load fails with the
    ///     palette's message, which the host shows in its status line.
    /// </summary>
    [Fact]
    public async Task Loads_FollowTheCapabilities_AndRefuseForeignEntries()
    {
        using var install = FalloutWorldTestData.CreateFallout1Install();
        await using var source = FalloutWorldDocumentSource.OpenFallout1(install.Root, 2);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        Assert.Null(await source.LoadMapAsync(Entry(catalog, "fallout/map/broken"), token));
        Assert.Null(await source.LoadSceneAsync(Entry(catalog, "fallout/map/alpha"), token));
        var alpha = Entry(catalog, "fallout/map/alpha");
        var stale = new WorldEntry(alpha.Id, alpha.Label, alpha.Kind, alpha.GroupId, alpha.Capabilities, 3);
        await Assert.ThrowsAsync<ArgumentException>(async () => await source.LoadMapAsync(stale, token));
        await Assert.ThrowsAsync<ArgumentException>(async () => await source.LoadSceneAsync(stale, token));
        var foreign = new WorldEntry("fallout/map/elsewhere", "elsewhere", WorldEntryKind.Other, alpha.GroupId,
            WorldCapabilities.Map2D, 2);
        await Assert.ThrowsAsync<ArgumentException>(async () => await source.LoadMapAsync(foreign, token));

        using var fallout2 = FalloutWorldTestData.CreateFallout2Install();
        await using var paletteless = FalloutWorldSource.Open(BethesdaGame.Fallout2, fallout2.Root);
        var desert = Entry(await paletteless.LoadCatalogAsync(token), "fallout/map/desert1");
        var failure = await Assert.ThrowsAsync<InvalidDataException>(async () =>
            await paletteless.LoadMapAsync(desert, token));
        Assert.Contains("COLOR.PAL", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A missing directory and a game other than Fallout 1 and 2 are refused when opened; an install with no map is
    ///     refused when its catalog loads; a disposed source refuses every later load, and disposing twice is harmless.
    /// </summary>
    [Fact]
    public async Task Open_RefusesBadInput_AndDisposalRefusesLaterLoads()
    {
        Assert.Throws<DirectoryNotFoundException>(() => FalloutWorldSource.Open(BethesdaGame.Fallout1,
            Path.Combine(Path.GetTempPath(), "bmt-no-fallout-" + Guid.NewGuid().ToString("N"))));
        using var install = FalloutWorldTestData.CreateFallout1Install();
        Assert.Throws<ArgumentOutOfRangeException>(() => FalloutWorldSource.Open(BethesdaGame.Arena, install.Root));
        var token = TestContext.Current.CancellationToken;

        using var empty = new FalloutWorldTestData.Install("fallout-empty");
        await using (var nothing = FalloutWorldSource.Open(BethesdaGame.Fallout2, empty.Root))
        {
            var error = await Assert.ThrowsAsync<InvalidDataException>(async () =>
                await nothing.LoadCatalogAsync(token));
            Assert.Contains("resolves no MAPS", error.Message, StringComparison.Ordinal);
        }

        await using var source = FalloutWorldSource.Open(BethesdaGame.Fallout1, install.Root);
        var catalog = await source.LoadCatalogAsync(token);

        await source.DisposeAsync();
        await source.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await source.LoadCatalogAsync(token));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
            await source.LoadMapAsync(Entry(catalog, "fallout/map/alpha"), token));
        Assert.Throws<ObjectDisposedException>(() => source.RequireEntry(Entry(catalog, "fallout/map/alpha")));
    }

    private static WorldEntry Entry(WorldCatalog catalog, string id)
    {
        Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
        return entry;
    }
}
