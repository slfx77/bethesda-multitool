using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Scene;

/// <summary>
///     The world Z band of placed meshes that a tolerant build publishes and fits its shadow cascades to.
/// </summary>
public sealed class SceneZExtentAccumulatorTests
{
    private static readonly Vector3 BoxMin = new(-1f, -1f, -2f);
    private static readonly Vector3 BoxMax = new(1f, 1f, 3f);

    [Fact]
    public void An_empty_accumulator_has_no_extent()
    {
        Assert.Null(new SceneZExtentAccumulator().Extent);
    }

    [Fact]
    public void The_identity_keeps_the_local_band()
    {
        var accumulator = new SceneZExtentAccumulator();
        accumulator.Add(BoxMin, BoxMax, Matrix4x4.Identity);

        AssertExtent(-2f, 3f, accumulator);
    }

    [Fact]
    public void A_translation_moves_the_band()
    {
        var accumulator = new SceneZExtentAccumulator();
        accumulator.Add(BoxMin, BoxMax, Matrix4x4.CreateTranslation(0f, 0f, 100f));

        AssertExtent(98f, 103f, accumulator);
    }

    [Fact]
    public void A_rotation_needs_every_corner()
    {
        // A quarter turn about X carries the local Y span (-5, 5) into Z; the local Z span (0, 1) leaves it.
        var accumulator = new SceneZExtentAccumulator();
        accumulator.Add(new Vector3(0f, -5f, 0f), new Vector3(1f, 5f, 1f), Matrix4x4.CreateRotationX(MathF.PI / 2f));

        AssertExtent(-5f, 5f, accumulator);
    }

    [Fact]
    public void Two_meshes_give_the_union()
    {
        var accumulator = new SceneZExtentAccumulator();
        accumulator.Add(BoxMin, BoxMax, Matrix4x4.Identity);
        accumulator.Add(BoxMin, BoxMax, Matrix4x4.CreateTranslation(0f, 0f, 100f));

        AssertExtent(-2f, 103f, accumulator);
    }

    [Fact]
    public void Non_finite_corners_are_skipped()
    {
        var accumulator = new SceneZExtentAccumulator();
        accumulator.Add(BoxMin, BoxMax, Matrix4x4.CreateTranslation(0f, 0f, float.NaN));
        Assert.Null(accumulator.Extent);

        accumulator.Add(BoxMin, BoxMax, Matrix4x4.CreateTranslation(0f, 0f, 100f));
        AssertExtent(98f, 103f, accumulator);
    }

    private static void AssertExtent(float min, float max, SceneZExtentAccumulator accumulator)
    {
        var extent = accumulator.Extent;
        Assert.True(extent.HasValue, "the accumulator holds no extent");
        Assert.Equal(min, extent.Value.Min, 0.0001f);
        Assert.Equal(max, extent.Value.Max, 0.0001f);
    }
}
