using System.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>Assigns one aligned per-draw constant buffer to each selected transparent placement.</summary>
internal static class BlendedConstantReservations
{
    internal const uint SlotBytes = GpuRingBuffer12.CbAlignment;

    /// <summary>Returns the first sorted draw admitted under the ring's current limit, preserving its reserved tail.</summary>
    internal static int Reserve(GpuRingBuffer12 ring, int frameIndex, ReadOnlySpan<byte> drawable,
        Span<GpuRingBuffer12.RingAllocation> reservations, out int truncated)
    {
        var capacity = BlendedDrawPriority.CountAlignedAllocations(
            ring.CurrentFrameBytes, ring.AllocationLimitBytes, SlotBytes, GpuRingBuffer12.CbAlignment);
        var plan = BlendedDrawPriority.PlanNearestBackToFront(drawable, capacity);
        truncated = plan.TruncatedCount;
        if (plan.SelectedCount == 0) return drawable.Length;

        var byteCount = checked((uint)plan.SelectedCount * SlotBytes);
        if (ring.TryAllocate(frameIndex, byteCount, out var block))
        {
            AssignNearestFirst(block, drawable[plan.FirstSelected..], reservations[plan.FirstSelected..]);
            return plan.FirstSelected;
        }

        // A failed bulk allocation leaves the ring untouched. If its limit changed, grant
        // individual slots starting with the nearest draw, as in the ordinary capacity plan.
        var firstReserved = drawable.Length;
        truncated += plan.SelectedCount;
        for (var i = drawable.Length - 1; i >= plan.FirstSelected; i--)
        {
            if (drawable[i] == 0)
            {
                reservations[i] = default;
                continue;
            }
            if (!ring.TryAllocate(frameIndex, SlotBytes, out reservations[i])) break;
            firstReserved = i;
            truncated--;
        }
        return firstReserved;
    }

    /// <summary>The first CPU and GPU addresses belong to the nearest eligible draw, last in draw order.</summary>
    internal static void AssignNearestFirst(
        GpuRingBuffer12.RingAllocation block,
        ReadOnlySpan<byte> drawable,
        Span<GpuRingBuffer12.RingAllocation> reservations)
    {
        uint offset = 0;
        for (var i = drawable.Length - 1; i >= 0; i--)
        {
            if (drawable[i] == 0)
            {
                reservations[i] = default;
                continue;
            }

            reservations[i] = new GpuRingBuffer12.RingAllocation(
                block.CpuPtr + checked((nint)offset), block.GpuAddress + offset,
                SlotBytes, block.ByteOffset + offset);
            offset += SlotBytes;
        }
        Debug.Assert(offset == block.Size);
    }
}
