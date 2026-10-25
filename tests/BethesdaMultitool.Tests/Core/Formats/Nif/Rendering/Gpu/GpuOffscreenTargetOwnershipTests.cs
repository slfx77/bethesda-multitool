using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>Checks retained target ownership on an actual device before target or shader allocation begins.</summary>
[Trait("Category", GpuTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class GpuOffscreenTargetOwnershipTests
{
    /// <summary>A failing ownership callback leaves the same partial target reachable and unable to access native handles.</summary>
    [Fact]
    public void CallbackFailureRetainsAnUnavailableTargetThatCanBeDisposedRepeatedly()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.PreferHardwareThenWarp,
            requestedSceneSampleCount: 1);
        Assert.NotNull(gpu);
        var sentinel = new InvalidOperationException("Construction callback sentinel.");
        GpuOffscreenSceneTarget12? retained = null;
        try
        {
            var failure = Assert.Throws<InvalidOperationException>(() =>
                GpuOffscreenSceneTarget12.CreateRetained(gpu, 32, 24, target =>
                {
                    retained = target;
                    throw sentinel;
                }));

            Assert.Same(sentinel, failure);
            Assert.NotNull(retained);
            Assert.Equal(32, retained.Width);
            Assert.Equal(24, retained.Height);
            Assert.Equal(1, retained.SampleCount);
            Assert.False(retained.IsMsaa);
            Assert.Null(retained.WaterOpaqueSnapshotResource);
            Assert.Null(retained.ResolvedDepthResource);
            Assert.False(retained.TryEnsureWaterOpaqueSnapshotResource());
            Assert.False(retained.TryEnsureResolvedDepthResource());
            Assert.Throws<InvalidOperationException>(() => { _ = retained.DepthResource; });
            Assert.Throws<InvalidOperationException>(() => retained.ReadbackToBytes());
            Assert.Throws<InvalidOperationException>(() => retained.Bind(null!));

            retained.Dispose();
            retained.Dispose();
            Assert.Throws<ObjectDisposedException>(() => { _ = retained.DepthResource; });
            Assert.Throws<ObjectDisposedException>(() => retained.ReadbackToBytes());
            Assert.Throws<ObjectDisposedException>(() => retained.Bind(null!));
        }
        finally
        {
            retained?.Dispose();
        }
    }

    /// <summary>Retirement inside the ownership callback prevents subsequent initialization and remains idempotent.</summary>
    [Fact]
    public void CallbackDisposalPreventsNativeInitialization()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.PreferHardwareThenWarp,
            requestedSceneSampleCount: 1);
        Assert.NotNull(gpu);
        GpuOffscreenSceneTarget12? retained = null;
        var callbacks = 0;
        try
        {
            Assert.Throws<ObjectDisposedException>(() =>
                GpuOffscreenSceneTarget12.CreateRetained(gpu, 7, 9, target =>
                {
                    callbacks++;
                    retained = target;
                    target.Dispose();
                }));

            Assert.Equal(1, callbacks);
            Assert.NotNull(retained);
            Assert.Equal(7, retained.Width);
            Assert.Equal(9, retained.Height);
            Assert.Equal(1, retained.SampleCount);
            Assert.False(retained.IsMsaa);
            Assert.Null(retained.WaterOpaqueSnapshotResource);
            Assert.Null(retained.ResolvedDepthResource);
            retained.Dispose();
            retained.Dispose();
            Assert.Throws<ObjectDisposedException>(() => { _ = retained.DepthResource; });
            Assert.Throws<ObjectDisposedException>(() => retained.ReadbackToBytes());
            Assert.Throws<ObjectDisposedException>(() => retained.Bind(null!));
        }
        finally
        {
            retained?.Dispose();
        }
    }
}
