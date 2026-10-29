using System.Numerics;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Worlds.Redguard;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Redguard;

/// <summary>
///     Opt-in check (<c>RUN_BUCKET_B=1</c>) that Redguard ISLAND walks as the world presenter walks it (B13): the document's
///     ground collision, RG.EXE's terrain (<see cref="RedguardTerrainCollision" />) over <c>scene.terrain</c>, composed with
///     geometry collision over everything else, walked with Cyrus's body (<see cref="RedguardWalkMotion" />). The model is
///     composed as the presenter composes it (its layer sets, then its source forms, lowered; one instance per drawn row),
///     the ground collision finds the nodes it covers there, and the geometry is Shared's <see cref="SceneSurfaceQuery" />
///     over that composition at rest, as <c>NativeSceneGeometryCollisionProvider</c> builds it (sky, billboard, flipbook and
///     camera-affected skin nodes left out, the presenter's 2,000,000-triangle budget) with the covered nodes left out too.
///     The near miss is the same query with the terrain in it: the walk before B13.
/// </summary>
/// <remarks>
///     The oracles are independent Python walks of ISLAND's RGM, ROB and WLD (the B6 investigator's readers, RG.EXE's height
///     table read from the executable): the walk-metrics package's <c>rg_triangles.json</c> (the terrain is 130,050 of the
///     263,815 shown triangles), <c>rg_island_start_ground.json</c> (under the start, MPMK slot 0 at world (40816, 699 up,
///     41024), the only face is the terrain at 680, flat) and <c>rg_island_start_wall.json</c> (MKBLG6, MPSO row 1184, 61
///     units toward world -z, its face reaching 750 inside Cyrus's 730..808 when he stands at 680); and this package's
///     <c>rg_island_steep_terrain.json</c> and <c>rg_island_steep_terrain_pins.json</c> (a port of Shared's sweep: in cell
///     (102, 81), about 1,950 units from any mesh, a 140-unit move up a 66-degree slope from feet at 1,230.26 keeps 4.65 units
///     with the terrain as geometry and all 140 without it, ending over terrain at 1,531.08).
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class RedguardWalkRetailTests
{
    /// <summary>The presenter's triangle budget for its geometry collision (NativeWorldScenePresenter).</summary>
    private const int PresenterTriangleBudget = 2_000_000;

    /// <summary>The ground probes' length: 4,096 world units.</summary>
    private const float ProbeDistance = 4_096 * 256f;

    /// <summary>
    ///     The ground collision covers exactly the terrain's 130,050 triangles. Under the start the geometry without the
    ///     terrain finds no floor (the walk with it found the terrain at 680, 174,080) and RG.EXE's terrain gives 680; a walker
    ///     seated there and stepping 100 units toward world -z still stops at MKBLG6's wall 37 units on (within a unit: the
    ///     0.05 retreat), where the terrain alone walks through it. On the 66-degree slope the walk with the terrain stops a
    ///     140-unit move within a third of it, the composed walk allows all of it, the geometry has no floor at its end, and
    ///     RG.EXE's terrain stands the walker there 300.8 units higher, far above the 50-unit step: the slope is a floor,
    ///     never a wall, as in RG.EXE.
    /// </summary>
    [Fact]
    public async Task Island_WalksTheTerrainAsAFloor_AndTheMeshesAsWalls()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("redguard/map/ISLAND", out var island));
        var scene = await source.LoadSceneAsync(island, token);
        Assert.NotNull(scene);
        var document = scene.Document;
        Assert.Null(document.Collision);
        var ground = document.GroundCollision;
        Assert.NotNull(ground);
        var terrain = Assert.IsType<RedguardTerrainCollision>(ground.Provider);
        var models = new List<ModelDocument>();
        var placements = new List<ModelScenePlacement>();
        var lowered = new Dictionary<string, ModelDocument>(StringComparer.Ordinal);
        foreach (var instance in document.Instances)
        {
            var model = await document.Content!.LoadModelAsync(instance.ModelKey, token);
            Assert.NotNull(model);
            models.Add(model);
            if (!lowered.TryGetValue(instance.ModelKey, out var shown))
            {
                var layered = WorldSceneLayerLowering.Lower(model, instance.ModelKey, token).Document;
                shown = WorldSceneSourceLowering.Lower(layered, instance.ModelKey, token).Document;
                lowered.Add(instance.ModelKey, shown);
            }
            placements.Add(new ModelScenePlacement($"{instance.Id:X16}", shown, instance.Transform));
        }
        var composition = ModelSceneComposer.Compose(island.Label,
            placements, document.Units, null, island.Id, token);
        var ids = document.Instances.Select(static instance => instance.Id).ToArray();
        var map = WorldSceneCompositionMap.Create(composition, ids, ids.Select(static _ => true).ToArray(), token);
        var covered = ground.FindCoveredNodes(map, models, token);
        var composed = composition.Document;
        var resources = models.Distinct().ToArray();
        Assert.Equal(resources.Sum(static model => model.Meshes.Count), composed.Meshes.Count);
        Assert.Equal(resources.Sum(static model => model.Materials.Count), composed.Materials.Count);
        Assert.Equal(resources.Sum(static model => model.Images.Count), composed.Images.Count);
        var evaluator = ScenePoseEvaluator.CreateInSourceCoordinates(composed, true, token);
        var pose = evaluator.CreateWorkspace(composed.DefaultSceneIndex, token);
        evaluator.EvaluateRest(pose, token);
        Func<int, bool> drawn = static _ => true;
        if (ScenePresentationWorkspace.HasEffects(composed))
        {
            var presentation = ScenePresentationWorkspace.CreateForPose(pose, token);
            drawn = node => !presentation.IsSky(node) && !presentation.IsBillboard(node) &&
                            !presentation.IsFlipbook(node) && !presentation.IsCameraAffectedSkin(node);
        }

        var whole = new SceneSurfaceQuery(pose, PresenterTriangleBudget, drawn, token);
        var geometry = new SceneSurfaceQuery(pose, PresenterTriangleBudget, node => drawn(node) && !covered[node], token);
        var coveredTriangles = pose.Instances.Where(instance => covered[instance.NodeIndex])
            .Sum(instance => composed.Meshes[instance.MeshIndex].Primitives[instance.PrimitiveIndex].Indices.Count / 3);
        Assert.Equal(130_050, coveredTriangles);

        var body = document.ResolveWalkBody(document.MotionOptions!);
        var up = Vector3.UnitY;
        var eye = document.StartPose!.Position;
        var probe = eye - up * (body.EyeHeight - body.MaximumStepHeight);
        var withTerrain = whole.NearestGround(pose, probe, up, ProbeDistance, token);
        Assert.NotNull(withTerrain);
        Assert.Equal(174_080f, withTerrain.Value.Y, 1f);
        Assert.Null(geometry.NearestGround(pose, probe, up, ProbeDistance, token));
        var floor = terrain.SampleGround(eye, up, token);
        Assert.NotNull(floor);
        Assert.Equal(174_080f, floor.Value, 1f);

        var seated = new Vector3(eye.X, floor.Value + body.EyeHeight, eye.Z);
        var south = new Vector3(0, 0, 100 * 256f);
        var stopped = geometry.ResolveHorizontal(pose, seated, south, up, body, token);
        Assert.InRange(stopped.Length(), 36 * 256f, 38 * 256f);
        Assert.InRange(stopped.Z, 36 * 256f, 38 * 256f);
        Assert.Equal(south, terrain.ResolveHorizontal(seated, south, up, token));

        var start = new Vector3(6_716_457.5f, 0, -11_440_020f);
        var feet = terrain.Ground(start.X, start.Z);
        Assert.NotNull(feet);
        Assert.Equal(314_947.5f, feet.Value, .5f);
        var climber = new Vector3(start.X, feet.Value + body.EyeHeight, start.Z);
        var upSlope = new Vector3(-19_880.455f, 0, 29_820.682f);
        var walled = whole.ResolveHorizontal(pose, climber, upSlope, up, body, token);
        Assert.InRange(walled.Length(), 0, .3f * upSlope.Length());
        var climbed = geometry.ResolveHorizontal(pose, climber, upSlope, up, body, token);
        Assert.InRange(Vector3.Distance(climbed, upSlope), 0, 1e-3f * upSlope.Length());
        var top = climber + upSlope;
        Assert.Null(geometry.NearestGround(pose, top - up * (body.EyeHeight - body.MaximumStepHeight), up,
            ProbeDistance, token));
        var slope = terrain.SampleGround(top, up, token);
        Assert.NotNull(slope);
        Assert.Equal(391_955.625f, slope.Value, .5f);
        Assert.True(slope.Value > feet.Value + body.MaximumStepHeight);
    }

    private static RedguardWorldSource OpenRetail()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls Adventures: Redguard"));
        Assert.SkipWhen(!File.Exists(Path.Combine(root, RedguardWorldIni.FileName)),
            RealAssetPaths.SkipMessage("WORLD.INI"));
        return RedguardWorldSource.Open(root);
    }
}
