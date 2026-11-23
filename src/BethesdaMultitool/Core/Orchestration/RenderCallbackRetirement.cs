namespace BethesdaMultitool.Core.Orchestration;

/// <summary>Stops a UI-thread render callback before releasing the resources its current invocation borrows.</summary>
/// <remarks>
/// All entry points belong to the owning UI thread. Registered readbacks retain their native owners through
/// worker completion and release retries. The caller still drains other accepted captures and establishes GPU completion.
/// </remarks>
internal sealed class RenderCallbackRetirement
{
    private bool _callbackActive;
    private TaskCompletionSource? _callbackCompletion;
    private Task? _retirement;
    private readonly List<(Task Completion, IDisposable Owner)> _readbacks = [];

    /// <summary>Whether new callbacks and render-loop reattachment have been permanently disabled.</summary>
    internal bool IsStopping { get; private set; }

    /// <summary>Whether the resource owner has completed its cleanup successfully.</summary>
    internal bool IsRetired { get; private set; }

    /// <summary>Admits one callback, rejecting nested callbacks and callbacks arriving after shutdown.</summary>
    /// <returns>True when the caller must pair its invocation with <see cref="LeaveCallback" />.</returns>
    internal bool TryEnterCallback()
    {
        if (IsStopping || _callbackActive)
        {
            return false;
        }
        _callbackActive = true;
        return true;
    }

    /// <summary>Releases the current callback after its submission or failure recovery has finished.</summary>
    /// <exception cref="InvalidOperationException">No callback was admitted.</exception>
    internal void LeaveCallback()
    {
        if (!_callbackActive)
        {
            throw new InvalidOperationException("No render callback is active.");
        }
        _callbackActive = false;
        _callbackCompletion?.TrySetResult();
    }

    /// <summary>Stops admission and asynchronously waits for the current callback, without releasing its resources.</summary>
    /// <returns>The active callback's boundary, or an already completed task when no callback is active.</returns>
    internal Task StopAsync()
    {
        IsStopping = true;
        return _callbackActive
            ? (_callbackCompletion ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).Task
            : Task.CompletedTask;
    }

    /// <summary>Retains a readback's native owner before its worker starts; task failure alone never releases ownership.</summary>
    /// <param name="completion">Completion after the worker stops accessing its native references.</param>
    /// <param name="owner">The exact request whose disposal can retry any failed native releases.</param>
    /// <exception cref="InvalidOperationException">Rendering has stopped or this owner is already registered.</exception>
    internal void RetainReadback(Task completion, IDisposable owner)
    {
        ArgumentNullException.ThrowIfNull(completion);
        ArgumentNullException.ThrowIfNull(owner);
        if (IsStopping)
        {
            throw new InvalidOperationException("Readbacks cannot be armed after rendering stops.");
        }
        if (_readbacks.Any(item => ReferenceEquals(item.Owner, owner)))
        {
            throw new InvalidOperationException("The readback owner is already retained.");
        }
        _readbacks.Add((completion, owner));
    }

    /// <summary>Retains one cleanup attempt after the callback boundary; a failed attempt may be explicitly retried.</summary>
    /// <param name="releaseOwners">Cleanup that retains unfinished owners on failure and establishes native retirement.</param>
    /// <returns>The shared cleanup attempt, including its original failure if release did not finish.</returns>
    internal Task RetireAsync(Func<Task> releaseOwners)
    {
        ArgumentNullException.ThrowIfNull(releaseOwners);
        if (_retirement is not null && (!_retirement.IsCompleted || IsRetired))
        {
            return _retirement;
        }
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _retirement = completion.Task;
        _ = CompleteRetirementAsync(releaseOwners, completion);
        return completion.Task;
    }

    private async Task CompleteRetirementAsync(Func<Task> releaseOwners, TaskCompletionSource completion)
    {
        try
        {
            await StopAsync();
            await ReleaseReadbacksAsync();
            await releaseOwners();
            IsRetired = true;
            completion.SetResult();
        }
        catch (Exception exception)
        {
            completion.SetException(exception);
        }
    }

    /// <summary>Drains every registered worker and keeps only native releases that still require an explicit retry.</summary>
    private async Task ReleaseReadbacksAsync()
    {
        List<Exception> failures = [];
        for (var index = _readbacks.Count - 1; index >= 0; index--)
        {
            var readback = _readbacks[index];
            Exception? readbackFailure = null;
            try
            {
                await readback.Completion;
            }
            catch (Exception exception)
            {
                // The capture caller reports this outcome. It is not evidence that native release succeeded.
                readbackFailure = exception;
            }
            try
            {
                readback.Owner.Dispose();
                _readbacks.RemoveAt(index);
            }
            catch (Exception exception)
            {
                failures.Add(readbackFailure is null ? exception : new AggregateException(readbackFailure, exception));
            }
        }
        if (failures.Count > 0)
        {
            throw new AggregateException("Readback native owners remain retained.", failures);
        }
    }
}
