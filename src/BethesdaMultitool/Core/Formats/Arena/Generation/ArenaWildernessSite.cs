namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>A wilderness door the game gives an identity: a named building or the entrance to a generated dungeon.</summary>
internal enum ArenaWildernessSiteKind
{
    /// <summary>A tavern door, MAP1 word <c>(m &lt;&lt; 8) | m</c> with m = MENU[3] of the wilderness .INF (<see cref="ArenaWildernessBuildingDoors" />).</summary>
    Tavern,

    /// <summary>A temple door, m = MENU[4] (<see cref="ArenaWildernessBuildingDoors" />).</summary>
    Temple,

    /// <summary>A dungeon door, the flat <c>0x8000 | ITEM[15]</c> (<see cref="ArenaWildernessDungeonSeed" />).</summary>
    DungeonDoor
}

/// <summary>
///     One site of a city's wilderness grid: its kind, the grid chunk it lies in, its voxel in that chunk and the WILD block
///     the chunk is.
/// </summary>
/// <param name="Kind">Tavern, temple or dungeon door.</param>
/// <param name="ChunkX">The grid chunk's column, 0 to 63 (the grid index is <c>y * 64 + x</c>, 217B:03C0).</param>
/// <param name="ChunkY">The grid chunk's row, 0 to 63.</param>
/// <param name="LocalX">The door's voxel column in its chunk, 0 to 63.</param>
/// <param name="LocalY">The door's voxel row in its chunk, 0 to 63.</param>
/// <param name="Block">The WILD block number of the chunk (WILD0nn.RMD).</param>
internal sealed record ArenaWildernessSite(
    ArenaWildernessSiteKind Kind,
    int ChunkX,
    int ChunkY,
    int LocalX,
    int LocalY,
    int Block)
{
    /// <summary>Twice the voxel at the center of a city's four quarters (grid chunks 31 and 32 on both axes).</summary>
    private const int DoubledCityCenter = 2 * 32 * ArenaRmdFile.Width;

    /// <summary>
    ///     Orders sites nearest the city first: <see cref="CityDistance" />, then chunk row, chunk column, voxel row and
    ///     voxel column (the order the catalog lists the nearest wilderness dungeon doors in).
    /// </summary>
    public static Comparer<ArenaWildernessSite> NearestFirst { get; } = Comparer<ArenaWildernessSite>.Create(Compare);

    /// <summary>
    ///     The window's corner column the game holds while the player stands at this site (217B:0434 keeps the player in the
    ///     window's middle quarters; <see cref="ArenaWildernessDungeonSeed.WindowCorner" />), -1 in the first half of chunk 0.
    /// </summary>
    public int WindowX => ArenaWildernessDungeonSeed.WindowCorner(ChunkX, LocalX);

    /// <summary>The window's corner row (-1 in the first half of chunk row 0).</summary>
    public int WindowY => ArenaWildernessDungeonSeed.WindowCorner(ChunkY, LocalY);

    /// <summary>The squared distance from the site to the city (<see cref="Distance" />).</summary>
    public long CityDistance => Distance(ChunkX, ChunkY, LocalX, LocalY);

    /// <summary>
    ///     The squared distance, in doubled voxels so that it is exact in integers, from the center of a grid voxel to the
    ///     center of the city's four quarters.
    /// </summary>
    /// <param name="chunkX">The grid chunk's column.</param>
    /// <param name="chunkY">The grid chunk's row.</param>
    /// <param name="localX">The voxel column in the chunk.</param>
    /// <param name="localY">The voxel row in the chunk.</param>
    /// <returns>The squared distance.</returns>
    public static long Distance(int chunkX, int chunkY, int localX, int localY)
    {
        long x = 2 * (chunkX * ArenaRmdFile.Width + localX) + 1 - DoubledCityCenter;
        long y = 2 * (chunkY * ArenaRmdFile.Width + localY) + 1 - DoubledCityCenter;
        return x * x + y * y;
    }

    /// <summary>A wilderness dungeon door as a site.</summary>
    /// <param name="door">The door.</param>
    /// <returns>The site.</returns>
    public static ArenaWildernessSite FromDungeonDoor(ArenaWildernessDungeonDoor door)
    {
        ArgumentNullException.ThrowIfNull(door);
        return new ArenaWildernessSite(ArenaWildernessSiteKind.DungeonDoor, door.ChunkX, door.ChunkY, door.LocalX,
            door.LocalY, door.Block);
    }

    /// <summary>This dungeon door as the door its dungeon is generated from.</summary>
    /// <returns>The door.</returns>
    /// <exception cref="InvalidOperationException">The site is not a dungeon door.</exception>
    public ArenaWildernessDungeonDoor ToDungeonDoor()
    {
        if (Kind != ArenaWildernessSiteKind.DungeonDoor)
        {
            throw new InvalidOperationException($"A {Kind} is not a dungeon door.");
        }

        return new ArenaWildernessDungeonDoor(ChunkX, ChunkY, LocalX, LocalY, Block);
    }

    private static int Compare(ArenaWildernessSite? left, ArenaWildernessSite? right)
    {
        if (ReferenceEquals(left, right))
        {
            return 0;
        }

        if (left is null)
        {
            return -1;
        }

        if (right is null)
        {
            return 1;
        }

        var order = left.CityDistance.CompareTo(right.CityDistance);
        if (order == 0)
        {
            order = left.ChunkY.CompareTo(right.ChunkY);
        }

        if (order == 0)
        {
            order = left.ChunkX.CompareTo(right.ChunkX);
        }

        if (order == 0)
        {
            order = left.LocalY.CompareTo(right.LocalY);
        }

        return order == 0 ? left.LocalX.CompareTo(right.LocalX) : order;
    }
}

/// <summary>
///     A site as one window shows it: the site, its voxel on the window's 128 x 128 planes, and the window cell the game
///     names it by (<see cref="ArenaBuildingNames.WildernessCell" />: the corner plus the quarter).
/// </summary>
/// <param name="Site">The site in the grid.</param>
/// <param name="Column">The plane column, 0 to 127.</param>
/// <param name="Row">The plane row, 0 to 127.</param>
/// <param name="CellX">The window cell's column: the corner plus 1 for columns 64 and up (-1 to 64 on an edge window).</param>
/// <param name="CellY">The window cell's row.</param>
internal sealed record ArenaWildernessWindowSite(ArenaWildernessSite Site, int Column, int Row, int CellX, int CellY)
{
    /// <summary>The site's kind.</summary>
    public ArenaWildernessSiteKind Kind => Site.Kind;

    /// <summary>
    ///     True when the window cell is the site's own grid chunk; false only in an edge window's chunk that the game's
    ///     arithmetic wraps to the neighboring grid row (<see cref="ArenaWildernessWindow.GridOffsets" />), where the game
    ///     would address the site by a cell off the grid.
    /// </summary>
    public bool InPlace => CellX == Site.ChunkX && CellY == Site.ChunkY;
}
