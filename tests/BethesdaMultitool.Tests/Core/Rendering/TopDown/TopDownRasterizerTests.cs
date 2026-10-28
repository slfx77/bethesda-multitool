using System.Numerics;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Rendering.TopDown;

/// <summary>
///     The one top-down rasterizer (<see cref="TopDownRasterizer" />, design sections 3.3 to 3.5) on synthetic scenes
///     (<see cref="TopDownTestScene" />): the texel under each pixel center at the finest level, the highest surface with
///     its ties, the front-only rule, MASK and OPAQUE alpha, the 2 x 2 reduction in premultiplied sRGB bytes, the direct path
///     and its precondition, mirrored repeat, factor colors, tile purity, the bins and the pixel-center convention. Every
///     case carries the near miss it rules out.
/// </summary>
public sealed class TopDownRasterizerTests
{
    /// <summary>The direct-path grid's cell side, in map units (16 finest pixels at 1 pixel a unit).</summary>
    private const int Cell = 16;

    private static readonly (byte R, byte G, byte B, byte A) Red = (255, 0, 0, 255);

    private static readonly (byte R, byte G, byte B, byte A) Green = (0, 255, 0, 255);

    private static readonly (byte R, byte G, byte B, byte A) Blue = (0, 0, 255, 255);

    private static readonly bool[] Booleans = [true, false];

    /// <summary>
    ///     A 4 x 4 image over an 8 x 8 quad at 1 pixel a unit: pixel (i, j) shows texel (i / 2, j / 2), each texel enlarged
    ///     2x as hard squares. Near miss: bilinear sampling would give pixel (1, 0) a quarter of the way to texel 1, 53, not
    ///     texel 0's 40.
    /// </summary>
    [Fact]
    public void Finest_ShowsTheTexelUnderEachPixelCenter_EnlargedTwice()
    {
        var scene = new TopDownTestScene();
        var image = scene.AddImage(4, 4, static (x, y) => ((byte)(40 + 50 * x), (byte)(40 + 50 * y), 99, 255));
        scene.AddQuad((0, 0, 8, 8), 0, scene.AddTextured("coded", image));
        var set = scene.Set(TopDownTestScene.Options(1, 1));

        var pixels = Finest(set, 8, 8);

        for (var j = 0; j < 8; j++)
        {
            for (var i = 0; i < 8; i++)
            {
                Assert.Equal(((byte)(40 + 50 * (i / 2)), (byte)(40 + 50 * (j / 2)), (byte)99, (byte)255),
                    TopDownTestScene.Pixel(pixels, 8, i, j));
            }
        }

        // Bilinear filtering at pixel (1, 0): texel coordinate 0.75, a quarter of the way from texel 0's center to texel 1's.
        var bilinear = (int)Math.Floor(40 + 50 * (0.75 - 0.5) + 0.5);
        Assert.Equal(53, bilinear);
        Assert.NotEqual(bilinear, TopDownTestScene.Pixel(pixels, 8, 1, 0).R);
    }

    /// <summary>
    ///     A red quad at height 0 and a blue one at 5 over the same square: blue in both submission orders. Near miss: "last
    ///     drawn wins" shows red when the high quad is submitted first.
    /// </summary>
    [Fact]
    public void Finest_TheHighestSurfaceWins_InBothOrders()
    {
        foreach (var lowFirst in Booleans)
        {
            var scene = new TopDownTestScene();
            var red = scene.AddFactor("red", new Vector4(1, 0, 0, 1));
            var high = scene.AddFactor("blue", new Vector4(0, 0, 1, 1));
            scene.AddQuad((0, 0, 4, 4), lowFirst ? 0 : 5, lowFirst ? red : high);
            scene.AddQuad((0, 0, 4, 4), lowFirst ? 5 : 0, lowFirst ? high : red);

            var pixel = TopDownTestScene.Pixel(Finest(scene.Set(TopDownTestScene.Options(1, 1)), 4, 4), 4, 1, 1);

            Assert.Equal(Blue, pixel);
            Assert.NotEqual(Red, pixel);
        }
    }

    /// <summary>
    ///     At an equal height the higher tie priority wins in both orders (here the green material, priority 1, over the red
    ///     one, priority 0), and between equal priorities the earlier triangle in document order. Near miss: "document order
    ///     alone" shows the red quad when it is submitted first.
    /// </summary>
    [Fact]
    public void Finest_TiesGoToThePriority_ThenToDocumentOrder()
    {
        var token = TestContext.Current.CancellationToken;
        var options = TopDownTestScene.Options(1, 1) with
        {
            TiePriority = static traits => traits.MaterialName == "green" ? 1 : 0
        };
        foreach (var redFirst in Booleans)
        {
            var scene = new TopDownTestScene();
            var green = scene.AddTextured("green", scene.AddImage(2, 2, static (_, _) => (0, 255, 0, 255)));
            var red = scene.AddFactor("red", new Vector4(1, 0, 0, 1));
            scene.AddQuad((0, 0, 4, 4), 3, redFirst ? red : green);
            scene.AddQuad((0, 0, 4, 4), 3, redFirst ? green : red);

            var set = scene.Set(options);
            var pixel = TopDownTestScene.Pixel(TopDownRasterizer.RenderFinest(set, 0, 0, 4, 4, null, token), 4, 2, 2);
            var orderOnly = TopDownTestScene.Pixel(Finest(scene.Set(TopDownTestScene.Options(1, 1)), 4, 4), 4, 2, 2);

            Assert.Equal(Green, pixel);
            Assert.Equal(1, Assert.NotNull(set.TopAt(new MapPoint(2.5, 2.5))).TiePriority);
            Assert.Equal(redFirst ? Red : Green, orderOnly);
        }

        foreach (var redFirst in Booleans)
        {
            var scene = new TopDownTestScene();
            var red = scene.AddFactor("red", new Vector4(1, 0, 0, 1));
            var blue = scene.AddFactor("blue", new Vector4(0, 0, 1, 1));
            scene.AddQuad((0, 0, 4, 4), 3, redFirst ? red : blue);
            scene.AddQuad((0, 0, 4, 4), 3, redFirst ? blue : red);

            var pixel = TopDownTestScene.Pixel(Finest(scene.Set(TopDownTestScene.Options(1, 1)), 4, 4), 4, 2, 2);

            Assert.Equal(redFirst ? Red : Blue, pixel);
        }
    }

    /// <summary>
    ///     A quad whose front faces down, above an up-facing one, leaves the lower one showing, and the census counts its two
    ///     triangles dropped by facing. Near miss: a two-sided top view (<see cref="TopDownBuildOptions.DrawsBothSides" />)
    ///     shows the upper quad.
    /// </summary>
    [Fact]
    public void Finest_IsFrontOnly()
    {
        var scene = new TopDownTestScene();
        var red = scene.AddFactor("red", new Vector4(1, 0, 0, 1));
        var blue = scene.AddFactor("blue", new Vector4(0, 0, 1, 1));
        scene.AddQuad((0, 0, 4, 4), 0, red);
        scene.AddQuad((0, 0, 4, 4), 5, blue, (Vector2.Zero, Vector2.UnitX, Vector2.One, Vector2.UnitY), facingDown: true);

        var set = scene.Set(TopDownTestScene.Options(1, 1));
        var twoSided = scene.Set(TopDownTestScene.Options(1, 1) with { DrawsBothSides = true });

        Assert.Equal(Red, TopDownTestScene.Pixel(Finest(set, 4, 4), 4, 1, 1));
        Assert.Equal(2L, set.Census.DroppedByFacing);
        Assert.Equal(2L, set.Census.TrianglesKept);
        Assert.Equal(Blue, TopDownTestScene.Pixel(Finest(twoSided, 4, 4), 4, 1, 1));
    }

    /// <summary>
    ///     A 2 x 1 image whose left texel has alpha 1 and right texel alpha 255, over a green floor: as MASK the left half is a
    ///     hole that shows the floor and the right half the texel; as OPAQUE the left half shows the texel's color, alpha
    ///     ignored as glTF defines OPAQUE. Near miss: an OPAQUE material that honored alpha would leave the hole.
    /// </summary>
    [Fact]
    public void Finest_MaskCutsHoles_OpaqueIgnoresTextureAlpha()
    {
        var masked = Render(SceneAlphaMode.Mask);
        var opaque = Render(SceneAlphaMode.Opaque);

        Assert.Equal(Green, TopDownTestScene.Pixel(masked, 4, 0, 0));
        Assert.Equal(((byte)10, (byte)200, (byte)10, (byte)255), TopDownTestScene.Pixel(masked, 4, 3, 0));
        Assert.Equal(((byte)200, (byte)10, (byte)10, (byte)255), TopDownTestScene.Pixel(opaque, 4, 0, 0));
        Assert.Equal(((byte)10, (byte)200, (byte)10, (byte)255), TopDownTestScene.Pixel(opaque, 4, 3, 0));
        Assert.NotEqual(Green, TopDownTestScene.Pixel(opaque, 4, 0, 0));
        return;

        static byte[] Render(SceneAlphaMode mode)
        {
            var scene = new TopDownTestScene();
            var floor = scene.AddFactor("green", new Vector4(0, 1, 0, 1));
            var image = scene.AddImage(2, 1,
                static (x, _) => x == 0 ? ((byte)200, (byte)10, (byte)10, (byte)1) : ((byte)10, (byte)200, (byte)10, (byte)255));
            scene.AddQuad((0, 0, 4, 2), 0, floor);
            scene.AddQuad((0, 0, 4, 2), 1, scene.AddTextured("cut", image, mode));
            return Finest(scene.Set(TopDownTestScene.Options(1, 1)), 4, 2);
        }
    }

    /// <summary>
    ///     F8: a black and white 2 x 2 checkerboard reduces to 128, (0 + 255 + 255 + 0 + 2) &gt;&gt; 2 in sRGB bytes; near
    ///     misses: the linear-light average encodes to 188, and point sampling gives 0 or 255. Stepwise rounding: a 4 x 4
    ///     finest level whose 2 x 2 blocks sum to 6, 6, 6 and 2 reduces to 2, 2, 2 and 1, then to 2, where one pass over all
    ///     16 texels gives (20 + 8) &gt;&gt; 4 = 1.
    /// </summary>
    [Fact]
    public void Reduction_AveragesSrgbBytes_RoundingOncePerLevel()
    {
        var token = TestContext.Current.CancellationToken;
        var checker = new TopDownTestScene();
        var board = checker.AddImage(2, 2,
            static (x, y) => (x + y) % 2 == 0 ? ((byte)0, (byte)0, (byte)0, (byte)255) : ((byte)255, (byte)255, (byte)255, (byte)255));
        checker.AddQuad((0, 0, 2, 2), 0, checker.AddTextured("checker", board));
        var reduced = TopDownRasterizer.Render(checker.Set(TopDownTestScene.Options(1, 2)), 1, 0, 0, 1, 1, token);

        Assert.Equal([128, 128, 128, 255], reduced);
        var linearLight = Encode((Linear(0) + Linear(255)) / 2);
        Assert.Equal(188, linearLight);
        Assert.NotEqual(linearLight, reduced[0]);
        byte[] pointSamples = [0, 255];
        Assert.DoesNotContain(reduced[0], pointSamples);

        var steps = new TopDownTestScene();
        var image = steps.AddImage(4, 4, static (x, y) =>
        {
            var value = StepValue(x, y);
            return (value, value, value, 255);
        });
        steps.AddQuad((0, 0, 4, 4), 0, steps.AddTextured("steps", image));
        var set = steps.Set(TopDownTestScene.Options(1, 3));
        var levelTwo = TopDownRasterizer.Render(set, 2, 0, 0, 1, 1, token);

        Assert.Equal([2, 2, 2, 255, 2, 2, 2, 255, 2, 2, 2, 255, 1, 1, 1, 255],
            TopDownRasterizer.Render(set, 1, 0, 0, 2, 2, token));
        Assert.Equal([2, 2, 2, 255], levelTwo);
        var singlePass = (6 + 6 + 6 + 2 + 8) >> 4;
        Assert.Equal(1, singlePass);
        Assert.NotEqual(singlePass, levelTwo[0]);
    }

    /// <summary>
    ///     The direct path (design section 3.4) renders every level byte for byte as the reduction of the finest level does,
    ///     on cells in all eight dihedral orientations (an 8 x 8 image over 16-pixel cells, each texel enlarged 2x), two cells
    ///     of a world-periodic mirrored 6 x 5 image (period 12 x 10, odd at the second level) and constant quads. Near miss:
    ///     reducing the unmirrored image instead of its period image gives level 1's pixel (3, 16) a red of 38, not 178.
    /// </summary>
    [Fact]
    public void Direct_EqualsTheReduction_AtEveryLevel()
    {
        var token = TestContext.Current.CancellationToken;
        var set = DirectScene(null).Set(DirectOptions());

        Assert.True(set.HasDirectPath, set.Census.DirectPathReason);
        Assert.True(set.Census.DirectPath);
        Assert.Equal(0L, set.Census.DirectPathViolations);
        for (var level = 0; level < 5; level++)
        {
            var width = 4 * Cell >> level;
            var height = 3 * Cell >> level;
            Assert.Equal(TopDownRasterizer.RenderByReduction(set, level, 0, 0, width, height, token),
                TopDownRasterizer.RenderDirect(set, level, 0, 0, width, height, token));
        }

        var levelOne = TopDownRasterizer.Render(set, 1, 0, 0, 32, 24, token);
        var pixel = TopDownTestScene.Pixel(levelOne, 32, 3, 16);
        Assert.Equal(((byte)178, (byte)130, (byte)77, (byte)255), pixel);

        // The unmirrored image's plain repeat reads columns 0 and 1 where the period image holds 5 and 4.
        var unmirrored = (PeriodicRed(0) + PeriodicRed(1) + PeriodicRed(0) + PeriodicRed(1) + 2) >> 2;
        Assert.Equal(38, unmirrored);
        Assert.NotEqual(unmirrored, pixel.R);
    }

    /// <summary>
    ///     A precondition violation leaves the set to the reduction and is counted: a MASK quad over one cell (its two
    ///     triangles), and a quad over two cells. The masked cell's coarsest pixel is the reduction of the red quad showing
    ///     through the hole and the gray texels: (173, 45, 45). Near miss: the top cell's own surface alone (the gray quad
    ///     taken as opaque) would give (90, 90, 90).
    /// </summary>
    [Fact]
    public void Direct_AViolation_FallsBackToTheReduction_AndIsCounted()
    {
        var token = TestContext.Current.CancellationToken;
        var masked = DirectScene(static scene =>
        {
            var image = scene.AddImage(2, 2,
                static (x, _) => x == 0 ? ((byte)9, (byte)9, (byte)9, (byte)0) : ((byte)90, (byte)90, (byte)90, (byte)255));
            scene.AddQuad((2 * Cell, 2 * Cell, 3 * Cell, 3 * Cell), 1, scene.AddTextured("mask", image, SceneAlphaMode.Mask));
        }).Set(DirectOptions());
        var wide = DirectScene(static scene =>
                scene.AddQuad((0, 2 * Cell, 2 * Cell, 3 * Cell), 1, scene.AddFactor("wide", new Vector4(0.5f, 0.5f, 0, 1))))
            .Set(DirectOptions());

        (TopDownSurfaceSet Set, string Reason)[] cases = [(masked, "MASK"), (wide, "more than one cell")];
        foreach (var (set, reason) in cases)
        {
            Assert.False(set.HasDirectPath);
            Assert.False(set.Census.DirectPath);
            Assert.Equal(2L, set.Census.DirectPathViolations);
            Assert.Contains(reason, set.Census.DirectPathReason, StringComparison.Ordinal);
            Assert.Throws<InvalidOperationException>(() => TopDownRasterizer.RenderDirect(set, 4, 0, 0, 4, 3, token));
        }

        var coarsest = TopDownRasterizer.Render(masked, 4, 0, 0, 4, 3, token);
        Assert.Equal(((byte)173, (byte)45, (byte)45, (byte)255), TopDownTestScene.Pixel(coarsest, 4, 2, 2));
    }

    /// <summary>
    ///     A 320-texel-wide image mapped in world space under mirrored repeat: at map x in [320, 640) the column is 639 - x,
    ///     and from 640 the pattern starts over. Near miss: plain repeat gives column x - 320 (0, not 319, at x = 320).
    /// </summary>
    [Fact]
    public void Finest_MirroredRepeat_RunsBackwardOnOddPeriods()
    {
        var scene = new TopDownTestScene();
        var image = scene.AddImage(320, 2, static (x, y) => ((byte)(x & 0xFF), (byte)(x >> 8), (byte)(10 + 50 * y), 255));
        scene.AddQuad((0, 0, 1280, 2), 0,
            scene.AddTextured("water", image, wrap: SceneTextureWrap.MirroredRepeat),
            (Vector2.Zero, new Vector2(4, 0), new Vector2(4, 1), Vector2.UnitY));

        var pixels = Finest(scene.Set(TopDownTestScene.Options(1, 1)), 1280, 2);

        for (var x = 0; x < 1280; x++)
        {
            var phase = x % 640;
            var column = phase < 320 ? phase : 639 - phase;
            Assert.Equal(((byte)(column & 0xFF), (byte)(column >> 8), (byte)10, (byte)255),
                TopDownTestScene.Pixel(pixels, 1280, x, 0));
        }

        var atBoundary = TopDownTestScene.Pixel(pixels, 1280, 320, 0);
        Assert.NotEqual(0, atBoundary.R | (atBoundary.G << 8));
    }

    /// <summary>
    ///     A material without a texture paints its linear factor re-encoded to sRGB: every byte value round-trips through
    ///     <see cref="XnGineModelTextures.SrgbToLinear" /> (the dry pit's own conversion), and a quad of the retail dry fill
    ///     (15, 15, 27) paints exactly that. Near miss: the linear factor taken as bytes gives (1, 1, 3).
    /// </summary>
    [Fact]
    public void Factor_RoundTripsEveryByte()
    {
        for (var value = 0; value < 256; value++)
        {
            var linear = XnGineModelTextures.SrgbToLinear((byte)value);
            var material = new TopDownMaterial("factor", SceneAlphaMode.Opaque, 0.5f, new Vector4(linear, linear, linear, 1),
                -1, SceneTextureWrap.Repeat, SceneTextureWrap.Repeat, true, TopDownVertexColors.Gltf);
            var (r, g, b, alpha) = material.Shade(uint.MaxValue, Vector4.One);
            Assert.Equal(((byte)value, (byte)value, (byte)value, 1.0), (r, g, b, alpha));
        }

        var scene = new TopDownTestScene();
        var dry = new Vector4(XnGineModelTextures.SrgbToLinear(15), XnGineModelTextures.SrgbToLinear(15),
            XnGineModelTextures.SrgbToLinear(27), 1);
        scene.AddQuad((0, 0, 2, 2), 0, scene.AddFactor("dry", dry));

        Assert.Equal(((byte)15, (byte)15, (byte)27, (byte)255),
            TopDownTestScene.Pixel(Finest(scene.Set(TopDownTestScene.Options(1, 1)), 2, 2), 2, 0, 0));
        Assert.Equal(((byte)1, (byte)1, (byte)3), (TopDownImage.RoundToByte(dry.X * 255),
            TopDownImage.RoundToByte(dry.Y * 255), TopDownImage.RoundToByte(dry.Z * 255)));
    }

    /// <summary>
    ///     Tile purity (design section 3.5): four 512-pixel tiles render the bytes one 1,024-pixel render does, at the finest
    ///     level and at level 1, over a repeating texture, a triangle crossing both tile edges and a BLEND quad.
    /// </summary>
    [Fact]
    public void Tiles_FourTilesEqualOneRender_AtTheFinestAndACoarseLevel()
    {
        var token = TestContext.Current.CancellationToken;
        var scene = new TopDownTestScene();
        var noise = scene.AddImage(64, 64, static (x, y) =>
            ((byte)((x * 37 + y * 91) & 0xFF), (byte)((x * 11 + y * 29 + 7) & 0xFF), (byte)(((x ^ y) * 4) & 0xFF), 255));
        scene.AddQuad((0, 0, 2048, 2048), 0, scene.AddTextured("noise", noise),
            (Vector2.Zero, new Vector2(32, 0), new Vector2(32, 32), new Vector2(0, 32)));
        scene.AddTriangle(new MapPoint(300, 200), new MapPoint(1800, 900), new MapPoint(700, 1700), 1,
            scene.AddFactor("red", new Vector4(1, 0, 0, 1)));
        scene.AddQuad((400, 400, 1300, 1100), 2,
            scene.AddFactor("glass", new Vector4(0, 0, 1, 0.5f), SceneAlphaMode.Blend));
        var set = scene.Set(TopDownTestScene.Options(1, 2));

        var finest = TopDownRasterizer.RenderFinest(set, 0, 0, 1024, 1024, null, token);
        Assert.Equal(finest, Tiled((x, y) => TopDownRasterizer.RenderFinest(set, x, y, 512, 512, null, token)));

        var coarse = TopDownRasterizer.Render(set, 1, 0, 0, 1024, 1024, token);
        Assert.Equal(coarse, Tiled((x, y) => TopDownRasterizer.Render(set, 1, x, y, 512, 512, token)));
    }

    /// <summary>
    ///     Reused reduction scratch gives the literal finest raster's repeated reductions, including partial chunks,
    ///     negative coordinates, authored geometry outside the ladder, slopes, mask holes and translucent overlap.
    ///     The high first region followed by a lower region discriminates stale depth/coverage between chunks.
    /// </summary>
    [Fact]
    public void Reduction_ReusedScratchMatchesLiteralPyramid_WithPartialChunksAndSpill()
    {
        var token = TestContext.Current.CancellationToken;
        var scene = new TopDownTestScene();
        scene.AddQuad((-12, -10, 815, 492), 0, scene.AddFactor("floor", new Vector4(1, 0, 0, 1)));
        scene.AddQuad((-12, -10, 400, 400), 8, scene.AddFactor("high", new Vector4(0, 0, 1, 1)));
        var holes = scene.AddImage(8, 4, static (x, y) =>
            ((byte)20, (byte)220, (byte)30, (byte)((x + y) % 2 == 0 ? 255 : 0)));
        scene.AddQuad((50, 40, 787, 480), 4, scene.AddTextured("mask", holes, SceneAlphaMode.Mask));
        scene.AddQuad((300, 100, 1100, 900), 6,
            scene.AddFactor("glass", new Vector4(0, 0, 1, 0.5f), SceneAlphaMode.Blend));
        var builder = new TopDownSurfaceBuilder(TopDownTestScene.Projection, TopDownTestScene.Options(1, 4, 512));
        var slope = Matrix4x4.Identity;
        slope.M12 = 0.01f;
        builder.Add(scene.Build(), slope, token);
        var set = builder.Build(token);
        Assert.False(set.HasDirectPath);
        Assert.True(set.Census.TrianglesOutsideLadder > 0);

        const int level = 3;
        const int width = 123;
        const int height = 67;
        var expected = TopDownRasterizer.RenderFinest(set, -24, -40, width * 8, height * 8, null, token);
        for (var step = 0; step < level; step++)
        {
            expected = TopDownImage.Reduce(expected, width * (8 >> step), height * (8 >> step));
        }

        var actual = new byte[width * height * 4];
        Array.Fill(actual, (byte)0xCC);
        TopDownRasterizer.RenderInto(set, level, -3, -5, width, height, actual, token);

        Assert.Equal(expected, actual);
        Assert.Contains(actual, static value => value != 0);
        Assert.Contains(actual.Where((_, index) => index % 4 == 3), static alpha => alpha == 0);
    }

    /// <summary>
    ///     A padded tile whose clamped edge bin contains triangles still has no drawable scan. It clears borrowed pixels
    ///     without allocating the old three 512-square depth arrays (3.25 MiB); no geometry or ladder clipping is assumed.
    /// </summary>
    [Fact]
    public void Finest_EmptyPaddedTileClearsOutputWithoutDepthAllocation()
    {
        var token = TestContext.Current.CancellationToken;
        var scene = new TopDownTestScene();
        scene.AddQuad((0, 0, 32, 32), 0, scene.AddFactor("red", new Vector4(1, 0, 0, 1)));
        var set = scene.Set(TopDownTestScene.Options(1, 1, 512));
        var output = new byte[512 * 512 * 4];
        Array.Fill(output, (byte)0xCC);
        Assert.NotEmpty(set.TrianglesIn(1024, 0, 512, 512));

        var before = GC.GetAllocatedBytesForCurrentThread();
        TopDownRasterizer.RenderInto(set, 0, 1024, 0, 512, 512, output, token);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.True(allocated < 64 * 1024, $"An empty region allocated {allocated} bytes.");
        Assert.True(output.All(static value => value == 0));
    }

    /// <summary>Cancellation before a reduction owns scratch neither writes a borrowed destination nor publishes pixels.</summary>
    [Fact]
    public void Reduction_CanceledBeforeWorkPreservesDestination()
    {
        var scene = new TopDownTestScene();
        scene.AddQuad((0, 0, 512, 512), 0, scene.AddFactor("red", new Vector4(1, 0, 0, 1)));
        var set = scene.Set(TopDownTestScene.Options(1, 4, 512));
        var output = new byte[64 * 64 * 4];
        Array.Fill(output, (byte)0xCC);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(() =>
            TopDownRasterizer.RenderInto(set, 3, 0, 0, 64, 64, output, cancellation.Token));
        Assert.True(output.All(static value => value == 0xCC));
    }

    /// <summary>
    ///     The bins (DR4): a triangle in each of two tiles and one crossing x = 512 (its centroid in tile 0): tile 1 lists
    ///     the second and the crossing triangle, renders the bytes it renders with every triangle tested, and shows the
    ///     crossing triangle's part. Near miss: binning by centroid alone lists only the second triangle for tile 1 and drops
    ///     that part (pixel (520, 310) turns background).
    /// </summary>
    [Fact]
    public void Bins_ListEveryOverlappingTriangle_AndATileRendersFromItsBin()
    {
        var token = TestContext.Current.CancellationToken;
        var scene = new TopDownTestScene();
        scene.AddTriangle(new MapPoint(100, 100), new MapPoint(300, 100), new MapPoint(100, 300), 0,
            scene.AddFactor("red", new Vector4(1, 0, 0, 1)));
        scene.AddTriangle(new MapPoint(700, 100), new MapPoint(900, 100), new MapPoint(700, 300), 0,
            scene.AddFactor("green", new Vector4(0, 1, 0, 1)));
        scene.AddTriangle(new MapPoint(300, 300), new MapPoint(560, 300), new MapPoint(300, 400), 1,
            scene.AddFactor("blue", new Vector4(0, 0, 1, 1)));
        var set = scene.Set(TopDownTestScene.Options(1, 1, 1024));

        Assert.Equal(512, set.BinPixels);
        Assert.Equal([0, 2], set.TrianglesInTile(0, 0));
        Assert.Equal([1, 2], set.TrianglesInTile(1, 0));
        Assert.Empty(set.TrianglesInTile(0, 1));
        var binned = TopDownRasterizer.RenderFinest(set, 512, 0, 512, 512, null, token);
        Assert.Equal(TopDownRasterizer.RenderFinest(set, 512, 0, 512, 512, [0, 1, 2], token), binned);
        Assert.Equal(Blue, TopDownTestScene.Pixel(binned, 512, 8, 310));

        var centroid = TopDownRasterizer.RenderFinest(set, 512, 0, 512, 512, [1], token);
        Assert.Equal(((byte)0, (byte)0, (byte)0, (byte)0), TopDownTestScene.Pixel(centroid, 512, 8, 310));
    }

    /// <summary>
    ///     Pixel centers: at 0.5 pixels a unit, a quad whose east edge lies at map x = 128 covers pixel 63 (center x 127) and
    ///     not pixel 64 (center x 129). Near miss: sampling at the pixel's corner puts pixel 64's sample on the edge (x 128),
    ///     which covers it.
    /// </summary>
    [Fact]
    public void Finest_SamplesPixelCenters()
    {
        var scene = new TopDownTestScene();
        scene.AddQuad((0, 0, 128, 16), 0, scene.AddFactor("red", new Vector4(1, 0, 0, 1)));
        const double density = 0.5;
        var set = scene.Set(TopDownTestScene.Options(density, 1));

        var pixels = Finest(set, 70, 8);

        Assert.Equal(255, TopDownTestScene.Pixel(pixels, 70, 63, 2).A);
        Assert.Equal(0, TopDownTestScene.Pixel(pixels, 70, 64, 2).A);
        Assert.Equal(129, set.Ladder.PixelCenter(0, 64, 2).X);
        Assert.NotNull(set.TopAt(new MapPoint(64 / density, 5)));
    }

    /// <summary>The direct path's options: 1 pixel a unit, five levels (16 to 1 pixels a cell), the 4 x 3 grid of 16-unit cells.</summary>
    private static TopDownBuildOptions DirectOptions()
    {
        return new TopDownBuildOptions(TopDownLevelLadder.ForCells(new MapPoint(0, 0), Cell, 4, 3, Cell))
        {
            CellGrid = new TopDownCellGrid(new MapPoint(0, 0), Cell, 4, 3)
        };
    }

    private static byte[] Finest(TopDownSurfaceSet set, int width, int height)
    {
        return TopDownRasterizer.RenderFinest(set, 0, 0, width, height, null, TestContext.Current.CancellationToken);
    }

    /// <summary>A 1,024-pixel square assembled from its four 512-pixel tiles.</summary>
    private static byte[] Tiled(Func<int, int, byte[]> render)
    {
        const int size = 1024;
        const int tile = 512;
        var output = new byte[size * size * 4];
        for (var y = 0; y < size; y += tile)
        {
            for (var x = 0; x < size; x += tile)
            {
                var pixels = render(x, y);
                for (var row = 0; row < tile; row++)
                {
                    Array.Copy(pixels, row * tile * 4, output, ((y + row) * size + x) * 4, tile * 4);
                }
            }
        }

        return output;
    }

    /// <summary>
    ///     The direct path's scene over a 4 x 3 grid of 16-unit cells: row 0 the four orientations with columns along map x,
    ///     row 1 the four with columns along map y, each a quad of an 8 x 8 image; row 2 two cells of the mirrored 6 x 5 image
    ///     mapped in world space (u = x / 6, v = y / 5) and two constant quads; then whatever <paramref name="extra" /> adds.
    /// </summary>
    private static TopDownTestScene DirectScene(Action<TopDownTestScene>? extra)
    {
        var scene = new TopDownTestScene();
        var image = scene.AddImage(8, 8,
            static (x, y) => ((byte)(4 * (x + 8 * y)), (byte)(255 - 30 * x), (byte)(30 * y), 255));
        var dihedral = scene.AddTextured("dihedral", image);
        for (var orientation = 0; orientation < 8; orientation++)
        {
            var (column, row) = (orientation % 4, orientation / 4);
            scene.AddQuad((column * Cell, row * Cell, (column + 1) * Cell, (row + 1) * Cell), 0, dihedral,
                Orientation(orientation >= 4, (orientation & 1) != 0, (orientation & 2) != 0));
        }

        var periodic = scene.AddTextured("periodic", scene.AddImage(6, 5, static (x, y) =>
            ((byte)PeriodicRed(x), (byte)(30 + 40 * y), 77, 255)), wrap: SceneTextureWrap.MirroredRepeat);
        for (var column = 0; column < 2; column++)
        {
            float x0 = column * Cell;
            float x1 = (column + 1) * Cell;
            const float y0 = 2 * Cell;
            const float y1 = 3 * Cell;
            scene.AddQuad((x0, y0, x1, y1), 0, periodic, (new Vector2(x0 / 6, y0 / 5), new Vector2(x1 / 6, y0 / 5),
                new Vector2(x1 / 6, y1 / 5), new Vector2(x0 / 6, y1 / 5)));
        }

        scene.AddQuad((2 * Cell, 2 * Cell, 3 * Cell, 3 * Cell), 0, scene.AddFactor("red", new Vector4(1, 0, 0, 1)));
        scene.AddQuad((3 * Cell, 2 * Cell, 4 * Cell, 3 * Cell), 0,
            scene.AddFactor("dim", new Vector4(XnGineModelTextures.SrgbToLinear(40), XnGineModelTextures.SrgbToLinear(90),
                XnGineModelTextures.SrgbToLinear(140), 1)));
        extra?.Invoke(scene);
        return scene;
    }

    /// <summary>The periodic image's red: 20 + 35 x.</summary>
    private static int PeriodicRed(int x)
    {
        return 20 + 35 * x;
    }

    /// <summary>The stepwise-rounding image: 2 on even rows and 1 on odd ones, except its south-east block (1, 1, 0, 0).</summary>
    private static byte StepValue(int x, int y)
    {
        if (x >= 2 && y >= 2)
        {
            return y == 2 ? (byte)1 : (byte)0;
        }

        return y % 2 == 0 ? (byte)2 : (byte)1;
    }

    /// <summary>
    ///     A cell quad's corner texture coordinates in one of the eight dihedral orientations: corner (cx, cy) takes
    ///     (a, b) = swap ? (cy, cx) : (cx, cy), then u = flipS ? 1 - a : a and v = flipT ? 1 - b : b.
    /// </summary>
    private static (Vector2 NorthWest, Vector2 NorthEast, Vector2 SouthEast, Vector2 SouthWest) Orientation(bool swap,
        bool flipS, bool flipT)
    {
        return (Corner(0, 0), Corner(1, 0), Corner(1, 1), Corner(0, 1));

        Vector2 Corner(float cx, float cy)
        {
            var (a, b) = swap ? (cy, cx) : (cx, cy);
            return new Vector2(flipS ? 1 - a : a, flipT ? 1 - b : b);
        }
    }

    private static double Linear(int value)
    {
        var c = value / 255.0;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    private static int Encode(double linear)
    {
        var encoded = linear <= 0.0031308 ? 12.92 * linear : 1.055 * Math.Pow(linear, 1 / 2.4) - 0.055;
        return (int)Math.Floor(encoded * 255 + 0.5);
    }
}
