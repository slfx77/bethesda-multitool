using System.Numerics;
using BethesdaMultitool.Core.WorldData.ObjectLod;

namespace BethesdaMultitool.Core.WorldData.TerrainLod;

/// <summary>
///     Selects the terrain LOD nodes a camera draws (FO76-TERRLOD T1; Read-FO4 in Fallout 4 1.10.155, Inferred for Fallout
///     76: SA-1). The quadtree is the object LOD quadtree of the world's <c>.lod</c> grid (one node class carries land,
///     objects and trees, Inferred for Fallout 76), walked as <see cref="ObjectLodSelection" /> walks it, with the
///     terrain split test in place of the object one:
///     <list type="bullet">
///         <item>
///             <c>GetRangeSq</c> and <c>ShouldLoadBlock</c> are <see cref="ObjectLodSelection.RangeSquared" /> and
///             <see cref="ObjectLodSelection.ShouldLoad" /> unchanged (load while Max² &gt; range, strict).
///         </item>
///         <item>
///             <c>BGSTerrainNode::ShouldSplitTerrain</c> (0x1407C7200, FO76-OBJLOD <c>re/fo4_should.txt:66-122</c>):
///             <see cref="ShouldSplitTerrain" />, fSplitDistanceMult x the node's half diagonal, squared, &gt; range, in
///             float32. fBlockLevel0..2 do not drive terrain (they are read only by <c>ShouldSplitObjects</c>, Read-FO4).
///         </item>
///     </list>
///     A node that does not split is selected when its square meets the BTD extent; there is no "present" set, since
///     terrain exists wherever the BTD does. The camera point is the camera XY (SA-9 of FO76-OBJLOD).
/// </summary>
internal static class TerrainLodSelection
{
    /// <summary>The 0.5 at .rdata 0x142C4B1A0 that ShouldSplitTerrain multiplies the node side by (Read-FO4).</summary>
    private const float Half = 0.5f;

    /// <summary>
    ///     Selects terrain nodes. Pure; roots farther than the load distance plus one root side from the camera on either
    ///     axis cannot load and are skipped unvisited (the window of <see cref="ObjectLodSelection" />), which selects
    ///     exactly what visiting them would (nothing).
    /// </summary>
    /// <param name="settings">The world's <c>.lod</c> grid.</param>
    /// <param name="extent">The cells the terrain file covers.</param>
    /// <param name="camera">The camera point in world units (XY).</param>
    /// <param name="distances">
    ///     The distance settings, normally <see cref="ObjectLodDistanceSettings.Default" />: only
    ///     <see cref="ObjectLodDistanceSettings.MaximumDistance" /> and
    ///     <see cref="ObjectLodDistanceSettings.SplitDistanceMultiplier" /> are read.
    /// </param>
    /// <param name="cellSize">The world's cell size, fCellWidth (4096 for Fallout 76, Inferred from its cells).</param>
    /// <returns>The selected nodes in visit order and the nodes visited.</returns>
    public static TerrainLodSelectionResult Select(ObjectLodSettings settings, TerrainLodExtent extent, Vector2 camera,
        ObjectLodDistanceSettings distances, float cellSize = 4096f)
    {
        ArgumentNullException.ThrowIfNull(distances);
        var selected = new List<ObjectLodBlockKey>();
        var visits = 0;
        if (settings.MaxLevel <= 0 || settings.GridCells <= 0 || !float.IsFinite(camera.X) ||
            !float.IsFinite(camera.Y) || !float.IsFinite(cellSize) || cellSize <= 0f)
        {
            return new TerrainLodSelectionResult(selected, visits);
        }

        var roots = settings.RootsPerSide;
        var rootSide = (double)settings.MaxLevel * cellSize;
        var reach = (double)distances.MaximumDistance + rootSide;
        var (iMin, iMax) = ObjectLodSelection.RootWindow(settings.SwX, cellSize, rootSide, camera.X, reach, roots);
        var (jMin, jMax) = ObjectLodSelection.RootWindow(settings.SwY, cellSize, rootSide, camera.Y, reach, roots);
        for (var i = iMin; i <= iMax; i++)
        {
            for (var j = jMin; j <= jMax; j++)
            {
                var root = new ObjectLodBlockKey(settings.MaxLevel, settings.SwX + i * settings.MaxLevel,
                    settings.SwY + j * settings.MaxLevel);
                Visit(root, settings, extent, camera, distances, cellSize, selected, ref visits);
            }
        }

        return new TerrainLodSelectionResult(selected, visits);
    }

    /// <summary>
    ///     <c>BGSTerrainNode::ShouldSplitTerrain</c> (0x1407C7200, Read-FO4) without its locked-LOD override and flag bit 14
    ///     (no BMT state, SA-1): false at the minimum level; else, in float32 and in the read order, h = ((float)L x cs) x
    ///     0.5; per axis ((float)x x cs + h) - (float)x x cs (y likewise); the squares summed y first (addss xmm1, xmm2);
    ///     sqrt; times fSplitDistanceMult; squared; split &gt; range (comiss, seta: strict, so a NaN range never splits).
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="minimumLevel">The grid's minimum level (the manager's +0x20).</param>
    /// <param name="rangeSquared">The node's squared range (<see cref="ObjectLodSelection.RangeSquared" />).</param>
    /// <param name="splitDistanceMultiplier">fSplitDistanceMult (0.75 by default, unsquared).</param>
    /// <param name="cellSize">fCellWidth.</param>
    /// <returns>True when the node splits.</returns>
    public static bool ShouldSplitTerrain(ObjectLodBlockKey node, int minimumLevel, float rangeSquared,
        float splitDistanceMultiplier, float cellSize)
    {
        if (node.Level == minimumLevel)
        {
            return false;
        }

        var side = (float)node.Level * cellSize;
        var half = side * Half;
        var originX = (float)node.X * cellSize;
        var halfX = originX + half - originX;
        var squareX = halfX * halfX;
        var originY = (float)node.Y * cellSize;
        var halfY = originY + half - originY;
        var squareY = halfY * halfY;
        var sum = squareY + squareX;
        var diagonal = MathF.Sqrt(sum);
        var split = diagonal * splitDistanceMultiplier;
        var splitSquared = split * split;
        return splitSquared > rangeSquared;
    }

    private static void Visit(ObjectLodBlockKey node, ObjectLodSettings settings, TerrainLodExtent extent,
        Vector2 camera, ObjectLodDistanceSettings distances, float cellSize, List<ObjectLodBlockKey> selected,
        ref int visits)
    {
        visits++;
        var range = ObjectLodSelection.RangeSquared(node, camera, cellSize);
        if (!ObjectLodSelection.ShouldLoad(range, distances))
        {
            return;
        }

        if (node.Level > settings.MinLevel &&
            ShouldSplitTerrain(node, settings.MinLevel, range, distances.SplitDistanceMultiplier, cellSize))
        {
            foreach (var child in node.ChildKeys())
            {
                Visit(child, settings, extent, camera, distances, cellSize, selected, ref visits);
            }

            return;
        }

        if (extent.Intersects(node))
        {
            selected.Add(node);
        }
    }
}
