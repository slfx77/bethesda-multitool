using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Vegetation;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     Grass left out of distant cells, on the games' own Tamriel: a block of 5 x 5 cells is baked from a viewer 40
///     cells away, then from its center. Every cell must then hold what a cache that baked everything at once holds
///     (the cells within the grass reach) or the same placements but the grass (the others), no grass origin may stand
///     farther outside its cell than the margin, and no grass of a cell baked without it may pass the cull's reach.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class DeferredGrassPlacementRetailTests(ITestOutputHelper output)
{
    private const uint Tamriel = 0x0000003C;
    private const float CellSize = 4_096f;
    private const float RenderRadius = 65_536f;
    private const float Slack = 512f;

    [Theory]
    [InlineData(BethesdaGame.Skyrim, -10, -18)]
    [InlineData(BethesdaGame.Oblivion, 2, 2)]
    public async Task ABlockOfCellsHoldsWhatAWholeBakeHolds(BethesdaGame game, int centerX, int centerY)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var skyrim = game == BethesdaGame.Skyrim;
        var path = skyrim ? RealAssetPaths.Masters.Skyrim() : RealAssetPaths.Masters.Oblivion();
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(skyrim ? "Skyrim.esm" : "Oblivion.esm"));
        var records = (await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken)).Records;
        var world = Assert.Single(records.Worldspaces, candidate => candidate.FormId == Tamriel);
        var landTextures = records.LandTextures
            .GroupBy(static texture => texture.FormId)
            .ToDictionary(static group => group.Key, static group => group.Last());
        var grasses = records.Grasses
            .GroupBy(static grass => grass.FormId)
            .ToDictionary(static group => group.Key, static group => group.Last());
        var exterior = WorldRenderCache.BuildExteriorCellIndex([world]);
        var cells = new List<CellRecord>();
        for (var y = centerY - 2; y <= centerY + 2; y++)
        {
            for (var x = centerX - 2; x <= centerX + 2; x++)
            {
                cells.Add(exterior[(Tamriel, x, y)]);
            }
        }

        WorldRenderCache Cache() => new()
        {
            Game = game, LandTextureIndex = landTextures, GrassIndex = grasses, ExteriorCellsByGrid = exterior
        };
        var cache = Cache();
        var direct = Cache();
        var envelope = GrassScatterProfile.ForGame(game).DistanceEnvelope;
        var reach = GrassDistanceCullPolicy.ReachSquared(in envelope, RenderRadius, Slack);
        Assert.True(float.IsFinite(reach));
        var margin = GrassCellReach.OutsideCellMargin(game, grasses);
        var nearX = (centerX * CellSize) + 2_048f;
        var nearY = (centerY * CellSize) + 2_048f;

        Assert.Equal(25, cache.BuildMissingPlacementIndexes(cells, 8, nearX + (40 * CellSize), nearY, reach));
        var withoutGrass = cells.ConvertAll(cache.GetPlacementListGrassOptional);
        Assert.All(withoutGrass, static list => Assert.DoesNotContain(list, static placement => placement.IsGrass));

        cache.BuildMissingPlacementIndexes(cells, 8, nearX, nearY, reach);
        var grassWithin = 0;
        var grassLeftOut = 0;
        for (var i = 0; i < cells.Count; i++)
        {
            var cell = cells[i];
            var full = direct.GetPlacementList(cell);
            var held = cache.GetPlacementListGrassOptional(cell);
            var grass = full.Where(static placement => placement.IsGrass).ToList();
            // Placements of one model in one bucket may stand in another order without the grass.
            Assert.Equal(
                InOneOrder(Keys(full.Where(static placement => !placement.IsGrass))),
                InOneOrder(Keys(withoutGrass[i])));
            Assert.All(grass, placement =>
            {
                var origin = placement.WorldMatrix.Translation;
                Assert.InRange(origin.X, (cell.GridX!.Value * CellSize) - margin,
                    ((cell.GridX.Value + 1) * CellSize) + margin);
                Assert.InRange(origin.Y, (cell.GridY!.Value * CellSize) - margin,
                    ((cell.GridY.Value + 1) * CellSize) + margin);
            });
            if (cache.WantsGrass(cell, nearX, nearY, reach))
            {
                Assert.Equal(Keys(full), Keys(held));
                grassWithin += grass.Count;
                continue;
            }

            Assert.Same(withoutGrass[i], held);
            grassLeftOut += grass.Count;
            Assert.All(grass, placement =>
            {
                var origin = placement.WorldMatrix.Translation;
                var distanceSquared = ((origin.X - nearX) * (origin.X - nearX)) +
                                      ((origin.Y - nearY) * (origin.Y - nearY));
                Assert.False(GrassDistanceCullPolicy.Passes(true, in envelope, distanceSquared, RenderRadius, Slack));
            });
        }

        output.WriteLine($"{game}: margin {margin}, grass within the reach {grassWithin}, left out {grassLeftOut}");
        Assert.True(grassWithin > 500, $"grass within the reach: {grassWithin}");
        Assert.True(grassLeftOut > 500, $"grass left out: {grassLeftOut}");
    }

    private static List<(uint FormId, string? Model, Matrix4x4 World, Vector3 Center, float Radius, bool IsGrass)>
        InOneOrder(
            List<(uint FormId, string? Model, Matrix4x4 World, Vector3 Center, float Radius, bool IsGrass)> keys) =>
        keys
            .OrderBy(static key => key.FormId)
            .ThenBy(static key => key.Model, StringComparer.Ordinal)
            .ThenBy(static key => key.World.M41)
            .ThenBy(static key => key.World.M42)
            .ThenBy(static key => key.World.M43)
            .ThenBy(static key => key.Radius)
            .ToList();

    private static List<(uint FormId, string? Model, Matrix4x4 World, Vector3 Center, float Radius, bool IsGrass)> Keys(
        IEnumerable<RenderableReference> placements) =>
        placements
            .Select(static p =>
                (p.FormId, (string?)p.ModelPath, p.WorldMatrix, p.BoundsCenter, p.BoundsRadius, p.IsGrass))
            .ToList();
}
