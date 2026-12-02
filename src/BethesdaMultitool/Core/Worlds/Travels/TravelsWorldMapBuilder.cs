using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>The layout map and what it was built from (its inspection reads the rows back).</summary>
/// <param name="Document">The map document.</param>
/// <param name="Data">The install's map tables.</param>
/// <param name="Layout">The placed layout.</param>
/// <param name="Labels">Every map's display label, by id.</param>
/// <param name="Interiors">Every map's generated interior, by id (the inspection reads it back).</param>
/// <param name="Objects">Every map's objects, by id (the inspection reads them back).</param>
internal sealed record TravelsWorldMapResult(
    MapDocument Document,
    TravelsWorldData Data,
    TravelsDungeonLayout Layout,
    IReadOnlyDictionary<int, string> Labels,
    TravelsWorldInteriors Interiors,
    TravelsWorldObjects Objects);

/// <summary>
///     Builds the one map document of a Stormhold or Dawnstar install: every map of <c>geomin.dat</c> where the
///     engine's edge rule puts it (<see cref="TravelsDungeonLayout" />), the links between them, their doorways and
///     their names, in the layout's frame (<see cref="TravelsWorldFrame" />). Every catalog entry opens this document,
///     the map entries framed on their own map.
/// </summary>
/// <remarks>
///     <para>
///         <b>Layers</b>, drawn in this order: the map footprints (a filled square per map, 35 cells a dungeon and 19
///         the hub, which stands centered in its slot); the floor plans (one opaque picture per map over its
///         footprint, one pixel a cell, the picture's row y the map's row y and its column x the map's column x: north
///         up and east right, as <see cref="TravelsWorldFrame" /> states); the in-game map (hidden by default; one
///         opaque picture per map over the same footprint, in the game's own map colors, <see cref="TravelsGameMap" />;
///         while shown it supersedes the floor plans, which are then neither drawn nor hit-tested; both are plain
///         checkboxes in no exclusive group, so the floor plans can still be hidden and the cell grid stays after the
///         passages); the links whose shared edge no doorway pair opens (the maps touch, and the graph links them, but
///         the engine carves a doorway on neither side or on one only); the passages (links both maps open, drawn
///         center to center, which runs exactly along both doorway passages); the doorways as markers, each with its
///         passage as its footprint; the monsters and chests the game's object step places and the people the hub's
///         code and Dawnstar's champion rule place, as markers on the middles of their cells
///         (<see cref="TravelsWorldObjects" />); the maps as markers, labeled with their names.
///     </para>
///     <para>
///         <b>Floor plans.</b> No data file holds a cell: a dungeon's rooms and corridors are generated at run time
///         from java.util.Random seeded with the map's id, and the hub's layout is code compiled into the MIDlet. The
///         pictures draw the cells <see cref="TravelsWorldInteriors" /> rebuilds by the engine's own rules (clean
///         room: the rules are stated in a written specification and nothing is transliterated), colored by cell value
///         (<see cref="InteriorColor" />). A map the generator refuses gets no picture: its footprint stays plain, the
///         layer's label counts it and its inspection says why. The in-game map has no picture for such a map either,
///         and its label counts it the same way.
///     </para>
///     <para>
///         <b>Not drawn</b>: dropped items and gates, which the engine makes at run time or in its view. The floor
///         plan pictures stay the grid right after the walls (<see cref="InteriorColor" /> draws no object bit); the
///         objects are where the game puts them at the start, not where they are in play. The in-game map colors the
///         chests and people as the game's map shows them for the objects this document shows (a new game, and
///         Stormhold's groups 1 to 8 as the game places them when they open), never a monster red, and still draws no
///         bag, item or gate.
///     </para>
///     <para>
///         <b>Inspection domain.</b> Source: the world source; generation: the source's; catalog identity: the layout's
///         identity; provider and granularity: this builder's; target count: the markers
///         (<see cref="MaterializedMarkerTargets.Count" />).
///     </para>
/// </remarks>
internal static class TravelsWorldMapBuilder
{
    /// <summary>The map footprints.</summary>
    public const string FootprintsLayerId = "travels.footprints";

    /// <summary>The floor plans.</summary>
    public const string InteriorLayerId = "travels.interior";

    /// <summary>The in-game map: every map's cells in the game's own map colors (<see cref="TravelsGameMap" />).</summary>
    public const string GameMapLayerId = "travels.game-map";

    /// <summary>The links no doorway pair opens.</summary>
    public const string UnopenedLinksLayerId = "travels.unopened-links";

    /// <summary>The passages.</summary>
    public const string PassagesLayerId = "travels.passages";

    /// <summary>The doorway markers.</summary>
    public const string DoorwaysLayerId = "travels.doorways";

    /// <summary>The map markers.</summary>
    public const string MapsLayerId = "travels.maps";

    /// <summary>The object markers: monsters, chests and people.</summary>
    public const string ObjectsLayerId = "travels.objects";

    /// <summary>The inspection granularity: one target per marker.</summary>
    public const string MarkerGranularity = "travels.marker";

    /// <summary>The footprint layer's label.</summary>
    public const string FootprintsLabel = "Map footprints";

    /// <summary>The unopened links layer's label.</summary>
    public const string UnopenedLinksLabel = "Unopened links";

    /// <summary>The passage layer's label.</summary>
    public const string PassagesLabel = "Passages";

    /// <summary>The doorway layer's label.</summary>
    public const string DoorwaysLabel = "Doorways";

    /// <summary>The map layer's label.</summary>
    public const string MapsLabel = "Map names";

    /// <summary>The object layer's label.</summary>
    public const string ObjectsLabel = "Monsters, chests and people (where the game puts them at the start)";

    /// <summary>A chest marker's label.</summary>
    public const string ChestLabel = "chest";

    /// <summary>The floor-plan layer's label when every map has a picture.</summary>
    public const string InteriorLabel = "Floor plans";

    /// <summary>The in-game map layer's name, from which both label forms are built.</summary>
    private const string GameMapName = "In-game map";

    /// <summary>What the in-game map layer's label says it is drawn in.</summary>
    private const string GameMapColors = "game colors";

    /// <summary>The in-game map layer's label when every map has a picture: "In-game map (game colors)".</summary>
    public const string GameMapLabel = GameMapName + " (" + GameMapColors + ")";

    /// <summary>The layers the in-game map supersedes while it is visible: the floor plans.</summary>
    private static readonly string[] GameMapSupersedes = [InteriorLayerId];

    /// <summary>Rock (cell value 1).</summary>
    public static (byte R, byte G, byte B) InteriorRock { get; } = (22, 26, 33);

    /// <summary>Open floor (cell value 0).</summary>
    public static (byte R, byte G, byte B) InteriorOpen { get; } = (150, 158, 170);

    /// <summary>A dungeon's special cell (cell value 8).</summary>
    public static (byte R, byte G, byte B) InteriorSpecial { get; } = (64, 200, 208);

    /// <summary>A person's cell (cell value 32).</summary>
    public static (byte R, byte G, byte B) InteriorPerson { get; } = (240, 176, 64);

    /// <summary>
    ///     Maps: 8-DIP dots at the middle of each footprint, labeled from 1 DIP a cell (the whole layout at a window's
    ///     size), hit after the doorways.
    /// </summary>
    public static MapMarkerStyle MapStyle { get; } = new()
    {
        Diameter = 8,
        HitRadius = 12,
        MinimumHitRadius = 8,
        LabelMinimumScale = 1,
        HitPriority = 1
    };

    /// <summary>
    ///     Doorways: 5-DIP dots on the edge cell; above 4 DIPs a cell their passage as the footprint, above 8 their
    ///     label; first to be hit.
    /// </summary>
    public static MapMarkerStyle DoorwayStyle { get; } = new()
    {
        Diameter = 5,
        HitRadius = 8,
        MinimumHitRadius = 6,
        FootprintMinimumScale = 4,
        LabelMinimumScale = 8,
        HitPriority = 2
    };

    /// <summary>
    ///     Objects: 3-DIP dots on the middle of their cell, drawn at every scale (the default export draws 4 pixels a
    ///     cell), labeled above 16 DIPs a cell; hit before the doorways.
    /// </summary>
    public static MapMarkerStyle ObjectStyle { get; } = new()
    {
        Diameter = 3,
        HitRadius = 5,
        MinimumHitRadius = 3,
        LabelMinimumScale = 16,
        HitPriority = 3
    };

    /// <summary>A dungeon's fill.</summary>
    public static Vector4 DungeonFill { get; } = new(0.20f, 0.24f, 0.30f, 1f);

    /// <summary>A dungeon's outline.</summary>
    public static Vector4 DungeonStroke { get; } = new(0.55f, 0.60f, 0.68f, 1f);

    /// <summary>The hub's fill.</summary>
    public static Vector4 HubFill { get; } = new(0.34f, 0.29f, 0.22f, 1f);

    /// <summary>The hub's outline.</summary>
    public static Vector4 HubStroke { get; } = new(0.78f, 0.70f, 0.55f, 1f);

    /// <summary>A passage's line.</summary>
    public static Vector4 PassageStroke { get; } = new(1f, 1f, 1f, 0.75f);

    /// <summary>The line of a link that no doorway opens.</summary>
    public static Vector4 NoDoorwayStroke { get; } = new(1f, 0.45f, 0.25f, 0.85f);

    /// <summary>The line of a link one map opens and the other does not.</summary>
    public static Vector4 OneSidedStroke { get; } = new(1f, 0.85f, 0.30f, 0.9f);

    /// <summary>Builds the layout map.</summary>
    /// <param name="data">The install's map tables.</param>
    /// <param name="layout">The layout, which places every map.</param>
    /// <param name="labels">Every map's display label, by id.</param>
    /// <param name="interiors">Every map's generated interior.</param>
    /// <param name="objects">Every map's objects (<see cref="TravelsWorldObjects" />).</param>
    /// <param name="sourceIdentity">The world source, the inspection domain's source identity.</param>
    /// <param name="generation">The source generation.</param>
    /// <returns>The map.</returns>
    /// <exception cref="ArgumentException">The layout does not place every map.</exception>
    public static TravelsWorldMapResult Build(TravelsWorldData data, TravelsDungeonLayout layout,
        IReadOnlyDictionary<int, string> labels, TravelsWorldInteriors interiors, TravelsWorldObjects objects,
        object sourceIdentity, long generation)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(labels);
        ArgumentNullException.ThrowIfNull(interiors);
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(sourceIdentity);
        if (!layout.IsPlaced)
        {
            throw new ArgumentException("The layout does not place every map: " + layout.Problems[0], nameof(layout));
        }

        var footprints = layout.Maps.Select(Footprint).ToList();
        var plans = new List<MapRaster>(layout.Maps.Count);
        foreach (var map in layout.Maps)
        {
            if (interiors.Map(map.Id).Grid is { } grid)
            {
                plans.Add(InteriorRaster(map, grid));
            }
        }

        // The in-game map of every map that has a grid: a null grid is exactly a map whose walls were refused.
        var gameMaps = new List<MapRaster>(layout.Maps.Count);
        foreach (var map in layout.Maps)
        {
            var mapObjects = objects.Map(map.Id);
            if (mapObjects.Grid is not null)
            {
                gameMaps.Add(GameMapRaster(map, objects.Game.Game, mapObjects));
            }
        }

        var unopened = new List<MapShape>();
        var passages = new List<MapShape>();
        foreach (var link in layout.Links)
        {
            var from = layout.Map(link.FromId)!;
            var to = layout.Map(link.ToId)!;
            var points = new[] { TravelsWorldFrame.Center(from), TravelsWorldFrame.Center(to) };
            switch (link.Kind)
            {
                case TravelsLinkKind.Passage:
                    passages.Add(new MapShape(MapShapeKind.Polyline, points, PassageStroke, strokeWidth: 2));
                    break;
                case TravelsLinkKind.OneSided:
                    unopened.Add(new MapShape(MapShapeKind.Polyline, points, OneSidedStroke, strokeWidth: 1.5f));
                    break;
                default:
                    unopened.Add(new MapShape(MapShapeKind.Polyline, points, NoDoorwayStroke, strokeWidth: 1.5f));
                    break;
            }
        }

        var doorways = layout.Doorways.Select(doorway => DoorwayMarker(layout.Map(doorway.MapId)!, doorway)).ToList();
        var maps = layout.Maps.Select(map => new MapMarker(TravelsWorldLegend.MapElement(map.Id),
            TravelsWorldFrame.Center(map), labels[map.Id], TravelsWorldLegend.Map)).ToList();
        var objectMarkers = new List<MapMarker>(objects.MarkerCount);
        foreach (var map in layout.Maps)
        {
            AddObjectMarkers(objectMarkers, map, objects.Map(map.Id));
        }

        var layers = new List<MapLayer>(8)
        {
            new(FootprintsLayerId, FootprintsLabel, [], footprints),
            new(InteriorLayerId, InteriorLayerLabel(plans.Count, layout.Maps.Count), plans, []),
            new(GameMapLayerId, GameMapLayerLabel(gameMaps.Count, layout.Maps.Count), gameMaps, [], visible: false)
            {
                SupersedesLayerIds = GameMapSupersedes
            },
            new(UnopenedLinksLayerId, UnopenedLinksLabel, [], unopened),
            new(PassagesLayerId, PassagesLabel, [], passages),
            new(DoorwaysLayerId, DoorwaysLabel, [], []) { Markers = doorways, MarkerStyle = DoorwayStyle },
            new(ObjectsLayerId, ObjectsLabel, [], [])
            {
                Markers = objectMarkers,
                MarkerStyle = ObjectStyle
            },
            new(MapsLayerId, MapsLabel, [], []) { Markers = maps, MarkerStyle = MapStyle }
        };
        var domain = new InspectionDomain(sourceIdentity, generation, TravelsWorldIds.Layout,
            typeof(TravelsWorldMapBuilder), MarkerGranularity, MaterializedMarkerTargets.Count(layers));
        var document = new MapDocument(domain, TravelsWorldFrame.Coordinates, TravelsWorldFrame.Bounds(layout), layers,
            TravelsWorldLegend.Legend, TravelsWorldFrame.SlotGrid);
        return new TravelsWorldMapResult(document, data, layout, labels, interiors, objects);
    }

    /// <summary>A doorway marker's label: what opens it and its edge.</summary>
    /// <param name="doorway">The doorway.</param>
    /// <returns><c>onward east</c>, <c>return south</c> or <c>opening north</c>.</returns>
    public static string DoorwayLabel(TravelsDoorway doorway)
    {
        ArgumentNullException.ThrowIfNull(doorway);
        var kind = doorway.Kind switch
        {
            TravelsDoorwayKind.Onward => "onward",
            TravelsDoorwayKind.Return => "return",
            _ => "opening"
        };
        return kind + " " + TravelsDungeonLayout.Name(doorway.Edge);
    }

    /// <summary>The floor-plan layer's label, with a generated/total count when incomplete.</summary>
    /// <param name="generated">The maps that have a picture.</param>
    /// <param name="maps">The maps of the layout.</param>
    /// <returns>The label.</returns>
    public static string InteriorLayerLabel(int generated, int maps)
    {
        return generated == maps
            ? InteriorLabel
            : string.Create(CultureInfo.InvariantCulture, $"{InteriorLabel} ({generated}/{maps})");
    }

    /// <summary>The in-game map layer's label, with a drawn/total count when incomplete.</summary>
    /// <param name="drawn">The maps that have a picture.</param>
    /// <param name="maps">The maps of the layout.</param>
    /// <returns><see cref="GameMapLabel" />, or for example "In-game map (game colors, 36/37)".</returns>
    public static string GameMapLayerLabel(int drawn, int maps)
    {
        return drawn == maps
            ? GameMapLabel
            : string.Create(CultureInfo.InvariantCulture, $"{GameMapName} ({GameMapColors}, {drawn}/{maps})");
    }

    /// <summary>What a printed export says the layout picture holds.</summary>
    /// <param name="document">The layout document.</param>
    /// <returns>Every map with its floor plan, or how many of the maps have one.</returns>
    public static string ExportLabel(MapDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var maps = document.Layers.FirstOrDefault(static layer => layer.Id == FootprintsLayerId)?.Shapes.Count ?? 0;
        var plans = document.Layers.FirstOrDefault(static layer => layer.Id == InteriorLayerId)?.Rasters.Count ?? 0;
        return plans == maps
            ? "Dungeon layout with generated floor plans"
            : string.Create(CultureInfo.InvariantCulture, $"Dungeon layout with generated floor plans ({plans}/{maps})");
    }

    /// <summary>The color a cell value is drawn in.</summary>
    /// <param name="cell">The cell's value.</param>
    /// <returns>The color.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A value neither the wall generator nor the hub writes.</exception>
    public static (byte R, byte G, byte B) InteriorColor(TravelsCellBits cell)
    {
        return cell switch
        {
            TravelsCellBits.Rock => InteriorRock,
            TravelsCellBits.Open => InteriorOpen,
            TravelsCellBits.Warp => InteriorSpecial,
            TravelsCellBits.Person => InteriorPerson,
            _ => throw new ArgumentOutOfRangeException(nameof(cell), cell,
                "The floor plan draws the four values the wall generator and the hub pattern write: 0, 1, 8 and 32.")
        };
    }

    /// <summary>
    ///     A map's floor plan: one opaque pixel a cell, the picture's row y and column x the map's own, over its
    ///     footprint.
    /// </summary>
    private static MapRaster InteriorRaster(TravelsPlacedMap map, TravelsInteriorGrid grid)
    {
        var size = grid.Size;
        var pixels = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var (red, green, blue) = InteriorColor(grid[x, y]);
                var at = (y * size + x) * 4;
                pixels[at] = red;
                pixels[at + 1] = green;
                pixels[at + 2] = blue;
                pixels[at + 3] = 255;
            }
        }

        return new MapRaster(new DecodedImage(size, size, pixels), TravelsWorldFrame.Footprint(map))
        {
            Alpha = MapRasterAlpha.Opaque
        };
    }

    /// <summary>
    ///     A map's in-game map: one opaque pixel a cell in the game's own map colors, the picture's row y and column x
    ///     the map's own, over its footprint (<see cref="TravelsGameMap.Picture" />).
    /// </summary>
    private static MapRaster GameMapRaster(TravelsPlacedMap map, BethesdaGame game, TravelsMapObjects objects)
    {
        return new MapRaster(TravelsGameMap.Picture(game, objects), TravelsWorldFrame.Footprint(map))
        {
            Alpha = MapRasterAlpha.Opaque
        };
    }

    /// <summary>A map's footprint: a filled square, the hub in its own colors.</summary>
    private static MapShape Footprint(TravelsPlacedMap map)
    {
        var box = TravelsWorldFrame.Footprint(map);
        return new MapShape(MapShapeKind.Rectangle,
            [new MapPoint(box.X, box.Y), new MapPoint(box.Right, box.Bottom)],
            map.IsHub ? HubStroke : DungeonStroke, map.IsHub ? HubFill : DungeonFill);
    }

    /// <summary>A doorway's marker on its edge cell, its passage as the footprint.</summary>
    private static MapMarker DoorwayMarker(TravelsPlacedMap map, TravelsDoorway doorway)
    {
        var position = TravelsWorldFrame.DoorwayPosition(map, doorway);
        var passage = TravelsWorldFrame.Passage(map, doorway);
        var footprint = new MapMarkerFootprint(passage.X - position.X, passage.Y - position.Y,
            passage.Right - position.X, passage.Bottom - position.Y);
        return new MapMarker(TravelsWorldLegend.DoorwayElement(doorway), position, DoorwayLabel(doorway),
            TravelsWorldLegend.Category(doorway.Kind), footprint: footprint);
    }

    /// <summary>
    ///     A map's object markers: its monsters (labeled with their type's name), its chests and its people (labeled
    ///     with their names), each on the middle of its cell.
    /// </summary>
    private static void AddObjectMarkers(List<MapMarker> markers, TravelsPlacedMap map, TravelsMapObjects objects)
    {
        foreach (var monster in objects.Monsters)
        {
            markers.Add(new MapMarker(
                TravelsWorldLegend.ObjectElement(map.Id, TravelsWorldLegend.MonsterKind, monster.Room),
                CellMiddle(map, monster.X, monster.Y), monster.TypeName, TravelsWorldLegend.Monster));
        }

        foreach (var chest in objects.Chests)
        {
            markers.Add(new MapMarker(
                TravelsWorldLegend.ObjectElement(map.Id, TravelsWorldLegend.ChestKind, chest.Position),
                CellMiddle(map, chest.X, chest.Y), ChestLabel, TravelsWorldLegend.Chest));
        }

        foreach (var person in objects.People)
        {
            markers.Add(new MapMarker(
                TravelsWorldLegend.ObjectElement(map.Id, TravelsWorldLegend.PersonKind, person.Row),
                CellMiddle(map, person.X, person.Y), person.Name, TravelsWorldLegend.Person));
        }
    }

    /// <summary>The middle of a map's cell (x, y) in layout cells: the map's origin plus the cell plus a half.</summary>
    private static MapPoint CellMiddle(TravelsPlacedMap map, int x, int y)
    {
        return new MapPoint(map.OriginX + x + 0.5, map.OriginY + y + 0.5);
    }
}
