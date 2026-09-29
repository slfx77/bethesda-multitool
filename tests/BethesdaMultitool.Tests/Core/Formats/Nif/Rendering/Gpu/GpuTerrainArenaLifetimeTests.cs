using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>Checks actual terrain range retirement after native copies complete.</summary>
[Collection(SequentialIntegrationGroup.Name)]
public sealed class GpuTerrainArenaLifetimeTests
{
    /// <summary>A rejected foreign-thread release retains the range for owner-thread retry and cannot double-return it.</summary>
    [Fact]
    [Trait("Category", GpuTestGuard.Category)]
    public void DeferredRangeReleaseRetriesAfterWrongThreadAndTransfersOnceToStoppedQueue()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly);
        Assert.NotNull(gpu);
        using var recorder = new GpuCommandRecorder12(gpu);
        using var arena = new GpuTerrainArena12(gpu, blockSize: 65_536);
        using var queue = new GpuDeletionQueue12(2);
        try
        {
            recorder.BeginFrame();
            var allocation = arena.Upload(recorder.CommandList, queue, new byte[17], new byte[3]);
            recorder.EndFrame();
            recorder.WaitForGpuIdle();
            queue.Dispose(); // Retire staging; subsequent admission releases synchronously.
            var chargedBytes = allocation.Allocation.AlignedSize;
            Assert.Equal(chargedBytes, arena.AllocatedBytes);
            using var handle = arena.DeferredFreeHandle(allocation);

            Exception? failure = null;
            var worker = new Thread(() => failure = Record.Exception(handle.Dispose)) { IsBackground = true };
            worker.Start();
            Assert.True(worker.Join(TimeSpan.FromSeconds(10)), "The rejected terrain release did not return.");
            Assert.IsType<InvalidOperationException>(failure);
            Assert.Equal(chargedBytes, arena.AllocatedBytes);
            queue.EnqueueDispose(handle);
            Assert.Equal(0L, arena.AllocatedBytes);
            queue.EnqueueDispose(handle);
            handle.Dispose();
            Assert.Equal(0L, arena.AllocatedBytes);
            Assert.Equal(0, queue.GetStats().QueueDepth);
        }
        finally
        {
            // Native resources remain owned until submitted or abandoned recording has retired.
            recorder.Dispose();
            queue.Dispose();
        }
    }
}
