using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Windows.Foundation;
using Windows.UI;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Core.WorldData.Water;

namespace BethesdaMultitool;

/// <summary>
///     Renders cell detail mode (single cell view) and builds per-cell heightmap bitmaps.
/// </summary>
internal static class WorldMapCellDetailRenderer
{
    private const int HmGridSize = 33;

    /// <summary>A hidden LAND quadrant's pixels in a cell bitmap: transparent, no terrain drawn.</summary>
    private static readonly byte[] HiddenAsTransparent = [0, 0, 0, 0];

    internal static void DrawCellDetail(
        CanvasDrawingSession ds,
        CellRecord selectedCell,
        WorldViewData data,
        CanvasBitmap? cellHeightmapBitmap,
        float zoom, Vector2 panOffset,
        float canvasWidth, float canvasHeight,
        HashSet<PlacedObjectCategory> hiddenCategories,
        bool hideDisabledActors,
        PlacedReference? selectedObject,
        PlacedReference? hoveredObject,
        bool showRenderedObjects = false,
        CanvasBitmap? renderedObjectsOverlay = null,
        float overlayWorldMinX = 0f, float overlayWorldMaxX = 0f,
        float overlayWorldMinY = 0f, float overlayWorldMaxY = 0f,
        CanvasBitmap? cellWaterBitmap = null,
        bool showWater = true,
        WorldMapBakedImages? bakedImages = null,
        bool opaqueWater = false)
    {
        ds.Transform = WorldMapViewportHelper.GetViewTransform(zoom, panOffset);

        var baked = bakedImages?.DrawCell(ds, selectedCell) == true;
        var overlayActive = showRenderedObjects && renderedObjectsOverlay is not null;
        var cellWorldSize = data.CellWorldSize;

        // 1. Cell heightmap background
        if (!baked && cellHeightmapBitmap != null && selectedCell.GridX.HasValue && selectedCell.GridY.HasValue)
        {
            var cellX = selectedCell.GridX.Value;
            var cellY = selectedCell.GridY.Value;
            var originX = cellX * cellWorldSize;
            var originY = -(cellY + 1) * cellWorldSize;

            ds.DrawImage(cellHeightmapBitmap,
                new Rect(originX, originY, cellWorldSize, cellWorldSize));
        }

        // 2. Cell boundary
        if (selectedCell.GridX.HasValue && selectedCell.GridY.HasValue)
        {
            var cellX = selectedCell.GridX.Value;
            var cellY = selectedCell.GridY.Value;
            var originX = cellX * cellWorldSize;
            var originY = -(cellY + 1) * cellWorldSize;
            ds.DrawRectangle(new Rect(originX, originY, cellWorldSize, cellWorldSize),
                Color.FromArgb(80, 255, 255, 255), 2f / zoom);
        }

        // 2a. Water layer (flat) — over the water-free cell bitmap; suppressed when the overlay is active
        //     (it supplies height-correct water). Drawn as its tile holds it: the game's own opacity and colour at
        //     each pixel's depth (MapWaterLook), with no extra factor. Same gate as overview step 2b: an opaque layer
        //     (the Heightmap) stays under the overlay's water.
        if (!baked && showWater && (!overlayActive || opaqueWater) && cellWaterBitmap != null
            && selectedCell.GridX.HasValue && selectedCell.GridY.HasValue)
        {
            var wOriginX = selectedCell.GridX.Value * cellWorldSize;
            var wOriginY = -(selectedCell.GridY.Value + 1) * cellWorldSize;
            var src = cellWaterBitmap.SizeInPixels;
            ds.DrawImage(cellWaterBitmap,
                new Rect(wOriginX, wOriginY, cellWorldSize, cellWorldSize),
                new Rect(0, 0, src.Width, src.Height));
        }

        // 2b. Rendered-models overlay (exterior cells only — the caller passes null for interiors).
        if (overlayActive)
        {
            WorldMapOverviewRenderer.DrawRenderedObjectsOverlay(ds, renderedObjectsOverlay!,
                overlayWorldMinX, overlayWorldMaxX, overlayWorldMinY, overlayWorldMaxY);
        }

        // 3. Placed objects — skipped when the rendered-models overlay replaces them.
        var (tlWorld, brWorld) = WorldMapViewportHelper.GetVisibleWorldBounds(
            canvasWidth, canvasHeight, zoom, panOffset);
        if (!overlayActive)
        {
            foreach (var obj in selectedCell.PlacedObjects)
            {
                if (hiddenCategories.Contains(WorldMapOverviewRenderer.GetObjectCategory(obj, data)))
                {
                    continue;
                }

                if (hideDisabledActors && obj.IsInitiallyDisabled)
                {
                    continue;
                }

                if (!WorldMapViewportHelper.IsPointInView(obj.X, -obj.Y, tlWorld, brWorld,
                        WorldMapViewportHelper.GetObjectViewMargin(obj, data)))
                {
                    continue;
                }

                WorldMapOverviewRenderer.DrawPlacedObjectBox(ds, obj, data, zoom);
            }
        }

        // 4. Selected object highlight
        if (selectedObject != null)
        {
            WorldMapOverviewRenderer.DrawSelectedObjectHighlight(ds, selectedObject, data, zoom);
            WorldMapOverviewRenderer.DrawSpawnOverlay(ds, selectedObject, data, zoom);
        }

        // 5. Hovered object highlight
        if (hoveredObject != null)
        {
            WorldMapOverviewRenderer.DrawPlacedObjectHighlight(ds, hoveredObject, data, zoom);
        }
    }

    internal static CanvasBitmap? BuildCellHeightmapBitmap(
        CanvasControl canvas, CellRecord cell,
        float? currentDefaultWaterHeight,
        HeightmapColorScheme colorScheme, bool showWater,
        WorldMapLayer layer = WorldMapLayer.Heightmap,
        WorldViewData? data = null,
        WorldRenderCache? cache = null,
        TerrainShadingOptions terrainShading = default,
        System.Numerics.Vector3? hillshadeLightDir = null,
        float hillshadeZScale = WorldMapHillshadeRenderer.DefaultZScale,
        IReadOnlyDictionary<(int gx, int gy), CellRecord>? textureNeighbours = null)
    {
        // A hidden LAND quadrant (CellRecord.HiddenLandQuadrants) draws no terrain here either.
        if (LandQuadrants.AllHidden(cell.HiddenLandQuadrants))
        {
            return null;
        }

        if (layer != WorldMapLayer.Heightmap)
        {
            var layerPixels = layer switch
            {
                WorldMapLayer.VertexColors =>
                    WorldMapLayerRenderer.RenderVertexColorsForCell(cell, currentDefaultWaterHeight, showWater, cache),
                WorldMapLayer.TerrainRegions =>
                    WorldMapLayerRenderer.RenderTerrainRegionsForCell(cell, currentDefaultWaterHeight, showWater,
                        cache),
                WorldMapLayer.TerrainTextures =>
                    WorldMapLayerRenderer.RenderTerrainTexturesForCell(cell,
                        data is null ? null : LandscapeTexturePalette.GetOrCreate(data),
                        currentDefaultWaterHeight, showWater, cache,
                        WorldMapLayerRenderer.MaxTexturePixelsPerCell, terrainShading, textureNeighbours),
                WorldMapLayer.Slope =>
                    WorldMapLayerRenderer.RenderSlopeForCell(cell, currentDefaultWaterHeight, showWater, cache,
                        cellByGrid: null, lightDir: hillshadeLightDir, zScale: hillshadeZScale),
                _ => null
            };
            if (layerPixels == null) return null;
            // The analysis layers keep the heightmap path's 200 alpha. The Terrain textures ground is drawn opaque, as
            // every game draws its ground: the cell border is drawn after the bitmap, so it stays visible on top.
            if (layer != WorldMapLayer.TerrainTextures)
            {
                for (var i = 3; i < layerPixels.Length; i += 4)
                {
                    layerPixels[i] = 200;
                }
            }

            var dim = (int)Math.Sqrt(layerPixels.Length / 4d);
            LandQuadrants.FillHiddenPixels(layerPixels, dim, 0, 0, dim, cell.HiddenLandQuadrants,
                HiddenAsTransparent);
            return CanvasBitmap.CreateFromBytes(
                canvas, layerPixels, dim, dim,
                Windows.Graphics.DirectX.DirectXPixelFormat.R8G8B8A8UIntNormalized);
        }

        var terrain = cache?.GetTerrain(cell) ?? DecodedTerrainCell.Decode(cell);
        if (!terrain.HasTerrain)
        {
            return null;
        }

        var minH = float.MaxValue;
        var maxH = float.MinValue;
        for (var y = 0; y < HmGridSize; y++)
        {
            for (var x = 0; x < HmGridSize; x++)
            {
                if (LandQuadrants.IsVertexHidden(cell.HiddenLandQuadrants, x, y, HmGridSize)) continue;
                var h = terrain.HeightAt(x, y);
                if (h < minH) minH = h;
                if (h > maxH) maxH = h;
            }
        }

        var range = maxH - minH;
        if (range < 0.001f)
        {
            range = 1f;
        }

        // Finite XCLW wins; sentinel/unset values use the selected world component.
        var waterH = cache is not null ? cache.GetWaterHeight(cell, currentDefaultWaterHeight)
            : WorldRenderCache.ResolveEffectiveWaterHeight(cell, currentDefaultWaterHeight);

        var grayscale = new byte[HmGridSize * HmGridSize];
        var waterMask = new byte[HmGridSize * HmGridSize];

        for (var py = 0; py < HmGridSize; py++)
        {
            for (var px = 0; px < HmGridSize; px++)
            {
                var height = terrain.HeightAt(px, HmGridSize - 1 - py);
                var normalized = (height - minH) / range;
                var idx = py * HmGridSize + px;
                grayscale[idx] = (byte)(Math.Clamp(normalized, 0f, 1f) * 255);
            }
        }

        if (terrain.GetLowResWaterMask(waterH) is { } cachedWaterMask)
        {
            Array.Copy(cachedWaterMask, waterMask, waterMask.Length);
        }

        var pixels = HeightmapRenderer.ApplyTintAndWater(grayscale, waterMask, HmGridSize, HmGridSize,
            colorScheme, showWater, alpha: 200);
        LandQuadrants.FillHiddenPixels(pixels, HmGridSize, 0, 0, HmGridSize, cell.HiddenLandQuadrants,
            HiddenAsTransparent);

        return CanvasBitmap.CreateFromBytes(
            canvas, pixels, HmGridSize, HmGridSize,
            Windows.Graphics.DirectX.DirectXPixelFormat.R8G8B8A8UIntNormalized);
    }

    /// <summary>
    ///     Builds the single-cell standalone water bitmap (premult RGBA, transparent where dry) that
    ///     <see cref="BuildCellHeightmapBitmap" /> (rendered water-free) is paired with. Reuses the same
    ///     <see cref="WorldMapLayerRenderer.BuildCellWaterTile" /> as the overview per-cell path (the game's water at
    ///     the map's light, <paramref name="water" />), at the cell's render resolution so it aligns with the cell
    ///     bitmap. Returns null for a dry cell or water the map does not draw.
    /// </summary>
    internal static CanvasBitmap? BuildCellWaterBitmap(
        CanvasControl canvas, CellRecord cell, float? currentDefaultWaterHeight,
        WorldMapLayer layer = WorldMapLayer.Heightmap, WorldRenderCache? cache = null, MapWaterLook? water = null)
    {
        var ppc = layer == WorldMapLayer.TerrainTextures
            ? WorldMapLayerRenderer.MaxTexturePixelsPerCell
            : HmGridSize;
        var tile = WorldMapLayerRenderer.BuildCellWaterTile(cell, currentDefaultWaterHeight, ppc, cache, water);
        if (tile is null) return null;
        return CanvasBitmap.CreateFromBytes(
            canvas, tile, ppc, ppc,
            Windows.Graphics.DirectX.DirectXPixelFormat.R8G8B8A8UIntNormalized);
    }
}
