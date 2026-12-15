using System.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Tests.Helpers;
using Vortice.Direct3D12;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>Swaps resident textures for the same file at another level on the WARP device.</summary>
[Trait("Category", GpuTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class GpuTextureCacheLevelIntegrationTests
{
    private const string Key = "textures/level.dds";

    [Fact]
    public void A_resident_texture_drops_and_regains_its_largest_mips_in_the_same_slot()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var fixture = new Fixture(1024);
        var cache = fixture.Cache;
        var entry = cache.GetOrUpload(Key);
        fixture.PumpUntil(() => entry.IsResident);
        var slot = entry.BindlessIndex;
        var full = entry.Texture;
        var fullBytes = cache.StreamedDefaultAllocationBytes;
        Assert.Equal((1024UL, 11), Size(entry));

        Assert.True(cache.RequestLevel(entry, 2, allowUpgrade: false));
        Assert.Equal(1, cache.PendingLevelChangeCount);
        Assert.Equal(0, cache.PendingUploadCount);
        Assert.Same(full, entry.Texture); // it keeps drawing until the other one is ready
        fixture.PumpUntil(() => cache.PendingLevelChangeCount == 0);
        Assert.Equal((256UL, 9), Size(entry));
        Assert.Equal(slot, entry.BindlessIndex);
        Assert.Equal(1, entry.RefCount);

        // The replaced texture stays alive, and counted, for the frames that may still sample it, and no longer.
        Assert.NotEqual(IntPtr.Zero, full.NativePointer);
        fixture.Retire();
        Assert.Equal(IntPtr.Zero, full.NativePointer);
        Assert.True(cache.StreamedDefaultAllocationBytes < fullBytes / 8);
        Assert.Equal(entry.ByteSize + cache.WhitePixel.ByteSize, cache.GetStats().EstimatedBytes);

        // While the viewer moves fast, more detail is refused and nothing is read.
        Assert.False(cache.RequestLevel(entry, 0, allowUpgrade: false));
        Assert.Equal(0, cache.PendingLevelChangeCount);
        Assert.True(cache.RequestLevel(entry, 0, allowUpgrade: true));
        fixture.PumpUntil(() => cache.PendingLevelChangeCount == 0);
        Assert.Equal((1024UL, 11), Size(entry));
        fixture.Retire();
        Assert.Equal(fullBytes, cache.StreamedDefaultAllocationBytes);

        cache.Release(entry);
        fixture.Retire();
        Assert.Equal(0, cache.StreamedDefaultAllocationBytes);
        Assert.False(cache.HasUploadFailure);
    }

    [Fact]
    public void A_distant_texture_never_loads_whole_and_the_nearest_request_wins()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var fixture = new Fixture(1024);
        var entry = fixture.Cache.GetOrUpload(Key);
        fixture.Cache.StageLevel(entry, 2);
        fixture.Cache.StageLevel(entry, 1);
        fixture.Cache.StageLevel(entry, 2);
        fixture.PumpUntil(() => entry.IsResident);
        Assert.Equal((512UL, 10), Size(entry));
        Assert.Equal(0, fixture.Cache.PendingLevelChangeCount);
    }

    [Fact]
    public void A_level_asked_for_during_an_upload_is_reached_without_another_request()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var fixture = new Fixture(1024);
        var entry = fixture.Cache.GetOrUpload(Key);
        fixture.PumpUntil(() => entry.IsResident);
        fixture.Cache.RequestLevel(entry, 2, allowUpgrade: true);
        fixture.PumpUntil(() => fixture.Cache.FrameQueuedUploads > 0);
        fixture.Cache.RequestLevel(entry, 1, allowUpgrade: true);
        fixture.PumpUntil(() => fixture.Cache.PendingLevelChangeCount == 0);
        Assert.Equal((512UL, 10), Size(entry));
    }

    [Fact]
    public void A_small_texture_and_a_released_one_are_left_alone()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using (var small = new Fixture(256))
        {
            var entry = small.Cache.GetOrUpload(Key);
            small.PumpUntil(() => entry.IsResident);
            Assert.True(small.Cache.RequestLevel(entry, 2, allowUpgrade: true));
            Assert.Equal(0, small.Cache.PendingLevelChangeCount);
        }

        using var fixture = new Fixture(1024);
        var released = fixture.Cache.GetOrUpload(Key);
        fixture.PumpUntil(() => released.IsResident);
        fixture.Cache.RequestLevel(released, 2, allowUpgrade: true);
        fixture.Cache.Release(released);
        Assert.Equal(0, fixture.Cache.PendingLevelChangeCount);
        fixture.PumpUntil(() => fixture.Cache.FrameActiveResolves == 0 && fixture.Cache.PendingResolveCount == 0);
        fixture.Retire();
        Assert.Equal(0, fixture.Cache.StreamedDefaultAllocationBytes);
        Assert.Equal(0, fixture.Cache.PendingUploadCount);
    }

    /// <summary>The level is known before the read starts, so the mips a distant texture does without are never read.</summary>
    [Fact]
    public void A_distant_texture_reads_only_the_mips_it_shows()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var archive = new LevelTextureArchive(1024);
        using var fixture = new Fixture(archive.Resolver());
        fixture.Cache.ReadsWaitForLevels = true;
        var entry = fixture.Cache.GetOrUpload(LevelTextureArchive.TexturePath);
        Assert.Equal((0, 1), (fixture.Cache.FrameActiveResolves, fixture.Cache.PendingResolveCount));
        fixture.Cache.StageLevel(entry, 2);
        fixture.PumpUntil(() => entry.IsResident);
        Assert.Equal((256UL, 9), Size(entry));
        Assert.Equal(2, entry.Level);
        Assert.Equal(0, fixture.Cache.PendingLevelChangeCount);
        Assert.Equal([2], fixture.OmittedMipsOfReads());

        // The file's own size was kept, so the texture can still return to it.
        Assert.True(fixture.Cache.RequestLevel(entry, 0, allowUpgrade: true));
        fixture.PumpUntil(() => fixture.Cache.PendingLevelChangeCount == 0);
        Assert.Equal((1024UL, 11), Size(entry));
        Assert.Equal([2, 0], fixture.OmittedMipsOfReads());
    }

    [Fact]
    public void A_viewer_that_comes_closer_after_the_read_sees_it_first_and_then_the_rest()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var archive = new LevelTextureArchive(1024);
        using var fixture = new Fixture(archive.Resolver());
        fixture.Cache.ReadsWaitForLevels = true;
        var entry = fixture.Cache.GetOrUpload(LevelTextureArchive.TexturePath);
        fixture.Cache.StageLevel(entry, 2);
        fixture.Frame();
        fixture.WaitForReads();
        fixture.Cache.StageLevel(entry, 0);
        fixture.PumpUntil(() => entry.IsResident);
        Assert.Equal((256UL, 9), Size(entry));
        Assert.Equal(1, fixture.Cache.PendingLevelChangeCount);
        fixture.PumpUntil(() => fixture.Cache.PendingLevelChangeCount == 0);
        Assert.Equal((1024UL, 11), Size(entry));
        Assert.Equal(0, fixture.Cache.PendingUploadCount);
    }

    [Fact]
    public void A_resident_texture_never_shows_less_than_is_wanted_by_then()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var archive = new LevelTextureArchive(1024);
        using var fixture = new Fixture(archive.Resolver());
        var entry = fixture.Cache.GetOrUpload(LevelTextureArchive.TexturePath);
        fixture.PumpUntil(() => entry.IsResident);
        fixture.Cache.RequestLevel(entry, 2, allowUpgrade: true);
        fixture.Frame();
        fixture.WaitForReads();
        fixture.Cache.RequestLevel(entry, 1, allowUpgrade: true);
        fixture.PumpUntil(() =>
        {
            Assert.NotEqual(256UL, Size(entry).Width);
            return fixture.Cache.PendingLevelChangeCount == 0;
        });
        Assert.Equal((512UL, 10), Size(entry));
        Assert.Equal([0, 2, 1], fixture.OmittedMipsOfReads());
    }

    private static (ulong Width, int Mips) Size(GpuTextureCache12.Entry entry) =>
        (entry.Texture.Description.Width, entry.Texture.Description.MipLevels);

    /// <summary>A texture cache on the WARP device whose one file is a square BC1 texture with all its mips.</summary>
    private sealed class Fixture : IDisposable
    {
        private readonly GpuDevice12 _gpu;
        private readonly GpuDescriptorHeapAllocator12 _heap;
        private readonly GpuDeletionQueue12 _queue = new(2);
        private readonly GpuCommandRecorder12 _recorder;
        private readonly NifGpuTextureResolver _resolver;

        internal Fixture(int side)
            : this(new NifGpuTextureResolver(_ => Square(side)))
        {
        }

        internal Fixture(NifGpuTextureResolver resolver)
        {
            _resolver = resolver;
            _gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly)!;
            Assert.NotNull(_gpu);
            _heap = new GpuDescriptorHeapAllocator12(
                _gpu, DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView, 16, 2, 8);
            _recorder = new GpuCommandRecorder12(_gpu);
            Cache = new GpuTextureCache12(_gpu, _recorder, _heap, _resolver, _queue);
        }

        internal GpuTextureCache12 Cache { get; }

        internal void PumpUntil(Func<bool> complete)
        {
            var cancellation = TestContext.Current.CancellationToken;
            var started = Stopwatch.GetTimestamp();
            while (!complete())
            {
                Assert.True(Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(10), "The texture work did not finish.");
                Frame();
                if (!complete())
                {
                    cancellation.WaitHandle.WaitOne(5);
                    cancellation.ThrowIfCancellationRequested();
                }
            }
        }

        internal void Frame()
        {
            _recorder.BeginFrame();
            try
            {
                Cache.ResetFrameStats();
                _recorder.EndFrame();
            }
            finally
            {
                _recorder.AbortFrame();
            }
        }

        /// <summary>Lets the running reads finish without a frame that would take their results.</summary>
        internal void WaitForReads() => Assert.True(
            SpinWait.SpinUntil(() => Cache.FrameActiveResolves == 0, TimeSpan.FromSeconds(10)), "The read did not finish.");

        /// <summary>For each read of the archive, in order, how many of the largest mips it left out.</summary>
        internal int[] OmittedMipsOfReads() => _resolver.AssetSelection!.Receipts()
            .Where(static receipt => receipt.PayloadSha256 is not null)
            .Select(static receipt => receipt.OmittedMips).ToArray();

        /// <summary>Lets every submitted frame finish, then runs the deletions they held back.</summary>
        internal void Retire()
        {
            _recorder.WaitForGpuIdle();
            _queue.Tick();
            _queue.Tick();
        }

        public void Dispose()
        {
            _recorder.AbortFrame();
            _recorder.WaitForGpuIdle();
            Cache.Dispose();
            _resolver.Dispose();
            _recorder.Dispose();
            _queue.Dispose();
            _heap.Dispose();
            _gpu.Dispose();
        }

        private static GpuTexturePayload Square(int side)
        {
            var mips = new List<GpuTextureMipPayload>();
            for (var size = side; size > 0; size /= 2)
            {
                var blocks = Math.Max(1, size / 4);
                mips.Add(new GpuTextureMipPayload(size, size, new byte[blocks * blocks * 8]));
            }

            return new GpuTexturePayload(GpuTexturePayloadFormat.BC1, side, side, mips);
        }
    }
}
