using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Travels.View;

namespace BethesdaMultitool.Core.Modeling.Scene.Travels;

/// <summary>
///     A brick side wall flattened by its own top and bottom edges with its mortar lines leveled
///     (<see cref="TravelsSceneEdgeWall" />), with every number that made it. DERIVED: every texel is a sheet pixel scaled
///     per channel; the edges, the leveling, the spacing along the wall, the period, the cut and the evening are this
///     app's.
/// </summary>
/// <param name="Picture">The wall sheet's name.</param>
/// <param name="First">The side wall's first sheet column.</param>
/// <param name="Last">The side wall's last sheet column.</param>
/// <param name="FreeFirst">The farthest column the sheet does not clip.</param>
/// <param name="FreeLast">The nearest column the sheet does not clip: the strip's near end.</param>
/// <param name="TopA">The fitted top edge's row at column 0.</param>
/// <param name="TopB">The fitted top edge's rows a column.</param>
/// <param name="BottomA">The fitted bottom edge's row at column 0 (the row below the last drawn one).</param>
/// <param name="BottomB">The fitted bottom edge's rows a column.</param>
/// <param name="StripWidth">The strip's columns, evenly spaced in 1 / height from the near free column to the far one.</param>
/// <param name="Rows">The strip's and the tile's rows: the near free column's height, rounded.</param>
/// <param name="MeasureColumns">The strip columns the mortar and joint steps read: the wall at least 40% of its near height.</param>
/// <param name="Mortar">The three leveled mortar rows, each the mean of its fitted line over the measured columns.</param>
/// <param name="Start">The strip column the tile starts at: a vertical joint.</param>
/// <param name="Period">The tile's columns: one brick period, joint to joint.</param>
/// <param name="Target">The color the evening aims at: the mean r, g and b of the strip's nearest columns.</param>
/// <param name="GainMin">The least channel gain of a tile column.</param>
/// <param name="GainMax">The largest channel gain of a tile column.</param>
/// <param name="Clamped">The channel values the evening raised past 255 and clamped.</param>
/// <param name="GainLevels">The gain levels the evening used, so that the tile keeps at most 256 colors.</param>
/// <param name="Rgba">The tile: r, g, b, a per texel, row-major, top row first, near end at column 0; every texel opaque.</param>
/// <param name="PictureSha256">The lower-case hex SHA-256 of the whole sheet's decoded RGBA bytes.</param>
internal sealed record TravelsSceneEdgeWallTile(
    string Picture,
    int First,
    int Last,
    int FreeFirst,
    int FreeLast,
    double TopA,
    double TopB,
    double BottomA,
    double BottomB,
    int StripWidth,
    int Rows,
    int MeasureColumns,
    (double First, double Second, double Third) Mortar,
    int Start,
    int Period,
    (double R, double G, double B) Target,
    double GainMin,
    double GainMax,
    int Clamped,
    int GainLevels,
    byte[] Rgba,
    string PictureSha256)
{
    /// <summary>The tile's columns: one brick period.</summary>
    public int Width => Period;

    /// <summary>
    ///     The darkening along the wall, one line per channel (r, g, b): a column's mean is fitted as
    ///     <c>A + B x</c>, x the column's fitted height over the near height (1 at the near end).
    /// </summary>
    public (double A, double B)[] Darkening { get; init; } = [];

    /// <summary>The rows of the dark border along the tile's top, the same in every column; 0 when the sheet draws none.</summary>
    public int BorderTop { get; init; }

    /// <summary>The rows of the dark border along the tile's bottom, the same in every column; 0 when the sheet draws none.</summary>
    public int BorderBottom { get; init; }

    /// <summary>The tile's rows.</summary>
    public int Height => Rows;
}

/// <summary>
///     The brick side wall flattened by its own edges (DERIVED, recipe <see cref="Recipe" />, since November 20, 2026, the
///     owner's review of the wall tiles): the picture the 3D view's brick walls draw outside the game lens.
/// </summary>
/// <remarks>
///     <para>
///         <b>Why.</b> The games' artists drew a side wall's top and bottom edges toward the eye row and its brick lines
///         toward a point about five rows lower (measured: Stormhold's edges meet at column 60.3, row 36.4, its brick
///         lines at 58, 41; Dawnstar's town edges at 81.9, 36.3, its brick lines at 80, 41), and the nearest columns run
///         off the picture's first and last rows. Flattening about the brick lines' point
///         (<see cref="TravelsSceneSideWall" />) therefore shears the edges and loses the top and bottom brick courses;
///         the owner saw both ("the bottom / top is missing and comes in at a diagonal") and a warped near edge.
///     </para>
///     <para>
///         <b>The steps.</b> (1) The runs and the least-squares edges over the columns the sheet does not clip
///         (<see cref="TravelsSceneSideWall.Runs" />, <see cref="TravelsSceneSideWall.EdgePoint" />). (2) A strip over
///         those columns only: its columns evenly spaced in 1 / h, h the fitted height (a wall of one height seen in
///         perspective is h = k / z, so even in 1 / h is even along the wall), one strip column a sheet column at the
///         near end; its rows from the top edge to the bottom edge of the column, nearest sheet column and row, read
///         through the see-through fill. (3) The three mortar lines: in each measured strip column the darkest
///         three-row band within <see cref="MortarWindow" /> rows of each quarter of the height, fitted with a quadratic
///         across the columns; each column is then remapped piecewise linearly so that every line lies at its own mean
///         row (the courses keep the heights the art gives them). (4) The joints: per course, each column's brightness
///         over its own mean, smoothed over three columns; a joint is a local minimum (over five columns) under
///         <see cref="JointDarkness" />; the start is the least first joint, and the period the shift of
///         <see cref="MinimumPeriod" /> or more columns at which the courses whose first joint lies within six
///         columns of the start (the others' joints are half a period on) are darkest on average, each at its own
///         first joint plus the shift, within three columns. (5) The darkening along the wall: per channel, each measured
///         column's mean against its fitted height over the near height, one least-squares line, fitted four times,
///         each later time without the columns that lay more than one residual deviation UNDER the line before (the
///         columns a joint darkens). (6) The border: the art outlines the wall's top and bottom with a dark line of
///         constant thickness on the SHEET, so on the flattened strip it is thicker where the wall was drawn smaller.
///         In each tile column the dark run from each edge is counted (a texel under <see cref="BorderDarkness" /> of
///         the line's brightness there, at most rows / <see cref="BorderCapDivisor" /> rows; a run that reaches the cap
///         is a joint meeting the edge and its column is left as drawn). The tile's thickness is the lower median of
///         the runs of its nearest quarter; every other column gets that thickness: its outer course is read again
///         between its own run and its mortar line, and rows a shorter run lacks take the nearest column's outline
///         texel. (7) The tile is the leveled strip's columns [start, start + period) with that border, each column
///         scaled per channel by the target (the mean color of the strip's <see cref="ReferenceColumns" /> nearest
///         columns) over the line's value at the column, the gains grouped into as many levels as keep the tile
///         within <see cref="MaximumColors" /> colors, clamped to 255.
///     </para>
///     <para>
///         <b>Why one line and not each column's own mean</b> (recipe /1, until November 29, 2026): a column that holds
///         a joint is dark on average, so its own gain brightened its bricks until they washed out; the tile starts at
///         a joint, so the wash stood at every seam (measured on Stormhold's retail tile: 38% of the texels of its
///         first two columns near white). The owner saw both: "The seam in Stormhold still noticably loses
///         saturation, and the top and bottom seems to be skewed slightly as the dark brown border doesn't run the
///         whole length."
///     </para>
///     <para>
///         <b>What it gives up.</b> The near columns the picture clips are not used, and the tile's far half comes from
///         columns with fewer pixels, so it is coarser than the near brick the game shows. The lens scene keeps the
///         brick-lines tile (<see cref="TravelsSceneWallFace.WithoutEdges" />): below full strength its art map reads
///         that tile, and at full strength its side walls read the game's own screen (<see cref="TravelsSceneLensArt" />).
///     </para>
///     <para>
///         <b>Arithmetic and refusals.</b> One evaluation order, no time, no randomness, no parallel loop: the same
///         sheet gives the same bytes. Rows and columns take the floor of a non-negative value, H and the period round
///         half to even. A sheet whose near end is its first column, whose courses cannot be found in order, or which
///         shows no brick period inside the measured columns is refused (<see cref="InvalidDataException" />, naming the
///         sheet), and the face keeps the brick-lines tile. No multi-byte field is read: the pictures arrive decoded.
///     </para>
/// </remarks>
internal static class TravelsSceneEdgeWall
{
    /// <summary>The recipe of an edge-flattened side wall.</summary>
    public const string Recipe = "bmt.travels.edge-flattened-side-wall/2";

    /// <summary>The brick courses a side wall of either game draws: four (measured on both brick sheets).</summary>
    public const int CourseCount = 4;

    /// <summary>The rows around a quarter of the height a mortar line is looked for in.</summary>
    public const int MortarWindow = 12;

    /// <summary>The share of the near height under which a strip column is too coarse to measure.</summary>
    public const double MeasureShare = 0.4;

    /// <summary>A joint's brightness over its column's mean must be under this.</summary>
    public const double JointDarkness = 0.85;

    /// <summary>The fewest columns between the two joints of one period.</summary>
    public const int MinimumPeriod = 40;

    /// <summary>The nearest strip columns whose mean color the evening aims at.</summary>
    public const int ReferenceColumns = 10;

    /// <summary>The most colors a tile may hold: a palette light table's entries, so the fog can draw it.</summary>
    public const int MaximumColors = 256;

    /// <summary>How many columns after the start joint a course's first joint may lie to share its joints.</summary>
    private const int StartTolerance = 6;

    /// <summary>How far either side of a course's first joint plus a shift its joint is looked for.</summary>
    private const int JointReach = 3;

    /// <summary>The rows a course's joint measure leaves out at each of its ends.</summary>
    private const int CourseInset = 4;

    /// <summary>The bound on the strip's columns.</summary>
    private const int MaximumStrip = 4096;

    /// <summary>A border texel's brightness over the darkening line's at its column must be under this.</summary>
    public const double BorderDarkness = 0.5;

    /// <summary>A border is at most the rows over this number thick; a longer dark run is a joint meeting the edge.</summary>
    public const int BorderCapDivisor = 16;

    /// <summary>How many times the darkening line is fitted: once over every column, then without the dark ones.</summary>
    private const int DarkeningFits = 4;

    /// <summary>Flattens a brick sheet's side wall by its own edges and cuts one evened brick period.</summary>
    /// <param name="sheet">The wall sheet.</param>
    /// <param name="game">Stormhold or Dawnstar (its side columns).</param>
    /// <returns>The tile.</returns>
    /// <exception cref="ArgumentNullException">The sheet or the game is null.</exception>
    /// <exception cref="InvalidDataException">A step finds nothing to measure (see the remarks).</exception>
    public static TravelsSceneEdgeWallTile Tile(TravelsPicture sheet, TravelsViewGame game)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(game);
        var (first, last) = TravelsSceneSideWall.Columns(game);
        var runs = TravelsSceneSideWall.Runs(sheet, first, last);
        if (!runs.NearIsLast)
        {
            throw Refusal(sheet, "its near end is its first column, which no brick sheet of either game has");
        }

        var edges = TravelsSceneSideWall.EdgePoint(runs);
        var (freeFirst, freeLast) = FreeRange(runs);
        var c0 = edges.BottomA - edges.TopA;
        var c1 = edges.BottomB - edges.TopB;
        double HeightAt(double column) => c0 + c1 * column;
        var hNear = HeightAt(freeLast + 0.5);
        var hFar = HeightAt(freeFirst + 0.5);
        if (!(c1 > 0) || !(hFar > 1) || !(hNear > hFar))
        {
            throw Refusal(sheet, "its fitted edges do not open toward its near end");
        }

        var zNear = 1 / hNear;
        var zFar = 1 / hFar;
        var rows = (int)Math.Round(hNear, MidpointRounding.ToEven);
        var stripWidth = (int)Math.Round((zFar - zNear) * hNear * hNear / c1, MidpointRounding.ToEven);
        if (rows < CourseCount * 4 || stripWidth < 2 * MinimumPeriod || stripWidth > MaximumStrip)
        {
            throw Refusal(sheet, string.Create(CultureInfo.InvariantCulture,
                $"its strip would be {stripWidth} x {rows} texels"));
        }

        var strip = Strip(runs, edges, freeFirst, freeLast, zNear, zFar, stripWidth, rows, c0, c1);
        var measure = Math.Min(stripWidth,
            (int)Math.Floor((1 / (MeasureShare * hNear) - zNear) / (zFar - zNear) * stripWidth));
        var mortar = MortarLines(sheet, strip, stripWidth, rows, measure);
        var means = new double[CourseCount - 1];
        for (var k = 0; k < means.Length; k++)
        {
            var sum = 0.0;
            for (var u = 0; u < measure; u++)
            {
                sum += Quadratic(mortar[k], u);
            }

            means[k] = sum / measure;
        }

        if (!(means[0] > CourseInset) || !(means[^1] < rows - 1 - CourseInset) ||
            Enumerable.Range(1, means.Length - 1).Any(k => !(means[k] > means[k - 1] + 2 * CourseInset)))
        {
            throw Refusal(sheet, string.Create(CultureInfo.InvariantCulture,
                $"its mortar lines are not found in order ({string.Join(", ", means.Select(m => m.ToString("0.0", CultureInfo.InvariantCulture)))})"));
        }

        var leveled = Level(strip, stripWidth, rows, measure, mortar, means);
        var (start, period) = Joints(sheet, leveled, measure, rows, means);

        // A measured column's fitted height over the near height: 1 at the near end, falling along the wall.
        var heights = new double[measure];
        for (var u = 0; u < measure; u++)
        {
            heights[u] = 1 / ((zNear + (u + 0.5) / stripWidth * (zFar - zNear)) * hNear);
        }

        var even = Even(sheet, leveled, measure, rows, start, period, heights, means);
        return new TravelsSceneEdgeWallTile(sheet.Name, first, last, freeFirst, freeLast, edges.TopA, edges.TopB,
            edges.BottomA, edges.BottomB, stripWidth, rows, measure, (means[0], means[1], means[2]), start, period,
            even.Target, even.GainMin, even.GainMax, even.Clamped, even.Levels, even.Rgba,
            Convert.ToHexStringLower(SHA256.HashData(sheet.Rgba)))
        {
            Darkening = even.Darkening,
            BorderTop = even.BorderTop,
            BorderBottom = even.BorderBottom
        };
    }

    /// <summary>The farthest and nearest of the contiguous unclipped columns that end at the nearest unclipped one.</summary>
    private static (int First, int Last) FreeRange(TravelsSceneSideWallRuns runs)
    {
        bool Free(int x) => runs.Top(x) > 0 && runs.Bottom(x) < runs.Sheet.Height - 1;
        var last = runs.Last;
        while (last >= runs.First && !Free(last))
        {
            last--;
        }

        var first = last;
        while (first - 1 >= runs.First && Free(first - 1))
        {
            first--;
        }

        if (last < runs.First || last - first + 1 < TravelsSceneSideWall.MinimumFreeColumns)
        {
            throw Refusal(runs.Sheet, "fewer than eight of its columns are not clipped by the picture");
        }

        return (first, last);
    }

    /// <summary>The strip: r, g, b per texel, row-major; column 0 the near end.</summary>
    private static byte[] Strip(TravelsSceneSideWallRuns runs, TravelsSceneSideWallEdges edges, int freeFirst,
        int freeLast, double zNear, double zFar, int width, int rows, double c0, double c1)
    {
        var rgba = runs.Sheet.Rgba;
        var strip = new byte[width * rows * 3];
        for (var u = 0; u < width; u++)
        {
            var z = zNear + (u + 0.5) / width * (zFar - zNear);
            var x = (1 / z - c0) / c1 - 0.5;
            var column = Math.Clamp((int)Math.Floor(x + 0.5), freeFirst, freeLast);
            var top = edges.TopA + edges.TopB * (column + 0.5);
            var height = c0 + c1 * (column + 0.5);
            for (var v = 0; v < rows; v++)
            {
                var y = (int)Math.Floor(top + (v + 0.5) / rows * height);
                y = Math.Clamp(y, runs.Top(column), runs.Bottom(column));
                var at = runs.FillOffset(column, y, out _);
                var to = 3 * (v * width + u);
                strip[to] = rgba[at];
                strip[to + 1] = rgba[at + 1];
                strip[to + 2] = rgba[at + 2];
            }
        }

        return strip;
    }

    /// <summary>The three mortar lines, each a quadratic (a, b, c) of the strip column.</summary>
    private static double[][] MortarLines(TravelsPicture sheet, byte[] strip, int width, int rows, int measure)
    {
        int Value(int u, int v) => strip[3 * (v * width + u)] + strip[3 * (v * width + u) + 1] +
                                   strip[3 * (v * width + u) + 2];
        var lines = new double[CourseCount - 1][];
        for (var k = 1; k < CourseCount; k++)
        {
            var expected = k * (rows - 1) / (double)CourseCount;
            var low = Math.Max(1, (int)(expected - MortarWindow));
            var high = Math.Min(rows - 2, (int)(expected + MortarWindow));
            var xs = new double[measure];
            var ys = new double[measure];
            for (var u = 0; u < measure; u++)
            {
                var best = low;
                var bestSum = int.MaxValue;
                for (var v = low; v <= high; v++)
                {
                    var sum = Value(u, v - 1) + Value(u, v) + Value(u, v + 1);
                    if (sum < bestSum)
                    {
                        bestSum = sum;
                        best = v;
                    }
                }

                xs[u] = u;
                ys[u] = best;
            }

            lines[k - 1] = FitQuadratic(sheet, xs, ys);
        }

        return lines;
    }

    /// <summary>The measured strip columns remapped so that each mortar line lies at its own mean row.</summary>
    private static byte[] Level(byte[] strip, int width, int rows, int measure, double[][] mortar, double[] means)
    {
        var leveled = new byte[measure * rows * 3];
        var knotsOut = new double[CourseCount + 1];
        knotsOut[0] = 0;
        knotsOut[CourseCount] = rows - 1;
        for (var k = 0; k < means.Length; k++)
        {
            knotsOut[k + 1] = means[k];
        }

        var knotsIn = new double[CourseCount + 1];
        for (var u = 0; u < measure; u++)
        {
            knotsIn[0] = 0;
            knotsIn[CourseCount] = rows - 1;
            for (var k = 0; k < mortar.Length; k++)
            {
                knotsIn[k + 1] = Quadratic(mortar[k], u);
            }

            var segment = 0;
            for (var v = 0; v < rows; v++)
            {
                while (segment < CourseCount - 1 && v > knotsOut[segment + 1])
                {
                    segment++;
                }

                var t = (v - knotsOut[segment]) / (knotsOut[segment + 1] - knotsOut[segment]);
                var y = (int)Math.Round(knotsIn[segment] + t * (knotsIn[segment + 1] - knotsIn[segment]),
                    MidpointRounding.ToEven);
                y = Math.Clamp(y, 0, rows - 1);
                var from = 3 * (y * width + u);
                var to = 3 * (v * measure + u);
                leveled[to] = strip[from];
                leveled[to + 1] = strip[from + 1];
                leveled[to + 2] = strip[from + 2];
            }
        }

        return leveled;
    }

    /// <summary>The tile's first column (a joint) and its width (one brick period).</summary>
    private static (int Start, int Period) Joints(TravelsPicture sheet, byte[] leveled, int measure, int rows,
        double[] means)
    {
        double Mean(int u, int fromRow, int toRow)
        {
            var sum = 0.0;
            for (var v = fromRow; v <= toRow; v++)
            {
                var at = 3 * (v * measure + u);
                sum += (leveled[at] + leveled[at + 1] + leveled[at + 2]) / 3.0;
            }

            return sum / (toRow - fromRow + 1);
        }

        var columnMeans = new double[measure];
        for (var u = 0; u < measure; u++)
        {
            columnMeans[u] = Mean(u, 0, rows - 1);
        }

        var bounds = new double[CourseCount + 1];
        bounds[0] = 0;
        bounds[CourseCount] = rows - 1;
        for (var k = 0; k < means.Length; k++)
        {
            bounds[k + 1] = means[k];
        }

        var firsts = new List<int>();
        var profiles = new List<double[]>();
        for (var course = 0; course < CourseCount; course++)
        {
            var fromRow = (int)Math.Ceiling(bounds[course]) + CourseInset;
            var toRow = (int)Math.Floor(bounds[course + 1]) - CourseInset;
            if (toRow <= fromRow)
            {
                continue;
            }

            var relative = new double[measure];
            for (var u = 0; u < measure; u++)
            {
                relative[u] = columnMeans[u] > 0 ? Mean(u, fromRow, toRow) / columnMeans[u] : 1;
            }

            var smooth = new double[measure];
            for (var u = 0; u < measure; u++)
            {
                var from = Math.Max(0, u - 1);
                var to = Math.Min(measure - 1, u + 1);
                var sum = 0.0;
                for (var w = from; w <= to; w++)
                {
                    sum += relative[w];
                }

                smooth[u] = sum / (to - from + 1);
            }

            var minima = new List<int>();
            for (var u = 2; u < measure - 2; u++)
            {
                var low = true;
                for (var w = u - 2; w <= u + 2 && low; w++)
                {
                    low = smooth[u] <= smooth[w];
                }

                if (low && smooth[u] < JointDarkness)
                {
                    minima.Add(u);
                }
            }

            if (minima.Count == 0)
            {
                continue;
            }

            firsts.Add(minima[0]);
            profiles.Add(smooth);
        }

        if (firsts.Count == 0)
        {
            throw Refusal(sheet, string.Create(CultureInfo.InvariantCulture,
                $"no course shows a joint in its {measure} measured columns"));
        }

        // The start is the least first joint; the courses whose first joint lies within StartTolerance columns of it
        // share its joints (the others lie half a period on). The period is the shift, MinimumPeriod or more, at which
        // those courses are darkest on average, each at its own first joint plus the shift, the darkest column within
        // JointReach of it: the first dark column past MinimumPeriod can be a dark spot inside a brick (measured on
        // Stormhold: 64, at 0.84, before the joint at 83, at 0.63).
        var start = firsts.Min();
        var aligned = Enumerable.Range(0, firsts.Count).Where(i => firsts[i] - start <= StartTolerance).ToList();
        var period = -1;
        var best = double.MaxValue;
        for (var shift = MinimumPeriod; start + shift <= measure; shift++)
        {
            var sum = 0.0;
            var counted = 0;
            foreach (var i in aligned)
            {
                var darkest = double.MaxValue;
                for (var u = firsts[i] + shift - JointReach; u <= firsts[i] + shift + JointReach; u++)
                {
                    if (u >= 0 && u < measure)
                    {
                        darkest = Math.Min(darkest, profiles[i][u]);
                    }
                }

                if (darkest < double.MaxValue)
                {
                    sum += darkest;
                    counted++;
                }
            }

            if (counted == aligned.Count && sum / counted < best)
            {
                best = sum / counted;
                period = shift;
            }
        }

        if (period < 0 || !(best < JointDarkness))
        {
            throw Refusal(sheet, string.Create(CultureInfo.InvariantCulture,
                $"no brick period of {MinimumPeriod} or more columns from column {start} ends on a joint inside its " +
                $"{measure} measured columns"));
        }

        return (start, period);
    }

    /// <summary>What <see cref="Even" /> made: the tile and every number of its darkening line, border and gains.</summary>
    private sealed record Evened(byte[] Rgba, (double R, double G, double B) Target, double GainMin, double GainMax,
        int Clamped, int Levels, (double A, double B)[] Darkening, int BorderTop, int BorderBottom);

    /// <summary>
    ///     The tile: the leveled strip's columns [start, start + period) with a border of one thickness
    ///     (<see cref="Bordered" />), each column scaled per channel by the target (the mean color of the strip's nearest
    ///     columns) over the darkening line's value at the column (<see cref="DarkeningLines" />), with at most
    ///     <see cref="MaximumColors" /> colors (a palette light table's bound, so the fog can draw it): the columns' gain
    ///     triples are grouped by the log of their brightness gain into K evenly spaced levels, K = max(1, floor(256 /
    ///     C)) with C the tile's colors before the gains, and every column of a level takes the level's mean triple; K
    ///     is lowered while the tile holds more than 256 colors.
    /// </summary>
    private static Evened Even(TravelsPicture sheet, byte[] leveled, int measure, int rows, int start, int period,
        double[] heights, double[] mortar)
    {
        var reference = Math.Min(ReferenceColumns, measure);
        var target = new double[3];
        for (var channel = 0; channel < 3; channel++)
        {
            var sum = 0.0;
            for (var u = 0; u < reference; u++)
            {
                for (var v = 0; v < rows; v++)
                {
                    sum += leveled[3 * (v * measure + u) + channel];
                }
            }

            target[channel] = sum / (reference * rows);
        }

        var lines = DarkeningLines(leveled, measure, rows, heights);
        var gains = new double[period][];
        var brightness = new double[period];
        var fitted = new double[period];
        for (var c = 0; c < period; c++)
        {
            var x = heights[start + c];
            gains[c] = new double[3];
            var total = 0.0;
            for (var channel = 0; channel < 3; channel++)
            {
                var value = lines[channel].A + lines[channel].B * x;
                if (!(value > 0))
                {
                    throw Refusal(sheet, string.Create(CultureInfo.InvariantCulture,
                        $"its darkening line gives strip column {start + c} no light in channel {channel}, so it " +
                        $"cannot be evened"));
                }

                gains[c][channel] = target[channel] / value;
                total += value;
            }

            fitted[c] = total / 3;
            brightness[c] = (target[0] + target[1] + target[2]) / total;
        }

        var (tile, borderTop, borderBottom) = Bordered(leveled, measure, rows, start, period, fitted, mortar);
        var colors = new HashSet<int>();
        for (var at = 0; at < tile.Length; at += 3)
        {
            colors.Add((tile[at] << 16) | (tile[at + 1] << 8) | tile[at + 2]);
        }

        var gainMin = gains.Min(static triple => triple.Min());
        var gainMax = gains.Max(static triple => triple.Max());
        for (var levels = Math.Max(1, MaximumColors / colors.Count); levels >= 1; levels--)
        {
            var (rgba, clamped) = Apply(tile, rows, period, Grouped(gains, brightness, levels));
            if (levels == 1 || CountColors(rgba) <= MaximumColors)
            {
                return new Evened(rgba, (target[0], target[1], target[2]), gainMin, gainMax, clamped, levels, lines,
                    borderTop, borderBottom);
            }
        }

        throw new InvalidOperationException("Unreachable: one level always returns.");
    }

    /// <summary>
    ///     The darkening along the wall: per channel the least-squares line of the measured columns' means against
    ///     their heights (<paramref name="heights" />, 1 at the near end), fitted <see cref="DarkeningFits" /> times,
    ///     each later time without the columns that lay more than one residual deviation under the line before (a
    ///     joint only ever darkens a column). The dropping stops while fewer than eight columns, or columns of one
    ///     height only, would be left.
    /// </summary>
    private static (double A, double B)[] DarkeningLines(byte[] leveled, int measure, int rows, double[] heights)
    {
        var lines = new (double A, double B)[3];
        for (var channel = 0; channel < 3; channel++)
        {
            var means = new double[measure];
            for (var u = 0; u < measure; u++)
            {
                var sum = 0.0;
                for (var v = 0; v < rows; v++)
                {
                    sum += leveled[3 * (v * measure + u) + channel];
                }

                means[u] = sum / rows;
            }

            var keep = Enumerable.Range(0, measure).ToList();
            var a = 0.0;
            var b = 0.0;
            for (var fit = 0; fit < DarkeningFits; fit++)
            {
                var meanX = keep.Average(u => heights[u]);
                var meanY = keep.Average(u => means[u]);
                var sxx = keep.Sum(u => (heights[u] - meanX) * (heights[u] - meanX));
                if (!(sxx > 0))
                {
                    a = meanY;
                    b = 0;
                    break;
                }

                b = keep.Sum(u => (heights[u] - meanX) * (means[u] - meanY)) / sxx;
                a = meanY - b * meanX;
                var slope = b;
                var intercept = a;
                var deviation = Math.Sqrt(keep.Sum(u =>
                {
                    var residual = means[u] - (intercept + slope * heights[u]);
                    return residual * residual;
                }) / keep.Count);
                var next = keep.Where(u => means[u] - (intercept + slope * heights[u]) >= -deviation).ToList();
                if (next.Count < 8 || next.Count == keep.Count)
                {
                    break;
                }

                keep = next;
            }

            lines[channel] = (a, b);
        }

        return lines;
    }

    /// <summary>
    ///     The tile's columns as r, g, b (row-major, <paramref name="period" /> columns) with a dark border of one
    ///     thickness along the top and the bottom (see the type remarks, step 6). A dark run is counted on the
    ///     strip's own texels against <paramref name="fitted" />, the darkening line's brightness at each tile column.
    /// </summary>
    /// <returns>The texels and the two thicknesses; 0 for an edge whose nearest quarter shows no border.</returns>
    private static (byte[] Tile, int Top, int Bottom) Bordered(byte[] leveled, int measure, int rows, int start,
        int period, double[] fitted, double[] mortar)
    {
        var tile = new byte[period * rows * 3];
        for (var c = 0; c < period; c++)
        {
            for (var v = 0; v < rows; v++)
            {
                Array.Copy(leveled, 3 * (v * measure + start + c), tile, 3 * (v * period + c), 3);
            }
        }

        var cap = Math.Max(2, rows / BorderCapDivisor);
        var tops = new int[period];
        var bottoms = new int[period];
        for (var c = 0; c < period; c++)
        {
            tops[c] = DarkRun(tile, rows, period, c, fitted[c], cap, fromTop: true);
            bottoms[c] = DarkRun(tile, rows, period, c, fitted[c], cap, fromTop: false);
        }

        var top = Thickness(tops, period, cap);
        var bottom = Thickness(bottoms, period, cap);
        var firstMortar = (int)Math.Floor(mortar[0]);
        var lastMortar = (int)Math.Ceiling(mortar[^1]);
        var source = (byte[])tile.Clone();
        for (var c = 0; c < period; c++)
        {
            if (top > 0 && tops[c] < cap && tops[c] != top && firstMortar > Math.Max(top, tops[c]))
            {
                var outline = OutlineColumn(tops, c, period, cap);
                for (var v = tops[c]; v < top; v++)
                {
                    Array.Copy(source, 3 * outline, tile, 3 * (v * period + c), 3);
                }

                // Rows [top, firstMortar) read the column's own rows [run, firstMortar): its first course again.
                for (var v = top; v < firstMortar; v++)
                {
                    var from = Math.Min(firstMortar - 1,
                        tops[c] + (int)Math.Floor((v - top + 0.5) * (firstMortar - tops[c]) / (firstMortar - top)));
                    Array.Copy(source, 3 * (from * period + c), tile, 3 * (v * period + c), 3);
                }
            }

            if (bottom > 0 && bottoms[c] < cap && bottoms[c] != bottom &&
                rows - Math.Max(bottom, bottoms[c]) > lastMortar)
            {
                var outline = OutlineColumn(bottoms, c, period, cap);
                for (var k = bottoms[c]; k < bottom; k++)
                {
                    Array.Copy(source, 3 * ((rows - 1) * period + outline), tile, 3 * ((rows - 1 - k) * period + c), 3);
                }

                // Rows [lastMortar, rows - bottom) read the column's own rows [lastMortar, rows - run): its last course.
                for (var v = lastMortar; v < rows - bottom; v++)
                {
                    var from = Math.Min(rows - bottoms[c] - 1, lastMortar + (int)Math.Floor(
                        (v - lastMortar + 0.5) * (rows - bottoms[c] - lastMortar) / (rows - bottom - lastMortar)));
                    Array.Copy(source, 3 * (from * period + c), tile, 3 * (v * period + c), 3);
                }
            }
        }

        return (tile, top, bottom);
    }

    /// <summary>The dark texels a tile column begins with at one edge, at most <paramref name="cap" />.</summary>
    private static int DarkRun(byte[] tile, int rows, int period, int column, double fitted, int cap, bool fromTop)
    {
        var limit = BorderDarkness * fitted;
        var run = 0;
        while (run < cap)
        {
            var v = fromTop ? run : rows - 1 - run;
            var at = 3 * (v * period + column);
            if (!((tile[at] + tile[at + 1] + tile[at + 2]) / 3.0 < limit))
            {
                break;
            }

            run++;
        }

        return run;
    }

    /// <summary>
    ///     The border's thickness: the lower median of the runs of the tile's nearest quarter that show a border (above 0
    ///     and under the cap), where the outline is least stretched; 0 when none does.
    /// </summary>
    private static int Thickness(int[] runs, int period, int cap)
    {
        var known = runs.Take(Math.Max(1, period / 4)).Where(run => run > 0 && run < cap).Order().ToArray();
        return known.Length == 0 ? 0 : known[(known.Length - 1) / 2];
    }

    /// <summary>
    ///     The column whose outline texel a column without enough border takes: the nearest column that shows a border
    ///     (the lower one first at equal distance), itself when it shows one.
    /// </summary>
    private static int OutlineColumn(int[] runs, int column, int period, int cap)
    {
        for (var distance = 0; distance < period; distance++)
        {
            foreach (var candidate in (int[])[column - distance, column + distance])
            {
                if (candidate >= 0 && candidate < period && runs[candidate] > 0 && runs[candidate] < cap)
                {
                    return candidate;
                }
            }
        }

        return column;
    }

    /// <summary>The columns' gain triples grouped into levels by log brightness gain, each the mean of its group's.</summary>
    private static double[][] Grouped(double[][] gains, double[] brightness, int levels)
    {
        var low = Math.Log(brightness.Min());
        var high = Math.Log(brightness.Max());
        var level = new int[gains.Length];
        for (var c = 0; c < gains.Length; c++)
        {
            level[c] = high > low
                ? Math.Min(levels - 1, (int)Math.Floor((Math.Log(brightness[c]) - low) / (high - low) * levels))
                : 0;
        }

        var sums = new double[levels][];
        var counts = new int[levels];
        for (var k = 0; k < levels; k++)
        {
            sums[k] = new double[3];
        }

        for (var c = 0; c < gains.Length; c++)
        {
            counts[level[c]]++;
            for (var channel = 0; channel < 3; channel++)
            {
                sums[level[c]][channel] += gains[c][channel];
            }
        }

        var grouped = new double[gains.Length][];
        for (var c = 0; c < gains.Length; c++)
        {
            var k = level[c];
            grouped[c] = [sums[k][0] / counts[k], sums[k][1] / counts[k], sums[k][2] / counts[k]];
        }

        return grouped;
    }

    /// <summary>The tile's columns (r, g, b) scaled by their gain triples, clamped to 255; every texel opaque.</summary>
    private static (byte[] Rgba, int Clamped) Apply(byte[] tile, int rows, int period, double[][] gains)
    {
        var rgba = new byte[period * rows * 4];
        var clamped = 0;
        for (var c = 0; c < period; c++)
        {
            for (var v = 0; v < rows; v++)
            {
                for (var channel = 0; channel < 3; channel++)
                {
                    var value = (int)Math.Round(tile[3 * (v * period + c) + channel] * gains[c][channel],
                        MidpointRounding.ToEven);
                    if (value > 255)
                    {
                        value = 255;
                        clamped++;
                    }

                    rgba[4 * (v * period + c) + channel] = (byte)value;
                }

                rgba[4 * (v * period + c) + 3] = 255;
            }
        }

        return (rgba, clamped);
    }

    /// <summary>The distinct colors of an opaque RGBA tile.</summary>
    private static int CountColors(byte[] rgba)
    {
        var colors = new HashSet<int>();
        for (var at = 0; at < rgba.Length; at += 4)
        {
            colors.Add((rgba[at] << 16) | (rgba[at + 1] << 8) | rgba[at + 2]);
        }

        return colors.Count;
    }

    /// <summary>a + b u + c u^2.</summary>
    private static double Quadratic(double[] line, double u)
    {
        return line[0] + line[1] * u + line[2] * u * u;
    }

    /// <summary>The least-squares quadratic through the points, by the normal equations and Gaussian elimination.</summary>
    private static double[] FitQuadratic(TravelsPicture sheet, double[] xs, double[] ys)
    {
        var s = new double[5];
        var t = new double[3];
        for (var i = 0; i < xs.Length; i++)
        {
            var power = 1.0;
            for (var k = 0; k < 5; k++)
            {
                s[k] += power;
                if (k < 3)
                {
                    t[k] += ys[i] * power;
                }

                power *= xs[i];
            }
        }

        var m = new[]
        {
            new[] { s[0], s[1], s[2], t[0] }, new[] { s[1], s[2], s[3], t[1] }, new[] { s[2], s[3], s[4], t[2] }
        };
        for (var i = 0; i < 3; i++)
        {
            var pivot = i;
            for (var r = i + 1; r < 3; r++)
            {
                if (Math.Abs(m[r][i]) > Math.Abs(m[pivot][i]))
                {
                    pivot = r;
                }
            }

            (m[i], m[pivot]) = (m[pivot], m[i]);
            if (m[i][i] == 0)
            {
                throw Refusal(sheet, "a mortar line's fit is singular");
            }

            for (var r = 0; r < 3; r++)
            {
                if (r == i)
                {
                    continue;
                }

                var f = m[r][i] / m[i][i];
                for (var c = i; c < 4; c++)
                {
                    m[r][c] -= f * m[i][c];
                }
            }
        }

        return [m[0][3] / m[0][0], m[1][3] / m[1][1], m[2][3] / m[2][2]];
    }

    /// <summary>A refusal naming the sheet.</summary>
    private static InvalidDataException Refusal(TravelsPicture sheet, string why)
    {
        return new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
            $"{sheet.Name}: the side wall is not flattened by its own edges: {why}."));
    }
}
