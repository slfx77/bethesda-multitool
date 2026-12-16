using System.Globalization;
using System.Numerics;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Rendering.TopDown;

/// <summary>
///     Everything a top view renders from, built once and immutable afterwards (textured 2D maps design, sections 3.1 to
///     3.6): the kept triangles in document order with their map-space corners, heights and texture coordinates, the
///     materials and decoded images, the triangles binned per finest-level tile, the per-cell table and chains of the
///     direct path when its precondition holds, and the census.
/// </summary>
/// <remarks>
///     <para>
///         <b>Document order.</b> A triangle's index is its document order: instance, node, primitive, then triangle. The
///         topmost rule breaks a height tie by tie priority, then by the earlier index, as a LESS depth test keeps the first.
///     </para>
///     <para>
///         <b>Bins (DR4).</b> Each kept triangle is listed in every finest-level tile its map-space bounding box overlaps,
///         edges included, so a finest tile tests only its own triangles; a triangle spanning a tile edge is in both tiles.
///     </para>
///     <para>
///         <b>Direct path (F5).</b> Coarser levels are defined as reductions of the finest one
///         (<see cref="TopDownImage.Reduce" />). When every kept triangle is OPAQUE, horizontal and inside one cell of the
///         adapter's grid, every cell's top surface covers the whole cell with one mapping, and every mapping is
///         cell-dihedral (an S x S image laid by one of the eight dihedral orientations across the cell, S the cell's finest
///         pixels or half of them), world-periodic (axis-aligned at a whole number of texels per finest pixel, its period's
///         sides divisible by that number) or constant (no texture), a coarse pixel lies in one cell and its value is that
///         cell's surface at the level: a texel of the image's mip chain, an entry of the level's periodic pattern, or the
///         color. That equals the reduction byte for byte, because a dihedral map carries aligned 2^k blocks to aligned 2^k
///         blocks and the reduction is symmetric in its four inputs. Any violation renders the set by reduction and is
///         counted in the census.
///     </para>
///     <para>
///         <b>Cut sets.</b> <see cref="Below" /> makes a new set of what lies strictly below a height (a dungeon storey's
///         slice) from this one, never reading a model: a triangle with every corner below the cut is kept as it is, one
///         with none is dropped, and one that straddles it is clipped against the plane at the cut and kept as the one or two
///         triangles of its part below (its material, tie priority and document order kept; its heights, texture
///         coordinates and vertex colors interpolated linearly along the cut edges, which is exact because the projection
///         is affine). The cut set shares this set's materials and decoded images (the same arrays, never copied), holds
///         its own triangles, bins and census, and recomputes its direct path; this set is left as it was.
///     </para>
/// </remarks>
internal sealed class TopDownSurfaceSet
{
    private readonly int[][] _bins;
    private readonly (Vector4 A, Vector4 B, Vector4 C)[] _colors;
    private readonly TopDownImage?[] _images;
    private readonly TopDownMaterial[] _materials;
    private readonly TopDownTriangle[] _triangles;

    /// <summary>Builds the set: the bins, then the direct path when its precondition holds.</summary>
    /// <param name="projection">The map projection the corners were computed with.</param>
    /// <param name="options">The adapter's options (ladder, cell grid).</param>
    /// <param name="triangles">The kept triangles in document order.</param>
    /// <param name="materials">The materials the triangles name.</param>
    /// <param name="images">The decoded images the materials name (null where an image did not decode).</param>
    /// <param name="colors">The vertex color triples the triangles name.</param>
    /// <param name="census">The census the builder kept; completed here.</param>
    /// <param name="cancellationToken">Cancels the build.</param>
    internal TopDownSurfaceSet(TopDownProjection projection, TopDownBuildOptions options, TopDownTriangle[] triangles,
        TopDownMaterial[] materials, TopDownImage?[] images, (Vector4 A, Vector4 B, Vector4 C)[] colors,
        TopDownCensus census, CancellationToken cancellationToken)
    {
        Projection = projection;
        Options = options;
        Ladder = options.Ladder;
        _triangles = triangles;
        _materials = materials;
        _images = images;
        _colors = colors;
        Census = census;
        MaximumReductionSteps = options.MaximumReductionSteps;
        BinPixels = Ladder.TilePixels(0);
        BinColumns = Ladder.TileColumns(0);
        BinRows = Ladder.TileRows(0);
        _bins = BuildBins(cancellationToken);
        Direct = TopDownDirectPath.TryBuild(this, options.CellGrid, cancellationToken);
        Census.DirectPath = Direct is not null;
    }

    /// <summary>The projection the corners were computed with.</summary>
    public TopDownProjection Projection { get; }

    /// <summary>
    ///     The options' bound on a coarse level's reductions (<see cref="TopDownBuildOptions.MaximumReductionSteps" />), or
    ///     null for the unbounded definition.
    /// </summary>
    public int? MaximumReductionSteps { get; }

    /// <summary>The adapter's options the set was built with (ladder, hidden sets, tie priority, cell grid).</summary>
    public TopDownBuildOptions Options { get; }

    /// <summary>The resolution ladder.</summary>
    public TopDownLevelLadder Ladder { get; }

    /// <summary>The census.</summary>
    public TopDownCensus Census { get; }

    /// <summary>How many triangles were kept.</summary>
    public int TriangleCount => _triangles.Length;

    /// <summary>The materials, by index.</summary>
    public IReadOnlyList<TopDownMaterial> Materials => _materials;

    /// <summary>Whether coarser levels render directly from the per-cell table (see the type remarks).</summary>
    public bool HasDirectPath => Direct is not null;

    /// <summary>The finest-level tile side the bins use, in pixels.</summary>
    public int BinPixels { get; }

    /// <summary>The bin columns (finest-level tile columns).</summary>
    public int BinColumns { get; }

    /// <summary>The bin rows (finest-level tile rows).</summary>
    public int BinRows { get; }

    /// <summary>The direct path, or null.</summary>
    internal TopDownDirectPath? Direct { get; }

    /// <summary>
    ///     The memory the set holds, estimated from its arrays: triangles, bins, vertex colors, images, the per-cell table
    ///     and the chains.
    /// </summary>
    public long EstimatedBytes
    {
        get
        {
            var bytes = (long)_triangles.Length * 136 + (long)_colors.Length * 48;
            foreach (var bin in _bins)
            {
                bytes += 24 + 4L * bin.Length;
            }

            foreach (var image in _images)
            {
                bytes += image?.ByteCount ?? 0;
            }

            return bytes + (Direct?.ByteCount ?? 0);
        }
    }

    /// <summary>
    ///     The memory the set's own surfaces hold, estimated from its arrays: triangles, bins and vertex colors, without the
    ///     decoded images a cut set shares with its source (<see cref="Below" />) and without the direct path.
    /// </summary>
    public long SurfaceBytes
    {
        get
        {
            var bytes = (long)_triangles.Length * 136 + (long)_colors.Length * 48;
            foreach (var bin in _bins)
            {
                bytes += 24 + 4L * bin.Length;
            }

            return bytes;
        }
    }

    /// <summary>The bytes the decoded images and the direct path's chains hold.</summary>
    public long ImageBytes
    {
        get
        {
            long bytes = 0;
            foreach (var image in _images)
            {
                bytes += image?.ByteCount ?? 0;
            }

            return bytes + (Direct?.ChainBytes ?? 0);
        }
    }

    /// <summary>One kept triangle.</summary>
    /// <param name="index">Its index, its document order.</param>
    /// <returns>The triangle.</returns>
    public ref readonly TopDownTriangle Triangle(int index)
    {
        return ref _triangles[index];
    }

    /// <summary>One decoded image, or null when it did not decode.</summary>
    /// <param name="index">The image index a material names.</param>
    /// <returns>The image.</returns>
    public TopDownImage? Image(int index)
    {
        return index >= 0 && index < _images.Length ? _images[index] : null;
    }

    /// <summary>The vertex colors a triangle names, or three whites for -1.</summary>
    /// <param name="index">The triangle's color index.</param>
    /// <returns>The colors of its three corners, linear.</returns>
    public (Vector4 A, Vector4 B, Vector4 C) Colors(int index)
    {
        return index < 0 ? (Vector4.One, Vector4.One, Vector4.One) : _colors[index];
    }

    /// <summary>The kept triangles binned to one finest-level tile, in document order.</summary>
    /// <param name="column">The tile column.</param>
    /// <param name="row">The tile row.</param>
    /// <returns>The triangle indices.</returns>
    public IReadOnlyList<int> TrianglesInTile(int column, int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, BinColumns);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, BinRows);
        return _bins[row * BinColumns + column];
    }

    /// <summary>
    ///     The kept triangles a finest-level pixel rectangle can show: those binned to every tile it overlaps, each once, in
    ///     document order.
    /// </summary>
    /// <param name="x">The rectangle's first column at the finest level.</param>
    /// <param name="y">The rectangle's first row.</param>
    /// <param name="width">Its width in pixels.</param>
    /// <param name="height">Its height in pixels.</param>
    /// <returns>The triangle indices.</returns>
    public int[] TrianglesIn(int x, int y, int width, int height)
    {
        var columnFirst = Math.Clamp(FloorDivide(x, BinPixels), 0, BinColumns - 1);
        var columnLast = Math.Clamp(FloorDivide(x + width - 1, BinPixels), 0, BinColumns - 1);
        var rowFirst = Math.Clamp(FloorDivide(y, BinPixels), 0, BinRows - 1);
        var rowLast = Math.Clamp(FloorDivide(y + height - 1, BinPixels), 0, BinRows - 1);
        if (columnFirst == columnLast && rowFirst == rowLast)
        {
            return _bins[rowFirst * BinColumns + columnFirst];
        }

        var seen = new HashSet<int>();
        for (var row = rowFirst; row <= rowLast; row++)
        {
            for (var column = columnFirst; column <= columnLast; column++)
            {
                seen.UnionWith(_bins[row * BinColumns + column]);
            }
        }

        var indices = new int[seen.Count];
        seen.CopyTo(indices);
        Array.Sort(indices);
        return indices;
    }

    /// <summary>
    ///     The topmost kept triangle at a map point, by the rule the finest level paints with: highest wins, then the higher
    ///     tie priority, then the earlier triangle; a MASK texel below its cutoff is a hole. Null where no surface lies.
    /// </summary>
    /// <param name="point">The map point.</param>
    /// <returns>The hit, or null.</returns>
    public TopDownHit? TopAt(MapPoint point)
    {
        var density = Ladder.FinestPixelsPerUnit;
        var pixelX = (point.X - Ladder.Origin.X) * density;
        var pixelY = (point.Y - Ladder.Origin.Y) * density;
        if (!double.IsFinite(pixelX) || !double.IsFinite(pixelY))
        {
            return null;
        }

        var column = Math.Clamp((int)Math.Floor(pixelX / BinPixels), 0, BinColumns - 1);
        var row = Math.Clamp((int)Math.Floor(pixelY / BinPixels), 0, BinRows - 1);
        var best = -1;
        var bestHeight = double.NegativeInfinity;
        var bestPriority = int.MinValue;
        foreach (var index in _bins[row * BinColumns + column])
        {
            ref readonly var triangle = ref _triangles[index];
            if (!triangle.Covers(point.X, point.Y, out var w0, out var w1, out var w2))
            {
                continue;
            }

            var height = w0 * triangle.H0 + w1 * triangle.H1 + w2 * triangle.H2;
            if (best >= 0 && !TopDownRasterizer.Beats(height, triangle.TiePriority, bestHeight, bestPriority))
            {
                continue;
            }

            var material = _materials[triangle.Material];
            if (material.AlphaMode == SceneAlphaMode.Mask &&
                TopDownRasterizer.MaskAlpha(this, triangle, material, w0, w1, w2) < material.AlphaCutoff)
            {
                continue;
            }

            best = index;
            bestHeight = height;
            bestPriority = triangle.TiePriority;
        }

        return best < 0
            ? null
            : new TopDownHit(best, _materials[_triangles[best].Material].Name, bestHeight, bestPriority);
    }

    /// <summary>
    ///     A new set of what lies strictly below a height (see the type remarks): every triangle of this set in document
    ///     order kept, dropped or clipped against the plane at <paramref name="maximumHeight" />.
    /// </summary>
    /// <param name="maximumHeight">
    ///     The cut, in document units along the projection's up direction (as <see cref="TopDownTriangle.H0" /> holds
    ///     them).
    /// </param>
    /// <param name="cancellationToken">Cancels the cut.</param>
    /// <returns>The cut set, sharing this set's materials and images.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The cut is not a number.</exception>
    internal TopDownSurfaceSet Below(double maximumHeight, CancellationToken cancellationToken = default)
    {
        if (double.IsNaN(maximumHeight))
        {
            throw new ArgumentOutOfRangeException(nameof(maximumHeight), "The cut height must be a number.");
        }

        var census = Census.CopyForCut();
        var kept = new List<TopDownTriangle>(_triangles.Length);
        var added = new List<(Vector4 A, Vector4 B, Vector4 C)>();
        var corners = new TopDownCutCorner[4];
        for (var index = 0; index < _triangles.Length; index++)
        {
            if ((index & 0xFFF) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var triangle = _triangles[index];
            var below = (triangle.H0 < maximumHeight ? 1 : 0) + (triangle.H1 < maximumHeight ? 1 : 0) +
                        (triangle.H2 < maximumHeight ? 1 : 0);
            if (below == 3)
            {
                Keep(triangle, kept, census);
                continue;
            }

            if (below == 0)
            {
                census.TrianglesAboveCut++;
                continue;
            }

            census.TrianglesClipped++;
            var count = Clip(triangle, maximumHeight, corners);
            for (var corner = 1; corner + 1 < count; corner++)
            {
                var piece = Piece(triangle, corners[0], corners[corner], corners[corner + 1], added);
                if (Math.Abs(piece.DoubleArea) > 0)
                {
                    Keep(piece, kept, census);
                }
            }
        }

        (Vector4 A, Vector4 B, Vector4 C)[] colors = added.Count == 0 ? _colors : [.. _colors, .. added];
        return new TopDownSurfaceSet(Projection, Options, [.. kept], _materials, _images, colors, census,
            cancellationToken);
    }

    /// <summary>
    ///     Whether a triangle's map bounding box leaves a ladder's bounds on any side
    ///     (<see cref="TopDownCensus.TrianglesOutsideLadder" />).
    /// </summary>
    /// <param name="triangle">The triangle.</param>
    /// <param name="ladder">The ladder.</param>
    /// <returns>True when any corner lies outside the ladder's rectangle.</returns>
    internal static bool LeavesLadder(in TopDownTriangle triangle, TopDownLevelLadder ladder)
    {
        ArgumentNullException.ThrowIfNull(ladder);
        var origin = ladder.Origin;
        return triangle.MinX < origin.X || triangle.MaxX > origin.X + ladder.Width || triangle.MinY < origin.Y ||
               triangle.MaxY > origin.Y + ladder.Height;
    }

    /// <summary>Floor division for a possibly negative pixel index.</summary>
    internal static int FloorDivide(int value, int divisor)
    {
        var quotient = value / divisor;
        return value % divisor != 0 && value < 0 ? quotient - 1 : quotient;
    }

    private int[][] BuildBins(CancellationToken cancellationToken)
    {
        var lists = new List<int>?[BinColumns * BinRows];
        var density = Ladder.FinestPixelsPerUnit;
        for (var index = 0; index < _triangles.Length; index++)
        {
            if ((index & 0xFFF) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            ref readonly var triangle = ref _triangles[index];
            var columnFirst = BinIndex((triangle.MinX - Ladder.Origin.X) * density, BinColumns);
            var columnLast = BinIndex((triangle.MaxX - Ladder.Origin.X) * density, BinColumns);
            var rowFirst = BinIndex((triangle.MinY - Ladder.Origin.Y) * density, BinRows);
            var rowLast = BinIndex((triangle.MaxY - Ladder.Origin.Y) * density, BinRows);
            for (var row = rowFirst; row <= rowLast; row++)
            {
                for (var column = columnFirst; column <= columnLast; column++)
                {
                    var slot = row * BinColumns + column;
                    var list = lists[slot];
                    if (list is null)
                    {
                        list = [];
                        lists[slot] = list;
                    }

                    list.Add(index);
                }
            }
        }

        var bins = new int[lists.Length][];
        for (var slot = 0; slot < lists.Length; slot++)
        {
            bins[slot] = lists[slot]?.ToArray() ?? [];
        }

        return bins;
    }

    /// <summary>Adds a triangle to a cut set's list and counts it as the builder counts a kept triangle.</summary>
    private void Keep(in TopDownTriangle triangle, List<TopDownTriangle> kept, TopDownCensus census)
    {
        var material = _materials[triangle.Material];
        var image = material.Image >= 0 && material.Image < _images.Length ? _images[material.Image] : null;
        if (TopDownRasterizer.IsMinified(triangle, image, Ladder.FinestPixelsPerUnit))
        {
            census.MinifiedTriangles++;
        }

        if (LeavesLadder(triangle, Ladder))
        {
            if (triangle.LaidBillboard)
            {
                census.LaidBillboardTrianglesOutsideLadder++;
            }
            else
            {
                census.TrianglesOutsideLadder++;
            }
        }

        kept.Add(triangle);
        census.TrianglesKept++;
        census.Material(material.Name).Triangles++;
    }

    /// <summary>
    ///     Clips a triangle against the plane at a height (Sutherland-Hodgman over its three edges in stored order), keeping
    ///     the part below: three or four corners in the triangle's own winding.
    /// </summary>
    private int Clip(in TopDownTriangle triangle, double cut, TopDownCutCorner[] output)
    {
        var (colorA, colorB, colorC) = Colors(triangle.Colors);
        var a = new TopDownCutCorner(triangle.X0, triangle.Y0, triangle.H0, triangle.U0, triangle.V0, colorA);
        var b = new TopDownCutCorner(triangle.X1, triangle.Y1, triangle.H1, triangle.U1, triangle.V1, colorB);
        var c = new TopDownCutCorner(triangle.X2, triangle.Y2, triangle.H2, triangle.U2, triangle.V2, colorC);
        var count = 0;
        ClipEdge(a, b, cut, output, ref count);
        ClipEdge(b, c, cut, output, ref count);
        ClipEdge(c, a, cut, output, ref count);
        return count;
    }

    /// <summary>One edge of the clip: its start when below the cut, then the crossing when the edge crosses the cut.</summary>
    private static void ClipEdge(in TopDownCutCorner from, in TopDownCutCorner to, double cut, TopDownCutCorner[] output, ref int count)
    {
        var fromBelow = from.H < cut;
        if (fromBelow)
        {
            output[count++] = from;
        }

        if (fromBelow == (to.H < cut))
        {
            return;
        }

        var s = (cut - from.H) / (to.H - from.H);
        output[count++] = new TopDownCutCorner(from.X + s * (to.X - from.X), from.Y + s * (to.Y - from.Y), cut,
            from.U + s * (to.U - from.U), from.V + s * (to.V - from.V), Vector4.Lerp(from.Color, to.Color, (float)s));
    }

    /// <summary>
    ///     One triangle of a clipped part: the source's material, tie priority and laid-billboard mark, its corners'
    ///     values, and, when the source names vertex colors, a new color triple appended after this set's (index
    ///     <c>_colors.Length + n</c>).
    /// </summary>
    private TopDownTriangle Piece(in TopDownTriangle source, in TopDownCutCorner a, in TopDownCutCorner b, in TopDownCutCorner c,
        List<(Vector4 A, Vector4 B, Vector4 C)> added)
    {
        var colors = -1;
        if (source.Colors >= 0)
        {
            colors = _colors.Length + added.Count;
            added.Add((a.Color, b.Color, c.Color));
        }

        return new TopDownTriangle(a.X, a.Y, b.X, b.Y, c.X, c.Y, a.H, b.H, c.H, a.U, a.V, b.U, b.V, c.U, c.V,
            source.Material, colors, source.TiePriority, source.LaidBillboard);
    }

    private int BinIndex(double pixel, int count)
    {
        if (!double.IsFinite(pixel))
        {
            return pixel > 0 ? count - 1 : 0;
        }

        return (int)Math.Clamp(Math.Floor(pixel / BinPixels), 0, count - 1);
    }
}

/// <summary>One kept triangle of a top view: map-space corners, heights and texture coordinates, in document order.</summary>
/// <param name="X0">Corner 0's map x.</param>
/// <param name="Y0">Corner 0's map y.</param>
/// <param name="X1">Corner 1's map x.</param>
/// <param name="Y1">Corner 1's map y.</param>
/// <param name="X2">Corner 2's map x.</param>
/// <param name="Y2">Corner 2's map y.</param>
/// <param name="H0">Corner 0's height.</param>
/// <param name="H1">Corner 1's height.</param>
/// <param name="H2">Corner 2's height.</param>
/// <param name="U0">Corner 0's texture u, after the binding's transform.</param>
/// <param name="V0">Corner 0's texture v.</param>
/// <param name="U1">Corner 1's texture u.</param>
/// <param name="V1">Corner 1's texture v.</param>
/// <param name="U2">Corner 2's texture u.</param>
/// <param name="V2">Corner 2's texture v.</param>
/// <param name="Material">The material index.</param>
/// <param name="Colors">The vertex color index, -1 for white corners.</param>
/// <param name="TiePriority">The tie priority, higher winning an equal height.</param>
/// <param name="LaidBillboard">
///     Whether the triangle is a billboard's, laid flat by the adapter
///     (<see cref="TopDownBuildOptions.LayBillboard" />); only the outside-the-ladder counts read it
///     (<see cref="TopDownCensus.LaidBillboardTrianglesOutsideLadder" />).
/// </param>
internal readonly record struct TopDownTriangle(
    double X0,
    double Y0,
    double X1,
    double Y1,
    double X2,
    double Y2,
    double H0,
    double H1,
    double H2,
    double U0,
    double V0,
    double U1,
    double V1,
    double U2,
    double V2,
    int Material,
    int Colors,
    int TiePriority,
    bool LaidBillboard = false)
{
    /// <summary>The barycentric tolerance a point on an edge is covered within (against cracks).</summary>
    public const double EdgeTolerance = 1e-7;

    /// <summary>The smallest map x of the corners.</summary>
    public double MinX => Math.Min(X0, Math.Min(X1, X2));

    /// <summary>The largest map x of the corners.</summary>
    public double MaxX => Math.Max(X0, Math.Max(X1, X2));

    /// <summary>The smallest map y of the corners.</summary>
    public double MinY => Math.Min(Y0, Math.Min(Y1, Y2));

    /// <summary>The largest map y of the corners.</summary>
    public double MaxY => Math.Max(Y0, Math.Max(Y1, Y2));

    /// <summary>Twice the signed map-space area.</summary>
    public double DoubleArea => (X1 - X0) * (Y2 - Y0) - (Y1 - Y0) * (X2 - X0);

    /// <summary>Whether the three corners lie at one height (within the rasterizer's height tolerance).</summary>
    public bool IsHorizontal => Math.Abs(H0 - H1) <= TopDownRasterizer.HeightTolerance &&
                                Math.Abs(H1 - H2) <= TopDownRasterizer.HeightTolerance;

    /// <summary>Whether a map point lies inside, edges included within <see cref="EdgeTolerance" />, and its barycentrics.</summary>
    /// <param name="x">The point's map x.</param>
    /// <param name="y">The point's map y.</param>
    /// <param name="w0">Corner 0's weight.</param>
    /// <param name="w1">Corner 1's weight.</param>
    /// <param name="w2">Corner 2's weight.</param>
    /// <returns>True when covered.</returns>
    public bool Covers(double x, double y, out double w0, out double w1, out double w2)
    {
        var area = DoubleArea;
        w0 = 0;
        w1 = 0;
        w2 = 0;
        if (!(Math.Abs(area) > 0))
        {
            return false;
        }

        w0 = ((X1 - x) * (Y2 - y) - (Y1 - y) * (X2 - x)) / area;
        w1 = ((X2 - x) * (Y0 - y) - (Y2 - y) * (X0 - x)) / area;
        w2 = 1 - w0 - w1;
        return w0 >= -EdgeTolerance && w1 >= -EdgeTolerance && w2 >= -EdgeTolerance;
    }

    /// <summary>
    ///     The triangle's affine texture map: texture u and v per map unit along x and y, from its corners (zero for a
    ///     triangle with no map-space area).
    /// </summary>
    /// <returns>du/dx, du/dy, dv/dx and dv/dy.</returns>
    public (double DuDx, double DuDy, double DvDx, double DvDy) Gradients()
    {
        var area = DoubleArea;
        if (!(Math.Abs(area) > 0))
        {
            return (0, 0, 0, 0);
        }

        var duDx = ((U1 - U0) * (Y2 - Y0) - (U2 - U0) * (Y1 - Y0)) / area;
        var duDy = ((U2 - U0) * (X1 - X0) - (U1 - U0) * (X2 - X0)) / area;
        var dvDx = ((V1 - V0) * (Y2 - Y0) - (V2 - V0) * (Y1 - Y0)) / area;
        var dvDy = ((V2 - V0) * (X1 - X0) - (V1 - V0) * (X2 - X0)) / area;
        return (duDx, duDy, dvDx, dvDy);
    }

    /// <summary>The texture coordinates the affine map gives a map point, which may lie outside the triangle.</summary>
    /// <param name="x">The map x.</param>
    /// <param name="y">The map y.</param>
    /// <returns>u and v.</returns>
    public (double U, double V) TextureAt(double x, double y)
    {
        var (duDx, duDy, dvDx, dvDy) = Gradients();
        return (U0 + duDx * (x - X0) + duDy * (y - Y0), V0 + dvDx * (x - X0) + dvDy * (y - Y0));
    }
}

/// <summary>One corner of a clipped triangle (<see cref="TopDownSurfaceSet.Below" />): map point, height, texture, color.</summary>
/// <param name="X">The map x.</param>
/// <param name="Y">The map y.</param>
/// <param name="H">The height.</param>
/// <param name="U">The texture u.</param>
/// <param name="V">The texture v.</param>
/// <param name="Color">The vertex color, linear.</param>
internal readonly record struct TopDownCutCorner(double X, double Y, double H, double U, double V, Vector4 Color);

/// <summary>The topmost surface at a map point (<see cref="TopDownSurfaceSet.TopAt" />).</summary>
/// <param name="Triangle">The triangle's index, its document order.</param>
/// <param name="Material">Its material's name.</param>
/// <param name="Height">Its height at the point.</param>
/// <param name="TiePriority">Its tie priority.</param>
internal readonly record struct TopDownHit(int Triangle, string Material, double Height, int TiePriority);

/// <summary>How a material routes vertex color, as the 3D view routes it.</summary>
/// <param name="Rgb">Whether vertex RGB multiplies the base color (glTF COLOR_0; a render state may route it elsewhere).</param>
/// <param name="Alpha">Whether vertex alpha multiplies the opacity.</param>
/// <param name="Scale">Per-component multipliers applied to the vertex color first.</param>
internal readonly record struct TopDownVertexColors(bool Rgb, bool Alpha, Vector4 Scale)
{
    /// <summary>glTF's rule: COLOR_0 multiplies the base color, alpha included.</summary>
    public static TopDownVertexColors Gltf => new(true, true, Vector4.One);
}

/// <summary>
///     Light that a game multiplies into a surface's stored texel bytes, as fixed-function texture stages do: no sRGB
///     decoding, and a product past white stays white. With it a triangle's corner colors are read another way.
/// </summary>
/// <param name="Image">
///     The set image that holds the light, or -1. With one, a corner color's X and Y are a coordinate in it and the
///     light at a pixel is the picture there (<see cref="TopDownImage.Lit" />); without one, X, Y and Z are the light
///     itself. W is the vertex alpha either way.
/// </param>
/// <param name="Scale">What texel and light are multiplied by, per channel.</param>
/// <param name="TextureAlpha">Whether the texel's alpha counts; without it a texel is opaque.</param>
internal readonly record struct TopDownDisplayLight(int Image, Vector3 Scale, bool TextureAlpha);

/// <summary>
///     One material as a top view paints it: base color only, no lighting (design section 3.3), unless its game bakes
///     light into pictures or corners (<see cref="Light" />).
/// </summary>
internal sealed class TopDownMaterial
{
    private readonly bool _unitRgb;

    /// <summary>Creates a material.</summary>
    /// <param name="name">The scene material's name.</param>
    /// <param name="alphaMode">Its alpha mode.</param>
    /// <param name="alphaCutoff">Its MASK cutoff.</param>
    /// <param name="baseColor">Its base color factor, linear RGBA.</param>
    /// <param name="image">The set image its base texture reads, or -1 for none.</param>
    /// <param name="wrapU">The base texture's horizontal wrap.</param>
    /// <param name="wrapV">The base texture's vertical wrap.</param>
    /// <param name="doubleSided">Whether the material is double-sided.</param>
    /// <param name="vertexColors">How vertex color reaches the base color.</param>
    public TopDownMaterial(string name, SceneAlphaMode alphaMode, float alphaCutoff, Vector4 baseColor, int image,
        SceneTextureWrap wrapU, SceneTextureWrap wrapV, bool doubleSided, TopDownVertexColors vertexColors)
    {
        ArgumentNullException.ThrowIfNull(name);
        Name = name;
        AlphaMode = alphaMode;
        AlphaCutoff = alphaCutoff;
        BaseColor = baseColor;
        Image = image;
        WrapU = wrapU;
        WrapV = wrapV;
        DoubleSided = doubleSided;
        VertexColors = vertexColors;
        _unitRgb = new Vector3(baseColor.X, baseColor.Y, baseColor.Z).Equals(Vector3.One);
    }

    /// <summary>The scene material's name.</summary>
    public string Name { get; }

    /// <summary>The alpha mode.</summary>
    public SceneAlphaMode AlphaMode { get; }

    /// <summary>The MASK cutoff.</summary>
    public float AlphaCutoff { get; }

    /// <summary>The base color factor, linear RGBA.</summary>
    public Vector4 BaseColor { get; }

    /// <summary>The set image the base texture reads, or -1 for none.</summary>
    public int Image { get; }

    /// <summary>The base texture's horizontal wrap.</summary>
    public SceneTextureWrap WrapU { get; }

    /// <summary>The base texture's vertical wrap.</summary>
    public SceneTextureWrap WrapV { get; }

    /// <summary>Whether the material is double-sided.</summary>
    public bool DoubleSided { get; }

    /// <summary>How vertex color reaches the base color.</summary>
    public TopDownVertexColors VertexColors { get; }

    /// <summary>The base texture binding's coordinate transform (row-vector UV), or null for identity.</summary>
    public Matrix3x2? TextureTransform { get; init; }

    /// <summary>
    ///     The baked light, or null for the glTF rule. With it the RGB of <see cref="BaseColor" /> and of
    ///     <see cref="VertexColors" /> are not read; their alphas are.
    /// </summary>
    public TopDownDisplayLight? Light { get; init; }

    /// <summary>
    ///     Shades one straight texel (packed R | G &lt;&lt; 8 | B &lt;&lt; 16 | A &lt;&lt; 24; white for a material
    ///     without a texture) as glTF defines base color: SrgbToLinear(texel) x factor x vertex color, re-encoded to sRGB;
    ///     the texel bytes pass through untouched when factor and vertex color are white. An OPAQUE material's alpha is 1
    ///     whatever the texel holds.
    /// </summary>
    /// <param name="texel">The texel.</param>
    /// <param name="color">The interpolated vertex color, linear; with <see cref="Light" />, the stored light.</param>
    /// <returns>The straight color bytes and the alpha, 0 to 1.</returns>
    public (byte R, byte G, byte B, double Alpha) Shade(uint texel, Vector4 color)
    {
        var r = (byte)texel;
        var g = (byte)(texel >> 8);
        var b = (byte)(texel >> 16);
        var a = (byte)(texel >> 24);
        var vertex = VertexColors.Rgb ? color * VertexColors.Scale : Vector4.One;
        double alpha = 1;
        if (AlphaMode != SceneAlphaMode.Opaque)
        {
            var vertexAlpha = VertexColors.Alpha ? (double)color.W * VertexColors.Scale.W : 1;
            var texelAlpha = Light is { TextureAlpha: false } ? 1 : a / 255.0;
            alpha = texelAlpha * BaseColor.W * vertexAlpha;
        }

        if (Light is { } light)
        {
            return (TopDownImage.RoundToByte(r * (double)light.Scale.X * color.X),
                TopDownImage.RoundToByte(g * (double)light.Scale.Y * color.Y),
                TopDownImage.RoundToByte(b * (double)light.Scale.Z * color.Z), alpha);
        }

        if (_unitRgb && new Vector3(vertex.X, vertex.Y, vertex.Z).Equals(Vector3.One))
        {
            return (r, g, b, alpha);
        }

        return (TopDownImage.LinearToSrgb(TopDownImage.SrgbToLinear(r) * BaseColor.X * vertex.X),
            TopDownImage.LinearToSrgb(TopDownImage.SrgbToLinear(g) * BaseColor.Y * vertex.Y),
            TopDownImage.LinearToSrgb(TopDownImage.SrgbToLinear(b) * BaseColor.Z * vertex.Z), alpha);
    }
}

/// <summary>What a cell of the direct path shows.</summary>
internal enum TopDownCellKind : byte
{
    /// <summary>No surface: alpha 0.</summary>
    Empty,

    /// <summary>One color (a material without a texture).</summary>
    Constant,

    /// <summary>An image laid across the cell by one of the eight dihedral orientations.</summary>
    Dihedral,

    /// <summary>A world-mapped periodic image.</summary>
    Periodic
}

/// <summary>One cell of the direct path's table.</summary>
/// <param name="Kind">What the cell shows.</param>
/// <param name="Chain">The mip chain (dihedral) or pattern ladder (periodic), or -1.</param>
/// <param name="Orientation">The dihedral orientation: bit 0 swap, bit 1 flip columns, bit 2 flip rows.</param>
/// <param name="Color">The constant color, premultiplied, packed.</param>
/// <param name="Material">The top surface's material index, or -1 for an empty cell.</param>
internal readonly record struct TopDownCell(TopDownCellKind Kind, int Chain, int Orientation, uint Color, int Material);

/// <summary>A ladder of premultiplied levels: a dihedral image's mip chain or a periodic pattern per level.</summary>
internal sealed class TopDownChain
{
    /// <summary>Creates a chain.</summary>
    /// <param name="levels">The levels' pixels, premultiplied RGBA8.</param>
    /// <param name="widths">The levels' widths.</param>
    /// <param name="heights">The levels' heights.</param>
    /// <param name="shift">For a dihedral chain, log2 of the cell's finest pixels over the image's side (0 or 1).</param>
    public TopDownChain(List<byte[]> levels, List<int> widths, List<int> heights, int shift)
    {
        Levels = levels;
        Widths = widths;
        Heights = heights;
        Shift = shift;
    }

    /// <summary>The levels' pixels.</summary>
    public IReadOnlyList<byte[]> Levels { get; }

    /// <summary>The levels' widths.</summary>
    public IReadOnlyList<int> Widths { get; }

    /// <summary>The levels' heights.</summary>
    public IReadOnlyList<int> Heights { get; }

    /// <summary>For a dihedral chain, log2 of the cell's finest pixels over the image's side.</summary>
    public int Shift { get; }

    /// <summary>The bytes the chain holds.</summary>
    public long ByteCount => Levels.Sum(static level => (long)level.Length);

    /// <summary>One pixel of one level, packed.</summary>
    /// <param name="level">The level.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The pixel.</returns>
    public uint Pixel(int level, int x, int y)
    {
        var pixels = Levels[level];
        var offset = (y * Widths[level] + x) * 4;
        return pixels[offset] | ((uint)pixels[offset + 1] << 8) | ((uint)pixels[offset + 2] << 16) |
               ((uint)pixels[offset + 3] << 24);
    }
}

/// <summary>
///     The direct path of a cell-aligned surface set (see <see cref="TopDownSurfaceSet" />'s remarks): the per-cell table
///     and the chains, built eagerly with the set and never changed, so any worker may read them.
/// </summary>
internal sealed class TopDownDirectPath
{
    private readonly TopDownCell[] _cells;
    private readonly List<TopDownChain> _chains;

    private TopDownDirectPath(TopDownCellGrid grid, int cellPixels, TopDownCell[] cells, List<TopDownChain> chains)
    {
        Grid = grid;
        CellPixels = cellPixels;
        _cells = cells;
        _chains = chains;
    }

    /// <summary>The cell grid.</summary>
    public TopDownCellGrid Grid { get; }

    /// <summary>A cell's side in finest-level pixels, a power of two.</summary>
    public int CellPixels { get; }

    /// <summary>The bytes the table and the chains hold.</summary>
    public long ByteCount => (long)_cells.Length * 24 + ChainBytes;

    /// <summary>The bytes the chains hold.</summary>
    public long ChainBytes => _chains.Sum(static chain => chain.ByteCount);

    /// <summary>One cell's entry.</summary>
    /// <param name="column">The cell column.</param>
    /// <param name="row">The cell row.</param>
    /// <returns>The entry; an empty one outside the grid.</returns>
    public TopDownCell Cell(int column, int row)
    {
        if (column < 0 || row < 0 || column >= Grid.Columns || row >= Grid.Rows)
        {
            return default;
        }

        return _cells[row * Grid.Columns + column];
    }

    /// <summary>The value of a level's pixel (see the type remarks), premultiplied, packed.</summary>
    /// <param name="level">The level.</param>
    /// <param name="x">The pixel column from the ladder's origin.</param>
    /// <param name="y">The pixel row from the ladder's origin.</param>
    /// <returns>The pixel.</returns>
    public uint Value(int level, int x, int y)
    {
        var cellPixels = CellPixels >> level;
        var column = TopDownSurfaceSet.FloorDivide(x, cellPixels);
        var row = TopDownSurfaceSet.FloorDivide(y, cellPixels);
        var cell = Cell(column, row);
        switch (cell.Kind)
        {
            case TopDownCellKind.Constant:
                return cell.Color;
            case TopDownCellKind.Dihedral:
            {
                var chain = _chains[cell.Chain];
                var localX = x - column * cellPixels;
                var localY = y - row * cellPixels;
                int mip;
                int size;
                if (level <= chain.Shift)
                {
                    // Each texel spans 2^(shift - level) pixels: the base image, read at the pixel's texel.
                    mip = 0;
                    size = chain.Widths[0];
                    localX >>= chain.Shift - level;
                    localY >>= chain.Shift - level;
                }
                else
                {
                    mip = level - chain.Shift;
                    size = chain.Widths[mip];
                }

                var (texelX, texelY) = Orient(localX, localY, size, cell.Orientation);
                return chain.Pixel(mip, texelX, texelY);
            }

            case TopDownCellKind.Periodic:
            {
                var chain = _chains[cell.Chain];
                var width = chain.Widths[level];
                var height = chain.Heights[level];
                return chain.Pixel(level, ((x % width) + width) % width, ((y % height) + height) % height);
            }

            default:
                return 0;
        }
    }

    /// <summary>
    ///     A dihedral orientation applied to a cell-local position (a column along map x, a row along map y) on an n x n
    ///     image: swap the axes (bit 0), then mirror the column (bit 1) and the row (bit 2).
    /// </summary>
    /// <param name="column">The cell-local column.</param>
    /// <param name="row">The cell-local row.</param>
    /// <param name="size">The image's side at the read level.</param>
    /// <param name="orientation">The orientation bits.</param>
    /// <returns>The texel.</returns>
    public static (int X, int Y) Orient(int column, int row, int size, int orientation)
    {
        var (u, v) = (orientation & 1) != 0 ? (row, column) : (column, row);
        if ((orientation & 2) != 0)
        {
            u = size - 1 - u;
        }

        if ((orientation & 4) != 0)
        {
            v = size - 1 - v;
        }

        return (u, v);
    }

    /// <summary>
    ///     Builds the direct path of a set when its precondition holds (see <see cref="TopDownSurfaceSet" />'s remarks), and
    ///     records in the census why it does not otherwise.
    /// </summary>
    /// <param name="set">The set, its triangles, materials, images and ladder complete.</param>
    /// <param name="grid">The adapter's cell grid, or null.</param>
    /// <param name="cancellationToken">Cancels the build.</param>
    /// <returns>The direct path, or null.</returns>
    internal static TopDownDirectPath? TryBuild(TopDownSurfaceSet set, TopDownCellGrid? grid,
        CancellationToken cancellationToken)
    {
        var census = set.Census;
        if (grid is not { } cells)
        {
            census.DirectPathReason = "the adapter declares no cell grid";
            return null;
        }

        var ladder = set.Ladder;
        var cellPixelsExact = cells.CellSize * ladder.FinestPixelsPerUnit;
        var cellPixels = (int)Math.Round(cellPixelsExact);
        if (cells.Columns <= 0 || cells.Rows <= 0 || !cells.Origin.Equals(ladder.Origin) ||
            Math.Abs(cellPixelsExact - cellPixels) > 1e-9 || !TopDownLevelLadder.IsPowerOfTwo(cellPixels) ||
            cellPixels < (1 << (ladder.LevelCount - 1)))
        {
            census.DirectPathReason = string.Create(CultureInfo.InvariantCulture,
                $"the cell grid ({cells.Columns} x {cells.Rows} cells of {cells.CellSize} units from ({cells.Origin.X}, " +
                $"{cells.Origin.Y})) is not aligned with the ladder's power-of-two pixels down to one a cell");
            return null;
        }

        var byCell = new List<int>?[cells.Columns * cells.Rows];
        for (var index = 0; index < set.TriangleCount; index++)
        {
            if ((index & 0xFFF) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            ref readonly var triangle = ref set.Triangle(index);
            var reason = PlaceInCell(set, triangle, cells, out var slot);
            if (reason is not null)
            {
                census.Violate(reason);
                continue;
            }

            var list = byCell[slot];
            if (list is null)
            {
                list = [];
                byCell[slot] = list;
            }

            list.Add(index);
        }

        if (census.DirectPathViolations > 0)
        {
            return null;
        }

        var builder = new ChainBuilder(set, cells, cellPixels);
        var table = new TopDownCell[byCell.Length];
        for (var slot = 0; slot < byCell.Length; slot++)
        {
            if ((slot & 0xFF) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            if (byCell[slot] is not { } list)
            {
                continue;
            }

            var (cell, reason) = builder.Classify(list, slot % cells.Columns, slot / cells.Columns);
            if (reason is not null)
            {
                census.Violate(reason);
                continue;
            }

            table[slot] = cell;
            census.Material(set.Materials[cell.Material].Name).TopCells++;
        }

        if (census.DirectPathViolations > 0)
        {
            foreach (var material in census.Materials.Values)
            {
                material.TopCells = 0;
            }

            return null;
        }

        census.DirectPathReason = null;
        return new TopDownDirectPath(cells, cellPixels, table, builder.Chains);
    }

    /// <summary>Why a triangle breaks the precondition on its own, or null with its cell's slot.</summary>
    private static string? PlaceInCell(TopDownSurfaceSet set, in TopDownTriangle triangle, TopDownCellGrid cells,
        out int slot)
    {
        slot = -1;
        var material = set.Materials[triangle.Material];
        if (material.AlphaMode != SceneAlphaMode.Opaque)
        {
            return "a surface is not OPAQUE (MASK or BLEND)";
        }

        if (material.Light is not null)
        {
            return "a surface is lit by a picture or by its corners";
        }

        if (!triangle.IsHorizontal)
        {
            return "a surface is not horizontal";
        }

        var centerX = (triangle.X0 + triangle.X1 + triangle.X2) / 3;
        var centerY = (triangle.Y0 + triangle.Y1 + triangle.Y2) / 3;
        var column = (int)Math.Floor((centerX - cells.Origin.X) / cells.CellSize);
        var row = (int)Math.Floor((centerY - cells.Origin.Y) / cells.CellSize);
        if (column < 0 || row < 0 || column >= cells.Columns || row >= cells.Rows)
        {
            return "a surface lies outside the cell grid";
        }

        var tolerance = 1e-9 * cells.CellSize;
        var left = cells.Origin.X + column * cells.CellSize;
        var top = cells.Origin.Y + row * cells.CellSize;
        if (triangle.MinX < left - tolerance || triangle.MaxX > left + cells.CellSize + tolerance ||
            triangle.MinY < top - tolerance || triangle.MaxY > top + cells.CellSize + tolerance)
        {
            return "a surface spans more than one cell";
        }

        slot = row * cells.Columns + column;
        return null;
    }

    /// <summary>Classifies cells and builds their chains, sharing a chain among cells with one image and shading.</summary>
    private sealed class ChainBuilder(TopDownSurfaceSet set, TopDownCellGrid cells, int cellPixels)
    {
        /// <summary>
        ///     The relative tolerance of a mapping's gradients: stored texture coordinates are single precision, so a
        ///     gradient taken from one cell's corners is good to about 1e-5 far from the origin.
        /// </summary>
        private const double GradientTolerance = 1e-4;

        private readonly Dictionary<string, int> _keys = new(StringComparer.Ordinal);

        public List<TopDownChain> Chains { get; } = [];

        /// <summary>The cell's top surface as a table entry, or why it breaks the precondition.</summary>
        public (TopDownCell Cell, string? Reason) Classify(List<int> triangles, int column, int row)
        {
            var top = triangles[0];
            foreach (var index in triangles)
            {
                ref readonly var candidate = ref set.Triangle(index);
                ref readonly var best = ref set.Triangle(top);
                if (TopDownRasterizer.Beats(candidate.H0, candidate.TiePriority, best.H0, best.TiePriority))
                {
                    top = index;
                }
            }

            ref readonly var surface = ref set.Triangle(top);
            TopDownCell? cell = null;
            double area = 0;
            foreach (var index in triangles)
            {
                ref readonly var triangle = ref set.Triangle(index);
                if (Math.Abs(triangle.H0 - surface.H0) > TopDownRasterizer.HeightTolerance ||
                    triangle.TiePriority != surface.TiePriority)
                {
                    continue;
                }

                var (entry, reason) = Entry(triangle, column, row);
                if (reason is not null)
                {
                    return (default, reason);
                }

                if (cell is { } first && first != entry)
                {
                    return (default, "two surfaces tie at the top of a cell");
                }

                cell = entry;
                area += Math.Abs(triangle.DoubleArea) / 2;
            }

            var cellArea = cells.CellSize * cells.CellSize;
            if (cell is not { } result || Math.Abs(area - cellArea) > 1e-6 * cellArea)
            {
                return (default, "a cell's top surface does not cover the whole cell");
            }

            return (result, null);
        }

        /// <summary>A top triangle's mapping as a table entry.</summary>
        private (TopDownCell Cell, string? Reason) Entry(in TopDownTriangle triangle, int column, int row)
        {
            var material = set.Materials[triangle.Material];
            var (c0, c1, c2) = set.Colors(triangle.Colors);
            if (!c0.Equals(c1) || !c1.Equals(c2))
            {
                return (default, "a surface's vertex colors vary across its cell");
            }

            var image = set.Image(material.Image);
            if (image is null)
            {
                var (r, g, b, _) = material.Shade(uint.MaxValue, c0);
                return (new TopDownCell(TopDownCellKind.Constant, -1, 0, Pack(r, g, b), triangle.Material), null);
            }

            var (duDx, duDy, dvDx, dvDy) = triangle.Gradients();
            var gradients = (duDx * image.Width, duDy * image.Width, dvDx * image.Height, dvDy * image.Height);
            if (Dihedral(triangle, material, image, gradients, column, row) is { } orientation)
            {
                var chain = DihedralChain(material, image, c0);
                return (new TopDownCell(TopDownCellKind.Dihedral, chain, orientation, 0, triangle.Material), null);
            }

            if (PeriodicChain(triangle, material, image, gradients, c0, column, row) is { } pattern)
            {
                return (new TopDownCell(TopDownCellKind.Periodic, pattern, 0, 0, triangle.Material), null);
            }

            return (default, "a surface's mapping is neither cell-dihedral nor world-periodic");
        }

        /// <summary>The dihedral orientation of a mapping over its cell, or null.</summary>
        private int? Dihedral(in TopDownTriangle triangle, TopDownMaterial material, TopDownImage image,
            (double DsDx, double DsDy, double DtDx, double DtDy) j, int column, int row)
        {
            var side = image.Width;
            if (image.Height != side || !TopDownLevelLadder.IsPowerOfTwo(side) ||
                (side != cellPixels && 2 * side != cellPixels))
            {
                return null;
            }

            var a = side / cells.CellSize;
            var tolerance = GradientTolerance * a;
            int orientation;
            if (Near(Math.Abs(j.DsDx), a, tolerance) && Near(j.DsDy, 0, tolerance) && Near(j.DtDx, 0, tolerance) &&
                Near(Math.Abs(j.DtDy), a, tolerance))
            {
                orientation = (j.DsDx < 0 ? 2 : 0) | (j.DtDy < 0 ? 4 : 0);
            }
            else if (Near(j.DsDx, 0, tolerance) && Near(Math.Abs(j.DsDy), a, tolerance) &&
                     Near(Math.Abs(j.DtDx), a, tolerance) && Near(j.DtDy, 0, tolerance))
            {
                orientation = 1 | (j.DsDy < 0 ? 2 : 0) | (j.DtDx < 0 ? 4 : 0);
            }
            else
            {
                return null;
            }

            var cornerX = cells.Origin.X + column * cells.CellSize;
            var cornerY = cells.Origin.Y + row * cells.CellSize;
            var (u, v) = triangle.TextureAt(cornerX, cornerY);
            var columnStart = (orientation & 2) != 0 ? side : 0;
            var rowStart = (orientation & 4) != 0 ? side : 0;
            return Aligned(u * image.Width - columnStart, side, material.WrapU) &&
                   Aligned(v * image.Height - rowStart, side, material.WrapV)
                ? orientation
                : null;
        }

        /// <summary>
        ///     The pattern ladder of a world-periodic mapping, or null: axis-aligned at a whole number of texels per finest
        ///     pixel, repeating or mirrored on both axes, its period's sides divisible by that number, and a whole texel at
        ///     the cell's corner. The pattern is anchored at the ladder's origin from the cell's own corner in whole numbers
        ///     (texel at the corner less the texels per pixel times the corner's pixel index), never by extrapolating the
        ///     single-precision mapping across the level.
        /// </summary>
        private int? PeriodicChain(in TopDownTriangle triangle, TopDownMaterial material, TopDownImage image,
            (double DsDx, double DsDy, double DtDx, double DtDy) j, Vector4 color, int column, int row)
        {
            if (material.WrapU == SceneTextureWrap.ClampToEdge || material.WrapV == SceneTextureWrap.ClampToEdge)
            {
                return null;
            }

            var density = set.Ladder.FinestPixelsPerUnit;
            var perPixelX = j.DsDx / density;
            var perPixelY = j.DtDy / density;
            var stepX = (int)Math.Round(perPixelX);
            var stepY = (int)Math.Round(perPixelY);
            if (stepX < 1 || stepY < 1 || Math.Abs(perPixelX - stepX) > GradientTolerance * stepX ||
                Math.Abs(perPixelY - stepY) > GradientTolerance * stepY ||
                Math.Abs(j.DsDy) > GradientTolerance * Math.Abs(j.DsDx) ||
                Math.Abs(j.DtDx) > GradientTolerance * Math.Abs(j.DtDy))
            {
                return null;
            }

            var periodX = material.WrapU == SceneTextureWrap.MirroredRepeat ? 2 * image.Width : image.Width;
            var periodY = material.WrapV == SceneTextureWrap.MirroredRepeat ? 2 * image.Height : image.Height;
            if (periodX % stepX != 0 || periodY % stepY != 0)
            {
                return null;
            }

            var (u, v) = triangle.TextureAt(cells.Origin.X + column * cells.CellSize,
                cells.Origin.Y + row * cells.CellSize);
            var s = u * image.Width;
            var t = v * image.Height;
            var cornerX = (long)Math.Round(s);
            var cornerY = (long)Math.Round(t);
            if (Math.Abs(s - cornerX) > TopDownRasterizer.TexelTolerance ||
                Math.Abs(t - cornerY) > TopDownRasterizer.TexelTolerance)
            {
                return null;
            }

            // The grid shares the ladder's origin, so the cell's corner is finest pixel (column, row) x cellPixels.
            var startX = cornerX - (long)stepX * column * cellPixels;
            var startY = cornerY - (long)stepY * row * cellPixels;
            var offsetX = (int)(((startX % periodX) + periodX) % periodX);
            var offsetY = (int)(((startY % periodY) + periodY) % periodY);
            var key = string.Create(CultureInfo.InvariantCulture,
                $"p|{material.Image}|{material.WrapU}|{material.WrapV}|{stepX}|{stepY}|{offsetX}|{offsetY}|{Shading(material, color)}");
            if (_keys.TryGetValue(key, out var known))
            {
                return known;
            }

            var levels = new List<byte[]>();
            var widths = new List<int>();
            var heights = new List<int>();
            var width = periodX / stepX;
            var height = periodY / stepY;
            var pixels = new byte[width * height * 4];
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var value = TopDownRasterizer.BoxOpaque(material, image, offsetX + stepX * x,
                        offsetX + stepX * (x + 1), offsetY + stepY * y, offsetY + stepY * (y + 1), color);
                    Write(pixels, (y * width + x) * 4, value);
                }
            }

            levels.Add(pixels);
            widths.Add(width);
            heights.Add(height);
            for (var level = 1; level < set.Ladder.LevelCount; level++)
            {
                var (tiled, tiledWidth, tiledHeight) = TileToEven(pixels, width, height);
                pixels = TopDownImage.Reduce(tiled, tiledWidth, tiledHeight);
                width = tiledWidth / 2;
                height = tiledHeight / 2;
                levels.Add(pixels);
                widths.Add(width);
                heights.Add(height);
            }

            Chains.Add(new TopDownChain(levels, widths, heights, 0));
            _keys.Add(key, Chains.Count - 1);
            return Chains.Count - 1;
        }

        /// <summary>The mip chain of an image under one shading, shared by every cell that lays it.</summary>
        private int DihedralChain(TopDownMaterial material, TopDownImage image, Vector4 color)
        {
            var key = string.Create(CultureInfo.InvariantCulture,
                $"d|{material.Image}|{Shading(material, color)}");
            if (_keys.TryGetValue(key, out var known))
            {
                return known;
            }

            var side = image.Width;
            var base0 = new byte[side * side * 4];
            for (var y = 0; y < side; y++)
            {
                for (var x = 0; x < side; x++)
                {
                    var (r, g, b, _) = material.Shade(image.Texel(x, y), color);
                    Write(base0, (y * side + x) * 4, Pack(r, g, b));
                }
            }

            var chain = TopDownImage.MipChain(base0, side);
            var levels = new List<byte[]>(chain.Count);
            var widths = new List<int>(chain.Count);
            for (var m = 0; m < chain.Count; m++)
            {
                levels.Add(chain[m]);
                widths.Add(side >> m);
            }

            Chains.Add(new TopDownChain(levels, widths, [.. widths], cellPixels == side ? 0 : 1));
            _keys.Add(key, Chains.Count - 1);
            return Chains.Count - 1;
        }

        /// <summary>
        ///     A pattern tiled to even sides (twice along an odd side), so its 2 x 2 reduction is the next level's pattern of
        ///     a function periodic in the first.
        /// </summary>
        private static (byte[] Pixels, int Width, int Height) TileToEven(byte[] pixels, int width, int height)
        {
            var tiledWidth = (width & 1) != 0 ? 2 * width : width;
            var tiledHeight = (height & 1) != 0 ? 2 * height : height;
            if (tiledWidth == width && tiledHeight == height)
            {
                return (pixels, width, height);
            }

            var tiled = new byte[tiledWidth * tiledHeight * 4];
            for (var y = 0; y < tiledHeight; y++)
            {
                for (var x = 0; x < tiledWidth; x++)
                {
                    pixels.AsSpan(((y % height) * width + x % width) * 4, 4)
                        .CopyTo(tiled.AsSpan((y * tiledWidth + x) * 4, 4));
                }
            }

            return (tiled, tiledWidth, tiledHeight);
        }

        private static bool Aligned(double offset, int side, SceneTextureWrap wrap)
        {
            var periods = Math.Round(offset / side);
            if (Math.Abs(offset - periods * side) > TopDownRasterizer.TexelTolerance)
            {
                return false;
            }

            if (Math.Abs(periods) < 0.5)
            {
                return true;
            }

            return wrap == SceneTextureWrap.Repeat ||
                   (wrap == SceneTextureWrap.MirroredRepeat && Math.Abs(Math.IEEERemainder(periods, 2)) < 0.5);
        }

        private static bool Near(double value, double target, double tolerance)
        {
            return Math.Abs(value - target) <= tolerance;
        }

        private static string Shading(TopDownMaterial material, Vector4 color)
        {
            var factor = material.BaseColor;
            return string.Create(CultureInfo.InvariantCulture,
                $"{factor.X:R},{factor.Y:R},{factor.Z:R},{factor.W:R},{color.X:R},{color.Y:R},{color.Z:R},{color.W:R}," +
                $"{material.VertexColors}");
        }
    }

    /// <summary>An opaque pixel, packed.</summary>
    internal static uint Pack(byte r, byte g, byte b)
    {
        return r | ((uint)g << 8) | ((uint)b << 16) | 0xFF000000u;
    }

    /// <summary>Writes a packed pixel.</summary>
    internal static void Write(Span<byte> pixels, int offset, uint value)
    {
        pixels[offset] = (byte)value;
        pixels[offset + 1] = (byte)(value >> 8);
        pixels[offset + 2] = (byte)(value >> 16);
        pixels[offset + 3] = (byte)(value >> 24);
    }
}
