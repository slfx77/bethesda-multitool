using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Export;

/// <summary>
///     The cell window of the profiler's export-tile route (BethesdaRendererProfiler --capture-export-tile): which
///     exterior cells around the camera the World tab's export is handed.
/// </summary>
public sealed class ExportCellWindowTests
{
    private const float CellSize = 4096f;

    [Fact]
    public void CenteredOn_OneCellIsTheCellThatContainsThePoint()
    {
        // The FNV Lake Mead baseline pose (78320, 51000) lies in CELL 0x000DDCF8 at grid (19, 12).
        var window = ExportCellWindow.CenteredOn(78320f, 51000f, CellSize, 1);

        Assert.Equal(new ExportCellWindow(19, 19, 12, 12), window);
        Assert.Equal(1, window.Span);
    }

    [Fact]
    public void CenteredOn_NegativeCoordinatesFloorTowardTheWest()
    {
        // Goodsprings (-67143.74, 3164.88): -16.39 cells floors to -17, not toward zero.
        var window = ExportCellWindow.CenteredOn(-67143.74f, 3164.88f, CellSize, 1);

        Assert.Equal(new ExportCellWindow(-17, -17, 0, 0), window);
    }

    [Fact]
    public void CenteredOn_ACellEdgeBelongsToTheCellEastOrNorthOfIt()
    {
        var window = ExportCellWindow.CenteredOn(2 * CellSize, -3 * CellSize, CellSize, 1);

        Assert.Equal(new ExportCellWindow(2, 2, -3, -3), window);
    }

    [Fact]
    public void CenteredOn_AnOddSpanSurroundsTheCellEvenly()
    {
        var window = ExportCellWindow.CenteredOn(78320f, 51000f, CellSize, 3);

        Assert.Equal(new ExportCellWindow(18, 20, 11, 13), window);
        Assert.Equal(3, window.Span);
    }

    [Fact]
    public void CenteredOn_AnEvenSpanPutsItsExtraCellEastAndNorth()
    {
        var window = ExportCellWindow.CenteredOn(78320f, 51000f, CellSize, 4);

        Assert.Equal(new ExportCellWindow(18, 21, 11, 14), window);
        Assert.Equal(4, window.Span);
    }

    [Fact]
    public void Contains_IsInclusiveAtBothEnds()
    {
        var window = new ExportCellWindow(18, 20, 11, 13);

        Assert.True(window.Contains(18, 11));
        Assert.True(window.Contains(20, 13));
        Assert.True(window.Contains(19, 12));
        Assert.False(window.Contains(17, 12));
        Assert.False(window.Contains(21, 12));
        Assert.False(window.Contains(19, 10));
        Assert.False(window.Contains(19, 14));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(ExportCellWindow.MaxSpan + 1)]
    public void CenteredOn_RejectsASpanOutsideTheRoutesRange(int span)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ExportCellWindow.CenteredOn(0f, 0f, CellSize, span));
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-4096f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void CenteredOn_RejectsAnUnusableCellSize(float cellSize)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ExportCellWindow.CenteredOn(0f, 0f, cellSize, 1));
    }

    [Theory]
    [InlineData(float.NaN, 0f)]
    [InlineData(0f, float.NegativeInfinity)]
    [InlineData(float.MaxValue, 0f)]
    public void CenteredOn_RejectsAPointOffTheCellGrid(float worldX, float worldY)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ExportCellWindow.CenteredOn(worldX, worldY, 1f, 1));
    }
}
