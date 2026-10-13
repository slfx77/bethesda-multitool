using System.Globalization;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>
///     The stable identities of the Arena world catalog: entry identities, document identities (which are also the frame's
///     world identity and the scene's model key) and group identities, each derived from the source's own identity (the
///     upper-case file name, the file's level index, the CITYDATA province and local slot), never from enumeration order.
/// </summary>
/// <remarks>
///     <para>
///         Entries: <c>arena/mif/MAGE6.MIF</c> (a map, which opens its starting level), <c>arena/mif/MAGE6.MIF/L01</c> (one
///         level of a map with several), <c>arena/rmd/WILD001.RMD</c>, <c>arena/location/0:3</c> (a CITYDATA location),
///         <c>arena/location/0:3/wilderness</c> (the wilderness window outside a city), <c>arena/location/0:32/L01</c> (a
///         level of a main-quest or random dungeon), <c>arena/location/0:3/wilderness/window/30,28</c> (another wilderness
///         window of the city, listed for the taverns, temples and dungeon doors it holds),
///         <c>arena/location/0:3/wilderness/dungeon/30,29</c> (the dungeon behind the wilderness door in grid chunk (30, 29))
///         and <c>arena/location/0:3/wilderness/dungeon/30,29/L01</c> (one of its levels).
///     </para>
///     <para>
///         Documents: <c>arena/mif/MAGE6.MIF/L00</c> (every map level, single-level maps included),
///         <c>arena/rmd/WILD001.RMD</c>, <c>arena/city/0:3</c>, <c>arena/city/0:3/wilderness/31,31</c> (every wilderness
///         window, keyed by its corner, -1 on an edge: the default window and a listed one with the same corner are one
///         document),
///         <c>arena/dungeon/0:34/L00</c> (every level of a named random dungeon) and
///         <c>arena/city/0:3/dungeon/29,28/L00</c> (every level of a wilderness dungeon, keyed by the window its door is entered
///         from, which with the city decides its seed). Several entries may open one document (a map's entry and its starting
///         level's, a main-quest location and its numeric map, two doors entered from one window, two entries reaching one
///         wilderness window), and they then share its
///         frame, so a focus carries between them.
///     </para>
/// </remarks>
internal static class ArenaWorldIds
{
    /// <summary>The prefix of map entries and map-level documents.</summary>
    public const string MifPrefix = "arena/mif/";

    /// <summary>The prefix of wilderness chunk entries and documents.</summary>
    public const string RmdPrefix = "arena/rmd/";

    /// <summary>The prefix of CITYDATA location entries.</summary>
    public const string LocationPrefix = "arena/location/";

    /// <summary>The prefix of generated city and wilderness documents.</summary>
    public const string CityPrefix = "arena/city/";

    /// <summary>The prefix of generated named random dungeon documents.</summary>
    public const string DungeonPrefix = "arena/dungeon/";

    /// <summary>The root group of the map files.</summary>
    public const string MapsGroup = "arena.maps";

    /// <summary>The root group of the CITYDATA locations.</summary>
    public const string WorldGroup = "arena.world";

    /// <summary>The entry of a map file.</summary>
    /// <param name="fileName">The map's file name.</param>
    /// <returns>The identity.</returns>
    public static string Mif(string fileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        return MifPrefix + fileName.ToUpperInvariant();
    }

    /// <summary>The entry and document of one level of a map file.</summary>
    /// <param name="fileName">The map's file name.</param>
    /// <param name="level">The level's index in the file.</param>
    /// <returns>The identity.</returns>
    public static string MifLevel(string fileName, int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(level);
        return Mif(fileName) + "/L" + level.ToString("D2", CultureInfo.InvariantCulture);
    }

    /// <summary>The entry and document of a wilderness chunk file.</summary>
    /// <param name="fileName">The chunk's file name.</param>
    /// <returns>The identity.</returns>
    public static string Rmd(string fileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        return RmdPrefix + fileName.ToUpperInvariant();
    }

    /// <summary>The entry of a CITYDATA location.</summary>
    /// <param name="province">The province, 0 to 8.</param>
    /// <param name="local">The local slot, 0 to 47.</param>
    /// <returns>The identity.</returns>
    public static string Location(int province, int local)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{LocationPrefix}{province}:{local}");
    }

    /// <summary>The entry of one level of a main-quest or random dungeon location.</summary>
    /// <param name="province">The province.</param>
    /// <param name="local">The local slot (32 to 47).</param>
    /// <param name="level">The level's index in the dungeon (its map's, for a main-quest dungeon).</param>
    /// <returns>The identity.</returns>
    public static string LocationLevel(int province, int local, int level)
    {
        return Location(province, local) + "/L" + level.ToString("D2", CultureInfo.InvariantCulture);
    }

    /// <summary>The entry of the wilderness outside a city location.</summary>
    /// <param name="province">The province.</param>
    /// <param name="local">The local slot.</param>
    /// <returns>The identity.</returns>
    public static string LocationWilderness(int province, int local)
    {
        return Location(province, local) + "/wilderness";
    }

    /// <summary>The entry of one listed wilderness window of a city, a child of the city's wilderness entry.</summary>
    /// <param name="province">The city's province.</param>
    /// <param name="local">The city's local slot.</param>
    /// <param name="x">The window's corner column (-1 to 63, the game's arithmetic).</param>
    /// <param name="y">The window's corner row.</param>
    /// <returns>The identity.</returns>
    public static string LocationWildernessWindow(int province, int local, int x, int y)
    {
        return LocationWilderness(province, local) + string.Create(CultureInfo.InvariantCulture, $"/window/{x},{y}");
    }

    /// <summary>The entry of the dungeon behind a wilderness door, a child of the city's wilderness entry.</summary>
    /// <param name="province">The city's province.</param>
    /// <param name="local">The city's local slot.</param>
    /// <param name="chunkX">The door's chunk column in the wilderness grid.</param>
    /// <param name="chunkY">The door's chunk row in the wilderness grid.</param>
    /// <returns>The identity.</returns>
    public static string LocationWildernessDungeon(int province, int local, int chunkX, int chunkY)
    {
        return LocationWilderness(province, local) +
               string.Create(CultureInfo.InvariantCulture, $"/dungeon/{chunkX},{chunkY}");
    }

    /// <summary>The entry of one level of the dungeon behind a wilderness door.</summary>
    /// <param name="province">The city's province.</param>
    /// <param name="local">The city's local slot.</param>
    /// <param name="chunkX">The door's chunk column.</param>
    /// <param name="chunkY">The door's chunk row.</param>
    /// <param name="level">The level.</param>
    /// <returns>The identity.</returns>
    public static string LocationWildernessDungeonLevel(int province, int local, int chunkX, int chunkY, int level)
    {
        return LocationWildernessDungeon(province, local, chunkX, chunkY) + LevelSuffix(level);
    }

    /// <summary>The document of one level of a named random dungeon.</summary>
    /// <param name="province">The province, 0 to 7.</param>
    /// <param name="local">The local slot, 34 to 47.</param>
    /// <param name="level">The level.</param>
    /// <returns>The identity.</returns>
    public static string RandomDungeonLevel(int province, int local, int level)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{DungeonPrefix}{province}:{local}") + LevelSuffix(level);
    }

    /// <summary>The document of one level of a wilderness dungeon, keyed by the window its door is entered from.</summary>
    /// <param name="province">The city's province.</param>
    /// <param name="local">The city's local slot.</param>
    /// <param name="windowX">The window's corner column (-1 on the grid's west edge).</param>
    /// <param name="windowY">The window's corner row (-1 on the grid's north edge).</param>
    /// <param name="level">The level.</param>
    /// <returns>The identity.</returns>
    public static string WildernessDungeonLevel(int province, int local, int windowX, int windowY, int level)
    {
        return City(province, local) + string.Create(CultureInfo.InvariantCulture, $"/dungeon/{windowX},{windowY}") +
               LevelSuffix(level);
    }

    /// <summary>The document of a generated city.</summary>
    /// <param name="province">The province.</param>
    /// <param name="local">The local slot.</param>
    /// <returns>The identity.</returns>
    public static string City(int province, int local)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{CityPrefix}{province}:{local}");
    }

    /// <summary>The document of a generated wilderness window, keyed by its corner (one document per window per city).</summary>
    /// <param name="province">The city's province.</param>
    /// <param name="local">The city's local slot.</param>
    /// <param name="x">The window's top-left chunk column in the wilderness grid (-1 to 63, the game's arithmetic).</param>
    /// <param name="y">The window's top-left chunk row in the wilderness grid.</param>
    /// <returns>The identity.</returns>
    public static string Wilderness(int province, int local, int x, int y)
    {
        return City(province, local) + string.Create(CultureInfo.InvariantCulture, $"/wilderness/{x},{y}");
    }

    /// <summary>The group of one CITYDATA province.</summary>
    /// <param name="province">The province index.</param>
    /// <returns>The identity.</returns>
    public static string ProvinceGroup(int province)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{WorldGroup}.province.{province}");
    }

    /// <summary>The <c>/Lnn</c> suffix of a level identity.</summary>
    private static string LevelSuffix(int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(level);
        return "/L" + level.ToString("D2", CultureInfo.InvariantCulture);
    }
}
