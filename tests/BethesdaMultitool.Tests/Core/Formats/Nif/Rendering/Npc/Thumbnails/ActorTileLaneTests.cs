using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     Pins the scheduler's lanes (plan slice A9): the Actors tab's gallery and the Assets pane's actor nodes share one
///     scheduler, so a foreground hold stops and interrupts both, but a pause or an abandonment reaches only the lane of the
///     gallery that asked. Synthetic producers block on events and observe their token as RenderSprite does.
/// </summary>
public sealed class ActorTileLaneTests
{
    private static readonly TimeSpan Brief = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(10);

    /// <summary>
    ///     A hidden Actors-tab gallery pauses only its own lane: the Assets pane's tile is drawn at once, the paused lane's
    ///     waits until the pause ends.
    /// </summary>
    [Fact]
    public async Task APausedLaneDoesNotHoldAnotherLanesTiles()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var scheduler = new ActorTileScheduler<string>();
        var assets = scheduler.CreateLane();
        using var pausedStarted = new ManualResetEventSlim();
        var pause = scheduler.Pause();

        var drawn = await Task.Run(() => assets.Run("a", _ => "drawn", cancellationToken), cancellationToken)
            .WaitAsync(Generous, cancellationToken);
        var paused = Task.Run(() => scheduler.Run("b", _ =>
        {
            pausedStarted.Set();
            return "paused lane";
        }, cancellationToken), cancellationToken);

        Assert.Equal("drawn", drawn);
        Assert.False(pausedStarted.Wait(Brief, cancellationToken));
        Assert.True(scheduler.IsHeld);
        pause.Dispose();
        Assert.Equal("paused lane", await paused.WaitAsync(Generous, cancellationToken));
    }

    /// <summary>A pause of another lane does not count toward the owning gallery's held state.</summary>
    [Fact]
    public void AnotherLanesPauseDoesNotHoldTheDefaultLane()
    {
        var scheduler = new ActorTileScheduler<string>();
        var assets = scheduler.CreateLane();

        using (assets.Pause())
        {
            Assert.False(scheduler.IsHeld);
            Assert.Equal(1, assets.PauseCount);
            Assert.Equal(0, scheduler.DefaultLane.PauseCount);
            Assert.Equal("drawn", scheduler.Run("a", _ => "drawn", TestContext.Current.CancellationToken));
        }

        Assert.Equal(0, assets.PauseCount);
    }

    /// <summary>A foreground hold keeps every lane's tiles from starting and interrupts the one in flight in any lane.</summary>
    [Fact]
    public async Task AForegroundHoldStopsAndInterruptsEveryLane()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var scheduler = new ActorTileScheduler<string>();
        var assets = scheduler.CreateLane();
        using var firstEntered = new ManualResetEventSlim();
        var attempts = 0;

        var inFlight = Task.Run(() => assets.Run("a", token =>
        {
            if (Interlocked.Increment(ref attempts) == 1)
            {
                firstEntered.Set();
                token.WaitHandle.WaitOne(Generous);
                token.ThrowIfCancellationRequested();
                return "interrupted attempt returned";
            }

            return "drawn";
        }, cancellationToken), cancellationToken);
        Assert.True(firstEntered.Wait(Generous, cancellationToken));

        var hold = scheduler.HoldForForeground();
        using var waitingStarted = new ManualResetEventSlim();
        var waiting = Task.Run(() => assets.Run("b", _ =>
        {
            waitingStarted.Set();
            return "waited";
        }, cancellationToken), cancellationToken);
        for (var poll = 0; poll < 400 && scheduler.Preemptions == 0; poll++)
        {
            await Task.Delay(25, cancellationToken);
        }

        Assert.Equal(1, scheduler.Preemptions);
        await Task.Delay(Brief, cancellationToken);
        Assert.False(inFlight.IsCompleted);
        Assert.False(waitingStarted.IsSet);

        hold.Dispose();
        Assert.Equal("drawn", await inFlight.WaitAsync(Generous, cancellationToken));
        Assert.Equal("waited", await waiting.WaitAsync(Generous, cancellationToken));
        Assert.Equal(2, Volatile.Read(ref attempts));
    }

    /// <summary>Abandoning in one lane stops that lane's tile and leaves the other lane's tile of the same request alone.</summary>
    [Fact]
    public async Task AbandoningInOneLaneLeavesTheOtherLanesTilesAlone()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var scheduler = new ActorTileScheduler<string>();
        var assets = scheduler.CreateLane();
        using var bothInside = new CountdownEvent(2);
        using var release = new ManualResetEventSlim();

        string Produce(CancellationToken token, string name)
        {
            bothInside.Signal();
            WaitHandle.WaitAny([token.WaitHandle, release.WaitHandle], Generous);
            token.ThrowIfCancellationRequested();
            return name;
        }

        var actorsTab = Task.Run(() => scheduler.Run("a", token => Produce(token, "actors tab"), cancellationToken),
            cancellationToken);
        var assetsTile = Task.Run(() => assets.Run("a", token => Produce(token, "assets"), cancellationToken),
            cancellationToken);
        Assert.True(bothInside.Wait(Generous, cancellationToken));

        var abandoned = scheduler.AbandonWhere(request => request == "a");

        Assert.Equal("a", Assert.Single(abandoned));
        await Assert.ThrowsAsync<OperationCanceledException>(() => actorsTab.WaitAsync(Generous, cancellationToken));
        await Task.Delay(Brief, cancellationToken);
        Assert.False(assetsTile.IsCompleted);
        Assert.Empty(scheduler.AbandonWhere(request => request == "a"));
        release.Set();
        Assert.Equal("assets", await assetsTile.WaitAsync(Generous, cancellationToken));
        Assert.Equal(1, scheduler.Abandonments);
    }
}
