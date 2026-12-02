namespace BethesdaMultitool.Core.WorldData;

/// <summary>How a 2D map export spends its pixels: the scale it renders at and how many cells each tile spans.</summary>
/// <param name="PixelsPerCell">Pixels per cell edge after the source-detail and single-image caps.</param>
/// <param name="CellsPerTile">Cells per tile edge; the whole grid's long edge for a single image.</param>
/// <param name="SingleImageCapped">A single image was scaled down to fit the maximum tile dimension.</param>
internal readonly record struct WorldMapExportTiling(int PixelsPerCell, int CellsPerTile, bool SingleImageCapped);

/// <summary>
///     The one planner of the 2D map export (owner design of December 2, 2026, target 4): the panel's output-size
///     readout, the live preview's frame and tile seams, and the run itself all take their
///     <see cref="WorldMapExportPlan" /> from here, so what the preview shows is what Export… writes. The requested
///     long edge sets the pixels per cell, never above the layer's real source detail; a tiled export splits into
///     tiles within the GPU texture limit, and a single image is scaled down until it fits one.
/// </summary>
internal static class WorldMapExportPlanner
{
    /// <summary>Resolves the scale and tiling a request produces.</summary>
    /// <param name="maxGridDimension">The grid's longer side in cells (a degenerate grid counts as one cell).</param>
    /// <param name="requestedLongEdgePx">The long edge the panel asks for, in pixels.</param>
    /// <param name="maxSourcePxPerCell">The layer's real source detail: no export upscales past it.</param>
    /// <param name="tiled">Whether the export may split into several PNGs and a manifest.</param>
    /// <param name="maxTileDimension">The largest PNG edge the renderer can produce.</param>
    /// <returns>The scale and tiling of the export.</returns>
    public static WorldMapExportTiling Resolve(
        int maxGridDimension,
        int requestedLongEdgePx,
        int maxSourcePxPerCell,
        bool tiled,
        int maxTileDimension)
    {
        var maxCells = Math.Max(1, maxGridDimension);
        var maxTile = Math.Max(1, maxTileDimension);
        var pixelsPerCell = Math.Clamp(requestedLongEdgePx / maxCells, 1, Math.Max(1, maxSourcePxPerCell));
        if (tiled)
        {
            return new WorldMapExportTiling(pixelsPerCell, Math.Max(1, maxTile / pixelsPerCell), false);
        }

        var fitting = Math.Max(1, maxTile / maxCells);
        return new WorldMapExportTiling(Math.Min(pixelsPerCell, fitting), maxCells, pixelsPerCell > fitting);
    }

    /// <summary>Plans the export of <paramref name="grid" /> for a request, as <see cref="Resolve" /> then the checked plan.</summary>
    /// <param name="grid">The exported cell rectangle.</param>
    /// <param name="requestedLongEdgePx">The long edge the panel asks for, in pixels.</param>
    /// <param name="maxSourcePxPerCell">The layer's real source detail.</param>
    /// <param name="tiled">Whether the export may split into several PNGs and a manifest.</param>
    /// <param name="maxTileDimension">The largest PNG edge the renderer can produce.</param>
    /// <param name="cellWorldSize">World units per cell edge.</param>
    /// <param name="plan">The plan when the method returns true.</param>
    /// <param name="tiling">The resolved scale and tiling, also when the plan is refused.</param>
    /// <param name="error">Why the plan was refused, or empty.</param>
    /// <returns>Whether the export can be rendered as planned.</returns>
    public static bool TryPlan(
        WorldMapExportGridBounds grid,
        int requestedLongEdgePx,
        int maxSourcePxPerCell,
        bool tiled,
        int maxTileDimension,
        float cellWorldSize,
        out WorldMapExportPlan? plan,
        out WorldMapExportTiling tiling,
        out string error)
    {
        tiling = Resolve(grid.MaxGridDimension, requestedLongEdgePx, maxSourcePxPerCell, tiled, maxTileDimension);
        return WorldMapExportPlan.TryCreate(
            grid, tiling.PixelsPerCell, tiling.CellsPerTile, maxTileDimension, cellWorldSize, out plan, out error);
    }
}
