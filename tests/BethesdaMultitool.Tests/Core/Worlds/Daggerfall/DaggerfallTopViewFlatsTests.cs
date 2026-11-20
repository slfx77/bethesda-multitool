using System.Numerics;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     Daggerfall's flats in the 2D top views (<see cref="DaggerfallTopViewFlats" />, DF-FLATS-TOP-VIEWS): drawn as
///     their sprites laid flat, as FALL.EXE's flat matrix lays them under a camera looking straight down, at the game's
///     size, hung north from their point and at the height of their top, through the route the map's tile sources and
///     the CLI take (<see cref="DaggerfallWorldSource.BuildTopViewsAsync" />) on the synthetic install
///     (<see cref="DaggerfallWorldTestData" />), and through the builder alone.
/// </summary>
public sealed class DaggerfallTopViewFlatsTests
{
    private const string HoldDungeon = "daggerfall/location/17/0/dungeon";
    private const string CityExterior = "daggerfall/location/17/1/exterior";
    private const string CityWilderness = "daggerfall/location/17/1/wilderness";

    /// <summary>
    ///     ⚑ Test Hold's one drawn flat, N0000000.RDB's TEXTURE.210 record 0 (2 x 4 texels, indices (row x 2 + column)
    ///     % 4, index 0 see-through, scale 0) at stored (50, -16, 50) in the slot at grid (0, 0), map point (50,
    ///     1,998): the "All" set lays it one block unit a texel, x 49 to 51, y 1,994 to 1,998 (its bottom edge on its
    ///     point, its top 4 block units north), at the height of its stored point, 16 block units (4,096 document
    ///     units; the dungeon's rule, <see cref="DaggerfallTopViewFlats.LayAtStoredPoint" />); texels (column, row) (0,
    ///     0) and (0, 2) are holes, (1, 0), (0, 1) and (0, 3) drawn; storey 0's slice shows it, storey -1's does not;
    ///     the editor flats (TEXTURE.199) are not drawn. ⚠ Near misses, each failing an assertion: today's top view (no
    ///     surface at the sprite, LaidBillboardNodes 0); the sprite centered on its point (it covers (50.5, 1,998.5));
    ///     the picture upside down ((49.5, 1,994.5) drawn) or mirrored ((50.5, 1,994.5) a hole); laid at its top
    ///     (4,608, the exteriors' rule) or its anchor (3,584).
    /// </summary>
    [Fact]
    public async Task DungeonTopView_DrawsTheFlatAsItsSprite_HungNorthFromItsPoint()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(HoldDungeon, out var entry));

        var pictures = await source.BuildTopViewsAsync(entry, token);

        Assert.Equal(new int?[] { null, -1, 0 }, pictures.Select(static picture => picture.Storey));
        var all = pictures[0].CreateSet(token);
        Assert.Empty(all.Census.FailedInstances);
        Assert.Equal(1, all.Census.LaidBillboardNodes);
        Assert.Equal(2, Enumerable.Range(0, all.TriangleCount).Count(index => all.Triangle(index).LaidBillboard));
        Assert.Equal(new MapPoint(50, 1998), DaggerfallWorldFrame.DungeonPoint(50, 50, 0, 0));
        var hit = all.TopAt(new MapPoint(50.5, 1994.5));
        Assert.True(hit.HasValue);
        var drawn = hit.GetValueOrDefault();
        Assert.True(all.Triangle(drawn.Triangle).LaidBillboard);
        Assert.Equal(16 * 256.0, drawn.Height, 6);
        Assert.Null(all.TopAt(new MapPoint(49.5, 1994.5)));
        Assert.NotNull(all.TopAt(new MapPoint(49.5, 1995.5)));
        Assert.Null(all.TopAt(new MapPoint(49.5, 1996.5)));
        Assert.NotNull(all.TopAt(new MapPoint(49.5, 1997.5)));
        Assert.Null(all.TopAt(new MapPoint(50.5, 1998.5)));
        Assert.Null(all.TopAt(new MapPoint(51.5, 1995.5)));
        Assert.Null(all.TopAt(new MapPoint(1000.5, 1447.5)));
        Assert.NotNull(pictures[2].CreateSet(token).TopAt(new MapPoint(50.5, 1994.5)));
        Assert.Null(pictures[1].CreateSet(token).TopAt(new MapPoint(50.5, 1994.5)));
        Assert.Equal(0L, all.Census.TrianglesOutsideLadder);
        Assert.Equal(0L, all.Census.LaidBillboardTrianglesOutsideLadder);
    }

    /// <summary>
    ///     The builder alone, in an exterior's frame (map (x, y) = document (x, z) / 256, north -Z): an RMB-style quad
    ///     (<see cref="DaggerfallSceneFlats.QuadVertices" />: half width 512, height 2,048, no lift, so 4 x 8 block
    ///     units) on a billboard node under a root at document (25,600, 1,024, 51,200), map (100, 200), height 4. Laid,
    ///     its two triangles lie at x 98 to 102 and y 192 to 200, all at height 3,072 (its top, 12 block units),
    ///     texture (0, 0) at its north-west corner; a ladder 100 units wide counts both outside apart from the models';
    ///     a cut above the top keeps them with their mark, a cut between the anchor and the top drops them. ⚠ Near
    ///     miss: without <see cref="TopDownBuildOptions.LayBillboard" /> (every other adapter, and Daggerfall before
    ///     DF-FLATS-TOP-VIEWS) the node is skipped and nothing is kept.
    /// </summary>
    [Fact]
    public void Builder_LaysTheQuadFlat_NorthFromItsBottomEdge_AtItsTop()
    {
        var token = TestContext.Current.CancellationToken;
        var document = FlatDocument(512, 2048, 0, 1024);
        var projection = TopDownProjection.FromCoordinates(DaggerfallExteriorFrame.Coordinates("flats"),
            DaggerfallWorldFrame.WorldUp);
        var ladder = new TopDownLevelLadder(new MapPoint(0, 0), 1, 1, 100, 256);

        var skipped = new TopDownSurfaceBuilder(projection, new TopDownBuildOptions(ladder));
        skipped.Add(document, Matrix4x4.Identity, token);
        var laidBuilder = new TopDownSurfaceBuilder(projection,
            new TopDownBuildOptions(ladder) { LayBillboard = DaggerfallTopViewFlats.Lay });
        laidBuilder.Add(document, Matrix4x4.Identity, token);
        var before = skipped.Build(token);
        var set = laidBuilder.Build(token);

        Assert.Equal(0L, before.Census.TrianglesKept);
        Assert.Equal(1, before.Census.BillboardNodes);
        Assert.Equal(0, before.Census.LaidBillboardNodes);
        Assert.Equal(1, set.Census.LaidBillboardNodes);
        Assert.Equal(0, set.Census.BillboardNodes);
        Assert.Equal(2L, set.Census.TrianglesKept);
        Assert.Equal(0L, set.Census.TrianglesOutsideLadder);
        Assert.Equal(2L, set.Census.LaidBillboardTrianglesOutsideLadder);
        var triangles = Enumerable.Range(0, set.TriangleCount).Select(index => set.Triangle(index)).ToList();
        Assert.All(triangles, static triangle => Assert.True(triangle.LaidBillboard));
        Assert.All(triangles, static triangle => Assert.True(triangle.IsHorizontal));
        Assert.All(triangles, static triangle => Assert.Equal(3072.0, triangle.H0, 6));
        Assert.Equal(98.0, triangles.Min(static triangle => triangle.MinX), 6);
        Assert.Equal(102.0, triangles.Max(static triangle => triangle.MaxX), 6);
        Assert.Equal(192.0, triangles.Min(static triangle => triangle.MinY), 6);
        Assert.Equal(200.0, triangles.Max(static triangle => triangle.MaxY), 6);
        var corner = Assert.Single(triangles, static triangle => triangle.Covers(98.25, 192.25, out _, out _, out _));
        var (u, v) = corner.TextureAt(98.25, 192.25);
        Assert.Equal(0.0625, u, 6);
        Assert.Equal(0.03125, v, 6);

        var above = set.Below(3100, token);
        var between = set.Below(2000, token);
        Assert.Equal(2L, above.Census.TrianglesKept);
        Assert.Equal(2L, above.Census.LaidBillboardTrianglesOutsideLadder);
        Assert.Equal(0L, above.Census.TrianglesOutsideLadder);
        Assert.Equal(1, above.Census.LaidBillboardNodes);
        Assert.All(Enumerable.Range(0, above.TriangleCount),
            index => Assert.True(above.Triangle(index).LaidBillboard));
        Assert.Equal(0L, between.Census.TrianglesKept);
        Assert.Equal(2L, between.Census.TrianglesAboveCut);
    }

    /// <summary>
    ///     ⚑ The dungeon's rule (the coordinator's ruling in the fix pass): an RDB-style flat (quad half width 256,
    ///     height 1,024, lift 2, so 2 x 4 block units hung 2 below its point) stored at height 254 (storey 0), its top
    ///     at 256 (storey 1), laid through the dungeon's own options, lies at 254 x 256 document units, x 99 to 101, y
    ///     196 to 200, and storey 0's slice keeps it with the floor it stands on. ⚠ Near miss: laid at its top (the
    ///     exteriors' rule) it lies at 256 x 256, above storey 0's cut (256 x 255.5), and that slice loses it.
    /// </summary>
    [Fact]
    public void DungeonOptions_LayAtTheStoredPoint_InTheFloorsStorey()
    {
        var token = TestContext.Current.CancellationToken;
        var document = FlatDocument(256, 1024, 2, 254 * 256);
        var projection = TopDownProjection.FromCoordinates(DaggerfallWorldFrame.DungeonCoordinates("flats"),
            DaggerfallWorldFrame.WorldUp);
        var ladder = new TopDownLevelLadder(new MapPoint(0, 0), 1, 1, 256, 256);
        var stored = new TopDownSurfaceBuilder(projection, DaggerfallDungeonTopView.Options(ladder));
        stored.Add(document, Matrix4x4.Identity, token);
        var top = new TopDownSurfaceBuilder(projection,
            DaggerfallDungeonTopView.Options(ladder) with { LayBillboard = DaggerfallTopViewFlats.Lay });
        top.Add(document, Matrix4x4.Identity, token);

        var set = stored.Build(token);
        var topSet = top.Build(token);

        Assert.Equal(0, DaggerfallDungeonTopView.StoreyOf(254));
        Assert.Equal(1, DaggerfallDungeonTopView.StoreyOf(256));
        Assert.Equal(2L, set.Census.TrianglesKept);
        var triangles = Enumerable.Range(0, set.TriangleCount).Select(index => set.Triangle(index)).ToList();
        Assert.All(triangles, static triangle => Assert.Equal(254 * 256.0, triangle.H0, 6));
        Assert.Equal(99.0, triangles.Min(static triangle => triangle.MinX), 6);
        Assert.Equal(101.0, triangles.Max(static triangle => triangle.MaxX), 6);
        Assert.Equal(196.0, triangles.Min(static triangle => triangle.MinY), 6);
        Assert.Equal(200.0, triangles.Max(static triangle => triangle.MaxY), 6);
        Assert.Equal(2L, set.Below(DaggerfallDungeonTopView.Cut(0), token).Census.TrianglesKept);
        Assert.Equal(256 * 256.0, topSet.Triangle(0).H0, 6);
        Assert.Equal(0L, topSet.Below(DaggerfallDungeonTopView.Cut(0), token).Census.TrianglesKept);
    }

    /// <summary>
    ///     Every Daggerfall top view lays its flats (the exterior's and the wilderness's options at the sprite's top,
    ///     the dungeon's at its stored point), and the wilderness's top view walks its scenery chunks now: Test City's
    ///     wilderness builds the ground, the 16 chunks and the three resolved city blocks, none failed, and lays
    ///     exactly the billboard nodes its chunks hold. ⚠ Near miss: today's wilderness top view (1 + 3 instances, the
    ///     chunks left out, nothing laid).
    /// </summary>
    [Fact]
    public async Task EveryTopView_LaysItsFlats_AndTheWildernessWalksItsScenery()
    {
        using var install = DaggerfallWorldTestData.CreateInstall(rasters: true, wilderness: true);
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(CityWilderness, out var wilderness));
        var exterior = await source.LoadExteriorAsync(CityExterior, token);
        var dungeon = await source.LoadLevelAsync(HoldDungeon, token);
        Assert.NotNull(exterior);
        Assert.NotNull(dungeon);
        var ladder = DaggerfallDungeonTopView.Ladder(dungeon);
        Assert.NotNull(ladder);

        Func<ModelDocument, SceneNode, Matrix4x4, Matrix4x4?> atTop = DaggerfallTopViewFlats.Lay;
        Func<ModelDocument, SceneNode, Matrix4x4, Matrix4x4?> atStoredPoint = DaggerfallTopViewFlats.LayAtStoredPoint;
        Assert.Equal(atTop, DaggerfallExteriorTopView.Options(exterior.Layout).LayBillboard);
        Assert.Equal(atStoredPoint, DaggerfallDungeonTopView.Options(ladder).LayBillboard);
        Assert.Equal(atTop, DaggerfallWildernessTopView.Options().LayBillboard);
        var scene = await source.LoadWildernessSceneAsync(wilderness, token);
        Assert.NotNull(scene);
        var billboards = 0;
        foreach (var instance in scene.Document.Instances.Where(static instance =>
                     instance.ModelKey.Contains("/scenery/", StringComparison.Ordinal)))
        {
            var chunk = await scene.Document.Content!.LoadModelAsync(instance.ModelKey, token);
            Assert.NotNull(chunk);
            billboards += chunk.Nodes.Count(static node => node.Billboard is not null);
        }

        var census = Assert.Single(await source.BuildTopViewsAsync(wilderness, token)).CreateSet(token).Census;

        Assert.Equal(1 + DaggerfallWildernessScenery.ChunkCount + 3, census.Instances);
        Assert.Empty(census.FailedInstances);
        Assert.Equal(billboards, census.LaidBillboardNodes);
    }

    /// <summary>
    ///     A root at document (25,600, height, 51,200), map (100, 200), holding one billboard node
    ///     (<see cref="DaggerfallSceneFlats.Billboard" />) with the quad
    ///     <see cref="DaggerfallSceneFlats.QuadVertices" /> builds (half width, height and lift in its units).
    /// </summary>
    private static ModelDocument FlatDocument(long halfWidth, long height, long lift, float rootHeight)
    {
        var material = new SceneMaterial("flat", Vector4.One, null, SceneAlphaMode.Opaque, 0.5f, true);
        var primitive = new ScenePrimitive("flat", DaggerfallSceneFlats.QuadVertices(halfWidth, height, lift),
            DaggerfallSceneFlats.QuadIndices, materialIndex: 0);
        SceneNode[] nodes =
        [
            new("root", Matrix4x4.CreateTranslation(25_600, rootHeight, 51_200), [1])
            {
                Role = SceneNodeRole.Transform
            },
            new("flat", Matrix4x4.Identity, meshIndex: 0)
            {
                Role = SceneNodeRole.Transform,
                Billboard = DaggerfallSceneFlats.Billboard
            }
        ];
        return new ModelDocument("bmt.test.flat", "flat", [new SceneDefinition("scene", [0])], nodes,
            [new SceneMesh("flat", [primitive])], [material]);
    }
}
