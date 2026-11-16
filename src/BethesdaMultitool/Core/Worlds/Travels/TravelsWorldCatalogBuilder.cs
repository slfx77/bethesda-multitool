using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Travels;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>A built Stormhold or Dawnstar world catalog with what its entries open.</summary>
/// <param name="Catalog">The catalog.</param>
/// <param name="Data">The install's map tables.</param>
/// <param name="Layout">The layout, or null when the tables do not read.</param>
/// <param name="Labels">Every map's display label, by id (empty when the tables do not read).</param>
internal sealed record TravelsWorldCatalogResult(
    WorldCatalog Catalog,
    TravelsWorldData Data,
    TravelsDungeonLayout? Layout,
    IReadOnlyDictionary<int, string> Labels);

/// <summary>
///     Builds the Stormhold or Dawnstar world catalog: the layout of every map (<c>travels/dungeons</c>, 2D) and,
///     nested under it, one entry per <c>geomin.dat</c> map in id order, each 2D and, when the install's view
///     pictures read, 3D.
/// </summary>
/// <remarks>
///     <para>
///         <b>What a map is here.</b> The game's world is 37 maps the player walks between by stepping off an edge: map
///         1, the hub (Stormhold's camp, Dawnstar's town), and 36 dungeons in four arms of nine (ids 2 to 10, 11 to 19,
///         20 to 28 and 29 to 37 on retail, each starting at one of the hub's sides). Every entry opens the one layout
///         document (<see cref="TravelsWorldMapBuilder" />); a map's entry frames its own map, with a few cells of its
///         neighbors.
///     </para>
///     <para>
///         <b>Labels.</b> Stormhold's are the game's own, the two display lines of <c>dungnamesin.dat</c> joined with a
///         space as the <c>SGEO</c> records join them ("Dungeon Camp", "North Slope", "Varus' Victory"). Dawnstar's are
///         the game's own too, the one string per map of the list its <c>i.class</c> stores, shown as stored ("Dawnstar",
///         "North Creek", "North Creek 2"), as its <c>DGEO</c> records name them. A map with no name is "Dungeon N", the
///         hub "Dungeon 1 (hub)": an empty pair or entry, or a Dawnstar install whose classes hold no single list of 37
///         names (the layout's detail says why).
///     </para>
///     <para>
///         <b>Entries.</b> The layout: kind Other, its detail counting the maps, links, passages and slots, saying
///         where the names come from and, when it places, that its floor plans and people are generated, and its
///         monsters and chests when the object tables read (<see cref="ObjectsDetail" />, else
///         <see cref="FloorPlansDetail" />; the detail says only that the tables read: a dungeon whose objects the
///         object step still refuses says why in its inspection); <c>ContentCount</c>
///         the maps; <c>DefaultFrame</c> every footprint. A map: kind Level, nested under the layout; its detail gives
///         its id, size, slot, doorways, steps from the hub through passages and its dungeon record's FormID (the
///         record Explore's records list shows); <c>GridCell</c> its slot; <c>DefaultFrame</c> its footprint with
///         <see cref="TravelsWorldFrame.MapFramePadding" /> cells around it. A map offers its 3D scene only when the
///         install's view pictures read; otherwise its detail says why (<c>no 3D: ...</c>, before the record), as
///         Shadowkey's and Redguard's entries do.
///     </para>
///     <para>
///         <b>Refusals.</b> When the tables do not read (no <c>geomin.dat</c>, or a table that does not parse) the
///         layout is listed alone with the reason. When the layout does not place on one plane, the layout and every
///         map are listed with no view: the layout names the problems, each map points at it.
///     </para>
/// </remarks>
internal static class TravelsWorldCatalogBuilder
{
    /// <summary>The label of the one root group.</summary>
    public const string GroupLabel = "Maps";

    /// <summary>The layout entry's label.</summary>
    public const string LayoutLabel = "All maps (geomin.dat)";

    /// <summary>How many placement problems the layout's reason quotes before counting the rest.</summary>
    public const int QuotedProblems = 3;

    /// <summary>What a placed layout's detail says when the three object tables read.</summary>
    public const string ObjectsDetail = "floor plans, monsters, chests and people generated from the game's rules";

    /// <summary>What a placed layout's detail says when an object table is missing or does not read.</summary>
    public const string FloorPlansDetail =
        "floor plans and people generated from the game's rules (no monsters or chests: an object table is missing " +
        "or does not read)";

    /// <summary>Builds the catalog.</summary>
    /// <param name="data">The install's map tables.</param>
    /// <param name="generation">The source generation every entry carries.</param>
    /// <param name="sceneRefusal">
    ///     Why the install's view pictures do not read, or null when they do (every placed map then offers a 3D view);
    ///     not used when the tables do not read.
    /// </param>
    /// <returns>The catalog and what it opens.</returns>
    public static TravelsWorldCatalogResult Build(TravelsWorldData data, long generation, string? sceneRefusal)
    {
        ArgumentNullException.ThrowIfNull(data);
        var groups = new List<WorldCatalogGroup> { new(TravelsWorldIds.Group, GroupLabel) };
        if (data.Graph is not { } graph)
        {
            var refused = new WorldEntry(TravelsWorldIds.Layout, LayoutLabel, WorldEntryKind.Other,
                TravelsWorldIds.Group, WorldCapabilities.None, generation)
            {
                Detail = TravelsRecordSynthesizer.DungeonFile,
                UnavailableReason = data.Refusal ?? "the map tables do not read"
            };
            return new TravelsWorldCatalogResult(new WorldCatalog(generation, groups, [refused]), data, null,
                new Dictionary<int, string>());
        }

        var layout = TravelsDungeonLayout.Build(graph);
        var labels = graph.Dungeons.ToDictionary(static row => row.Id, row => Label(data, row.Id));
        var entries = new List<WorldEntry>(graph.Dungeons.Length + 1) { LayoutEntry(data, layout, generation) };
        entries.AddRange(graph.Dungeons.Select(row =>
            MapEntry(data, layout, labels[row.Id], row.Id, generation, sceneRefusal)));
        return new TravelsWorldCatalogResult(new WorldCatalog(generation, groups, entries), data, layout, labels);
    }

    /// <summary>
    ///     A map's display label: its name (the <c>dungnamesin.dat</c> lines joined with a space, or Dawnstar's one
    ///     string) when the install names it, else <c>Dungeon N</c> (the hub <c>Dungeon 1 (hub)</c>).
    /// </summary>
    /// <param name="data">The install's map tables.</param>
    /// <param name="mapId">The 1-based map id.</param>
    /// <returns>The label.</returns>
    public static string Label(TravelsWorldData data, int mapId)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (Name(data, mapId) is { } name)
        {
            return name;
        }

        var number = mapId.ToString(CultureInfo.InvariantCulture);
        return mapId == TravelsDungeonLayout.HubId ? "Dungeon " + number + " (hub)" : "Dungeon " + number;
    }

    /// <summary>
    ///     A map's name, its non-empty lines joined with a space, or null when there is none.
    /// </summary>
    /// <param name="data">The install's map tables.</param>
    /// <param name="mapId">The 1-based map id.</param>
    /// <returns>The name, or null.</returns>
    public static string? Name(TravelsWorldData data, int mapId)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Names?.Names.FirstOrDefault(candidate => candidate.Id == mapId) is not { } lines)
        {
            return null;
        }

        var joined = string.Join(" ",
            new[] { lines.FirstLine, lines.SecondLine }.Where(static line => line.Length > 0));
        return joined.Length > 0 ? joined : null;
    }

    /// <summary>The layout's entry (see the type remarks).</summary>
    private static WorldEntry LayoutEntry(TravelsWorldData data, TravelsDungeonLayout layout, long generation)
    {
        var detail = LayoutDetail(data, layout);
        if (!layout.IsPlaced)
        {
            return new WorldEntry(TravelsWorldIds.Layout, LayoutLabel, WorldEntryKind.Other, TravelsWorldIds.Group,
                WorldCapabilities.None, generation)
            {
                Detail = detail,
                UnavailableReason = PlacementReason(layout)
            };
        }

        return new WorldEntry(TravelsWorldIds.Layout, LayoutLabel, WorldEntryKind.Other, TravelsWorldIds.Group,
            WorldCapabilities.Map2D, generation)
        {
            Detail = detail,
            ContentCount = layout.Maps.Count,
            Coordinates = TravelsWorldFrame.Coordinates,
            DefaultFrame = TravelsWorldFrame.Bounds(layout)
        };
    }

    /// <summary>A map's entry (see the type remarks).</summary>
    private static WorldEntry MapEntry(TravelsWorldData data, TravelsDungeonLayout layout, string label, int mapId,
        long generation, string? sceneRefusal)
    {
        var id = TravelsWorldIds.Map(mapId);
        if (!layout.IsPlaced || layout.Map(mapId) is not { } map)
        {
            return new WorldEntry(id, label, WorldEntryKind.Level, TravelsWorldIds.Group, WorldCapabilities.None,
                generation)
            {
                ParentId = TravelsWorldIds.Layout,
                Detail = RecordDetail(data, mapId),
                UnavailableReason = "the layout does not place on one plane (" + LayoutLabel + " says why)"
            };
        }

        var capabilities = sceneRefusal is null
            ? WorldCapabilities.Map2D | WorldCapabilities.Scene3D
            : WorldCapabilities.Map2D;
        return new WorldEntry(id, label, WorldEntryKind.Level, TravelsWorldIds.Group, capabilities, generation)
        {
            ParentId = TravelsWorldIds.Layout,
            Detail = MapDetail(data, layout, map, sceneRefusal),
            GridCell = new MapGridCell(map.SlotX, map.SlotY),
            Coordinates = TravelsWorldFrame.Coordinates,
            DefaultFrame = TravelsWorldFrame.Frame(map)
        };
    }

    /// <summary>
    ///     The layout's detail: <c>geomin.dat: 37 maps (the hub and 36 dungeons), 40 links (36 passages), 11 x 11
    ///     slots, names from dungnamesin.dat, floor plans, monsters, chests and people generated from the game's
    ///     rules</c> on retail Stormhold, the same with <c>names from i.class (compiled into the MIDlet)</c> on
    ///     retail Dawnstar. A layout that does not place opens no map and says nothing of floor plans.
    /// </summary>
    private static string LayoutDetail(TravelsWorldData data, TravelsDungeonLayout layout)
    {
        var culture = CultureInfo.InvariantCulture;
        var maps = layout.Graph.Dungeons.Length;
        var passages = layout.Links.Count(static link => link.Kind == TravelsLinkKind.Passage);
        var parts = new List<string>(5)
        {
            string.Create(culture,
                $"{TravelsRecordSynthesizer.DungeonFile}: {maps} maps (the hub and {maps - 1} dungeons)"),
            string.Create(culture, $"{layout.Links.Count} links ({passages} passages)")
        };
        if (layout.IsPlaced)
        {
            var columns = layout.Maps.Max(static map => map.SlotX) - layout.Maps.Min(static map => map.SlotX) + 1;
            var rows = layout.Maps.Max(static map => map.SlotY) - layout.Maps.Min(static map => map.SlotY) + 1;
            parts.Add(string.Create(culture, $"{columns} x {rows} slots"));
        }

        parts.Add(NamesPart(data));
        if (layout.IsPlaced)
        {
            parts.Add(data.ObjectTables is { IsRead: true } ? ObjectsDetail : FloorPlansDetail);
        }

        return string.Join(", ", parts);
    }

    /// <summary>Where the layout's names come from, or why there are none.</summary>
    private static string NamesPart(TravelsWorldData data)
    {
        if (data.Names is { ClassPath: { } classPath })
        {
            return "names from " + classPath + " (compiled into the MIDlet)";
        }

        if (data.Names is not null)
        {
            return "names from " + TravelsRecordSynthesizer.DungeonNameFile;
        }

        return data.NamesRefusal is { } refusal
            ? "no map names read (" + refusal + ")"
            : "no names in the data (the game's names are compiled into the MIDlet)";
    }

    /// <summary>
    ///     A placed map's detail: <c>map 2, 35 x 35 cells, slot (0, -1), onward east to 3, return south to 1, 1 step
    ///     from the hub, SGEO 0x40080001</c>.
    /// </summary>
    private static string MapDetail(TravelsWorldData data, TravelsDungeonLayout layout, TravelsPlacedMap map,
        string? sceneRefusal)
    {
        var culture = CultureInfo.InvariantCulture;
        var parts = new List<string>(8)
        {
            string.Create(culture, $"map {map.Id}"),
            map.IsHub
                ? string.Create(culture, $"the hub, {map.Size} x {map.Size} cells")
                : string.Create(culture, $"{map.Size} x {map.Size} cells"),
            string.Create(culture, $"slot ({map.SlotX}, {map.SlotY})")
        };
        var doorways = layout.Doorways.Where(doorway => doorway.MapId == map.Id).ToList();
        if (map.IsHub)
        {
            parts.Add("openings " + string.Join(", ", doorways.Select(static doorway =>
                TravelsDungeonLayout.Name(doorway.Edge) + Beyond(doorway))));
        }
        else
        {
            parts.Add(Doorway(doorways, TravelsDoorwayKind.Onward, "onward"));
            parts.Add(Doorway(doorways, TravelsDoorwayKind.Return, "return"));
            parts.Add(layout.StepsFromHub(map.Id) switch
            {
                null => "no chain of passages from the hub",
                1 => "1 step from the hub",
                { } steps => string.Create(culture, $"{steps} steps from the hub")
            });
        }

        if (sceneRefusal is not null)
        {
            parts.Add("no 3D: " + sceneRefusal.TrimEnd('.'));
        }

        parts.Add(RecordDetail(data, map.Id));
        return string.Join(", ", parts);
    }

    /// <summary>One doorway kind of a dungeon, or that it has none.</summary>
    private static string Doorway(List<TravelsDoorway> doorways, TravelsDoorwayKind kind, string name)
    {
        return doorways.FirstOrDefault(candidate => candidate.Kind == kind) is { } doorway
            ? name + " " + TravelsDungeonLayout.Name(doorway.Edge) + Beyond(doorway)
            : "no " + name + " doorway";
    }

    /// <summary>Where a doorway leads: <c> to 3</c>, or <c> to no map</c> when its edge has no link.</summary>
    private static string Beyond(TravelsDoorway doorway)
    {
        return doorway.NeighborId is { } neighbor
            ? " to " + neighbor.ToString(CultureInfo.InvariantCulture)
            : " to no map";
    }

    /// <summary>The map's dungeon record: <c>SGEO 0x40080001</c>.</summary>
    private static string RecordDetail(TravelsWorldData data, int mapId)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"{data.Game.DungeonRecordType} 0x{data.Game.DungeonFormId(mapId):X8}");
    }

    /// <summary>Why the layout does not place: its first problems and how many more there are.</summary>
    private static string PlacementReason(TravelsDungeonLayout layout)
    {
        var quoted = string.Join("; ", layout.Problems.Take(QuotedProblems));
        var more = layout.Problems.Count - QuotedProblems;
        return TravelsRecordSynthesizer.DungeonFile + " does not place on one plane: " + quoted +
               (more > 0 ? string.Create(CultureInfo.InvariantCulture, $"; and {more} more") : string.Empty);
    }
}
