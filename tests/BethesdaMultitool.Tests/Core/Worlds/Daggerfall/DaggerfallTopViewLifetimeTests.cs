using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Tests.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     The lifetimes of the Daggerfall top views' tile sources (<see cref="DaggerfallWorldSource.RegisterTiles" />,
///     <see cref="DaggerfallDungeonTopViewSurfaces" />), each with a build the test holds in flight with its own delegate
///     (review DR-S7; no production flag): disposal ends an in-flight build and retires its tile source, one storey
///     retiring early leaves the shared build to the others, and a set with a failed instance fails the whole layer (review
///     DR-M1). Every tile source and shared build a test creates is disposed by it as well (disposal is idempotent).
/// </summary>
public sealed class DaggerfallTopViewLifetimeTests
{
    /// <summary>The bound every wait of these tests is held to, so a deadlock fails instead of hanging.</summary>
    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(10);

    /// <summary>
    ///     A tile requested while its build is in flight (held by the test until its token cancels): disposing the source
    ///     completes, ends the request canceled, and retires the tile source, whose retirement callback (the one
    ///     <see cref="DaggerfallWorldSource.RegisterTiles" /> is given) has run when disposal completes. ⚠ Near miss: a
    ///     disposal that cancels the source's lifetime but leaves its tile sources registered and unretired. The request
    ///     alone cannot see it (the build's token is linked to that lifetime, so the request ends either way); the
    ///     retirement callback does. What this does not show (package review PB-S1): that the tile sources retire BEFORE
    ///     the gate is taken. No synthetic build can hold the gate without a production hook, and the package adds none,
    ///     so that order is stated by <c>DisposeCoreAsync</c>'s code, not pinned here.
    /// </summary>
    [Fact]
    public async Task Disposal_EndsAnInFlightBuild_AndRetiresItsTileSource()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);
        var ladder = TopDownLevelLadder.ForCells(new MapPoint(0, 0), 256, 4, 4, 64);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var retired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var tiles = source.RegisterTiles(ladder, async buildToken =>
        {
            entered.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, buildToken);
            await source.LoadExteriorAsync("daggerfall/location/17/1/exterior", buildToken);
            return EmptySet(ladder);
        }, CancellationToken.None, _ => retired.TrySetResult());
        var request = tiles.LoadTileAsync(new MapTileKey(0, 0, 0), token).AsTask();
        await entered.Task.WaitAsync(Bound, token);
        Assert.False(retired.Task.IsCompleted);

        await source.DisposeAsync().AsTask().WaitAsync(Bound, token);

        Assert.True(retired.Task.IsCompleted, "the source's disposal completed without retiring its tile source");
        var ended = await Assert.ThrowsAnyAsync<Exception>(() => request.WaitAsync(Bound, token));
        Assert.True(ended is OperationCanceledException or ObjectDisposedException, ended.GetType().Name);
    }

    /// <summary>
    ///     Two storeys share one "All" build: retiring the first before the build ends does not cancel it, the second's tile
    ///     completes once the build does, and after the last retires the shared build is released. ⚠ Near miss: a build tied
    ///     to the first tile worker's token would be canceled with it.
    /// </summary>
    [Fact]
    public async Task Storeys_ShareOneBuild_ThatOutlivesAnEarlyRetirement()
    {
        var token = TestContext.Current.CancellationToken;
        var ladder = TopDownLevelLadder.ForCells(new MapPoint(0, 0), 256, 4, 4, 64);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var builds = 0;
        using var surfaces = new DaggerfallDungeonTopViewSurfaces(async buildToken =>
        {
            Interlocked.Increment(ref builds);
            await release.Task.WaitAsync(buildToken);
            return EmptySet(ladder);
        }, CancellationToken.None, CancellationToken.None, 2);
        using var first = new TopDownTileSource(ladder, surfaces.AllAsync);
        using var second = new TopDownTileSource(ladder, buildToken => surfaces.BelowAsync(0, buildToken));
        first.RetireWithEntry(surfaces.Retired);
        second.RetireWithEntry(surfaces.Retired);
        var firstRequest = first.LoadTileAsync(new MapTileKey(0, 0, 0), token).AsTask();
        var secondRequest = second.LoadTileAsync(new MapTileKey(0, 0, 0), token).AsTask();

        await first.DisposeAsync().AsTask().WaitAsync(Bound, token);
        release.SetResult();

        await secondRequest.WaitAsync(Bound, token);
        Assert.Equal(MapTileSourceState.Ready, second.State);
        Assert.Equal(1, Volatile.Read(ref builds));
        await Assert.ThrowsAnyAsync<Exception>(() => firstRequest.WaitAsync(Bound, token));
        await second.DisposeAsync().AsTask().WaitAsync(Bound, token);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => surfaces.AllAsync(token));
    }

    /// <summary>
    ///     ⚑ A set with a failed instance fails the whole top-view layer (review DR-M1): the source's tile route refuses it,
    ///     the tile request faults with the reason, and the tile source reports Failed with the reason as its message. ⚠
    ///     Near miss: drawing the other instances (the claim the design review refuted).
    /// </summary>
    [Fact]
    public async Task AFailedInstance_FailsTheLayer()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);
        var ladder = TopDownLevelLadder.ForCells(new MapPoint(0, 0), 256, 4, 4, 64);
        var builder = new TopDownSurfaceBuilder(TopDownTestScene.Projection, new TopDownBuildOptions(ladder));
        builder.Fail("daggerfall/rmb/231-winter/RESIAA07.RMB", "the block does not read");
        var failed = builder.Build(token);
        using var tiles = source.RegisterTiles(ladder, _ => Task.FromResult(failed), CancellationToken.None);

        var error = await Assert.ThrowsAsync<InvalidDataException>(async () =>
            await tiles.LoadTileAsync(new MapTileKey(0, 0, 0), token));

        Assert.Contains("the block does not read", error.Message, StringComparison.Ordinal);
        Assert.Equal(MapTileSourceState.Failed, tiles.State);
        Assert.Contains("the block does not read", tiles.Message, StringComparison.Ordinal);
    }

    /// <summary>A set with nothing in it, over a ladder.</summary>
    private static TopDownSurfaceSet EmptySet(TopDownLevelLadder ladder)
    {
        return new TopDownSurfaceBuilder(TopDownTestScene.Projection, new TopDownBuildOptions(ladder)).Build();
    }
}
