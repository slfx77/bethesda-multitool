using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Land.Btd;
using BethesdaMultitool.Core.WorldData.ObjectLod;
using BethesdaMultitool.Core.WorldData.TerrainLod;
using BethesdaMultitool.Tests.Core.WorldData.ObjectLod;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.TerrainLod;

/// <summary>
///     The terrain LOD ring plan (FO76-TERRLOD T3, T5, T6, T7; BMT's own cut against the near terrain, SA-4) on a
///     synthetic 64-cell world: a <c>.lod</c> grid at (-32, -32), 64 cells, levels 4 to 32
///     (<see cref="ObjectLodTestFixtures.Lod" />), a BTD extent of the same 64 x 64 cells, the camera at the center of
///     cell (0, 0), (2,048, 2,048), and R = 8 cells (32,768). Every figure is worked out by hand in the comments.
///     <para>
///         The selection there (T1, float32, worked by hand): all four L32 roots split (the camera is within 2,048 of
///         each); an L16 node splits only within 34,755.7 of the camera, which holds for the four L16 nodes around the
///         origin (gaps 0 or 2,048 on each axis; the next gaps are 63,488 and 67,584); likewise the four L8 nodes around
///         the origin (gaps 0 or 2,048; the next are 30,720 and 34,816, beyond 17,377.9). So 12 L16 nodes (cells -32 to
///         31 outside -16 to 15), 12 L8 nodes (-16 to 15 outside -8 to 7) and 16 L4 nodes (-8 to 7) are selected.
///     </para>
///     <para>
///         Admitted cells: -8 to 8 on both axes (289; cell 8's closest point is 30,720 from the camera, cell 9's 34,816,
///         cell -9's 34,816). The drawn patches: 15 of the 64 level-1 patches (the column and row at -8, whose cells
///         touch the ring cells at -9; no level-1 patch holds a ring cell), all 48 level-2 patches (each holds a cell
///         beyond 8 or below -8) and all 48 level-3 patches.
///     </para>
/// </summary>
public sealed class TerrainLodRingPlanTests
{
    private const float EightCells = 32_768f;

    private static readonly ObjectLodSettings Grid = ParseLod(ObjectLodTestFixtures.Lod(-32, -32, 64, 4, 32));

    private static readonly TerrainLodExtent World = new(-32, -32, 31, 31);

    private static readonly Vector2 CellZeroCenter = new(2048f, 2048f);

    private static readonly Func<int, int, bool> Everywhere = (_, _) => true;

    /// <summary>
    ///     The whole plan of the synthetic world, every admitted cell given a full-resolution cell (the command line's
    ///     reading).
    ///     <list type="bullet">
    ///         <item>
    ///             Ring cells: level 2 holds the 32 x 32 cells -16 to 15 less the 16 x 16 of level 1, 768 cells, of which
    ///             33 are covered (column 8 for rows -8 to 8, 17, and row 8 for columns -8 to 7, 16), so 735 ring cells;
    ///             level 3 holds 64² - 32² = 3,072, all ring. 3,807 in all. Folded (covered) cells drawn: 15 x 4 + 33 = 93.
    ///         </item>
    ///         <item>
    ///             Triangles (every in-BTD cell, (128 &gt;&gt; l)² x 2 a cell): 60 x 8,192 + 768 x 2,048 + 3,072 x 512 =
    ///             3,637,248. Vertices: 111 x 16,641 = 1,847,151.
    ///         </item>
    ///         <item>
    ///             Reach: the farthest drawn corner is the grid's (-131,072, -131,072), 133,120 from the camera on both
    ///             axes: 133,120 x sqrt 2 = 188,260.109.
    ///         </item>
    ///         <item>
    ///             Draws: level 3, 48 runs (one a patch); level 1, 16 (the SW corner cell (-8, -8) is its own run in its
    ///             patch); level 2, 81 (the four patches at column 8 below row 8 alternate folded and ring cells, 8 runs
    ///             each; the four at row 8 west of column 8 two each; the patch at (8, 8) two, its first cell the NE
    ///             corner; the 39 others one each). 145 in all.
    ///         </item>
    ///     </list>
    ///     Near misses: revision 1's ring-only rule draws no level-1 patch (all 15 hold no ring cell, M3); drawing every
    ///     patch of the selection gives 64 level-1 patches; counting ring cells only for triangles gives 1,572,864 + 1,505,280.
    /// </summary>
    [Fact]
    public void Build_PlansTheRingOfASmallWorld()
    {
        var selection = TerrainLodSelection.Select(Grid, World, CellZeroCenter, ObjectLodDistanceSettings.Default);
        Assert.Equal(16, selection.CountAt(4));
        Assert.Equal(12, selection.CountAt(8));
        Assert.Equal(12, selection.CountAt(16));
        Assert.Equal(0, selection.CountAt(32));

        var plan = TerrainLodRingPlan.Build(selection, World, CellZeroCenter, EightCells, Everywhere);
        Assert.Equal(289, plan.FullResolutionCells);
        Assert.Equal(15, plan.PatchCountAt(1));
        Assert.Equal(48, plan.PatchCountAt(2));
        Assert.Equal(48, plan.PatchCountAt(3));
        Assert.Equal(0, plan.PatchCountAt(4));
        Assert.Equal(111, plan.Patches.Count);
        Assert.Equal(3_807, plan.RingCells);
        Assert.Equal(93, plan.FoldedCells);
        Assert.Equal(3_637_248L, plan.Triangles);
        Assert.Equal(1_847_151L, plan.Vertices);
        Assert.InRange(plan.Reach, 188_260.1f, 188_260.12f);

        var cutOnly = plan.Patches.Where(patch => patch.RingCellCount == 0).ToList();
        Assert.Equal(15, cutOnly.Count);
        Assert.All(cutOnly, patch =>
        {
            Assert.Equal(1, patch.Key.BtdLevel);
            Assert.True(patch.TouchesCut);
            Assert.Equal(4, patch.CoveredCellCount);
            Assert.True(patch.Key.SwCellX == -8 || patch.Key.SwCellY == -8);
        });
        Assert.DoesNotContain(plan.Patches, patch => patch.Key == new TerrainLodPatchKey(1, -6, -6));
        Assert.DoesNotContain(plan.Patches, patch => patch.Key == new TerrainLodPatchKey(1, 6, 6));

        Assert.Equal(145, plan.CountRuns(plan.IsCovered));
    }

    /// <summary>
    ///     Runs follow the cell-major buffer (level 2: 6,144 indices a cell, 24,576 a row of four): a fully covered level-1
    ///     patch is one folded run of the whole buffer; a ring patch is one run across all four row ends (near miss: one
    ///     run a row gives four); the patch at (-8, 8) is its folded south row then its 12 ring cells as one run; the patch
    ///     at (8, -8) alternates a folded cell and three ring cells on each of its four rows.
    /// </summary>
    [Fact]
    public void BuildRuns_MergesConsecutiveCellsOfOneClass()
    {
        var plan = SmallWorld(Everywhere);
        Assert.Equal([new TerrainLodRun(0, 98_304, true, false)], Runs(plan, PatchAt(plan, 1, -6, -8), plan.IsCovered));
        Assert.Equal([new TerrainLodRun(0, 98_304, false, false)], Runs(plan, PatchAt(plan, 2, -12, -8), plan.IsCovered));
        Assert.Equal(
            [new TerrainLodRun(0, 24_576, true, false), new TerrainLodRun(24_576, 73_728, false, false)],
            Runs(plan, PatchAt(plan, 2, -8, 8), plan.IsCovered));
        Assert.Equal(
        [
            new TerrainLodRun(0, 6_144, true, false), new TerrainLodRun(6_144, 18_432, false, false),
            new TerrainLodRun(24_576, 6_144, true, false), new TerrainLodRun(30_720, 18_432, false, false),
            new TerrainLodRun(49_152, 6_144, true, false), new TerrainLodRun(55_296, 18_432, false, false),
            new TerrainLodRun(73_728, 6_144, true, false), new TerrainLodRun(79_872, 18_432, false, false)
        ], Runs(plan, PatchAt(plan, 2, 8, -8), plan.IsCovered));

        var appended = new List<TerrainLodRun> { new(1, 2, false, false) };
        plan.BuildRuns(PatchAt(plan, 1, -6, -8), plan.IsCovered, appended);
        Assert.Equal([new TerrainLodRun(1, 2, false, false), new TerrainLodRun(0, 98_304, true, false)], appended);
    }

    /// <summary>
    ///     Revision 2 (M4): the fold is per cell. In the level-1 patch at (-6, -8) (cells (-6, -8), (-5, -8), (-6, -7),
    ///     (-5, -7), 24,576 indices each), cell (-5, -8) draws UNFOLDED when its near mesh is not resident (the renderer's
    ///     predicate) and when it has no full-resolution cell at all (the plan's input); either way the runs are folded,
    ///     unfolded, folded (the last two cells merged). Without a full-resolution cell it is admitted but a ring cell, the
    ///     plan counts 288 full-resolution cells, and the fold rectangle stays the admitted one. Near miss: revision 1's
    ///     rectangle-only fold draws the patch as one folded run, leaving a pit over that cell.
    /// </summary>
    [Fact]
    public void BuildRuns_UnfoldsAnAdmittedCellWithoutItsMesh()
    {
        TerrainLodRun[] expected =
        [
            new(0, 24_576, true, false), new(24_576, 24_576, false, false), new(49_152, 49_152, true, false)
        ];

        var plan = SmallWorld(Everywhere);
        Assert.Equal(expected,
            Runs(plan, PatchAt(plan, 1, -6, -8), (x, y) => plan.IsCovered(x, y) && !(x == -5 && y == -8)));

        var withoutCell = SmallWorld((x, y) => !(x == -5 && y == -8));
        Assert.True(withoutCell.IsAdmitted(-5, -8));
        Assert.False(withoutCell.IsCovered(-5, -8));
        Assert.Equal(288, withoutCell.FullResolutionCells);
        var patch = PatchAt(withoutCell, 1, -6, -8);
        Assert.Equal(1, patch.RingCellCount);
        Assert.Equal(3, patch.CoveredCellCount);
        Assert.Equal(expected, Runs(withoutCell, patch, withoutCell.IsCovered));
        Assert.Equal(plan.FoldRectangle, withoutCell.FoldRectangle);
    }

    /// <summary>
    ///     Review RULE-3: the fold rectangle and its corner cells come from the ADMITTED cells, not the covered ones (S2
    ///     deviation 3; BMT's own, SA-4). With no full-resolution cell anywhere in column 8, cells -8 to 8 on both axes are
    ///     still admitted, 289 less the 17 of column 8 are covered (272), and the rectangle stays (-32,768, -32,768) to
    ///     (36,864, 36,864) with corners (-8, -8) and (8, 8). (8, 8) is now a ring cell, so no folded corner run is drawn
    ///     at the NE end. The level-2 patch at (4, 8) (cells 4 to 7 of rows 8 to 11; row 8 covered, rows 9 to 11 outside
    ///     the square) is its folded south row then its 12 ring cells, no SW-NE run. Near miss: a rectangle and corners
    ///     taken from the covered cells give max x 32,768 and corner (7, 8), so that patch's cell (7, 8) becomes a corner
    ///     run of its own: (0, 18,432) folded, (18,432, 6,144) folded SW-NE, (24,576, 73,728).
    /// </summary>
    [Fact]
    public void Build_TakesTheFoldRectangleFromTheAdmittedCellsWhenAnEdgeColumnLacksCells()
    {
        var plan = SmallWorld((x, _) => x != 8);
        Assert.Equal(272, plan.FullResolutionCells);
        Assert.True(plan.IsAdmitted(8, 0));
        Assert.False(plan.IsCovered(8, 0));
        Assert.True(plan.IsCovered(7, 8));
        Assert.Equal(new Vector4(-32_768f, -32_768f, 36_864f, 36_864f), plan.FoldRectangle);
        Assert.Equal((-8, -8), plan.FoldCornerSw);
        Assert.Equal((8, 8), plan.FoldCornerNe);

        var runs = Runs(plan, PatchAt(plan, 2, 4, 8), plan.IsCovered);
        Assert.Equal([new TerrainLodRun(0, 24_576, true, false), new TerrainLodRun(24_576, 73_728, false, false)], runs);
        Assert.DoesNotContain(runs, run => run.SouthwestNortheast);
    }

    /// <summary>
    ///     T6: a patch half outside the BTD draws only its inside cells. One L8 node at (0, 0) over an extent of cells 0 to
    ///     5, nothing admitted (camera far to the south-west): its level-2 patches hold 16, 8, 8 and 4 in-BTD cells. The
    ///     patch at (4, 0) draws its two inside cells of each row as four runs (cells 0-1, 4-5, 8-9, 12-13 of the buffer);
    ///     the patch at (0, 4) its two south rows as one run of 8 cells; the patch at (4, 4) two runs. 36 cells, 73,728
    ///     triangles, 8 draws; the reach is to the outer corner (8, 8) of the last patch, outside the BTD, as the design's
    ///     script measures it: 132,768 x sqrt 2 = 187,762.31. Near miss: drawing whole patches gives four runs of 98,304.
    /// </summary>
    [Fact]
    public void BuildRuns_DrawsOnlyTheInBtdCellsAtTheWorldEdge()
    {
        var extent = new TerrainLodExtent(0, 0, 5, 5);
        var selection = new TerrainLodSelectionResult([new ObjectLodBlockKey(8, 0, 0)], 1);
        var camera = new Vector2(-100_000f, -100_000f);
        var plan = TerrainLodRingPlan.Build(selection, extent, camera, 4096f, Everywhere);

        Assert.False(plan.HasFoldRectangle);
        Assert.Equal(0, plan.FullResolutionCells);
        Assert.Equal(
        [
            new TerrainLodPatchKey(2, 0, 0), new TerrainLodPatchKey(2, 4, 0), new TerrainLodPatchKey(2, 0, 4),
            new TerrainLodPatchKey(2, 4, 4)
        ], plan.Patches.Select(patch => patch.Key));
        Assert.Equal([16, 8, 8, 4], plan.Patches.Select(patch => patch.InBtdCells.Count));
        Assert.Equal([(4, 0), (5, 0), (4, 1), (5, 1), (4, 2), (5, 2), (4, 3), (5, 3)], plan.Patches[1].InBtdCells);
        Assert.Equal(36, plan.RingCells);
        Assert.Equal(0, plan.FoldedCells);
        Assert.Equal(73_728L, plan.Triangles);
        Assert.InRange(plan.Reach, 187_762.3f, 187_762.32f);

        Assert.Equal([new TerrainLodRun(0, 98_304, false, false)], Runs(plan, plan.Patches[0], plan.IsCovered));
        Assert.Equal(
        [
            new TerrainLodRun(0, 12_288, false, false), new TerrainLodRun(24_576, 12_288, false, false),
            new TerrainLodRun(49_152, 12_288, false, false), new TerrainLodRun(73_728, 12_288, false, false)
        ], Runs(plan, plan.Patches[1], plan.IsCovered));
        Assert.Equal([new TerrainLodRun(0, 49_152, false, false)], Runs(plan, plan.Patches[2], plan.IsCovered));
        Assert.Equal(
            [new TerrainLodRun(0, 12_288, false, false), new TerrainLodRun(24_576, 12_288, false, false)],
            Runs(plan, plan.Patches[3], plan.IsCovered));
        Assert.Equal(8, plan.CountRuns(plan.IsCovered));
    }

    /// <summary>
    ///     Review RULE-5, the mirror of the test above at the west and south edges, where a patch straddles the BTD as
    ///     Appalachia's do: the same L8 node at (0, 0) over an extent of cells 2 to 7, nothing admitted. The level-2 patches
    ///     hold 4, 8, 8 and 16 in-BTD cells. A run index counts from the PATCH's SW cell: in the patch at (0, 0) the inside
    ///     cells (2, 2), (3, 2), (2, 3), (3, 3) are buffer cells 10, 11, 14 and 15, two runs (61,440, 12,288) and
    ///     (86,016, 12,288); the patch at (4, 0) holds cells 8 to 15, one run (49,152, 49,152); the patch at (0, 4) cells 2,
    ///     3, 6, 7, 10, 11, 14 and 15, four runs. 36 ring cells, 73,728 triangles, 8 draws. Near miss: counting from the
    ///     clipped origin (the first in-BTD cell) gives (0, 12,288) and (24,576, 12,288) for the patch at (0, 0).
    /// </summary>
    [Fact]
    public void BuildRuns_CountsFromThePatchOriginAtTheWestAndSouthEdges()
    {
        var extent = new TerrainLodExtent(2, 2, 7, 7);
        var selection = new TerrainLodSelectionResult([new ObjectLodBlockKey(8, 0, 0)], 1);
        var camera = new Vector2(-100_000f, -100_000f);
        var plan = TerrainLodRingPlan.Build(selection, extent, camera, 4096f, Everywhere);

        Assert.False(plan.HasFoldRectangle);
        Assert.Equal(
        [
            new TerrainLodPatchKey(2, 0, 0), new TerrainLodPatchKey(2, 4, 0), new TerrainLodPatchKey(2, 0, 4),
            new TerrainLodPatchKey(2, 4, 4)
        ], plan.Patches.Select(patch => patch.Key));
        Assert.Equal([4, 8, 8, 16], plan.Patches.Select(patch => patch.InBtdCells.Count));
        Assert.Equal([(2, 2), (3, 2), (2, 3), (3, 3)], plan.Patches[0].InBtdCells);
        Assert.Equal(36, plan.RingCells);
        Assert.Equal(73_728L, plan.Triangles);

        Assert.Equal(
            [new TerrainLodRun(61_440, 12_288, false, false), new TerrainLodRun(86_016, 12_288, false, false)],
            Runs(plan, plan.Patches[0], plan.IsCovered));
        Assert.Equal([new TerrainLodRun(49_152, 49_152, false, false)], Runs(plan, plan.Patches[1], plan.IsCovered));
        Assert.Equal(
        [
            new TerrainLodRun(12_288, 12_288, false, false), new TerrainLodRun(36_864, 12_288, false, false),
            new TerrainLodRun(61_440, 12_288, false, false), new TerrainLodRun(86_016, 12_288, false, false)
        ], Runs(plan, plan.Patches[2], plan.IsCovered));
        Assert.Equal([new TerrainLodRun(0, 98_304, false, false)], Runs(plan, plan.Patches[3], plan.IsCovered));
        Assert.Equal(8, plan.CountRuns(plan.IsCovered));
    }

    /// <summary>
    ///     The admission is <c>VisibilityCylinder.ContainsCell</c> (closest point strictly inside R on both axes), clipped
    ///     to the BTD:
    ///     <list type="bullet">
    ///         <item>
    ///             Camera (2,048, 2,048), R = 65,536: cells -16 to 16 on both axes (cell 16's closest point is 63,488 away,
    ///             cell 17's 67,584), 1,089 cells; rectangle (-65,536, -65,536) to (69,632, 69,632).
    ///         </item>
    ///         <item>
    ///             Camera (0, 0) on a cell corner, R = 8 cells: cell 8's closest point is exactly 32,768 away and is
    ///             excluded (strict), so -8 to 7, 256 cells (near miss: a non-strict test admits column and row 8, 289);
    ///             the corner cell (7, 7) is admitted (near miss: a circle around the camera, 43,445 to its center, drops it).
    ///         </item>
    ///         <item>
    ///             Clipped: the same camera as the first, R = 8 cells, over an extent starting at cell 0: cells 0 to 8, 81;
    ///             rectangle (0, 0) to (36,864, 36,864), corners (0, 0) and (8, 8) (near miss: the unclipped square's
    ///             (-8, -8)).
    ///         </item>
    ///         <item>Nothing admitted: the rectangle is empty, no corner, no vertex folds.</item>
    ///     </list>
    /// </summary>
    [Fact]
    public void Admission_IsTheNearTerrainSquareInsideTheBtd()
    {
        var none = new TerrainLodSelectionResult([], 0);
        var appalachia = new TerrainLodExtent(-100, -100, 100, 100);

        var wide = TerrainLodRingPlan.Build(none, appalachia, CellZeroCenter, 65_536f, Everywhere);
        Assert.Equal(1_089, wide.FullResolutionCells);
        Assert.True(wide.IsAdmitted(16, 16));
        Assert.True(wide.IsAdmitted(-16, -16));
        Assert.False(wide.IsAdmitted(17, 0));
        Assert.False(wide.IsAdmitted(-17, 0));
        Assert.False(wide.IsAdmitted(0, 17));
        Assert.Equal(new Vector4(-65_536f, -65_536f, 69_632f, 69_632f), wide.FoldRectangle);
        Assert.Equal((-16, -16), wide.FoldCornerSw);
        Assert.Equal((16, 16), wide.FoldCornerNe);
        Assert.Empty(wide.Patches);
        Assert.Equal(0f, wide.Reach);

        var corner = TerrainLodRingPlan.Build(none, appalachia, Vector2.Zero, EightCells, Everywhere);
        Assert.Equal(256, corner.FullResolutionCells);
        Assert.False(corner.IsAdmitted(8, 0));
        Assert.False(corner.IsAdmitted(0, 8));
        Assert.False(corner.IsAdmitted(-9, 0));
        Assert.True(corner.IsAdmitted(7, 7));
        Assert.True(corner.IsAdmitted(-8, -8));
        Assert.True(corner.IsAdmitted(-8, 7));
        Assert.Equal(new Vector4(-32_768f, -32_768f, 32_768f, 32_768f), corner.FoldRectangle);
        Assert.Equal((-8, -8), corner.FoldCornerSw);
        Assert.Equal((7, 7), corner.FoldCornerNe);

        var clipped = TerrainLodRingPlan.Build(none, new TerrainLodExtent(0, 0, 63, 63), CellZeroCenter, EightCells,
            Everywhere);
        Assert.Equal(81, clipped.FullResolutionCells);
        Assert.False(clipped.IsAdmitted(-1, 0));
        Assert.Equal(new Vector4(0f, 0f, 36_864f, 36_864f), clipped.FoldRectangle);
        Assert.Equal((0, 0), clipped.FoldCornerSw);
        Assert.Equal((8, 8), clipped.FoldCornerNe);

        var far = TerrainLodRingPlan.Build(none, appalachia, new Vector2(1_000_000f, 1_000_000f), EightCells,
            Everywhere);
        Assert.False(far.HasFoldRectangle);
        Assert.Equal(TerrainLodRingPlan.EmptyFoldRectangle, far.FoldRectangle);
        Assert.Null(far.FoldCornerSw);
        Assert.Null(far.FoldCornerNe);
        Assert.False(far.FoldsVertex(0f, 0f));
        Assert.Equal(0, far.FullResolutionCells);
    }

    /// <summary>
    ///     <see cref="TerrainLodRingPlan.FoldsVertex" /> is strict on both axes (T5): on the small world's rectangle
    ///     (-32,768, -32,768) to (36,864, 36,864) a vertex on any edge, the cut line, is not folded, one float32 step
    ///     inside it is. Near miss: inclusive bounds would fold the cut line and open a slit along it.
    /// </summary>
    [Fact]
    public void FoldsVertex_IsStrictOnBothAxes()
    {
        var plan = SmallWorld(Everywhere);
        Assert.Equal(new Vector4(-32_768f, -32_768f, 36_864f, 36_864f), plan.FoldRectangle);
        Assert.True(plan.FoldsVertex(0f, 0f));
        Assert.False(plan.FoldsVertex(-32_768f, 0f));
        Assert.False(plan.FoldsVertex(36_864f, 0f));
        Assert.False(plan.FoldsVertex(0f, -32_768f));
        Assert.False(plan.FoldsVertex(0f, 36_864f));
        Assert.True(plan.FoldsVertex(MathF.BitIncrement(-32_768f), MathF.BitDecrement(36_864f)));
        Assert.False(plan.FoldsVertex(-40_000f, 0f));
    }

    /// <summary>
    ///     Revision 2a (R2-M1): the fold rectangle's SW corner cell (-8, -8) and NE corner cell (8, 8), when folded, are
    ///     runs of their own drawn from the south-west to north-east buffer, and then every triangle of every folded run
    ///     keeps a vertex strictly inside the rectangle. Near misses: revision 2's rule (every run south-east to
    ///     north-west) leaves exactly two triangles with all three vertices on the rectangle's edge, the corner quad of
    ///     each of those two cells; the south-west to north-east buffer applied to the NW (-8, 8) or SE (8, -8) corner
    ///     cell instead leaves one such triangle in each. A corner cell drawn unfolded is no corner run.
    /// </summary>
    [Fact]
    public void Corners_TakeTheSouthwestNortheastDiagonal()
    {
        var plan = SmallWorld(Everywhere);
        Assert.Equal((-8, -8), plan.FoldCornerSw);
        Assert.Equal((8, 8), plan.FoldCornerNe);
        Assert.Equal(
            [new TerrainLodRun(0, 24_576, true, true), new TerrainLodRun(24_576, 73_728, true, false)],
            Runs(plan, PatchAt(plan, 1, -8, -8), plan.IsCovered));
        Assert.Equal(
            [new TerrainLodRun(0, 6_144, true, true), new TerrainLodRun(6_144, 92_160, false, false)],
            Runs(plan, PatchAt(plan, 2, 8, 8), plan.IsCovered));
        Assert.Equal(
            [new TerrainLodRun(0, 24_576, false, false), new TerrainLodRun(24_576, 73_728, true, false)],
            Runs(plan, PatchAt(plan, 1, -8, -8), (x, y) => plan.IsCovered(x, y) && !(x == -8 && y == -8)));

        var buffers = new Dictionary<(int Level, bool SouthwestNortheast), ushort[]>();
        var cornerRuns = 0;
        var misses = 0;
        var missesAllSoutheast = 0;
        foreach (var patch in plan.Patches)
        {
            foreach (var run in Runs(plan, patch, plan.IsCovered).Where(run => run.Folded))
            {
                var level = patch.Key.BtdLevel;
                cornerRuns += run.SouthwestNortheast ? 1 : 0;
                misses += UnfoldedTriangles(plan, patch.Key, Buffer(buffers, level, run.SouthwestNortheast), run.Start,
                    run.Count);
                missesAllSoutheast += UnfoldedTriangles(plan, patch.Key, Buffer(buffers, level, false), run.Start,
                    run.Count);
            }
        }

        Assert.Equal(2, cornerRuns);
        Assert.Equal(0, misses);
        Assert.Equal(2, missesAllSoutheast);

        var (start, count) = TerrainLodIndexBuffers.CellRange(2, 0, 0);
        var northwest = new TerrainLodPatchKey(2, -8, 8);
        var southeast = new TerrainLodPatchKey(2, 8, -8);
        Assert.Equal(1, UnfoldedTriangles(plan, northwest, Buffer(buffers, 2, true), start, count));
        Assert.Equal(1, UnfoldedTriangles(plan, southeast, Buffer(buffers, 2, true), start, count));
        Assert.Equal(0, UnfoldedTriangles(plan, northwest, Buffer(buffers, 2, false), start, count));
        Assert.Equal(0, UnfoldedTriangles(plan, southeast, Buffer(buffers, 2, false), start, count));
    }

    /// <summary>
    ///     The stated limit of the corner rule (review RULE-2; BMT's own, reachable only with the camera outside the BTD,
    ///     since the admitted square is at least 8 cells wide): when the fold rectangle is one cell wide, its SW corner cell
    ///     is also its SE corner cell and its NE corner cell also its NW one, and one cell-wide diagonal cannot keep an inner
    ///     vertex in both corner quads of such a cell. Extent cells (0, -32) to (63, 31), camera at the center of cell
    ///     (-8, 0), (-30,720, 2,048), R = 8 cells: only column 0 is admitted (its closest point is 30,720 away, column 1's
    ///     34,816), rows -8 to 8 (17 cells); rectangle (0, -32,768) to (4,096, 36,864), corners (0, -8) and (0, 8). Three
    ///     L8 nodes at (0, -8), (0, 0) and (0, 8) give the level-2 patches over the column. Every folded run, from the
    ///     buffer its flag names, leaves exactly two all-edge triangles: the SE corner quad of (0, -8) (SW-SE-NE on the
    ///     south and east edges) and the NW corner quad of (0, 8) (SW-NE-NW on the west and north edges). Revision 2's
    ///     rule (every run south-east to north-west) also leaves two, the SW corner quad of (0, -8) and the NE corner quad
    ///     of (0, 8), so the corner runs neither help nor hurt here. The two triangles stay at LOD height inside the
    ///     square, one LOD quad (128 units at level 2) each.
    /// </summary>
    [Fact]
    public void Corners_OneCellWideRectangleKeepsOneEdgeTriangleAtEachEnd()
    {
        var extent = new TerrainLodExtent(0, -32, 63, 31);
        var camera = new Vector2(-30_720f, 2_048f);
        var selection = new TerrainLodSelectionResult(
            [new ObjectLodBlockKey(8, 0, -8), new ObjectLodBlockKey(8, 0, 0), new ObjectLodBlockKey(8, 0, 8)], 3);
        var plan = TerrainLodRingPlan.Build(selection, extent, camera, EightCells, Everywhere);

        Assert.Equal(17, plan.FullResolutionCells);
        Assert.Equal(new Vector4(0f, -32_768f, 4_096f, 36_864f), plan.FoldRectangle);
        Assert.Equal((0, -8), plan.FoldCornerSw);
        Assert.Equal((0, 8), plan.FoldCornerNe);

        var buffers = new Dictionary<(int Level, bool SouthwestNortheast), ushort[]>();
        var cornerRuns = 0;
        var misses = 0;
        var missesAllSoutheast = 0;
        foreach (var patch in plan.Patches)
        {
            foreach (var run in Runs(plan, patch, plan.IsCovered).Where(run => run.Folded))
            {
                var level = patch.Key.BtdLevel;
                cornerRuns += run.SouthwestNortheast ? 1 : 0;
                misses += UnfoldedTriangles(plan, patch.Key, Buffer(buffers, level, run.SouthwestNortheast), run.Start,
                    run.Count);
                missesAllSoutheast += UnfoldedTriangles(plan, patch.Key, Buffer(buffers, level, false), run.Start,
                    run.Count);
            }
        }

        Assert.Equal(2, cornerRuns);
        Assert.Equal(2, misses);
        Assert.Equal(2, missesAllSoutheast);

        // The two that remain under the corner rule: the SE corner quad of (0, -8) and the NW corner quad of (0, 8).
        var southEnd = new TerrainLodPatchKey(2, 0, -8);
        var northEnd = new TerrainLodPatchKey(2, 0, 8);
        var (start, count) = TerrainLodIndexBuffers.CellRange(2, 0, 0);
        Assert.Equal(1, UnfoldedTriangles(plan, southEnd, Buffer(buffers, 2, true), start, count));
        Assert.Equal(1, UnfoldedTriangles(plan, northEnd, Buffer(buffers, 2, true), start, count));
    }

    /// <summary>
    ///     The fold floor is the BTD header's MinHeight less 2,048 (T5, revision 2 M1; the margin Assumed): Appalachia's
    ///     -700 gives -2,748, and a MinHeight of 100 gives -1,948 (near miss: a constant -2,748). Rejected near misses
    ///     (revision 2a, R2-S3): -700 (MinHeight itself, where a vertex folded onto the lowest sample would meet the ground
    ///     it hides) and -1,724 (MinHeight - 1,024).
    /// </summary>
    [Fact]
    public void FoldFloor_IsMinHeightLessTheMargin()
    {
        Assert.Equal(2048f, TerrainLodRingPlan.FoldMargin);
        using (var appalachiaLike = new BtdFile(HeaderOnlyBtd(-700f)))
        {
            var floor = TerrainLodRingPlan.FoldFloor(appalachiaLike);
            Assert.Equal(-2_748f, floor);
            Assert.NotEqual(-700f, floor);
            Assert.NotEqual(-1_724f, floor);
        }

        using var raised = new BtdFile(HeaderOnlyBtd(100f));
        Assert.Equal(-1_948f, TerrainLodRingPlan.FoldFloor(raised));
    }

    /// <summary>
    ///     Bad input: a null predicate or a non-positive cell size is refused; a NaN render distance admits nothing (the
    ///     strict test of <c>ContainsCell</c> fails for NaN), so every in-BTD cell is a ring cell: the L4 node at (0, 0)
    ///     draws its four level-1 patches of four cells, 16 ring cells.
    /// </summary>
    [Fact]
    public void Build_RefusesBadInput()
    {
        var none = new TerrainLodSelectionResult([], 0);
        Assert.Throws<ArgumentNullException>(() =>
            TerrainLodRingPlan.Build(none, World, CellZeroCenter, EightCells, null!));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TerrainLodRingPlan.Build(none, World, CellZeroCenter, EightCells, Everywhere, 0f));

        var selection = new TerrainLodSelectionResult([new ObjectLodBlockKey(4, 0, 0)], 1);
        var nan = TerrainLodRingPlan.Build(selection, World, CellZeroCenter, float.NaN, Everywhere);
        Assert.Equal(0, nan.FullResolutionCells);
        Assert.False(nan.HasFoldRectangle);
        Assert.Equal(4, nan.PatchCountAt(1));
        Assert.Equal(16, nan.RingCells);
    }

    private static TerrainLodRingPlan SmallWorld(Func<int, int, bool> hasFullResolutionCell)
    {
        var selection = TerrainLodSelection.Select(Grid, World, CellZeroCenter, ObjectLodDistanceSettings.Default);
        return TerrainLodRingPlan.Build(selection, World, CellZeroCenter, EightCells, hasFullResolutionCell);
    }

    private static TerrainLodPlannedPatch PatchAt(TerrainLodRingPlan plan, int level, int x, int y)
    {
        var key = new TerrainLodPatchKey(level, x, y);
        return Assert.Single(plan.Patches, patch => patch.Key == key);
    }

    private static List<TerrainLodRun> Runs(TerrainLodRingPlan plan, TerrainLodPlannedPatch patch,
        Func<int, int, bool> isFolded)
    {
        var runs = new List<TerrainLodRun>();
        plan.BuildRuns(patch, isFolded, runs);
        return runs;
    }

    private static ushort[] Buffer(Dictionary<(int Level, bool SouthwestNortheast), ushort[]> buffers, int level,
        bool southwestNortheast)
    {
        if (!buffers.TryGetValue((level, southwestNortheast), out var buffer))
        {
            buffer = TerrainLodIndexBuffers.BuildCellMajor(level, southwestNortheast);
            buffers[(level, southwestNortheast)] = buffer;
        }

        return buffer;
    }

    /// <summary>The triangles of an index range none of whose vertices the fold lowers (positions from the patch grid).</summary>
    private static int UnfoldedTriangles(TerrainLodRingPlan plan, TerrainLodPatchKey key, ushort[] indices, int start,
        int count)
    {
        var grid = key.Grid(4096f);
        var misses = 0;
        for (var t = start; t < start + count; t += 3)
        {
            if (!Folds(indices[t]) && !Folds(indices[t + 1]) && !Folds(indices[t + 2]))
            {
                misses++;
            }
        }

        return misses;

        bool Folds(int vertex)
        {
            var position = grid.PositionOf(vertex, 0f);
            return plan.FoldsVertex(position.X, position.Y);
        }
    }

    private static ObjectLodSettings ParseLod(byte[] bytes)
    {
        Assert.True(ObjectLodSettings.TryParse(bytes, out var settings, out var refusal), refusal);
        return settings;
    }

    /// <summary>
    ///     A header-only Fallout 76 BTD (Read-3P, as <c>BtdFile</c>'s constructor reads it): "BTDB", version 6, the
    ///     given minimum height and a maximum of 1,000, resolution 128 x 128, one cell (1, 1) (not (0, 0): four zero
    ///     corner cells mark a Starfield file), no land textures, the per-cell height range (8 bytes) and land texture map
    ///     (32 bytes), no ground covers (the count at byte 84). Nothing past it is read.
    /// </summary>
    private static byte[] HeaderOnlyBtd(float minHeight)
    {
        var bytes = new byte[44 + 8 + 32 + 4];
        "BTDB"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 6);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(8), minHeight);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(12), 1000f);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), 128);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(20), 128);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(24), 1);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(28), 1);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(32), 1);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(36), 1);
        return bytes;
    }
}
