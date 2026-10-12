namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Export;

/// <summary>
///     A square block of exterior cell-grid coordinates, inclusive at both ends: the region the renderer profiler's
///     export-tile route (BethesdaRendererProfiler <c>--capture-export-tile</c>) hands to the World tab's 3D export in
///     place of the whole worldspace, so one run renders a few tiles around a chosen pose instead of thousands.
/// </summary>
/// <param name="MinGridX">Westmost cell column.</param>
/// <param name="MaxGridX">Eastmost cell column.</param>
/// <param name="MinGridY">Southmost cell row.</param>
/// <param name="MaxGridY">Northmost cell row.</param>
internal readonly record struct ExportCellWindow(int MinGridX, int MaxGridX, int MinGridY, int MaxGridY)
{
    /// <summary>The widest window the route accepts, in cells per side.</summary>
    internal const int MaxSpan = 8;

    /// <summary>Cells per side.</summary>
    internal int Span => MaxGridX - MinGridX + 1;

    /// <summary>
    ///     The <paramref name="span" /> x <paramref name="span" /> window around the cell that contains the world point
    ///     (<paramref name="worldX" />, <paramref name="worldY" />). Cell (gx, gy) covers <c>[gx, gx + 1)</c> x
    ///     <c>[gy, gy + 1)</c> in units of <paramref name="cellSize" />, the same convention as the export's own bounds
    ///     (<c>minGx * cellSize</c> to <c>(maxGx + 1) * cellSize</c>). An even span cannot centre on one cell; its extra
    ///     cell goes east and north.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="span" /> is outside 1 to <see cref="MaxSpan" />, <paramref name="cellSize" /> is not a positive
    ///     finite number, or the point is not finite or lies beyond the representable cell grid.
    /// </exception>
    internal static ExportCellWindow CenteredOn(float worldX, float worldY, float cellSize, int span)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(span, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(span, MaxSpan);
        if (!float.IsFinite(cellSize) || cellSize <= 0f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(cellSize), cellSize, "The cell size must be a positive, finite number.");
        }

        var gridX = ToGrid(worldX, cellSize, nameof(worldX));
        var gridY = ToGrid(worldY, cellSize, nameof(worldY));
        var below = (span - 1) / 2;
        return new ExportCellWindow(
            gridX - below,
            gridX - below + span - 1,
            gridY - below,
            gridY - below + span - 1);
    }

    /// <summary>True when cell (<paramref name="gridX" />, <paramref name="gridY" />) lies inside the window.</summary>
    internal bool Contains(int gridX, int gridY)
    {
        return gridX >= MinGridX && gridX <= MaxGridX && gridY >= MinGridY && gridY <= MaxGridY;
    }

    private static int ToGrid(float world, float cellSize, string parameterName)
    {
        // Double precision so a point just inside a cell edge cannot round across it; the bound keeps the window's
        // far edge representable.
        var grid = Math.Floor((double)world / cellSize);
        if (!double.IsFinite(grid) || grid < int.MinValue + (double)MaxSpan || grid > int.MaxValue - (double)MaxSpan)
        {
            throw new ArgumentOutOfRangeException(
                parameterName, world, "The point must be finite and inside the representable cell grid.");
        }

        return (int)grid;
    }
}
