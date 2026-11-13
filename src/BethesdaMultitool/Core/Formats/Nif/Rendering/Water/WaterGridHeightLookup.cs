namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Water;

/// <summary>Queries exterior water using the worldspace's native cell size.</summary>
internal static class WaterGridHeightLookup
{
    /// <summary>
    ///     Returns the highest indexed surface at a point, or negative infinity if none covers it.
    ///     Default 4096-unit grids retain their established half-open cell boundaries. Other grids
    ///     previously followed the irregular-footprint path, whose upper edges are inclusive; at
    ///     an exact edge or corner those grids therefore also inspect the adjacent cells.
    /// </summary>
    /// <param name="heights">Finite water heights indexed by exterior-cell coordinates.</param>
    /// <param name="cellSize">Positive finite world units per exterior-cell edge.</param>
    /// <param name="includeUpperEdges">Whether adjacent footprints also cover their upper edges.</param>
    /// <param name="worldX">Point X in world coordinates.</param>
    /// <param name="worldY">Point Y in world coordinates.</param>
    /// <param name="height">Highest covering height, or negative infinity when none is indexed.</param>
    /// <returns>Whether an indexed cell covers the finite point.</returns>
    internal static bool TryGetHeightAt(
        Dictionary<(int gx, int gy), float> heights,
        float cellSize,
        bool includeUpperEdges,
        float worldX,
        float worldY,
        out float height)
    {
        height = float.NegativeInfinity;
        if (!float.IsFinite(worldX) || !float.IsFinite(worldY) ||
            !float.IsFinite(cellSize) || cellSize <= 0f)
        {
            return false;
        }

        var gx = (int)MathF.Floor(worldX / cellSize);
        var gy = (int)MathF.Floor(worldY / cellSize);
        var found = MergeHeight(heights, (gx, gy), ref height);
        if (!includeUpperEdges) return found;

        var onWestEdge = gx > int.MinValue && worldX == gx * cellSize;
        var onSouthEdge = gy > int.MinValue && worldY == gy * cellSize;
        if (onWestEdge) found |= MergeHeight(heights, (gx - 1, gy), ref height);
        if (onSouthEdge) found |= MergeHeight(heights, (gx, gy - 1), ref height);
        if (onWestEdge && onSouthEdge) found |= MergeHeight(heights, (gx - 1, gy - 1), ref height);
        return found;
    }

    /// <summary>Includes one indexed cell in the highest covering surface.</summary>
    /// <param name="heights">Finite water heights indexed by exterior-cell coordinates.</param>
    /// <param name="key">Cell whose footprint covers the query point.</param>
    /// <param name="height">Running highest surface; initially negative infinity.</param>
    /// <returns>Whether the cell has an indexed water surface.</returns>
    private static bool MergeHeight(
        Dictionary<(int gx, int gy), float> heights,
        (int gx, int gy) key,
        ref float height)
    {
        if (!heights.TryGetValue(key, out var candidate)) return false;
        height = MathF.Max(height, candidate);
        return true;
    }
}
