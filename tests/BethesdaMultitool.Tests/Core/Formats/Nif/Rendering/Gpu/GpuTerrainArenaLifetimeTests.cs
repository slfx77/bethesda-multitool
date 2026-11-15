using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Tests.Helpers;
using Vortice.Direct3D12;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>Checks actual terrain range retirement after native copies complete.</summary>
[Collection(SequentialIntegrationGroup.Name)]
public sealed class GpuTerrainArenaLifetimeTests
{
    /// <summary>A stopped retirement queue rejects the upload before ranges, backing, or staging are acquired.</summary>
    [Fact]
    [Trait("Category", GpuTestGuard.Category)]
    public void StoppedQueueRejectsUploadWithoutAllocatingTerrainResources()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly);
        Assert.NotNull(gpu);
        using var recorder = new GpuCommandRecorder12(gpu);
        using var arena = new GpuTerrainArena12(gpu, blockSize: 65_536);
        using var queue = new GpuDeletionQueue12(2);
        queue.Dispose();
        try
        {
            recorder.BeginFrame();
            Assert.Throws<InvalidOperationException>(() => arena.Upload(
                recorder.CommandList, queue, new byte[17], new byte[3]));
            Assert.Equal(0L, arena.AllocatedBytes);
            Assert.Equal(0, arena.BlockCount);
            Assert.Equal(0L, arena.GetStats().EstimatedBytes);
            Assert.Equal(0L, arena.StagingRing.CapacityBytes);
            Assert.Equal(0L, arena.StagingRing.LiveBytes);
            Assert.Equal(0, arena.PendingCopyCount);
            Assert.Equal(0UL, arena.ReclamationGeneration);
            Assert.Equal(0L, arena.ReleaseEmptyBlocks());
            Assert.Equal(0, queue.GetStats().QueueDepth);
        }
        finally { recorder.Dispose(); }
    }

    /// <summary>Failed callback acquisition stays queued, while successful capture transfers the exact range before native work.</summary>
    [Fact]
    [Trait("Category", GpuTestGuard.Category)]
    public void CallbackFailureRetainsUnpublishedRangeUntilCopyQueueRetirement()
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
            TerrainAllocation12 rejected = default;
            var expected = new InvalidOperationException("Reject provisional ownership.");
            var failure = Assert.Throws<InvalidOperationException>(() => arena.Upload(
                recorder.CommandList, queue, new byte[17], new byte[3], "rejected", provisional =>
                {
                    rejected = provisional;
                    throw expected;
                }));
            Assert.Same(expected, failure);
            Assert.Equal(0UL, rejected.VertexGpuAddress);
            Assert.Equal(0UL, rejected.BlendGpuAddress);
            Assert.Equal(48L, rejected.Allocation.AlignedSize);
            Assert.Equal(48L, arena.AllocatedBytes);
            Assert.Equal(0, arena.BlockCount);
            Assert.Equal(0L, arena.StagingRing.CapacityBytes);
            Assert.Equal(0, arena.PendingCopyCount);
            Assert.Equal(0UL, arena.ReclamationGeneration);
            Assert.Equal(1, queue.GetStats().QueueDepth);

            TerrainAllocation12 retained = default;
            var completed = arena.Upload(recorder.CommandList, queue, new byte[17], new byte[3],
                "retained", provisional => retained = provisional);
            Assert.Equal(completed.Allocation, retained.Allocation);
            Assert.Equal(0UL, retained.VertexGpuAddress);
            Assert.Equal(0UL, retained.BlendGpuAddress);
            Assert.NotEqual(0UL, completed.VertexGpuAddress);
            Assert.Equal(completed.VertexGpuAddress + 32UL, completed.BlendGpuAddress);
            Assert.Equal(17U, retained.VertexBytes);
            Assert.Equal(3U, retained.BlendBytes);
            Assert.Equal("retained", retained.DebugTag);
            Assert.NotEqual(rejected.Allocation.Offset, retained.Allocation.Offset);
            Assert.Equal(96L, arena.AllocatedBytes);
            Assert.Equal(48L, arena.StagingRing.LiveBytes);
            Assert.Equal(1, arena.PendingCopyCount);
            Assert.Equal(2, queue.GetStats().QueueDepth);

            recorder.EndFrame();
            recorder.WaitForGpuIdle();
            queue.Dispose();
            Assert.Equal(48L, arena.AllocatedBytes);
            Assert.Equal(0L, arena.StagingRing.LiveBytes);
            Assert.Equal(0, arena.PendingCopyCount);
            Assert.Equal(0L, arena.ReleaseEmptyBlocks());
            Assert.Equal(0, queue.GetStats().QueueDepth);
            // The provisional token already names the complete owned range; no final GPU view is
            // needed to release it after a later cell-construction failure.
            arena.Free(retained);
            Assert.Equal(0L, arena.AllocatedBytes);
            Assert.True(arena.ReleaseEmptyBlocks() > 0);
            Assert.Equal(0, arena.BlockCount);
            Assert.Equal(0L, arena.GetStats().EstimatedBytes);
        }
        finally
        {
            recorder.Dispose();
            queue.Dispose();
        }
    }

    /// <summary>An early range return cannot release backing still referenced by a recorded upload copy.</summary>
    [Fact]
    [Trait("Category", GpuTestGuard.Category)]
    public void EarlyRangeReturnKeepsBackingUntilCopyTicketRetires()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly);
        Assert.NotNull(gpu);
        const int blockBytes = 65_536;
        var physicalBytes = checked((long)gpu.Device.GetResourceAllocationInfo(
            0, ResourceDescription.Buffer(blockBytes)).SizeInBytes);
        using var recorder = new GpuCommandRecorder12(gpu);
        using var arena = new GpuTerrainArena12(gpu, blockSize: blockBytes);
        using var queue = new GpuDeletionQueue12(2);
        try
        {
            recorder.BeginFrame();
            var allocation = arena.Upload(recorder.CommandList, queue, new byte[17], new byte[3]);
            Assert.Equal(0UL, arena.ReclamationGeneration);
            Assert.Equal(1, arena.PendingCopyCount);
            arena.Free(allocation);
            Assert.Equal(1UL, arena.ReclamationGeneration);
            Assert.Equal(0L, arena.AllocatedBytes);
            Assert.Equal(0L, arena.ReleaseEmptyBlocks());
            Assert.Equal(physicalBytes, arena.GetStats().EstimatedBytes);
            Assert.Equal(1, arena.BlockCount);

            recorder.EndFrame();
            recorder.WaitForGpuIdle();
            // The fence proves safety; the queue still owns the copy hold until its delayed ticket retires.
            queue.Tick();
            Assert.Equal(1, arena.PendingCopyCount);
            Assert.Equal(1UL, arena.ReclamationGeneration);
            Assert.Equal(0L, arena.ReleaseEmptyBlocks());
            Assert.Equal(physicalBytes, arena.GetStats().EstimatedBytes);
            queue.Tick();
            Assert.Equal(0, arena.PendingCopyCount);
            Assert.Equal(2UL, arena.ReclamationGeneration);
            Assert.Equal(0L, arena.StagingRing.LiveBytes);
            Assert.Equal(physicalBytes, arena.ReleaseEmptyBlocks());
            Assert.Equal(0L, arena.GetStats().EstimatedBytes);
            Assert.Equal(0, arena.BlockCount);
            Assert.Equal(0L, arena.ReleaseEmptyBlocks());
        }
        finally
        {
            recorder.Dispose();
            queue.Dispose();
        }
    }

    /// <summary>A surviving range pins its shared block; full retirement releases backing without discarding the stable slot.</summary>
    [Fact]
    [Trait("Category", GpuTestGuard.Category)]
    public void PartialBlockRetirementPreservesBackingAndFullyRetiredSlotCanBeRebacked()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly);
        Assert.NotNull(gpu);
        const int blockBytes = 65_536;
        var physicalBytes = checked((long)gpu.Device.GetResourceAllocationInfo(
            0, ResourceDescription.Buffer(blockBytes)).SizeInBytes);
        using var recorder = new GpuCommandRecorder12(gpu);
        using var arena = new GpuTerrainArena12(gpu, blockSize: blockBytes);
        using var queue = new GpuDeletionQueue12(2);
        try
        {
            recorder.BeginFrame();
            var first = arena.Upload(recorder.CommandList, queue, new byte[17], new byte[3]);
            var second = arena.Upload(recorder.CommandList, queue, new byte[17], new byte[3]);
            Assert.Equal(first.Allocation.BlockIndex, second.Allocation.BlockIndex);
            Assert.NotEqual(first.Allocation.Offset, second.Allocation.Offset);
            Assert.Equal(2, arena.PendingCopyCount);
            Assert.Equal(1, arena.BlockCount);
            recorder.EndFrame();
            recorder.WaitForGpuIdle();
            queue.Tick();
            queue.Tick();
            Assert.Equal(0, arena.PendingCopyCount);

            arena.Free(first);
            Assert.Equal(second.Allocation.AlignedSize, arena.AllocatedBytes);
            Assert.Equal(0L, arena.ReleaseEmptyBlocks());
            Assert.Equal(physicalBytes, arena.GetStats().EstimatedBytes);
            Assert.Equal(1, arena.BlockCount);
            arena.Free(second);
            Assert.Equal(physicalBytes, arena.ReleaseEmptyBlocks());
            Assert.Equal(0L, arena.GetStats().EstimatedBytes);
            Assert.Equal(0, arena.BlockCount);

            recorder.BeginFrame();
            var replacement = arena.Upload(recorder.CommandList, queue, new byte[17], new byte[3]);
            Assert.Equal(first.Allocation.BlockIndex, replacement.Allocation.BlockIndex);
            Assert.Equal(first.Allocation.Offset, replacement.Allocation.Offset);
            Assert.NotEqual(0UL, replacement.VertexGpuAddress);
            Assert.Equal(1, arena.PendingCopyCount);
            Assert.Equal(1, arena.BlockCount);
            Assert.Equal(physicalBytes, arena.GetStats().EstimatedBytes);
            recorder.EndFrame();
            recorder.WaitForGpuIdle();
            queue.Dispose();
            arena.Free(replacement);
            Assert.Equal(0, arena.PendingCopyCount);
            Assert.Equal(physicalBytes, arena.ReleaseEmptyBlocks());
            Assert.Equal(0L, arena.GetStats().EstimatedBytes);
        }
        finally
        {
            recorder.Dispose();
            queue.Dispose();
        }
    }

    /// <summary>A later range-eviction ticket retains backing after the earlier upload-copy ticket has retired.</summary>
    [Fact]
    [Trait("Category", GpuTestGuard.Category)]
    public void LaterDrawEvictionKeepsBackingAfterUploadCopyRetirement()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly);
        Assert.NotNull(gpu);
        const int blockBytes = 65_536;
        var physicalBytes = checked((long)gpu.Device.GetResourceAllocationInfo(
            0, ResourceDescription.Buffer(blockBytes)).SizeInBytes);
        using var recorder = new GpuCommandRecorder12(gpu);
        using var arena = new GpuTerrainArena12(gpu, blockSize: blockBytes);
        using var queue = new GpuDeletionQueue12(2);
        IDisposable? rangeRetirement = null;
        try
        {
            recorder.BeginFrame();
            var allocation = arena.Upload(recorder.CommandList, queue, new byte[17], new byte[3]);
            recorder.EndFrame();
            recorder.WaitForGpuIdle();
            queue.Tick();

            recorder.BeginFrame();
            rangeRetirement = arena.DeferredFreeHandle(allocation);
            queue.EnqueueDispose(rangeRetirement);
            recorder.EndFrame();
            recorder.WaitForGpuIdle();
            queue.Tick();
            Assert.Equal(0, arena.PendingCopyCount);
            Assert.Equal(1UL, arena.ReclamationGeneration);
            Assert.Equal(allocation.Allocation.AlignedSize, arena.AllocatedBytes);
            Assert.Equal(1, queue.GetStats().QueueDepth);
            Assert.Equal(0L, arena.ReleaseEmptyBlocks());
            Assert.Equal(physicalBytes, arena.GetStats().EstimatedBytes);

            queue.Tick();
            Assert.Equal(2UL, arena.ReclamationGeneration);
            Assert.Equal(0L, arena.AllocatedBytes);
            Assert.Equal(0, queue.GetStats().QueueDepth);
            Assert.Equal(physicalBytes, arena.ReleaseEmptyBlocks());
            Assert.Equal(0L, arena.GetStats().EstimatedBytes);
            Assert.Equal(0, arena.BlockCount);
        }
        finally
        {
            recorder.Dispose();
            queue.Dispose();
            rangeRetirement?.Dispose();
        }
    }

    /// <summary>Copy holds belong to their exact blocks, so another block's pending copy cannot pin retired backing.</summary>
    [Fact]
    [Trait("Category", GpuTestGuard.Category)]
    public void RetiredBlockReleasesWhileAnotherBlockCopyRemainsPending()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly);
        Assert.NotNull(gpu);
        const int blockBytes = 65_536;
        var physicalBytes = checked((long)gpu.Device.GetResourceAllocationInfo(
            0, ResourceDescription.Buffer(blockBytes)).SizeInBytes);
        using var recorder = new GpuCommandRecorder12(gpu);
        using var arena = new GpuTerrainArena12(gpu, blockSize: blockBytes);
        using var queue = new GpuDeletionQueue12(2);
        try
        {
            recorder.BeginFrame();
            var first = arena.Upload(recorder.CommandList, queue, new byte[blockBytes], []);
            recorder.EndFrame();
            recorder.WaitForGpuIdle();
            queue.Tick();

            recorder.BeginFrame();
            var second = arena.Upload(recorder.CommandList, queue, new byte[blockBytes], []);
            Assert.NotEqual(first.Allocation.BlockIndex, second.Allocation.BlockIndex);
            Assert.Equal(2, arena.PendingCopyCount);
            Assert.Equal(2, arena.BlockCount);
            arena.Free(first);
            Assert.Equal(0L, arena.ReleaseEmptyBlocks());
            recorder.EndFrame();
            recorder.WaitForGpuIdle();
            queue.Tick();
            Assert.Equal(1, arena.PendingCopyCount);
            Assert.Equal(physicalBytes, arena.ReleaseEmptyBlocks());
            Assert.Equal(physicalBytes, arena.GetStats().EstimatedBytes);
            Assert.Equal(1, arena.BlockCount);

            arena.Free(second);
            Assert.Equal(0L, arena.ReleaseEmptyBlocks());
            queue.Tick();
            Assert.Equal(0, arena.PendingCopyCount);
            Assert.Equal(physicalBytes, arena.ReleaseEmptyBlocks());
            Assert.Equal(0L, arena.GetStats().EstimatedBytes);
            Assert.Equal(0, arena.BlockCount);
        }
        finally
        {
            recorder.Dispose();
            queue.Dispose();
        }
    }

    /// <summary>Staging release handles survive thread rejection and return each FIFO reservation exactly once.</summary>
    [Fact]
    [Trait("Category", GpuTestGuard.Category)]
    public void StagingReleaseRetriesOnOwnerThreadWithoutConsumingTheNextReservation()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly);
        Assert.NotNull(gpu);
        using var ring = new GpuTerrainStagingRing12(gpu);
        Assert.True(ring.TryReserve(17, out var first));
        Assert.True(ring.TryReserve(3, out var second));
        Assert.Same(first.Resource, second.Resource);
        Assert.Equal(0UL, first.Offset);
        Assert.Equal(32UL, second.Offset);
        Assert.Equal(35L, ring.LiveBytes);
        Assert.Equal(2L, ring.ServedCount);
        Assert.Equal(GpuTerrainStagingRing12.MinCapacityBytes, ring.CapacityBytes);

        Exception? failure = null;
        var worker = new Thread(() => failure = Record.Exception(first.Release.Dispose)) { IsBackground = true };
        worker.Start();
        Assert.True(worker.Join(TimeSpan.FromSeconds(10)), "The rejected staging release did not return.");
        Assert.IsType<InvalidOperationException>(failure);
        Assert.Equal(35L, ring.LiveBytes);
        first.Release.Dispose();
        Assert.Equal(18L, ring.LiveBytes);
        first.Release.Dispose();
        Assert.Equal(18L, ring.LiveBytes);
        second.Release.Dispose();
        Assert.Equal(0L, ring.LiveBytes);
        Assert.Equal(0, ring.GetStats().EntryCount);
        ring.Dispose();
        second.Release.Dispose();
        Assert.False(ring.TryReserve(16, out _));
    }

    /// <summary>Owner-thread shutdown may precede retired tickets; their late disposal cannot double-release native backing.</summary>
    [Fact]
    [Trait("Category", GpuTestGuard.Category)]
    public void GpuIdleShutdownAllowsLateUploadAndRangeRetirement()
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
            using var free = arena.DeferredFreeHandle(allocation);
            recorder.EndFrame();
            recorder.WaitForGpuIdle();

            Exception? failure = null;
            var worker = new Thread(() => failure = Record.Exception(arena.Dispose)) { IsBackground = true };
            worker.Start();
            Assert.True(worker.Join(TimeSpan.FromSeconds(10)), "The rejected terrain shutdown did not return.");
            Assert.IsType<InvalidOperationException>(failure);
            Assert.True(arena.GetStats().EstimatedBytes > 0);
            Assert.Equal(48L, arena.StagingRing.LiveBytes);
            Assert.Equal(1, arena.PendingCopyCount);

            arena.Dispose();
            Assert.Equal(0L, arena.GetStats().EstimatedBytes);
            Assert.Equal(0, arena.BlockCount);
            Assert.Equal(0L, arena.StagingRing.CapacityBytes);
            Assert.Equal(0, arena.PendingCopyCount);
            var shutdownGeneration = arena.ReclamationGeneration;
            queue.Dispose();
            free.Dispose();
            free.Dispose();
            arena.Dispose();
            Assert.Equal(shutdownGeneration, arena.ReclamationGeneration);
            Assert.Equal(0L, arena.ReleaseEmptyBlocks());
            Assert.Equal(0, queue.GetStats().QueueDepth);
        }
        finally
        {
            recorder.Dispose();
            queue.Dispose();
        }
    }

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
