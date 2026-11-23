using BethesdaMultitool.Core.Orchestration;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Orchestration;

public sealed class RenderCallbackRetirementTests
{
    [Fact]
    public async Task ReentrantShutdownKeepsFrameResourcesUntilSubmissionCompletes()
    {
        var boundary = new RenderCallbackRetirement();
        var resourcesAlive = true;
        List<string> calls = [];
        Assert.True(boundary.TryEnterCallback());

        var shutdown = boundary.RetireAsync(() =>
        {
            Assert.Equal(["record", "submit"], calls);
            resourcesAlive = false;
            return Task.CompletedTask;
        });

        Assert.False(shutdown.IsCompleted);
        Assert.False(boundary.TryEnterCallback());
        Assert.True(resourcesAlive);
        calls.Add("record");
        Assert.True(resourcesAlive);
        calls.Add("submit");
        boundary.LeaveCallback();
        await shutdown;

        Assert.False(resourcesAlive);
        Assert.True(boundary.IsRetired);
        Assert.False(boundary.TryEnterCallback());
    }

    [Fact]
    public async Task FailedFrameFinishesRecoveryBeforeNativeRelease()
    {
        var boundary = new RenderCallbackRetirement();
        var recording = true;
        var readbackAbandoned = false;
        Assert.True(boundary.TryEnterCallback());
        var shutdown = boundary.RetireAsync(() =>
        {
            Assert.False(recording);
            Assert.True(readbackAbandoned);
            return Task.CompletedTask;
        });

        try
        {
            throw new InvalidOperationException("frame failed");
        }
        catch (InvalidOperationException)
        {
            Assert.False(shutdown.IsCompleted);
            recording = false;
            readbackAbandoned = true;
        }
        finally
        {
            boundary.LeaveCallback();
        }

        await shutdown;
        Assert.True(boundary.IsRetired);
    }

    [Fact]
    public async Task FinalCaptureCanDrainAfterLiveCallbacksStopWithoutReattaching()
    {
        var boundary = new RenderCallbackRetirement();
        Assert.True(boundary.TryEnterCallback());
        var stopped = boundary.StopAsync();
        Assert.False(stopped.IsCompleted);
        Assert.Same(stopped, boundary.StopAsync());
        boundary.LeaveCallback();
        await stopped;

        var capture = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var released = false;
        var shutdown = boundary.RetireAsync(async () =>
        {
            await capture.Task;
            released = true;
        });
        Assert.False(boundary.TryEnterCallback());
        Assert.False(shutdown.IsCompleted);
        Assert.False(released);
        capture.SetResult();
        await shutdown;
        Assert.True(released);
        Assert.True(boundary.IsRetired);
    }

    [Fact]
    public async Task CaptureFailureStillAllowsCleanupWhenItsOwnerContainsTheFailure()
    {
        var boundary = new RenderCallbackRetirement();
        var capture = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseCount = 0;
        var captureFailed = false;
        var shutdown = boundary.RetireAsync(async () =>
        {
            try { await capture.Task; }
            catch (InvalidOperationException) { captureFailed = true; }
            releaseCount++;
        });

        Assert.Equal(0, releaseCount);
        capture.SetException(new InvalidOperationException("capture failed"));
        await shutdown;
        Assert.True(captureFailed);
        Assert.Equal(1, releaseCount);
    }

    [Fact]
    public async Task CleanupFailureRetainsOwnershipAndRetriesOnlyUnfinishedResources()
    {
        var boundary = new RenderCallbackRetirement();
        var firstAlive = true;
        var secondAlive = true;
        var firstReleaseCount = 0;
        var secondAttempts = 0;

        Task ReleaseAsync()
        {
            if (firstAlive)
            {
                firstReleaseCount++;
                firstAlive = false;
            }
            if (secondAlive)
            {
                secondAttempts++;
                if (secondAttempts == 1)
                {
                    throw new InvalidOperationException("retirement unproven");
                }
                secondAlive = false;
            }
            return Task.CompletedTask;
        }

        var failed = boundary.RetireAsync(ReleaseAsync);
        await Assert.ThrowsAsync<InvalidOperationException>(() => failed);
        Assert.False(boundary.IsRetired);
        Assert.True(secondAlive);
        Assert.False(boundary.TryEnterCallback());

        var retry = boundary.RetireAsync(ReleaseAsync);
        await retry;
        Assert.NotSame(failed, retry);
        Assert.True(boundary.IsRetired);
        Assert.False(secondAlive);
        Assert.Equal(1, firstReleaseCount);
        Assert.Equal(2, secondAttempts);
        Assert.Same(retry, boundary.RetireAsync(ReleaseAsync));
    }

    [Fact]
    public async Task ReentrantCleanupJoinsThePublishedAttempt()
    {
        var boundary = new RenderCallbackRetirement();
        Task? joined = null;
        var shutdown = boundary.RetireAsync(() =>
        {
            joined = boundary.RetireAsync(() => throw new InvalidOperationException("must not run"));
            Assert.False(joined.IsCompleted);
            return Task.CompletedTask;
        });

        Assert.Same(shutdown, joined);
        await shutdown;
        Assert.True(boundary.IsRetired);
    }

    [Fact]
    public async Task NestedRenderingIsRejectedButOrdinarySubsequentFramesRemainAvailable()
    {
        var boundary = new RenderCallbackRetirement();
        Assert.True(boundary.TryEnterCallback());
        Assert.False(boundary.TryEnterCallback());
        boundary.LeaveCallback();
        Assert.True(boundary.TryEnterCallback());
        boundary.LeaveCallback();
        await boundary.StopAsync();
        Assert.False(boundary.TryEnterCallback());
        Assert.False(boundary.IsRetired);
    }

    [Fact]
    public async Task IdleShutdownReleasesResourcesOnceWithoutRequiringAnotherFrame()
    {
        var boundary = new RenderCallbackRetirement();
        var releases = 0;
        var shutdown = boundary.RetireAsync(() =>
        {
            releases++;
            return Task.CompletedTask;
        });
        await shutdown;
        Assert.Same(shutdown, boundary.RetireAsync(() => throw new InvalidOperationException("already retired")));
        Assert.Equal(1, releases);
        Assert.True(boundary.IsRetired);
    }

    [Fact]
    public async Task FaultedReadbackKeepsNativePrerequisitesUntilItsActualOwnerReleases()
    {
        var boundary = new RenderCallbackRetirement();
        var workerFailure = new InvalidOperationException("readback worker failed");
        var worker = Task.FromException(workerFailure);
        var request = new ReadbackOwner(worker, failingReleases: 1);
        var healthyRequest = new ReadbackOwner(Task.CompletedTask, failingReleases: 0);
        boundary.RetainReadback(worker, request);
        boundary.RetainReadback(Task.CompletedTask, healthyRequest);
        var nativePrerequisiteReleases = 0;

        Task ReleaseViewerAsync()
        {
            Assert.True(request.IsReleased);
            Assert.True(healthyRequest.IsReleased);
            nativePrerequisiteReleases++;
            return Task.CompletedTask;
        }

        var failure = await Assert.ThrowsAsync<AggregateException>(() => boundary.RetireAsync(ReleaseViewerAsync));
        Assert.Contains(workerFailure, failure.Flatten().InnerExceptions);
        Assert.Contains(failure.Flatten().InnerExceptions, error => error.Message == "native release failed");
        Assert.False(boundary.IsRetired);
        Assert.False(request.IsReleased);
        Assert.Equal(0, nativePrerequisiteReleases);
        Assert.Equal(1, request.ReleaseAttempts);
        Assert.Equal(1, healthyRequest.ReleaseAttempts);

        await boundary.RetireAsync(ReleaseViewerAsync);
        Assert.True(boundary.IsRetired);
        Assert.True(request.IsReleased);
        Assert.Equal(2, request.ReleaseAttempts);
        Assert.Equal(1, healthyRequest.ReleaseAttempts);
        Assert.Equal(1, nativePrerequisiteReleases);
    }

    [Fact]
    public async Task ReadbackOwnerIsNeverReleasedWhileItsWorkerStillUsesNativeReferences()
    {
        var boundary = new RenderCallbackRetirement();
        var worker = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var request = new ReadbackOwner(worker.Task, failingReleases: 0);
        boundary.RetainReadback(worker.Task, request);
        var viewerReleased = false;
        var shutdown = boundary.RetireAsync(() =>
        {
            Assert.True(request.IsReleased);
            viewerReleased = true;
            return Task.CompletedTask;
        });
        Assert.False(shutdown.IsCompleted);
        Assert.Equal(0, request.ReleaseAttempts);
        Assert.False(viewerReleased);

        worker.SetCanceled();
        await shutdown;
        Assert.True(boundary.IsRetired);
        Assert.True(viewerReleased);
        Assert.Equal(1, request.ReleaseAttempts);
    }

    private sealed class ReadbackOwner(Task worker, int failingReleases) : IDisposable
    {
        internal int ReleaseAttempts { get; private set; }
        internal bool IsReleased { get; private set; }

        public void Dispose()
        {
            Assert.True(worker.IsCompleted);
            ReleaseAttempts++;
            if (ReleaseAttempts <= failingReleases)
            {
                throw new InvalidOperationException("native release failed");
            }
            IsReleased = true;
        }
    }
}
