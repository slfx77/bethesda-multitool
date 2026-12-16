using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Worlds.VanBuren;
using BethesdaMultitool.Tests.Core.Formats.VanBuren;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;
using Xunit;
using static BethesdaMultitool.Tests.Core.Worlds.VanBuren.VanBurenWorldTestData;

namespace BethesdaMultitool.Tests.Core.Worlds.VanBuren;

/// <summary>
///     A Van Buren level's 3D scene over a synthetic install: where its surfaces and placed objects stand, what its
///     materials hold for the draw route, how it opens and what a click on it says. Every expected value is worked out
///     by hand.
/// </summary>
public sealed class VanBurenWorldSceneTests
{
    private const string Level = "02_Yard";
    private const string LevelId = "van-buren/level/02_yard";
    private const string CowKey = "van-buren/object/02_yard/critterscow.crt";

    /// <summary>
    ///     The stored world is left-handed with Y up, the view right-handed with Z up: a stored (x, y, z) stands at
    ///     (x, z, y), and a floor whose front looks up in the game looks up here by the right-hand rule. ⚠ Near miss:
    ///     the same exchange without turning each triangle around draws every surface from its back.
    /// </summary>
    [Fact]
    public async Task ASurface_StandsUprightWithItsFrontOutward()
    {
        using var data = Install();
        await using var source = data.Open();
        var document = await ModelAsync(source, LevelId);

        var floor = document.Meshes[0].Primitives[0];
        var (a, b, c) = Corners(floor, 0);

        Assert.Equal((new Vector3(-1, -2, 0.5f), new Vector3(1, 0, 0.5f), new Vector3(-1, 0, 0.5f)), (a, b, c));
        Assert.True(Vector3.Cross(b - a, c - a).Z > 0);
        Assert.Equal(Vector3.UnitZ, floor.Vertices[0].Normal);
        Assert.Equal((VanBurenWorldFrame.MetersPerUnit, SceneHandedness.RightHanded),
            (document.Units!.MetersPerUnit, document.SourceBasis!.Handedness));
    }

    /// <summary>
    ///     A roof and what shows under it are layer sets of their own: roofs on, cutaways off, as the game loads a
    ///     level. A wall is no layer, since the game only fades it, and a cutaway that is also a roof never shows.
    /// </summary>
    [Fact]
    public async Task RoofsAndCutaways_AreLayerSets()
    {
        using var data = Install();
        await using var source = data.Open();
        var document = await ModelAsync(source, LevelId);

        Assert.Equal(["02 Yard", "surfaces", "roofs", "cutaways"], document.Nodes.Select(static node => node.Name));
        Assert.Equal([("van-buren.roofs", true, 2), ("van-buren.cutaways", false, 3)], document.LayerSets.Select(
            static set => (set.Id, set.DefaultOn, Assert.Single(set.Members))));
        Assert.Equal([8, 2, 2], document.Nodes.Skip(1).Select(node =>
            document.Meshes[node.MeshIndex!.Value].Primitives.Sum(static item => item.Indices.Count / 3)));
        Assert.Equal(VanBurenWorldDocumentSource.HiddenLayerSets,
            document.LayerSets.Where(static set => !set.DefaultOn).Select(static set => set.Id));
    }

    /// <summary>
    ///     What each surface's material holds. <c>SK_BASE_LM_2X</c> reads its light map alone, so its vertex color is
    ///     white; a surface without a light map takes its vertex color, which a document stores as linear light:
    ///     128/255 on display is 0.2159. ⚠ Near miss: times the map's 0.8, as an object's would be, it is 0.1340.
    /// </summary>
    [Fact]
    public async Task Materials_HoldWhatTheGamesShadersMultiply()
    {
        using var data = Install();
        await using var source = data.Open();
        var document = await ModelAsync(source, LevelId);

        var parts = document.Meshes[0].Primitives.ToDictionary(
            primitive => document.Materials[primitive.MaterialIndex!.Value].Name);

        Assert.Equal(["Brown.tga", "Brown.tga + Yard_0.ctx", "untextured"], parts.Keys.Order(StringComparer.Ordinal));
        var baked = parts["Brown.tga + Yard_0.ctx"];
        Assert.Equal(Vector4.One, baked.Vertices[0].Color);
        Assert.Equal(baked.Vertices.Select(static vertex => vertex.TexCoord),
            Assert.Single(baked.AdditionalTextureCoordinates).Values);
        var material = document.Materials[baked.MaterialIndex!.Value];
        Assert.True(VanBurenLevelShading.TryRead(material, out var shading));
        Assert.Equal((new VanBurenLevelShading(2, false), SceneAlphaMode.Opaque, 1), (shading, material.AlphaMode,
            material.OcclusionTexture!.Value.TextureCoordinateSet));
        Assert.NotEqual(material.Texture!.Value.ImageIndex, material.OcclusionTexture.Value.ImageIndex);

        var lit = parts["Brown.tga"].Vertices[0].Color;
        Assert.Equal((0.2159, 0.2159, 0.2159, 1), (Math.Round(lit.X, 4), Math.Round(lit.Y, 4), Math.Round(lit.Z, 4),
            lit.W));

        // A blended surface without a texture: its vertex alpha, 51 of 255, is the whole of its opacity.
        var glass = parts["untextured"];
        var glassMaterial = document.Materials[glass.MaterialIndex!.Value];
        Assert.Equal((SceneAlphaMode.Blend, 0.2f), (glassMaterial.AlphaMode, glass.Vertices[0].Color.W));
        Assert.Null(glassMaterial.Texture);
        Assert.Null(glassMaterial.OcclusionTexture);
    }

    /// <summary>
    ///     The scene places the level at the origin and each object whose template has a model where the map says: the
    ///     model's corner (0, 0, 1), turned by a yaw of 90 degrees, stands at +X of the entity. ⚠ Near miss: the turn
    ///     the other way round puts it at -X.
    /// </summary>
    [Fact]
    public async Task Objects_StandWhereTheMapPutsThem()
    {
        using var data = Install();
        await using var source = data.Open();
        var scene = await SceneAsync(source);

        Assert.Equal([(VanBurenWorldLegend.SceneElement, LevelId),
                (VanBurenWorldLegend.Element(VanBurenWorldLegend.EntityFamily, 1), CowKey)],
            scene.Document.Instances.Select(static instance => (instance.Id, instance.ModelKey)));
        Assert.Equal(Matrix4x4.Identity, scene.Document.Instances[0].Transform);
        var cow = scene.Document.Instances[1];
        var model = await ModelAsync(source, CowKey);
        Assert.Contains(new Vector3(0, 1, 0), model.Meshes[0].Primitives[0].Vertices.Select(static v => v.Position));
        AssertNear(new Vector3(3, 1, 0.5f), Vector3.Transform(new Vector3(0, 1, 0), cow.Transform));
        AssertNear(new Vector3(2, 1, 2.5f), Vector3.Transform(new Vector3(0, 0, 2), cow.Transform));
        Assert.Equal((Vector3.Zero, new Vector3(0, 1, 2)), (cow.LocalBounds!.Minimum, cow.LocalBounds.Maximum));
        Assert.Equal((new Vector3(-1, -2, 0), new Vector3(3, 2, 4)),
            (scene.Document.Bounds.Minimum, scene.Document.Bounds.Maximum));
    }

    /// <summary>
    ///     The scene passes the composition that the 3D view and the capture make of it, whose rules refuse a material
    ///     or a layer set that the shared scene does not allow. The cutaways are off, so 11 of the 13 triangles show.
    /// </summary>
    [Fact]
    public async Task TheScene_ComposesAsTheViewerDoes()
    {
        using var data = Install();
        await using var source = data.Open();

        Assert.Equal(11, await ComposedTrianglesAsync((await SceneAsync(source)).Document));
    }

    /// <summary>
    ///     An object takes the map's color, which the level around it does not, and its own material: half gray under
    ///     0.8 of light, doubled, its alpha tested against the texture's.
    /// </summary>
    [Fact]
    public async Task AnObject_IsLitByTheMapsColor()
    {
        using var data = Install();
        await using var source = data.Open();

        var model = await ModelAsync(source, CowKey);

        Assert.Equal((VanBurenWorldSceneModel.ObjectFormat, CowKey), (model.SourceFormat, model.SourceIdentity));
        var material = Assert.Single(model.Materials);
        Assert.True(VanBurenLevelShading.TryRead(material, out var shading));
        Assert.Equal((new VanBurenLevelShading(2, true), SceneAlphaMode.Mask), (shading, material.AlphaMode));
        Assert.Equal(0.1340, Math.Round(Assert.Single(model.Meshes).Primitives[0].Vertices[0].Color.X, 4));
        Assert.Empty(model.LayerSets);
    }

    /// <summary>
    ///     Under a black map with placed lights, an object that a light reaches has a model of its own in that light's
    ///     color, and one that none reaches stays black, as in the game: half gray under a light of (0.5, 0.25, 0)
    ///     straight above. ⚠ Near miss: white in place of the black map would add its 0.2159 to every channel.
    /// </summary>
    [Fact]
    public async Task APlacedLight_LightsTheObjectsThatItReaches()
    {
        using var data = new VanBurenWorldTestData();
        data.AddTemplate("_CRT", "CrittersCow", 0, "Cow_Model");
        var scene = new VanBurenTestScene { Box = (new Vector3(-1, 0, -2), new Vector3(3, 4, 2)) };
        scene.AddFloor((-1, -2, 1, 0), 0.5f, (scene.AddMaterial("BASE_2X"), 0, 0), color: 0xFF80_8080);
        scene.Lights.Add(new VanBurenSceneLight(false, VanBurenLightFalloff.None, new Vector3(1, 0.5f, 0),
            new Vector3(2, 4000, 1), default, 0.5f, 10, 0, 0));
        // The cell of (2, 1): six from the low X edge, two rows from the high Z edge, eight cells a row.
        scene.LightCells.Add(2 * 8 + 6, [0]);
        data.Add(Types.Map, "00_Yard", Map(Level, (0, 0, 0), Entity("CrittersCow.CRT", Vector3.Zero),
                Entity("CrittersCow.CRT", new Vector3(2, 0.5f, 1), MathF.PI / 2)))
            .Add(Types.Scene, Level, scene.Build())
            .Add(Types.Mesh, "Cow_Model", VanBurenTestModel.Build("BASE_2X", "OPAQUE", "Brown.tga",
                new Vector4(128 / 255f, 128 / 255f, 128 / 255f, 1), Vector3.Zero, new Vector3(0, 0, 1),
                new Vector3(0, 2, 0)));
        await using var source = data.Open();

        var built = await SceneAsync(source);

        Assert.Equal((Vector3.Zero, false), (built.Level.Ambient, built.Level.AmbientAssumed));
        Assert.Equal([CowKey, CowKey + "/1"],
            built.Document.Instances.Skip(1).Select(static instance => instance.ModelKey));
        Assert.Equal(new Vector4(0, 0, 0, 1), await ColorAsync(CowKey));
        var lit = await ColorAsync(CowKey + "/1");
        Assert.Equal((0.0513, 0.0144, 0), (Math.Round(lit.X, 4), Math.Round(lit.Y, 4), Math.Round(lit.Z, 4)));

        async Task<Vector4> ColorAsync(string key)
        {
            var model = await ModelAsync(source, key);
            return Assert.Single(Assert.Single(model.Meshes).Primitives[0].Vertices
                .Select(static vertex => vertex.Color with
                {
                    X = MathF.Round(vertex.Color.X, 5),
                    Y = MathF.Round(vertex.Color.Y, 5),
                    Z = MathF.Round(vertex.Color.Z, 5)
                }).Distinct());
        }
    }

    /// <summary>
    ///     People wear what their templates say: the first has hair and the other, of the same body, none, so each
    ///     template has a model of its own, which its second copy on the map shares. An item is its model.
    /// </summary>
    [Fact]
    public async Task People_WearWhatTheirTemplatesSay()
    {
        using var data = new VanBurenWorldTestData();
        Vector2[] skin = [new(0, 0), new(0.5f, 0), new(0.5f, 0.5f)];
        Vector2[] hair = [new(0.5f, 0.25f), new(0.625f, 0.25f), new(0.625f, 0.375f)];
        data.AddTemplate("_CRT", "Bob", VanBurenTestFigures.Template("HumMTest", string.Empty,
            VanBurenTestFigures.Creature([(VanBurenBodyPart.Hair, "HaiTest", "Red.tga")], [])));
        data.AddTemplate("_CRT", "Ann", VanBurenTestFigures.Template("HumMTest", string.Empty,
            VanBurenTestFigures.Creature([], [])));
        data.AddTemplate("_ITM", "Wig", 0, "HumMTest_HaiTest");
        var scene = new VanBurenTestScene { Box = (new Vector3(-1, 0, -2), new Vector3(3, 4, 2)) };
        scene.AddFloor((-1, -2, 1, 0), 0.5f, (scene.AddMaterial("BASE_2X"), 0, 0), color: 0xFF80_8080);
        data.Add(Types.Map, "00_Yard", Map(Level, (204, 204, 204), Entity("Bob.CRT", Vector3.Zero),
                Entity("Ann.CRT", Vector3.UnitX), Entity("Bob.CRT", Vector3.UnitZ), Entity("Wig.ITM", Vector3.UnitY)))
            .Add(Types.Scene, Level, scene.Build())
            .Add(Types.Mesh, "HumMTest", VanBurenTestFigures.Model([], [], new VanBurenTestFigures.Group("Head",
                "Skin.tga", [Vector3.Zero, Vector3.UnitX, Vector3.UnitY], skin)))
            .Add(Types.Mesh, "HumMTest_HaiTest", VanBurenTestFigures.Model([], [],
                new VanBurenTestFigures.Group("Hair", "Hair.tga",
                    [new(0, 3, 0), new(1, 3, 0), new(0, 4, 0)], hair)))
            .Add(Types.Texture, "Skin", Picture(0xFF64_32C8)).Add(Types.Texture, "Red", Picture(0xFFC8_3232))
            .Add(Types.Texture, "Hair", Picture(0xFF10_1010));
        await using var source = data.Open();

        var placed = (await SceneAsync(source)).Document.Instances.Skip(1).ToArray();

        Assert.Equal(["bob.crt", "ann.crt", "bob.crt", "hummtest_haitest"],
            placed.Select(static instance => Path.GetFileName(instance.ModelKey)));
        Assert.Equal([4f, 1f, 4f, 4f], placed.Select(static instance => instance.LocalBounds!.Maximum.Z));
        var surfaces = new List<int>();
        foreach (var instance in placed)
        {
            var model = await ModelAsync(source, instance.ModelKey);
            surfaces.Add(model.Meshes.Sum(static mesh => mesh.Primitives.Count));
        }

        Assert.Equal([2, 1, 2, 1], surfaces);
    }

    /// <summary>
    ///     A content provider serves its own levels' keys and nothing else: an object of a level that the install does
    ///     not list, an object without a model and a key of another kind are null.
    /// </summary>
    [Theory]
    [InlineData("van-buren/level/nowhere")]
    [InlineData("van-buren/level/test_room")]
    [InlineData("van-buren/object/nowhere/cow_model")]
    [InlineData("van-buren/object/02_yard/no_such_model")]
    [InlineData("van-buren/object/02_yard/nobody.crt")]
    [InlineData("van-buren/object/02_yard")]
    [InlineData("van-buren/object/02_yard/")]
    [InlineData("van-buren/object/02_yard/cow_model/2")]
    [InlineData("van-buren/object/02_yard/cow_model/-1")]
    [InlineData("van-buren/object/02_yard/cow_model/cow")]
    [InlineData("arena/level/02_yard")]
    [InlineData("van")]
    public async Task AKeyTheInstallDoesNotServe_IsNull(string key)
    {
        using var data = Install();
        await using var source = data.Open();
        var scene = await SceneAsync(source);
        var token = TestContext.Current.CancellationToken;

        Assert.Null(await scene.Document.Content!.LoadModelAsync(key, token));
        Assert.Null(await scene.Document.Content.LoadSpriteAsync(key, token));
    }

    /// <summary>
    ///     The view opens as the game's camera resets: 38.5 degrees down, north up, on the first entry point that is
    ///     set, kept inside the map's camera limits. The viewer's own 60 degree lens shows the game's 64.3 units of
    ///     height from 55.7 away.
    /// </summary>
    [Fact]
    public async Task TheView_OpensAsTheGamesCameraDoes()
    {
        using var data = Install();
        await using var source = data.Open();
        var scene = await SceneAsync(source);

        // The entry point (1, 0, -1) lies south of the limits, whose low Z is 0.
        var target = VanBurenWorldSceneBuilder.Target(scene.Level.Map, scene.Document.Bounds);
        var pose = scene.Document.StartPose!;

        Assert.Equal(new Vector3(1, 0, 0), target);
        Assert.Equal(0, pose.Forward.X, 5);
        Assert.Equal((Math.Cos(38.5 * Math.PI / 180), -Math.Sin(38.5 * Math.PI / 180)),
            (pose.Forward.Y, pose.Forward.Z), new Near());
        var distance = Vector3.Distance(target, pose.Position);
        Assert.Equal(55.7, distance, 1);
        AssertNear(target, pose.Position + pose.Forward * distance);
        Assert.Equal(2 * 350 * Math.Tan(5.25 * Math.PI / 180), 2 * distance * Math.Tan(Math.PI / 6), 2);
        Assert.Equal(VanBurenWorldSceneBuilder.Background, scene.Document.ScreenBackground);
        // Somebody who walks stands 5.5 units tall, in world units like everything else here.
        Assert.Equal(5.5, scene.Document.MotionOptions!.EyeHeight, 4);
    }

    /// <summary>A level without an entry point or limits opens on the middle of its floor.</summary>
    [Fact]
    public void WithoutAMap_TheViewOpensOnTheMiddleOfTheFloor()
    {
        Assert.Equal(new Vector3(1, 5, 2),
            VanBurenWorldSceneBuilder.Target(null, new Bounds3(new Vector3(0, 0, 2), new Vector3(2, 10, 8))));
    }

    /// <summary>
    ///     Only a level whose scene the build holds offers the 3D view; asking for one without gives null, and the
    ///     map and the view share one coordinate space.
    /// </summary>
    [Fact]
    public async Task OnlyALevelWithAScene_HasAThreeDimensionalView()
    {
        using var data = Install();
        await using var source = data.Open();
        var token = TestContext.Current.CancellationToken;
        var entries = (await source.LoadCatalogAsync(token)).Entries.ToDictionary(static entry => entry.Id);
        var yard = entries[LevelId];
        var room = entries["van-buren/level/test_room"];

        Assert.Equal((WorldCapabilities.Map2D | WorldCapabilities.Scene3D, WorldCapabilities.Map2D),
            (yard.Capabilities, room.Capabilities));
        Assert.Null(await source.LoadSceneAsync(room, token));
        var map = (await source.LoadMapAsync(yard, token))!;
        var scene = (await source.LoadSceneAsync(yard, token))!;
        Assert.Equal(Parts(yard.Coordinates!), Parts(map.Document.Coordinates));
        Assert.Equal(Parts(yard.Coordinates!), Parts(scene.Document.Coordinates));
        // A point of the map lies on the view's ground where the level stores it.
        Assert.True(yard.Coordinates!.TryToWorld(VanBurenWorldFrame.ToMap(new VanBurenVector3(2, 9, 5)), out var at));
        Assert.Equal(VanBurenWorldFrame.ToScene(new Vector3(2, 0, 5)), at);

        static (string, string?, string, Vector3?, Vector3?, Vector3?) Parts(MapCoordinateSpace space)
        {
            return (space.WorldId, space.CellId, space.Units, space.WorldOrigin, space.HorizontalAxis,
                space.VerticalAxis);
        }
    }

    /// <summary>
    ///     A click says what the element is: the level's geometry with its counts, or an object with its template and
    ///     model. The entity without a model is no element of the view.
    /// </summary>
    [Fact]
    public async Task AClick_NamesTheLevelOrTheObject()
    {
        using var data = Install();
        await using var source = data.Open();
        var token = TestContext.Current.CancellationToken;
        var entry = (await source.LoadCatalogAsync(token)).Entries.Single(static item => item.Id == LevelId);
        var scene = (await source.LoadSceneAsync(entry, token))!;
        var presentation = VanBurenWorldInspection.ScenePresentation(entry, scene);

        var level = presentation.DescribeElement!(VanBurenWorldLegend.SceneElement)!;
        var cow = presentation.DescribeElement(Entity(1))!;

        Assert.Equal("02 Yard", level.DisplayName);
        Assert.Contains(new KeyValuePair<string, string>("Triangles", "14"), level.Properties);
        Assert.Contains(new KeyValuePair<string, string>("Placed objects drawn", "1 of 2"), level.Properties);
        Assert.Equal("Cow", cow.DisplayName);
        Assert.Contains(new KeyValuePair<string, string>("Category", "Creatures and people"), cow.Properties);
        Assert.Contains(new KeyValuePair<string, string>("Template", "CrittersCow.CRT"), cow.Properties);
        Assert.Contains(new KeyValuePair<string, string>("Model", "Cow_Model"), cow.Properties);
        Assert.Contains(new KeyValuePair<string, string>("Placed lights on it", "0"), cow.Properties);
        Assert.Null(presentation.DescribeElement(Entity(0)));
        Assert.Null(presentation.DescribeElement(Entity(7)));
        Assert.Null(presentation.DescribeElement(VanBurenWorldLegend.Element(VanBurenWorldLegend.EntryPointFamily, 0)));

        static ulong Entity(int index)
        {
            return VanBurenWorldLegend.Element(VanBurenWorldLegend.EntityFamily, index);
        }
    }

    /// <summary>The mark survives its material; one that was changed is an error, and no mark is no surface.</summary>
    [Fact]
    public void TheMark_IsReadBackOrRefused()
    {
        foreach (var shading in (VanBurenLevelShading[])[new(1, false), new(2, true)])
        {
            Assert.True(VanBurenLevelShading.TryRead(Material(shading.ToExtras()), out var read));
            Assert.Equal(shading, read);
        }

        Assert.False(VanBurenLevelShading.TryRead(Material(null), out _));
        Assert.False(VanBurenLevelShading.TryRead(Material("""{"other":1}"""), out _));
        foreach (var broken in (string[])
                 [
                     """{"bmt.van-buren.surface":{"scale":3,"textureAlpha":true}}""",
                     """{"bmt.van-buren.surface":{"scale":2}}""", """{"bmt.van-buren.surface":2}"""
                 ])
        {
            Assert.Throws<InvalidDataException>(() => VanBurenLevelShading.TryRead(Material(broken), out _));
        }

        static SceneMaterial Material(string? extras)
        {
            return new SceneMaterial("surface", Vector4.One, null, SceneAlphaMode.Opaque, 0.5f, false, false, extras);
        }
    }

    /// <summary>Composes a scene with the steps of the 3D view and counts the triangles it would draw.</summary>
    internal static async Task<int> ComposedTrianglesAsync(WorldSceneDocument scene)
    {
        var token = TestContext.Current.CancellationToken;
        var hidden = new HashSet<string>(VanBurenWorldDocumentSource.HiddenLayerSets, StringComparer.Ordinal);
        var models = new Dictionary<string, ModelDocument>(StringComparer.Ordinal);
        foreach (var key in scene.Instances.Select(static instance => instance.ModelKey).Distinct())
        {
            var model = (await scene.Content!.LoadModelAsync(key, token))!;
            var lowered = WorldSceneLayerLowering.Lower(model, key, hidden, token);
            models.Add(key, WorldScenePaletteLightStreams.Restore(
                WorldSceneSourceLowering.Lower(lowered.Document, key, token), token));
        }

        var placements = scene.Instances.Select((instance, index) => new ModelScenePlacement(
            index.ToString(CultureInfo.InvariantCulture), models[instance.ModelKey], instance.Transform));
        var composed = ModelSceneComposer.Compose("level", placements, scene.Units, cancellationToken: token).Document;
        return composed.Nodes.Where(static node => node.MeshIndex is not null).Sum(node =>
            composed.Meshes[node.MeshIndex!.Value].Primitives.Sum(static item => item.Indices.Count / 3));
    }

    private static async Task<ModelDocument> ModelAsync(VanBurenWorldSource source, string key)
    {
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);
        var document = await source.LoadModelAsync(key, token);
        Assert.True(document is not null, key + " is not served");
        return document;
    }

    private static async Task<VanBurenWorldSceneResult> SceneAsync(VanBurenWorldSource source)
    {
        var token = TestContext.Current.CancellationToken;
        var entry = (await source.LoadCatalogAsync(token)).Entries.Single(static item => item.Id == LevelId);
        return (await source.LoadSceneAsync(entry, token))!;
    }

    private static (Vector3, Vector3, Vector3) Corners(ScenePrimitive primitive, int triangle)
    {
        return (At(0), At(1), At(2));

        Vector3 At(int corner)
        {
            return primitive.Vertices[primitive.Indices[triangle * 3 + corner]].Position;
        }
    }

    private static void AssertNear(Vector3 expected, Vector3 actual)
    {
        Assert.True(Vector3.Distance(expected, actual) < 1e-4, $"{actual} is not {expected}");
    }

    /// <summary>
    ///     A yard of four surface squares (the first light mapped, the second in vertex light, the third blended, the
    ///     fourth a wall of the second's material), a roof, a cutaway and a roof that is a cutaway too; a stimpak
    ///     without a model and a cow with one; a room whose scene the build lacks.
    /// </summary>
    private static VanBurenWorldTestData Install()
    {
        var data = new VanBurenWorldTestData();
        data.Strings.AddRange(["Unused", "Cow"]);
        data.AddTemplate("_CRT", "CrittersCow", 2, "Cow_Model");
        data.AddTemplate("_ITM", "Stimpak", 0, string.Empty);
        var scene = new VanBurenTestScene { Box = (new Vector3(-1, 0, -2), new Vector3(3, 4, 2)) };
        scene.Textures.Add("Brown.tga");
        scene.LightMaps.Add("Yard_0.ctx");
        var lit = scene.AddMaterial("BASE_2X");
        scene.AddFloor((-1, -2, 1, 0), 0.5f, (scene.AddMaterial("SK_BASE_LM_2X"), 1, 1), color: 0xFF10_2030);
        scene.AddFloor((-1, 0, 1, 2), 0.5f, (lit, 0, 1), color: 0xFF80_8080);
        scene.AddFloor((1, 0, 3, 2), 0.5f, (scene.AddMaterial("NO_TEXTURE_VERTEX_ALPHA", "ALPHABLEND"), 0, 0),
            color: 0x33FF_FFFF);
        scene.AddFloor((1, -2, 3, 0), 0.5f, (lit, 0, 1), 0x28, 0xFF80_8080);
        scene.AddFloor((-1, -2, 1, 0), 3, (lit, 0, 1), 0x30);
        scene.AddFloor((-1, -2, 1, 0), 2, (lit, 0, 1), 0x24);
        scene.AddFloor((-1, -2, 1, 0), 2.5f, (lit, 0, 1), 0x34);
        return data
            .Add(Types.Map, "00_Yard", Map(Level, (204, 204, 204), Entity("Stimpak.ITM", Vector3.Zero),
                Entity("CrittersCow.CRT", new Vector3(2, 0.5f, 1), MathF.PI / 2),
                EntryPoints(Vector3.Zero, new Vector3(1, 0, -1)), Camera(-1, 2, 3, 0)))
            .Add(Types.Map, "zz_TestMapsRoom", Map("Test_Room", (0, 0, 0)))
            .Add(Types.Scene, Level, scene.Build())
            .Add(Types.Mesh, "Cow_Model", VanBurenTestModel.Build("BASE_IMAGE_ALPHA_2X", "OPAQUE", "Brown.tga",
                new Vector4(128 / 255f, 128 / 255f, 128 / 255f, 1), Vector3.Zero, new Vector3(0, 0, 1),
                new Vector3(0, 2, 0)))
            .Add(Types.Texture, "Brown", Picture(0xFF64_32C8)).Add(Types.Texture, "Yard_0", Picture(0xFF40_80FF));
    }

    /// <summary>Two numbers each within a hundred thousandth.</summary>
    private sealed class Near : IEqualityComparer<(double, double)>
    {
        public bool Equals((double, double) x, (double, double) y)
        {
            return Math.Abs(x.Item1 - y.Item1) < 1e-5 && Math.Abs(x.Item2 - y.Item2) < 1e-5;
        }

        public int GetHashCode((double, double) obj)
        {
            return 0;
        }
    }
}
