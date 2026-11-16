using System.Globalization;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

namespace BethesdaMultitool.Core.WorldData.TerrainClipmap;

/// <summary>
///     The memory of Fallout 76's terrain grids as BMT holds them, as pure numbers per level-0 width W0 (design r2 3.1
///     and 5.6; addendum of November 15, B1 to B3 and B10; Ours, new): the level textures, the per-pass instance
///     lists, the game-width floor the store creates with live admission off, the staging bands that fit the store's
///     own <see cref="GpuTerrainStagingRing12" />, and the cells of the Ground detail memory step. Nothing here touches
///     a device: the store charges every native child at its device-reported size (B1.3), so these are the LOGICAL
///     bytes the design's tables count, never the admission's numbers.
///     <para>
///         Textures (design 3.1, Read formats): per drawn level three planes of 2 bytes a texel, height R16_UNORM,
///         normal R8G8_SNORM and land-texture word R16_UNORM, W x W texels (W = 1,024, level 0 W0); the levels drawn
///         are those of <see cref="TerrainClipmapFrame" /> (5.6: level L of 1 to 3 only while 2^L &gt; W0 / 1,024). 30
///         / 42 / 108 / 390 / 1,542 MiB at W0 1,024 / 2,048 / 4,096 / 8,192 / 16,384 (design 5.6's table, K2 column).
///     </para>
///     <para>
///         Instance lists (design 5.6, Ours): one 4-byte entry a listed patch; the bound is 16,257 exactly at the
///         game's width, else n0^2 + 4,096 per drawn level 1 to 3 + 2,945 (holes not subtracted). One list per pass and
///         frame in flight: five passes (live, mirror, shadow, GUI capture, profiler capture; design R2-30) times
///         <see cref="GpuCommandRecorder12.FramesInFlight" /> (2 at the pinned Shared commit, Read). The design's "5
///         passes x 2 frames in flight" assumes every pass draws in one frame (not read).
///     </para>
///     <para>
///         Bands (addendum B3.2 and B3.3): a strip is copied in row bands, each staged in ONE reservation of the
///         store's ring holding its three planes. A plane's rows are pitched to 256 bytes and each plane starts on a
///         512-byte placement (the D3D12 copy rules, Read in <c>GpuTextureCache12</c>'s use of
///         <c>GetCopyableFootprints</c>); the ring aligns its regions to 16 only, so a band reserves 511 bytes more and
///         aligns inside its region (B3.3). The band limit is the ring's own sizing rule turned around at its MINIMUM
///         (part B, section 1: "include the minimum staging ring in the initial floor bootstrap"): the largest upload
///         for which a ring sized for <see cref="GpuTerrainStagingRing12.UploadsPerFrameAllowance" /> (8) uploads a
///         frame over <see cref="GpuTerrainStagingRing12.GenerationsHeld" /> (3) generations stays the minimum ring,
///         <see cref="GpuTerrainStagingRing12.MinCapacityBytes" /> / 24 = 174,762 bytes. GenerationsHeld is
///         <c>GpuCommandRecorder12.FramesInFlight</c> + 1; FramesInFlight is Shared's
///         <c>NativeFrameRecorder.FramesInFlight</c>, 2 (Read: <c>GpuCommandRecorder12.cs</c>:17 and
///         <c>NativeFrameRecorder.cs</c>:22 at the pinned Shared commit 53ca22119). The ring plans its capacity from
///         its FIRST request (<c>GpuTerrainStagingRing12.EnsureCreated</c>), so the store's bootstrap reserves
///         <see cref="RingPlanningRequestBytes" /> first; the ring is then exactly the minimum, 4,194,304 bytes, and
///         every band at every width fits it. A wide level 0 therefore fills slowly through it (stated limit; a
///         larger ring is the integrator's later decision).
///     </para>
///     <para>
///         Sets (part B, C1 and C2): the FLOOR, created at world load with live admission off, is the game-width set
///         (textures, quadrant map and texture-set table, lists) PLUS the ring at its planned capacity. The game-width
///         set is kept while the world is loaded; a wider level 0 is a second, EXTRA set (its own textures and lists)
///         beside it, so every width above the game's counts both (<see cref="TotalBytes" />).
///     </para>
/// </summary>
internal static class TerrainClipmapMemoryPlan
{
    /// <summary>Planes a level holds in K2: height, normal and land-texture word (design 3.1; K3 adds color).</summary>
    public const int PlaneCount = 3;

    /// <summary>Bytes a texel of every K2 plane: R16_UNORM, R8G8_SNORM and R16_UNORM are 2 bytes each (Read).</summary>
    public const int BytesPerTexel = 2;

    /// <summary>
    ///     D3D12's row pitch alignment for a buffer-to-texture copy (D3D12_TEXTURE_DATA_PITCH_ALIGNMENT).
    /// </summary>
    public const int RowPitchAlignment = 256;

    /// <summary>
    ///     D3D12's placement alignment for a buffer-to-texture copy (D3D12_TEXTURE_DATA_PLACEMENT_ALIGNMENT).
    /// </summary>
    public const int PlacementAlignment = 512;

    /// <summary>Bytes of one instance-list entry (one uint a patch, design 3.1).</summary>
    public const int BytesPerListEntry = sizeof(uint);

    /// <summary>
    ///     The passes that each build their own list in one frame: live color, mirror, shadow, GUI capture and
    ///     profiler capture (design R2-30, 5.6's "5 passes"; whether all five draw in one frame is not read).
    /// </summary>
    public const int ListPasses = 5;

    /// <summary>Lists that can be alive at once: <see cref="ListPasses" /> x frames in flight.</summary>
    public const int ListsPerFrameSet = ListPasses * GpuCommandRecorder12.FramesInFlight;

    /// <summary>
    ///     The largest staging reservation of one band (174,762 bytes): the ring's MINIMUM divided by the uploads it
    ///     is sized to hold at once (<see cref="GpuTerrainStagingRing12.UploadsPerFrameAllowance" /> x
    ///     <see cref="GpuTerrainStagingRing12.GenerationsHeld" />), rounded down (Ours, addendum B3.2; part B, C1).
    /// </summary>
    public const long BandBytesLimit = GpuTerrainStagingRing12.MinCapacityBytes /
                                       (GpuTerrainStagingRing12.UploadsPerFrameAllowance *
                                        GpuTerrainStagingRing12.GenerationsHeld);

    /// <summary>Level-0 texels per cell of the Ground detail row's radius: W0 / 256 cells (addendum B10, C1).</summary>
    public const int TexelsPerFullDetailCell = 2 * TerrainClipmapLayout.SamplesPerCell;

    /// <summary>
    ///     The Ground detail memory step's floor in cells: the game's width (1,024 / 256 = 4; addendum B10:
    ///     <c>new FullDetailMemoryPolicy(requestedCells: 4, minimumCells: 4, step: 2)</c>).
    /// </summary>
    public const float GroundMemoryMinimumCells = TerrainClipmapFrame.GameLevel0Width / (float)TexelsPerFullDetailCell;

    /// <summary>The Ground detail memory step's divisor: halving, 64, 32, 16, 8, 4 cells (addendum B10).</summary>
    public const float GroundMemoryStep = 2f;

    // One plane's largest staged bytes in a band: (174,762 - 511) / 3 = 58,083, down to a multiple of 512: 57,856.
    private const long PlaneBytesLimit =
        (BandBytesLimit - (PlacementAlignment - 1)) / PlaneCount / PlacementAlignment * PlacementAlignment;

    // Level 4 without its column and row 63 (63 x 63 = 3,969) less its hole of 32 x 32: 2,945 (EDGE rows 2 and 5).
    private const int Level4Patches =
        ((TerrainClipmapLayout.PatchesPerSide - 1) * (TerrainClipmapLayout.PatchesPerSide - 1)) -
        (TerrainClipmapLayout.PatchesPerSide * TerrainClipmapLayout.PatchesPerSide / 4);

    /// <summary>
    ///     The largest reservation any band takes, at any width (the game's included): 511 + 3 x the plane limit
    ///     (57,856 bytes, the largest multiple of 512 at most (174,762 - 511) / 3) = 174,079 bytes; a band of 128
    ///     texels at 226 rows (pitch 256) or 256 texels at 113 rows (pitch 512) reaches it. The store's bootstrap
    ///     makes this its ring's FIRST request (part B, C1; the ring plans its capacity from its first request), so
    ///     the ring is born at <see cref="RingCapacityBytes" /> before the live hold is enabled.
    /// </summary>
    public static long RingPlanningRequestBytes => PlacementAlignment - 1 + (PlaneCount * PlaneBytesLimit);

    /// <summary>
    ///     The ring's capacity in the floor (part B, C1): <see cref="GpuTerrainStagingRing12.PlanCapacityBytes" /> of
    ///     <see cref="RingPlanningRequestBytes" /> (174,079 x 24 = 4,177,896, clamped up to the minimum 4,194,304
    ///     bytes), never below <see cref="GpuTerrainStagingRing12.MinCapacityBytes" />: the floor holds exactly the
    ///     minimum ring. Every band at every width is at most <see cref="RingPlanningRequestBytes" />, so a wider
    ///     level 0 never needs the ring to regrow; it only fills more slowly (<see cref="RingBytesPerFrame" />).
    /// </summary>
    public static long RingCapacityBytes =>
        Math.Max(GpuTerrainStagingRing12.PlanCapacityBytes(RingPlanningRequestBytes),
            GpuTerrainStagingRing12.MinCapacityBytes);

    /// <summary>
    ///     The staging one frame can use while the ring holds <see cref="GpuTerrainStagingRing12.GenerationsHeld" />
    ///     frames of copies: <see cref="RingCapacityBytes" /> / 3 = 1,398,101 bytes (arithmetic, not measured).
    /// </summary>
    public static long RingBytesPerFrame => RingCapacityBytes / GpuTerrainStagingRing12.GenerationsHeld;

    /// <summary>
    ///     The bytes of the K2 level textures at a level-0 width: 3 planes x 2 bytes x W^2 per drawn level.
    /// </summary>
    /// <param name="level0Width">W0, a power of two from 1,024 to 16,384.</param>
    /// <returns>31,457,280 at 1,024 (30 MiB) up to 1,616,904,192 at 16,384 (1,542 MiB).</returns>
    /// <exception cref="ArgumentOutOfRangeException">The width is not a power of two from 1,024 to 16,384.</exception>
    public static long LevelTextureBytes(int level0Width)
    {
        ValidateWidth(level0Width);
        long total = 0;
        for (var level = 0; level < TerrainClipmapLayout.LevelCount; level++)
        {
            if (IsDrawn(level, level0Width))
            {
                long side = level == 0 ? level0Width : TerrainClipmapLayout.WindowTexels;
                total += PlaneCount * BytesPerTexel * side * side;
            }
        }

        return total;
    }

    /// <summary>
    ///     The instance-list bound at a level-0 width (design 5.6): 16,257 at the game's width (exact: the holes
    ///     nest), else n0^2 + 4,096 for each drawn level 1 to 3 + 2,945 (n0 = W0 / 16; holes not subtracted).
    /// </summary>
    /// <param name="level0Width">W0, a power of two from 1,024 to 16,384.</param>
    /// <returns>16,257 / 27,521 / 72,577 / 265,089 / 1,051,521 entries.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The width is not a power of two from 1,024 to 16,384.</exception>
    public static int InstanceListEntries(int level0Width)
    {
        ValidateWidth(level0Width);
        const int fullLevel = TerrainClipmapLayout.PatchesPerSide * TerrainClipmapLayout.PatchesPerSide;
        const int hole = fullLevel / 4;
        if (level0Width == TerrainClipmapFrame.GameLevel0Width)
        {
            // 4,096 + 3 x 3,072 + 2,945 (the game's cap: 48,771 indices / 3; EDGE row 5).
            return fullLevel + (3 * (fullLevel - hole)) + Level4Patches;
        }

        var n0 = level0Width / TerrainClipmapLayout.PatchTexels;
        var entries = n0 * n0;
        for (var level = 1; level < TerrainClipmapLayout.CoarsestLevel; level++)
        {
            if (IsDrawn(level, level0Width))
            {
                entries += fullLevel;
            }
        }

        return entries + Level4Patches;
    }

    /// <summary>One instance list's bytes at a level-0 width (4 bytes an entry).</summary>
    /// <param name="level0Width">W0, a power of two from 1,024 to 16,384.</param>
    /// <returns>65,028 bytes at 1,024; 4,206,084 at 16,384.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The width is not a power of two from 1,024 to 16,384.</exception>
    public static long InstanceListBytes(int level0Width)
    {
        return (long)InstanceListEntries(level0Width) * BytesPerListEntry;
    }

    /// <summary>
    ///     The bytes of every list that can be alive at once: <see cref="ListsPerFrameSet" /> lists (design 5.6's
    ///     "per frame" column: 0.6 MiB at 1,024, 40.1 MiB at 16,384).
    /// </summary>
    /// <param name="level0Width">W0, a power of two from 1,024 to 16,384.</param>
    /// <returns>650,280 bytes at 1,024.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The width is not a power of two from 1,024 to 16,384.</exception>
    public static long InstanceListSetBytes(int level0Width)
    {
        return InstanceListBytes(level0Width) * ListsPerFrameSet;
    }

    /// <summary>
    ///     The quadrant map's bytes: R32_FLOAT, 2 x cells a side on each axis (design 3.1: 402 x 402 = 0.62 MiB for
    ///     Appalachia's 201 x 201 cells).
    /// </summary>
    /// <param name="cellsX">The terrain file's cells on X.</param>
    /// <param name="cellsY">The terrain file's cells on Y.</param>
    /// <returns>(2 cellsX)(2 cellsY) x 4.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A cell count is not positive.</exception>
    public static long QuadrantMapBytes(int cellsX, int cellsY)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cellsX);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cellsY);
        return 2L * cellsX * 2L * cellsY * sizeof(float);
    }

    /// <summary>
    ///     The texture-set table's bytes: R32_FLOAT, 8 entries per distinct quadrant texture set (design 3.1).
    /// </summary>
    /// <param name="textureSets">The distinct quadrant texture sets of the world.</param>
    /// <returns>textureSets x 8 x 4.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The count is negative.</exception>
    public static long TextureSetTableBytes(int textureSets)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(textureSets);
        return 8L * textureSets * sizeof(float);
    }

    /// <summary>
    ///     The game-width set without the ring: the level textures at 1,024, the quadrant map, the texture-set table
    ///     and every list at 1,024 (addendum B1.4).
    /// </summary>
    /// <param name="cellsX">The terrain file's cells on X.</param>
    /// <param name="cellsY">The terrain file's cells on Y.</param>
    /// <param name="textureSets">The distinct quadrant texture sets of the world.</param>
    /// <returns>The set's logical bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A count is out of range.</exception>
    public static long GameWidthSetBytes(int cellsX, int cellsY, int textureSets)
    {
        const int width = TerrainClipmapFrame.GameLevel0Width;
        return LevelTextureBytes(width) + QuadrantMapBytes(cellsX, cellsY) + TextureSetTableBytes(textureSets) +
               InstanceListSetBytes(width);
    }

    /// <summary>
    ///     The floor the store creates at world load with live admission OFF, before the hold is enabled (part B, C1,
    ///     correcting addendum B1.4 and B1.5): <see cref="GameWidthSetBytes" /> plus the ring's
    ///     <see cref="RingCapacityBytes" />. Without the ring a hold could deny its first birth for ever.
    /// </summary>
    /// <param name="cellsX">The terrain file's cells on X.</param>
    /// <param name="cellsY">The terrain file's cells on Y.</param>
    /// <param name="textureSets">The distinct quadrant texture sets of the world.</param>
    /// <returns>The floor's logical bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A count is out of range.</exception>
    public static long FloorBytes(int cellsX, int cellsY, int textureSets)
    {
        return GameWidthSetBytes(cellsX, cellsY, textureSets) + RingCapacityBytes;
    }

    /// <summary>
    ///     The extra set of a level 0 wider than the game's (part B, C2): its own level textures and lists at W0; 0 at
    ///     the game's width. Admitted live, as any growth (B1.5).
    /// </summary>
    /// <param name="level0Width">W0, a power of two from 1,024 to 16,384.</param>
    /// <returns>The wider set's logical bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The width is not a power of two from 1,024 to 16,384.</exception>
    public static long WiderSetBytes(int level0Width)
    {
        ValidateWidth(level0Width);
        return level0Width == TerrainClipmapFrame.GameLevel0Width
            ? 0
            : LevelTextureBytes(level0Width) + InstanceListSetBytes(level0Width);
    }

    /// <summary>
    ///     Everything the clipmap holds at a level-0 width while the world is loaded: the floor (kept, part B, C2)
    ///     plus <see cref="WiderSetBytes" />.
    /// </summary>
    /// <param name="level0Width">W0, a power of two from 1,024 to 16,384.</param>
    /// <param name="cellsX">The terrain file's cells on X.</param>
    /// <param name="cellsY">The terrain file's cells on Y.</param>
    /// <param name="textureSets">The distinct quadrant texture sets of the world.</param>
    /// <returns>The logical bytes of both sets and the ring.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A value is out of range.</exception>
    public static long TotalBytes(int level0Width, int cellsX, int cellsY, int textureSets)
    {
        return FloorBytes(cellsX, cellsY, textureSets) + WiderSetBytes(level0Width);
    }

    /// <summary>A plane row's pitch for a band <paramref name="width" /> texels wide: 2 W rounded up to 256.</summary>
    /// <param name="width">The band's width in texels, 1 to 16,384.</param>
    /// <returns>The row pitch in bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The width is out of range.</exception>
    public static int RowPitchBytes(int width)
    {
        ValidateBandWidth(width);
        return AlignUp(width * BytesPerTexel, RowPitchAlignment);
    }

    /// <summary>
    ///     The staging reservation of one band: 511 bytes for the placement inside a 16-aligned ring region, then
    ///     three planes, each its rows at <see cref="RowPitchBytes" /> rounded up to 512 bytes (addendum B3.3).
    /// </summary>
    /// <param name="width">The band's width in texels, 1 to 16,384.</param>
    /// <param name="rows">The band's rows, at least 1.</param>
    /// <returns>The bytes the store reserves for the band.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The width or the rows are out of range.</exception>
    public static long BandStagingBytes(int width, int rows)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rows);
        return PlacementAlignment - 1 + (PlaneCount * PlaneStagingBytes(width, rows));
    }

    /// <summary>
    ///     One plane's staged bytes in a band, rounded up to the 512-byte placement of the next plane: the offset of
    ///     plane p inside the aligned region is p times this.
    /// </summary>
    /// <param name="width">The band's width in texels, 1 to 16,384.</param>
    /// <param name="rows">The band's rows, at least 1.</param>
    /// <returns>The plane's bytes, a multiple of 512.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The width or the rows are out of range.</exception>
    public static long PlaneStagingBytes(int width, int rows)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rows);
        return AlignUp((long)RowPitchBytes(width) * rows, PlacementAlignment);
    }

    /// <summary>
    ///     The most rows a band of <paramref name="width" /> texels may hold so that its reservation stays within
    ///     <see cref="BandBytesLimit" />: 28 at 1,024 texels, 226 at 128, 1 at 16,384 (never 0 up to 16,384).
    /// </summary>
    /// <param name="width">The band's width in texels, 1 to 16,384.</param>
    /// <returns>The rows, at least 1.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The width is out of range.</exception>
    public static int RowsPerBand(int width)
    {
        return (int)(PlaneBytesLimit / RowPitchBytes(width));
    }

    /// <summary>
    ///     The Ground detail row's cells (the level-0 window's half width) for a level-0 width: W0 / 256.
    /// </summary>
    /// <param name="level0Width">W0, a power of two from 1,024 to 16,384.</param>
    /// <returns>4 to 64 cells.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The width is not a power of two from 1,024 to 16,384.</exception>
    public static float CellsFromLevel0Width(int level0Width)
    {
        ValidateWidth(level0Width);
        return level0Width / (float)TexelsPerFullDetailCell;
    }

    /// <summary>
    ///     The level-0 width for the Ground detail memory step's effective cells: the widest power of two from 1,024
    ///     to 16,384 texels at most cells x 256 (the step halves from the row's 8 to 64 cells down to 4, so every value
    ///     it gives maps exactly: 32 cells are 8,192 texels).
    /// </summary>
    /// <param name="cells">The policy's effective cells, 4 to 64.</param>
    /// <returns>The level-0 width.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The cells are not finite or lie outside 4 to 64.</exception>
    public static int Level0WidthFromCells(float cells)
    {
        var largestCells = TerrainClipmapFrame.LargestLevel0Width / (float)TexelsPerFullDetailCell;
        if (!float.IsFinite(cells) || cells < GroundMemoryMinimumCells || cells > largestCells)
        {
            throw new ArgumentOutOfRangeException(nameof(cells), cells,
                string.Create(CultureInfo.InvariantCulture,
                    $"the ground's full detail is {GroundMemoryMinimumCells} to {largestCells} cells"));
        }

        var width = TerrainClipmapFrame.GameLevel0Width;
        while (width * 2 <= TerrainClipmapFrame.LargestLevel0Width && width * 2 <= cells * TexelsPerFullDetailCell)
        {
            width *= 2;
        }

        return width;
    }

    /// <summary>The levels <see cref="TerrainClipmapFrame" /> draws at a width (design 5.6).</summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <param name="level0Width">W0.</param>
    /// <returns>True for 0 and 4, and for 1 to 3 while 2^L &gt; W0 / 1,024.</returns>
    internal static bool IsDrawn(int level, int level0Width)
    {
        return level == 0 || level == TerrainClipmapLayout.CoarsestLevel ||
               (1 << level) > level0Width / TerrainClipmapFrame.GameLevel0Width;
    }

    private static void ValidateWidth(int level0Width)
    {
        if (level0Width is < TerrainClipmapFrame.GameLevel0Width or > TerrainClipmapFrame.LargestLevel0Width ||
            (level0Width & (level0Width - 1)) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(level0Width), level0Width,
                string.Create(CultureInfo.InvariantCulture,
                    $"level 0's width is a power of two from {TerrainClipmapFrame.GameLevel0Width} to " +
                    $"{TerrainClipmapFrame.LargestLevel0Width} texels"));
        }
    }

    private static void ValidateBandWidth(int width)
    {
        if (width is < 1 or > TerrainClipmapFrame.LargestLevel0Width)
        {
            throw new ArgumentOutOfRangeException(nameof(width), width,
                string.Create(CultureInfo.InvariantCulture,
                    $"a band is 1 to {TerrainClipmapFrame.LargestLevel0Width} texels wide"));
        }
    }

    private static int AlignUp(int value, int alignment)
    {
        return (value + alignment - 1) / alignment * alignment;
    }

    private static long AlignUp(long value, int alignment)
    {
        return (value + alignment - 1) / alignment * alignment;
    }
}
