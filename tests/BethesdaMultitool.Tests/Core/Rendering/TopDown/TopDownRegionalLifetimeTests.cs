using System.Buffers;
using System.Numerics;
using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Rendering.TopDown;

/// <summary>Outer lazy admission, real Shared producer cleanup and root-last input ownership.</summary>
public sealed class TopDownRegionalLifetimeTests
{
    [Fact]
    public async Task MissingBuildInputLeaseRefusesBeforeConstructionOrRent()
    {
        var builds = 0;
        var set = Pattern();
        await using var source = new TopDownTileSource(set.Ladder, _ =>
        {
            builds++;
            return Task.FromResult(set);
        }, acquireSourceLease: static () => null!);
        using var pool = new CountedPool();
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await source.LoadTileLeaseAsync(new MapTileKey(0, 0, 0), pool, TestContext.Current.CancellationToken));
        Assert.Equal(0, builds);
        Assert.Empty(pool.Owners);
        await source.DisposeAsync();
    }

    [Fact]
    public async Task OwnerRegistrationAfterCompletedRetirementForgetsEntryExactlyOnce()
    {
        var forgotten = 0;
        var builds = 0;
        var set = Pattern();
        using var entry = new CancellationTokenSource();
        await using var source = new TopDownTileSource(set.Ladder, _ =>
        {
            builds++;
            return Task.FromResult(set);
        }, entryLifetime: entry.Token);
        await source.DisposeAsync();
        source.RetireWithEntry(_ => forgotten++);
        await entry.CancelAsync();
        await source.DisposeAsync();
        Assert.Equal(1, forgotten);
        Assert.Equal(0, builds);
    }

    [Fact]
    public async Task ShutdownIncludesRequestPausedInsideTheLazyLeaseFactory()
    {
        var set = Pattern();
        var token = TestContext.Current.CancellationToken;
        var entered = Signal();
        using var proceed = new ManualResetEventSlim();
        var original = new CountedInput();
        await using var input = new MediaInputOwner(original);
        var acquisitions = 0;
        await using var source = new TopDownTileSource(set.Ladder, _ => Task.FromResult(set), acquireSourceLease: () =>
        {
            Interlocked.Increment(ref acquisitions);
            entered.TrySetResult();
            proceed.Wait(token);
            return input.AcquireLease();
        });
        var request = Task.Run(async () => await source.LoadTileAsync(new MapTileKey(0, 0, 0), token), token);
        try
        {
            await entered.Task.WaitAsync(token);
            var retirement = source.DisposeAsync().AsTask();
            Assert.False(retirement.IsCompleted);
            Assert.Equal(0, original.Disposals);
            proceed.Set();
            await RefusedAsync(request);
            await retirement.WaitAsync(token);
            Assert.Equal(1, acquisitions); // No per-render lease was admitted after the delayed build lease.
            await input.DisposeAsync();
            Assert.Equal(1, original.Disposals);
        }
        finally { proceed.Set(); }
    }

    [Fact]
    public async Task CanceledWaiterDoesNotLetShutdownForgetItsStillRunningBuild()
    {
        var set = Pattern();
        var ready = new TaskCompletionSource<TopDownSurfaceSet>(TaskCreationOptions.RunContinuationsAsynchronously);
        var original = new CountedInput();
        await using var input = new MediaInputOwner(original);
        await using var source = new TopDownTileSource(set.Ladder, _ => ready.Task,
            acquireSourceLease: input.AcquireLease);
        using var requestCancellation = new CancellationTokenSource();
        var requestValue = source.LoadTileAsync(new MapTileKey(0, 0, 0), requestCancellation.Token);
        var request = requestValue.AsTask();
        await requestCancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
        var retirement = source.DisposeAsync().AsTask();
        try
        {
            Assert.False(retirement.IsCompleted);
            Assert.Equal(0, original.Disposals);
        }
        finally { ready.TrySetResult(set); }
        await retirement.WaitAsync(TestContext.Current.CancellationToken);
        await input.DisposeAsync();
        Assert.Equal(1, original.Disposals);
    }

    [Fact]
    public async Task ShutdownAfterBuildStatusPreventsLaterRegionalAdmission()
    {
        var token = TestContext.Current.CancellationToken;
        var set = Pattern();
        var entered = Signal();
        using var proceed = new ManualResetEventSlim();
        var acquisitions = 0;
        await using var source = new TopDownTileSource(set.Ladder, _ => Task.FromResult(set), acquireSourceLease: () =>
        {
            Interlocked.Increment(ref acquisitions);
            return MediaInputLease.Own();
        });
        source.StatusChanged += (_, _) =>
        {
            entered.TrySetResult();
            proceed.Wait(token);
        };
        using var pool = new CountedPool();
        var request = Task.Run(async () => await source.LoadTileLeaseAsync(new MapTileKey(0, 0, 0), pool, token), token);
        try
        {
            await entered.Task.WaitAsync(token);
            var retirement = source.DisposeAsync().AsTask();
            Assert.False(retirement.IsCompleted);
            proceed.Set();
            await RefusedAsync(request);
            await retirement.WaitAsync(token);
            Assert.Equal(1, acquisitions);
            Assert.Empty(pool.Owners);
        }
        finally { proceed.Set(); }
    }

    [Fact]
    public async Task EachLevelUsesDistinctOriginalLeases_AndPublishedPixelsOutliveRootRetirement()
    {
        var set = Pattern();
        var original = new CountedInput();
        await using var input = new MediaInputOwner(original);
        var leases = new List<IAsyncDisposable>();
        await using var source = new TopDownTileSource(set.Ladder, _ => Task.FromResult(set), acquireSourceLease: () =>
        {
            var lease = input.AcquireLease();
            lock (leases) leases.Add(lease);
            return lease;
        });
        using var pool = new CountedPool();
        var outputs = new List<MapRasterTileLease>();
        try
        {
            for (var level = 0; level < source.Levels.Count; level++)
            {
                var output = await source.LoadTileLeaseAsync(new MapTileKey(level, 0, 0), pool,
                    TestContext.Current.CancellationToken);
                Assert.NotNull(output);
                outputs.Add(output);
            }
            var saved = outputs.Select(static output => output.Raster.Image.Pixels.ToArray()).ToArray();
            Assert.Equal(1 + source.Levels.Count, leases.Count);
            Assert.Equal(leases.Count, leases.Distinct(ReferenceEqualityComparer.Instance).Count());
            await source.DisposeAsync();
            Assert.Equal(0, original.Disposals);
            await input.DisposeAsync();
            Assert.Equal(1, original.Disposals);
            Assert.All(pool.Owners, static owner => Assert.Equal(0, owner.Disposals));
            for (var index = 0; index < outputs.Count; index++)
                Assert.Equal(saved[index], outputs[index].Raster.Image.Pixels.ToArray());
        }
        finally { foreach (var output in outputs) output.Dispose(); }
        Assert.All(pool.Owners, static owner => Assert.Equal(1, owner.Disposals));
    }

    [Fact]
    public async Task FailedRegionalLeaseCleanupRetainsEntryUntilExplicitSuccessfulRetry()
    {
        var set = Pattern();
        var failed = new FailTwiceInput();
        var acquisitions = 0;
        var forgotten = 0;
        await using var source = new TopDownTileSource(set.Ladder, _ => Task.FromResult(set), acquireSourceLease: () =>
            Interlocked.Increment(ref acquisitions) == 1 ? MediaInputLease.Own() : failed);
        source.RetireWithEntry(_ => forgotten++);
        using var pool = new CountedPool();
        var error = await Assert.ThrowsAsync<IOException>(async () =>
            await source.LoadTileLeaseAsync(new MapTileKey(0, 0, 0), pool, TestContext.Current.CancellationToken));
        Assert.Same(failed.Failure, error);
        Assert.Equal(1, failed.Attempts);
        Assert.Equal(0, forgotten);
        await Assert.ThrowsAsync<AggregateException>(() => source.DisposeAsync().AsTask());
        Assert.Equal(2, failed.Attempts);
        Assert.Equal(0, forgotten);
        await source.DisposeAsync();
        Assert.Equal(3, failed.Attempts);
        Assert.Equal(1, forgotten);
        await source.DisposeAsync();
        Assert.Equal(3, failed.Attempts);
        Assert.Equal(1, forgotten);
        Assert.Equal(1, Assert.Single(pool.Owners).Disposals);
    }

    [Fact]
    public async Task EntryCancellationAutomaticallyForgetsSuccessfulProducerWithoutReclaimingPublishedTile()
    {
        var set = Pattern();
        var forgotten = Signal();
        using var entry = new CancellationTokenSource();
        await using var source = new TopDownTileSource(set.Ladder, _ => Task.FromResult(set), entryLifetime: entry.Token);
        source.RetireWithEntry(_ => forgotten.TrySetResult());
        using var pool = new CountedPool();
        using var output = await source.LoadTileLeaseAsync(new MapTileKey(0, 0, 0), pool,
            TestContext.Current.CancellationToken);
        Assert.NotNull(output);
        var saved = output.Raster.Image.Pixels.ToArray();
        await entry.CancelAsync();
        await forgotten.Task.WaitAsync(TestContext.Current.CancellationToken);
        Assert.Equal(saved, output.Raster.Image.Pixels.ToArray());
        Assert.Equal(0, Assert.Single(pool.Owners).Disposals);
        await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
            await source.LoadTileAsync(new MapTileKey(0, 0, 0), TestContext.Current.CancellationToken));
    }

    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static async Task RefusedAsync(Task request)
    {
        var error = await Record.ExceptionAsync(() => request);
        Assert.True(error is OperationCanceledException or ObjectDisposedException, error?.ToString());
    }

    private static TopDownSurfaceSet Pattern()
    {
        var scene = new TopDownTestScene();
        scene.AddTriangle(new MapPoint(0, 0), new MapPoint(4, 0), new MapPoint(0, 4), 0,
            scene.AddFactor("red", new Vector4(1, 0, 0, 1)));
        return scene.Set(TopDownTestScene.Options(1, 3, 4));
    }

    private sealed class CountedInput : IAsyncDisposable
    {
        public int Disposals { get; private set; }
        public ValueTask DisposeAsync() { Disposals++; return ValueTask.CompletedTask; }
    }

    private sealed class FailTwiceInput : IAsyncDisposable
    {
        public IOException Failure { get; } = new("retained original input");
        public int Attempts { get; private set; }
        public ValueTask DisposeAsync()
        {
            Attempts++;
            return Attempts <= 2 ? ValueTask.FromException(Failure) : ValueTask.CompletedTask;
        }
    }

    private sealed class CountedPool : MemoryPool<byte>
    {
        public List<CountedBuffer> Owners { get; } = [];
        public override int MaxBufferSize => int.MaxValue;
        public override IMemoryOwner<byte> Rent(int minBufferSize = -1)
        {
            var owner = new CountedBuffer(minBufferSize);
            Owners.Add(owner);
            return owner;
        }
        protected override void Dispose(bool disposing) { }
    }

    private sealed class CountedBuffer(int size) : IMemoryOwner<byte>
    {
        private readonly byte[] _bytes = new byte[size];
        public int Disposals { get; private set; }
        public Memory<byte> Memory => _bytes;
        public void Dispose() { Disposals++; Array.Fill(_bytes, (byte)0xDD); }
    }
}
