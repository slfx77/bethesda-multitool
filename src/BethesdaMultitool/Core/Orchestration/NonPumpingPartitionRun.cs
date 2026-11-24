using System.Diagnostics;

namespace BethesdaMultitool.Core.Orchestration;

/// <summary>
///     One <see cref="NonPumpingParallel.For" /> call: hands out partition indices from an interlocked
///     cursor, counts the partitions that finished, and joins them without pumping and without sleeping
///     on the system timer.
///     <para>
///         <b>Why a cursor.</b> The caller runs partition 0, then every pool worker and the caller claim
///         the next unclaimed partition. A partition the pool has not started by the time the caller is
///         free (the pool is often busy with mesh decodes) runs on the caller instead of being waited
///         for, so the join waits only for partitions a worker has already claimed. A worker the pool
///         starts after every partition was claimed returns without running anything, so it never
///         touches state the caller has merged and may be reusing.
///     </para>
///     <para>
///         <b>Why no sleep.</b> <see cref="NonPumpingWait" /> polls with a 1 ms non-alertable
///         <c>SleepEx</c>, and this process never raises the timer resolution, so each such sleep wakes
///         at the next tick of the 15.6 ms default timer: a join that missed its spin cost the per-frame
///         reference cull 4 to 16 ms on top of about 2 ms of work. This join spins
///         (<see cref="Thread.SpinWait" />) and yields (<see cref="Thread.Yield" />, which is
///         <c>SwitchToThread</c>: no wait handle, not alertable, never pumps) for up to
///         <see cref="YieldBound" />. Only a partition held off its core for longer than that falls
///         back to <see cref="NonPumpingWait" />. Raising the process timer resolution instead was
///         rejected: it changes every timer of the process and its power use.
///     </para>
///     <para>
///         <b>Visibility.</b> A partition counts itself finished with an interlocked increment after its
///         body returned or threw, and the join reads that count with acquire semantics, so every write a
///         partition made is visible to the caller once the join returns. Callers keep results in
///         per-partition state and merge them in index order, whichever thread ran which partition.
///     </para>
/// </summary>
internal sealed class NonPumpingPartitionRun
{
    /// <summary>How long the join spins and yields before it falls back to the 1 ms sleep of <see cref="NonPumpingWait" />.</summary>
    public static readonly TimeSpan YieldBound = TimeSpan.FromMilliseconds(50);

    // Spin iterations between two yields: a microsecond or less in all, so a finished partition is seen
    // almost at once, while a ready thread of this core (a partition among them) still gets the core.
    private const int SpinIterationsPerYield = 20;

    private readonly Action<int> _body;
    private readonly int _count;

    // One slot per partition, allocated up front so that recording a failure never allocates: nothing a
    // pool worker runs outside the body can throw, and nothing escapes to the thread pool.
    private readonly Exception?[] _failures;

    // Completed by the partition that finishes last; only the NonPumpingWait fallback of the join reads it.
    private readonly TaskCompletionSource _finishedSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly int _fromInclusive;

    // The last claimed offset. Offset 0 belongs to the caller (RunOnCaller), so claims start at 1.
    private int _cursor;
    private int _finished;

    /// <summary>Prepares a run of <paramref name="count" /> partitions starting at index <paramref name="fromInclusive" />.</summary>
    /// <param name="fromInclusive">The index passed to <paramref name="body" /> for partition 0.</param>
    /// <param name="count">The number of partitions, at least 1.</param>
    /// <param name="body">The work of one partition, given its index.</param>
    public NonPumpingPartitionRun(int fromInclusive, int count, Action<int> body)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        _fromInclusive = fromInclusive;
        _count = count;
        _body = body;
        _failures = new Exception?[count];
    }

    /// <summary>True once every partition has returned or thrown.</summary>
    public bool IsFinished => Volatile.Read(ref _finished) == _count;

    /// <summary>
    ///     Queues <paramref name="workers" /> pool workers, each of which runs unclaimed partitions until
    ///     none is left. The execution context flows to them as it did with <c>Task.Run</c>.
    /// </summary>
    /// <param name="workers">The number of workers to queue.</param>
    public void StartPoolWorkers(int workers)
    {
        for (var i = 0; i < workers; i++)
        {
            _ = ThreadPool.QueueUserWorkItem(static run => run.Drain(), this, preferLocal: false);
        }
    }

    /// <summary>
    ///     Runs partition 0 on the calling thread (as <c>Parallel</c> does, so its core is not idle), then
    ///     every partition no worker has claimed.
    /// </summary>
    public void RunOnCaller()
    {
        RunPartition(0);
        Drain();
    }

    /// <summary>Claims and runs partitions until every partition is claimed.</summary>
    public void Drain()
    {
        while (true)
        {
            var offset = Interlocked.Increment(ref _cursor);
            if (offset >= _count)
            {
                return;
            }

            RunPartition(offset);
        }
    }

    /// <summary>
    ///     Waits for the partitions other threads still run, then rethrows the failure of every partition
    ///     that threw, in partition order, as one <see cref="AggregateException" />.
    /// </summary>
    public void JoinAndThrow()
    {
        Join(YieldBound);

        List<Exception>? failures = null;
        foreach (var failure in _failures)
        {
            if (failure is not null)
            {
                (failures ??= []).Add(failure);
            }
        }

        if (failures is not null)
        {
            throw new AggregateException(failures);
        }
    }

    /// <summary>
    ///     Waits until every partition has finished: a pure spin first, then spins and yields for up to
    ///     <paramref name="yieldBound" />, then the 1 ms polls of <see cref="NonPumpingWait" />. It never
    ///     waits on a handle, so it never pumps.
    /// </summary>
    /// <param name="yieldBound">How long to spin and yield before falling back to <see cref="NonPumpingWait" />.</param>
    public void Join(TimeSpan yieldBound)
    {
        // Bounded pure spin: SpinOnce runs Thread.SpinWait only while its next spin would not yield or sleep.
        var spinner = new SpinWait();
        while (!IsFinished && !spinner.NextSpinWillYield)
        {
            spinner.SpinOnce();
        }

        var started = Stopwatch.GetTimestamp();
        while (!IsFinished && Stopwatch.GetElapsedTime(started) < yieldBound)
        {
            Thread.SpinWait(SpinIterationsPerYield);
            _ = Thread.Yield();
        }

        if (!IsFinished)
        {
            // A partition was held off its core for the whole bound: poll its completion without pumping.
            _ = NonPumpingWait.Wait(_finishedSignal.Task);
        }
    }

    private void RunPartition(int offset)
    {
        try
        {
            _body(_fromInclusive + offset);
        }
        catch (Exception ex)
        {
            // Kept per partition; JoinAndThrow rethrows after every partition finished.
            _failures[offset] = ex;
        }
        finally
        {
            // Release: the partition's writes (and its failure slot) happen before the count the join reads.
            if (Interlocked.Increment(ref _finished) == _count)
            {
                _ = _finishedSignal.TrySetResult();
            }
        }
    }
}
