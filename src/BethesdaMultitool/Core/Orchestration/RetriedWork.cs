namespace BethesdaMultitool.Core.Orchestration;

/// <summary>
///     Work that can fail for a reason outside the item. A conversion that starts a program per file fails for a whole
///     stretch of files when the computer is briefly short of memory or processor time.
/// </summary>
internal static class RetriedWork
{
    /// <summary>
    ///     Runs <paramref name="attempt" /> over the items in parallel, then once more, one at a time, over those that
    ///     failed.
    /// </summary>
    /// <param name="name">The operation's name for diagnostics.</param>
    /// <param name="items">The items.</param>
    /// <param name="policy">How many items the first pass runs at a time.</param>
    /// <param name="attempt">Does the work for an item and says whether it succeeded.</param>
    /// <param name="cancellationToken">Stops both passes.</param>
    /// <returns>The items that failed twice, in the order given.</returns>
    internal static async Task<IReadOnlyList<T>> ForEachAsync<T>(string name, IReadOnlyList<T> items,
        ConcurrencyPolicy policy, Func<T, CancellationToken, Task<bool>> attempt, CancellationToken cancellationToken)
    {
        var succeeded = new bool[items.Count];
        await ParallelWork.ForEachAsync(name, Enumerable.Range(0, items.Count), policy, async (index, workerToken) =>
            succeeded[index] = await attempt(items[index], workerToken).ConfigureAwait(false),
            cancellationToken: cancellationToken).ConfigureAwait(false);

        var failed = new List<T>();
        for (var index = 0; index < items.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!succeeded[index] && !await attempt(items[index], cancellationToken).ConfigureAwait(false))
            {
                failed.Add(items[index]);
            }
        }

        return failed;
    }
}
