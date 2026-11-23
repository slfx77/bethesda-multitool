using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Lighting;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Lighting;

public sealed class PlacedLightSelectionAllocationTests
{
    [Theory]
    [InlineData(0, false)]
    [InlineData(16, false)]
    [InlineData(16, true)]
    public void RepeatedWithinBudgetGatherDoesNotAllocate(int count, bool useList)
    {
        var lights = new PlacedLight[count];
        for (var i = 0; i < count; i++)
        {
            lights[i] = Light((uint)(count - i), i);
        }

        IReadOnlyList<PlacedLight> source = useList ? lights.ToList() : lights;
        var enabledOverrides = new ReferenceEnabledOverrideStore();
        var destination = new List<PlacedLight>(16);
        var scratch = new List<PlacedLight>(16);

        // Warm the same branch and collection capacities before measuring recurring work.
        for (var i = 0; i < 64; i++)
        {
            Gather(source, enabledOverrides, destination, scratch, i);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 256; i++)
        {
            Gather(source, enabledOverrides, destination, scratch, i);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
        Assert.Equal(lights, destination);
    }

    [Fact]
    public void CappedCellsUseTheCurrentCameraWithoutChangingEarlierDestinations()
    {
        PlacedLight[] source = [Light(30, 9), Light(20, 1), Light(10, -1)];
        var enabledOverrides = new ReferenceEnabledOverrideStore();
        var destination = new List<PlacedLight>();
        var scratch = new List<PlacedLight>();

        Assert.Equal(1, PlacedLightSelector.AppendNearest(source, Vector3.Zero, 2,
            enabledOverrides, false, destination, scratch));
        Assert.Equal(1, PlacedLightSelector.AppendNearest(source, new Vector3(10, 0, 0), 2,
            enabledOverrides, false, destination, scratch));

        Assert.Collection(destination,
            light => Assert.Equal(10u, light.FormId),
            light => Assert.Equal(20u, light.FormId),
            light => Assert.Equal(30u, light.FormId),
            light => Assert.Equal(20u, light.FormId));
        Assert.Collection(source,
            light => Assert.Equal(30u, light.FormId),
            light => Assert.Equal(20u, light.FormId),
            light => Assert.Equal(10u, light.FormId));
    }

    [Fact]
    public void FrameCapUsesTheCurrentCameraOnEachCall()
    {
        var left = new List<PlacedLight>();
        for (var i = 0; i <= PlacedLightFrameBudget.MaxPerFrame; i++)
        {
            left.Add(Light((uint)i, i));
        }

        var right = new List<PlacedLight>(left);
        Assert.Equal(1, PlacedLightFrameBudget.ClipToFrameBudget(left, Vector3.Zero));
        Assert.Equal(1, PlacedLightFrameBudget.ClipToFrameBudget(right, new Vector3(64, 0, 0)));
        Assert.Equal(0u, left[0].FormId);
        Assert.Equal(63u, left[^1].FormId);
        Assert.Equal(64u, right[0].FormId);
        Assert.Equal(1u, right[^1].FormId);
    }

    private static void Gather(IReadOnlyList<PlacedLight> source,
        ReferenceEnabledOverrideStore enabledOverrides, List<PlacedLight> destination,
        List<PlacedLight> scratch, int cameraX)
    {
        destination.Clear();
        var camera = new Vector3(cameraX, 0, 0);
        PlacedLightSelector.AppendNearest(source, camera, 16, enabledOverrides, false, destination, scratch);
        PlacedLightFrameBudget.ClipToFrameBudget(destination, camera);
    }

    private static PlacedLight Light(uint formId, float x)
    {
        return new PlacedLight
        {
            FormId = formId,
            Position = new Vector3(x, 0, 0),
            Radius = 256,
            Color = Vector3.One,
            Intensity = 1
        };
    }
}
