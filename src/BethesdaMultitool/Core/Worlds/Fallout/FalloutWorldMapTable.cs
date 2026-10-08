using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Worlds.Fallout;

/// <summary>What the game's own tables say about one map, keyed by its file stem.</summary>
/// <param name="Index">The map's index in the game's map table.</param>
/// <param name="LookupName">Fallout 2's <c>lookup_name</c> (<c>DATA\MAPS.TXT</c>), or null.</param>
/// <param name="Areas">The areas that name the map, the chosen one first (see <see cref="FalloutWorldMapTable" />).</param>
/// <param name="ElevationNames">The three automap elevation names (<c>MAP.MSG</c> 200 + 3 index + elevation), empty when unnamed.</param>
internal sealed record FalloutWorldMapName(
    int Index,
    string? LookupName,
    IReadOnlyList<string> Areas,
    IReadOnlyList<string> ElevationNames)
{
    /// <summary>The area the catalog groups the map under, or null.</summary>
    public string? Area => Areas.Count > 0 ? Areas[0] : null;

    /// <summary>The automap name of an elevation, or null when <c>MAP.MSG</c> leaves it empty.</summary>
    /// <param name="elevation">The elevation number, 0 to 2.</param>
    /// <returns>The name, or null.</returns>
    public string? ElevationName(int elevation)
    {
        return elevation >= 0 && elevation < ElevationNames.Count && ElevationNames[elevation].Length > 0
            ? ElevationNames[elevation]
            : null;
    }
}

/// <summary>
///     The game's map table, read from the install through the layered mount: which index each map file has, the area the
///     catalog groups it under and the automap names of its elevations.
/// </summary>
/// <remarks>
///     <para>
///         <b>Fallout 1.</b> <c>TEXT\ENGLISH\GAME\MAP.MSG</c> is the table: messages 0 to 99 are the "Map Names for lookups"
///         (the map's file name, "This order must *NOT* change!"), message 100 + index the automap description, which names
///         the area (<c>Necropolis</c> for HALLDED, HOTEL, WATRSHD and VAULTNEC), and 200 + 3 index + elevation the
///         elevation's automap name (HALLDED: <c>Sewers</c>, <c>Hall</c>). The index is the game's: each of the 66 retail maps
///         the table names carries it in its header word at +52, and the six it does not name carry -1 there (measured over
///         the Steam install and the 1997 CD, <c>receipts/map_census_full.json</c>). Map 65 (HUBMIS1) has no message 165, so
///         it has no area.
///     </para>
///     <para>
///         <b>Fallout 2.</b> <c>DATA\MAPS.TXT</c> is the table ("Map datafile for worldmap.c"): section <c>[Map NNN]</c>
///         gives the index, <c>map_name</c> the file stem and <c>lookup_name</c> the map's name ("Arroyo Caves"). Its
///         <c>MAP.MSG</c> messages 100 and up are Fallout 1's leftovers ("error:Map Name" for most), so the area comes from
///         <c>DATA\CITY.TXT</c> instead: each <c>[Area NN]</c> names its <c>area_name</c> and lists entrances whose fourth
///         field is a map's <c>lookup_name</c>; on retail the 160 entrances name all 151 table maps. One map, desert2, is
///         named by four areas (abbey, Primitive Tribe and EPA, which use it as their only entrance, and a Random area): a
///         map named by several areas goes under the one with the most entrances, ties to the first in file order, so desert2
///         lands under Random beside desert1 and desert3; the other names stay on the entry's detail. Elevation names are
///         <c>MAP.MSG</c> 200 + 3 index + elevation, as in Fallout 1 ("indexed based on (map #) * (MAX_ELEV)", MAPS.TXT's
///         own note).
///     </para>
///     <para>
///         Text is read by the existing <see cref="FalloutMessageFile" />; the two Fallout 2 tables have no reader elsewhere
///         and are read here as their own comments describe them: <c>;</c> starts a comment, <c>[Section]</c> lines open a
///         section, <c>key=value</c> lines fill it. A missing or unreadable file leaves the maps it would name unindexed.
///     </para>
/// </remarks>
internal sealed class FalloutWorldMapTable
{
    /// <summary>The message file that names maps and elevations (both games).</summary>
    public const string MessagePath = "TEXT/ENGLISH/GAME/MAP.MSG";

    /// <summary>Fallout 2's map table.</summary>
    public const string MapsPath = "DATA/MAPS.TXT";

    /// <summary>Fallout 2's world-map areas.</summary>
    public const string CityPath = "DATA/CITY.TXT";

    /// <summary>The first automap-description message.</summary>
    public const int DescriptionBase = 100;

    /// <summary>The first elevation-name message.</summary>
    public const int ElevationNameBase = 200;

    /// <summary>The lookup-name messages run below the descriptions.</summary>
    private const int LookupLimit = DescriptionBase;

    private const int MaxElevations = FalloutMapFile.MaxElevations;

    private readonly Dictionary<int, string> _stems = [];
    private readonly Dictionary<string, FalloutWorldMapName> _names;

    private FalloutWorldMapTable(Dictionary<string, FalloutWorldMapName> names, string source)
    {
        _names = names;
        Source = source;
        foreach (var (stem, name) in names)
        {
            _stems.TryAdd(name.Index, stem);
        }
    }

    /// <summary>The table's file, for details: <c>MAP.MSG</c> or <c>MAPS.TXT</c>.</summary>
    public string Source { get; }

    /// <summary>How many maps the table names.</summary>
    public int Count => _names.Count;

    /// <summary>What the table says about a map, or null when it does not name it.</summary>
    /// <param name="stem">The map's file stem (any case).</param>
    /// <returns>The entry, or null.</returns>
    public FalloutWorldMapName? Find(string stem)
    {
        ArgumentNullException.ThrowIfNull(stem);
        return _names.GetValueOrDefault(stem);
    }

    /// <summary>The file stem the table gives a map index (an exit grid's destination), or null.</summary>
    /// <param name="index">The map index.</param>
    /// <returns>The stem as the table spells it, or null.</returns>
    public string? StemOf(int index)
    {
        return _stems.GetValueOrDefault(index);
    }

    /// <summary>Reads a game's table through the install's reader.</summary>
    /// <param name="game">Fallout 1 or Fallout 2.</param>
    /// <param name="read">Reads a data-root-relative path; null for a file that is not there.</param>
    /// <returns>The table.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The game is neither Fallout 1 nor Fallout 2.</exception>
    public static FalloutWorldMapTable Read(BethesdaGame game, Func<string, byte[]?> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        var messages = read(MessagePath) is { } bytes ? FalloutMessageFile.Parse(bytes, MessagePath) : null;
        return game switch
        {
            BethesdaGame.Fallout1 => FromMessages(messages),
            BethesdaGame.Fallout2 => FromMapsText(read(MapsPath), read(CityPath), messages),
            _ => throw new ArgumentOutOfRangeException(nameof(game), game, "Only Fallout 1 and Fallout 2 have this table.")
        };
    }

    /// <summary>Fallout 1: MAP.MSG alone (see the type remarks).</summary>
    /// <param name="messages">The parsed <c>MAP.MSG</c>, or null.</param>
    /// <returns>The table.</returns>
    public static FalloutWorldMapTable FromMessages(FalloutMessageFile? messages)
    {
        var names = new Dictionary<string, FalloutWorldMapName>(StringComparer.OrdinalIgnoreCase);
        if (messages is null)
        {
            return new FalloutWorldMapTable(names, "MAP.MSG");
        }

        for (var index = 0; index < LookupLimit; index++)
        {
            if (messages.Find(index) is not { } file ||
                !file.EndsWith(".MAP", StringComparison.OrdinalIgnoreCase) || file.Length <= 4)
            {
                continue;
            }

            var stem = file[..^4];
            var area = messages.Find(DescriptionBase + index);
            var areas = new List<string>(1);
            if (!string.IsNullOrWhiteSpace(area))
            {
                areas.Add(area.Trim());
            }

            names.TryAdd(stem, new FalloutWorldMapName(index, null, areas, ElevationNames(messages, index)));
        }

        return new FalloutWorldMapTable(names, "MAP.MSG");
    }

    /// <summary>Fallout 2: MAPS.TXT, CITY.TXT and MAP.MSG's elevation names (see the type remarks).</summary>
    /// <param name="maps">The bytes of <c>DATA\MAPS.TXT</c>, or null.</param>
    /// <param name="city">The bytes of <c>DATA\CITY.TXT</c>, or null.</param>
    /// <param name="messages">The parsed <c>MAP.MSG</c>, or null.</param>
    /// <returns>The table.</returns>
    public static FalloutWorldMapTable FromMapsText(byte[]? maps, byte[]? city, FalloutMessageFile? messages)
    {
        var names = new Dictionary<string, FalloutWorldMapName>(StringComparer.OrdinalIgnoreCase);
        if (maps is null)
        {
            return new FalloutWorldMapTable(names, "MAPS.TXT");
        }

        var areasByLookup = city is null
            ? new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
            : AreasByLookupName(Sections(city, "Area"));
        foreach (var (index, fields) in Sections(maps, "Map"))
        {
            if (!fields.TryGetValue("map_name", out var stem) || stem.Length == 0)
            {
                continue;
            }

            var lookup = fields.GetValueOrDefault("lookup_name");
            IReadOnlyList<string> areas = Array.Empty<string>();
            if (lookup is not null && areasByLookup.TryGetValue(lookup, out var named))
            {
                areas = named;
            }

            var elevations = messages is null ? Array.Empty<string>() : ElevationNames(messages, index);
            names.TryAdd(stem, new FalloutWorldMapName(index, lookup, areas, elevations));
        }

        return new FalloutWorldMapTable(names, "MAPS.TXT");
    }

    /// <summary>The three elevation names of a map index (empty strings where MAP.MSG has none).</summary>
    private static string[] ElevationNames(FalloutMessageFile messages, int index)
    {
        var names = new string[MaxElevations];
        for (var elevation = 0; elevation < MaxElevations; elevation++)
        {
            names[elevation] = messages.Find(ElevationNameBase + MaxElevations * index + elevation)?.Trim() ??
                               string.Empty;
        }

        return names;
    }

    /// <summary>
    ///     Every area naming each lookup name, the chosen one first: the area with the most entrances, ties to the first
    ///     in file order, then the rest by that same rule. Area names repeat in retail (five "Random", two "Arroyo"); each
    ///     section counts on its own and a name is listed once.
    /// </summary>
    private static Dictionary<string, IReadOnlyList<string>> AreasByLookupName(
        List<(int Index, Dictionary<string, string> Fields)> areas)
    {
        var naming = new Dictionary<string, List<(string Area, int Entrances, int Order)>>(
            StringComparer.OrdinalIgnoreCase);
        for (var order = 0; order < areas.Count; order++)
        {
            var fields = areas[order].Fields;
            if (!fields.TryGetValue("area_name", out var area) || area.Length == 0)
            {
                continue;
            }

            var entrances = fields.Where(static field => IsEntranceKey(field.Key))
                .Select(static field => EntranceMap(field.Value)).Where(static map => map.Length > 0).ToList();
            foreach (var map in entrances.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!naming.TryGetValue(map, out var list))
                {
                    list = [];
                    naming.Add(map, list);
                }

                list.Add((area, entrances.Count, order));
            }
        }

        var result = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (map, list) in naming)
        {
            result.Add(map, list.OrderByDescending(static item => item.Entrances).ThenBy(static item => item.Order)
                .Select(static item => item.Area).Distinct(StringComparer.Ordinal).ToList());
        }

        return result;
    }

    /// <summary>Whether a key is <c>entrance_N</c>.</summary>
    private static bool IsEntranceKey(string key)
    {
        const string prefix = "entrance_";
        return key.Length > prefix.Length && key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
               key[prefix.Length..].All(char.IsAsciiDigit);
    }

    /// <summary>The map an entrance names: its fourth comma-separated field ("On,350,275,Arroyo Bridge,-1,-1,3").</summary>
    private static string EntranceMap(string value)
    {
        var fields = value.Split(',');
        return fields.Length > 3 ? fields[3].Trim() : string.Empty;
    }

    /// <summary>
    ///     The <c>[Kind NN]</c> sections of a table, in file order, with their keys (lower-cased) and values; a comment
    ///     starts at <c>;</c>.
    /// </summary>
    private static List<(int Index, Dictionary<string, string> Fields)> Sections(byte[] bytes, string kind)
    {
        var sections = new List<(int Index, Dictionary<string, string> Fields)>();
        Dictionary<string, string>? current = null;
        foreach (var rawLine in Encoding.Latin1.GetString(bytes).Split('\n'))
        {
            var comment = rawLine.IndexOf(';', StringComparison.Ordinal);
            var line = (comment >= 0 ? rawLine[..comment] : rawLine).Trim();
            if (line.Length == 0)
            {
                continue;
            }

            if (line[0] == '[')
            {
                current = null;
                if (TryReadSection(line, kind, out var index))
                {
                    current = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    sections.Add((index, current));
                }

                continue;
            }

            var equals = line.IndexOf('=', StringComparison.Ordinal);
            if (current is not null && equals > 0)
            {
                current[line[..equals].Trim()] = line[(equals + 1)..].Trim();
            }
        }

        return sections;
    }

    /// <summary>Reads <c>[Kind NN]</c>.</summary>
    private static bool TryReadSection(string line, string kind, out int index)
    {
        index = -1;
        if (line.Length < kind.Length + 3 || line[^1] != ']' ||
            !line.AsSpan(1).StartsWith(kind, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var number = line[(1 + kind.Length)..^1].Trim();
        return int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out index);
    }
}
