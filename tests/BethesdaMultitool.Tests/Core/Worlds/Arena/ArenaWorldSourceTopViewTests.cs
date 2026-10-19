using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>Deferred reads, shared 2D/3D model ownership and the bounded surface cache through the real adapter.</summary>
public sealed class ArenaWorldSourceTopViewTests
{
    [Fact]
    public async Task ThreeDFirst_BuildsNoSurfaces_ThenFirstTileReusesTheModel()
    {
        using var install = ArenaWorldTestData.CreateInstall();
        await using var adapter = ArenaWorldDocumentSource.Open(install.Root, 0);
        var source = adapter.Source;
        var token = TestContext.Current.CancellationToken;
        var entry = Entry(await adapter.LoadCatalogAsync(token), "START.MIF");
        var map = await adapter.LoadMapAsync(entry, token);
        Assert.NotNull(map);
        var domain = map.Document.Domain;
        Assert.Equal(0, source.ModelReadCount);
        Assert.Equal(0, source.SurfaceBuildCount);
        var scene = await adapter.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);
        var modelKey = Assert.Single(scene.Document.Instances).ModelKey;
        Assert.NotNull(await scene.Document.Content!.LoadModelAsync(modelKey, token));
        Assert.Equal(1, source.ModelReadCount);
        Assert.Equal(0, source.SurfaceBuildCount);

        var tiles = map.Document.Layers.Single(static layer =>
            layer.Id == ArenaTopView.TopLayerId).TileSource;
        Assert.NotNull(tiles);
        Assert.NotNull(await TileAsync(tiles, token));
        Assert.Equal(1, source.ModelReadCount);
        Assert.Equal(1, source.SurfaceBuildCount);
        Assert.Same(domain, map.Document.Domain);
        Assert.Same(tiles, map.Document.Layers[0].TileSource);
    }

    [Fact]
    public async Task TileThenThreeD_ReadsOnce_AndExplicitCacheClearDiscriminates()
    {
        using var install = ArenaWorldTestData.CreateInstall();
        await using var source = ArenaWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var entry = Entry(await source.LoadCatalogAsync(token), "START.MIF");
        var map = await source.LoadMapAsync(entry, token);
        Assert.NotNull(map);
        Assert.Equal(0, source.ModelReadCount);
        var topView = map.TopView;
        Assert.NotNull(topView);
        Assert.NotNull(await TileAsync(topView, token));
        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);
        var key = Assert.Single(scene.Instances).ModelKey;
        Assert.NotNull(await scene.Content!.LoadModelAsync(key, token));
        Assert.Equal(1, source.ModelReadCount);
        Assert.Equal(1, source.SurfaceBuildCount);
        await source.DropTopViewCachesAsync(token);
        Assert.NotNull(await scene.Content.LoadModelAsync(key, token));
        Assert.Equal(2, source.ModelReadCount);
    }

    [Fact]
    public async Task ReopenUsesTwoSurfaceSets_AndThirdEntryEvictsTheLeastRecentlyUsed()
    {
        using var install = ArenaWorldTestData.CreateInstall();
        var extra = new ArenaSceneTestData.Map(4, 3);
        extra.AddLevel();
        install.Write("EXTRA.MIF", extra.Build());
        await using var source = ArenaWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        await LoadAsync("START.MIF");
        await LoadAsync("MAGE1.MIF");
        await LoadAsync("START.MIF");
        Assert.Equal(2, source.SurfaceBuildCount);
        Assert.Equal(2, source.ModelReadCount);
        await LoadAsync("EXTRA.MIF");
        Assert.Equal(3, source.SurfaceBuildCount);
        await LoadAsync("START.MIF");
        Assert.Equal(3, source.SurfaceBuildCount);
        await LoadAsync("MAGE1.MIF");
        Assert.Equal(4, source.SurfaceBuildCount);
        Assert.Equal(4, source.ModelReadCount);

        async Task LoadAsync(string file)
        {
            var map = await source.LoadMapAsync(Entry(catalog, file), token);
            Assert.NotNull(map);
            var topView = map.TopView;
            Assert.NotNull(topView);
            Assert.NotNull(await TileAsync(topView, token));
        }
    }

    [Fact]
    public async Task UnreadableModel_LeavesMapMarkersAndStrokes_AndReportsTileFailure()
    {
        using var install = ArenaWorldTestData.CreateInstall();
        var start = new ArenaSceneTestData.Map(4, 3);
        start.StartPoints.Add((ArenaWorldTestData.StartX, ArenaWorldTestData.StartZ));
        start.AddLevel().SetMap1Voxel(1, 1, 0xB001);
        install.Write("START.MIF", start.Build());
        await using var source = ArenaWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var entry = Entry(await source.LoadCatalogAsync(token), "START.MIF");
        Assert.NotNull(await source.LoadLevelAsync(ArenaWorldIds.MifLevel("START.MIF", 0), token));
        File.Delete(Path.Combine(install.Root, "START.MIF"));
        var map = await source.LoadMapAsync(entry, token);
        Assert.NotNull(map);
        var tiles = map.TopView;
        Assert.NotNull(tiles);
        Assert.Equal(0, source.ModelReadCount);
        await Assert.ThrowsAsync<InvalidDataException>(() => TileAsync(tiles, token));
        await Assert.ThrowsAsync<InvalidDataException>(() => TileAsync(tiles, token));
        Assert.Equal(1, source.ModelReadCount);
        Assert.Equal(MapTileSourceState.Failed, tiles.State);
        Assert.Contains("START.MIF", tiles.Message, StringComparison.Ordinal);
        Assert.NotEmpty(map.Document.Layers.Single(static layer => layer.Id == ArenaTopView.ThinWallsLayerId).Shapes);
        Assert.Contains(map.Document.Layers.SelectMany(static layer => layer.Markers),
            static marker => marker.CategoryIndex == ArenaWorldLegend.Start);
        Assert.Contains(map.Document.Layers.SelectMany(static layer => layer.Markers),
            static marker => marker.CategoryIndex == ArenaWorldLegend.Door);
        await Assert.ThrowsAsync<FileNotFoundException>(async () =>
            await source.Content.LoadModelAsync(ArenaWorldIds.MifLevel("START.MIF", 0), token));
        Assert.Equal(2, source.ModelReadCount);
    }

    [Fact]
    public async Task RetiredEntryAndDisposedOwner_RefuseDeferredReads()
    {
        using var install = ArenaWorldTestData.CreateInstall();
        await using var source = ArenaWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var entry = Entry(await source.LoadCatalogAsync(token), "START.MIF");
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
        var retired = await source.LoadMapAsync(entry, lifetime.Token);
        Assert.NotNull(retired);
        await lifetime.CancelAsync();
        var retiredTiles = retired.TopView;
        Assert.NotNull(retiredTiles);
        // Canceling the entry retires its tile source at once (Dispose stops admission), so a deferred read is
        // refused as disposed, as TopDownRegionalLifetimeTests pins after an entry retires.
        await Assert.ThrowsAsync<ObjectDisposedException>(() => TileAsync(retiredTiles, token));
        Assert.Equal(MapTileSourceState.Ready, retiredTiles.State);
        Assert.Null(retiredTiles.Message);
        Assert.Equal(0, source.ModelReadCount);
        var active = await source.LoadMapAsync(entry, token);
        Assert.NotNull(active);
        await source.DisposeAsync();
        var activeTiles = active.TopView;
        Assert.NotNull(activeTiles);
        // The owner's disposal drains and disposes every registered tile source, so a later read is refused as
        // disposed (ArenaWorldTileInputLifetimeTests pins the same state after its entry retires first).
        await Assert.ThrowsAsync<ObjectDisposedException>(() => TileAsync(activeTiles, token));
        Assert.Equal(0, source.ModelReadCount);
    }

    /// <summary>
    ///     Injects the reader's named failure through real WorldTopDown handling. Positive-sized adapter fixtures cannot
    ///     produce it: non-wall cells emit floors and an all-wall map emits boundary faces. This is a composition check,
    ///     while UnreadableModel exercises the real adapter's independent source-file failure.
    /// </summary>
    [Fact]
    public async Task InjectedNoVoxelFaceFailure_ReachesTileStatus_AndPreservesMapMarkers()
    {
        const string reason = "'TEST' builds no voxel face in any of its 1 level(s).";
        var token = TestContext.Current.CancellationToken;
        var level = ArenaWorldTestData.Level(ArenaWorldTestData.Planes(2, 1),
            starts: [new ArenaMifStartPoint(64, 64)]);
        var reads = 0;
        using var tiles = new TopDownTileSource(ArenaTopView.Ladder(2, 1), buildToken =>
            WorldTopDown.BuildAsync(ArenaTopView.Scene("TEST", 2, 1), (_, readToken) =>
            {
                readToken.ThrowIfCancellationRequested();
                Interlocked.Increment(ref reads);
                throw new NotSupportedException(reason);
            }, ArenaTopView.Options(2, 1), buildToken));
        var map = ArenaWorldMapBuilder.Build(level, new object(), 0, tiles);
        var markers = map.Document.Layers.Single(static layer => layer.Id == ArenaWorldMapBuilder.MarkersLayerId);
        Assert.Contains(markers.Markers, static marker => marker.CategoryIndex == ArenaWorldLegend.Start);
        Assert.Equal(0, reads);
        Assert.Equal(MapTileSourceState.Building, tiles.State);

        var failure = await Assert.ThrowsAsync<InvalidDataException>(() => TileAsync(tiles, token));
        Assert.Equal(reason, failure.Message);
        Assert.Equal(reason, tiles.Message);
        Assert.Equal(MapTileSourceState.Failed, tiles.State);
        Assert.Equal(1, reads);
        Assert.Same(markers, map.Document.Layers.Single(static layer => layer.Id == ArenaWorldMapBuilder.MarkersLayerId));
        Assert.Contains(markers.Markers, static marker => marker.CategoryIndex == ArenaWorldLegend.Start);
        await Assert.ThrowsAsync<InvalidDataException>(() => TileAsync(tiles, token));
        Assert.Equal(1, reads);
    }

    private static Task<MapRaster?> TileAsync(IMapRasterTileSource tiles, CancellationToken token)
    {
        return tiles.LoadTileAsync(new MapTileKey(1, 0, 0), token).AsTask().WaitAsync(TimeSpan.FromSeconds(60), token);
    }

    private static WorldEntry Entry(WorldCatalog catalog, string file)
    {
        Assert.True(catalog.TryGetEntry(ArenaWorldIds.Mif(file), out var entry));
        return entry;
    }
}
