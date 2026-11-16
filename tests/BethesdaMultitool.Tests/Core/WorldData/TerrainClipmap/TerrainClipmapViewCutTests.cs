using System.Numerics;
using BethesdaMultitool.Core.WorldData.TerrainClipmap;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.TerrainClipmap;

/// <summary>
///     The view cut of one pass (design r2 5.7 steps 3 to 6, 5.6; slice K2-1a): the interim row rule on K1's outline,
///     the level-4 clamp and circle, the ring holes and the entry list. Synthetic values only (Appalachia's .lod and
///     resolution, <see cref="TerrainClipmapLayoutTests.Appalachia" />; minH -700, maxH 38,209.996). Literals: design
///     5.7's table and worked cameras (the designer's <c>e1_view_cut.py</c> "touch" rule and
///     <c>e3_aspect_and_w0.txt</c>), 5.6's W0 2,048 vectors, <c>e2_circle_and_ends.txt</c> for BMT's far plane, and the
///     game's emulated counts (EDGE <c>v4_emulate.txt</c>) as the bound. Each literal was also walked by slice K2-1a's
///     line-for-line Python mirror of this class (<c>scratchpad/k21a/cut_mirror.py</c>), which printed every count
///     pinned here.
/// </summary>
public sealed class TerrainClipmapViewCutTests
{
    private const double MinHeight = -700.0;

    private const double MaxHeight = 38209.996;

    // v4_emulate.py's camera: the center of cell (100, 100), 5,000 up.
    private const float EdgeCamera = 411648f;

    // Design 5.7 table, "BMT interim: squares the outline meets", east level, right 1.0, top 0.5625, far 300,000.
    private static readonly int[] InterimEast300000 = [1120, 940, 720, 922, 590];

    // The game's emulated counts of the same camera (EDGE v4_emulate.txt; design 5.7 table, first column).
    private static readonly int[] GameEast300000 = [1120, 940, 721, 922, 599];

    // Far 200,000.
    private static readonly int[] InterimEast200000 = [1120, 940, 720, 922, 165];

    private static readonly int[] GameEast200000 = [1120, 940, 721, 922, 165];

    // East, 45 degrees down, far 300,000.
    private static readonly int[] InterimDown = [1776, 220, 0, 0, 0];

    private static readonly int[] GameDown = [1812, 258, 0, 0, 0];

    // Design 5.7 "the aspect changes the cut" (e3_aspect_and_w0.txt lines 1 and 2): camera (2,048, 2,048, 5,000), FovY
    // 60, far 300,000; 16:9 and 4:3.
    private static readonly int[] Aspect16By9 = [1120, 940, 720, 673, 732];

    private static readonly int[] Aspect4By3 = [848, 726, 542, 510, 607];

    // No polygon: every row full, level 4 clamped (design 2.2, EDGE row 5).
    private static readonly int[] NoPolygon1024 = [4096, 3072, 3072, 3072, 2945];

    // Design 5.6 at W0 2,048 (e3 lines 5 and 6): no polygon 16,384 / - / 3,072 / 3,072 / 2,945; east 16:9 4,342 / - /
    // 751 / 673 / 732.
    private static readonly int[] NoPolygon2048 = [16384, 0, 3072, 3072, 2945];

    private static readonly int[] East2048 = [4342, 0, 751, 673, 732];

    // E1: cell (0, 0)'s centers with level 0 at 12 (one step east), d1 line 42.
    private static readonly int[] DrawnLevel0EastX = [12, 8, 0, -16, 16];

    private static readonly int[] DrawnCentersY = [4, 0, 8, -8, 24];

    private static readonly Vector3 East = new(1f, 0f, 0f);

    private static readonly Vector3 Up = new(0f, 0f, 1f);

    private static readonly Vector3 North = new(0f, 1f, 0f);

    /// <summary>
    ///     The three emulated cameras of design 5.7 give the interim counts, and each level is at most the game's
    ///     emulated count (the bound R-RAST turns into equality). Near miss: the rule "patch centers inside" (1,056 /
    ///     908 / 689 / 890 / 571 for the first camera, design 5.7's table), and the circle left out (level 4 then keeps
    ///     the rows' whole width at far 200,000, far above 165).
    /// </summary>
    [Fact]
    public void EmulatedCameras_GiveTheInterimCounts_NeverMoreThanTheGame()
    {
        var frame = new TerrainClipmapFrame(TerrainClipmapLayoutTests.Appalachia(), EdgeCamera, EdgeCamera);
        var position = new Vector3(EdgeCamera, EdgeCamera, 5000f);
        var down = new Vector3(0.7071f, 0f, -0.7071f);
        var downUp = new Vector3(0.7071f, 0f, 0.7071f);

        var east300 = CutCounts(frame, Outline(position, East, Up, North, 1.0, 0.5625, 300000.0));
        var east200 = CutCounts(frame, Outline(position, East, Up, North, 1.0, 0.5625, 200000.0));
        var downCounts = CutCounts(frame, Outline(position, down, downUp, North, 1.0, 0.5625, 300000.0));

        Assert.Equal(InterimEast300000, east300);
        Assert.Equal(InterimEast200000, east200);
        Assert.Equal(InterimDown, downCounts);
        for (var level = 0; level < 5; level++)
        {
            Assert.True(east300[level] <= GameEast300000[level]);
            Assert.True(east200[level] <= GameEast200000[level]);
            Assert.True(downCounts[level] <= GameDown[level]);
        }
    }

    /// <summary>
    ///     No polygon (a camera below minH looking down: t = 300 / a negative z, design 5.7 A5), and no outline at
    ///     all (the shadow pass): every row full but level 4's column and row 63, 16,257 patches. Near miss: the clamp
    ///     skipped on the no-polygon path (level 4 3,072, total 16,384).
    /// </summary>
    [Fact]
    public void NoPolygon_ListsEveryRingPatch()
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), 0, 0);
        var below = Outline(new Vector3(2048f, 2048f, -1000f), new Vector3(0.642788f, 0f, -0.766044f),
            new Vector3(0.766044f, 0f, 0.642788f), North, 1.0264, 0.57735, 300000.0);

        Assert.False(below.HasPolygon);
        Assert.Equal(NoPolygon1024, CutCounts(frame, below));
        Assert.Equal(NoPolygon1024, CutCounts(frame, null));
        Assert.Equal(16257, Cut(frame, null).Total);
    }

    /// <summary>
    ///     The aspect changes the cut (design 5.7, R2-30): at 16:9 every level-0 row 0 to 63 keeps a patch; at 4:3
    ///     only rows 7 to 56. Near miss: the 4:3 pass given the 16:9 list (the live window's) lists level-0 rows 0 to
    ///     6 its own view does not hold. The float path (the pass's FovY and aspect as float32, <c>Extents</c>) gives
    ///     the same counts.
    /// </summary>
    [Fact]
    public void Aspect_ChangesTheCut()
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), 0, 0);
        var position = new Vector3(2048f, 2048f, 5000f);
        var top = Math.Tan(Math.PI / 6);
        var wide = Outline(position, East, Up, North, top * 16 / 9, top, 300000.0);
        var narrow = Outline(position, East, Up, North, top * 4 / 3, top, 300000.0);
        var floatWide = TerrainClipmapViewCut.BuildOutline(position, East, Up, North, (float)(Math.PI / 3),
            16f / 9f, 300000.0, MinHeight, MaxHeight);

        Assert.Equal(Aspect16By9, CutCounts(frame, wide));
        Assert.Equal(Aspect4By3, CutCounts(frame, narrow));
        Assert.Equal(Aspect16By9, CutCounts(frame, floatWide));
        var wideRows = Rows(frame, 0, wide);
        var narrowRows = Rows(frame, 0, narrow);
        for (var r = 0; r < 64; r++)
        {
            Assert.False(wideRows[r].IsEmpty);
            Assert.Equal(r is < 7 or > 56, narrowRows[r].IsEmpty);
        }
    }

    /// <summary>
    ///     A level 0 of 2,048 texels (design 5.6, R2-31): 128 rows and columns; no polygon 25,473 patches (level 1 not
    ///     drawn); looking east 16:9 6,498 with every level-0 row 0 to 127 kept. Near misses: the 64-row clip of the
    ///     game's width (level 0 then lists at most 4,096); level 1 kept.
    /// </summary>
    [Fact]
    public void Level0Width2048_CutsTheWiderLevel()
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), 0, 0, 2048);
        var top = Math.Tan(Math.PI / 6);
        var east = Outline(new Vector3(2048f, 2048f, 5000f), East, Up, North, top * 16 / 9, top, 300000.0);

        Assert.Equal(NoPolygon2048, CutCounts(frame, null));
        Assert.Equal(25473, Cut(frame, null).Total);
        Assert.Equal(East2048, CutCounts(frame, east));
        Assert.Equal(6498, Cut(frame, east).Total);
        var rows = Rows(frame, 0, east);
        Assert.Equal(128, rows.Length);
        Assert.All(rows, row => Assert.False(row.IsEmpty));
    }

    /// <summary>
    ///     BMT's far plane makes the level-4 circle inert (design 5.7, e2 lines 6, 13, 20 and 27): with R 16 cells and
    ///     z 128 the far plane is 379,058 / 418,175 / 384,851 / 390,643 at the four cameras (within 1 unit), and the
    ///     circle alone on full rows then keeps all 2,945 level-4 patches. Near miss: a far of 300,000 keeps 2,611 at
    ///     cell (0, 0) (e2 line 3).
    /// </summary>
    /// <param name="cellX">The camera's cell X (its center).</param>
    /// <param name="cellY">The camera's cell Y.</param>
    /// <param name="expectedFar">e2's BMT far plane.</param>
    [Theory]
    [InlineData(0, 0, 379058.0)]
    [InlineData(-30, 20, 418175.0)]
    [InlineData(95, 95, 384851.0)]
    [InlineData(100, 100, 390643.0)]
    public void BmtFarPlane_LeavesTheCircleInert(int cellX, int cellY, double expectedFar)
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), cellX, cellY);
        var far = TerrainClipmapViewPolicy.PerspectiveFarPlane(65536f, 128f, 4096f, (float)frame.Reach);
        var rows = TerrainClipmapViewOutline.FullRows();

        TerrainClipmapViewOutline.ClampLevel4(rows);
        TerrainClipmapViewOutline.ApplyLevel4Circle(rows, TerrainClipmapViewOutline.WindowOrigin(frame, 4,
            TerrainClipmapAxis.X), TerrainClipmapViewOutline.WindowOrigin(frame, 4, TerrainClipmapAxis.Y),
            frame.CameraX, frame.CameraY, far);

        Assert.Equal(expectedFar, far, 1.0);
        Assert.Equal(2945, CountLevel4(frame, rows));
    }

    /// <summary>
    ///     A superset check on the picture (design 9.2, the Inferred rule made testable): 32 x 32 = 1,024 rays across
    ///     the 16:9 frustum of a level camera at (2,048, 2,048, 5,000), each meeting the plane at minH within the far
    ///     plane, land on drawn ground whose patch is listed (480 rays land, 0 are missed in the mirror). Near miss: a
    ///     rule that keeps only patches whose center lies inside the outline drops edge patches some rays land on.
    /// </summary>
    [Fact]
    public void EveryPatchARayLandsOn_IsListed()
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), 0, 0);
        var far = TerrainClipmapViewPolicy.PerspectiveFarPlane(65536f, 5000f, 4096f, (float)frame.Reach);
        var top = Math.Tan(Math.PI / 6);
        var right = top * 16 / 9;
        var outline = Outline(new Vector3(2048f, 2048f, 5000f), East, Up, North, right, top, far);
        var listed = Listed(frame, outline);

        var landed = 0;
        for (var i = 0; i < 32; i++)
        {
            for (var j = 0; j < 32; j++)
            {
                var a = -right + (2 * right * (i + 0.5) / 32);
                var b = -top + (2 * top * (j + 0.5) / 32);
                if (b >= 0)
                {
                    continue;
                }

                var depth = (MinHeight - 5000.0) / b;
                if (depth > far || frame.DrawnLevelAt(2048.0 + depth, 2048.0 + (depth * a)) is not { } hit)
                {
                    continue;
                }

                landed++;
                var n = frame.PatchesPerSide(hit.Level);
                Assert.Contains(TerrainClipmapViewCut.Pack(hit.Level, hit.PatchX + (n / 2), hit.PatchY + (n / 2)),
                    listed);
            }
        }

        // The mirror counts 480 landing rays; the bound keeps the check from passing on a sample that lands nowhere.
        Assert.InRange(landed, 400, 1024);
    }

    /// <summary>
    ///     The list's order and packing: levels finest first, rows south to north, columns west to east (EDGE row 5);
    ///     an entry is column | row &lt;&lt; 11 | level &lt;&lt; 22 and unpacks to itself. A destination one entry
    ///     short writes all but one and counts one truncated. Near misses: columns outer; a truncated entry written
    ///     past the end or dropped silently (Truncated 0).
    /// </summary>
    [Fact]
    public void Entries_RunInTheGamesOrder_AndATruncationIsCounted()
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), 0, 0);
        var list = new uint[16257];
        var full = TerrainClipmapViewCut.Cut(frame, null, list);
        var shortList = new uint[16256];
        var cut = TerrainClipmapViewCut.Cut(frame, null, shortList);

        Assert.Equal(16257, full.Written);
        Assert.Equal(0, full.Truncated);
        Assert.Equal(TerrainClipmapViewCut.Pack(0, 0, 0), list[0]);
        Assert.Equal(TerrainClipmapViewCut.Pack(0, 1, 0), list[1]);
        Assert.Equal(TerrainClipmapViewCut.Pack(0, 0, 1), list[64]);
        Assert.Equal((uint)(5 | (7 << 11) | (3 << 22)), TerrainClipmapViewCut.Pack(3, 5, 7));
        TerrainClipmapViewCut.Unpack(list[16256], out var level, out var column, out var row);
        Assert.Equal(4, level);
        Assert.Equal(62, column);
        Assert.Equal(62, row);
        Assert.Equal(16256, cut.Written);
        Assert.Equal(1, cut.Truncated);
        Assert.Equal(16257, cut.Total);
    }

    /// <summary>
    ///     The hole is the previous drawn level's window, cut from the frame the pass is given (the DRAWN frame):
    ///     with level 0 one step east (E1's <c>FromCenters</c>), level 1 skips columns 18 to 49 (signed -14 to 17),
    ///     not 14 to 45. Near miss: the hole from the camera's own snap (column 14 skipped, 46 kept).
    /// </summary>
    [Fact]
    public void Holes_ComeFromTheGivenFrame()
    {
        var layout = TerrainClipmapLayoutTests.Appalachia();
        var drawn = TerrainClipmapFrame.FromCenters(layout, DrawnLevel0EastX, DrawnCentersY, 2048.0, 2048.0);
        var listed = Listed(drawn, null);

        // Row 32 (signed 0) lies inside the hole's rows [-14, 18) + 32 = [18, 50).
        Assert.Contains(TerrainClipmapViewCut.Pack(1, 14, 32), listed);
        Assert.Contains(TerrainClipmapViewCut.Pack(1, 17, 32), listed);
        Assert.DoesNotContain(TerrainClipmapViewCut.Pack(1, 18, 32), listed);
        Assert.DoesNotContain(TerrainClipmapViewCut.Pack(1, 49, 32), listed);
        Assert.Contains(TerrainClipmapViewCut.Pack(1, 50, 32), listed);
    }

    /// <summary>Refusals: a span of the wrong length, an undrawn level, a column past 1,023, a zero FOV.</summary>
    [Fact]
    public void Arguments_AreRefused()
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), 0, 0, 2048);

        Assert.Throws<ArgumentException>(() =>
            TerrainClipmapViewCut.InterimTouchRule(frame, 0, null, new TerrainClipmapRowRange[64]));
        Assert.Throws<ArgumentException>(() =>
            TerrainClipmapViewCut.InterimTouchRule(frame, 1, null, new TerrainClipmapRowRange[64]));
        Assert.Throws<ArgumentOutOfRangeException>(() => TerrainClipmapViewCut.Pack(0, 1024, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => TerrainClipmapViewCut.Extents(0f, 1f));
    }

    /// <summary>
    ///     A level is drawn only inside the next coarser drawn level's window (fix pass BEH-3). At a level 0 of 16,384
    ///     texels at cell (0, 0)'s center level 0's window, samples [4,736, 21,120) on both axes (center 12,928),
    ///     passes level 4's, [4,928, 21,312) on X (center 13,120) and [5,056, 21,440) on Y (center 13,248), on the west
    ///     and the south: level 0 keeps signed columns -500 to 511 ((4,928 - 12,928) / 16 = -500) and rows -492 to
    ///     511, so 1,012 x 1,004 = 1,016,048 patches, 0-based columns 12 to 1,023 and rows 20 to 1,023; level 4
    ///     keeps 63 (its hole, now level 0's drawn rectangle, x [-32, 31.25), y [-32, 30.75), skips what it
    ///     skipped). No gap: level 0's first column and row start on level 4's window edge. Near miss: the patches
    ///     past it listed (columns 0 to 11, rows 0 to 19: 1,048,576 at level 0).
    /// </summary>
    [Fact]
    public void Level0Width16384_ListsNoLevel0PatchPastLevel4sWindow()
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), 0, 0, 16384);
        var list = new uint[TerrainClipmapMemoryPlan.InstanceListEntries(frame.Level0Width)];

        var result = TerrainClipmapViewCut.Cut(frame, null, list);

        Assert.Equal(0, result.Truncated);
        Assert.Equal(1_016_048, result.Level0);
        Assert.Equal(63, result.Level4);
        var firstColumn = int.MaxValue;
        var lastColumn = int.MinValue;
        var firstRow = int.MaxValue;
        var lastRow = int.MinValue;
        foreach (var entry in list.AsSpan(0, result.Written))
        {
            TerrainClipmapViewCut.Unpack(entry, out var level, out var column, out var row);
            if (level == 0)
            {
                firstColumn = Math.Min(firstColumn, column);
                lastColumn = Math.Max(lastColumn, column);
                firstRow = Math.Min(firstRow, row);
                lastRow = Math.Max(lastRow, row);
            }
        }

        Assert.Equal(12, firstColumn);
        Assert.Equal(1023, lastColumn);
        Assert.Equal(20, firstRow);
        Assert.Equal(1023, lastRow);
        Assert.Equal(frame.WindowSamples(4, TerrainClipmapAxis.X).Start,
            frame.PatchSamples(0, TerrainClipmapAxis.X, firstColumn - 512).Start);
        Assert.Equal(frame.WindowSamples(4, TerrainClipmapAxis.Y).Start,
            frame.PatchSamples(0, TerrainClipmapAxis.Y, firstRow - 512).Start);
        Assert.Equal(new TerrainClipmapHole(-32, 31.25, -32, 30.75), frame.Hole(4)!.Value);
    }

    /// <summary>
    ///     Where the windows nest the clip of fix pass BEH-3 changes nothing: at the game's width and at 8,192 level 0
    ///     draws its whole window (4,096 and 262,144 patches with no outline). With level 4 hidden at 16,384 no coarser
    ///     level is drawn and level 0 is not clipped (1,048,576). Near misses: a clip at the game's or at 8,192's
    ///     width; a clip to a hidden level's window.
    /// </summary>
    /// <param name="width">Level 0's width.</param>
    /// <param name="hidden">The hidden levels.</param>
    /// <param name="patches">Level 0's patches with no outline.</param>
    [Theory]
    [InlineData(1024, 0, 4096)]
    [InlineData(8192, 0, 262144)]
    [InlineData(16384, 0b10000, 1048576)]
    public void NestingOrNoCoarserLevel_Level0IsNotClipped(int width, int hidden, int patches)
    {
        var layout = TerrainClipmapLayoutTests.Appalachia();
        var centersX = new int[5];
        var centersY = new int[5];
        var snapped = TerrainClipmapFrame.AtCellCenter(layout, 0, 0, width);
        for (var level = 0; level < 5; level++)
        {
            centersX[level] = snapped.Center(level, TerrainClipmapAxis.X);
            centersY[level] = snapped.Center(level, TerrainClipmapAxis.Y);
        }

        var frame = TerrainClipmapFrame.FromCenters(layout, centersX, centersY, 2048.0, 2048.0, width, hidden);
        var half = frame.PatchesPerSide(0) / 2;

        Assert.Equal(new TerrainClipmapSpan(-half, half), frame.DrawnPatchSpan(0, TerrainClipmapAxis.X));
        Assert.Equal(new TerrainClipmapSpan(-half, half), frame.DrawnPatchSpan(0, TerrainClipmapAxis.Y));
        Assert.Equal(frame.WindowSamples(0, TerrainClipmapAxis.X), frame.DrawnSamples(0, TerrainClipmapAxis.X));
        Assert.Equal(patches, Cut(frame, null).Level0);
    }

    private static TerrainClipmapViewOutline Outline(Vector3 position, Vector3 forward, Vector3 up, Vector3 right,
        double rightExtent, double topExtent, double far)
    {
        return TerrainClipmapViewOutline.Build(position, forward, up, right, rightExtent, topExtent, far, MinHeight,
            MaxHeight);
    }

    private static TerrainClipmapCutResult Cut(TerrainClipmapFrame frame, TerrainClipmapViewOutline? outline)
    {
        return TerrainClipmapViewCut.Cut(frame, outline,
            new uint[TerrainClipmapMemoryPlan.InstanceListEntries(frame.Level0Width)]);
    }

    private static int[] CutCounts(TerrainClipmapFrame frame, TerrainClipmapViewOutline? outline)
    {
        var result = Cut(frame, outline);
        Assert.Equal(0, result.Truncated);
        return Enumerable.Range(0, 5).Select(result.Count).ToArray();
    }

    private static HashSet<uint> Listed(TerrainClipmapFrame frame, TerrainClipmapViewOutline? outline)
    {
        var list = new uint[TerrainClipmapMemoryPlan.InstanceListEntries(frame.Level0Width)];
        var result = TerrainClipmapViewCut.Cut(frame, outline, list);
        return new HashSet<uint>(list.Take(result.Written));
    }

    private static TerrainClipmapRowRange[] Rows(TerrainClipmapFrame frame, int level,
        TerrainClipmapViewOutline outline)
    {
        var rows = new TerrainClipmapRowRange[frame.PatchesPerSide(level)];
        TerrainClipmapViewCut.LevelRows(frame, level, outline, rows);
        return rows;
    }

    private static int CountLevel4(TerrainClipmapFrame frame, TerrainClipmapRowRange[] rows)
    {
        var count = 0;
        for (var r = 0; r < 64; r++)
        {
            for (var c = 0; c < 64; c++)
            {
                if (rows[r].Contains(c) && frame.IsPatchDrawn(4, c - 32, r - 32))
                {
                    count++;
                }
            }
        }

        return count;
    }
}
