using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Terrain;

namespace BethesdaMultitool.Core.WorldData;

/// <summary>
///     Pure viewport math for the 2D world map: centre-preserving resize, the zoom step and its limits, and the
///     canvas-world bounds of the cells that actually carry data. Lives in the shared (non-GUI) compile set so it can
///     be unit tested on the net10.0 TFM, like <see cref="WorldMapBoundsMath" />.
/// </summary>
internal static class WorldMapViewportMath
{
    /// <summary>The smallest zoom (screen pixels per world unit) a zoom step reaches.</summary>
    internal const float MinZoom = 0.001f;

    /// <summary>The largest zoom (screen pixels per world unit) a zoom step reaches.</summary>
    internal const float MaxZoom = 50f;

    /// <summary>One mouse-wheel notch, or one press of the toolbar's Zoom in, multiplies the zoom by this.</summary>
    internal const float ZoomStepFactor = 1.15f;

    /// <summary>
    ///     Uses the measured canvas, including canvases smaller than the initial-layout fallback.
    ///     Focus is applied before a collapsed map becomes visible, so retain its last complete size.
    /// </summary>
    internal static Vector2 ResolveCanvasSize(float width, float height, Vector2 lastSize)
    {
        var measured = new Vector2(width, height);
        if (IsUsableCanvasSize(measured)) return measured;
        return IsUsableCanvasSize(lastSize) ? lastSize : new Vector2(800f, 600f);
    }

    internal static bool IsUsableCanvasSize(Vector2 size) =>
        float.IsFinite(size.X) && float.IsFinite(size.Y) && size.X >= 1f && size.Y >= 1f;

    internal static Vector2 GetCenterWorld(Vector2 canvasSize, float zoom, Vector2 panOffset) =>
        (canvasSize * 0.5f - panOffset) / zoom;

    internal static Vector2 CenterOnWorld(Vector2 canvasSize, float zoom, Vector2 worldPoint) =>
        canvasSize * 0.5f - worldPoint * zoom;

    /// <summary>
    ///     The zoom after one step: multiplied by <see cref="ZoomStepFactor" /> (in) or by its reciprocal (out), then
    ///     clamped to <see cref="MinZoom" /> and <see cref="MaxZoom" />. The mouse wheel and the toolbar's Zoom in and
    ///     Zoom out buttons all step through here, so they cannot drift apart.
    /// </summary>
    internal static float StepZoom(float zoom, bool zoomIn) =>
        Math.Clamp(zoom * (zoomIn ? ZoomStepFactor : 1f / ZoomStepFactor), MinZoom, MaxZoom);

    /// <summary>Whether a step in still changes the zoom (it is below <see cref="MaxZoom" />).</summary>
    internal static bool CanZoomIn(float zoom) => zoom < MaxZoom;

    /// <summary>Whether a step out still changes the zoom (it is above <see cref="MinZoom" />).</summary>
    internal static bool CanZoomOut(float zoom) => zoom > MinZoom;

    /// <summary>
    ///     The pan offset that keeps the world point under <paramref name="anchorScreen" /> where it is when the zoom
    ///     changes from <paramref name="oldZoom" /> to <paramref name="newZoom" /> (screen = world × zoom + pan). The
    ///     wheel anchors at the pointer; the toolbar's buttons, which have no pointer, at the canvas center. A
    ///     degenerate zoom (an old zoom not above zero, or either not finite) returns the offset unchanged.
    /// </summary>
    internal static Vector2 PanForZoomAbout(Vector2 anchorScreen, Vector2 panOffset, float oldZoom, float newZoom)
    {
        if (!float.IsFinite(oldZoom) || oldZoom <= 0f || !float.IsFinite(newZoom)) return panOffset;
        var anchorWorld = (anchorScreen - panOffset) / oldZoom;
        return anchorScreen - anchorWorld * newZoom;
    }

    /// <summary>
    ///     Structural terrain test — cheap (no LAND decode), unlike
    ///     <c>DecodedTerrainCell.HasTerrain</c>, which the heightmap builder uses per cell. Both answer
    ///     the same question; this one is the form a whole-worldspace bounds pass can afford. A cell whose four
    ///     LAND quadrants the engine hides (<c>CellRecord.HiddenLandQuadrants</c>) draws no terrain, so it has
    ///     none here, though it holds the heights the engine loads. The engine's flat default plane
    ///     (<c>LandHeightmap.IsEngineDefault</c>) is drawn terrain and counts.
    /// </summary>
    internal static bool HasTerrainData(CellRecord cell)
    {
        return !LandQuadrants.AllHidden(cell.HiddenLandQuadrants) &&
               (cell.Heightmap is not null ||
                cell.LandVisualData?.HasAny == true ||
                cell.RuntimeTerrainMesh is not null);
    }

    /// <summary>
    ///     A cell carries authored data when it has authored terrain or at least one placed reference. A WRLD's
    ///     declared extents are NOT data: WastelandNV's cell list reaches well past its authored region,
    ///     so framing on every grid cell centres the view off the playable area.
    /// </summary>
    internal static bool HasAuthoredData(CellRecord cell)
    {
        return HasAuthoredTerrain(cell) || cell.PlacedObjects.Count > 0;
    }

    /// <summary>
    ///     <see cref="HasTerrainData" /> without the engine's flat default plane: record heights, LAND visual data or a
    ///     runtime mesh. Framing follows authored content, and the plane is the engine's, not the author's: a world
    ///     framed on its planes would stretch toward a lone LAND-less CELL far from everything else (the WastelandNV
    ///     stray at (-7, 271) holds none, but a plane rule without the island bound would give it one).
    /// </summary>
    internal static bool HasAuthoredTerrain(CellRecord cell)
    {
        return !LandQuadrants.AllHidden(cell.HiddenLandQuadrants) &&
               (cell.Heightmap is { IsEngineDefault: false } ||
                cell.LandVisualData?.HasAny == true ||
                cell.RuntimeTerrainMesh is not null);
    }

    /// <summary>
    ///     Canvas-world bounds of the cells that carry authored data, falling back to every grid-bearing
    ///     cell when none qualify (a worldspace loaded without terrain or references must still be
    ///     framable). Null when no cell has grid coordinates at all.
    /// </summary>
    internal static CanvasBounds? TryGetOccupiedCellBounds(IReadOnlyList<CellRecord> cells)
    {
        var cellWorldSize = ResolveCellWorldSize(cells);
        return Accumulate(cells, cellWorldSize, true)
               ?? Accumulate(cells, cellWorldSize, false);
    }

    /// <summary>
    ///     Re-derives the pan offset after a canvas resize so the world point that was centred stays
    ///     centred. Pan is a SCREEN-space translation (screen = world × zoom + pan), so leaving it alone
    ///     across a resize pins the top-left corner and drifts the centre by half the size delta — the
    ///     maximize case. Degenerate zoom or either size below one pixel returns the offset unchanged
    ///     (nothing meaningful was centred to preserve).
    /// </summary>
    internal static Vector2 PreserveCenterOnResize(
        Vector2 panOffset, float zoom,
        float oldWidth, float oldHeight, float newWidth, float newHeight)
    {
        if (!float.IsFinite(zoom) || zoom <= 0f) return panOffset;
        if (oldWidth < 1f || oldHeight < 1f || newWidth < 1f || newHeight < 1f) return panOffset;

        var centerWorld = new Vector2(
            (oldWidth * 0.5f - panOffset.X) / zoom,
            (oldHeight * 0.5f - panOffset.Y) / zoom);

        return new Vector2(
            newWidth * 0.5f - centerWorld.X * zoom,
            newHeight * 0.5f - centerWorld.Y * zoom);
    }

    /// <summary>
    ///     Cell edge in world units, taken from the first grid-bearing cell (8192 Morrowind, 4096
    ///     Fallout-family). Interiors carry CellWorldSize == 0, hence the Fallout default.
    /// </summary>
    private static float ResolveCellWorldSize(IReadOnlyList<CellRecord> cells)
    {
        foreach (var cell in cells)
        {
            if (cell.GridX is null || cell.GridY is null) continue;
            return cell.CellWorldSize > 0 ? cell.CellWorldSize : WorldGridConstants.CellSize;
        }

        return WorldGridConstants.CellSize;
    }

    private static CanvasBounds? Accumulate(
        IReadOnlyList<CellRecord> cells, float cellWorldSize, bool requireAuthoredData)
    {
        var found = false;
        int minGridX = 0, maxGridX = 0, minGridY = 0, maxGridY = 0;

        foreach (var cell in cells)
        {
            if (cell.GridX is not int gridX || cell.GridY is not int gridY) continue;
            if (requireAuthoredData && !HasAuthoredData(cell)) continue;

            if (!found)
            {
                minGridX = maxGridX = gridX;
                minGridY = maxGridY = gridY;
                found = true;
                continue;
            }

            if (gridX < minGridX) minGridX = gridX;
            if (gridX > maxGridX) maxGridX = gridX;
            if (gridY < minGridY) minGridY = gridY;
            if (gridY > maxGridY) maxGridY = gridY;
        }

        if (!found) return null;

        return new CanvasBounds(
            minGridX * cellWorldSize,
            -(maxGridY + 1) * cellWorldSize,
            (maxGridX + 1) * cellWorldSize,
            -minGridY * cellWorldSize);
    }

    /// <summary>
    ///     A canvas-world rectangle. X grows east; Y is the NEGATED grid Y (north is min-Y), matching
    ///     <c>WorldMapViewportHelper.GetViewTransform</c> and the cell rects drawn in the overview.
    /// </summary>
    internal readonly record struct CanvasBounds(float MinX, float MinY, float MaxX, float MaxY)
    {
        internal Vector2 Center => new((MinX + MaxX) * 0.5f, (MinY + MaxY) * 0.5f);

        /// <summary>Clamps a canvas-world point into this rectangle (component-wise).</summary>
        internal Vector2 Clamp(Vector2 canvasPoint)
        {
            return new Vector2(
                Math.Clamp(canvasPoint.X, MinX, MaxX),
                Math.Clamp(canvasPoint.Y, MinY, MaxY));
        }
    }
}
