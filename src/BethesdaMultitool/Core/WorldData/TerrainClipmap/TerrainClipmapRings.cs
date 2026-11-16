using System.Globalization;

namespace BethesdaMultitool.Core.WorldData.TerrainClipmap;

/// <summary>
///     The rings of Fallout 76's five terrain grids for one frame: which patches each level draws, and which of a
///     level's vertices take the next coarser level's heights (design r2 5.3, 5.4 and 5.6; FO76-CLIPMAP
///     verify/VERDICT.md rows 10 and 15, FO76-EDGE-READS verify/VERDICT.md rows 2, 5, 7 and 8).
///     <para>
///         Patches (Read): level 0 draws all its patches; a level L of 1 to 4 draws its 64 x 64 patches less the ring
///         hole, the previous drawn level's window (<see cref="TerrainClipmapFrame.Hole" />); level 4 never draws its
///         column 63 or row 63 (signed index 31, the level-4 clamp). One level per patch, no morph and no blend. The
///         enumeration is the frame's <see cref="TerrainClipmapFrame.IsPatchDrawn" />, in the game's loop order: rows
///         south to north, columns west to east (EDGE row 5). Everything here is the no-camera state: the view cut of
///         design 5.7 keeps a subset of each row and is applied by the caller (<see cref="TerrainClipmapViewOutline" />
///         holds its read parts; the row rasterizer is not read and not here).
///     </para>
///     <para>
///         Vertices (design 5.4): the game gives the outer edges of a level L below 4 a factor of 8 or less, so their
///         vertices sit on even level-L texels, which hold level L + 1's samples, and samples level L + 1 on every
///         boundary vertex of patch 31 (Read, EDGE rows 7 and 8). BMT draws every texel (a fixed factor 16, Ours, D3)
///         and decides by POSITION, so that two patches sharing a vertex agree: a level-L vertex, L below 4, takes the
///         next drawn level when it lies (a) on any edge of a patch in the level's last column or last row (signed
///         index n/2 - 1: 31 at the game's width; Read, and the patch-30 sides of that patch's west and south edges,
///         Ours), or (b) on the level's outer boundary, any of the four sides (the game's factor-8 surface, Ours). The
///         inner boundary (the edges facing the ring hole) keeps the level's own samples. Level 4 takes no other level.
///         On a wider level 0 (5.6, Ours) the same two rules hold with the level's own last column and row and its
///         whole outer boundary, and the level taken is the next DRAWN level.
///     </para>
/// </summary>
internal static class TerrainClipmapRings
{
    private const int CoarsestLevel = TerrainClipmapLayout.CoarsestLevel;

    private const int PatchTexels = TerrainClipmapLayout.PatchTexels;

    /// <summary>
    ///     The patches a level draws in the no-camera state, rows south to north and columns west to east (the
    ///     game's loop order): 4,096 / 3,072 / 3,072 / 3,072 / 2,945 at the game's width (design r2 5.5).
    /// </summary>
    /// <param name="frame">The frame.</param>
    /// <param name="level">The level, 0 to 4.</param>
    /// <returns>The drawn patches by signed index; empty for a level not drawn.</returns>
    /// <exception cref="ArgumentNullException">The frame is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The level is not 0 to 4.</exception>
    public static IReadOnlyList<TerrainClipmapPatch> DrawnPatches(TerrainClipmapFrame frame, int level)
    {
        ArgumentNullException.ThrowIfNull(frame);
        TerrainClipmapLayout.ValidateLevel(level);
        if (!frame.IsDrawn(level))
        {
            return [];
        }

        var half = frame.PatchesPerSide(level) / 2;
        var patches = new List<TerrainClipmapPatch>(4 * half * half);
        for (var patchY = -half; patchY < half; patchY++)
        {
            for (var patchX = -half; patchX < half; patchX++)
            {
                if (frame.IsPatchDrawn(level, patchX, patchY))
                {
                    patches.Add(new TerrainClipmapPatch(level, patchX, patchY));
                }
            }
        }

        return patches;
    }

    /// <summary>The number of patches a level draws in the no-camera state (<see cref="DrawnPatches" />).</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="level">The level, 0 to 4.</param>
    /// <returns>The count; 0 for a level not drawn.</returns>
    /// <exception cref="ArgumentNullException">The frame is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The level is not 0 to 4.</exception>
    public static int CountDrawn(TerrainClipmapFrame frame, int level)
    {
        return DrawnPatches(frame, level).Count;
    }

    /// <summary>
    ///     The drawn level after <paramref name="level" />, the one whose heights the level's seam vertices take: L + 1
    ///     at the game's width; on a wider level 0 the next level kept (design 5.6).
    /// </summary>
    /// <param name="frame">The frame.</param>
    /// <param name="level">The level, 0 to 4.</param>
    /// <returns>The next drawn level, or null for level 4 or a level not drawn.</returns>
    /// <exception cref="ArgumentNullException">The frame is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The level is not 0 to 4.</exception>
    public static int? NextDrawnLevel(TerrainClipmapFrame frame, int level)
    {
        ArgumentNullException.ThrowIfNull(frame);
        TerrainClipmapLayout.ValidateLevel(level);
        if (!frame.IsDrawn(level))
        {
            return null;
        }

        for (var next = level + 1; next <= CoarsestLevel; next++)
        {
            if (frame.IsDrawn(next))
            {
                return next;
            }
        }

        return null;
    }

    /// <summary>
    ///     True when the level-<paramref name="level" /> vertex at texel (<paramref name="texelX" />,
    ///     <paramref name="texelY" />) takes the next drawn level's heights (design r2 5.4, rules a and b; none at
    ///     level 4). Texels are the level's own absolute texels (file sample = texel &lt;&lt; level), the space of
    ///     <see cref="TerrainClipmapFrame.TexelOrigin" /> and <c>BtdFile.ReadLevelWindow</c>. With u and v the vertex
    ///     counted from the level's texel origin and W the window side
    ///     (<see cref="TerrainClipmapFrame.WindowTexels" />: 1,024, level 0 W0): (b) u or v is 0 or W; (a) u is W - 16
    ///     (the last column's west edge, which is also patch n/2 - 2's east edge), or v is W - 16, or u is at least W -
    ///     16 on a row line (v a multiple of 16), or v is at least W - 16 on a column line. The rule is by position
    ///     only: it does not ask whether a patch touching the vertex is drawn (at the game's width the hole never
    ///     reaches the outer boundary or the last column and row, design 5.3).
    /// </summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <param name="frame">The frame.</param>
    /// <param name="texelX">The vertex's absolute level texel on X.</param>
    /// <param name="texelY">The vertex's absolute level texel on Y.</param>
    /// <returns>True when the vertex samples the next drawn level; false at level 4 and outside the window.</returns>
    /// <exception cref="ArgumentNullException">The frame is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The level is not 0 to 4.</exception>
    /// <exception cref="ArgumentException">The level is not drawn.</exception>
    public static bool TakesCoarserLevel(int level, TerrainClipmapFrame frame, int texelX, int texelY)
    {
        ArgumentNullException.ThrowIfNull(frame);
        TerrainClipmapLayout.ValidateLevel(level);
        if (!frame.IsDrawn(level))
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture,
                    $"level {level} is not drawn at a level-0 width of {frame.Level0Width} texels"), nameof(level));
        }

        if (level == CoarsestLevel)
        {
            // Level 4 has no outer code and never draws patch 31 (EDGE rows 2 and 7).
            return false;
        }

        long side = frame.WindowTexels(level);
        var u = (long)texelX - frame.TexelOrigin(level, TerrainClipmapAxis.X);
        var v = (long)texelY - frame.TexelOrigin(level, TerrainClipmapAxis.Y);
        if (u < 0 || u > side || v < 0 || v > side)
        {
            return false;
        }

        // (b) The outer boundary, all four sides.
        if (u == 0 || u == side || v == 0 || v == side)
        {
            return true;
        }

        // (a) Any edge of a patch in the last column or the last row.
        var lastStart = side - PatchTexels;
        var onRowLine = v % PatchTexels == 0;
        var onColumnLine = u % PatchTexels == 0;
        return u == lastStart || v == lastStart || (onRowLine && u >= lastStart) || (onColumnLine && v >= lastStart);
    }
}
