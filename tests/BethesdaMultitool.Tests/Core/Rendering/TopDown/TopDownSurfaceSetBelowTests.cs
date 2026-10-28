using System.Numerics;
using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Rendering.TopDown;

/// <summary>
///     A top view's height cut (<see cref="TopDownSurfaceSet.Below" />, the Daggerfall dungeon storeys' slices) and the census
///     of triangles outside the ladder (<see cref="TopDownCensus.TrianglesOutsideLadder" />), on synthetic scenes in
///     <see cref="TopDownTestScene.Space" /> (map (x, y) is document (X, Z), height document Y), each with its near miss.
/// </summary>
public sealed class TopDownSurfaceSetBelowTests
{
    /// <summary>
    ///     Two floors over one square, at heights 0 and 256: the whole set shows the upper one; cut at 256 the lower one (the
    ///     cut is strict: the upper floor's corners are not below it, so both its triangles are dropped whole); cut just
    ///     above 256 the upper one again (the near miss an inclusive reading would give at exactly 256); cut at 0 nothing.
    /// </summary>
    [Fact]
    public void Below_KeepsTheLowerOfTwoStackedFloors()
    {
        var scene = new TopDownTestScene();
        var lower = scene.AddFactor("lower", new Vector4(1, 0, 0, 1));
        var upper = scene.AddFactor("upper", new Vector4(0, 0, 1, 1));
        scene.AddQuad((0, 0, 64, 64), 0, lower);
        scene.AddQuad((0, 0, 64, 64), 256, upper);
        var set = scene.Set(TopDownTestScene.Options(1, 1, 128));
        var point = new MapPoint(32, 32);

        Assert.Equal("upper", set.TopAt(point)?.Material);
        var cut = set.Below(256, TestContext.Current.CancellationToken);
        Assert.Equal("lower", cut.TopAt(point)?.Material);
        Assert.Equal(2, cut.TriangleCount);
        Assert.Equal((2L, 2L, 0L), (cut.Census.TrianglesKept, cut.Census.TrianglesAboveCut, cut.Census.TrianglesClipped));
        Assert.Equal(2L, cut.Census.Materials["lower"].Triangles);
        Assert.False(cut.Census.Materials.ContainsKey("upper"));

        Assert.Equal("upper", set.Below(256.5, TestContext.Current.CancellationToken).TopAt(point)?.Material);
        Assert.Null(set.Below(0, TestContext.Current.CancellationToken).TopAt(point));
        Assert.Throws<ArgumentOutOfRangeException>(() => set.Below(double.NaN, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     A ramp over map x 0 to 64 rising from height 0 to 512, its texture eight columns across it, cut at 256 (map x 32):
    ///     both of its triangles straddle the cut, one keeps one corner (one triangle) and the other two (two triangles), so 3
    ///     are kept and 2 clipped; the kept part ends at x 32, its height at x 16 is 128, and every pixel center below the
    ///     cut shows the very texel the whole set shows there, while every pixel above it is empty. ⚠ Near miss: dropping
    ///     straddling triangles leaves the lower half uncovered too (pixel 16 empty).
    /// </summary>
    [Fact]
    public void Below_ClipsARampWithInterpolatedTexture()
    {
        var token = TestContext.Current.CancellationToken;
        var set = RampSet(TopDownTestScene.Options(1, 1, 64), false);

        var cut = set.Below(256, token);

        Assert.Equal((3L, 0L, 2L), (cut.Census.TrianglesKept, cut.Census.TrianglesAboveCut, cut.Census.TrianglesClipped));
        var hit = cut.TopAt(new MapPoint(16, 32));
        Assert.True(hit.HasValue);
        Assert.Equal(128, hit.Value.Height, 9);
        Assert.Null(cut.TopAt(new MapPoint(48, 32)));
        Assert.NotNull(set.TopAt(new MapPoint(48, 32)));
        for (var k = 0; k < cut.TriangleCount; k++)
        {
            ref readonly var triangle = ref cut.Triangle(k);
            Assert.True(triangle.MaxX <= 32 + 1e-9, "the kept part ends where the ramp crosses the cut");
        }

        var whole = TopDownRasterizer.Render(set, 0, 0, 0, 64, 64, token);
        var below = TopDownRasterizer.Render(cut, 0, 0, 0, 64, 64, token);
        for (var y = 0; y < 64; y++)
        {
            for (var x = 0; x < 64; x++)
            {
                if (x < 32)
                {
                    Assert.Equal(TopDownTestScene.Pixel(whole, 64, x, y), TopDownTestScene.Pixel(below, 64, x, y));
                }
                else
                {
                    Assert.Equal(0, TopDownTestScene.Pixel(below, 64, x, y).A);
                }
            }
        }

        Assert.Equal(255, TopDownTestScene.Pixel(below, 64, 16, 32).A);
    }

    /// <summary>
    ///     A vertex-colored ramp cut at 256 keeps its colors: every clipped piece names a new color triple appended after the
    ///     source's, and the cut set's color at a pixel below the cut equals the whole set's within one step of rounding. A
    ///     second floor far away (map 1,600 to 1,700, height 1,000) lies wholly above the cut: its finest tile's bin holds it
    ///     in the whole set and is empty in the cut set (the bins are rebuilt).
    /// </summary>
    [Fact]
    public void Below_RebinsAndKeepsColors()
    {
        var token = TestContext.Current.CancellationToken;
        var set = RampSet(TopDownTestScene.Options(1, 1, 2048), true);
        var tile = (int)(1650.0 / set.BinPixels);

        var cut = set.Below(256, token);

        Assert.NotEmpty(set.TrianglesInTile(tile, tile));
        Assert.Empty(cut.TrianglesInTile(tile, tile));
        for (var k = 0; k < cut.TriangleCount; k++)
        {
            Assert.True(cut.Triangle(k).Colors >= 0, "every piece of a vertex-colored triangle keeps vertex colors");
        }

        var whole = TopDownRasterizer.Render(set, 0, 0, 0, 64, 64, token);
        var below = TopDownRasterizer.Render(cut, 0, 0, 0, 64, 64, token);
        foreach (var (x, y) in new[] { (4, 10), (16, 32), (28, 60), (31, 1) })
        {
            var expected = TopDownTestScene.Pixel(whole, 64, x, y);
            var actual = TopDownTestScene.Pixel(below, 64, x, y);
            Assert.InRange(Math.Abs(expected.R - actual.R), 0, 1);
            Assert.InRange(Math.Abs(expected.G - actual.G), 0, 1);
            Assert.InRange(Math.Abs(expected.B - actual.B), 0, 1);
            Assert.Equal(expected.A, actual.A);
        }
    }

    /// <summary>
    ///     A cut leaves its source as it was (census and pixels) and shares its materials, decoded images and options rather
    ///     than copying them; its own surfaces (<see cref="TopDownSurfaceSet.SurfaceBytes" />) are counted apart.
    /// </summary>
    [Fact]
    public void Below_LeavesTheSourceUnchanged_AndSharesItsImages()
    {
        var token = TestContext.Current.CancellationToken;
        var set = RampSet(TopDownTestScene.Options(1, 1, 64), false);
        var kept = set.Census.TrianglesKept;
        var before = TopDownRasterizer.Render(set, 0, 0, 0, 64, 64, token);

        var cut = set.Below(256, token);

        Assert.Equal(kept, set.Census.TrianglesKept);
        Assert.Equal(0L, set.Census.TrianglesClipped);
        Assert.Equal(before, TopDownRasterizer.Render(set, 0, 0, 0, 64, 64, token));
        Assert.Same(set.Image(0), cut.Image(0));
        Assert.Same(set.Options, cut.Options);
        Assert.Same(set.Materials, cut.Materials);
        Assert.True(cut.SurfaceBytes > 0);
        Assert.Equal(set.ImageBytes, cut.ImageBytes);
    }

    /// <summary>
    ///     Over a 64-unit ladder: a quad inside, a triangle reaching map x 80 and a triangle whose corner lies exactly on the
    ///     ladder's east edge: only the second is counted outside (its corners, not its centroid at x 60, decide). ⚠ Near
    ///     misses: counting by centroid gives 0; counting an edge as outside gives 2.
    /// </summary>
    [Fact]
    public void Census_CountsTrianglesOutsideTheLadder()
    {
        var scene = new TopDownTestScene();
        var material = scene.AddFactor("gray", new Vector4(0.5f, 0.5f, 0.5f, 1));
        scene.AddQuad((0, 0, 32, 32), 0, material);
        scene.AddTriangle(new MapPoint(50, 10), new MapPoint(80, 10), new MapPoint(50, 40), 0, material);
        scene.AddTriangle(new MapPoint(40, 40), new MapPoint(64, 40), new MapPoint(40, 60), 0, material);

        var set = scene.Set(TopDownTestScene.Options(1, 1, 64));

        Assert.Equal(4L, set.Census.TrianglesKept);
        Assert.Equal(1L, set.Census.TrianglesOutsideLadder);
        Assert.Equal(1L, set.Below(1, TestContext.Current.CancellationToken).Census.TrianglesOutsideLadder);
    }

    /// <summary>
    ///     The ramp document: a textured (eight columns of distinct colors) or vertex-colored quad over map (0, 0) to (64, 64)
    ///     rising along map x from height 0 to 512, facing up, and with vertex colors a flat floor at 1,000 over (1,600,
    ///     1,600) to (1,700, 1,700).
    /// </summary>
    private static TopDownSurfaceSet RampSet(TopDownBuildOptions options, bool colored)
    {
        var scene = new TopDownTestScene();
        var image = scene.AddImage(8, 1, static (x, _) => ((byte)(30 * x), (byte)(255 - 30 * x), 7, 255));
        var material = colored
            ? scene.AddFactor("white", Vector4.One)
            : scene.AddTextured("ramp", image, wrap: SceneTextureWrap.ClampToEdge);
        if (colored)
        {
            scene.AddQuad((1600, 1600, 1700, 1700), 1000, material);
        }

        var built = scene.Build();
        var red = colored ? new Vector4(1, 0, 0, 1) : Vector4.One;
        var green = colored ? new Vector4(0, 1, 0, 1) : Vector4.One;
        var blue = colored ? new Vector4(0, 0, 1, 1) : Vector4.One;
        SceneVertex[] vertices =
        [
            new(new Vector3(0, 0, 64), Vector3.UnitY, red, new Vector2(0, 1)),
            new(new Vector3(64, 512, 64), Vector3.UnitY, green, new Vector2(1, 1)),
            new(new Vector3(64, 512, 0), Vector3.UnitY, blue, new Vector2(1, 0)),
            new(new Vector3(0, 0, 0), Vector3.UnitY, green, Vector2.Zero)
        ];
        var ramp = new ScenePrimitive("ramp", vertices, [0, 1, 2, 0, 2, 3], material);
        var primitives = built.Meshes[0].Primitives.Append(ramp).ToArray();
        var document = new ModelDocument("bmt.test.top-down", "ramp", [new SceneDefinition("scene", [0])],
            [new SceneNode("level", Matrix4x4.Identity, meshIndex: 0)], [new SceneMesh("primitives", primitives)],
            built.Materials, built.Images, built.Samplers);
        var builder = new TopDownSurfaceBuilder(TopDownTestScene.Projection, options);
        builder.Add(document, Matrix4x4.Identity, TestContext.Current.CancellationToken);
        return builder.Build(TestContext.Current.CancellationToken);
    }
}
