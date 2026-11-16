using System.Globalization;

namespace BethesdaMultitool.Core.WorldData.TerrainClipmap;

/// <summary>Where a grid patch lies against the terrain file (design r2 5.8; EDGE rows 3 and 4).</summary>
internal enum TerrainClipmapFileExtent
{
    /// <summary>Every sample of the patch is inside the file.</summary>
    Inside,

    /// <summary>The patch crosses a file edge: the game clamps the request and reads 0 past the edge (Read).</summary>
    Partly,

    /// <summary>
    ///     The patch lies wholly past the file on at least one axis: the game refuses that request (Read).
    /// </summary>
    WhollyPast
}

/// <summary>A half-open integer range [Start, End).</summary>
/// <param name="Start">The first value inside the range.</param>
/// <param name="End">The first value past the range.</param>
internal readonly record struct TerrainClipmapSpan(int Start, int End)
{
    /// <summary>The number of values in the range.</summary>
    public int Length => End - Start;

    /// <summary>The last value inside the range (inclusive).</summary>
    public int Last => End - 1;

    /// <summary>True when <paramref name="value" /> lies in [Start, End).</summary>
    /// <param name="value">A coordinate in the range's unit.</param>
    /// <returns>True when inside.</returns>
    public bool Contains(double value)
    {
        return value >= Start && value < End;
    }

    /// <summary>True when <paramref name="other" /> lies wholly inside this range.</summary>
    /// <param name="other">Another range in the same unit.</param>
    /// <returns>True when Start &lt;= other.Start and other.End &lt;= End.</returns>
    public bool Holds(TerrainClipmapSpan other)
    {
        return Start <= other.Start && other.End <= End;
    }
}

/// <summary>Four distances, one per side: +x (east), -x (west), +y (north) and -y (south).</summary>
/// <param name="PlusX">Toward +x.</param>
/// <param name="MinusX">Toward -x.</param>
/// <param name="PlusY">Toward +y.</param>
/// <param name="MinusY">Toward -y.</param>
internal readonly record struct TerrainClipmapEdges(double PlusX, double MinusX, double PlusY, double MinusY);

/// <summary>
///     A ring hole in one level's signed patch units (patch p covers [p, p + 1)): the previous drawn level's window,
///     half-open on both axes. At the game's width its edges are whole numbers (design r2 5.3); on a wider level 0 they
///     can be fractional (5.6), and a patch is skipped only when it lies wholly inside.
/// </summary>
/// <param name="StartX">The hole's west edge.</param>
/// <param name="EndX">The hole's east edge (exclusive).</param>
/// <param name="StartY">The hole's south edge.</param>
/// <param name="EndY">The hole's north edge (exclusive).</param>
internal readonly record struct TerrainClipmapHole(double StartX, double EndX, double StartY, double EndY)
{
    /// <summary>
    ///     True when patch (<paramref name="patchX" />, <paramref name="patchY" />) lies wholly inside the hole.
    /// </summary>
    /// <param name="patchX">The signed patch index on X.</param>
    /// <param name="patchY">The signed patch index on Y.</param>
    /// <returns>True when the level skips the patch.</returns>
    public bool HoldsWhole(int patchX, int patchY)
    {
        return StartX <= patchX && patchX + 1 <= EndX && StartY <= patchY && patchY + 1 <= EndY;
    }
}

/// <summary>A patch of one level, by its signed index (-n/2 .. n/2 - 1 a side, n the level's patches a side).</summary>
/// <param name="Level">The level, 0 to 4.</param>
/// <param name="PatchX">The signed patch index on X (column = PatchX + n/2).</param>
/// <param name="PatchY">The signed patch index on Y (row = PatchY + n/2).</param>
internal readonly record struct TerrainClipmapPatch(int Level, int PatchX, int PatchY);

/// <summary>One level's drawn patches against the file, in the no-camera state.</summary>
/// <param name="Drawn">The patches the level draws.</param>
/// <param name="WhollyPast">Of those, the patches wholly past the file.</param>
/// <param name="Partly">Of those, the patches that cross a file edge.</param>
internal readonly record struct TerrainClipmapPatchCensus(int Drawn, int WhollyPast, int Partly);

/// <summary>
///     The five terrain grids of Fallout 76 for one camera position: the centers, the levels drawn, each level's window
///     (world, file samples, texels), the ring holes, the drawn rectangle and its edges, the drawn level of a point,
///     the reach, and where each patch lies against the file (design r2 5.1 to 5.3, 5.5, 5.6 and 5.8; FO76-CLIPMAP and
///     FO76-EDGE-READS verify/VERDICT.md, Read unless marked).
///     <para>
///         Everything here is the game's NO-CAMERA state (EDGE table, "No polygon", Read): every row of every level
///         is full, less the level-4 clamp (level 4 never draws its column 63 or row 63, signed index 31; EDGE row 2,
///         Read + Emulated). The view cut of design 5.7 is not applied here.
///     </para>
///     <para>
///         Units: a center in snap units (512 world units; <see cref="TerrainClipmapLayout" />); file samples are
///         absolute (0 .. res - 1 inside the file; world x = 32 (s - res/2)); level L's texel g is sample g &lt;&lt; L.
///         Level L's window is 1,024 texels a side (level 0: <see cref="Level0Width" />), [16 C_L + res/2 - half,
///         16 C_L + res/2 + half) samples with half = 512 x 2^L (level 0: W0 / 2), so 8 x 2^L cells. Patch p (signed,
///         -n/2 .. n/2 - 1) covers samples [16 C_L + res/2 + 16 x 2^L p, + 16 x 2^L).
///     </para>
///     <para>
///         Levels drawn: level 0 and level 4 always; level L of 1 to 3 only when 2^L &gt; W0 / 1,024 (design 5.6,
///         Ours: at the game's width W0 = 1,024 all five). A drawn level's ring hole is the previous drawn level's
///         window (5.3, Read; 5.6, Ours, on a wider level 0). A drawn level draws only inside the next coarser drawn
///         level's window (fix pass BEH-3, Ours; <see cref="DrawnPatchSpan" />): it changes only a level 0 of 16,384
///         texels, the one width whose windows do not nest. A level clips the finer window in its pixel program only
///         where its hole is not whole patches (<see cref="FinerClipLevel" />).
///     </para>
/// </summary>
internal sealed class TerrainClipmapFrame
{
    /// <summary>The game's level-0 width in texels (1,024; Read).</summary>
    public const int GameLevel0Width = TerrainClipmapLayout.WindowTexels;

    /// <summary>The widest level 0 (16,384 texels; design 5.6, Ours: D3D12's largest 2D texture side).</summary>
    public const int LargestLevel0Width = 16384;

    /// <summary>The largest camera coordinate magnitude a frame takes (2^28 world units, BMT's int bound).</summary>
    public const double LargestCameraCoordinate = 1 << 28;

    private const int LevelCount = TerrainClipmapLayout.LevelCount;

    private const int CoarsestLevel = TerrainClipmapLayout.CoarsestLevel;

    private const int UnitsPerSample = TerrainClipmapLayout.UnitsPerSample;

    private readonly int[] _centersX = new int[LevelCount];

    private readonly int[] _centersY = new int[LevelCount];

    private readonly bool[] _drawn = new bool[LevelCount];

    private int[] _drawnLevels;

    private double? _reach;

    /// <summary>Snaps the five grids to a camera position.</summary>
    /// <param name="layout">The world's grid layout.</param>
    /// <param name="cameraX">The camera's world X.</param>
    /// <param name="cameraY">The camera's world Y.</param>
    /// <param name="level0Width">
    ///     Level 0's window side in texels: the game's 1,024 (the default), or a power of two up to 16,384 for BMT's
    ///     wider level 0 (design 5.6, Ours).
    /// </param>
    /// <exception cref="ArgumentNullException">The layout is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     A camera coordinate is not finite or exceeds <see cref="LargestCameraCoordinate" />, or the width is not a
    ///     power of two from 1,024 to 16,384.
    /// </exception>
    public TerrainClipmapFrame(TerrainClipmapLayout layout, double cameraX, double cameraY,
        int level0Width = GameLevel0Width)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ValidateCamera(cameraX, nameof(cameraX));
        ValidateCamera(cameraY, nameof(cameraY));
        if (level0Width is < GameLevel0Width or > LargestLevel0Width || (level0Width & (level0Width - 1)) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(level0Width), level0Width,
                string.Create(CultureInfo.InvariantCulture,
                    $"level 0's width is a power of two from {GameLevel0Width} to {LargestLevel0Width} texels"));
        }

        Layout = layout;
        CameraX = cameraX;
        CameraY = cameraY;
        Level0Width = level0Width;
        var drawn = new List<int>(LevelCount);
        for (var level = 0; level < LevelCount; level++)
        {
            _centersX[level] = layout.Snap(level, TerrainClipmapAxis.X, cameraX);
            _centersY[level] = layout.Snap(level, TerrainClipmapAxis.Y, cameraY);
            _drawn[level] = level == 0 || level == CoarsestLevel || (1 << level) > level0Width / GameLevel0Width;
            if (_drawn[level])
            {
                drawn.Add(level);
            }
        }

        _drawnLevels = [.. drawn];
    }

    /// <summary>The world's grid layout.</summary>
    public TerrainClipmapLayout Layout { get; }

    /// <summary>The camera's world X.</summary>
    public double CameraX { get; }

    /// <summary>The camera's world Y.</summary>
    public double CameraY { get; }

    /// <summary>Level 0's window side in texels (1,024 as the game).</summary>
    public int Level0Width { get; }

    /// <summary>The levels drawn, finest first: 0 to 4 at the game's width.</summary>
    public IReadOnlyList<int> DrawnLevels => _drawnLevels;

    /// <summary>
    ///     True when each drawn level's window holds the previous drawn level's window on both axes (design 5.3: the
    ///     windows nest after a load; Measured over 544 cameras per axis in round 1's <c>d2</c>). False at a level 0 of
    ///     16,384 texels, which passes level 4's window on some sides (5.6).
    /// </summary>
    public bool WindowsNest
    {
        get
        {
            for (var i = 1; i < _drawnLevels.Length; i++)
            {
                var fine = _drawnLevels[i - 1];
                var coarse = _drawnLevels[i];
                if (!WindowSamples(coarse, TerrainClipmapAxis.X).Holds(WindowSamples(fine, TerrainClipmapAxis.X)) ||
                    !WindowSamples(coarse, TerrainClipmapAxis.Y).Holds(WindowSamples(fine, TerrainClipmapAxis.Y)))
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>
    ///     The farthest corner of any drawn patch from the camera, in world units on the ground plane (design r2 7.1
    ///     and 2.2, e2's "farthest drawn corner": 370,739 at the center of cell (0, 0), 409,856 at cell (-30, 20)).
    /// </summary>
    public double Reach => _reach ??= ComputeReach();

    /// <summary>The camera at the center of a cell: world (4,096 x + 2,048, 4,096 y + 2,048).</summary>
    /// <param name="layout">The world's grid layout.</param>
    /// <param name="cellX">The cell X.</param>
    /// <param name="cellY">The cell Y.</param>
    /// <param name="level0Width">Level 0's window side in texels (1,024 as the game).</param>
    /// <returns>The frame.</returns>
    public static TerrainClipmapFrame AtCellCenter(TerrainClipmapLayout layout, int cellX, int cellY,
        int level0Width = GameLevel0Width)
    {
        const double half = TerrainClipmapLayout.UnitsPerCell / 2.0;
        return new TerrainClipmapFrame(layout, ((double)cellX * TerrainClipmapLayout.UnitsPerCell) + half,
            ((double)cellY * TerrainClipmapLayout.UnitsPerCell) + half, level0Width);
    }

    /// <summary>
    ///     A frame whose five centers are GIVEN instead of snapped from the camera: the renderer's DRAWN centers, which
    ///     during a refill are not one camera's snap (design r2 3.1: "Ring holes are always cut from the DRAWN
    ///     centers, never the targets"; levels switch separately; addendum E1). The camera still feeds
    ///     <see cref="Reach" /> and <see cref="DrawnEdgesFromCamera" />, and <see cref="WindowsNest" /> then reports
    ///     whether the drawn windows nest. Every other member reads the given centers. Each center must be one the
    ///     layout's snap can return (its level's origin plus a whole number of steps, Read: CLIPMAP row 8) for a camera
    ///     this frame accepts (within one step of 2^28 / 512 snap units); BMT's refusal, so that a world-unit or
    ///     sample value passed by mistake cannot build a frame.
    /// </summary>
    /// <param name="layout">The world's grid layout.</param>
    /// <param name="centersX">The five level centers on X in snap units (512 world units), level 0 first.</param>
    /// <param name="centersY">The five level centers on Y in snap units, level 0 first.</param>
    /// <param name="cameraX">The camera's world X.</param>
    /// <param name="cameraY">The camera's world Y.</param>
    /// <param name="level0Width">Level 0's window side in texels (1,024 as the game).</param>
    /// <param name="hiddenLevels">
    ///     Levels the renderer does not draw in this frame (bit L for level L; slice K2-1a: a level whose texture is
    ///     being refilled whole). A hidden level is not drawn: it has no patches, no hole and no drawn rectangle, the
    ///     next drawn level cuts its hole at the previous drawn level's window and the previous level's seams take the
    ///     next drawn level, exactly as for a level a wider level 0 drops (design 5.6). 0 by default.
    /// </param>
    /// <returns>The frame.</returns>
    /// <exception cref="ArgumentNullException">The layout is null.</exception>
    /// <exception cref="ArgumentException">A span does not hold exactly five centers.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     The camera or the width is refused as by the constructor, a center is off its level's snap lattice or
    ///     farther out than one step past 2^28 / 512 snap units, or the hidden mask has a bit above level 4.
    /// </exception>
    internal static TerrainClipmapFrame FromCenters(TerrainClipmapLayout layout, ReadOnlySpan<int> centersX,
        ReadOnlySpan<int> centersY, double cameraX, double cameraY, int level0Width = GameLevel0Width,
        int hiddenLevels = 0)
    {
        if ((hiddenLevels & ~((1 << LevelCount) - 1)) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(hiddenLevels), hiddenLevels,
                "the hidden levels are bits 0 to 4");
        }

        var frame = new TerrainClipmapFrame(layout, cameraX, cameraY, level0Width);
        if (centersX.Length != LevelCount || centersY.Length != LevelCount)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture,
                    $"a frame takes {LevelCount} centers per axis; {centersX.Length} and {centersY.Length} were given"),
                centersX.Length != LevelCount ? nameof(centersX) : nameof(centersY));
        }

        for (var level = 0; level < LevelCount; level++)
        {
            ValidateCenter(layout, level, TerrainClipmapAxis.X, centersX[level], nameof(centersX));
            ValidateCenter(layout, level, TerrainClipmapAxis.Y, centersY[level], nameof(centersY));
        }

        for (var level = 0; level < LevelCount; level++)
        {
            frame._centersX[level] = centersX[level];
            frame._centersY[level] = centersY[level];
            if ((hiddenLevels & (1 << level)) != 0)
            {
                frame._drawn[level] = false;
            }
        }

        if (hiddenLevels != 0)
        {
            frame._drawnLevels = Array.FindAll(frame._drawnLevels, level => frame._drawn[level]);
        }

        return frame;
    }

    /// <summary>True when the level is drawn (always 0 and 4; 1 to 3 when 2^L &gt; W0 / 1,024).</summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <returns>True when drawn.</returns>
    public bool IsDrawn(int level)
    {
        TerrainClipmapLayout.ValidateLevel(level);
        return _drawn[level];
    }

    /// <summary>
    ///     The drawn level before <paramref name="level" />, whose window is its ring hole; null for the first.
    /// </summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <returns>The previous drawn level, or null when there is none or the level is not drawn.</returns>
    public int? PreviousDrawnLevel(int level)
    {
        TerrainClipmapLayout.ValidateLevel(level);
        var index = Array.IndexOf(_drawnLevels, level);
        return index > 0 ? _drawnLevels[index - 1] : null;
    }

    /// <summary>A level's center on one axis in snap units (512 world units), snapped by the layout.</summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <param name="axis">The axis.</param>
    /// <returns>C_L.</returns>
    public int Center(int level, TerrainClipmapAxis axis)
    {
        TerrainClipmapLayout.ValidateLevel(level);
        return axis == TerrainClipmapAxis.X ? _centersX[level] : _centersY[level];
    }

    /// <summary>A level's center on one axis in world units (512 C_L).</summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <param name="axis">The axis.</param>
    /// <returns>The center's world coordinate.</returns>
    public int CenterWorld(int level, TerrainClipmapAxis axis)
    {
        return Center(level, axis) * TerrainClipmapLayout.UnitsPerSnapUnit;
    }

    /// <summary>A level's center on one axis as an absolute file sample: 16 C_L + res/2.</summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <param name="axis">The axis.</param>
    /// <returns>The center sample.</returns>
    public int CenterSample(int level, TerrainClipmapAxis axis)
    {
        return (Center(level, axis) * TerrainClipmapLayout.SamplesPerSnapUnit) + Layout.HalfResolution(axis);
    }

    /// <summary>A level's window side in its own texels: 1,024, level 0 <see cref="Level0Width" />.</summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <returns>The side in texels.</returns>
    public int WindowTexels(int level)
    {
        TerrainClipmapLayout.ValidateLevel(level);
        return level == 0 ? Level0Width : TerrainClipmapLayout.WindowTexels;
    }

    /// <summary>A level's patches a side: 64, level 0 W0 / 16.</summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <returns>The patches a side.</returns>
    public int PatchesPerSide(int level)
    {
        return WindowTexels(level) / TerrainClipmapLayout.PatchTexels;
    }

    /// <summary>A level's patch side in file samples: 16 x 2^L.</summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <returns>The samples a patch side spans.</returns>
    public static int SamplesPerPatch(int level)
    {
        TerrainClipmapLayout.ValidateLevel(level);
        return TerrainClipmapLayout.PatchTexels << level;
    }

    /// <summary>
    ///     A level's window on one axis in absolute file samples, half-open: [16 C_L + res/2 - half, + 2 half), half =
    ///     512 x 2^L (level 0: W0 / 2). Its inclusive sample rect is [Start, Last].
    /// </summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <param name="axis">The axis.</param>
    /// <returns>The window in file samples.</returns>
    public TerrainClipmapSpan WindowSamples(int level, TerrainClipmapAxis axis)
    {
        var center = CenterSample(level, axis);
        var half = (WindowTexels(level) / 2) << level;
        return new TerrainClipmapSpan(center - half, center + half);
    }

    /// <summary>A level's window on one axis in world units, half-open.</summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <param name="axis">The axis.</param>
    /// <returns>The window in world units.</returns>
    public TerrainClipmapSpan WindowWorld(int level, TerrainClipmapAxis axis)
    {
        return ToWorld(WindowSamples(level, axis), axis);
    }

    /// <summary>
    ///     A level's first texel on one axis, g0_L = window start / 2^L (exact: the start is a multiple of 16 samples),
    ///     the texel origin <c>BtdFile.ReadLevelWindow</c> takes.
    /// </summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <param name="axis">The axis.</param>
    /// <returns>The first texel (negative past the file's west or south edge).</returns>
    public int TexelOrigin(int level, TerrainClipmapAxis axis)
    {
        return WindowSamples(level, axis).Start >> level;
    }

    /// <summary>
    ///     The signed patches a drawn level draws on one axis, half-open: -n/2 .. n/2, less level 4's last patch (its
    ///     column 63 and row 63; Read), and clipped to the next coarser DRAWN level's window (fix pass BEH-3, Ours): a
    ///     level is drawn only inside that window, itself so clipped, so no vertex it draws needs a coarser texel past
    ///     the coarser window. The windows nest at every width but 16,384 (design 5.6), so the clip changes nothing
    ///     there; at 16,384 level 0 can pass level 4's window by up to 16 cells on one or two sides, and is cut at
    ///     level 4's window edge, exactly: the two windows' starts differ by 16 (C_4 - C_0) samples, whole level-0
    ///     patches. The full-detail ground then ends at the coarsest grid's edge on those sides. A level hidden by
    ///     <see cref="FromCenters" /> is skipped (the next DRAWN level clips).
    /// </summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <param name="axis">The axis.</param>
    /// <returns>The first signed patch drawn and the one past the last (equal when none is drawn).</returns>
    /// <exception cref="ArgumentException">The level is not drawn.</exception>
    public TerrainClipmapSpan DrawnPatchSpan(int level, TerrainClipmapAxis axis)
    {
        RequireDrawn(level);
        var half = PatchesPerSide(level) / 2;
        var first = -half;
        var end = level == CoarsestLevel ? half - 1 : half;
        if (NextDrawnLevel(level) is { } coarse)
        {
            var clip = ClipSamples(coarse, axis);
            double size = SamplesPerPatch(level);
            var center = CenterSample(level, axis);
            first = Math.Max(first, (int)Math.Ceiling((clip.Start - center) / size));
            end = Math.Min(end, (int)Math.Floor((clip.End - center) / size));
        }

        return new TerrainClipmapSpan(first, Math.Max(first, end));
    }

    /// <summary>
    ///     A drawn level's drawn rectangle on one axis in absolute file samples: its <see cref="DrawnPatchSpan" />, so
    ///     its window less level 4's column 63 and row 63 (the last patch on each axis; Read) and less what passes the
    ///     next coarser drawn level's window (fix pass BEH-3; only at a level 0 of 16,384). The ring hole is interior
    ///     at the game's width and is not subtracted.
    /// </summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <param name="axis">The axis.</param>
    /// <returns>The drawn range in file samples.</returns>
    /// <exception cref="ArgumentException">The level is not drawn.</exception>
    public TerrainClipmapSpan DrawnSamples(int level, TerrainClipmapAxis axis)
    {
        var patches = DrawnPatchSpan(level, axis);
        var size = SamplesPerPatch(level);
        var center = CenterSample(level, axis);
        return new TerrainClipmapSpan(center + (patches.Start * size), center + (patches.End * size));
    }

    /// <summary>A drawn level's drawn rectangle on one axis in world units (<see cref="DrawnSamples" />).</summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <param name="axis">The axis.</param>
    /// <returns>The drawn range in world units.</returns>
    /// <exception cref="ArgumentException">The level is not drawn.</exception>
    public TerrainClipmapSpan DrawnWorld(int level, TerrainClipmapAxis axis)
    {
        return ToWorld(DrawnSamples(level, axis), axis);
    }

    /// <summary>
    ///     The distances from the camera to a drawn level's drawn edges, in world units (design r2 5.5: at the center
    ///     of cell (0, 0) level 4 ends +x 260,096, -x 256,000, +y 264,192, -y 251,904).
    /// </summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <returns>The four distances.</returns>
    /// <exception cref="ArgumentException">The level is not drawn.</exception>
    public TerrainClipmapEdges DrawnEdgesFromCamera(int level)
    {
        var x = DrawnWorld(level, TerrainClipmapAxis.X);
        var y = DrawnWorld(level, TerrainClipmapAxis.Y);
        return new TerrainClipmapEdges(x.End - CameraX, CameraX - x.Start, y.End - CameraY, CameraY - y.Start);
    }

    /// <summary>
    ///     How far a drawn level's drawn rectangle reaches past each file edge, in cells (negative: it ends inside the
    ///     file). East is (drawn end - res) / 128, west is (0 - drawn start) / 128, likewise north and south (design r2
    ///     5.8; EDGE row 4, Emulated; s2 equal).
    /// </summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <returns>East as PlusX, west as MinusX, north as PlusY, south as MinusY.</returns>
    /// <exception cref="ArgumentException">The level is not drawn.</exception>
    public TerrainClipmapEdges ReachPastFileCells(int level)
    {
        const double samplesPerCell = TerrainClipmapLayout.SamplesPerCell;
        var x = DrawnSamples(level, TerrainClipmapAxis.X);
        var y = DrawnSamples(level, TerrainClipmapAxis.Y);
        return new TerrainClipmapEdges(
            (x.End - Layout.SampleResolutionX) / samplesPerCell,
            -x.Start / samplesPerCell,
            (y.End - Layout.SampleResolutionY) / samplesPerCell,
            -y.Start / samplesPerCell);
    }

    /// <summary>
    ///     The file samples a patch covers on one axis, half-open: [16 C_L + res/2 + 16 x 2^L p, + 16 x 2^L).
    /// </summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <param name="axis">The axis.</param>
    /// <param name="index">The signed patch index, -n/2 .. n/2 - 1.</param>
    /// <returns>The patch's samples.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level or the index is out of range.</exception>
    public TerrainClipmapSpan PatchSamples(int level, TerrainClipmapAxis axis, int index)
    {
        ValidatePatchIndex(level, index, nameof(index));
        var size = SamplesPerPatch(level);
        var start = CenterSample(level, axis) + (index * size);
        return new TerrainClipmapSpan(start, start + size);
    }

    /// <summary>
    ///     A drawn level's ring hole: the previous drawn level's drawn rectangle (its window, clipped as
    ///     <see cref="DrawnPatchSpan" /> says: only at a level 0 of 16,384) in this level's signed patch units (design
    ///     5.3: at the game's width [d - 16, d + 16), d = (C_{L-1} - C_L) / 2^L; 5.6 on a wider level 0).
    /// </summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <returns>The hole, or null when the level is not drawn or is the first drawn level (level 0).</returns>
    public TerrainClipmapHole? Hole(int level)
    {
        var previous = PreviousDrawnLevel(level);
        if (previous is not { } fine)
        {
            return null;
        }

        double size = SamplesPerPatch(level);
        var innerX = DrawnSamples(fine, TerrainClipmapAxis.X);
        var innerY = DrawnSamples(fine, TerrainClipmapAxis.Y);
        var centerX = CenterSample(level, TerrainClipmapAxis.X);
        var centerY = CenterSample(level, TerrainClipmapAxis.Y);
        return new TerrainClipmapHole((innerX.Start - centerX) / size, (innerX.End - centerX) / size,
            (innerY.Start - centerY) / size, (innerY.End - centerY) / size);
    }

    /// <summary>
    ///     The finer drawn level whose window a level clips in its pixel program, or -1 (FO76-GROUND-SEAMS D1, Ours):
    ///     the previous drawn level when the level's <see cref="Hole" /> has positive area on both axes and at least
    ///     one of its four edges is not a whole number of this level's patches, else -1. The view cut skips a coarser
    ///     patch only when it lies wholly inside the hole, so with whole-number edges no kept patch overlaps the finer
    ///     window and nothing needs a pixel clip (the game's width with every level drawn, for any camera and refill);
    ///     with a fractional edge the straddling patches are kept and overlap it (the drawn pairs (0, 3), (0, 4) and
    ///     (1, 4): a level 0 of 4,096 texels or wider, or hidden levels that leave level 0 next to level 3 or 4, or
    ///     level 1 next to level 4 (at the game's width two or more consecutive hidden levels; at 8 cells level 2
    ///     alone)). The hole's edges are exact in double.
    /// </summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <returns>
    ///     The finer level to clip, or -1 when the level is not drawn, has no hole, or its hole is whole.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is not 0 to 4.</exception>
    public int FinerClipLevel(int level)
    {
        TerrainClipmapLayout.ValidateLevel(level);
        if (Hole(level) is not { } hole || PreviousDrawnLevel(level) is not { } finer)
        {
            return -1;
        }

        if (hole.EndX <= hole.StartX || hole.EndY <= hole.StartY)
        {
            return -1;
        }

        return IsWhole(hole.StartX) && IsWhole(hole.EndX) && IsWhole(hole.StartY) && IsWhole(hole.EndY) ? -1 : finer;
    }

    /// <summary>
    ///     True when a level draws patch (<paramref name="patchX" />, <paramref name="patchY" />) in the no-camera
    ///     state: the level is drawn, the index is in range, it lies in the level's <see cref="DrawnPatchSpan" /> on
    ///     both axes (so it is not level 4's column or row 63, signed 31, and not past the next coarser drawn level's
    ///     window), and it does not lie wholly inside the ring hole.
    /// </summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <param name="patchX">The signed patch index on X.</param>
    /// <param name="patchY">The signed patch index on Y.</param>
    /// <returns>True when drawn; false for an index out of range.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is not 0 to 4.</exception>
    public bool IsPatchDrawn(int level, int patchX, int patchY)
    {
        if (!IsDrawn(level))
        {
            return false;
        }

        var half = PatchesPerSide(level) / 2;
        if (patchX < -half || patchX >= half || patchY < -half || patchY >= half)
        {
            return false;
        }

        if (!DrawnPatchSpan(level, TerrainClipmapAxis.X).Contains(patchX) ||
            !DrawnPatchSpan(level, TerrainClipmapAxis.Y).Contains(patchY))
        {
            return false;
        }

        return Hole(level) is not { } hole || !hole.HoldsWhole(patchX, patchY);
    }

    /// <summary>
    ///     The level and patch that draw a ground point: the finest drawn level whose drawn rectangle holds it (the
    ///     windows nest, so a point in a level's hole is held by a finer level first; on a wider level 0 the next
    ///     level's pixels inside level 0's window are clipped, design 5.6). Null where no level draws (past level 4's
    ///     drawn rectangle, its column 63 and row 63 included).
    /// </summary>
    /// <param name="x">The world X.</param>
    /// <param name="y">The world Y.</param>
    /// <returns>The drawing patch, or null.</returns>
    public TerrainClipmapPatch? DrawnLevelAt(double x, double y)
    {
        var sampleX = (x / UnitsPerSample) + Layout.HalfResolution(TerrainClipmapAxis.X);
        var sampleY = (y / UnitsPerSample) + Layout.HalfResolution(TerrainClipmapAxis.Y);
        foreach (var level in _drawnLevels)
        {
            if (!DrawnSamples(level, TerrainClipmapAxis.X).Contains(sampleX) ||
                !DrawnSamples(level, TerrainClipmapAxis.Y).Contains(sampleY))
            {
                continue;
            }

            double size = SamplesPerPatch(level);
            var patchX = (int)Math.Floor((sampleX - CenterSample(level, TerrainClipmapAxis.X)) / size);
            var patchY = (int)Math.Floor((sampleY - CenterSample(level, TerrainClipmapAxis.Y)) / size);
            return new TerrainClipmapPatch(level, patchX, patchY);
        }

        return null;
    }

    /// <summary>
    ///     Where a patch lies against the file (design r2 5.8, the counter of EDGE <c>v4_emulate.py</c>): wholly past
    ///     when, on either axis, its first sample is at or past res or its end is at or before 0; partly when it
    ///     crosses an edge; else inside. The file is the header's resolution, [0, res) on each axis.
    /// </summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <param name="patchX">The signed patch index on X.</param>
    /// <param name="patchY">The signed patch index on Y.</param>
    /// <returns>The patch's extent against the file.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level or an index is out of range.</exception>
    public TerrainClipmapFileExtent PatchFileExtent(int level, int patchX, int patchY)
    {
        ValidatePatchIndex(level, patchX, nameof(patchX));
        ValidatePatchIndex(level, patchY, nameof(patchY));
        var x = Classify(PatchSamples(level, TerrainClipmapAxis.X, patchX), Layout.SampleResolutionX);
        var y = Classify(PatchSamples(level, TerrainClipmapAxis.Y, patchY), Layout.SampleResolutionY);
        if (x == TerrainClipmapFileExtent.WhollyPast || y == TerrainClipmapFileExtent.WhollyPast)
        {
            return TerrainClipmapFileExtent.WhollyPast;
        }

        return x == TerrainClipmapFileExtent.Partly || y == TerrainClipmapFileExtent.Partly
            ? TerrainClipmapFileExtent.Partly
            : TerrainClipmapFileExtent.Inside;
    }

    /// <summary>
    ///     A level's drawn patches in the no-camera state and how many lie wholly or partly past the file (design r2
    ///     5.8: at the center of cell (100, 100) 3,072 / 2,308 / 2,304 / 2,414 / 2,063 wholly past; patches drawn 4,096
    ///     / 3,072 / 3,072 / 3,072 / 2,945 at the game's width).
    /// </summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <returns>The census; all zero for a level not drawn.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is not 0 to 4.</exception>
    public TerrainClipmapPatchCensus Census(int level)
    {
        if (!IsDrawn(level))
        {
            return default;
        }

        var half = PatchesPerSide(level) / 2;
        if (level == 0)
        {
            // Level 0 has no hole and no clamp: a rectangle (its drawn patch span on each axis); count and combine.
            var spanX = DrawnPatchSpan(level, TerrainClipmapAxis.X);
            var spanY = DrawnPatchSpan(level, TerrainClipmapAxis.Y);
            var (insideX, pastX) = AxisCounts(level, TerrainClipmapAxis.X, spanX);
            var (insideY, pastY) = AxisCounts(level, TerrainClipmapAxis.Y, spanY);
            var drawnCount = spanX.Length * spanY.Length;
            var notPast = (spanX.Length - pastX) * (spanY.Length - pastY);
            return new TerrainClipmapPatchCensus(drawnCount, drawnCount - notPast, notPast - (insideX * insideY));
        }

        var drawn = 0;
        var whollyPast = 0;
        var partly = 0;
        for (var patchY = -half; patchY < half; patchY++)
        {
            for (var patchX = -half; patchX < half; patchX++)
            {
                if (!IsPatchDrawn(level, patchX, patchY))
                {
                    continue;
                }

                drawn++;
                var extent = PatchFileExtent(level, patchX, patchY);
                if (extent == TerrainClipmapFileExtent.WhollyPast)
                {
                    whollyPast++;
                }
                else if (extent == TerrainClipmapFileExtent.Partly)
                {
                    partly++;
                }
            }
        }

        return new TerrainClipmapPatchCensus(drawn, whollyPast, partly);
    }

    /// <summary>
    ///     The patches all drawn levels draw in the no-camera state (16,257 at the game's width; design r2 2.2).
    /// </summary>
    /// <returns>The total.</returns>
    public int TotalPatchesDrawn()
    {
        var total = 0;
        foreach (var level in _drawnLevels)
        {
            total += Census(level).Drawn;
        }

        return total;
    }

    private static TerrainClipmapFileExtent Classify(TerrainClipmapSpan samples, int resolution)
    {
        if (samples.Start >= resolution || samples.End <= 0)
        {
            return TerrainClipmapFileExtent.WhollyPast;
        }

        return samples.Start < 0 || samples.End > resolution
            ? TerrainClipmapFileExtent.Partly
            : TerrainClipmapFileExtent.Inside;
    }

    private static bool IsWhole(double value) => Math.Floor(value) == value;

    private static void ValidateCamera(double coordinate, string name)
    {
        if (!double.IsFinite(coordinate) || Math.Abs(coordinate) > LargestCameraCoordinate)
        {
            throw new ArgumentOutOfRangeException(name, coordinate,
                "a camera coordinate must be finite and at most 2^28 world units from the world's origin");
        }
    }

    private static void ValidateCenter(TerrainClipmapLayout layout, int level, TerrainClipmapAxis axis, int center,
        string name)
    {
        var step = layout.Step(level);
        var largest = ((long)LargestCameraCoordinate / TerrainClipmapLayout.UnitsPerSnapUnit) + step;
        if (((long)center - layout.Origin(level, axis)) % step != 0 || Math.Abs((long)center) > largest)
        {
            throw new ArgumentOutOfRangeException(name, center,
                string.Create(CultureInfo.InvariantCulture,
                    $"a level-{level} center is its origin {layout.Origin(level, axis)} plus a whole number of " +
                    $"{step}-unit steps, at most {largest} snap units from the world's origin"));
        }
    }

    private static double FarthestCorner(double cameraX, double cameraY, TerrainClipmapSpan x, TerrainClipmapSpan y)
    {
        var dx = Math.Max(Math.Abs(x.Start - cameraX), Math.Abs(x.End - cameraX));
        var dy = Math.Max(Math.Abs(y.Start - cameraY), Math.Abs(y.End - cameraY));
        return Math.Sqrt((dx * dx) + (dy * dy));
    }

    private (int Inside, int WhollyPast) AxisCounts(int level, TerrainClipmapAxis axis, TerrainClipmapSpan patches)
    {
        var inside = 0;
        var whollyPast = 0;
        var resolution = Layout.SampleResolution(axis);
        for (var index = patches.Start; index < patches.End; index++)
        {
            var extent = Classify(PatchSamples(level, axis, index), resolution);
            if (extent == TerrainClipmapFileExtent.Inside)
            {
                inside++;
            }
            else if (extent == TerrainClipmapFileExtent.WhollyPast)
            {
                whollyPast++;
            }
        }

        return (inside, whollyPast);
    }

    private double ComputeReach()
    {
        var reach = 0.0;
        foreach (var level in _drawnLevels)
        {
            if (level == 0)
            {
                // Level 0 has no hole and no clamp: its farthest patch corner is a corner of its window.
                reach = Math.Max(reach, FarthestCorner(CameraX, CameraY, DrawnWorld(0, TerrainClipmapAxis.X),
                    DrawnWorld(0, TerrainClipmapAxis.Y)));
                continue;
            }

            var half = PatchesPerSide(level) / 2;
            for (var patchY = -half; patchY < half; patchY++)
            {
                for (var patchX = -half; patchX < half; patchX++)
                {
                    if (IsPatchDrawn(level, patchX, patchY))
                    {
                        reach = Math.Max(reach, FarthestCorner(CameraX, CameraY,
                            ToWorld(PatchSamples(level, TerrainClipmapAxis.X, patchX), TerrainClipmapAxis.X),
                            ToWorld(PatchSamples(level, TerrainClipmapAxis.Y, patchY), TerrainClipmapAxis.Y)));
                    }
                }
            }
        }

        return reach;
    }

    // The drawn level after a drawn level (its seams' and its clip's), or null for the last.
    private int? NextDrawnLevel(int level)
    {
        var index = Array.IndexOf(_drawnLevels, level);
        return index >= 0 && index + 1 < _drawnLevels.Length ? _drawnLevels[index + 1] : null;
    }

    // A drawn level's window in file samples, clipped to the next coarser drawn level's clipped window (BEH-3).
    private TerrainClipmapSpan ClipSamples(int level, TerrainClipmapAxis axis)
    {
        var window = WindowSamples(level, axis);
        if (NextDrawnLevel(level) is not { } coarse)
        {
            return window;
        }

        var outer = ClipSamples(coarse, axis);
        var start = Math.Max(window.Start, outer.Start);
        return new TerrainClipmapSpan(start, Math.Max(start, Math.Min(window.End, outer.End)));
    }

    private TerrainClipmapSpan ToWorld(TerrainClipmapSpan samples, TerrainClipmapAxis axis)
    {
        var half = Layout.HalfResolution(axis);
        return new TerrainClipmapSpan((samples.Start - half) * UnitsPerSample, (samples.End - half) * UnitsPerSample);
    }

    private void RequireDrawn(int level)
    {
        if (!IsDrawn(level))
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture,
                    $"level {level} is not drawn at a level-0 width of {Level0Width} texels"), nameof(level));
        }
    }

    private void ValidatePatchIndex(int level, int index, string name)
    {
        var half = PatchesPerSide(level) / 2;
        if (index < -half || index >= half)
        {
            throw new ArgumentOutOfRangeException(name, index,
                string.Create(CultureInfo.InvariantCulture,
                    $"a level-{level} patch index is {-half} to {half - 1}"));
        }
    }
}
