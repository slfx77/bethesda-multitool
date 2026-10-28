using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Shadowkey;

/// <summary>
///     What the world viewer's Inspection panel shows for a Shadowkey map marker or scene element, and the presentations
///     that carry it (slice S6).
/// </summary>
/// <remarks>
///     <para>
///         <b>Markers.</b> The title is the marker's label (its category when it has none); the properties, read back from
///         the marker's row through its element identity (<see cref="ShadowkeyWorldLegend.TryDecode" />), are the legend
///         category, the position in tiles and as the file stores it (24.8 fixed point, so mesh units), the grid cell and
///         whether it is solid, the source row and the record Explore's records list shows for it (<c>SENT</c>,
///         <c>STRG</c>, <see cref="ShadowkeyRecordSource" />), what the row names (instance name, script, the
///         <c>entities.txt</c> row and its kind, the model slot and whether the zone loads it, the yaw, the angles the zone
///         reader does not apply, the scale, the <c>.stn</c> lock conditions joined by instance name; a trigger's label and
///         tiles; a path's name and point) and the element identity. Property names are English, as the World tab's are.
///     </para>
///     <para>
///         <b>Scene.</b> A Shadowkey scene places one element, the zone's composed geometry
///         (<see cref="ShadowkeyWorldLegend.GeometryElement" />), described by its grid file, how its tiles are drawn (textured
///         as 6r51.app draws them, the light per triangle), its light and faces, its resident placements, what is not
///         established about it (the placement mirror, the walk rule), the screen background its document declares (the
///         black frame clear,
///         <see cref="ShadowkeyWorldSceneBuilder.FrameClear" />) and where the scene opened; any other identity (a map
///         marker carried over from 2D) has no scene element and no description.
///     </para>
/// </remarks>
internal static class ShadowkeyWorldInspection
{
    /// <summary>The category the composed geometry is described under.</summary>
    public const string GeometryCategory = "Zone geometry";

    /// <summary>How the scene's tiles are drawn.</summary>
    public const string TileTexturing =
        "textured as 6r51.app draws them: each face's own .sur row (a wall the neighbor's band slot), generated " +
        "texture coordinates and the corner nudges; the light drawn per triangle at the .zlu row of its centroid (the " +
        "game draws a scanline span at one row unless its end lights differ by more than 8 rows, so its rows follow the " +
        "view)";

    /// <summary>How the scene's light is drawn.</summary>
    public const string Light =
        "the cell corner lights at zero view distance: no fog, no depth falloff, no player light";

    /// <summary>Which faces the scene draws.</summary>
    public const string Faces =
        "the static union of the faces 6r51.app picks by eye height and camera side, each single-sided; the ceiling " +
        "tops of open cells in the layer sets 'Ceiling tops over rooms' and 'Ceiling tops over sky cells', on by " +
        "default, so a walk eye higher above a cell's floor than its ceiling sees the cell's top as a cap textured like " +
        "the ground (whether the game's own eye, camera +0x224, ever stands that high is not read)";

    /// <summary>What is known of the placement map's mirror.</summary>
    public const string PlacementMirror =
        "read from 6r51.app (0x10073A70): the record is drawn mirrored in x under a proper camera; the zone reader's " +
        "documents show it so (375 of 380 thin doors in their doorways, 19 without the mirror)";

    /// <summary>How the scene is walked.</summary>
    public const string Walk = "on the shown geometry (no walk rule of 6r51.app has been read)";

    /// <summary>
    ///     The map presentation of an entry: its document, the materialized marker bridge the host would build itself, and
    ///     the marker descriptions over that bridge.
    /// </summary>
    /// <param name="entry">The entry, which offers a map.</param>
    /// <param name="map">The entry's map (<see cref="ShadowkeyWorldMapBuilder" />).</param>
    /// <returns>The presentation.</returns>
    public static WorldMapPresentation MapPresentation(WorldEntry entry, ShadowkeyWorldMapResult map)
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
            Describe = target => DescribeTarget(map.Zone, document, elements, markers, target)
        };
    }

    /// <summary>The scene presentation of an entry, describing its one geometry element.</summary>
    /// <param name="entry">The entry, which offers a scene.</param>
    /// <param name="scene">The entry's scene (<see cref="ShadowkeyWorldSceneBuilder" />).</param>
    /// <returns>The presentation.</returns>
    public static WorldScenePresentation ScenePresentation(WorldEntry entry, ShadowkeyWorldSceneResult scene)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(scene);
        return new WorldScenePresentation(entry, scene.Document)
        {
            DescribeElement = element => DescribeSceneElement(entry, scene, element)
        };
    }

    /// <summary>A marker's inspection details (see the type remarks).</summary>
    /// <param name="zone">The zone the map was built from.</param>
    /// <param name="document">The map document holding the marker.</param>
    /// <param name="marker">The marker.</param>
    /// <returns>The details.</returns>
    public static MapInspectionDetails DescribeMarker(ShadowkeyWorldZone zone, MapDocument document, MapMarker marker)
    {
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(document);
        var categories = document.Legend.Categories;
        var category = marker.CategoryIndex >= 0 && marker.CategoryIndex < categories.Count
            ? categories[marker.CategoryIndex].Label
            : null;
        var properties = new List<KeyValuePair<string, string>>(14);
        if (category is not null)
        {
            properties.Add(Property("Category", category));
        }

        if (ShadowkeyWorldLegend.TryDecode(marker.Id, out var family, out var ordinal))
        {
            switch (family)
            {
                case ShadowkeyWorldLegend.PlacementFamily when ordinal < zone.Placements.Count:
                    AddPlacement(properties, zone, (int)ordinal);
                    break;
                case ShadowkeyWorldLegend.TriggerFamily when ordinal < zone.Triggers.Count:
                    AddTrigger(properties, zone, (int)ordinal);
                    break;
                case ShadowkeyWorldLegend.PathFamily:
                    AddPathPoint(properties, zone, ordinal);
                    break;
                default:
                    // A row past its file: no row to read.
                    break;
            }
        }

        properties.Add(Property("Element ID", ElementId(marker.Id)));
        var title = marker.Label.Length > 0 ? marker.Label : category ?? "Marker";
        return new MapInspectionDetails(title, properties);
    }

    /// <summary>A scene element's inspection details, or null for an identity the scene does not place.</summary>
    /// <param name="entry">The entry the scene belongs to.</param>
    /// <param name="scene">The scene.</param>
    /// <param name="elementId">The element identity.</param>
    /// <returns>The geometry's details, or null.</returns>
    public static MapInspectionDetails? DescribeSceneElement(WorldEntry entry, ShadowkeyWorldSceneResult scene,
        ulong elementId)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(scene);
        if (elementId != ShadowkeyWorldLegend.GeometryElement)
        {
            return null;
        }

        var zone = scene.Zone;
        var properties = new List<KeyValuePair<string, string>>(11)
        {
            Property("Category", GeometryCategory),
            Property("Zone file", zone.GridFileName ?? zone.Stem),
            Property("Tiles", TileTexturing),
            Property("Light", Light),
            Property("Faces", Faces),
            Property("Placements", string.Create(CultureInfo.InvariantCulture,
                $"{zone.ResidentPlacements} of {zone.Placements.Count} resolve to a model the zone loads; the rest stay native rows")),
            Property("Placement mirror", PlacementMirror),
            Property("Walk", Walk),
            Property("Background", ClassicSolidScreenBackground.InspectionText(scene.Document.ScreenBackground)),
            Property("Opens at", scene.Start.Describe()),
            Property("Element ID", ElementId(elementId))
        };
        return new MapInspectionDetails(entry.Label, properties);
    }

    /// <summary>Describes a map occurrence through the presentation's bridge.</summary>
    /// <exception cref="ArgumentException">The occurrence is not a marker of this map.</exception>
    private static MapInspectionDetails DescribeTarget(ShadowkeyWorldZone zone, MapDocument document,
        MaterializedMarkerTargets elements, Dictionary<ulong, MapMarker> markers, InspectionTarget target)
    {
        if (elements.TryGetElementId(target, out var id) && markers.TryGetValue(id, out var marker))
        {
            return DescribeMarker(zone, document, marker);
        }

        throw new ArgumentException("The occurrence is not a marker of this Shadowkey zone map.", nameof(target));
    }

    /// <summary>The properties an <c>.ent</c> row gives (see the type remarks).</summary>
    private static void AddPlacement(List<KeyValuePair<string, string>> properties, ShadowkeyWorldZone zone, int index)
    {
        var culture = CultureInfo.InvariantCulture;
        var row = zone.Placements[index];
        var resolution = zone.Resolutions[index];
        properties.Add(Property("Tile position (x, y, height)",
            Number(row.TileX) + ", " + Number(row.TileY) + ", " + Number(row.TileZ)));
        properties.Add(Property("Raw position (24.8)", string.Create(culture, $"{row.RawX}, {row.RawY}, {row.RawZ}")));
        properties.Add(Property("Grid cell (column, row)", Cell(zone, row.TileX, row.TileY)));
        properties.Add(Property("Source", string.Create(culture, $"{zone.Stem}.ent row {index}")));
        properties.Add(Property("Record", EntityRecord(zone.Stem, index)));
        if (row.Name.Length > 0)
        {
            properties.Add(Property("Instance name", row.Name));
        }

        if (row.Script.Length > 0)
        {
            properties.Add(Property("Script", row.Script));
        }

        properties.Add(Property("Entity", Entity(resolution.EntityId, resolution.Entity)));
        if (resolution.Entity is { } definition)
        {
            properties.Add(Property("Model", Model(definition.ModelIndex, resolution)));
        }

        if (row.EntityId == 1)
        {
            properties.Add(Property("Camera start", "InitLevel 0x10025C64 writes this row into the camera: not an entity"));
        }

        properties.Add(Property("Yaw (Angle2)", string.Create(culture,
            $"{row.Angle2} ({Number(row.Angle2 * 360.0 / ShadowkeyModelUnits.AngleUnitsPerTurn)} degrees at 65,536 a turn)")));
        if (row.Angle0 != 0 || row.Angle1 != 0)
        {
            properties.Add(Property("Pitch (Angle0), roll (Angle1)", string.Create(culture,
                $"{row.Angle0}, {row.Angle1} (applied: E = Ry(Angle2 + 0x8000) Rx(Angle0) Rz(-Angle1), 6r51.app 0x10073A70)")));
        }

        if (row.EntityId != 1)
        {
            properties.Add(Property("Heading", ShadowkeyModelUnits.PlacementHeading(row) is { } heading
                ? string.Create(culture,
                    $"{Number(heading * 180.0 / Math.PI)} degrees from map +X (the record's +Z, the mesh forward Assumed)")
                : "none (pitched upright)"));
            properties.Add(Property("Drawn origin height", string.Create(culture,
                $"{unchecked((short)row.RawZ) - ShadowkeyModelUnits.PlacedOriginDrop} (the mesh drawer's -64, 0x10057190)")));
        }

        if (resolution.Entity?.Kind is 2 or 7 && SettleHeight(zone, row) is { } settle)
        {
            properties.Add(Property("Mob settle height", settle));
        }

        properties.Add(Property("Scale", string.Create(culture, $"{Number(row.Scale)} (raw {row.RawScale})")));
        var locks = zone.Locks.Where(entry => string.Equals(entry.EntityName, row.Name, StringComparison.OrdinalIgnoreCase))
            .Select(static entry => entry.Condition).ToList();
        if (locks.Count > 0)
        {
            properties.Add(Property("Lock (.stn)", string.Join(", ", locks)));
        }
    }

    /// <summary>
    ///     The height a kind-2 or kind-7 mob's move clamp keeps it at, floor + 128 (0x10001690, applied only while the mob
    ///     moves), with whether the row is stored there; null off the grid.
    /// </summary>
    private static string? SettleHeight(ShadowkeyWorldZone zone, ShadowkeyEntity row)
    {
        if (zone.Map is not { } map || zone.Prototypes is not { } prototypes)
        {
            return null;
        }

        var column = row.RawX >> 8;
        var line = row.RawY >> 8;
        if (column < 0 || line < 0 || column >= map.Width || line >= map.Height)
        {
            return null;
        }

        var cell = map.Cell(column, line);
        if (cell.PrototypeIndex >= prototypes.Count)
        {
            return null;
        }

        var settle = ShadowkeyFloorQuery.Floor(cell, prototypes.Records[cell.PrototypeIndex], row.RawX, row.RawY) + 128;
        var stored = unchecked((short)row.RawZ) == settle ? "yes" : "no";
        var deck = (cell.Flags2 & 0x02) != 0 ? "; deck cells not modeled" : string.Empty;
        return string.Create(CultureInfo.InvariantCulture,
            $"{settle} (the move clamp's target 0x10001690, the floor 0x1001BD50 + 128, applied only while the mob moves; " +
            $"stored at it: {stored}{deck})");
    }

    /// <summary>The properties a <c>.zon</c> row gives.</summary>
    private static void AddTrigger(List<KeyValuePair<string, string>> properties, ShadowkeyWorldZone zone, int index)
    {
        var culture = CultureInfo.InvariantCulture;
        var row = zone.Triggers[index];
        properties.Add(Property("Label", row.Name));
        properties.Add(Property("Tiles (x, y)", string.Create(culture,
            $"{row.X0} to {row.X1}, {row.Y0} to {row.Y1} ({row.Width} x {row.Height} tiles)")));
        properties.Add(Property("Source", string.Create(culture, $"{zone.Stem}.zon row {index}")));
        properties.Add(Property("Record", TriggerRecord(zone.Stem, index)));
    }

    /// <summary>The properties a <c>.pth</c> point gives.</summary>
    private static void AddPathPoint(List<KeyValuePair<string, string>> properties, ShadowkeyWorldZone zone,
        long ordinal)
    {
        var culture = CultureInfo.InvariantCulture;
        var (path, point) = ShadowkeyWorldLegend.SplitPath(ordinal);
        if (path >= zone.Paths.Count || point >= zone.Paths[path].Points.Count)
        {
            return;
        }

        var row = zone.Paths[path];
        var position = row.Points[point];
        properties.Add(Property("Path", string.Create(culture, $"{row.Name} ({row.Points.Count} points)")));
        properties.Add(Property("Tile position (x, y)", Number(position.TileX) + ", " + Number(position.TileY)));
        properties.Add(Property("Raw position (24.8)", string.Create(culture, $"{position.RawX}, {position.RawY}")));
        properties.Add(Property("Grid cell (column, row)", Cell(zone, position.TileX, position.TileY)));
        properties.Add(Property("Source", string.Create(culture, $"{zone.Stem}.pth path {path}, point {point}")));
    }

    /// <summary>The cell under a tile position and whether it is solid, or that the position is off the grid.</summary>
    private static string Cell(ShadowkeyWorldZone zone, float tileX, float tileY)
    {
        if (zone.Map is not { } map ||
            !ShadowkeyWorldFrame.TryGetCell(ShadowkeyWorldFrame.FromTile(tileX, tileY), map.Width, map.Height,
                out var column, out var row))
        {
            return "outside the grid";
        }

        var state = map.IsBlocked(column, row) ? "solid" : "open";
        return string.Create(CultureInfo.InvariantCulture, $"{column}, {row} ({state})");
    }

    /// <summary>The <c>entities.txt</c> row an id names, or that it names none.</summary>
    private static string Entity(uint id, ShadowkeyEntityDef? definition)
    {
        if (definition is null)
        {
            return string.Create(CultureInfo.InvariantCulture, $"id {id}, which entities.txt does not hold");
        }

        var kind = ShadowkeyWorldLegend.KindName(definition.Kind) is { } name
            ? string.Create(CultureInfo.InvariantCulture, $"kind {definition.Kind}, {name}")
            : string.Create(CultureInfo.InvariantCulture, $"kind {definition.Kind}");
        return string.Create(CultureInfo.InvariantCulture, $"id {id}: {definition.Name} ({kind})");
    }

    /// <summary>The model slot an entity names, its file and whether the zone's model list loads it.</summary>
    private static string Model(int slot, ShadowkeyModelResolution resolution)
    {
        if (resolution.Model is not { } model)
        {
            return string.Create(CultureInfo.InvariantCulture, $"slot {slot}, which the zone's model list does not reach");
        }

        var state = resolution.IsResident ? "loaded by the zone" : "not loaded by the zone";
        return string.Create(CultureInfo.InvariantCulture, $"slot {slot}, {model.File} ({state})");
    }

    /// <summary>The <c>SENT</c> record of an <c>.ent</c> row, or none past the FormID budget.</summary>
    private static string EntityRecord(string stem, int index)
    {
        return index < (1 << ShadowkeyRecordSource.EntityIndexBits)
            ? string.Create(CultureInfo.InvariantCulture,
                $"{ShadowkeyRecordSource.EntityRecordType} 0x{ShadowkeyRecordSource.EntityFormId(stem, index):X8}")
            : ShadowkeyRecordSource.EntityRecordType + " none (the row is past the FormID budget)";
    }

    /// <summary>The <c>STRG</c> record of a <c>.zon</c> row, or none past the FormID budget.</summary>
    private static string TriggerRecord(string stem, int index)
    {
        return index < (1 << ShadowkeyRecordSource.ZoneTableIndexBits)
            ? string.Create(CultureInfo.InvariantCulture,
                $"{ShadowkeyRecordSource.TriggerRecordType} 0x{ShadowkeyRecordSource.TriggerFormId(stem, index):X8}")
            : ShadowkeyRecordSource.TriggerRecordType + " none (the row is past the FormID budget)";
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }

    /// <summary>A coordinate, without trailing zeros.</summary>
    private static string Number(double value)
    {
        return value.ToString("0.###", CultureInfo.InvariantCulture);
    }

    /// <summary>An element identity as the World tab prints a FormID: hexadecimal, all digits.</summary>
    private static string ElementId(ulong id)
    {
        return "0x" + id.ToString("X16", CultureInfo.InvariantCulture);
    }
}
