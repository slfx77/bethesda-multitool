namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>The two wilderness buildings the game names (DGROUP:67FE maps MENU 3 and 4 to a label; every other entry to none).</summary>
internal enum ArenaWildernessBuildingKind
{
    /// <summary>A tavern, MENU[3] of the wilderness .INF (11 in every retail one), named by <c>%nt</c> (2DA2:094F).</summary>
    Tavern,

    /// <summary>A temple, MENU[4] of the wilderness .INF (12 in every retail one), named by <c>%tem</c> (2DA2:0D8C).</summary>
    Temple
}

/// <summary>A named door of a wilderness window.</summary>
/// <param name="Column">The plane column (0-127).</param>
/// <param name="Row">The plane row (0-127).</param>
/// <param name="Kind">Tavern or temple.</param>
/// <param name="CellX">The wilderness grid column of the chunk the door lies in (<see cref="ArenaBuildingNames.WildernessCell" />).</param>
/// <param name="CellY">The grid row of that chunk.</param>
/// <param name="First">The prefix index drawn.</param>
/// <param name="Second">The suffix index drawn.</param>
/// <param name="Name">The name (<see cref="ArenaBuildingNames.WildernessTavernName" /> or <see cref="ArenaBuildingNames.WildernessTempleName" />).</param>
internal sealed record ArenaWildernessBuildingDoor(
    int Column,
    int Row,
    ArenaWildernessBuildingKind Kind,
    int CellX,
    int CellY,
    int First,
    int Second,
    string Name)
{
    /// <summary>The seed the name was drawn from, <c>(CellY &lt;&lt; 16) | CellX</c>.</summary>
    public uint Seed => ArenaBuildingNames.WildernessSeed(CellX, CellY);
}

/// <summary>
///     The taverns and temples of a wilderness window and their names (the door label 2826:0C15, which maps the door's
///     MENU index through DGROUP:67FE, and the interior text tokens; TestOutput/arena-building-names-re-20261012 SPEC
///     section 4, confirmed by the verifier on 4,096 of 4,096 grid cells of each kind and on the 58 doors of 24 retail
///     windows).
///     <para>
///         A door is a MAP1 word <c>(m &lt;&lt; 8) | m</c> with bit 15 clear, m = MENU[3] (tavern) or MENU[4] (temple) of
///         the wilderness .INF. The name depends only on the grid cell of the chunk the door lies in, never on the city:
///         every tavern of one chunk shares one name, and so does every temple. Nothing else in the wilderness is named
///         (houses, crypts, towers, a bit-15 door: none of the 188 other doors of the investigator's 24 retail windows
///         had a label). A chunk shown alone, outside a window, has no cell and therefore no name.
///     </para>
/// </summary>
internal static class ArenaWildernessBuildingDoors
{
    /// <summary>The MENU entry of a wilderness tavern (DGROUP:67FE[3] = 4, the <c>%nt</c> label).</summary>
    public const int TavernMenuIndex = 3;

    /// <summary>The MENU entry of a wilderness temple (DGROUP:67FE[4] = 5, the <c>%tem</c> label).</summary>
    public const int TempleMenuIndex = 4;

    /// <summary>Every named door of a window, in plane order.</summary>
    /// <param name="map1">The window's MAP1 plane, 128 x 128 row-major (memory and file convention coincide for a window).</param>
    /// <param name="menu">The MENU table of the wilderness .INF (<see cref="ArenaInfMenuTables.Menu" />).</param>
    /// <param name="windowX">The window's top-left grid column (<see cref="ArenaWildernessWindow" />).</param>
    /// <param name="windowY">The window's top-left grid row.</param>
    /// <param name="pools">The executable's name pools.</param>
    /// <exception cref="ArgumentException">The plane is not a 128 x 128 window or the MENU table is short.</exception>
    public static IReadOnlyList<ArenaWildernessBuildingDoor> Find(IReadOnlyList<ushort> map1, IReadOnlyList<byte> menu,
        int windowX, int windowY, ArenaBuildingNamePools pools)
    {
        ArgumentNullException.ThrowIfNull(map1);
        ArgumentNullException.ThrowIfNull(menu);
        ArgumentNullException.ThrowIfNull(pools);
        if (map1.Count != ArenaMemoryPlanes.CellCount)
        {
            throw new ArgumentException($"A wilderness window's MAP1 holds {ArenaMemoryPlanes.CellCount} words, not {map1.Count}.",
                nameof(map1));
        }

        if (menu.Count <= TempleMenuIndex)
        {
            throw new ArgumentException($"The MENU table holds {menu.Count} entries.", nameof(menu));
        }

        var tavern = DoorWord(menu[TavernMenuIndex]);
        var temple = DoorWord(menu[TempleMenuIndex]);
        var doors = new List<ArenaWildernessBuildingDoor>();
        for (var i = 0; i < map1.Count; i++)
        {
            var word = map1[i];
            if ((word & 0x8000) != 0 || (word != tavern && word != temple))
            {
                continue;
            }

            var column = i % ArenaMemoryPlanes.Pitch;
            var row = i / ArenaMemoryPlanes.Pitch;
            var (cellX, cellY) = ArenaBuildingNames.WildernessCell(windowX, windowY, column, row);
            if (word == tavern)
            {
                var (first, second) = ArenaBuildingNames.WildernessTavernDraws(cellX, cellY);
                doors.Add(new ArenaWildernessBuildingDoor(column, row, ArenaWildernessBuildingKind.Tavern, cellX, cellY, first,
                    second, ArenaBuildingNames.WildernessTavernName(cellX, cellY, pools)));
            }
            else
            {
                var (first, second) = ArenaBuildingNames.WildernessTempleDraws(cellX, cellY);
                doors.Add(new ArenaWildernessBuildingDoor(column, row, ArenaWildernessBuildingKind.Temple, cellX, cellY, first,
                    second, ArenaBuildingNames.WildernessTempleName(cellX, cellY, pools)));
            }
        }

        return doors;
    }

    /// <summary>The door word of a MENU entry, <c>(m &lt;&lt; 8) | m</c> (an unset entry, 0xFF, gives 0xFFFF, which bit 15 excludes).</summary>
    private static ushort DoorWord(byte menuValue)
    {
        return (ushort)((menuValue << 8) | menuValue);
    }
}
