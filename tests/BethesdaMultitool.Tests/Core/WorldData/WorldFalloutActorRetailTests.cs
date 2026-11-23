using System.Numerics;
using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.Core.Formats.Esm.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
/// Original persistent interior placements reach the same actor scene service used by the world renderer.
/// This is a CPU scene/draw-input check, not a GPU, material-fidelity or runtime enable-state claim.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class WorldFalloutActorRetailTests
{
    /// <summary>Retains the physical NPC source and authored cell/placement while composing a full actor.</summary>
    /// <param name="fallout76">Select Duchess in The Wayward; otherwise select Piper in Publick Occurrences.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OriginalInteriorPlacementComposesThroughWorldActorSource(bool fallout76)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var path = fallout76 ? RealAssetPaths.Masters.SeventySix() : RealAssetPaths.Masters.Fallout4();
        var master = fallout76 ? "SeventySix.esm" : "Fallout4.esm";
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(master));
        var game = fallout76 ? BethesdaGame.Fallout76 : BethesdaGame.Fallout4;
        var baseId = fallout76 ? 0x00405EA1u : 0x00002F1Eu;
        var referenceId = fallout76 ? 0x00405EA3u : 0x00002F1Fu;
        var cellId = fallout76 ? 0x004041F2u : 0x00001E65u;
        var cellName = fallout76 ? "TheWayward01" : "DmndPublick01";
        var actorName = fallout76 ? "W05_Wayward_Duchess" : "CompanionPiper";
        var bodyPath = fallout76 ? @"Clothes\Duchess\Duchess_F.nif" : @"Clothes\Piper\PiperBodyF.nif";
        var expectedPosition = fallout76 ? new Vector3(940, 420, 4) : new Vector3(1451.27f, 60.370735f, 300.2168f);

        // The shared cache owns the mapping and evicts another master before this load.
        var loaded = await RealAssetEsmCache.LoadAloneAsync(path, token);
        Assert.Equal(game, loaded.Records.Game);
        var physical = Assert.Single(PlacementQuery.Read(loaded, formId: referenceId, cancellationToken: token));
        Assert.Equal("ACHR", physical.RecordType);
        Assert.Equal(baseId, physical.BaseFormId);
        Assert.Equal(cellId, physical.ParentCellFormId);
        Assert.Null(physical.WorldspaceFormId);
        Assert.True(physical.IsPersistent);
        Assert.False(physical.IsDeleted);
        Assert.False(physical.IsInitiallyDisabled);
        Assert.Equal(Path.GetFullPath(path), Path.GetFullPath(physical.SourcePath), ignoreCase: true);

        var cell = Assert.Single(PlacementQuery.CollectCells(loaded.Records), candidate => candidate.FormId == cellId);
        Assert.True(cell.IsInterior);
        Assert.Equal(cellName, cell.EditorId);
        var placement = Assert.Single(cell.PlacedObjects, candidate => candidate.FormId == referenceId);
        Assert.Equal(baseId, placement.BaseFormId);
        Assert.Equal(physical.X, placement.X);
        Assert.Equal(physical.Y, placement.Y);
        Assert.Equal(physical.Z, placement.Z);
        Assert.InRange(Vector3.Distance(expectedPosition, new Vector3(placement.X, placement.Y, placement.Z)), 0, 0.0001f);

        var catalog = WorldTerrainNativeCaptureCommand.CreateStandaloneWorldActors(loaded, token);
        Assert.NotNull(catalog);
        var actor = catalog.Resolve(placement);
        Assert.NotNull(actor);
        var originalNpc = Assert.Single(loaded.RawResult.EsmRecords!.MainRecords,
            record => record.RecordType == "NPC_" && record.FormId == baseId);
        Assert.Equal(baseId, actor.BaseFormId);
        Assert.Equal(baseId, actor.Source.FileLocalFormId);
        Assert.Equal("NPC_", actor.Source.Signature);
        Assert.Equal(actorName, actor.Source.EditorId);
        Assert.Equal(originalNpc.Offset, actor.Source.Offset);
        Assert.Equal(Path.GetFullPath(path), Path.GetFullPath(actor.Source.FilePath), ignoreCase: true);

        // Interior and exterior viewers share this lazy per-cell bake; no exterior world is invented.
        var cache = new WorldRenderCache { ActorCatalog = catalog, Game = game };
        var draw = Assert.Single(cache.GetPlacementList(cell), candidate => candidate.FormId == referenceId);
        Assert.Equal(baseId, draw.BaseFormId);
        Assert.Equal(actor.CacheKey, draw.ModelPath);
        Assert.InRange(Vector3.Distance(expectedPosition, Vector3.Transform(Vector3.Zero, draw.WorldMatrix)), 0, 0.0001f);

        var assets = BsaDiscovery.Discover(path);
        Assert.True(assets.HasMeshes);
        using var source = new WorldActorSceneSource(catalog, path, assets.MeshesBsaPaths,
            assets.TexturesBsaPaths, assets.MeshPlan, assets.TexturePlan);
        Assert.True(source.Contains(draw.ModelPath));
        var composed = source.Build(draw.ModelPath, token);
        Assert.NotNull(composed);
        Assert.Equal(actor, composed.Actor);
        Assert.Equal(game, composed.Scene.Game);
        Assert.Equal(BethesdaViewerScenePurpose.NpcAppearance, composed.Scene.Purpose);
        var facePath = $@"actors\character\facegendata\facegeom\{master}\{baseId:X8}.nif";
        Assert.Contains(composed.Scene.MeshParts, part => HasSourcePath(part.Submesh.SourceNifPath, facePath));
        Assert.Contains(composed.Scene.MeshParts, part => HasSourcePath(part.Submesh.SourceNifPath, bodyPath));

        var mesh = WorldActorMeshDecoder12.Decode(composed, token);
        Assert.Contains(mesh.Submeshes, part => part.Vertices.Length > 0 && part.Indices.Length > 0);
        Assert.All(mesh.Submeshes, part => Assert.Null(part.Skin));
        Assert.NotNull(mesh.ActorProvenance);
        Assert.Equal(actor.Source, mesh.ActorProvenance.Actor.Source);
        Assert.Contains(mesh.ActorProvenance.MeshPaths, meshPath => HasSourcePath(meshPath, facePath));
        Assert.Contains(mesh.ActorProvenance.MeshPaths, meshPath => HasSourcePath(meshPath, bodyPath));
    }

    private static bool HasSourcePath(string? path, string suffix) => path is not null &&
        path.Replace('/', '\\').EndsWith(suffix, StringComparison.OrdinalIgnoreCase);
}
