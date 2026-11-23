using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Materials;

public sealed class BlendedDrawPriorityTests
{
    [Theory]
    [InlineData(2, 2, 2, 1)]
    [InlineData(1, 3, 1, 2)]
    [InlineData(0, 4, 0, 3)]
    public void CapacityPressure_SelectsNearestDrawableSuffix(
        int capacity,
        int expectedFirst,
        int expectedSelected,
        int expectedTruncated)
    {
        byte[] drawable = [1, 0, 1, 1]; // farthest -> nearest

        var plan = BlendedDrawPriority.PlanNearestBackToFront(drawable, capacity);

        Assert.Equal(expectedFirst, plan.FirstSelected);
        Assert.Equal(expectedSelected, plan.SelectedCount);
        Assert.Equal(expectedTruncated, plan.TruncatedCount);
    }

    [Fact]
    public void QuietFrames_ConsumeNoCapacityOrTelemetry()
    {
        byte[] drawable = [0, 0, 0];

        var plan = BlendedDrawPriority.PlanNearestBackToFront(drawable, 0);

        Assert.Equal(drawable.Length, plan.FirstSelected);
        Assert.Equal(0, plan.SelectedCount);
        Assert.Equal(0, plan.TruncatedCount);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(1024u)]
    [InlineData(1536u)]
    [InlineData(1792u)]
    public void ContiguousAddressesMatchIndividualNearestFirstReservations(uint reservedTail)
    {
        const uint ringBytes = 2048;
        const uint initial = 33;
        const uint slot = BlendedConstantReservations.SlotBytes;
        byte[] drawable = [1, 1, 0, 1, 0, 1];
        var stale = new GpuRingBuffer12.RingAllocation(1, 1, 1, 1);
        var actual = Enumerable.Repeat(stale, drawable.Length).ToArray();
        var capacity = BlendedDrawPriority.CountAlignedAllocations(initial, ringBytes - reservedTail, slot, slot);
        var plan = BlendedDrawPriority.PlanNearestBackToFront(drawable, capacity);
        var blockEnd = initial;
        var block = default(GpuRingBuffer12.RingAllocation);
        if (plan.SelectedCount > 0)
        {
            var bytes = (uint)plan.SelectedCount * slot;
            Assert.True(GpuRingBuffer12.TryPlanAllocation(initial, ringBytes, reservedTail, bytes, slot,
                out var offset, out blockEnd));
            block = Allocation(offset, bytes);
        }

        BlendedConstantReservations.AssignNearestFirst(block, drawable.AsSpan(plan.FirstSelected),
            actual.AsSpan(plan.FirstSelected));
        var individualEnd = initial;
        for (var i = drawable.Length - 1; i >= 0; i--)
        {
            if (drawable[i] != 0 && GpuRingBuffer12.TryPlanAllocation(individualEnd, ringBytes, reservedTail,
                    slot, slot, out var offset, out var next))
            {
                Assert.Equal(Allocation(offset, slot), actual[i]);
                individualEnd = next;
            }
            else
            {
                Assert.Equal(i < plan.FirstSelected ? stale : default, actual[i]);
            }
        }
        Assert.Equal(individualEnd, blockEnd);

        static GpuRingBuffer12.RingAllocation Allocation(uint offset, uint size) =>
            new((nint)(4096 + offset), 8192UL + offset, size, offset);
    }

    [Theory]
    [InlineData(0u, 1024u, 240u, 256u, 4)]
    [InlineData(1u, 1024u, 240u, 256u, 3)]
    [InlineData(768u, 1024u, 240u, 256u, 1)]
    [InlineData(769u, 1024u, 240u, 256u, 0)]
    public void AlignedCapacity_MatchesRingBumpLayout(
        uint current,
        uint total,
        uint size,
        uint alignment,
        int expected)
    {
        Assert.Equal(
            expected,
            BlendedDrawPriority.CountAlignedAllocations(current, total, size, alignment));
    }
}
