using System.Globalization;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>
///     The labeled doors a generated level's map shows (<see cref="ArenaWorldLevel.CityDoors" />): a city's doors and gates
///     from its building tables, and a wilderness window's taverns and temples, each named as the game names it
///     (<see cref="ArenaBuildingNames" />).
/// </summary>
/// <remarks>
///     A city names its taverns, temples and equipment stores (the first <see cref="ArenaBuildingCounts" /> records the game
///     keeps; 1194:3FE1, 4007, 402D). An equipment store's name is expanded when the install's NAMECHNK.DAT reads
///     (<see cref="ArenaCityGenerator.NameGenerator" />), else its template is shown as stored. The Imperial City's palace
///     gates name the level they request and its main-quest condition (<see cref="ArenaCityDoors.ImperialPalaceNote" />).
///     A wilderness window names only its taverns and temples, by the grid cell of each door's chunk.
/// </remarks>
internal static class ArenaWorldDoorLabels
{
    /// <summary>A generated city's doors on its level, labeled from its building tables.</summary>
    /// <param name="city">The city.</param>
    /// <param name="width">The level width; doors beyond it are not on the level.</param>
    /// <param name="depth">The level depth.</param>
    /// <param name="names">The name generator, or null to show equipment store templates unexpanded.</param>
    /// <returns>The doors in plane order.</returns>
    public static List<ArenaWorldCityDoor> City(ArenaGeneratedCity city, int width, int depth, ArenaNameGenerator? names)
    {
        ArgumentNullException.ThrowIfNull(city);
        var labels = new Dictionary<(int Column, int Row), string>();
        var buildings = city.Buildings;
        Name(labels, buildings.Taverns, buildings.Counts.Taverns, city.TavernNames);
        Name(labels, buildings.EquipmentStores, buildings.Counts.EquipmentStores,
            names is null ? city.EquipmentTemplates : city.EquipmentNames(names));
        Name(labels, buildings.Temples, buildings.Counts.Temples, city.TempleNames);
        var doors = new List<ArenaWorldCityDoor>();
        foreach (var door in city.Doors)
        {
            if (door.Column >= width || door.Row >= depth)
            {
                continue;
            }

            labels.TryGetValue((door.Column, door.Row), out var name);
            doors.Add(new ArenaWorldCityDoor(door.Column, door.Row, door.Action, DoorLabel(door, name)));
        }

        return doors;
    }

    /// <summary>
    ///     A wilderness window's named doors (<see cref="ArenaWildernessBuildingDoors.Find" /> over the window's MAP1 and
    ///     the wilderness .INF's MENU table), labeled with the building kind, its name and the grid cell that named it.
    /// </summary>
    /// <param name="planes">The window's planes (128 x 128).</param>
    /// <param name="inf">The wilderness .INF, or null when it is unavailable (then nothing is named).</param>
    /// <param name="windowX">The window's top-left grid column.</param>
    /// <param name="windowY">The window's top-left grid row.</param>
    /// <param name="pools">The executable's name pools.</param>
    /// <returns>The doors in plane order.</returns>
    public static List<ArenaWorldCityDoor> Wilderness(ArenaLevelPlanes planes, ArenaInfFile? inf, int windowX, int windowY,
        ArenaBuildingNamePools pools)
    {
        ArgumentNullException.ThrowIfNull(planes);
        ArgumentNullException.ThrowIfNull(pools);
        if (inf is null || planes.Width != ArenaMemoryPlanes.Pitch || planes.Depth != ArenaMemoryPlanes.Pitch)
        {
            return [];
        }

        var menu = ArenaInfMenuTables.FromInf(inf).Menu;
        return
        [
            .. ArenaWildernessBuildingDoors.Find(planes.Map1, menu, windowX, windowY, pools).Select(door =>
                new ArenaWorldCityDoor(door.Column, door.Row, ArenaDoorAction.EnterInterior, WildernessLabel(door)))
        ];
    }

    /// <summary>A wilderness door's label: the building kind, its name, and the grid cell that seeded it.</summary>
    public static string WildernessLabel(ArenaWildernessBuildingDoor door)
    {
        ArgumentNullException.ThrowIfNull(door);
        var kind = door.Kind == ArenaWildernessBuildingKind.Tavern ? "Tavern" : "Temple";
        return string.Create(CultureInfo.InvariantCulture,
            $"{kind} '{door.Name}' (wilderness cell {door.CellX},{door.CellY})");
    }

    /// <summary>A city door's label: the building kind its handler opens, its name, and the interior map.</summary>
    public static string DoorLabel(ArenaCityDoor door, string? name)
    {
        ArgumentNullException.ThrowIfNull(door);
        return door.Action switch
        {
            ArenaDoorAction.LeaveCity => "City gate",
            ArenaDoorAction.None => string.Create(CultureInfo.InvariantCulture,
                $"Door (MENU entry {door.MenuIndex} has no handler)"),
            ArenaDoorAction.EnterImperialPalace => string.Create(CultureInfo.InvariantCulture,
                $"Imperial Palace gate ({door.InteriorName?.ToUpperInvariant()}, main-quest stage " +
                $"{ArenaCityDoors.ImperialPalaceStage} only)"),
            _ => BuildingKind(door.MenuType) + (name is null ? string.Empty : " '" + name + "'") +
                 (door.InteriorName is null ? string.Empty : " (" + door.InteriorName.ToUpperInvariant() + ")")
        };
    }

    /// <summary>
    ///     The building a city handler's menu type opens (the handler table <see cref="ArenaCityDoors" /> reads, v1.07
    ///     DGROUP:898B: 6 equipment, 4 tavern, 7 mages guild, 5 temple, 2 house, 3 noble house, 1 palace).
    /// </summary>
    public static string BuildingKind(int? menuType)
    {
        return menuType switch
        {
            ArenaCityDoors.PalaceMenuType => "Palace",
            2 => "House",
            3 => "Noble house",
            4 => "Tavern",
            5 => "Temple",
            6 => "Equipment store",
            7 => "Mages guild",
            _ => "Interior"
        };
    }

    /// <summary>Names the first <paramref name="count" /> records, the ones the game keeps (1194:3FE1, 4007, 402D).</summary>
    private static void Name(Dictionary<(int Column, int Row), string> labels, IReadOnlyList<ArenaBuildingRecord> records,
        int count, IReadOnlyList<string> names)
    {
        var named = Math.Min(count, Math.Min(records.Count, names.Count));
        for (var index = 0; index < named; index++)
        {
            labels.TryAdd((records[index].Column, records[index].Row), names[index]);
        }
    }
}
