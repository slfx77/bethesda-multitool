using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Rendering.TopDown;

/// <summary>Actual raster output and request-scoped rental ownership; no native or retail acceptance.</summary>
public sealed class TopDownTileLeaseSourceTests
{
    [Theory]
    [InlineData(true, 0)]
    [InlineData(true, 1)]
    [InlineData(true, 2)]
    [InlineData(false, 0)]
    [InlineData(false, 1)]
    [InlineData(false, 2)]
    public async Task DirectFinestAndReduction_OverwriteExactPrefix_AndMatchBorrowedPixels(bool direct, int level)
    {
        var set = Checker(direct);
        Assert.Equal(direct, set.HasDirectPath);
        using var source = new TopDownTileSource(set.Ladder, _ => Task.FromResult(set), generation: 7);
        using var pool = new ProbePool();
        var key = new MapTileKey(level, 0, 0);
        var token = TestContext.Current.CancellationToken;
        var borrowed = await source.LoadTileAsync(key, token);
        Assert.NotNull(borrowed);
        using var lease = await source.LoadTileLeaseAsync(key, pool, token);
        Assert.NotNull(lease);
        var raster = lease.Raster;
        var owner = Assert.Single(pool.Owners);
        Assert.Equal(7, source.Generation);
        Assert.Equal(borrowed.Bounds, raster.Bounds);
        Assert.Equal(MapRasterAlpha.Premultiplied, raster.Alpha);
        Assert.Equal((borrowed.Image.Width, borrowed.Image.Height), (raster.Image.Width, raster.Image.Height));
        Assert.Equal(borrowed.Image.Pixels.ToArray(), raster.Image.Pixels.ToArray());
        Assert.Equal(raster.Image.Width * raster.Image.Height * 4, raster.Image.Pixels.Length);
        Assert.Equal(raster.Image.Pixels.Length, Assert.Single(pool.RequestedSizes));
        Assert.All(owner.Bytes[raster.Image.Pixels.Length..], value => Assert.Equal(ProbePool.Poison, value));
        Assert.Equal(new byte[] { 0, 0, 0, 0 }, raster.Image.Pixels[^4..].ToArray());
        Assert.Equal(level == 0 ? new byte[] { 0, 0, 0, 255 } : new byte[] { 128, 128, 128, 255 },
            raster.Image.Pixels[..4].ToArray());
        if (level == 0)
        {
            Assert.Equal(new byte[] { 255, 255, 255, 255 }, raster.Image.Pixels.Slice(4, 4).ToArray());
        }

        // The consumer's lease release cannot alter the independently allocated borrowed result.
        var borrowedCopy = borrowed.Image.Pixels.ToArray();
        lease.Dispose();
        Assert.Equal(1, owner.DisposeCalls);
        Assert.Equal(borrowedCopy, borrowed.Image.Pixels.ToArray());
        Assert.Throws<ObjectDisposedException>(() => { _ = lease.Raster; });
    }

    [Fact]
    public async Task TranslucentFinestAndReduction_KeepPremultipliedLiteralPixelsAndTransparentBackground()
    {
        var scene = new TopDownTestScene();
        scene.AddTriangle(new MapPoint(0, 0), new MapPoint(4, 0), new MapPoint(0, 4), 0,
            scene.AddFactor("half red", new Vector4(1, 0, 0, 0.5f), SceneAlphaMode.Blend));
        var set = scene.Set(TopDownTestScene.Options(1, 2, 4));
        Assert.False(set.HasDirectPath);
        using var source = new TopDownTileSource(set.Ladder, _ => Task.FromResult(set));
        using var pool = new ProbePool();
        for (var level = 0; level < 2; level++)
        {
            using var lease = await source.LoadTileLeaseAsync(new MapTileKey(level, 0, 0), pool,
                TestContext.Current.CancellationToken);
            Assert.NotNull(lease);
            Assert.Equal(new byte[] { 128, 0, 0, 128 }, lease.Raster.Image.Pixels[..4].ToArray());
            Assert.Equal(new byte[] { 0, 0, 0, 0 }, lease.Raster.Image.Pixels[^4..].ToArray());
        }

        Assert.All(pool.Owners, owner => Assert.Equal(1, owner.DisposeCalls));
    }

    [Fact]
    public async Task ConcurrentRequests_BuildOnce_TransferDistinctOwners_AndOutliveSourceAndPoolFacade()
    {
        var set = Checker(false);
        var ready = new TaskCompletionSource<TopDownSurfaceSet>(TaskCreationOptions.RunContinuationsAsynchronously);
        var builds = 0;
        using var source = new TopDownTileSource(set.Ladder, _ =>
        {
            Interlocked.Increment(ref builds);
            return ready.Task;
        });
        using var firstPool = new ProbePool();
        using var secondPool = new ProbePool();
        var token = TestContext.Current.CancellationToken;
        var firstValue = source.LoadTileLeaseAsync(new MapTileKey(0, 0, 0), firstPool, token);
        var first = firstValue.AsTask();
        var secondValue = source.LoadTileLeaseAsync(new MapTileKey(0, 0, 0), secondPool, token);
        var second = secondValue.AsTask();
        Assert.Equal(1, builds);
        Assert.Empty(firstPool.Owners);
        Assert.Empty(secondPool.Owners);
        ready.SetResult(set);
        using var left = await first;
        Assert.NotNull(left);
        using var right = await second;
        Assert.NotNull(right);
        var leftOwner = Assert.Single(firstPool.Owners);
        var rightOwner = Assert.Single(secondPool.Owners);
        Assert.NotSame(leftOwner, rightOwner);
        Assert.False(left.Raster.Image.Pixels.Equals(right.Raster.Image.Pixels));
        var expected = right.Raster.Image.Pixels.ToArray();
        Assert.Equal(expected, left.Raster.Image.Pixels.ToArray());
        Assert.Equal(0, firstPool.DisposeCalls);
        Assert.Equal(0, secondPool.DisposeCalls);
        firstPool.Dispose();
        secondPool.Dispose();
        // This assertion sequence exercises synchronous source retirement.
#pragma warning disable S6966 // Keep the synchronous Dispose contract under test.
        source.Dispose();
#pragma warning restore S6966
        Assert.Equal(0, leftOwner.DisposeCalls);
        Assert.Equal(0, rightOwner.DisposeCalls);
        Assert.Equal(expected, left.Raster.Image.Pixels.ToArray());
        left.Dispose();
        Assert.Equal(1, leftOwner.DisposeCalls);
        Assert.Equal(0, rightOwner.DisposeCalls);
        Assert.Equal(expected, right.Raster.Image.Pixels.ToArray());
        right.Dispose();
        Assert.Equal(1, rightOwner.DisposeCalls);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => source.LoadTileLeaseAsync(new MapTileKey(0, 0, 0),
            firstPool, token).AsTask());
    }

    [Fact]
    public async Task CanceledWaiter_DoesNotRentOrCancelTheOtherLeaseRequest()
    {
        var set = Checker(false);
        var ready = new TaskCompletionSource<TopDownSurfaceSet>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken buildToken = default;
        using var source = new TopDownTileSource(set.Ladder, token =>
        {
            buildToken = token;
            return ready.Task;
        });
        using var canceled = new CancellationTokenSource();
        using var firstPool = new ProbePool();
        using var secondPool = new ProbePool();
        var firstValue = source.LoadTileLeaseAsync(new MapTileKey(0, 0, 0), firstPool, canceled.Token);
        var first = firstValue.AsTask();
        var secondValue = source.LoadTileLeaseAsync(new MapTileKey(0, 0, 0), secondPool,
            TestContext.Current.CancellationToken);
        var second = secondValue.AsTask();
        await canceled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        Assert.False(buildToken.IsCancellationRequested);
        Assert.Empty(firstPool.RequestedSizes);
        Assert.False(second.IsCompleted);
        ready.SetResult(set);
        using var lease = await second;
        Assert.NotNull(lease);
        Assert.Single(secondPool.Owners);
        Assert.Equal(0, firstPool.DisposeCalls);
    }

    [Fact]
    public async Task InvalidKeyNullPoolAndAlreadyCanceledRequest_NeverBuildOrRent()
    {
        var builds = 0;
        using var source = new TopDownTileSource(Checker(false).Ladder, _ =>
        {
            builds++;
            throw new InvalidOperationException("No build is permitted.");
        });
        using var pool = new ProbePool();
        var token = TestContext.Current.CancellationToken;
        Assert.Null(await source.LoadTileLeaseAsync(new MapTileKey(-1, 0, 0), pool, token));
        Assert.Null(await source.LoadTileLeaseAsync(new MapTileKey(3, 0, 0), pool, token));
        Assert.Null(await source.LoadTileLeaseAsync(new MapTileKey(0, -1, 0), pool, token));
        Assert.Null(await source.LoadTileLeaseAsync(new MapTileKey(0, 1, 0), pool, token));
        await Assert.ThrowsAsync<ArgumentNullException>(async () => await source.LoadTileLeaseAsync(
            new MapTileKey(0, 0, 0), null!, token));
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => source.LoadTileLeaseAsync(new MapTileKey(0, 0, 0),
            pool, canceled.Token).AsTask());
        Assert.Equal(0, builds);
        Assert.Empty(pool.RequestedSizes);
        Assert.Equal(0, pool.DisposeCalls);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task EmptyOutput_ReturnsNull_AndReleasesItsOneRental(int level)
    {
        var set = new TopDownTestScene().Set(TopDownTestScene.Options(1, 3, 8));
        using var source = new TopDownTileSource(set.Ladder, _ => Task.FromResult(set));
        using var pool = new ProbePool();
        Assert.Null(await source.LoadTileLeaseAsync(new MapTileKey(level, 0, 0), pool,
            TestContext.Current.CancellationToken));
        var owner = Assert.Single(pool.Owners);
        Assert.True(owner.PrefixWasZeroAtDispose);
        Assert.True(owner.TailWasUntouchedAtDispose);
        Assert.Equal(1, owner.DisposeCalls);
        Assert.Equal(0, pool.DisposeCalls);
    }

    [Fact]
    public async Task FailedSharedConstruction_IsNotRetried_AndNeverRents()
    {
        var builds = 0;
        using var source = new TopDownTileSource(Checker(false).Ladder, _ =>
        {
            builds++;
            throw new InvalidDataException("named surface failure");
        });
        using var pool = new ProbePool();
        for (var attempt = 0; attempt < 2; attempt++)
        {
            await Assert.ThrowsAsync<InvalidDataException>(() => source.LoadTileLeaseAsync(new MapTileKey(0, 0, 0),
                pool, TestContext.Current.CancellationToken).AsTask());
        }

        Assert.Equal(1, builds);
        Assert.Empty(pool.RequestedSizes);
        Assert.Equal(MapTileSourceState.Failed, source.State);
        Assert.Equal("named surface failure", source.Message);
    }

    [Theory]
    [InlineData("rent")]
    [InlineData("short")]
    [InlineData("owner-memory")]
    [InlineData("render-span")]
    [InlineData("lease-construction")]
    public async Task AllocatorAndActualRenderFailures_ReleaseEveryLocallyOwnedRental(string failure)
    {
        var set = Checker(false);
        using var source = new TopDownTileSource(set.Ladder, _ => Task.FromResult(set));
        using var pool = new ProbePool { Failure = failure };
        var error = await Record.ExceptionAsync(() => source.LoadTileLeaseAsync(new MapTileKey(0, 0, 0), pool,
            TestContext.Current.CancellationToken).AsTask());
        Assert.NotNull(error);
        if (failure == "short")
        {
            // Shared rejects an undersized rental at its exact logical-memory slice.
            Assert.IsType<ArgumentOutOfRangeException>(error);
        }
        else
        {
            Assert.IsType<InvalidDataException>(error);
            Assert.Contains(failure, error.Message, StringComparison.Ordinal);
        }

        Assert.Equal(1, pool.RentCalls);
        Assert.Equal(failure == "rent" ? 0 : 1, pool.Owners.Count);
        Assert.All(pool.Owners, owner => Assert.Equal(1, owner.DisposeCalls));
        Assert.Equal(0, pool.DisposeCalls);
        // The unchanged surface build remains usable after a request-local allocator/render failure.
        using var good = new ProbePool();
        using var next = await source.LoadTileLeaseAsync(new MapTileKey(0, 0, 0), good,
            TestContext.Current.CancellationToken);
        Assert.NotNull(next);
        Assert.Equal(MapTileSourceState.Ready, source.State);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancellationWhenActualRendererAccessesMemory_ReleasesRentalWithoutPublishing(bool direct)
    {
        var set = Checker(direct);
        using var source = new TopDownTileSource(set.Ladder, _ => Task.FromResult(set));
        using var canceled = new CancellationTokenSource();
        using var pool = new ProbePool { OnFirstSpan = canceled.Cancel };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => source.LoadTileLeaseAsync(new MapTileKey(0, 0, 0),
            pool, canceled.Token).AsTask());
        Assert.True(canceled.IsCancellationRequested);
        Assert.Equal(1, Assert.Single(pool.Owners).DisposeCalls);
        Assert.Equal(0, pool.DisposeCalls);
    }

    [Fact]
    public async Task EntryRetirementDuringBuild_PreventsRentAndDoesNotReportSourceFailure()
    {
        using var entry = new CancellationTokenSource();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var source = new TopDownTileSource(Checker(false).Ladder, async token =>
        {
            entered.SetResult();
            await Task.Delay(Timeout.Infinite, token);
            throw new InvalidOperationException("Retirement must interrupt construction.");
        }, entryLifetime: entry.Token);
        using var pool = new ProbePool();
        var pending = source.LoadTileLeaseAsync(new MapTileKey(0, 0, 0), pool,
            TestContext.Current.CancellationToken).AsTask();
        await entered.Task.WaitAsync(TestContext.Current.CancellationToken);
        await entry.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        Assert.Empty(pool.RequestedSizes);
        Assert.Null(source.Message);
        Assert.Equal(MapTileSourceState.Ready, source.State);
    }

    [Fact]
    public async Task CompletedRequest_DoesNotKeepTheBorrowedAllocatorAlive()
    {
        var set = Checker(false);
        using var source = new TopDownTileSource(set.Ladder, _ => Task.FromResult(set));
        var (lease, reference) = await LoadWithTemporaryPoolAsync(source, TestContext.Current.CancellationToken);
        // The helper's completion resumes this method inline while the helper's own finished frame (and its pool
        // local) is still on the stack; yield so only production references can keep the pool alive.
        await Task.Yield();
        using (lease)
        {
            // This checks one borrowed object reference, not a heap budget or production retention measurement.
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Assert.False(reference.TryGetTarget(out _));
            Assert.Equal(new byte[] { 0, 0, 0, 255 }, lease.Raster.Image.Pixels[..4].ToArray());
            GC.KeepAlive(source);
        }
    }

    [Fact]
    public void RenderInto_RejectsWrongLengthBeforeWriting_AndClearsEmptyExactSliceOnly()
    {
        var set = new TopDownTestScene().Set(TopDownTestScene.Options(1, 1, 4));
        var pixels = Enumerable.Repeat(ProbePool.Poison, 69).ToArray();
        var token = TestContext.Current.CancellationToken;
        Assert.Throws<ArgumentException>(() => TopDownRasterizer.RenderInto(set, 0, 0, 0, 4, 4, pixels, token));
        Assert.All(pixels, value => Assert.Equal(ProbePool.Poison, value));
        TopDownRasterizer.RenderInto(set, 0, 0, 0, 4, 4, pixels.AsMemory(2, 64), token);
        Assert.All(pixels[2..66], value => Assert.Equal(0, value));
        Assert.All(pixels[..2], value => Assert.Equal(ProbePool.Poison, value));
        Assert.All(pixels[66..], value => Assert.Equal(ProbePool.Poison, value));
    }

    [Fact]
    public void ReduceInto_PreservesPerLevelRounding_AndRejectsOverlapWithoutWriting()
    {
        byte[] values = [6, 6, 6, 2];
        var input = new byte[4 * 4 * 4];
        for (var quadrant = 0; quadrant < 4; quadrant++)
        {
            input[((quadrant / 2 * 2) * 4 + quadrant % 2 * 2) * 4] = values[quadrant];
        }

        var intermediate = new byte[2 * 2 * 4];
        var output = new byte[4];
        TopDownImage.ReduceInto(input, 4, 4, intermediate);
        TopDownImage.ReduceInto(intermediate, 2, 2, output);
        Assert.Equal(new byte[] { 2, 0, 0, 0 }, output);
        Assert.NotEqual((byte)1, output[0]);
        var before = input.ToArray();
        Assert.Throws<ArgumentException>(() => TopDownImage.ReduceInto(input, 4, 4, input.AsSpan(0, 16)));
        Assert.Equal(before, input);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<(MapRasterTileLease Lease, WeakReference<ProbePool> Pool)> LoadWithTemporaryPoolAsync(
        TopDownTileSource source, CancellationToken cancellationToken)
    {
        using var pool = new ProbePool();
        var lease = await source.LoadTileLeaseAsync(new MapTileKey(0, 0, 0), pool, cancellationToken);
        Assert.NotNull(lease);
        return (lease, new WeakReference<ProbePool>(pool));
    }

    private static TopDownSurfaceSet Checker(bool direct)
    {
        var scene = new TopDownTestScene();
        var image = scene.AddImage(4, 4, static (x, y) => (x + y) % 2 == 0
            ? ((byte)0, (byte)0, (byte)0, (byte)255)
            : ((byte)255, (byte)255, (byte)255, (byte)255));
        scene.AddQuad((0, 0, 4, 4), 0, scene.AddTextured("checker", image));
        var options = new TopDownBuildOptions(TopDownLevelLadder.ForCells(new MapPoint(0, 0), 4, 2, 2, 4))
        {
            CellGrid = direct ? new TopDownCellGrid(new MapPoint(0, 0), 4, 2, 2) : null
        };
        return scene.Set(options);
    }

    private sealed class ProbePool : MemoryPool<byte>
    {
        public const byte Poison = 0xAD;
        public string? Failure { get; init; }
        public Action? OnFirstSpan { get; init; }
        public List<ProbeOwner> Owners { get; } = [];
        public List<int> RequestedSizes { get; } = [];
        public int RentCalls { get; private set; }
        public int DisposeCalls { get; private set; }
        public override int MaxBufferSize => 2 * 1024 * 1024;

        public override IMemoryOwner<byte> Rent(int minBufferSize = -1)
        {
            ObjectDisposedException.ThrowIf(DisposeCalls != 0, this);
            RentCalls++;
            RequestedSizes.Add(minBufferSize);
            if (Failure == "rent")
            {
                throw new InvalidDataException("rent");
            }

            var owner = new ProbeOwner(minBufferSize, Failure, OnFirstSpan);
            Owners.Add(owner);
            return owner;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DisposeCalls++;
            }
        }
    }

    private sealed class ProbeOwner : IMemoryOwner<byte>
    {
        private readonly int _requested;
        private readonly string? _failure;
        private readonly SpanProbe? _spanProbe;
        private int _reads;

        public ProbeOwner(int requested, string? failure, Action? onFirstSpan)
        {
            _requested = requested;
            _failure = failure;
            Bytes = Enumerable.Repeat(ProbePool.Poison, failure == "short" ? requested - 1 : requested + 17).ToArray();
            if (failure == "render-span" || onFirstSpan is not null)
            {
                _spanProbe = new SpanProbe(Bytes, failure == "render-span", onFirstSpan);
            }
        }

        public byte[] Bytes { get; }
        public int DisposeCalls { get; private set; }
        public bool PrefixWasZeroAtDispose { get; private set; }
        public bool TailWasUntouchedAtDispose { get; private set; }

        public Memory<byte> Memory
        {
            get
            {
                ObjectDisposedException.ThrowIf(DisposeCalls != 0, this);
                _reads++;
                if (_failure == "owner-memory" || _failure == "lease-construction" && _reads == 2)
                {
                    throw new InvalidDataException(_failure);
                }

                return _spanProbe is null ? Bytes : _spanProbe.Buffer;
            }
        }

        public void Dispose()
        {
            DisposeCalls++;
            PrefixWasZeroAtDispose = Bytes.Take(Math.Min(_requested, Bytes.Length)).All(value => value == 0);
            TailWasUntouchedAtDispose = Bytes.Skip(_requested).All(value => value == ProbePool.Poison);
            Array.Fill(Bytes, (byte)0xEE);
            ((IDisposable?)_spanProbe)?.Dispose();
        }
    }

    private sealed class SpanProbe(byte[] bytes, bool fail, Action? firstSpan) : MemoryManager<byte>
    {
        private int _accessed;
        public Memory<byte> Buffer => CreateMemory(bytes.Length);

        public override Span<byte> GetSpan()
        {
            if (Interlocked.Exchange(ref _accessed, 1) == 0)
            {
                firstSpan?.Invoke();
            }

            if (fail)
            {
                throw new InvalidDataException("render-span");
            }

            return bytes;
        }

        public override MemoryHandle Pin(int elementIndex = 0) => throw new NotSupportedException();
        public override void Unpin() { }
        protected override void Dispose(bool disposing) { }
    }
}
