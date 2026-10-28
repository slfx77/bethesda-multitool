using System.Numerics;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Rendering.TopDown;

/// <summary>
///     The top view's input (<see cref="TopDownSurfaceBuilder" />, <see cref="WorldTopDown" />, design section 3.1): the
///     projection against <see cref="MapCoordinateSpace.TryFromWorld" />, the walk's skips, the layer policy the 3D view
///     lowers with plus the hidden sets, instance placement, and a model that fails to load.
/// </summary>
public sealed class TopDownSurfaceBuilderTests
{
    /// <summary>
    ///     The affine projection equals <see cref="MapCoordinateSpace.TryFromWorld" /> at 200 random points of an oblique,
    ///     non-orthogonal frame, and the height is the component along the normalized world up.
    /// </summary>
    [Fact]
    public void Projection_EqualsTryFromWorld()
    {
        var space = new MapCoordinateSpace("oblique", null, "unit", new Vector3(3, -2, 5), new Vector3(2, 0.5f, 0),
            new Vector3(0.25f, 0, -3));
        var projection = TopDownProjection.FromCoordinates(space, new Vector3(0, 2, 0));
        var random = new Random(20261014);
        for (var sample = 0; sample < 200; sample++)
        {
            var world = new Vector3(Next(random), Next(random), Next(random));
            Assert.True(space.TryFromWorld(world, out var expected));

            var actual = projection.ToMap(world);

            Assert.Equal(expected.X, actual.X, 1e-9 * Math.Max(1, Math.Abs(expected.X)));
            Assert.Equal(expected.Y, actual.Y, 1e-9 * Math.Max(1, Math.Abs(expected.Y)));
            Assert.Equal(world.Y, projection.Height(world), 1e-9 * Math.Max(1, Math.Abs(world.Y)));
        }

        Assert.Throws<ArgumentException>(() =>
            TopDownProjection.FromCoordinates(new MapCoordinateSpace("plain", null, "unit"), Vector3.UnitY));
        Assert.Throws<ArgumentException>(() => TopDownProjection.FromCoordinates(space, Vector3.Zero));
    }

    /// <summary>
    ///     The walk keeps the visible node's quad and skips a hidden node with its child, a sky node and a camera-facing
    ///     billboard node, and a collision primitive, counting each.
    /// </summary>
    [Fact]
    public void Walk_SkipsHiddenBillboardSkyAndNonRenderGeometry()
    {
        var token = TestContext.Current.CancellationToken;
        var material = new SceneMaterial("red", new Vector4(1, 0, 0, 1), null, SceneAlphaMode.Opaque, 0.5f, true);
        SceneMesh[] meshes =
        [
            new("kept", [Quad(0)]),
            new("hidden", [Quad(1)]),
            new("child", [Quad(2)]),
            new("sky", [Quad(3)]),
            new("billboard", [Quad(4)]),
            new("collision", [Quad(5, purpose: ScenePrimitivePurpose.Collision)])
        ];
        SceneNode[] nodes =
        [
            new("root", Matrix4x4.Identity, [1, 2, 4, 5], meshIndex: 0),
            new("hidden", Matrix4x4.Identity, [3], meshIndex: 1) { Visible = false },
            new("sky", Matrix4x4.Identity, meshIndex: 3, presentation: new SceneNodePresentation(isSky: true)),
            new("child", Matrix4x4.Identity, meshIndex: 2),
            new("billboard", Matrix4x4.Identity, meshIndex: 4,
                presentation: new SceneNodePresentation(billboard: SceneBillboardMode.CameraPlane)),
            new("collision", Matrix4x4.Identity, meshIndex: 5)
        ];
        var document = new ModelDocument("bmt.test.walk", "walk", [new SceneDefinition("scene", [0])], nodes, meshes,
            [material]);
        var builder = new TopDownSurfaceBuilder(TopDownTestScene.Projection, TopDownTestScene.Options(1, 1));

        builder.Add(document, Matrix4x4.Identity, token);
        var set = builder.Build(token);

        Assert.Equal(2L, set.Census.TrianglesKept);
        Assert.Equal(2L, set.Census.TrianglesSeen);
        Assert.Equal(2, set.Census.HiddenNodes);
        Assert.Equal(2, set.Census.BillboardNodes);
        Assert.Equal(1L, set.Census.NonRenderPrimitives);
        Assert.NotNull(set.TopAt(new MapPoint(0.5, 0.5)));
        Assert.Null(set.TopAt(new MapPoint(1.5, 0.5)));
    }

    /// <summary>
    ///     The layer policy the 3D view lowers with (<see cref="WorldSceneLayerLowering" />): a default-off set's member is
    ///     drawn, an exclusive group draws its default-on alternative and not the other, and a set the adapter or the top
    ///     view turns off (here <c>adapter.off</c> and <c>scene.ceilings</c>) is hidden. The kept materials are exactly the
    ///     meshes of the nodes the 3D view's own lowering of the same document leaves visible.
    /// </summary>
    [Fact]
    public async Task Layers_FollowTheWorldViewPolicy_AndTheHiddenSets()
    {
        var token = TestContext.Current.CancellationToken;
        var document = LayeredDocument();
        IReadOnlySet<string> hidden = new HashSet<string>(StringComparer.Ordinal) { "adapter.off", "scene.ceilings" };
        var options = TopDownTestScene.Options(1, 1) with { HiddenLayerSets = hidden };

        var set = await WorldTopDown.BuildAsync(Scene(Instance(1, "model", 0)),
            (_, _) => ValueTask.FromResult<ModelDocument?>(document), options, token);
        var lowered = WorldSceneLayerLowering.Lower(document, "model", hidden, token).Document;
        var visible = new List<string>();
        foreach (var node in lowered.Nodes)
        {
            if (node.Visible && node.MeshIndex is { } mesh)
            {
                visible.Add(lowered.Materials[lowered.Meshes[mesh].Primitives[0].MaterialIndex ?? 0].Name);
            }
        }

        visible.Sort(StringComparer.Ordinal);

        Assert.Equal(["always", "default-off", "group-default"], set.Census.Materials.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(visible, set.Census.Materials.Keys.Order(StringComparer.Ordinal));
    }

    /// <summary>
    ///     Each instance is placed by its transform: one model at x + 0 and at x + 10, two units higher, shows at both places
    ///     with its height; a point between them shows nothing.
    /// </summary>
    [Fact]
    public async Task Instances_ArePlacedByTheirTransforms()
    {
        var token = TestContext.Current.CancellationToken;
        var scene = new TopDownTestScene();
        scene.AddQuad((0, 0, 2, 2), 1, scene.AddFactor("red", new Vector4(1, 0, 0, 1)));
        var model = scene.Build();
        var world = Scene(Instance(1, "model", 0), Instance(2, "model", 10, 2));

        var set = await WorldTopDown.BuildAsync(world, (_, _) => ValueTask.FromResult<ModelDocument?>(model),
            TopDownTestScene.Options(1, 1), token);

        Assert.Equal(2, set.Census.Instances);
        Assert.Equal(1, Assert.NotNull(set.TopAt(new MapPoint(1, 1))).Height, 1e-9);
        Assert.Equal(3, Assert.NotNull(set.TopAt(new MapPoint(11, 1))).Height, 1e-9);
        Assert.Null(set.TopAt(new MapPoint(6, 1)));
    }

    /// <summary>Repeated placements share decoded resources while distinct documents with equal names remain distinct.</summary>
    [Fact]
    public void Instances_ShareOnlyTheirOwnDocumentResources()
    {
        var token = TestContext.Current.CancellationToken;
        var red = TexturedDocument([200, 0, 0, 255]);
        var blue = TexturedDocument([0, 0, 200, 255]);
        var builder = new TopDownSurfaceBuilder(TopDownTestScene.Projection, TopDownTestScene.Options(1, 1));
        builder.Add(red, Matrix4x4.Identity, token);
        builder.Add(red, Matrix4x4.CreateTranslation(2, 0, 0), token);
        builder.Add(blue, Matrix4x4.CreateTranslation(4, 0, 0), token);

        var set = builder.Build(token);
        var pixels = TopDownRasterizer.RenderFinest(set, 0, 0, 5, 1, null, token);

        Assert.Equal(3, set.Census.Instances);
        Assert.Equal(6L, set.Census.TrianglesKept);
        Assert.Equal(2, set.Materials.Count);
        var redImage = set.Image(set.Materials[0].Image);
        var blueImage = set.Image(set.Materials[1].Image);
        Assert.NotNull(redImage);
        Assert.NotNull(blueImage);
        Assert.NotSame(redImage, blueImage);
        Assert.Equal(((byte)200, (byte)0, (byte)0, (byte)255), TopDownTestScene.Pixel(pixels, 5, 0, 0));
        Assert.Equal(((byte)200, (byte)0, (byte)0, (byte)255), TopDownTestScene.Pixel(pixels, 5, 2, 0));
        Assert.Equal(((byte)0, (byte)0, (byte)200, (byte)255), TopDownTestScene.Pixel(pixels, 5, 4, 0));
        return;

        static ModelDocument TexturedDocument(byte[] rgba)
        {
            var png = TruecolorPngEncoder.Encode(1, 1, rgba, true);
            return new ModelDocument("bmt.test.repeated", "same name", [new SceneDefinition("scene", [0])],
                [new SceneNode("root", Matrix4x4.Identity, meshIndex: 0)],
                [new SceneMesh("quad", [Quad(0)])],
                [new SceneMaterial("same material", Vector4.One, new SceneTextureBinding(0, 0),
                    SceneAlphaMode.Opaque, 0.5f, true)],
                [new SceneImage("same image", png)],
                [new SceneSampler(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat)]);
        }
    }

    /// <summary>
    ///     A model that fails to load (the loader has none, or throws) leaves the set without its faces and a census reason,
    ///     and the other instance is still built.
    /// </summary>
    [Fact]
    public async Task AFailedModel_IsLeftOut_WithItsReason()
    {
        var token = TestContext.Current.CancellationToken;
        var scene = new TopDownTestScene();
        scene.AddQuad((0, 0, 2, 2), 0, scene.AddFactor("red", new Vector4(1, 0, 0, 1)));
        var model = scene.Build();
        var world = Scene(Instance(1, "good", 0), Instance(2, "missing", 10), Instance(3, "broken", 20));

        var set = await WorldTopDown.BuildAsync(world, Load, TopDownTestScene.Options(1, 1), token);

        Assert.Equal(3, set.Census.Instances);
        Assert.Equal(2L, set.Census.TrianglesKept);
        Assert.Equal(2, set.Census.FailedInstances.Count);
        Assert.Contains(set.Census.FailedInstances, static failure => failure.ModelKey == "missing" &&
                                                                      failure.Reason.Contains("no model",
                                                                          StringComparison.Ordinal));
        Assert.Contains(set.Census.FailedInstances,
            static failure => failure.ModelKey == "broken" && failure.Reason == "bad bytes");
        Assert.Contains("2 of 3 instance(s) failed", set.Census.Describe(), StringComparison.Ordinal);
        return;

        ValueTask<ModelDocument?> Load(string key, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return key switch
            {
                "good" => ValueTask.FromResult<ModelDocument?>(model),
                "broken" => throw new InvalidDataException("bad bytes"),
                _ => ValueTask.FromResult<ModelDocument?>(null)
            };
        }
    }

    /// <summary>
    ///     An image is decoded once per document image and a texture transform is applied to the coordinates: a 2 x 1 image
    ///     bound with its u scaled by 0.5 shows only its left texel across the quad; an image that does not decode paints the
    ///     factor and is counted.
    /// </summary>
    [Fact]
    public void Materials_ApplyTheTextureTransform_AndCountUndecodedImages()
    {
        var token = TestContext.Current.CancellationToken;
        var png = TruecolorPngEncoder.Encode(2, 1, [200, 0, 0, 255, 0, 200, 0, 255], true);
        var transform = new SceneTextureTransform(Vector2.Zero, new Vector2(0.5f, 1));
        SceneMaterial[] materials =
        [
            new("scaled", Vector4.One, new SceneTextureBinding(0, 0) { Transform = transform }, SceneAlphaMode.Opaque, 0.5f,
                true),
            new("broken", new Vector4(0, 0, 1, 1), new SceneTextureBinding(1, 0), SceneAlphaMode.Opaque, 0.5f, true)
        ];
        SceneMesh[] meshes =
        [
            new("quads", [Quad(0, 0, 0), Quad(5, 0, 1)])
        ];
        var document = new ModelDocument("bmt.test.materials", "materials", [new SceneDefinition("scene", [0])],
            [new SceneNode("root", Matrix4x4.Identity, meshIndex: 0)], meshes, materials,
            [new SceneImage("good", png), new SceneImage("broken", [1, 2, 3])],
            [new SceneSampler(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat)]);
        var builder = new TopDownSurfaceBuilder(TopDownTestScene.Projection, TopDownTestScene.Options(4, 1));

        builder.Add(document, Matrix4x4.Identity, token);
        var set = builder.Build(token);
        var pixels = TopDownRasterizer.RenderFinest(set, 0, 0, 24, 4, null, token);

        for (var x = 0; x < 4; x++)
        {
            Assert.Equal(((byte)200, (byte)0, (byte)0, (byte)255), TopDownTestScene.Pixel(pixels, 24, x, 1));
        }

        Assert.Equal(((byte)0, (byte)0, (byte)255, (byte)255), TopDownTestScene.Pixel(pixels, 24, 22, 1));
        Assert.Equal(1, set.Census.UndecodedImages);
    }

    /// <summary>
    ///     A unit quad facing up over map x from <paramref name="x" /> to x + 1 and y from 0 to 1, its texture spanning it
    ///     once.
    /// </summary>
    private static ScenePrimitive Quad(int x, int height = 0, int material = 0,
        ScenePrimitivePurpose purpose = ScenePrimitivePurpose.Render)
    {
        SceneVertex[] vertices =
        [
            new(new Vector3(x, height, 1), Vector3.UnitY, Vector4.One, new Vector2(0, 1)),
            new(new Vector3(x + 1, height, 1), Vector3.UnitY, Vector4.One, new Vector2(1, 1)),
            new(new Vector3(x + 1, height, 0), Vector3.UnitY, Vector4.One, new Vector2(1, 0)),
            new(new Vector3(x, height, 0), Vector3.UnitY, Vector4.One, Vector2.Zero)
        ];
        return new ScenePrimitive("quad" + x, vertices, [0, 1, 2, 0, 2, 3], material) { Purpose = purpose };
    }

    /// <summary>
    ///     A document of four nodes under a root, each a unit quad of its own material: always drawn, a default-off set's
    ///     member, an exclusive group's default-on and default-off alternatives, a member of <c>adapter.off</c> and one of
    ///     <c>scene.ceilings</c>.
    /// </summary>
    private static ModelDocument LayeredDocument()
    {
        string[] names = ["always", "default-off", "group-default", "group-other", "adapter-off", "ceiling"];
        var materials = names.Select(static name => new SceneMaterial(name, Vector4.One, null, SceneAlphaMode.Opaque, 0.5f,
            true)).ToArray();
        var meshes = names.Select((name, index) => new SceneMesh(name, [Quad(2 * index, 0, index)])).ToArray();
        var nodes = new List<SceneNode> { new("root", Matrix4x4.Identity, [1, 2, 3, 4, 5, 6]) };
        for (var index = 0; index < names.Length; index++)
        {
            nodes.Add(new SceneNode(names[index], Matrix4x4.Identity, meshIndex: index));
        }

        SceneLayerSet[] sets =
        [
            new("set.default-off", "default off", [2], false, "test"),
            new("set.group-default", "group default", [3], true, "test", "group"),
            new("set.group-other", "group other", [4], false, "test", "group"),
            new("adapter.off", "adapter off", [5], true, "test"),
            new("scene.ceilings", "ceilings", [6], true, "test")
        ];
        return new ModelDocument("bmt.test.layers", "layers", [new SceneDefinition("scene", [0])], nodes, meshes,
            materials, layerSets: sets);
    }

    /// <summary>A world scene in <see cref="TopDownTestScene.Space" /> holding the given instances.</summary>
    private static WorldSceneDocument Scene(params WorldSceneInstance[] instances)
    {
        return new WorldSceneDocument(TopDownTestScene.Space, Vector3.UnitY, SceneUnits.Unknown,
            new Bounds3(new Vector3(-64, -64, -64), new Vector3(64, 64, 64)))
        {
            Instances = instances
        };
    }

    /// <summary>An instance of a model translated along map x and up.</summary>
    private static WorldSceneInstance Instance(ulong id, string key, float x, float up = 0)
    {
        return new WorldSceneInstance(id, key, Matrix4x4.CreateTranslation(x, up, 0));
    }

    private static float Next(Random random)
    {
        return (float)(random.NextDouble() * 2000 - 1000);
    }
}
