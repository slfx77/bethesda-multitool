using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;

/// <summary>
///     Terrain height lookup for the walk-mode camera and orthographic focus. Given a world
///     XY position and the per-cell record dictionary, returns the ground Z by:
///     1. Locating the containing exterior cell.
///     2. Mapping the world position to a fractional grid coordinate in [0..32] × [0..32].
///     3. Sampling the drawn triangle for the four qualified cached games, or retaining the
///        bilinear fallback for other games and callers without a render cache.
///     <para>
///         Returns <c>null</c> when the camera is over a cell without a usable heightmap (no
///         LAND record, or worldspace edge). The caller should leave the camera Z untouched in
///         that case rather than snapping to an unknown ground.
///     </para>
/// </summary>
internal static class TerrainHeightSampler
{
    private const int CacheGrid = 33; // WorldRenderCache.DecodedTerrainCell is always a flat 33×33 grid.

    /// <summary>
    ///     Returns the drawn-triangle ground height for cached Fallout 3, New Vegas, Skyrim and Oblivion;
    ///     other games and uncached callers keep their bilinear height. Returns <c>null</c> when the
    ///     position is over a cell with no usable heightmap.
    /// </summary>
    /// <param name="cells">Borrowed exterior cells, indexed by their world grid coordinates.</param>
    /// <param name="worldX">World-space east coordinate.</param>
    /// <param name="worldY">World-space north coordinate.</param>
    /// <param name="cache">Optional owner of decoded terrain and the selected game's topology.</param>
    /// <param name="cellSize">World-space width of one exterior cell.</param>
    /// <returns>The sampled height, or null where the selected terrain source cannot be sampled.</returns>
    /// <remarks>The exploration camera follows the visible surface, not the unqualified Havok heightfield.
    /// Cached sampling is constant time and allocates no per-sample height buffer; uncached fallback retains
    /// its existing heightmap decode. Neither source heights nor the cache's visibility mask are changed.</remarks>
    public static float? Sample(
        IReadOnlyDictionary<(int gx, int gy), CellRecord> cells,
        float worldX,
        float worldY,
        WorldRenderCache? cache = null,
        float cellSize = WorldGridConstants.CellSize)
    {
        var gx = (int)MathF.Floor(worldX / cellSize);
        var gy = (int)MathF.Floor(worldY / cellSize);

        if (!cells.TryGetValue((gx, gy), out var cell)) return null;
        var terrain = cache?.GetTerrain(cell);
        float[,]? heights = null;
        if (terrain is null)
        {
            var heightmap = cell.Heightmap ?? cell.RuntimeTerrainMesh?.ToLandHeightmap();
            if (heightmap is null) return null;
            heights = heightmap.CalculateHeights();
        }
        else if (!terrain.HasTerrain)
        {
            return null;
        }

        var topology = TerrainSurfaceTopology.ForRenderCache(cache);
        if (terrain is not null && topology is (TerrainTriangleTopology.AlternatingCheckerboard or TerrainTriangleTopology.FalloutLandQuadrants))
        {
            // The renderer and picking already use this topology. OC-1 / SA-1 in
            // docs/formats/landscape-triangulation-20261027.md chooses that same visible surface
            // for exploration. Leave the native collision heightfield and grass query-band rules alone.
            return TerrainSurfaceTopology.TrySampleTriangle(terrain.Heights, CacheGrid,
                worldX - gx * cellSize, worldY - gy * cellSize, cellSize / (CacheGrid - 1), topology,
                out var triangleHeight, out _) ? triangleHeight : null;
        }

        // Grid resolution: the cache path is 33×33; the native heightmap is 33×33 (Fallout) or 65×65
        // (Morrowind). Derive the last index from whichever source we're sampling.
        var lastIndex = (heights is not null ? heights.GetLength(0) : CacheGrid) - 1;

        // Local position within the cell, in vertex units [0..lastIndex].
        var localXVerts = (worldX - gx * cellSize) / cellSize * lastIndex;
        var localYVerts = (worldY - gy * cellSize) / cellSize * lastIndex;

        var i0 = Math.Clamp((int)MathF.Floor(localXVerts), 0, lastIndex);
        var j0 = Math.Clamp((int)MathF.Floor(localYVerts), 0, lastIndex);
        var i1 = Math.Min(i0 + 1, lastIndex);
        var j1 = Math.Min(j0 + 1, lastIndex);

        var fx = Math.Clamp(localXVerts - i0, 0f, 1f);
        var fy = Math.Clamp(localYVerts - j0, 0f, 1f);

        var h00 = terrain?.HeightAt(i0, j0) ?? heights![j0, i0];
        var h10 = terrain?.HeightAt(i1, j0) ?? heights![j0, i1];
        var h01 = terrain?.HeightAt(i0, j1) ?? heights![j1, i0];
        var h11 = terrain?.HeightAt(i1, j1) ?? heights![j1, i1];

        var h0 = h00 * (1 - fx) + h10 * fx;
        var h1 = h01 * (1 - fx) + h11 * fx;
        return h0 * (1 - fy) + h1 * fy;
    }
}
