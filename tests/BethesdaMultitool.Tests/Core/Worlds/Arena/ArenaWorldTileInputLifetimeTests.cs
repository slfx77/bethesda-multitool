using System.Buffers;
using BethesdaMultitool.Core.Worlds.Arena;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>Real Arena library/companion ownership over synthetic directory and image inputs.</summary>
public sealed class ArenaWorldTileInputLifetimeTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RootRetirementReleasesOriginalInput_WhilePublishedTileRemainsOwned(bool image)
    {
        using var fixture = ArenaDiscTestData.Create();
        var path = image ? fixture.Image : fixture.Install.Root;
        var token = TestContext.Current.CancellationToken;
        await using var source = ArenaWorldSource.Open(path, 3);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("arena/mif/START.MIF", out var entry));
        using var entryLifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
        var map = await source.LoadMapAsync(entry, entryLifetime.Token);
        Assert.NotNull(map);
        var topView = map.TopView;
        Assert.NotNull(topView);
        var tiles = Assert.IsAssignableFrom<IMapRasterTileLeaseSource>(topView);
        using var tile = await tiles.LoadTileLeaseAsync(new MapTileKey(ArenaTopView.LevelOf(64), 0, 0),
            MemoryPool<byte>.Shared, token);
        Assert.NotNull(tile);
        Assert.Equal(1, source.SurfaceBuildCount);
        var saved = tile.Raster.Image.Pixels.ToArray();
        Assert.Contains(saved, static value => value != 0);
        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);
        var model = await scene.Content!.LoadModelAsync(Assert.Single(scene.Instances).ModelKey, token);
        Assert.NotNull(model);
        Assert.NotEmpty(model.Images); // Both the library and actual scene companions were opened.
        await entryLifetime.CancelAsync();
        await source.DisposeAsync();
        Assert.Equal(saved, tile.Raster.Image.Pixels.ToArray());
        await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
            await tiles.LoadTileAsync(new MapTileKey(0, 0, 0), token));
        // On Windows this also refuses any unreleased archive/image sharing handle.
        var original = image ? fixture.Image : Path.Combine(fixture.Install.Root, "GLOBAL.BSA");
        using var exclusive = new FileStream(original, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.True(exclusive.Length > 0);
    }
}
