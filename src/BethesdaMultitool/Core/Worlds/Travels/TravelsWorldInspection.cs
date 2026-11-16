using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     What the world viewer's Inspection panel shows for a Stormhold or Dawnstar layout marker and for a map's 3D
///     model, and the map and scene presentations that carry them.
/// </summary>
/// <remarks>
///     <para>
///         A <b>map</b> marker gives the category, the map's id and its <c>geomin.dat</c> row, its name and where it
///         comes from, its size, its slot and cells on the layout, each edge's link with how it is crossed, its onward
///         and return doorways (codes, edges, where they lead), the passages from the hub, how its interior was
///         generated (the seed, the attempts and draws, the special cell, the grid's digest) and what is not
///         generated, or why the generator refused it, its dungeon record (<c>SGEO</c> or <c>DGEO</c>, the record
///         Explore's records list shows) and the element identity.
///     </para>
///     <para>
///         A <b>doorway</b> marker gives the category, its map, its edge, the code that opens it, where it leads and
///         whether the map beyond opens the shared edge too, the cells its passage covers in its map's own grid, and
///         the element identity. Property names are English, as the World tab's are.
///     </para>
///     <para>
///         A map's <b>3D model</b> gives the category, the map's id, its size and units, the wall and eye heights and
///         where they come from, the start cell with its rule, the recipe of the floor and ceiling colors, and the
///         element identity.
///     </para>
/// </remarks>
internal static class TravelsWorldInspection
{
    /// <summary>The Inspection category of a map's 3D model.</summary>
    public const string SceneCategory = "Map: a 3D model built from the game's cells and pictures";

    /// <summary>
    ///     The map presentation of an entry: the layout document, the materialized marker bridge the host would build
    ///     itself, and the marker descriptions over that bridge.
    /// </summary>
    /// <param name="entry">The entry, which offers a map.</param>
    /// <param name="map">The layout map (<see cref="TravelsWorldMapBuilder" />).</param>
    /// <returns>The presentation.</returns>
    public static WorldMapPresentation MapPresentation(WorldEntry entry, TravelsWorldMapResult map)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(map);
        var document = map.Document;
        var elements = new MaterializedMarkerTargets(document.Domain, document.Layers);
        var markers = new Dictionary<ulong, MapMarker>();
        foreach (var marker in document.Layers.SelectMany(static layer => layer.Markers))
        {
            markers[marker.Id] = marker;
        }

        return new WorldMapPresentation(entry, document)
        {
            Elements = elements,
            Describe = target => DescribeTarget(map, elements, markers, target)
        };
    }

    /// <summary>The scene presentation of a map entry, describing its one model instance.</summary>
    /// <param name="entry">The entry, which offers a scene.</param>
    /// <param name="scene">The entry's scene (<see cref="TravelsWorldSceneBuilder" />).</param>
    /// <returns>The presentation.</returns>
    public static WorldScenePresentation ScenePresentation(WorldEntry entry, TravelsWorldSceneResult scene)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(scene);
        return new WorldScenePresentation(entry, scene.Document)
        {
            DescribeElement = element => DescribeSceneElement(entry, scene, element)
        };
    }

    /// <summary>The model instance's details, or null for an identity the scene does not place.</summary>
    /// <param name="entry">The entry the scene belongs to.</param>
    /// <param name="scene">The scene.</param>
    /// <param name="elementId">The element identity.</param>
    /// <returns>The details, or null.</returns>
    public static MapInspectionDetails? DescribeSceneElement(WorldEntry entry, TravelsWorldSceneResult scene,
        ulong elementId)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(scene);
        if (elementId != TravelsWorldLegend.MapElement(scene.MapId))
        {
            return null;
        }

        var culture = CultureInfo.InvariantCulture;
        var art = scene.Art;
        var wall = art.Wall;
        var start = scene.Start;
        return new MapInspectionDetails(entry.Label,
        [
            Property("Category", SceneCategory),
            Property("Map id", scene.MapId.ToString(culture)),
            Property("Size", string.Create(culture,
                $"{scene.Size} x {scene.Size} cells, {TravelsSceneUnits.CellUnits} units a cell (derived), " +
                $"about 2 m a cell (assumed)")),
            Property("Wall height", string.Create(culture,
                $"{art.WallHeight:0.###} units: rows {wall.Y} to {wall.LastRow} of {wall.Picture} columns " +
                $"{wall.X} to {wall.LastColumn} (derived)")),
            Property("Eye height", string.Create(culture,
                $"{art.EyeHeight:0.###} units (derived from the faces two and three cells ahead)")),
            Property("Start", string.Create(culture,
                $"cell ({start.X}, {start.Y}) facing {TravelsWorldSceneBuilder.FacingName(start.Facing)}: " +
                $"{start.Rule}")),
            Property("Floor and ceiling", string.Create(culture, $"derived colors ({TravelsSceneArt.ColorRecipe})")),
            Property("Element ID", "0x" + elementId.ToString("X16", culture))
        ]);
    }

    /// <summary>A marker's inspection details (see the type remarks).</summary>
    /// <param name="map">The layout map holding the marker.</param>
    /// <param name="marker">The marker.</param>
    /// <returns>The details.</returns>
    public static MapInspectionDetails DescribeMarker(TravelsWorldMapResult map, MapMarker marker)
    {
        ArgumentNullException.ThrowIfNull(map);
        var categories = map.Document.Legend.Categories;
        var category = marker.CategoryIndex >= 0 && marker.CategoryIndex < categories.Count
            ? categories[marker.CategoryIndex].Label
            : null;
        var properties = new List<KeyValuePair<string, string>>(16);
        if (category is not null)
        {
            properties.Add(Property("Category", category));
        }

        var id = marker.Id;
        if (TravelsWorldLegend.TryDecode(id, out var family, out _))
        {
            if (family == TravelsWorldLegend.MapFamily &&
                map.Layout.Maps.FirstOrDefault(candidate => TravelsWorldLegend.MapElement(candidate.Id) == id) is
                    { } placed)
            {
                AddMap(properties, map, placed);
            }
            else if (family == TravelsWorldLegend.DoorwayFamily &&
                     map.Layout.Doorways.FirstOrDefault(candidate =>
                         TravelsWorldLegend.DoorwayElement(candidate) == id) is { } doorway)
            {
                AddDoorway(properties, map, doorway);
            }
        }

        properties.Add(Property("Element ID", "0x" + marker.Id.ToString("X16", CultureInfo.InvariantCulture)));
        var title = marker.Label.Length > 0 ? marker.Label : category ?? "Marker";
        return new MapInspectionDetails(title, properties);
    }

    /// <summary>How a link's shared edge is crossed, in words.</summary>
    /// <param name="kind">The link kind.</param>
    /// <returns>The phrase.</returns>
    public static string Crossing(TravelsLinkKind kind)
    {
        return kind switch
        {
            TravelsLinkKind.Passage => "a passage (both maps open the shared edge)",
            TravelsLinkKind.OneSided => "only one of the two maps opens the shared edge",
            _ => "neither map opens the shared edge"
        };
    }

    /// <summary>Describes a map occurrence through the presentation's bridge.</summary>
    /// <exception cref="ArgumentException">The occurrence is not a marker of this map.</exception>
    private static MapInspectionDetails DescribeTarget(TravelsWorldMapResult map, MaterializedMarkerTargets elements,
        Dictionary<ulong, MapMarker> markers, InspectionTarget target)
    {
        if (elements.TryGetElementId(target, out var id) && markers.TryGetValue(id, out var marker))
        {
            return DescribeMarker(map, marker);
        }

        throw new ArgumentException("The occurrence is not a marker of this layout map.", nameof(target));
    }

    /// <summary>The properties of a map marker (see the type remarks).</summary>
    private static void AddMap(List<KeyValuePair<string, string>> properties, TravelsWorldMapResult map,
        TravelsPlacedMap placed)
    {
        var culture = CultureInfo.InvariantCulture;
        var data = map.Data;
        var layout = map.Layout;
        var labels = map.Labels;
        var row = placed.Row;
        properties.Add(Property("Map id", placed.Id.ToString(culture)));
        properties.Add(Property("Source", string.Create(culture,
            $"{TravelsRecordSynthesizer.DungeonFile} row {placed.Id - 1}: {row.North} {row.East} {row.South} " +
            $"{row.West} {row.ExitDirection} {row.ReturnDirection} (N E S W, exit, return)")));
        properties.Add(Property("Name", NameText(data, placed.Id)));
        properties.Add(Property("Size", placed.IsHub
            ? string.Create(culture, $"{placed.Size} x {placed.Size} cells, the hub")
            : string.Create(culture, $"{placed.Size} x {placed.Size} cells")));
        properties.Add(Property("Layout position", string.Create(culture,
            $"slot ({placed.SlotX}, {placed.SlotY}); cells x {placed.OriginX} to {placed.OriginX + placed.Size - 1}, " +
            $"y {placed.OriginY} to {placed.OriginY + placed.Size - 1}")));
        foreach (var edge in new[] { TravelsEdge.North, TravelsEdge.East, TravelsEdge.South, TravelsEdge.West })
        {
            properties.Add(Property("Beyond the " + TravelsDungeonLayout.Name(edge) + " edge",
                Beyond(layout, labels, placed.Id, edge)));
        }

        if (placed.IsHub)
        {
            properties.Add(Property("Doorways",
                "an opening at the middle of every edge (cell 9): the hub is open across its middle row and column"));
        }
        else
        {
            properties.Add(Property("Onward doorway", DoorwayText(layout, labels, placed.Id, TravelsDoorwayKind.Onward,
                row.ExitDirection)));
            properties.Add(Property("Return doorway", DoorwayText(layout, labels, placed.Id, TravelsDoorwayKind.Return,
                row.ReturnDirection)));
        }

        properties.Add(Property("Passages from the hub", layout.StepsFromHub(placed.Id) is { } steps
            ? steps.ToString(culture)
            : "none: no chain of passages reaches it"));
        AddInterior(properties, map, placed);
        properties.Add(Property("Record", string.Create(culture,
            $"{data.Game.DungeonRecordType} 0x{data.Game.DungeonFormId(placed.Id):X8}")));
    }

    /// <summary>A map's interior properties: how its cells were generated, or why they were not.</summary>
    private static void AddInterior(List<KeyValuePair<string, string>> properties, TravelsWorldMapResult map,
        TravelsPlacedMap placed)
    {
        var culture = CultureInfo.InvariantCulture;
        var interior = map.Interiors.Map(placed.Id);
        if (interior.Grid is not { } grid)
        {
            properties.Add(Property("Interior", "not generated"));
            properties.Add(Property("Interior reason", interior.Provenance.Refusal ?? "generation refused"));
            return;
        }

        var cells = grid.Size * grid.Size;
        if (placed.IsHub)
        {
            var open = cells - grid.Count(TravelsCellBits.Rock);
            properties.Add(Property("Interior", string.Create(culture,
                $"fixed pattern; {open}/{cells} open cells; {grid.Count(TravelsCellBits.Person)} person cells " +
                $"(occupants not identified)")));
        }
        else
        {
            properties.Add(Property("Interior", string.Create(culture,
                $"generated walls; seed {placed.Id} x {map.Data.Game.SeedPerMapId:N0}; " +
                $"no monsters, chests, items or gates")));
            var special = interior.Special is { } cell
                ? string.Create(culture, $"special cell at ({cell.X}, {cell.Y}), value {(int)grid[cell.X, cell.Y]}")
                : "no special cell";
            properties.Add(Property("Interior generation", string.Create(culture,
                $"{interior.Rooms.Length} rooms in {interior.Provenance.Attempts:N0} attempts and " +
                $"{interior.Provenance.DrawCount:N0} random draws; {special}")));
        }

        properties.Add(Property("Interior grid", string.Create(culture,
            $"SHA-256 {grid.Sha256}; {cells:N0} bytes; x-major")));
    }

    /// <summary>The properties of a doorway marker (see the type remarks).</summary>
    private static void AddDoorway(List<KeyValuePair<string, string>> properties, TravelsWorldMapResult map,
        TravelsDoorway doorway)
    {
        var culture = CultureInfo.InvariantCulture;
        var labels = map.Labels;
        var cells = doorway.Passage;
        properties.Add(Property("Map", MapText(labels, doorway.MapId)));
        properties.Add(Property("Edge", TravelsDungeonLayout.Name(doorway.Edge)));
        properties.Add(Property("Opened by", doorway.Kind switch
        {
            TravelsDoorwayKind.Onward => string.Create(culture,
                $"the exit code {doorway.Code} ({TravelsRecordSynthesizer.DungeonFile} column 4)"),
            TravelsDoorwayKind.Return => string.Create(culture,
                $"the return code {doorway.Code} ({TravelsRecordSynthesizer.DungeonFile} column 5)"),
            _ => "the hub's own layout (no code)"
        }));
        properties.Add(Property("Leads to", doorway.NeighborId is { } neighbor
            ? MapText(labels, neighbor) + ": " + Crossing(LinkKind(map.Layout, doorway.MapId, doorway.Edge))
            : "no map: the row names none beyond this edge, so the engine treats it as wall"));
        properties.Add(Property("Passage", string.Create(culture,
            $"cells x {cells.X} to {cells.X + cells.Width - 1}, y {cells.Y} to {cells.Y + cells.Height - 1} of the " +
            $"map ({cells.Width} x {cells.Height}, from the middle of the edge)")));
    }

    /// <summary>What lies beyond one edge of a map, and how the edge is crossed.</summary>
    private static string Beyond(TravelsDungeonLayout layout, IReadOnlyDictionary<int, string> labels, int mapId,
        TravelsEdge edge)
    {
        var row = layout.Graph.Dungeons[mapId - 1];
        return TravelsDungeonLayout.Neighbor(row, edge) is { } neighbor
            ? MapText(labels, neighbor) + ", " + Crossing(LinkKind(layout, mapId, edge))
            : "none";
    }

    /// <summary>A dungeon's doorway of one kind, or why it has none.</summary>
    private static string DoorwayText(TravelsDungeonLayout layout, IReadOnlyDictionary<int, string> labels, int mapId,
        TravelsDoorwayKind kind, sbyte code)
    {
        var doorway = layout.Doorways.FirstOrDefault(candidate => candidate.MapId == mapId && candidate.Kind == kind);
        if (doorway is null)
        {
            return string.Create(CultureInfo.InvariantCulture, $"none (code {code})");
        }

        var to = doorway.NeighborId is { } neighbor ? MapText(labels, neighbor) : "no map";
        return string.Create(CultureInfo.InvariantCulture,
            $"{TravelsDungeonLayout.Name(doorway.Edge)} edge (code {doorway.Code}), to {to}");
    }

    /// <summary>The kind of the link that leaves a map through an edge, from whichever side lists it.</summary>
    private static TravelsLinkKind LinkKind(TravelsDungeonLayout layout, int mapId, TravelsEdge edge)
    {
        var opposite = TravelsDungeonLayout.Opposite(edge);
        var link = layout.Links.FirstOrDefault(candidate =>
            (candidate.FromId == mapId && candidate.Edge == edge) ||
            (candidate.Reciprocal && candidate.ToId == mapId && candidate.Edge == opposite));
        return link?.Kind ?? TravelsLinkKind.NoDoorway;
    }

    /// <summary>A map's name, or why it has none.</summary>
    private static string NameText(TravelsWorldData data, int mapId)
    {
        if (TravelsWorldCatalogBuilder.Name(data, mapId) is { } name &&
            data.Names?.Names.FirstOrDefault(candidate => candidate.Id == mapId) is { } lines)
        {
            return name + " (" + TravelsRecordSynthesizer.DungeonNameFile + " lines \"" + lines.FirstLine +
                   "\" and \"" + lines.SecondLine + "\")";
        }

        return data.Names is null
            ? "none in the data: " + data.Game.Title + "'s map names are compiled into the MIDlet and are not read"
            : "none: " + TravelsRecordSynthesizer.DungeonNameFile + "'s lines for it are empty";
    }

    /// <summary>A map's id and label: <c>3 (The Digs)</c>.</summary>
    private static string MapText(IReadOnlyDictionary<int, string> labels, int mapId)
    {
        var number = mapId.ToString(CultureInfo.InvariantCulture);
        return labels.TryGetValue(mapId, out var label) ? number + " (" + label + ")" : number;
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }
}
