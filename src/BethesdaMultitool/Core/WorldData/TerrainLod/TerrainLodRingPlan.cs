using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Land.Btd;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;

namespace BethesdaMultitool.Core.WorldData.TerrainLod;

/// <summary>
///     Which terrain LOD patches one camera draws and how they meet the full-resolution terrain (FO76-TERRLOD T3, T5, T6,
///     T7). Pure data: no renderer state is read; whether a cell has a full-resolution cell, and whether a cell is folded
///     at draw time, are inputs the caller supplies.
///     <list type="bullet">
///         <item>
///             Admitted (T3, BMT's own, SA-4 of FO76-OBJLOD): an in-BTD cell that
///             <see cref="VisibilityCylinder.ContainsCell" /> admits for the camera and the render distance (closest point
///             strictly inside R on both axes), the very test the near terrain draws with. Covered: admitted and given a
///             full-resolution cell by the caller (the world view: a CELL record not known unusable; the command line:
///             every admitted BTD cell). A ring cell is an in-BTD cell that is not covered.
///         </item>
///         <item>
///             Drawn patches (T3): every patch of the selected nodes (<see cref="TerrainLodPatchKey.PatchesOf" />) that
///             holds a ring cell, or touches the cut (holds a covered cell edge-adjacent to a ring cell), so the fold has
///             a wedge to draw.
///         </item>
///         <item>
///             The fold (T5, revision 2 M1, revision 2a R2-M1): in a folded run every vertex STRICTLY inside
///             <see cref="FoldRectangle" /> is lowered to <see cref="FoldFloor" />, below every BTD height by
///             construction. The rectangle is the bounding rectangle of the admitted cells inside the BTD; its SW and NE
///             corner cells, when folded, are runs of their own drawn with the south-west to north-east diagonal, since
///             under the south-east to north-west split one triangle of each has all three vertices on the rectangle's
///             edge (Measured, review-r2/cornercheck.txt and design/cornerfix.txt). BMT's own drawing choice, not a claim
///             about the game; what the game does at this seam is Open (O-2). Stated limit (review RULE-2, BMT's own):
///             when the rectangle is one cell wide or one cell tall, which needs the camera outside the BTD (the
///             admitted square is at least 8 cells wide), the SW corner cell is also a SE (or NW) corner cell and the NE
///             corner cell also a NW (or SE) one, and no one diagonal for the whole cell keeps an inner vertex in both of
///             its corner quads: one triangle of one LOD quad at each end stays at LOD height inside the square, with
///             either diagonal. A single admitted cell keeps two.
///         </item>
///         <item>
///             Runs (T6, revision 2 M4 and S1): <see cref="BuildRuns" /> merges consecutive in-BTD cells of one fold
///             class into one draw; cells outside the BTD are never drawn.
///         </item>
///     </list>
/// </summary>
internal sealed class TerrainLodRingPlan
{
    /// <summary>
    ///     How far below the BTD's lowest height a folded vertex goes (T5; Assumed: any positive margin lies under the
    ///     near ground, since every height is MinHeight or above; 2,048 keeps depth precision).
    /// </summary>
    public const float FoldMargin = 2048f;

    /// <summary>
    ///     The empty fold rectangle (min above max on both axes): the strict test of <see cref="FoldsVertex" /> and the
    ///     shader's fails for every vertex. The renderer's unfolded per-mode block carries it (4.11).
    /// </summary>
    public static readonly Vector4 EmptyFoldRectangle = new(1f, 1f, -1f, -1f);

    private readonly Func<int, int, bool> _hasFullResolutionCell;
    private readonly VisibilityCylinder _cylinder;

    private TerrainLodRingPlan(TerrainLodExtent extent, Vector2 camera, float renderDistance, float cellSize,
        Func<int, int, bool> hasFullResolutionCell)
    {
        Extent = extent;
        Camera = camera;
        RenderDistance = renderDistance;
        CellSize = cellSize;
        _hasFullResolutionCell = hasFullResolutionCell;
        _cylinder = new VisibilityCylinder(new Vector3(camera, 0f), renderDistance);
    }

    /// <summary>The cells the terrain file covers.</summary>
    public TerrainLodExtent Extent { get; }

    /// <summary>The camera point (XY, world units).</summary>
    public Vector2 Camera { get; }

    /// <summary>The near terrain's render distance R in world units (the half side of the admitted square).</summary>
    public float RenderDistance { get; }

    /// <summary>The world's cell size.</summary>
    public float CellSize { get; }

    /// <summary>The drawn patches (T3), in selection order, each node's patches SW first.</summary>
    public IReadOnlyList<TerrainLodPlannedPatch> Patches { get; private set; } = [];

    /// <summary>The covered cells (admitted, in the BTD, with a full-resolution cell): what the near terrain draws.</summary>
    public int FullResolutionCells { get; private set; }

    /// <summary>The ring cells of the drawn patches.</summary>
    public int RingCells { get; private set; }

    /// <summary>The covered cells of the drawn patches (the cells folded when every covered cell is resident).</summary>
    public int FoldedCells { get; private set; }

    /// <summary>The triangles of every in-BTD cell of the drawn patches, folded cells included (T6).</summary>
    public long Triangles { get; private set; }

    /// <summary>The vertices the drawn patches upload: 129 x 129 a patch.</summary>
    public long Vertices => (long)Patches.Count * TerrainLodPatchKey.GridSize * TerrainLodPatchKey.GridSize;

    /// <summary>
    ///     The distance from the camera point to the farthest corner of a drawn patch, in the XY plane (T7; 0 when nothing
    ///     is drawn). The renderer widens it over its drawn set (R2-N3).
    /// </summary>
    public float Reach { get; private set; }

    /// <summary>
    ///     The fold rectangle in world units (X = min x, Y = min y, Z = max x, W = max y): the bounding rectangle of the
    ///     admitted cells inside the BTD (the admitted square clipped to the BTD, revision 2a), or
    ///     <see cref="EmptyFoldRectangle" /> when no in-BTD cell is admitted.
    /// </summary>
    public Vector4 FoldRectangle { get; private set; } = EmptyFoldRectangle;

    /// <summary>True when an in-BTD cell is admitted, so <see cref="FoldRectangle" /> is not empty.</summary>
    public bool HasFoldRectangle { get; private set; }

    /// <summary>The fold rectangle's south-west corner cell, or null when it is empty.</summary>
    public (int X, int Y)? FoldCornerSw { get; private set; }

    /// <summary>The fold rectangle's north-east corner cell, or null when it is empty.</summary>
    public (int X, int Y)? FoldCornerNe { get; private set; }

    /// <summary>
    ///     Plans the ring.
    /// </summary>
    /// <param name="selection">The selected nodes (<see cref="TerrainLodSelection.Select" />).</param>
    /// <param name="extent">The cells the terrain file covers.</param>
    /// <param name="camera">The camera point (XY, world units).</param>
    /// <param name="renderDistance">The near terrain's render distance R in world units.</param>
    /// <param name="hasFullResolutionCell">
    ///     Whether an admitted in-BTD cell has a full-resolution cell (the world view: a CELL record not known unusable;
    ///     the command line: always true). Asked only for admitted in-BTD cells.
    /// </param>
    /// <param name="cellSize">The world's cell size (4096 in Fallout 76).</param>
    /// <returns>The plan.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     The cell size is not positive and finite, or a selected node maps to no BTD level
    ///     (<see cref="TerrainLodPatchKey.BtdLevelForNode" />).
    /// </exception>
    public static TerrainLodRingPlan Build(TerrainLodSelectionResult selection, TerrainLodExtent extent, Vector2 camera,
        float renderDistance, Func<int, int, bool> hasFullResolutionCell, float cellSize = WorldGridConstants.CellSize)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(hasFullResolutionCell);
        if (!float.IsFinite(cellSize) || cellSize <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(cellSize), cellSize,
                string.Create(CultureInfo.InvariantCulture, $"the cell size must be positive and finite, not {cellSize}"));
        }

        var plan = new TerrainLodRingPlan(extent, camera, renderDistance, cellSize, hasFullResolutionCell);
        plan.PlanAdmission();
        plan.PlanPatches(selection);
        return plan;
    }

    /// <summary>
    ///     The fold floor of a terrain file: its header's MinHeight less <see cref="FoldMargin" /> (T5, revision 2 M1).
    ///     Every height sample is MinHeight or above (Read-3P, <c>BtdFile.SampleToHeight</c>), and the near cells carry
    ///     nothing but BTD heights for Fallout 76 (revision 2a, R2-N2), so a vertex lowered to this floor lies at least
    ///     <see cref="FoldMargin" /> under the near ground whatever the level's error (Appalachia: -700 - 2,048 = -2,748).
    /// </summary>
    /// <param name="btd">The terrain file.</param>
    /// <returns>The absolute world height folded vertices are lowered to.</returns>
    public static float FoldFloor(BtdFile btd)
    {
        ArgumentNullException.ThrowIfNull(btd);
        return btd.MinHeight - FoldMargin;
    }

    /// <summary>
    ///     True when the cell is in the BTD and the near terrain's square admits it
    ///     (<see cref="VisibilityCylinder.ContainsCell" />), whether or not it has a full-resolution cell.
    /// </summary>
    /// <param name="x">The cell X.</param>
    /// <param name="y">The cell Y.</param>
    /// <returns>True for an admitted in-BTD cell.</returns>
    public bool IsAdmitted(int x, int y)
    {
        return Extent.Contains(x, y) && _cylinder.ContainsCell(x, y, CellSize);
    }

    /// <summary>
    ///     True when the cell is admitted (<see cref="IsAdmitted" />) and the caller gave it a full-resolution cell: the
    ///     cells the command line folds, and the renderer folds while their near mesh is resident (T3, revision 2 M4).
    /// </summary>
    /// <param name="x">The cell X.</param>
    /// <param name="y">The cell Y.</param>
    /// <returns>True for a covered cell.</returns>
    public bool IsCovered(int x, int y)
    {
        return IsAdmitted(x, y) && _hasFullResolutionCell(x, y);
    }

    /// <summary>
    ///     The C# twin of the fold shader's test (T5, 4.13): true when the point lies STRICTLY inside
    ///     <see cref="FoldRectangle" /> on both axes, so a vertex on the cut line (the rectangle's edge) is never lowered.
    ///     False for every point when the rectangle is empty.
    /// </summary>
    /// <param name="x">The vertex X in world units.</param>
    /// <param name="y">The vertex Y in world units.</param>
    /// <returns>True when a folded draw lowers a vertex there.</returns>
    public bool FoldsVertex(float x, float y)
    {
        var r = FoldRectangle;
        return x > r.X && x < r.Z && y > r.Y && y < r.W;
    }

    /// <summary>The drawn patches of one BTD level.</summary>
    /// <param name="btdLevel">A BTD level (1 to 4).</param>
    /// <returns>The count.</returns>
    public int PatchCountAt(int btdLevel)
    {
        var count = 0;
        foreach (var patch in Patches)
        {
            if (patch.Key.BtdLevel == btdLevel)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    ///     Appends the draws of one patch to <paramref name="runs" /> (T6, revision 2 M4 and S1; revision 2a R2-M1): walking
    ///     its in-BTD cells in cell-major order, a run is a maximal sequence of cells consecutive in that order (a cell
    ///     outside the BTD ends a run; a row end does not) with one fold class. A folded cell that is the fold rectangle's
    ///     SW or NE corner cell is a run of its own with <see cref="TerrainLodRun.SouthwestNortheast" /> true; every other
    ///     run has it false. Works for any patch, a fallback patch the renderer still draws included, against this plan's
    ///     rectangle.
    /// </summary>
    /// <param name="patch">The patch.</param>
    /// <param name="isFolded">
    ///     Whether a cell is folded this frame: the renderer passes covered and resident (<see cref="IsCovered" /> and its
    ///     near mesh held this frame), the command line <see cref="IsCovered" />. Called once per in-BTD cell.
    /// </param>
    /// <param name="runs">The list the runs are appended to (not cleared).</param>
    public void BuildRuns(TerrainLodPlannedPatch patch, Func<int, int, bool> isFolded, List<TerrainLodRun> runs)
    {
        ArgumentNullException.ThrowIfNull(patch);
        ArgumentNullException.ThrowIfNull(isFolded);
        ArgumentNullException.ThrowIfNull(runs);
        var key = patch.Key;
        var cellsPerSide = key.CellsPerSide;
        var perCell = TerrainLodIndexBuffers.IndicesPerCell(key.BtdLevel);
        var runStart = 0;
        var runCells = 0;
        var runFolded = false;
        var previousIndex = int.MinValue;
        foreach (var (x, y) in patch.InBtdCells)
        {
            var index = (y - key.SwCellY) * cellsPerSide + (x - key.SwCellX);
            var folded = isFolded(x, y);
            if (folded && IsFoldCorner(x, y))
            {
                Flush(runs, ref runCells, runStart, runFolded, perCell);
                runs.Add(new TerrainLodRun(index * perCell, perCell, true, true));
                previousIndex = int.MinValue;
                continue;
            }

            if (runCells > 0 && index == previousIndex + 1 && folded == runFolded)
            {
                runCells++;
            }
            else
            {
                Flush(runs, ref runCells, runStart, runFolded, perCell);
                runStart = index;
                runCells = 1;
                runFolded = folded;
            }

            previousIndex = index;
        }

        Flush(runs, ref runCells, runStart, runFolded, perCell);
    }

    /// <summary>The draws of every drawn patch under one fold predicate (the command line passes <see cref="IsCovered" />).</summary>
    /// <param name="isFolded">Whether a cell is folded.</param>
    /// <returns>The number of runs.</returns>
    public int CountRuns(Func<int, int, bool> isFolded)
    {
        ArgumentNullException.ThrowIfNull(isFolded);
        var runs = new List<TerrainLodRun>();
        foreach (var patch in Patches)
        {
            BuildRuns(patch, isFolded, runs);
        }

        return runs.Count;
    }

    private static void Flush(List<TerrainLodRun> runs, ref int runCells, int runStart, bool runFolded, int perCell)
    {
        if (runCells > 0)
        {
            runs.Add(new TerrainLodRun(runStart * perCell, runCells * perCell, runFolded, false));
            runCells = 0;
        }
    }

    private bool IsFoldCorner(int x, int y)
    {
        return (FoldCornerSw is { } sw && sw.X == x && sw.Y == y) ||
               (FoldCornerNe is { } ne && ne.X == x && ne.Y == y);
    }

    /// <summary>
    ///     The admitted in-BTD cells: their count with a full-resolution cell, and their bounding rectangle. Only the cells
    ///     of the camera's square widened by one cell, clipped to the BTD, are tested; each through the exact
    ///     <see cref="VisibilityCylinder.ContainsCell" />.
    /// </summary>
    private void PlanAdmission()
    {
        if (!float.IsFinite(Camera.X) || !float.IsFinite(Camera.Y) || !(RenderDistance > 0f) ||
            Extent.CellMaxX < Extent.CellMinX || Extent.CellMaxY < Extent.CellMinY)
        {
            return;
        }

        var (xMin, xMax) = Window(Camera.X, Extent.CellMinX, Extent.CellMaxX);
        var (yMin, yMax) = Window(Camera.Y, Extent.CellMinY, Extent.CellMaxY);
        var minX = int.MaxValue;
        var minY = int.MaxValue;
        var maxX = int.MinValue;
        var maxY = int.MinValue;
        var covered = 0;
        for (var y = yMin; y <= yMax; y++)
        {
            for (var x = xMin; x <= xMax; x++)
            {
                if (!_cylinder.ContainsCell(x, y, CellSize))
                {
                    continue;
                }

                minX = Math.Min(minX, x);
                minY = Math.Min(minY, y);
                maxX = Math.Max(maxX, x);
                maxY = Math.Max(maxY, y);
                if (_hasFullResolutionCell(x, y))
                {
                    covered++;
                }
            }
        }

        FullResolutionCells = covered;
        if (minX > maxX)
        {
            return;
        }

        HasFoldRectangle = true;
        FoldCornerSw = (minX, minY);
        FoldCornerNe = (maxX, maxY);
        FoldRectangle = new Vector4(minX * CellSize, minY * CellSize, (maxX + 1) * CellSize, (maxY + 1) * CellSize);
    }

    /// <summary>The cells along one axis whose square can meet the camera's, widened by a cell, clipped to the BTD.</summary>
    private (int Min, int Max) Window(float camera, int extentMin, int extentMax)
    {
        var low = Math.Floor(((double)camera - RenderDistance) / CellSize) - 1;
        var high = Math.Floor(((double)camera + RenderDistance) / CellSize) + 1;
        var min = (int)Math.Clamp(low, extentMin, extentMax + 1.0);
        var max = (int)Math.Clamp(high, extentMin - 1.0, extentMax);
        return (min, max);
    }

    private void PlanPatches(TerrainLodSelectionResult selection)
    {
        var patches = new List<TerrainLodPlannedPatch>();
        var reach = 0.0;
        long triangles = 0;
        var ringCells = 0;
        var foldedCells = 0;
        foreach (var node in selection.Selected)
        {
            foreach (var key in TerrainLodPatchKey.PatchesOf(node))
            {
                var planned = PlanPatch(key);
                if (planned is null)
                {
                    continue;
                }

                patches.Add(planned);
                ringCells += planned.RingCellCount;
                foldedCells += planned.CoveredCellCount;
                triangles += planned.TriangleCount;
                var west = key.SwCellX;
                var east = key.SwCellX + key.CellsPerSide;
                var south = key.SwCellY;
                var north = key.SwCellY + key.CellsPerSide;
                reach = Math.Max(reach, Math.Max(CornerDistance(west, south), CornerDistance(east, south)));
                reach = Math.Max(reach, Math.Max(CornerDistance(west, north), CornerDistance(east, north)));
            }
        }

        Patches = patches;
        RingCells = ringCells;
        FoldedCells = foldedCells;
        Triangles = triangles;
        Reach = (float)reach;
    }

    /// <summary>The XY distance from the camera point to a cell corner, in double.</summary>
    private double CornerDistance(int cornerX, int cornerY)
    {
        var dx = (double)cornerX * CellSize - Camera.X;
        var dy = (double)cornerY * CellSize - Camera.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>The patch as drawn (T3), or null when it holds no ring cell and does not touch the cut.</summary>
    private TerrainLodPlannedPatch? PlanPatch(TerrainLodPatchKey key)
    {
        var side = key.CellsPerSide;
        var cells = new List<(int X, int Y)>(side * side);
        var ring = 0;
        var covered = 0;
        var touchesCut = false;
        for (var y = key.SwCellY; y < key.SwCellY + side; y++)
        {
            for (var x = key.SwCellX; x < key.SwCellX + side; x++)
            {
                if (!Extent.Contains(x, y))
                {
                    continue;
                }

                cells.Add((x, y));
                if (!IsCovered(x, y))
                {
                    ring++;
                    continue;
                }

                covered++;
                if (!touchesCut)
                {
                    touchesCut = IsRingCell(x + 1, y) || IsRingCell(x - 1, y) || IsRingCell(x, y + 1) ||
                                 IsRingCell(x, y - 1);
                }
            }
        }

        return ring > 0 || touchesCut ? new TerrainLodPlannedPatch(key, cells, ring, covered, touchesCut) : null;
    }

    private bool IsRingCell(int x, int y)
    {
        return Extent.Contains(x, y) && !IsCovered(x, y);
    }
}
