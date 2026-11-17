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
/// <param name="Placements">
///     One marker per <c>.ent</c> row, categorized by its <c>entities.txt</c> kind (an id-1 row as the player start).
/// </param>
/// <param name="Arrivals">One marker per arrival into the zone (<c>SetCameraStart</c>), at its feet, facing its yaw.</param>
/// <param name="Effects">
///     One marker per Level.CreateEffect call of the level script's Init that has a place, drawn or not, at its x and y.
/// </param>
internal sealed record ShadowkeyWorldMarkerSet(
    IReadOnlyList<MapMarker> Triggers,
    IReadOnlyList<MapShape> TriggerAreas,
    IReadOnlyList<MapMarker> PathPoints,
    IReadOnlyList<MapShape> PathLines,
    IReadOnlyList<MapMarker> Placements,
    IReadOnlyList<MapMarker> Arrivals,
    IReadOnlyList<MapMarker> Effects);

/// <summary>
///     Turns a Shadowkey zone's small files into structured map markers (<see cref="ShadowkeyWorldLegend" />) in the zone's
///     frame (<see cref="ShadowkeyWorldFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Placements.</b> Every <c>.ent</c> row at its raw 24.8 position (RawX, -RawY), the point the zone reader
///         places its mesh at; the three retail rows parked outside delfhide's grid and the 17 on blocked cells are placed
///         as stored. The category is the kind column of the row its id names in <c>entities.txt</c>; the label
///         (<see cref="PlacementLabel(ShadowkeyEntity, ShadowkeyEntityDef?, ShadowkeyPlacementState?)" />) is the in-game
///         name when the row's Init calls <c>SetName</c> with an id other than the creation default 14, "Unnamed"
///         (StringTable.eng, owner call O3; <see cref="ShadowkeyPlacementState.Name" />), followed by the script stem in
///         parentheses (owner card 2026-10-28, choice 5: so placements that share a name can be told apart; omitted when
///         the stem repeats the name), else the script stem (the row's script field without its directory and its
///         <c>.s</c>), else the entity's name without its <c>!</c>, else the instance name. The heading
///         (<see cref="ShadowkeyModelUnits.PlacementHeading" />, owner call O2: the one rule the entity-composite package
///         staged) is the yaw of the record's +Z (the declared mesh forward, Assumed) under <c>6r51.app</c>'s placed
///         composite (0x10073A70), projected on the ground; null for a placement pitched exactly upright. A row whose Init
///         calls <c>ShowEntity(false)</c> is <see cref="MapMarkerStates.Disabled" /> (owner call O4). It is marker data: no
///         footprint is drawn (the <c>models.txt</c> width and height columns are a collision footprint not yet modeled,
///         SK-19) and Shared draws no directional icon for a placement, so nothing on the map turns with it yet.
///     </para>
///     <para>
///         <b>Player start.</b> The id-1 rows (no mesh) are the player start (<see cref="ShadowkeyWorldLegend.PlayerStart" />):
///         the last is the pose InitLevel uses, labeled "Player start" and headed by its yaw in the camera's sense (map
///         heading a - pi/2, forward (sin a, cos a) in raw x, y; Assumed sense); the earlier ones are "Player start
///         (superseded)" and <see cref="MapMarkerStates.Disabled" />.
///     </para>
///     <para>
///         <b>Arrivals</b> (owner call O1). One marker per <c>GetPlayer().SetCameraStart</c> into the zone
///         (<see cref="ShadowkeyWorldZoneState.Arrivals" />), at its feet (x, y), headed a - pi/2 by its yaw, labeled by
///         where it comes from: "From &lt;zone&gt; (&lt;guard label&gt;)" for a level script, "From &lt;script&gt;
///         &lt;method&gt;" for a menu script.
///     </para>
///     <para>
///         <b>Triggers.</b> A <c>.zon</c> rectangle is drawn as the game tests it (2026-10-28, R15): columns [X0, X1) and rows
///         [H - Y1, H - Y0) (<see cref="ShadowkeyWorldFrame.TriggerBounds" />); its marker stands at the center with the
///         rectangle as its footprint, and the area is filled translucent below. The label is the script label the zone's
///         level script reacts to, followed by "-&gt; &lt;destination&gt;" for every zone its EnterZone handler loads
///         (<see cref="ShadowkeyWorldZoneState.Exits" />; a case-folded-only match is marked "?"). A rectangle that holds no
///         cell (never on retail) is a dot at the same center formula.
///     </para>
///     <para>
///         <b>Paths.</b> Every <c>.pth</c> point at its raw 24.8 position; the points of a path are joined in file order.
///         Retail: three UmbraKeth paths in the crypts (23, 31 and 32 points) and four "New Path" rows with no point.
///     </para>
///     <para>
///         <b>Effects</b> (<see cref="ShadowkeyWorldZoneState.Billboards" />). One marker per Level.CreateEffect call of
///         the zone's level script's Init that has a place (its x and y are decimal integers), drawn or not, at (x, -y):
///         the call's x and y are zone units in the <c>.ent</c> frame, rows not flipped (only <c>.zon</c> rows are). A
///         call the game would not draw is <see cref="MapMarkerStates.Disabled" />; the label is
///         <see cref="EffectLabel" />'s. No heading: a billboard faces the camera.
///     </para>
///     <para>
///         <b>Not placed:</b> the <c>.stn</c> lock rows (they join placements by instance name and are shown in a placement's
///         inspection), and the <c>.sta</c> leftover revision of azra's placements.
///     </para>
/// </remarks>
internal static class ShadowkeyWorldMarkers
{
    /// <summary>The fill opacity of a trigger area.</summary>
    public const float TriggerFillOpacity = 0.18f;

    /// <summary>The directory separators a script field may use (retail writes backslashes).</summary>
    private static readonly char[] ScriptSeparators = ['\\', '/'];

    /// <summary>The label of the player start marker InitLevel uses.</summary>
    public const string PlayerStartLabel = "Player start";

    /// <summary>The label of an id-1 row a later one supersedes.</summary>
    public const string SupersededStartLabel = "Player start (superseded)";

    /// <summary>Builds every marker and shape of a zone (see the type remarks).</summary>
    /// <param name="zone">The zone.</param>
    /// <param name="state">The zone's script state.</param>
    /// <param name="cancellationToken">Cancels between files.</param>
    /// <returns>The markers and shapes.</returns>
    public static ShadowkeyWorldMarkerSet Build(ShadowkeyWorldZone zone, ShadowkeyWorldZoneState state,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(state);
        var gridHeight = zone.Map?.Height ?? 0;
        var triggerColor = ShadowkeyWorldLegend.Legend.Categories[ShadowkeyWorldLegend.Trigger].Color;
        var triggers = new List<MapMarker>(zone.Triggers.Count);
        var areas = new List<MapShape>(zone.Triggers.Count);
        for (var index = 0; index < zone.Triggers.Count; index++)
        {
            var trigger = zone.Triggers[index];
            var id = ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.TriggerFamily, index);
            var label = TriggerLabel(trigger, index, state.ExitsOf(index));
            var center = TriggerCenter(trigger, gridHeight);
            if (ShadowkeyWorldFrame.TriggerBounds(trigger, gridHeight) is { } bounds)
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
            var id = ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.PlacementFamily, index);
            var position = ShadowkeyWorldFrame.FromRaw(row.RawX, row.RawY);
            if (row.EntityId == 1)
            {
                var used = state.Start.EntityRow == index;
                placements.Add(new MapMarker(id, position, used ? PlayerStartLabel : SupersededStartLabel,
                    ShadowkeyWorldLegend.PlayerStart,
                    heading: Math.Tau * row.Angle2 / ShadowkeyModelUnits.AngleUnitsPerTurn - Math.PI / 2,
                    flags: used ? MapMarkerStates.None : MapMarkerStates.Disabled));
                continue;
            }

            var placement = index < state.Placements.Count ? state.Placements[index] : null;
            var label = PlacementLabel(row, resolution.Entity, placement);
            placements.Add(new MapMarker(id, position, label, ShadowkeyWorldLegend.Category(resolution.Entity?.Kind),
                heading: ShadowkeyModelUnits.PlacementHeading(row),
                flags: placement is { Hidden: true } ? MapMarkerStates.Disabled : MapMarkerStates.None));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var arrivals = new List<MapMarker>(state.Arrivals.Count);
        for (var index = 0; index < state.Arrivals.Count; index++)
        {
            var arrival = state.Arrivals[index];
            arrivals.Add(new MapMarker(ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.ArrivalFamily, index),
                ShadowkeyWorldFrame.FromRaw(arrival.X, arrival.Y), ArrivalLabel(arrival), ShadowkeyWorldLegend.Arrival,
                heading: arrival.MapHeading));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var effects = new List<MapMarker>(state.Billboards.Count);
        foreach (var billboard in state.Billboards)
        {
            var call = billboard.Call;
            if (!call.HasPlace)
            {
                continue;
            }

            effects.Add(new MapMarker(ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.EffectFamily, call.Ordinal),
                ShadowkeyWorldFrame.FromRaw(call.X, call.Y), EffectLabel(call), ShadowkeyWorldLegend.Effect,
                flags: billboard.IsDrawn ? MapMarkerStates.None : MapMarkerStates.Disabled));
        }

        return new ShadowkeyWorldMarkerSet(triggers, areas, points, lines, placements, arrivals, effects);
    }

    /// <summary>
    ///     An effect's label: "Effect N (sprites F to L)", N its ordinal plus 1; "Effect N (sprite F)" for one frame (Last
    ///     equal to or below First); "Effect N (line L)" when its first or last argument is not read as a decimal integer.
    /// </summary>
    /// <param name="call">The Level.CreateEffect call.</param>
    /// <returns>The label.</returns>
    public static string EffectLabel(ShadowkeyEffectCall call)
    {
        ArgumentNullException.ThrowIfNull(call);
        var culture = CultureInfo.InvariantCulture;
        var number = call.Ordinal + 1;
        if (!call.HasFrames)
        {
            return string.Create(culture, $"Effect {number} (line {call.Line})");
        }

        return call.Last > call.First
            ? string.Create(culture, $"Effect {number} (sprites {call.First} to {call.Last})")
            : string.Create(culture, $"Effect {number} (sprite {call.First})");
    }

    /// <summary>
    ///     The map point at a trigger's center in the game's frame (<see cref="ShadowkeyWorldFrame.TriggerBounds" />):
    ///     ((X0 + X1) x 128, -((H - Y1) + (H - Y0)) x 128).
    /// </summary>
    /// <param name="trigger">The trigger.</param>
    /// <param name="gridHeight">The zone grid's height H in tiles.</param>
    /// <returns>The point.</returns>
    public static MapPoint TriggerCenter(ShadowkeyTriggerZone trigger, int gridHeight)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        const double half = ShadowkeyWorldFrame.UnitsPerTile / 2.0;
        return new MapPoint((trigger.X0 + trigger.X1) * half,
            -(2.0 * gridHeight - trigger.Y1 - trigger.Y0) * half);
    }

    /// <summary>A trigger's label: its script label (or its row when empty), then each zone its handler loads.</summary>
    /// <param name="trigger">The trigger.</param>
    /// <param name="index">The row's ordinal.</param>
    /// <param name="exits">The loads its label reaches.</param>
    /// <returns>The label.</returns>
    public static string TriggerLabel(ShadowkeyTriggerZone trigger, int index, IReadOnlyList<ShadowkeyWorldExit> exits)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        ArgumentNullException.ThrowIfNull(exits);
        var label = trigger.Name.Length > 0
            ? trigger.Name
            : string.Create(CultureInfo.InvariantCulture, $"Trigger {index}");
        if (exits.Count == 0)
        {
            return label;
        }

        return label + " -> " + string.Join(", ", exits.Select(static exit =>
            exit.Load.Destination + (exit.Match == ShadowkeyLabelMatch.CaseFoldedOnly ? " ?" : string.Empty)));
    }

    /// <summary>
    ///     An arrival's label: "From &lt;zone&gt; (&lt;guard label&gt;)" for a level script (no directory), else "From
    ///     &lt;script&gt; &lt;method&gt;".
    /// </summary>
    /// <param name="arrival">The arrival.</param>
    /// <returns>The label.</returns>
    public static string ArrivalLabel(ShadowkeyArrival arrival)
    {
        ArgumentNullException.ThrowIfNull(arrival);
        var script = arrival.SourceScript;
        if (script.IndexOfAny(ScriptSeparators) < 0)
        {
            var stem = script.EndsWith(".s", StringComparison.OrdinalIgnoreCase) ? script[..^2] : script;
            return arrival.GuardLabel is { } guard ? "From " + stem + " (" + guard + ")" : "From " + stem;
        }

        return "From " + script + " " + arrival.Method;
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
        if (ScriptStem(row.Script) is { } script)
        {
            return script;
        }

        if (definition is not null && definition.Name.TrimStart('!') is { Length: > 0 } entity)
        {
            return entity;
        }

        return row.Name.Length > 0
            ? row.Name
            : string.Create(CultureInfo.InvariantCulture, $"entity {row.EntityId}");
    }

    /// <summary>
    ///     A script field's file name as stored: after its last <c>\</c> or <c>/</c>, without a trailing <c>.s</c> (any
    ///     case) when more remains; null when nothing remains. Not case-folded (the field's spelling, not the file's).
    /// </summary>
    /// <param name="field">The <c>.ent</c> script field.</param>
    /// <returns>The stem, or null.</returns>
    public static string? ScriptStem(string field)
    {
        ArgumentNullException.ThrowIfNull(field);
        var name = field[(field.LastIndexOfAny(ScriptSeparators) + 1)..];
        if (name.EndsWith(".s", StringComparison.OrdinalIgnoreCase) && name.Length > 2)
        {
            name = name[..^2];
        }

        return name.Length > 0 ? name : null;
    }

    /// <summary>
    ///     The label a placement is shown by on the map, in its hover text and as its 2D and 3D inspection title: its
    ///     in-game name when its Init calls SetName with an id other than the creation default
    ///     (<see cref="ShadowkeyPlacementState.DefaultNameId" />, "Unnamed") and the name is not empty, followed by its
    ///     script stem (<see cref="ScriptStem" />) in parentheses unless the stem repeats the name (ignoring case); else
    ///     <see cref="PlacementLabel(ShadowkeyEntity, ShadowkeyEntityDef?)" />.
    /// </summary>
    /// <param name="row">The <c>.ent</c> row.</param>
    /// <param name="definition">The <c>entities.txt</c> row its id names, or null.</param>
    /// <param name="state">The row's script state, or null.</param>
    /// <returns>The label.</returns>
    public static string PlacementLabel(ShadowkeyEntity row, ShadowkeyEntityDef? definition,
        ShadowkeyPlacementState? state)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (state is not { IsNamed: true } || state.NameId == ShadowkeyPlacementState.DefaultNameId ||
            state.Name is not { Length: > 0 } name)
        {
            return PlacementLabel(row, definition);
        }

        return ScriptStem(row.Script) is { } stem && !string.Equals(stem, name, StringComparison.OrdinalIgnoreCase)
            ? name + " (" + stem + ")"
            : name;
    }
}
