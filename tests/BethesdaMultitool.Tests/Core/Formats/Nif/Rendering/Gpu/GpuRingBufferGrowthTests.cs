using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>How a frame slot's upload buffer grows from what it commits first to its limit.</summary>
[Collection(SequentialIntegrationGroup.Name)]
public sealed class GpuRingBufferGrowthTests
{
    private const uint KiB = 1024;

    /// <summary>Doubled until the need fits, never past the limit, and unchanged when it already fits.</summary>
    [Theory]
    [InlineData(32u, 256u, 33u, 64u)]
    [InlineData(32u, 256u, 200u, 256u)]
    [InlineData(32u, 200u, 130u, 200u)]
    [InlineData(64u, 256u, 64u, 64u)]
    [InlineData(32u, uint.MaxValue, 0x8000_0001u, uint.MaxValue)]
    public void CapacityDoublesUpToTheLimit(uint capacity, uint maximum, uint needed, uint expected)
    {
        Assert.Equal(expected, GpuRingBuffer12.PlanCapacity(capacity, maximum, needed));
    }

    /// <summary>
    ///     A frame that outgrows its buffer keeps what it already wrote where it wrote it, goes on at the next offset in
    ///     a larger buffer, and still stops at the limit. The next frame in the slot drops the old buffer, and the other
    ///     slot starts its own next frame at the larger size.
    /// </summary>
    [Fact]
    [Trait("Category", GpuTestGuard.Category)]
    public void AFrameKeepsItsAllocationsWhenItsSlotGrows()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly)!;
        Assert.NotNull(gpu);
        using var ring = new GpuRingBuffer12(gpu, 2, 512 * KiB, 64 * KiB);
        Assert.Equal(2 * 64 * KiB, ring.CommittedBytes);

        ring.ResetFrame(0);
        var first = ring.Allocate(0, 48 * KiB);
        Marshal.WriteInt32(first.CpuPtr, 0x11223344);
        var second = ring.Allocate(0, 100 * KiB);
        Marshal.WriteInt32(second.CpuPtr, 0x55667788);

        Assert.Equal(48 * KiB, second.ByteOffset);
        Assert.NotSame(first.Buffer, second.Buffer);
        Assert.Equal(first.Buffer!.GPUVirtualAddress, first.GpuAddress);
        Assert.Equal(second.Buffer!.GPUVirtualAddress + second.ByteOffset, second.GpuAddress);
        Assert.Equal(0x11223344, Marshal.ReadInt32(first.CpuPtr));
        Assert.Equal((64 + 64 + 256) * KiB, ring.CommittedBytes);

        Assert.True(ring.TryReserveTail(64 * KiB));
        Assert.False(ring.TryAllocate(0, 301 * KiB, out _));
        Assert.Equal(148 * KiB, ring.CurrentFrameBytes);
        Assert.True(ring.TryAllocate(0, 300 * KiB, out _));
        Assert.Equal((64 + 64 + 256 + 512) * KiB, ring.CommittedBytes);

        ring.ResetFrame(1);
        Assert.Equal((64 + 256 + 512 + 512) * KiB, ring.CommittedBytes);
        ring.ResetFrame(0);
        Assert.Equal(2 * 512 * KiB, ring.CommittedBytes);
        Assert.Equal(0u, ring.Allocate(0, KiB).ByteOffset);
        Assert.Equal(512 * KiB, ring.BytesPerFrame);
    }
}
