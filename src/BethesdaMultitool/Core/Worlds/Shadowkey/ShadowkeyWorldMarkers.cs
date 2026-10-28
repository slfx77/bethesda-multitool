using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Shadowkey;

/// <summary>The markers and shapes of one Shadowkey zone map, by layer.</summary>
/// <param name="Triggers">One marker per <c>.zon</c> rectangle, at its center, with the rectangle as its footprint.</param>
/// <param name="TriggerAreas">The rectangles as translucent filled polygons, drawn under the markers.</param>
/// <param name="PathPoints">One marker per <c>.pth</c> point.</param>
/// <param name="PathLines">One polyline per path of two or more points.</param>
/// <param name="Placements">One marker per <c>.ent</c> row, categorized by its <c>entities.txt</c> kind.</param>
internal sealed record ShadowkeyWorldMarkerSet(
    IReadOnlyList<MapMarker> Triggers,
    IReadOnlyList<MapShape> TriggerAreas,
    IReadOnlyList<MapMarker> PathPoints,
    IReadOnlyList<MapShape> PathLines,
    IReadOnlyList<MapMarker> Placements);

/// <summary>
///     Turns a Shadowkey zone's small files into structured map markers (<see cref="ShadowkeyWorldLegend" />) in the zone's
///     frame (<see cref="ShadowkeyWorldFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Placements.</b> Every <c>.ent</c> row at its raw 24.8 position (RawX, -RawY), the point the zone reader
///         places its mesh at; the three retail rows parked outside delfhide's grid and the 17 on blocked cells are placed
///         as stored. The category is the kind column of the row its id names in <c>entities.txt</c>; the label is the
///         row's script field without its directory and its <c>.s</c> (the script the game runs for the instance), else the
///         entity's name without its <c>!</c>, else the instance name. The heading
///         (<see cref="ShadowkeyModelUnits.PlacementHeading" />) is the yaw of the record's +Z (the declared mesh forward,
///         Assumed) under <c>6r51.app</c>'s placed composite (0x10073A70), projected on the ground; null for a placement
///         pitched exactly upright and for an id-1 row (the camera start, no mesh). It is marker data: no footprint is
///         drawn (the <c>models.txt</c> width and height columns are a collision footprint not yet modeled, SK-19) and
///         Shared draws no directional icon for a placement, so nothing on the map turns with it yet.
///     </para>
///     <para>
///         <b>Triggers.</b> A <c>.zon</c> rectangle spans whole tiles X0 to X1 and Y0 to Y1, inclusive; its marker stands at
///         the center with the rectangle as its footprint, and the area is filled translucent below. The label is the script
///         label the zone's <c>.s</c> reacts to. A degenerate rectangle (never on retail) is a dot at the same center
///         formula.
///     </para>
///     <para>
///         <b>Paths.</b> Every <c>.pth</c> point at its raw 24.8 position; the points of a path are joined in file order.
///         Retail: three UmbraKeth paths in the crypts (23, 31 and 32 points) and four "New Path" rows with no point.
///     </para>
///     <para>
///         <b>Not placed:</b> a start pose (the zone's id-1 <c>.ent</c> rows are the camera start InitLevel reads,
///         0x10025C64: they keep their dots, labeled as stored; the start pose itself, and the scripts'
///         <c>SetCameraStart</c> per arrival, are the script-state lane's), the <c>.stn</c> lock rows (they join
///         placements by instance name and are shown in a placement's
///         inspection), and the <c>.sta</c> leftover revision of azra's placements.
///     </para>
/// </remarks>
internal static class ShadowkeyWorldMarkers
{
    /// <summary>The fill opacity of a trigger area.</summary>
    public const float TriggerFillOpacity = 0.18f;

    /// <summary>The directory separators a script field may use (retail writes backslashes).</summary>
    private static readonly char[] ScriptSeparators = ['\\', '/'];

    /// <summary>Builds every marker and shape of a zone (see the type remarks).</summary>
    /// <param name="zone">The zone.</param>
    /// <param name="cancellationToken">Cancels between files.</param>
    /// <returns>The markers and shapes.</returns>
    public static ShadowkeyWorldMarkerSet Build(ShadowkeyWorldZone zone, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var triggerColor = ShadowkeyWorldLegend.Legend.Categories[ShadowkeyWorldLegend.Trigger].Color;
        var triggers = new List<MapMarker>(zone.Triggers.Count);
        var areas = new List<MapShape>(zone.Triggers.Count);
        for (var index = 0; index < zone.Triggers.Count; index++)
        {
            var trigger = zone.Triggers[index];
            var id = ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.TriggerFamily, index);
            var label = TriggerLabel(trigger, index);
            var center = TriggerCenter(trigger);
            if (ShadowkeyWorldFrame.TriggerBounds(trigger) is { } bounds)
            {
                var footprint = new MapMarkerFootprint(-bounds.Width / 2, -bounds.Height / 2, bounds.Width / 2,
                    bounds.Height / 2);
                triggers.Add(new MapMarker(id, center, label, ShadowkeyWorldLegend.Trigger, footprint: footprint));
                areas.Add(new MapShape(MapShapeKind.Polygon,
                [
                    new MapPoint(bounds.X, bounds.Y), new MapPoint(bounds.X + bounds.Width, bounds.Y),
                    new MapPoint(bounds.X + bounds.Width, bounds.Y + bounds.Height),
                    new MapPoint(bounds.X, bounds.Y + bounds.Height)
                ], triggerColor with { W = 0.9f }, triggerColor with { W = TriggerFillOpacity }));
            }
            else
            {
                triggers.Add(new MapMarker(id, center, label, ShadowkeyWorldLegend.Trigger));
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var pathColor = ShadowkeyWorldLegend.Legend.Categories[ShadowkeyWorldLegend.PathPoint].Color with { W = 0.8f };
        var points = new List<MapMarker>();
        var lines = new List<MapShape>();
        for (var path = 0; path < zone.Paths.Count; path++)
        {
            var row = zone.Paths[path];
            var line = new List<MapPoint>(row.Points.Count);
            for (var point = 0; point < row.Points.Count; point++)
            {
                var position = ShadowkeyWorldFrame.FromRaw(row.Points[point].RawX, row.Points[point].RawY);
                line.Add(position);
                points.Add(new MapMarker(ShadowkeyWorldLegend.PathElement(path, point), position,
                    string.Create(CultureInfo.InvariantCulture, $"{row.Name} {point}"),
                    ShadowkeyWorldLegend.PathPoint));
            }

            if (line.Count >= 2)
            {
                lines.Add(new MapShape(MapShapeKind.Polyline, line, pathColor, strokeWidth: 2));
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var placements = new List<MapMarker>(zone.Placements.Count);
        for (var index = 0; index < zone.Placements.Count; index++)
        {
            var row = zone.Placements[index];
            var resolution = zone.Resolutions[index];
            placements.Add(new MapMarker(ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.PlacementFamily, index),
                ShadowkeyWorldFrame.FromRaw(row.RawX, row.RawY), PlacementLabel(row, resolution.Entity),
                ShadowkeyWorldLegend.Category(resolution.Entity?.Kind),
                heading: row.EntityId == 1 ? null : ShadowkeyModelUnits.PlacementHeading(row)));
        }

        return new ShadowkeyWorldMarkerSet(triggers, areas, points, lines, placements);
    }

    /// <summary>The map point at a trigger's center: ((X0 + X1 + 1) x 128, -(Y0 + Y1 + 1) x 128).</summary>
    /// <param name="trigger">The trigger.</param>
    /// <returns>The point.</returns>
    public static MapPoint TriggerCenter(ShadowkeyTriggerZone trigger)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        const double half = ShadowkeyWorldFrame.UnitsPerTile / 2.0;
        return new MapPoint((trigger.X0 + trigger.X1 + 1) * half, -(trigger.Y0 + trigger.Y1 + 1) * half);
    }

    /// <summary>A trigger's label: its script label, or its row when the label is empty.</summary>
    /// <param name="trigger">The trigger.</param>
    /// <param name="index">The row's ordinal.</param>
    /// <returns>The label.</returns>
    public static string TriggerLabel(ShadowkeyTriggerZone trigger, int index)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        return trigger.Name.Length > 0
            ? trigger.Name
            : string.Create(CultureInfo.InvariantCulture, $"Trigger {index}");
    }

    /// <summary>
    ///     A placement's label: its script field without its directory and <c>.s</c>, else the entity's name without its
    ///     <c>!</c>, else its instance name, else its entity id.
    /// </summary>
    /// <param name="row">The <c>.ent</c> row.</param>
    /// <param name="definition">The <c>entities.txt</c> row its id names, or null.</param>
    /// <returns>The label.</returns>
    public static string PlacementLabel(ShadowkeyEntity row, ShadowkeyEntityDef? definition)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Script.Length > 0)
        {
            var name = row.Script[(row.Script.LastIndexOfAny(ScriptSeparators) + 1)..];
            if (name.EndsWith(".s", StringComparison.OrdinalIgnoreCase) && name.Length > 2)
            {
                name = name[..^2];
            }

            if (name.Length > 0)
            {
                return name;
            }
        }

        if (definition is not null && definition.Name.TrimStart('!') is { Length: > 0 } entity)
        {
            return entity;
        }

        return row.Name.Length > 0
            ? row.Name
            : string.Create(CultureInfo.InvariantCulture, $"entity {row.EntityId}");
    }
}
