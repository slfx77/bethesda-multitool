using System.Globalization;
using BethesdaMultitool.Core.Formats.VanBuren;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.VanBuren;

/// <summary>
///     Turns a level's placements into marker layers: one layer for each kind, every marker at its stored position.
/// </summary>
internal static class VanBurenWorldMarkers
{
    /// <summary>The layer of the placed entities.</summary>
    public const string EntitiesLayerId = "van-buren.entities";

    /// <summary>The layer of the entry points.</summary>
    public const string EntryPointsLayerId = "van-buren.entry-points";

    /// <summary>The layer of the area map notes.</summary>
    public const string NotesLayerId = "van-buren.notes";

    /// <summary>The layer of the triggers.</summary>
    public const string TriggersLayerId = "van-buren.triggers";

    /// <summary>The layer of the effects.</summary>
    public const string EffectsLayerId = "van-buren.effects";

    /// <summary>The layer of the sounds.</summary>
    public const string SoundsLayerId = "van-buren.sounds";

    /// <summary>The layer of the paths.</summary>
    public const string PathsLayerId = "van-buren.paths";

    /// <summary>The layer of the navigation points.</summary>
    public const string NavPointsLayerId = "van-buren.nav-points";

    /// <summary>How entities and entry points draw.</summary>
    public static MapMarkerStyle ObjectStyle { get; } = new()
    {
        Diameter = 7,
        HitRadius = 10,
        MinimumHitRadius = 8,
        LabelMinimumScale = 6,
        HitPriority = 2
    };

    /// <summary>How everything else draws.</summary>
    public static MapMarkerStyle MinorStyle { get; } = new()
    {
        Diameter = 5,
        HitRadius = 8,
        MinimumHitRadius = 6,
        LabelMinimumScale = 10,
        HitPriority = 1
    };

    /// <summary>The marker layers of a level, the kinds it has none of left out.</summary>
    /// <param name="level">The level.</param>
    /// <returns>The layers.</returns>
    public static IReadOnlyList<MapLayer> Layers(VanBurenWorldLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        if (level.Map is not { } map)
        {
            return [];
        }

        var layers = new List<MapLayer>(8);
        Add(layers, TriggersLayerId, "Triggers", TriggerShapes(map), Triggers(map), MinorStyle, false);
        Add(layers, PathsLayerId, "Paths", PathShapes(map), Paths(map), MinorStyle, false);
        Add(layers, NavPointsLayerId, "Navigation points and their links", LinkShapes(map), NavPoints(map), MinorStyle,
            false);
        Add(layers, SoundsLayerId, "Sounds", [], Markers(map.Sounds, VanBurenWorldLegend.SoundFamily,
            static _ => VanBurenWorldLegend.Sound, static (sound, _) => sound.Position,
            static (sound, _) => Named(sound.Name, sound.File)), MinorStyle, false);
        Add(layers, EffectsLayerId, "Effects", [], Markers(map.Effects, VanBurenWorldLegend.EffectFamily,
            static _ => VanBurenWorldLegend.Effect, static (effect, _) => effect.Position,
            static (effect, _) => Named(effect.Name, effect.Effects.Count > 0 ? effect.Effects[0] : "Effect")),
            MinorStyle, false);
        Add(layers, NotesLayerId, "Area map notes", [], Markers(map.Notes, VanBurenWorldLegend.NoteFamily,
            static _ => VanBurenWorldLegend.Note, static (note, _) => note.Position,
            static (note, _) => Named(Path.GetFileNameWithoutExtension(note.Icon), "Note")), ObjectStyle, true);
        Add(layers, EntryPointsLayerId, "Entry points", [], Markers(map.EntryPoints,
            VanBurenWorldLegend.EntryPointFamily, static _ => VanBurenWorldLegend.EntryPoint,
            static (point, _) => point.Position == default ? null : point.Position,
            static (_, index) => Numbered("Entry point", index)), ObjectStyle, true);
        Add(layers, EntitiesLayerId, "Placed objects", [], Markers(map.Entities, VanBurenWorldLegend.EntityFamily,
            static entity => VanBurenWorldLegend.Category(entity.Template), static (entity, _) => entity.Position,
            (entity, index) => EntityLabel(entity, level.EntityNames[index])), ObjectStyle, true);
        return layers;
    }

    /// <summary>An entity's label: its English name, or its template's name with spaces.</summary>
    /// <param name="entity">The entity.</param>
    /// <param name="name">The English name, or null.</param>
    /// <returns>The label.</returns>
    public static string EntityLabel(VanBurenMapEntity entity, string? name)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return name ?? Path.GetFileNameWithoutExtension(entity.Template).Replace('_', ' ');
    }

    /// <summary>A trigger's label: what it runs or where it leads.</summary>
    /// <param name="trigger">The trigger.</param>
    /// <param name="index">Its position in the map's list.</param>
    /// <returns>The label.</returns>
    public static string TriggerLabel(VanBurenMapTrigger trigger, int index)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        return trigger.Detail switch
        {
            { Tag: "ESTR", Name: { Length: > 0 } script } => "Script " + script,
            { Tag: "ETTR", Name: { Length: > 0 } map } => "To " + map,
            _ => Numbered("Trigger", index)
        };
    }

    private static void Add(List<MapLayer> layers, string id, string label, IReadOnlyList<MapShape> shapes,
        List<MapMarker> markers, MapMarkerStyle style, bool visible)
    {
        if (markers.Count > 0)
        {
            layers.Add(new MapLayer(id, label, [], shapes, visible: visible)
            {
                Markers = markers,
                MarkerStyle = style
            });
        }
    }

    private static List<MapMarker> Markers<T>(IReadOnlyList<T> items, int family, Func<T, int> category,
        Func<T, int, VanBurenVector3?> position, Func<T, int, string> label)
    {
        var markers = new List<MapMarker>(items.Count);
        for (var index = 0; index < items.Count; index++)
        {
            if (position(items[index], index) is { } at)
            {
                markers.Add(new MapMarker(VanBurenWorldLegend.Element(family, index), VanBurenWorldFrame.ToMap(at),
                    label(items[index], index), category(items[index])));
            }
        }

        return markers;
    }

    private static List<MapMarker> Triggers(VanBurenMapFile map)
    {
        return Markers(map.Triggers, VanBurenWorldLegend.TriggerFamily, static _ => VanBurenWorldLegend.Trigger,
            static (trigger, _) => trigger.Points.Count == 0
                ? null
                : new VanBurenVector3(trigger.Points.Average(static point => point.X),
                    trigger.Points.Average(static point => point.Y), trigger.Points.Average(static point => point.Z)),
            TriggerLabel);
    }

    private static List<MapMarker> Paths(VanBurenMapFile map)
    {
        return Markers(map.Paths, VanBurenWorldLegend.PathFamily, static _ => VanBurenWorldLegend.Path,
            static (path, _) => path.Points.Count == 0 ? null : path.Points[0].Position,
            static (path, index) => Named(path.Name, Numbered("Path", index)));
    }

    private static List<MapMarker> NavPoints(VanBurenMapFile map)
    {
        return Markers(map.NavPoints, VanBurenWorldLegend.NavPointFamily, static _ => VanBurenWorldLegend.NavPoint,
            static (point, _) => point.Position, static (_, index) => Numbered("Navigation point", index));
    }

    private static List<MapShape> TriggerShapes(VanBurenMapFile map)
    {
        var stroke = VanBurenWorldLegend.Color(VanBurenWorldLegend.Trigger) with { W = 0.9f };
        return
        [
            .. map.Triggers.Where(static trigger => trigger.Points.Count >= 3).Select(trigger => new MapShape(
                MapShapeKind.Polygon, [.. trigger.Points.Select(VanBurenWorldFrame.ToMap)], stroke,
                stroke with { W = 0.15f }, 1.5f))
        ];
    }

    private static List<MapShape> PathShapes(VanBurenMapFile map)
    {
        // The game links a path's points into a ring.
        var stroke = VanBurenWorldLegend.Color(VanBurenWorldLegend.Path) with { W = 0.9f };
        return
        [
            .. map.Paths.Where(static path => path.Points.Count >= 2).Select(path => new MapShape(
                path.Points.Count == 2 ? MapShapeKind.Polyline : MapShapeKind.Polygon,
                [.. path.Points.Select(static point => VanBurenWorldFrame.ToMap(point.Position))], stroke, null, 1.5f))
        ];
    }

    private static List<MapShape> LinkShapes(VanBurenMapFile map)
    {
        var stroke = VanBurenWorldLegend.Color(VanBurenWorldLegend.NavPoint) with { W = 0.7f };
        var lines = new HashSet<(int From, int To)>();
        for (var from = 0; from < map.NavPoints.Count; from++)
        {
            foreach (var to in map.NavPoints[from].Links.Where(to => to >= 0 && to < map.NavPoints.Count && to != from))
            {
                lines.Add((Math.Min(from, to), Math.Max(from, to)));
            }
        }

        return
        [
            .. lines.Select(line => new MapShape(MapShapeKind.Polyline,
            [
                VanBurenWorldFrame.ToMap(map.NavPoints[line.From].Position),
                VanBurenWorldFrame.ToMap(map.NavPoints[line.To].Position)
            ], stroke))
        ];
    }

    private static string Named(string name, string otherwise)
    {
        return name.Length > 0 ? name : otherwise;
    }

    private static string Numbered(string kind, int index)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{kind} {index + 1}");
    }
}
