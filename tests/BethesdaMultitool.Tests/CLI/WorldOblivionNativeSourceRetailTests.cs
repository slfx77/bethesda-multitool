// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>Original Oblivion source preparation through the native world capture's CPU path; no graphics device.</summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class WorldOblivionNativeSourceRetailTests
{
    /// <summary>The installed master retains physical actors, lazy LAND ownership and Tamriel grass inputs.</summary>
    [Fact]
    public async Task OriginalMasterPreservesTerrainAndProvidesActorsAndGrass()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.Masters.Oblivion();
        Assert.SkipWhen(path is null, "Original Oblivion master is unavailable.");
        var token = TestContext.Current.CancellationToken;
        var loaded = await RealAssetEsmCache.LoadAsync(path, token); // Cache owns the mapping.
        var records = loaded.Records;
        var world = Assert.Single(records.Worldspaces, candidate => candidate.FormId == 0x3C);
        var cell = Assert.Single(world.Cells, candidate => !candidate.IsPersistentCell && candidate.GridX == 0 && candidate.GridY == 0);
        var heightmap = cell.Heightmap;
        var visuals = cell.LandVisualData;
        var hidden = cell.HiddenLandQuadrants;
        Assert.NotNull(heightmap);
        Assert.NotNull(visuals);
        var actors = WorldTerrainNativeCaptureCommand.CreateStandaloneOblivionActors(loaded, token);
        Assert.Equal(BethesdaGame.Oblivion, actors.OpenAppearance(token).Game);
        Assert.Contains(actors.Actors, actor => actor.PlacementType == "ACHR");
        Assert.Contains(actors.Actors, actor => actor.PlacementType == "ACRE");
        var physical = loaded.RawResult.EsmRecords!.MainRecords.ToDictionary(record => record.Offset);
        Assert.All(actors.Actors, actor =>
        {
            Assert.Equal(System.IO.Path.GetFullPath(path), actor.Source.FilePath);
            Assert.Equal(actor.BaseFormId, actor.Source.FileLocalFormId);
            var record = physical[actor.Source.Offset];
            Assert.Equal(actor.BaseFormId, record.FormId);
            Assert.Equal(actor.Source.Signature, record.RecordType);
            Assert.False(record.IsDeleted);
        });
        var cache = WorldMapOverlayBuilder.BuildCaptureCache(records, world, actors);
        Assert.Contains(cache.GetPlacementList(cell), placement => placement.IsGrass);
        Assert.Same(records, loaded.Records);
        Assert.Same(heightmap, cell.Heightmap);
        Assert.Same(visuals, cell.LandVisualData);
        Assert.Equal(hidden, cell.HiddenLandQuadrants);
        Assert.Equal((byte)'T', loaded.Accessor!.ReadByte(0));
    }
}
