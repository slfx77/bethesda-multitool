using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     What the world viewer's Inspection panel shows for a Daggerfall map marker or scene element, and the presentations
///     that carry it (slice S6).
/// </summary>
/// <remarks>
///     <para>
///         <b>World map markers.</b> Read back from MAPS.BSA through the marker's DLOC FormID: the location's type, its
///         travel map dot (the FMAP_PAL.COL entry and filter group FALL.EXE plots it in,
///         <see cref="DaggerfallTravelMapColors" />), region, map pixel and world pixel id, MAPTABLE longitude and latitude,
///         its exterior (the block grid FALL.EXE reads and its origin, or why the game loads no block), its buildings, its
///         dungeon, the discovered flag, the DLOC FormID and the element identity. A location's exterior map and scene are
///         described by <see cref="DaggerfallExteriorInspection" />.
///     </para>
///     <para>
///         <b>Dungeon map markers.</b> Read back from the loaded level through the marker's slot and object ordinal: the
///         block (name, slot, grid cell, a 1995 demo's stored grid cell, start flag, resolution), the object's stored
///         position and map position, its object
///         list (and whether FALL.EXE loads it, or deletes it off the grid origin), and what the object names (model id,
///         reference, rotation, action; flat texture; light radius).
///     </para>
///     <para>
///         <b>Scene.</b> A dungeon scene places one element, the dungeon's composed geometry
///         (<see cref="DaggerfallDungeonLegend.GeometryElement" />), described by its record, blocks, the screen background
///         its document declares (the frame clear, <see cref="DaggerfallDungeonSceneBuilder.FrameClear" />) and its start;
///         any other identity has no scene element and no description. An exterior scene's block instances carry a
///         Background line too: the exterior's sky as FALL.EXE draws it, or why the viewer's clear color shows
///         (<see cref="DaggerfallExteriorInspection" />, <see cref="DaggerfallWorldSky.Describe" />). Property names are
///         English, as the World tab's are.
///     </para>
///     <para>
///         <b>Wildernesses.</b> A wilderness's map markers and scene instances are described by
///         <see cref="DaggerfallWildernessInspection" />; its location markers share the world map's location lines
///         (<see cref="LocationProperties" />).
///     </para>
/// </remarks>
internal static class DaggerfallWorldInspection
{
    /// <summary>The category the composed geometry is described under.</summary>
    public const string GeometryCategory = "Dungeon geometry";

    /// <summary>The world map presentation of an entry, over the map's shared marker bridge.</summary>
    /// <param name="entry">The entry, which offers a map (the world, a region or a location).</param>
    /// <param name="map">The world map.</param>
    /// <returns>The presentation.</returns>
    public static WorldMapPresentation MapPresentation(WorldEntry entry, DaggerfallWorldMapResult map)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(map);
        return new WorldMapPresentation(entry, map.Document)
        {
            Elements = map.Index.Elements,
            Describe = target => DescribeLocation(map, map.Index.Marker(target))
        };
    }

    /// <summary>The dungeon map presentation of an entry.</summary>
    /// <param name="entry">The entry, which offers a map.</param>
    /// <param name="map">The dungeon map.</param>
    /// <returns>The presentation.</returns>
    public static WorldMapPresentation MapPresentation(WorldEntry entry, DaggerfallDungeonMapResult map)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(map);
        return new WorldMapPresentation(entry, map.Document)
        {
            Elements = map.Index.Elements,
            Describe = target => DescribeDungeonMarker(map.Level, map.Document, map.Index.Marker(target))
        };
    }

    /// <summary>The exterior map presentation of an entry (<see cref="DaggerfallExteriorInspection" />).</summary>
    /// <param name="entry">The entry, which offers a map.</param>
    /// <param name="map">The exterior map.</param>
    /// <returns>The presentation.</returns>
    public static WorldMapPresentation MapPresentation(WorldEntry entry, DaggerfallExteriorMapResult map)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(map);
        return new WorldMapPresentation(entry, map.Document)
        {
            Elements = map.Index.Elements,
            Describe = target => DaggerfallExteriorInspection.DescribeMarker(map.Level, map.Document,
                map.Index.Marker(target), map.ClassColorsReason)
        };
    }

    /// <summary>The scene presentation of an exterior entry, describing its block instances.</summary>
    /// <param name="entry">The entry, which offers a scene.</param>
    /// <param name="scene">The entry's scene.</param>
    /// <returns>The presentation.</returns>
    public static WorldScenePresentation ScenePresentation(WorldEntry entry, DaggerfallExteriorSceneResult scene)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(scene);
        return new WorldScenePresentation(entry, scene.Document)
        {
            DescribeElement = element => DaggerfallExteriorInspection.DescribeSceneElement(entry, scene, element)
        };
    }

    /// <summary>The scene presentation of a dungeon entry, describing its one geometry element.</summary>
    /// <param name="entry">The entry, which offers a scene.</param>
    /// <param name="scene">The entry's scene.</param>
    /// <returns>The presentation.</returns>
    public static WorldScenePresentation ScenePresentation(WorldEntry entry, DaggerfallDungeonSceneResult scene)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(scene);
        return new WorldScenePresentation(entry, scene.Document)
        {
            DescribeElement = element => DescribeSceneElement(entry, scene, element)
        };
    }

    /// <summary>A world map marker's details (see the type remarks).</summary>
    /// <param name="map">The world map.</param>
    /// <param name="marker">The marker.</param>
    /// <returns>The details.</returns>
    public static MapInspectionDetails DescribeLocation(DaggerfallWorldMapResult map, MapMarker marker)
    {
        ArgumentNullException.ThrowIfNull(map);
        var properties = new List<KeyValuePair<string, string>>(12);
        var category = CategoryLabel(map.Document, marker);
        if (category is not null)
        {
            properties.Add(Property("Category", category));
        }

        if (DaggerfallWorldLegend.TryDecode(marker.Id, out var regionIndex, out var index) &&
            regionIndex < map.Maps.Regions.Count && index < map.Maps.Regions[regionIndex].Locations.Count)
        {
            var region = map.Maps.Regions[regionIndex];
            var location = region.Locations[index];
            var lines = LocationProperties(region, location);
            lines.Insert(1, Property("Travel map", TravelMap(map, location.LocationType)));
            properties.AddRange(lines);
        }

        properties.Add(Property("Element ID", ElementId(marker.Id)));
        return new MapInspectionDetails(marker.Label.Length > 0 ? marker.Label : category ?? "Location", properties);
    }

    /// <summary>
    ///     A location's lines, read back from MAPS.BSA (review WR-05: the world map's and a wilderness map's location markers
    ///     share them; each map adds its own category and travel-map lines): its type, region, map pixel and world pixel id,
    ///     MAPTABLE longitude and latitude, its exterior, buildings and dungeon, the discovered flag and its DLOC record.
    /// </summary>
    /// <param name="region">The location's region.</param>
    /// <param name="location">The location.</param>
    /// <returns>The lines, in that order.</returns>
    public static List<KeyValuePair<string, string>> LocationProperties(DaggerfallRegion region,
        DaggerfallLocation location)
    {
        ArgumentNullException.ThrowIfNull(region);
        ArgumentNullException.ThrowIfNull(location);
        return
        [
            Property("Type", DaggerfallWorldLegend.TypeLabel(location.LocationType)),
            Property("Region", string.Create(CultureInfo.InvariantCulture,
                $"{region.Name} (region {region.Index}, DREG {DaggerfallWorldLegend.Hex(DaggerfallWorldLegend.RegionFormId(region.Index))})")),
            Property("Map pixel (x, y)", string.Create(CultureInfo.InvariantCulture,
                $"{location.MapPixelX}, {location.MapPixelY}")),
            Property("World pixel id", location.WorldPixelId.ToString(CultureInfo.InvariantCulture)),
            Property("Longitude, latitude", string.Create(CultureInfo.InvariantCulture,
                $"{location.Longitude}, {location.Latitude} (128 a map pixel; latitude counts up from the bottom row)")),
            Property("Exterior", Exterior(location)),
            Property("Buildings", Buildings(location)),
            Property("Dungeon", Dungeon(location)),
            Property("Discovered from the start", location.Discovered ? "yes" : "no"),
            Property("Record", "DLOC " + DaggerfallWorldLegend.Hex(DaggerfallWorldLegend.FormId(region.Index, location.Index)))
        ];
    }

    /// <summary>The wilderness map presentation of an entry (<see cref="DaggerfallWildernessInspection" />).</summary>
    /// <param name="entry">The entry, which offers a map.</param>
    /// <param name="map">The wilderness map.</param>
    /// <returns>The presentation.</returns>
    public static WorldMapPresentation MapPresentation(WorldEntry entry, DaggerfallWildernessMapResult map)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(map);
        return new WorldMapPresentation(entry, map.Document)
        {
            Elements = map.Index.Elements,
            Describe = target => DaggerfallWildernessInspection.DescribeMarker(map, map.Index.Marker(target))
        };
    }

    /// <summary>The scene presentation of a wilderness entry, describing its instances.</summary>
    /// <param name="entry">The entry, which offers a scene.</param>
    /// <param name="scene">The entry's scene.</param>
    /// <returns>The presentation.</returns>
    public static WorldScenePresentation ScenePresentation(WorldEntry entry, DaggerfallWildernessSceneResult scene)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(scene);
        return new WorldScenePresentation(entry, scene.Document)
        {
            DescribeElement = element => DaggerfallWildernessInspection.DescribeSceneElement(entry, scene, element)
        };
    }

    /// <summary>A dungeon map marker's details (see the type remarks).</summary>
    /// <param name="level">The level the map was built from.</param>
    /// <param name="document">The map document holding the marker.</param>
    /// <param name="marker">The marker.</param>
    /// <returns>The details.</returns>
    public static MapInspectionDetails DescribeDungeonMarker(DaggerfallDungeonLevel level, MapDocument document,
        MapMarker marker)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(document);
        var properties = new List<KeyValuePair<string, string>>(12);
        var category = CategoryLabel(document, marker);
        if (category is not null)
        {
            properties.Add(Property("Category", category));
        }

        if (DaggerfallDungeonLegend.TryDecode(marker.Id, out var kind, out var slotIndex, out var ordinal) &&
            slotIndex < level.Blocks.Slots.Count)
        {
            var slot = level.Blocks.Slots[slotIndex];
            if (kind is DaggerfallDungeonLegend.StartBlock or DaggerfallDungeonLegend.Block)
            {
                AddBlock(properties, level, slot);
            }
            else if (DaggerfallDungeonLevel.BlockOf(slot) is { } block && ordinal < block.Objects.Count)
            {
                AddObject(properties, slot, block, block.Objects[ordinal]);
            }
        }

        properties.Add(Property("Map position (x, y)", Number(marker.Position.X) + ", " + Number(marker.Position.Y)));
        properties.Add(Property("Element ID", ElementId(marker.Id)));
        return new MapInspectionDetails(marker.Label.Length > 0 ? marker.Label : category ?? "Marker", properties);
    }

    /// <summary>A scene element's details, or null for an identity the scene does not place.</summary>
    /// <param name="entry">The entry the scene belongs to.</param>
    /// <param name="scene">The scene.</param>
    /// <param name="elementId">The element identity.</param>
    /// <returns>The geometry's details, or null.</returns>
    public static MapInspectionDetails? DescribeSceneElement(WorldEntry entry, DaggerfallDungeonSceneResult scene,
        ulong elementId)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(scene);
        if (elementId != DaggerfallDungeonLegend.GeometryElement)
        {
            return null;
        }

        var level = scene.Level;
        var resolved = level.Blocks.Slots.Count(static slot => slot.Resolution is { IsResolved: true });
        var properties = new List<KeyValuePair<string, string>>(7)
        {
            Property("Category", GeometryCategory),
            Property("Dungeon record", level.RecordSource),
            Property("Blocks", string.Create(CultureInfo.InvariantCulture,
                $"{resolved} of {level.Blocks.Slots.Count} slots resolve in {level.BlockSource}")),
            Property("Scene reader", DaggerfallDungeonSceneFormat.FormatId),
            Property("Background", ClassicSolidScreenBackground.InspectionText(scene.Document.ScreenBackground)),
            Property("Opens at", scene.Start.Describe()),
            Property("Element ID", ElementId(elementId))
        };
        return new MapInspectionDetails(entry.Label + ": " + level.PlaceName, properties);
    }

    /// <summary>
    ///     A dungeon block's lines; a 1995 demo's also states the grid cell its MAPDITEM stores, whose z the scene
    ///     negates (<see cref="DaggerfallDungeonRecord.TryFromDemo1995" />).
    /// </summary>
    private static void AddBlock(List<KeyValuePair<string, string>> properties, DaggerfallDungeonLevel level,
        DaggerfallSceneDungeonSlot slot)
    {
        var cell = slot.Cell;
        properties.Add(Property("Block", slot.Name ?? "(no block family)"));
        properties.Add(Property("Slot", string.Create(CultureInfo.InvariantCulture,
            $"{slot.Slot}, grid ({cell.X}, {cell.Z}), family {cell.BlockIndex}, number {cell.BlockNumber}")));
        if (level.Record.Layout == DaggerfallDungeonRecordLayout.Demo1995)
        {
            properties.Add(Property("Stored grid (x, z)", string.Create(CultureInfo.InvariantCulture,
                $"{cell.X}, {-cell.Z} (as MAPDITEM stores it; FALL.EXE 1995 offsets a block by -2048 z)")));
        }

        properties.Add(Property("Start flag", cell.IsStartingBlock ? "set (the dungeon's start block)" : "clear"));
        if (DaggerfallDungeonLevel.BlockOf(slot) is { } block)
        {
            properties.Add(Property("Objects", string.Create(CultureInfo.InvariantCulture,
                $"{block.Objects.Count} in {block.Block.Width} x {block.Block.Height} object lists; FALL.EXE loads lists {string.Join(", ", block.LoadedLists)}")));
        }
        else
        {
            properties.Add(Property("Resolution", slot.Resolution?.Reason ?? "the family index names no letter"));
        }
    }

    private static void AddObject(List<KeyValuePair<string, string>> properties, DaggerfallSceneDungeonSlot slot,
        DaggerfallSceneBlock block, DaggerfallSceneObject entry)
    {
        var value = entry.Object;
        properties.Add(Property("Block", string.Create(CultureInfo.InvariantCulture,
            $"{block.Name} (slot {slot.Slot}, grid ({slot.Cell.X}, {slot.Cell.Z}))")));
        properties.Add(Property("Object", string.Create(CultureInfo.InvariantCulture,
            $"{entry.Ordinal} in the block, list {entry.List}")));
        if (block.UnloadedReason(entry) is { } unloaded)
        {
            properties.Add(Property("Loaded by FALL.EXE", "no: " + unloaded));
        }

        var placed = new DaggerfallScenePlacedBlock(slot.Slot, block, slot.Cell.X, slot.Cell.Z);
        if (placed.DeletedReason(entry) is { } deleted)
        {
            properties.Add(Property("Kept by FALL.EXE", "no: " + deleted));
        }

        properties.Add(Property("Position in block (x, y, z)", string.Create(CultureInfo.InvariantCulture,
            $"{value.XPos}, {value.YPos}, {value.ZPos} (block units, Y down)")));
        if (value.Model is { } model)
        {
            var id = block.ModelId(model, out var reason);
            properties.Add(Property("Model", id is { } number
                ? "ARCH3D " + number.ToString(CultureInfo.InvariantCulture)
                : reason ?? "no ARCH3D id"));
            if (model.ModelIndex < block.Block.ModelReferences.Count)
            {
                var reference = block.Block.ModelReferences[model.ModelIndex];
                properties.Add(Property("Reference", string.Create(CultureInfo.InvariantCulture,
                    $"slot {model.ModelIndex}, '{reference.ModelId}' {reference.Description}")));
            }

            properties.Add(Property("Rotation (x, y, z)", string.Create(CultureInfo.InvariantCulture,
                $"{model.XRotation}, {model.YRotation}, {model.ZRotation} (2,048 a turn)")));
            if (model.Action is { } action)
            {
                properties.Add(Property("Action", string.Create(CultureInfo.InvariantCulture,
                    $"axis {action.Axis}, duration {action.Duration}, magnitude {action.Magnitude}")));
            }
        }
        else if (value.Flat is { } flat)
        {
            properties.Add(Property("Texture",
                DaggerfallDungeonMarkers.TextureLabel(flat.TextureArchive, flat.TextureRecord)));
            if (flat.TextureArchive == DaggerfallSceneFlats.EditorArchive)
            {
                properties.Add(Property("Editor flat",
                    "drawn by FALL.EXE only under its marker option; record 10 is the start marker, created only in the start block"));
            }
        }
        else if (value.Light is { } light)
        {
            properties.Add(Property("Light radius", light.Radius.ToString(CultureInfo.InvariantCulture)));
        }
    }

    /// <summary>
    ///     A location's exterior grid as FALL.EXE reads it (the record header's bytes 103 and 104) and where it is shown, or
    ///     why the game loads no block.
    /// </summary>
    private static string Exterior(DaggerfallLocation location)
    {
        var layout = DaggerfallExteriorLayout.Create(location, null);
        return layout.EmptyReason is { } reason
            ? "none: " + reason
            : string.Create(CultureInfo.InvariantCulture,
                $"{layout.Width} x {layout.Height} RMB blocks from ({layout.OriginX}, {layout.OriginZ}), shown by the location's Exterior entry");
    }

    private static string Buildings(DaggerfallLocation location)
    {
        if (location.Buildings.Count == 0)
        {
            return "none";
        }

        var census = location.Buildings.GroupBy(static building => building.BuildingType)
            .OrderByDescending(static group => group.Count())
            .ThenBy(static group => group.Key.ToString(), StringComparer.Ordinal)
            .Select(static group => string.Create(CultureInfo.InvariantCulture, $"{group.Key} x{group.Count()}"));
        return string.Create(CultureInfo.InvariantCulture, $"{location.Buildings.Count}: ") +
               string.Join(", ", census);
    }

    private static string Dungeon(DaggerfallLocation location)
    {
        if (location.Dungeon is not { } dungeon)
        {
            return "none";
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"{dungeon.Name}: {DaggerfallWorldLegend.DungeonTypeLabel(location.DungeonType)}, {dungeon.Blocks.Count} RDB blocks");
    }

    /// <summary>
    ///     What FALL.EXE's travel map draws of a location type (<see cref="DaggerfallTravelMapColors.Describe" />), and why
    ///     the marker shows BMT's hue instead when the install holds no readable FMAP_PAL.COL.
    /// </summary>
    private static string TravelMap(DaggerfallWorldMapResult map, DaggerfallLocationType type)
    {
        var dot = DaggerfallTravelMapColors.Describe(type);
        return map.TravelColorsReason is { } reason && DaggerfallTravelMapColors.IsInTables(type)
            ? dot + "; drawn here in BMT's hue (" + reason + ")"
            : dot;
    }

    /// <summary>The legend label of a marker's category, or null when it names none.</summary>
    internal static string? CategoryLabel(MapDocument document, MapMarker marker)
    {
        var categories = document.Legend.Categories;
        return marker.CategoryIndex >= 0 && marker.CategoryIndex < categories.Count
            ? categories[marker.CategoryIndex].Label
            : null;
    }

    /// <summary>One Inspection property.</summary>
    internal static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }

    /// <summary>A map coordinate, without trailing zeros.</summary>
    internal static string Number(double value)
    {
        return value.ToString("0.###", CultureInfo.InvariantCulture);
    }

    /// <summary>An element identity as the World tab prints a FormID: hexadecimal, all digits.</summary>
    internal static string ElementId(ulong id)
    {
        return "0x" + id.ToString("X16", CultureInfo.InvariantCulture);
    }
}
