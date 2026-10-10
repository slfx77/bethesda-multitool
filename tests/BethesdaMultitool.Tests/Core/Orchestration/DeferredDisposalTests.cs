using BethesdaMultitool.Core.Orchestration;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Orchestration;

/// <summary>
///     Pins the release order the Actors tab relies on: the actor service is disposed only after the 3D load and the
///     thumbnail loader have finished with it, at once when they already have, and never after a failed drain.
/// </summary>
public sealed class DeferredDisposalTests
{
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(10);

    /// <summary>Users that have already finished (completed or canceled, or absent) release the resource at once.</summary>
    [Fact]
    public void FinishedUsersReleaseTheResourceAtOnce()
    {
        var resource = new CountingResource();

        var release = DeferredDisposal.DisposeAfter(resource, null, Task.CompletedTask, null,
            Task.FromCanceled(new CancellationToken(true)));

        Assert.True(release.IsCompletedSuccessfully);
        Assert.Equal(1, resource.Disposals);
    }

    /// <summary>A running user defers the release until every user has finished; a canceled one has finished.</summary>
    [Fact]
    public async Task ARunningUserDefersTheReleaseUntilEveryUserHasFinished()
    {
        var resource = new CountingResource();
        var viewerLoad = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tileDrain = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var release = DeferredDisposal.DisposeAfter(resource, null, viewerLoad.Task, tileDrain.Task);
        viewerLoad.SetResult();
        Assert.Equal(0, resource.Disposals);
        tileDrain.SetCanceled(TestContext.Current.CancellationToken);

        await release.WaitAsync(Generous, TestContext.Current.CancellationToken);
        Assert.Equal(1, resource.Disposals);
    }

    /// <summary>A user that faulted may still be inside the resource, so it is retained and the failure reported.</summary>
    [Fact]
    public async Task AFaultedUserRetainsTheResourceAndReportsWhy()
    {
        var resource = new CountingResource();
        Exception? reported = null;
        var tileDrain = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var release = DeferredDisposal.DisposeAfter(resource, failure => reported = failure, tileDrain.Task);
        tileDrain.SetException(new InvalidOperationException("The tile worker did not drain."));
        await release.WaitAsync(Generous, TestContext.Current.CancellationToken);

        Assert.Equal(0, resource.Disposals);
        Assert.IsType<InvalidOperationException>(reported);

        var alreadyFaulted = new CountingResource();
        var settled = DeferredDisposal.DisposeAfter(alreadyFaulted, failure => reported = failure,
            Task.FromException(new IOException("A failed drain that finished first.")));
        Assert.True(settled.IsCompletedSuccessfully);
        Assert.Equal(0, alreadyFaulted.Disposals);
        Assert.IsType<IOException>(reported);
    }

    /// <summary>No resource is nothing to release.</summary>
    [Fact]
    public void ANullResourceIsNothingToRelease()
    {
        Assert.True(DeferredDisposal.DisposeAfter(null, null, Task.CompletedTask).IsCompletedSuccessfully);
    }

    private sealed class CountingResource : IDisposable
    {
        private int _disposals;

        internal int Disposals => Volatile.Read(ref _disposals);

        public void Dispose()
        {
            Interlocked.Increment(ref _disposals);
        }
    }
}
