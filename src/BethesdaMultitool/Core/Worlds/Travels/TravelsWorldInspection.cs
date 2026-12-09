using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Games;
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
///         generated (the seed, the attempts and draws, the special cell, the grid's digest) or why the generator
///         refused it, its objects (the Objects, Monsters, Chests and People rows, or why no monster or chest was
///         placed), its dungeon record (<c>SGEO</c> or <c>DGEO</c>, the record Explore's records list shows) and the
///         element identity.
///     </para>
///     <para>
///         A <b>doorway</b> marker gives the category, its map, its edge, the code that opens it, where it leads and
///         whether the map beyond opens the shared edge too, the cells its passage covers in its map's own grid, and
///         the element identity. Property names are English, as the World tab's are.
///     </para>
///     <para>
///         An <b>object</b> marker (a monster, a chest or a person) gives its map, its cell, what its record holds
///         (type and table byte, lock byte and contents, the serial or why it depends on play), where it was placed
///         and the element identity (<see cref="TravelsWorldLegend.ObjectElement" />).
///     </para>
///     <para>
///         A map's <b>3D model</b> gives the category, the map's id, its size and units, the wall and eye heights and
///         where they come from, the start cell with its rule, the camera, the fog (D9: the fade's curve, or why the
///         scene has none), the recipe of the floor and ceiling tiles, the maps beyond its passages and whether the
///         walk crosses into them, and the element identity. A map shown
///         <b>beyond a passage</b> gives the category, its id, the edge it lies beyond, where it stands against where
///         the layout map puts it, what its facing edge shows, and the element identity.
///     </para>
/// </remarks>
internal static class TravelsWorldInspection
{
    /// <summary>The Inspection category of a map's 3D model.</summary>
    public const string SceneCategory = "Map: a 3D model built from the game's cells and pictures";

    /// <summary>The Inspection category of a map shown beyond a passage of the scene's map.</summary>
    public const string NeighborCategory =
        "Map beyond a passage: placed where the game's step across the edge enters it (this app's presentation)";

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

    /// <summary>
    ///     The scene presentation of a map entry, describing its model instance and those of the maps beyond its
    ///     passages.
    /// </summary>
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
            return DescribeNeighbor(scene, elementId);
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
            Property("Wall picture", WallPictureText(art)),
            Property("Eye height", string.Create(culture,
                $"{art.EyeHeight:0.###} units (derived from the faces two and three cells ahead)")),
            Property("Start", string.Create(culture,
                $"cell ({start.X}, {start.Y}) facing {TravelsWorldSceneBuilder.FacingName(start.Facing)}: " +
                $"{start.Rule}")),
            Property("Game lens", LensText(scene)),
            Property("Camera", scene.GameLens ? LensCameraText : TravelsSceneCamera.Describe(art)),
            Property("Fog", FogText(scene)),
            Property("Floor and ceiling", scene.GameLens
                ? string.Create(culture,
                    $"at the game's spots, the game's own background behind the walls; moving away, the floor and " +
                    $"ceiling tiles (cut by the game's rows: {TravelsGameLensTiles.Rule}) show through a 4 x 4 dot " +
                    $"pattern as the lens eases, and fully where it has eased to a true perspective")
                : TilesText(art)),
            Property("Beyond its passages",
                TravelsSceneNeighbors.Describe(scene.Neighbors, scene.MapId == TravelsDungeonLayout.HubId)),
            Property("Element ID", "0x" + elementId.ToString("X16", culture))
        ]);
    }

    /// <summary>
    ///     The camera under the game's depth scale: it opens level and unturned at the start cell's spot, and the depth
    ///     eases away from the game's spots (design d20 3.7).
    /// </summary>
    private const string LensCameraText =
        "opens at the game's view of the start cell (level, facing the start's side, the eye where the game puts the " +
        "player); the depth there is the game's own scale, and away from the game's spots it eases to a true perspective";

    /// <summary>
    ///     The Floor and ceiling row without the game's depth scale: the derived tiles' copy recipe, and the evening recipe
    ///     when the drawn tiles were evened (<see cref="TravelsSceneLook.Evened" />, which the art applies to every tile it
    ///     cuts).
    /// </summary>
    /// <param name="art">The map's art.</param>
    /// <returns>The text.</returns>
    private static string TilesText(TravelsSceneArt art)
    {
        return art.FloorTile.Unevened is null
            ? "derived tiles (" + TravelsSceneLook.TileRecipe + ")"
            : "derived tiles (" + TravelsSceneLook.TileRecipe + ", evened: " + TravelsSceneLook.EvenedTileRecipe + ")";
    }

    /// <summary>The Game lens row: whether the scene draws through the game's depth scale.</summary>
    /// <param name="scene">The scene.</param>
    /// <returns>The text.</returns>
    private static string LensText(TravelsWorldSceneResult scene)
    {
        if (!scene.GameLens)
        {
            return "off: a true perspective for roaming";
        }

        // Design d20 3.7: the thresholds are TravelsGameSpot's, so a tuning changes the text with them.
        var culture = CultureInfo.InvariantCulture;
        var text = string.Create(culture,
            $"on: at a spot the game puts the player (a cell's back, level, facing a side, at the eye height) walls " +
            $"shrink by the game's fixed step a cell, as the game draws them ({TravelsGameLens.Rule}); moving away, " +
            $"the view eases to a true perspective, fully by a {TravelsGameSpot.YawGoneDegrees:0.###}-degree turn, " +
            $"a {TravelsGameSpot.PitchGoneDegrees:0.###}-degree look up or down, " +
            $"{TravelsGameSpot.SideGoneUnits:0.###} units to the side or " +
            $"{TravelsGameSpot.HeightGoneShare * 100:0.###}% of the eye height up or down");
        if (scene.ReadsSideArt)
        {
            text += string.Create(culture,
                $"; at the game's spots the side walls within four cells read the game's own screen pictures, " +
                $"unfaded ({TravelsSceneLensArt.Recipe}); moving away they dissolve through a 4 x 4 dot pattern, " +
                $"gone by {TravelsGameSpot.ArtAlongGoneUnits:0.###} units along the facing, " +
                $"{TravelsGameSpot.ArtOffsetGoneUnits:0.###} to the side or up or down, or where the walls have " +
                $"eased to a true perspective");
        }
        else if (scene.Art.WallFace.LensArt is not null)
        {
            text += "; the game's own screen pictures are made (" + TravelsSceneLensArt.Recipe +
                    ") but not read: no art map reads them (the scene has no fade, or its fade made none)";
        }

        return text;
    }

    /// <summary>
    ///     A map shown beyond a passage of the scene's map (see the type remarks), or null for an identity the scene
    ///     does not place.
    /// </summary>
    /// <param name="scene">The scene.</param>
    /// <param name="elementId">The element identity.</param>
    /// <returns>The details, or null.</returns>
    private static MapInspectionDetails? DescribeNeighbor(TravelsWorldSceneResult scene, ulong elementId)
    {
        var neighbor = scene.Neighbors.FirstOrDefault(candidate =>
            TravelsWorldLegend.MapElement(candidate.MapId) == elementId);
        if (neighbor is null)
        {
            return null;
        }

        var culture = CultureInfo.InvariantCulture;
        var edge = TravelsDungeonLayout.Name(neighbor.Edge);
        var facing = TravelsDungeonLayout.Name(TravelsDungeonLayout.Opposite(neighbor.Edge));
        var offset = TravelsSceneNeighbors.Offset(neighbor);
        var placed = string.Create(culture,
            $"its cell (0, 0) at layout cell ({neighbor.OriginX}, {neighbor.OriginY})");
        if (offset.Length > 0)
        {
            placed += string.Create(culture,
                $", {offset} ({neighbor.LayoutOriginX}, {neighbor.LayoutOriginY}): on the layout map " +
                $"{TravelsDungeonLayout.HubInset} cells lie between the hub and its neighbor, and the game's step " +
                $"crosses none");
        }

        // Design d20 D17: a one-way neighbor is drawn open on its facing edge too, reading the shown map's cells past it.
        var back = string.Create(culture,
            $"its {facing} edge does not lead back to map {scene.MapId}: neither a closing face nor a gate stands " +
            $"there, and past it the model reads map {scene.MapId}'s cells, so a wall stands only where map " +
            $"{scene.MapId}'s cell is rock");
        if (neighbor.Reciprocal)
        {
            back = string.Create(culture,
                $"its {facing} edge leads back to map {scene.MapId}: neither a closing face nor a gate " +
                $"stands there");
        }

        return new MapInspectionDetails(string.Create(culture, $"Map {neighbor.MapId}"),
        [
            Property("Category", NeighborCategory),
            Property("Map id", neighbor.MapId.ToString(culture)),
            Property("Beyond", string.Create(culture, $"map {scene.MapId}'s {edge} edge")),
            Property("Placed", placed),
            Property("Facing edge", back),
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
            else if (family == TravelsWorldLegend.ObjectFamily &&
                     TravelsWorldLegend.TryDecodeObject(id, out var mapId, out var kind, out var index))
            {
                AddObject(properties, map, mapId, kind, index);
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
                $"(occupants in the People row)")));
        }
        else
        {
            properties.Add(Property("Interior", string.Create(culture,
                $"generated walls; seed {placed.Id} x {map.Data.Game.SeedPerMapId:N0}")));
            var special = interior.Special is { } cell
                ? string.Create(culture, $"special cell at ({cell.X}, {cell.Y}), value {(int)grid[cell.X, cell.Y]}")
                : "no special cell";
            properties.Add(Property("Interior generation", string.Create(culture,
                $"{interior.Rooms.Length} rooms in {interior.Provenance.Attempts:N0} attempts and " +
                $"{interior.Provenance.DrawCount:N0} random draws; {special}")));
        }

        properties.Add(Property("Interior grid", string.Create(culture,
            $"SHA-256 {grid.Sha256}; {cells:N0} bytes; x-major")));
        AddObjects(properties, map, placed);
    }

    /// <summary>
    ///     A map's object rows: a dungeon's monsters and chests with the state they are shown in, or why none were
    ///     placed, and the people of any map.
    /// </summary>
    private static void AddObjects(List<KeyValuePair<string, string>> properties, TravelsWorldMapResult map,
        TravelsPlacedMap placed)
    {
        var culture = CultureInfo.InvariantCulture;
        var objects = map.Objects.Map(placed.Id);
        if (!placed.IsHub)
        {
            if (objects.IsPlaced)
            {
                properties.Add(Property("Objects", string.Create(culture,
                    $"{objects.Monsters.Length} monsters and {objects.Chests.Length} chests, {PlacedText(objects)}")));
                properties.Add(Property("Monsters", string.Join("; ", objects.Monsters.Select(monster => string.Create(
                    culture, $"type {monster.Type} {monster.TypeName} at ({monster.X}, {monster.Y})")))));
                properties.Add(Property("Chests", string.Join("; ", objects.Chests.Select(chest => string.Create(
                    culture, $"({chest.X}, {chest.Y}) item {chest.ContentsByte} {chest.ContentsName}")))));
            }
            else
            {
                properties.Add(Property("Objects", "none placed: " + objects.Provenance.Refusal));
            }
        }

        if (objects.People.Length > 0)
        {
            properties.Add(Property("People", string.Join("; ", objects.People.Select(person => string.Create(
                culture, $"{person.Name} at ({person.X}, {person.Y})")))));
        }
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

    /// <summary>
    ///     The properties of an object marker (see the type remarks): the record is found by the identity's index, a
    ///     monster by its room, a chest by its position, a person by its people-table row; no match adds no row.
    /// </summary>
    private static void AddObject(List<KeyValuePair<string, string>> properties, TravelsWorldMapResult map, int mapId,
        int kind, int index)
    {
        if (mapId > map.Objects.Maps.Count)
        {
            return;
        }

        var objects = map.Objects.Map(mapId);
        if (kind == TravelsWorldLegend.MonsterKind &&
            objects.Monsters.FirstOrDefault(candidate => candidate.Room == index) is { } monster)
        {
            AddMonster(properties, map, objects, monster);
        }
        else if (kind == TravelsWorldLegend.ChestKind &&
                 objects.Chests.FirstOrDefault(candidate => candidate.Position == index) is { } chest)
        {
            AddChest(properties, map, objects, chest);
        }
        else if (kind == TravelsWorldLegend.PersonKind &&
                 objects.People.FirstOrDefault(candidate => candidate.Row == index) is { } person)
        {
            AddPerson(properties, map, person);
        }
    }

    /// <summary>
    ///     A monster's rows: its record as the object step creates it (S3-objects-dawnstar 4.4; S3-objects-stormhold
    ///     4.4).
    /// </summary>
    private static void AddMonster(List<KeyValuePair<string, string>> properties, TravelsWorldMapResult map,
        TravelsMapObjects objects, TravelsMonsterRecord monster)
    {
        var culture = CultureInfo.InvariantCulture;
        var table = TravelsRecordSynthesizer.MonsterFile;
        properties.Add(Property("Map", MapText(map.Labels, monster.MapId)));
        properties.Add(Property("Cell", string.Create(culture, $"({monster.X}, {monster.Y})")));
        properties.Add(Property("Type", string.Create(culture,
            $"{monster.Type} ({monster.TypeName}, {table} row {monster.Type - 1})")));
        properties.Add(Property("Room", string.Create(culture,
            $"room {monster.Room} of {TravelsWallGenerator.RoomCount} in the game's order; a monster stands on its " +
            $"room's point")));

        // The record's byte 3 is byte 14 of the type's row, as stored (S3-objects-dawnstar 4.4).
        properties.Add(Property("Byte 3", string.Create(culture,
            $"{monster.TableByte} ({table} byte 14 of that row)")));
        properties.Add(Property("Serial", SerialText(map, monster.Serial)));
        properties.Add(Property("Placed", PlacedText(objects)));
        properties.Add(Property("Record", monster.Bytes() is { } bytes
            ? string.Create(culture, $"{TravelsMonsterRecord.RecordLength} bytes: {Hex(bytes)}")
            : string.Create(culture,
                $"{TravelsMonsterRecord.RecordLength} bytes; bytes 0 and 1 (the serial) depend on play")));
    }

    /// <summary>
    ///     A chest's rows: its record as the object step creates it (S3-objects-dawnstar 5.2; S3-objects-stormhold
    ///     5.4).
    /// </summary>
    private static void AddChest(List<KeyValuePair<string, string>> properties, TravelsWorldMapResult map,
        TravelsMapObjects objects, TravelsChestRecord chest)
    {
        var culture = CultureInfo.InvariantCulture;
        properties.Add(Property("Map", MapText(map.Labels, chest.MapId)));
        properties.Add(Property("Cell", string.Create(culture, $"({chest.X}, {chest.Y})")));
        properties.Add(Property("Room", string.Create(culture,
            $"room {chest.Room}; chest {chest.Position + 1} of {TravelsObjectGenerator.ChestCount} in the game's " +
            $"order")));
        properties.Add(Property("Lock byte", string.Create(culture,
            $"0x{chest.LockByte:x2}: tier {chest.LockTier}, level {chest.Level}")));
        var second = chest.SecondByte == 0
            ? string.Empty
            : string.Create(culture, $", second byte {chest.SecondByte}");
        properties.Add(Property("Contents", string.Create(culture,
            $"item {chest.ContentsByte} ({chest.ContentsName})") + second));
        properties.Add(Property("Serial", SerialText(map, chest.Serial)));
        properties.Add(Property("Placed", PlacedText(objects)));
        properties.Add(Property("Record", chest.Bytes() is { } bytes
            ? string.Create(culture, $"{TravelsChestRecord.RecordLength} bytes: {Hex(bytes)}")
            : string.Create(culture,
                $"{TravelsChestRecord.RecordLength} bytes; bytes 5 and 6 (the serial) depend on play")));
    }

    /// <summary>A person's rows: the people-table row and where the game puts the person.</summary>
    private static void AddPerson(List<KeyValuePair<string, string>> properties, TravelsWorldMapResult map,
        TravelsPersonRecord person)
    {
        var culture = CultureInfo.InvariantCulture;
        properties.Add(Property("Map", MapText(map.Labels, person.MapId)));
        properties.Add(Property("Cell", string.Create(culture, $"({person.X}, {person.Y})")));
        properties.Add(Property("Person", string.Create(culture, $"{person.Name} (people table row {person.Row})")));
        properties.Add(Property("Placed", PersonPlaced(map, person)));
    }

    /// <summary>
    ///     Where a person stands: a hub person as a new game places them; a Dawnstar champion on its map's special
    ///     cell, or at (1, 1) when the map has none (S3-objects-dawnstar 6.1).
    /// </summary>
    private static string PersonPlaced(TravelsWorldMapResult map, TravelsPersonRecord person)
    {
        if (person.MapId == TravelsDungeonLayout.HubId)
        {
            return TravelsObjectStates.NewGameLabel;
        }

        return map.Interiors.Map(person.MapId).Special is not null
            ? "on this map's special cell, where the walls put the champion"
            : "at (1, 1): the map has no special cell, and the game puts the champion there";
    }

    /// <summary>The state a map's objects are shown in, and what play changes.</summary>
    private static string PlacedText(TravelsMapObjects objects)
    {
        return TravelsObjectStates.Label(objects.State) + "; " + TravelsObjectStates.AtStartSentence;
    }

    /// <summary>
    ///     A serial, or why it is not shown: Dawnstar numbers every dungeon at load; Stormhold numbers its first group
    ///     at a new game (S3-objects-stormhold 3.8, not compared with the game) and the later groups in play.
    /// </summary>
    private static string SerialText(TravelsWorldMapResult map, short? serial)
    {
        if (serial is not { } value)
        {
            return "depends on play: the game numbers it when it opens this dungeon";
        }

        var number = value.ToString(CultureInfo.InvariantCulture);
        return map.Data.Game.Game == BethesdaGame.Dawnstar
            ? number
            : number + " (as a new game numbers them; not compared with a running game)";
    }

    /// <summary>Bytes as lower-case hex pairs separated by spaces.</summary>
    private static string Hex(IEnumerable<byte> bytes)
    {
        return string.Join(" ", bytes.Select(static value => value.ToString("x2", CultureInfo.InvariantCulture)));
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

    /// <summary>A map's name and where it comes from, or why it has none.</summary>
    private static string NameText(TravelsWorldData data, int mapId)
    {
        var table = data.Names;
        if (table is null)
        {
            return data.NamesRefusal is { } refusal
                ? "none read, the map keeps its number: " + refusal
                : "none in the data: " + data.Game.Title + "'s map names are compiled into the MIDlet and are not read";
        }

        if (TravelsWorldCatalogBuilder.Name(data, mapId) is { } name &&
            table.Names.FirstOrDefault(candidate => candidate.Id == mapId) is { } lines)
        {
            return table.ClassPath is { } classPath
                ? string.Create(CultureInfo.InvariantCulture,
                    $"{name} ({classPath}: name {mapId} of the {table.Names.Length} compiled into the MIDlet)")
                : name + " (" + TravelsRecordSynthesizer.DungeonNameFile + " lines \"" + lines.FirstLine +
                  "\" and \"" + lines.SecondLine + "\")";
        }

        return table.ClassPath is { } emptyFrom
            ? "none: " + emptyFrom + "'s name for it is empty"
            : "none: " + TravelsRecordSynthesizer.DungeonNameFile + "'s lines for it are empty";
    }

    /// <summary>A map's id and label: <c>3 (The Digs)</c>.</summary>
    private static string MapText(IReadOnlyDictionary<int, string> labels, int mapId)
    {
        var number = mapId.ToString(CultureInfo.InvariantCulture);
        return labels.TryGetValue(mapId, out var label) ? number + " (" + label + ")" : number;
    }

    /// <summary>
    ///     The Wall picture row: for a flattened brick face its side wall's columns, the cut and the repeat; for a
    ///     flattened ice face its side wall's columns, its share of the length, the cut, the mirror image and the
    ///     repeat; each said to be derived by this app. For a cut face its cut, its piece and the repeat, and the
    ///     flattening's refusal where its sheet was offered to one.
    /// </summary>
    /// <param name="art">The scene's art.</param>
    /// <returns>The text.</returns>
    private static string WallPictureText(TravelsSceneArt art)
    {
        var culture = CultureInfo.InvariantCulture;
        var face = art.WallFace;
        if (face.Edges is { } edges)
        {
            return string.Create(culture,
                $"{edges.Picture} side wall (columns {edges.FreeFirst}-{edges.FreeLast}) flattened by this app between " +
                $"its own edges: one brick period, {edges.Period} columns from a joint, color evened, " +
                $"{art.Metrics.WallRepeat} times a cell (derived, {TravelsSceneArt.WallFaceRule}; the game draws no " +
                $"flat wall)");
        }

        if (face.Flat is { } tile)
        {
            return string.Create(culture,
                $"{tile.Picture} side wall (columns {tile.First}-{tile.Last}) flattened by this app: one brick, " +
                $"columns {tile.CutFirst}-{tile.CutLast}, darkening taken out, {art.Metrics.WallRepeat} times a cell " +
                $"(derived, {TravelsSceneArt.WallFaceRule}; the game draws no flat wall)");
        }

        if (face.Ice is { } ice)
        {
            var mirror = string.Empty;
            if (ice.Mirrored)
            {
                mirror = " beside its mirror image,";
            }

            var repeat = string.Create(culture, $"{art.Metrics.WallRepeat} times a cell");
            if (art.Metrics.WallRepeat == 1)
            {
                repeat = "once a cell";
            }

            return string.Create(culture,
                $"{ice.Picture} side wall (columns {ice.First}-{ice.Last}) flattened by this app by its own edges: " +
                $"the near {ice.TileShare:0.##} of its length, columns {ice.CutFirst}-{ice.CutLast},{mirror} " +
                $"{repeat}, the sheet's own colors (derived, {TravelsSceneArt.WallFaceRule}; the game draws no flat " +
                $"wall)");
        }

        var cut = face.RequireCut();
        var text = string.Create(culture,
            $"{cut.Picture} columns {cut.X} to {cut.LastColumn}, rows {cut.Y} to {cut.LastRow}: the front face " +
            $"{face.CutPiece + 1} cells ahead, repeated {art.Metrics.WallRepeat} times a cell (derived, " +
            $"{TravelsSceneArt.WallFaceRule})");
        if (face.Refusal is { } refusal)
        {
            text += "; not flattened: " + refusal;
        }

        return text;
    }

    /// <summary>The scene's fog in words, or why it has none (D9).</summary>
    /// <param name="scene">The scene.</param>
    /// <returns>The text.</returns>
    private static string FogText(TravelsWorldSceneResult scene)
    {
        if (scene.FadeRefusal is { } refusal)
        {
            return "none: " + refusal;
        }

        if (scene.Shade is not { } shade)
        {
            return "none: this scene was opened without its palette light environment";
        }

        var text = string.Create(CultureInfo.InvariantCulture,
            $"a fade to black with depth from the eye, fitted to how {shade.Sheet} darkens its far walls and keyed to " +
            $"the size on screen: full to {TravelsSceneShade.NearStop:0} units, {shade.MiddleLevel:0.##} at " +
            $"{TravelsSceneShade.MiddleStop:0}, {shade.FarLevel:0.##} at {TravelsSceneShade.FarStop:0}, black from " +
            $"{TravelsSceneShade.EndStop:0}, {TravelsSceneShade.EndStop / TravelsSceneUnits.CellUnits:0.#} cells, " +
            $"where the game draws nothing past four cells (derived, {TravelsSceneShade.Rule}; not the game's: it " +
            $"has no fog); the Fog switch under Game's frame turns it off");
        if (scene.Unfaded.Count == 0)
        {
            return text;
        }

        return text + "; not faded: " + string.Join(", ", scene.Unfaded);
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }
}
