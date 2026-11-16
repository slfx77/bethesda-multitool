using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.OblivionMobile;

/// <summary>
///     What the world viewer's Inspection panel shows for an Oblivion mobile map marker, and the map presentation that
///     carries it (slice S6). Oblivion mobile is two-dimensional: there is no scene presentation.
/// </summary>
/// <remarks>
///     The title is the marker's label (its category when it has none); the properties, read back from the marker's cell
///     through its element identity (<see cref="OblivionMobileWorldLegend.TryDecode" />), are the legend category, the
///     cell (column i, row j), the engine world position of the cell's corner (128 units a cell), for a live object tile
///     its layer, its tile id and the atlas frame it draws from (or why it draws none), every tile layer's id at the cell,
///     the cell's passability and what the value means, the source (file and cell index), the level's <c>OMAP</c> record
///     (the record Explore's records list shows, <see cref="OblivionMobileRecordSource.TileMapFormId" />) and the element
///     identity. A script placement's properties are the facts its layer recorded
///     (<see cref="OblivionMobileWorldScriptLayers" />), each naming where it comes from. Property names are English, as
///     the World tab's are.
/// </remarks>
internal static class OblivionMobileWorldInspection
{
    /// <summary>
    ///     The map presentation of an entry: its document, the materialized marker bridge the host would build itself, and
    ///     the marker descriptions over that bridge.
    /// </summary>
    /// <param name="entry">The entry, which offers a map.</param>
    /// <param name="map">The entry's map (<see cref="OblivionMobileWorldMapBuilder" />).</param>
    /// <returns>The presentation.</returns>
    public static WorldMapPresentation MapPresentation(WorldEntry entry, OblivionMobileWorldMapResult map)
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
    /// <param name="map">The map holding the marker: its document, its level and its script placements' facts.</param>
    /// <param name="marker">The marker.</param>
    /// <returns>The details.</returns>
    public static MapInspectionDetails DescribeMarker(OblivionMobileWorldMapResult map, MapMarker marker)
    {
        ArgumentNullException.ThrowIfNull(map);
        var level = map.Level;
        var categories = map.Document.Legend.Categories;
        var category = marker.CategoryIndex >= 0 && marker.CategoryIndex < categories.Count
            ? categories[marker.CategoryIndex].Label
            : null;
        var properties = new List<KeyValuePair<string, string>>(12);
        if (category is not null)
        {
            properties.Add(Property("Category", category));
        }

        if (map.PlacementFacts.TryGetValue(marker.Id, out var facts))
        {
            properties.AddRange(facts);
        }
        else if (level.Map is { } tileMap &&
                 OblivionMobileWorldLegend.TryDecode(marker.Id, out var family, out var index) &&
                 index < tileMap.CellCount)
        {
            AddCell(properties, level, tileMap, family, index);
        }

        properties.Add(Property("Element ID", ElementId(marker.Id)));
        var title = marker.Label.Length > 0 ? marker.Label : category ?? "Marker";
        return new MapInspectionDetails(title, properties);
    }

    /// <summary>What a value of the passability layer means.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The meaning.</returns>
    public static string Passability(byte value)
    {
        if (value == 0)
        {
            return "0 (open)";
        }

        if (value == 1)
        {
            return "1 (blocked)";
        }

        return OblivionMobileWorldLevel.IsHalfBlocker(value)
            ? string.Create(CultureInfo.InvariantCulture,
                $"{value} (half-cell blocker; which half it blocks is not established)")
            : string.Create(CultureInfo.InvariantCulture, $"{value} (a value retail never uses)");
    }

    /// <summary>Describes a map occurrence through the presentation's bridge.</summary>
    /// <exception cref="ArgumentException">The occurrence is not a marker of this map.</exception>
    private static MapInspectionDetails DescribeTarget(OblivionMobileWorldMapResult map,
        MaterializedMarkerTargets elements, Dictionary<ulong, MapMarker> markers, InspectionTarget target)
    {
        if (elements.TryGetElementId(target, out var id) && markers.TryGetValue(id, out var marker))
        {
            return DescribeMarker(map, marker);
        }

        throw new ArgumentException("The occurrence is not a marker of this Oblivion mobile level map.", nameof(target));
    }

    /// <summary>The properties a marker's cell gives (see the type remarks).</summary>
    private static void AddCell(List<KeyValuePair<string, string>> properties, OblivionMobileWorldLevel level,
        OblivionMobileTileMap map, int family, int index)
    {
        var culture = CultureInfo.InvariantCulture;
        var i = index % map.Width;
        var j = index / map.Width;
        var (worldX, worldY) = OblivionMobileWorldFrame.WorldCorner(i, j);
        properties.Add(Property("Cell (column i, row j)", string.Create(culture, $"{i}, {j}")));
        properties.Add(Property("World position of the cell's corner",
            string.Create(culture, $"{worldX}, {worldY} (128 units a cell)")));
        if (family == OblivionMobileWorldLegend.LiveTileFamily)
        {
            var tile = map.ForegroundLayer[index];
            var last = map.TileLayers.Count;
            properties.Add(Property("Layer", string.Create(culture,
                $"tile layer {last} of {last}, the live object layer (.jtm layer {last}, counting passability as 0)")));
            properties.Add(Property("Tile id", tile.ToString(culture)));
            properties.Add(Property("Atlas frame", Frame(level, tile)));
        }

        properties.Add(Property("Tiles at the cell (layers 1 to " + map.TileLayers.Count.ToString(culture) + ")",
            Tiles(map, i, j)));
        properties.Add(Property("Passability", Passability(map.Passability[index])));
        properties.Add(Property("Source",
            string.Create(culture, $"{level.FileName}, cell index {index} (j * {map.Width} + i)")));
        properties.Add(Property("Record",
            string.Create(culture, $"{OblivionMobileRecordSource.TileMapRecordType} 0x{level.FormId:X8}")));
    }

    /// <summary>The atlas frame a tile draws from, or why it draws none.</summary>
    private static string Frame(OblivionMobileWorldLevel level, byte tile)
    {
        var culture = CultureInfo.InvariantCulture;
        if (level.Atlas is not { } atlas)
        {
            return "none: no tile art (" + level.ArtReason + ")";
        }

        if (!atlas.TryGetTile(tile, out var frame, out var sheet))
        {
            return string.Create(culture, $"none: {level.AtlasName} defines no tile {tile}");
        }

        var mirror = frame.Mirror ? ", mirrored" : string.Empty;
        return string.Create(culture,
            $"{level.AtlasName}: {sheet} at ({frame.SourceX}, {frame.SourceY}), {frame.Width} x {frame.Height}, " +
            $"drawn at ({frame.OffsetX}, {frame.OffsetY}) from the cell's diamond box{mirror}");
    }

    /// <summary>Every tile layer's id at a cell, in layer order (0 = nothing).</summary>
    private static string Tiles(OblivionMobileTileMap map, int i, int j)
    {
        return string.Join(", ", Enumerable.Range(1, map.TileLayers.Count)
            .Select(layer => map.Cell(layer, i, j).ToString(CultureInfo.InvariantCulture)));
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }

    /// <summary>An element identity as the World tab prints a FormID: hexadecimal, all digits.</summary>
    private static string ElementId(ulong id)
    {
        return "0x" + id.ToString("X16", CultureInfo.InvariantCulture);
    }
}
