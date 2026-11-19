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
        float[] keys = [100, -7, 200, -25, 300, -7, 400, -50];
        int[] order = [1, 3, 5, 7, -1];
        Array.Sort(order, 0, 4, new BlendedOrderComparer { Keys = keys });
        Assert.Equal<int>([7, 3, 1, 5, -1], order);
        Assert.Equal<float>([100, -7, 200, -25, 300, -7, 400, -50], keys);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void EmptyAndSingletonPrefixesNeverReadUnusedIndices(int count)
    {
        int[] order = [5, -1];
        float[] keys = [10, 20, 30, 40, 50, -6];
        Array.Sort(order, 0, count, new BlendedOrderComparer { Keys = keys });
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
        float[] keys = [0, -7, 0, -25, 0, -7, 0, -50];
        byte[] originalDrawable = [0, 1, 0, 0, 0, 1, 0, 1];
        Array.Sort(order, 0, order.Length, new BlendedOrderComparer { Keys = keys });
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
        float[] keys = [-10, -20, -5, -10, -30, -5];
        var below = new List<int>();
        var interleaved = new List<int>();
        var above = new List<int>();
        for (var index = 0; index < x.Length; index++)
        {
            var under = WaterTransparencyPartition.IsWhollyBelow(probe, x[index], 0, top[index], 20);
            var over = !under && WaterTransparencyPartition.IsWhollyAboveAllWater(bottom[index], 20, 12);
            (under ? below : over ? above : interleaved).Add(index);
        }
        var comparer = new BlendedOrderComparer { Keys = keys };
        below.Sort(comparer);
        interleaved.Sort(comparer);
        above.Sort(comparer);
        Assert.Equal<int>([0, 3], below);
        Assert.Equal<int>([4, 1], interleaved);
        Assert.Equal<int>([2, 5], above);
        Assert.Equal(6, below.Concat(interleaved).Concat(above).Distinct().Count());
        Assert.False(WaterTransparencyPartition.IsWhollyAboveAllWater(bottom[2], 20, float.NaN));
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
