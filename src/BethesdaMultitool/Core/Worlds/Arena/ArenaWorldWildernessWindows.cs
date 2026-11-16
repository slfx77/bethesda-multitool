using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>The city whose wilderness windows a catalog lists, and where its entries go.</summary>
/// <param name="Province">The city's province.</param>
/// <param name="Local">The city's local slot.</param>
/// <param name="Name">The city's name.</param>
/// <param name="GroupId">The province group the entries are listed in.</param>
/// <param name="ParentId">The city's wilderness entry, the entries' parent.</param>
/// <param name="Generation">The source generation every entry carries.</param>
internal sealed record ArenaWorldWindowCity(int Province, int Local, string Name, string GroupId, string ParentId,
    long Generation);

/// <summary>A catalog entry of a listed wilderness window and the document it opens (null when it opens none).</summary>
/// <param name="Entry">The entry.</param>
/// <param name="Document">The window's document, or null for a window the game reads outside its grid.</param>
internal sealed record ArenaWorldWindowEntry(WorldEntry Entry, ArenaWorldDocument? Document);

/// <summary>
///     The listed wilderness windows of a city in the world catalog (<see cref="ArenaWildernessWindowPlanner" />): their
///     entries, labels and details, and the dungeon doors a loaded window's map names.
/// </summary>
/// <remarks>
///     <para>
///         <b>Entries.</b> Each listed window is a child of the city's wilderness entry, <c>arena/location/p:l/wilderness/window/x,y</c>,
///         labeled by city and coordinates, such as <c>Thorkan Park wilderness (31, 29)</c>. Its detail retains the
///         distinct tavern and temple names in plane order, each named as the game names it by its window cell, followed
///         by the dungeon doors and generation information. It opens the window's document, keyed by the city and corner
///         (<see cref="ArenaWorldDocument.ForWildernessWindow" />), registered once, so every entry that reaches one window
///         of one city opens one document. A window the game reads outside its grid
///         (<see cref="ArenaWildernessWindow.UndefinedReason" />) is listed with no view and the reason; an edge window that
///         wraps opens, and its detail says so.
///     </para>
///     <para>
///         <b>Dungeon doors.</b> A map marker cannot open another document, so the dungeon behind a dungeon door is listed
///         beside the window instead, as a sibling entry under the city's wilderness
///         (<see cref="ArenaWildernessWindowPlanner.ListedDungeonDoors" />), and the door's marker names that dungeon and
///         says where to open it (<see cref="DungeonDoorLabel" />).
///     </para>
/// </remarks>
internal static class ArenaWorldWildernessWindows
{
    /// <summary>The start of a dungeon door's marker label.</summary>
    public const string DungeonDoorPrefix = "Dungeon entrance: ";

    /// <summary>The entries of a city's listed windows, in the plan's order.</summary>
    /// <param name="city">The city and where its entries go.</param>
    /// <param name="windows">The windows (<see cref="ArenaWildernessWindowPlanner.Plan" />).</param>
    /// <param name="pools">The executable's name pools.</param>
    /// <param name="register">
    ///     Registers a document and returns the one registered under its identity (the given one when it is new), so that
    ///     a window already registered, the default window included, is shared.
    /// </param>
    /// <returns>The entries.</returns>
    public static List<ArenaWorldWindowEntry> Entries(ArenaWorldWindowCity city,
        IReadOnlyList<ArenaWildernessWindowPick> windows, ArenaBuildingNamePools pools,
        Func<ArenaWorldDocument, ArenaWorldDocument> register)
    {
        ArgumentNullException.ThrowIfNull(city);
        ArgumentNullException.ThrowIfNull(windows);
        ArgumentNullException.ThrowIfNull(pools);
        ArgumentNullException.ThrowIfNull(register);
        var entries = new List<ArenaWorldWindowEntry>(windows.Count);
        foreach (var window in windows)
        {
            var id = ArenaWorldIds.LocationWildernessWindow(city.Province, city.Local, window.X, window.Y);
            var label = string.Create(CultureInfo.InvariantCulture,
                $"{city.Name} wilderness ({window.X}, {window.Y})");
            var detail = Label(window, pools) + "; " + Detail(window, pools);
            if (window.UndefinedReason is { } reason)
            {
                entries.Add(new ArenaWorldWindowEntry(new WorldEntry(id, label, WorldEntryKind.Wilderness, city.GroupId,
                    WorldCapabilities.None, city.Generation)
                {
                    ParentId = city.ParentId,
                    Detail = detail,
                    UnavailableReason = reason
                }, null));
                continue;
            }

            var document = register(ArenaWorldDocument.ForWildernessWindow(city.Province, city.Local, window.X, window.Y,
                string.Create(CultureInfo.InvariantCulture, $"{city.Name} wilderness {window.X},{window.Y}")));
            entries.Add(new ArenaWorldWindowEntry(new WorldEntry(id, label, WorldEntryKind.Wilderness, city.GroupId,
                WorldCapabilities.Map2D | WorldCapabilities.Scene3D, city.Generation)
            {
                ParentId = city.ParentId,
                Detail = detail,
                Coordinates = ArenaWorldFrame.Coordinates(document.Id)
            }, document));
        }

        return entries;
    }

    /// <summary>
    ///     A window's full label retained in entry details: <c>Wilderness (x, y): </c>, then its distinct tavern and temple
    ///     names in plane order, then <c>dungeon door</c> or <c>N dungeon doors</c>.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="pools">The executable's name pools.</param>
    /// <returns>The label.</returns>
    public static string Label(ArenaWildernessWindowPick window, ArenaBuildingNamePools pools)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(pools);
        var parts = new List<string>();
        var doors = 0;
        foreach (var shown in window.Contents)
        {
            if (shown.Kind == ArenaWildernessSiteKind.DungeonDoor)
            {
                doors++;
                continue;
            }

            var name = Name(shown.Kind, shown.CellX, shown.CellY, pools);
            if (!parts.Contains(name, StringComparer.Ordinal))
            {
                parts.Add(name);
            }
        }

        if (doors == 1)
        {
            parts.Add("dungeon door");
        }
        else if (doors > 1)
        {
            parts.Add(doors.ToString(CultureInfo.InvariantCulture) + " dungeon doors");
        }

        var corner = string.Create(CultureInfo.InvariantCulture, $"Wilderness ({window.X}, {window.Y})");
        return parts.Count == 0 ? corner : corner + ": " + string.Join(", ", parts);
    }

    /// <summary>
    ///     A window's detail: the corner and the WILD blocks the game reads, what the window is listed for (each pick's
    ///     rank among the sites of its kind, 1 the nearest the city), what it shows, where its dungeon doors' dungeons are
    ///     listed, and for an edge window how the game's arithmetic reads it.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="pools">The executable's name pools.</param>
    /// <returns>The detail.</returns>
    public static string Detail(ArenaWildernessWindowPick window, ArenaBuildingNamePools pools)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(pools);
        var culture = CultureInfo.InvariantCulture;
        var text = new StringBuilder();
        text.Append(culture, $"the 2 x 2 chunk window at ({window.X}, {window.Y}), the one the game holds while the player ")
            .Append("stands in its middle quarters (217B:0434)");
        if (window.Chunks is { } chunks)
        {
            text.Append(", WILD blocks ").Append(string.Join(", ", chunks));
        }

        if (window.Picks.Count > 0)
        {
            text.Append("; listed for ").AppendJoin(", ", window.Picks.Select(pick => PickText(pick, pools)))
                .Append(" (#n: the n-th nearest the city of its kind)");
        }

        var taverns = window.Contents.Count(static shown => shown.Kind == ArenaWildernessSiteKind.Tavern);
        var temples = window.Contents.Count(static shown => shown.Kind == ArenaWildernessSiteKind.Temple);
        var doors = window.Contents.Count(static shown => shown.Kind == ArenaWildernessSiteKind.DungeonDoor);
        text.Append(culture, $"; it shows {taverns} tavern door(s), {temples} temple door(s) and {doors} dungeon door(s)");
        if (doors > 0)
        {
            text.Append("; a map marker cannot open a document, so each dungeon door's dungeon is listed beside this window");
        }

        if (window.IsEdge)
        {
            text.Append("; edge window: ").Append(window.UndefinedReason ?? WrapText(window));
        }

        return text.ToString();
    }

    /// <summary>
    ///     The dungeon doors of a loaded window, labeled (<see cref="DungeonDoorLabel" />): the voxels holding the door flat
    ///     <c>0x8000 | ITEM[15]</c> of the wilderness .INF (<see cref="ArenaWildernessDungeonSeed" />), in plane order.
    /// </summary>
    /// <param name="planes">The window's planes (128 x 128).</param>
    /// <param name="inf">The wilderness .INF, or null when it is unavailable (then no door is found).</param>
    /// <param name="windowX">The window's corner column.</param>
    /// <param name="windowY">The window's corner row.</param>
    /// <param name="cityWord">The city record's +0x34 dword (<see cref="ArenaWildernessDungeonSeed.CityWord" />).</param>
    /// <param name="cityName">The city's name.</param>
    /// <param name="opens">Whether the catalog lists an entry opening the dungeon behind the door in grid chunk (x, y).</param>
    /// <returns>The doors.</returns>
    public static List<ArenaWorldCityDoor> DungeonDoors(ArenaLevelPlanes planes, ArenaInfFile? inf, int windowX,
        int windowY, uint cityWord, string cityName, Func<int, int, bool> opens)
    {
        ArgumentNullException.ThrowIfNull(planes);
        ArgumentNullException.ThrowIfNull(cityName);
        ArgumentNullException.ThrowIfNull(opens);
        if (inf is null || planes.Width != ArenaMemoryPlanes.Pitch || planes.Depth != ArenaMemoryPlanes.Pitch)
        {
            return [];
        }

        var item = ArenaInfMenuTables.FromInf(inf).Items[ArenaWildernessDungeonSeed.DoorItem];
        if (item == ArenaInfMenuTables.None)
        {
            return [];
        }

        var word = ArenaWildernessDungeonSeed.DoorWord(item);
        var doors = new List<ArenaWorldCityDoor>();
        for (var index = 0; index < planes.Map1.Length; index++)
        {
            if (planes.Map1[index] != word)
            {
                continue;
            }

            var column = index % ArenaMemoryPlanes.Pitch;
            var row = index / ArenaMemoryPlanes.Pitch;
            doors.Add(new ArenaWorldCityDoor(column, row, ArenaDoorAction.EnterInterior,
                DungeonDoorLabel(windowX, windowY, column, row, cityWord, cityName, opens)));
        }

        return doors;
    }

    /// <summary>
    ///     A dungeon door's marker label: the dungeon behind it as its catalog entry names it (<c>Wilderness dungeon (chunk
    ///     x, y)</c>), its seed and level count, the window it is entered from (the door's own, which may differ from the
    ///     window shown), and whether the catalog opens it. A door in an edge window's wrapped chunk sits at a window cell
    ///     off the grid, where the window the game would enter it from is not established; its label says so.
    /// </summary>
    /// <param name="windowX">The shown window's corner column.</param>
    /// <param name="windowY">The shown window's corner row.</param>
    /// <param name="column">The door's plane column, 0 to 127.</param>
    /// <param name="row">The door's plane row, 0 to 127.</param>
    /// <param name="cityWord">The city record's +0x34 dword.</param>
    /// <param name="cityName">The city's name.</param>
    /// <param name="opens">Whether the catalog lists an entry opening the dungeon behind the door in grid chunk (x, y).</param>
    /// <returns>The label.</returns>
    public static string DungeonDoorLabel(int windowX, int windowY, int column, int row, uint cityWord, string cityName,
        Func<int, int, bool> opens)
    {
        ArgumentNullException.ThrowIfNull(cityName);
        ArgumentNullException.ThrowIfNull(opens);
        var culture = CultureInfo.InvariantCulture;
        var (cellX, cellY) = ArenaBuildingNames.WildernessCell(windowX, windowY, column, row);
        if (cellX is < 0 or >= ArenaWildernessGrid.Size || cellY is < 0 or >= ArenaWildernessGrid.Size)
        {
            return DungeonDoorPrefix + string.Create(culture,
                $"a dungeon door at window cell ({cellX}, {cellY}) of the edge window ({windowX}, {windowY}), off the " +
                $"wilderness grid: the window the game would enter it from is not established");
        }

        var doorX = ArenaWildernessDungeonSeed.WindowCorner(cellX, column % ArenaRmdFile.Width);
        var doorY = ArenaWildernessDungeonSeed.WindowCorner(cellY, row % ArenaRmdFile.Depth);
        var seed = ArenaWildernessDungeonSeed.Seed(cityWord, doorX, doorY);
        var levels = ArenaRandomDungeonGenerator.Layout(seed, ArenaRandomDungeonKind.Wilderness).LevelCount;
        var opening = opens(cellX, cellY)
            ? "; open it from its catalog entry under " + cityName + " wilderness"
            : "; the catalog does not open it";
        return DungeonDoorPrefix + string.Create(culture,
            $"Wilderness dungeon (chunk {cellX}, {cellY}), seed 0x{seed:X8}, {levels} level(s), entered from window " +
            $"({doorX}, {doorY})") + opening;
    }

    /// <summary>A tavern's or temple's name as the game gives it for a window cell (<see cref="ArenaBuildingNames" />).</summary>
    private static string Name(ArenaWildernessSiteKind kind, int cellX, int cellY, ArenaBuildingNamePools pools)
    {
        return kind == ArenaWildernessSiteKind.Tavern
            ? ArenaBuildingNames.WildernessTavernName(cellX, cellY, pools)
            : ArenaBuildingNames.WildernessTempleName(cellX, cellY, pools);
    }

    /// <summary>One pick in a detail: its kind, rank, name (a building's) and chunk.</summary>
    private static string PickText(ArenaWildernessPick pick, ArenaBuildingNamePools pools)
    {
        var site = pick.Site;
        var culture = CultureInfo.InvariantCulture;
        if (site.Kind == ArenaWildernessSiteKind.DungeonDoor)
        {
            return string.Create(culture, $"dungeon door #{pick.Rank} (chunk {site.ChunkX}, {site.ChunkY})");
        }

        var kind = site.Kind == ArenaWildernessSiteKind.Tavern ? "tavern" : "temple";
        return string.Create(culture,
            $"{kind} #{pick.Rank} '{Name(site.Kind, site.ChunkX, site.ChunkY, pools)}' (chunk {site.ChunkX}, {site.ChunkY})");
    }

    /// <summary>How the game's arithmetic reads an edge window that stays inside the grid: each chunk's offset and cell.</summary>
    private static string WrapText(ArenaWildernessWindowPick window)
    {
        var cells = ArenaWildernessWindow.GridOffsets(window.X, window.Y).Select(static offset =>
            string.Create(CultureInfo.InvariantCulture,
                $"{offset} = ({offset % ArenaWildernessGrid.Size}, {offset / ArenaWildernessGrid.Size})"));
        return "the game reads its chunks at grid offsets " + string.Join(", ", cells) +
               " (217B:03C0 computes y * 64 + x unbounded), wrapping to the neighboring grid row; whether a player can " +
               "walk there is not established";
    }
}
