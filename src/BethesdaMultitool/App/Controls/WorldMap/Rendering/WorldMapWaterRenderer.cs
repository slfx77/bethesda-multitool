using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Core.WorldData.Water;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;
using Windows.UI;

namespace BethesdaMultitool;

/// <summary>
///     The 2D map's water, in two kinds kept apart.
///     <list type="bullet">
///         <item>
///             The game-look water (the Terrain textures tiles and aggregate, the world water layer drawn over every
///             layer, the cell detail and exports): <see cref="MapWaterLook" />, each game's own water seen straight
///             down over the drawn ground at its real depth, lit by the map's light, written as premultiplied tiles
///             the map draws source-over. No shoreline band, no fixed coverage, no blur, no stand-in colour; Fallout
///             4, Fallout 76 and Starfield draw none and the map says why (<see cref="DrawNotDrawnNote" />).
///         </item>
///         <item>
///             The analysis tint of the Heightmap, Vertex colors, Regions and Slope layers when they bake water (the
///             CLI world preview draws the same): the 33-vertex mask of
///             <see cref="DecodedTerrainCell.GetLowResWaterMask" /> in <see cref="HeightmapRenderer.WaterR" />'s
///             colour. An analysis tint, not the game's water.
///         </item>
///     </list>
/// </summary>
internal static class WorldMapWaterRenderer
{
    private const int AnalysisGridSize = HeightmapRenderer.HmGridSize;

    internal static float? ResolveWaterHeight(CellRecord cell, float? defaultWaterHeight)
        => WorldRenderCache.ResolveEffectiveWaterHeight(cell, defaultWaterHeight);

    /// <summary>
    ///     One cell's game-look water tile (<paramref name="pixelsPerCell" /> square, premultiplied RGBA, transparent
    ///     where dry), or null where it draws none: no cache or look, a dry cell, or water the map does not draw.
    /// </summary>
    internal static byte[]? BuildCellTile(CellRecord cell, float? defaultWaterHeight, int pixelsPerCell,
        WorldRenderCache? cache, MapWaterLook? water)
    {
        return cache is null || water is null
            ? null
            : water.BuildCellTile(cell, cache, defaultWaterHeight, pixelsPerCell);
    }

    /// <summary>
    ///     Bakes the game-look water into a cell's ground (exports): the water tile composited source-over the
    ///     premultiplied ground, as the live map draws it.
    /// </summary>
    internal static void ApplyCellWater(byte[] rgba, CellRecord cell, float? defaultWaterHeight, bool showWater,
        int pixelsPerCell, WorldRenderCache? cache, MapWaterLook? water)
    {
        if (!showWater || BuildCellTile(cell, defaultWaterHeight, pixelsPerCell, cache, water) is not { } tile)
        {
            return;
        }

        MapWaterLook.CompositeOver(tile, rgba);
    }

    /// <summary>
    ///     The grids of the rectangle <paramref name="minGx" />..<paramref name="maxGx" /> by
    ///     <paramref name="minGy" />..<paramref name="maxGy" /> that hold none of <paramref name="cells" />, where
    ///     Morrowind's sea continues (it reads no CELL record, map-3.md section 5): each gets an open-sea tile. Empty
    ///     unless <paramref name="water" /> draws Morrowind's sea; at most <paramref name="maxGrids" />, nearest the
    ///     rectangle's centre first.
    /// </summary>
    internal static List<(int Gx, int Gy)> OpenSeaGrids(MapWaterLook? water, int minGx, int maxGx, int minGy,
        int maxGy, IEnumerable<CellRecord> cells, int maxGrids)
    {
        var grids = new List<(int Gx, int Gy)>();
        if (water?.MorrowindSea is null || water.NotDrawnReason is not null || maxGx < minGx || maxGy < minGy ||
            maxGrids <= 0)
        {
            return grids;
        }

        var held = new HashSet<(int, int)>();
        foreach (var cell in cells)
        {
            if (!cell.IsInterior && cell.GridX is { } gx && cell.GridY is { } gy)
            {
                held.Add((gx, gy));
            }
        }

        for (var gy = minGy; gy <= maxGy; gy++)
        {
            for (var gx = minGx; gx <= maxGx; gx++)
            {
                if (!held.Contains((gx, gy)))
                {
                    grids.Add((gx, gy));
                }
            }
        }

        var centerX = (minGx + maxGx) * 0.5f;
        var centerY = (minGy + maxGy) * 0.5f;
        grids.Sort((a, b) => Distance(a).CompareTo(Distance(b)));
        if (grids.Count > maxGrids)
        {
            grids.RemoveRange(maxGrids, grids.Count - maxGrids);
        }

        return grids;

        float Distance((int Gx, int Gy) grid)
        {
            var dx = grid.Gx - centerX;
            var dy = grid.Gy - centerY;
            return dx * dx + dy * dy;
        }
    }

    /// <summary>
    ///     States, in screen space at the canvas's lower left, why no water is drawn where the water would be (owner
    ///     decision 3: Fallout 4, Fallout 76 and Starfield until their water is read; or the Morrowind sea's missing
    ///     input). Resets the session's transform.
    /// </summary>
    internal static void DrawNotDrawnNote(CanvasDrawingSession ds, string reason, float canvasWidth,
        float canvasHeight)
    {
        ds.Transform = Matrix3x2.Identity;
        using var format = new CanvasTextFormat { FontSize = 12f, FontFamily = "Segoe UI" };
        using var layout = new Microsoft.Graphics.Canvas.Text.CanvasTextLayout(ds, reason, format,
            Math.Max(1f, canvasWidth - 24f), 40f);
        var bounds = layout.LayoutBounds;
        var top = Math.Max(0f, canvasHeight - (float)bounds.Height - 16f);
        ds.FillRectangle(8f, top - 4f, (float)bounds.Width + 8f, (float)bounds.Height + 8f,
            Color.FromArgb(200, 0, 0, 0));
        ds.DrawTextLayout(layout, 12f, top, Color.FromArgb(255, 230, 230, 230));
    }

    /// <summary>
    ///     Bakes the analysis water tint into a 33 px analysis cell
    ///     (<see cref="DecodedTerrainCell.GetLowResWaterMask" /> in <see cref="HeightmapRenderer.WaterR" />'s colour at
    ///     mask / 255): an analysis tint, not the game's water.
    /// </summary>
    internal static void ApplyAnalysisWaterTint(byte[] rgba, CellRecord cell, float? defaultWaterHeight,
        bool showWater, WorldRenderCache? cache)
    {
        if (!showWater)
        {
            return;
        }

        var terrain = cache?.GetTerrain(cell) ?? DecodedTerrainCell.Decode(cell);
        var waterHeight = cache is not null
            ? cache.GetWaterHeight(cell, defaultWaterHeight)
            : ResolveWaterHeight(cell, defaultWaterHeight);
        if (terrain.GetLowResWaterMask(waterHeight) is { } mask)
        {
            OverlayAnalysisWaterTint(rgba, mask, AnalysisGridSize, AnalysisGridSize);
        }
    }

    /// <summary>
    ///     The analysis water tint over an analysis layer's pixels: <see cref="HeightmapRenderer.WaterR" />'s colour
    ///     blended by the analysis mask / 255. Not the game's water.
    /// </summary>
    internal static void OverlayAnalysisWaterTint(byte[] rgba, byte[] waterMask, int width, int height)
    {
        var pixelCount = width * height;
        for (var i = 0; i < pixelCount; i++)
        {
            if (waterMask[i] == 0)
            {
                continue;
            }

            var factor = waterMask[i] / 255f;
            var dst = i * 4;
            rgba[dst] = (byte)(rgba[dst] + (HeightmapRenderer.WaterR - rgba[dst]) * factor);
            rgba[dst + 1] = (byte)(rgba[dst + 1] + (HeightmapRenderer.WaterG - rgba[dst + 1]) * factor);
            rgba[dst + 2] = (byte)(rgba[dst + 2] + (HeightmapRenderer.WaterB - rgba[dst + 2]) * factor);
        }
    }
}
