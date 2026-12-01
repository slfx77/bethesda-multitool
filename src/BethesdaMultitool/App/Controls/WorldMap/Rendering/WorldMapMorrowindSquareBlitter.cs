using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool;

/// <summary>
///     The Terrain Textures layer's pixels for a Morrowind cell, as the 3D view draws it
///     (<see cref="MorrowindLandSquareMesh" />): each pixel takes its 512-unit texture square's base texture and, where
///     the square has a partner, blends toward it by the decal alpha Morrowind.exe gives that point
///     (<see cref="MorrowindLandTexturing.SampleAlpha" />, the vertex alphas across the triangle drawn there).
///     A texture repeats once per square, as the square mesh's 0-to-1 UVs do.
/// </summary>
internal static class WorldMapMorrowindSquareBlitter
{
    /// <summary>
    ///     The grid lookup a Morrowind single-cell view blends with: the engine never draws a cell without its loaded
    ///     neighbours, so the detail view takes the same north, west and north-west neighbours the overview does.
    ///     Null for every other game, whose detail view keeps its single-cell render.
    /// </summary>
    internal static IReadOnlyDictionary<(int gx, int gy), CellRecord>? NeighbourIndex(
        WorldRenderCache? cache, IEnumerable<CellRecord> cells)
    {
        if (TerrainSurfaceTopology.ForRenderCache(cache) != TerrainTriangleTopology.MorrowindTextureSquares)
        {
            return null;
        }

        var index = new Dictionary<(int gx, int gy), CellRecord>();
        foreach (var cell in cells)
        {
            if (cell.GridX is int gx && cell.GridY is int gy)
            {
                index[(gx, gy)] = cell; // the last cell of a grid, as the overview's index keeps
            }
        }

        return index;
    }

    /// <summary>
    ///     Fills <paramref name="rgba" /> (<paramref name="pixelsPerCell" /> squared, row 0 north) for the cell at
    ///     <paramref name="cellGridX" />, <paramref name="cellGridY" />. Pixel <c>(px, py)</c> samples the cell-local
    ///     point <c>(px, pixelsPerCell - 1 - py) * cellWorldSize / (pixelsPerCell - 1)</c>, the spacing the other
    ///     texture layers use.
    /// </summary>
    internal static void Blit(
        byte[] rgba,
        int pixelsPerCell,
        MorrowindLandTexturing texturing,
        LandscapeTexturePalette palette,
        int cellGridX,
        int cellGridY,
        float cellWorldSize)
    {
        const int last = MorrowindLandTexturing.SquaresPerEdge - 1;
        var worldUnitsPerPixel = cellWorldSize / (pixelsPerCell - 1);
        var squareUnits = cellWorldSize / MorrowindLandTexturing.SquaresPerEdge;
        var quadUnits = squareUnits / MorrowindLandTexturing.SquareQuads;
        var tileStridePerPixel = worldUnitsPerPixel / LandscapeTexturePalette.WorldUnitsPerTile;
        var mipLevel = LandscapeTexturePalette.MipLevelForFootprint(tileStridePerPixel * LandscapeTexturePalette.TileSize);
        var cellOriginX = cellGridX * cellWorldSize;
        var cellOriginY = cellGridY * cellWorldSize;

        for (var py = 0; py < pixelsPerCell; py++)
        {
            var localY = (pixelsPerCell - 1 - py) * worldUnitsPerPixel;
            var tileFracY = LandscapeTexturePalette.WorldToTileFraction(cellOriginY + localY);
            var sy = Math.Clamp((int)(localY / squareUnits), 0, last);
            var v = (localY - sy * squareUnits) / quadUnits;
            for (var px = 0; px < pixelsPerCell; px++)
            {
                var localX = px * worldUnitsPerPixel;
                var tileFracX = LandscapeTexturePalette.WorldToTileFraction(cellOriginX + localX);
                var sx = Math.Clamp((int)(localX / squareUnits), 0, last);
                var u = (localX - sx * squareUnits) / quadUnits;
                var square = sy * MorrowindLandTexturing.SquaresPerEdge + sx;

                var color = WorldMapTextureBlitter.SampleLayer(
                    palette, texturing.BaseOf(square), tileFracX, tileFracY, mipLevel);
                if (texturing.TryGetPartner(square, out var partner))
                {
                    var alpha = texturing.SampleAlpha(square, u, v);
                    if (alpha > 0f &&
                        WorldMapTextureBlitter.SampleLayer(palette, partner, tileFracX, tileFracY, mipLevel) is { } decal)
                    {
                        color = color is { } baseColor ? Lerp(baseColor, decal, alpha) : decal;
                    }
                }

                var (r, g, b) = color ?? WorldMapTextureBlitter.FallbackTerrainColor;
                var dst = (py * pixelsPerCell + px) * 4;
                rgba[dst] = r;
                rgba[dst + 1] = g;
                rgba[dst + 2] = b;
                rgba[dst + 3] = 255;
            }
        }
    }

    private static (byte R, byte G, byte B) Lerp((byte R, byte G, byte B) from, (byte R, byte G, byte B) to, float t)
    {
        return (Mix(from.R, to.R, t), Mix(from.G, to.G, t), Mix(from.B, to.B, t));
    }

    private static byte Mix(byte from, byte to, float t)
    {
        return (byte)Math.Clamp(MathF.Round(from + (to - from) * t), 0f, 255f);
    }
}
