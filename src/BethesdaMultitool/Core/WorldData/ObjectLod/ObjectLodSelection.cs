using System.Numerics;

namespace BethesdaMultitool.Core.WorldData.ObjectLod;

/// <summary>
///     Selects the object LOD blocks a camera draws: a quadtree from the root level down, with the predicates of Fallout
///     4 1.10.155's <c>BGSTerrainNode</c> (claims E2 and E3, Read and Emulated in that exe; Inferred for Fallout 76, whose
///     code is encrypted: SA-1) evaluated in float32 in the read operation order:
///     <list type="bullet">
///         <item>
///             <c>GetRangeSq</c> (0x1407C8080): the squared 2D distance from the point to the node square, 0 inside
///             (<see cref="RangeSquared" />).
///         </item>
///         <item><c>ShouldLoadBlock</c> (0x1407C73E0): Max² &gt; range (comiss at 0x1407C73F1, strict).</item>
///         <item>
///             <c>ShouldSplitObjects</c> (0x1407C72E0): false at the manager's minimum level; else thr(L)² x m &gt; range
///             for L = 8, 16, 32 (mulss 0x1407C73B1, comiss 0x1407C73B5) and false for any other level. Its locked-LOD
///             override and flag bit 14 have no BMT state and are not modeled.
///         </item>
///     </list>
///     The walk itself is Inferred (SA-11): roots on the root-level grid in i-major, j-minor order; a node failing Max is
///     dropped with its subtree; a node that splits visits its children south-west, south-east, north-west, north-east;
///     otherwise a present block is selected and an absent one draws nothing. No traversal function was read (the
///     reader of Max² in <c>BGSTerrainNode::UpdateBlocks</c>, 0x1407C569F, is the unread candidate); the design's model
///     and the verifier's independent model agree on the retail block set at four cameras (claim E4), which the Bucket-B
///     pins hold. The multiplier m is Assumed 1 (SA-2: its two factors, worldspace +0x220 and [0x1458D3300] + 0x5C, are
///     unread). The camera point is BMT's camera position XY (SA-9).
/// </summary>
internal static class ObjectLodSelection
{
    /// <summary>The 0.5 at .rdata 0x142C4B1A0 that GetRangeSq multiplies by twice (Read).</summary>
    private const float Half = 0.5f;

    /// <summary>
    ///     Selects blocks. Pure; visits at most the nodes under the roots that can pass the load test: roots farther than
    ///     the load distance plus one root side from the camera on either axis cannot load and are skipped unvisited,
    ///     which selects exactly what visiting them would (nothing).
    /// </summary>
    /// <param name="settings">The world's grid.</param>
    /// <param name="present">The blocks the archives hold (aligned keys).</param>
    /// <param name="camera">The camera point in world units (XY).</param>
    /// <param name="distances">The distance settings, normally <see cref="ObjectLodDistanceSettings.Default" />.</param>
    /// <param name="multiplier">The split multiplier m (Assumed 1).</param>
    /// <param name="cellSize">
    ///     The world's cell size, <c>BGSTerrainNode::fCellWidth</c> (0x145A54574, set by a dynamic initializer; 4096 for
    ///     Fallout 76 is Inferred from its 4096-unit cells).
    /// </param>
    /// <returns>The selected blocks in visit order, per-level counts and the nodes visited.</returns>
    public static ObjectLodSelectionResult Select(ObjectLodSettings settings, IReadOnlySet<ObjectLodBlockKey> present,
        Vector2 camera, ObjectLodDistanceSettings distances, float multiplier = 1f, float cellSize = 4096f)
    {
        ArgumentNullException.ThrowIfNull(present);
        ArgumentNullException.ThrowIfNull(distances);
        var selected = new List<ObjectLodBlockKey>();
        var visits = 0;
        if (settings.MaxLevel <= 0 || settings.GridCells <= 0 || !float.IsFinite(camera.X) ||
            !float.IsFinite(camera.Y) || !float.IsFinite(cellSize) || cellSize <= 0f)
        {
            return new ObjectLodSelectionResult(selected, visits);
        }

        var roots = settings.RootsPerSide;
        var rootSide = (double)settings.MaxLevel * cellSize;
        var reach = (double)distances.MaximumDistance + rootSide;
        var (iMin, iMax) = RootWindow(settings.SwX, cellSize, rootSide, camera.X, reach, roots);
        var (jMin, jMax) = RootWindow(settings.SwY, cellSize, rootSide, camera.Y, reach, roots);
        for (var i = iMin; i <= iMax; i++)
        {
            for (var j = jMin; j <= jMax; j++)
            {
                var root = new ObjectLodBlockKey(settings.MaxLevel, settings.SwX + i * settings.MaxLevel,
                    settings.SwY + j * settings.MaxLevel);
                Visit(root, settings, present, camera, distances, multiplier, cellSize, selected, ref visits);
            }
        }

        return new ObjectLodSelectionResult(selected, visits);
    }

    /// <summary>
    ///     <c>BGSTerrainNode::GetRangeSq</c> (0x1407C8080) in its float32 order: half = (float)L x cs x 0.5; center =
    ///     (float)x x cs + half (y likewise); size = (float)(L &lt;&lt; 12); min = center - size x 0.5; per axis the distance
    ///     is min - p when p is not above min, p - (min + size) when p is above min + size, else 0; the result is dy² + dx².
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="point">The camera point.</param>
    /// <param name="cellSize">The cell size (fCellWidth).</param>
    /// <returns>The float32 squared range.</returns>
    public static float RangeSquared(ObjectLodBlockKey node, Vector2 point, float cellSize)
    {
        var half = (float)node.Level * cellSize * Half;
        var centerY = (float)node.Y * cellSize + half;
        var centerX = (float)node.X * cellSize + half;
        var size = (float)(node.Level << 12);
        var halfSize = size * Half;
        var dx = AxisDistance(point.X, centerX - halfSize, size);
        var dy = AxisDistance(point.Y, centerY - halfSize, size);
        var dySquared = dy * dy;
        var dxSquared = dx * dx;
        var range = dySquared + dxSquared;
        return range;
    }

    /// <summary><c>ShouldLoadBlock</c>: Max² &gt; range (strict; a NaN range never loads).</summary>
    /// <param name="rangeSquared">The node's squared range.</param>
    /// <param name="distances">The distance settings.</param>
    /// <returns>True when the node loads.</returns>
    public static bool ShouldLoad(float rangeSquared, ObjectLodDistanceSettings distances)
    {
        return distances.MaximumSquared > rangeSquared;
    }

    /// <summary>
    ///     <c>ShouldSplitObjects</c>: false at the minimum level; else the level's squared threshold times m, in float32,
    ///     &gt; range (strict); false for a level with no threshold.
    /// </summary>
    /// <param name="level">The node level.</param>
    /// <param name="minimumLevel">The grid's minimum level.</param>
    /// <param name="rangeSquared">The node's squared range.</param>
    /// <param name="distances">The distance settings.</param>
    /// <param name="multiplier">The split multiplier m.</param>
    /// <returns>True when the node splits.</returns>
    public static bool ShouldSplit(int level, int minimumLevel, float rangeSquared, ObjectLodDistanceSettings distances,
        float multiplier)
    {
        if (level == minimumLevel || distances.ThresholdSquaredFor(level) is not { } threshold)
        {
            return false;
        }

        var scaled = threshold * multiplier;
        return scaled > rangeSquared;
    }

    private static void Visit(ObjectLodBlockKey node, ObjectLodSettings settings, IReadOnlySet<ObjectLodBlockKey> present,
        Vector2 camera, ObjectLodDistanceSettings distances, float multiplier, float cellSize,
        List<ObjectLodBlockKey> selected, ref int visits)
    {
        visits++;
        var range = RangeSquared(node, camera, cellSize);
        if (!ShouldLoad(range, distances))
        {
            return;
        }

        if (node.Level > settings.MinLevel && ShouldSplit(node.Level, settings.MinLevel, range, distances, multiplier))
        {
            foreach (var child in node.ChildKeys())
            {
                Visit(child, settings, present, camera, distances, multiplier, cellSize, selected, ref visits);
            }

            return;
        }

        if (present.Contains(node))
        {
            selected.Add(node);
        }
    }

    private static float AxisDistance(float point, float min, float size)
    {
        if (!(point > min))
        {
            return min - point;
        }

        var max = min + size;
        return point > max ? point - max : 0f;
    }

    /// <summary>
    ///     The root indices along one axis whose interval lies within <paramref name="reach" /> of the camera (computed in
    ///     double with a full root side of margin, so every root outside the window has a range far above Max²). Internal
    ///     so the terrain LOD selection (FO76-TERRLOD T1) walks the same roots through this one copy.
    /// </summary>
    internal static (int Min, int Max) RootWindow(int origin, float cellSize, double rootSide, float camera, double reach,
        int roots)
    {
        var start = (double)origin * cellSize;
        var low = Math.Floor((camera - reach - start) / rootSide) - 1;
        var high = Math.Ceiling((camera + reach - start) / rootSide) + 1;
        var min = (int)Math.Clamp(low, 0, roots - 1);
        var max = (int)Math.Clamp(high, -1, roots - 1);
        return low > roots - 1 || high < 0 ? (0, -1) : (min, max);
    }
}

/// <summary>The blocks one camera selects.</summary>
/// <param name="Selected">The selected blocks in visit order.</param>
/// <param name="NodeVisits">The quadtree nodes visited.</param>
internal sealed record ObjectLodSelectionResult(IReadOnlyList<ObjectLodBlockKey> Selected, int NodeVisits)
{
    /// <summary>The number of selected blocks of one level.</summary>
    /// <param name="level">A level in cells.</param>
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
