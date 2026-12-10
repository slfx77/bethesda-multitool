// SPDX-License-Identifier: 0BSD

using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The app-start viewer device has exactly one owner at every moment: the warm thread until it publishes, then the
///     first viewer or the removal callback, or the warm thread again when the slot closed first. Runs the real slot
///     (linked App source) with a stand-in item, so no GPU is needed. Near misses: a device handed to two viewers, a
///     removed device both released and adopted, a device nobody releases after a race, and a late start that makes a
///     second device after a viewer created its own.
/// </summary>
public sealed class BethesdaViewerWarmupSlotTests
{
    [Fact]
    public void ThePublishedItemGoesToTheFirstTakerOnly()
    {
        var slot = new BethesdaViewerWarmupSlot<object>();
        var item = new object();

        Assert.True(slot.TryBegin());
        Assert.True(slot.TryPublish(item));
        Assert.Equal(BethesdaViewerWarmupState.Ready, slot.State);

        Assert.Same(item, slot.TakeOrClose());
        Assert.Null(slot.TakeOrClose());
        Assert.Equal(BethesdaViewerWarmupState.Closed, slot.State);
    }

    [Fact]
    public void AViewerBeforeTheStartEndsTheWarmUpForGood()
    {
        var slot = new BethesdaViewerWarmupSlot<object>();

        Assert.Null(slot.TakeOrClose());

        Assert.False(slot.TryBegin());
        Assert.Equal(BethesdaViewerWarmupState.Closed, slot.State);
    }

    [Fact]
    public void ClosingWhileRunningLeavesTheItemWithTheProducer()
    {
        var slot = new BethesdaViewerWarmupSlot<object>();
        Assert.True(slot.TryBegin());

        Assert.Null(slot.TakeOrClose());

        Assert.False(slot.TryPublish(new object()));
        Assert.Null(slot.TakeOrClose());
        Assert.Equal(BethesdaViewerWarmupState.Closed, slot.State);
    }

    [Fact]
    public void EndRunClosesAFailedRunButNeverAPublishedItem()
    {
        var failed = new BethesdaViewerWarmupSlot<object>();
        Assert.True(failed.TryBegin());
        failed.EndRun();
        Assert.Equal(BethesdaViewerWarmupState.Closed, failed.State);
        Assert.Null(failed.TakeOrClose());

        var published = new BethesdaViewerWarmupSlot<object>();
        var item = new object();
        Assert.True(published.TryBegin());
        Assert.True(published.TryPublish(item));
        published.EndRun();
        Assert.Equal(BethesdaViewerWarmupState.Ready, published.State);
        Assert.Same(item, published.TakeOrClose());
    }

    [Fact]
    public void OnlyOneStartBegins()
    {
        var slot = new BethesdaViewerWarmupSlot<object>();

        Assert.True(slot.TryBegin());
        Assert.False(slot.TryBegin());
        Assert.Equal(BethesdaViewerWarmupState.Running, slot.State);
    }

    /// <summary>
    ///     The removal callback takes the parked item first: the viewer that comes after gets null and takes the
    ///     on-demand path, and the warm-up can never begin again.
    /// </summary>
    [Fact]
    public void ARemovalCallbackThatWinsLeavesTheViewerNull()
    {
        var slot = new BethesdaViewerWarmupSlot<object>();
        var item = new object();
        Assert.True(slot.TryBegin());
        Assert.True(slot.TryPublish(item));

        Assert.Same(item, slot.TakeOrClose());

        Assert.Null(slot.TakeOrClose());
        Assert.False(slot.TryBegin());
        Assert.Equal(BethesdaViewerWarmupState.Closed, slot.State);
    }

    /// <summary>
    ///     The removal callback and the first viewer race for a published item: whichever wins owns it (the callback
    ///     releases it, the viewer adopts it) and the other gets null, so it is never adopted and released both.
    /// </summary>
    [Fact]
    public async Task ARemovalCallbackRacingTheFirstViewerLeavesExactlyOneOwner()
    {
        for (var round = 0; round < 500; round++)
        {
            var slot = new BethesdaViewerWarmupSlot<object>();
            var item = new object();
            Assert.True(slot.TryBegin());
            Assert.True(slot.TryPublish(item));
            using var start = new Barrier(2);

            var callback = Task.Factory.StartNew(() =>
            {
                start.SignalAndWait();
                return slot.TakeOrClose();
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            var viewer = Task.Factory.StartNew(() =>
            {
                start.SignalAndWait();
                return slot.TakeOrClose();
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

            var released = await callback;
            var adopted = await viewer;

            Assert.True(released is null ^ adopted is null);
            Assert.Same(item, released ?? adopted);
            Assert.Equal(BethesdaViewerWarmupState.Closed, slot.State);
        }
    }

    /// <summary>A publish racing a take: the item ends with exactly one side, never both and never neither.</summary>
    [Fact]
    public async Task APublishRacingATakeLeavesExactlyOneOwner()
    {
        for (var round = 0; round < 500; round++)
        {
            var slot = new BethesdaViewerWarmupSlot<object>();
            var item = new object();
            Assert.True(slot.TryBegin());
            using var start = new Barrier(2);

            var publish = Task.Factory.StartNew(() =>
            {
                start.SignalAndWait();
                return slot.TryPublish(item);
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            var take = Task.Factory.StartNew(() =>
            {
                start.SignalAndWait();
                return slot.TakeOrClose();
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

            var published = await publish;
            var taken = await take;
            var lateTake = slot.TakeOrClose();

            var owners = (published ? 0 : 1) + (taken is null ? 0 : 1) + (lateTake is null ? 0 : 1);
            Assert.Equal(1, owners);
            Assert.True(taken is null || ReferenceEquals(item, taken));
            Assert.True(lateTake is null || ReferenceEquals(item, lateTake));
            Assert.Equal(BethesdaViewerWarmupState.Closed, slot.State);
        }
    }
}
