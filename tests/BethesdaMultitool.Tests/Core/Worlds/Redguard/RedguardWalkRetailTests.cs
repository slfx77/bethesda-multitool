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
///     Opt-in check (<c>RUN_BUCKET_B=1</c>) that Redguard ISLAND walks as the world presenter will walk it: no document
///     collision, so the presenter's geometry collision over the shown model with Cyrus's body
///     (<see cref="RedguardWalkMotion" />), built here as <c>NativeSceneGeometryCollisionProvider</c> builds it (Shared's
///     <see cref="SceneSurfaceQuery" /> over the model at rest, sky, billboard, flipbook and camera-affected skin nodes left
///     out, the presenter's 2,000,000-triangle budget).
/// </summary>
/// <remarks>
///     The oracle is this package's independent Python walk of ISLAND's RGM, ROB and WLD (<c>scripts/rg_island_start_ground.py</c>
///     and <c>rg_island_start_wall.py</c>, the B6 investigator's readers, RG.EXE's height table read from the executable):
///     under the start (MPMK slot 0, world (40816, 699 up, 41024)) the only face is the terrain at 680, flat; the nearest
///     static wall met head-on is MKBLG6 (MPSO row 1184), 61 world units toward world -z, its face reaching 750 inside
///     Cyrus's 730..808 when he stands at 680, with nothing else in the way. The shown geometry holds about 263,815 triangles
///     (<c>rg_island_triangles.py</c>), inside the budget.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class RedguardWalkRetailTests
{
    /// <summary>The presenter's triangle budget for its geometry collision (NativeWorldScenePresenter).</summary>
    private const int PresenterTriangleBudget = 2_000_000;

    /// <summary>
    ///     The ground probe from the feet plus the 50-unit step finds the terrain at 680 (174,080), RG.EXE's ground there; a
    ///     walker seated on it and stepping 100 units toward world -z stops 61 - 24 = 37 units on (within a unit: the 0.05
    ///     retreat), at MKBLG6's wall, where the terrain-only collision used before walks the whole step through it.
    /// </summary>
    [Fact]
    public async Task Island_WalksTheShownGeometry_WithCyrusBody()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("redguard/map/ISLAND", out var island));
        var scene = await source.LoadSceneAsync(island, token);
        Assert.NotNull(scene);
        var document = scene.Document;
        Assert.Null(document.Collision);
        var key = Assert.Single(document.Instances).ModelKey;
        var model = await document.Content!.LoadModelAsync(key, token);
        Assert.NotNull(model);

        // The geometry the presenter walks: its layer sets and source forms lowered, then composed, as
        // WorldSceneModelComposer does (a document with layer sets is refused as a legacy scene without that lowering).
        var layered = WorldSceneLayerLowering.Lower(model, key, token).Document;
        var shown = WorldSceneSourceLowering.Lower(layered, key, token).Document;
        var composed = ModelSceneComposer.Compose(island.Label,
            [new ModelScenePlacement("geometry", shown, Matrix4x4.Identity)], document.Units, null, island.Id, token).Document;
        var evaluator = ScenePoseEvaluator.CreateInSourceCoordinates(composed, true, token);
        var pose = evaluator.CreateWorkspace(composed.DefaultSceneIndex, token);
        evaluator.EvaluateRest(pose, token);
        Func<int, bool>? include = null;
        if (ScenePresentationWorkspace.HasEffects(composed))
        {
            var presentation = ScenePresentationWorkspace.CreateForPose(pose, token);
            include = node => !presentation.IsSky(node) && !presentation.IsBillboard(node) &&
                              !presentation.IsFlipbook(node) && !presentation.IsCameraAffectedSkin(node);
        }

        var query = new SceneSurfaceQuery(pose, PresenterTriangleBudget, include, token);
        var body = document.ResolveWalkBody(document.MotionOptions!);
        var up = Vector3.UnitY;
        var eye = document.StartPose!.Position;
        var ground = query.NearestGround(pose, eye - up * (body.EyeHeight - body.MaximumStepHeight), up, 4_096 * 256f,
            token);

        Assert.NotNull(ground);
        Assert.Equal(174_080f, ground.Value.Y, 1f);
        var seated = new Vector3(eye.X, ground.Value.Y + body.EyeHeight, eye.Z);
        var step = new Vector3(0, 0, 100 * 256f);
        var allowed = query.ResolveHorizontal(pose, seated, step, up, body, token);
        Assert.InRange(allowed.Length(), 36 * 256f, 38 * 256f);
        Assert.InRange(allowed.Z, 36 * 256f, 38 * 256f);
        var terrainOnly = new RedguardTerrainCollision(scene.Level.Terrain!);
        Assert.Equal(step, terrainOnly.ResolveHorizontal(seated, step, up, token));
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
