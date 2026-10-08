using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Tactics;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Tactics;

/// <summary>
///     What the world viewer's Inspection panel shows for a Fallout Tactics map marker, and the map presentation that
///     carries it (slice S6).
/// </summary>
/// <remarks>
///     <para>
///         The title is the marker's label; the properties are read back from the decoded record the marker's element
///         identity names (<see cref="TacticsWorldLegend.TryDecode" />). An entity: its legend category, class, slot,
///         <c>Display Name</c>, entity file (<c>EntPath</c>) and sprite, its position in tile units and its frame translation
///         as stored (quarter units), its frame rotation as stored, the region it stands in, its map position and the size
///         of its property bag. A world zone: its name, its box in tile units and as stored, its stored color and flag, and
///         that its floor face is what the map outlines. A region: its index and cell, the tile-unit square it covers, its
///         tiles by type and their height range, and the lattice height. Every card ends with the element identity.
///         Property names are English, as the World tab's are; no value is given a meaning the decode does not establish.
///     </para>
///     <para>
///         No 3D presentation exists: Fallout Tactics entries offer maps only.
///     </para>
/// </remarks>
internal static class TacticsWorldInspection
{
    /// <summary>The name of the entity property that names the entity's template file.</summary>
    public const string EntityPathProperty = "EntPath";

    /// <summary>
    ///     The map presentation of an entry: its document, the materialized marker bridge the host would build itself, and
    ///     the marker descriptions over that bridge.
    /// </summary>
    /// <param name="entry">The entry, which offers a map.</param>
    /// <param name="map">The entry's map (<see cref="TacticsWorldMapBuilder" />).</param>
    /// <returns>The presentation.</returns>
    public static WorldMapPresentation MapPresentation(WorldEntry entry, TacticsWorldMapResult map)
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

    /// <summary>A marker's inspection details (see the type remarks).</summary>
    /// <param name="map">The map holding the marker.</param>
    /// <param name="marker">The marker.</param>
    /// <returns>The details.</returns>
    public static MapInspectionDetails DescribeMarker(TacticsWorldMapResult map, MapMarker marker)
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

        if (TacticsWorldLegend.TryDecode(marker.Id, out var family, out var ordinal))
        {
            switch (family)
            {
                case TacticsWorldLegend.EntityFamily:
                    AddEntity(properties, map, ordinal);
                    break;
                case TacticsWorldLegend.ZoneFamily when ordinal < map.World.Zones.Count:
                    AddZone(properties, map.World.Zones[(int)ordinal]);
                    break;
                case TacticsWorldLegend.RegionFamily when ordinal < map.Regions.Count:
                    AddRegion(properties, map, (int)ordinal);
                    break;
                default:
                    // A record past its list: nothing to read back.
                    break;
            }
        }

        properties.Add(Property("Map position (screen pixels)", Point(marker.Position)));
        properties.Add(Property("Element ID", ElementId(marker.Id)));
        var title = marker.Label.Length > 0 ? marker.Label : category ?? "Marker";
        return new MapInspectionDetails(title, properties);
    }

    /// <summary>Describes a map occurrence through the presentation's bridge.</summary>
    /// <exception cref="ArgumentException">The occurrence is not a marker of this map.</exception>
    private static MapInspectionDetails DescribeTarget(TacticsWorldMapResult map, MaterializedMarkerTargets elements,
        Dictionary<ulong, MapMarker> markers, InspectionTarget target)
    {
        if (elements.TryGetElementId(target, out var id) && markers.TryGetValue(id, out var marker))
        {
            return DescribeMarker(map, marker);
        }

        throw new ArgumentException("The occurrence is not a marker of this Fallout Tactics mission map.",
            nameof(target));
    }

    /// <summary>The properties a placed entity gives.</summary>
    private static void AddEntity(List<KeyValuePair<string, string>> properties, TacticsWorldMapResult map, long slot)
    {
        var world = map.World;
        var entity = world.Entities.FirstOrDefault(candidate => candidate.Slot == slot);
        if (entity is null || !entity.TryGetFrame(out var frame))
        {
            return;
        }

        var culture = CultureInfo.InvariantCulture;
        var position = TacticsWorldMarkers.Position(entity);
        properties.Add(Property("Class", entity.ClassName));
        properties.Add(Property("Slot", string.Create(culture, $"{entity.Slot} of {world.EntitySlotCapacity}")));
        if (entity.DisplayName is { Length: > 0 } name)
        {
            properties.Add(Property("Display name", name));
        }

        if (Text(entity, EntityPathProperty) is { Length: > 0 } path)
        {
            properties.Add(Property("Entity file", path));
        }

        if (entity.SpritePath is { Length: > 0 } sprite)
        {
            properties.Add(Property("Sprite", sprite));
        }

        properties.Add(Property("Position (x, height, z; tile units)", Vector(position)));
        properties.Add(Property("Frame translation (quarter units, as stored)",
            Vector(new Vector3(frame.M41, frame.M42, frame.M43))));
        properties.Add(Property("Frame rotation (rows, as stored)", Rotation(frame)));
        properties.Add(Property("Region (column, row)", RegionOf(world, position.X, position.Z)));
        properties.Add(Property("Property bag", string.Create(culture, $"{entity.Properties.Count} properties")));
    }

    /// <summary>The properties a world zone gives.</summary>
    private static void AddZone(List<KeyValuePair<string, string>> properties, TacticsWorldZone zone)
    {
        var culture = CultureInfo.InvariantCulture;
        var (minimum, maximum) = TacticsWorldFrame.ZoneBox(zone);
        properties.Add(Property("Name", zone.Name));
        properties.Add(Property("Box (tile units)",
            "x " + Number(minimum.X) + " to " + Number(maximum.X) + ", height " + Number(minimum.Y) + " to " +
            Number(maximum.Y) + ", z " + Number(minimum.Z) + " to " + Number(maximum.Z)));
        properties.Add(Property("Box (quarter units, as stored)",
            Vector(zone.Minimum) + " to " + Vector(zone.Maximum)));
        properties.Add(Property("Stored color (three floats)", Vector(zone.Colour)));
        properties.Add(Property("Flag", zone.Flag.ToString(culture)));
        properties.Add(Property("Map outline",
            TacticsWorldFrame.ZoneFloor(zone).Count > 0
                ? "the box's floor face, at its least height"
                : "none: the box's floor face has no extent"));
    }

    /// <summary>The properties a region gives.</summary>
    private static void AddRegion(List<KeyValuePair<string, string>> properties, TacticsWorldMapResult map, int index)
    {
        var culture = CultureInfo.InvariantCulture;
        var world = map.World;
        var census = map.Regions[index];
        var (column, row) = TacticsWorldFrame.RegionCell(world, index);
        var (x, z) = TacticsWorldFrame.RegionCorner(world, column, row);
        const int Size = TacticsMissionWorld.RegionSize;
        properties.Add(Property("Region", string.Create(culture,
            $"{index} of {world.RegionsX * world.RegionsZ} ({world.RegionsX} x {world.RegionsZ})")));
        properties.Add(Property("Cell (column, row)", string.Create(culture, $"{column}, {row}")));
        properties.Add(Property("Square (tile units)", string.Create(culture,
            $"x {x} to {x + Size}, z {z} to {z + Size}")));
        properties.Add(Property("Tiles", Tiles(census)));
        if (census.LowestBase is { } lowest && census.HighestTop is { } highest)
        {
            properties.Add(Property("Heights (tile units)",
                string.Create(culture, $"{lowest} (lowest base) to {highest} (highest top)")));
        }

        properties.Add(Property("Lattice height", string.Create(culture,
            $"{map.ReferenceHeight} (the mission's most common floor top; the lines and this marker lie on it)")));
    }

    /// <summary>A region's tile count and its tiles by type.</summary>
    private static string Tiles(TacticsWorldRegionCensus census)
    {
        if (census.Tiles == 0)
        {
            return "none";
        }

        var culture = CultureInfo.InvariantCulture;
        var types = census.ByType.OrderBy(static pair => (int)pair.Key)
            .Select(pair => string.Create(culture, $"{TypeName(pair.Key)} {pair.Value:N0}"));
        return string.Create(culture, $"{census.Tiles:N0}: ") + string.Join(", ", types);
    }

    /// <summary>A tile type's name, or its raw value for one outside the five the reader names.</summary>
    private static string TypeName(TacticsTileType type)
    {
        return Enum.IsDefined(type)
            ? type.ToString()
            : string.Create(CultureInfo.InvariantCulture, $"type {(int)type}");
    }

    /// <summary>The region holding a tile-unit point, or that it lies outside the region grid.</summary>
    private static string RegionOf(TacticsMissionWorld world, double x, double z)
    {
        return TacticsWorldFrame.TryGetRegion(world, x, z, out var column, out var row)
            ? string.Create(CultureInfo.InvariantCulture, $"{column}, {row}")
            : "outside the region grid";
    }

    /// <summary>The text of a named property, or null when the bag has none.</summary>
    private static string? Text(TacticsWorldEntity entity, string name)
    {
        var match = entity.Properties.Where(property => string.Equals(property.Name, name, StringComparison.Ordinal))
            .Select(static property => (TacticsProperty?)property).FirstOrDefault();
        return match is { } found ? TacticsCursor.PropertyText(found) : null;
    }

    /// <summary>A frame's 3 x 3 rotation as stored, or <c>identity</c>.</summary>
    private static string Rotation(Matrix4x4 frame)
    {
        if ((frame with { M41 = 0f, M42 = 0f, M43 = 0f }).IsIdentity)
        {
            return "identity";
        }

        return "(" + Vector(new Vector3(frame.M11, frame.M12, frame.M13)) + "), (" +
               Vector(new Vector3(frame.M21, frame.M22, frame.M23)) + "), (" +
               Vector(new Vector3(frame.M31, frame.M32, frame.M33)) + ")";
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }

    /// <summary>Three coordinates without trailing zeros.</summary>
    private static string Vector(Vector3 value)
    {
        return Number(value.X) + ", " + Number(value.Y) + ", " + Number(value.Z);
    }

    /// <summary>A map point without trailing zeros.</summary>
    private static string Point(MapPoint point)
    {
        return Number(point.X) + ", " + Number(point.Y);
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
