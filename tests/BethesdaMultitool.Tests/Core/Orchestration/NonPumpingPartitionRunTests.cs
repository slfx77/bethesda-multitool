using System.Text.RegularExpressions;
using BethesdaMultitool.Core.Orchestration;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Orchestration;

/// <summary>
///     The claim cursor and the join behind <see cref="NonPumpingParallel.For" />, driven by hand: a
///     dedicated thread stands in for a pool worker, and leaving it out stands in for a pool that
///     started nothing, so both cases are set up exactly instead of hoped for under load.
/// </summary>
public sealed class NonPumpingPartitionRunTests
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(30);

    // The patterns of UiThreadPumpingWaitGuardTests: managed blocking waits (COM pumping waits on the
    // STA UI thread) and the synchronous Parallel loops that hide one.
    private static readonly Regex PumpingWait = new(
        @"(?<!NonPumpingWait)\.\s*(Wait|WaitAll|WaitAny|WaitOne)\s*\(" +
        @"|GetAwaiter\s*\(\s*\)\s*\.\s*GetResult\s*\(" +
        @"|\.\s*Join\s*\(\s*\)" +
        @"|\.\s*Result\b",
        RegexOptions.Compiled);

    private static readonly Regex BlockingParallelLoop = new(
        @"(?<!NonPumping)Parallel\s*\.\s*(For|ForEach|Invoke)\s*(<[^>]*>\s*)?\(",
        RegexOptions.Compiled);

    // What the join must not do either: sleep on the system timer (other than through the bounded
    // NonPumpingWait fallback) or block on a wait object.
    private static readonly Regex TimerSleepOrWaitObject = new(
        @"\bThread\s*\.\s*Sleep\s*\(|\bSleepEx\b|\bSpinUntil\s*\(|\bTask\s*\.\s*Delay\s*\(" +
        @"|\bManualResetEvent|\bAutoResetEvent\b|\bSemaphoreSlim\b|\bCountdownEvent\b|\bWaitHandle\b" +
        @"|\bMonitor\s*\.",
        RegexOptions.Compiled);

    [Fact]
    public void The_caller_runs_every_partition_when_no_worker_starts()
    {
        // The case D12 exists for: the pool is busy and starts no worker in time. Before, the caller ran
        // partition 0 and then waited for the pool; now it runs every partition and has nothing to wait for.
        var callerThread = Environment.CurrentManagedThreadId;
        var runs = new int[6];
        var threads = new int[6];
        var run = new NonPumpingPartitionRun(10, runs.Length, index =>
        {
            Interlocked.Increment(ref runs[index - 10]);
            threads[index - 10] = Environment.CurrentManagedThreadId;
        });

        run.RunOnCaller();

        Assert.True(run.IsFinished);
        run.JoinAndThrow();
        Assert.All(runs, count => Assert.Equal(1, count));
        Assert.All(threads, thread => Assert.Equal(callerThread, thread));
    }

    [Fact]
    public void A_worker_that_starts_first_leaves_partition_zero_to_the_caller()
    {
        var callerThread = Environment.CurrentManagedThreadId;
        var threads = new int[2];
        var run = new NonPumpingPartitionRun(0, threads.Length, index => threads[index] = Environment.CurrentManagedThreadId);

        var worker = StartWorker(run, go: null);
        Assert.True(worker.Join(TestTimeout));
        run.RunOnCaller();
        run.JoinAndThrow();

        Assert.Equal(callerThread, threads[0]);
        Assert.Equal(worker.ManagedThreadId, threads[1]);
    }

    [Fact]
    public void A_worker_that_starts_after_every_partition_was_claimed_runs_nothing()
    {
        // A worker the pool starts late, after the call returned, must not run a partition against state
        // the caller has already merged and may be reusing for its next call.
        var runs = 0;
        var run = new NonPumpingPartitionRun(0, 4, _ => Interlocked.Increment(ref runs));
        run.RunOnCaller();
        run.JoinAndThrow();

        var late = StartWorker(run, go: null);
        Assert.True(late.Join(TestTimeout));
        run.Drain();

        Assert.Equal(4, runs);
    }

    [Fact]
    public void Workers_and_the_caller_together_run_every_partition_exactly_once()
    {
        for (var round = 0; round < 20; round++)
        {
            var runs = new int[64];
            var run = new NonPumpingPartitionRun(0, runs.Length, index => Interlocked.Increment(ref runs[index]));
            using var go = new ManualResetEventSlim(false);
            var workers = new Thread[4];
            for (var i = 0; i < workers.Length; i++)
            {
                workers[i] = StartWorker(run, go);
            }

            go.Set();
            run.RunOnCaller();
            run.JoinAndThrow();
            foreach (var worker in workers)
            {
                Assert.True(worker.Join(TestTimeout));
            }

            Assert.All(runs, count => Assert.Equal(1, count));
        }
    }

    [Theory]
    [InlineData(0)] // straight to the NonPumpingWait fallback
    [InlineData(50)] // For's own bound: the spin-and-yield phase
    public void The_join_waits_for_a_partition_a_worker_still_runs(int yieldBoundMilliseconds)
    {
        var cancellation = TestContext.Current.CancellationToken;
        var callerThread = Environment.CurrentManagedThreadId;
        var threads = new int[3];
        var finished = new int[3];
        using var claimed = new ManualResetEventSlim(false);
        using var release = new ManualResetEventSlim(false);
        var run = new NonPumpingPartitionRun(0, threads.Length, index =>
        {
            threads[index] = Environment.CurrentManagedThreadId;
            if (index == 1)
            {
                claimed.Set();
                _ = release.Wait(TestTimeout, cancellation);
            }

            Interlocked.Increment(ref finished[index]);
        });

        // Partition 0 is the caller's, so the worker's first claim is partition 1, which it holds.
        var worker = StartWorker(run, go: null);
        try
        {
            Assert.True(claimed.Wait(TestTimeout, cancellation));
            run.RunOnCaller();
            Assert.False(run.IsFinished);

            // Released from a timer once the join below is under way; a join that returned early would see
            // partition 1 unfinished.
            using (new Timer(static state => ((ManualResetEventSlim)state!).Set(), release, 30, Timeout.Infinite))
            {
                run.Join(TimeSpan.FromMilliseconds(yieldBoundMilliseconds));
            }

            Assert.True(run.IsFinished);
        }
        finally
        {
            release.Set();
            _ = worker.Join(TestTimeout);
        }

        Assert.All(finished, count => Assert.Equal(1, count));
        Assert.Equal(callerThread, threads[0]);
        Assert.Equal(worker.ManagedThreadId, threads[1]);
        Assert.Equal(callerThread, threads[2]);
    }

    [Fact]
    public void Failures_are_rethrown_in_partition_order_after_every_partition_finished()
    {
        var finished = new int[6];
        var run = new NonPumpingPartitionRun(0, finished.Length, index =>
        {
            Interlocked.Increment(ref finished[index]);
            if (index is 0 or 4 or 5)
            {
                throw new InvalidOperationException($"partition {index}");
            }
        });

        var worker = StartWorker(run, go: null);
        run.RunOnCaller();
        var ex = Assert.Throws<AggregateException>(() => run.JoinAndThrow());
        Assert.True(worker.Join(TestTimeout));

        Assert.All(finished, count => Assert.Equal(1, count));
        Assert.Equal(["partition 0", "partition 4", "partition 5"], ex.InnerExceptions.Select(static e => e.Message));
    }

    [Fact]
    public void A_run_needs_a_body_and_at_least_one_partition()
    {
        Assert.Throws<ArgumentNullException>(() => new NonPumpingPartitionRun(0, 2, null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => new NonPumpingPartitionRun(0, 0, static _ => { }));
    }

    [Fact]
    public void The_join_never_enters_a_pumping_wait_or_a_timer_sleep()
    {
        // The same scan as UiThreadPumpingWaitGuardTests, over the two files behind NonPumpingParallel.For
        // (Core/Orchestration is outside the guard's UI-thread roots). NonPumpingParallel.cs keeps its
        // guard exemption as "the non-pumping primitive"; this pins that the claim holds.
        string[] files = ["NonPumpingParallel.cs", "NonPumpingPartitionRun.cs"];
        var offenders = new List<string>();
        foreach (var file in files)
        {
            var lines = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "Orchestration", file).Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                var code = lines[i].Trim();
                if (code.StartsWith("//", StringComparison.Ordinal) || code.StartsWith('*'))
                {
                    continue;
                }

                if (PumpingWait.IsMatch(code) || BlockingParallelLoop.IsMatch(code) || TimerSleepOrWaitObject.IsMatch(code))
                {
                    offenders.Add($"{file}:{i + 1}: {code}");
                }
            }
        }

        Assert.True(offenders.Count == 0,
            "A pumping wait or a timer sleep in the non-pumping join:\n  " + string.Join("\n  ", offenders));

        var run = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "Orchestration", "NonPumpingPartitionRun.cs");
        Assert.Contains("Thread.SpinWait(SpinIterationsPerYield);", run, StringComparison.Ordinal);
        Assert.Contains("_ = Thread.Yield();", run, StringComparison.Ordinal);
        Assert.Contains("_ = NonPumpingWait.Wait(_finishedSignal.Task);", run, StringComparison.Ordinal);
    }

    /// <summary>A dedicated thread standing in for one pool worker; <paramref name="go" /> holds it at the start line.</summary>
    private static Thread StartWorker(NonPumpingPartitionRun run, ManualResetEventSlim? go)
    {
        var thread = new Thread(() =>
        {
            // No cancellation token here: a cancellation exception would escape this thread and end the
            // test process; the timeout alone bounds the wait.
            if (go is not null)
            {
                _ = go.Wait(TestTimeout);
            }

            run.Drain();
        })
        {
            IsBackground = true
        };
        thread.Start();
        return thread;
    }
}
