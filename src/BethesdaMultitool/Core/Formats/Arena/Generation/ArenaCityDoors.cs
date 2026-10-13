using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>What a city door does when the player uses it.</summary>
internal enum ArenaDoorAction
{
    /// <summary>The MENU entry's handler does nothing (0000:439F).</summary>
    None,

    /// <summary>A city gate: the handler leaves the city (0000:43A0, which writes the city quarters through 217B:027A).</summary>
    LeaveCity,

    /// <summary>The handler enters an interior .MIF.</summary>
    EnterInterior,

    /// <summary>
    ///     The Imperial City's palace gate (0000:4192 with the province byte DGROUP:0A46 = 8): no palace interior. At
    ///     main-quest stage 8 the handler requests the named level <see cref="ArenaCityDoor.InteriorName" />
    ///     (IMPPAL.MIF) as a named dungeon; at any other stage nothing loads
    ///     (<see cref="ArenaCityDoors.ImperialPalaceNote" />).
    /// </summary>
    EnterImperialPalace
}

/// <summary>A door voxel of a city's MAP1 plane and where it leads.</summary>
/// <param name="Column">Plane column.</param>
/// <param name="Row">Plane row.</param>
/// <param name="MenuIndex">The MENU entry its texture matches (0-15).</param>
/// <param name="Voxel">The MAP1 word.</param>
/// <param name="Action">What the city handler for that entry does.</param>
/// <param name="MenuType">The menu type the handler sets (DGROUP:0D48), for an interior.</param>
/// <param name="InteriorName">
///     The interior .MIF, for an interior; for the Imperial palace gate, the named level it requests at main-quest stage 8.
/// </param>
internal sealed record ArenaCityDoor(
    int Column,
    int Row,
    int MenuIndex,
    ushort Voxel,
    ArenaDoorAction Action,
    int? MenuType,
    string? InteriorName)
{
    /// <summary>
    ///     What the door does beyond its action, as documentation (the Imperial palace gate's main-quest stage condition,
    ///     <see cref="ArenaCityDoors.ImperialPalaceNote" />), or null.
    /// </summary>
    public string? Note { get; init; }
}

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
///     <para>
///         The palace entry 0000:4192 first tests the PROVINCE byte (DGROUP:0A46, location record
///         +0x24): only outside province 8 does it reach 0000:4270. In the Imperial City its two
///         gates (MAP1 0xA535 at (60, 127) and 0xA534 at (61, 127)) open no palace interior at all
///         (<see cref="ImperialPalaceNote" />; TestOutput/arena-building-names-re-20261012 SPEC 5,
///         confirmed by the verifier through the dispatcher at every stage 0-10 and 255). The
///         location id byte cannot tell the Imperial City (id byte 0) from North Point (province 0
///         local 0, also 0), so nothing here keys on it.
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

    /// <summary>The main-quest stage (DGROUP:0F77) at which the Imperial palace gate loads its level (0000:4192).</summary>
    public const int ImperialPalaceStage = 8;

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

    /// <summary>
    ///     What the Imperial palace gate does (0000:4192 with DGROUP:0A46 = 8), stated as documentation: BMT models no
    ///     quest state, so the door reports the level and this condition rather than acting on a stage.
    /// </summary>
    /// <param name="levelName">The level the gate requests (<see cref="ArenaGenerationTables.ImperialPalaceLevel" />).</param>
    public static string ImperialPalaceNote(string levelName)
    {
        ArgumentNullException.ThrowIfNull(levelName);
        var stage = ImperialPalaceStage.ToString(CultureInfo.InvariantCulture);
        return "The Imperial palace gate (0000:4192, province 8) branches on the main-quest stage (DGROUP:0F77): at stage "
               + stage + " it plays MORPH.FLC, then JAGAR.FLC with TEMPLATE.DAT #1447, and loads "
               + levelName.ToUpperInvariant() + " as a named dungeon (kind 2, the START.MIF path, at its own MHDR start); "
               + "at stage 9 it shows TEMPLATE.DAT #1501 and loads nothing; at any other stage it turns the player away "
               + "(DGROUP:8888) and loads nothing. The record word +0x31 that numbers every other city's palace is never "
               + "read there.";
    }

    /// <summary>Every door of a city's MAP1 plane, in plane order.</summary>
    /// <param name="map1">MAP1, memory convention (0x4000 words).</param>
    /// <param name="menu">The MENU table of the city's .INF.</param>
    /// <param name="cityType">The city type (DGROUP:0A47).</param>
    /// <param name="palaceWord">The location record's word at +0x31.</param>
    /// <param name="tables">The executable's tables (interior format and prefixes, the Imperial palace level).</param>
    /// <param name="province">
    ///     The province byte (DGROUP:0A46, location record +0x24): in province 8 a palace door is the Imperial palace gate.
    /// </param>
    public static IReadOnlyList<ArenaCityDoor> Find(ushort[] map1, IReadOnlyList<byte> menu, ArenaCityType cityType,
        ushort palaceWord, ArenaGenerationTables tables, int province)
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
            if (menuType == PalaceMenuType && province == ArenaCityTemplate.ImperialProvince)
            {
                doors.Add(new ArenaCityDoor(column, row, menuIndex, voxel, ArenaDoorAction.EnterImperialPalace, null,
                    tables.ImperialPalaceLevel) { Note = ImperialPalaceNote(tables.ImperialPalaceLevel) });
                continue;
            }

            var index = menuType == PalaceMenuType ? PalaceIndex(palaceWord) : InteriorIndex(column, row);
            var name = InteriorName(tables.InteriorNameFormat, tables.InteriorPrefixes, menuType, index, cityType);
            doors.Add(new ArenaCityDoor(column, row, menuIndex, voxel, ArenaDoorAction.EnterInterior, menuType, name));
        }

        return doors;
    }
}
