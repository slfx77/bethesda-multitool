using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Resources;
using BethesdaMultitool.Tests.Helpers;
using Vortice.Direct3D12;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>Checks terrain physical admission using actual WARP allocations and the existing copy-retirement queue.</summary>
[Trait("Category", GpuTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class GpuTerrainMemoryAdmissionTests
{
    /// <summary>A cold hold leaves native backing, staging, retirement tickets, and provisional ownership untouched.</summary>
    [Fact]
    public void ColdHoldDefersBeforeAnyNativeBirthAndExactPassCanProceed()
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
            arena.SetLiveMemoryAdmission(enabled: true, growthBlocked: true);
            var stamp = arena.MemoryAdmissionStamp;
            Assert.False(arena.CanUpload(131_072, 0));
            var captured = false;
            Assert.Throws<GpuGeometryMemoryHeldException>(() => arena.Upload(
                recorder.CommandList, queue, new byte[17], new byte[3], retainAllocation: _ => captured = true));
            Assert.False(captured);
            Assert.Equal(stamp, arena.MemoryAdmissionStamp);
            Assert.Equal(0L, arena.AllocatedBytes);
            Assert.Equal(0, arena.BlockCount);
            Assert.Equal(0L, arena.GetStats().EstimatedBytes);
            Assert.Equal(0L, arena.StagingRing.BackingBytes);
            Assert.Equal(0L, arena.StagingAllocationBytes);
            Assert.Equal(0, arena.PendingCopyCount);
            Assert.Equal(0, queue.GetStats().QueueDepth);
            Assert.False(arena.MemoryRetirementPending);

            arena.SetLiveMemoryAdmission(enabled: false, growthBlocked: false);
            Assert.NotEqual(stamp, arena.MemoryAdmissionStamp);
            var allocation = arena.Upload(recorder.CommandList, queue, new byte[17], new byte[3]);
            Assert.Equal(0, allocation.Allocation.BlockIndex);
            Assert.Equal(1UL, allocation.Allocation.AllocationId);
            Assert.NotEqual(0UL, allocation.VertexGpuAddress);
            Assert.Equal(allocation.VertexGpuAddress + 32UL, allocation.BlendGpuAddress);
            Assert.Equal(48L, arena.AllocatedBytes);
            Assert.Equal(PhysicalBytes(gpu, 65_536), arena.GetStats().EstimatedBytes);
            Assert.Equal(PhysicalBytes(gpu, arena.StagingRing.CapacityBytes), arena.StagingAllocationBytes);
            recorder.EndFrame();
            recorder.WaitForGpuIdle();
            queue.Dispose();
            arena.Free(allocation);
            arena.Dispose();
            Assert.Equal(0L, arena.GetStats().EstimatedBytes);
            Assert.Equal(0L, arena.StagingAllocationBytes);
        }
        finally
        {
            recorder.Dispose();
            queue.Dispose();
        }
    }

    /// <summary>Available staging cannot bypass a fragmented backing hold; fitting holes and returned backing remain usable.</summary>
    [Fact]
    public void FragmentedBackingDenialRetriesAfterActualCapacityReturns()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly);
        Assert.NotNull(gpu);
        const int blockBytes = 65_536;
        var physicalBytes = PhysicalBytes(gpu, blockBytes);
        using var recorder = new GpuCommandRecorder12(gpu);
        using var arena = new GpuTerrainArena12(gpu, blockSize: blockBytes);
        using var queue = new GpuDeletionQueue12(2);
        try
        {
            recorder.BeginFrame();
            var first = arena.Upload(recorder.CommandList, queue, new byte[blockBytes / 2], []);
            var survivor = arena.Upload(recorder.CommandList, queue, new byte[blockBytes / 2], []);
            recorder.EndFrame();
            recorder.WaitForGpuIdle();
            queue.Tick();
            queue.Tick();
            arena.Free(first);
            arena.SetLiveMemoryAdmission(enabled: true, growthBlocked: true);
            var stagingBytes = arena.StagingAllocationBytes;
            var payload = new object();
            var denial = new GeometryMemoryDenial();
            var heldStamp = arena.MemoryAdmissionStamp;
            Assert.True(arena.StagingRing.CanReserveExisting(49_152));
            Assert.False(arena.CanUpload(49_152, 0));
            denial.Record(payload, heldStamp);

            recorder.BeginFrame();
            Assert.Throws<GpuGeometryMemoryHeldException>(() => arena.Upload(
                recorder.CommandList, queue, new byte[49_152], []));
            Assert.True(denial.IsCurrent(payload, arena.MemoryAdmissionStamp));
            Assert.Equal(0, queue.GetStats().QueueDepth);
            Assert.Equal(survivor.Allocation.AlignedSize, arena.AllocatedBytes);
            Assert.Equal(physicalBytes, arena.GetStats().EstimatedBytes);
            Assert.Equal(stagingBytes, arena.StagingAllocationBytes);

            Assert.True(arena.CanUpload(16_384, 0));
            var reused = arena.Upload(recorder.CommandList, queue, new byte[16_384], []);
            Assert.Equal(first.Allocation.BlockIndex, reused.Allocation.BlockIndex);
            Assert.Equal(first.Allocation.Offset, reused.Allocation.Offset);
            Assert.Equal(physicalBytes, arena.GetStats().EstimatedBytes);
            recorder.EndFrame();
            recorder.WaitForGpuIdle();
            queue.Tick();
            queue.Tick();
            arena.Free(reused);
            arena.Free(survivor);
            Assert.False(denial.IsCurrent(payload, arena.MemoryAdmissionStamp));
            Assert.Equal(physicalBytes, arena.ReleaseEmptyBlocks());
            Assert.Equal(0L, arena.GetStats().EstimatedBytes);
            Assert.Equal(stagingBytes, arena.StagingAllocationBytes);

            recorder.BeginFrame();
            Assert.True(arena.CanUpload(49_152, 0));
            var replacement = arena.Upload(recorder.CommandList, queue, new byte[49_152], []);
            Assert.Equal(first.Allocation.BlockIndex, replacement.Allocation.BlockIndex);
            Assert.Equal(physicalBytes, arena.GetStats().EstimatedBytes);
            Assert.Equal(stagingBytes, arena.StagingAllocationBytes);
            recorder.EndFrame();
            recorder.WaitForGpuIdle();
            queue.Dispose();
            arena.Free(replacement);
        }
        finally
        {
            recorder.Dispose();
            queue.Dispose();
        }
    }

    /// <summary>A held terrain arena can reuse both resident backing and a retired staging region without new physical charge.</summary>
    [Fact]
    public void ExistingBlockAndRingSpaceRemainUsableUnderWatch()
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
            var first = arena.Upload(recorder.CommandList, queue, new byte[17], new byte[3]);
            recorder.EndFrame();
            recorder.WaitForGpuIdle();
            queue.Tick();
            queue.Tick();
            var backingBytes = arena.GetStats().EstimatedBytes;
            var stagingBytes = arena.StagingAllocationBytes;
            arena.SetLiveMemoryAdmission(enabled: true, growthBlocked: true);

            recorder.BeginFrame();
            Assert.True(arena.CanUpload(17, 3));
            var second = arena.Upload(recorder.CommandList, queue, new byte[17], new byte[3]);
            Assert.Equal(first.Allocation.BlockIndex, second.Allocation.BlockIndex);
            Assert.NotEqual(first.Allocation.Offset, second.Allocation.Offset);
            Assert.Equal(backingBytes, arena.GetStats().EstimatedBytes);
            Assert.Equal(stagingBytes, arena.StagingAllocationBytes);
            Assert.Equal(1, arena.PendingCopyCount);
            Assert.True(arena.MemoryRetirementPending);
            recorder.EndFrame();
            recorder.WaitForGpuIdle();
            queue.Dispose();
            Assert.False(arena.MemoryRetirementPending);
            arena.Free(first);
            arena.Free(second);
            arena.Dispose();
            Assert.Equal(0L, arena.StagingAllocationBytes);
        }
        finally
        {
            recorder.Dispose();
            queue.Dispose();
        }
    }

    /// <summary>Held overflow stays pending without birth, and exact transient staging remains charged until actual queue retirement.</summary>
    [Fact]
    public void FullRingHoldAndTransientRetirementUseMeasuredPhysicalCharges()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly);
        Assert.NotNull(gpu);
        using var recorder = new GpuCommandRecorder12(gpu);
        using var arena = new GpuTerrainArena12(gpu, blockSize: 8L * 1024 * 1024);
        using var queue = new GpuDeletionQueue12(2);
        try
        {
            recorder.BeginFrame();
            var first = arena.Upload(recorder.CommandList, queue, new byte[16], []);
            var fill = new byte[checked((int)GpuTerrainStagingRing12.MinCapacityBytes - 16)];
            var second = arena.Upload(recorder.CommandList, queue, fill, []);
            Assert.Equal(arena.StagingRing.CapacityBytes, arena.StagingRing.LiveBytes);
            var ringBytes = PhysicalBytes(gpu, arena.StagingRing.CapacityBytes);
            Assert.Equal(ringBytes, arena.StagingRing.BackingBytes);
            Assert.Equal(ringBytes, arena.StagingAllocationBytes);
            arena.SetLiveMemoryAdmission(enabled: true, growthBlocked: true);
            Assert.False(arena.CanUpload(16, 0));
            var pendingTickets = queue.GetStats().QueueDepth;
            Assert.Throws<GpuGeometryMemoryHeldException>(() => arena.Upload(
                recorder.CommandList, queue, new byte[16], []));
            Assert.Equal(pendingTickets, queue.GetStats().QueueDepth);
            Assert.Equal(ringBytes, arena.StagingAllocationBytes);

            arena.SetLiveMemoryAdmission(enabled: false, growthBlocked: false);
            var transient = arena.Upload(recorder.CommandList, queue, new byte[16], []);
            var transientBytes = PhysicalBytes(gpu, 16);
            Assert.Equal(ringBytes + transientBytes, arena.StagingAllocationBytes);
            Assert.True(arena.MemoryRetirementPending);
            arena.SetLiveMemoryAdmission(enabled: true, growthBlocked: true);
            var heldStamp = arena.MemoryAdmissionStamp;
            recorder.EndFrame();
            recorder.WaitForGpuIdle();
            Assert.Equal(ringBytes + transientBytes, arena.StagingAllocationBytes);
            queue.Tick();
            Assert.Equal(ringBytes + transientBytes, arena.StagingAllocationBytes);
            queue.Tick();
            Assert.Equal(ringBytes, arena.StagingAllocationBytes);
            Assert.Equal(0, arena.PendingCopyCount);
            Assert.False(arena.MemoryRetirementPending);
            Assert.NotEqual(heldStamp, arena.MemoryAdmissionStamp);
            Assert.True(arena.CanUpload(16, 0));
            arena.Free(first);
            arena.Free(second);
            arena.Free(transient);
            arena.ReleaseEmptyBlocks();
            arena.Dispose();
            Assert.Equal(0L, arena.StagingAllocationBytes);
        }
        finally
        {
            recorder.Dispose();
            queue.Dispose();
        }
    }

    /// <summary>A cold ring is born only when the first request fits its unchanged capacity ceiling.</summary>
    /// <param name="requestBytes">Request at or just beyond the ring ceiling.</param>
    /// <param name="fits">Whether a ring reservation can serve the request.</param>
    [Theory]
    [InlineData(GpuTerrainStagingRing12.MaxCapacityBytes, true)]
    [InlineData(GpuTerrainStagingRing12.MaxCapacityBytes + 16, false)]
    public void ColdRingBirthRequiresARequestThatFits(long requestBytes, bool fits)
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly);
        Assert.NotNull(gpu);
        var admission = new GeometryMemoryAdmission();
        using var ring = new GpuTerrainStagingRing12(gpu, admission, static () => 0);
        var reserved = ring.TryReserve(requestBytes, out var region);
        using var release = region.Release;
        Assert.Equal(fits, reserved);
        if (fits)
        {
            Assert.Equal(GpuTerrainStagingRing12.MaxCapacityBytes, ring.CapacityBytes);
            Assert.Equal(requestBytes, ring.LiveBytes);
            Assert.Equal(PhysicalBytes(gpu, requestBytes), ring.BackingBytes);
            // Ring backing belongs to NativeBufferBlocks; the ledger reserves transient staging only.
            Assert.Equal(0L, admission.StagingBytes);
            var generation = ring.ReclamationGeneration;
            Assert.NotNull(release);
            release.Dispose();
            Assert.Equal(0L, ring.LiveBytes);
            Assert.NotEqual(generation, ring.ReclamationGeneration);
        }
        else
        {
            Assert.Null(release);
            Assert.Equal(0L, ring.CapacityBytes);
            Assert.Equal(0L, ring.BackingBytes);
            Assert.Equal(0L, ring.LiveBytes);
            Assert.Equal(0L, admission.StagingBytes);
        }
        ring.Dispose();
        Assert.Equal(0L, ring.BackingBytes);
        Assert.Equal(0L, admission.StagingBytes);
    }

    /// <summary>Reads the complete committed footprint from the actual device.</summary>
    /// <param name="gpu">WARP device used by the tested terrain arena.</param>
    /// <param name="logicalBytes">Logical buffer extent.</param>
    /// <returns>Device-reported allocation bytes including native alignment.</returns>
    private static long PhysicalBytes(GpuDevice12 gpu, long logicalBytes) =>
        checked((long)gpu.Device.GetResourceAllocationInfo(0, ResourceDescription.Buffer((ulong)logicalBytes)).SizeInBytes);
}
