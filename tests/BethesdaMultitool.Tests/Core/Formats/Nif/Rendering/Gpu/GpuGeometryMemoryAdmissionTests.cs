using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Resources;
using BethesdaMultitool.Tests.Helpers;
using Vortice.Direct3D12;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>Exercises physical Watch admission through real WARP backing and existing copy-retirement owners.</summary>
[Trait("Category", GpuTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class GpuGeometryMemoryAdmissionTests
{
    /// <summary>A denied oversized request cannot append an allocator slot that poisons a later small exact upload.</summary>
    [Fact]
    public void ColdOversizedDenialLeavesExactSmallUploadAdmissible()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly);
        Assert.NotNull(gpu);
        const int blockBytes = 65_536;
        var physicalBytes = PhysicalBytes(gpu, blockBytes);
        using var arena = new GpuGeometryArena12(gpu, blockSize: blockBytes,
            maximumBackingBytes: physicalBytes);
        arena.SetLiveMemoryAdmission(enabled: true, growthBlocked: true);
        var payload = new object();
        var denial = new GeometryMemoryDenial();
        var before = arena.MemoryAdmissionStamp;
        Assert.False(arena.CanUpload(2 * blockBytes, 0));
        denial.Record(payload, arena.MemoryAdmissionStamp);
        Assert.Equal(before, arena.MemoryAdmissionStamp);
        Assert.True(denial.IsCurrent(payload, arena.MemoryAdmissionStamp));
        arena.SetLiveMemoryAdmission(enabled: true, growthBlocked: true);
        Assert.True(denial.IsCurrent(payload, arena.MemoryAdmissionStamp));
        Assert.Equal(0, arena.BlockCount);
        Assert.Equal(0L, arena.BackingBytes);
        Assert.Equal(0UL, arena.ReclamationGeneration);

        arena.SetLiveMemoryAdmission(enabled: false, growthBlocked: false);
        Assert.False(denial.IsCurrent(payload, arena.MemoryAdmissionStamp));
        var allocation = arena.Upload(new byte[16], []);
        Assert.Equal(0, allocation.Allocation.BlockIndex);
        Assert.Equal(1UL, allocation.Allocation.AllocationId);
        Assert.Equal(physicalBytes, arena.BackingBytes);
        arena.Free(allocation);
        Assert.Equal(physicalBytes, arena.ReleaseEmptyBlocks());
    }

    /// <summary>Logical free bytes do not authorize a fragmented physical birth, while an existing fitting hole remains usable.</summary>
    [Fact]
    public void FragmentedWatchDenialPreservesResidentDataAndRetriesAfterActualRelease()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly);
        Assert.NotNull(gpu);
        const int blockBytes = 65_536;
        var physicalBytes = PhysicalBytes(gpu, blockBytes);
        using var arena = new GpuGeometryArena12(gpu, blockSize: blockBytes);
        var first = arena.Upload(new byte[blockBytes / 2], []);
        var source = new byte[blockBytes / 2];
        Array.Fill(source, (byte)0xA7);
        var survivor = arena.Upload(source, []);
        Assert.True(arena.TryHashRange(survivor, survivor.VertexBufferLocation, survivor.VertexBytes, out var beforeHash));
        arena.Free(first);
        arena.SetLiveMemoryAdmission(enabled: true, growthBlocked: true);
        var payload = new object();
        var denial = new GeometryMemoryDenial();
        var heldStamp = arena.MemoryAdmissionStamp;
        Assert.False(arena.CanUpload(49_152, 0));
        denial.Record(payload, arena.MemoryAdmissionStamp);
        Assert.Equal(heldStamp, arena.MemoryAdmissionStamp);
        Assert.Throws<GpuGeometryMemoryHeldException>(() => arena.Upload(new byte[49_152], []));
        Assert.True(denial.IsCurrent(payload, arena.MemoryAdmissionStamp));
        Assert.Equal(physicalBytes, arena.BackingBytes);
        Assert.True(arena.TryHashRange(survivor, survivor.VertexBufferLocation, survivor.VertexBytes, out var afterHash));
        Assert.Equal(beforeHash, afterHash);

        var reused = arena.Upload(new byte[16_384], []);
        Assert.Equal(first.Allocation.BlockIndex, reused.Allocation.BlockIndex);
        Assert.Equal(first.Allocation.Offset, reused.Allocation.Offset);
        Assert.Equal(physicalBytes, arena.BackingBytes);
        arena.Free(reused);
        arena.Free(survivor);
        Assert.False(denial.IsCurrent(payload, arena.MemoryAdmissionStamp));
        Assert.Equal(physicalBytes, arena.ReleaseEmptyBlocks());
        Assert.True(arena.CanUpload(49_152, 0));
        var replacement = arena.Upload(new byte[49_152], []);
        Assert.Equal(first.Allocation.BlockIndex, replacement.Allocation.BlockIndex);
        Assert.Equal(physicalBytes, arena.BackingBytes);
        arena.Free(replacement);
    }

    /// <summary>A cold DEFAULT hold creates neither backing, staging, queued retirement, nor provisional caller ownership.</summary>
    [Fact]
    public void ColdDefaultHoldDefersBeforeAnyNativeBirthAndExactPassCanProceed()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly);
        Assert.NotNull(gpu);
        using var recorder = new GpuCommandRecorder12(gpu);
        using var arena = new GpuGeometryArena12(gpu, blockSize: 65_536,
            backingMode: GpuGeometryArenaBackingMode.DefaultHeap);
        using var queue = new GpuDeletionQueue12(2);
        try
        {
            recorder.BeginFrame();
            arena.SetLiveMemoryAdmission(enabled: true, growthBlocked: true);
            var captured = false;
            Assert.Throws<GpuGeometryMemoryHeldException>(() => arena.Upload(
                recorder.CommandList, queue, new byte[16], [], retainAllocation: _ => captured = true));
            Assert.False(captured);
            Assert.Equal(0L, arena.BackingBytes);
            Assert.Equal(0L, arena.StagingCapacityBytes);
            Assert.Equal(0L, arena.StagingAllocationBytes);
            Assert.Equal(0, arena.PendingCopyCount);
            Assert.Equal(0, queue.GetStats().QueueDepth);
            Assert.False(arena.MemoryRetirementPending);

            arena.SetLiveMemoryAdmission(enabled: false, growthBlocked: false);
            var allocation = arena.Upload(recorder.CommandList, queue, new byte[16], []);
            Assert.NotEqual(0UL, allocation.VertexBufferLocation);
            Assert.Equal(PhysicalBytes(gpu, 65_536), arena.BackingBytes);
            Assert.Equal(PhysicalBytes(gpu, arena.StagingCapacityBytes), arena.StagingAllocationBytes);
            recorder.EndFrame();
            recorder.WaitForGpuIdle();
            queue.Dispose();
            arena.Free(allocation);
            arena.Dispose();
            Assert.Equal(0L, arena.BackingBytes);
            Assert.Equal(0L, arena.StagingAllocationBytes);
        }
        finally
        {
            recorder.Dispose();
            queue.Dispose();
        }
    }

    /// <summary>Resident DEFAULT backing and an already-retired ring region remain reusable while physical growth is held.</summary>
    [Fact]
    public void ExistingDefaultBlockAndRingSpaceRemainUsableUnderWatch()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly);
        Assert.NotNull(gpu);
        using var recorder = new GpuCommandRecorder12(gpu);
        using var arena = new GpuGeometryArena12(gpu, blockSize: 65_536,
            backingMode: GpuGeometryArenaBackingMode.DefaultHeap);
        using var queue = new GpuDeletionQueue12(2);
        try
        {
            recorder.BeginFrame();
            var first = arena.Upload(recorder.CommandList, queue, new byte[16], []);
            recorder.EndFrame();
            recorder.WaitForGpuIdle();
            queue.Tick();
            queue.Tick();
            var backingBytes = arena.BackingBytes;
            var stagingBytes = arena.StagingAllocationBytes;
            arena.SetLiveMemoryAdmission(enabled: true, growthBlocked: true);

            recorder.BeginFrame();
            Assert.True(arena.CanUpload(16, 0));
            var second = arena.Upload(recorder.CommandList, queue, new byte[16], []);
            Assert.Equal(first.Allocation.BlockIndex, second.Allocation.BlockIndex);
            Assert.Equal(backingBytes, arena.BackingBytes);
            Assert.Equal(stagingBytes, arena.StagingAllocationBytes);
            Assert.Equal(1, arena.PendingCopyCount);
            recorder.EndFrame();
            recorder.WaitForGpuIdle();
            queue.Dispose();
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

    /// <summary>A full ring cannot create held overflow staging, and exact overflow remains charged through actual copy retirement.</summary>
    [Fact]
    public void FullRingHoldAndTransientRetirementUseMeasuredPhysicalCharges()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly);
        Assert.NotNull(gpu);
        using var recorder = new GpuCommandRecorder12(gpu);
        using var arena = new GpuGeometryArena12(gpu, blockSize: 32L * 1024 * 1024,
            backingMode: GpuGeometryArenaBackingMode.DefaultHeap);
        using var queue = new GpuDeletionQueue12(2);
        try
        {
            recorder.BeginFrame();
            var first = arena.Upload(recorder.CommandList, queue, new byte[16], []);
            var fill = new byte[checked((int)GpuGeometryStagingRing12.MinCapacityBytes - 16)];
            var second = arena.Upload(recorder.CommandList, queue, fill, []);
            Assert.Equal(arena.StagingCapacityBytes, arena.StagingLiveBytes);
            var ringBytes = PhysicalBytes(gpu, arena.StagingCapacityBytes);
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

    /// <summary>A cold ring is created at its exact fitting boundary, but never for a request that requires transient staging.</summary>
    /// <param name="requestBytes">Request equal to or just beyond the ring capacity ceiling.</param>
    /// <param name="fits">Whether the first reservation can use a bounded ring.</param>
    [Theory]
    [InlineData(GpuGeometryStagingRing12.MaxCapacityBytes, true)]
    [InlineData(GpuGeometryStagingRing12.MaxCapacityBytes + 16, false)]
    public void ColdRingBirthRequiresARequestThatFits(long requestBytes, bool fits)
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly);
        Assert.NotNull(gpu);
        var admission = new GeometryMemoryAdmission();
        using var ring = new GpuGeometryStagingRing12(gpu, admission, static () => 0);
        Assert.Equal(fits, ring.TryReserve(requestBytes, out var region));
        if (fits)
        {
            Assert.Equal(GpuGeometryStagingRing12.MaxCapacityBytes, ring.CapacityBytes);
            Assert.Equal(requestBytes, ring.LiveBytes);
            Assert.Equal(PhysicalBytes(gpu, requestBytes), admission.StagingBytes);
            // No copy was recorded: this reservation has no GPU consumer and can retire now.
            region.Release.Dispose();
            Assert.Equal(0L, ring.LiveBytes);
        }
        else
        {
            Assert.Equal(0L, ring.CapacityBytes);
            Assert.Equal(0L, ring.LiveBytes);
            Assert.Equal(0L, admission.StagingBytes);
        }
        ring.Dispose();
        Assert.Equal(0L, admission.StagingBytes);
    }

    /// <summary>Reads the native committed buffer footprint rather than inferring physical charge from logical payload bytes.</summary>
    /// <param name="gpu">Actual WARP device used by the tested arena.</param>
    /// <param name="logicalBytes">Buffer extent supplied to the native allocation description.</param>
    /// <returns>The complete device-reported allocation size.</returns>
    private static long PhysicalBytes(GpuDevice12 gpu, long logicalBytes) =>
        checked((long)gpu.Device.GetResourceAllocationInfo(0, ResourceDescription.Buffer((ulong)logicalBytes)).SizeInBytes);
}
