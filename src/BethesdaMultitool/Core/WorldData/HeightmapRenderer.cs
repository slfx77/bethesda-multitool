using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool;

/// <summary>
///     Pure computation methods for heightmap rendering, extracted from WorldMapControl.
///     These are stateless and can be called from background threads or non-GUI contexts.
/// </summary>
internal static class HeightmapRenderer
{
    /// <summary>LAND heightmap grid dimension (33x33 vertices per cell).</summary>
    internal const int HmGridSize = 33;

    // Live overview layers switch to coarse tiles beyond this single-bitmap dimension.
    private const int MaxOverviewDimension = 8192;

    internal static bool RequiresTiledOverview(List<CellRecord> cells)
    {
        var minX = int.MaxValue;
        var maxX = int.MinValue;
        var minY = int.MaxValue;
        var maxY = int.MinValue;
        foreach (var cell in cells)
        {
            if (cell.GridX is not int x || cell.GridY is not int y)
            {
                continue;
            }

            minX = Math.Min(minX, x);
            maxX = Math.Max(maxX, x);
            minY = Math.Min(minY, y);
            maxY = Math.Max(maxY, y);
            if (((long)maxX - minX + 1) * HmGridSize > MaxOverviewDimension ||
                ((long)maxY - minY + 1) * HmGridSize > MaxOverviewDimension)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Creates the default world's cache without decoding terrain while the scene opens.</summary>
    internal static Lazy<(byte[] Grayscale, byte[] WaterMask, int Width, int Height, int MinCellX, int MaxCellY)?>?
        CreateOverviewCache(List<CellRecord>? cells, float? defaultWaterHeight, WorldWaterCatalog waterCatalog)
    {
        if (cells is not { Count: > 0 } || RequiresTiledOverview(cells))
        {
            return null;
        }

        return new(() => ComputeHeightmapData(cells, defaultWaterHeight, waterCatalog: waterCatalog));
    }

    internal static (byte[] Grayscale, byte[] WaterMask, int Width, int Height, int MinCellX, int MaxCellY)?
        GetLayerHeightmap(WorldViewData? world, WorldspaceRecord? selectedWorldspace, List<CellRecord> cells,
            float? defaultWaterHeight, WorldRenderCache? cache, bool showWater)
    {
        // Layer builds snapshot the selected world's cell list before running in the background.
        // Water can extend beyond the drawn land, so only its dry overview reuses the raster.
        if (!showWater && world?.DefaultHeightmap is { } defaultMap && world.Worldspaces.Count > 0 &&
            ReferenceEquals(selectedWorldspace, world.Worldspaces[0]))
        {
            return defaultMap.Value;
        }

        return ComputeHeightmapData(cells, defaultWaterHeight, cache, includeHiddenLandWater: showWater);
    }

    /// <summary>
    ///     The analysis water tint's colour (the Heightmap, Vertex colors, Regions and Slope layers and the CLI world
    ///     preview): an analysis tint, not the game's water. No game draws this colour; the map's game-look water is
    ///     <c>MapWaterLook</c>.
    /// </summary>
    internal const byte WaterR = 30, WaterG = 55, WaterB = 120;

    /// <summary>
    ///     Computes grayscale heightmap and water mask from a list of cells. The mask is the analysis water tint's
    ///     (180 below the water, box-blurred), not the game's water.
    ///     Stage 1 of the two-stage pipeline. Can be called from a background thread. A kept cell's hidden quadrants
    ///     show its water at full coverage. With <paramref name="includeHiddenLandWater" /> (a caller that draws the
    ///     water from this mask) a cell the engine hides whole whose water it keeps
    ///     (<see cref="GetHiddenLandWaterCells" />) also widens the image and shows only that water, at full coverage
    ///     over a grayscale of 0; without it (every water-free terrain layer) the extent is the drawn terrain's alone,
    ///     so no layer paints its opaque no-terrain fill where the engine draws no land.
    /// </summary>
    internal static (byte[] Grayscale, byte[] WaterMask, int Width, int Height, int MinCellX, int MaxCellY)?
        ComputeHeightmapData(
            List<CellRecord> cellSource,
            float? defaultWaterHeight = null,
            WorldRenderCache? cache = null,
            WorldWaterCatalog? waterCatalog = null,
            bool includeHiddenLandWater = false,
            CancellationToken cancellationToken = default)
    {
        var cells = GetTerrainCells(cellSource, cache, cancellationToken);
        List<(CellRecord Cell, float WaterHeight)> waterOnly = includeHiddenLandWater
            ? GetHiddenLandWaterCells(cellSource, defaultWaterHeight, cache, waterCatalog, cancellationToken)
            : [];

        if (cells.Count == 0 && waterOnly.Count == 0)
        {
            return null;
        }

        var gridCells = cells.Select(static c => c.Cell).Concat(waterOnly.Select(static w => w.Cell)).ToList();
        var minX = gridCells.Min(static c => c.GridX.GetValueOrDefault());
        var maxX = gridCells.Max(static c => c.GridX.GetValueOrDefault());
        var minY = gridCells.Min(static c => c.GridY.GetValueOrDefault());
        var maxY = gridCells.Max(static c => c.GridY.GetValueOrDefault());
        var pixelWidth = ((long)maxX - minX + 1) * HmGridSize;
        var pixelHeight = ((long)maxY - minY + 1) * HmGridSize;

        // Explicit renders and exports can still request a single raster. Compare by division because
        // the product of two spans derived from signed 32-bit cell coordinates can overflow even a long.
        const long maxHeightmapPixels = 200_000_000L; // ~200 MB per byte buffer
        if (pixelWidth > maxHeightmapPixels / pixelHeight)
        {
            return null;
        }
        var imgW = (int)pixelWidth;
        var imgH = (int)pixelHeight;

        // Compute global height range (terrain cells only: a water-only cell draws no height)
        var globalMin = float.MaxValue;
        var globalMax = float.MinValue;

        foreach (var (_, terrain) in cells)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var y = 0; y < HmGridSize; y++)
            {
                for (var x = 0; x < HmGridSize; x++)
                {
                    // A hidden quadrant draws no terrain (CellRecord.HiddenLandQuadrants).
                    if (LandQuadrants.IsVertexHidden(terrain.HiddenQuadrants, x, y, HmGridSize))
                    {
                        continue;
                    }

                    var h = terrain.HeightAt(x, y);
                    if (h < globalMin)
                    {
                        globalMin = h;
                    }

                    if (h > globalMax)
                    {
                        globalMax = h;
                    }
                }
            }
        }

        var globalRange = globalMax - globalMin;
        if (globalRange < 0.001f)
        {
            globalRange = 1f;
        }

        // Compute grayscale and water mask
        cancellationToken.ThrowIfCancellationRequested();
        var grayscale = new byte[imgW * imgH];
        var waterMask = new byte[imgW * imgH];
        var keepsWaterOverHiddenLand = new bool[cells.Count];

        for (var i = 0; i < cells.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (cell, terrain) = cells[i];
            var imgCellX = cell.GridX.GetValueOrDefault() - minX;
            var imgCellY = maxY - cell.GridY.GetValueOrDefault();

            // Explicit XCLW wins; sentinel/unset values use the selected world route. A catalog applies the engines'
            // has-water rule (EngineCellWater); either way a cell whose land lies wholly at or above its water keeps
            // none over its hidden quadrants.
            var waterH = ResolveWater(cell, defaultWaterHeight, cache, waterCatalog);
            var coversHiddenLand = waterH is { } water && water is > -1e6f and < 1e6f && terrain.MinHeight < water;
            keepsWaterOverHiddenLand[i] = coversHiddenLand;

            for (var py = 0; py < HmGridSize; py++)
            {
                for (var px = 0; px < HmGridSize; px++)
                {
                    var imgX = imgCellX * HmGridSize + px;
                    var imgY = imgCellY * HmGridSize + py;
                    var idx = imgY * imgW + imgX;
                    if (LandQuadrants.IsPixelHidden(terrain.HiddenQuadrants, px, py, HmGridSize))
                    {
                        // No height drawn; the cell's one water surface covers the quadrant when the cell keeps it.
                        if (coversHiddenLand)
                        {
                            waterMask[idx] = DecodedTerrainCell.FullWaterCoverage;
                        }

                        continue;
                    }

                    var height = terrain.HeightAt(px, HmGridSize - 1 - py);
                    var normalized = (height - globalMin) / globalRange;
                    var gray = (byte)(Math.Clamp(normalized, 0f, 1f) * 255);
                    grayscale[idx] = gray;

                    // Solid water: binary below/above
                    if (waterH.HasValue && waterH.Value is > -1e6f and < 1e6f &&
                        height < waterH.Value)
                    {
                        waterMask[idx] = DecodedTerrainCell.FullWaterCoverage;
                    }
                }
            }
        }

        FillWaterOnlyCells(waterMask, imgW, minX, maxY, waterOnly);
        cancellationToken.ThrowIfCancellationRequested();
        BlurWaterMask(waterMask, imgW, imgH);
        ClearHiddenWater(cells, keepsWaterOverHiddenLand, waterMask, imgW, minX, maxY);
        cancellationToken.ThrowIfCancellationRequested();

        return (grayscale, waterMask, imgW, imgH, minX, maxY);
    }

    /// <summary>
    ///     The shared physical-cell admission/order for aggregate water masks and their palettes: cells with
    ///     terrain the engine draws, so a cell whose four LAND quadrants are all hidden
    ///     (<c>CellRecord.HiddenLandQuadrants</c>) is left out, as a cell without LAND is. The aggregate water masks
    ///     also admit <see cref="GetHiddenLandWaterCells" />: water over hidden land is not terrain, so this list keeps
    ///     meaning drawn terrain (the windowless terrain capture's admission and the palettes' order).
    /// </summary>
    internal static List<(CellRecord Cell, DecodedTerrainCell Terrain)> GetTerrainCells(
        IEnumerable<CellRecord> source, WorldRenderCache? cache = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var cells = new List<(CellRecord, DecodedTerrainCell)>();
        foreach (var cell in source)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!cell.GridX.HasValue || !cell.GridY.HasValue) continue;
            // Skip a cell the engine hides whole before decoding it: such a cell, the hidden flat planes of Skyrim's
            // WRLD DATA 0x10 worlds included, would only be decoded to be dropped.
            if (LandQuadrants.AllHidden(cell.HiddenLandQuadrants)) continue;
            var terrain = cache?.GetTerrain(cell) ?? DecodedTerrainCell.Decode(cell);
            if (terrain.HasTerrain && !LandQuadrants.AllHidden(terrain.HiddenQuadrants)) cells.Add((cell, terrain));
        }
        cancellationToken.ThrowIfCancellationRequested();
        return cells;
    }

    /// <summary>
    ///     Water over hidden land: the gridded exterior cells (not interior, not the persistent container) whose four
    ///     LAND quadrants the engine hides and whose water it keeps (one water surface a cell, decided over the whole
    ///     LAND: EngineCellWater), with that water's height. The water resolves as in
    ///     <see cref="ComputeHeightmapData" /> and must lie inside the drawable range; a catalog has applied the
    ///     has-water rule already, and a cell holding
    ///     terrain whose lowest vertex is not below the water is left out for a catalog-less caller too. A cell BMT
    ///     holds no heights in is admitted on the resolved water alone (the catalog decides it by its world's default
    ///     land height).
    /// </summary>
    internal static List<(CellRecord Cell, float WaterHeight)> GetHiddenLandWaterCells(
        IEnumerable<CellRecord> source, float? defaultWaterHeight = null, WorldRenderCache? cache = null,
        WorldWaterCatalog? waterCatalog = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var cells = new List<(CellRecord, float)>();
        foreach (var cell in source)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (cell.IsInterior || cell.IsPersistentCell || !cell.GridX.HasValue || !cell.GridY.HasValue ||
                !LandQuadrants.AllHidden(cell.HiddenLandQuadrants))
            {
                continue;
            }

            if (ResolveWater(cell, defaultWaterHeight, cache, waterCatalog) is not { } water ||
                water is not (> -1e6f and < 1e6f))
            {
                continue;
            }

            var terrain = cache?.GetTerrain(cell) ?? DecodedTerrainCell.Decode(cell);
            if (terrain.HasTerrain && terrain.MinHeight >= water)
            {
                continue;
            }

            cells.Add((cell, water));
        }
        cancellationToken.ThrowIfCancellationRequested();
        return cells;
    }

    /// <summary>
    ///     Plants full water coverage over each cell of <paramref name="waterOnly" />
    ///     (<see cref="GetHiddenLandWaterCells" />) in a 33 px a cell mask <paramref name="imageWidth" /> wide whose
    ///     top-left cell is (<paramref name="minX" />, <paramref name="maxY" />), before the blur.
    /// </summary>
    internal static void FillWaterOnlyCells(byte[] waterMask, int imageWidth, int minX, int maxY,
        IReadOnlyList<(CellRecord Cell, float WaterHeight)> waterOnly)
    {
        foreach (var (cell, _) in waterOnly)
        {
            var originX = (cell.GridX.GetValueOrDefault() - minX) * HmGridSize;
            var originY = (maxY - cell.GridY.GetValueOrDefault()) * HmGridSize;
            for (var py = 0; py < HmGridSize; py++)
            {
                waterMask.AsSpan((originY + py) * imageWidth + originX, HmGridSize)
                    .Fill(DecodedTerrainCell.FullWaterCoverage);
            }
        }
    }

    private static float? ResolveWater(CellRecord cell, float? defaultWaterHeight, WorldRenderCache? cache,
        WorldWaterCatalog? waterCatalog)
    {
        if (cache is not null)
        {
            return cache.GetWaterHeight(cell, defaultWaterHeight);
        }

        if (waterCatalog is not null)
        {
            return waterCatalog.ResolveHeight(cell, defaultWaterHeight);
        }

        return WorldRenderCache.ResolveEffectiveWaterHeight(cell, defaultWaterHeight);
    }

    /// <summary>
    ///     Clears the blurred water mask over the hidden LAND quadrants of each cell that drops its water: the blur
    ///     spreads a neighbor's water a pixel into them, and the engine shows no water there. A cell that keeps its
    ///     water (<paramref name="keepsWater" />) covers its hidden quadrants and keeps them.
    /// </summary>
    private static void ClearHiddenWater(
        List<(CellRecord Cell, DecodedTerrainCell Terrain)> cells, bool[] keepsWater, byte[] waterMask, int imgW,
        int minX, int maxY)
    {
        for (var i = 0; i < cells.Count; i++)
        {
            var (cell, terrain) = cells[i];
            if (terrain.HiddenQuadrants == 0 || keepsWater[i])
            {
                continue;
            }

            var originX = (cell.GridX.GetValueOrDefault() - minX) * HmGridSize;
            var originY = (maxY - cell.GridY.GetValueOrDefault()) * HmGridSize;
            for (var py = 0; py < HmGridSize; py++)
            {
                for (var px = 0; px < HmGridSize; px++)
                {
                    if (LandQuadrants.IsPixelHidden(terrain.HiddenQuadrants, px, py, HmGridSize))
                    {
                        waterMask[(originY + py) * imgW + originX + px] = 0;
                    }
                }
            }
        }
    }

    /// <summary>
    ///     Applies color tint and the analysis water tint (<see cref="WaterR" />, not the game's water) to grayscale
    ///     heightmap data. Stage 2 of the two-stage pipeline. Fast enough for UI thread (no height recalculation).
    /// </summary>
    internal static byte[] ApplyTintAndWater(
        byte[] grayscale, byte[] waterMask, int width, int height,
        HeightmapColorScheme scheme, bool showWater, byte alpha = 255)
    {
        var pixelCount = width * height;
        var rgba = new byte[pixelCount * 4];

        // The preset's color of every gray, built once (HeightmapColorScheme.Shade): one table read a channel per pixel
        var shades = scheme.ShadeTable();

        // Water color (untinted)
        const byte waterR = WaterR, waterG = WaterG, waterB = WaterB;

        for (var i = 0; i < pixelCount; i++)
        {
            var gray = grayscale[i];

            // The tint (grayscale * tint color) or, for Colorful, the 9-zone HSL elevation gradient of the
            // worldspace-global normalized height (0..255 = globalMin..globalMax).
            var r = shades[3 * gray];
            var g = shades[3 * gray + 1];
            var b = shades[3 * gray + 2];

            // Apply water overlay (untinted, proportional blend from blurred mask)
            if (showWater && waterMask[i] > 0)
            {
                var waterFactor = waterMask[i] / 255f;
                r = (byte)(r + (waterR - r) * waterFactor);
                g = (byte)(g + (waterG - g) * waterFactor);
                b = (byte)(b + (waterB - b) * waterFactor);
            }

            var idx = i * 4;
            rgba[idx] = r;
            rgba[idx + 1] = g;
            rgba[idx + 2] = b;
            rgba[idx + 3] = alpha;
        }

        return rgba;
    }

    /// <summary>
    ///     Applies a 3x3 box blur to the analysis tint's water mask. No game blurs its water edge: this belongs to the
    ///     analysis tint only, never to the game-look water.
    /// </summary>
    internal static void BlurWaterMask(byte[] mask, int width, int height)
    {
        var blurred = new byte[mask.Length];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var sum = 0;
                var count = 0;
                var y0 = Math.Max(0, y - 1);
                var y1 = Math.Min(height - 1, y + 1);
                var x0 = Math.Max(0, x - 1);
                var x1 = Math.Min(width - 1, x + 1);

                for (var ny = y0; ny <= y1; ny++)
                {
                    for (var nx = x0; nx <= x1; nx++)
                    {
                        sum += mask[ny * width + nx];
                        count++;
                    }
                }

                blurred[y * width + x] = (byte)(sum / count);
            }
        }

        Array.Copy(blurred, mask, mask.Length);
    }
}
