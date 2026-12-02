using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.Fallout;

namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>
///     Who carries each script (DESIGN-F12 section 4, "The speaker"): the PROTOTYPES whose script word names it (low
///     24 bits, a 0-based <c>SCRIPTS.LST</c> line: <see cref="FalloutProFile.ScriptLine" />), then the objects PLACED
///     on a map through the map's script record (<see cref="FalloutMapScriptRecord" />: the record an object's +64 word
///     names; without one, the object's +68 word; where the two differ the record wins and is counted in
///     <see cref="Mismatches" />). The index is NOT built when an install loads: it is built on first use by one walk
///     of the prototypes and the maps (R6: 72 and 155 maps, 16.9 and 36.6 MB). A script's speaker is the script itself;
///     its label comes from a named critter if available. Ties follow carrier order, prototypes before placements.
/// </summary>
internal sealed class FalloutCarrierIndex
{
    private readonly Dictionary<int, List<FalloutCarrier>> _carriers;
    private readonly Dictionary<int, List<string>> _maps;

    private FalloutCarrierIndex(
        Dictionary<int, List<FalloutCarrier>> carriers, Dictionary<int, List<string>> maps,
        IReadOnlyList<FalloutMapScriptRecord> records, int mapCount, int unreadMaps, int mismatches)
    {
        _carriers = carriers;
        _maps = maps;
        Records = records;
        MapCount = mapCount;
        UnreadMaps = unreadMaps;
        Mismatches = mismatches;
    }

    /// <summary>Every script record of every map (padding left out), in map and file order.</summary>
    public IReadOnlyList<FalloutMapScriptRecord> Records { get; }

    /// <summary>How many maps were walked.</summary>
    public int MapCount { get; }

    /// <summary>How many maps could not be read (their records and objects are missing from the index).</summary>
    public int UnreadMaps { get; }

    /// <summary>Placed objects whose +68 word and script record name different lines (the record is taken).</summary>
    public int Mismatches { get; }

    /// <summary>Builds the index of an install: every prototype and every map, read once.</summary>
    /// <param name="game">Fallout1 or Fallout2.</param>
    /// <param name="root">The install root.</param>
    /// <param name="cancellationToken">Cancels the walk.</param>
    /// <returns>The index.</returns>
    public static FalloutCarrierIndex Build(
        BethesdaGame game, string root, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        using var world = FalloutWorldInstall.Open(game, root);
        var carriers = new Dictionary<int, List<FalloutCarrier>>();
        var names = new Dictionary<uint, string?>();
        var subtypes = new Dictionary<uint, int>();
        foreach (var type in Enum.GetValues<FalloutProType>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReadPrototypes(world, type, carriers, names, subtypes);
        }

        var maps = new Dictionary<int, List<string>>();
        var records = new List<FalloutMapScriptRecord>();
        var placed = new Dictionary<int, List<FalloutCarrier>>();
        int mapCount = 0, unread = 0, mismatches = 0;
        foreach (var file in world.ListMaps(cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            mapCount++;
            if (world.Read(file.Path) is not { } bytes || !TryParse(bytes, file.Stem, subtypes, out var map))
            {
                unread++;
                continue;
            }

            var own = map.Scripts.Select(script => FalloutMapScriptRecord.Of(file.Stem, script))
                .OfType<FalloutMapScriptRecord>().ToList();
            records.AddRange(own);
            foreach (var record in own)
            {
                AddOnce(maps, record.Line, file.Stem);
            }

            var bySid = own.GroupBy(record => record.ScriptId).ToDictionary(group => group.Key, group => group.First());
            foreach (var placedObject in map.Objects.Where(o => o.ScriptId != -1))
            {
                var stored = placedObject.ScriptIndex >= 0 ? placedObject.ScriptIndex : (int?)null;
                var hasRecord = bySid.TryGetValue(unchecked((uint)placedObject.ScriptId), out var named);
                var line = hasRecord ? named!.Line : stored;
                if (line is not { } known || known < 0)
                {
                    continue;
                }

                mismatches += hasRecord && stored is { } word && word != known ? 1 : 0;
                AddPlaced(placed, known, file.Stem, placedObject.ProtoId,
                    names.GetValueOrDefault(placedObject.ProtoId));
            }
        }

        foreach (var (line, list) in placed)
        {
            if (!carriers.TryGetValue(line, out var all))
            {
                all = [];
                carriers[line] = all;
            }

            all.AddRange(list);
        }

        return new FalloutCarrierIndex(carriers, maps, records, mapCount, unread, mismatches);
    }

    /// <summary>The carriers of a script, given its 0-based <c>SCRIPTS.LST</c> lines: prototypes first.</summary>
    /// <param name="lines">The script's lines.</param>
    /// <returns>The carriers, in order.</returns>
    public IReadOnlyList<FalloutCarrier> CarriersOf(IReadOnlyList<int> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var found = lines.Where(_carriers.ContainsKey).SelectMany(line => _carriers[line]).ToList();
        return [.. found.Where(c => c.Kind == FalloutCarrierKind.Prototype),
            .. found.Where(c => c.Kind == FalloutCarrierKind.Placed)];
    }

    /// <summary>The maps whose script section holds a record of the script, in map order.</summary>
    /// <param name="lines">The script's lines.</param>
    /// <returns>The maps' stems.</returns>
    public IReadOnlyList<string> MapsOf(IReadOnlyList<int> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return
        [
            .. lines.Where(_maps.ContainsKey).SelectMany(line => _maps[line])
                .Distinct(StringComparer.OrdinalIgnoreCase)
        ];
    }

    /// <summary>The speaker's name from its prototype family messages, or null without a named carrier.</summary>
    /// <param name="lines">The script's lines.</param>
    /// <returns>The label, or null.</returns>
    public string? LabelOf(IReadOnlyList<int> lines)
    {
        return SpeakerName(CarriersOf(lines));
    }

    /// <summary>Prefer a named critter, retaining the order of carriers within each family.</summary>
    internal static string? SpeakerName(IReadOnlyList<FalloutCarrier> carriers)
    {
        ArgumentNullException.ThrowIfNull(carriers);
        string? fallback = null;
        foreach (var carrier in carriers)
        {
            if (string.IsNullOrWhiteSpace(carrier.Name))
            {
                continue;
            }

            if ((carrier.ProtoId >> 24) == (uint)FalloutProType.Critter)
            {
                return carrier.Name;
            }

            fallback ??= carrier.Name;
        }

        return fallback;
    }

    private static void ReadPrototypes(
        FalloutWorldInstall world, FalloutProType type, Dictionary<int, List<FalloutCarrier>> carriers,
        Dictionary<uint, string?> names, Dictionary<uint, int> subtypes)
    {
        var listPath = FalloutProList.PathFor(type);
        if (world.Read(listPath) is not { } listBytes)
        {
            return;
        }

        var list = FalloutProList.Parse(listBytes, listPath);
        var messages = MessagesOf(world, type);
        var directory = FalloutProList.DirectoryFor(type);
        for (var index = 1; index <= list.Count; index++)
        {
            var fileName = list.Names[index - 1];
            if (world.Read("PROTO/" + directory + "/" + fileName) is not { } bytes
                || !FalloutProFile.TryParse(bytes, fileName, out var prototype, out _))
            {
                continue;
            }

            var name = messages?.Find((int)prototype.TextId);
            names[prototype.ProtoId] = name;
            if (type is FalloutProType.Item or FalloutProType.Scenery && prototype.Subtype is { } subtype)
            {
                subtypes[prototype.ProtoId] = subtype;
            }

            if (prototype.ScriptLine is { } line)
            {
                if (!carriers.TryGetValue(line, out var all))
                {
                    all = [];
                    carriers[line] = all;
                }

                all.Add(new FalloutCarrier(FalloutCarrierKind.Prototype, name, prototype.ProtoId, null, 1));
            }
        }
    }

    private static FalloutMessageFile? MessagesOf(FalloutWorldInstall world, FalloutProType type)
    {
        var name = type switch
        {
            FalloutProType.Item => "PRO_ITEM",
            FalloutProType.Critter => "PRO_CRIT",
            FalloutProType.Scenery => "PRO_SCEN",
            FalloutProType.Wall => "PRO_WALL",
            FalloutProType.Tile => "PRO_TILE",
            _ => "PRO_MISC"
        };
        var path = "TEXT/ENGLISH/GAME/" + name + ".MSG";
        return world.Read(path) is { } bytes ? FalloutMessageFile.Parse(bytes, path) : null;
    }

    private static bool TryParse(byte[] bytes, string stem, Dictionary<uint, int> subtypes, out FalloutMapFile map)
    {
        // The objects need each item's and scenery's subtype; a map whose objects do not walk keeps its records.
        return FalloutMapFile.TryParse(bytes, stem, out map, out _,
                   id => subtypes.TryGetValue(id, out var subtype) ? subtype : null)
               || FalloutMapFile.TryParse(bytes, stem, out map, out _);
    }

    private static void AddOnce(Dictionary<int, List<string>> maps, int line, string map)
    {
        if (!maps.TryGetValue(line, out var list))
        {
            list = [];
            maps[line] = list;
        }

        if (!list.Contains(map, StringComparer.OrdinalIgnoreCase))
        {
            list.Add(map);
        }
    }

    private static void AddPlaced(
        Dictionary<int, List<FalloutCarrier>> placed, int line, string map, uint protoId, string? name)
    {
        if (!placed.TryGetValue(line, out var list))
        {
            list = [];
            placed[line] = list;
        }

        var at = list.FindIndex(c => c.ProtoId == protoId && c.Map == map);
        if (at < 0)
        {
            list.Add(new FalloutCarrier(FalloutCarrierKind.Placed, name, protoId, map, 1));
        }
        else
        {
            list[at] = list[at] with { Count = list[at].Count + 1 };
        }
    }
}
