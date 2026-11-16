using System.Globalization;
using System.Numerics;

namespace BethesdaMultitool.Core.WorldData.TerrainClipmap;

/// <summary>A point on the ground plane, in world units.</summary>
/// <param name="X">World X (east).</param>
/// <param name="Y">World Y (north).</param>
internal readonly record struct TerrainClipmapGroundPoint(double X, double Y);

/// <summary>
///     One row's first and last patch column of a level, both inclusive, 0-based (column = signed patch index + n/2,
///     row likewise; design r2 5.7). The row is empty when <see cref="First" /> exceeds <see cref="Last" />.
/// </summary>
/// <param name="First">The first column kept.</param>
/// <param name="Last">The last column kept (inclusive).</param>
internal readonly record struct TerrainClipmapRowRange(int First, int Last)
{
    /// <summary>An empty row, as the game writes one (0x7FFFFFFF, 0x80000000; EDGE row 2).</summary>
    public static TerrainClipmapRowRange Empty => new(int.MaxValue, int.MinValue);

    /// <summary>True when the row keeps no column.</summary>
    public bool IsEmpty => First > Last;

    /// <summary>The number of columns kept.</summary>
    public int Count => IsEmpty ? 0 : Last - First + 1;

    /// <summary>True when the row keeps <paramref name="column" />.</summary>
    /// <param name="column">A 0-based column.</param>
    /// <returns>True when First &lt;= column &lt;= Last.</returns>
    public bool Contains(int column)
    {
        return column >= First && column <= Last;
    }
}

/// <summary>
///     The read parts of Fallout 76's view cut of the terrain grids, as pure arithmetic (design r2 5.7 steps 1, 2, 4
///     and 5; FO76-EDGE-READS verify/VERDICT.md rows 1 and 2, A3 and A5, Read + Emulated): the camera frustum's outline
///     on the ground (<see cref="Build" />), the level-4 clamp (<see cref="ClampLevel4" />) and the level-4 circle
///     (<see cref="ApplyLevel4Circle" />).
///     <para>
///         NOT here: step 3, the row rasterizer that turns the outline into a first and last column per row. Its
///         rounding (which patches a row keeps where the outline only touches them) is not read (steppers 0x0737F80,
///         0x07380F0, 0x0738260, 0x07383D0); it belongs to package K2.
///     </para>
///     <para>
///         Step 1, the depth t (Read, EDGE row 1 as corrected by its verifier): corner directions c = D + s_u top U +
///         s_r right R, s in {+1, -1}; S = the sum of the signs of the four corners' z. When S is 4 the depth is where
///         the corner rays reach maxH, when S is negative where they reach minH, the largest of the four corners'
///         depths (h - P.z) / c.z, then t = min(that depth, far); otherwise t = far. When t is not positive there is
///         no polygon: every row is full, and only the level-4 clamp applies (A5).
///     </para>
///     <para>
///         Step 2, the outline (Read): point 0 is the camera's xy (A3), points 1 to 4 are (P + t c).xy; each point
///         moves 32 units away from the five points' mean (0x0736E44..0x0736ECA). The outline is their convex hull
///         (the game keeps the silhouette edges, at most 8; for a convex outline the same set, Inferred, design 5.7).
///         BMT computes in double from the camera's float32 vectors; the game computes in float32 (the emulated
///         points, printed to whole units, agree within 1 unit).
///     </para>
/// </summary>
internal sealed class TerrainClipmapViewOutline
{
    /// <summary>How far each outline point moves away from the points' mean, in world units (Read: 32.0).</summary>
    public const double PushOutUnits = 32.0;

    /// <summary>The level-4 circle's radius is the far value less this (Read: 512.0, 0x073690E).</summary>
    public const double CircleMarginUnits = 512.0;

    /// <summary>The rows and columns of a level at the game's width (64).</summary>
    public const int RowsPerLevel = TerrainClipmapLayout.PatchesPerSide;

    /// <summary>Level 4's last column kept, always (Read: 0x3E, EDGE row 2).</summary>
    public const int Level4LastColumn = RowsPerLevel - 2;

    private const int CoarsestLevel = TerrainClipmapLayout.CoarsestLevel;

    private const int CornerCount = 4;

    /// <summary>The corner signs in the emulator's order: up first, then right, each +1 then -1.</summary>
    private static readonly int[] CornerSigns = [1, -1];

    private TerrainClipmapViewOutline(int cornerSignSum, double depth, double cameraX, double cameraY, double far,
        TerrainClipmapGroundPoint[] points, TerrainClipmapGroundPoint[] hull)
    {
        CornerSignSum = cornerSignSum;
        Depth = depth;
        CameraX = cameraX;
        CameraY = cameraY;
        Far = far;
        Points = points;
        Hull = hull;
    }

    /// <summary>S, the sum of the signs of the four corner directions' z (4: all up; negative: minH applies).</summary>
    public int CornerSignSum { get; }

    /// <summary>The depth t along the view direction; not positive when there is no polygon.</summary>
    public double Depth { get; }

    /// <summary>The camera's world X (the level-4 circle's center).</summary>
    public double CameraX { get; }

    /// <summary>The camera's world Y.</summary>
    public double CameraY { get; }

    /// <summary>The far value the outline was built with.</summary>
    public double Far { get; }

    /// <summary>The level-4 circle's radius, far - 512 world units (Read, EDGE row 1: +0x24C).</summary>
    public double CircleRadius => Far - CircleMarginUnits;

    /// <summary>True when the outline cuts the rows (t &gt; 0); false: every row is full (A5).</summary>
    public bool HasPolygon => Points.Count > 0;

    /// <summary>
    ///     The five pushed points, empty when there is no polygon: [0] the camera, then the corners D + top U + right
    ///     R, D + top U - right R, D - top U + right R, D - top U - right R (the emulator's order).
    /// </summary>
    public IReadOnlyList<TerrainClipmapGroundPoint> Points { get; }

    /// <summary>
    ///     The outline: the convex hull of <see cref="Points" />, counterclockwise from the lowest X (then lowest Y),
    ///     duplicate and collinear points dropped; empty when there is no polygon.
    /// </summary>
    public IReadOnlyList<TerrainClipmapGroundPoint> Hull { get; }

    /// <summary>
    ///     The outline's edge count (3 for a level view, up to 5 here; the game's table holds at most 8).
    /// </summary>
    public int EdgeCount => Hull.Count;

    /// <summary>
    ///     Builds the ground outline of one camera (design r2 5.7 steps 1 and 2). The vectors are the camera's
    ///     position, view direction, up and right (BMT: <c>CameraState.Position</c>, <c>Forward</c>, <c>Up</c>,
    ///     <c>Right</c>); the extents are the frustum's half tangents: top = tan(FovY / 2), right = top x the pass's
    ///     aspect.
    /// </summary>
    /// <param name="position">The camera position P.</param>
    /// <param name="forward">The view direction D.</param>
    /// <param name="up">The camera's up U.</param>
    /// <param name="right">The camera's right R.</param>
    /// <param name="rightExtent">The frustum's right extent (tangent of the half width).</param>
    /// <param name="topExtent">The frustum's top extent (tangent of the half height).</param>
    /// <param name="far">The far value (BMT's far plane until the game's is read, design 5.7).</param>
    /// <param name="minHeight">The terrain file's lowest height (Appalachia -700).</param>
    /// <param name="maxHeight">The terrain file's highest height (Appalachia 38,209.996).</param>
    /// <returns>The outline, or one without a polygon when t is not positive.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A value or a vector component is not finite.</exception>
    public static TerrainClipmapViewOutline Build(Vector3 position, Vector3 forward, Vector3 up, Vector3 right,
        double rightExtent, double topExtent, double far, double minHeight, double maxHeight)
    {
        ValidateFinite(position, nameof(position));
        ValidateFinite(forward, nameof(forward));
        ValidateFinite(up, nameof(up));
        ValidateFinite(right, nameof(right));
        ValidateFinite(rightExtent, nameof(rightExtent));
        ValidateFinite(topExtent, nameof(topExtent));
        ValidateFinite(far, nameof(far));
        ValidateFinite(minHeight, nameof(minHeight));
        ValidateFinite(maxHeight, nameof(maxHeight));

        var cornerX = new double[CornerCount];
        var cornerY = new double[CornerCount];
        var cornerZ = new double[CornerCount];
        var index = 0;
        foreach (var signUp in CornerSigns)
        {
            foreach (var signRight in CornerSigns)
            {
                var u = signUp * topExtent;
                var r = signRight * rightExtent;
                cornerX[index] = forward.X + (u * up.X) + (r * right.X);
                cornerY[index] = forward.Y + (u * up.Y) + (r * right.Y);
                cornerZ[index] = forward.Z + (u * up.Z) + (r * right.Z);
                index++;
            }
        }

        var signSum = 0;
        for (var i = 0; i < CornerCount; i++)
        {
            signSum += Math.Sign(cornerZ[i]);
        }

        var depth = far;
        if (signSum == CornerCount || signSum < 0)
        {
            // The largest corner depth to the height plane. A corner with z = 0 gives an infinity (or NaN when the
            // camera sits on the plane): NaN never wins the comparison, as the game's float compare.
            var height = signSum == CornerCount ? maxHeight : minHeight;
            var largest = double.NegativeInfinity;
            for (var i = 0; i < CornerCount; i++)
            {
                var corner = (height - position.Z) / cornerZ[i];
                if (corner > largest)
                {
                    largest = corner;
                }
            }

            depth = Math.Min(largest, far);
        }

        if (!(depth > 0))
        {
            return new TerrainClipmapViewOutline(signSum, depth, position.X, position.Y, far, [], []);
        }

        var points = new TerrainClipmapGroundPoint[CornerCount + 1];
        points[0] = new TerrainClipmapGroundPoint(position.X, position.Y);
        for (var i = 0; i < CornerCount; i++)
        {
            points[i + 1] = new TerrainClipmapGroundPoint(position.X + (depth * cornerX[i]),
                position.Y + (depth * cornerY[i]));
        }

        var meanX = 0.0;
        var meanY = 0.0;
        foreach (var point in points)
        {
            meanX += point.X;
            meanY += point.Y;
        }

        meanX /= points.Length;
        meanY /= points.Length;
        for (var i = 0; i < points.Length; i++)
        {
            var dx = points[i].X - meanX;
            var dy = points[i].Y - meanY;
            var length = Math.Sqrt((dx * dx) + (dy * dy));
            if (length > 0)
            {
                // A point at the mean (a camera looking straight down) stays where it is: the game's division by a
                // zero length is not read (Ours).
                points[i] = new TerrainClipmapGroundPoint(points[i].X + (PushOutUnits * dx / length),
                    points[i].Y + (PushOutUnits * dy / length));
            }
        }

        return new TerrainClipmapViewOutline(signSum, depth, position.X, position.Y, far, points, ConvexHull(points));
    }

    /// <summary>
    ///     A level's window origin on one axis as design 5.7's x0_L: the window's first sample counted from world 0
    ///     (16 C_L - half the window), in level-0 samples; the rows and the circle take it.
    /// </summary>
    /// <param name="frame">The frame.</param>
    /// <param name="level">The level, 0 to 4.</param>
    /// <param name="axis">The axis.</param>
    /// <returns>x0_L (or y0_L): at the center of cell (0, 0) level 4 gives -7,936 and -7,808.</returns>
    /// <exception cref="ArgumentNullException">The frame is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The level is not 0 to 4.</exception>
    public static int WindowOrigin(TerrainClipmapFrame frame, int level, TerrainClipmapAxis axis)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return frame.WindowSamples(level, axis).Start - frame.Layout.HalfResolution(axis);
    }

    /// <summary>Every row full, [0, rows - 1]: the rows with no polygon, before the level-4 clamp (A5).</summary>
    /// <param name="rows">The rows (and columns) of the level: 64 at the game's width.</param>
    /// <returns>A new array of full rows.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The row count is not positive.</exception>
    public static TerrainClipmapRowRange[] FullRows(int rows = RowsPerLevel)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rows);
        var full = new TerrainClipmapRowRange[rows];
        Array.Fill(full, new TerrainClipmapRowRange(0, rows - 1));
        return full;
    }

    /// <summary>
    ///     Design 5.7 step 4 for level 4 (Read, EDGE row 2: 0x073775E..0x07377AA, on both paths, with and without a
    ///     polygon): each row keeps at most columns 0 to 62, and row 63 is empty. Writes only the span it is given.
    /// </summary>
    /// <param name="rows">Level 4's 64 rows, south to north, changed in place.</param>
    /// <exception cref="ArgumentException">The span does not hold 64 rows.</exception>
    public static void ClampLevel4(Span<TerrainClipmapRowRange> rows)
    {
        RequireLevel4Rows(rows.Length);
        for (var r = 0; r < rows.Length; r++)
        {
            var row = rows[r];
            var first = Math.Max(row.First, 0);
            var last = Math.Min(row.Last, Level4LastColumn);
            rows[r] = r == RowsPerLevel - 1 || first > last
                ? TerrainClipmapRowRange.Empty
                : new TerrainClipmapRowRange(first, last);
        }
    }

    /// <summary>
    ///     Design 5.7 step 5 (Read, EDGE row 2: 0x0737418..0x073774B; only with a polygon): level 4 keeps per row only
    ///     the squares wholly inside the circle of radius far - 512 around the camera, tested on the row's FAR edge.
    ///     In level-4 patch units rho = (far - 512) / 32 / 256 and the camera (cx, cy) = (camera / 32 / 256 - x0 / 256
    ///     - 0.5); per row r, dy = max(|r + 0.5 - cy|, |r - 0.5 - cy|); the row is empty when rho^2 &lt;= dy^2, else
    ///     half = sqrt(rho^2 - dy^2), first = max(first, ceil(cx - half + 0.5)), last = min(last, floor(cx + half -
    ///     0.5)). Writes only the span it is given.
    /// </summary>
    /// <param name="rows">Level 4's 64 rows, south to north, changed in place.</param>
    /// <param name="level4X0">Level 4's x0 (<see cref="WindowOrigin" />).</param>
    /// <param name="level4Y0">Level 4's y0.</param>
    /// <param name="cameraX">The camera's world X.</param>
    /// <param name="cameraY">The camera's world Y.</param>
    /// <param name="far">The far value the outline was built with (positive: a polygon needs t &gt; 0).</param>
    /// <exception cref="ArgumentException">The span does not hold 64 rows.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A value is not finite, or far is not positive.</exception>
    public static void ApplyLevel4Circle(Span<TerrainClipmapRowRange> rows, int level4X0, int level4Y0,
        double cameraX, double cameraY, double far)
    {
        RequireLevel4Rows(rows.Length);
        ValidateFinite(cameraX, nameof(cameraX));
        ValidateFinite(cameraY, nameof(cameraY));
        ValidateFinite(far, nameof(far));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(far);

        double samplesPerPatch = TerrainClipmapFrame.SamplesPerPatch(CoarsestLevel);
        const double unitsPerSample = TerrainClipmapLayout.UnitsPerSample;
        var cx = (cameraX / unitsPerSample / samplesPerPatch) - (level4X0 / samplesPerPatch) - 0.5;
        var cy = (cameraY / unitsPerSample / samplesPerPatch) - (level4Y0 / samplesPerPatch) - 0.5;
        var rho = (far - CircleMarginUnits) / unitsPerSample / samplesPerPatch;
        var rhoSquared = rho * rho;
        for (var r = 0; r < rows.Length; r++)
        {
            var dy = Math.Max(Math.Abs(r + 0.5 - cy), Math.Abs(r - 0.5 - cy));
            if (rhoSquared <= dy * dy)
            {
                rows[r] = TerrainClipmapRowRange.Empty;
                continue;
            }

            var half = Math.Sqrt(rhoSquared - (dy * dy));
            var first = Math.Max(rows[r].First, Math.Ceiling(cx - half + 0.5));
            var last = Math.Min(rows[r].Last, Math.Floor(cx + half - 0.5));
            rows[r] = first > last
                ? TerrainClipmapRowRange.Empty
                : new TerrainClipmapRowRange((int)first, (int)last);
        }
    }

    private static TerrainClipmapGroundPoint[] ConvexHull(TerrainClipmapGroundPoint[] points)
    {
        var sorted = points.Distinct().OrderBy(p => p.X).ThenBy(p => p.Y).ToArray();
        if (sorted.Length < 3)
        {
            return sorted;
        }

        // Andrew's monotone chain; a turn that is not strictly counterclockwise drops the middle point.
        var hull = new TerrainClipmapGroundPoint[2 * sorted.Length];
        var count = 0;
        foreach (var point in sorted)
        {
            while (count >= 2 && Cross(hull[count - 2], hull[count - 1], point) <= 0)
            {
                count--;
            }

            hull[count++] = point;
        }

        var lowerCount = count + 1;
        for (var i = sorted.Length - 2; i >= 0; i--)
        {
            while (count >= lowerCount && Cross(hull[count - 2], hull[count - 1], sorted[i]) <= 0)
            {
                count--;
            }

            hull[count++] = sorted[i];
        }

        return hull[..(count - 1)];
    }

    private static double Cross(TerrainClipmapGroundPoint o, TerrainClipmapGroundPoint a, TerrainClipmapGroundPoint b)
    {
        return ((a.X - o.X) * (b.Y - o.Y)) - ((a.Y - o.Y) * (b.X - o.X));
    }

    // rows: the caller's row count, named as the callers' span parameter so the exception names it (CA2208).
    private static void RequireLevel4Rows(int rows)
    {
        if (rows != RowsPerLevel)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture,
                    $"level 4 has {RowsPerLevel} rows; {rows} were given"), nameof(rows));
        }
    }

    private static void ValidateFinite(double value, string name)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(name, value, "the value must be finite");
        }
    }

    private static void ValidateFinite(Vector3 value, string name)
    {
        if (!float.IsFinite(value.X) || !float.IsFinite(value.Y) || !float.IsFinite(value.Z))
        {
            throw new ArgumentOutOfRangeException(name, value, "every component must be finite");
        }
    }
}
