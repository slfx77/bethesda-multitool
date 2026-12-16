using System.Numerics;
using BethesdaMultitool.Core.Worlds.VanBuren;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.VanBuren;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the 3D view of the staged December 9, 2003 prototype's levels. The
///     figures were measured on December 15, 2026 by readers written apart from the app's, in Python
///     (<c>TestOutput/matrix-plan-20261116/VB-LEVELS-3D/oracle/parts3d.py</c> and <c>objects3d.py</c>).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class VanBurenWorldSceneRetailTests
{
    private static VanBurenWorldSource Open()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.VanBuren();
        Assert.SkipWhen(root is null || !Directory.Exists(Path.Combine(root, "data")),
            RealAssetPaths.SkipMessage("Van Buren prototype"));
        return VanBurenWorldSource.Open(root);
    }

    private static async Task<VanBurenWorldSceneResult> SceneAsync(VanBurenWorldSource source, string stem)
    {
        var token = TestContext.Current.CancellationToken;
        var id = VanBurenWorldIds.Level(stem);
        var entry = (await source.LoadCatalogAsync(token)).Entries.Single(item => item.Id == id);
        return (await source.LoadSceneAsync(entry, token))!;
    }

    /// <summary>
    ///     Every triangle a level's scene shows is in its document once: as a surface, a roof or a cutaway. How much
    ///     of the surfaces' area looks up is the same number in both readers, which a mirrored frame, a triangle
    ///     turned over or a wrong vertex changes. Every surface has the pictures its material names.
    /// </summary>
    [Theory]
    [InlineData("0201_Furnace_Storage_Mining", 274885, 0, 0, 94071.843)]
    [InlineData("0202_Spelunking", 295250, 0, 0, 97077.103)]
    [InlineData("0301_Mining_Cave_2", 236252, 0, 0, 86318.677)]
    [InlineData("03_Tutorial_Junktown", 141369, 13699, 2534, 63276.242)]
    [InlineData("04_Tutorial_Vault", 47144, 0, 0, 26595.823)]
    [InlineData("0501_Chiefs_Fallout_Shelter_Surface", 23994, 0, 0, 43358.113)]
    [InlineData("05_Chiefs_Fallout_Shelter", 19565, 0, 0, 12906.550)]
    [InlineData("aarontemp", 8384, 7163, 16, 4715.441)]
    [InlineData("aarontemp2", 0, 0, 3864, 0.000)]
    [InlineData("CanyonWater01", 47215, 0, 0, 23872.869)]
    [InlineData("Canyon_Random_01", 73532, 0, 0, 42104.451)]
    [InlineData("Canyon_Random_02", 37369, 0, 0, 19219.905)]
    [InlineData("Default_StartMap", 8960, 0, 0, 7000.000)]
    [InlineData("KihanTest", 2084, 0, 0, 840.698)]
    [InlineData("Mainmenu", 24168, 0, 0, 10607.724)]
    [InlineData("MarkTest", 448, 0, 0, 3200.000)]
    [InlineData("ScottE_Test1", 9737, 0, 0, 2653.277)]
    [InlineData("ScottE_Test2", 41350, 16744, 0, 19520.674)]
    [InlineData("ScottE_Test4", 8312, 0, 0, 898.139)]
    [InlineData("Test_Brian", 4096, 0, 0, 3200.000)]
    [InlineData("Test_City_Building01", 5034, 3567, 728, 2181.026)]
    [InlineData("Test_City_Building02", 17430, 8468, 5588, 3153.842)]
    [InlineData("Test_City_Building03", 10210, 6560, 7206, 2991.475)]
    [InlineData("Test_City_Building04", 6312, 9662, 4238, 2747.525)]
    [InlineData("Test_City_Building05_a", 6188, 5428, 5538, 1431.930)]
    [InlineData("Test_City_Building05_b", 9796, 8216, 5691, 1459.259)]
    [InlineData("Test_City_Fences", 14431, 0, 0, 3694.157)]
    [InlineData("Test_City_Streets", 14470, 0, 0, 6091.569)]
    [InlineData("Test_Ext5x5", 1184, 0, 0, 3887.625)]
    [InlineData("Test_Ext5x5_City1", 6346, 3456, 484, 4046.549)]
    [InlineData("Test_Int10x10_Sewers1", 82943, 0, 0, 71886.844)]
    [InlineData("Test_Int_Mines1_10x10", 150852, 0, 0, 88647.778)]
    [InlineData("Test_Int_Vault13", 46224, 0, 0, 51549.325)]
    [InlineData("Test_Int_Vault1_5x5", 4466, 0, 0, 2182.341)]
    [InlineData("Test_Junktown_Shacks", 9588, 15634, 1742, 3580.846)]
    [InlineData("Test_Mesa_2", 1920, 0, 0, 6000.000)]
    [InlineData("Test_Mesa_Fade10", 16796, 0, 0, 12800.000)]
    [InlineData("Test_Mesa_Tiles", 44466, 0, 0, 13337.472)]
    [InlineData("Test_Tutorial_5x5", 47716, 0, 0, 28714.903)]
    public async Task Level_HoldsEveryTriangleTheRightWayUp(string stem, int surfaces, int roofs, int cutaways,
        double upward)
    {
        await using var source = Open();
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);
        var document = (await source.LoadModelAsync(VanBurenWorldIds.Level(stem), token))!;

        Assert.Equal([surfaces, roofs, cutaways], document.Nodes.Skip(1).Select(node =>
            node.MeshIndex is { } mesh
                ? document.Meshes[mesh].Primitives.Sum(static item => item.Indices.Count / 3)
                : 0));
        var area = document.Nodes[1].MeshIndex is { } main ? document.Meshes[main].Primitives.Sum(Upward) : 0;
        Assert.True(Math.Abs(area - upward) <= 0.01, $"{area} of the area looks up, not {upward}");
        foreach (var primitive in document.Meshes.SelectMany(static mesh => mesh.Primitives))
        {
            var material = document.Materials[primitive.MaterialIndex!.Value];
            Assert.True(VanBurenLevelShading.TryRead(material, out _));
            Assert.Equal(material.OcclusionTexture is not null, primitive.AdditionalTextureCoordinates.Count == 1);
        }
    }

    /// <summary>
    ///     Which lights reach which cells of the 22 scenes that place any: the cells that name one, the names in all
    ///     the lists, and a sum that weighs each name with its place in the list and the cell's number (a Python
    ///     reader's, <c>TestOutput/matrix-plan-20261116/VB-OBJECT-LIGHTS/oracle/gridsum.py</c>). Two of the scenes have
    ///     no grid.
    /// </summary>
    [Theory]
    [InlineData("0201_Furnace_Storage_Mining", 35, 121605, 200785, 2585739689)]
    [InlineData("0202_Spelunking", 38, 109223, 195774, 2970199562)]
    [InlineData("0301_Mining_Cave_2", 41, 140718, 284670, 4990557477)]
    [InlineData("03_Tutorial_Junktown", 11, 217291, 329225, 1482662357)]
    [InlineData("04_Tutorial_Vault", 14, 47496, 103550, 816905153)]
    [InlineData("0501_Chiefs_Fallout_Shelter_Surface", 1, 84551, 84551, 42718877)]
    [InlineData("05_Chiefs_Fallout_Shelter", 14, 18370, 24332, 126077304)]
    [InlineData("Default_StartMap", 1, 14160, 14160, 7132104)]
    [InlineData("KihanTest", 2, 1431, 2079, 2169873)]
    [InlineData("Mainmenu", 1, 15279, 15279, 7695299)]
    [InlineData("MarkTest", 1, 6174, 6174, 3133865)]
    [InlineData("Test_Brian", 1, 4457, 4457, 2232865)]
    [InlineData("Test_City_Building04", 2, 10938, 13986, 13183511)]
    [InlineData("Test_City_Building05_a", 6, 13662, 79716, 596980520)]
    [InlineData("Test_City_Building05_b", 6, 12229, 71907, 538484439)]
    [InlineData("Test_Ext5x5", 2, 7652, 12010, 13691045)]
    [InlineData("Test_Ext5x5_City1", 8, 14497, 37950, 178872919)]
    [InlineData("Test_Int10x10_Sewers1", 1, 0, 0, 0)]
    [InlineData("Test_Int_Mines1_10x10", 4, 167848, 367690, 871947101)]
    [InlineData("Test_Int_Vault13", 3, 54694, 59101, 49125153)]
    [InlineData("Test_Mesa_2", 1, 8181, 8181, 4124155)]
    [InlineData("Test_Tutorial_5x5", 4, 0, 0, 0)]
    public async Task EachCell_NamesTheLightsThatReachIt(string stem, int lights, int cells, int names, long sum)
    {
        await using var source = Open();
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);
        Assert.True(source.TryGetLevel(VanBurenWorldIds.Level(stem), out var file));
        var scene = (await source.LoadLevelAsync(file, token)).Scene!;

        var columns = (int)MathF.Round((scene.Maximum.X - scene.Minimum.X) * 2);
        var rows = (int)MathF.Round((scene.Maximum.Z - scene.Minimum.Z) * 2);
        var lists = Enumerable.Range(0, columns * rows).Select(cell => (Cell: cell, Lights: scene.LightGrid?.At(
            new Vector3(scene.Minimum.X + cell % columns * 0.5f + 0.1f, 0,
                scene.Maximum.Z - cell / columns * 0.5f - 0.1f)) ?? [])).Where(static item => item.Lights.Count > 0)
            .ToArray();

        Assert.Equal((lights, cells, names), (scene.Lights.Count, lists.Length,
            lists.Sum(static item => item.Lights.Count)));
        Assert.Equal(sum, lists.Sum(static item => item.Lights
            .Select((light, place) => (place + 1L) * (light + 1) * (item.Cell % 1009 + 1)).Sum()));
        Assert.All(lists, item => Assert.All(item.Lights, light => Assert.InRange(light, 0, lights - 1)));
    }

    /// <summary>
    ///     The placed objects in the light of their places: how many a placed light reaches, and the sum of red, green
    ///     and blue over the corners of their triangles, against a Python reader that writes Direct3D's formula out
    ///     again (<c>VB-OBJECT-LIGHTS/oracle/lit.py</c>). ⚠ Near miss: the map's color alone gives the last number.
    /// </summary>
    [Theory]
    [InlineData("03_Tutorial_Junktown", 35, 19, 57235.45, 33541.38)]
    [InlineData("04_Tutorial_Vault", 21, 18, 23705.45, 11841.48)]
    [InlineData("05_Chiefs_Fallout_Shelter", 9, 8, 335.76, 0.00)]
    [InlineData("0202_Spelunking", 37, 37, 7497.04, 0.00)]
    [InlineData("Mainmenu", 3, 3, 26887.23, 14908.65)]
    [InlineData("MarkTest", 2, 2, 4816.96, 2330.96)]
    [InlineData("Test_Brian", 3, 3, 3849.47, 2873.86)]
    [InlineData("Test_Mesa_Tiles", 1, 0, 8545.50, 8545.50)]
    public async Task Objects_TakeTheLightOfTheirPlaces(string stem, int objects, int reached, double sum,
        double withoutLights)
    {
        await using var source = Open();
        var scene = await SceneAsync(source, stem);
        var token = TestContext.Current.CancellationToken;
        double shown = 0;
        foreach (var instance in scene.Document.Instances.Skip(1))
        {
            var model = (await scene.Document.Content!.LoadModelAsync(instance.ModelKey, token))!;
            shown += model.Meshes.SelectMany(static mesh => mesh.Primitives)
                .Sum(static item => item.Indices.Sum(index => Display(item.Vertices[index].Color)));
        }

        Assert.Equal((objects, reached), (scene.Objects.Count,
            scene.Objects.Count(placed => scene.Level.LightsOn(placed.Entity).Count > 0)));
        Assert.True(Math.Abs(shown - sum) <= sum * 2e-5, $"{shown} is not {sum}");
        Assert.True(reached == 0 || Math.Abs(shown - withoutLights) > 100, "the placed lights change nothing");

        static double Display(Vector4 linear)
        {
            return Channel(linear.X) + Channel(linear.Y) + Channel(linear.Z);
        }

        static double Channel(double linear)
        {
            return linear <= 0.0031308 ? linear * 12.92 : 1.055 * Math.Pow(linear, 1 / 2.4) - 0.055;
        }
    }

    /// <summary>
    ///     Four untextured triangles of the tutorial level's signs and power poles against the running game: the median
    ///     of the 120 to 231 pixels that each covers in a picture taken on December 16, 2026 from the game's own
    ///     camera. ⚠ Near miss: times the map's color, (83, 88, 108), each would be a third to two fifths as bright.
    /// </summary>
    [Theory]
    [InlineData(107.72f, 0.60f, 273.51f, 43, 50, 60)]
    [InlineData(79.26f, 20.76f, 284.82f, 43, 79, 68)]
    [InlineData(81.04f, 22.40f, 285.29f, 36, 31, 37)]
    [InlineData(79.03f, 20.30f, 284.58f, 40, 73, 59)]
    public async Task ASurfaceWithoutALightMap_HasTheRunningGamesColor(float x, float height, float z, int red,
        int green, int blue)
    {
        await using var source = Open();
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);
        var document = (await source.LoadModelAsync(VanBurenWorldIds.Level("03_Tutorial_Junktown"), token))!;

        // The document's frame is (stored X, stored Z, stored Y).
        var color = Assert.Single(document.Meshes.SelectMany(static mesh => mesh.Primitives)
            .Where(item => IsPlain(document.Materials[item.MaterialIndex!.Value]))
            .SelectMany(static item => item.Indices.Chunk(3)
                .Select(corners => corners.Select(at => item.Vertices[at]).ToArray()))
            .Where(corners => Vector3.Distance(Middle(corners), new Vector3(x, z, height)) < 0.01f)
            .Select(static corners => corners.Aggregate(Vector3.Zero, static (sum, corner) => sum + Shown(corner)) / 3));

        Assert.True(Math.Abs(color.X - red) <= 2 && Math.Abs(color.Y - green) <= 2 && Math.Abs(color.Z - blue) <= 2,
            $"{color} is not ({red}, {green}, {blue})");

        static bool IsPlain(SceneMaterial material)
        {
            return material is { Texture: null, OcclusionTexture: null, AlphaMode: SceneAlphaMode.Opaque };
        }

        static Vector3 Middle(SceneVertex[] corners)
        {
            return (corners[0].Position + corners[1].Position + corners[2].Position) / 3;
        }

        static Vector3 Shown(SceneVertex corner)
        {
            return new Vector3(Display(corner.Color.X), Display(corner.Color.Y), Display(corner.Color.Z));
        }

        static float Display(float linear)
        {
            return 255 * (linear <= 0.0031308f ? 12.92f * linear : 1.055f * MathF.Pow(linear, 1 / 2.4f) - 0.055f);
        }
    }

    /// <summary>
    ///     Every object whose template names a model that the build holds stands in the view, people with what they
    ///     wear and hold and as their idle clip begins: the number of them, the models' triangles and the sum of the
    ///     places of the models' middles are the other reader's
    ///     (<c>TestOutput/matrix-plan-20261116/VB-PEOPLE/oracle/objects_people.py</c>), so a turn the wrong way round
    ///     or a mirrored place shows. ⚠ Near miss, checked: with every turn reversed the sums differ,
    ///     but on the levels where the other reader finds no difference either.
    /// </summary>
    [Theory]
    [InlineData("03_Tutorial_Junktown", 35, 35, 20622, 3355.636, 6279.308, 131.621, true)]
    [InlineData("04_Tutorial_Vault", 21, 21, 10512, 2657.137, 1620.901, 77.916, true)]
    [InlineData("05_Chiefs_Fallout_Shelter", 10, 9, 2405, 1369.112, 1353.766, 24.749, true)]
    [InlineData("0202_Spelunking", 37, 37, 41184, 5936.822, 6276.031, 92.500, true)]
    [InlineData("Canyon_Random_01", 2, 0, 0, 0.000, 0.000, 0.000, false)]
    [InlineData("Canyon_Random_02", 2, 0, 0, 0.000, 0.000, 0.000, false)]
    [InlineData("Mainmenu", 3, 3, 7840, 6.043, 49.867, 15.255, true)]
    [InlineData("MarkTest", 7, 2, 1554, 27.210, 40.882, 8.782, false)]
    [InlineData("Test_Brian", 4, 3, 961, 93.162, 76.913, 12.080, false)]
    [InlineData("Test_Mesa_Tiles", 1, 1, 1899, 181.114, 32.777, 4.821, false)]
    public async Task Objects_StandWhereTheMapPutsThem(string stem, int entities, int drawn, int triangles, double x,
        double y, double z, bool turnsShow)
    {
        await using var source = Open();
        var scene = await SceneAsync(source, stem);
        var places = Vector3.Zero;
        var reversed = Vector3.Zero;
        var count = 0;
        // The first instance is the level's own geometry; the objects follow in their order.
        foreach (var (instance, placed) in scene.Document.Instances.Skip(1).Zip(scene.Objects))
        {
            var model = (await scene.Document.Content!.LoadModelAsync(instance.ModelKey,
                TestContext.Current.CancellationToken))!;
            var corners = model.Meshes.SelectMany(static mesh => mesh.Primitives)
                .SelectMany(static item => item.Indices.Select(index => item.Vertices[index].Position)).ToList();
            var middle = corners.Aggregate(Vector3.Zero, static (sum, corner) => sum + corner) / corners.Count;
            count += corners.Count / 3;
            places += Vector3.Transform(middle, instance.Transform);
            var entity = scene.Level.Map!.Entities[placed.Entity];
            reversed += Vector3.Transform(middle, VanBurenWorldSceneBuilder.Transform(entity.Position,
                new(-entity.Rotation.X, entity.Rotation.Y, entity.Rotation.Z)));
        }

        var expected = new Vector3((float)x, (float)y, (float)z);
        Assert.Equal((entities, drawn, triangles), (scene.Level.Map!.Entities.Count, scene.Objects.Count, count));
        Assert.True(Vector3.Distance(expected, places) < 0.05, $"{places} is not {expected}");
        Assert.Equal(turnsShow, Vector3.Distance(expected, reversed) > 0.05);
    }

    /// <summary>
    ///     The opening view stands 34.7 units above what it looks at, and it looks at a place of the level: over every
    ///     scene with a map the target lies inside the level's box as seen from above.
    /// </summary>
    [Fact]
    public async Task Views_OpenOnTheLevel()
    {
        await using var source = Open();
        var token = TestContext.Current.CancellationToken;
        var opened = 0;
        foreach (var entry in (await source.LoadCatalogAsync(token)).Entries)
        {
            if (!entry.Capabilities.HasFlag(WorldCapabilities.Scene3D))
            {
                continue;
            }

            var scene = (await source.LoadSceneAsync(entry, token))!;
            var bounds = scene.Document.Bounds;
            var target = VanBurenWorldSceneBuilder.Target(scene.Level.Map, bounds);
            Assert.True(target.X >= bounds.Minimum.X && target.X <= bounds.Maximum.X &&
                        target.Y >= bounds.Minimum.Y && target.Y <= bounds.Maximum.Y, entry.Id + " opens on " + target);
            Assert.Equal(34.7, scene.Document.StartPose!.Position.Z - target.Z, 1);
            opened++;
        }

        Assert.Equal(39, opened);
    }

    /// <summary>
    ///     All 39 scenes pass the composition that the 3D view makes of them. It draws Junktown's surfaces, roofs and
    ///     objects (141,369, 13,699 and 20,622 triangles, as the other tests count them) without the cutaways.
    /// </summary>
    [Fact]
    public async Task EveryScene_ComposesAsTheViewerDoes()
    {
        await using var source = Open();
        var token = TestContext.Current.CancellationToken;
        var triangles = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var entry in (await source.LoadCatalogAsync(token)).Entries)
        {
            if (entry.Capabilities.HasFlag(WorldCapabilities.Scene3D))
            {
                var scene = (await source.LoadSceneAsync(entry, token))!;
                triangles.Add(entry.Id, await VanBurenWorldSceneTests.ComposedTrianglesAsync(scene.Document));
            }
        }

        Assert.Equal(39, triangles.Count);
        Assert.Equal(141369 + 13699 + 20622, triangles["van-buren/level/03_tutorial_junktown"]);
    }

    /// <summary>A primitive's area as seen from above: what looks up counts, what looks down takes away.</summary>
    private static double Upward(ScenePrimitive primitive)
    {
        var sum = 0.0;
        for (var at = 0; at < primitive.Indices.Count; at += 3)
        {
            var a = primitive.Vertices[primitive.Indices[at]].Position;
            var b = primitive.Vertices[primitive.Indices[at + 1]].Position;
            var c = primitive.Vertices[primitive.Indices[at + 2]].Position;
            sum += ((double)b.X - a.X) * ((double)c.Y - a.Y) - ((double)b.Y - a.Y) * ((double)c.X - a.X);
        }

        return sum / 2;
    }
}
