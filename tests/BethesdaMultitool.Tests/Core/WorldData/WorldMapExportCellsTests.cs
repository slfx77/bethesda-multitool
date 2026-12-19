using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     The cells a 2D or 3D map export covers (owner reports of December 18 and 19, 2026): unless "Include cells with no
///     heightmap" is on, the rectangle spans only cells whose ground comes from a LAND record's heights. Near misses: a cell holding the
///     engine's flat default plane counted as landscape, a cell without a grid position widening the rectangle, and a
///     worldspace without any landscape left with nothing to export.
/// </summary>
public sealed class WorldMapExportCellsTests
{
    [Fact]
    public void Trimming_keeps_only_the_cells_with_landscape()
    {
        CellRecord[] cells =
        [
            Cell(0, 0, LandHeightmapOrigin.Record),
            Cell(3, 2, LandHeightmapOrigin.Record),
            Cell(-5, 9, null),
            Cell(4, 20, LandHeightmapOrigin.EngineDefaultNoLand),
            Cell(-9, -1, LandHeightmapOrigin.EngineDefaultNoHeights),
            Cell(7, 0, LandHeightmapOrigin.EngineDefaultRemapped),
            new CellRecord { FormId = 0x99, Heightmap = Heights(LandHeightmapOrigin.Record) }
        ];

        Assert.True(WorldMapExportCells.TryGetGridBounds(cells, trimWithoutLandscape: true, out var trimmed, out _));
        Assert.Equal((0, 3, 0, 2, 4, 3),
            (trimmed.MinGridX, trimmed.MaxGridX, trimmed.MinGridY, trimmed.MaxGridY, trimmed.CellsWide, trimmed.CellsTall));

        Assert.True(WorldMapExportCells.TryGetGridBounds(cells, trimWithoutLandscape: false, out var whole, out _));
        Assert.Equal((-9, 7, -1, 20), (whole.MinGridX, whole.MaxGridX, whole.MinGridY, whole.MaxGridY));
    }

    [Fact]
    public void A_worldspace_without_landscape_keeps_every_gridded_cell()
    {
        CellRecord[] cells = [Cell(1, 1, null), Cell(2, 4, LandHeightmapOrigin.EngineDefaultNoLand)];

        Assert.True(WorldMapExportCells.TryGetGridBounds(cells, trimWithoutLandscape: true, out var bounds, out _));
        Assert.Equal((1, 2, 1, 4), (bounds.MinGridX, bounds.MaxGridX, bounds.MinGridY, bounds.MaxGridY));
    }

    /// <summary>
    ///     The 3D export's cells: trimmed, the gridded cells inside the landscape's rectangle, a cell without landscape
    ///     inside it included; untrimmed, every gridded cell. Fails an export that keeps the far cell north of the
    ///     landscape, or drops the cell without landscape inside the rectangle.
    /// </summary>
    [Fact]
    public void Covered_cells_are_the_gridded_cells_inside_the_rectangle()
    {
        CellRecord[] cells =
        [
            Cell(0, 0, LandHeightmapOrigin.Record),
            Cell(3, 2, LandHeightmapOrigin.Record),
            Cell(1, 1, LandHeightmapOrigin.EngineDefaultNoLand),
            Cell(4, 20, LandHeightmapOrigin.EngineDefaultNoLand),
            new CellRecord { FormId = 0x99, Heightmap = Heights(LandHeightmapOrigin.Record) }
        ];

        Assert.Equal(new[] { (0, 0), (3, 2), (1, 1) },
            WorldMapExportCells.Covered(cells, trimWithoutLandscape: true).Select(cell => (cell.GridX!.Value, cell.GridY!.Value)));
        Assert.Equal(new[] { (0, 0), (3, 2), (1, 1), (4, 20) },
            WorldMapExportCells.Covered(cells, trimWithoutLandscape: false).Select(cell => (cell.GridX!.Value, cell.GridY!.Value)));
    }

    [Fact]
    public void No_gridded_cell_is_no_rectangle()
    {
        Assert.False(WorldMapExportCells.TryGetGridBounds([new CellRecord { FormId = 1 }], true, out _, out var error));
        Assert.Equal(string.Empty, error);
    }

    private static CellRecord Cell(int x, int y, LandHeightmapOrigin? origin) => new()
    {
        FormId = (uint)(0x1000 + ((x + 50) * 100) + y + 50),
        GridX = x,
        GridY = y,
        Heightmap = origin is { } value ? Heights(value) : null
    };

    private static LandHeightmap Heights(LandHeightmapOrigin origin) =>
        new() { HeightDeltas = new sbyte[33 * 33], Origin = origin };
}
