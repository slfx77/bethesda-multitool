using System.Numerics;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds.Arena;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Rendering.TopDown;

/// <summary>Tile ownership, independent cancellation, selection and real raster pixels, without a native viewer.</summary>
public sealed class TopDownTileSourceTests
{
    [Fact]
    public void Ladder_IsCellAligned_AndFinestSelectionKeepsVoxelTexelsHard()
    {
        using var source = new TopDownTileSource(ArenaTopView.Ladder(100, 100),
            _ => throw new InvalidOperationException("No request should start here."), finestMinimumViewDensity: 1);
        Assert.Equal(8, source.Levels.Count);
        foreach (var level in source.Levels)
        {
            Assert.True(TopDownLevelLadder.IsPowerOfTwo(level.PixelWidth));
            Assert.InRange(level.PixelWidth, 1, 512);
            Assert.Equal(0, level.TileWidth % 128);
            Assert.Equal(0, level.TileHeight % 128);
        }

        Assert.Equal(1, source.SelectLevel(0.75));
        Assert.Equal(0, MapTileLevel.SelectCoveringLevel(source.Levels, 0.75));
        Assert.Equal(0, source.SelectLevel(1));
        Assert.Equal(0, source.SelectLevel(3));
        Assert.Equal(1, source.SelectLevel(0.4));
        Assert.Equal(2, source.SelectLevel(0.2));
        Assert.Equal(7, source.SelectLevel(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => source.SelectLevel(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => source.SelectLevel(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => TopDownLevelLadder.ForCells(new MapPoint(0, 0),
            128, 100, 100, 100));
        using var sixtyFour = new TopDownTileSource(TopDownLevelLadder.ForCells(new MapPoint(0, 0),
            128, 100, 100, 64), _ => throw new InvalidOperationException());
        Assert.Equal(0, sixtyFour.SelectLevel(0.75));
    }

    [Fact]
    public async Task ThirtyTwoConcurrentRequests_BuildOnce_OwnTheirArrays_AndMatchLiteralPixels()
    {
        var ready = new TaskCompletionSource<TopDownSurfaceSet>(TaskCreationOptions.RunContinuationsAsynchronously);
        var set = Pattern();
        var builds = 0;
        using var source = new TopDownTileSource(set.Ladder, _ =>
        {
            Interlocked.Increment(ref builds);
            return ready.Task;
        });
        object? sender = null;
        source.StatusChanged += (value, _) => sender = value;
        Assert.Equal(0, builds);
        Assert.Equal(MapTileSourceState.Building, source.State);
        var pending = Enumerable.Range(0, 32).Select(_ => source.LoadTileAsync(new MapTileKey(0, 0, 0),
            TestContext.Current.CancellationToken).AsTask()).ToArray();
        Assert.Equal(1, builds);
        Assert.Equal(MapTileSourceState.Building, source.State);
        ready.SetResult(set);
        var tiles = await Task.WhenAll(pending);
        Assert.Equal(MapTileSourceState.Ready, source.State);
        Assert.Null(source.Message);
        Assert.Same(source, sender);
        var first = tiles[0];
        Assert.NotNull(first);
        Assert.Equal(new MapRectangle(0, 0, 4, 4), first.Bounds);
        Assert.Equal(MapRasterAlpha.Premultiplied, first.Alpha);
        for (var index = 0; index < tiles.Length; index++)
        {
            var tile = tiles[index];
            Assert.NotNull(tile);
            Assert.Equal(first.Image.Pixels.ToArray(), tile.Image.Pixels.ToArray());
            Assert.Equal(new byte[] { 0, 0, 0, 255, 255, 255, 255, 255 }, tile.Image.Pixels[..8].ToArray());
            if (index > 0)
            {
                Assert.False(first.Image.Pixels.Equals(tile.Image.Pixels));
            }
        }
    }

    [Fact]
    public async Task CancelingOneWaiter_DoesNotCancelTheSharedBuild()
    {
        var ready = new TaskCompletionSource<TopDownSurfaceSet>(TaskCreationOptions.RunContinuationsAsynchronously);
        var set = Pattern();
        CancellationToken buildToken = default;
        using var source = new TopDownTileSource(set.Ladder, token =>
        {
            buildToken = token;
            return ready.Task;
        });
        using var canceled = new CancellationTokenSource();
        var firstValue = source.LoadTileAsync(new MapTileKey(0, 0, 0), canceled.Token);
        var first = firstValue.AsTask();
        var secondValue = source.LoadTileAsync(new MapTileKey(0, 0, 0), TestContext.Current.CancellationToken);
        var second = secondValue.AsTask();
        await canceled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        Assert.False(buildToken.IsCancellationRequested);
        Assert.False(second.IsCompleted);
        ready.SetResult(set);
        Assert.NotNull(await second);
        Assert.Equal(MapTileSourceState.Ready, source.State);
    }

    [Fact]
    public async Task RetirementCancelsConstruction_AndDoesNotReportFailure()
    {
        using var lifetime = new CancellationTokenSource();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var source = new TopDownTileSource(Pattern().Ladder, async token =>
        {
            entered.SetResult();
            await Task.Delay(Timeout.Infinite, token);
            throw new InvalidOperationException("Cancellation must interrupt the build.");
        }, entryLifetime: lifetime.Token);
        var load = source.LoadTileAsync(new MapTileKey(0, 0, 0), TestContext.Current.CancellationToken).AsTask();
        await entered.Task.WaitAsync(TestContext.Current.CancellationToken);
        await lifetime.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => load);
        Assert.Equal(MapTileSourceState.Ready, source.State);
        Assert.Null(source.Message);
    }

    [Fact]
    public async Task FailedBuild_IsNamedAndNotRetried_WhileDisposedSourceRefusesLoads()
    {
        var builds = 0;
        using var source = new TopDownTileSource(Pattern().Ladder, _ =>
        {
            builds++;
            throw new InvalidDataException("the source TEST.MIF is unavailable");
        });
        for (var index = 0; index < 2; index++)
        {
            await Assert.ThrowsAsync<InvalidDataException>(async () => await source.LoadTileAsync(
                new MapTileKey(0, 0, 0), TestContext.Current.CancellationToken));
        }

        Assert.Equal(1, builds);
        Assert.Equal(MapTileSourceState.Failed, source.State);
        Assert.Contains("TEST.MIF", source.Message, StringComparison.Ordinal);
        // This assertion sequence exercises synchronous source retirement.
#pragma warning disable S6966 // Keep the synchronous Dispose contract under test.
        source.Dispose();
#pragma warning restore S6966
        await Assert.ThrowsAsync<ObjectDisposedException>(() => source.LoadTileAsync(new MapTileKey(0, 0, 0),
            TestContext.Current.CancellationToken).AsTask());
        Assert.Null(source.Message);
    }

    [Fact]
    public async Task OutsideAndEmptyTiles_ReturnNull_AndOutsideRequestsNeverBuild()
    {
        var set = new TopDownTestScene().Set(TopDownTestScene.Options(1, 2, 4));
        var builds = 0;
        using var source = new TopDownTileSource(set.Ladder, _ =>
        {
            builds++;
            return Task.FromResult(set);
        });
        var token = TestContext.Current.CancellationToken;
        Assert.Null(await source.LoadTileAsync(new MapTileKey(-1, 0, 0), token));
        Assert.Null(await source.LoadTileAsync(new MapTileKey(0, -1, 0), token));
        Assert.Null(await source.LoadTileAsync(new MapTileKey(0, 1, 0), token));
        Assert.Equal(0, builds);
        Assert.Null(await source.LoadTileAsync(new MapTileKey(0, 0, 0), token));
        Assert.Equal(1, builds);
    }

    [Fact]
    public async Task CoarsePixels_AreTheRoundedFourChildAverage_NotPointSamples()
    {
        var set = Pattern();
        using var source = new TopDownTileSource(set.Ladder, _ => Task.FromResult(set));
        var token = TestContext.Current.CancellationToken;
        var fine = await source.LoadTileAsync(new MapTileKey(0, 0, 0), token);
        Assert.NotNull(fine);
        var coarse = await source.LoadTileAsync(new MapTileKey(1, 0, 0), token);
        Assert.NotNull(coarse);
        Assert.Equal((2, 2), (coarse.Image.Width, coarse.Image.Height));
        for (var y = 0; y < 2; y++)
        {
            for (var x = 0; x < 2; x++)
            {
                for (var channel = 0; channel < 4; channel++)
                {
                    var sum = 0;
                    for (var dy = 0; dy < 2; dy++)
                    {
                        for (var dx = 0; dx < 2; dx++)
                        {
                            sum += fine.Image.Pixels.Span[((2 * y + dy) * 4 + 2 * x + dx) * 4 + channel];
                        }
                    }

                    Assert.Equal((byte)((sum + 2) / 4), coarse.Image.Pixels.Span[(y * 2 + x) * 4 + channel]);
                }
            }
        }

        Assert.Equal(new byte[] { 128, 128, 128, 255 }, coarse.Image.Pixels[..4].ToArray());
        Assert.NotEqual(fine.Image.Pixels.Span[0], coarse.Image.Pixels.Span[0]);
    }

    [Fact]
    public async Task CoarseTile_EqualsFourChildTiles_WithDistinctQuadrantsAndRoundedPixels()
    {
        var scene = new TopDownTestScene();
        byte[] values = [64, 128, 192, 255];
        for (var quadrant = 0; quadrant < 4; quadrant++)
        {
            var value = values[quadrant];
            var image = scene.AddImage(2, 2, (x, y) => (x + y) % 2 == 0
                ? ((byte)0, (byte)0, (byte)0, (byte)255)
                : (value, value, value, (byte)255));
            var x0 = quadrant % 2 * 512;
            var y0 = quadrant / 2 * 512;
            scene.AddQuad((x0, y0, x0 + 512, y0 + 512), 0,
                scene.AddTextured("quadrant" + quadrant, image),
                (Vector2.Zero, new Vector2(256, 0), new Vector2(256, 256), new Vector2(0, 256)));
        }

        var set = scene.Set(TopDownTestScene.Options(1, 2, 1024));
        using var source = new TopDownTileSource(set.Ladder, _ => Task.FromResult(set));
        var token = TestContext.Current.CancellationToken;
        var children = new MapRaster[4];
        for (var quadrant = 0; quadrant < 4; quadrant++)
        {
            var child = await source.LoadTileAsync(new MapTileKey(0, quadrant % 2, quadrant / 2), token);
            Assert.NotNull(child);
            children[quadrant] = child;
            Assert.Equal((512, 512), (children[quadrant].Image.Width, children[quadrant].Image.Height));
        }

        var coarse = await source.LoadTileAsync(new MapTileKey(1, 0, 0), token);
        Assert.NotNull(coarse);
        Assert.Equal(new MapRectangle(0, 0, 1024, 1024), coarse.Bounds);
        var expected = new byte[512 * 512 * 4];
        for (var y = 0; y < 512; y++)
        {
            for (var x = 0; x < 512; x++)
            {
                for (var channel = 0; channel < 4; channel++)
                {
                    var sum = 0;
                    for (var dy = 0; dy < 2; dy++)
                    {
                        for (var dx = 0; dx < 2; dx++)
                        {
                            var fineX = 2 * x + dx;
                            var fineY = 2 * y + dy;
                            var child = children[fineY / 512 * 2 + fineX / 512];
                            sum += child.Image.Pixels.Span[((fineY % 512) * 512 + fineX % 512) * 4 + channel];
                        }
                    }

                    expected[(y * 512 + x) * 4 + channel] = (byte)((sum + 2) / 4);
                }
            }
        }

        Assert.Equal(expected, coarse.Image.Pixels.ToArray());
        for (var quadrant = 0; quadrant < 4; quadrant++)
        {
            var offset = ((quadrant / 2 * 256) * 512 + quadrant % 2 * 256) * 4;
            Assert.Equal((byte)((values[quadrant] + 1) / 2), coarse.Image.Pixels.Span[offset]);
            Assert.Equal(255, coarse.Image.Pixels.Span[offset + 3]);
            // Point sampling and swapping equally sized child tiles both fail these independent quadrant pins.
            Assert.NotEqual(children[quadrant].Image.Pixels.Span[0], coarse.Image.Pixels.Span[offset]);
        }
    }

    private static TopDownSurfaceSet Pattern()
    {
        var scene = new TopDownTestScene();
        var image = scene.AddImage(4, 4, static (x, y) => (x + y) % 2 == 0
            ? ((byte)0, (byte)0, (byte)0, (byte)255)
            : ((byte)255, (byte)255, (byte)255, (byte)255));
        scene.AddQuad((0, 0, 4, 4), 0, scene.AddTextured("checker", image));
        return scene.Set(TopDownTestScene.Options(1, 3, 4));
    }
}
