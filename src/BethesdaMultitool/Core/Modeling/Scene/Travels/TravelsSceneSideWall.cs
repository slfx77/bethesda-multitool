using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Travels.View;

namespace BethesdaMultitool.Core.Modeling.Scene.Travels;

/// <summary>A sheet column and row the brick lines of a side wall may aim at (DERIVED: a point of this app's search).</summary>
/// <param name="X">The column, in the coordinates where column x's center is x + 0.5.</param>
/// <param name="Y">The row, in the coordinates where row y's top edge is y.</param>
internal readonly record struct TravelsSceneSideWallPoint(int X, int Y);

/// <summary>A point of the search with its score.</summary>
/// <param name="X">The point's column.</param>
/// <param name="Y">The point's row.</param>
/// <param name="Score">The variance of the 96 mean brightnesses along the lines through the point.</param>
internal readonly record struct TravelsSceneSideWallCandidate(int X, int Y, double Score);

/// <summary>What the point search found (<see cref="TravelsSceneSideWall.FindPoint" />).</summary>
/// <param name="Point">The point with the highest score; of equal scores, the first in the search's order.</param>
/// <param name="Score">Its score.</param>
/// <param name="Tried">The grid points tried.</param>
/// <param name="Refined">The points tried around the best grid point.</param>
/// <param name="Leaders">The five best distinct points, best first; equal scores in the search's order.</param>
internal sealed record TravelsSceneSideWallSearch(
    TravelsSceneSideWallPoint Point,
    double Score,
    int Tried,
    int Refined,
    ImmutableArray<TravelsSceneSideWallCandidate> Leaders);

/// <summary>The side wall's top and bottom edges fitted by least squares over its free columns, and where they meet.</summary>
/// <param name="TopA">The top edge's row at column 0.</param>
/// <param name="TopB">The top edge's rows a column.</param>
/// <param name="BottomA">The bottom edge's row at column 0 (the row below the last drawn one).</param>
/// <param name="BottomB">The bottom edge's rows a column.</param>
/// <param name="X">The column where the two edges meet.</param>
/// <param name="Y">The row where the two edges meet.</param>
/// <param name="FreeColumns">The columns the fit took: those the sheet's top and bottom rows do not clip.</param>
internal readonly record struct TravelsSceneSideWallEdges(
    double TopA,
    double TopB,
    double BottomA,
    double BottomB,
    double X,
    double Y,
    int FreeColumns);

/// <summary>The brick period step's numbers (<see cref="TravelsSceneSideWall.Autocorrelation" />).</summary>
/// <param name="DNear">The distance in columns from the point to the wall's near edge.</param>
/// <param name="DFar">The distance in columns from the point to the wall's far edge.</param>
/// <param name="Step">D, the spacing of the samples in log units: 1 / <paramref name="DNear" />.</param>
/// <param name="J">The samples along the wall: floor(ln(DNear / DFar) / D).</param>
/// <param name="A">A(1) to A(floor(J / 2) + 1): index 0 holds A(1).</param>
internal sealed record TravelsSceneSideWallPeriod(int DNear, int DFar, double Step, int J, ImmutableArray<double> A);

/// <summary>The flattened tile as cut (<see cref="TravelsSceneSideWall.Flatten" />).</summary>
/// <param name="Rgba">r, g, b, a per texel, row-major, top row first; column 0 is the wall's near end.</param>
/// <param name="Clamps">The texels whose row fell outside its column's drawn run and was clamped (0 on a cut).</param>
/// <param name="Fills">The texels read from a see-through pixel and so taken from the fill.</param>
internal sealed record TravelsSceneSideWallFlat(byte[] Rgba, int Clamps, int Fills);

/// <summary>The tile evened by a fitted gain (<see cref="TravelsSceneSideWall.EvenOut" />).</summary>
/// <param name="Rgba">r, g, b, a per texel, row-major, top row first.</param>
/// <param name="FitA">a of ln M = a + b ox, M a column's mean brightness.</param>
/// <param name="FitB">b of the same fit.</param>
/// <param name="Colors">C, the distinct opaque colors of the tile as cut.</param>
/// <param name="Levels">n = max(1, floor(256 / C)), the gain levels allowed.</param>
/// <param name="GainMin">The least gain before quantization.</param>
/// <param name="GainMax">The largest gain before quantization.</param>
/// <param name="UniformScale">Whether every column took the gains' mean (n = 1 or equal gains): no evening.</param>
/// <param name="Gains">The gain each column took, quantized.</param>
internal sealed record TravelsSceneSideWallEvening(
    byte[] Rgba,
    double FitA,
    double FitB,
    int Colors,
    int Levels,
    double GainMin,
    double GainMax,
    bool UniformScale,
    ImmutableArray<double> Gains);

/// <summary>
///     The wall tile flattened from a wall sheet's side wall, with every number that made it (DERIVED: the art is the
///     game's, every texel a sheet pixel scaled in brightness; the point, the level courses, the log spacing, the cut and
///     the evening are this app's).
/// </summary>
/// <param name="Picture">The wall sheet's name.</param>
/// <param name="First">The side wall's first sheet column.</param>
/// <param name="Last">The side wall's last sheet column.</param>
/// <param name="NearColumn">The side wall's near end column: the taller end.</param>
/// <param name="EdgeX">The column where the fitted edges meet.</param>
/// <param name="EdgeY">The row where the fitted edges meet.</param>
/// <param name="PointX">The column of the point the brick lines aim at.</param>
/// <param name="PointY">The row of that point.</param>
/// <param name="Score">The point's score.</param>
/// <param name="WholeWallShare">The whole wall's slope range at the point over its fitted edges' span (the guard's).</param>
/// <param name="DNear">The point's distance in columns to the near edge.</param>
/// <param name="DFar">The point's distance in columns to the far edge.</param>
/// <param name="J">The period step's samples.</param>
/// <param name="PeriodLag">L*, the brick period in samples.</param>
/// <param name="PeriodLog">L* D, the brick period in log units.</param>
/// <param name="DEnd">The distance of the cut's far end: DNear e^(-PeriodLog).</param>
/// <param name="CutFirst">The cut's first sheet column.</param>
/// <param name="CutLast">The cut's last sheet column.</param>
/// <param name="S0">The least slope every column of the near period reaches (the cut's, for one period).</param>
/// <param name="S1">The largest slope every column of the near period reaches.</param>
/// <param name="Width">The tile's columns.</param>
/// <param name="Height">The tile's rows.</param>
/// <param name="Clamps">The texels the row guard clamped (0 on every cut).</param>
/// <param name="Fills">The texels taken from the see-through fill.</param>
/// <param name="Target">T, the brightness the evening aims at: B1, the face two cells ahead.</param>
/// <param name="FitA">a of the fitted trend ln M = a + b ox.</param>
/// <param name="FitB">b of the same trend.</param>
/// <param name="Colors">C, the distinct opaque colors of the tile as cut.</param>
/// <param name="GainLevels">n, the gain levels allowed.</param>
/// <param name="GainMin">The least gain before quantization.</param>
/// <param name="GainMax">The largest gain before quantization.</param>
/// <param name="RawRgba">The tile as cut: r, g, b, a per texel, row-major, top row first.</param>
/// <param name="Rgba">The tile evened, in the same layout; every texel opaque.</param>
/// <param name="PictureSha256">The lower-case hex SHA-256 of the whole sheet's decoded RGBA bytes.</param>
internal sealed record TravelsSceneSideWallTile(
    string Picture,
    int First,
    int Last,
    int NearColumn,
    double EdgeX,
    double EdgeY,
    int PointX,
    int PointY,
    double Score,
    double WholeWallShare,
    int DNear,
    int DFar,
    int J,
    int PeriodLag,
    double PeriodLog,
    double DEnd,
    int CutFirst,
    int CutLast,
    double S0,
    double S1,
    int Width,
    int Height,
    int Clamps,
    int Fills,
    double Target,
    double FitA,
    double FitB,
    int Colors,
    int GainLevels,
    double GainMin,
    double GainMax,
    byte[] RawRgba,
    byte[] Rgba,
    string PictureSha256);

/// <summary>
///     The drawn runs of a sheet's side wall columns: per column the first and last opaque row, the see-through fill,
///     the brightness table every later step reads, and which end is near (see <see cref="TravelsSceneSideWall" />).
/// </summary>
internal sealed class TravelsSceneSideWallRuns
{
    private readonly int[] _tops;
    private readonly int[] _bottoms;
    private readonly double[][] _luma;

    /// <summary>Measures the runs of columns <paramref name="first" /> to <paramref name="last" /> of a sheet.</summary>
    /// <param name="sheet">The wall sheet.</param>
    /// <param name="first">The first side column.</param>
    /// <param name="last">The last side column.</param>
    /// <exception cref="ArgumentNullException">The sheet is null.</exception>
    /// <exception cref="InvalidDataException">
    ///     The columns lie outside the sheet, a column draws nothing or is black, or the two end columns are equally
    ///     tall.
    /// </exception>
    internal TravelsSceneSideWallRuns(TravelsPicture sheet, int first, int last)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        if (first < 0 || first >= last || last >= sheet.Width)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{sheet.Name} is {sheet.Width} pixels wide; the side wall's columns {first} to {last} do not lie " +
                $"inside it."));
        }

        Sheet = sheet;
        First = first;
        Last = last;
        var count = last - first + 1;
        _tops = new int[count];
        _bottoms = new int[count];
        var rgba = sheet.Rgba;
        for (var x = first; x <= last; x++)
        {
            var top = -1;
            var bottom = -1;
            for (var y = 0; y < sheet.Height; y++)
            {
                if (rgba[4 * (y * sheet.Width + x) + 3] != 0)
                {
                    if (top < 0)
                    {
                        top = y;
                    }

                    bottom = y;
                }
            }

            if (top < 0)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"{sheet.Name}: column {x} of the side wall (columns {first} to {last}) holds no drawn pixel."));
            }

            _tops[x - first] = top;
            _bottoms[x - first] = bottom;
        }

        // Every read inside a run goes through the fill; the mean is over the opaque rows only, a compensated sum.
        _luma = new double[count][];
        var filledEntries = 0;
        for (var x = first; x <= last; x++)
        {
            var top = Top(x);
            var rows = Bottom(x) - top + 1;
            var column = new double[rows];
            var opaque = new double[rows];
            var opaqueCount = 0;
            for (var y = top; y < top + rows; y++)
            {
                var at = FillOffset(x, y, out var filled);
                column[y - top] = TravelsSceneSideWall.PixelLuma(rgba[at], rgba[at + 1], rgba[at + 2]);
                if (filled)
                {
                    filledEntries++;
                }
                else
                {
                    opaque[opaqueCount] = column[y - top];
                    opaqueCount++;
                }
            }

            var mean = TravelsSceneSideWall.CompensatedSum(opaque.AsSpan(0, opaqueCount)) / opaqueCount;
            if (mean == 0)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"{sheet.Name}: column {x} of the side wall (columns {first} to {last}) is black, so its " +
                    $"brightness cannot be normalized."));
            }

            for (var index = 0; index < rows; index++)
            {
                column[index] /= mean;
            }

            _luma[x - first] = column;
        }

        var lastHeight = Bottom(last) - Top(last);
        var firstHeight = Bottom(first) - Top(first);
        if (lastHeight == firstHeight)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{sheet.Name}: the side wall's end columns {first} and {last} are both {lastHeight} rows tall, so " +
                $"its near end is undetermined."));
        }

        NearIsLast = lastHeight > firstHeight;
        FilledEntries = filledEntries;
    }

    /// <summary>The wall sheet.</summary>
    public TravelsPicture Sheet { get; }

    /// <summary>The first side column.</summary>
    public int First { get; }

    /// <summary>The last side column.</summary>
    public int Last { get; }

    /// <summary>Whether the near end (the taller end column) is <see cref="Last" />.</summary>
    public bool NearIsLast { get; }

    /// <summary>+1 when the wall runs from far to near with growing columns, else -1.</summary>
    public int Direction => NearIsLast ? 1 : -1;

    /// <summary>The near end column.</summary>
    public int NearColumn => NearIsLast ? Last : First;

    /// <summary>The near edge: the column boundary on the near side of the near column.</summary>
    public int NearEdge => NearIsLast ? Last + 1 : First;

    /// <summary>The far edge: the column boundary on the far side of the far end column.</summary>
    public int FarEdge => NearIsLast ? First : Last + 1;

    /// <summary>The see-through pixels inside the runs, each read through the fill.</summary>
    public int FilledEntries { get; }

    /// <summary>The first opaque row of a side column.</summary>
    /// <param name="x">The column, <see cref="First" /> to <see cref="Last" />.</param>
    /// <returns>The row.</returns>
    public int Top(int x)
    {
        return _tops[x - First];
    }

    /// <summary>The last opaque row of a side column.</summary>
    /// <param name="x">The column, <see cref="First" /> to <see cref="Last" />.</param>
    /// <returns>The row.</returns>
    public int Bottom(int x)
    {
        return _bottoms[x - First];
    }

    /// <summary>The brightness of Fill(x, y) over the mean brightness of column x's opaque rows.</summary>
    /// <param name="x">The column.</param>
    /// <param name="y">The row, <see cref="Top" /> to <see cref="Bottom" />.</param>
    /// <returns>The normalized brightness.</returns>
    public double Luma(int x, int y)
    {
        return _luma[x - First][y - Top(x)];
    }

    /// <summary>
    ///     Fill(x, y): the byte offset in the sheet's RGBA of the pixel itself when it is opaque, else of the nearest
    ///     opaque pixel of the same column inside its run, the row above before the row below at each distance.
    /// </summary>
    /// <param name="x">The column.</param>
    /// <param name="y">The row, <see cref="Top" /> to <see cref="Bottom" />.</param>
    /// <param name="filled">Whether the pixel was see-through and another one was taken.</param>
    /// <returns>The byte offset of the pixel to read.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The row lies outside the column's run.</exception>
    public int FillOffset(int x, int y, out bool filled)
    {
        var top = Top(x);
        var bottom = Bottom(x);
        if (y < top || y > bottom)
        {
            throw new ArgumentOutOfRangeException(nameof(y), y, string.Create(CultureInfo.InvariantCulture,
                $"Column {x} draws rows {top} to {bottom}."));
        }

        var rgba = Sheet.Rgba;
        var width = Sheet.Width;
        var at = 4 * (y * width + x);
        if (rgba[at + 3] != 0)
        {
            filled = false;
            return at;
        }

        filled = true;
        for (var step = 1; step < Sheet.Height; step++)
        {
            if (y - step >= top)
            {
                var above = 4 * ((y - step) * width + x);
                if (rgba[above + 3] != 0)
                {
                    return above;
                }
            }

            if (y + step <= bottom)
            {
                var below = 4 * ((y + step) * width + x);
                if (rgba[below + 3] != 0)
                {
                    return below;
                }
            }
        }

        throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
            $"{Sheet.Name}: column {x} has no opaque row to fill row {y} from."));
    }
}

/// <summary>
///     The flattened side wall (DERIVED, recipe <see cref="Recipe" />): the slanted side wall of a Stormhold or Dawnstar
///     wall sheet straightened so that its brick courses are level, cut to one brick period from its near end, and its
///     darkening along the wall taken out by a smooth fitted gain. Pure functions over a decoded picture; nothing calls
///     them yet.
/// </summary>
/// <remarks>
///     <para>
///         <b>The art and what is ours.</b> The side columns are the pieces the games draw as the wall beside the
///         corridor one to four cells away, pieces <see cref="FirstSidePiece" /> to <see cref="LastSidePiece" /> of
///         <see cref="TravelsViewGame.WallSource" /> (Stormhold 72 to 143, Dawnstar 90 to 161). Every texel of a tile is
///         a sheet pixel, scaled in brightness by the evening. The point the brick lines aim at, the level courses, the
///         log spacing along the wall, the period, the cut and the evening are this app's derivation: the games draw no
///         flat wall.
///     </para>
///     <para>
///         <b>The steps.</b> <see cref="Runs" />: per column the first and last opaque row, the near end (the taller end
///         column), and a brightness table that reads every see-through pixel inside a run through the fill (the
///         nearest opaque row above, then below), so no step ever reads the color a decoder puts under alpha 0.
///         <see cref="EdgePoint" />: least-squares edges over the free columns. <see cref="FindPoint" />: a grid of
///         points beyond the far edge, then the 35 around the best; a point scores the variance of the mean
///         brightness along 96 lines through it; only a strictly greater score replaces the best.
///         <see cref="Autocorrelation" /> and <see cref="PeriodLag" />: brightness sampled at even steps of the log of
///         the distance, per line, and the first positive local maximum of the autocorrelation after its first
///         negative value. <see cref="WholeWallShare" />: the guard, under one half refused. The cut and
///         <see cref="CoveredSlopes" />: one period from the near end, in the slopes every cut column reaches, so no
///         tile row leaves the drawn wall; a tile of more periods keeps the near period's slopes and reads a farther
///         period's texel that its column does not reach one period nearer. <see cref="TileSize" /> and <see cref="Flatten" />: one texel a sheet row at
///         the near column, near end at column 0. <see cref="EvenOut" />: the gain T / exp(a + b ox) of a line fitted to
///         the log of the column brightness, quantized to at most floor(256 / C) levels so the tile keeps at most 256
///         colors.
///     </para>
///     <para>
///         <b>Arithmetic.</b> The steps keep one evaluation order, so the same sheet gives the same bytes: no time, no
///         randomness, no parallel loop. Sums of a list (a column's mean, a score's mean and variance, a fit's sums, a
///         sample row's mean, a tile column's brightness) are compensated (<see cref="CompensatedSum" />); running
///         totals inside a loop (a score's line, an autocorrelation) add in order. Rows of the score and of the period
///         step are truncated toward zero and then clamped to the run (equal to the floor once clamped to rows of 0 and
///         more); columns, the cut end and the flatten's rows take the floor; H, W and the gain levels round half to
///         even.
///     </para>
///     <para>
///         <b>Refusals.</b> A sheet on which a step finds nothing to measure is refused
///         (<see cref="InvalidDataException" />, naming the sheet and its columns), never filled in. <see cref="Tile" />
///         also refuses a wall whose near end is its first column: there the row rule's least slope falls on the bottom
///         row, so its tile would come out upside down, and no wall sheet of either game has such a wall. Every multi-byte
///         field of these games is BIG-endian; none is read here, as the pictures arrive decoded. The side columns come
///         from the clean-room specification of the games' view code (TRAVELS-3D S6), itself read from the games' classes
///         with <c>javap</c> as a behavior oracle; nothing is transliterated.
///     </para>
/// </remarks>
internal static class TravelsSceneSideWall
{
    /// <summary>
    ///     How many brick periods a tile spans: 2 (since November 19, 2026), so the seam where the tile repeats comes half
    ///     as often; the game's art is not exactly periodic, so every seam shows a step.
    /// </summary>
    public const int TilePeriods = 2;

    /// <summary>The recipe of a flattened side wall.</summary>
    public const string Recipe = "bmt.travels.flattened-side-wall/1";

    /// <summary>The first side piece: the wall beside the corridor four cells away.</summary>
    public const int FirstSidePiece = 4;

    /// <summary>The last side piece: the wall beside the corridor one cell away.</summary>
    public const int LastSidePiece = 7;

    /// <summary>The slopes of a score and the lines of the period step.</summary>
    public const int Samples = 96;

    /// <summary>The bound on the search's grid points.</summary>
    public const int MaximumCandidates = 6000;

    /// <summary>The fewest samples along the wall the period step takes.</summary>
    public const int MinimumSamples = 4;

    /// <summary>The bound on the samples along the wall.</summary>
    public const int MaximumSamples = 4096;

    /// <summary>The bound on a tile side.</summary>
    public const int MaximumTileSide = 1024;

    /// <summary>The fewest free columns the edge fit takes.</summary>
    public const int MinimumFreeColumns = 8;

    /// <summary>The share of the fitted span under which the guard refuses a sheet.</summary>
    public const double MinimumShare = 0.5;

    /// <summary>The best points the search lists.</summary>
    public const int LeaderCount = 5;

    private const int FirstStep = 2;
    private const int LastStep = 60;
    private const int StepIncrement = 2;
    private const int RowIncrement = 3;
    private const int RefineColumns = 2;
    private const int RefineRows = 3;
    private const double SlopeEpsilon = 1e-6;
    private const int ColorLimit = 256;

    /// <summary>The first and last side column of a game's wall sheet, from its piece table.</summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <returns>The two columns.</returns>
    /// <exception cref="ArgumentNullException">The game is null.</exception>
    public static (int First, int Last) Columns(TravelsViewGame game)
    {
        ArgumentNullException.ThrowIfNull(game);
        var first = game.WallSource(FirstSidePiece, false).Start;
        var last = game.WallSource(LastSidePiece, false).Start + TravelsViewTable.ColumnWidth - 1;
        return (first, last);
    }

    /// <summary>The drawn runs of a sheet's side columns (see <see cref="TravelsSceneSideWallRuns" />).</summary>
    /// <param name="sheet">The wall sheet.</param>
    /// <param name="first">The first side column.</param>
    /// <param name="last">The last side column.</param>
    /// <returns>The runs.</returns>
    /// <exception cref="ArgumentNullException">The sheet is null.</exception>
    /// <exception cref="InvalidDataException">See <see cref="TravelsSceneSideWallRuns" />.</exception>
    public static TravelsSceneSideWallRuns Runs(TravelsPicture sheet, int first, int last)
    {
        return new TravelsSceneSideWallRuns(sheet, first, last);
    }

    /// <summary>
    ///     The least-squares lines of the free columns' first opaque rows and of the rows below their last opaque rows,
    ///     the sums in column order, and the point where they meet.
    /// </summary>
    /// <param name="runs">The runs.</param>
    /// <returns>The edges.</returns>
    /// <exception cref="ArgumentNullException">The runs are null.</exception>
    /// <exception cref="InvalidDataException">Fewer than 8 free columns, or parallel edges.</exception>
    public static TravelsSceneSideWallEdges EdgePoint(TravelsSceneSideWallRuns runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        var free = new List<int>();
        for (var x = runs.First; x <= runs.Last; x++)
        {
            if (runs.Top(x) > 0 && runs.Bottom(x) < runs.Sheet.Height - 1)
            {
                free.Add(x);
            }
        }

        if (free.Count < MinimumFreeColumns)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{runs.Sheet.Name}: only {free.Count} of the side wall's columns {runs.First} to {runs.Last} are " +
                $"not clipped by the sheet; {MinimumFreeColumns} are needed to fit its edges."));
        }

        var xs = new double[free.Count];
        var tops = new double[free.Count];
        var bottoms = new double[free.Count];
        for (var index = 0; index < free.Count; index++)
        {
            xs[index] = free[index];
            tops[index] = runs.Top(free[index]);
            bottoms[index] = runs.Bottom(free[index]) + 1;
        }

        var (topA, topB) = FitLine(xs, tops);
        var (bottomA, bottomB) = FitLine(xs, bottoms);
        if (topB - bottomB == 0)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{runs.Sheet.Name}: the fitted edges of the side wall (columns {runs.First} to {runs.Last}) are " +
                $"parallel, so they meet nowhere."));
        }

        var edgeX = (bottomA - topA) / (topB - bottomB);
        var edgeY = topA + topB * edgeX;
        return new TravelsSceneSideWallEdges(topA, topB, bottomA, bottomB, edgeX, edgeY, free.Count);
    }

    /// <summary>
    ///     The score of a point: over the slopes every side column reaches from it, 96 slopes evenly spaced; for each,
    ///     the mean over the columns of the normalized brightness of the row the line through the point crosses at the
    ///     column's center; the score is the population variance of the 96 means.
    /// </summary>
    /// <param name="runs">The runs.</param>
    /// <param name="vx">The point's column (any real value but a column center).</param>
    /// <param name="vy">The point's row.</param>
    /// <returns>The score, or null when no slope reaches every column.</returns>
    /// <exception cref="ArgumentNullException">The runs are null.</exception>
    /// <exception cref="InvalidDataException">The point lies on a side column's center.</exception>
    public static double? Score(TravelsSceneSideWallRuns runs, double vx, double vy)
    {
        ArgumentNullException.ThrowIfNull(runs);
        if (SlopeRange(runs, vx, vy, runs.First, runs.Last) is not { } range)
        {
            return null;
        }

        var (low, high) = range;
        var columns = runs.Last - runs.First + 1;
        var profile = new double[Samples];
        for (var index = 0; index < Samples; index++)
        {
            var s = low + (index + 0.5) / Samples * (high - low);
            var total = 0.0;
            for (var x = runs.First; x <= runs.Last; x++)
            {
                // Truncation toward zero; clamped to the run, whose rows are 0 or more, it equals the floor.
                var row = Math.Clamp((int)(vy + s * (x + 0.5 - vx)), runs.Top(x), runs.Bottom(x));
                total += runs.Luma(x, row);
            }

            profile[index] = total / columns;
        }

        var mean = CompensatedSum(profile) / Samples;
        var squares = new double[Samples];
        for (var index = 0; index < Samples; index++)
        {
            squares[index] = Math.Pow(profile[index] - mean, 2);
        }

        return CompensatedSum(squares) / Samples;
    }

    /// <summary>
    ///     The point the brick lines aim at: the grid of points 2, 4, ..., 60 columns beyond the far edge, rows 0, 3,
    ///     6, ... below the sheet's height (column outer, row inner), then the 5 x 7 points around the best (column
    ///     outer); a point replaces the best only with a strictly greater score.
    /// </summary>
    /// <param name="runs">The runs.</param>
    /// <returns>The point, its score and the five best.</returns>
    /// <exception cref="ArgumentNullException">The runs are null.</exception>
    /// <exception cref="InvalidDataException">Over 6,000 grid points, or no point gives a slope range.</exception>
    public static TravelsSceneSideWallSearch FindPoint(TravelsSceneSideWallRuns runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        var scored = new List<TravelsSceneSideWallCandidate>();
        var found = false;
        var bestScore = 0.0;
        var bestX = 0;
        var bestY = 0;
        var tried = 0;
        for (var step = FirstStep; step <= LastStep; step += StepIncrement)
        {
            var vx = runs.FarEdge - runs.Direction * step;
            for (var vy = 0; vy < runs.Sheet.Height; vy += RowIncrement)
            {
                tried++;
                if (tried > MaximumCandidates)
                {
                    throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                        $"{runs.Sheet.Name}: the search of the side wall (columns {runs.First} to {runs.Last}) " +
                        $"passes its bound of {MaximumCandidates} points."));
                }

                if (Score(runs, vx, vy) is not { } value)
                {
                    continue;
                }

                scored.Add(new TravelsSceneSideWallCandidate(vx, vy, value));
                if (!found || value > bestScore)
                {
                    found = true;
                    bestScore = value;
                    bestX = vx;
                    bestY = vy;
                }
            }
        }

        if (!found)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{runs.Sheet.Name}: no point of the search gives the side wall (columns {runs.First} to " +
                $"{runs.Last}) a range of slopes every column reaches."));
        }

        var refined = 0;
        var centerX = bestX;
        var centerY = bestY;
        for (var vx = centerX - RefineColumns; vx <= centerX + RefineColumns; vx++)
        {
            for (var vy = centerY - RefineRows; vy <= centerY + RefineRows; vy++)
            {
                refined++;
                if (Score(runs, vx, vy) is not { } value)
                {
                    continue;
                }

                scored.Add(new TravelsSceneSideWallCandidate(vx, vy, value));
                if (value > bestScore)
                {
                    bestScore = value;
                    bestX = vx;
                    bestY = vy;
                }
            }
        }

        return new TravelsSceneSideWallSearch(new TravelsSceneSideWallPoint(bestX, bestY), bestScore, tried, refined,
            Leaders(scored));
    }

    /// <summary>
    ///     The brick period step at a point: dNear and dFar, D = 1 / dNear, J = floor(ln(dNear / dFar) / D) samples
    ///     at t_j = (j + 0.5) D, column c_j = floor(vx + dir dNear e^(-t_j)) clamped to the side columns; one row of
    ///     samples per slope of the whole wall's 96, each its normalized brightness; then <see cref="RowLags" />.
    /// </summary>
    /// <param name="runs">The runs.</param>
    /// <param name="point">The point.</param>
    /// <returns>The step's numbers and A.</returns>
    /// <exception cref="ArgumentNullException">The runs are null.</exception>
    /// <exception cref="InvalidDataException">J is under 4 or over 4,096, or the point gives no slope range.</exception>
    public static TravelsSceneSideWallPeriod Autocorrelation(TravelsSceneSideWallRuns runs,
        TravelsSceneSideWallPoint point)
    {
        ArgumentNullException.ThrowIfNull(runs);
        var dNear = Math.Abs(runs.NearEdge - point.X);
        var dFar = Math.Abs(runs.FarEdge - point.X);
        var step = 1.0 / dNear;
        var samples = Math.Floor(Math.Log((double)dNear / dFar) / step);
        if (!(samples >= MinimumSamples && samples <= MaximumSamples))
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{runs.Sheet.Name}: the side wall (columns {runs.First} to {runs.Last}) gives {samples} samples " +
                $"along its length from the point ({point.X}, {point.Y}); {MinimumSamples} to {MaximumSamples} are " +
                $"needed."));
        }

        var count = (int)samples;
        if (SlopeRange(runs, point.X, point.Y, runs.First, runs.Last) is not { } range)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{runs.Sheet.Name}: the point ({point.X}, {point.Y}) gives the side wall (columns {runs.First} to " +
                $"{runs.Last}) no range of slopes every column reaches."));
        }

        var (low, high) = range;
        var columns = new int[count];
        for (var j = 0; j < count; j++)
        {
            var distance = dNear * Math.Exp(-((j + 0.5) * step));
            columns[j] = Math.Clamp((int)Math.Floor(point.X + runs.Direction * distance), runs.First, runs.Last);
        }

        var rows = new double[Samples][];
        for (var m = 0; m < Samples; m++)
        {
            var s = low + (m + 0.5) / Samples * (high - low);
            var row = new double[count];
            for (var j = 0; j < count; j++)
            {
                var c = columns[j];
                var y = Math.Clamp((int)(point.Y + s * (c + 0.5 - point.X)), runs.Top(c), runs.Bottom(c));
                row[j] = runs.Luma(c, y);
            }

            rows[m] = row;
        }

        return new TravelsSceneSideWallPeriod(dNear, dFar, step, count, RowLags(rows));
    }

    /// <summary>
    ///     A(L) for L = 1 to floor(J / 2) + 1 over rows of J samples: each row less its own mean, then the sum over the
    ///     rows (outer) and j &lt; J - L (inner) of q[j] q[j + L], over (rows x (J - L)).
    /// </summary>
    /// <param name="rows">At least one row, every row of the same J, at least 4, samples.</param>
    /// <returns>A(1) at index 0 to A(floor(J / 2) + 1).</returns>
    /// <exception cref="ArgumentNullException">The rows or a row are null.</exception>
    /// <exception cref="ArgumentException">No row, rows of different lengths, or rows under 4 samples.</exception>
    public static ImmutableArray<double> RowLags(double[][] rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Length == 0)
        {
            throw new ArgumentException("The period step needs at least one row.", nameof(rows));
        }

        ArgumentNullException.ThrowIfNull(rows[0], nameof(rows));
        var length = rows[0].Length;
        if (length < MinimumSamples)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"A row holds {length} samples; the period step needs {MinimumSamples} or more."), nameof(rows));
        }

        var centered = new double[rows.Length][];
        for (var index = 0; index < rows.Length; index++)
        {
            var row = rows[index];
            ArgumentNullException.ThrowIfNull(row, nameof(rows));
            if (row.Length != length)
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                    $"Row {index} holds {row.Length} samples, row 0 {length}."), nameof(rows));
            }

            var mean = CompensatedSum(row) / length;
            var deviations = new double[length];
            for (var j = 0; j < length; j++)
            {
                deviations[j] = row[j] - mean;
            }

            centered[index] = deviations;
        }

        var half = length / 2;
        var lags = new double[half + 1];
        for (var lag = 1; lag <= half + 1; lag++)
        {
            var total = 0.0;
            foreach (var row in centered)
            {
                for (var j = 0; j < length - lag; j++)
                {
                    total += row[j] * row[j + lag];
                }
            }

            lags[lag - 1] = total / (centered.Length * (length - lag));
        }

        return [.. lags];
    }

    /// <summary>
    ///     The brick period lag L*: the first L in 2 to floor(J / 2) with A(L) &gt; 0, A(L - 1) &lt; A(L) and
    ///     A(L) &gt;= A(L + 1) that comes after the first L (L = 1 counts) with A(L) &lt; 0.
    /// </summary>
    /// <param name="a">A(1) at index 0 to A(floor(J / 2) + 1); floor(J / 2) is the length less one.</param>
    /// <returns>L*, or null when A has no negative value or no such peak follows it (refused).</returns>
    public static int? PeriodLag(ReadOnlySpan<double> a)
    {
        var half = a.Length - 1;
        var firstNegative = 0;
        for (var lag = 1; lag <= half; lag++)
        {
            if (a[lag - 1] < 0)
            {
                firstNegative = lag;
                break;
            }
        }

        if (firstNegative == 0)
        {
            return null;
        }

        for (var lag = Math.Max(2, firstNegative + 1); lag <= half; lag++)
        {
            if (a[lag - 1] > 0 && a[lag - 2] < a[lag - 1] && a[lag - 1] >= a[lag])
            {
                return lag;
            }
        }

        return null;
    }

    /// <summary>
    ///     The guard's share: the whole wall's slope range at the point over |s_bot - s_top|, the slopes from the point
    ///     to the fitted edges at the near edge.
    /// </summary>
    /// <param name="runs">The runs.</param>
    /// <param name="point">The point.</param>
    /// <returns>The share, or null when the point gives no slope range or the fitted span is 0.</returns>
    /// <exception cref="ArgumentNullException">The runs are null.</exception>
    /// <exception cref="InvalidDataException">As <see cref="EdgePoint" />.</exception>
    public static double? WholeWallShare(TravelsSceneSideWallRuns runs, TravelsSceneSideWallPoint point)
    {
        ArgumentNullException.ThrowIfNull(runs);
        var edges = EdgePoint(runs);
        var nearEdge = runs.NearEdge;
        var slopeTop = (edges.TopA + edges.TopB * nearEdge - point.Y) / (nearEdge - point.X);
        var slopeBottom = (edges.BottomA + edges.BottomB * nearEdge - point.Y) / (nearEdge - point.X);
        if (SlopeRange(runs, point.X, point.Y, runs.First, runs.Last) is not { } whole)
        {
            return null;
        }

        var span = Math.Abs(slopeBottom - slopeTop);
        if (span == 0)
        {
            return null;
        }

        return (whole.High - whole.Low) / span;
    }

    /// <summary>The slopes from the point that every column of a run of side columns reaches.</summary>
    /// <param name="runs">The runs.</param>
    /// <param name="point">The point.</param>
    /// <param name="cutFirst">The first column, <see cref="TravelsSceneSideWallRuns.First" /> or more.</param>
    /// <param name="cutLast">The last column, <see cref="TravelsSceneSideWallRuns.Last" /> or less.</param>
    /// <returns>(s0, s1), or null when the range is 1e-6 or narrower.</returns>
    /// <exception cref="ArgumentNullException">The runs are null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The columns are not an ascending run of side columns.</exception>
    public static (double Low, double High)? CoveredSlopes(TravelsSceneSideWallRuns runs,
        TravelsSceneSideWallPoint point, int cutFirst, int cutLast)
    {
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentOutOfRangeException.ThrowIfLessThan(cutFirst, runs.First);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(cutLast, runs.Last);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(cutFirst, cutLast);
        return SlopeRange(runs, point.X, point.Y, cutFirst, cutLast);
    }

    /// <summary>
    ///     H = round((s1 - s0) (dNear - 0.5)), one texel a sheet row at the near column's center; W = round(H PeriodLog
    ///     / (s1 - s0)), a near sheet pixel square; both half to even.
    /// </summary>
    /// <param name="dNear">The point's distance to the near edge.</param>
    /// <param name="s0">The cut's least slope.</param>
    /// <param name="s1">The cut's largest slope.</param>
    /// <param name="periodLog">The cut's length in log units.</param>
    /// <returns>(W, H), or null when a side is outside 1 to 1,024.</returns>
    public static (int Width, int Height)? TileSize(int dNear, double s0, double s1, double periodLog)
    {
        var height = Math.Round((s1 - s0) * (dNear - 0.5));
        var width = Math.Round(height * periodLog / (s1 - s0));
        if (!(height >= 1 && height <= MaximumTileSide && width >= 1 && width <= MaximumTileSide))
        {
            return null;
        }

        return ((int)width, (int)height);
    }

    /// <summary>
    ///     The tile as cut: texel (ox, oy) is Fill(column, row) with d = dNear (dEnd / dNear)^((ox + 0.5) / W),
    ///     column = floor(vx + dir d) clamped to the side columns, s = s0 + (oy + 0.5) / H (s1 - s0) and
    ///     row = floor(vy + s (column + 0.5 - vx)), clamped to the column's run as a guard. With a period
    ///     (<paramref name="nearerLog" /> above 0), a row outside its column's run is first sought one period nearer
    ///     (d e^nearerLog, the same brick of the next period), again while still outside and not nearer than dNear;
    ///     only then clamped. Column 0 is the near end, row 0 the top.
    /// </summary>
    /// <param name="runs">The runs.</param>
    /// <param name="point">The point.</param>
    /// <param name="dNear">The point's distance to the near edge.</param>
    /// <param name="dEnd">The distance of the cut's far end.</param>
    /// <param name="s0">The cut's least slope.</param>
    /// <param name="s1">The cut's largest slope.</param>
    /// <param name="width">W, 1 to 1,024.</param>
    /// <param name="height">H, 1 to 1,024.</param>
    /// <param name="nearerLog">One brick period's log length, or 0 to clamp at once (a one-period tile).</param>
    /// <returns>The tile as cut.</returns>
    /// <exception cref="ArgumentNullException">The runs are null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A side is outside 1 to 1,024, or the period is negative.</exception>
    public static TravelsSceneSideWallFlat Flatten(TravelsSceneSideWallRuns runs, TravelsSceneSideWallPoint point,
        int dNear, double dEnd, double s0, double s1, int width, int height, double nearerLog = 0)
    {
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentOutOfRangeException.ThrowIfNegative(nearerLog);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(width, MaximumTileSide);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(height, MaximumTileSide);
        var rgba = new byte[4 * width * height];
        var sheet = runs.Sheet.Rgba;
        var clamps = 0;
        var fills = 0;
        for (var ox = 0; ox < width; ox++)
        {
            var dAt = dNear * Math.Pow(dEnd / dNear, (ox + 0.5) / width);
            for (var oy = 0; oy < height; oy++)
            {
                var s = s0 + (oy + 0.5) / height * (s1 - s0);
                var d = dAt;
                var column = Math.Clamp((int)Math.Floor(point.X + runs.Direction * d), runs.First, runs.Last);
                var row = (int)Math.Floor(point.Y + s * (column + 0.5 - point.X));
                // One period nearer while outside: d grows by e^nearerLog each step and stops at dNear, so the loop
                // runs at most periods - 1 times.
                while (nearerLog > 0 && (row < runs.Top(column) || row > runs.Bottom(column)) &&
                       d * Math.Exp(nearerLog) <= dNear)
                {
                    d *= Math.Exp(nearerLog);
                    column = Math.Clamp((int)Math.Floor(point.X + runs.Direction * d), runs.First, runs.Last);
                    row = (int)Math.Floor(point.Y + s * (column + 0.5 - point.X));
                }

                var top = runs.Top(column);
                var bottom = runs.Bottom(column);
                if (row < top || row > bottom)
                {
                    clamps++;
                    row = Math.Clamp(row, top, bottom);
                }

                var source = runs.FillOffset(column, row, out var filled);
                if (filled)
                {
                    fills++;
                }

                sheet.Slice(source, 4).CopyTo(rgba.AsSpan(4 * (oy * width + ox), 4));
            }
        }

        return new TravelsSceneSideWallFlat(rgba, clamps, fills);
    }

    /// <summary>
    ///     Evens a tile: M(ox) the mean brightness of column ox over its texels; ln M = a + b ox fitted by least
    ///     squares; the gain T / exp(a + b ox) quantized to n = max(1, floor(256 / C)) levels between its least and
    ///     largest (half to even), C the tile's distinct opaque colors, or the gains' mean in every column when n is 1 or
    ///     the gains are equal; each channel floor(c g + 0.5), at most 255; alpha kept. So the tile keeps at most
    ///     C n &lt;= 256 colors.
    /// </summary>
    /// <param name="rgba">The tile: r, g, b, a per texel, row-major.</param>
    /// <param name="width">Its columns.</param>
    /// <param name="height">Its rows.</param>
    /// <param name="target">T, a positive brightness.</param>
    /// <returns>The evened tile and its numbers.</returns>
    /// <exception cref="ArgumentException">The byte count is not the size's.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A side under 1, or a target that is not positive.</exception>
    /// <exception cref="InvalidDataException">No opaque texel, a black column, or a single column.</exception>
    public static TravelsSceneSideWallEvening EvenOut(ReadOnlySpan<byte> rgba, int width, int height, double target)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        if (!(target > 0 && double.IsFinite(target)))
        {
            throw new ArgumentOutOfRangeException(nameof(target), target, "The target brightness must be positive.");
        }

        if (rgba.Length != 4L * width * height)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"A {width} x {height} tile holds {4L * width * height} RGBA bytes; {rgba.Length} were given."),
                nameof(rgba));
        }

        var colors = new HashSet<uint>();
        for (var at = 0; at < rgba.Length; at += 4)
        {
            if (rgba[at + 3] != 0)
            {
                colors.Add(((uint)rgba[at] << 24) | ((uint)rgba[at + 1] << 16) | ((uint)rgba[at + 2] << 8) |
                           rgba[at + 3]);
            }
        }

        if (colors.Count == 0)
        {
            throw new InvalidDataException("The tile has no opaque texel, so it cannot be evened.");
        }

        var levels = Math.Max(1, ColorLimit / colors.Count);
        var before = new double[width];
        var lumas = new double[height];
        for (var ox = 0; ox < width; ox++)
        {
            for (var oy = 0; oy < height; oy++)
            {
                var at = 4 * (oy * width + ox);
                lumas[oy] = PixelLuma(rgba[at], rgba[at + 1], rgba[at + 2]);
            }

            before[ox] = CompensatedSum(lumas) / height;
        }

        if (before.Min() == 0)
        {
            throw new InvalidDataException("A tile column is black, so the fit of its brightness is undefined.");
        }

        if (width < 2)
        {
            throw new InvalidDataException("A tile one column wide gives no fit of its brightness.");
        }

        var xs = new double[width];
        var logs = new double[width];
        for (var ox = 0; ox < width; ox++)
        {
            xs[ox] = ox;
            logs[ox] = Math.Log(before[ox]);
        }

        var (fitA, fitB) = FitLine(xs, logs);
        var gains = new double[width];
        for (var ox = 0; ox < width; ox++)
        {
            gains[ox] = target / Math.Exp(fitA + fitB * ox);
        }

        var gainMin = gains.Min();
        var gainMax = gains.Max();
        var uniform = levels == 1 || gainMax == gainMin;
        var quantized = new double[width];
        if (uniform)
        {
            var mean = CompensatedSum(gains) / width;
            Array.Fill(quantized, mean);
        }
        else
        {
            for (var ox = 0; ox < width; ox++)
            {
                var position = (gains[ox] - gainMin) / (gainMax - gainMin) * (levels - 1);
                quantized[ox] = gainMin + Math.Round(position) / (levels - 1) * (gainMax - gainMin);
            }
        }

        var evened = new byte[rgba.Length];
        for (var oy = 0; oy < height; oy++)
        {
            for (var ox = 0; ox < width; ox++)
            {
                var at = 4 * (oy * width + ox);
                evened[at + 3] = rgba[at + 3];
                if (rgba[at + 3] == 0)
                {
                    evened[at] = rgba[at];
                    evened[at + 1] = rgba[at + 1];
                    evened[at + 2] = rgba[at + 2];
                    continue;
                }

                for (var channel = 0; channel < 3; channel++)
                {
                    var value = Math.Floor(rgba[at + channel] * quantized[ox] + 0.5);
                    evened[at + channel] = (byte)Math.Min(255.0, value);
                }
            }
        }

        return new TravelsSceneSideWallEvening(evened, fitA, fitB, colors.Count, levels, gainMin, gainMax, uniform,
            [.. quantized]);
    }

    /// <summary>
    ///     The flattened side wall of a wall sheet (see the type remarks): the side columns from the game's piece table,
    ///     the runs, the edges, the point, the guard, the period, the cut, the tile as cut and evened toward B1.
    /// </summary>
    /// <param name="pictures">The game's view pictures.</param>
    /// <param name="game">The game the pictures are of.</param>
    /// <param name="sheet">The wall sheet's name.</param>
    /// <param name="periods">
    ///     How many brick periods the tile spans, 1 or more: <see cref="TilePeriods" /> for the scene; 1 is the
    ///     measurement the reference script made (the retail pins).
    /// </param>
    /// <returns>The tile and every number that made it.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The pictures are another game's, or the sheet is not a view picture.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The periods are under 1.</exception>
    /// <exception cref="InvalidDataException">A step finds nothing to measure, or the guard refuses the sheet.</exception>
    public static TravelsSceneSideWallTile Tile(TravelsViewPictures pictures, TravelsViewGame game, string sheet,
        int periods = TilePeriods)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(periods, 1);
        ArgumentNullException.ThrowIfNull(pictures);
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(sheet);
        if (!ReferenceEquals(pictures.Game, game))
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"The pictures are {pictures.Game.Title}'s, not {game.Title}'s."), nameof(game));
        }

        _ = game.Spec(sheet);
        var picture = pictures[sheet];
        var (first, last) = Columns(game);
        var runs = Runs(picture, first, last);
        if (!runs.NearIsLast)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{sheet}: the side wall's near end is its first column {first}; the flattened tile of such a wall " +
                $"is not verified, so it is not made."));
        }

        var edges = EdgePoint(runs);
        var search = FindPoint(runs);
        var point = search.Point;

        // The guard depends only on the point and the fitted edges, so it is checked before the period step.
        var share = WholeWallShare(runs, point) ?? 0;
        if (share < MinimumShare)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{sheet}: the side wall (columns {first} to {last}) seen from its point ({point.X}, {point.Y}) " +
                $"covers {share:F6} of the span of its fitted edges, under one half, so its art is not flattened."));
        }

        var period = Autocorrelation(runs, point);
        var lag = PeriodLag(period.A.AsSpan()) ?? throw new InvalidDataException(string.Create(
            CultureInfo.InvariantCulture,
            $"{sheet}: the side wall (columns {first} to {last}) shows no brick period: no positive peak of its " +
            $"autocorrelation follows a negative value."));
        // The tile spans the asked brick periods (TilePeriods for the scene: its seam comes half as often).
        var periodOne = lag * period.Step;
        var periodLog = periods * periodOne;
        var dEnd = period.DNear * Math.Exp(-periodLog);
        var end = Math.Clamp((int)Math.Floor(point.X + runs.Direction * dEnd), first, last);
        var cutFirst = Math.Min(end, runs.NearColumn);
        var cutLast = Math.Max(end, runs.NearColumn);
        // The rows are the slopes every column of the NEAR period reaches, for any count of periods: the near columns
        // hold the most rows (the original screen draws them), and a farther column, whose drawn run ends sooner
        // where the wall's edges aim at another point than its brick lines, would narrow the range below what the near
        // wall shows (2026-11-20: two periods from Stormhold's column 87 cut its near wall's top and bottom). A texel of
        // a farther period that its own column does not reach is read one period nearer (Flatten).
        var endOne = Math.Clamp((int)Math.Floor(point.X + runs.Direction * period.DNear * Math.Exp(-periodOne)), first,
            last);
        var rowsFirst = Math.Min(endOne, runs.NearColumn);
        var rowsLast = Math.Max(endOne, runs.NearColumn);
        var (s0, s1) = CoveredSlopes(runs, point, rowsFirst, rowsLast) ?? throw new InvalidDataException(
            string.Create(CultureInfo.InvariantCulture,
                $"{sheet}: the near period of the side wall, columns {rowsFirst} to {rowsLast}, has no range of " +
                $"slopes every column reaches from the point ({point.X}, {point.Y})."));
        var (width, height) = TileSize(period.DNear, s0, s1, periodLog) ?? throw new InvalidDataException(
            string.Create(CultureInfo.InvariantCulture,
                $"{sheet}: the tile of the side wall (columns {first} to {last}) would have a side outside 1 to " +
                $"{MaximumTileSide}."));
        var flat = Flatten(runs, point, period.DNear, dEnd, s0, s1, width, height,
            periods > 1 ? periodOne : 0);
        var target = TravelsSceneShade.PieceBrightness(picture, game, TravelsSceneArt.ReferencePiece);
        var evening = EvenOut(flat.Rgba, width, height, target);
        var digest = Convert.ToHexStringLower(SHA256.HashData(picture.Rgba));
        return new TravelsSceneSideWallTile(sheet, first, last, runs.NearColumn, edges.X, edges.Y, point.X, point.Y,
            search.Score, share, period.DNear, period.DFar, period.J, lag, periodLog, dEnd, cutFirst, cutLast, s0, s1,
            width, height, flat.Clamps, flat.Fills, target, evening.FitA, evening.FitB, evening.Colors, evening.Levels,
            evening.GainMin, evening.GainMax, flat.Rgba, evening.Rgba, digest);
    }

    /// <summary>0.299 R + 0.587 G + 0.114 B, as <see cref="TravelsSceneShade" /> measures a piece.</summary>
    /// <param name="red">R.</param>
    /// <param name="green">G.</param>
    /// <param name="blue">B.</param>
    /// <returns>The brightness.</returns>
    internal static double PixelLuma(byte red, byte green, byte blue)
    {
        return 0.299 * red + 0.587 * green + 0.114 * blue;
    }

    /// <summary>
    ///     The sum of values in order with Neumaier's compensation, the way the built-in <c>sum</c> of Python 3.12 and
    ///     later adds floats: the correction is added once at the end when it is not 0 and finite. Integer-valued terms
    ///     whose partial sums stay below 2^53 sum exactly.
    /// </summary>
    /// <param name="values">The values.</param>
    /// <returns>The sum.</returns>
    internal static double CompensatedSum(ReadOnlySpan<double> values)
    {
        var sum = 0.0;
        var correction = 0.0;
        foreach (var value in values)
        {
            var next = sum + value;
            if (Math.Abs(sum) >= Math.Abs(value))
            {
                correction += sum - next + value;
            }
            else
            {
                correction += value - next + sum;
            }

            sum = next;
        }

        if (correction != 0 && double.IsFinite(correction))
        {
            sum += correction;
        }

        return sum;
    }

    /// <summary>
    ///     The slopes from (vx, vy) that every column lo to hi reaches: per column, a = (top - vy) / d and
    ///     b = (bottom + 1 - vy) / d with d = x + 0.5 - vx; the largest min(a, b) and the least max(a, b).
    /// </summary>
    /// <returns>The range, or null when it is 1e-6 or narrower.</returns>
    /// <exception cref="InvalidDataException">The point lies on a column's center.</exception>
    private static (double Low, double High)? SlopeRange(TravelsSceneSideWallRuns runs, double vx, double vy, int lo,
        int hi)
    {
        var low = -1e9;
        var high = 1e9;
        for (var x = lo; x <= hi; x++)
        {
            var d = x + 0.5 - vx;
            if (d == 0)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"{runs.Sheet.Name}: the point ({vx}, {vy}) lies on the center of column {x}."));
            }

            var a = (runs.Top(x) - vy) / d;
            var b = (runs.Bottom(x) + 1 - vy) / d;
            low = Math.Max(low, Math.Min(a, b));
            high = Math.Min(high, Math.Max(a, b));
        }

        if (high - low > SlopeEpsilon)
        {
            return (low, high);
        }

        return null;
    }

    /// <summary>
    ///     Least squares y = a + b x over the points in order: b = (n Sxy - Sx Sy) / (n Sxx - Sx Sx),
    ///     a = (Sy - b Sx) / n, every sum compensated.
    /// </summary>
    /// <returns>(a, b).</returns>
    private static (double A, double B) FitLine(double[] xs, double[] ys)
    {
        var n = xs.Length;
        var products = new double[n];
        var squares = new double[n];
        for (var index = 0; index < n; index++)
        {
            squares[index] = xs[index] * xs[index];
            products[index] = xs[index] * ys[index];
        }

        var sx = CompensatedSum(xs);
        var sy = CompensatedSum(ys);
        var sxx = CompensatedSum(squares);
        var sxy = CompensatedSum(products);
        var b = (n * sxy - sx * sy) / (n * sxx - sx * sx);
        return ((sy - b * sx) / n, b);
    }

    /// <summary>The five best distinct points, best first, equal scores in the search's order.</summary>
    private static ImmutableArray<TravelsSceneSideWallCandidate> Leaders(List<TravelsSceneSideWallCandidate> scored)
    {
        var seen = new HashSet<(int X, int Y)>();
        var unique = new List<(TravelsSceneSideWallCandidate Candidate, int Order)>();
        for (var order = 0; order < scored.Count; order++)
        {
            var candidate = scored[order];
            if (seen.Add((candidate.X, candidate.Y)))
            {
                unique.Add((candidate, order));
            }
        }

        unique.Sort(static (left, right) =>
        {
            var byScore = right.Candidate.Score.CompareTo(left.Candidate.Score);
            if (byScore != 0)
            {
                return byScore;
            }

            return left.Order.CompareTo(right.Order);
        });
        var count = Math.Min(LeaderCount, unique.Count);
        var leaders = new TravelsSceneSideWallCandidate[count];
        for (var index = 0; index < count; index++)
        {
            leaders[index] = unique[index].Candidate;
        }

        return [.. leaders];
    }
}
