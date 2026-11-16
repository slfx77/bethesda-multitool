using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.WorldData.TerrainClipmap;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.TerrainClipmap;

/// <summary>
///     The residency of one set of grids (design r2 3.1, 5.3, 5.5, 5.6, D8, D13; addendum B3.2, B8, E1; part B, C3):
///     the strip planner, the wrap split and the ring-sized bands, the release rule (no drawn level is ever torn), the
///     nest-checked switch, the pending count, and the order in which a change of the level-0 width keeps the ground
///     drawn. Synthetic values only (Appalachia's .lod and resolution,
///     <see cref="TerrainClipmapLayoutTests.Appalachia" />). Literals: design 5.5's tables and its incremental-refill
///     vector, and hand arithmetic in each comment (snap: C = floor((cam / 512 - o) / step + 0.5) x step + o; texel
///     origin (16 C + 12,864 - W / 2 x 2^L) / 2^L; rows a band: 57,856 / the 256-aligned pitch, the minimum ring's
///     plane limit).
/// </summary>
public sealed class TerrainClipmapResidencyTests
{
    private const TerrainClipmapAxis X = TerrainClipmapAxis.X;

    private const TerrainClipmapAxis Y = TerrainClipmapAxis.Y;

    // Part B, C3 step (2): the draw switches to the game-width set and the wider set retires, in one frame.
    private const TerrainClipmapWidthActions StepDownSwitch =
        TerrainClipmapWidthActions.SwitchToGameWidthSet | TerrainClipmapWidthActions.RetireDrawnWiderSet;

    // Design 5.5, cell (0, 0) center: centers (4, 4), (8, 0), (0, 8), (-16, -8), (16, 24).
    private static readonly int[] CellZeroX = [4, 8, 0, -16, 16];

    private static readonly int[] CellZeroY = [4, 0, 8, -8, 24];

    // Design 5.5's incremental-refill vector (third camera, (5,048, 2,048)): level 0 refills texels x 13,440..13,567,
    // texture columns 128..255, over rows 12,416..13,439, which wrap at 13,312 (texture rows 128..1,023, then 0..127).
    // A band of 128 texels holds up to 226 rows (pitch 256: 57,856 / 256): the 896 rows before the wrap are 226, 226,
    // 226 and 218 (texture rows 128, 354, 580, 806), the 128 after it one band.
    private static readonly TerrainClipmapBand[] ThirdCameraBands =
    [
        new(0, 13440, 12416, 128, 226, 128, 128),
        new(0, 13440, 12642, 128, 226, 128, 354),
        new(0, 13440, 12868, 128, 226, 128, 580),
        new(0, 13440, 13094, 128, 218, 128, 806),
        new(0, 13440, 13312, 128, 128, 128, 0)
    ];

    private static readonly int[] HeldAt2048 = [0, 2, 3, 4];

    /// <summary>
    ///     The first plan refills every level whole: each level's bands cover its target window's texels exactly once
    ///     and every texture position exactly once, every band fits the ring's planned request, and no level switches
    ///     until every level is ready (the first generation switches all at once). Level 0 at (2,048, 2,048) wraps at
    ///     texel 13,312 on both axes, so its window splits into 896 + 128 a side: four rectangles. 896 x 896 is 28
    ///     bands of 32 rows (pitch 1,792: 57,856 / 1,792 = 32.3), 128 x 896 is 4 (226, 226, 226, 218), 896 x 128 is 4
    ///     and 128 x 128 one: 37 bands. Bands are served coarsest level first, so level 0's last band is the last.
    ///     Near misses: a band crossing the wrap (one 1,024-wide rectangle); a level switched alone (levels 1 to 4
    ///     drawn with level 0 missing); the pending count 0 before the switch.
    /// </summary>
    [Fact]
    public void FirstPlan_RefillsEveryLevelWhole_AndSwitchesAllAtOnce()
    {
        var residency = new TerrainClipmapResidency(TerrainClipmapLayoutTests.Appalachia());

        Assert.True(residency.Plan(2048.0, 2048.0));
        var bands = Drain(residency, keepLast: true);
        for (var level = 0; level < 5; level++)
        {
            AssertCoversTheWindowOnce(residency, bands, level, 1024);
            Assert.True(residency.IsFullRefill(level));
        }

        Assert.Equal(37, bands.Count(band => band.Level == 0));
        Assert.Equal(new TerrainClipmapBand(0, 12416, 12416, 896, 32, 128, 128), bands.First(band => band.Level == 0));
        Assert.Equal(4, bands[0].Level);
        Assert.All(bands, band => Assert.True(band.StagingBytes <= TerrainClipmapMemoryPlan.RingPlanningRequestBytes));

        Assert.Equal(1, residency.PendingBandCount);
        Assert.True(residency.IsReady(1));
        Assert.False(residency.IsReady(0));
        Assert.Equal(0, residency.HiddenLevels);
        Assert.False(residency.TrySwitch());
        Assert.False(residency.HasDrawn);
        Assert.Equal(5, residency.LevelsPendingFor(2048.0, 2048.0));

        residency.CompleteBand();
        Assert.True(residency.TrySwitch());
        Assert.True(residency.HasDrawn);
        Assert.False(residency.RefillInFlight);
        Assert.Equal(0, residency.LevelsPendingFor(2048.0, 2048.0));
        for (var level = 0; level < 5; level++)
        {
            Assert.Equal(CellZeroX[level], residency.DrawnCenter(level, X));
            Assert.Equal(CellZeroY[level], residency.DrawnCenter(level, Y));
        }
    }

    /// <summary>
    ///     Design 5.5's incremental-refill vector: from cell (0, 0)'s center to (5,048, 2,048) only level 0 moves (4 to
    ///     12) and it refills texels 13,440 to 13,567, texture columns 128 to 255, in five bands (226-row bands, split
    ///     at the wrap); no other level refills; the strip (788,987 bytes) is released whole, and after its copies the
    ///     level switches in the same frame, never hidden. Near misses: the whole level refilled (1,024 x 1,024
    ///     texels); a strip at the old window's columns (12,416..); another level planned; bands of 1,818 rows (the
    ///     maximum ring's limit, one band before the wrap).
    /// </summary>
    [Fact]
    public void ThirdCamera_RefillsOneStripOfLevel0()
    {
        var residency = Drawn(2048.0, 2048.0);

        Assert.True(residency.Plan(5048.0, 2048.0));
        Assert.False(residency.IsFullRefill(0));
        var bands = Drain(residency, keepLast: false);

        Assert.Equal(ThirdCameraBands, bands.ToArray());
        Assert.Equal(788_987, residency.LevelStagingBytes(0));
        Assert.False(residency.IsProgressive(0));
        Assert.Equal(0, residency.HiddenLevels);
        Assert.True(residency.TrySwitch());
        Assert.Equal(12, residency.DrawnCenter(0, X));
        Assert.Equal(0, residency.LevelsPendingFor(5048.0, 2048.0));
        Assert.Equal(1, residency.LevelsPendingFor(2048.0, 2048.0));
        Assert.Equal(2, residency.ContentVersion);
    }

    /// <summary>
    ///     A step of exactly half a window is a strip (level 0 from 4 to 36: 32 snap units, 512 texels: columns
    ///     13,440 to 13,951 over 1,024 rows); one step more (to 44, 640 texels) refills the level whole. Near miss: a
    ///     full refill from half a window on (|d| &gt;= W / 2: 1,048,576 texels at the first camera).
    /// </summary>
    [Fact]
    public void HalfAWindow_IsAStrip_MoreIsAWholeLevel()
    {
        var half = Drawn(2048.0, 2048.0);
        var more = Drawn(2048.0, 2048.0);

        Assert.True(half.Plan(2048.0 + 16384.0, 2048.0));
        Assert.True(more.Plan(2048.0 + 20480.0, 2048.0));

        Assert.False(half.IsFullRefill(0));
        var halfBands = Drain(half, keepLast: false).Where(band => band.Level == 0).ToArray();
        Assert.Equal(512 * 1024, halfBands.Sum(band => band.Width * band.Height));
        Assert.All(halfBands, band => Assert.InRange(band.TexelX, 13440, 13951));
        Assert.True(more.IsFullRefill(0));
    }

    /// <summary>
    ///     A full refill is hidden, never torn: from cell (0, 0)'s center to (22,528, 2,048) levels 0 to 3 move (to 44,
    ///     40, 32 and 48; level 4 stays at 16); level 0's step is 640 texels, past half a window, so it is progressive
    ///     and hidden from the frame its refill starts: the drawn frame has no level 0 and level 1 cuts no hole (it
    ///     draws level 0's ground). Levels 1 to 3 are strips, released coarsest first; level 1 may switch although
    ///     level 0's new window, world [6,144, 38,912), passes level 1's old one, because a hidden level 0 is left out
    ///     of the nest check. They switch before level 0's bands are copied; then level 0 switches and shows. A camera
    ///     given in flight is not adopted. Near misses: level 0 drawn at its old center while its texture is
    ///     overwritten (IsDrawn(0) true during the refill); a retarget mid-flight (target 4).
    /// </summary>
    [Fact]
    public void FullRefill_IsHiddenUntilItsSwitch()
    {
        var residency = Drawn(2048.0, 2048.0);

        Assert.True(residency.Plan(22528.0, 2048.0));
        Assert.False(residency.Plan(2048.0, 2048.0));
        Assert.Equal(44, residency.TargetCenter(0, X));
        Assert.Equal(40, residency.TargetCenter(1, X));
        Assert.Equal(16, residency.TargetCenter(4, X));
        Assert.True(residency.IsFullRefill(0));
        Assert.True(residency.IsProgressive(0));
        Assert.False(residency.IsProgressive(1));
        Assert.True(residency.IsHidden(0));
        var refilling = residency.DrawnFrame(22528.0, 2048.0);
        Assert.False(refilling.IsDrawn(0));
        Assert.Null(refilling.Hole(1));

        Assert.Equal(3, residency.Release(long.MaxValue));
        CompleteLevel(residency, 3);
        CompleteLevel(residency, 2);
        CompleteLevel(residency, 1);
        Assert.True(residency.TrySwitch());
        Assert.Equal(40, residency.DrawnCenter(1, X));
        Assert.Equal(48, residency.DrawnCenter(3, X));
        Assert.Equal(4, residency.DrawnCenter(0, X));
        Assert.Equal(1, residency.HiddenLevels);
        Assert.Equal(1, residency.LevelsPendingFor(22528.0, 2048.0));

        Drain(residency, keepLast: false);
        Assert.True(residency.TrySwitch());
        Assert.Equal(44, residency.DrawnCenter(0, X));
        Assert.Equal(0, residency.HiddenLevels);
        Assert.True(residency.DrawnFrame(22528.0, 2048.0).IsDrawn(0));
        Assert.False(residency.RefillInFlight);
    }

    /// <summary>
    ///     The release rule on a two-level case (Ours, the coordinator's walk): from (-28,672, 2,048) to (-12,288,
    ///     2,048) levels 0 to 3 take strips (centers -52 to -20, -56 to -24, -64 to -32, -80 to -16; level 4 stays):
    ///     level 0's new window, samples [12,032, 13,056), passes level 1's old [10,944, 12,992), so level 0 can switch
    ///     only with or after level 1. Each frame is given exactly level 0's bytes (3,155,437). Frame 1: levels 3 and 2
    ///     fit (1,578,996 + 789,498), level 1 (1,577,974) does not fit what is left, and level 0, which alone would fit
    ///     a frame's bytes, is NOT released: no level-0 band is handed out. Frame 2: level 1. Frame 3: level 0. In
    ///     every frame each released level switches in that frame and nothing is hidden. Near miss: a level's bands
    ///     copied in a frame where it cannot switch (level 0 released in frame 1 by its bytes alone, then torn or
    ///     hidden).
    /// </summary>
    [Fact]
    public void StripLevels_AreReleasedOnlyInAFrameWhereTheyCanSwitch()
    {
        var residency = Drawn(-28672.0, 2048.0);

        Assert.True(residency.Plan(-12288.0, 2048.0));
        var budget = residency.LevelStagingBytes(0);
        Assert.Equal(3_155_437, budget);
        Assert.Equal(1_577_974, residency.LevelStagingBytes(1));
        Assert.Equal(789_498, residency.LevelStagingBytes(2));
        Assert.Equal(1_578_996, residency.LevelStagingBytes(3));
        for (var level = 0; level < 4; level++)
        {
            Assert.False(residency.IsProgressive(level));
        }

        Assert.Equal(2, residency.Release(budget));
        Assert.False(residency.IsReleased(0));
        Assert.False(residency.IsReleased(1));
        var frame1 = Copy(residency);
        Assert.DoesNotContain(frame1, band => band.Level is 0 or 1);
        Assert.True(residency.TrySwitch());
        Assert.Equal(-32, residency.DrawnCenter(2, X));
        Assert.Equal(-16, residency.DrawnCenter(3, X));
        Assert.Equal(0, residency.HiddenLevels);

        Assert.Equal(1, residency.Release(budget));
        Assert.True(residency.IsReleased(1));
        Assert.False(residency.IsReleased(0));
        Assert.All(Copy(residency), band => Assert.Equal(1, band.Level));
        Assert.True(residency.TrySwitch());
        Assert.Equal(-24, residency.DrawnCenter(1, X));
        Assert.Equal(-52, residency.DrawnCenter(0, X));
        Assert.Equal(0, residency.HiddenLevels);

        Assert.Equal(1, residency.Release(budget));
        Assert.All(Copy(residency), band => Assert.Equal(0, band.Level));
        Assert.True(residency.TrySwitch());
        Assert.Equal(-20, residency.DrawnCenter(0, X));
        Assert.Equal(0, residency.HiddenLevels);
        Assert.False(residency.RefillInFlight);
    }

    /// <summary>
    ///     A released strip that is not wholly copied when the frame switches is hidden, never drawn torn: from cell
    ///     (0, 0)'s center to (5,048, 2,048) level 0's five bands are released; one is copied, then TrySwitch: level 0
    ///     cannot switch and is hidden; after the other four it switches and shows. Near miss: a partly copied level
    ///     left drawn at its old center (HiddenLevels 0 after the first TrySwitch).
    /// </summary>
    [Fact]
    public void APartlyCopiedStrip_IsHiddenUntilItSwitches()
    {
        var residency = Drawn(2048.0, 2048.0);

        Assert.True(residency.Plan(5048.0, 2048.0));
        Assert.Equal(1, residency.Release(long.MaxValue));
        residency.CompleteBand();
        Assert.False(residency.TrySwitch());
        Assert.True(residency.IsHidden(0));
        Assert.False(residency.DrawnFrame(5048.0, 2048.0).IsDrawn(0));

        Copy(residency);
        Assert.True(residency.TrySwitch());
        Assert.False(residency.IsHidden(0));
        Assert.Equal(12, residency.DrawnCenter(0, X));
    }

    /// <summary>
    ///     A strip that never fits a frame's share (fix pass A2-1 and BEH-5): from cell (0, 0)'s center to (5,048,
    ///     6,144), one cell east and one north, level 0 moves (4, 4) to (12, 12) and level 1 (8, 0) to (8, 16). By hand
    ///     (rows a band 57,856 / pitch; a band 511 + 3 x its plane rounded up to 512): level 0's column strip, 128 x
    ///     1,024 split at row 13,312 (768 + 256 rows: 226, 226, 226, 90 and 226, 30), is 3 x 174,079 + 69,631 +
    ///     174,079 + 23,551 = 789,498; its row strip, 128 rows over columns 12,544 to 13,440 split at 13,312 (768
    ///     wide: 37, 37, 37, 17 rows; 128 wide: one band), is 3 x 171,007 + 78,847 + 98,815 = 690,683: 1,480,181 in
    ///     11 bands. Level 1's row strip (160 + 864 columns over 128 rows: 113 + 15, and 4 x 32) is 174,079 + 23,551 +
    ///     4 x 172,543 = 887,802. Each frame gives the ring's share, 1,398,101 bytes. Frame 1: level 1 is released and
    ///     switches; level 0 does not fit what is left (510,299). Frames 2 to GenerationsHeld: level 0 never fits and
    ///     waits, drawn at its old center. Frame GenerationsHeld + 1: it turns progressive and is hidden before its
    ///     first band is handed out; 10 bands (1,381,366 bytes) fit that frame, the 11th the next, and level 0
    ///     switches. Near miss: the level waits for ever (still in flight, never released, after any number of frames).
    /// </summary>
    [Fact]
    public void AStripThatNeverFitsAFramesShare_TurnsProgressive_AfterGenerationsHeldCalls()
    {
        var residency = Drawn(2048.0, 2048.0);
        var share = TerrainClipmapMemoryPlan.RingBytesPerFrame;

        Assert.Equal(1_398_101, share);
        Assert.True(residency.Plan(5048.0, 6144.0));
        Assert.Equal(1_480_181, residency.LevelStagingBytes(0));
        Assert.Equal(887_802, residency.LevelStagingBytes(1));
        Assert.False(residency.IsProgressive(0));

        Assert.Equal(1, residency.Release(share));
        Assert.True(residency.IsReleased(1));
        Assert.False(residency.IsReleased(0));
        Assert.All(CopyWithin(residency, share), band => Assert.Equal(1, band.Level));
        Assert.True(residency.TrySwitch());
        Assert.Equal(16, residency.DrawnCenter(1, Y));

        for (var frame = 2; frame <= GpuTerrainStagingRing12.GenerationsHeld; frame++)
        {
            Assert.Equal(0, residency.Release(share));
            Assert.False(residency.IsReleased(0));
            Assert.False(residency.IsHidden(0));
            Assert.Empty(CopyWithin(residency, share));
            Assert.False(residency.TrySwitch());
        }

        Assert.Equal(1, residency.Release(share));
        Assert.True(residency.IsProgressive(0));
        Assert.True(residency.IsHidden(0));
        Assert.False(residency.DrawnFrame(5048.0, 6144.0).IsDrawn(0));
        Assert.Equal(10, CopyWithin(residency, share).Count);
        Assert.False(residency.TrySwitch());

        Assert.Equal(0, residency.Release(share));
        Assert.Single(CopyWithin(residency, share));
        Assert.True(residency.TrySwitch());
        Assert.False(residency.RefillInFlight);
        Assert.Equal(12, residency.DrawnCenter(0, X));
        Assert.Equal(12, residency.DrawnCenter(0, Y));
        Assert.Equal(0, residency.HiddenLevels);
    }

    /// <summary>
    ///     A coarser level turned progressive is served first, so a finer strip is released only into the bytes its
    ///     pending bands leave (fix pass BEH-9). From (71,680, 2,048) to (75,776, 2,048) every level moves by a strip
    ///     (level 4 crosses its snap edge, 16 to 272; the others 788,987 or 789,498 bytes; level 4 1,577,974). Calls
    ///     of 788,986 bytes fit no level; the GenerationsHeld-th of them turns level 4 progressive (hidden). A call
    ///     of 1,577,974 + 788,986 bytes: less level 4's pending bands it leaves 788,986, which no finer strip fits, so
    ///     none is released; the caller copies level 4's ten bands and level 4 switches with nothing hidden. Near miss:
    ///     the budget taken whole (levels 3 and 2 released, level 3 copied in part after level 4's bands and hidden,
    ///     HiddenLevels 8).
    /// </summary>
    [Fact]
    public void ACoarserProgressiveLevelsPendingBands_LeaveTheirBytesToNoFinerStrip()
    {
        var residency = Drawn(71680.0, 2048.0);
        const long tooFew = 788_986;

        Assert.True(residency.Plan(75776.0, 2048.0));
        Assert.Equal(272, residency.TargetCenter(4, X));
        Assert.Equal(1_577_974, residency.LevelStagingBytes(4));
        Assert.Equal(789_498, residency.LevelStagingBytes(3));
        for (var call = 1; call < GpuTerrainStagingRing12.GenerationsHeld; call++)
        {
            Assert.Equal(0, residency.Release(tooFew));
        }

        Assert.Equal(1, residency.Release(tooFew));
        Assert.True(residency.IsProgressive(4));
        Assert.True(residency.IsHidden(4));

        var bytes = residency.LevelStagingBytes(4) + tooFew;
        Assert.Equal(0, residency.Release(bytes));
        Assert.False(residency.IsReleased(3));
        Assert.False(residency.IsReleased(2));
        Assert.All(CopyWithin(residency, bytes), band => Assert.Equal(4, band.Level));
        Assert.True(residency.TrySwitch());
        Assert.Equal(272, residency.DrawnCenter(4, X));
        Assert.Equal(0, residency.HiddenLevels);
    }

    /// <summary>
    ///     A ready progressive level does not stop a strip's switch (fix pass A2-2, the compile-A2 reviewer's walk):
    ///     from cell (0, 0)'s center to (22,528, 2,048) level 0 is progressive (6,311,385 bytes), levels 1 to 3 strips.
    ///     Frame 1: nothing is released (Release(0)); all 39 level-0 bands are copied; nothing switches. Frame 2:
    ///     Release(789,498) releases level 3, which counts level 0 hidden at its drawn center; after its copies
    ///     level 3 switches (to 48) and level 0 stays hidden and ready: HiddenLevels 1. The rest then switch together.
    ///     Near miss: level 0 checked at its target, the check failing, level 3 hidden for nothing (TrySwitch false,
    ///     HiddenLevels 9).
    /// </summary>
    [Fact]
    public void AReadyProgressiveLevel_StaysHidden_SoACopiedStripSwitches()
    {
        var residency = Drawn(2048.0, 2048.0);

        Assert.True(residency.Plan(22528.0, 2048.0));
        Assert.Equal(6_311_385, residency.LevelStagingBytes(0));
        Assert.Equal(789_498, residency.LevelStagingBytes(3));
        Assert.Equal(0, residency.Release(0));
        Assert.Equal(39, Copy(residency).Count);
        Assert.True(residency.IsReady(0));
        Assert.False(residency.TrySwitch());

        Assert.Equal(1, residency.Release(789_498));
        Assert.True(residency.IsReleased(3));
        Assert.All(Copy(residency), band => Assert.Equal(3, band.Level));
        Assert.True(residency.TrySwitch());
        Assert.Equal(48, residency.DrawnCenter(3, X));
        Assert.Equal(4, residency.DrawnCenter(0, X));
        Assert.Equal(1, residency.HiddenLevels);
        Assert.True(residency.RefillInFlight);

        Drain(residency, keepLast: false);
        Assert.True(residency.TrySwitch());
        Assert.Equal(44, residency.DrawnCenter(0, X));
        Assert.Equal(0, residency.HiddenLevels);
        Assert.False(residency.RefillInFlight);
    }

    /// <summary>
    ///     The gate counts a level the drawn frame does not show (fix pass BEH-2): from cell (0, 0)'s center a
    ///     generation for (5,048, 2,048) moves level 0; one of its five bands is copied. For the camera back at (2,048,
    ///     2,048), whose snap equals every drawn center, level 0 is pending: moving while the refill is in flight, and
    ///     hidden once the failed switch tears it. Near miss: only the drawn centers compared (0 pending, a capture
    ///     drawn with no level 0).
    /// </summary>
    [Fact]
    public void LevelsPending_CountAMovingOrHiddenLevel_ForACameraAtTheDrawnCenters()
    {
        var residency = Drawn(2048.0, 2048.0);

        Assert.True(residency.Plan(5048.0, 2048.0));
        Assert.Equal(1, residency.Release(long.MaxValue));
        residency.CompleteBand();
        Assert.Equal(1, residency.LevelsPendingFor(2048.0, 2048.0));
        Assert.False(residency.TrySwitch());
        Assert.True(residency.IsHidden(0));
        Assert.Equal(1, residency.LevelsPendingFor(2048.0, 2048.0));
        Assert.Equal(1, residency.LevelsPendingFor(5048.0, 2048.0));

        Copy(residency);
        Assert.True(residency.TrySwitch());
        Assert.Equal(0, residency.LevelsPendingFor(5048.0, 2048.0));
        Assert.Equal(1, residency.LevelsPendingFor(2048.0, 2048.0));
    }

    /// <summary>
    ///     Past the file, no freeze (design D13, 5.8): at cell (100, 100)'s center level 0 sits on the file's east edge
    ///     (center sample 804 x 16 + 12,864 = 25,728 = res); one cell east (to 812) its new strip, samples 26,240 to
    ///     26,367, lies wholly past the file. It is planned like any strip (the reader zero-fills it) and the level
    ///     switches. Near miss: the strip refused and the level frozen (no band, no switch, 1 pending).
    /// </summary>
    [Fact]
    public void AStripWhollyPastTheFile_IsPlanned_AndTheLevelSwitches()
    {
        var residency = Drawn(411648.0, 411648.0);

        Assert.True(residency.Plan(415744.0, 411648.0));
        var bands = Drain(residency, keepLast: false);

        Assert.NotEmpty(bands);
        Assert.All(bands, band => Assert.Equal(0, band.Level));
        Assert.All(bands, band => Assert.True(band.TexelX >= TerrainClipmapLayoutTests.AppalachiaResolution));
        Assert.True(residency.TrySwitch());
        Assert.Equal(812, residency.DrawnCenter(0, X));
        Assert.Equal(0, residency.LevelsPendingFor(415744.0, 411648.0));
    }

    /// <summary>
    ///     A set at a level-0 width of 2,048 (design 5.6, R2-32): it holds levels 0, 2, 3 and 4; level 0's bands cover
    ///     2,048 x 2,048 texels exactly once; level 1 has no band and is not held. Near miss: level 1 kept.
    /// </summary>
    [Fact]
    public void Level0Width2048_HoldsLevels0234()
    {
        var residency = new TerrainClipmapResidency(TerrainClipmapLayoutTests.Appalachia(), 2048);

        Assert.Equal(HeldAt2048, residency.Levels.ToArray());
        Assert.True(residency.Plan(2048.0, 2048.0));
        var bands = Drain(residency, keepLast: false);

        Assert.DoesNotContain(bands, band => band.Level == 1);
        AssertCoversTheWindowOnce(residency, bands, 0, 2048);
        Assert.True(residency.TrySwitch());
        // Two cells north, (2,048, 10,240): level 0 moves (4 to 20), levels 2, 3 and 4 do not (8, -8, 24); level 1
        // would (0 to 16) but is not held, so 1 is pending (near miss: 2).
        Assert.Equal(1, residency.LevelsPendingFor(2048.0, 10240.0));
        Assert.Throws<ArgumentException>(() => residency.DrawnCenter(1, X));
    }

    /// <summary>
    ///     At a level 0 of 16,384 texels the camera's own windows do not nest (design 5.6), yet the set switches: on
    ///     its first plan, and after a one-cell step that moves level 0 alone (level 4 stays at 16), because every
    ///     level is then at its target. Near miss: the nest check alone (the set never draws).
    /// </summary>
    [Fact]
    public void Level0Width16384_SwitchesAlthoughItsWindowsNeverNest()
    {
        var residency = new TerrainClipmapResidency(TerrainClipmapLayoutTests.Appalachia(), 16384);

        Assert.True(residency.Plan(2048.0, 2048.0));
        Drain(residency, keepLast: false);
        Assert.True(residency.TrySwitch());
        Assert.False(residency.DrawnFrame(2048.0, 2048.0).WindowsNest);

        Assert.True(residency.Plan(6144.0, 2048.0));

        // The 128 x 16,384 strip (73 bands of at most 226 rows) is far past the minimum ring's 4,194,304 bytes: it is
        // copied progressively, level 0 hidden meanwhile (level 4 draws its ground).
        Assert.True(residency.IsProgressive(0));
        Assert.False(residency.DrawnFrame(6144.0, 2048.0).IsDrawn(0));
        var bands = Drain(residency, keepLast: false);
        Assert.All(bands, band => Assert.Equal(0, band.Level));
        Assert.Equal(128 * 16384, bands.Sum(band => band.Width * band.Height));
        Assert.True(residency.TrySwitch());
        Assert.Equal(12, residency.DrawnCenter(0, X));
        Assert.Equal(0, residency.LevelsPendingFor(6144.0, 2048.0));
    }

    /// <summary>
    ///     Refusals: no band to complete, nothing drawn yet, a width off the list, a camera that is not finite.
    /// </summary>
    [Fact]
    public void Arguments_AreRefused()
    {
        var layout = TerrainClipmapLayoutTests.Appalachia();
        var residency = new TerrainClipmapResidency(layout);

        Assert.Throws<InvalidOperationException>(residency.CompleteBand);
        Assert.Throws<InvalidOperationException>(() => residency.DrawnCenter(0, X));
        Assert.Throws<InvalidOperationException>(() => residency.DrawnFrame(0.0, 0.0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TerrainClipmapResidency(layout, 3072));
        Assert.Throws<ArgumentOutOfRangeException>(() => residency.Plan(double.NaN, 0.0));
    }

    /// <summary>
    ///     Part B, C3, a step DOWN from 64 cells to 32, as planned states, the ground drawn in every one: (1) the wider
    ///     set stays drawn while the game-width set refills, even with admission open; (2) the draw switches to the
    ///     game-width set and the wider set retires in one frame, no creation in that frame; (3) the 32-cell set is a
    ///     new allocation: not created while admission refuses (pending, the game-width set drawn), created when it
    ///     passes, drawn once current. Near miss: a plan that creates the smaller set at once because it is smaller
    ///     (CreateRequestedSet in states 1 or 2, or while admission refuses).
    /// </summary>
    [Fact]
    public void WidthPlan_StepDown_KeepsTheGroundDrawnAndWaitsForAdmission()
    {
        var plan = new TerrainClipmapWidthPlan();
        plan.Request(16384);
        Assert.Equal(TerrainClipmapWidthActions.CreateRequestedSet, plan.Advance(true, false, true));
        Assert.Equal(TerrainClipmapWidthActions.SwitchToRequestedSet, plan.Advance(true, true, true));
        Assert.Equal(16384, plan.DrawnWidth);
        Assert.Equal(TerrainClipmapWidthStage.Wider, plan.Stage);

        plan.Request(8192);
        Assert.Equal(TerrainClipmapWidthActions.RefillGameWidthSet, plan.Advance(false, false, true));
        Assert.Equal(TerrainClipmapWidthStage.RefillingGameWidth, plan.Stage);
        Assert.Equal(16384, plan.DrawnWidth);

        Assert.Equal(StepDownSwitch, plan.Advance(true, false, true));
        Assert.Equal(1024, plan.DrawnWidth);
        Assert.Equal(TerrainClipmapWidthStage.AwaitingAdmission, plan.Stage);

        Assert.Equal(TerrainClipmapWidthActions.None, plan.Advance(true, false, false));
        Assert.Equal(TerrainClipmapWidthStage.AwaitingAdmission, plan.Stage);
        Assert.True(plan.IsPending);
        Assert.Equal(1024, plan.DrawnWidth);

        Assert.Equal(TerrainClipmapWidthActions.CreateRequestedSet, plan.Advance(true, false, true));
        Assert.Equal(8192, plan.CandidateWidth);
        Assert.Equal(TerrainClipmapWidthActions.None, plan.Advance(true, false, true));
        Assert.Equal(TerrainClipmapWidthStage.Filling, plan.Stage);
        Assert.Equal(TerrainClipmapWidthActions.SwitchToRequestedSet, plan.Advance(true, true, true));
        Assert.Equal(8192, plan.DrawnWidth);
        Assert.False(plan.IsPending);
    }

    /// <summary>
    ///     Part B, C3: a step down to the game's width has no replacement step: after the switch nothing is created,
    ///     ever. A set created for a width no longer wanted retires without being drawn. Near miss: a creation after
    ///     the switch to the game-width set.
    /// </summary>
    [Fact]
    public void WidthPlan_StepDownToTheGamesWidth_CreatesNothing()
    {
        var plan = new TerrainClipmapWidthPlan();
        plan.Request(4096);
        Assert.Equal(TerrainClipmapWidthActions.CreateRequestedSet, plan.Advance(true, false, true));
        plan.Request(1024);
        Assert.Equal(TerrainClipmapWidthActions.RetireCandidateSet, plan.Advance(true, false, true));
        Assert.Equal(TerrainClipmapWidthStage.GameWidth, plan.Stage);

        plan.Request(2048);
        Assert.Equal(TerrainClipmapWidthActions.CreateRequestedSet, plan.Advance(true, false, true));
        Assert.Equal(TerrainClipmapWidthActions.SwitchToRequestedSet, plan.Advance(true, true, true));
        plan.Request(1024);
        Assert.Equal(TerrainClipmapWidthActions.RefillGameWidthSet, plan.Advance(false, false, true));
        Assert.Equal(StepDownSwitch, plan.Advance(true, false, true));
        Assert.Equal(TerrainClipmapWidthStage.GameWidth, plan.Stage);
        Assert.Equal(TerrainClipmapWidthActions.None, plan.Advance(true, false, true));
        Assert.Equal(0, plan.CandidateWidth);
        Assert.False(plan.IsPending);
    }

    /// <summary>
    ///     A candidate whose set was not created is dropped and asked for again (fix pass, the explicit member the
    ///     K2-3 stager asked for): admission passes for 16,384 (CreateRequestedSet), the device refuses the set, the
    ///     renderer calls AbandonCandidate: no candidate, the game-width set still drawn, the width still pending. The
    ///     next frame with admission refused creates nothing; the one after asks for the set again, and it switches
    ///     once current. Near miss: the plan keeps waiting for a set that was never created (Stage Filling, None for
    ///     ever).
    /// </summary>
    [Fact]
    public void WidthPlan_AnAbandonedCandidate_IsAskedForAgain()
    {
        var plan = new TerrainClipmapWidthPlan();
        plan.Request(16384);
        Assert.Equal(TerrainClipmapWidthActions.CreateRequestedSet, plan.Advance(true, false, true));
        Assert.Equal(16384, plan.CandidateWidth);

        plan.AbandonCandidate();
        Assert.Equal(0, plan.CandidateWidth);
        Assert.Equal(1024, plan.DrawnWidth);
        Assert.Equal(16384, plan.RequestedWidth);
        Assert.True(plan.IsPending);
        Assert.Equal(TerrainClipmapWidthStage.AwaitingAdmission, plan.Stage);

        Assert.Equal(TerrainClipmapWidthActions.None, plan.Advance(true, false, false));
        Assert.Equal(TerrainClipmapWidthStage.AwaitingAdmission, plan.Stage);
        Assert.Equal(TerrainClipmapWidthActions.CreateRequestedSet, plan.Advance(true, false, true));
        Assert.Equal(TerrainClipmapWidthActions.SwitchToRequestedSet, plan.Advance(true, true, true));
        Assert.Equal(16384, plan.DrawnWidth);

        plan.AbandonCandidate();
        Assert.Equal(TerrainClipmapWidthStage.Wider, plan.Stage);
        Assert.False(plan.IsPending);
    }

    private static TerrainClipmapResidency Drawn(double cameraX, double cameraY)
    {
        var residency = new TerrainClipmapResidency(TerrainClipmapLayoutTests.Appalachia());
        Assert.True(residency.Plan(cameraX, cameraY));
        Drain(residency, keepLast: false);
        Assert.True(residency.TrySwitch());
        return residency;
    }

    // Releases with unlimited bytes (every strip that can switch, coarsest first), then copies every released band.
    private static List<TerrainClipmapBand> Drain(TerrainClipmapResidency residency, bool keepLast)
    {
        residency.Release(long.MaxValue);
        var bands = new List<TerrainClipmapBand>();
        while (residency.TryPeekBand(out var band))
        {
            bands.Add(band);
            if (keepLast && residency.PendingBandCount == 1)
            {
                break;
            }

            residency.CompleteBand();
        }

        return bands;
    }

    // Copies every band released so far, without releasing more.
    private static List<TerrainClipmapBand> Copy(TerrainClipmapResidency residency)
    {
        var bands = new List<TerrainClipmapBand>();
        while (residency.TryPeekBand(out var band))
        {
            bands.Add(band);
            residency.CompleteBand();
        }

        return bands;
    }

    // Copies released bands in serving order while each fits the bytes left (a caller's frame of the ring).
    private static List<TerrainClipmapBand> CopyWithin(TerrainClipmapResidency residency, long bytes)
    {
        var bands = new List<TerrainClipmapBand>();
        while (residency.TryPeekBand(out var band) && band.StagingBytes <= bytes)
        {
            bytes -= band.StagingBytes;
            bands.Add(band);
            residency.CompleteBand();
        }

        return bands;
    }

    private static void CompleteLevel(TerrainClipmapResidency residency, int level)
    {
        while (residency.TryPeekBand(out var band) && band.Level == level)
        {
            residency.CompleteBand();
        }
    }

    private static void AssertCoversTheWindowOnce(TerrainClipmapResidency residency, List<TerrainClipmapBand> bands,
        int level, int side)
    {
        var originX = TexelOrigin(residency, level, X, side);
        var originY = TexelOrigin(residency, level, Y, side);
        var seen = new bool[side * side];
        var texels = 0;
        foreach (var band in bands.Where(band => band.Level == level))
        {
            Assert.True(band.TextureX + band.Width <= side);
            Assert.True(band.TextureY + band.Height <= side);
            Assert.Equal(band.TexelX & (side - 1), band.TextureX);
            Assert.Equal(band.TexelY & (side - 1), band.TextureY);
            Assert.InRange(band.TexelX, originX, originX + side - band.Width);
            Assert.InRange(band.TexelY, originY, originY + side - band.Height);
            for (var j = 0; j < band.Height; j++)
            {
                for (var i = 0; i < band.Width; i++)
                {
                    var index = ((band.TextureY + j) * side) + band.TextureX + i;
                    Assert.False(seen[index]);
                    seen[index] = true;
                    texels++;
                }
            }
        }

        Assert.Equal(side * side, texels);
    }

    private static int TexelOrigin(TerrainClipmapResidency residency, int level, TerrainClipmapAxis axis, int side)
    {
        var center = residency.TargetCenter(level, axis);
        return ((center * 16) + (TerrainClipmapLayoutTests.AppalachiaResolution / 2) - ((side / 2) << level)) >> level;
    }
}
