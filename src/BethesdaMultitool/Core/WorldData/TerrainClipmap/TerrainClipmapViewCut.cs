using System.Globalization;
using System.Numerics;

namespace BethesdaMultitool.Core.WorldData.TerrainClipmap;

/// <summary>
///     The patches one pass lists: per level, the patch count the cut kept; and how many of them were written into
///     the pass's list and how many did not fit (a truncated list is a missing patch on screen,
///     <c>WorldRenderStats.TerrainDrawsTruncated</c>).
/// </summary>
/// <param name="Written">Entries written into the destination.</param>
/// <param name="Truncated">Entries the cut kept that did not fit the destination.</param>
/// <param name="Level0">Patches kept at level 0.</param>
/// <param name="Level1">Patches kept at level 1.</param>
/// <param name="Level2">Patches kept at level 2.</param>
/// <param name="Level3">Patches kept at level 3.</param>
/// <param name="Level4">Patches kept at level 4.</param>
internal readonly record struct TerrainClipmapCutResult(
    int Written,
    int Truncated,
    int Level0,
    int Level1,
    int Level2,
    int Level3,
    int Level4)
{
    /// <summary>The patches kept over every level (written or not).</summary>
    public int Total => Level0 + Level1 + Level2 + Level3 + Level4;

    /// <summary>The patches kept at one level.</summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <returns>The count.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is not 0 to 4.</exception>
    public int Count(int level)
    {
        return level switch
        {
            0 => Level0,
            1 => Level1,
            2 => Level2,
            3 => Level3,
            4 => Level4,
            _ => throw new ArgumentOutOfRangeException(nameof(level), level, "a terrain grid level is 0 to 4")
        };
    }
}

/// <summary>
///     Fallout 76's view cut of the terrain grids for one pass (design r2 5.7 steps 3 to 6; 5.6 on a wider level 0):
///     the row rasterizer turns K1's ground outline (<see cref="TerrainClipmapViewOutline" />, steps 1 and 2) into a
///     first and last column per row and level, then the level-4 clamp and circle (K1, steps 4 and 5), then the ring
///     holes and the patch loop emit one instance entry per kept patch (step 6). Every pass calls it with its OWN
///     camera, aspect and far plane into its OWN list (live, mirror, GUI capture, profiler capture; R2-30); the shadow
///     pass passes no outline (ring and clamp only) and filters by the light itself (design D10). No AABB test is made
///     here: the list is the game's set for BMT's camera. Nothing is allocated per call.
///     <para>
///         The row rounding is NOT read (steppers 0x0737F80, 0x07380F0, 0x0738260, 0x07383D0; R-RAST). BMT's
///         interim rule, <see cref="InterimTouchRule" /> (Ours, until R-RAST): every patch whose square meets the
///         outline. In patch coordinates p = x / 32 / (16 x 2^L) - x0_L / (16 x 2^L) - 0.5 (patch c covers [c - 0.5,
///         c + 0.5)), row r keeps the columns whose square meets the outline's part in the closed band [r - 0.5, r +
///         0.5]: first = floor(xmin + 0.5), last = ceil(xmax - 0.5), clipped to [0, n - 1] (n = the level's patches
///         a side: 64, level 0 W0 / 16). Against the EDGE verifier's emulated counts it keeps no more than the game in
///         15 of 15 level counts (design 5.7's table: 1,120 / 940 / 720 / 922 / 590 against the game's 1,120 / 940 /
///         721 / 922 / 599); for BMT's roll-free camera the picture is the same (Inferred), the HUD's patch count can
///         differ.
///     </para>
///     <para>
///         Entries (one uint a patch, design 3.1): bits 0 to 10 the 0-based column, bits 11 to 21 the 0-based row
///         (south to north), bits 22 to 24 the level (<see cref="Pack" />). Column c is the frame's signed patch index
///         c - n/2. Order: levels 0 to 4, rows south to north, columns west to east (EDGE row 5).
///     </para>
/// </summary>
internal static class TerrainClipmapViewCut
{
    /// <summary>The most rows (and columns) a level has: level 0 at 16,384 texels, 1,024.</summary>
    public const int LargestRowsPerLevel = TerrainClipmapFrame.LargestLevel0Width / TerrainClipmapLayout.PatchTexels;

    /// <summary>Bits of the column and of the row in an entry.</summary>
    public const int CoordinateBits = 11;

    /// <summary>The bit an entry's level starts at (22).</summary>
    public const int LevelShift = 2 * CoordinateBits;

    /// <summary>
    ///     The most outline points the cut takes (the game's silhouette table holds 8; the hull has 5 at most).
    /// </summary>
    public const int LargestHullPoints = 8;

    private const int CoordinateMask = (1 << CoordinateBits) - 1;

    private const int CoarsestLevel = TerrainClipmapLayout.CoarsestLevel;

    /// <summary>One instance entry: column | row &lt;&lt; 11 | level &lt;&lt; 22.</summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <param name="column">The 0-based column, 0 to 1,023.</param>
    /// <param name="row">The 0-based row, 0 to 1,023.</param>
    /// <returns>The entry.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A value is out of range.</exception>
    public static uint Pack(int level, int column, int row)
    {
        TerrainClipmapLayout.ValidateLevel(level);
        if (column is < 0 or >= LargestRowsPerLevel || row is < 0 or >= LargestRowsPerLevel)
        {
            var name = column is < 0 or >= LargestRowsPerLevel ? nameof(column) : nameof(row);
            throw new ArgumentOutOfRangeException(name, "a patch column or row is 0 to 1,023");
        }

        return (uint)column | ((uint)row << CoordinateBits) | ((uint)level << LevelShift);
    }

    /// <summary>The inverse of <see cref="Pack" />.</summary>
    /// <param name="entry">An entry.</param>
    /// <param name="level">The level.</param>
    /// <param name="column">The 0-based column.</param>
    /// <param name="row">The 0-based row.</param>
    public static void Unpack(uint entry, out int level, out int column, out int row)
    {
        column = (int)(entry & CoordinateMask);
        row = (int)((entry >> CoordinateBits) & CoordinateMask);
        level = (int)(entry >> LevelShift);
    }

    /// <summary>
    ///     The frustum's half tangents of a pass: top = tan(FovY / 2), right = top x the pass's aspect (design 5.7; the
    ///     live frame's <c>surface.Width / (float)surface.Height</c>, the GUI capture's <c>w / (float)h</c>).
    /// </summary>
    /// <param name="fovYRadians">The vertical field of view (<c>CameraState.FovYRadians</c>).</param>
    /// <param name="aspect">The pass's aspect, width / height.</param>
    /// <returns>The right and top extents.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     A value is not finite and positive, or the field of view is not below pi.
    /// </exception>
    public static (double Right, double Top) Extents(float fovYRadians, float aspect)
    {
        if (!float.IsFinite(fovYRadians) || fovYRadians <= 0f || fovYRadians >= MathF.PI)
        {
            throw new ArgumentOutOfRangeException(nameof(fovYRadians), fovYRadians,
                "the field of view is above 0 and below pi radians");
        }

        if (!float.IsFinite(aspect) || aspect <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(aspect), aspect, "the aspect is finite and positive");
        }

        var top = Math.Tan(fovYRadians / 2.0);
        return (top * aspect, top);
    }

    /// <summary>
    ///     The ground outline of one pass from its camera and projection (K1's
    ///     <see cref="TerrainClipmapViewOutline.Build" /> with <see cref="Extents" />).
    /// </summary>
    /// <param name="position">The camera position.</param>
    /// <param name="forward">The view direction.</param>
    /// <param name="up">The camera's up.</param>
    /// <param name="right">The camera's right.</param>
    /// <param name="fovYRadians">The vertical field of view.</param>
    /// <param name="aspect">The pass's aspect.</param>
    /// <param name="far">The pass's far value (BMT's far plane until R-FAR).</param>
    /// <param name="minHeight">The terrain file's lowest height.</param>
    /// <param name="maxHeight">The terrain file's highest height.</param>
    /// <returns>The outline.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A value is out of range.</exception>
    public static TerrainClipmapViewOutline BuildOutline(Vector3 position, Vector3 forward, Vector3 up, Vector3 right,
        float fovYRadians, float aspect, double far, double minHeight, double maxHeight)
    {
        var (rightExtent, topExtent) = Extents(fovYRadians, aspect);
        return TerrainClipmapViewOutline.Build(position, forward, up, right, rightExtent, topExtent, far, minHeight,
            maxHeight);
    }

    /// <summary>
    ///     Design 5.7 step 3 for one level with BMT's interim rounding (Ours until R-RAST, see the class summary):
    ///     every row's first and last column. With no outline, or one without a polygon, every row is full (A5).
    ///     Neither the level-4 clamp nor the circle is applied here (<see cref="LevelRows" />).
    /// </summary>
    /// <param name="frame">The pass's frame (the renderer's DRAWN frame).</param>
    /// <param name="level">A drawn level.</param>
    /// <param name="outline">The pass's outline; null for the no-polygon state.</param>
    /// <param name="rows">The level's rows, exactly <see cref="TerrainClipmapFrame.PatchesPerSide" /> of them.</param>
    /// <exception cref="ArgumentNullException">The frame is null.</exception>
    /// <exception cref="ArgumentException">The level is not drawn, or the span is the wrong length.</exception>
    public static void InterimTouchRule(TerrainClipmapFrame frame, int level, TerrainClipmapViewOutline? outline,
        Span<TerrainClipmapRowRange> rows)
    {
        var n = RequireRows(frame, level, rows.Length, nameof(rows));
        if (outline is not { HasPolygon: true })
        {
            rows.Fill(new TerrainClipmapRowRange(0, n - 1));
            return;
        }

        var hull = outline.Hull;
        if (hull.Count > LargestHullPoints)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture,
                    $"the outline has {hull.Count} points; the cut takes at most {LargestHullPoints}"),
                nameof(outline));
        }

        Span<double> px = stackalloc double[LargestHullPoints];
        Span<double> py = stackalloc double[LargestHullPoints];
        double size = TerrainClipmapFrame.SamplesPerPatch(level);
        const double unitsPerSample = TerrainClipmapLayout.UnitsPerSample;
        double x0 = TerrainClipmapViewOutline.WindowOrigin(frame, level, TerrainClipmapAxis.X);
        double y0 = TerrainClipmapViewOutline.WindowOrigin(frame, level, TerrainClipmapAxis.Y);
        var count = hull.Count;
        for (var i = 0; i < count; i++)
        {
            px[i] = (hull[i].X / unitsPerSample / size) - (x0 / size) - 0.5;
            py[i] = (hull[i].Y / unitsPerSample / size) - (y0 / size) - 0.5;
        }

        for (var r = 0; r < n; r++)
        {
            if (!BandSpan(px[..count], py[..count], r - 0.5, r + 0.5, out var xmin, out var xmax))
            {
                rows[r] = TerrainClipmapRowRange.Empty;
                continue;
            }

            var first = Math.Max(Math.Floor(xmin + 0.5), 0);
            var last = Math.Min(Math.Ceiling(xmax - 0.5), n - 1);
            rows[r] = first > last
                ? TerrainClipmapRowRange.Empty
                : new TerrainClipmapRowRange((int)first, (int)last);
        }
    }

    /// <summary>
    ///     Design 5.7 steps 3 to 5 for one level: <see cref="InterimTouchRule" />, then the level's drawn patch span
    ///     (<see cref="TerrainClipmapFrame.DrawnPatchSpan" />, fix pass BEH-3: nothing past the next coarser drawn
    ///     level's window; it cuts only a level 0 of 16,384 texels, the other widths nest), then at level 4 the clamp
    ///     (always) and the circle (only with a polygon), both K1's.
    /// </summary>
    /// <param name="frame">The pass's frame.</param>
    /// <param name="level">A drawn level.</param>
    /// <param name="outline">The pass's outline; null for the no-polygon state.</param>
    /// <param name="rows">The level's rows, exactly <see cref="TerrainClipmapFrame.PatchesPerSide" /> of them.</param>
    /// <exception cref="ArgumentNullException">The frame is null.</exception>
    /// <exception cref="ArgumentException">The level is not drawn, or the span is the wrong length.</exception>
    public static void LevelRows(TerrainClipmapFrame frame, int level, TerrainClipmapViewOutline? outline,
        Span<TerrainClipmapRowRange> rows)
    {
        InterimTouchRule(frame, level, outline, rows);
        ClipToDrawnPatches(frame, level, rows);
        if (level != CoarsestLevel)
        {
            return;
        }

        TerrainClipmapViewOutline.ClampLevel4(rows);
        if (outline is { HasPolygon: true })
        {
            TerrainClipmapViewOutline.ApplyLevel4Circle(rows,
                TerrainClipmapViewOutline.WindowOrigin(frame, CoarsestLevel, TerrainClipmapAxis.X),
                TerrainClipmapViewOutline.WindowOrigin(frame, CoarsestLevel, TerrainClipmapAxis.Y),
                outline.CameraX, outline.CameraY, outline.Far);
        }
    }

    /// <summary>
    ///     The whole cut of one pass (design 5.7 steps 3 to 6): for each drawn level of <paramref name="frame" />
    ///     (finest first), its rows (<see cref="LevelRows" />), less the ring hole (the previous drawn level's window,
    ///     <see cref="TerrainClipmapFrame.Hole" />: a patch is skipped only when wholly inside it), written as entries
    ///     into <paramref name="destination" />. Entries that do not fit are counted in
    ///     <see cref="TerrainClipmapCutResult.Truncated" />, never written.
    /// </summary>
    /// <param name="frame">
    ///     The pass's frame: the renderer's DRAWN frame (<see cref="TerrainClipmapFrame.FromCenters" />).
    /// </param>
    /// <param name="outline">The pass's outline; null for the no-polygon state (the shadow pass).</param>
    /// <param name="destination">The pass's list (its upload-heap buffer, mapped).</param>
    /// <returns>The counts.</returns>
    /// <exception cref="ArgumentNullException">The frame is null.</exception>
    public static TerrainClipmapCutResult Cut(TerrainClipmapFrame frame, TerrainClipmapViewOutline? outline,
        Span<uint> destination)
    {
        ArgumentNullException.ThrowIfNull(frame);
        Span<TerrainClipmapRowRange> scratch = stackalloc TerrainClipmapRowRange[LargestRowsPerLevel];
        Span<int> kept = stackalloc int[TerrainClipmapLayout.LevelCount];
        kept.Clear();
        var written = 0;
        var truncated = 0;
        foreach (var level in frame.DrawnLevels)
        {
            var n = frame.PatchesPerSide(level);
            var rows = scratch[..n];
            LevelRows(frame, level, outline, rows);

            // The hole in 0-based units: column c is skipped when holeX0 <= c and c + 1 <= holeX1, so the skipped
            // columns are ceil(holeX0) .. floor(holeX1) - 1 (none when the hole is narrower than a patch); rows alike.
            var half = n / 2;
            var hasHole = false;
            double holeY0 = 0;
            double holeY1 = 0;
            var skipFirst = 0;
            var skipLast = -1;
            if (frame.Hole(level) is { } hole)
            {
                hasHole = true;
                holeY0 = hole.StartY + half;
                holeY1 = hole.EndY + half;
                skipFirst = (int)Math.Ceiling(hole.StartX + half);
                skipLast = (int)Math.Floor(hole.EndX + half) - 1;
            }

            for (var r = 0; r < n; r++)
            {
                var row = rows[r];
                if (row.IsEmpty)
                {
                    continue;
                }

                if (hasHole && holeY0 <= r && r + 1 <= holeY1 && skipFirst <= skipLast)
                {
                    // West of the hole, then east of it.
                    Emit(level, r, row.First, Math.Min(row.Last, skipFirst - 1), destination, ref written,
                        ref truncated, kept);
                    Emit(level, r, Math.Max(row.First, skipLast + 1), row.Last, destination, ref written,
                        ref truncated, kept);
                }
                else
                {
                    Emit(level, r, row.First, row.Last, destination, ref written, ref truncated, kept);
                }
            }
        }

        return new TerrainClipmapCutResult(written, truncated, kept[0], kept[1], kept[2], kept[3], kept[4]);
    }

    // Fix pass BEH-3: rows outside the level's drawn patch span are empty, the others keep only its columns.
    private static void ClipToDrawnPatches(TerrainClipmapFrame frame, int level, Span<TerrainClipmapRowRange> rows)
    {
        var half = rows.Length / 2;
        var columns = frame.DrawnPatchSpan(level, TerrainClipmapAxis.X);
        var drawnRows = frame.DrawnPatchSpan(level, TerrainClipmapAxis.Y);
        var firstColumn = columns.Start + half;
        var lastColumn = columns.Last + half;
        for (var r = 0; r < rows.Length; r++)
        {
            var row = rows[r];
            if (row.IsEmpty)
            {
                continue;
            }

            var first = Math.Max(row.First, firstColumn);
            var last = Math.Min(row.Last, lastColumn);
            rows[r] = drawnRows.Contains(r - half) && first <= last
                ? new TerrainClipmapRowRange(first, last)
                : TerrainClipmapRowRange.Empty;
        }
    }

    private static void Emit(int level, int row, int first, int last, Span<uint> destination, ref int written,
        ref int truncated, Span<int> kept)
    {
        for (var c = first; c <= last; c++)
        {
            kept[level]++;
            if (written < destination.Length)
            {
                destination[written++] = (uint)c | ((uint)row << CoordinateBits) | ((uint)level << LevelShift);
            }
            else
            {
                truncated++;
            }
        }
    }

    /// <summary>
    ///     The x extent of a convex polygon's part in the closed band [ya, yb]: its vertices inside the band and its
    ///     edges' crossings of the two band lines (a horizontal edge on a line adds both ends). False when none.
    /// </summary>
    private static bool BandSpan(ReadOnlySpan<double> xs, ReadOnlySpan<double> ys, double ya, double yb,
        out double xmin, out double xmax)
    {
        xmin = double.PositiveInfinity;
        xmax = double.NegativeInfinity;
        var found = false;
        var count = xs.Length;
        for (var i = 0; i < count; i++)
        {
            if (ys[i] >= ya && ys[i] <= yb)
            {
                Take(xs[i], ref xmin, ref xmax);
                found = true;
            }
        }

        for (var line = 0; line < 2; line++)
        {
            var y = line == 0 ? ya : yb;
            for (var i = 0; i < count; i++)
            {
                var j = i + 1 == count ? 0 : i + 1;
                double x1 = xs[i], y1 = ys[i], x2 = xs[j], y2 = ys[j];
                if (!((y1 <= y && y <= y2) || (y2 <= y && y <= y1)))
                {
                    continue;
                }

                found = true;
                if (y1 == y2)
                {
                    Take(x1, ref xmin, ref xmax);
                    Take(x2, ref xmin, ref xmax);
                }
                else
                {
                    Take(x1 + ((y - y1) * (x2 - x1) / (y2 - y1)), ref xmin, ref xmax);
                }
            }
        }

        return found;
    }

    private static void Take(double x, ref double xmin, ref double xmax)
    {
        xmin = Math.Min(xmin, x);
        xmax = Math.Max(xmax, x);
    }

    // rowsName: the caller's span parameter (nameof), so the exception names a parameter of the method called (CA2208).
    private static int RequireRows(TerrainClipmapFrame frame, int level, int count, string rowsName)
    {
        ArgumentNullException.ThrowIfNull(frame);
        TerrainClipmapLayout.ValidateLevel(level);
        if (!frame.IsDrawn(level))
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture,
                    $"level {level} is not drawn at a level-0 width of {frame.Level0Width} texels"), nameof(level));
        }

        var n = frame.PatchesPerSide(level);
        if (count != n)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"level {level} has {n} rows; {count} were given"),
                rowsName);
        }

        return n;
    }
}
