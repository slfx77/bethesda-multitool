using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     The owner's test of the exports' "Include cells with no heightmap" setting (December 21): "There's a single cell
///     of water very far north of WastelandNV that causes the entire render to be much taller than it should." Off (the
///     default), the 2D and 3D exports span only the rectangle of the cells whose ground comes from a LAND record's
///     heights; on, every gridded cell. Every number is read from the plugin bytes by an independent Python reader
///     (WRLD 0x000DA726's CELL XCLC grids and the LAND records with VHGT under each cell's children):
///     16,386 cells with heights in x -64 to 63 and y -64 to 64, gridded cells to y 271, the north-most being
///     CELL 0x000F4426 at (-7, 271) with no LAND.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class WastelandNvExportCellsRetailTests
{
    private const uint WastelandNvFormId = 0x000DA726;

    [Fact]
    public async Task TheFarNorthCellLeavesTheExportUnlessCellsWithNoHeightmapAreIncluded()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.Masters.FalloutNv();
        Assert.SkipWhen(path is null, "Installed FalloutNV.esm is unavailable");
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var world = Assert.Single(result.Records.Worldspaces, static w => w.FormId == WastelandNvFormId);

        var stray = Assert.Single(world.Cells, static cell => cell is { GridX: -7, GridY: 271 });
        Assert.Equal(0x000F4426u, stray.FormId);
        Assert.False(WorldMapExportCells.HasLandscape(stray));
        Assert.Equal(16_386, world.Cells.Count(WorldMapExportCells.HasLandscape));

        Assert.True(WorldMapExportCells.TryGetGridBounds(world.Cells, trimWithoutLandscape: true, out var trimmed, out _));
        Assert.Equal((-64, 63, -64, 64), (trimmed.MinGridX, trimmed.MaxGridX, trimmed.MinGridY, trimmed.MaxGridY));
        Assert.True(WorldMapExportCells.TryGetGridBounds(world.Cells, trimWithoutLandscape: false, out var whole, out _));
        Assert.Equal((-65, 64, -65, 271), (whole.MinGridX, whole.MaxGridX, whole.MinGridY, whole.MaxGridY));

        // The 3D export's cells (its world bounds, height range and tile cells) follow the same choice.
        var covered = WorldMapExportCells.Covered(world.Cells, trimWithoutLandscape: true);
        Assert.DoesNotContain(stray, covered);
        Assert.Equal(64, covered.Max(static cell => cell.GridY!.Value));
        Assert.Contains(stray, WorldMapExportCells.Covered(world.Cells, trimWithoutLandscape: false));
    }
}
