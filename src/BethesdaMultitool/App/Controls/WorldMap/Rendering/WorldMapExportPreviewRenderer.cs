using System.Numerics;
using BethesdaMultitool.Core.WorldData;
using Microsoft.Graphics.Canvas;
using Windows.UI;

namespace BethesdaMultitool;

/// <summary>
///     Draws an export's Live preview over the 2D map's world overview (owner design of December 2, 2026, target 4): the
///     frame of the region the PNG map image writes and the seams between its tiles, both from the plan Export… would run
///     (<see cref="WorldMapExportPlanner" />), or the one cell a cell terrain GLB writes. World Y points up and the canvas
///     draws (x, -y), as the cell grid does. Amber, as the 3D view's export framing.
/// </summary>
internal static class WorldMapExportPreviewRenderer
{
    private static readonly Color FrameColor = Color.FromArgb(230, 255, 191, 26);
    private static readonly Color SeamColor = Color.FromArgb(160, 255, 191, 26);

    /// <summary>The frame's width on screen, in pixels at any zoom.</summary>
    private const float FrameScreenWidth = 2f;

    /// <summary>A tile seam's width on screen, in pixels at any zoom.</summary>
    private const float SeamScreenWidth = 1f;

    /// <summary>Draws the plan's frame and, for a tiled export, the seams between its tiles.</summary>
    /// <param name="ds">The map canvas's drawing session.</param>
    /// <param name="plan">The plan Export… would run now.</param>
    /// <param name="zoom">The map's zoom (screen pixels per world unit).</param>
    /// <param name="panOffset">The map's pan offset.</param>
    public static void DrawPlan(CanvasDrawingSession ds, WorldMapExportPlan plan, float zoom, Vector2 panOffset)
    {
        ds.Transform = WorldMapViewportHelper.GetViewTransform(zoom, panOffset);
        var grid = plan.Grid;
        var bounds = WorldMapExportPlan.GetWorldBoundsChecked(
            grid.MinGridX, grid.MaxGridX, grid.MinGridY, grid.MaxGridY, plan.CellWorldSize);
        var seamWidth = SeamScreenWidth / zoom;
        for (var column = 1; column < plan.Columns; column++)
        {
            var x = (float)((grid.MinGridX + ((double)column * plan.CellsPerTile)) * plan.CellWorldSize);
            ds.DrawLine(x, -bounds.MaxY, x, -bounds.MinY, SeamColor, seamWidth);
        }

        for (var row = 1; row < plan.Rows; row++)
        {
            var y = -(float)((grid.MinGridY + ((double)row * plan.CellsPerTile)) * plan.CellWorldSize);
            ds.DrawLine(bounds.MinX, y, bounds.MaxX, y, SeamColor, seamWidth);
        }

        ds.DrawRectangle(bounds.MinX, -bounds.MaxY, bounds.MaxX - bounds.MinX, bounds.MaxY - bounds.MinY,
            FrameColor, FrameScreenWidth / zoom);
    }

    /// <summary>Draws the frame of one cell's grid square.</summary>
    /// <param name="ds">The map canvas's drawing session.</param>
    /// <param name="gridX">The cell's grid X.</param>
    /// <param name="gridY">The cell's grid Y.</param>
    /// <param name="cellWorldSize">World units per cell edge.</param>
    /// <param name="zoom">The map's zoom (screen pixels per world unit).</param>
    /// <param name="panOffset">The map's pan offset.</param>
    public static void DrawCell(CanvasDrawingSession ds, int gridX, int gridY, float cellWorldSize, float zoom,
        Vector2 panOffset)
    {
        ds.Transform = WorldMapViewportHelper.GetViewTransform(zoom, panOffset);
        ds.DrawRectangle(gridX * cellWorldSize, -((gridY + 1f) * cellWorldSize), cellWorldSize, cellWorldSize,
            FrameColor, FrameScreenWidth / zoom);
    }
}
