namespace BethesdaMultitool.Core.Orchestration;

/// <summary>
///     Releases a resource only after every task that may still be inside it has finished.
///     <para>
///         A user that finished canceled or successfully has left the resource. A user that finished faulted may never
///         have left it (a failed drain), so the resource is then retained and the failure reported instead of disposing
///         something a worker may still read: the fail-closed rule of Shared's thumbnail and native retirement.
///     </para>
/// </summary>
internal static class DeferredDisposal
{
    /// <summary>Disposes <paramref name="resource" /> now when every user has finished, otherwise when the last one does.</summary>
    /// <param name="resource">The resource to release, or null for nothing.</param>
    /// <param name="retained">Told the first faulted user's failure when the resource is retained; may be null.</param>
    /// <param name="users">Tasks that may still use the resource; null entries are ignored.</param>
    /// <returns>
    ///     A completed task when the decision was made synchronously, where a failing Dispose throws to the caller as a
    ///     direct Dispose would; otherwise the continuation that makes it.
    /// </returns>
    internal static Task DisposeAfter(IDisposable? resource, Action<Exception>? retained, params Task?[] users)
    {
        ArgumentNullException.ThrowIfNull(users);
        if (resource is null)
        {
            return Task.CompletedTask;
        }

        var running = users.OfType<Task>().ToArray();
        if (running.All(static user => user.IsCompleted))
        {
            Release(resource, retained, running);
            return Task.CompletedTask;
        }

        return Task.WhenAll(running).ContinueWith(
            static (_, state) =>
            {
                var (owned, report, tasks) = ((IDisposable, Action<Exception>?, Task[]))state!;
                Release(owned, report, tasks);
            },
            (resource, retained, running),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    /// <summary>Disposes the resource unless a user faulted, in which case it is retained and the failure reported.</summary>
    /// <param name="resource">The resource.</param>
    /// <param name="retained">The failure sink, or null.</param>
    /// <param name="users">The finished users.</param>
    private static void Release(IDisposable resource, Action<Exception>? retained, Task[] users)
    {
        var faulted = Array.Find(users, static user => user.IsFaulted);
        if (faulted?.Exception is { } failure)
        {
            retained?.Invoke(failure.GetBaseException());
            return;
        }

        resource.Dispose();
    }
}
