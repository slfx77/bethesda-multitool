using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Water;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

public sealed class BlendedDrawIndexOrderTests
{
    [Fact]
    public void SparseOriginalIndicesUseTheirOwnKeysAndStableRegistrationTies()
    {
        float[] depths = [-100, 7, -200, 25, -300, 7, -400, 50];
        int[] order = [1, 3, 5, 7, -1];
        Sort(depths, order.AsSpan(0, 4));
        Assert.Equal<int>([7, 3, 1, 5, -1], order);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void EmptyAndSingletonPrefixesNeverReadUnusedIndices(int count)
    {
        int[] order = [5, -1];
        float[] depths = [-10, -20, -30, -40, -50, 6];
        Sort(depths, order.AsSpan(0, count));
        Assert.Equal<int>([5, -1], order);
        byte[] mask = count == 0 ? [] : [1];
        var plan = BlendedDrawPriority.PlanNearestBackToFront(mask, 1);
        Assert.Equal(count, plan.SelectedCount);
        Assert.Equal(0, plan.TruncatedCount);
    }

    [Theory]
    [InlineData(0, 4, 0, 3)]
    [InlineData(1, 3, 1, 2)]
    [InlineData(2, 2, 2, 1)]
    [InlineData(3, 0, 3, 0)]
    public void SparseSelectionKeepsNearestCapacityAndQuietFrames(
        int capacity, int first, int selected, int truncated)
    {
        int[] order = [1, 3, 5, 7];
        float[] depths = [0, 7, 0, 25, 0, 7, 0, 50];
        byte[] originalDrawable = [0, 1, 0, 0, 0, 1, 0, 1];
        Sort(depths, order);
        byte[] selectedDrawable = order.Select(index => originalDrawable[index]).ToArray();
        var plan = BlendedDrawPriority.PlanNearestBackToFront(selectedDrawable, capacity);
        Assert.Equal(first, plan.FirstSelected);
        Assert.Equal(selected, plan.SelectedCount);
        Assert.Equal(truncated, plan.TruncatedCount);
        int[] submitted = order.Skip(plan.FirstSelected).Where(index => originalDrawable[index] != 0).ToArray();
        int[] expected = capacity switch { 0 => [], 1 => [5], 2 => [1, 5], _ => [7, 1, 5] };
        Assert.Equal(expected, submitted);
    }

    [Fact]
    public void LocalWaterPartitionsRetainOriginalIndicesAndDisjointStableOrder()
    {
        var probe = new LocalProbe();
        // Original indices 0/3 are below their LOCAL water; 2/5 clear every queued surface.
        float[] x = [0, 1, 0, 1, 0, 0];
        float[] top = [4, 13, 18, 11, 8, 19];
        float[] bottom = [2, 9, 16, 9, 2, 17];
        float[] depths = [10, 20, 5, 10, 30, 5];
        var below = new List<int>();
        var interleaved = new List<int>();
        var above = new List<int>();
        for (var index = 0; index < x.Length; index++)
        {
            var under = WaterTransparencyPartition.IsWhollyBelow(probe, x[index], 0, top[index], 20);
            var over = !under && WaterTransparencyPartition.IsWhollyAboveAllWater(bottom[index], 20, 12);
            (under ? below : over ? above : interleaved).Add(index);
        }
        Sort(depths, CollectionsMarshal.AsSpan(below));
        Sort(depths, CollectionsMarshal.AsSpan(interleaved));
        Sort(depths, CollectionsMarshal.AsSpan(above));
        Assert.Equal<int>([0, 3], below);
        Assert.Equal<int>([4, 1], interleaved);
        Assert.Equal<int>([2, 5], above);
        Assert.Equal(6, below.Concat(interleaved).Concat(above).Distinct().Count());
        Assert.False(WaterTransparencyPartition.IsWhollyAboveAllWater(bottom[2], 20, float.NaN));
    }

    [Fact]
    public void PackedDepthMatchesFloatOrderAndWaterDepthAcrossTheFloatDomain()
    {
        float[] depths =
        [
            -0f, float.PositiveInfinity, float.MaxValue, -float.Epsilon, float.NaN, -float.MaxValue,
            float.Epsilon, 0f, -7, float.NegativeInfinity, 7, 7, 1, MathF.BitIncrement(1)
        ];
        var order = Enumerable.Range(0, depths.Length).Reverse().ToArray();
        var expected = order.OrderByDescending(i => float.IsFinite(depths[i]) ? depths[i] : float.PositiveInfinity)
            .ThenBy(i => i).ToArray();
        Sort(depths, order);
        Assert.Equal(expected, order);
    }

    /// <summary>
    ///     From <see cref="BlendedDrawDepthOrder.RadixThreshold" /> keys on the order is found by counting digits. It
    ///     must be the sequence a comparison sort gives, for depths that repeat, for depths of both signs and for
    ///     keys that share whole digits (every depth equal).
    /// </summary>
    [Theory]
    [InlineData(BlendedDrawDepthOrder.RadixThreshold - 1, 977)]
    [InlineData(BlendedDrawDepthOrder.RadixThreshold, 977)]
    [InlineData(BlendedDrawDepthOrder.RadixThreshold + 1, 13)]
    [InlineData(60_000, 4_001)]
    [InlineData(4_096, 1)]
    public void ManyDrawsSortAsAComparisonSortWould(int count, int distinctDepths)
    {
        var keys = new ulong[count];
        var state = 0x9E3779B9u;
        for (var i = 0; i < count; i++)
        {
            // A fixed sequence (xorshift), so the case is the same on every run.
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            var depth = distinctDepths == 1 ? 512f : ((int)(state % (uint)distinctDepths) - (distinctDepths / 2)) * 3.25f;
            keys[i] = BlendedDrawDepthOrder.Pack(depth, i);
        }

        var expected = (ulong[])keys.Clone();
        Array.Sort(expected);
        var order = new int[count];
        BlendedDrawDepthOrder.Sort(keys, order);

        Assert.Equal(expected, keys);
        Assert.Equal(expected.Select(key => unchecked((int)key)), order);
    }

    private static void Sort(float[] depths, Span<int> order)
    {
        var packed = new ulong[order.Length];
        for (var i = 0; i < order.Length; i++)
        {
            packed[i] = BlendedDrawDepthOrder.Pack(depths[order[i]], order[i]);
        }
        BlendedDrawDepthOrder.Sort(packed, order);
        for (var i = 0; i < order.Length; i++)
        {
            var depth = depths[order[i]];
            Assert.Equal(float.IsFinite(depth) ? depth : float.PositiveInfinity, BlendedDrawDepthOrder.Depth(packed[i]));
        }
    }

    private sealed class LocalProbe : IWaterHeightProbe
    {
        public bool TryGetWaterHeightAt(float worldX, float worldY, out float height)
        {
            height = worldX == 0 ? 5 : 12;
            return true;
        }
    }
}
