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
///         Since 2026-10-28 a placement also shows its script state (<see cref="ShadowkeyPlacementState" />: whether its
///         script loads, its in-game name, skin, scale, model, frame, whether Init hides it, the Init calls read but not
///         applied, or for an id-1 row the player start), a trigger the cells the game tests and the loads its label reaches,
///         and an arrival its source, guards, feet, eye and yaw (docs/formats/shadowkey-6r51-script-state-20261028.md).
///     </para>
///     <para>
///         <b>Scene.</b> A Shadowkey scene places the zone's geometry (<see cref="ShadowkeyWorldLegend.GeometryElement" />),
///         described by its grid file, how its tiles are drawn (textured as 6r51.app draws them; the light per triangle, or,
///         while the source draws palette light programs, the vertex light of <see cref="PaletteLitLight" />), its
///         light and faces, its placements, the placement mirror, the walk, the screen background its document declares (the
///         black frame clear, <see cref="ShadowkeyWorldSceneBuilder.FrameClear" />) and where the scene opened; and one
///         instance per created placement, carrying the placement's marker identity, described as its marker is (category
///         "Placement"). Any other identity (a trigger, path or arrival marker carried over from 2D) has no scene element and
///         no description.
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

    /// <summary>
    ///     How the scene's tiles are drawn while the source draws the vertex light program (a palette light publisher is
    ///     attached: Explore &gt; Maps and the classic capture).
    /// </summary>
    public const string PaletteLitTileTexturing =
        "textured as 6r51.app draws them: each face's own .sur row (a wall the neighbor's band slot), generated " +
        "texture coordinates and the corner nudges; each texture drawn by a Shared palette light program through the " +
        ".zlu (unless the zone's terrain row names a fallback to the per-triangle light-row images)";

    /// <summary>How the scene's light is drawn while the source draws the vertex light program.</summary>
    public const string PaletteLitLight =
        "6r51.app's vertex light: the stored cell light minus half the view depth plus the player light by Chebyshev " +
        "cell distance (camera +0x228 in its default state, Assumed), clamped once to [0x400, 0x3F00], row (L >> 8) + " +
        "k, interpolated per pixel (the game draws a shallow span at one row: read, not emulated), and the .zfg fog per " +
        "pixel by view depth; not drawn: the texel mask by depth, the far rasterizers' affine spans, entity flicker, " +
        "the full-bright and quarter-light states, the placed meshes' light and fog";

    /// <summary>The category a placed row's scene instance is described under.</summary>
    public const string PlacementCategory = "Placement";

    /// <summary>Which faces the scene draws (review D-6: the game's eye is read, 650 above the feet).</summary>
    public const string Faces =
        "the static union of the faces 6r51.app picks by eye height and camera side, each single-sided; the ceiling " +
        "tops of open cells in the layer sets 'Ceiling tops over rooms' and 'Ceiling tops over sky cells', on by " +
        "default, so an eye higher above a cell's floor than its ceiling sees the cell's top as a cap textured like " +
        "the ground; the game's standing eye, camera +0x224, is the feet plus 650 (world+0x1A, 0x1001F6F0), and 747 " +
        "roof and 798 sky-lid faces sit less than 650 above their cell's highest floor corner (1,151 and 1,083 at " +
        "BMT's former 819.3)";

    /// <summary>What is known of the placement map's mirror.</summary>
    public const string PlacementMirror =
        "read from 6r51.app (0x10073A70): the record is drawn mirrored in x under a proper camera; the zone reader's " +
        "documents show it so (375 of 380 thin doors in their doorways, 19 without the mirror)";

    /// <summary>How the scene is walked.</summary>
    public const string Walk =
        "on the shown geometry (no walk rule of 6r51.app has been read); the eye 650 above the feet, the game's " +
        "standing eye (world+0x1A, posture 1, 0x1001F6F0); speeds, jump and gravity are the shared defaults";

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
            Describe = target => DescribeTarget(map.Zone, map.State, document, elements, markers, target)
        };
    }

    /// <summary>The scene presentation of an entry, describing its one geometry element.</summary>
    /// <param name="entry">The entry, which offers a scene.</param>
    /// <param name="scene">The entry's scene (<see cref="ShadowkeyWorldSceneBuilder" />).</param>
    /// <param name="paletteLights">Whether its zone terrain is drawn by palette light programs (a publisher is attached).</param>
    /// <returns>The presentation.</returns>
    public static WorldScenePresentation ScenePresentation(WorldEntry entry, ShadowkeyWorldSceneResult scene,
        bool paletteLights = false)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(scene);
        return new WorldScenePresentation(entry, scene.Document)
        {
            DescribeElement = element => DescribeSceneElement(entry, scene, element, paletteLights)
        };
    }

    /// <summary>A marker's inspection details (see the type remarks).</summary>
    /// <param name="zone">The zone the map was built from.</param>
    /// <param name="state">The zone's script state.</param>
    /// <param name="document">The map document holding the marker.</param>
    /// <param name="marker">The marker.</param>
    /// <returns>The details.</returns>
    public static MapInspectionDetails DescribeMarker(ShadowkeyWorldZone zone, ShadowkeyWorldZoneState state,
        MapDocument document, MapMarker marker)
    {
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(state);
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
                    AddPlacement(properties, zone, state, (int)ordinal);
                    break;
                case ShadowkeyWorldLegend.TriggerFamily when ordinal < zone.Triggers.Count:
                    AddTrigger(properties, zone, state, (int)ordinal);
                    break;
                case ShadowkeyWorldLegend.ArrivalFamily when ordinal < state.Arrivals.Count:
                    AddArrival(properties, state.Arrivals[(int)ordinal]);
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
    /// <param name="paletteLights">Whether its zone terrain is drawn by palette light programs (a publisher is attached).</param>
    /// <returns>The geometry's or a placement's details, or null.</returns>
    public static MapInspectionDetails? DescribeSceneElement(WorldEntry entry, ShadowkeyWorldSceneResult scene,
        ulong elementId, bool paletteLights = false)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(scene);
        var zone = scene.Zone;
        var state = scene.State;
        if (elementId != ShadowkeyWorldLegend.GeometryElement)
        {
            if (!ShadowkeyWorldLegend.TryDecode(elementId, out var family, out var ordinal) ||
                family != ShadowkeyWorldLegend.PlacementFamily || ordinal >= zone.Placements.Count ||
                ordinal >= state.Placements.Count || !state.Placements[(int)ordinal].IsComposed)
            {
                return null;
            }

            var placed = new List<KeyValuePair<string, string>>(24) { Property("Category", PlacementCategory) };
            AddPlacement(placed, zone, state, (int)ordinal);
            placed.Add(Property("Element ID", ElementId(elementId)));
            var row = zone.Placements[(int)ordinal];
            var title = state.Placements[(int)ordinal] is { IsNamed: true } named && named.Name is { Length: > 0 } name
                ? name
                : ShadowkeyWorldMarkers.PlacementLabel(row, zone.Resolutions[(int)ordinal].Entity);
            return new MapInspectionDetails(title, placed);
        }

        var culture = CultureInfo.InvariantCulture;
        var starts = zone.Placements.Count(static entity => entity.EntityId == 1);
        var (tiles, light) = paletteLights ? LightText(ShadowkeyPaletteLightEnvironment.Program) : (TileTexturing, Light);
        var properties = new List<KeyValuePair<string, string>>(11)
        {
            Property("Category", GeometryCategory),
            Property("Zone file", zone.GridFileName ?? zone.Stem),
            Property("Tiles", tiles),
            Property("Light", light),
            Property("Faces", Faces),
            Property("Placements", string.Create(culture,
                $"{state.CreatedResolved} placements are separate instances (click one to inspect it); {starts} " +
                $"entity-id-1 rows are the player start, not entities; {zone.Placements.Count - state.CreatedResolved - starts} " +
                $"other rows are not drawn (unresolved or uncreated) and stay native rows")),
            Property("Placement mirror", PlacementMirror),
            Property("Walk", Walk),
            Property("Background", ClassicSolidScreenBackground.InspectionText(scene.Document.ScreenBackground)),
            Property("Opens at", scene.Start.Describe()),
            Property("Element ID", ElementId(elementId))
        };
        return new MapInspectionDetails(entry.Label, properties);
    }

    /// <summary>
    ///     The Tiles and Light lines of a zone whose terrain draws <paramref name="program" />: the vertex light's, or the
    ///     stand-in's (one row per triangle at zero view distance, as the light-row images draw it).
    /// </summary>
    private static (string Tiles, string Light) LightText(ShadowkeyZoneLightProgram program)
    {
        return program == ShadowkeyZoneLightProgram.VertexLight
            ? (PaletteLitTileTexturing, PaletteLitLight)
            : (TileTexturing, Light);
    }

    /// <summary>Describes a map occurrence through the presentation's bridge.</summary>
    /// <exception cref="ArgumentException">The occurrence is not a marker of this map.</exception>
    private static MapInspectionDetails DescribeTarget(ShadowkeyWorldZone zone, ShadowkeyWorldZoneState state,
        MapDocument document, MaterializedMarkerTargets elements, Dictionary<ulong, MapMarker> markers,
        InspectionTarget target)
    {
        if (elements.TryGetElementId(target, out var id) && markers.TryGetValue(id, out var marker))
        {
            return DescribeMarker(zone, state, document, marker);
        }

        throw new ArgumentException("The occurrence is not a marker of this Shadowkey zone map.", nameof(target));
    }

    /// <summary>The properties an <c>.ent</c> row gives (see the type remarks).</summary>
    private static void AddPlacement(List<KeyValuePair<string, string>> properties, ShadowkeyWorldZone zone,
        ShadowkeyWorldZoneState zoneState, int index)
    {
        var culture = CultureInfo.InvariantCulture;
        var row = zone.Placements[index];
        var resolution = zone.Resolutions[index];
        var state = index < zoneState.Placements.Count ? zoneState.Placements[index] : null;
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

        if (state is not null && state.IsCreated)
        {
            properties.Add(Property("Script loaded", ScriptLoaded(state)));
            properties.Add(Property("In-game name", InGameName(state)));
        }

        properties.Add(Property("Entity", Entity(resolution.EntityId, resolution.Entity)));
        if (resolution.Entity is { } definition)
        {
            var model = Model(definition.ModelIndex, resolution);
            if (state?.Init?.Model is { } set)
            {
                model += state.Slot == set
                    ? string.Create(culture, $"; SetModel({set}) names the slot drawn")
                    : string.Create(culture, $"; SetModel({set}) names a slot the zone does not load, so the entity's is drawn");
            }

            properties.Add(Property("Model", model));
        }

        if (row.EntityId == 1)
        {
            properties.Add(Property("Camera start", "InitLevel 0x10025C64 writes this row into the camera: not an entity"));
            properties.Add(Property("Player start", zoneState.Start.EntityRow == index
                ? "the last entity-id-1 row wins: this row is used (no arrival pending; a new game opens azra this way)"
                : string.Create(culture,
                    $"the last entity-id-1 row wins: this row is superseded by row {zoneState.Start.EntityRow}")));
            properties.Add(Property("Start heading", string.Create(culture,
                $"{row.Angle2} ({Number(row.Angle2 * 360.0 / ShadowkeyModelUnits.AngleUnitsPerTurn)} degrees): forward " +
                $"(sin a, cos a) in raw x, y, map heading a - pi/2 (Assumed sense, review D-14); eye " +
                $"{unchecked((short)row.RawZ) + ShadowkeyWalkMotion.EyeHeight} (feet + 650)")));
        }

        properties.Add(Property("Yaw (Angle2)", string.Create(culture,
            $"{row.Angle2} ({Number(row.Angle2 * 360.0 / ShadowkeyModelUnits.AngleUnitsPerTurn)} degrees at 65,536 a turn)")));
        if (row.EntityId == 1 && (row.Angle0 != 0 || row.Angle1 != 0))
        {
            properties.Add(Property("Pitch (Angle1), roll (Angle0)", string.Create(culture,
                $"{row.Angle1}, {row.Angle0}, reported, not applied (camera +0xA8, +0xB2)")));
        }
        else if (row.Angle0 != 0 || row.Angle1 != 0)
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

        properties.Add(Property("Scale", Scale(row, state)));
        if (state is not null && state.IsCreated)
        {
            if (state.IsComposed && state.Slot is { } slot)
            {
                properties.Add(Property("Skin", state.Init?.Skin is not null
                    ? string.Create(culture, $"{state.Skin} (SetSkin)")
                    : string.Create(culture, $"{state.Skin} (no SetSkin; the creation value is assumed)")));
                properties.Add(Property("Frame", state.Init?.PlayAnimation is { } sequence
                    ? string.Create(culture, $"{state.Frame} (Init PlayAnimation({sequence}))")
                    : string.Create(culture, $"{state.Frame} (the creation frame is not read)")));
                properties.Add(Property("3D model", ShadowkeyWorldIds.Slot(slot, state.Skin, state.Frame)));
            }

            if (state.Hidden)
            {
                properties.Add(Property("Hidden at load", "Init calls ShowEntity(false): the entity draw skips it " +
                                                          "(0x10065008; read in the staging run, one reader, not " +
                                                          "independently verified); shown with the view's disabled objects"));
            }

            var notes = (state.Init?.Notes ?? Array.Empty<string>()).Concat(state.Notes).ToList();
            if (notes.Count > 0)
            {
                properties.Add(Property("Init notes", string.Join("; ", notes)));
            }
        }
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
    private static void AddTrigger(List<KeyValuePair<string, string>> properties, ShadowkeyWorldZone zone,
        ShadowkeyWorldZoneState state, int index)
    {
        var culture = CultureInfo.InvariantCulture;
        var row = zone.Triggers[index];
        properties.Add(Property("Label", row.Name));
        var height = zone.Map?.Height ?? 0;
        properties.Add(Property("Tiles (x, y)", row.X1 > row.X0 && row.Y1 > row.Y0
            ? string.Create(culture,
                $"columns {row.X0} to {row.X1 - 1}, rows {height - row.Y1} to {height - row.Y0 - 1} (stored {row.X0}, " +
                $"{row.Y0}, {row.X1}, {row.Y1}; the game tests x0 <= column < x1, H - y1 <= row < H - y0)")
            : string.Create(culture,
                $"no cell (stored {row.X0}, {row.Y0}, {row.X1}, {row.Y1}; the game tests x0 <= column < x1, " +
                $"H - y1 <= row < H - y0)")));
        properties.Add(Property("Source", string.Create(culture, $"{zone.Stem}.zon row {index}")));
        properties.Add(Property("Record", TriggerRecord(zone.Stem, index)));
        var exits = state.ExitsOf(index);
        if (exits.Count > 0)
        {
            properties.Add(Property("On entry", string.Join("; ", exits.Select(OnEntry))));
        }
        else if (state.LevelScript is { } script)
        {
            properties.Add(Property("On entry", "the level script " + script + " loads no zone for this label"));
        }
    }

    /// <summary>What entering a trigger does: the load its label reaches, where it arrives, and the stated caveats.</summary>
    private static string OnEntry(ShadowkeyWorldExit exit)
    {
        var load = exit.Load;
        var text = "loads " + load.Destination;
        text += load.Arrival is { } arrival ? " at " + arrival.Describe() : " at its player start";
        if (load.Load == ShadowkeyLoadKind.LoadLevel && string.Equals(load.Receiver, "Level", StringComparison.Ordinal))
        {
            text += " (Level.LoadLevel asks to load through the LevelConfirm menu, then loads)";
        }
        else if (load.Receiver.Length == 0)
        {
            text += " (a receiver-less " + load.Load + ": its dispatcher in a level script is not read, Inferred to load)";
        }

        if (load.OuterGuards.Count > 0)
        {
            text += " when " + string.Join(" and ", load.OuterGuards);
        }

        if (exit.Match == ShadowkeyLabelMatch.CaseFoldedOnly)
        {
            text += string.Create(CultureInfo.InvariantCulture,
                $"; the handler tests \"{load.GuardLabel}\": reached only if Simkin compares labels without case (not read)");
        }

        return text + string.Create(CultureInfo.InvariantCulture, $" ({load.SourceScript}:{load.Line})");
    }

    /// <summary>The properties an arrival gives.</summary>
    private static void AddArrival(List<KeyValuePair<string, string>> properties, ShadowkeyArrival arrival)
    {
        var culture = CultureInfo.InvariantCulture;
        properties.Add(Property("Destination", arrival.Destination));
        properties.Add(Property("Source", string.Create(culture,
            $"{arrival.SourceScript} {arrival.Method}, line {arrival.Line} (after the load at line {arrival.LoadLine})")));
        if (arrival.GuardLabel is { } guard)
        {
            properties.Add(Property("Guard label", string.Create(culture, $"{arrival.GuardParameter} = \"{guard}\"")));
        }

        if (arrival.OuterGuards.Count > 0)
        {
            properties.Add(Property("Other guards", string.Join("; ", arrival.OuterGuards)));
        }

        properties.Add(Property("Feet (x, y, z)", string.Create(culture, $"{arrival.X}, {arrival.Y}, {arrival.Z}")));
        properties.Add(Property("Eye", string.Create(culture,
            $"{arrival.Z + 650} (feet + 650, written at the first camera update, posture 1)")));
        properties.Add(Property("Yaw", string.Create(culture,
            $"{arrival.Yaw} ({Number(arrival.Yaw * 360.0 / ShadowkeyModelUnits.AngleUnitsPerTurn)} degrees): forward " +
            $"(sin a, cos a) in raw x, y, map heading a - pi/2 (Assumed sense, review D-14)")));
        properties.Add(Property("Pitch, roll", arrival.Pitch == 0 && arrival.Roll == 0
            ? "0, 0"
            : string.Create(culture, $"{arrival.Pitch}, {arrival.Roll} (not applied: their sense is not established)")));
        string load;
        if (arrival.AsksToConfirm)
        {
            load = "Level.LoadLevel (asks to load through the LevelConfirm menu, then loads)";
        }
        else if (arrival.LoadReceiver.Length == 0)
        {
            load = arrival.Load + " with no receiver (its dispatcher in a level script is not read, Inferred to load)";
        }
        else
        {
            load = arrival.LoadReceiver + "." + arrival.Load;
        }

        properties.Add(Property("Load", load));
    }

    /// <summary>The "Script loaded" line (R1).</summary>
    private static string ScriptLoaded(ShadowkeyPlacementState state)
    {
        return state.ScriptStatus switch
        {
            ShadowkeyScriptStatus.Loaded => "yes, from " + state.ScriptPath,
            ShadowkeyScriptStatus.Absent => "no: " + ShadowkeyScriptFiles.AbsentNote,
            ShadowkeyScriptStatus.Unparsed => "no: the file " + state.ScriptPath + " yields no method",
            _ => "no: the field's character two before its end is not '.' (InitLevel 0x10026054), so no script is loaded"
        };
    }

    /// <summary>The "In-game name" line (R6).</summary>
    private static string InGameName(ShadowkeyPlacementState state)
    {
        var culture = CultureInfo.InvariantCulture;
        var name = state.Name is { } text ? "\"" + text + "\", " : string.Empty;
        var refusal = state.Init?.NameRefusal is { } refused ? "; " + refused : string.Empty;
        return state.IsNamed
            ? string.Create(culture, $"{name}id {state.NameId} (SetName, StringTable.eng){refusal}")
            : string.Create(culture, $"{name}id {state.NameId}, the default (no SetName){refusal}");
    }

    /// <summary>The "Scale" line: the drawn scale and where it comes from (R4).</summary>
    private static string Scale(ShadowkeyEntity row, ShadowkeyPlacementState? state)
    {
        var culture = CultureInfo.InvariantCulture;
        if (state?.Init?.Scale is { } set)
        {
            return string.Create(culture,
                $"{Number(set / 256.0)} (raw {set}; SetScale replaces the .ent's {row.RawScale})");
        }

        if (state?.Init?.ScaleExpression is { } expression)
        {
            return string.Create(culture,
                $"{Number(row.Scale)} (raw {row.RawScale}; SetScale({expression}): the game's random scale is not known)");
        }

        return string.Create(culture, $"{Number(row.Scale)} (raw {row.RawScale})");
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
