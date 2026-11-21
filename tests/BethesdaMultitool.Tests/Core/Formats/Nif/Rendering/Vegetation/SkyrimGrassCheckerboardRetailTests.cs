using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Vegetation;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Vegetation;

/// <summary>
///     Skyrim's grass on retail ground (docs/formats/landscape-triangulation-20261027.md, section 2): CreateGrass
///     stands a blade on the plane of the checkerboard triangle GetCoordData chose and fits it to that triangle's unit
///     face normal. Over a fixed population, the nine Tamriel cells of grid X -11 to -9 and Y -19 to -17 near Falkreath
///     (FalkreathWatchtowerExterior among them; measured from the plugin bytes to carry grass-bearing layers on twisted
///     ground at -3,464 to 912 units, where binary16 heights step by 2 units at most), every placement BMT emits must
///     sit at (float)(Half) of the plane TrySampleTriangle samples at its X and Y and lean along that triangle's unit
///     face normal, with GetCoordData's square on an interior grid line and in the one-unit band after it: the square
///     BEFORE the line (ev-15; until 2026-11-20 BMT took the square after it, SA-3 in the doc's section 6; about a
///     third of the modeled placements here sit on such a line). It pins no census: BMT's scatter random stream has
///     no independent model, so a count would be BMT measuring itself. The three minimums are non-vacuity guards set
///     far below a staging model of BMT's scatter (about 24,000 placements, about 3,600 discriminating ones, 5,951 on
///     a grid line whose square after the line has another face normal: the doc's section 2).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class SkyrimGrassCheckerboardRetailTests(ITestOutputHelper output)
{
    private const uint TamrielFormId = 0x0000003C;
    private const byte GrassFlagFitToSlope = 0x04;
    private const int MinimumPlacements = 1_000;
    private const int MinimumDiscriminatingPlacements = 100;
    private const int MinimumGridLinePlacements = 100;

    private static readonly (uint CellFormId, int GridX, int GridY)[] Population =
    [
        (0x00009BDE, -11, -17), (0x00009BDD, -10, -17), (0x00009BDC, -9, -17),
        (0x00009BFF, -11, -18), (0x00009BFE, -10, -18), (0x00009BFD, -9, -18),
        (0x00009C20, -11, -19), (0x00009C1F, -10, -19), (0x00009C1E, -9, -19)
    ];

    [Fact]
    public async Task FalkreathGrassStandsOnTheCheckerboardTriangleAndItsFaceNormal()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.Masters.Skyrim();
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage("Skyrim.esm"));
        var records = (await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken)).Records;
        var tamriel = Assert.Single(records.Worldspaces, world => world.FormId == TamrielFormId);
        var landTextures = records.LandTextures
            .GroupBy(static texture => texture.FormId)
            .ToDictionary(static group => group.Key, static group => group.Last());
        var grasses = records.Grasses
            .GroupBy(static grass => grass.FormId)
            .ToDictionary(static group => group.Key, static group => group.Last());

        var placements = 0;
        var fitted = 0;
        var discriminating = 0;
        var gridLine = 0;
        foreach (var (cellFormId, gridX, gridY) in Population)
        {
            var cell = Assert.Single(tamriel.Cells, candidate => candidate.FormId == cellFormId);
            Assert.Equal(gridX, cell.GridX);
            Assert.Equal(gridY, cell.GridY);
            var terrain = DecodedTerrainCell.Decode(cell);
            Assert.True(terrain.HasTerrain, $"CELL 0x{cellFormId:X8} lost its LAND heights");
            var built = GrassPlacementBuilder.Build(cell, terrain.Heights, landTextures, grasses, BethesdaGame.Skyrim,
                WorldRenderCache.ResolveEffectiveWaterHeight(cell, tamriel.DefaultWaterHeight));
            var (cellFitted, cellDiscriminating, cellGridLine) = AssertPlacementsStandOnTheDrawnTriangle(
                cell, terrain.Heights, built, grasses);
            placements += built.Count;
            fitted += cellFitted;
            discriminating += cellDiscriminating;
            gridLine += cellGridLine;
            output.WriteLine($"CELL 0x{cellFormId:X8} ({gridX}, {gridY}): {built.Count:N0} placements, " +
                             $"{cellDiscriminating:N0} discriminating, {cellGridLine:N0} on a grid line");
        }

        output.WriteLine($"Falkreath Skyrim grass: {placements:N0} placements, {fitted:N0} fit to slope, " +
                         $"{discriminating:N0} discriminating, {gridLine:N0} on a grid line.");
        Assert.True(placements >= MinimumPlacements, $"only {placements} placements: the population lost its grass");

        // Every Skyrim.esm GRAS sets fit to slope (flags 0x06), so every blade's up axis was compared.
        Assert.Equal(placements, fitted);
        Assert.True(discriminating >= MinimumDiscriminatingPlacements,
            $"only {discriminating} placements tell the drawn triangle from the fixed diagonal and from bilinear");
        Assert.True(gridLine >= MinimumGridLinePlacements,
            $"only {gridLine} placements tell the square before a grid line from the square after it");
    }

    /// <summary>
    ///     Each placement stands at (float)(Half) of the checkerboard triangle's plane at its X and Y (BMT keeps
    ///     Skyrim's height unfloored) and a fit-to-slope blade's up axis is that triangle's unit face normal, the
    ///     triangle of GetCoordData's square (the one before an interior grid line). Returns the fitted placements,
    ///     the discriminating ones, and the grid-line near misses: fitted blades whose square after the line (the
    ///     floor, BMT before 2026-11-20) has a face normal more than 1e-5 from the placed up axis.
    /// </summary>
    private static (int Fitted, int Discriminating, int GridLine) AssertPlacementsStandOnTheDrawnTriangle(
        CellRecord cell,
        float[] heights,
        IReadOnlyList<RenderableReference> placements,
        Dictionary<uint, GrassRecord> grasses)
    {
        var cellSize = cell.CellWorldSize > 0f ? cell.CellWorldSize : WorldGridConstants.CellSize;
        var spacing = cellSize / (DecodedTerrainCell.GridSize - 1);
        var originX = cell.GridX!.Value * cellSize;
        var originY = cell.GridY!.Value * cellSize;
        var fitted = 0;
        var discriminating = 0;
        var gridLine = 0;
        foreach (var placement in placements)
        {
            var position = placement.WorldMatrix.Translation;
            var localX = position.X - originX;
            var localY = position.Y - originY;
            Assert.True(
                TerrainSurfaceTopology.TrySampleTriangle(heights, DecodedTerrainCell.GridSize, localX, localY, spacing,
                    TerrainTriangleTopology.AlternatingCheckerboard, TerrainGridLineOwner.PreviousSquare,
                    out var height, out var normal),
                $"GRAS 0x{placement.FormId:X8} in CELL 0x{cell.FormId:X8} fell outside its LAND grid at {position}.");
            Assert.Equal((float)(Half)height, position.Z);
            Assert.Equal(position, placement.BoundsCenter);
            if ((grasses[placement.FormId].Data!.Flags & GrassFlagFitToSlope) != 0)
            {
                fitted++;
                var placedUp = Vector3.Normalize(new Vector3(
                    placement.WorldMatrix.M31,
                    placement.WorldMatrix.M32,
                    placement.WorldMatrix.M33));
                Assert.InRange(Vector3.Distance(normal, placedUp), 0f, 1e-5f);
                Assert.True(TerrainSurfaceTopology.TrySampleTriangle(heights, DecodedTerrainCell.GridSize, localX,
                    localY, spacing, TerrainTriangleTopology.AlternatingCheckerboard,
                    TerrainGridLineOwner.NextSquare, out _, out var floorNormal));
                if (Vector3.Distance(floorNormal, placedUp) > 1e-5f)
                {
                    gridLine++;
                }
            }

            if (Discriminates(heights, localX, localY, spacing, position.Z))
            {
                discriminating++;
            }
        }

        return (fitted, discriminating, gridLine);
    }

    /// <summary>
    ///     Whether the placement is one only the drawn triangle explains: on an even square that is not planar, off
    ///     every grid line and outside GetCoordData's one-unit band after one (so off the 128-unit lattice, where the
    ///     engine's slope normal is the face normal), with the binary16 heights of the fixed diagonal and of bilinear
    ///     interpolation both at least one unit from Z. Near misses: either reading would have put such a blade
    ///     elsewhere.
    /// </summary>
    private static bool Discriminates(float[] heights, float localX, float localY, float spacing, float z)
    {
        const int gridSize = DecodedTerrainCell.GridSize;
        var quadX = Math.Min((int)(localX / spacing), gridSize - 2);
        var quadY = Math.Min((int)(localY / spacing), gridSize - 2);
        var h00 = heights[quadY * gridSize + quadX];
        var h10 = heights[quadY * gridSize + quadX + 1];
        var h01 = heights[(quadY + 1) * gridSize + quadX];
        var h11 = heights[(quadY + 1) * gridSize + quadX + 1];
        if (((quadX + quadY) & 1) != 0 || MathF.Abs(h00 + h11 - h10 - h01) <= 0f)
        {
            return false;
        }

        if (localX % spacing < 1f || localY % spacing < 1f)
        {
            return false;
        }

        Assert.True(TerrainSurfaceTopology.TrySampleTriangle(heights, gridSize, localX, localY, spacing,
            TerrainTriangleTopology.FixedSouthEastNorthWest, out var fixedHeight, out _));
        var fractionX = localX / spacing - quadX;
        var fractionY = localY / spacing - quadY;
        var south = h00 * (1f - fractionX) + h10 * fractionX;
        var north = h01 * (1f - fractionX) + h11 * fractionX;
        var bilinear = south * (1f - fractionY) + north * fractionY;
        return MathF.Abs((float)(Half)fixedHeight - z) >= 1f && MathF.Abs((float)(Half)bilinear - z) >= 1f;
    }
}
