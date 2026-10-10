using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     Pins the rules that keep actor tiles behind the selected actor's 3D view, with synthetic producers that block on
///     events and observe their token the way RenderSprite does. "Did not happen" waits are short; "did happen" waits
///     are generous, so a slow machine can only make a test slower, never wrongly green.
/// </summary>
public sealed class ActorTileSchedulerTests
{
    private static readonly TimeSpan Brief = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(10);

    /// <summary>With nothing held a tile is drawn at once and no counter moves.</summary>
    [Fact]
    public void RunReturnsTheProducerResultWhenNothingHoldsTiles()
    {
        var scheduler = new ActorTileScheduler<string>();

        var result = scheduler.Run("a", _ => "drawn", TestContext.Current.CancellationToken);

        Assert.Equal("drawn", result);
        Assert.False(scheduler.IsHeld);
        Assert.Equal(0, scheduler.Preemptions);
        Assert.Equal(0, scheduler.Abandonments);
    }

    /// <summary>No tile starts while a foreground hold exists, and it starts once the hold is released.</summary>
    [Fact]
    public async Task AForegroundHoldKeepsTilesFromStartingUntilItIsReleased()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var scheduler = new ActorTileScheduler<string>();
        using var started = new ManualResetEventSlim();
        var hold = scheduler.HoldForForeground();

        var tile = Task.Run(() => scheduler.Run("a", _ =>
        {
            started.Set();
            return "drawn";
        }, cancellationToken), cancellationToken);

        Assert.False(started.Wait(Brief, cancellationToken));
        Assert.True(scheduler.IsHeld);
        hold.Dispose();
        Assert.Equal("drawn", await tile.WaitAsync(Generous, cancellationToken));
        Assert.True(started.IsSet);
    }

    /// <summary>
    ///     A hold cancels the tile in flight at its next check; the tile is not retried while held and composes again
    ///     from the start afterwards, so the interrupted attempt yields nothing.
    /// </summary>
    [Fact]
    public async Task AForegroundHoldInterruptsTheTileInFlightWhichComposesAgainAfterwards()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var scheduler = new ActorTileScheduler<string>();
        using var firstEntered = new ManualResetEventSlim();
        var attempts = 0;

        var tile = Task.Run(() => scheduler.Run("a", token =>
        {
            if (Interlocked.Increment(ref attempts) == 1)
            {
                firstEntered.Set();

                // One producer phase: it ends when the token is cancelled, or after the generous bound.
                token.WaitHandle.WaitOne(Generous);
                token.ThrowIfCancellationRequested();
                return "interrupted attempt returned";
            }

            return "drawn";
        }, cancellationToken), cancellationToken);
        Assert.True(firstEntered.Wait(Generous, cancellationToken));

        var hold = scheduler.HoldForForeground();
        await Task.Delay(Brief, cancellationToken);
        Assert.Equal(1, Volatile.Read(ref attempts));
        Assert.False(tile.IsCompleted);
        hold.Dispose();

        Assert.Equal("drawn", await tile.WaitAsync(Generous, cancellationToken));
        Assert.Equal(2, Volatile.Read(ref attempts));
        Assert.Equal(1, scheduler.Preemptions);
    }

    /// <summary>A pause (hidden gallery) lets the tile in flight finish uncancelled and starts no other.</summary>
    [Fact]
    public async Task APauseLetsTheTileInFlightFinishButStartsNoOther()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var scheduler = new ActorTileScheduler<string>();
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var observed = CancellationToken.None;

        var first = Task.Run(() => scheduler.Run("a", token =>
        {
            observed = token;
            entered.Set();
            return release.Wait(Generous, cancellationToken) ? "first" : "never released";
        }, cancellationToken), cancellationToken);
        Assert.True(entered.Wait(Generous, cancellationToken));

        var pause = scheduler.Pause();
        Assert.False(observed.IsCancellationRequested);
        release.Set();
        Assert.Equal("first", await first.WaitAsync(Generous, cancellationToken));

        using var secondStarted = new ManualResetEventSlim();
        var second = Task.Run(() => scheduler.Run("b", _ =>
        {
            secondStarted.Set();
            return "second";
        }, cancellationToken), cancellationToken);
        Assert.False(secondStarted.Wait(Brief, cancellationToken));
        pause.Dispose();
        Assert.Equal("second", await second.WaitAsync(Generous, cancellationToken));
        Assert.Equal(0, scheduler.Preemptions);
    }

    /// <summary>
    ///     Abandoning the tile in flight stops it at its next check with the tile's own token, never the session's, so
    ///     Shared's session handler does not claim it and nothing is cached; another request is left alone.
    /// </summary>
    [Fact]
    public async Task AbandoningTheTileInFlightStopsItWithItsOwnToken()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var scheduler = new ActorTileScheduler<string>();
        using var session = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var entered = new ManualResetEventSlim();

        var tile = Task.Run(() => scheduler.Run("a", token =>
        {
            entered.Set();
            token.WaitHandle.WaitOne(Generous);
            token.ThrowIfCancellationRequested();
            return "drawn";
        }, session.Token), cancellationToken);
        Assert.True(entered.Wait(Generous, cancellationToken));

        Assert.Empty(scheduler.AbandonWhere(request => request == "other"));
        var abandoned = scheduler.AbandonWhere(request => request == "a");

        Assert.Equal("a", Assert.Single(abandoned));
        var error = await Assert.ThrowsAsync<OperationCanceledException>(
            () => tile.WaitAsync(Generous, cancellationToken));
        Assert.True(error.CancellationToken.IsCancellationRequested);
        Assert.NotEqual(session.Token, error.CancellationToken);
        Assert.False(session.IsCancellationRequested);
        Assert.Equal(1, scheduler.Abandonments);
        Assert.Equal(0, scheduler.Preemptions);
    }

    /// <summary>A tile abandoned while it waits behind a hold leaves without ever reaching its producer.</summary>
    [Fact]
    public async Task AbandoningAWaitingTileStopsItWithoutComposing()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var scheduler = new ActorTileScheduler<string>();
        var composed = 0;
        using var hold = scheduler.HoldForForeground();

        var tile = Task.Run(() => scheduler.Run("a", _ =>
        {
            Interlocked.Increment(ref composed);
            return "drawn";
        }, cancellationToken), cancellationToken);

        // The worker registers before it waits; ask until the request is there to abandon.
        string[] abandoned = [];
        for (var attempt = 0; attempt < 400 && abandoned.Length == 0; attempt++)
        {
            abandoned = scheduler.AbandonWhere(request => request == "a");
            if (abandoned.Length == 0)
            {
                await Task.Delay(25, cancellationToken);
            }
        }

        Assert.Equal("a", Assert.Single(abandoned));
        await Assert.ThrowsAsync<OperationCanceledException>(() => tile.WaitAsync(Generous, cancellationToken));
        Assert.Equal(0, Volatile.Read(ref composed));
        Assert.Equal(1, scheduler.Abandonments);
    }

    /// <summary>A retiring source wakes a tile waiting behind a hold with the session's own cancellation.</summary>
    [Fact]
    public async Task RetiringTheSourceWakesAWaitingTileWithTheSessionsCancellation()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var scheduler = new ActorTileScheduler<string>();
        using var session = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var hold = scheduler.HoldForForeground();
        var composed = 0;

        var tile = Task.Run(() => scheduler.Run("a", _ =>
        {
            Interlocked.Increment(ref composed);
            return "drawn";
        }, session.Token), cancellationToken);
        await Task.Delay(Brief, cancellationToken);
        await session.CancelAsync();

        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => tile.WaitAsync(Generous, cancellationToken));
        Assert.Equal(session.Token, error.CancellationToken);
        Assert.Equal(0, Volatile.Read(ref composed));
        Assert.Equal(0, scheduler.Abandonments);
    }

    /// <summary>Holds and pauses are counted, each releases once however often it is disposed, and tiles resume after.</summary>
    [Fact]
    public void HoldsAreCountedAndReleasedOnce()
    {
        var scheduler = new ActorTileScheduler<string>();
        var hold = scheduler.HoldForForeground();
        var pause = scheduler.Pause();

        hold.Dispose();
        hold.Dispose();
        Assert.True(scheduler.IsHeld);
        pause.Dispose();
        Assert.False(scheduler.IsHeld);
        Assert.Equal("drawn", scheduler.Run("a", _ => "drawn", TestContext.Current.CancellationToken));
    }

    /// <summary>A producer failure leaves unchanged and is not retried: only a preemption composes again.</summary>
    [Fact]
    public void AProducerFailureLeavesUnchangedAndIsNotRetried()
    {
        var scheduler = new ActorTileScheduler<string>();
        var attempts = 0;

        Assert.Throws<InvalidDataException>(() => scheduler.Run<string>("a", _ =>
        {
            attempts++;
            throw new InvalidDataException("A malformed head mesh.");
        }, TestContext.Current.CancellationToken));
        Assert.Equal(1, attempts);
        Assert.Equal(0, scheduler.Preemptions);
    }

    /// <summary>Two workers run at once, as when a retiring loader drains beside its replacement.</summary>
    [Fact]
    public async Task TwoWorkersRunAtOnce()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var scheduler = new ActorTileScheduler<string>();
        using var bothInside = new CountdownEvent(2);
        using var release = new ManualResetEventSlim();

        string Produce(string name)
        {
            bothInside.Signal();
            return release.Wait(Generous, cancellationToken) ? name : "never released";
        }

        var first = Task.Run(() => scheduler.Run("a", _ => Produce("a"), cancellationToken), cancellationToken);
        var second = Task.Run(() => scheduler.Run("b", _ => Produce("b"), cancellationToken), cancellationToken);
        Assert.True(bothInside.Wait(Generous, cancellationToken));
        release.Set();

        var results = await Task.WhenAll(first, second).WaitAsync(Generous, cancellationToken);
        Assert.Equal("a", results[0]);
        Assert.Equal("b", results[1]);
    }
}
