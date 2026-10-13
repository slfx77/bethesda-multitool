namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     One wilderness dungeon door in a city's wilderness grid: the grid chunk it lies in, its voxel in that chunk, the
///     WILD block the chunk is, and the window it is entered from (<see cref="ArenaWildernessDungeonSeed" />).
/// </summary>
/// <param name="ChunkX">The grid chunk's column, 0 to 63 (the grid index is <c>y * 64 + x</c>, 217B:03C0).</param>
/// <param name="ChunkY">The grid chunk's row, 0 to 63.</param>
/// <param name="LocalX">The door's voxel column in its chunk, 0 to 63.</param>
/// <param name="LocalY">The door's voxel row in its chunk, 0 to 63.</param>
/// <param name="Block">The WILD block number of the chunk (WILD0nn.RMD).</param>
internal sealed record ArenaWildernessDungeonDoor(int ChunkX, int ChunkY, int LocalX, int LocalY, int Block)
{
    /// <summary>The window's corner column the door is entered from (-1 on the grid's west edge).</summary>
    public int WindowX => ArenaWildernessDungeonSeed.WindowCorner(ChunkX, LocalX);

    /// <summary>The window's corner row the door is entered from (-1 on the grid's north edge).</summary>
    public int WindowY => ArenaWildernessDungeonSeed.WindowCorner(ChunkY, LocalY);

    /// <summary>
    ///     True for an edge door, entered with a corner of -1 on either axis: the game's arithmetic takes it (and BMT
    ///     generates its dungeon from that seed), but whether a player can reach it is not established.
    /// </summary>
    public bool IsEdge => WindowX < 0 || WindowY < 0;

    /// <summary>The door's dungeon seed for a city.</summary>
    /// <param name="cityWord">The city record's +0x34 dword.</param>
    /// <returns>The seed.</returns>
    public uint Seed(uint cityWord)
    {
        return ArenaWildernessDungeonSeed.Seed(cityWord, WindowX, WindowY);
    }
}
