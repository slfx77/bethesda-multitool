using System.Numerics;
using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Rendering.TopDown;

/// <summary>
///     The bounded reduction of <see cref="TopDownRasterizer" /> (bos-map-layers, design 3.A.2;
///     <see cref="TopDownBuildOptions.MaximumReductionSteps" />): a level above the bound is the 2^s box reduction of a
///     raster sampled directly at its base level, with the base level's frame, footprint and level-0 bins. Each case carries
///     the near miss it rules out (review D-4, D-5).
/// </summary>
public sealed class TopDownBoundedReductionTests
{
    private static readonly Vector4 White = Vector4.One;

    private static readonly Vector4 Black = new(0, 0, 0, 1);

    /// <summary>
    ///     ⚑ Geometric stripes narrower than a base-level pixel (review D-5): an 8 x 8 unit black floor at height 0 under 16
    ///     white stripes at height 1, stripe i over x in [0.5 i + 0.2, 0.5 i + 0.3), 0.1 units wide. The ladder runs 4
    ///     levels from 4 pixels a unit (level 0 pixels 0.25 units, centers at 0.125 + 0.25 j). Level 1 (2 pixels a unit,
    ///     centers at 0.5 i + 0.25) samples every stripe, so a direct level-1 render is all white; level 0 samples none
    ///     (0.5 i + 0.125 and 0.5 i + 0.375 both miss), so its reductions are all black. With s = 2, level 3 is the 4 x 4 box
    ///     of a direct level-1 render: exactly TopDownImage.Reduce twice over the finest render of the same scene at 2 pixels
    ///     a unit, every pixel (255, 255, 255, 255). ⛔ Near misses: the unbounded definition (s = null), which reduces level 0
    ///     and gives (0, 0, 0, 255) at level 3 (and reproduces RenderFinest's reductions byte for byte, so Arena's path is
    ///     unchanged); a base render that kept the finest density would sample level 0's centers and be black too.
    /// </summary>
    [Fact]
    public void LevelAboveTheBound_IsTheBoxOfADirectBaseRender()
    {
        var bounded = Stripes(4, s: 2);
        var unbounded = Stripes(4, s: null);
        var direct = Stripes(2, s: null, levels: 1);

        var level3 = TopDownRasterizer.Render(bounded, 3, 0, 0, 4, 4, TestContext.Current.CancellationToken);
        var unboundedLevel3 = TopDownRasterizer.Render(unbounded, 3, 0, 0, 4, 4, TestContext.Current.CancellationToken);
        var baseRender = TopDownRasterizer.RenderFinest(direct, 0, 0, 16, 16, null,
            TestContext.Current.CancellationToken);
        var expected = TopDownImage.Reduce(TopDownImage.Reduce(baseRender, 16, 16), 8, 8);

        Assert.Equal(2, TopDownRasterizer.ReductionSteps(bounded, 3));
        Assert.Equal(3, TopDownRasterizer.ReductionSteps(unbounded, 3));
        Assert.Equal(expected, level3);
        Assert.All(Enumerable.Range(0, 16), pixel =>
            Assert.Equal(Rgba(255, 255, 255, 255), TopDownTestScene.Pixel(level3, 4, pixel % 4, pixel / 4)));
        Assert.All(Enumerable.Range(0, 16), pixel =>
            Assert.Equal(Rgba(0, 0, 0, 255), TopDownTestScene.Pixel(unboundedLevel3, 4, pixel % 4, pixel / 4)));
        var finest = TopDownRasterizer.RenderFinest(unbounded, 0, 0, 32, 32, null, TestContext.Current.CancellationToken);
        var reduced = TopDownImage.Reduce(TopDownImage.Reduce(TopDownImage.Reduce(finest, 32, 32), 16, 16), 8, 8);
        Assert.Equal(reduced, unboundedLevel3);
    }

    /// <summary>
    ///     ⚑ Levels up to the bound stay reductions of level 0: with s = 2, level 2 of the stripes is the unbounded level 2,
    ///     byte for byte (black). ⛔ Near miss: applying the bound from level 1 up would sample level 1 directly and paint
    ///     white at level 1.
    /// </summary>
    [Fact]
    public void LevelsUpToTheBound_AreUnchanged()
    {
        var bounded = Stripes(4, s: 2);
        var unbounded = Stripes(4, s: null);
        var token = TestContext.Current.CancellationToken;

        Assert.Equal(TopDownRasterizer.Render(unbounded, 1, 0, 0, 16, 16, token),
            TopDownRasterizer.Render(bounded, 1, 0, 0, 16, 16, token));
        Assert.Equal(TopDownRasterizer.Render(unbounded, 2, 0, 0, 8, 8, token),
            TopDownRasterizer.Render(bounded, 2, 0, 0, 8, 8, token));
        Assert.Equal(Rgba(0, 0, 0, 255),
            TopDownTestScene.Pixel(TopDownRasterizer.Render(bounded, 1, 0, 0, 16, 16, token), 16, 3, 3));
    }

    /// <summary>
    ///     ⚑ The base render takes the triangles binned to the LEVEL-0 pixels it covers (review D-4): a 1,024-unit extent at 1
    ///     pixel a unit has 2 x 2 level-0 bins of 512 pixels; a red 100-unit quad over (800, 800)-(900, 900) is binned to bin
    ///     (1, 1) only. Level 3 with s = 1 renders base level 2 (rectangle 0..255 in its pixels, 0..1,023 at level 0), so the
    ///     quad shows at level-3 pixel (106, 106) (map 848 to 856). ⛔ Near miss: querying the bins with the base level's
    ///     unscaled rectangle (0..255 at level 0, bin (0, 0) alone) finds no triangle there, and the pixel stays transparent.
    /// </summary>
    [Fact]
    public void BaseRender_QueriesTheLevelZeroBins()
    {
        var scene = new TopDownTestScene();
        scene.AddQuad((800, 800, 900, 900), 0, scene.AddFactor("red", new Vector4(1, 0, 0, 1)));
        var options = new TopDownBuildOptions(new TopDownLevelLadder(new MapPoint(0, 0), 1, 4, 1024, 1024))
        {
            MaximumReductionSteps = 1
        };
        var set = scene.Set(options);

        var level3 = TopDownRasterizer.Render(set, 3, 0, 0, 128, 128, TestContext.Current.CancellationToken);

        Assert.Equal(2, set.BinColumns);
        Assert.Empty(set.TrianglesIn(0, 0, 256, 256));
        Assert.NotEmpty(set.TrianglesIn(0, 0, 1024, 1024));
        Assert.Equal(Rgba(255, 0, 0, 255), TopDownTestScene.Pixel(level3, 128, 106, 106));
        Assert.Equal(Rgba(0, 0, 0, 0), TopDownTestScene.Pixel(level3, 128, 10, 10));
    }

    /// <summary>A bound below 1 is refused.</summary>
    [Fact]
    public void ABoundBelowOne_IsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TopDownTestScene.Options(1, 2) with { MaximumReductionSteps = 0 });
    }

    private static (byte R, byte G, byte B, byte A) Rgba(byte r, byte g, byte b, byte a)
    {
        return (r, g, b, a);
    }

    /// <summary>The stripes scene (see <see cref="LevelAboveTheBound_IsTheBoxOfADirectBaseRender" />).</summary>
    private static TopDownSurfaceSet Stripes(double pixelsPerUnit, int? s, int levels = 4)
    {
        var scene = new TopDownTestScene();
        var black = scene.AddFactor("black", Black);
        var white = scene.AddFactor("white", White);
        scene.AddQuad((0, 0, 8, 8), 0, black);
        for (var i = 0; i < 16; i++)
        {
            scene.AddQuad((0.5 * i + 0.2, 0, 0.5 * i + 0.3, 8), 1, white);
        }

        var options = new TopDownBuildOptions(new TopDownLevelLadder(new MapPoint(0, 0), pixelsPerUnit, levels, 8, 8))
        {
            MaximumReductionSteps = s
        };
        return scene.Set(options);
    }
}
