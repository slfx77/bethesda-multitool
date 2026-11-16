using BethesdaMultitool.Core.WorldData.TerrainClipmap;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.TerrainClipmap;

/// <summary>
///     The five grids for one camera in the game's no-camera state (design r2 5.1 to 5.3, 5.5, 5.6 and 5.8): windows,
///     texel origins, drawn edges (level 4 without its column 63 and row 63), the drawn level of a point, the ring
///     holes, the reach and the classification against the file. Synthetic values only: Appalachia's .lod and
///     resolution as the design states them (<see cref="TerrainClipmapLayoutTests.Appalachia" />), no file. Every
///     literal names its source beside it: round one's <c>d1_clipmap_vectors.txt</c> and <c>d2_ground_width.txt</c>
///     (levels 0 to 3, windows, widths), the round-two survey's <c>s2_edge_numbers.txt</c> and
///     <c>e2_circle_and_ends.txt</c> (level 4 with the clamp, reaches, past-file counts; the past-file counts equal the
///     EDGE verifier's emulated table, design 5.8), and hand arithmetic written in the test's comment; the partly-past
///     counts come from the s2 functions run by slice S2's <c>k1/s2_partly.py</c> (<c>k1/s2_partly.txt</c>).
/// </summary>
public sealed class TerrainClipmapFrameTests
{
    private const TerrainClipmapAxis X = TerrainClipmapAxis.X;

    private const TerrainClipmapAxis Y = TerrainClipmapAxis.Y;

    /// <summary>
    ///     Camera at the center of cell (0, 0), world (2,048, 2,048): d1 lines 4 to 8 (centers, windows, sample rects,
    ///     texel origins) and s2 line 2 to 6 (drawn ends, level 4 with the clamp: "+x 260,096 -x 256,000 +y 264,192 -y
    ///     251,904"; d1 line 9's 268,288 and 272,384 are round one's, with column and row 63).
    /// </summary>
    private static readonly CameraTable CellZero = new()
    {
        CentersX = [4, 8, 0, -16, 16],
        CentersY = [4, 0, 8, -8, 24],
        WorldStartX = [-14336, -28672, -65536, -139264, -253952],
        WorldEndX = [18432, 36864, 65536, 122880, 270336],
        WorldStartY = [-14336, -32768, -61440, -135168, -249856],
        WorldEndY = [18432, 32768, 69632, 126976, 274432],
        SampleFirstX = [12416, 11968, 10816, 8512, 4928],
        SampleLastX = [13439, 14015, 14911, 16703, 21311],
        SampleFirstY = [12416, 11840, 10944, 8640, 5056],
        SampleLastY = [13439, 13887, 15039, 16831, 21439],
        TexelX = [12416, 5984, 2704, 1064, 308],
        TexelY = [12416, 5920, 2736, 1080, 316],
        PlusX = [16384, 34816, 63488, 120832, 260096],
        MinusX = [16384, 30720, 67584, 141312, 256000],
        PlusY = [16384, 30720, 67584, 124928, 264192],
        MinusY = [16384, 34816, 63488, 137216, 251904]
    };

    /// <summary>
    ///     Camera at the center of cell (-30, 20), world (-120,832, 83,968): d1 lines 23 to 27 and s2 lines 11 to 15
    ///     (level 4 "+x 251,904 -x 264,192 +y 313,344 -y 202,752"; round one's d1 line 28 had 260,096 and 321,536).
    /// </summary>
    private static readonly CameraTable CellWest = new()
    {
        CentersX = [-236, -232, -224, -208, -240],
        CentersY = [164, 160, 168, 184, 280],
        WorldStartX = [-137216, -151552, -180224, -237568, -385024],
        WorldEndX = [-104448, -86016, -49152, 24576, 139264],
        WorldStartY = [67584, 49152, 20480, -36864, -118784],
        WorldEndY = [100352, 114688, 151552, 225280, 405504],
        SampleFirstX = [8576, 8128, 7232, 5440, 832],
        SampleLastX = [9599, 10175, 11327, 13631, 17215],
        SampleFirstY = [14976, 14400, 13504, 11712, 9152],
        SampleLastY = [15999, 16447, 17599, 19903, 25535],
        TexelX = [8576, 4064, 1808, 680, 52],
        TexelY = [14976, 7200, 3376, 1464, 572],
        PlusX = [16384, 34816, 71680, 145408, 251904],
        MinusX = [16384, 30720, 59392, 116736, 264192],
        PlusY = [16384, 30720, 67584, 141312, 313344],
        MinusY = [16384, 34816, 63488, 120832, 202752]
    };

    // s2 lines 2 to 7 (and the same lines for every camera of s2): "L0: patches 4096", "L1..L3: patches 3072", "L4:
    // patches 2945 (no L4 clamp 3072)", "total patches 16,257 (no L4 clamp 16,384)".
    private static readonly int[] GamePatchesPerLevel = [4096, 3072, 3072, 3072, 2945];

    // Holes of 5.5 at cell (0, 0) (d1 lines 17 to 20: "L1 skips patches x [-18, 13] y [-14, 17]", "L2 ... x [-14, 17]
    // y [-18, 13]", "L3 ... x [-14, 17] y [-14, 17]", "L4 ... x [-18, 13] y [-18, 13]"), as half-open edges [a, b + 1).
    private static readonly double[] CellZeroHoleStartX = [-18, -14, -14, -18];

    private static readonly double[] CellZeroHoleEndX = [14, 18, 18, 14];

    private static readonly double[] CellZeroHoleStartY = [-14, -18, -14, -18];

    private static readonly double[] CellZeroHoleEndY = [18, 14, 18, 14];

    // Holes at cell (-30, 20) (d1 lines 36 to 39): L1 x [-18, 13] y [-14, 17]; L2 x [-18, 13] y [-18, 13]; L3 x [-18,
    // 13] y [-18, 13]; L4 x [-14, 17] y [-22, 9].
    private static readonly double[] WestHoleStartX = [-18, -18, -18, -14];

    private static readonly double[] WestHoleEndX = [14, 14, 14, 18];

    private static readonly double[] WestHoleStartY = [-14, -18, -18, -22];

    private static readonly double[] WestHoleEndY = [18, 14, 14, 10];

    // Design 5.8 table (EDGE emulated; s2 lines 29 to 33 equal): camera at the center of cell (95, 95).
    private static readonly int[] WhollyPast95 = [0, 1396, 2148, 2010, 2203];

    private static readonly int[] Partly95 = [0, 0, 0, 36, 28];

    private static readonly double[] East95 = [-1.0, 2.5, 11.5, 25.5, 59.5];

    private static readonly double[] North95 = [-1.0, 3.5, 12.5, 26.5, 60.5];

    // Design 5.8 table; s2 lines 38 to 42: camera at the center of cell (100, 100).
    private static readonly int[] WhollyPast100 = [3072, 2308, 2304, 2414, 2063];

    private static readonly int[] Partly100 = [0, 0, 0, 28, 36];

    private static readonly double[] East100 = [4.0, 8.5, 15.5, 33.5, 59.5];

    private static readonly double[] North100 = [4.0, 7.5, 16.5, 34.5, 60.5];

    // Design 5.8 table; s2 lines 47 to 51: camera at the center of cell (-100, -100), west and south.
    private static readonly int[] WhollyPastMinus100 = [2496, 2180, 2240, 2118, 2044];

    private static readonly int[] PartlyMinus100 = [0, 0, 0, 36, 34];

    private static readonly double[] WestMinus100 = [3.0, 6.5, 15.5, 29.5, 57.5];

    private static readonly double[] SouthMinus100 = [3.0, 7.5, 14.5, 28.5, 56.5];

    // d2 lines 3 to 6: "W0 2048: kept levels [0, 2, 3, 4]", "W0 4096: ... [0, 3, 4]", "W0 8192: ... [0, 4]", "W0 16384:
    // ... [0, 4]".
    private static readonly int[] DrawnAt2048 = [0, 2, 3, 4];

    private static readonly int[] DrawnAt4096 = [0, 3, 4];

    private static readonly int[] DrawnAt8192 = [0, 4];

    private static readonly int[] AllLevels = [0, 1, 2, 3, 4];

    // E1 (addendum of November 15): cell (0, 0)'s centers with level 0 one step (8 snap units, one cell) east, as the
    // third camera of 5.5 snaps it (d1 line 42: "L0 centre (512u) (12, 4)").
    private static readonly int[] Level0OneStepEastX = [12, 8, 0, -16, 16];

    // E1: level 0 at 44 (origin -300 plus 43 steps of 8): its window, world [22,528 - 16,384, 22,528 + 16,384) =
    // [6,144, 38,912), passes level 1's [-28,672, 36,864) on the east (by hand).
    private static readonly int[] Level0OutsideLevel1X = [44, 8, 0, -16, 16];

    private static readonly int[] FourCenters = [4, 8, 0, -16];

    // 5 is not -300 plus a multiple of 8 (305 rem 8 = 1).
    private static readonly int[] Level0OffLatticeX = [5, 8, 0, -16, 16];

    // 600,004 = -300 + 75,038 x 8 is on level 0's lattice but past 2^28 / 512 + 8 = 524,296 snap units.
    private static readonly int[] Level0TooFarX = [600004, 8, 0, -16, 16];

    /// <summary>
    ///     Both cameras' tables of design r2 5.5. Near misses: the old cell origin 128 (c - CellMin) puts level 0's
    ///     texel origin at 12,352 (5.5), not 12,416; a window of 1,025 texels ends one sample later (13,440, not
    ///     13,439); "16 x 2^L cells" windows double every width (level 1 [-61,440, 69,632) instead of [-28,672,
    ///     36,864)); level 4 with its column and row 63 ends +x 268,288 and +y 272,384 (round one's d1 line 9); a floor
    ///     snap moves level 1 to (-8, 0) and level 4 to (-240, -232) (d1 line 5 and 8).
    /// </summary>
    [Fact]
    public void CellZeroCenter_MatchesTheTableOfDesign55()
    {
        AssertTable(TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), 0, 0), CellZero);
    }

    /// <summary>
    ///     The second camera of design r2 5.5 (same near misses as the first; round one's +x end 260,096).
    /// </summary>
    [Fact]
    public void CellMinus30Plus20Center_MatchesTheTableOfDesign55()
    {
        AssertTable(TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), -30, 20), CellWest);
    }

    /// <summary>
    ///     The 16 points of design r2 5.5: the finest drawn level holding the point and its signed patch (d1 lines 10
    ///     to 16 and 29 to 35). The two R2 points read "none" (-1): (266,048, 2,048) lies in level 4's column 63, x
    ///     [262,144, 270,336), and (2,048, 270,000) in its row 63, y [266,240, 274,432) (5.5); near miss: level 4, as
    ///     round one said (the window holds both). (302,048, 2,048) and (179,168, 83,968) lie past level 4's window
    ///     (d1).
    /// </summary>
    [Theory]
    [InlineData(0, 12048.0, 2048.0, 0, 19, 0)]
    [InlineData(0, 22048.0, 2048.0, 1, 17, 2)]
    [InlineData(0, 52048.0, 2048.0, 2, 25, -1)]
    [InlineData(0, 102048.0, 2048.0, 3, 26, 1)]
    [InlineData(0, 202048.0, 2048.0, 4, 23, -2)]
    [InlineData(0, -127952.0, 2048.0, 3, -30, 1)]
    [InlineData(0, 266048.0, 2048.0, -1, 0, 0)]
    [InlineData(0, 302048.0, 2048.0, -1, 0, 0)]
    [InlineData(0, 2048.0, 270000.0, -1, 0, 0)]
    [InlineData(1, -110832.0, 83968.0, 0, 19, 0)]
    [InlineData(1, -100832.0, 83968.0, 1, 17, 2)]
    [InlineData(1, -70832.0, 83968.0, 2, 21, -1)]
    [InlineData(1, -20832.0, 83968.0, 3, 20, -3)]
    [InlineData(1, 79168.0, 83968.0, 4, 24, -8)]
    [InlineData(1, -250832.0, 83968.0, 4, -16, -8)]
    [InlineData(1, 179168.0, 83968.0, -1, 0, 0)]
    public void DrawnLevelAt_TheSixteenPoints(int camera, double x, double y, int level, int patchX, int patchY)
    {
        var frame = camera == 0
            ? TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), 0, 0)
            : TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), -30, 20);

        var hit = frame.DrawnLevelAt(x, y);

        if (level < 0)
        {
            Assert.False(hit.HasValue);
        }
        else
        {
            Assert.True(hit.HasValue);
            Assert.Equal(new TerrainClipmapPatch(level, patchX, patchY), hit.Value);
            Assert.True(frame.IsPatchDrawn(level, patchX, patchY));
        }
    }

    /// <summary>
    ///     The ring holes of design r2 5.5 at both cameras (d1 lines 17 to 20 and 36 to 39), and the patch just inside
    ///     and just outside each hole's west edge. Near misses: the hole cut from the level's own center (always [-16,
    ///     16)); a hole one patch wider or narrower.
    /// </summary>
    [Fact]
    public void Holes_BothCameras_AreThePreviousLevelsWindow()
    {
        AssertHoles(TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), 0, 0), CellZeroHoleStartX,
            CellZeroHoleEndX, CellZeroHoleStartY, CellZeroHoleEndY);
        AssertHoles(TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), -30, 20), WestHoleStartX,
            WestHoleEndX, WestHoleStartY, WestHoleEndY);
    }

    /// <summary>
    ///     The third camera of design r2 5.5, cell (0, 0) + 3,000 x, world (5,048, 2,048): level 0 moves alone. d1 line
    ///     42: "L0 centre (512u) (12, 4) ... window x (-10240, 22528) ... texel x0 12544"; line 55: "L1 skips patches x
    ///     [-14, 17]"; s2 line 24: level 4 "+x 257,096 -x 259,000". Near miss: a level-1 hole that stays at cell (0,
    ///     0)'s [-18, 13].
    /// </summary>
    [Fact]
    public void ThirdCamera_MovesLevel0Only()
    {
        var frame = new TerrainClipmapFrame(TerrainClipmapLayoutTests.Appalachia(), 5048.0, 2048.0);
        var hole = frame.Hole(1)!.Value;
        var level4 = frame.DrawnEdgesFromCamera(4);

        Assert.Equal(12, frame.Center(0, X));
        Assert.Equal(new TerrainClipmapSpan(-10240, 22528), frame.WindowWorld(0, X));
        Assert.Equal(12544, frame.TexelOrigin(0, X));
        Assert.Equal(-14.0, hole.StartX);
        Assert.Equal(18.0, hole.EndX);
        Assert.Equal(257096.0, level4.PlusX);
        Assert.Equal(259000.0, level4.MinusX);
        for (var level = 1; level < 5; level++)
        {
            Assert.Equal(CellZero.CentersX[level], frame.Center(level, X));
        }
    }

    /// <summary>
    ///     E1: a frame built from the centers a camera snaps to equals the camera-built frame in every member, at both
    ///     cameras of design r2 5.5: the whole table (centers, windows, sample rects, texel origins, drawn edges,
    ///     nesting), the holes, the patch counts and the reach. Near miss: a factory that drops a center (the table's
    ///     centers then differ) or that computes the reach from the windows instead of the drawn patches (382,324,
    ///     not 370,739).
    /// </summary>
    /// <param name="camera">0: the center of cell (0, 0); 1: the center of cell (-30, 20).</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void FromCenters_TheCamerasOwnCenters_GiveTheCameraBuiltFrame(int camera)
    {
        var layout = TerrainClipmapLayoutTests.Appalachia();
        var built = camera == 0
            ? TerrainClipmapFrame.AtCellCenter(layout, 0, 0)
            : TerrainClipmapFrame.AtCellCenter(layout, -30, 20);
        var table = camera == 0 ? CellZero : CellWest;

        var given = TerrainClipmapFrame.FromCenters(layout, table.CentersX, table.CentersY, built.CameraX,
            built.CameraY);

        AssertTable(given, table);
        Assert.Equal(built.Reach, given.Reach);
        Assert.Equal(16257, given.TotalPatchesDrawn());
        for (var level = 0; level < 5; level++)
        {
            Assert.Equal(built.Hole(level), given.Hole(level));
            Assert.Equal(built.Census(level), given.Census(level));
        }
    }

    /// <summary>
    ///     E1: level 0 one step east of cell (0, 0)'s snap with the other four centers unmoved, the camera left at
    ///     (2,048, 2,048): the given center is used (12, window [-10,240, 22,528), level 1's hole x [-14, 18) as at the
    ///     third camera of 5.5), the drawn edge east is 22,528 - 2,048 = 20,480 from the camera, and the windows still
    ///     nest. Near miss: the camera's own centers (level 0 at 4, hole [-18, 14), edge 16,384).
    /// </summary>
    [Fact]
    public void FromCenters_Level0OneStepEast_StillNests()
    {
        var frame = TerrainClipmapFrame.FromCenters(TerrainClipmapLayoutTests.Appalachia(), Level0OneStepEastX,
            CellZero.CentersY, 2048.0, 2048.0);
        var hole = frame.Hole(1)!.Value;

        Assert.Equal(12, frame.Center(0, X));
        Assert.Equal(new TerrainClipmapSpan(-10240, 22528), frame.WindowWorld(0, X));
        Assert.Equal(-14.0, hole.StartX);
        Assert.Equal(18.0, hole.EndX);
        Assert.Equal(20480.0, frame.DrawnEdgesFromCamera(0).PlusX);
        Assert.True(frame.WindowsNest);
    }

    /// <summary>
    ///     E1: a level-0 center outside level 1's window does not nest: level 0 at 44 spans world [6,144, 38,912) on
    ///     X, past level 1's east edge 36,864 (by hand). Near miss: the camera's own centers, which always nest (true).
    /// </summary>
    [Fact]
    public void FromCenters_Level0OutsideLevel1_DoesNotNest()
    {
        var layout = TerrainClipmapLayoutTests.Appalachia();

        var frame = TerrainClipmapFrame.FromCenters(layout, Level0OutsideLevel1X, CellZero.CentersY, 2048.0, 2048.0);

        Assert.Equal(new TerrainClipmapSpan(6144, 38912), frame.WindowWorld(0, X));
        Assert.False(frame.WindowsNest);
        Assert.True(TerrainClipmapFrame.AtCellCenter(layout, 0, 0).WindowsNest);
    }

    /// <summary>
    ///     E1's refusals: four centers, a center off its level's lattice, and a lattice center past the camera bound
    ///     (BMT's). Near miss: a factory that takes any int (a world coordinate passed by mistake builds a frame).
    /// </summary>
    [Fact]
    public void FromCenters_RefusesTheWrongCountAndCentersNoCameraSnapsTo()
    {
        var layout = TerrainClipmapLayoutTests.Appalachia();

        Assert.Throws<ArgumentException>(() =>
            TerrainClipmapFrame.FromCenters(layout, FourCenters, CellZero.CentersY, 2048.0, 2048.0));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TerrainClipmapFrame.FromCenters(layout, Level0OffLatticeX, CellZero.CentersY, 2048.0, 2048.0));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TerrainClipmapFrame.FromCenters(layout, Level0TooFarX, CellZero.CentersY, 2048.0, 2048.0));
    }

    /// <summary>
    ///     A hidden level (slice K2-1a, a level being refilled whole) is not drawn: level 0 hidden at cell (0, 0)
    ///     leaves levels 1 to 4, level 1 cuts no hole (4,096 patches, drawing level 0's ground), total 4,096 + 2 x
    ///     3,072 + 2,945 = 13,185; a point of level 0's area is level 1's. A mask bit above level 4 is refused. Near
    ///     miss: the hidden level still drawn (16,257, level 1's hole kept and level 0's area drawn by nobody).
    /// </summary>
    [Fact]
    public void FromCenters_HiddenLevel_IsNotDrawnAndCutsNoHole()
    {
        var layout = TerrainClipmapLayoutTests.Appalachia();

        var frame = TerrainClipmapFrame.FromCenters(layout, CellZero.CentersX, CellZero.CentersY, 2048.0, 2048.0,
            hiddenLevels: 1);

        Assert.False(frame.IsDrawn(0));
        Assert.Null(frame.Hole(1));
        Assert.Equal(4096, frame.Census(1).Drawn);
        Assert.Equal(13185, frame.TotalPatchesDrawn());
        Assert.Equal(1, Hit(frame, 12048.0, 2048.0).Level);
        Assert.Throws<ArgumentOutOfRangeException>(() => TerrainClipmapFrame.FromCenters(layout, CellZero.CentersX,
            CellZero.CentersY, 2048.0, 2048.0, hiddenLevels: 32));
    }

    /// <summary>
    ///     Patches drawn with no view polygon: 4,096 / 3,072 / 3,072 / 3,072 / 2,945, total 16,257, and the windows
    ///     nest, at all six cameras of s2 (lines 2 to 7, 11 to 16, 20 to 25, 29 to 34, 38 to 43, 47 to 52). Near
    ///     misses: level 4 with its column and row 63 drawn (3,072, total 16,384, s2's "no L4 clamp"); a hole that is
    ///     not subtracted (4,096 a level).
    /// </summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(-30, 20)]
    [InlineData(95, 95)]
    [InlineData(100, 100)]
    [InlineData(-100, -100)]
    public void PatchCounts_AreTheGamesAtEveryCamera(int cellX, int cellY)
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), cellX, cellY);
        var drawn = Enumerable.Range(0, 5).Select(level => frame.Census(level).Drawn).ToArray();

        Assert.Equal(GamePatchesPerLevel, drawn);
        Assert.Equal(16257, frame.TotalPatchesDrawn());
        Assert.True(frame.WindowsNest);
        Assert.Equal(AllLevels, frame.DrawnLevels.ToArray());
    }

    /// <summary>
    ///     The third camera of s2 (cell (0, 0) + 3,000 x) counts 16,257 too and nests (s2 lines 20 to 25).
    /// </summary>
    [Fact]
    public void PatchCounts_TheThirdCamera()
    {
        var frame = new TerrainClipmapFrame(TerrainClipmapLayoutTests.Appalachia(), 5048.0, 2048.0);

        Assert.Equal(16257, frame.TotalPatchesDrawn());
        Assert.True(frame.WindowsNest);
    }

    /// <summary>
    ///     The reach, the farthest drawn patch corner (e2 line 1: "farthest drawn corner 370739"; line 8: "409856"). By
    ///     hand at cell (0, 0): level 4's drawn corner (262,144, 266,240) is (260,096, 264,192) from the camera,
    ///     sqrt(67,649,929,216 + 69,797,412,864) = 370,738.9. Near miss: level 4's column and row 63 counted, corner
    ///     (270,336, 274,432): sqrt(268,288^2 + 272,384^2) = about 382,324.
    /// </summary>
    [Fact]
    public void Reach_IsTheFarthestDrawnCorner()
    {
        var layout = TerrainClipmapLayoutTests.Appalachia();

        Assert.Equal(370739.0, TerrainClipmapFrame.AtCellCenter(layout, 0, 0).Reach, 0.5);
        Assert.Equal(409856.0, TerrainClipmapFrame.AtCellCenter(layout, -30, 20).Reach, 0.5);
    }

    /// <summary>
    ///     Past the file at the center of cell (95, 95) (design r2 5.8 table, EDGE emulated; s2 lines 29 to 33): wholly
    ///     past 0 / 1,396 / 2,148 / 2,010 / 2,203; reach east -1.0 / 2.5 / 11.5 / 25.5 / 59.5 and north -1.0 / 3.5 /
    ///     12.5 / 26.5 / 60.5 cells. Partly past 0 / 0 / 0 / 36 / 28 (<c>k1/s2_partly.txt</c>). Near miss: level 4's
    ///     window instead of its drawn rectangle (east 59.5 + 2 = 61.5 cells, one 256-sample patch more).
    /// </summary>
    [Fact]
    public void PastTheFile_Cell95_95()
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), 95, 95);

        AssertPastFile(frame, WhollyPast95, Partly95);
        Assert.Equal(East95, Reaches(frame, edges => edges.PlusX));
        Assert.Equal(North95, Reaches(frame, edges => edges.PlusY));
    }

    /// <summary>
    ///     Past the file at the center of cell (100, 100) (5.8 table; s2 lines 38 to 42): wholly past 3,072 / 2,308 /
    ///     2,304 / 2,414 / 2,063; reach east 4.0 / 8.5 / 15.5 / 33.5 / 59.5, north 4.0 / 7.5 / 16.5 / 34.5 / 60.5.
    ///     Partly 0 / 0 / 0 / 28 / 36. Hand arithmetic for level 3 (C (816, 824); center sample x 816 x 16 + 12,864 =
    ///     25,920, y 26,048; patches of 128 samples; hole x [-18, 13] y [-18, 13], from level 2's C (800, 808)): wholly
    ///     past on x for px &gt;= -1 (33 columns), on y for py &gt;= -2 (34 rows): 33 x 64 + 34 x 64 - 33 x 34 = 3,166,
    ///     less 15 x 32 + 16 x 32 - 15 x 16 = 752 inside the hole = 2,414 (the table's); partly: column -2 (x [25,664,
    ///     25,792)) for py &lt;= -3 (30) and row -3 for px &lt;= -2 (31), less their crossing (1) = 60, less 16 + 17 -
    ///     1 = 32 in the hole = 28. Level 0's center sits on the file's east and north edge (804 x 16 + 12,864 = 25,728
    ///     = res): wholly past exactly when px &gt;= 0 or py &gt;= 0, 4,096 - 1,024 = 3,072, none partly.
    /// </summary>
    [Fact]
    public void PastTheFile_Cell100_100()
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), 100, 100);

        AssertPastFile(frame, WhollyPast100, Partly100);
        Assert.Equal(East100, Reaches(frame, edges => edges.PlusX));
        Assert.Equal(North100, Reaches(frame, edges => edges.PlusY));
        Assert.Equal(TerrainClipmapFileExtent.Partly, frame.PatchFileExtent(3, -2, -3));
        Assert.Equal(TerrainClipmapFileExtent.WhollyPast, frame.PatchFileExtent(3, -1, -3));
        Assert.Equal(TerrainClipmapFileExtent.Inside, frame.PatchFileExtent(3, -3, -4));
        Assert.Equal(TerrainClipmapFileExtent.Inside, frame.PatchFileExtent(0, -1, -1));
        Assert.Equal(TerrainClipmapFileExtent.WhollyPast, frame.PatchFileExtent(0, 0, -1));
        Assert.Equal(TerrainClipmapFileExtent.WhollyPast, frame.PatchFileExtent(0, -1, 0));
    }

    /// <summary>
    ///     Past the file at the center of cell (-100, -100) (5.8 table; s2 lines 47 to 51): wholly past 2,496 / 2,180 /
    ///     2,240 / 2,118 / 2,044; reach west 3.0 / 6.5 / 15.5 / 29.5 / 57.5, south 3.0 / 7.5 / 14.5 / 28.5 / 56.5.
    ///     Partly 0 / 0 / 0 / 36 / 34; level-3 patch (-3, -4) covers samples [-64, 64) on both axes: Partly
    ///     (<c>k1/s2_partly.txt</c>). Near miss: the file taken as cells -100 to 100 (samples 64 to 25,663), which the
    ///     game does not: samples 0 to 63 are inside (5.8), so level 0 would reach 3.5 cells, not 3.0.
    /// </summary>
    [Fact]
    public void PastTheFile_CellMinus100_Minus100()
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), -100, -100);

        AssertPastFile(frame, WhollyPastMinus100, PartlyMinus100);
        Assert.Equal(WestMinus100, Reaches(frame, edges => edges.MinusX));
        Assert.Equal(SouthMinus100, Reaches(frame, edges => edges.MinusY));
        Assert.Equal(TerrainClipmapFileExtent.Partly, frame.PatchFileExtent(3, -3, -4));
    }

    /// <summary>
    ///     A level-0 width of 2,048 (design r2 5.6; d2 lines 3 and 15): levels 0, 2, 3 and 4 drawn; level 0 [-30,720,
    ///     34,816) on both axes; level 2's hole x [-15, 17), y [-17, 15). The point (36,000, 2,048) is level 2's (by
    ///     hand: past level 0's 34,816; sample 36,000 / 32 + 12,864 = 13,989, level 2's center sample 12,864, (13,989 -
    ///     12,864) / 64 = 17.6, patch 17; y (12,928 - 12,992) / 64 = -1). Near miss: level 1 kept (it would hold the
    ///     point, its window ending at 36,864, and cut level 2's hole at its own window, x [-14, 18)).
    /// </summary>
    [Fact]
    public void Level0Width2048_DropsLevel1()
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), 0, 0, 2048);
        var hole = frame.Hole(2)!.Value;

        Assert.Equal(DrawnAt2048, frame.DrawnLevels.ToArray());
        Assert.False(frame.IsDrawn(1));
        Assert.Equal(0, frame.Census(1).Drawn);
        Assert.Equal(new TerrainClipmapSpan(-30720, 34816), frame.WindowWorld(0, X));
        Assert.Equal(new TerrainClipmapSpan(-30720, 34816), frame.WindowWorld(0, Y));
        Assert.Equal(new TerrainClipmapHole(-15, 17, -17, 15), hole);
        Assert.Equal(new TerrainClipmapPatch(2, 17, -1), Hit(frame, 36000.0, 2048.0));
        Assert.Equal(128, frame.PatchesPerSide(0));
        Assert.Equal(16384, frame.Census(0).Drawn);
    }

    /// <summary>
    ///     A level-0 width of 4,096 (d2 lines 4 and 16): levels 0, 3 and 4; level 0 [-63,488, 67,584); level 3's hole x
    ///     [-13.5, 18.5), y [-14.5, 17.5), fractional, so a level-3 patch is skipped only when wholly inside: x -14
    ///     (covering [-14, -13)) and 18 are drawn, -13 and 17 are not. Near miss: a hole rounded to whole patches
    ///     ([-14, 19) skips -14 and 18; [-13, 18) draws 17).
    /// </summary>
    [Fact]
    public void Level0Width4096_HoleIsFractional()
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), 0, 0, 4096);

        Assert.Equal(DrawnAt4096, frame.DrawnLevels.ToArray());
        Assert.Equal(new TerrainClipmapSpan(-63488, 67584), frame.WindowWorld(0, X));
        Assert.Equal(new TerrainClipmapHole(-13.5, 18.5, -14.5, 17.5), frame.Hole(3)!.Value);
        Assert.True(frame.IsPatchDrawn(3, -14, 0));
        Assert.False(frame.IsPatchDrawn(3, -13, 0));
        Assert.False(frame.IsPatchDrawn(3, 17, 0));
        Assert.True(frame.IsPatchDrawn(3, 18, 0));
    }

    /// <summary>
    ///     A level-0 width of 8,192 (d2 lines 5 and 17): levels 0 and 4; level 0 [-129,024, 133,120); level 4's hole x
    ///     [-16.75, 15.25), y [-17.25, 14.75).
    /// </summary>
    [Fact]
    public void Level0Width8192_KeepsLevels0And4()
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), 0, 0, 8192);

        Assert.Equal(DrawnAt8192, frame.DrawnLevels.ToArray());
        Assert.Equal(new TerrainClipmapSpan(-129024, 133120), frame.WindowWorld(0, X));
        Assert.Equal(new TerrainClipmapHole(-16.75, 15.25, -17.25, 14.75), frame.Hole(4)!.Value);
        Assert.True(frame.WindowsNest);
    }

    /// <summary>
    ///     A level-0 width of 16,384 (design r2 5.6 R2; s2 lines 59 and 60; d2 line 18): level 0's window [-260,096,
    ///     264,192); level 4 drawn x [-253,952, 262,144), y [-249,856, 266,240). The windows no longer nest, so level 0
    ///     is drawn only inside level 4's window (fix pass BEH-3): x [-253,952, 264,192), y [-249,856, 264,192), and
    ///     the strip x [-260,096, -253,952) that design 5.6 gave level 0 alone is nobody's ((-257,000, 2,048), as at
    ///     the game's width). Level 4's hole is level 0's drawn rectangle: x [-32, 31.25), y [-32, 30.75) ((4,928 -
    ///     13,120) / 256 = -32; it was [-32.75, 31.25) and [-33.25, 30.75) from the window), and it skips the same
    ///     patches. Level 4 alone draws y [264,192, 266,240) ((2,048, 265,000): level 4, patch (-1, 30) by hand: x
    ///     (12,928 - 13,120) / 256 = -0.75, y (265,000 / 32 + 12,864 - 13,248) / 256 = 30.8); on +x level 4 ends
    ///     inside level 0 ((263,000, 2,048) is level 0's); (2,048, 267,000) is nobody's. Level 4 then draws only row
    ///     30 (by hand: a patch is skipped when px &lt;= 30 and py &lt;= 29; px 31 and py 31 are the clamp), 63
    ///     patches; level 0 1,012 x 1,004. Near misses: level 0 drawn past level 4's window ((-257,000, 2,048) level
    ///     0's, 1,048,576 patches); the hole rounded outward to whole patches, y [-32, 31) (row 30 skipped too: 0
    ///     patches); level 4's column 63 drawn (64 patches).
    /// </summary>
    [Fact]
    public void Level0Width16384_TheStrips()
    {
        var layout = TerrainClipmapLayoutTests.Appalachia();
        var frame = TerrainClipmapFrame.AtCellCenter(layout, 0, 0, 16384);

        Assert.Equal(DrawnAt8192, frame.DrawnLevels.ToArray());
        Assert.Equal(new TerrainClipmapSpan(-260096, 264192), frame.WindowWorld(0, X));
        Assert.Equal(new TerrainClipmapSpan(-253952, 262144), frame.DrawnWorld(4, X));
        Assert.Equal(new TerrainClipmapSpan(-249856, 266240), frame.DrawnWorld(4, Y));
        Assert.Equal(new TerrainClipmapSpan(-253952, 264192), frame.DrawnWorld(0, X));
        Assert.Equal(new TerrainClipmapSpan(-249856, 264192), frame.DrawnWorld(0, Y));
        Assert.Equal(new TerrainClipmapHole(-32, 31.25, -32, 30.75), frame.Hole(4)!.Value);
        Assert.False(frame.DrawnLevelAt(-257000.0, 2048.0).HasValue);
        Assert.Equal(0, Hit(frame, -253000.0, 2048.0).Level);
        Assert.False(TerrainClipmapFrame.AtCellCenter(layout, 0, 0).DrawnLevelAt(-257000.0, 2048.0).HasValue);
        Assert.Equal(1012 * 1004, frame.Census(0).Drawn);
        Assert.Equal(new TerrainClipmapPatch(4, -1, 30), Hit(frame, 2048.0, 265000.0));
        Assert.Equal(0, Hit(frame, 263000.0, 2048.0).Level);
        Assert.False(frame.DrawnLevelAt(2048.0, 267000.0).HasValue);
        Assert.Equal(63, frame.Census(4).Drawn);
        Assert.False(frame.WindowsNest);
    }

    /// <summary>
    ///     A level-0 width that is not a power of two from 1,024 to 16,384 is refused, and so is a camera that is not
    ///     finite (near miss: a frame built on them). A level not drawn has no drawn rectangle.
    /// </summary>
    [Fact]
    public void Arguments_OutOfRange_AreRefused()
    {
        var layout = TerrainClipmapLayoutTests.Appalachia();

        Assert.Throws<ArgumentOutOfRangeException>(() => new TerrainClipmapFrame(layout, 0.0, 0.0, 512));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TerrainClipmapFrame(layout, 0.0, 0.0, 3072));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TerrainClipmapFrame(layout, 0.0, 0.0, 32768));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TerrainClipmapFrame(layout, double.NaN, 0.0));
        Assert.Throws<ArgumentException>(() => TerrainClipmapFrame.AtCellCenter(layout, 0, 0, 2048).DrawnWorld(1, X));
        Assert.Throws<ArgumentOutOfRangeException>(() => TerrainClipmapFrame.AtCellCenter(layout, 0, 0)
            .PatchFileExtent(0, 32, 0));
    }

    private static TerrainClipmapPatch Hit(TerrainClipmapFrame frame, double x, double y)
    {
        var hit = frame.DrawnLevelAt(x, y);
        Assert.True(hit.HasValue);
        return hit.Value;
    }

    private static void AssertTable(TerrainClipmapFrame frame, CameraTable table)
    {
        Assert.Equal(table.CentersX, PerLevel(level => frame.Center(level, X)));
        Assert.Equal(table.CentersY, PerLevel(level => frame.Center(level, Y)));
        Assert.Equal(table.WorldStartX, PerLevel(level => frame.WindowWorld(level, X).Start));
        Assert.Equal(table.WorldEndX, PerLevel(level => frame.WindowWorld(level, X).End));
        Assert.Equal(table.WorldStartY, PerLevel(level => frame.WindowWorld(level, Y).Start));
        Assert.Equal(table.WorldEndY, PerLevel(level => frame.WindowWorld(level, Y).End));
        Assert.Equal(table.SampleFirstX, PerLevel(level => frame.WindowSamples(level, X).Start));
        Assert.Equal(table.SampleLastX, PerLevel(level => frame.WindowSamples(level, X).Last));
        Assert.Equal(table.SampleFirstY, PerLevel(level => frame.WindowSamples(level, Y).Start));
        Assert.Equal(table.SampleLastY, PerLevel(level => frame.WindowSamples(level, Y).Last));
        Assert.Equal(table.TexelX, PerLevel(level => frame.TexelOrigin(level, X)));
        Assert.Equal(table.TexelY, PerLevel(level => frame.TexelOrigin(level, Y)));
        Assert.Equal(table.PlusX, PerLevelEdge(frame, edges => edges.PlusX));
        Assert.Equal(table.MinusX, PerLevelEdge(frame, edges => edges.MinusX));
        Assert.Equal(table.PlusY, PerLevelEdge(frame, edges => edges.PlusY));
        Assert.Equal(table.MinusY, PerLevelEdge(frame, edges => edges.MinusY));
        Assert.True(frame.WindowsNest);
        for (var level = 0; level < 5; level++)
        {
            // 1,024 texels a side (near miss: 1,025).
            Assert.Equal(1024 << level, frame.WindowSamples(level, X).Length);
            Assert.Equal(1024, frame.WindowTexels(level));
        }
    }

    private static void AssertHoles(TerrainClipmapFrame frame, double[] startX, double[] endX, double[] startY,
        double[] endY)
    {
        Assert.Null(frame.Hole(0));
        for (var level = 1; level < 5; level++)
        {
            var hole = frame.Hole(level)!.Value;
            Assert.Equal(startX[level - 1], hole.StartX);
            Assert.Equal(endX[level - 1], hole.EndX);
            Assert.Equal(startY[level - 1], hole.StartY);
            Assert.Equal(endY[level - 1], hole.EndY);

            // The first column inside the hole (on a row inside it) is skipped; the column west of it is drawn.
            var westColumn = (int)hole.StartX;
            var row = (int)hole.StartY;
            Assert.False(frame.IsPatchDrawn(level, westColumn, row));
            Assert.True(frame.IsPatchDrawn(level, westColumn - 1, row));
        }
    }

    private static void AssertPastFile(TerrainClipmapFrame frame, int[] whollyPast, int[] partly)
    {
        Assert.Equal(whollyPast, PerLevel(level => frame.Census(level).WhollyPast));
        Assert.Equal(partly, PerLevel(level => frame.Census(level).Partly));
        Assert.Equal(GamePatchesPerLevel, PerLevel(level => frame.Census(level).Drawn));
    }

    private static int[] PerLevel(Func<int, int> value)
    {
        return Enumerable.Range(0, 5).Select(value).ToArray();
    }

    private static double[] PerLevelEdge(TerrainClipmapFrame frame, Func<TerrainClipmapEdges, double> side)
    {
        return Enumerable.Range(0, 5).Select(level => side(frame.DrawnEdgesFromCamera(level))).ToArray();
    }

    private static double[] Reaches(TerrainClipmapFrame frame, Func<TerrainClipmapEdges, double> side)
    {
        return Enumerable.Range(0, 5).Select(level => side(frame.ReachPastFileCells(level))).ToArray();
    }

    /// <summary>One camera's literals of design r2 5.5, per level 0 to 4.</summary>
    private sealed class CameraTable
    {
        public required int[] CentersX { get; init; }

        public required int[] CentersY { get; init; }

        public required int[] WorldStartX { get; init; }

        public required int[] WorldEndX { get; init; }

        public required int[] WorldStartY { get; init; }

        public required int[] WorldEndY { get; init; }

        public required int[] SampleFirstX { get; init; }

        public required int[] SampleLastX { get; init; }

        public required int[] SampleFirstY { get; init; }

        public required int[] SampleLastY { get; init; }

        public required int[] TexelX { get; init; }

        public required int[] TexelY { get; init; }

        public required double[] PlusX { get; init; }

        public required double[] MinusX { get; init; }

        public required double[] PlusY { get; init; }

        public required double[] MinusY { get; init; }
    }
}
