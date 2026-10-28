using System.Numerics;
using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Rendering.TopDown;

/// <summary>
///     The height paint of <see cref="TopDownRasterizer" /> (bos-map-layers, design 3.A.2) through a
///     <see cref="TopDownHeightRamp" />: the first pass's winner height per covered pixel as an opaque gray, encoded before
///     any reduction. Each case carries the near miss it rules out (review D-2).
/// </summary>
public sealed class TopDownHeightPaintTests
{
    /// <summary>
    ///     ⚑ Two opaque quads at z 10 (0..4 x 0..4) and z 30 (0..2 x 0..4) under a BLEND quad at z 50 over all, ramp 0 to 40:
    ///     the z 30 pixels paint round(255 x 0.75) = 191, the z 10 ones round(255 x 0.25) = 64, both opaque; the BLEND quad
    ///     changes no height (the first pass's winner). ⛔ Near misses: the BLEND quad's 50 (255) where it lies on top; a
    ///     down-facing quad at z 20 over everything is not kept (front only), so it never wins.
    /// </summary>
    [Fact]
    public void Paint_IsTheOpaqueWinnersHeightThroughTheRamp()
    {
        var scene = new TopDownTestScene();
        var floor = scene.AddFactor("floor", new Vector4(1, 0, 0, 1));
        var glass = scene.AddFactor("glass", new Vector4(0, 0, 1, 0.5f), SceneAlphaMode.Blend);
        scene.AddQuad((0, 0, 4, 4), 10, floor);
        scene.AddQuad((0, 0, 2, 4), 30, floor);
        scene.AddQuad((0, 0, 4, 4), 50, glass);
        scene.AddQuad((0, 0, 4, 4), 20, floor, (Vector2.Zero, Vector2.UnitX, Vector2.One, Vector2.UnitY),
            facingDown: true);
        var set = scene.Set(TopDownTestScene.Options(1, 2, 4));
        var ramp = new TopDownHeightRamp(0, 40);

        var heights = TopDownRasterizer.RenderHeights(set, 0, 0, 0, 4, 4, ramp, TestContext.Current.CancellationToken);

        Assert.Equal(Rgba(191, 191, 191, 255), TopDownTestScene.Pixel(heights, 4, 0, 1));
        Assert.Equal(Rgba(64, 64, 64, 255), TopDownTestScene.Pixel(heights, 4, 3, 1));
        Assert.NotEqual(Rgba(255, 255, 255, 255), TopDownTestScene.Pixel(heights, 4, 3, 1));
        Assert.Equal((byte)191, ramp.Encode(30));
        Assert.Equal((byte)64, ramp.Encode(10));
    }

    /// <summary>
    ///     ⚑ A 2 x 2 block with one uncovered pixel (review D-2): an L of two quads at z 106, ramp 0 to 255, so each covered
    ///     pixel codes 106; level 1's pixel is the premultiplied mean of the four encodings, ((3 x 106 + 2) &gt;&gt; 2) = 80
    ///     in every color channel and ((3 x 255 + 2) &gt;&gt; 2) = 191 in alpha. ⛔ Near miss: averaging the covered heights
    ///     first and encoding the mean as a covered pixel gives (106, 106, 106, 255).
    /// </summary>
    [Fact]
    public void Reduction_AveragesTheEncodedColors_NotTheHeights()
    {
        var scene = new TopDownTestScene();
        var floor = scene.AddFactor("floor", new Vector4(1, 1, 1, 1));
        scene.AddQuad((0, 0, 2, 1), 106, floor);
        scene.AddQuad((0, 1, 1, 2), 106, floor);
        var set = scene.Set(TopDownTestScene.Options(1, 2, 2));
        var ramp = new TopDownHeightRamp(0, 255);

        var level1 = TopDownRasterizer.RenderHeights(set, 1, 0, 0, 1, 1, ramp, TestContext.Current.CancellationToken);

        Assert.Equal(Rgba(80, 80, 80, 191), TopDownTestScene.Pixel(level1, 1, 0, 0));
        Assert.NotEqual(Rgba(106, 106, 106, 255), TopDownTestScene.Pixel(level1, 1, 0, 0));
        Assert.Equal((byte)((3 * 106 + 2) >> 2), level1[0]);
    }

    /// <summary>
    ///     The ramp: an empty range paints 128, heights past either end clamp, and <see cref="TopDownHeightRamp.Of" /> spans
    ///     the OPAQUE and MASK corners only (a BLEND quad above them is not in the range). ⛔ Near miss: a ramp over every
    ///     triangle would reach the BLEND quad's 50.
    /// </summary>
    [Fact]
    public void Ramp_SpansTheOpaqueCorners()
    {
        var scene = new TopDownTestScene();
        scene.AddQuad((0, 0, 2, 2), -5, scene.AddFactor("floor", Vector4.One));
        scene.AddQuad((0, 0, 1, 1), 12, scene.AddFactor("roof", Vector4.One, SceneAlphaMode.Mask));
        scene.AddQuad((0, 0, 2, 2), 50, scene.AddFactor("glass", new Vector4(1, 1, 1, 0.5f), SceneAlphaMode.Blend));
        var set = scene.Set(TopDownTestScene.Options(1, 1, 2));

        var ramp = TopDownHeightRamp.Of(set);

        Assert.Equal(new TopDownHeightRamp(-5, 12), ramp);
        Assert.NotEqual(50, ramp.Maximum);
        Assert.Equal(TopDownHeightRamp.FlatCode, new TopDownHeightRamp(3, 3).Encode(3));
        Assert.Equal((byte)0, ramp.Encode(-100));
        Assert.Equal((byte)255, ramp.Encode(100));
        Assert.Equal("z -5 to 12", ramp.Describe());
    }

    private static (byte R, byte G, byte B, byte A) Rgba(byte r, byte g, byte b, byte a)
    {
        return (r, g, b, a);
    }

    /// <summary>A height tile source takes a ramp and a surface one does not.</summary>
    [Fact]
    public void TileSource_PairsThePaintWithItsRamp()
    {
        var ladder = new TopDownLevelLadder(new MapPoint(0, 0), 1, 1, 4, 4);
        Task<TopDownSurfaceSet> Build(CancellationToken _) => Task.FromException<TopDownSurfaceSet>(new InvalidOperationException());

        Assert.Throws<ArgumentException>(() => new TopDownTileSource(ladder, Build, paint: TopDownPaint.Height));
        Assert.Throws<ArgumentException>(() =>
            new TopDownTileSource(ladder, Build, ramp: static set => TopDownHeightRamp.Of(set)));
        using var heights = new TopDownTileSource(ladder, Build, paint: TopDownPaint.Height,
            ramp: static set => TopDownHeightRamp.Of(set));
        Assert.Equal(TopDownPaint.Height, heights.Paint);
    }

    /// <summary>
    ///     ⚑ The height paint through the bounded chunks (82efccdac re-merge review): level 1 at width 600 splits into chunks
    ///     of 256, 256 and 88 columns, and worker 0 draws chunk 0 (512 x 2 base pixels) and then chunk 2 (176 x 2) in the
    ///     same reused scratch. The paint must read only the chunk's own pixels. ⛔ Near miss: looping to the scratch's whole
    ///     coverage array reads chunk 0's stale coverage and throws at pixel 352 of chunk 2.
    /// </summary>
    [Fact]
    public void Heights_PartialChunkAfterAFullerOneOnTheSameWorker()
    {
        var token = TestContext.Current.CancellationToken;
        var scene = new TopDownTestScene();
        scene.AddQuad((0, 0, 1200, 2), 7, scene.AddFactor("floor", Vector4.One));
        var set = scene.Set(TopDownTestScene.Options(1, 2));
        var ramp = new TopDownHeightRamp(0, 14);
        var expected = TopDownImage.Reduce(TopDownRasterizer.RenderHeights(set, 0, 0, 0, 1200, 2, ramp, token), 1200, 2);
        Assert.Equal(expected, TopDownRasterizer.RenderHeights(set, 1, 0, 0, 600, 1, ramp, token));
    }
}
