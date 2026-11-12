using System.Numerics;
using BethesdaMultitool.Core.WorldData.ObjectLod;
using BethesdaMultitool.Core.WorldData.TerrainLod;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.TerrainLod;

/// <summary>
///     The distant terrain's drawn set (FO76-TERRLOD 4.11, revision 2 S2, revision 2a R2-S1, R2-N3, R2-N4; BMT's own
///     streaming rule, not a claim about the game) on synthetic plans. Every plan but those of the three near-terrain
///     hand-back tests (R = 8 and 10 cells, worked out there) is built with R = 0, so no cell is admitted, nothing is
///     covered, the near-residency predicate is never asked, and every in-BTD cell is a ring cell: each patch of the
///     given nodes is planned
///     (<see cref="TerrainLodRingPlan.Build" />), and the nodes alone decide the patches (H2: an L8 node is four level-2
///     patches of 4 cells, an L16 node four level-3 patches of 8 cells, an L32 node four level-4 patches of 16 cells;
///     <see cref="TerrainLodPatchKey.PatchesOf" />). The BTD extent is cells -100 to 100. Resident patches cost 100 bytes
///     each. Every expected value is worked out by hand in the comments.
/// </summary>
public sealed class TerrainLodDrawnSetTests
{
    private const long PatchBytes = 100;

    /// <summary>R = 8 cells (32,768 units), the render distance before the increase.</summary>
    private const float EightCells = 8 * 4096f;

    /// <summary>1.25 R = 10 cells (40,960 units), the render distance after the increase.</summary>
    private const float TenCells = 10 * 4096f;

    /// <summary>The center of cell (0, 0).</summary>
    private static readonly Vector2 CellZeroCenter = new(2048f, 2048f);

    /// <summary>The center of cell (60, 0), east of every patch these tests plan.</summary>
    private static readonly Vector2 CellSixtyCenter = new(60 * 4096f + 2048f, 2048f);

    private static readonly TerrainLodExtent World = new(-100, -100, 100, 100);

    private static readonly Func<TerrainLodPatchKey, bool> NoneFailed = static _ => false;

    private static readonly Func<int, int, bool> NoneNear = static (_, _) => false;

    private static readonly Func<int, int, bool> AllNear = static (_, _) => true;

    /// <summary>
    ///     A split area while its finer patches upload. Frame 1 draws the L16 node's four level-3 patches. Frame 2 plans
    ///     the four L8 nodes inside it (16 level-2 patches); resident: the four level-3 patches, level-2 (0, 0) and (4, 0)
    ///     (two of the four inside level-3 (0, 0)), and all four inside level-3 (8, 0).
    ///     <list type="bullet">
    ///         <item>
    ///             Level-3 (0, 0): two of its four new patches are missing, so it stays drawn and pinned. Level-3 (8, 0):
    ///             all four new patches are resident, so they are drawn and it is not. Level-3 (0, 8) and (8, 8): no new
    ///             patch is resident, so they stay. Drawn: level-2 (8, 0), (12, 0), (8, 4), (12, 4), then level-3 (0, 0),
    ///             (0, 8), (8, 8). Fallbacks 3. Pending 16 - 6 = 10. Pinned: the 16 planned plus the 3 fallbacks, 19;
    ///             level-3 (8, 0) is not pinned.
    ///         </item>
    ///         <item>
    ///             Cell (1, 5) lies in level-2 (0, 4), which is not resident: level-3 (0, 0) still draws it.
    ///         </item>
    ///         <item>Frame 3, all 16 resident: the 16 level-2 patches only, nothing pending, nothing else pinned.</item>
    ///     </list>
    ///     Near misses: drawing only the resident new patches leaves a hole at cell (1, 5) (the S2 hole while new patches
    ///     upload); drawing level-2 (0, 0) and (4, 0) beside level-3 (0, 0) overlaps them; keeping level-3 (8, 0) pinned
    ///     after its area switched never lets it be evicted.
    /// </summary>
    [Fact]
    public void SplitArea_KeepsTheCoarsePatchUntilEveryFinerPatchIsResident()
    {
        var set = new TerrainLodDrawnSet();
        var coarse = Plan(CellZeroCenter, Node(16, 0, 0));
        set.Update(coarse, Resident(Key(3, 0, 0), Key(3, 8, 0), Key(3, 0, 8), Key(3, 8, 8)), NoneFailed, NoneNear);
        Assert.Equal([Key(3, 0, 0), Key(3, 8, 0), Key(3, 0, 8), Key(3, 8, 8)], DrawnKeys(set));
        Assert.Equal(0, set.PendingCount);

        var fine = Plan(CellZeroCenter, Node(8, 0, 0), Node(8, 8, 0), Node(8, 0, 8), Node(8, 8, 8));
        Assert.Equal(16, fine.Patches.Count);
        set.Update(fine, Resident(Key(3, 0, 0), Key(3, 8, 0), Key(3, 0, 8), Key(3, 8, 8),
            Key(2, 0, 0), Key(2, 4, 0),
            Key(2, 8, 0), Key(2, 12, 0), Key(2, 8, 4), Key(2, 12, 4)), NoneFailed, NoneNear);

        Assert.Equal(
            [
                Key(2, 8, 0), Key(2, 12, 0), Key(2, 8, 4), Key(2, 12, 4),
                Key(3, 0, 0), Key(3, 0, 8), Key(3, 8, 8)
            ],
            DrawnKeys(set));
        Assert.Equal(3, set.FallbackCount);
        Assert.Equal(10, set.PendingCount);
        Assert.True(set.DrawsCell(1, 5));
        AssertNoOverlap(set);
        Assert.Equal(19, set.Pinned.Count);
        Assert.Contains(Key(3, 0, 0), set.Pinned);
        Assert.Contains(Key(2, 0, 4), set.Pinned);
        Assert.DoesNotContain(Key(3, 8, 0), set.Pinned);

        var all = new List<TerrainLodPatchKey>();
        foreach (var patch in fine.Patches)
        {
            all.Add(patch.Key);
        }

        all.AddRange([Key(3, 0, 0), Key(3, 8, 0), Key(3, 0, 8), Key(3, 8, 8)]);
        set.Update(fine, Resident([.. all]), NoneFailed, NoneNear);
        Assert.Equal(16, set.Drawn.Count);
        Assert.Equal(2, Assert.Single(DistinctLevels(set)));
        Assert.Equal(0, set.FallbackCount);
        Assert.Equal(0, set.PendingCount);
        Assert.Equal(16, set.Pinned.Count);
        AssertNoOverlap(set);
    }

    /// <summary>
    ///     A merge area while its coarser patch uploads. Frame 1 draws the 16 level-2 patches of the four L8 nodes. Frame
    ///     2 plans the L16 node over them (four level-3 patches); resident: the 16 level-2 patches and level-3 (8, 0).
    ///     <list type="bullet">
    ///         <item>
    ///             Level-3 (8, 0) is resident: it is drawn and the four level-2 patches inside it are not. Level-3 (0, 0),
    ///             (0, 8) and (8, 8) are not: each is replaced by the four level-2 patches drawn last frame inside it.
    ///             Drawn: 12 level-2 patches and level-3 (8, 0), 13. Fallbacks 12. Pending 3.
    ///         </item>
    ///     </list>
    ///     Near misses: drawing level-3 (8, 0) and the level-2 patches inside it overlaps them; dropping last frame's
    ///     patches over the missing level-3 patches leaves a hole at cell (1, 1).
    /// </summary>
    [Fact]
    public void MergeArea_KeepsTheFinerPatchesUntilTheCoarsePatchIsResident()
    {
        var set = new TerrainLodDrawnSet();
        var fine = Plan(CellZeroCenter, Node(8, 0, 0), Node(8, 8, 0), Node(8, 0, 8), Node(8, 8, 8));
        var fineKeys = new List<TerrainLodPatchKey>();
        foreach (var patch in fine.Patches)
        {
            fineKeys.Add(patch.Key);
        }

        set.Update(fine, Resident([.. fineKeys]), NoneFailed, NoneNear);
        Assert.Equal(16, set.Drawn.Count);

        var coarse = Plan(CellZeroCenter, Node(16, 0, 0));
        set.Update(coarse, Resident([.. fineKeys, Key(3, 8, 0)]), NoneFailed, NoneNear);

        Assert.Equal(13, set.Drawn.Count);
        Assert.Equal(12, set.DrawnCountAt(2));
        Assert.Equal(1, set.DrawnCountAt(3));
        Assert.Contains(Key(3, 8, 0), DrawnKeys(set));
        Assert.DoesNotContain(Key(2, 8, 0), DrawnKeys(set));
        Assert.Contains(Key(2, 0, 0), DrawnKeys(set));
        Assert.Equal(12, set.FallbackCount);
        Assert.Equal(3, set.PendingCount);
        Assert.True(set.DrawsCell(1, 1));
        Assert.True(set.DrawsCell(9, 1));
        AssertNoOverlap(set);
    }

    /// <summary>
    ///     An area with nothing resident is empty, and <see cref="TerrainLodDrawnSet.DrawsCell" /> says so. A fresh set
    ///     plans the L16 nodes at (0, 0) and (96, 0); resident: level-3 (8, 0) and level-3 (96, 0) only.
    ///     <list type="bullet">
    ///         <item>
    ///             Planned: the four level-3 patches of (0, 0), and level-3 (96, 0) and (96, 8); level-3 (104, 0) and
    ///             (104, 8) hold no in-BTD cell (cells 104 to 111, the BTD ends at 100) and are not planned. Drawn:
    ///             level-3 (8, 0) and (96, 0). Pending 6 - 2 = 4. No fallbacks (nothing was drawn before).
    ///         </item>
    ///         <item>
    ///             Cell (0, 0) lies in level-3 (0, 0), planned but not resident: false. Cells (8, 0) and (15, 7) lie in
    ///             level-3 (8, 0): true. Cell (16, 0) lies in no drawn patch: false.
    ///         </item>
    ///         <item>
    ///             Level-3 (96, 0) spans cells 96 to 103, the BTD ends at 100: cell (100, 0) true, cell (101, 0) false (a
    ///             patch never draws a cell outside the BTD, T6).
    ///         </item>
    ///     </list>
    ///     Near misses: answering from the plan (cell (0, 0) true, so the near terrain would drop an exit-margin cell that
    ///     nothing else draws); testing the patch square only (cell (101, 0) true).
    /// </summary>
    [Fact]
    public void DrawsCell_IsFalseWhereNoDrawnPatchDrawsTheCell()
    {
        var set = new TerrainLodDrawnSet();
        Assert.False(set.DrawsCell(0, 0));

        var plan = Plan(CellZeroCenter, Node(16, 0, 0), Node(16, 96, 0));
        set.Update(plan, Resident(Key(3, 8, 0), Key(3, 96, 0)), NoneFailed, NoneNear);

        Assert.Equal(6, plan.Patches.Count);
        Assert.Equal([Key(3, 8, 0), Key(3, 96, 0)], DrawnKeys(set));
        Assert.Equal(4, set.PendingCount);
        Assert.Equal(0, set.FallbackCount);
        Assert.False(set.DrawsCell(0, 0));
        Assert.True(set.DrawsCell(8, 0));
        Assert.True(set.DrawsCell(15, 7));
        Assert.False(set.DrawsCell(16, 0));
        Assert.True(set.DrawsCell(100, 0));
        Assert.False(set.DrawsCell(101, 0));
    }

    /// <summary>
    ///     The reach covers the drawn set, fallbacks included (T7, R2-N3). Frame 1 draws the L32 node's four level-4
    ///     patches (cells 0 to 31), camera at the center of cell (0, 0). Frame 2 plans only the L8 node at (0, 0) (level-2
    ///     patches over cells 0 to 7), none resident: level-4 (0, 0) contains them and stays drawn; the other three
    ///     level-4 patches overlap no planned patch and drop.
    ///     <list type="bullet">
    ///         <item>
    ///             The plan's reach: corner (8, 8) cells, 32,768 - 2,048 = 30,720 on both axes, 30,720 x sqrt 2 =
    ///             43,444.64.
    ///         </item>
    ///         <item>
    ///             The drawn set's reach: level-4 (0, 0)'s corner (16, 16), 65,536 - 2,048 = 63,488 on both axes, 63,488 x
    ///             sqrt 2 = 89,785.59.
    ///         </item>
    ///     </list>
    ///     Near miss: the plan's reach, 43,444.64: the far plane would clip the fallback patch still on screen.
    /// </summary>
    [Fact]
    public void Reach_IsTheFarthestCornerOfTheDrawnSet()
    {
        var set = new TerrainLodDrawnSet();
        Assert.Equal(0f, set.Reach);
        var wide = Plan(CellZeroCenter, Node(32, 0, 0));
        set.Update(wide, Resident(Key(4, 0, 0), Key(4, 16, 0), Key(4, 0, 16), Key(4, 16, 16)), NoneFailed, NoneNear);
        Assert.Equal((float)Math.Sqrt(2.0 * 129_024.0 * 129_024.0), set.Reach);

        var narrow = Plan(CellZeroCenter, Node(8, 0, 0));
        set.Update(narrow, Resident(Key(4, 0, 0), Key(4, 16, 0), Key(4, 0, 16), Key(4, 16, 16)), NoneFailed, NoneNear);

        Assert.Equal([Key(4, 0, 0)], DrawnKeys(set));
        Assert.Equal((float)Math.Sqrt(2.0 * 30_720.0 * 30_720.0), narrow.Reach);
        Assert.Equal((float)Math.Sqrt(2.0 * 63_488.0 * 63_488.0), set.Reach);
        Assert.True(set.Reach > narrow.Reach);
    }

    /// <summary>
    ///     Eviction skips pinned patches and goes farthest first. Camera at the center of cell (60, 0). Frames as in the
    ///     split test; frame 2's resident set also holds level-2 (20, 0) and (40, 0), planned by nobody: 12 patches, 1,200
    ///     bytes, cap 1,050.
    ///     <list type="bullet">
    ///         <item>
    ///             Not pinned: level-3 (8, 0) (its area switched), level-2 (20, 0) and (40, 0). Squared distances of the
    ///             patch centers from (247,808, 2,048): level-3 (8, 0) at (49,152, 16,384): 198,656² + 14,336² =
    ///             39,669,727,232; level-2 (20, 0) at (90,112, 8,192): 157,696² + 6,144² = 24,905,777,152; level-2 (40, 0)
    ///             at (172,032, 8,192): 75,776² + 6,144² = 5,779,750,912.
    ///         </item>
    ///         <item>
    ///             Farthest first: level-3 (8, 0) (1,100 left, still over), level-2 (20, 0) (1,000, at or below the cap):
    ///             stop. No pinned overflow.
    ///         </item>
    ///     </list>
    ///     Near misses: a policy that ignores pins evicts level-2 (0, 0) first (center (8,192, 8,192),
    ///     239,616² + 6,144² = 57,453,576,192, the farthest resident patch, planned and so pinned), or the fallback
    ///     level-3 (0, 0) (53,762,588,672); nearest first evicts level-2 (40, 0); evicting past the cap takes all three.
    /// </summary>
    [Fact]
    public void SelectEvictions_SkipsPinnedPatchesAndGoesFarthestFirst()
    {
        var set = SplitAreaAtCellSixty(out var resident);
        Assert.Equal(12, resident.Count);

        var evictions = set.SelectEvictions(resident, 1_050, out var firstPinnedOverflow);

        Assert.Equal([Key(3, 8, 0), Key(2, 20, 0)], evictions);
        Assert.False(firstPinnedOverflow);
        Assert.Empty(set.SelectEvictions(resident, 1_200, out _));
    }

    /// <summary>
    ///     When the pinned patches alone pass the cap, nothing pinned is evicted and that is reported once per world load
    ///     (R2-N4). The frames of the eviction test with a cap of 500: the three patches that are not pinned go, farthest
    ///     first (level-3 (8, 0), level-2 (20, 0), level-2 (40, 0)); 900 bytes stay, all pinned: reported. The next frame
    ///     (the three gone): nothing to evict, not reported again. After <see cref="TerrainLodDrawnSet.Reset" /> (a world
    ///     load) and a frame with only the six resident planned patches (600 bytes, all pinned): reported again.
    ///     Near misses: evicting pinned patches to meet the cap; reporting every frame; never re-arming on a world load.
    /// </summary>
    [Fact]
    public void SelectEvictions_KeepsEveryPinnedPatchPastTheCap_AndReportsOncePerLoad()
    {
        var set = SplitAreaAtCellSixty(out var resident);

        var evictions = set.SelectEvictions(resident, 500, out var first);
        Assert.Equal([Key(3, 8, 0), Key(2, 20, 0), Key(2, 40, 0)], evictions);
        Assert.True(first);
        foreach (var key in evictions)
        {
            Assert.DoesNotContain(key, set.Pinned);
            resident.Remove(key);
        }

        Assert.Empty(set.SelectEvictions(resident, 500, out var again));
        Assert.False(again);

        set.Reset();
        var fine = Plan(CellSixtyCenter, Node(8, 0, 0), Node(8, 8, 0), Node(8, 0, 8), Node(8, 8, 8));
        var planned = Resident(Key(2, 0, 0), Key(2, 4, 0), Key(2, 8, 0), Key(2, 12, 0), Key(2, 8, 4), Key(2, 12, 4));
        set.Update(fine, planned, NoneFailed, NoneNear);
        Assert.Empty(set.SelectEvictions(planned, 500, out var afterReload));
        Assert.True(afterReload);
    }

    /// <summary>
    ///     Builds start nearest first, at most two in flight. Camera at the center of cell (60, 0); the L16 node at (0, 0)
    ///     planned, level-3 (8, 0) resident. Squared center distances: level-3 (8, 8) at (49,152, 49,152):
    ///     198,656² + 47,104² = 41,682,993,152; level-3 (0, 0) at (16,384, 16,384): 231,424² + 14,336² = 53,762,588,672;
    ///     level-3 (0, 8) at (16,384, 49,152): 231,424² + 47,104² = 55,775,854,592.
    ///     <list type="bullet">
    ///         <item>None in flight: (8, 8), (0, 0). One in flight: (8, 8). Two: none.</item>
    ///         <item>Level-3 (8, 8) unavailable (building, waiting to upload, or failed): (0, 0), (0, 8).</item>
    ///     </list>
    ///     Near misses: plan order starts (0, 0) and (0, 8); farthest first starts (0, 8) and (0, 0); ignoring the
    ///     builds in flight starts two with one running.
    /// </summary>
    [Fact]
    public void BuildOrder_IsNearestFirstWithAtMostTwoInFlight()
    {
        var set = new TerrainLodDrawnSet();
        Assert.Empty(set.BuildOrder(Resident(), NoneFailed, 0));

        var plan = Plan(CellSixtyCenter, Node(16, 0, 0));
        var resident = Resident(Key(3, 8, 0));
        set.Update(plan, resident, NoneFailed, NoneNear);

        Assert.Equal([Key(3, 8, 8), Key(3, 0, 0)], set.BuildOrder(resident, NoneFailed, 0));
        Assert.Equal([Key(3, 8, 8)], set.BuildOrder(resident, NoneFailed, 1));
        Assert.Empty(set.BuildOrder(resident, NoneFailed, 2));
        Assert.Equal([Key(3, 0, 0), Key(3, 0, 8)], set.BuildOrder(resident, key => key == Key(3, 8, 8), 0));
    }

    /// <summary>
    ///     A patch whose build failed is never pending, so the capture gate does not wait for it forever, and it does not
    ///     release last frame's patches over its area: frame 1 draws the L16 node's four level-3 patches, frame 2 plans
    ///     the L8 node at (0, 0) with level-2 (0, 0), (4, 0) and (0, 4) resident and level-2 (4, 4) failed. Pending 0;
    ///     level-3 (0, 0) stays drawn (an area switches only when every new patch is resident).
    ///     Near misses: counting the failed patch as pending (1, the gate never settles); switching the area with a
    ///     patch missing (a permanent hole over cells 4 to 7 of rows 4 to 7).
    /// </summary>
    [Fact]
    public void FailedPatch_IsNotPending_AndKeepsItsAreaDrawn()
    {
        var set = new TerrainLodDrawnSet();
        set.Update(Plan(CellZeroCenter, Node(16, 0, 0)),
            Resident(Key(3, 0, 0), Key(3, 8, 0), Key(3, 0, 8), Key(3, 8, 8)), NoneFailed, NoneNear);

        var plan = Plan(CellZeroCenter, Node(8, 0, 0));
        set.Update(plan, Resident(Key(3, 0, 0), Key(2, 0, 0), Key(2, 4, 0), Key(2, 0, 4)),
            key => key == Key(2, 4, 4), NoneNear);

        Assert.Equal(0, set.PendingCount);
        Assert.Equal([Key(3, 0, 0)], DrawnKeys(set));
        Assert.True(set.DrawsCell(5, 5));
    }

    /// <summary>
    ///     A render-distance increase hands cells to a near terrain that has not built them: last frame's patch stays
    ///     drawn until the near terrain holds its covered cells (the exit margin's mirror, BMT's own). Camera at the center
    ///     of cell (0, 0), every BTD cell with a full-resolution cell; one L4 node at (8, 0), whose four level-1 patches
    ///     (2 cells) are (8, 0), (10, 0), (8, 2) and (10, 2), cells 8 to 11 by 0 to 3.
    ///     <list type="bullet">
    ///         <item>
    ///             R = 8 cells: a cell is admitted when its nearest point lies strictly within 32,768 of the camera on
    ///             both axes, so columns -8 to 8 (column 8: 32,768 - 2,048 = 30,720; column 9: 34,816). Every patch holds
    ///             a ring cell (column 9 or 11): all four planned, resident and drawn.
    ///         </item>
    ///         <item>
    ///             1.25 R = 10 cells: columns -10 to 10 are admitted (column 10: 38,912; column 11: 43,008). Level-1 (8, 0)
    ///             and (8, 2) hold only covered cells and touch no ring cell (column 10 and rows -1 and 4 are covered):
    ///             not planned, and no planned patch overlaps them. (10, 0) and (10, 2) hold column 11: planned.
    ///         </item>
    ///         <item>
    ///             The near terrain holds none of it: (8, 0) and (8, 2) stay drawn as fallbacks (2), nothing pending,
    ///             4 pinned, cell (9, 1) drawn. Then it holds every cell but (9, 3): (8, 0) drops, (8, 2) stays (1
    ///             fallback, 3 pinned). Then every cell: only the two planned patches.
    ///         </item>
    ///     </list>
    ///     Near misses: today's rule drops (8, 0) and (8, 2) at once and cells 8 and 9 of rows 0 to 3 show sky; dropping
    ///     a patch once any one of its cells is held leaves (9, 3) to nobody; keeping it after every cell is held keeps it
    ///     pinned for ever.
    /// </summary>
    [Fact]
    public void RenderDistanceIncrease_KeepsTheHandedBackPatchUntilTheNearTerrainHoldsItsCells()
    {
        var set = new TerrainLodDrawnSet();
        var keys = new[] { Key(1, 8, 0), Key(1, 10, 0), Key(1, 8, 2), Key(1, 10, 2) };
        var before = PlanWithin(CellZeroCenter, EightCells, Node(4, 8, 0));
        Assert.Equal(4, before.Patches.Count);
        set.Update(before, Resident(keys), NoneFailed, NoneNear);
        Assert.Equal(4, set.Drawn.Count);

        var after = PlanWithin(CellZeroCenter, TenCells, Node(4, 8, 0));
        Assert.Equal(2, after.Patches.Count);
        Assert.True(after.IsCovered(9, 3));
        set.Update(after, Resident(keys), NoneFailed, NoneNear);

        Assert.Equal([Key(1, 8, 0), Key(1, 10, 0), Key(1, 8, 2), Key(1, 10, 2)], DrawnKeys(set));
        Assert.Equal(2, set.FallbackCount);
        Assert.Equal(0, set.PendingCount);
        Assert.Equal(4, set.Pinned.Count);
        Assert.True(set.DrawsCell(9, 1));
        AssertNoOverlap(set);

        set.Update(after, Resident(keys), NoneFailed, static (x, y) => !(x == 9 && y == 3));
        Assert.Equal([Key(1, 10, 0), Key(1, 8, 2), Key(1, 10, 2)], DrawnKeys(set));
        Assert.Equal(1, set.FallbackCount);
        Assert.Equal(3, set.Pinned.Count);
        Assert.DoesNotContain(Key(1, 8, 0), set.Pinned);
        Assert.False(set.DrawsCell(9, 1));
        Assert.True(set.DrawsCell(9, 3));

        set.Update(after, Resident(keys), NoneFailed, AllNear);
        Assert.Equal([Key(1, 10, 0), Key(1, 10, 2)], DrawnKeys(set));
        Assert.Equal(0, set.FallbackCount);
        Assert.Equal(2, set.Pinned.Count);
    }

    /// <summary>
    ///     The increase of the test above with level-1 (8, 0) no longer resident (evicted or its upload abandoned): a
    ///     fallback is only a patch still resident, so nothing draws its cells, and a kept fallback folds against the NEW
    ///     plan. Frame 1 at R = 8 cells draws the four level-1 patches; frame 2 at 1.25 R = 10 cells, resident: all but
    ///     (8, 0), the near terrain holding nothing.
    ///     <list type="bullet">
    ///         <item>
    ///             Last frame's (8, 0) is not resident: no fallback. (8, 2) overlaps no planned patch and the near terrain
    ///             holds none of its covered cells: kept. Drawn (10, 0), (8, 2), (10, 2); fallbacks 1; pinned 3; nothing
    ///             pending (the planned (10, 0) and (10, 2) are resident). Cells (9, 1) and (8, 0): false. Cell (9, 3): true.
    ///         </item>
    ///         <item>
    ///             The fold class of the kept (8, 2), its runs built against the R = 10 plan with the renderer's predicate
    ///             (covered and held by the near terrain, <c>TerrainLodRenderer12.Render</c>) once the near terrain holds
    ///             every cell but (9, 3): cells (8, 2), (9, 2), (8, 3) are admitted (column 9: 34,816 &lt; 40,960) and
    ///             held, (9, 3) is not held. The fold corners are (-10, -10) and (10, 10), outside the patch. Cell-major
    ///             runs at 24,576 indices a level-1 cell: (0, 73,728, folded) and (73,728, 24,576, unfolded).
    ///         </item>
    ///     </list>
    ///     Near misses: keeping a patch that is no longer resident (DrawsCell (9, 1) true while the renderer skips it, so
    ///     neither terrain draws the cell). The runs check A's <c>BuildRuns</c> on a kept fallback under the stated
    ///     predicate, built here, and do not exercise the renderer: its own predicate and plan (folding against last
    ///     frame's R = 8 plan would give four one-cell runs; folding every covered cell one folded run, a pit at (9, 3))
    ///     are pinned by <c>TerrainLodRendererSourceContractTests.RenderFoldsCoveredCellsTheNearTerrainHoldsAgainstThisFramesPlan</c>.
    /// </summary>
    [Fact]
    public void RenderDistanceIncrease_DropsAPreviousPatchNoLongerResident_AndFoldsAKeptOneAgainstTheNewPlan()
    {
        var set = new TerrainLodDrawnSet();
        var keys = new[] { Key(1, 8, 0), Key(1, 10, 0), Key(1, 8, 2), Key(1, 10, 2) };
        set.Update(PlanWithin(CellZeroCenter, EightCells, Node(4, 8, 0)), Resident(keys), NoneFailed, NoneNear);
        Assert.Equal(4, set.Drawn.Count);

        var after = PlanWithin(CellZeroCenter, TenCells, Node(4, 8, 0));
        set.Update(after, Resident(Key(1, 10, 0), Key(1, 8, 2), Key(1, 10, 2)), NoneFailed, NoneNear);

        Assert.Equal([Key(1, 10, 0), Key(1, 8, 2), Key(1, 10, 2)], DrawnKeys(set));
        Assert.Equal(1, set.FallbackCount);
        Assert.Equal(0, set.PendingCount);
        Assert.Equal(3, set.Pinned.Count);
        Assert.DoesNotContain(Key(1, 8, 0), set.Pinned);
        Assert.False(set.DrawsCell(9, 1));
        Assert.False(set.DrawsCell(8, 0));
        Assert.True(set.DrawsCell(9, 3));
        AssertNoOverlap(set);

        Func<int, int, bool> heldButNineThree = static (x, y) => !(x == 9 && y == 3);
        var kept = Assert.Single(set.Drawn, patch => patch.Key == Key(1, 8, 2));
        var runs = new List<TerrainLodRun>();
        after.BuildRuns(kept, (x, y) => after.IsCovered(x, y) && heldButNineThree(x, y), runs);
        Assert.Equal(
            [new TerrainLodRun(0, 73_728, true, false), new TerrainLodRun(73_728, 24_576, false, false)],
            runs);
    }

    /// <summary>
    ///     A split area whose finer patches are all resident still waits for the near terrain over the covered cells none
    ///     of them draws. Camera at the center of cell (0, 0). Frame 1, R = 8 cells: the L8 node at (8, 0), level-2
    ///     patches (8, 0), (12, 0), (8, 4) and (12, 4) (4 cells), each holding ring cells: all drawn. Frame 2, R = 10
    ///     cells: the four L4 nodes over the same square; their level-1 patches in column 8 hold only covered cells and
    ///     touch no ring cell (not planned), those in columns 10, 12 and 14 hold ring cells (12 planned, all resident).
    ///     <list type="bullet">
    ///         <item>
    ///             Level-2 (12, 0) and (12, 4) hold no covered cell: they switch to their eight level-1 patches. Level-2
    ///             (8, 0) and (8, 4) hold covered cells in columns 8 and 9 that no planned patch draws, none held by the
    ///             near terrain: both stay, their level-1 patches in column 10 wait. Drawn 8 + 2, fallbacks 2, none pending.
    ///         </item>
    ///         <item>
    ///             The near terrain then holds columns 8 and 9 of rows 0 to 3: level-2 (8, 0) switches to (10, 0) and
    ///             (10, 2); (8, 4) stays. Drawn 11, fallbacks 1; cell (9, 1) is the near terrain's alone.
    ///         </item>
    ///     </list>
    ///     Near miss: switching on the finer patches alone leaves columns 8 and 9 to a near terrain that has not built them
    ///     (cell (9, 1) not drawn in frame 2).
    /// </summary>
    [Fact]
    public void SplitArea_WaitsForTheNearTerrainOverTheCoveredCellsNoFinerPatchDraws()
    {
        var set = new TerrainLodDrawnSet();
        var coarseKeys = new[] { Key(2, 8, 0), Key(2, 12, 0), Key(2, 8, 4), Key(2, 12, 4) };
        set.Update(PlanWithin(CellZeroCenter, EightCells, Node(8, 8, 0)), Resident(coarseKeys), NoneFailed, NoneNear);
        Assert.Equal(4, set.Drawn.Count);

        var fine = PlanWithin(CellZeroCenter, TenCells, Node(4, 8, 0), Node(4, 12, 0), Node(4, 8, 4), Node(4, 12, 4));
        Assert.Equal(12, fine.Patches.Count);
        var all = new List<TerrainLodPatchKey>(coarseKeys);
        foreach (var patch in fine.Patches)
        {
            all.Add(patch.Key);
        }

        set.Update(fine, Resident([.. all]), NoneFailed, NoneNear);
        Assert.Equal(10, set.Drawn.Count);
        Assert.Equal(8, set.DrawnCountAt(1));
        Assert.Equal(2, set.DrawnCountAt(2));
        Assert.Contains(Key(2, 8, 0), DrawnKeys(set));
        Assert.DoesNotContain(Key(1, 10, 0), DrawnKeys(set));
        Assert.Equal(2, set.FallbackCount);
        Assert.Equal(0, set.PendingCount);
        Assert.True(set.DrawsCell(9, 1));
        AssertNoOverlap(set);

        set.Update(fine, Resident([.. all]), NoneFailed, static (x, y) => x is 8 or 9 && y is >= 0 and <= 3);
        Assert.Equal(11, set.Drawn.Count);
        Assert.Contains(Key(1, 10, 0), DrawnKeys(set));
        Assert.Contains(Key(1, 10, 2), DrawnKeys(set));
        Assert.Contains(Key(2, 8, 4), DrawnKeys(set));
        Assert.DoesNotContain(Key(2, 8, 0), DrawnKeys(set));
        Assert.Equal(1, set.FallbackCount);
        Assert.False(set.DrawsCell(9, 1));
        Assert.True(set.DrawsCell(9, 5));
        AssertNoOverlap(set);
    }

    /// <summary>
    ///     The two frames of the split test with the camera at the center of cell (60, 0), and level-2 (20, 0) and (40, 0)
    ///     also resident. Every resident patch costs <see cref="PatchBytes" />.
    /// </summary>
    private static TerrainLodDrawnSet SplitAreaAtCellSixty(out Dictionary<TerrainLodPatchKey, long> resident)
    {
        var set = new TerrainLodDrawnSet();
        set.Update(Plan(CellSixtyCenter, Node(16, 0, 0)),
            Resident(Key(3, 0, 0), Key(3, 8, 0), Key(3, 0, 8), Key(3, 8, 8)), NoneFailed, NoneNear);
        var fine = Plan(CellSixtyCenter, Node(8, 0, 0), Node(8, 8, 0), Node(8, 0, 8), Node(8, 8, 8));
        resident = Resident(Key(3, 0, 0), Key(3, 8, 0), Key(3, 0, 8), Key(3, 8, 8),
            Key(2, 0, 0), Key(2, 4, 0),
            Key(2, 8, 0), Key(2, 12, 0), Key(2, 8, 4), Key(2, 12, 4),
            Key(2, 20, 0), Key(2, 40, 0));
        set.Update(fine, resident, NoneFailed, NoneNear);
        Assert.Equal(19, set.Pinned.Count);
        Assert.DoesNotContain(Key(3, 8, 0), set.Pinned);
        return set;
    }

    private static TerrainLodRingPlan Plan(Vector2 camera, params ObjectLodBlockKey[] nodes)
    {
        // R = 0: no cell is admitted (TerrainLodRingPlan.PlanAdmission), so every patch with an in-BTD cell is planned.
        return TerrainLodRingPlan.Build(new TerrainLodSelectionResult(nodes, 0), World, camera, 0f,
            static (_, _) => true);
    }

    private static TerrainLodRingPlan PlanWithin(Vector2 camera, float renderDistance, params ObjectLodBlockKey[] nodes)
    {
        // Every in-BTD cell has a full-resolution cell, so every admitted cell is covered.
        return TerrainLodRingPlan.Build(new TerrainLodSelectionResult(nodes, 0), World, camera, renderDistance,
            static (_, _) => true);
    }

    private static ObjectLodBlockKey Node(int level, int x, int y)
    {
        return new ObjectLodBlockKey(level, x, y);
    }

    private static TerrainLodPatchKey Key(int btdLevel, int x, int y)
    {
        return new TerrainLodPatchKey(btdLevel, x, y);
    }

    private static Dictionary<TerrainLodPatchKey, long> Resident(params TerrainLodPatchKey[] keys)
    {
        var resident = new Dictionary<TerrainLodPatchKey, long>();
        foreach (var key in keys)
        {
            resident[key] = PatchBytes;
        }

        return resident;
    }

    private static List<TerrainLodPatchKey> DrawnKeys(TerrainLodDrawnSet set)
    {
        var keys = new List<TerrainLodPatchKey>();
        foreach (var patch in set.Drawn)
        {
            keys.Add(patch.Key);
        }

        return keys;
    }

    private static List<int> DistinctLevels(TerrainLodDrawnSet set)
    {
        var levels = new List<int>();
        foreach (var patch in set.Drawn)
        {
            if (!levels.Contains(patch.Key.BtdLevel))
            {
                levels.Add(patch.Key.BtdLevel);
            }
        }

        return levels;
    }

    /// <summary>No two drawn patches share a cell (an old and a new patch over one area would).</summary>
    private static void AssertNoOverlap(TerrainLodDrawnSet set)
    {
        var drawn = set.Drawn;
        for (var a = 0; a < drawn.Count; a++)
        {
            for (var b = a + 1; b < drawn.Count; b++)
            {
                var p = drawn[a].Key;
                var q = drawn[b].Key;
                var overlaps = p.SwCellX < q.SwCellX + q.CellsPerSide && q.SwCellX < p.SwCellX + p.CellsPerSide &&
                               p.SwCellY < q.SwCellY + q.CellsPerSide && q.SwCellY < p.SwCellY + p.CellsPerSide;
                Assert.False(overlaps, $"drawn patches {p} and {q} overlap");
            }
        }
    }
}
