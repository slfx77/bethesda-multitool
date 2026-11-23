using BethesdaMultitool.Core.Orchestration;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Orchestration;

/// <summary>Exercises the data pane's real prerequisite and retry boundary without creating a native window.</summary>
public sealed class SingleFileRetirementTests
{
    [Fact]
    public async Task SessionAndWindowStayOwnedUntilTheActiveRenderCallbackRetires()
    {
        var callback = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sessionReleased = false;
        var otherReleased = false;
        var owner = new SingleFileRetirement(() => Task.CompletedTask,
            [() => callback.Task, () => { otherReleased = true; return Task.CompletedTask; }],
            () => sessionReleased = true);
        var pending = owner.RetireAsync();
        Assert.Same(pending, owner.RetireAsync());
        Assert.True(owner.IsStopping);
        Assert.False(owner.IsRetired);
        Assert.False(sessionReleased);
        Assert.False(otherReleased);
        callback.SetResult();
        await pending;
        Assert.True(otherReleased);
        Assert.True(sessionReleased);
        Assert.True(owner.IsRetired);
        Assert.Same(pending, owner.RetireAsync());
    }

    [Fact]
    public async Task NativeReleaseFailureRetainsSessionAndRetrySkipsSuccessfulSiblings()
    {
        var failure = new IOException("retained native owner");
        var drains = 0;
        var nativeAttempts = 0;
        var audioReleases = 0;
        var sessionReleases = 0;
        var owner = new SingleFileRetirement(() => { drains++; return Task.CompletedTask; },
        [
            () => ++nativeAttempts == 1 ? Task.FromException(failure) : Task.CompletedTask,
            () => { audioReleases++; return Task.CompletedTask; }
        ], () => sessionReleases++);
        var first = owner.RetireAsync();
        var rejected = await Assert.ThrowsAsync<AggregateException>(() => first);
        Assert.Same(failure, Assert.Single(rejected.InnerExceptions));
        Assert.Equal(1, audioReleases);
        Assert.Equal(0, sessionReleases);
        Assert.False(owner.IsRetired);
        await owner.RetireAsync();
        Assert.Equal(1, drains);
        Assert.Equal(2, nativeAttempts);
        Assert.Equal(1, audioReleases);
        Assert.Equal(1, sessionReleases);
        Assert.True(owner.IsRetired);
    }

    [Fact]
    public async Task FailedProducerDrainNeverReleasesAnOwnerItMayStillUse()
    {
        var attempts = 0;
        var releases = 0;
        var failure = new InvalidOperationException("worker drain failed");
        var owner = new SingleFileRetirement(
            () => ++attempts == 1 ? Task.FromException(failure) : Task.CompletedTask,
            [() => { releases++; return Task.CompletedTask; }], () => releases++);
        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => owner.RetireAsync()));
        Assert.Equal(0, releases);
        Assert.False(owner.IsRetired);
        await owner.RetireAsync();
        Assert.Equal(2, attempts);
        Assert.Equal(2, releases);
    }

    [Fact]
    public async Task FailedSessionReleaseRetriesTheSameSessionWithoutRepeatingNativeRelease()
    {
        var nativeReleases = 0;
        var sessionAttempts = 0;
        var owner = new SingleFileRetirement(() => Task.CompletedTask,
            [() => { nativeReleases++; return Task.CompletedTask; }], () =>
            {
                if (++sessionAttempts == 1) throw new IOException("session still owned");
            });
        await Assert.ThrowsAsync<IOException>(() => owner.RetireAsync());
        Assert.False(owner.IsRetired);
        await owner.RetireAsync();
        Assert.Equal(1, nativeReleases);
        Assert.Equal(2, sessionAttempts);
        Assert.True(owner.IsRetired);
    }

    [Fact]
    public async Task ReentrantCallbackJoinsTheAlreadyPublishedAttempt()
    {
        SingleFileRetirement owner = null!;
        Task? joined = null;
        var releases = 0;
        owner = new SingleFileRetirement(() =>
        {
            joined = owner.RetireAsync();
            Assert.True(owner.IsStopping);
            return Task.CompletedTask;
        }, [], () => releases++);
        var original = owner.RetireAsync();
        Assert.Same(original, joined);
        await original;
        Assert.Equal(1, releases);
    }

    [Fact]
    public async Task CanceledChildRemainsPendingAndDoesNotSkipTheOtherChildren()
    {
        var attempts = 0;
        var siblings = 0;
        var sessions = 0;
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var owner = new SingleFileRetirement(() => Task.CompletedTask,
        [
            () => ++attempts == 1 ? Task.FromCanceled(cancellation.Token) : Task.CompletedTask,
            () => { siblings++; return Task.CompletedTask; }
        ], () => sessions++);
        var failure = await Assert.ThrowsAsync<AggregateException>(() => owner.RetireAsync());
        Assert.IsAssignableFrom<OperationCanceledException>(Assert.Single(failure.InnerExceptions));
        Assert.Equal(1, siblings);
        Assert.Equal(0, sessions);
        await owner.RetireAsync();
        Assert.Equal(1, siblings);
        Assert.Equal(1, sessions);
    }

    [Fact]
    public async Task ADisposedFlagCannotTurnFailedLegacyChildReleaseIntoWindowReadiness()
    {
        var childCalls = 0;
        var sessionCalls = 0;
        var failure = new IOException("legacy native release failed");
        var owner = new SingleFileRetirement(() => Task.CompletedTask,
        [SingleFileRetirement.RetainAttempt(() =>
        {
            if (++childCalls == 1) throw failure;
            return Task.CompletedTask; // A legacy disposed flag would otherwise conceal the first failure.
        })], () => sessionCalls++);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var rejected = await Assert.ThrowsAsync<AggregateException>(() => owner.RetireAsync());
            Assert.Same(failure, Assert.Single(rejected.InnerExceptions));
            Assert.False(owner.IsRetired);
        }
        Assert.Equal(1, childCalls);
        Assert.Equal(0, sessionCalls);
    }

    [Fact]
    public async Task ClosingProducerAdmissionDrainsExistingWorkAndRefusesLateWork()
    {
        using var runner = new SessionTaskRunner("closing data pane");
        var returned = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var work = runner.RunExclusiveAsync("world", async token =>
        {
            entered.SetResult();
            await returned.Task;
            Assert.True(token.IsCancellationRequested);
        });
        await entered.Task;
        var released = false;
        var owner = new SingleFileRetirement(async () =>
        {
            runner.Dispose();
            await runner.CancelAllAndDrainAsync();
        }, [], () => released = true);
        var pending = owner.RetireAsync();
        var lateEntered = false;
        await runner.RunExclusiveAsync("late", _ => { lateEntered = true; return Task.CompletedTask; });
        Assert.False(lateEntered);
        Assert.False(released);
        returned.SetResult();
        await Task.WhenAll(work, pending);
        Assert.True(released);
    }
}
