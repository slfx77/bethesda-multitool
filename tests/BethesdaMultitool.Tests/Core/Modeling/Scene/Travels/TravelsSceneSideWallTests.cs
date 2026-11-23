using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;

/// <summary>
///     The flattened side wall (<see cref="TravelsSceneSideWall" />) on synthetic sheets, SW-1 to SW-13 of the wall tile
///     design (TestOutput/mobile-20261111/TRAVELS-3D/walltex/design/DESIGN.md revision 2, sections 5.1 to 5.3).
/// </summary>
/// <remarks>
///     <para>
///         <b>Sheet S</b> (design 5.1), 40 x 48, transparent except columns 16 to 31: column x is opaque from
///         ceil(24 - 0.75 d) to min(47, floor(24 + d)), d = x + 0.5 - 8, written here as ceil((237 - 6 x) / 8) and
///         min(47, x + 16); pixel (x, y) is (8 x, 5 y, 7, 255), so a texel's red names its column and its green its row.
///         The point V = (8, 24) is given; the near end is column 31 (rows 7 to 47), dNear 24. Every expected value of S
///         is worked by hand in design 5.1 (the table of a and b per column) and checked again in the package's
///         PACKAGE.md section 4.
///     </para>
///     <para>
///         <b>The synthetic side wall</b> (design 5.2) on Stormhold's plain <c>newwallsnok.png</c>
///         (<see cref="TravelsSceneTestPictures" />), columns 72 to 143: column x opaque from max(0, ceil(36 - 0.47 e))
///         to min(175, floor(36 + 1.8 e)), e = x + 0.5 - 61, written with integers as ceil((7200 - 47 k) / 200) and
///         floor((360 + 9 k) / 10), k = 2 x - 121 (k is odd, so neither quotient is ever a whole number); the edges meet
///         at column center 61 (x = 60.5), row 36. Mortar (40, 30, 30) where the slope s = (y + 0.5 - 42) /
///         (x + 0.5 - 58) lies within 0.02 of -0.4 + 0.45 c, c = 0 to 4: courses level as seen from V = (58, 42), a grid
///         node of the search (14 columns beyond the far edge, row 42). A joint (40, 30, 30) where
///         frac(ln(86.5 / (x + 0.5 - 58)) / 0.5 + 0.5 [c odd]) &lt; 0.06, the course c being floor((s + 0.4) / 0.45)
///         (this file's reading of the design's "in course c"): one brick period every 0.5 log units, the odd courses
///         shifted half a period. Brick (160 + x % 7, 120, 110) elsewhere. The plain sheet's x 71 (rows 40 to 60) stays.
///         Neither the point the search finds on it nor its period is pinned: both are expected by construction only
///         (V, and about 43 samples), not computed, so the tests assert what must hold whatever they are (the search's
///         best scores at least V's; the tile's period is <see cref="TravelsSceneSideWall.PeriodLag" /> of the rows at
///         the tile's own point) and write the values to the test output. The per-row rule is pinned by SW-6 and SW-6b.
///     </para>
/// </remarks>
public sealed class TravelsSceneSideWallTests
{
    private const string SideName = "side.png";
    private const string StormholdSheet = "newwallsnok.png";
    private const int SideFirst = 72;
    private const int SideLast = 143;
    private const int NotchColumn = 100;
    private const int HoleColumn = 130;

    // SW-6b and SW-6c (design 5.3), A(1) first.
    private static readonly double[] Shoulder = [1.0, 0.5, 0.6, 0.4, -0.1, -0.2, 0.1, 0.3, 0.2, -0.1];
    private static readonly double[] NegativeMaximum = [1.0, -0.3, -0.1, -0.2, 0.1, 0.3, 0.2];
    private static readonly double[] NoNegative = [1.0, 0.5, 0.2, 0.1, 0.05];
    private static readonly double[] FirstAgainstLobe = [1.0, -0.1, 0.05, 0.04, 0.2, 0.1, -0.1];

    // SW-7 and SW-7b: one-row gray tiles.
    private static readonly byte[] ThreeGrays = [100, 100, 100, 255, 50, 50, 50, 255, 25, 25, 25, 255];

    private static readonly byte[] FiveGrays =
        [128, 128, 128, 255, 64, 64, 64, 255, 16, 16, 16, 255, 16, 16, 16, 255, 8, 8, 8, 255];

    private static readonly int[] FiveGraysEvened = [147, 144, 75, 145, 147];

    private enum Side
    {
        Bricks,
        Uniform,
        Notch,
        HoleGreen,
        HoleBlack,
        Mirrored
    }

    /// <summary>The side columns are the game's pieces 4 to 7: Stormhold 72 to 143, Dawnstar 90 to 161.</summary>
    [Fact]
    public void Columns_AreTheGamesSidePieces()
    {
        Assert.Equal((72, 143), TravelsSceneSideWall.Columns(TravelsViewGame.Stormhold));
        Assert.Equal((90, 161), TravelsSceneSideWall.Columns(TravelsViewGame.Dawnstar));
    }

    /// <summary>
    ///     SW-1 (S, V given, cut 20 to 31, dEnd 12): the tile is 16 x 40; its columns at ox 0, 4, 8 and 15 are 31, 27,
    ///     24 and 20 (the red of row 0); texels (0, 0) = (248, 40, 7), (0, 39) = (248, 235, 7), (8, 20) =
    ///     (192, 135, 7) and (15, 0) = (160, 75, 7); no clamp, no fill. Catches the far end at u = 0 (ox 0 would read
    ///     column 20, red 160), the game's even spacing (ox 4 and 8 would read 28 and 25) and the camera's 1 / d
    ///     spacing (26 and 23).
    /// </summary>
    [Fact]
    public void Flatten_PutsTheNearEndFirst_InLogSpacing()
    {
        var runs = TravelsSceneSideWall.Runs(SheetS(null), 16, 31);
        var point = new TravelsSceneSideWallPoint(8, 24);
        Assert.Equal((31, 32, 16, 1), (runs.NearColumn, runs.NearEdge, runs.FarEdge, runs.Direction));
        var (s0, s1) = Covered(runs, point, 20, 31);

        var flat = TravelsSceneSideWall.Flatten(runs, point, 24, 12.0, s0, s1, 16, 40);

        Assert.Equal(4 * 16 * 40, flat.Rgba.Length);
        Assert.Equal(0, flat.Clamps);
        Assert.Equal(0, flat.Fills);
        AssertTexel(flat.Rgba, 16, 0, 0, 248, 40, 7);
        Assert.Equal(216, (int)Texel(flat.Rgba, 16, 4, 0).R);
        Assert.Equal(192, (int)Texel(flat.Rgba, 16, 8, 0).R);
        AssertTexel(flat.Rgba, 16, 0, 39, 248, 235, 7);
        AssertTexel(flat.Rgba, 16, 8, 20, 192, 135, 7);
        AssertTexel(flat.Rgba, 16, 15, 0, 160, 75, 7);
    }

    /// <summary>
    ///     SW-2: over the cut 20 to 31 of S the slopes are -20 / 29 (column 22's top) and 48 / 47 (column 31's bottom)
    ///     within 1e-12; H 40 and W 16 at PeriodLog ln 2. The whole wall's range (16 to 31) starts at -2 / 3 (column 18):
    ///     a cut that took the whole wall's range fails.
    /// </summary>
    [Fact]
    public void CoveredSlopes_TakeTheCutsColumnsOnly()
    {
        var runs = TravelsSceneSideWall.Runs(SheetS(null), 16, 31);
        var point = new TravelsSceneSideWallPoint(8, 24);

        var (s0, s1) = Covered(runs, point, 20, 31);
        var (wholeLow, wholeHigh) = Covered(runs, point, 16, 31);
        var size = TravelsSceneSideWall.TileSize(24, s0, s1, Math.Log(2));

        Assert.Equal(-20.0 / 29, s0, 1e-12);
        Assert.Equal(48.0 / 47, s1, 1e-12);
        Assert.True(size == (16, 40), $"The tile would be {size}.");
        Assert.Equal(-2.0 / 3, wholeLow, 1e-12);
        Assert.Equal(48.0 / 47, wholeHigh, 1e-12);
        Assert.True(Math.Abs(wholeLow - s0) > 0.02, "the cut's range is not the whole wall's");
    }

    /// <summary>
    ///     SW-4: the runs over the game's side columns 72 to 143 start at column 72 with its synthetic rows 31 to 56,
    ///     and the edges over its 66 free columns (72 to 137) meet within half a column and half a row of (60.5, 36.5).
    ///     Worked by hand (twice, by the author and the package review): the bottom's lift floor(v) + 1 - v repeats
    ///     0.3, 0.5, 0.7, 0.9, 0.1 every five columns (mean 0.497 over the 66), the top's lift ceil(u) - u is
    ///     frac(0.405 + 0.47 n) (mean 0.498, slope -0.00077 a column), so the lines meet at about (60.51, 36.53), half a
    ///     row inside each bound; (61, 36) in the design is the same point in column-center coordinates. The control:
    ///     the same fit over 71 to 143 takes x 71's rows 40 to 60 (residuals +8.41 and +5.59, leverage 0.072 at x 60.5)
    ///     and moves the point to about (60.60, 37.09), 0.56, against the 0.2 asserted. Catches the side extent taken
    ///     from the art (71 to 143).
    /// </summary>
    [Fact]
    public void EdgePoint_UsesTheGamesFirstSideColumn()
    {
        var sheet = SidePictures(Side.Bricks)[StormholdSheet];

        var runs = TravelsSceneSideWall.Runs(sheet, SideFirst, SideLast);
        var edges = TravelsSceneSideWall.EdgePoint(runs);
        var wide = TravelsSceneSideWall.Runs(sheet, 71, SideLast);
        var wider = TravelsSceneSideWall.EdgePoint(wide);

        Assert.Equal((31, 56), (runs.Top(SideFirst), runs.Bottom(SideFirst)));
        Assert.Equal(143, runs.NearColumn);
        Assert.Equal(0, runs.FilledEntries);
        Assert.Equal(66, edges.FreeColumns);
        Assert.InRange(edges.X, 60.0, 61.0);
        Assert.InRange(edges.Y, 36.0, 37.0);
        Assert.Equal((40, 60), (wide.Top(71), wide.Bottom(71)));
        Assert.Equal(67, wider.FreeColumns);
        var moved = Math.Max(Math.Abs(wider.X - edges.X), Math.Abs(wider.Y - edges.Y));
        Assert.True(moved > 0.2, $"x 71 moved the edge point by {moved} only.");
    }

    /// <summary>
    ///     SW-5: after 1,770 grid points (30 steps x 59 rows of a 176-row sheet) and 35 around the best, the search's
    ///     best scores at least V's (V = (58, 42) is a grid node and the best only rises), its score is the score of its
    ///     point, and V scores higher than the edges' point (about 2.5 columns and 5.5 rows away). The point itself is
    ///     written to the output, not pinned (expected V, not computed). Why V beats the edges' point (hand walk):
    ///     from V, the lines within 0.02 - 0.5 / d of a mortar slope (about 10 of the 96) cross mortar in every column
    ///     with d over 25, 61 of the 72, so their means dip by about 0.6 of a brick's brightness; from the edges'
    ///     point a line meets a mortar line through V only where (s - m) d' = 5.5 + 2.5 m, which keeps it inside the
    ///     band of half-width 0.02 d for about 10 columns, so its dips are about a sixth as deep and the variance a few
    ///     times smaller. Catches the edges' point returned (the first trial's rule).
    /// </summary>
    [Fact]
    public void FindPoint_ReturnsTheBricksPoint_NotTheEdgesPoint()
    {
        var runs = TravelsSceneSideWall.Runs(SidePictures(Side.Bricks)[StormholdSheet], SideFirst, SideLast);

        var search = TravelsSceneSideWall.FindPoint(runs);
        var edges = TravelsSceneSideWall.EdgePoint(runs);
        var edgeScore = Value(TravelsSceneSideWall.Score(runs, edges.X, edges.Y), "the edges' point's score");
        var bricksScore = Value(TravelsSceneSideWall.Score(runs, 58, 42), "V's score");
        var ownScore = Value(TravelsSceneSideWall.Score(runs, search.Point.X, search.Point.Y), "the point's score");
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"synthetic side wall: point = {search.Point.X} {search.Point.Y}, score {search.Score}, V {bricksScore}, " +
            $"edges' point {edgeScore}");

        Assert.Equal(1770, search.Tried);
        Assert.Equal(35, search.Refined);
        Assert.Equal(5, search.Leaders.Length);
        Assert.Equal(search.Score, search.Leaders[0].Score);
        Assert.Equal(BitConverter.DoubleToInt64Bits(search.Score), BitConverter.DoubleToInt64Bits(ownScore));
        Assert.True(search.Score >= bricksScore, $"The best scores {search.Score}, V {bricksScore}.");
        Assert.True(bricksScore > edgeScore, $"V scores {bricksScore}, the edges' point {edgeScore}.");
    }

    /// <summary>
    ///     SW-5, ties: on a side wall of one color every point that has a slope range scores the same, bit for bit
    ///     (every column's normalized brightness is one value, so every line sums the same terms in the same order).
    ///     The search then returns the first grid point in its order that has a range, found here by walking the grid
    ///     with <see cref="TravelsSceneSideWall.CoveredSlopes" />. Catches a search that replaces the best on an equal
    ///     score (it returns the last).
    /// </summary>
    [Fact]
    public void FindPoint_KeepsTheFirstOfEqualScores()
    {
        var runs = TravelsSceneSideWall.Runs(SidePictures(Side.Uniform)[StormholdSheet], SideFirst, SideLast);
        TravelsSceneSideWallPoint? first = null;
        TravelsSceneSideWallPoint? second = null;
        for (var step = 2; step <= 60; step += 2)
        {
            for (var row = 0; row < 176; row += 3)
            {
                var node = new TravelsSceneSideWallPoint(SideFirst - step, row);
                if (TravelsSceneSideWall.CoveredSlopes(runs, node, SideFirst, SideLast) is null)
                {
                    continue;
                }

                if (first is null)
                {
                    first = node;
                }
                else
                {
                    second ??= node;
                }
            }
        }

        Assert.True(first.HasValue && second.HasValue, "Fewer than two grid points have a slope range.");
        var expected = first.GetValueOrDefault();
        var other = second.GetValueOrDefault();
        var firstScore = Value(TravelsSceneSideWall.Score(runs, expected.X, expected.Y), "the first score");
        var secondScore = Value(TravelsSceneSideWall.Score(runs, other.X, other.Y), "the second score");
        Assert.Equal(BitConverter.DoubleToInt64Bits(firstScore), BitConverter.DoubleToInt64Bits(secondScore));

        var search = TravelsSceneSideWall.FindPoint(runs);

        Assert.Equal(expected, search.Point);
    }

    /// <summary>
    ///     SW-6: two rows of 24 samples, row 0 dipping to 0.2 where j % 6 is 0 and row 1 where j % 6 is 3: A(1) to A(5)
    ///     are negative, A(3) = -0.1067 / 6 and A(6) = 3.2 / 36 (worked in PACKAGE.md section 4), A(7) negative, so the
    ///     period is 6. The rows' mean profile (0.6 where j % 3 is 0) gives 3, half the period: a rule run on the mean
    ///     profile fails.
    /// </summary>
    [Fact]
    public void RowLags_FindThePeriodPerRow_NotOnTheMeanProfile()
    {
        var rows = new double[2][];
        rows[0] = Dips(24, 6, 0);
        rows[1] = Dips(24, 6, 3);
        var mean = new double[24];
        for (var j = 0; j < 24; j++)
        {
            mean[j] = (rows[0][j] + rows[1][j]) / 2;
        }

        var lags = TravelsSceneSideWall.RowLags(rows);
        var profile = TravelsSceneSideWall.RowLags([mean]);

        Assert.Equal(13, lags.Length);
        for (var lag = 1; lag <= 5; lag++)
        {
            Assert.True(lags[lag - 1] < 0, $"A({lag}) is {lags[lag - 1]}.");
        }

        Assert.Equal(-0.1066667 / 6, lags[2], 1e-7);
        Assert.Equal(3.2 / 36, lags[5], 1e-12);
        Assert.True(lags[6] < 0, $"A(7) is {lags[6]}.");
        Assert.Equal(6, TravelsSceneSideWall.PeriodLag(lags.AsSpan()));
        Assert.Equal(3, TravelsSceneSideWall.PeriodLag(profile.AsSpan()));
    }

    /// <summary>
    ///     SW-6b: the shoulder (a local maximum at 3 before A goes negative at 5) gives 8, where the rule of revision 1
    ///     gives 3; negative local maxima (3 after the first negative at 2) are skipped, 6 is returned, where a rule
    ///     without A &gt; 0 gives 3; a list with no negative value is refused (null). SW-6c: on 1.0, -0.1, 0.05, 0.04,
    ///     0.2, 0.1, -0.1 the first rule (R-first, the one the run of walltex/sr-003 settled) gives 3 where the lobe's
    ///     maximum (R-lobe) gives 5.
    /// </summary>
    [Fact]
    public void PeriodLag_SkipsTheShoulderAndNegativeMaxima()
    {
        Assert.Equal(8, TravelsSceneSideWall.PeriodLag(Shoulder));
        Assert.Equal(6, TravelsSceneSideWall.PeriodLag(NegativeMaximum));
        Assert.Null(TravelsSceneSideWall.PeriodLag(NoNegative));
        Assert.Equal(3, TravelsSceneSideWall.PeriodLag(FirstAgainstLobe));
    }

    /// <summary>
    ///     SW-7: a 3 x 1 gray tile of brightness 100, 50 and 25 is an exact trend (ln M linear, a = ln 100,
    ///     b = -ln 2); toward T = 100 the gains are 1, 2 and 4, C = 3, n = 85, the middle level 28 of 84 exactly; every
    ///     texel becomes (100, 100, 100, 255). Catches no evening (50 and 25 would stay).
    /// </summary>
    [Fact]
    public void EvenOut_RemovesAnExactTrend()
    {
        var evening = TravelsSceneSideWall.EvenOut(ThreeGrays, 3, 1, 100);

        Assert.Equal(3, evening.Colors);
        Assert.Equal(85, evening.Levels);
        Assert.False(evening.UniformScale);
        Assert.Equal(Math.Log(100), evening.FitA, 1e-9);
        Assert.Equal(-Math.Log(2), evening.FitB, 1e-9);
        for (var ox = 0; ox < 3; ox++)
        {
            AssertTexel(evening.Rgba, 3, ox, 0, 100, 100, 100);
        }
    }

    /// <summary>
    ///     SW-7b: a 5 x 1 gray tile 128, 64, 16, 16, 8 halves every column with a joint at ox 2 (half its trend's 32).
    ///     The fit's slope is exactly -ln 2 (the joint lies on the middle column) and a = ln 128 - ln 2 / 5, so the
    ///     gains are 2^(ox + 0.2); C = 4, n = 64, quantized to levels 0, 4, 13, 29 and 63 of 63 (positions 0, 4.2, 12.6,
    ///     29.4, 63); the grays become 147, 144, 75, 145 and 147 (worked in PACKAGE.md section 4), the joint 0.52 of
    ///     its neighbors' mean, its own ratio 0.5 within a quantization step. Catches the per-column gain of revision 1
    ///     (every column near 128, ratio 1).
    /// </summary>
    [Fact]
    public void EvenOut_KeepsAJointDarkerByItsOwnRatio()
    {
        var evening = TravelsSceneSideWall.EvenOut(FiveGrays, 5, 1, 128);

        Assert.Equal(4, evening.Colors);
        Assert.Equal(64, evening.Levels);
        Assert.Equal(-Math.Log(2), evening.FitB, 1e-9);
        Assert.Equal(Math.Log(128) - Math.Log(2) / 5, evening.FitA, 1e-9);
        for (var ox = 0; ox < 5; ox++)
        {
            var gray = FiveGraysEvened[ox];
            AssertTexel(evening.Rgba, 5, ox, 0, gray, gray, gray);
        }

        var ratio = evening.Rgba[8] / ((evening.Rgba[4] + evening.Rgba[12]) / 2.0);
        Assert.True(Math.Abs(ratio - 0.5) < 0.05, $"The joint is {ratio} of its neighbors.");
    }

    /// <summary>
    ///     SW-8: a 16 x 128 tile whose rows 0 to 63 hold the same 64 colors in every column and whose rows 64 to 127 hold
    ///     one gray per column, 250 - 12 ox (a falling trend): C = 80, n = 3, so the columns take at most 3 gain levels
    ///     and the tile at most 240 colors. Catches unquantized gains (16 levels; the 64 shared colors scaled 16 ways).
    /// </summary>
    [Fact]
    public void EvenOut_StaysWithin256Colors()
    {
        const int width = 16;
        const int height = 128;
        var rgba = new byte[4 * width * height];
        for (var oy = 0; oy < height; oy++)
        {
            for (var ox = 0; ox < width; ox++)
            {
                var at = 4 * (oy * width + ox);
                if (oy < 64)
                {
                    rgba[at] = (byte)(40 + 2 * oy);
                    rgba[at + 1] = (byte)(60 + 3 * oy);
                    rgba[at + 2] = (byte)(30 + oy);
                }
                else
                {
                    rgba[at] = (byte)(250 - 12 * ox);
                    rgba[at + 1] = (byte)(250 - 12 * ox);
                    rgba[at + 2] = (byte)(250 - 12 * ox);
                }

                rgba[at + 3] = 255;
            }
        }

        var evening = TravelsSceneSideWall.EvenOut(rgba, width, height, 128);

        Assert.Equal(80, evening.Colors);
        Assert.Equal(3, evening.Levels);
        Assert.False(evening.UniformScale);
        Assert.InRange(evening.Gains.Distinct().Count(), 2, 3);
        Assert.InRange(DistinctColors(evening.Rgba), 1, 240);
    }

    /// <summary>
    ///     One level (design 1.9): a 2 x 65 tile of 130 distinct colors has n = floor(256 / 130) = 1, so both columns
    ///     take the mean of the two gains, T / M0 and T / M1 (two points fit the line exactly), with M0 and M1 worked
    ///     here from the tile's own colors. Catches a quantization that divides by n - 1 = 0 and one that evens anyway.
    /// </summary>
    [Fact]
    public void EvenOut_WithOneLevel_ScalesEveryColumnAlike()
    {
        const int height = 65;
        var rgba = new byte[4 * 2 * height];
        var sum0 = 0.0;
        var sum1 = 0.0;
        for (var oy = 0; oy < height; oy++)
        {
            var left = 4 * (oy * 2);
            rgba[left] = (byte)(100 + oy);
            rgba[left + 1] = 50;
            rgba[left + 2] = 50;
            rgba[left + 3] = 255;
            rgba[left + 4] = 50;
            rgba[left + 5] = (byte)(20 + oy);
            rgba[left + 6] = 20;
            rgba[left + 7] = 255;
            sum0 += 0.299 * (100 + oy) + 0.587 * 50 + 0.114 * 50;
            sum1 += 0.299 * 50 + 0.587 * (20 + oy) + 0.114 * 20;
        }

        var expected = (100 / (sum0 / height) + 100 / (sum1 / height)) / 2;

        var evening = TravelsSceneSideWall.EvenOut(rgba, 2, height, 100);

        Assert.Equal(130, evening.Colors);
        Assert.Equal(1, evening.Levels);
        Assert.True(evening.UniformScale, "One level is one uniform scale.");
        Assert.Equal(expected, evening.Gains[0], 1e-9);
        Assert.Equal(evening.Gains[0], evening.Gains[1]);
    }

    /// <summary>
    ///     SW-9, the runs: equal end heights, a column without a drawn pixel and a black column are refused, each
    ///     message naming the sheet and the columns.
    /// </summary>
    [Fact]
    public void Runs_RefuseWhatTheyCannotMeasure()
    {
        var equal = Assert.Throws<InvalidDataException>(() =>
            TravelsSceneSideWall.Runs(SheetS(EqualHeights), 16, 31));
        var empty = Assert.Throws<InvalidDataException>(() =>
            TravelsSceneSideWall.Runs(SheetS(EmptyColumn), 16, 31));
        var black = Assert.Throws<InvalidDataException>(() =>
            TravelsSceneSideWall.Runs(SheetS(BlackColumn), 16, 31));

        Assert.Equal("side.png: the side wall's end columns 16 and 31 are both 20 rows tall, so its near end is " +
                     "undetermined.", equal.Message);
        Assert.Equal("side.png: column 25 of the side wall (columns 16 to 31) holds no drawn pixel.", empty.Message);
        Assert.Equal("side.png: column 20 of the side wall (columns 16 to 31) is black, so its brightness cannot be " +
                     "normalized.", black.Message);
    }

    /// <summary>
    ///     SW-9, the edges: a side wall whose every column starts on row 0 has no free column and is refused. The period
    ///     step does not refuse noisy art (the ice gets a period, walltex/sr-003/sr2.txt line 119): courseless art is
    ///     held off by the per-sheet table of the next package and by the share (the next test).
    /// </summary>
    [Fact]
    public void EdgePoint_RefusesFewerThanEightFreeColumns()
    {
        var runs = TravelsSceneSideWall.Runs(SheetS(ClippedColumns), 16, 31);

        var error = Assert.Throws<InvalidDataException>(() => TravelsSceneSideWall.EdgePoint(runs));

        Assert.Equal("side.png: only 0 of the side wall's columns 16 to 31 are not clipped by the sheet; 8 are " +
                     "needed to fit its edges.", error.Message);
    }

    /// <summary>
    ///     SW-9, the guard: the synthetic side wall with column 100 drawn on rows 61 to 65 only. From any point of the
    ///     search (columns 12 to 72) that column admits at most 5 / 28.5 of slope while the fitted edges span about 189
    ///     rows at the near edge, so the share is under 0.07 (Inferred, PACKAGE.md section 4) and the sheet is refused
    ///     with its name, columns and point. Its near miss is the next test's plain synthetic wall (share near 0.7).
    /// </summary>
    [Fact]
    public void Tile_RefusesAWallUnderHalfItsFittedSpan()
    {
        var pictures = SidePictures(Side.Notch);

        var error = Assert.Throws<InvalidDataException>(() =>
            TravelsSceneSideWall.Tile(pictures, TravelsViewGame.Stormhold, StormholdSheet));

        Assert.StartsWith("newwallsnok.png: the side wall (columns 72 to 143) seen from its point (", error.Message);
        Assert.EndsWith(" of the span of its fitted edges, under one half, so its art is not flattened.",
            error.Message);
    }

    /// <summary>
    ///     The whole step on the synthetic side wall, as wiring: columns 72 to 143, near 143; the tile's point is the
    ///     search's; dNear and dFar are its distances to the near edge 144 and the far edge 72, and J, the period
    ///     (<see cref="TravelsSceneSideWall.PeriodLag" /> of <see cref="TravelsSceneSideWall.Autocorrelation" /> at that
    ///     point), PeriodLog, dEnd and the cut's first column follow from them by the code's own operations; the point
    ///     and the period are written to the output, not pinned (expected V and about 43 samples, not computed). The cut
    ///     ends at the near column and starts in 73 to 142 whatever the period: L* is 2 to floor(J / 2), so dEnd lies
    ///     between dNear e^(-ln(dNear / dFar) / 2) = sqrt(dNear dFar), above dFar, and dNear e^(-2 / dNear), below
    ///     dNear - 1.9. No clamp and no fill; W and H as <see cref="TravelsSceneSideWall.TileSize" /> gives them; every
    ///     texel opaque and at most 256 colors; the target is the plain sheet's B1, (180, 60, 60) = 95.88. The guard
    ///     passes (hand walk at V: whole range [-0.491, 1.0345] over the fitted span at 144, (186.8 + 2.75) / 86, is
    ///     0.69). A second call gives the same bytes (a consistency check only).
    /// </summary>
    [Fact]
    public void Tile_FlattensTheSyntheticSideWall()
    {
        var pictures = SidePictures(Side.Bricks);

        var tile = TravelsSceneSideWall.Tile(pictures, TravelsViewGame.Stormhold, StormholdSheet, periods: 1);
        var again = TravelsSceneSideWall.Tile(pictures, TravelsViewGame.Stormhold, StormholdSheet, periods: 1);
        var scene = TravelsSceneSideWall.Tile(pictures, TravelsViewGame.Stormhold, StormholdSheet);
        Assert.Equal(TravelsSceneSideWall.TilePeriods * tile.PeriodLog, scene.PeriodLog, 1e-12);
        var runs = TravelsSceneSideWall.Runs(pictures[StormholdSheet], SideFirst, SideLast);
        var search = TravelsSceneSideWall.FindPoint(runs);
        var period = TravelsSceneSideWall.Autocorrelation(runs,
            new TravelsSceneSideWallPoint(tile.PointX, tile.PointY));
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"synthetic side wall: point = {tile.PointX} {tile.PointY}, Lstar-R-first = {tile.PeriodLag}, " +
            $"cut = {tile.CutFirst} {tile.CutLast}, W = {tile.Width}, H = {tile.Height}");

        Assert.Equal(StormholdSheet, tile.Picture);
        Assert.Equal((72, 143, 143), (tile.First, tile.Last, tile.NearColumn));
        Assert.Equal(search.Point, new TravelsSceneSideWallPoint(tile.PointX, tile.PointY));
        Assert.Equal((Math.Abs(144 - tile.PointX), Math.Abs(72 - tile.PointX)), (tile.DNear, tile.DFar));
        Assert.Equal((period.DNear, period.DFar, period.J), (tile.DNear, tile.DFar, tile.J));
        Assert.Equal(TravelsSceneSideWall.PeriodLag(period.A.AsSpan()), tile.PeriodLag);
        Assert.Equal(tile.PeriodLag * (1.0 / tile.DNear), tile.PeriodLog);
        Assert.Equal(tile.DNear * Math.Exp(-tile.PeriodLog), tile.DEnd);
        Assert.Equal((int)Math.Floor(tile.PointX + tile.DEnd), tile.CutFirst);
        Assert.Equal(143, tile.CutLast);
        Assert.InRange(tile.CutFirst, SideFirst + 1, 142);
        Assert.Equal(0, tile.Clamps);
        Assert.Equal(0, tile.Fills);
        Assert.True(tile.WholeWallShare >= 0.5, $"The share is {tile.WholeWallShare}.");
        Assert.True(
            TravelsSceneSideWall.TileSize(tile.DNear, tile.S0, tile.S1, tile.PeriodLog) == (tile.Width, tile.Height),
            $"The tile is {tile.Width} x {tile.Height}.");
        Assert.Equal(4 * tile.Width * tile.Height, tile.Rgba.Length);
        Assert.Equal(95.88, tile.Target, 1e-9);
        for (var at = 3; at < tile.Rgba.Length; at += 4)
        {
            Assert.Equal(255, (int)tile.Rgba[at]);
            Assert.Equal(255, (int)tile.RawRgba[at]);
        }

        Assert.InRange(DistinctColors(tile.Rgba), 1, 256);
        Assert.True(tile.Rgba.AsSpan().SequenceEqual(again.Rgba), "Two calls gave different bytes.");
    }

    /// <summary>
    ///     A wall whose near end is its first column is refused (the row rule would give its tile upside down; no sheet
    ///     of either game has one): the synthetic side wall mirrored, column x drawn as column 215 - x, so column 72 is
    ///     175 rows tall and column 143 25. The message is asserted whole.
    /// </summary>
    [Fact]
    public void Tile_RefusesAWallWhoseNearEndIsItsFirstColumn()
    {
        var pictures = SidePictures(Side.Mirrored);

        var error = Assert.Throws<InvalidDataException>(() =>
            TravelsSceneSideWall.Tile(pictures, TravelsViewGame.Stormhold, StormholdSheet));

        Assert.Equal("newwallsnok.png: the side wall's near end is its first column 72; the flattened tile of such a " +
                     "wall is not verified, so it is not made.", error.Message);
    }

    /// <summary>The pictures of one game are refused for the other.</summary>
    [Fact]
    public void Tile_RefusesAnotherGamesPictures()
    {
        var pictures = TravelsSceneTestPictures.Stormhold(named: false);

        var error = Assert.Throws<ArgumentException>(() =>
            TravelsSceneSideWall.Tile(pictures, TravelsViewGame.Dawnstar, "wallsr.png"));

        Assert.Equal("game", error.ParamName);
    }

    /// <summary>
    ///     SW-13: S with pixel (24, 27) see-through, its RGB left (192, 135, 7): texels (8, 20) and (8, 21), which read
    ///     column 24 row 27, take row 26, (192, 130, 7, 255), the pixel above; the flatten counts the two fills.
    ///     Catches a flatten that copies the see-through pixel (alpha 0, green 135) and one that fills from below (140).
    /// </summary>
    [Fact]
    public void Flatten_FillsASeeThroughPixelFromTheRowAbove()
    {
        var runs = TravelsSceneSideWall.Runs(SheetS(HoleAt24By27), 16, 31);
        var point = new TravelsSceneSideWallPoint(8, 24);
        var (s0, s1) = Covered(runs, point, 20, 31);

        var flat = TravelsSceneSideWall.Flatten(runs, point, 24, 12.0, s0, s1, 16, 40);

        Assert.Equal(1, runs.FilledEntries);
        Assert.Equal(2, flat.Fills);
        AssertTexel(flat.Rgba, 16, 8, 20, 192, 130, 7);
        AssertTexel(flat.Rgba, 16, 8, 21, 192, 130, 7);
        AssertTexel(flat.Rgba, 16, 8, 19, 192, 130, 7);
    }

    /// <summary>
    ///     SW-13b: two copies of the synthetic side wall that differ only in the RGB under 21 see-through pixels of
    ///     column 130 (rows 50 to 70), (0, 255, 0) in one and (0, 0, 0) in the other, give bit-equal scores, the same
    ///     point and equal tiles (flattened at V, cut 110 to 143, PeriodLog 0.5), and the tiles read the fill. Catches
    ///     any step that reads the color a decoder puts under alpha 0.
    /// </summary>
    [Fact]
    public void SeeThroughPixels_AreNeverRead()
    {
        var green = TravelsSceneSideWall.Runs(SidePictures(Side.HoleGreen)[StormholdSheet], SideFirst, SideLast);
        var black = TravelsSceneSideWall.Runs(SidePictures(Side.HoleBlack)[StormholdSheet], SideFirst, SideLast);

        var greenSearch = TravelsSceneSideWall.FindPoint(green);
        var blackSearch = TravelsSceneSideWall.FindPoint(black);
        var point = new TravelsSceneSideWallPoint(58, 42);
        var (s0, s1) = Covered(green, point, 110, SideLast);
        var size = TravelsSceneSideWall.TileSize(86, s0, s1, 0.5);
        Assert.True(size.HasValue, "The cut 110 to 143 gives no tile size.");
        var (width, height) = size.GetValueOrDefault();
        var dEnd = 86 * Math.Exp(-0.5);
        var greenTile = TravelsSceneSideWall.Flatten(green, point, 86, dEnd, s0, s1, width, height);
        var blackTile = TravelsSceneSideWall.Flatten(black, point, 86, dEnd, s0, s1, width, height);

        Assert.Equal(21, green.FilledEntries);
        Assert.Equal(21, black.FilledEntries);
        Assert.Equal(greenSearch.Point, blackSearch.Point);
        Assert.Equal(BitConverter.DoubleToInt64Bits(greenSearch.Score),
            BitConverter.DoubleToInt64Bits(blackSearch.Score));
        var greenScore = Value(TravelsSceneSideWall.Score(green, 58, 42), "the green copy's score at V");
        var blackScore = Value(TravelsSceneSideWall.Score(black, 58, 42), "the black copy's score at V");
        Assert.Equal(BitConverter.DoubleToInt64Bits(greenScore), BitConverter.DoubleToInt64Bits(blackScore));
        Assert.True(greenTile.Fills > 0, "The tile never read column 130's rows 50 to 70.");
        Assert.True(greenTile.Rgba.AsSpan().SequenceEqual(blackTile.Rgba), "The two tiles differ.");
    }

    /// <summary>Sheet S of the type remarks, each pixel replaced where <paramref name="change" /> returns one.</summary>
    private static TravelsPicture SheetS(Func<int, int, (byte, byte, byte, byte)?>? change)
    {
        const int width = 40;
        const int height = 48;
        var rgba = new byte[4 * width * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var (r, g, b, a) = PixelS(x, y);
                if (change?.Invoke(x, y) is { } replaced)
                {
                    (r, g, b, a) = replaced;
                }

                var at = 4 * (y * width + x);
                rgba[at] = r;
                rgba[at + 1] = g;
                rgba[at + 2] = b;
                rgba[at + 3] = a;
            }
        }

        return new TravelsPicture(SideName, width, height, rgba);
    }

    /// <summary>A pixel of S: (8 x, 5 y, 7, 255) inside column x's run, else see-through black.</summary>
    private static (byte R, byte G, byte B, byte A) PixelS(int x, int y)
    {
        if (x is < 16 or > 31)
        {
            return (0, 0, 0, 0);
        }

        var top = (237 - 6 * x + 7) / 8;
        var bottom = Math.Min(47, x + 16);
        if (y < top || y > bottom)
        {
            return (0, 0, 0, 0);
        }

        return ((byte)(8 * x), (byte)(5 * y), 7, 255);
    }

    /// <summary>S with every side column drawn on rows 10 to 30 (end heights 20 and 20).</summary>
    private static (byte, byte, byte, byte)? EqualHeights(int x, int y)
    {
        if (x is < 16 or > 31)
        {
            return null;
        }

        if (y is >= 10 and <= 30)
        {
            return ((byte)(8 * x), (byte)(5 * y), 7, 255);
        }

        return (0, 0, 0, 0);
    }

    /// <summary>S with column 25 see-through everywhere.</summary>
    private static (byte, byte, byte, byte)? EmptyColumn(int x, int y)
    {
        if (x == 25)
        {
            return (0, 0, 0, 0);
        }

        return null;
    }

    /// <summary>S with column 20 opaque black on every row.</summary>
    private static (byte, byte, byte, byte)? BlackColumn(int x, int y)
    {
        if (x == 20)
        {
            return (0, 0, 0, 255);
        }

        return null;
    }

    /// <summary>S with column x drawn on rows 0 to x - 10: every column touches row 0.</summary>
    private static (byte, byte, byte, byte)? ClippedColumns(int x, int y)
    {
        if (x is < 16 or > 31)
        {
            return null;
        }

        if (y <= x - 10)
        {
            return ((byte)(8 * x), (byte)(5 * y), 7, 255);
        }

        return (0, 0, 0, 0);
    }

    /// <summary>S with pixel (24, 27) see-through, its RGB kept.</summary>
    private static (byte, byte, byte, byte)? HoleAt24By27(int x, int y)
    {
        if (x == 24 && y == 27)
        {
            return (192, 135, 7, 0);
        }

        return null;
    }

    /// <summary>Stormhold's plain pictures with the synthetic side wall of the type remarks in a variant.</summary>
    private static TravelsViewPictures SidePictures(Side side)
    {
        return TravelsSceneTestPictures.Stormhold(named: false,
            change: (name, x, y) => SidePixel(name, x, y, side));
    }

    /// <summary>A pixel of the synthetic side wall, or null outside its columns.</summary>
    private static (byte, byte, byte, byte)? SidePixel(string name, int x, int y, Side side)
    {
        if (name != StormholdSheet || x < SideFirst)
        {
            return null;
        }

        if (side == Side.Mirrored)
        {
            return SidePixel(name, SideFirst + SideLast - x, y, Side.Bricks);
        }

        var k = 2 * x - 121;
        var top = Math.Max(0, (int)Math.Ceiling((7200 - 47 * k) / 200.0));
        var bottom = Math.Min(175, (int)Math.Floor((360 + 9 * k) / 10.0));
        if (side == Side.Notch && x == NotchColumn)
        {
            top = 61;
            bottom = 65;
        }

        if (y < top || y > bottom)
        {
            return (0, 0, 0, 0);
        }

        if (side == Side.HoleGreen && x == HoleColumn && y is >= 50 and <= 70)
        {
            return (0, 255, 0, 0);
        }

        if (side == Side.HoleBlack && x == HoleColumn && y is >= 50 and <= 70)
        {
            return (0, 0, 0, 0);
        }

        if (side == Side.Uniform)
        {
            return (120, 100, 90, 255);
        }

        if (IsMortar(x, y) || IsJoint(x, y))
        {
            return (40, 30, 30, 255);
        }

        return ((byte)(160 + x % 7), 120, 110, 255);
    }

    /// <summary>The slope from V = (58, 42) to pixel (x, y)'s center.</summary>
    private static double SlopeFromV(int x, int y)
    {
        return (2 * y - 83) / (double)(2 * x - 115);
    }

    /// <summary>Whether a pixel lies within 0.02 of slope of one of the five mortar lines through V.</summary>
    private static bool IsMortar(int x, int y)
    {
        var slope = SlopeFromV(x, y);
        for (var c = 0; c <= 4; c++)
        {
            if (Math.Abs(slope - (-0.4 + 0.45 * c)) <= 0.02)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether a pixel lies on a joint of its course: one every 0.5 log units, odd courses half shifted.</summary>
    private static bool IsJoint(int x, int y)
    {
        var course = (int)Math.Floor((SlopeFromV(x, y) + 0.4) / 0.45);
        var shift = 0.0;
        if ((course & 1) == 1)
        {
            shift = 0.5;
        }

        var phase = Math.Log(86.5 / (x + 0.5 - 58)) / 0.5 + shift;
        return phase - Math.Floor(phase) < 0.06;
    }

    /// <summary>J samples of 1.0 dipping to 0.2 where j % period is the offset.</summary>
    private static double[] Dips(int count, int period, int offset)
    {
        var row = new double[count];
        for (var j = 0; j < count; j++)
        {
            row[j] = 1.0;
            if (j % period == offset)
            {
                row[j] = 0.2;
            }
        }

        return row;
    }

    /// <summary>The covered slopes of a cut, asserted present.</summary>
    private static (double Low, double High) Covered(TravelsSceneSideWallRuns runs, TravelsSceneSideWallPoint point,
        int first, int last)
    {
        var range = TravelsSceneSideWall.CoveredSlopes(runs, point, first, last);
        Assert.True(range.HasValue, $"Columns {first} to {last} have no covered slopes.");
        return range.GetValueOrDefault();
    }

    /// <summary>A value asserted present.</summary>
    private static double Value(double? value, string what)
    {
        Assert.True(value.HasValue, what + " has no value.");
        return value.GetValueOrDefault();
    }

    /// <summary>One texel of a tile.</summary>
    private static (byte R, byte G, byte B, byte A) Texel(byte[] rgba, int width, int ox, int oy)
    {
        var at = 4 * (oy * width + ox);
        return (rgba[at], rgba[at + 1], rgba[at + 2], rgba[at + 3]);
    }

    /// <summary>Asserts one opaque texel's color.</summary>
    private static void AssertTexel(byte[] rgba, int width, int ox, int oy, int red, int green, int blue)
    {
        var texel = Texel(rgba, width, ox, oy);
        Assert.True(texel == ((byte)red, (byte)green, (byte)blue, (byte)255),
            $"Texel ({ox}, {oy}) is {texel}, not ({red}, {green}, {blue}, 255).");
    }

    /// <summary>The distinct RGBA values of a tile.</summary>
    private static int DistinctColors(byte[] rgba)
    {
        var colors = new HashSet<uint>();
        for (var at = 0; at < rgba.Length; at += 4)
        {
            colors.Add(((uint)rgba[at] << 24) | ((uint)rgba[at + 1] << 16) | ((uint)rgba[at + 2] << 8) |
                       rgba[at + 3]);
        }

        return colors.Count;
    }
}
