using System.Collections.Concurrent;
using BethesdaMultitool.Core.Orchestration;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Orchestration;

/// <summary>A second try for work that failed, and the list of what failed twice.</summary>
public sealed class RetriedWorkTests
{
    [Fact]
    public async Task FailedItemsGetOneMoreTry_AndOnlyThoseThatFailTwiceAreReturned()
    {
        var attempts = new ConcurrentDictionary<int, int>();

        var failed = await RetriedWork.ForEachAsync("test", Enumerable.Range(0, 20).ToArray(),
            ConcurrencyPolicy.Fixed(4), (item, _) =>
            {
                var attempt = attempts.AddOrUpdate(item, 1, static (_, count) => count + 1);
                // 5 to 8 fail once, as when a computer is short of memory for a moment; 12 and 3 always fail.
                return Task.FromResult(item is not (3 or 12) && (item is < 5 or > 8 || attempt > 1));
            }, TestContext.Current.CancellationToken);

        Assert.Equal((int[])[3, 12], failed);
        Assert.All(attempts, static pair =>
            Assert.Equal(pair.Key is 3 or 12 or (>= 5 and <= 8) ? 2 : 1, pair.Value));
        Assert.Equal(20, attempts.Count);
    }

    [Fact]
    public async Task CancellationStopsTheSecondPass()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        int[] items = [1];
        var attempts = 0;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RetriedWork.ForEachAsync("test", items,
            ConcurrencyPolicy.Fixed(1), async (_, _) =>
            {
                attempts++;
                await cancellation.CancelAsync();
                return false;
            }, cancellation.Token));

        Assert.Equal(1, attempts);
    }
}
