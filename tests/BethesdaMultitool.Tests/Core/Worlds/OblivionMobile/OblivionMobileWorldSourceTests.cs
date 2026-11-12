using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.OblivionMobile;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionMobile;

/// <summary>
///     The Oblivion mobile world source over a synthetic install (<see cref="OblivionMobileWorldTestData" />), as a JAR and
///     as the directory it was unpacked into: the catalog's entries, identities, order, details and reasons, the loads, the
///     refusals and disposal, and Explore's own path through the registry.
/// </summary>
public sealed class OblivionMobileWorldSourceTests
{
    private static readonly string[] CatalogOrder =
    [
        "oblivion-mobile/level/alpha", "oblivion-mobile/level/beta", "oblivion-mobile/level/delta",
        "oblivion-mobile/level/gamma"
    ];

    private static readonly string[] RootGroups = [OblivionMobileWorldIds.LevelsGroup];

    /// <summary>
    ///     Levels come in natural stem order, labeled by stem, kind Level, 2D only. alpha draws with its paired atlas and its
    ///     detail counts its cells, layers, live object tiles (2) and half-cell blockers (1), names the script that loads it
    ///     and its OMAP FormID (0x4C026849, computed in Python by the record source's documented hash); beta (no script loads
    ///     it) and delta (its atlas is absent) show a map without tile art and say why, beta naming the script that does not
    ///     read; gamma does not read and opens nothing.
    /// </summary>
    [Fact]
    public async Task Catalog_ListsLevelsInStemOrder_WithDetailsAndReasons()
    {
        using var install = OblivionMobileWorldTestData.CreateJar();
        await using var source = OblivionMobileWorldSource.Open(install.Root, 6);

        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        Assert.Equal(6, catalog.SourceGeneration);
        Assert.Equal(CatalogOrder, catalog.Entries.Select(static entry => entry.Id));
        Assert.Equal(RootGroups, catalog.RootGroups.Select(static group => group.Id));
        Assert.All(catalog.Entries, static entry => Assert.False(entry.HasScene3D, entry.Id));

        var alpha = Entry(catalog, "oblivion-mobile/level/alpha");
        Assert.Equal("alpha", alpha.Label);
        Assert.Equal(WorldEntryKind.Level, alpha.Kind);
        Assert.Equal(WorldCapabilities.Map2D, alpha.Capabilities);
        Assert.Equal(2L, alpha.ContentCount);
        Assert.Equal(
            "alpha.jtm, 3 x 2 cells, 3 layers, atlas alpha.cml, live object tiles 2, half-cell blockers 1, " +
            "loaded by alpha.scr, OMAP 0x4C026849", alpha.Detail);
        Assert.Equal("oblivion-mobile/level/alpha", alpha.Coordinates?.WorldId);
        Assert.Equal(new MapRectangle(-32, 0, 80, 40), alpha.DefaultFrame);

        var beta = Entry(catalog, "oblivion-mobile/level/beta");
        Assert.Equal(WorldCapabilities.Map2D, beta.Capabilities);
        Assert.Equal(
            "beta.jtm, 1 x 1 cells, 2 layers, live object tiles 1, half-cell blockers 0, OMAP 0x4C1C0C9B, no tile art: " +
            "no script loads beta.jtm, so its atlas is unknown (a .jtm never names its atlas); scripts that do not " +
            "read: broken.scr", beta.Detail);

        var delta = Entry(catalog, "oblivion-mobile/level/delta");
        Assert.Equal(WorldCapabilities.Map2D, delta.Capabilities);
        Assert.Equal(
            "delta.jtm, 2 x 2 cells, 3 layers, live object tiles 1, half-cell blockers 0, loaded by delta.scr, " +
            "OMAP 0x4C6D082C, no tile art: the install lacks missing.cml, the atlas the scripts pair it with",
            delta.Detail);

        var gamma = Entry(catalog, "oblivion-mobile/level/gamma");
        Assert.Equal(WorldCapabilities.None, gamma.Capabilities);
        Assert.Equal("gamma.jtm, OMAP 0x4C7D3557", gamma.Detail);
        Assert.StartsWith("does not read as an Oblivion mobile tile map: 'gamma.jtm': declares a 0x3 map at byte 0",
            gamma.UnavailableReason, StringComparison.Ordinal);
        Assert.Null(gamma.Coordinates);
    }

    /// <summary>
    ///     A J2ME title IS its JAR, and the directory it was unpacked into reads the same: both mounts give the same entries
    ///     and details; a second load of one source is the same catalog object.
    /// </summary>
    [Fact]
    public async Task JarAndUnpackedDirectory_GiveTheSameCatalog()
    {
        using var jar = OblivionMobileWorldTestData.CreateJar();
        using var directory = OblivionMobileWorldTestData.CreateDirectory();
        await using var fromJar = OblivionMobileWorldSource.Open(jar.Root);
        await using var fromDirectory = OblivionMobileWorldSource.Open(directory.Root);
        var token = TestContext.Current.CancellationToken;

        var left = await fromJar.LoadCatalogAsync(token);
        var right = await fromDirectory.LoadCatalogAsync(token);

        Assert.Equal(left.Entries.Select(static entry => (entry.Id, entry.Detail, entry.UnavailableReason)),
            right.Entries.Select(static entry => (entry.Id, entry.Detail, entry.UnavailableReason)));
        Assert.Same(left, await fromJar.LoadCatalogAsync(token));
    }

    /// <summary>
    ///     Loads follow the capabilities: alpha, beta and delta load a map, gamma none, and no entry ever loads a scene; an
    ///     entry of another generation, or one the catalog does not hold, is refused for both views.
    /// </summary>
    [Fact]
    public async Task Loads_FollowTheCapabilities_AndRefuseForeignEntries()
    {
        using var install = OblivionMobileWorldTestData.CreateDirectory();
        await using var source = OblivionMobileWorldDocumentSource.Open(install.Root, 2);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        foreach (var id in CatalogOrder)
        {
            var entry = Entry(catalog, id);
            var map = await source.LoadMapAsync(entry, token);
            Assert.Equal(entry.HasMap2D, map is not null);
            Assert.Null(await source.LoadSceneAsync(entry, token));
        }

        var alpha = Entry(catalog, "oblivion-mobile/level/alpha");
        var stale = new WorldEntry(alpha.Id, alpha.Label, alpha.Kind, alpha.GroupId, alpha.Capabilities, 3);
        await Assert.ThrowsAsync<ArgumentException>(async () => await source.LoadMapAsync(stale, token));
        await Assert.ThrowsAsync<ArgumentException>(async () => await source.LoadSceneAsync(stale, token));
        var foreign = new WorldEntry("oblivion-mobile/level/elsewhere", "elsewhere", WorldEntryKind.Level,
            OblivionMobileWorldIds.LevelsGroup, WorldCapabilities.Map2D, 2);
        await Assert.ThrowsAsync<ArgumentException>(async () => await source.LoadMapAsync(foreign, token));
    }

    /// <summary>
    ///     A browsed <c>.jtm</c> opens its level whatever its case or separator; atlases, scripts, sheets and the markers open
    ///     nothing; a bare extension opens nothing.
    /// </summary>
    [Fact]
    public void EntryForAsset_OpensALevelFromItsTileMapOnly()
    {
        Assert.Equal("oblivion-mobile/level/alpha", OblivionMobileWorldDocumentSource.EntryForAsset("ALPHA.JTM"));
        Assert.Equal("oblivion-mobile/level/l04_1", OblivionMobileWorldDocumentSource.EntryForAsset("unpacked/l04_1.jtm"));
        Assert.Null(OblivionMobileWorldDocumentSource.EntryForAsset("alpha.cml"));
        Assert.Null(OblivionMobileWorldDocumentSource.EntryForAsset("alpha.scr"));
        Assert.Null(OblivionMobileWorldDocumentSource.EntryForAsset("res/wall.png"));
        Assert.Null(OblivionMobileWorldDocumentSource.EntryForAsset("eso.ver"));
        Assert.Null(OblivionMobileWorldDocumentSource.EntryForAsset(".jtm"));
    }

    /// <summary>
    ///     A path that is neither a file nor a directory is refused when opened; a disposed source refuses every later load,
    ///     and disposing twice is harmless.
    /// </summary>
    [Fact]
    public async Task Open_RefusesAMissingInstall_AndDisposalRefusesLaterLoads()
    {
        Assert.Throws<FileNotFoundException>(() => OblivionMobileWorldSource.Open(
            Path.Combine(Path.GetTempPath(), "bmt-no-oblivion-mobile-" + Guid.NewGuid().ToString("N") + ".jar")));
        using var install = OblivionMobileWorldTestData.CreateJar();
        await using var source = OblivionMobileWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        await source.DisposeAsync();
        await source.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await source.LoadCatalogAsync(token));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
            await source.LoadMapAsync(Entry(catalog, "oblivion-mobile/level/alpha"), token));
        Assert.Throws<ObjectDisposedException>(() =>
            source.CheckSceneEntry(Entry(catalog, "oblivion-mobile/level/alpha")));
    }

    /// <summary>
    ///     Explore's own path: <c>AssetBrowseSession.TryOpenGameArchive</c> names the synthetic JAR Oblivion mobile from its
    ///     markers, and the registry's source over the session's path (the JAR) offers no 3D views, lists the four levels
    ///     and loads alpha's map from its browsed <c>.jtm</c>.
    /// </summary>
    [Fact]
    public async Task ExploreSession_OpensTheJarThroughTheRegistry()
    {
        using var install = OblivionMobileWorldTestData.CreateJar();
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.TryOpenGameArchive(install.Root);
        Assert.NotNull(session);
        Assert.Equal(BethesdaGame.OblivionMobile, session.Profile?.Game);

        await using var source = ClassicWorldAdapters.TryOpen(session.Profile, session.SourcePath, 1);
        Assert.NotNull(source);
        Assert.False(source.OffersScenes);
        var catalog = await source.LoadCatalogAsync(token);

        Assert.Equal(CatalogOrder, catalog.Entries.Select(static entry => entry.Id));
        Assert.True(catalog.TryGetEntry(source.EntryForAsset("alpha.jtm")!, out var alpha));
        var map = await source.LoadMapAsync(alpha, token);
        Assert.NotNull(map);
        Assert.Equal(2, map.Document.Layers.Single(static layer =>
            layer.Id == OblivionMobileWorldMapBuilder.LiveTilesLayerId).Markers.Count);
    }

    /// <summary>
    ///     A China 2007-9-10 atlas entry may carry palette pairs the game applies and this app does not: the detail counts
    ///     the placed tiles cut from such an entry, over every tile layer, and says nothing when the level places none
    ///     (the retail l01_r case: a paired atlas, no such tile). The atlas: whole-image tile 1 on <c>/a.png</c> with three
    ///     pairs, then whole-image tile 2 on <c>/b.png</c> with none. OMAP 0x4C16AA10 is the record source's hash of
    ///     "pairs", computed in Python. Near misses: an atlas-level clause fails the second level; counting the live layer
    ///     only says 1; a clause that counts pair bytes says 18.
    /// </summary>
    [Fact]
    public void Detail_CountsTheTilesDrawnInStoredColors_OnlyWhenTheLevelPlacesOne()
    {
        byte[] atlasBytes =
        [
            0x00,
            0x01, 0x06, (byte)'/', (byte)'a', (byte)'.', (byte)'p', (byte)'n', (byte)'g', 0x00, 0x00,
            0x03,
            0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F, 0x10, 0x11, 0x12,
            0x00,
            0x02, 0x06, (byte)'/', (byte)'b', (byte)'.', (byte)'p', (byte)'n', (byte)'g', 0x00, 0x00,
            0x00,
            0x00
        ];
        var atlas = OblivionMobileAtlas.Parse(atlasBytes, "pairs.cml");

        Assert.Equal(3, atlas.PairCount);
        Assert.Equal((byte)1, Assert.Single(atlas.PairedTileIds));

        var placed = new OblivionMobileWorldLevel("pairs", "pairs.jtm",
            OblivionMobileTileMap.Parse([1, 1, 0, 1, 1], "pairs.jtm"), null, "pairs.cml", atlas, null, []);
        Assert.Equal(
            "pairs.jtm, 1 x 1 cells, 3 layers, atlas pairs.cml, live object tiles 1, half-cell blockers 0, " +
            "OMAP 0x4C16AA10, tiles in stored sheet colors 2 (3 palette pairs not applied)",
            OblivionMobileWorldCatalogBuilder.Detail(placed));

        var none = new OblivionMobileWorldLevel("pairs", "pairs.jtm",
            OblivionMobileTileMap.Parse([1, 1, 0, 2, 2], "pairs.jtm"), null, "pairs.cml", atlas, null, []);
        Assert.Equal(
            "pairs.jtm, 1 x 1 cells, 3 layers, atlas pairs.cml, live object tiles 1, half-cell blockers 0, " +
            "OMAP 0x4C16AA10",
            OblivionMobileWorldCatalogBuilder.Detail(none));
    }

    private static WorldEntry Entry(WorldCatalog catalog, string id)
    {
        Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
        return entry;
    }
}
