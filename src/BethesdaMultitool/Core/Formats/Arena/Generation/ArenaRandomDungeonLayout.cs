namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     What ACD.EXE decides about a random dungeon before it loads a single chunk (2294:0ED4, 0000:28BC): the level count,
///     the size, the base seed every level reseeds from, and the stair list. Built by
///     <see cref="ArenaRandomDungeonGenerator.Layout" /> from the seed alone, so a catalog can list a dungeon's levels
///     without reading RANDOM1.MIF.
/// </summary>
/// <param name="Seed">The dungeon seed (1194:3B0C named, 0000:0DF2 wilderness).</param>
/// <param name="Kind">Named (2 x 1 chunks) or wilderness (2 x 2 chunks).</param>
/// <param name="LevelCount">
///     <c>1 + Next() % 2</c> (2294:0ED4 through 0000:6EEA), or four when the dungeon is the active main-quest target.
/// </param>
/// <param name="BaseSeed">The generator state right after the count draw (0000:28D4 stores it at DGROUP:05FC).</param>
/// <param name="Stairs">
///     The stair list (DGROUP:05E8, 0000:28F4..0000:2918): <c>[p0, p1, p1, ..., pN]</c>, 2N position bytes. Level L's up
///     stair is entry 2L and its down stair entry 2L + 1.
/// </param>
internal sealed record ArenaRandomDungeonLayout(
    uint Seed,
    ArenaRandomDungeonKind Kind,
    int LevelCount,
    uint BaseSeed,
    IReadOnlyList<byte> Stairs)
{
    /// <summary>Chunks across: always two (0000:0E19 AX = 1, then 0000:28BC <c>inc ax</c>).</summary>
    public int WidthChunks { get; } = ArenaRandomDungeonGenerator.WidthChunks;

    /// <summary>Chunks down: one for a named dungeon, two for a wilderness one.</summary>
    public int DepthChunks => ArenaRandomDungeonGenerator.DepthChunksOf(Kind);

    /// <summary>The level's width in voxels (DGROUP:C357, 32 per chunk).</summary>
    public int Width => WidthChunks * ArenaRandomDungeonChunks.ChunkSize;

    /// <summary>The level's depth in voxels (DGROUP:C359).</summary>
    public int Depth => DepthChunks * ArenaRandomDungeonChunks.ChunkSize;

    /// <summary>The voxel of a level's up stair (entry 2L of the stair list).</summary>
    /// <param name="level">The level, 0 to <see cref="LevelCount" /> - 1.</param>
    /// <returns>The voxel (column, row).</returns>
    public (int Column, int Row) UpStair(int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(level);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(level, LevelCount);
        return ArenaRandomDungeonGenerator.StairVoxel(Stairs[2 * level]);
    }

    /// <summary>The voxel of a level's down stair (entry 2L + 1), or null on the last level, which has none.</summary>
    /// <param name="level">The level, 0 to <see cref="LevelCount" /> - 1.</param>
    /// <returns>The voxel (column, row), or null.</returns>
    public (int Column, int Row)? DownStair(int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(level);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(level, LevelCount);
        return level == LevelCount - 1 ? null : ArenaRandomDungeonGenerator.StairVoxel(Stairs[2 * level + 1]);
    }

    /// <summary>
    ///     Where a player stands on a level: the center of the voxel one row south of its up stair, in A.EXE position units
    ///     (x = 128 column + 64, z = 128 (row + 1) + 64). On level 0 that is the game's own start (0000:2978 reads stair
    ///     entry 0). A later level is entered through the previous level's down stair, which shares this level's up stair
    ///     voxel and is reached only from the south (its other three neighbors are walls in all 32 chunks); the stair
    ///     handler 0000:F76F keeps the position and turns the heading, so the player stands where they touched the stair,
    ///     whose center is this point.
    /// </summary>
    /// <param name="level">The level.</param>
    /// <returns>The position.</returns>
    public ArenaMifStartPoint Arrival(int level)
    {
        var (column, row) = UpStair(level);
        const int unit = ArenaRandomDungeonGenerator.UnitsPerVoxel;
        return new ArenaMifStartPoint(column * unit + unit / 2, (row + 1) * unit + unit / 2);
    }
}
