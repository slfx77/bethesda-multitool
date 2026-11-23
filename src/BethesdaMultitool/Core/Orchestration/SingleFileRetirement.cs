namespace BethesdaMultitool.Core.Orchestration;

/// <summary>Retains one data pane's session until its producers and every dependent preview have retired.</summary>
/// <remarks>Called on the owning UI context. A failed explicit attempt retains its callbacks and retries only
/// unfinished stages; it never schedules retries or treats an attempted native release as successful retirement.</remarks>
internal sealed class SingleFileRetirement
{
    private readonly Func<Task> _drainProducers;
    private readonly Func<Task>[] _retireDependents;
    private readonly Action _retireSession;
    private readonly bool[] _retiredDependents;
    private bool _producersDrained;
    private Task? _attempt;

    internal SingleFileRetirement(Func<Task> drainProducers, IEnumerable<Func<Task>> retireDependents,
        Action retireSession)
    {
        ArgumentNullException.ThrowIfNull(drainProducers);
        ArgumentNullException.ThrowIfNull(retireDependents);
        ArgumentNullException.ThrowIfNull(retireSession);
        _drainProducers = drainProducers;
        _retireDependents = retireDependents.ToArray();
        if (_retireDependents.Any(static retire => retire is null))
            throw new ArgumentException("Dependent retirement callbacks cannot be null.", nameof(retireDependents));
        _retiredDependents = new bool[_retireDependents.Length];
        _retireSession = retireSession;
    }

    /// <summary>Final retirement has begun; the data pane must not admit new work.</summary>
    internal bool IsStopping { get; private set; }

    /// <summary>All producers, dependent previews and the original session were successfully retired.</summary>
    internal bool IsRetired { get; private set; }

    /// <summary>Preserves the first result of a legacy child whose later Dispose calls can merely return after failure.</summary>
    internal static Func<Task> RetainAttempt(Func<Task> retire)
    {
        ArgumentNullException.ThrowIfNull(retire);
        Task? attempt = null;
        return () =>
        {
            if (attempt is not null) return attempt;
            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            attempt = completion.Task;
            _ = CompleteAttemptAsync(completion);
            return attempt;
        };

        async Task CompleteAttemptAsync(TaskCompletionSource completion)
        {
            try { await retire(); completion.TrySetResult(); }
            catch (Exception failure) { completion.TrySetException(failure); }
        }
    }

    /// <summary>Shares an active attempt, retains success, or explicitly retries only unfinished retirement stages.</summary>
    internal Task RetireAsync()
    {
        if (_attempt is { IsCompleted: false } || IsRetired) return _attempt!;
        IsStopping = true;
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _attempt = completion.Task;
        _ = CompleteAsync(completion);
        return completion.Task;
    }

    private async Task CompleteAsync(TaskCompletionSource completion)
    {
        try
        {
            if (!_producersDrained)
            {
                await _drainProducers();
                _producersDrained = true;
            }
            List<Exception>? failures = null;
            for (var index = 0; index < _retireDependents.Length; index++)
            {
                if (_retiredDependents[index]) continue;
                try
                {
                    await _retireDependents[index]();
                    _retiredDependents[index] = true;
                }
                catch (Exception failure) { (failures ??= []).Add(failure); }
            }
            if (failures is { Count: > 0 })
                throw new AggregateException("Data pane dependent retirement is incomplete; its session remains retained.", failures);
            _retireSession();
            IsRetired = true;
            completion.TrySetResult();
        }
        catch (Exception failure) { completion.TrySetException(failure); }
    }
}
