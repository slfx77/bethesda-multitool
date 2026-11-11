using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Tests.Core.Vfs;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Browsing;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>Failure and retry through the real Bethesda adapter and existing shared lease owners.</summary>
public sealed class BethesdaBrowseSourceRetirementTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task FinalLease_RetriesTheSameFilesystemUntilReleaseSucceeds(int failures)
    {
        var filesystem = new RetirementFilesystem { RemainingFailures = failures };
        var source = Wrap(filesystem);
        await using var browser = new BrowserSession();
        await browser.ReplaceAsync(source, TestContext.Current.CancellationToken);
        var snapshot = browser.Current!;
        var finalLease = snapshot.AcquireLease();
        await browser.DisposeAsync();
        Assert.Equal(0, filesystem.Attempts);
        await using (var stream = await source.OpenReadAsync(new AssetReference(source.Id, "test.bin"),
                         TestContext.Current.CancellationToken))
        {
            Assert.Equal(7, stream.ReadByte());
        }

        for (var attempt = 1; attempt <= failures; attempt++)
        {
            await Assert.ThrowsAsync<IOException>(async () => await finalLease.DisposeAsync());
            Assert.Equal(attempt, filesystem.Attempts);
            Assert.Equal(0, filesystem.Successes);
            Assert.Throws<ObjectDisposedException>(() => source.Session.FileSystem);
        }

        await finalLease.DisposeAsync();
        await finalLease.DisposeAsync();
        Assert.Equal(failures + 1, filesystem.Attempts);
        Assert.Equal(1, filesystem.Successes);
        Assert.Throws<InvalidOperationException>(() => snapshot.AcquireLease());
    }

    [Fact]
    public async Task SourceLoad_RetainsFailedFinalCleanupAndPreservesOriginalLoadFailure()
    {
        var filesystem = new RetirementFilesystem { RemainingFailures = 2 };
        var source = Wrap(filesystem);
        await using var browser = new BrowserSession();
        await browser.ReplaceAsync(source, TestContext.Current.CancellationToken);
        var snapshot = browser.Current!;
        var helper = new BrowserSourceLoad();
        var loadCount = 0;
        var load = helper.EnsureAsync(snapshot, async _ =>
        {
            loadCount++;
            await browser.DisposeAsync();
        });
        // Retirement cancels this load; the independent cleanup error must remain visible too.
        var original = await Assert.ThrowsAsync<AggregateException>(async () => await load);
        Assert.Contains(original.InnerExceptions, error => error is OperationCanceledException);
        Assert.Contains(original.InnerExceptions, error => error is IOException);
        Assert.Equal(1, filesystem.Attempts);

        await Assert.ThrowsAsync<IOException>(async () => await helper.DisposeAsync());
        Assert.False(helper.IsRetired);
        Assert.Equal(2, filesystem.Attempts);
        await helper.DisposeAsync();
        Assert.True(helper.IsRetired);
        Assert.Equal(3, filesystem.Attempts);
        Assert.Equal(1, filesystem.Successes);
        Assert.Equal(1, loadCount);
        Assert.Same(original, await Assert.ThrowsAsync<AggregateException>(async () => await load));
        await helper.DisposeAsync();
        Assert.Equal(3, filesystem.Attempts);
    }

    [Fact]
    public void SessionRetirement_ClosesAccessButPreservesMetadataAndTree()
    {
        var filesystem = new RetirementFilesystem { RemainingFailures = 1 };
        var source = Wrap(filesystem);
        var session = source.Session;
        var root = session.Root;
        Assert.Throws<IOException>(session.Dispose);
        Assert.Throws<ObjectDisposedException>(() => session.FileSystem);
        Assert.Equal("test", session.SourceLabel);
        Assert.Equal("test", session.SourcePath);
        Assert.Same(root, session.Root);
        Assert.Null(session.Profile);
        session.Dispose();
        session.Dispose();
        Assert.Equal(2, filesystem.Attempts);
    }

    [Fact]
    public void SessionRelease_ReentrantDisposalCannotReportSettlementOrRead()
    {
        var filesystem = new RetirementFilesystem();
        var session = Wrap(filesystem).Session;
        filesystem.OnRelease = () =>
        {
            Assert.Throws<InvalidOperationException>(session.Dispose);
            Assert.Throws<ObjectDisposedException>(() => session.FileSystem);
            Assert.Equal(0, filesystem.Successes);
        };
        session.Dispose();
        session.Dispose();
        Assert.Equal(1, filesystem.Attempts);
        Assert.Equal(1, filesystem.Successes);
    }

    [Fact]
    public async Task PrivateCleanupArrivingDuringMainReleaseRemainsOwnedWithoutRepeatingMainRelease()
    {
        var filesystem = new RetirementFilesystem();
        var privateMount = new RetirementFilesystem { RemainingFailures = 1 };
        Assert.Throws<IOException>(privateMount.Dispose);
        var source = Wrap(filesystem);
        filesystem.OnRelease = () => source.Session.RetainFailedPreviewCleanup(privateMount);

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await source.DisposeAsync());
        Assert.Equal(1, filesystem.Attempts);
        Assert.Equal(1, filesystem.Successes);
        Assert.Equal(1, privateMount.Attempts);
        Assert.Throws<ObjectDisposedException>(() => source.Session.FileSystem);

        await source.DisposeAsync();
        await source.DisposeAsync();
        Assert.Equal(2, privateMount.Attempts);
        Assert.Equal(1, privateMount.Successes);
        Assert.Equal(1, filesystem.Attempts);
    }

    [Fact]
    public async Task FailedPrivateCleanupRemainsReachableThroughTheBrowserSessionRetry()
    {
        var filesystem = new RetirementFilesystem();
        var privateMount = new RetirementFilesystem { RemainingFailures = 2 };
        Assert.Throws<IOException>(privateMount.Dispose);
        var source = Wrap(filesystem);
        source.Session.RetainFailedPreviewCleanup(privateMount);
        await using var browser = new BrowserSession();
        await browser.ReplaceAsync(source, TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<AggregateException>(async () => await browser.DisposeAsync());
        Assert.Null(browser.Current);
        Assert.Equal(2, privateMount.Attempts);
        Assert.Equal(0, filesystem.Attempts);

        await browser.DisposeAsync();
        await browser.DisposeAsync();
        Assert.Equal(3, privateMount.Attempts);
        Assert.Equal(1, privateMount.Successes);
        Assert.Equal(1, filesystem.Attempts);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SessionRelease_ConcurrentAttemptRejectsWithoutHoldingCallbackLock(bool failFirst)
    {
        var token = TestContext.Current.CancellationToken;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var filesystem = new RetirementFilesystem { RemainingFailures = failFirst ? 1 : 0 };
        var session = Wrap(filesystem).Session;
        filesystem.OnRelease = () =>
        {
            entered.TrySetResult();
            finish.Task.WaitAsync(TimeSpan.FromSeconds(10), token).GetAwaiter().GetResult();
        };
        var first = Task.Run(() => Record.Exception(session.Dispose), token);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
            var overlap = Task.Run(() => Record.Exception(session.Dispose), token);
            Assert.IsType<InvalidOperationException>(
                await overlap.WaitAsync(TimeSpan.FromSeconds(10), token));
            Assert.Equal(1, filesystem.Attempts);
            Assert.Throws<ObjectDisposedException>(() => session.FileSystem);
        }
        finally
        {
            finish.TrySetResult();
        }

        var error = await first.WaitAsync(TimeSpan.FromSeconds(10), token);
        if (failFirst)
        {
            Assert.IsType<IOException>(error);
        }
        else
        {
            Assert.Null(error);
        }
        session.Dispose();
        Assert.Equal(failFirst ? 2 : 1, filesystem.Attempts);
        Assert.Equal(1, filesystem.Successes);
    }

    private static BethesdaBrowseSource Wrap(RetirementFilesystem filesystem) =>
        new(new AssetBrowseSession(filesystem, "test", "test", AssetTreeBuilder.Build(filesystem, "test")));
}
