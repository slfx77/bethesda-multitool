using System.Collections.Concurrent;
using BethesdaMultitool.Core.Diagnostics;

namespace BethesdaMultitool.Core.Orchestration;

/// <summary>
///     A bounded, de-duplicating background resolution queue. Keys are enqueued on the owner thread,
///     resolved on background tasks (never more than <c>maxConcurrent</c> in flight), and their
///     results drained back on the owner thread. The standard primitive for pushing expensive
///     resolution (archive read + decode) off a latency-critical thread while keeping consumption of
///     the results on it.
///     <para>
///         The task scheduler is injectable (defaults to <c>Task.Run</c>) so tests can drive
///         resolution deterministically.
///     </para>
///     <para>
///         <b>Threading:</b> <see cref="Enqueue" />, <see cref="Pump" />,
///         <see cref="TryDequeueCompleted" /> and <see cref="WaitForDrain()" /> are single-thread
///         (owner-thread) calls. Only the background resolution tasks run elsewhere, and they touch
///         only the thread-safe pending and completion queues, the in-flight list under its lock and
///         the interlocked counters.
///     </para>
///     <para>
///         <b>Chaining</b> (opt-in): a resolution that finishes starts the next pending key itself, so the
///         queue keeps <c>maxConcurrent</c> resolutions running between two owner calls. Without it a key waits
///         for the next <see cref="Pump" />, and an owner that pumps a few times a second (the 2D map's overlay
///         passes) resolved about four textures a pass: 1,923 waiting textures took two and a half minutes
///         (owner report of December 19). Chaining stops while <see cref="WaitForDrain()" /> runs, so a drain
///         ends and nothing starts during it.
///     </para>
/// </summary>
internal sealed class BoundedResolveQueue<TKey, TResult> : ITrackableResource, IDisposable
    where TKey : notnull
    where TResult : class
{
    private readonly ConcurrentQueue<Completion> _completed = new();
    private readonly List<Task> _inFlight = [];
    private readonly Lock _inFlightLock = new();
    private readonly HashSet<TKey> _known;
    private readonly int _maxConcurrent;
    private readonly ConcurrentQueue<TKey> _pending = new();
    private readonly bool _chainOnCompletion;
    private readonly Func<TKey, TResult?> _resolve;
    private readonly Func<Func<TResult?>, Task<TResult?>> _scheduler;
    // A resolution that is already done when its continuation is registered runs that continuation inline, so a run of
    // such resolutions would chain on one stack; past this depth the slot is given back to the next Pump instead.
    private const int MaxInlineChainDepth = 32;

    [ThreadStatic] private static int t_inlineChainDepth;

    private int _active;
    private int _drainHold;
    private long _processed;
    private ResourceRegistration? _registration;

    /// <summary>Creates a queue that runs at most <paramref name="maxConcurrent" /> resolutions concurrently.</summary>
    /// <param name="name">Stable name for diagnostics.</param>
    /// <param name="maxConcurrent">Hard ceiling on background tasks running at once.</param>
    /// <param name="resolve">The (potentially expensive) resolution run on a background thread.</param>
    /// <param name="keyComparer">Key comparer (e.g. OrdinalIgnoreCase for path keys).</param>
    /// <param name="scheduler">
    ///     Schedules the resolution work. Defaults to <c>Task.Run</c>; tests pass a deferred
    ///     scheduler so concurrency and ordering are observable deterministically.
    /// </param>
    /// <param name="chainOnCompletion">
    ///     A finished resolution starts the next pending key without waiting for <see cref="Pump" />.
    /// </param>
    public BoundedResolveQueue(
        string name,
        int maxConcurrent,
        Func<TKey, TResult?> resolve,
        IEqualityComparer<TKey>? keyComparer = null,
        Func<Func<TResult?>, Task<TResult?>>? scheduler = null,
        bool chainOnCompletion = false)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxConcurrent, 1);
        ResourceName = name;
        _maxConcurrent = maxConcurrent;
        _resolve = resolve ?? throw new ArgumentNullException(nameof(resolve));
        _scheduler = scheduler ?? (static work => Task.Run(work));
        _known = keyComparer is null ? [] : new HashSet<TKey>(keyComparer);
        _chainOnCompletion = chainOnCompletion;
    }

    /// <summary>Background tasks currently running.</summary>
    public int ActiveCount => Volatile.Read(ref _active);

    /// <summary>Keys enqueued but not yet started.</summary>
    public int QueuedCount => _pending.Count;

    /// <summary>A <see cref="WaitForDrain()" /> is running, so no resolution chains.</summary>
    internal bool IsDraining => Volatile.Read(ref _drainHold) != 0;

    public void Dispose()
    {
        _registration?.Dispose();
    }

    public string ResourceName { get; }

    public ResourceCategory Category => ResourceCategory.Queue;

    public ResourceStats GetStats()
    {
        return new ResourceStats
        {
            QueueDepth = _pending.Count,
            InFlight = Volatile.Read(ref _active),
            Processed = Interlocked.Read(ref _processed)
        };
    }

    /// <summary>
    ///     Registers the queue with <paramref name="registry" /> (unregistered again on
    ///     <see cref="Dispose" />). Returns the queue for fluent construction.
    /// </summary>
    public BoundedResolveQueue<TKey, TResult> RegisterWith(ResourceRegistry registry, string? instanceTag = null)
    {
        _registration?.Dispose();
        _registration = registry.Register(this, instanceTag);
        return this;
    }

    /// <summary>
    ///     Queues <paramref name="key" /> for background resolution unless it is already queued or in
    ///     flight. Returns true when newly enqueued.
    /// </summary>
    public bool Enqueue(TKey key)
    {
        if (!_known.Add(key))
        {
            return false;
        }

        _pending.Enqueue(key);
        return true;
    }

    /// <summary>Starts background resolution tasks up to the concurrency cap.</summary>
    public void Pump()
    {
        PruneInFlight();
        // Only this owner call raises the active count, so it never passes the cap; a chained start takes over
        // the finishing resolution's slot.
        while (Volatile.Read(ref _active) < _maxConcurrent && _pending.TryDequeue(out var key))
        {
            Interlocked.Increment(ref _active);
            Start(key);
        }
    }

    private void Start(TKey key)
    {
        var task = _scheduler(() => _resolve(key)).ContinueWith(
            t =>
            {
                TResult? result = null;
                if (t.IsCompletedSuccessfully)
                {
                    result = t.Result;
                }
                else
                {
                    // Observe a faulted/canceled antecedent so it never surfaces as an
                    // UnobservedTaskException; the key simply resolves to "no payload".
                    _ = t.Exception;
                }

                _completed.Enqueue(new Completion(key, result));
                Interlocked.Increment(ref _processed);
                if (_chainOnCompletion
                    && t_inlineChainDepth < MaxInlineChainDepth
                    && Volatile.Read(ref _drainHold) == 0
                    && _pending.TryDequeue(out var next))
                {
                    // This slot stays taken: the active count is unchanged. The new task is listed before this
                    // continuation ends, so a drain that waits for this one sees it.
                    t_inlineChainDepth++;
                    try
                    {
                        Start(next);
                        return;
                    }
                    catch (Exception ex)
                    {
                        // A continuation never faults (WaitForDrain relies on it): the key resolves to "no payload".
                        Logger.Instance.Warn("{0}: starting a chained resolution failed: {1}", ResourceName, ex.Message);
                        _completed.Enqueue(new Completion(next, null));
                    }
                    finally
                    {
                        t_inlineChainDepth--;
                    }
                }

                Interlocked.Decrement(ref _active);
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);

        lock (_inFlightLock)
        {
            _inFlight.Add(task);
        }
    }

    /// <summary>
    ///     Dequeues one completed resolution. The key is dropped from the de-dup set so a later
    ///     re-enqueue (e.g. a deliberate retry) is permitted.
    /// </summary>
    public bool TryDequeueCompleted(out TKey key, out TResult? result)
    {
        if (_completed.TryDequeue(out var completion))
        {
            key = completion.Key;
            result = completion.Result;
            _known.Remove(key);
            return true;
        }

        key = default!;
        result = null;
        return false;
    }

    /// <summary>
    ///     Blocks until every in-flight resolution task has finished. Call before disposing whatever
    ///     the resolution delegate reads from, so a background task can never touch a freed resource.
    /// </summary>
    public void WaitForDrain()
    {
        Interlocked.Increment(ref _drainHold);
        try
        {
            while (true)
            {
                var pending = SnapshotInFlight();
                if (pending.Length == 0)
                {
                    return;
                }

                // Non-pumping: drains can run on the UI thread during cache/pipeline teardown, where
                // Task.WaitAll's STA pumping wait can re-enter XAML and fail-fast (see NonPumpingWait).
                // The in-flight continuations never fault (they observe their antecedents' exceptions),
                // so WaitAll's throw-on-fault behavior is not needed here. A resolution chained before the
                // hold was seen is listed by then, so the next turn of the loop waits for it.
                NonPumpingWait.WaitAll(pending);
                PruneInFlight();
            }
        }
        finally
        {
            Interlocked.Decrement(ref _drainHold);
        }
    }

    /// <summary>
    ///     Blocks until every in-flight resolution task has finished (or <paramref name="timeout" />
    ///     elapses). Returns false on timeout.
    /// </summary>
    public bool WaitForDrain(TimeSpan timeout)
    {
        if (timeout == Timeout.InfiniteTimeSpan)
        {
            WaitForDrain();
            return true;
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(timeout, TimeSpan.Zero);
        if (timeout > TimeSpan.FromDays(1)) timeout = TimeSpan.FromDays(1);
        Interlocked.Increment(ref _drainHold);
        try
        {
            var deadline = System.Diagnostics.Stopwatch.GetTimestamp() +
                           (long)(timeout.TotalSeconds * System.Diagnostics.Stopwatch.Frequency);
            while (true)
            {
                var pending = SnapshotInFlight();
                if (pending.Length == 0)
                {
                    return true;
                }

                var left = System.Diagnostics.Stopwatch.GetElapsedTime(System.Diagnostics.Stopwatch.GetTimestamp(),
                    deadline);
                if (left <= TimeSpan.Zero || !NonPumpingWait.WaitAll(pending, left))
                {
                    return false;
                }

                PruneInFlight();
            }
        }
        finally
        {
            Interlocked.Decrement(ref _drainHold);
        }
    }

    private Task[] SnapshotInFlight()
    {
        lock (_inFlightLock)
        {
            return _inFlight.Where(static t => !t.IsCompleted).ToArray();
        }
    }

    private void PruneInFlight()
    {
        lock (_inFlightLock)
        {
            _inFlight.RemoveAll(static t => t.IsCompleted);
        }
    }

    private readonly record struct Completion(TKey Key, TResult? Result);
}
