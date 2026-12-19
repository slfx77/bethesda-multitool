using BethesdaMultitool.Core.Orchestration;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Orchestration;

public sealed class BoundedResolveQueueTests
{
    [Fact]
    public void Default_scheduler_resolves_on_the_real_task_pool()
    {
        var queue = new BoundedResolveQueue<string, string>(
            "TestQueue", 2, static key => key + "!");

        Assert.True(queue.Enqueue("K"));
        queue.Pump();

        // This one genuinely uses the real pool, so it waits on the queue's in-flight task
        // handle instead of spinning on a probe: WaitForDrain returning means the completion
        // continuation has already run, and its result is asserted so a timeout reports as one.
        string? key = null;
        string? result = null;
        Assert.True(queue.WaitForDrain(TimeSpan.FromSeconds(30)));
        Assert.True(queue.TryDequeueCompleted(out key, out result));
        Assert.Equal("K", key);
        Assert.Equal("K!", result);
    }

    [Fact]
    public void Enqueue_dedupes_until_the_completion_is_dequeued()
    {
        var scheduler = new DeferredScheduler<string>();
        var queue = new BoundedResolveQueue<string, string>(
            "TestQueue", 4, static key => key + "!",
            StringComparer.OrdinalIgnoreCase, scheduler.Schedule);

        Assert.True(queue.Enqueue("K"));
        Assert.False(queue.Enqueue("k")); // de-duped via comparer
        Assert.Equal(1, queue.QueuedCount);

        queue.Pump();
        scheduler.ReleaseOne();
        Assert.True(queue.WaitForDrain(TimeSpan.FromSeconds(30)));
        Assert.True(queue.TryDequeueCompletedProbe());

        Assert.True(queue.Enqueue("K")); // allowed again after dequeue
    }

    [Fact]
    public void Pump_starts_at_most_max_concurrent_resolutions()
    {
        var scheduler = new DeferredScheduler<string>();
        var queue = new BoundedResolveQueue<string, string>(
            "TestQueue", 2, static key => key, scheduler: scheduler.Schedule);

        for (var i = 0; i < 5; i++)
        {
            queue.Enqueue($"k{i}");
        }

        queue.Pump();
        Assert.Equal(2, queue.ActiveCount);
        Assert.Equal(3, queue.QueuedCount);

        // Not a full drain: one of the two in-flight resolutions stays deferred, so this
        // relies on the released one's continuation having run inline inside ReleaseOne.
        scheduler.ReleaseOne();
        Assert.Equal(1, queue.ActiveCount);
        queue.Pump();
        Assert.Equal(2, queue.ActiveCount);
    }

    [Fact]
    public void Faulted_resolution_yields_a_null_result_completion()
    {
        var scheduler = new DeferredScheduler<string>();
        var queue = new BoundedResolveQueue<string, string>(
            "TestQueue", 1,
            static _ => throw new InvalidOperationException("decode failed"),
            scheduler: scheduler.Schedule);

        queue.Enqueue("k");
        queue.Pump();
        scheduler.ReleaseOne();

        string key = "";
        var result = "sentinel";
        Assert.True(queue.WaitForDrain(TimeSpan.FromSeconds(30)));
        Assert.True(queue.TryDequeueCompleted(out key, out result));
        Assert.Equal("k", key);
        Assert.Null(result);
    }

    [Fact]
    public void WaitForDrain_blocks_until_in_flight_resolutions_finish()
    {
        using var gate = new ManualResetEventSlim(false);
        var queue = new BoundedResolveQueue<string, string>(
            "TestQueue", 1, key =>
            {
                gate.Wait();
                return key;
            });

        queue.Enqueue("k");
        queue.Pump();

        Assert.False(queue.WaitForDrain(TimeSpan.FromMilliseconds(50)));
        gate.Set();
        queue.WaitForDrain();
        Assert.Equal(0, queue.ActiveCount);
        Assert.Equal(1, queue.GetStats().Processed);
    }

    [Fact]
    public void Chained_completion_starts_the_next_pending_key_without_a_pump()
    {
        var scheduler = new DeferredScheduler<string>();
        var queue = new BoundedResolveQueue<string, string>(
            "TestQueue", 2, static key => key, scheduler: scheduler.Schedule, chainOnCompletion: true);
        for (var i = 0; i < 5; i++)
        {
            queue.Enqueue($"k{i}");
        }

        queue.Pump();
        Assert.Equal(2, queue.ActiveCount);
        Assert.Equal(3, queue.QueuedCount);

        // The released resolution hands its slot to the next key at once (the unchained queue of
        // Pump_starts_at_most_max_concurrent_resolutions drops to one active here).
        scheduler.ReleaseOne();
        Assert.Equal(2, queue.ActiveCount);
        Assert.Equal(2, queue.QueuedCount);

        // Five releases with the one Pump above resolve every key, two at a time at most.
        for (var i = 0; i < 4; i++)
        {
            scheduler.ReleaseOne();
            Assert.True(queue.ActiveCount <= 2);
        }

        Assert.Equal(0, queue.ActiveCount);
        Assert.Equal(0, queue.QueuedCount);
        Assert.Equal(5, queue.GetStats().Processed);
        var keys = new List<string>();
        while (queue.TryDequeueCompleted(out var key, out _))
        {
            keys.Add(key);
        }

        Assert.Equal(["k0", "k1", "k2", "k3", "k4"], keys.Order().ToArray());
    }

    [Fact]
    public void A_drain_stops_chaining_so_it_ends_with_the_rest_still_queued()
    {
        var scheduler = new DeferredScheduler<string>();
        var queue = new BoundedResolveQueue<string, string>(
            "TestQueue", 1, static key => key, scheduler: scheduler.Schedule, chainOnCompletion: true);
        queue.Enqueue("k0");
        queue.Enqueue("k1");
        queue.Enqueue("k2");
        queue.Pump();

        // Released only once the drain has begun: its completion must not start k1, or the drain would wait for a
        // resolution nobody releases and this test would hang (bounded by the 30 s wait below).
        var release = Task.Run(() =>
        {
            Assert.True(SpinWait.SpinUntil(() => queue.IsDraining, TimeSpan.FromSeconds(30)));
            scheduler.ReleaseOne();
        });

        Assert.True(queue.WaitForDrain(TimeSpan.FromSeconds(30)));
        Assert.True(release.Wait(TimeSpan.FromSeconds(30)));
        Assert.False(queue.IsDraining);
        Assert.Equal(1, queue.GetStats().Processed);
        Assert.Equal(2, queue.QueuedCount);
        Assert.Equal(0, queue.ActiveCount);
    }

    [Fact]
    public void Resolutions_done_before_their_continuation_chain_on_a_bounded_stack()
    {
        // A scheduler whose work is done before the queue registers its continuation: each continuation runs inline,
        // inside the previous one. 2,000 keys on one stack would nest 2,000 deep (and overflow it); the bound hands
        // the slot back to Pump after 32, so the deepest resolve sits a few hundred frames below the first.
        var shallowest = int.MaxValue;
        var deepest = 0;
        var queue = new BoundedResolveQueue<string, string>(
            "TestQueue", 1,
            key =>
            {
                var frames = new System.Diagnostics.StackTrace().FrameCount;
                shallowest = Math.Min(shallowest, frames);
                deepest = Math.Max(deepest, frames);
                return key;
            },
            scheduler: static work => Task.FromResult(work()),
            chainOnCompletion: true);
        for (var i = 0; i < 2000; i++)
        {
            queue.Enqueue($"k{i}");
        }

        queue.Pump();

        Assert.Equal(2000, queue.GetStats().Processed);
        Assert.Equal(0, queue.QueuedCount);
        Assert.Equal(0, queue.ActiveCount);
        // Each inline level adds at least three frames (continuation, Start, scheduler); 33 levels stay far below
        // the 6,000 an unbounded chain of 2,000 would add.
        Assert.InRange(deepest - shallowest, 3 * 32, 3000);
    }

    /// <summary>Deferred scheduler: resolution work runs only when the test releases it.</summary>
    private sealed class DeferredScheduler<TResult> where TResult : class
    {
        private readonly Queue<(Func<TResult?> Work, TaskCompletionSource<TResult?> Completion)> _pending = new();

        public Task<TResult?> Schedule(Func<TResult?> work)
        {
            // Deliberately NOT RunContinuationsAsynchronously. The queue registers its
            // completion continuation with ExecuteSynchronously on TaskScheduler.Default, so
            // completing here runs it inline and ReleaseOne returns with the completion already
            // recorded. With the continuation forced onto the pool instead, every wait below
            // became a race the pool can lose for seconds under a full-suite run.
            var completion = new TaskCompletionSource<TResult?>();
            _pending.Enqueue((work, completion));
            return completion.Task;
        }

        public void ReleaseOne()
        {
            var (work, completion) = _pending.Dequeue();
            try
            {
                completion.SetResult(work());
            }
            catch (Exception ex)
            {
                completion.SetException(ex);
            }
        }
    }
}