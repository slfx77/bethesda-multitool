using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds;

/// <summary>The real lazy adapter wrapper retains the same original after a failed release.</summary>
public sealed class ClassicWorldSourceRetirementTests
{
    [Fact]
    public async Task FailedOriginalRemainsReachable_ConcurrentRetrySharesAttempt_AdmissionStaysClosed()
    {
        var original = new OriginalSource();
        var opens = 0;
        var adapter = new ClassicWorldAdapter(BethesdaGame.Arena, (_, _) =>
        {
            opens++;
            return original;
        }, static _ => null);
        await using var source = new ClassicWorldSource(GameProfiles.For(BethesdaGame.Arena), adapter, "original", 1);
        await source.LoadCatalogAsync(TestContext.Current.CancellationToken);
        var failure = await Assert.ThrowsAsync<IOException>(async () => await source.DisposeAsync());
        Assert.Same(original.Failure, failure);
        Assert.Equal(1, original.Attempts);
        var retryValue = source.DisposeAsync();
        var retry = retryValue.AsTask();
        var concurrentValue = source.DisposeAsync();
        var concurrent = concurrentValue.AsTask();
        try
        {
            Assert.Same(retry, concurrent);
            await original.RetryEntered.Task.WaitAsync(TestContext.Current.CancellationToken);
            Assert.False(retry.IsCompleted);
            await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
                await source.LoadCatalogAsync(TestContext.Current.CancellationToken));
            Assert.Equal(1, opens);
        }
        finally { original.ReleaseRetry.TrySetResult(); }
        await retry.WaitAsync(TestContext.Current.CancellationToken);
        await source.DisposeAsync();
        Assert.Equal(2, original.Attempts);
        Assert.Equal(1, opens);
    }

    private sealed class OriginalSource : IClassicWorldDocumentSource
    {
        public IOException Failure { get; } = new("original adapter release");
        public TaskCompletionSource RetryEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ReleaseRetry { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Attempts { get; private set; }
        public long CurrentGeneration => 1;
        public ValueTask<WorldCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(new WorldCatalog(1, [], []));
        public ValueTask<WorldMapPresentation?> LoadMapAsync(WorldEntry entry, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<WorldMapPresentation?>(null);
        public ValueTask<WorldScenePresentation?> LoadSceneAsync(WorldEntry entry, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<WorldScenePresentation?>(null);
        public async ValueTask DisposeAsync()
        {
            Attempts++;
            if (Attempts == 1)
            {
                await ValueTask.FromException(Failure);
                return;
            }
            RetryEntered.TrySetResult();
            await ReleaseRetry.Task;
        }
    }
}
