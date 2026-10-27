using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>Exercises the actual actor worker's fixed thread, cancellation and retryable shutdown without a GPU.</summary>
public sealed class ActorNativeCaptureWorkerTests
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);
    private static readonly NpcListItem Actor = new(0x000A2C8E, "HousecarlWhiterun", "Lydia", true, 0);

    /// <summary>A failed release keeps the same owner thread alive, and only successful retry stops it.</summary>
    [Fact]
    public async Task FailedRetirementRetriesOnTheCaptureThreadAndRefusesNewWork()
    {
        using var retirementEntered = new ManualResetEventSlim();
        using var retirementLeave = new ManualResetEventSlim();
        var ownerThread = 0;
        var releases = 0;
        var renders = 0;
        var worker = new NativeCaptureWorker<NpcListItem, ActorTileResult>((_, _) =>
        {
            ownerThread = Environment.CurrentManagedThreadId;
            renders++;
            return ActorTileResult.Declined("fixture");
        }, () =>
        {
            Assert.Equal(ownerThread, Environment.CurrentManagedThreadId);
            if (++releases == 1)
            {
                retirementEntered.Set();
                Assert.True(retirementLeave.Wait(Deadline, TestContext.Current.CancellationToken));
                throw new InvalidOperationException("fixture retirement remains pending");
            }
        });
        try
        {
            Assert.Equal("fixture", worker.Render(Actor, TestContext.Current.CancellationToken).ReasonKey);
            Assert.NotEqual(Environment.CurrentManagedThreadId, ownerThread);
            var first = worker.DisposeAsync().AsTask();
            Assert.True(retirementEntered.Wait(Deadline, TestContext.Current.CancellationToken));
            var concurrent = worker.DisposeAsync().AsTask();
            Assert.Same(first, concurrent);
            retirementLeave.Set();
            await Assert.ThrowsAsync<InvalidOperationException>(() => first);
            await Assert.ThrowsAsync<InvalidOperationException>(() => concurrent);
            Assert.Throws<ObjectDisposedException>(() => worker.Render(Actor, CancellationToken.None));
            await worker.DisposeAsync();
            await worker.DisposeAsync();
            Assert.Equal(2, releases);
            Assert.Equal(1, renders);
        }
        finally
        {
            retirementLeave.Set();
            await worker.DisposeAsync();
        }
    }

    /// <summary>Disposal waits for the current body, then releases on its thread; concurrent disposers release once.</summary>
    [Fact]
    public async Task DisposalDrainsRunningCaptureBeforeRetirement()
    {
        using var entered = new ManualResetEventSlim();
        using var leave = new ManualResetEventSlim();
        var releases = 0;
        var ownerThread = 0;
        var worker = new NativeCaptureWorker<NpcListItem, ActorTileResult>((_, _) =>
        {
            ownerThread = Environment.CurrentManagedThreadId;
            entered.Set();
            Assert.True(leave.Wait(Deadline, TestContext.Current.CancellationToken));
            return ActorTileResult.Declined("fixture");
        }, () =>
        {
            Assert.Equal(ownerThread, Environment.CurrentManagedThreadId);
            Assert.True(leave.IsSet);
            releases++;
        });
        try
        {
            var capture = Task.Run(() => worker.Render(Actor, TestContext.Current.CancellationToken));
            Assert.True(entered.Wait(Deadline, TestContext.Current.CancellationToken));
            var disposal = worker.DisposeAsync().AsTask();
            var concurrent = worker.DisposeAsync().AsTask();
            Assert.False(disposal.IsCompleted);
            Assert.False(concurrent.IsCompleted);
            Assert.Throws<ObjectDisposedException>(() => worker.Render(Actor, CancellationToken.None));
            leave.Set();
            await capture.WaitAsync(Deadline, TestContext.Current.CancellationToken);
            await Task.WhenAll(disposal, concurrent).WaitAsync(Deadline, TestContext.Current.CancellationToken);
            Assert.Equal(1, releases);
        }
        finally
        {
            leave.Set();
            await worker.DisposeAsync();
        }
    }

    /// <summary>A waiting gallery can cancel without queuing a second actor or abandoning the first capture's lifetime.</summary>
    [Fact]
    public async Task CancellationWhileWaitingDoesNotEnterAnotherCapture()
    {
        using var entered = new ManualResetEventSlim();
        using var leave = new ManualResetEventSlim();
        using var canceled = new CancellationTokenSource();
        var renders = 0;
        await using var worker = new NativeCaptureWorker<NpcListItem, ActorTileResult>((_, _) =>
        {
            Interlocked.Increment(ref renders);
            entered.Set();
            Assert.True(leave.Wait(Deadline, TestContext.Current.CancellationToken));
            return ActorTileResult.Declined("fixture");
        }, static () => { });
        try
        {
            var first = Task.Run(() => worker.Render(Actor, TestContext.Current.CancellationToken));
            Assert.True(entered.Wait(Deadline, TestContext.Current.CancellationToken));
            var waiting = Task.Run(() => worker.Render(Actor, canceled.Token));
            await canceled.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
                await waiting.WaitAsync(Deadline, TestContext.Current.CancellationToken));
            Assert.Equal(1, Volatile.Read(ref renders));
            Assert.False(first.IsCompleted);
            leave.Set();
            await first.WaitAsync(Deadline, TestContext.Current.CancellationToken);
        }
        finally
        {
            leave.Set();
        }
    }

    /// <summary>A render fault is reported once; clean shutdown does not replay it as a retirement failure.</summary>
    [Fact]
    public async Task DisposalDoesNotReplayHistoricalRenderFailure()
    {
        var releases = 0;
        await using var worker = new NativeCaptureWorker<NpcListItem, ActorTileResult>(static (_, _) =>
            throw new InvalidDataException("fixture render failure"), () => releases++);
        Assert.Throws<InvalidDataException>(() => worker.Render(Actor, TestContext.Current.CancellationToken));
        await worker.DisposeAsync();
        Assert.Equal(1, releases);
    }

    /// <summary>Cancellation after admission cannot let a caller release source inputs before the body returns.</summary>
    [Fact]
    public async Task CancellationOfRunningCaptureWaitsForItsBodyToLeave()
    {
        using var entered = new ManualResetEventSlim();
        using var leave = new ManualResetEventSlim();
        using var canceled = new CancellationTokenSource();
        await using var worker = new NativeCaptureWorker<NpcListItem, ActorTileResult>((_, token) =>
        {
            entered.Set();
            Assert.True(leave.Wait(Deadline, TestContext.Current.CancellationToken));
            token.ThrowIfCancellationRequested();
            return ActorTileResult.Declined("fixture");
        }, static () => { });
        try
        {
            var capture = Task.Run(() => worker.Render(Actor, canceled.Token));
            Assert.True(entered.Wait(Deadline, TestContext.Current.CancellationToken));
            await canceled.CancelAsync();
            Assert.False(capture.IsCompleted);
            leave.Set();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
                await capture.WaitAsync(Deadline, TestContext.Current.CancellationToken));
        }
        finally
        {
            leave.Set();
        }
    }
}
