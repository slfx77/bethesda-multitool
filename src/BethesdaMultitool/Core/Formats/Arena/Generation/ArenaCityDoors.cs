namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>What a city door does when the player uses it.</summary>
internal enum ArenaDoorAction
{
    /// <summary>The MENU entry's handler does nothing (0000:439F).</summary>
    None,

    /// <summary>A city gate: the handler leaves the city (0000:43A0, which writes the city quarters through 217B:027A).</summary>
    LeaveCity,

    /// <summary>The handler enters an interior .MIF.</summary>
    EnterInterior
}

/// <summary>A door voxel of a city's MAP1 plane and where it leads.</summary>
/// <param name="Column">Plane column.</param>
/// <param name="Row">Plane row.</param>
/// <param name="MenuIndex">The MENU entry its texture matches (0-15).</param>
/// <param name="Voxel">The MAP1 word.</param>
/// <param name="Action">What the city handler for that entry does.</param>
/// <param name="MenuType">The menu type the handler sets (DGROUP:0D48), for an interior.</param>
/// <param name="InteriorName">The interior .MIF, for an interior.</param>
internal sealed record ArenaCityDoor(
    int Column,
    int Row,
    int MenuIndex,
    ushort Voxel,
    ArenaDoorAction Action,
    int? MenuType,
    string? InteriorName);

/// <summary>
///     From a city door to the interior it opens (0000:43B1 with the handlers at 0000:4192..0000:4374,
///     0000:4054 and 0000:506D).
///     <para>
///         A MAP1 word is a door when bit 15 is set or its two bytes are equal (0000:43F3..0000:43F9)
///         and its low six bits equal a MENU entry (first match of the 16, 0000:43FB..0000:4405). The
///         entry picks a far handler from the city table (v1.07 DGROUP:898B); the handler sets the
///         menu type and calls 0000:4054 with <c>DL = ((ror16(D, 4) ^ D) &amp; 0xFF) % 8</c>, D the door's
///         byte offset in the plane, <c>row * 256 + column * 2</c> (0000:4438..0000:4448). The palace
///         handler (0000:4270) replaces DL with the location record's word at +0x31 modulo 3.
///         0000:506D formats the name from the interior format and prefix menu type - 1, number
///         DL + 1, a palace in a town or a village taking the town-palace or village-palace prefix.
///     </para>
/// </summary>
internal static class ArenaCityDoors
{
    /// <summary>The palace menu type (0000:4286 <c>mov byte [0xd48], 1</c>).</summary>
    public const int PalaceMenuType = 1;

    /// <summary>The menu type a palace takes in a town (0000:5080).</summary>
    public const int TownPalaceMenuType = 9;

    /// <summary>The menu type a palace takes in a village (0000:508A).</summary>
    public const int VillagePalaceMenuType = 10;

    /// <summary>Marks a city-table entry whose handler leaves the city.</summary>
    private const int Gate = -1;

    /// <summary>
    ///     The city handler table (v1.07 DGROUP:898B) read as the menu type each handler sets:
    ///     0 0000:4322 equipment (6), 1 0000:42D2 tavern (4), 2 0000:4341 mages guild (7),
    ///     3 0000:4303 temple (5), 4-6 0000:42B4 house (2), 7-8 0000:43A0 leave the city,
    ///     9 0000:42C3 noble house (3), 10 and 14-15 0000:439F nothing, 11-13 0000:4192 palace (1).
    ///     The types are immediates of the handlers' <c>mov byte [0xd48], n</c>, code rather than data.
    /// </summary>
    private static readonly int?[] CityMenuTypes = [6, 4, 7, 5, 2, 2, 2, Gate, Gate, 3, null, 1, 1, 1, null, null];

    /// <summary>The door's interior number before the + 1: <c>((ror16(D, 4) ^ D) &amp; 0xFF) % 8</c>.</summary>
    public static int InteriorIndex(int column, int row)
    {
        var offset = (ushort)((row << 8) | (column << 1));
        var rotated = (ushort)((offset >> 4) | (offset << 12));
        return ((rotated ^ offset) & 0xFF) % 8;
    }

    /// <summary>The palace interior number before the + 1 (0000:428B..0000:4293): the record word at +0x31 modulo 3.</summary>
    public static int PalaceIndex(ushort palaceWord)
    {
        return palaceWord % 3;
    }

    /// <summary>The menu type of a city MENU entry, or null when its handler opens no interior.</summary>
    public static int? CityMenuType(int menuIndex)
    {
        if ((uint)menuIndex >= (uint)CityMenuTypes.Length)
        {
            return null;
        }

        var type = CityMenuTypes[menuIndex];
        return type is > 0 ? type : null;
    }

    /// <summary>
    ///     0000:506D: the interior .MIF for a menu type and index. A palace in a town or a village
    ///     takes the town-palace or village-palace prefix.
    /// </summary>
    public static string InteriorName(string format, IReadOnlyList<string> prefixes, int menuType, int index,
        ArenaCityType cityType)
    {
        ArgumentNullException.ThrowIfNull(format);
        ArgumentNullException.ThrowIfNull(prefixes);
        var type = menuType;
        if (type == PalaceMenuType && cityType == ArenaCityType.Town)
        {
            type = TownPalaceMenuType;
        }
        else if (type == PalaceMenuType && cityType == ArenaCityType.Village)
        {
            type = VillagePalaceMenuType;
        }

        var withPrefix = format.Replace("%s", prefixes[type - 1], StringComparison.Ordinal);
        return ArenaGenerationTables.FormatNumber(withPrefix, index + 1);
    }

    /// <summary>Every door of a city's MAP1 plane, in plane order.</summary>
    /// <param name="map1">MAP1, memory convention (0x4000 words).</param>
    /// <param name="menu">The MENU table of the city's .INF.</param>
    /// <param name="cityType">The city type (DGROUP:0A47).</param>
    /// <param name="palaceWord">The location record's word at +0x31.</param>
    /// <param name="tables">The executable's tables (interior format and prefixes).</param>
    public static IReadOnlyList<ArenaCityDoor> Find(ushort[] map1, IReadOnlyList<byte> menu, ArenaCityType cityType,
        ushort palaceWord, ArenaGenerationTables tables)
    {
        ArgumentNullException.ThrowIfNull(map1);
        ArgumentNullException.ThrowIfNull(menu);
        ArgumentNullException.ThrowIfNull(tables);

        var doors = new List<ArenaCityDoor>();
        for (var i = 0; i < map1.Length; i++)
        {
            var voxel = map1[i];
            var low = voxel & 0xFF;
            if (voxel == 0 || ((voxel & 0x8000) == 0 && low != voxel >> 8))
            {
                continue;
            }

            var menuIndex = -1;
            for (var k = 0; k < ArenaInfMenuTables.MenuCount && k < menu.Count; k++)
            {
                if (menu[k] == (low & 0x3F))
                {
                    menuIndex = k;
                    break;
                }
            }

            if (menuIndex < 0)
            {
                continue;
            }

            var column = i & 0x7F;
            var row = i >> 7;
            var entry = CityMenuTypes[menuIndex];
            if (entry is null)
            {
                doors.Add(new ArenaCityDoor(column, row, menuIndex, voxel, ArenaDoorAction.None, null, null));
                continue;
            }

            if (entry == Gate)
            {
                doors.Add(new ArenaCityDoor(column, row, menuIndex, voxel, ArenaDoorAction.LeaveCity, null, null));
                continue;
            }

            var menuType = entry.Value;
            var index = menuType == PalaceMenuType ? PalaceIndex(palaceWord) : InteriorIndex(column, row);
            var name = InteriorName(tables.InteriorNameFormat, tables.InteriorPrefixes, menuType, index, cityType);
            doors.Add(new ArenaCityDoor(column, row, menuIndex, voxel, ArenaDoorAction.EnterInterior, menuType, name));
        }

        return doors;
    }
}
