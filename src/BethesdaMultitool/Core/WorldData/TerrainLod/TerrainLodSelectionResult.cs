using BethesdaMultitool.Core.WorldData.ObjectLod;

namespace BethesdaMultitool.Core.WorldData.TerrainLod;

/// <summary>The terrain LOD nodes one camera selects (<see cref="TerrainLodSelection.Select" />).</summary>
/// <param name="Selected">The selected nodes in visit order (roots i-major, children SW, SE, NW, NE).</param>
/// <param name="NodeVisits">
///     The quadtree nodes visited. Roots outside the load window are skipped unvisited (they cannot load), so this is not
///     the design's 304 (rings2.py visits all 256 roots); no figure pins it against retail.
/// </param>
internal sealed record TerrainLodSelectionResult(IReadOnlyList<ObjectLodBlockKey> Selected, int NodeVisits)
{
    /// <summary>The number of selected nodes of one level.</summary>
    /// <param name="level">A node level in cells.</param>
    /// <returns>The count.</returns>
    public int CountAt(int level)
    {
        var count = 0;
        foreach (var key in Selected)
        {
            if (key.Level == level)
            {
                count++;
            }
        }

        return count;
    }
}
