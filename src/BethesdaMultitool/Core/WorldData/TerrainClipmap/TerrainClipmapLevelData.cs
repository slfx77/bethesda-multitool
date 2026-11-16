using BethesdaMultitool.Core.Formats.Esm.Land.Btd;

namespace BethesdaMultitool.Core.WorldData.TerrainClipmap;

/// <summary>The smallest and largest raw height (0..65,535) of a set of texels.</summary>
internal readonly record struct TerrainClipmapHeightBounds(ushort Min, ushort Max)
{
    /// <summary>The whole raw range: the bounds of texels not filled yet (conservative).</summary>
    public static TerrainClipmapHeightBounds Unknown { get; } = new(ushort.MinValue, ushort.MaxValue);

    /// <summary>The bounds of no texel (Min 65,535, Max 0): the start of a union.</summary>
    public static TerrainClipmapHeightBounds Empty { get; } = new(ushort.MaxValue, ushort.MinValue);

    /// <summary>The bounds of both sets.</summary>
    public TerrainClipmapHeightBounds Union(TerrainClipmapHeightBounds other)
    {
        return new TerrainClipmapHeightBounds(Math.Min(Min, other.Min), Math.Max(Max, other.Max));
    }

    /// <summary>The bounds with one more texel.</summary>
    public TerrainClipmapHeightBounds With(ushort raw)
    {
        return new TerrainClipmapHeightBounds(Math.Min(Min, raw), Math.Max(Max, raw));
    }
}

/// <summary>
///     The raw height bounds of one 16 x 16-texel tile of a level (a patch's own texels): all 256 texels, its west
///     column, its south row and its south-west corner texel. A patch's 17 x 17 vertices are its own tile, the east
///     tile's west column, the north tile's south row and the north-east tile's corner
///     (<see cref="TerrainClipmapLevelData.PatchBounds" />).
/// </summary>
internal readonly record struct TerrainClipmapTileBounds(
    TerrainClipmapHeightBounds All,
    TerrainClipmapHeightBounds West,
    TerrainClipmapHeightBounds South,
    ushort Corner);

/// <summary>
///     The part of one tile a band holds: tile (<see cref="TileX" />, <see cref="TileY" />) of the level's patch grid
///     (<see cref="TerrainClipmapLevelData.TileOf" />), the texels of it the band holds (<see cref="TexelCount" />,
///     whether they include its west column, south row and corner), and their bounds. A band cut anywhere (the strip
///     planner cuts at the texture's wrap and at the ring's row count) holds whole tiles or parts of them;
///     <see cref="TerrainClipmapLevelData.Apply" /> merges the parts of a tile until its 256 texels are in.
/// </summary>
/// <param name="TileX">The tile column on the level's patch grid.</param>
/// <param name="TileY">The tile row on the level's patch grid.</param>
/// <param name="TexelCount">The tile's texels the band holds (1 to 256).</param>
/// <param name="HasWest">Whether the part holds texels of the tile's west column.</param>
/// <param name="HasSouth">Whether the part holds texels of the tile's south row.</param>
/// <param name="HasCorner">Whether the part holds the tile's south-west texel.</param>
/// <param name="Bounds">The bounds of the texels held (West, South and Corner meaningful only where held).</param>
internal readonly record struct TerrainClipmapTilePart(
    int TileX,
    int TileY,
    int TexelCount,
    bool HasWest,
    bool HasSouth,
    bool HasCorner,
    TerrainClipmapTileBounds Bounds);

/// <summary>
///     One band of a level's texels as read from the terrain file and made ready for the level's textures (design r2
///     3.1: the height plane R16_UNORM, the normal plane R8G8_SNORM and the land-texture plane R16_UNORM, all as the
///     game's): texels [<see cref="TexelX0" />, + <see cref="Width" />) x [<see cref="TexelY0" />, +
///     <see cref="Height" />) of level <see cref="Level" />, element (i, j) at j x Width + i, row-major south to north
///     (<c>BtdFile.ReadLevelWindow</c>'s layout). Filled by <see cref="TerrainClipmapLevelData.ReadBand" />; reusable:
///     its arrays grow and never shrink, so only the first <see cref="TexelCount" /> elements (twice that for the
///     normals, <see cref="TileCount" /> for the tile parts) belong to the band. (The strip planner's own rectangle is
///     <c>TerrainClipmapBand</c>, slice K2-1a; this is its payload.)
/// </summary>
internal sealed class TerrainClipmapBandData
{
    /// <summary>The level the band belongs to.</summary>
    public int Level { get; private set; }

    /// <summary>The band's first texel on X, an absolute texel of the level.</summary>
    public int TexelX0 { get; private set; }

    /// <summary>The band's first texel on Y.</summary>
    public int TexelY0 { get; private set; }

    /// <summary>The band's width in texels.</summary>
    public int Width { get; private set; }

    /// <summary>The band's height in rows.</summary>
    public int Height { get; private set; }

    /// <summary>Texels in the band.</summary>
    public int TexelCount => Width * Height;

    /// <summary>Tile columns the band touches (whole or in part).</summary>
    public int TileColumns { get; private set; }

    /// <summary>Tile rows the band touches (whole or in part).</summary>
    public int TileRows { get; private set; }

    /// <summary>Tile parts in the band, (column c, row r) at r x <see cref="TileColumns" /> + c.</summary>
    public int TileCount => TileColumns * TileRows;

    /// <summary>The raw heights (R16_UNORM): 0 past the file and in a block that failed to decode.</summary>
    public ushort[] Heights { get; private set; } = [];

    /// <summary>
    ///     The STORED land-texture words (R16_UNORM; decoded by <see cref="Fallout76LandTextureWord" />).
    /// </summary>
    public ushort[] LandTextureWords { get; private set; } = [];

    /// <summary>The normals (R8G8_SNORM): x then y per texel, two's complement bytes.</summary>
    public byte[] Normals { get; private set; } = [];

    /// <summary>The band's tile parts.</summary>
    public TerrainClipmapTilePart[] Tiles { get; private set; } = [];

    /// <summary>The reader's result for the band's read (with its one-texel margin).</summary>
    public BtdWindowReadResult Read { get; private set; } = new(0, 0, null);

    /// <summary>The read's heights with the one-texel margin, (Width + 2) x (Height + 2).</summary>
    internal ushort[] MarginHeights { get; private set; } = [];

    /// <summary>The read's land-texture words with the margin.</summary>
    internal ushort[] MarginWords { get; private set; } = [];

    internal void Prepare(int level, int texelX0, int texelY0, int width, int height, int tileColumns, int tileRows)
    {
        Level = level;
        TexelX0 = texelX0;
        TexelY0 = texelY0;
        Width = width;
        Height = height;
        TileColumns = tileColumns;
        TileRows = tileRows;
        var marginCount = (width + 2) * (height + 2);
        if (MarginHeights.Length < marginCount)
        {
            MarginHeights = new ushort[marginCount];
            MarginWords = new ushort[marginCount];
        }

        if (Heights.Length < TexelCount)
        {
            Heights = new ushort[TexelCount];
            LandTextureWords = new ushort[TexelCount];
            Normals = new byte[TexelCount * 2];
        }

        if (Tiles.Length < TileCount)
        {
            Tiles = new TerrainClipmapTilePart[TileCount];
        }
    }

    internal void SetRead(BtdWindowReadResult read)
    {
        Read = read;
    }
}

/// <summary>
///     The CPU side of one clipmap level's textures (design r2 3.1, round one's 9.2: "per-patch min and max for
///     culling, normals of a strip"): it reads a band of texels into the three planes (<see cref="ReadBand" />, on the
///     caller's thread with the caller's own <see cref="BtdFile" />: the reader is thread-affine; the method reads the
///     object's fixed fields and uses its block cache, one thread at a time) and keeps, per 16 x 16-texel tile slot,
///     which tile of the level's patch grid the slot holds and the raw height bounds of its texels
///     (<see cref="Apply" />, on the thread that records the band's copy). It keeps no heights: a band's planes live
///     only until they are copied, so a level 0 of 16,384 texels costs its tile bounds only (design 3.1: "the CPU
///     keeps only per-patch height bounds (for culling) and the strip in flight").
///     <para>
///         The patch grid: a level's patches start at its window's origin texel plus multiples of 16 (design 5.1),
///         and a window moves by 128 or 256 texels, so the grid's phase (the origin texel mod 16 on each axis) is fixed
///         for a world: 0 for levels 0 to 2 on Appalachia, 8 for level 3, and (4, 12) for level 4 (texel origins 1,064
///         / 1,080 and 308 / 316 at cell (0, 0), design 5.5). Tile t on an axis holds texels phase + 16 t to + 15;
///         its slot is t &amp; (tiles - 1).
///     </para>
///     <para>
///         Normals (Ours, D5; the game's normal job is not read): central differences of the level's own heights,
///         (-dz/dx, -dz/dy, 1) normalized as <c>TerrainMeshBuilder.ComputeNormal</c>'s form, with z = raw x (maxH -
///         minH) / 65,535 and a texel spacing of 32 x 2^L units, from the band's one-texel margin read from the file
///         (so a band's edge texel has true neighbors, and a texel at the file's edge sees the zero heights past it,
///         as the drawn surface does). Stored in the game's R8G8_SNORM form: round(v x 127) half away from zero,
///         clamped to -127..127; the pixel program rebuilds z = sqrt(1 - x^2 - y^2) (design 6.2).
///     </para>
///     <para>
///         Bands are any rectangle (the planner splits at the texture's wrap, which is not on the patch grid at
///         levels 3 and 4, and cuts rows by the ring's size). A band applied to the level lies inside one wrap of its
///         window. A tile slot is known once 256 texels of the tile it holds are in: the bands of one refill are
///         disjoint and each window tile is wholly in the window, so that is the whole tile; a band for another tile
///         restarts the slot.
///     </para>
/// </summary>
internal sealed class TerrainClipmapLevelData
{
    /// <summary>The margin, in texels, a band is read with for its normals.</summary>
    public const int NormalMarginTexels = 1;

    /// <summary>A tile's side in texels (a patch's own texels).</summary>
    public const int TileTexels = TerrainClipmapLayout.PatchTexels;

    /// <summary>The SNORM8 scale (127 is 1.0).</summary>
    public const int SnormScale = 127;

    private const int TileArea = TileTexels * TileTexels;

    private readonly int[] _counts;
    private readonly int[] _ownerX;
    private readonly int[] _ownerY;
    private readonly int _tileMask;
    private readonly TerrainClipmapTileBounds[] _tiles;

    // The file the block cache's blocks came from (fix pass BEH-1): another file empties it first.
    private BtdFile? _blockCacheFile;

    /// <summary>A level's tile table, every tile unknown, and an empty block cache.</summary>
    /// <param name="level">The level, 0..4.</param>
    /// <param name="windowTexels">
    ///     The level's window side: 1,024 for levels 1 to 4; for level 0 a power of two from 1,024 to 16,384 (the
    ///     Ground detail row, design 5.6).
    /// </param>
    /// <param name="gridTexelX">
    ///     Any texel on the level's patch grid on X, for example its window's origin
    ///     (<see cref="TerrainClipmapFrame.TexelOrigin" />): only its value mod 16 is kept.
    /// </param>
    /// <param name="gridTexelY">Any texel on the level's patch grid on Y.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     A level outside 0..4, or a width the level cannot take.
    /// </exception>
    public TerrainClipmapLevelData(int level, int windowTexels, int gridTexelX, int gridTexelY)
    {
        TerrainClipmapLayout.ValidateLevel(level);
        var valid = level == 0
            ? windowTexels is >= TerrainClipmapFrame.GameLevel0Width and <= TerrainClipmapFrame.LargestLevel0Width &&
              (windowTexels & (windowTexels - 1)) == 0
            : windowTexels == TerrainClipmapLayout.WindowTexels;
        if (!valid)
        {
            throw new ArgumentOutOfRangeException(nameof(windowTexels), windowTexels,
                "Level 0 takes a power of two from 1,024 to 16,384 texels; levels 1 to 4 take 1,024.");
        }

        Level = level;
        WindowTexels = windowTexels;
        PhaseX = gridTexelX & (TileTexels - 1);
        PhaseY = gridTexelY & (TileTexels - 1);
        TilesPerSide = windowTexels / TileTexels;
        _tileMask = TilesPerSide - 1;
        _tiles = new TerrainClipmapTileBounds[TilesPerSide * TilesPerSide];
        _ownerX = new int[_tiles.Length];
        _ownerY = new int[_tiles.Length];
        _counts = new int[_tiles.Length];
        BlockCache = new BtdBlockCache(BlockCacheCapacity(level, windowTexels));
    }

    /// <summary>
    ///     The decoded terrain-file blocks this level's band reads share (fix pass BEH-1 part a, Ours): bands are thin
    ///     (28 rows at 1,024 texels, one at 16,384), so without it every band would inflate again each block its rows
    ///     touch. Read by <see cref="ReadBand" /> only; its counters are the tests' and the profiler's view of it.
    /// </summary>
    internal BtdBlockCache BlockCache { get; }

    /// <summary>The level.</summary>
    public int Level { get; }

    /// <summary>The level's window side in texels (its textures' side).</summary>
    public int WindowTexels { get; }

    /// <summary>The patch grid's phase on X: its texels mod 16.</summary>
    public int PhaseX { get; }

    /// <summary>The patch grid's phase on Y.</summary>
    public int PhaseY { get; }

    /// <summary>Tile slots a side (the window side / 16).</summary>
    public int TilesPerSide { get; }

    /// <summary>
    ///     The tile of the level's patch grid that holds texel <paramref name="texel" /> on one axis: floor((texel -
    ///     phase) / 16).
    /// </summary>
    public int TileOf(int texel, TerrainClipmapAxis axis)
    {
        var phase = axis == TerrainClipmapAxis.X ? PhaseX : PhaseY;
        return (int)(((long)texel - phase) >> 4);
    }

    /// <summary>
    ///     Reads this level's texels [<paramref name="texelX0" />, + <paramref name="width" />) x
    ///     [<paramref name="texelY0" />, + <paramref name="height" />) into <paramref name="band" />: one
    ///     <c>BtdFile.ReadLevelWindow</c> of the band and its one-texel margin, then the heights and the stored words
    ///     of the band itself, its normals and its tile parts. Tolerant as the reader: a block that fails to decode
    ///     reads 0 and is counted in <see cref="TerrainClipmapBandData.Read" /> (the caller logs it once, design
    ///     R2-17). The read goes through the level's <see cref="BlockCache" /> (fix pass BEH-1 part a), emptied first
    ///     when the file is not the one its blocks came from: the texels are the same as without it.
    ///     <para>
    ///         Threads: ONE thread at a time per level data (the cache is not thread-safe; the renderer reads its bands
    ///         on the render thread). It may run on another thread than <see cref="Apply" />, which reads neither the
    ///         cache nor anything ReadBand writes.
    ///     </para>
    /// </summary>
    /// <exception cref="ArgumentNullException">A null file or band.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A width or a height of 0 or above 16,384.</exception>
    /// <exception cref="NotSupportedException">A Starfield-style file (the reader's refusal).</exception>
    public void ReadBand(BtdFile btd, int texelX0, int texelY0, int width, int height, TerrainClipmapBandData band)
    {
        ArgumentNullException.ThrowIfNull(btd);
        ArgumentNullException.ThrowIfNull(band);
        ValidateSide(width, nameof(width));
        ValidateSide(height, nameof(height));
        if (!ReferenceEquals(_blockCacheFile, btd))
        {
            BlockCache.Clear();
            _blockCacheFile = btd;
        }

        var tileColumns = TileOf(texelX0 + width - 1, TerrainClipmapAxis.X) - TileOf(texelX0, TerrainClipmapAxis.X) + 1;
        var tileRows = TileOf(texelY0 + height - 1, TerrainClipmapAxis.Y) - TileOf(texelY0, TerrainClipmapAxis.Y) + 1;
        band.Prepare(Level, texelX0, texelY0, width, height, tileColumns, tileRows);
        var marginWidth = width + (2 * NormalMarginTexels);
        var marginHeight = height + (2 * NormalMarginTexels);
        band.SetRead(btd.ReadLevelWindow(Level, texelX0 - NormalMarginTexels, texelY0 - NormalMarginTexels,
            marginWidth, marginHeight, band.MarginHeights, band.MarginWords, BlockCache));

        for (var j = 0; j < height; j++)
        {
            var from = ((j + NormalMarginTexels) * marginWidth) + NormalMarginTexels;
            band.MarginHeights.AsSpan(from, width).CopyTo(band.Heights.AsSpan(j * width, width));
            band.MarginWords.AsSpan(from, width).CopyTo(band.LandTextureWords.AsSpan(j * width, width));
        }

        ComputeNormals(band.MarginHeights.AsSpan(0, marginWidth * marginHeight), width, height, Level, btd.MinHeight,
            btd.MaxHeight, band.Normals.AsSpan(0, band.TexelCount * 2));
        ComputeTileParts(band);
    }

    /// <summary>
    ///     The R8G8_SNORM normals of a <paramref name="width" /> x <paramref name="height" /> band from its heights
    ///     with a one-texel margin ((width + 2) x (height + 2), row-major south to north): texel (i, j)'s x and y at
    ///     <paramref name="normals" />[2 (j x width + i)] and [+ 1].
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">A level outside 0..4, or a width or height below 1.</exception>
    /// <exception cref="ArgumentException">A span too short for the band.</exception>
    public static void ComputeNormals(ReadOnlySpan<ushort> marginHeights, int width, int height, int level,
        float minHeight, float maxHeight, Span<byte> normals)
    {
        TerrainClipmapLayout.ValidateLevel(level);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        var marginWidth = width + 2;
        if (marginHeights.Length < marginWidth * (height + 2))
        {
            throw new ArgumentException("The margin heights are shorter than the band and its margin.",
                nameof(marginHeights));
        }

        if (normals.Length < width * height * 2)
        {
            throw new ArgumentException("The normals are shorter than two bytes a texel.", nameof(normals));
        }

        var unitsPerRaw = ((double)maxHeight - minHeight) / ushort.MaxValue;
        var twoSpacings = 2.0 * (TerrainClipmapLayout.UnitsPerSample << level);
        for (var j = 0; j < height; j++)
        {
            for (var i = 0; i < width; i++)
            {
                var m = ((j + 1) * marginWidth) + i + 1;
                var dzdx = (marginHeights[m + 1] - marginHeights[m - 1]) * unitsPerRaw / twoSpacings;
                var dzdy = (marginHeights[m + marginWidth] - marginHeights[m - marginWidth]) * unitsPerRaw /
                           twoSpacings;
                var length = Math.Sqrt((dzdx * dzdx) + (dzdy * dzdy) + 1.0);
                var k = ((j * width) + i) * 2;
                normals[k] = unchecked((byte)EncodeSnorm(-dzdx / length));
                normals[k + 1] = unchecked((byte)EncodeSnorm(-dzdy / length));
            }
        }
    }

    /// <summary>A value in -1..1 as SNORM8: round(v x 127) half away from zero, clamped to -127..127.</summary>
    public static sbyte EncodeSnorm(double value)
    {
        var scaled = Math.Round(value * SnormScale, MidpointRounding.AwayFromZero);
        return (sbyte)Math.Clamp(scaled, -SnormScale, SnormScale);
    }

    /// <summary>A raw height as world units: <c>BtdFile.SampleToHeight</c>'s float32 rule.</summary>
    public static float ToHeight(float minHeight, float maxHeight, ushort raw)
    {
        return minHeight + (raw * ((maxHeight - minHeight) / 65535.0f));
    }

    /// <summary>
    ///     Records a band's tile parts in the level's tile slots. A slot that held another tile restarts with the part;
    ///     a slot that holds the same tile merges it. Call it when the band's copy is recorded.
    /// </summary>
    /// <exception cref="ArgumentNullException">A null band.</exception>
    /// <exception cref="ArgumentException">A band of another level, or one that crosses the window's wrap.</exception>
    public void Apply(TerrainClipmapBandData band)
    {
        ArgumentNullException.ThrowIfNull(band);
        if (band.Level != Level)
        {
            throw new ArgumentException($"A level-{band.Level} band applied to level {Level}.", nameof(band));
        }

        var mask = WindowTexels - 1;
        if (band.Width > WindowTexels || band.Height > WindowTexels ||
            (band.TexelX0 & mask) + band.Width > WindowTexels || (band.TexelY0 & mask) + band.Height > WindowTexels)
        {
            throw new ArgumentException("The band crosses the window's wrap: split it at the wrap first.",
                nameof(band));
        }

        for (var k = 0; k < band.TileCount; k++)
        {
            var part = band.Tiles[k];
            var slot = Slot(part.TileX, part.TileY);
            if (_counts[slot] == 0 || _ownerX[slot] != part.TileX || _ownerY[slot] != part.TileY)
            {
                _ownerX[slot] = part.TileX;
                _ownerY[slot] = part.TileY;
                _counts[slot] = 0;
                _tiles[slot] = new TerrainClipmapTileBounds(TerrainClipmapHeightBounds.Empty,
                    TerrainClipmapHeightBounds.Empty, TerrainClipmapHeightBounds.Empty, 0);
            }

            var held = _tiles[slot];
            _tiles[slot] = new TerrainClipmapTileBounds(
                held.All.Union(part.Bounds.All),
                part.HasWest ? held.West.Union(part.Bounds.West) : held.West,
                part.HasSouth ? held.South.Union(part.Bounds.South) : held.South,
                part.HasCorner ? part.Bounds.Corner : held.Corner);
            _counts[slot] = Math.Min(TileArea, _counts[slot] + part.TexelCount);
        }
    }

    /// <summary>Forgets every tile and every cached block (a world load or a rebuild of the level).</summary>
    public void Clear()
    {
        Array.Clear(_counts);
        BlockCache.Clear();
        _blockCacheFile = null;
    }

    /// <summary>
    ///     The block cache's bound for a level (fix pass BEH-1 part a): the stored blocks one band row of the level's
    ///     window, with the read's one-texel margin on each side, can touch (<see cref="BtdBlockCache.BlocksForRow" />
    ///     of the window side + 2). 248 blocks (12,189,696 bytes) for a level 0 of 16,384 texels; at the game's width
    ///     23 / 20 / 16 / 10 / 0 for levels 0 to 4. A band that crosses a block row may inflate a block twice at that
    ///     row; never more than this many blocks are held.
    /// </summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <param name="windowTexels">The level's window side.</param>
    /// <returns>The most blocks the level's cache holds.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A level outside 0 to 4, or a side below 1.</exception>
    public static int BlockCacheCapacity(int level, int windowTexels)
    {
        return BtdBlockCache.BlocksForRow(level, windowTexels + (2 * NormalMarginTexels));
    }

    /// <summary>
    ///     Whether the tile holding texel (<paramref name="texelX" />, <paramref name="texelY" />) is in its slot with
    ///     all 256 texels.
    /// </summary>
    public bool IsTileKnown(int texelX, int texelY)
    {
        return IsKnown(TileOf(texelX, TerrainClipmapAxis.X), TileOf(texelY, TerrainClipmapAxis.Y));
    }

    /// <summary>
    ///     The raw height bounds of the patch whose south-west texel is (<paramref name="patchTexelX" />,
    ///     <paramref name="patchTexelY" />), on the level's patch grid: its 17 x 17 vertex texels, less those at or
    ///     past the end of the window that starts at (<paramref name="windowTexelX" />,
    ///     <paramref name="windowTexelY" />) (the last patch's outer vertices sample level L + 1, design 5.4, which lie
    ///     in that level's bounds, not this one's). <see cref="TerrainClipmapHeightBounds.Unknown" /> when a tile it
    ///     needs is not in its slot whole.
    /// </summary>
    /// <exception cref="ArgumentException">
    ///     A patch or window corner off the level's patch grid, or a patch outside the window.
    /// </exception>
    public TerrainClipmapHeightBounds PatchBounds(int patchTexelX, int patchTexelY, int windowTexelX,
        int windowTexelY)
    {
        if (((patchTexelX - PhaseX) & (TileTexels - 1)) != 0 || ((patchTexelY - PhaseY) & (TileTexels - 1)) != 0 ||
            ((windowTexelX - PhaseX) & (TileTexels - 1)) != 0 || ((windowTexelY - PhaseY) & (TileTexels - 1)) != 0)
        {
            throw new ArgumentException("A patch and its window start on the level's patch grid.",
                nameof(patchTexelX));
        }

        var offsetX = (long)patchTexelX - windowTexelX;
        var offsetY = (long)patchTexelY - windowTexelY;
        if (offsetX < 0 || offsetX >= WindowTexels || offsetY < 0 || offsetY >= WindowTexels)
        {
            throw new ArgumentException("The patch lies outside the window.", nameof(patchTexelX));
        }

        var tileX = TileOf(patchTexelX, TerrainClipmapAxis.X);
        var tileY = TileOf(patchTexelY, TerrainClipmapAxis.Y);
        if (!IsKnown(tileX, tileY))
        {
            return TerrainClipmapHeightBounds.Unknown;
        }

        var bounds = _tiles[Slot(tileX, tileY)].All;
        var hasEast = offsetX + TileTexels < WindowTexels;
        var hasNorth = offsetY + TileTexels < WindowTexels;
        if (hasEast)
        {
            if (!IsKnown(tileX + 1, tileY))
            {
                return TerrainClipmapHeightBounds.Unknown;
            }

            bounds = bounds.Union(_tiles[Slot(tileX + 1, tileY)].West);
        }

        if (hasNorth)
        {
            if (!IsKnown(tileX, tileY + 1))
            {
                return TerrainClipmapHeightBounds.Unknown;
            }

            bounds = bounds.Union(_tiles[Slot(tileX, tileY + 1)].South);
        }

        if (hasEast && hasNorth)
        {
            if (!IsKnown(tileX + 1, tileY + 1))
            {
                return TerrainClipmapHeightBounds.Unknown;
            }

            bounds = bounds.With(_tiles[Slot(tileX + 1, tileY + 1)].Corner);
        }

        return bounds;
    }

    private static void ValidateSide(int size, string name)
    {
        if (size < 1 || size > TerrainClipmapFrame.LargestLevel0Width)
        {
            throw new ArgumentOutOfRangeException(name, size, "A band side is 1 to 16,384 texels.");
        }
    }

    /// <summary>The band's tile parts from its heights: per touched tile, the texels the band holds of it.</summary>
    private void ComputeTileParts(TerrainClipmapBandData band)
    {
        var heights = band.Heights;
        var width = band.Width;
        var firstTileX = TileOf(band.TexelX0, TerrainClipmapAxis.X);
        var firstTileY = TileOf(band.TexelY0, TerrainClipmapAxis.Y);
        for (var row = 0; row < band.TileRows; row++)
        {
            var tileY = firstTileY + row;
            var tileStartY = PhaseY + ((long)tileY * TileTexels);
            var y0 = (int)Math.Max(band.TexelY0, tileStartY);
            var y1 = (int)Math.Min((long)band.TexelY0 + band.Height, tileStartY + TileTexels);
            for (var column = 0; column < band.TileColumns; column++)
            {
                var tileX = firstTileX + column;
                var tileStartX = PhaseX + ((long)tileX * TileTexels);
                var x0 = (int)Math.Max(band.TexelX0, tileStartX);
                var x1 = (int)Math.Min((long)band.TexelX0 + band.Width, tileStartX + TileTexels);
                var hasWest = x0 == tileStartX;
                var hasSouth = y0 == tileStartY;
                var all = TerrainClipmapHeightBounds.Empty;
                var west = TerrainClipmapHeightBounds.Empty;
                var south = TerrainClipmapHeightBounds.Empty;
                for (var y = y0; y < y1; y++)
                {
                    var rowStart = (y - band.TexelY0) * width;
                    for (var x = x0; x < x1; x++)
                    {
                        var h = heights[rowStart + (x - band.TexelX0)];
                        all = all.With(h);
                        if (hasWest && x == x0)
                        {
                            west = west.With(h);
                        }

                        if (hasSouth && y == y0)
                        {
                            south = south.With(h);
                        }
                    }
                }

                var hasCorner = hasWest && hasSouth;
                var corner = hasCorner ? heights[((y0 - band.TexelY0) * width) + (x0 - band.TexelX0)] : (ushort)0;
                band.Tiles[(row * band.TileColumns) + column] = new TerrainClipmapTilePart(tileX, tileY,
                    (x1 - x0) * (y1 - y0), hasWest, hasSouth, hasCorner,
                    new TerrainClipmapTileBounds(all, west, south, corner));
            }
        }
    }

    private bool IsKnown(int tileX, int tileY)
    {
        var slot = Slot(tileX, tileY);
        return _counts[slot] == TileArea && _ownerX[slot] == tileX && _ownerY[slot] == tileY;
    }

    private int Slot(int tileX, int tileY)
    {
        return ((tileY & _tileMask) * TilesPerSide) + (tileX & _tileMask);
    }
}
