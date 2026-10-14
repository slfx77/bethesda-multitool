using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>The layout map and what it was built from (its inspection reads the rows back).</summary>
/// <param name="Document">The map document.</param>
/// <param name="Data">The install's map tables.</param>
/// <param name="Layout">The placed layout.</param>
/// <param name="Labels">Every map's display label, by id.</param>
internal sealed record TravelsWorldMapResult(
    MapDocument Document,
    TravelsWorldData Data,
    TravelsDungeonLayout Layout,
    IReadOnlyDictionary<int, string> Labels);

/// <summary>
///     Builds the one map document of a Stormhold or Dawnstar install: every map of <c>geomin.dat</c> where the
///     engine's edge rule puts it (<see cref="TravelsDungeonLayout" />), the links between them, their doorways and
///     their names, in the layout's frame (<see cref="TravelsWorldFrame" />). Every catalog entry opens this document,
///     the map entries framed on their own map.
/// </summary>
/// <remarks>
///     <para>
///         <b>Layers</b>, drawn in this order: the map footprints (a filled square per map, 35 cells a dungeon and 19
///         the hub, which stands centered in its slot); the links whose shared edge no doorway pair opens (the maps
///         touch, and the graph links them, but the engine carves a doorway on neither side or on one only); the
///         passages (links both maps open, drawn center to center, which runs exactly along both doorway passages); the
///         doorways as markers, each with its passage as its footprint; the maps as markers, labeled with their names.
///     </para>
///     <para>
///         <b>Not drawn, and why</b>: everything inside a map. A dungeon's rooms, corridors, monsters and items are
///         generated at run time from java.util.Random seeded with the map's id (no data file holds them), and the
///         hub's layout and its people are code compiled into the MIDlet; reproducing either would mean re-implementing
///         the MIDlet's code, which the clean-room rule for the Travels titles forbids. The footprints are drawn plain
///         and say so in their label.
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

    /// <summary>The links no doorway pair opens.</summary>
    public const string UnopenedLinksLayerId = "travels.unopened-links";

    /// <summary>The passages.</summary>
    public const string PassagesLayerId = "travels.passages";

    /// <summary>The doorway markers.</summary>
    public const string DoorwaysLayerId = "travels.doorways";

    /// <summary>The map markers.</summary>
    public const string MapsLayerId = "travels.maps";

    /// <summary>The inspection granularity: one target per marker.</summary>
    public const string MarkerGranularity = "travels.marker";

    /// <summary>The footprint layer's label.</summary>
    public const string FootprintsLabel =
        "Maps: 35 x 35 cells a dungeon, 19 x 19 the hub (centered in its slot); interiors not decoded " +
        "(generated at run time)";

    /// <summary>The unopened links layer's label.</summary>
    public const string UnopenedLinksLabel =
        "Links no doorway pair opens (the graph links the maps, but neither or only one carves a doorway there)";

    /// <summary>The passage layer's label.</summary>
    public const string PassagesLabel = "Passages (links both maps open with a doorway at the shared edge's middle)";

    /// <summary>The doorway layer's label.</summary>
    public const string DoorwaysLabel = "Doorways (onward, return, and the hub's openings)";

    /// <summary>The map layer's label.</summary>
    public const string MapsLabel = "Map names";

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
    /// <param name="sourceIdentity">The world source, the inspection domain's source identity.</param>
    /// <param name="generation">The source generation.</param>
    /// <returns>The map.</returns>
    /// <exception cref="ArgumentException">The layout does not place every map.</exception>
    public static TravelsWorldMapResult Build(TravelsWorldData data, TravelsDungeonLayout layout,
        IReadOnlyDictionary<int, string> labels, object sourceIdentity, long generation)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(labels);
        ArgumentNullException.ThrowIfNull(sourceIdentity);
        if (!layout.IsPlaced)
        {
            throw new ArgumentException("The layout does not place every map: " + layout.Problems[0], nameof(layout));
        }

        var footprints = layout.Maps.Select(Footprint).ToList();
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
        var layers = new List<MapLayer>(5)
        {
            new(FootprintsLayerId, FootprintsLabel, [], footprints),
            new(UnopenedLinksLayerId, UnopenedLinksLabel, [], unopened),
            new(PassagesLayerId, PassagesLabel, [], passages),
            new(DoorwaysLayerId, DoorwaysLabel, [], []) { Markers = doorways, MarkerStyle = DoorwayStyle },
            new(MapsLayerId, MapsLabel, [], []) { Markers = maps, MarkerStyle = MapStyle }
        };
        var domain = new InspectionDomain(sourceIdentity, generation, TravelsWorldIds.Layout,
            typeof(TravelsWorldMapBuilder), MarkerGranularity, MaterializedMarkerTargets.Count(layers));
        var document = new MapDocument(domain, TravelsWorldFrame.Coordinates, TravelsWorldFrame.Bounds(layout), layers,
            TravelsWorldLegend.Legend, TravelsWorldFrame.SlotGrid);
        return new TravelsWorldMapResult(document, data, layout, labels);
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
}
