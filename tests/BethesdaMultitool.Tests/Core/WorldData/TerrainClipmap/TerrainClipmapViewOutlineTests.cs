using System.Numerics;
using BethesdaMultitool.Core.WorldData.TerrainClipmap;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.TerrainClipmap;

/// <summary>
///     The read parts of the view cut (design r2 5.7 steps 1, 2, 4 and 5; EDGE verify/VERDICT.md rows 1 and 2, A3, A5):
///     the outline's depth and five pushed points, the level-4 clamp and the level-4 circle. The row rasterizer (step
///     3) is not in K1 and is not tested. Synthetic values only. Literals: the EDGE verifier's <c>v4_emulate.txt</c>
///     (the game's emulated outlines, printed to whole units, so compared within 1 unit; the level-4 origin),
///     <c>e2_circle_and_ends.txt</c> (the circle alone), <c>e3_aspect_and_w0.txt</c> (the 16:9 extents) and the hand
///     arithmetic in each test's comment. Heights: Appalachia's minH -700 and maxH 38,209.996 (EDGE <c>v8_btd.txt</c>,
///     design 5.5).
/// </summary>
public sealed class TerrainClipmapViewOutlineTests
{
    private const double MinHeight = -700.0;

    private const double MaxHeight = 38209.996;

    // The center of cell (100, 100): 100.5 x 4,096 (v4_emulate.py's cell_centre; v4_emulate.txt line 45 "cam/r
    // [411648, 411648, ...]").
    private const float EdgeCamera = 411648f;

    // e3_aspect_and_w0.txt line 1: "aspect 16:9 right 1.026400 top 0.577350" (FovY 60).
    private const double Top60 = 0.577350;

    private const double Right60At16By9 = 1.026400;

    // v4_emulate.txt line 45: "polygon pts [(411616, 411648), (711654, 711679), (711654, 111617), (711654, 711679),
    // (711654, 111617)] edges 3 cam/r [411648, 411648, 299488]".
    private static readonly double[] EastFar300000X = [411616, 711654, 711654, 711654, 711654];

    private static readonly double[] EastFar300000Y = [411648, 711679, 111617, 711679, 111617];

    // v4_emulate.txt line 52: "polygon pts [(411616, 411648), (611654, 611679), (611654, 211617), (611654, 611679),
    // (611654, 211617)] edges 3 cam/r [411648, 411648, 199488]".
    private static readonly double[] EastFar200000X = [411616, 611654, 611654, 611654, 611654];

    private static readonly double[] EastFar200000Y = [411648, 611679, 211617, 611679, 211617];

    // v4_emulate.txt line 59: "polygon pts [(411616, 411648), (432020, 430102), (432020, 393194), (417340, 430104),
    // (417340, 393192)] edges 5 cam/r [411648, 411648, 299488]".
    private static readonly double[] EastDownX = [411616, 432020, 432020, 417340, 417340];

    private static readonly double[] EastDownY = [411648, 430102, 393194, 430104, 393192];

    // Rows standing for a rasterized polygon (the rasterizer is K2's): south to north, row r of these 64.
    private static readonly TerrainClipmapRowRange[] PolygonRows = PolygonShapedRows();

    private static readonly TerrainClipmapRowRange[] PolygonRowsClamped = PolygonShapedRowsClamped();

    /// <summary>
    ///     The game's outline looking level east from the center of cell (100, 100), z 5,000, D (1, 0, 0), U (0, 0, 1),
    ///     R (0, 1, 0), right 1.0, top 0.5625, far 300,000 (v4_emulate.txt line 45; the emulator's inputs,
    ///     v4_emulate.py line 149). By hand: S = 0 (two corners up, two down), t = far; the far points (411,648 +
    ///     300,000, 411,648 +/- 300,000) each twice, the mean (651,648, 411,648), each point pushed 32 units from it:
    ///     the camera to 411,616. Three edges; the circle radius 299,488. Near misses: no push (the camera at 411,648,
    ///     the far points at x 711,648); a push toward the mean (the camera at 411,680); the radius far (300,000).
    /// </summary>
    [Fact]
    public void EmulatedOutline_EastLevelFar300000()
    {
        var outline = EastOutline(new Vector3(1f, 0f, 0f), new Vector3(0f, 0f, 1f), 300000.0);

        AssertPoints(EastFar300000X, EastFar300000Y, outline);
        Assert.Equal(0, outline.CornerSignSum);
        Assert.Equal(300000.0, outline.Depth);
        Assert.Equal(3, outline.EdgeCount);
        Assert.Equal(299488.0, outline.CircleRadius);
        Assert.Equal(411648.0, outline.CameraX);
        Assert.Equal(411648.0, outline.CameraY);
    }

    /// <summary>
    ///     The same with far 200,000 (v4_emulate.txt line 52): t = 200,000, three edges, radius 199,488. Near miss: a
    ///     depth that ignores the far value.
    /// </summary>
    [Fact]
    public void EmulatedOutline_EastLevelFar200000()
    {
        var outline = EastOutline(new Vector3(1f, 0f, 0f), new Vector3(0f, 0f, 1f), 200000.0);

        AssertPoints(EastFar200000X, EastFar200000Y, outline);
        Assert.Equal(200000.0, outline.Depth);
        Assert.Equal(3, outline.EdgeCount);
        Assert.Equal(199488.0, outline.CircleRadius);
    }

    /// <summary>
    ///     Looking east 45 degrees down, D (0.7071, 0, -0.7071), U (0.7071, 0, 0.7071), far 300,000 (v4_emulate.txt
    ///     line 59; v4_emulate.py line 153). By hand: every corner's z is negative (-0.7071 x (1 +/- 0.5625)), S = -4,
    ///     so h = minH; the top corners' z -0.7071 x 0.4375 = -0.309356 reach -700 at 5,700 / 0.309356 = 18,425.4, the
    ///     bottom ones' (-1.104844) at 5,159.1; t is the largest, 18,425.4. Five edges (each bottom corner lies left of
    ///     the line from the camera to its top corner, so all five are on the hull). Near misses: the smallest corner
    ///     depth (5,159.1: the far points at about x 417,000 and 412,000); maxH (a negative depth: no polygon); t =
    ///     far.
    /// </summary>
    [Fact]
    public void EmulatedOutline_East45DegreesDown()
    {
        var outline = EastOutline(new Vector3(0.7071f, 0f, -0.7071f), new Vector3(0.7071f, 0f, 0.7071f), 300000.0);

        AssertPoints(EastDownX, EastDownY, outline);
        Assert.Equal(-4, outline.CornerSignSum);
        Assert.Equal(18425.4, outline.Depth, 0.5);
        Assert.Equal(5, outline.EdgeCount);
        Assert.Equal(299488.0, outline.CircleRadius);
    }

    /// <summary>
    ///     BMT's roll-free camera at the center of cell (0, 0), z 5,000, looking east level with FovY 60 at 16:9 (top
    ///     0.577350, right 1.026400, e3 line 1), far 300,000: the top corners' z is +0.577350, the bottom ones'
    ///     -0.577350, so S = 0 and t = far (design 5.7 step 1). Three edges. Near miss: t taken at a height plane
    ///     whenever any corner points down.
    /// </summary>
    [Fact]
    public void Depth_Pitch0_IsTheFarValue()
    {
        var outline = BmtCamera(0.0, 5000f);

        Assert.True(outline.HasPolygon);
        Assert.Equal(0, outline.CornerSignSum);
        Assert.Equal(300000.0, outline.Depth);
        Assert.Equal(3, outline.EdgeCount);
    }

    /// <summary>
    ///     Pitch -50 degrees, FovY 60, z 5,000: the top corners' z is sin(-50) + tan 30 cos 50 = -0.766044 + 0.371115 =
    ///     -0.394930 and the bottom ones' -1.137159, so S = -4 and h = minH; t = the larger corner depth, 5,700 /
    ///     0.394930 = 14,432.9 (by hand), and the top corner rays end at z -700 there. Five edges (the four corners
    ///     differ in x). Near misses: maxH (t = -33,209.996 / 0.394930, negative: no polygon); the smaller depth (5,700
    ///     / 1.137159 = 5,012.5); t = far.
    /// </summary>
    [Fact]
    public void Depth_PitchMinus50_IsWhereTheCornersReachMinH()
    {
        var pitch = -50.0 * Math.PI / 180.0;
        var outline = BmtCamera(-50.0, 5000f);
        var topCornerZ = Math.Sin(pitch) + (Top60 * Math.Cos(pitch));

        Assert.True(outline.HasPolygon);
        Assert.Equal(-4, outline.CornerSignSum);
        Assert.Equal(14432.9, outline.Depth, 0.5);
        Assert.Equal(MinHeight, 5000.0 + (outline.Depth * topCornerZ), 0.5);
        Assert.Equal(5, outline.EdgeCount);
    }

    /// <summary>
    ///     A camera at z -1,000, below minH, looking 50 degrees down: every corner depth to -700 is 300 / (a negative
    ///     z), negative, so t &lt;= 0 and there is no polygon (A5): no points, no edges, every row full. Near misses: a
    ///     polygon (t taken as its absolute value, or t = far).
    /// </summary>
    [Fact]
    public void Depth_CameraBelowMinHLookingDown_HasNoPolygon()
    {
        var outline = BmtCamera(-50.0, -1000f);

        Assert.False(outline.HasPolygon);
        Assert.Equal(-4, outline.CornerSignSum);
        Assert.True(outline.Depth <= 0);
        Assert.Empty(outline.Points);
        Assert.Equal(0, outline.EdgeCount);
    }

    /// <summary>
    ///     Looking 50 degrees up from z 5,000: S = 4 and h = maxH; t = (38,209.996 - 5,000) / 0.394930 = 84,090.7 (by
    ///     hand, the bottom corners); from z 40,000, above maxH, the depth is negative: no polygon (design 5.7: "camera
    ///     above 38,210 looking up"). Near miss: minH for S = 4 (a negative depth from z 5,000).
    /// </summary>
    [Fact]
    public void Depth_LookingUp_IsWhereTheCornersReachMaxH()
    {
        var up = BmtCamera(50.0, 5000f);
        var above = BmtCamera(50.0, 40000f);

        Assert.True(up.HasPolygon);
        Assert.Equal(4, up.CornerSignSum);
        Assert.Equal(84090.7, up.Depth, 0.5);
        Assert.False(above.HasPolygon);
        Assert.Equal(4, above.CornerSignSum);
    }

    /// <summary>
    ///     The level-4 clamp with no polygon (EDGE row 2, both paths): every row full, then rows 0 to 62 keep columns 0
    ///     to 62 and row 63 is empty; with the frame's ring hole that is 2,945 patches at the center of cell (0, 0)
    ///     (v4_emulate.txt line 6: "rows 0..62 drawn=2945 ... row63=(2147483647, -2147483648) col_max=62"). Near
    ///     misses: the clamp of levels 0 to 3 ([0, 63], 3,072); row 63 kept (63 x 64 - 1,024 = 3,008 with column 63
    ///     dropped).
    /// </summary>
    [Fact]
    public void ClampLevel4_NoPolygon_EmptiesColumn63AndRow63()
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), 0, 0);
        var rows = TerrainClipmapViewOutline.FullRows();

        TerrainClipmapViewOutline.ClampLevel4(rows);

        for (var r = 0; r < 63; r++)
        {
            Assert.Equal(new TerrainClipmapRowRange(0, 62), rows[r]);
        }

        Assert.True(rows[63].IsEmpty);
        Assert.Equal(TerrainClipmapRowRange.Empty, rows[63]);
        Assert.Equal(2945, CountLevel4(frame, rows));
    }

    /// <summary>
    ///     The level-4 clamp on rows a polygon left (rows standing for a rasterized outline, since the rasterizer is
    ///     K2's): a row ending at 63 ends at 62, a row starting below 0 starts at 0, a row inside [0, 62] is unchanged,
    ///     an empty row stays empty, a row of column 63 alone becomes empty, and row 63 is empty whatever it held. Near
    ///     miss: the clamp applied only when there is no polygon (every row unchanged here).
    /// </summary>
    [Fact]
    public void ClampLevel4_WithAPolygon_EmptiesColumn63AndRow63()
    {
        var rows = PolygonRows.ToArray();

        TerrainClipmapViewOutline.ClampLevel4(rows);

        Assert.Equal(PolygonRowsClamped, rows);
    }

    /// <summary>
    ///     Level 4's x0 and y0 of design 5.7 (v4_emulate.txt line 6: "L4 ... x0,y0=(-7936,-7808)"; at cell (-30, 20)
    ///     d1 line 27's sample rect x 832, y 9,152 less 12,864: -12,032 and -3,712).
    /// </summary>
    [Fact]
    public void WindowOrigin_IsTheWindowsFirstSampleFromWorldZero()
    {
        var layout = TerrainClipmapLayoutTests.Appalachia();
        var zero = TerrainClipmapFrame.AtCellCenter(layout, 0, 0);
        var west = TerrainClipmapFrame.AtCellCenter(layout, -30, 20);

        Assert.Equal(-7936, TerrainClipmapViewOutline.WindowOrigin(zero, 4, TerrainClipmapAxis.X));
        Assert.Equal(-7808, TerrainClipmapViewOutline.WindowOrigin(zero, 4, TerrainClipmapAxis.Y));
        Assert.Equal(-448, TerrainClipmapViewOutline.WindowOrigin(zero, 0, TerrainClipmapAxis.X));
        Assert.Equal(-12032, TerrainClipmapViewOutline.WindowOrigin(west, 4, TerrainClipmapAxis.X));
        Assert.Equal(-3712, TerrainClipmapViewOutline.WindowOrigin(west, 4, TerrainClipmapAxis.Y));
    }

    /// <summary>
    ///     The level-4 circle alone, every row otherwise full and clamped, the ring hole subtracted
    ///     (e2_circle_and_ends.txt lines 2 to 4: "(0,0) ... far 200000 circle keeps 739", "far 300000 circle keeps
    ///     2611", "far 400000 circle keeps 2945"; lines 9 to 11: "(-30,20) ... 740", "2418", "2940"; s2 lines 8 and 9
    ///     agree for cell (0, 0)). Near misses (counted by slice S3's mirror, <c>k1/s3_check.txt</c>): the row's NEAR
    ///     edge instead of its far edge keeps 835 / 2,665 / 2,945 and 835 / 2,491 / 2,944; the radius far instead of
    ///     far - 512 keeps 754 / 2,616 / 2,945 and 755 / 2,426 / 2,941 (each camera has at least two far values that
    ///     tell them apart).
    /// </summary>
    [Theory]
    [InlineData(0, 0, 200000.0, 739)]
    [InlineData(0, 0, 300000.0, 2611)]
    [InlineData(0, 0, 400000.0, 2945)]
    [InlineData(-30, 20, 200000.0, 740)]
    [InlineData(-30, 20, 300000.0, 2418)]
    [InlineData(-30, 20, 400000.0, 2940)]
    public void ApplyLevel4Circle_Alone_KeepsTheSquaresInsideFarLess512(int cellX, int cellY, double far,
        int expected)
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), cellX, cellY);
        var rows = TerrainClipmapViewOutline.FullRows();
        var x0 = TerrainClipmapViewOutline.WindowOrigin(frame, 4, TerrainClipmapAxis.X);
        var y0 = TerrainClipmapViewOutline.WindowOrigin(frame, 4, TerrainClipmapAxis.Y);

        TerrainClipmapViewOutline.ClampLevel4(rows);
        TerrainClipmapViewOutline.ApplyLevel4Circle(rows, x0, y0, frame.CameraX, frame.CameraY, far);

        Assert.Equal(expected, CountLevel4(frame, rows));
    }

    /// <summary>
    ///     The circle never widens a row and leaves an empty row empty: row 63 stays empty after the clamp and the
    ///     circle at the widest far value. By hand at cell (0, 0) with far 200,000: rho = 199,488 / 8,192 = 24.35
    ///     patches and the camera's patch row cy = 2,048 / 8,192 + 7,808 / 256 - 0.5 = 30.25, so row 0's far edge dy =
    ///     30.75 &gt; rho: row 0 is empty (near miss: no circle, row 0 kept as [0, 62]).
    /// </summary>
    [Fact]
    public void ApplyLevel4Circle_NeverWidensARow()
    {
        var frame = TerrainClipmapFrame.AtCellCenter(TerrainClipmapLayoutTests.Appalachia(), 0, 0);
        var rows = TerrainClipmapViewOutline.FullRows();
        TerrainClipmapViewOutline.ClampLevel4(rows);
        var before = rows.ToArray();
        var x0 = TerrainClipmapViewOutline.WindowOrigin(frame, 4, TerrainClipmapAxis.X);
        var y0 = TerrainClipmapViewOutline.WindowOrigin(frame, 4, TerrainClipmapAxis.Y);

        TerrainClipmapViewOutline.ApplyLevel4Circle(rows, x0, y0, frame.CameraX, frame.CameraY, 200000.0);

        Assert.True(rows[0].IsEmpty);
        Assert.True(rows[63].IsEmpty);
        for (var r = 0; r < 64; r++)
        {
            Assert.True(rows[r].IsEmpty || (rows[r].First >= before[r].First && rows[r].Last <= before[r].Last));
        }
    }

    /// <summary>
    ///     Refusals: a row span that is not level 4's 64 rows, a far value that is not positive or not finite, a
    ///     non-finite camera vector (near miss: a circle of negative radius that keeps every row).
    /// </summary>
    [Fact]
    public void Arguments_OutOfRange_AreRefused()
    {
        var rows = TerrainClipmapViewOutline.FullRows();
        var shortRows = TerrainClipmapViewOutline.FullRows(63);

        Assert.Throws<ArgumentException>(() => TerrainClipmapViewOutline.ClampLevel4(shortRows));
        Assert.Throws<ArgumentException>(() =>
            TerrainClipmapViewOutline.ApplyLevel4Circle(shortRows, 0, 0, 0.0, 0.0, 300000.0));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TerrainClipmapViewOutline.ApplyLevel4Circle(rows, 0, 0, 0.0, 0.0, 0.0));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TerrainClipmapViewOutline.ApplyLevel4Circle(rows, 0, 0, 0.0, 0.0, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => TerrainClipmapViewOutline.Build(
            new Vector3(float.NaN, 0f, 0f), Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY, 1.0, 0.5625, 300000.0,
            MinHeight, MaxHeight));
        Assert.Throws<ArgumentOutOfRangeException>(() => TerrainClipmapViewOutline.FullRows(0));
    }

    private static TerrainClipmapViewOutline EastOutline(Vector3 forward, Vector3 up, double far)
    {
        // v4_emulate.py line 149: cam (cell_centre(100), cell_centre(100), 5000), R (0, 1, 0), right 1.0, top 0.5625.
        return TerrainClipmapViewOutline.Build(new Vector3(EdgeCamera, EdgeCamera, 5000f), forward, up,
            new Vector3(0f, 1f, 0f), 1.0, 0.5625, far, MinHeight, MaxHeight);
    }

    private static TerrainClipmapViewOutline BmtCamera(double pitchDegrees, float z)
    {
        // BMT's CameraState for a camera facing east (+x) with pitch p: Forward (cos p, 0, sin p), Right (0, -1, 0),
        // Up = Right x Forward = (-sin p, 0, cos p); the center of cell (0, 0).
        var pitch = pitchDegrees * Math.PI / 180.0;
        var forward = new Vector3((float)Math.Cos(pitch), 0f, (float)Math.Sin(pitch));
        var up = new Vector3((float)-Math.Sin(pitch), 0f, (float)Math.Cos(pitch));
        return TerrainClipmapViewOutline.Build(new Vector3(2048f, 2048f, z), forward, up, new Vector3(0f, -1f, 0f),
            Right60At16By9, Top60, 300000.0, MinHeight, MaxHeight);
    }

    private static void AssertPoints(double[] expectedX, double[] expectedY, TerrainClipmapViewOutline outline)
    {
        Assert.True(outline.HasPolygon);
        Assert.Equal(expectedX.Length, outline.Points.Count);
        for (var i = 0; i < expectedX.Length; i++)
        {
            Assert.Equal(expectedX[i], outline.Points[i].X, 1.0);
            Assert.Equal(expectedY[i], outline.Points[i].Y, 1.0);
        }
    }

    private static int CountLevel4(TerrainClipmapFrame frame, TerrainClipmapRowRange[] rows)
    {
        // Columns and rows are 0-based here; the frame's patch indices are signed (index = column - 32).
        var count = 0;
        for (var r = 0; r < rows.Length; r++)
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

    private static TerrainClipmapRowRange[] PolygonShapedRows()
    {
        var rows = new TerrainClipmapRowRange[64];
        for (var r = 0; r < 64; r++)
        {
            rows[r] = (r % 5) switch
            {
                0 => new TerrainClipmapRowRange(10, 63),
                1 => new TerrainClipmapRowRange(-2, 40),
                2 => new TerrainClipmapRowRange(3, 40),
                3 => TerrainClipmapRowRange.Empty,
                _ => new TerrainClipmapRowRange(63, 63)
            };
        }

        rows[63] = new TerrainClipmapRowRange(5, 20);
        return rows;
    }

    private static TerrainClipmapRowRange[] PolygonShapedRowsClamped()
    {
        // By hand: (10, 63) -> (10, 62); (-2, 40) -> (0, 40); (3, 40) unchanged; empty stays empty; (63, 63) -> empty;
        // row 63 (5, 20) -> empty.
        var rows = new TerrainClipmapRowRange[64];
        for (var r = 0; r < 64; r++)
        {
            rows[r] = (r % 5) switch
            {
                0 => new TerrainClipmapRowRange(10, 62),
                1 => new TerrainClipmapRowRange(0, 40),
                2 => new TerrainClipmapRowRange(3, 40),
                _ => TerrainClipmapRowRange.Empty
            };
        }

        rows[63] = TerrainClipmapRowRange.Empty;
        return rows;
    }
}
