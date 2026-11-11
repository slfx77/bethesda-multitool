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

    /// <summary>
    ///     ⚑ The scene of <see cref="Paint_IsTheOpaqueWinnersHeightThroughTheRamp" /> through the ramp 0 to 40 with the Amber
    ///     look: the z 30 pixels paint Amber's color of code 191, (191, 136, 49), the z 10 ones of code 64, (64, 45, 16), both
    ///     opaque (each channel (byte)(code x (tint / 255f)), the World tab's tint); the same scene through the look-less ramp
    ///     still paints gray. ⛔ Near misses: the look applied to the height instead of the code; amber drawn as gray;
    ///     rounding instead of truncation (64's blue would be 17).
    /// </summary>
    [Fact]
    public void Paint_ThroughALook_ColorsTheGrayCode()
    {
        var scene = new TopDownTestScene();
        var floor = scene.AddFactor("floor", new Vector4(1, 0, 0, 1));
        var glass = scene.AddFactor("glass", new Vector4(0, 0, 1, 0.5f), SceneAlphaMode.Blend);
        scene.AddQuad((0, 0, 4, 4), 10, floor);
        scene.AddQuad((0, 0, 2, 4), 30, floor);
        scene.AddQuad((0, 0, 4, 4), 50, glass);
        var set = scene.Set(TopDownTestScene.Options(1, 2, 4));
        var gray = new TopDownHeightRamp(0, 40);
        var token = TestContext.Current.CancellationToken;

        var amber = TopDownRasterizer.RenderHeights(set, 0, 0, 0, 4, 4, gray with { Look = TopDownHeightLook.Amber },
            token);
        var plain = TopDownRasterizer.RenderHeights(set, 0, 0, 0, 4, 4, gray, token);

        Assert.Equal(Rgba(191, 136, 49, 255), TopDownTestScene.Pixel(amber, 4, 0, 1));
        Assert.Equal(Rgba(64, 45, 16, 255), TopDownTestScene.Pixel(amber, 4, 3, 1));
        Assert.NotEqual(Rgba(64, 45, 17, 255), TopDownTestScene.Pixel(amber, 4, 3, 1));
        Assert.Equal(Rgba(191, 191, 191, 255), TopDownTestScene.Pixel(plain, 4, 0, 1));
        Assert.Equal(Rgba(64, 64, 64, 255), TopDownTestScene.Pixel(plain, 4, 3, 1));
    }

    /// <summary>
    ///     The ramp of <see cref="Ramp_SpansTheOpaqueCorners" />'s scene: <see cref="TopDownHeightRamp.Of" /> sets no look,
    ///     so it still equals the look-less (-5, 12), and a look keeps the range, its text and every code. ⛔ Near misses:
    ///     <see cref="TopDownHeightRamp.Of" /> returning a look (its equality with the plain ramp breaks); a look that moves
    ///     the range.
    /// </summary>
    [Fact]
    public void Ramp_WithALook_KeepsItsRangeAndEquality()
    {
        var scene = new TopDownTestScene();
        scene.AddQuad((0, 0, 2, 2), -5, scene.AddFactor("floor", Vector4.One));
        scene.AddQuad((0, 0, 1, 1), 12, scene.AddFactor("roof", Vector4.One, SceneAlphaMode.Mask));
        scene.AddQuad((0, 0, 2, 2), 50, scene.AddFactor("glass", new Vector4(1, 1, 1, 0.5f), SceneAlphaMode.Blend));
        var set = scene.Set(TopDownTestScene.Options(1, 1, 2));

        var ramp = TopDownHeightRamp.Of(set);
        var amber = ramp with { Look = TopDownHeightLook.Amber };

        Assert.Equal(new TopDownHeightRamp(-5, 12), ramp);
        Assert.Null(ramp.Look);
        Assert.Same(TopDownHeightLook.Amber, amber.Look);
        Assert.NotEqual(ramp, amber);
        Assert.Equal((ramp.Minimum, ramp.Maximum), (amber.Minimum, amber.Maximum));
        Assert.Equal("z -5 to 12", amber.Describe());
        for (var height = -6.0; height <= 13.0; height += 0.25)
        {
            Assert.Equal(ramp.Encode(height), amber.Encode(height));
        }
    }

    /// <summary>
    ///     ⚑ A height tile source repaints with a new look: at generation 7 the z 30 pixel of the first scene is gray; after
    ///     <see cref="TopDownTileSource.SetHeightLook" /> (true) the generation is 8, <see cref="TopDownTileSource.StatusChanged" />
    ///     was raised once by the source, and the SAME tile now loads amber; setting the same look again changes nothing. A
    ///     surface source refuses a look, at construction and later. ⛔ Near misses: the look captured with the per-level
    ///     producer (the second load would still be gray); an unchanged generation (Shared would keep serving the gray
    ///     tiles); no redraw event.
    /// </summary>
    [Fact]
    public async Task TileSource_SetHeightLook_RepaintsAndMovesTheGeneration()
    {
        var token = TestContext.Current.CancellationToken;
        var set = TwoHeights();
        using var source = new TopDownTileSource(set.Ladder, _ => Task.FromResult(set), generation: 7,
            paint: TopDownPaint.Height, ramp: static _ => new TopDownHeightRamp(0, 40));
        Assert.Same(TopDownHeightLook.Gray, source.HeightLook);

        var before = await source.LoadTileAsync(new MapTileKey(0, 0, 0), token);
        Assert.NotNull(before);
        Assert.Equal(Rgba(191, 191, 191, 255), TilePixel(before, 0, 1));
        var raised = new List<object?>();
        source.StatusChanged += (sender, _) => raised.Add(sender);

        Assert.True(source.SetHeightLook(TopDownHeightLook.Amber));

        Assert.Equal(8, source.Generation);
        Assert.Same(TopDownHeightLook.Amber, source.HeightLook);
        Assert.Same(source, Assert.Single(raised));
        var after = await source.LoadTileAsync(new MapTileKey(0, 0, 0), token);
        Assert.NotNull(after);
        Assert.Equal(Rgba(191, 136, 49, 255), TilePixel(after, 0, 1));
        Assert.Equal(Rgba(64, 45, 16, 255), TilePixel(after, 3, 1));
        Assert.False(source.SetHeightLook(TopDownHeightLook.Amber));
        Assert.Equal(8, source.Generation);
        Assert.Single(raised);

        using var surface = new TopDownTileSource(set.Ladder, _ => Task.FromResult(set));
        Assert.Null(surface.HeightLook);
        Assert.Throws<InvalidOperationException>(() => surface.SetHeightLook(TopDownHeightLook.Amber));
        Assert.Throws<ArgumentException>(() =>
            new TopDownTileSource(set.Ladder, _ => Task.FromResult(set), heightLook: TopDownHeightLook.Amber));
    }

    /// <summary>
    ///     A retired height source takes no look: <see cref="TopDownTileSource.SetHeightLook" /> returns false and the
    ///     generation stays. ⛔ Near miss: throwing into the Maps pane when a choice races the entry's retirement.
    /// </summary>
    [Fact]
    public async Task TileSource_SetHeightLook_AfterRetirement_ChangesNothing()
    {
        var set = TwoHeights();
        var source = new TopDownTileSource(set.Ladder, _ => Task.FromResult(set), generation: 7,
            paint: TopDownPaint.Height, ramp: static _ => new TopDownHeightRamp(0, 40));

        await source.DisposeAsync();

        Assert.False(source.SetHeightLook(TopDownHeightLook.Colorful));
        Assert.Equal(7, source.Generation);
    }

    /// <summary>Two opaque quads, z 10 over 0..4 x 0..4 and z 30 over 0..2 x 0..4, at one pixel a unit.</summary>
    private static TopDownSurfaceSet TwoHeights()
    {
        var scene = new TopDownTestScene();
        var floor = scene.AddFactor("floor", new Vector4(1, 0, 0, 1));
        scene.AddQuad((0, 0, 4, 4), 10, floor);
        scene.AddQuad((0, 0, 2, 4), 30, floor);
        return scene.Set(TopDownTestScene.Options(1, 2, 4));
    }

    private static (byte R, byte G, byte B, byte A) TilePixel(MapRaster raster, int x, int y)
    {
        return TopDownTestScene.Pixel(raster.Image.Pixels.ToArray(), raster.Image.Width, x, y);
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
