using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Orchestration;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Orchestration;

[Collection("Logger")]
public sealed class DedicatedWorkerThreadTests : IDisposable
{
    public void Dispose()
    {
        Logger.Instance.Reset();
    }

    [Fact]
    public void Work_runs_on_the_dedicated_thread_not_the_caller()
    {
        using var worker = new DedicatedWorkerThread("TestWorker");
        using var done = new ManualResetEventSlim(false);
        var workerThreadId = -1;

        Assert.True(worker.TryEnqueue(() =>
        {
            workerThreadId = Environment.CurrentManagedThreadId;
            done.Set();
        }));

        Assert.True(done.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        Assert.NotEqual(Environment.CurrentManagedThreadId, workerThreadId);
    }

    [Fact]
    public void Processes_enqueued_work_in_order()
    {
        using var worker = new DedicatedWorkerThread("TestWorker");
        var results = new List<int>();
        var done = new CountdownEvent(3);

        for (var i = 0; i < 3; i++)
        {
            var value = i;
            Assert.True(worker.TryEnqueue(() =>
            {
                lock (results)
                {
                    results.Add(value);
                }

                done.Signal();
            }));
        }

        Assert.True(done.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        // The final callback signals before Run's finally block increments ProcessedCount. Join the
        // draining worker so this assertion observes completed work rather than racing that finally.
        worker.Stop();
        Assert.Equal([0, 1, 2], results);
        Assert.Equal(3, worker.ProcessedCount);
    }

    [Fact]
    public void TryEnqueue_returns_false_when_full_without_blocking()
    {
        using var blockFirstItem = new ManualResetEventSlim(false);
        using var worker = new DedicatedWorkerThread("TestWorker", 1);

        // First item occupies the worker; second fills the queue; third must be refused.
        Assert.True(worker.TryEnqueue(blockFirstItem.Wait));
        SpinWait.SpinUntil(() => worker.PendingCount == 0, TimeSpan.FromSeconds(5));
        Assert.True(worker.TryEnqueue(static () => { }));
        Assert.False(worker.TryEnqueue(static () => { }));

        blockFirstItem.Set();
    }

    [Fact]
    public void Stop_drains_the_queue_and_rejects_new_work()
    {
        var worker = new DedicatedWorkerThread("TestWorker");
        var processed = 0;
        for (var i = 0; i < 10; i++)
        {
            worker.TryEnqueue(() => Interlocked.Increment(ref processed));
        }

        worker.Stop();
        worker.Stop(); // idempotent

        Assert.Equal(10, processed);
        Assert.False(worker.TryEnqueue(static () => { }));
        worker.Dispose();
    }

    [Fact]
    public void A_failing_item_never_kills_the_worker_and_is_surfaced_in_stats()
    {
        using var output = new StringWriter();
        Logger.SetOutput(output);
        using var worker = new DedicatedWorkerThread("TestWorker");
        using var done = new ManualResetEventSlim(false);

        Assert.True(worker.TryEnqueue(static () => throw new InvalidOperationException("upload failed")));
        Assert.True(worker.TryEnqueue(done.Set));

        Assert.True(done.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        // The callback signals before the worker's finally increments its completed-item count.
        worker.Stop();
        Assert.Equal(2, worker.ProcessedCount);
        Assert.Equal(1, worker.Failures);
        Assert.Contains("upload failed", worker.LastError);

        var stats = worker.GetStats();
        Assert.Equal(1, stats.Failures);
        Assert.Contains("upload failed", stats.LastError);
    }

    /// <summary>Interrupting one stopping caller does not let a retry release a queue whose worker is still executing.</summary>
    [Fact]
    public void Interrupted_stop_retry_waits_for_the_active_worker()
    {
        using var entered = new ManualResetEventSlim(false);
        using var release = new ManualResetEventSlim(false);
        using var retryReturned = new ManualResetEventSlim(false);
        using var worker = new DedicatedWorkerThread("InterruptedStopWorker");
        Exception? firstFailure = null;
        Exception? retryFailure = null;
        var first = new Thread(() =>
        {
            try { worker.Stop(); }
            catch (Exception exception) { firstFailure = exception; }
        });
        var retry = new Thread(() =>
        {
            try { worker.Stop(); }
            catch (Exception exception) { retryFailure = exception; }
            finally { retryReturned.Set(); }
        });

        Assert.True(worker.TryEnqueue(() => { entered.Set(); release.Wait(); }));
        try
        {
            Assert.True(entered.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
            first.Start();
            Assert.True(SpinWait.SpinUntil(
                () => (first.ThreadState & ThreadState.WaitSleepJoin) != 0, TimeSpan.FromSeconds(5)));
            first.Interrupt();
            Assert.True(first.Join(TimeSpan.FromSeconds(5)));
            Assert.IsType<ThreadInterruptedException>(firstFailure);

            retry.Start();
            Assert.True(SpinWait.SpinUntil(
                () => retryReturned.IsSet || (retry.ThreadState & ThreadState.WaitSleepJoin) != 0,
                TimeSpan.FromSeconds(5)));
            Assert.False(retryReturned.IsSet);
            Assert.False(worker.TryEnqueue(static () => { }));
            release.Set();
            Assert.True(retry.Join(TimeSpan.FromSeconds(5)));
            Assert.Null(retryFailure);
            Assert.Equal(1, worker.ProcessedCount);
        }
        finally
        {
            release.Set();
            if ((first.ThreadState & ThreadState.Unstarted) == 0) { first.Join(); }
            if ((retry.ThreadState & ThreadState.Unstarted) == 0) { retry.Join(); }
        }
    }

    /// <summary>A callback cannot claim synchronous drainage of its own thread; rejection leaves subsequent work admissible.</summary>
    [Fact]
    public void Stop_from_the_worker_is_rejected_without_self_joining()
    {
        using var returned = new ManualResetEventSlim(false);
        using var worker = new DedicatedWorkerThread("SelfStopWorker");
        Exception? failure = null;
        Thread? workerThread = null;
        var subsequent = false;
        Assert.True(worker.TryEnqueue(() =>
        {
            workerThread = Thread.CurrentThread;
            try { worker.Stop(); }
            catch (Exception exception) { failure = exception; }
            finally { returned.Set(); }
        }));
        try
        {
            Assert.True(returned.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
            Assert.IsType<InvalidOperationException>(failure);
            Assert.True(worker.TryEnqueue(() => subsequent = true));
            worker.Stop();
            Assert.True(subsequent);
            Assert.Equal(2, worker.ProcessedCount);
        }
        finally
        {
            // A regression to self-Join must fail this test without stranding its worker thread.
            if (!returned.IsSet) { workerThread?.Interrupt(); }
            worker.Stop();
            workerThread?.Join();
        }
    }
}
