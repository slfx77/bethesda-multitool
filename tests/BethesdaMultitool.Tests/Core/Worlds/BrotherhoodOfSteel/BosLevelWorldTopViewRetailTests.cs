using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Brotherhood of Steel top view (bos-map-layers, design 4.A.11 to 4.A.14)
///     on both discs, against the independent verifier's own measurements (TestOutput/bos-map-layers-20261027/verify:
///     VERDICT.txt tv-3, tv-7, tv-10, tv-11, CONFIRMED; its own VIF and Xbox strip readers and rasterizer, never BMT's code).
///     Each level's sets are built the way the map's tile sources build them (<see cref="BosLevelWorldSource.LoadSurfacesAsync" />).
/// </summary>
/// <remarks>
///     The world-only figures are read off the LIGHTING set: it holds the world elements alone with the textured build's
///     geometry (BAR has no water square); the textured set adds the placed objects. Actors are excluded from the top view. The independent verifier's
///     36,994 count tests stored local normals before placement. The original-data continuation in
///     bos-retail-oracle-repair/probe.py separately applies the document's float32 matrix and vertex arithmetic, retaining
///     37,019 PS2 / 37,018 Xbox triangles at the unchanged <see cref="TopDownFacing.MinimumUpFraction" />. Rounding turns
///     some vertical or degenerate local triangles into tiny up-facing triangles; PS2 element 45 triangle 35 is a vertical
///     discriminator and element 112 triangle 13 is degenerate. These are the drawn document's corners, not a new tolerance.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosLevelWorldTopViewRetailTests
{
    /// <summary>
    ///     ⚑ BAR, both consoles (tv-3): the lighting set sees the world's 90,404 triangles (BMT's S4 figure, the verifier's
    ///     after dropping repeated-index strips) and keeps the independently measured float32 placed count; so does the
    ///     scene's world part alone (bos-level-instances, design 4.A.11: the <c>&lt;level&gt;#world</c> instance, the textured
    ///     build of the same geometry). ⛔ Controls: keeping both sides (<see cref="TopDownBuildOptions.DrawsBothSides" />)
    ///     keeps more; the textured set (placed objects too) sees more than 90,404.
    /// </summary>
    /// <param name="console">ps2 or xbox.</param>
    /// <param name="placedUp">The independent original-data count after the document's float32 placement.</param>
    [Theory]
    [InlineData("ps2", 37019)]
    [InlineData("xbox", 37018)]
    public async Task Bar_KeepsTheUpFacingWorld(string console, int placedUp)
    {
        var (root, levelId) = Bar(console);
        var token = TestContext.Current.CancellationToken;
        await using var source = BosLevelWorldSource.Open(root);
        await source.LoadCatalogAsync(token);
        var summary = source.CatalogResult!.Levels[levelId];
        var export = await source.PrepareExportAsync(summary, token);

        var lighting = await source.LoadSurfacesAsync(summary, BosLevelWorldTopViewPaint.Lighting, export.Ladder, token);
        var textured = await source.LoadSurfacesAsync(summary, BosLevelWorldTopViewPaint.Textured, export.Ladder, token);

        Assert.Equal(90404, lighting.Census.TrianglesSeen);
        Assert.Equal(placedUp, lighting.Census.TrianglesKept);
        Assert.True(textured.Census.TrianglesSeen > 90404, textured.Census.TrianglesSeen.ToString());
        var scene = await source.LoadSceneAsync(Entry(await source.LoadCatalogAsync(token), levelId), token);
        Assert.NotNull(scene);
        var both = await WorldTopDown.BuildAsync(BosLevelWorldTopView.Scene(scene),
            (key, readToken) => source.LoadModelAsync(key, readToken),
            BosLevelWorldTopView.Options(export.Ladder) with { DrawsBothSides = true }, token);
        Assert.True(both.Census.TrianglesKept > textured.Census.TrianglesKept);
        var worldOnly = new WorldSceneDocument(scene.Document.Coordinates, scene.Document.WorldUp,
            scene.Document.Units, scene.Document.Bounds)
        {
            Instances = [scene.Document.Instances[0]]
        };
        Assert.Equal(BosLevelWorldIds.GeometryElement, worldOnly.Instances[0].Id);
        var world = await WorldTopDown.BuildAsync(worldOnly, (key, readToken) => source.LoadModelAsync(key, readToken),
            BosLevelWorldTopView.Options(export.Ladder), token);
        Assert.Equal(90404, world.Census.TrianglesSeen);
        Assert.Equal(placedUp, world.Census.TrianglesKept);
    }

    /// <summary>
    ///     ⚑ Every Player1 start stands on a drawn automap texel AND on a covered top-view point (tv-10: PS2 7 of 7 over BAR,
    ///     MILL_3, RINS_3 and LAB_2B; Xbox 6 of 6 over BAR, MILL_3 and RINS_3), and every kept corner of the world lies
    ///     inside the automap's rectangle, the ladder's extent (tv-11: 0 outside on all seven runs). ⛔ Control: read with
    ///     the stored rows top-down, the automap holds 4 of 7 and 3 of 6 (the test computes the flipped row).
    /// </summary>
    /// <param name="console">ps2 or xbox.</param>
    [Theory]
    [InlineData("ps2")]
    [InlineData("xbox")]
    public async Task Starts_StandOnTheCoveredTopView(string console)
    {
        var (root, _) = Bar(console);
        string[] codes = console == "ps2" ? ["BAR", "MILL_3", "RINS_3", "LAB_2B"] : ["BAR", "MILL_3", "RINS_3"];
        var token = TestContext.Current.CancellationToken;
        await using var source = BosLevelWorldSource.Open(root);
        await source.LoadCatalogAsync(token);
        var starts = 0;
        var drawn = 0;
        var covered = 0;
        var flipped = 0;
        foreach (var code in codes)
        {
            var summary = Assert.Single(source.CatalogResult!.Levels.Values,
                level => string.Equals(level.Directory.Code, code, StringComparison.OrdinalIgnoreCase));
            var export = await source.PrepareExportAsync(summary, token);
            var set = await source.LoadSurfacesAsync(summary, BosLevelWorldTopViewPaint.Lighting, export.Ladder, token);
            AssertCornersInside(set, export.Ladder.Bounds, code);
            foreach (var placement in export.Level.Placements!.Entries)
            {
                if (placement.Kind != BosPlacementKind.Special ||
                    !string.Equals(placement.Name, BosLevelWorldSceneBuilder.PlayerName, StringComparison.Ordinal))
                {
                    continue;
                }

                starts++;
                var column = (int)Math.Floor(export.Placement.Column(placement.X));
                var row = (int)Math.Floor(export.Placement.Row(placement.Y));
                drawn += IsDrawn(export.Automap, column, row) ? 1 : 0;
                flipped += IsDrawn(export.Automap, column, export.Automap.Height - 1 - row) ? 1 : 0;
                covered += set.TopAt(BosLevelWorldFrame.ToMap(placement.X, placement.Y)) is not null ? 1 : 0;
            }
        }

        var expected = console == "ps2" ? 7 : 6;
        Assert.Equal(expected, starts);
        Assert.Equal(expected, drawn);
        Assert.Equal(expected, covered);
        Assert.Equal(console == "ps2" ? 4 : 3, flipped);
    }

    /// <summary>
    ///     ⚑ BAR's drawn world top (review D-16: the painted extremes, not a containment that cannot fail): the highest drawn
    ///     OPAQUE or MASK surface of the lighting set, sampled every 2 units over the ladder, reaches 134.75 at most and 0 at
    ///     least (tv-7, the verifier's extremes at 2 x 2 samples a 0.12 texel, 4.17 units apart), within half a unit; the
    ///     height ramp uses the kept corners' independently measured range, -2 to 134.75. The existing sample-extrema
    ///     bounds stay unchanged. Exact containment of a floating-point interpolant is not a valid oracle: at sample
    ///     (623, 753), element 289 triangle 1006 has all three corners at 134.75, but its weighted sum is
    ///     134.75000000000003. Exact corner endpoints and the sampled extrema are checked separately, without changing
    ///     the facing threshold, rasterizer arithmetic or the established half-unit sample bounds.
    /// </summary>
    [Fact]
    public async Task Bar_HeightRampHoldsTheDrawnTop()
    {
        var (root, levelId) = Bar("ps2");
        var token = TestContext.Current.CancellationToken;
        await using var source = BosLevelWorldSource.Open(root);
        await source.LoadCatalogAsync(token);
        var summary = source.CatalogResult!.Levels[levelId];
        var export = await source.PrepareExportAsync(summary, token);
        var set = await source.LoadSurfacesAsync(summary, BosLevelWorldTopViewPaint.Lighting, export.Ladder, token);
        var bounds = export.Ladder.Bounds;

        var highest = double.NegativeInfinity;
        var lowest = double.PositiveInfinity;
        for (var y = bounds.Y + 1; y < bounds.Y + bounds.Height; y += 2)
        {
            for (var x = bounds.X + 1; x < bounds.X + bounds.Width; x += 2)
            {
                if (set.TopAt(new MapPoint(x, y)) is { } hit)
                {
                    highest = Math.Max(highest, hit.Height);
                    lowest = Math.Min(lowest, hit.Height);
                }
            }
        }

        Assert.InRange(highest, 134.25, 135.25);
        Assert.InRange(lowest, -0.5, 0.5);
        var ramp = TopDownHeightRamp.Of(set);
        Assert.Equal(-2d, ramp.Minimum);
        Assert.Equal(134.75d, ramp.Maximum);
        Assert.True(Math.BitDecrement(ramp.Minimum) <= lowest && Math.BitIncrement(ramp.Maximum) >= highest,
            ramp.Describe());
    }

    /// <summary>
    ///     ⚑ BAR's height picture through the looks (owner note of 2026-10-28): the Height set as the map's height tiles build
    ///     it and its ramp. (a) Level 0, a 512 x 512 window at pixel (2628, 7516) (corner on a multiple of 4): it holds
    ///     covered pixels, the look-less render is gray (R = G = B on every opaque pixel), and the Amber render is Amber's
    ///     color of that gray code on every opaque pixel, opaque; Amber and Colorful are transparent black wherever the gray
    ///     render is. The window holds at least one aligned 2 x 2 block whose pixels differ in code or coverage, so (b) can
    ///     fail. (b) Level 2, the same area (128 x 128 at the corner / 4): the Amber and Colorful renders are byte for byte
    ///     two 2 x 2 reductions of their own level-0 windows, and Colorful's color of the twice-reduced gray (the wrong order,
    ///     built over its opaque pixels) differs from the level-2 render on at least one pixel, so the wrong order fails (b)
    ///     here. ⛔ Near misses: a look that recomputes the ramp or reorders the
    ///     reduction (the look applied after the reduction fails (b)); the look's color of the reduced gray, which cannot
    ///     hold at a reduced level (the looks truncate, and Colorful is a gradient). Levels above 2 are reductions of a
    ///     raster sampled at their own base level, which no public call renders, so (b) stops at 2.
    /// </summary>
    [Fact]
    public async Task Bar_HeightLooks_ShadeTheGrayCodes()
    {
        var (root, levelId) = Bar("ps2");
        var token = TestContext.Current.CancellationToken;
        await using var source = BosLevelWorldSource.Open(root);
        await source.LoadCatalogAsync(token);
        var summary = source.CatalogResult!.Levels[levelId];
        var export = await source.PrepareExportAsync(summary, token);
        var set = await source.LoadSurfacesAsync(summary, BosLevelWorldTopViewPaint.Height, export.Ladder, token);
        var ramp = BosLevelWorldTopView.HeightRamp(set);
        const int Window = 512;
        // Measured from the original PS2 BAR on 2026-11-11: the center is uniformly code 249.
        // This fixed quarter/three-quarter window has 200192 covered pixels, 229 gray codes and
        // 29935 mixed aligned blocks; independent reduction of its gray codes distinguishes both orders.
        const int left = 2628;
        const int top = 7516;
        Assert.Equal(11034, set.Ladder.PixelWidth(0));
        Assert.Equal(10534, set.Ladder.PixelHeight(0));

        var gray = TopDownRasterizer.RenderHeights(set, 0, left, top, Window, Window, ramp, token);
        var amber = TopDownRasterizer.RenderHeights(set, 0, left, top, Window, Window,
            ramp with { Look = TopDownHeightLook.Amber }, token);
        var colorful = TopDownRasterizer.RenderHeights(set, 0, left, top, Window, Window,
            ramp with { Look = TopDownHeightLook.Colorful }, token);

        var covered = 0;
        for (var offset = 0; offset < gray.Length; offset += 4)
        {
            if (gray[offset + 3] == 0)
            {
                Assert.Equal(new byte[4], gray[offset..(offset + 4)]);
                Assert.Equal(new byte[4], amber[offset..(offset + 4)]);
                Assert.Equal(new byte[4], colorful[offset..(offset + 4)]);
                continue;
            }

            covered++;
            Assert.Equal(byte.MaxValue, gray[offset + 3]);
            Assert.True(gray[offset] == gray[offset + 1] && gray[offset + 1] == gray[offset + 2], $"byte offset {offset}");
            var (r, g, b) = TopDownHeightLook.Amber.Color(gray[offset]);
            Assert.Equal(new[] { r, g, b, byte.MaxValue }, amber[offset..(offset + 4)]);
        }

        Assert.True(covered > 0, "the window holds no covered pixel");

        // Part (b) can tell the two orders apart only over an aligned 2 x 2 block whose four pixels are not one code at one
        // coverage: over a uniform block the look of the mean equals the mean of the looks.
        var mixedBlocks = 0;
        for (var y = 0; y < Window; y += 2)
        {
            for (var x = 0; x < Window; x += 2)
            {
                var first = (y * Window + x) * 4;
                foreach (var offset in new[] { first + 4, first + Window * 4, first + Window * 4 + 4 })
                {
                    if (gray[offset] != gray[first] || gray[offset + 3] != gray[first + 3])
                    {
                        mixedBlocks++;
                        break;
                    }
                }
            }
        }

        Assert.True(mixedBlocks > 0, "no aligned 2 x 2 block of the level-0 window mixes codes or coverage");
        const int Level2 = Window / 4;
        Assert.Equal(TopDownImage.Reduce(TopDownImage.Reduce(amber, Window, Window), Window / 2, Window / 2),
            TopDownRasterizer.RenderHeights(set, 2, left / 4, top / 4, Level2, Level2,
                ramp with { Look = TopDownHeightLook.Amber }, token));
        var colorfulLevel2 = TopDownRasterizer.RenderHeights(set, 2, left / 4, top / 4, Level2, Level2,
            ramp with { Look = TopDownHeightLook.Colorful }, token);
        Assert.Equal(TopDownImage.Reduce(TopDownImage.Reduce(colorful, Window, Window), Window / 2, Window / 2),
            colorfulLevel2);

        // The wrong order, built: Colorful's color of the twice-reduced gray, over its opaque pixels (where the premultiplied
        // gray is the code), must differ from the level-2 render somewhere, so (b) shows it can fail here.
        var grayLevel2 = TopDownImage.Reduce(TopDownImage.Reduce(gray, Window, Window), Window / 2, Window / 2);
        var wrongOrderDiffers = 0;
        for (var offset = 0; offset < grayLevel2.Length; offset += 4)
        {
            if (grayLevel2[offset + 3] != byte.MaxValue)
            {
                continue;
            }

            var (r, g, b) = TopDownHeightLook.Colorful.Color(grayLevel2[offset]);
            if (colorfulLevel2[offset] != r || colorfulLevel2[offset + 1] != g || colorfulLevel2[offset + 2] != b)
            {
                wrongOrderDiffers++;
            }
        }

        Assert.True(wrongOrderDiffers > 0, "Colorful of the reduced gray equals the level-2 render on every opaque pixel");
    }

    private static void AssertCornersInside(TopDownSurfaceSet set, MapRectangle bounds, string code)
    {
        const double Slack = 1e-3;
        var outside = 0;
        for (var index = 0; index < set.TriangleCount; index++)
        {
            ref readonly var triangle = ref set.Triangle(index);
            if (triangle.MinX < bounds.X - Slack || triangle.MaxX > bounds.X + bounds.Width + Slack ||
                triangle.MinY < bounds.Y - Slack || triangle.MaxY > bounds.Y + bounds.Height + Slack)
            {
                outside++;
            }
        }

        Assert.True(outside == 0, $"{code}: {outside} kept triangles reach outside the automap's rectangle");
    }

    private static bool IsDrawn(BosAutomap automap, int column, int row)
    {
        return column >= 0 && row >= 0 && column < automap.Width && row < automap.Height &&
               automap.GsAlphaAt(column, row) >= BosAutomap.DrawnAlpha;
    }

    private static WorldEntry Entry(WorldCatalog catalog, string id)
    {
        Assert.True(catalog.TryGetEntry(id, out var entry), id);
        return entry;
    }

    private static (string Root, string LevelId) Bar(string console)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var (root, levelId) = console switch
        {
            "ps2" => (RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build(), "bos/level/data/c1/bar"),
            "xbox" => (RealAssetPaths.Consoles.BrotherhoodOfSteelXboxExtracted(), "bos/level/resx/c1/bar"),
            _ => throw new ArgumentOutOfRangeException(nameof(console), console, "Not a console.")
        };
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel " + console + " build"));
        return (root, levelId);
    }
}
