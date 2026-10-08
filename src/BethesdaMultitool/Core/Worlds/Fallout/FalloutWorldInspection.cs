using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Core.Utils;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Fallout;

/// <summary>
///     What the world viewer shows for a Fallout map's markers and tiles, and the presentation that carries it (slice S6).
/// </summary>
/// <remarks>
///     <para>
///         <b>Selection.</b> The element bridge numbers the materialized markers, then one occurrence per tile with a floor
///         or a roof (<see cref="FalloutWorldMapResult.Cells" />, as (column, row)). The inspection provider asks the marker
///         hit test first (<see cref="MapMarkerInspectionProvider" />) and, only when no marker is hit, returns the tile whose
///         picking cell holds the point (<see cref="FalloutWorldFrame.TryGetTile" />) as a map-cell result. It stands in for
///         the shared grid fallback, which needs an axis-aligned <see cref="MapGrid" /> this lattice cannot be.
///     </para>
///     <para>
///         <b>Markers.</b> The title is the marker's label; the properties, read back from the object's record through its
///         element identity (<see cref="FalloutWorldLegend.TryDecode" />), are the legend category, the prototype (id,
///         family, <c>.LST</c> file, name and the <c>FPRO</c> record Explore's records list shows), the hex and anchor, the
///         elevation, the rotation, the art id and the file it names, the flags, the draw offset, the script, the inventory,
///         an exit grid's destination, the source record and the element identity. The start shows the header's hex,
///         elevation and rotation.
///     </para>
///     <para>
///         <b>Tiles.</b> The title is the tile's (column, row); the properties are the square index, the floor and roof
///         words with the <c>ART\TILES\TILES.LST</c> file each art index names (0-based, the tile renderer's own lookup),
///         their flag bits, and the elevation; the selection outline is the tile's 80 x 36 bitmap rectangle.
///     </para>
/// </remarks>
internal static class FalloutWorldInspection
{
    /// <summary>The map presentation of an entry: its document, the element bridge with tiles, the inspection and descriptions.</summary>
    /// <param name="entry">The entry, which offers a map.</param>
    /// <param name="map">The entry's map (<see cref="FalloutWorldMapBuilder" />).</param>
    /// <returns>The presentation.</returns>
    public static WorldMapPresentation MapPresentation(WorldEntry entry, FalloutWorldMapResult map)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(map);
        var document = map.Document;
        var elements = new MaterializedMarkerTargets(document.Domain, document.Layers, map.Cells);
        var markers = new Dictionary<ulong, MapMarker>();
        foreach (var marker in document.Layers.SelectMany(static layer => layer.Markers))
        {
            markers[marker.Id] = marker;
        }

        return new WorldMapPresentation(entry, document)
        {
            Elements = elements,
            Inspection = new TileInspectionProvider(document, elements),
            Describe = target => DescribeOccurrence(map.Content, document, elements, markers, target),
            DescribeHover = target => HoverText(map.Content, elements, markers, target)
        };
    }

    /// <summary>A marker's inspection details (see the type remarks).</summary>
    /// <param name="content">What the map was built from.</param>
    /// <param name="document">The map document holding the marker.</param>
    /// <param name="marker">The marker.</param>
    /// <returns>The details.</returns>
    public static MapInspectionDetails DescribeMarker(FalloutWorldMapContent content, MapDocument document,
        MapMarker marker)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(document);
        var categories = document.Legend.Categories;
        var category = marker.CategoryIndex >= 0 && marker.CategoryIndex < categories.Count
            ? categories[marker.CategoryIndex].Label
            : null;
        var properties = new List<KeyValuePair<string, string>>(18);
        if (category is not null)
        {
            properties.Add(Property("Category", category));
        }

        if (FalloutWorldLegend.TryDecode(marker.Id, out var family, out var elevation, out var ordinal))
        {
            if (family == FalloutWorldLegend.StartFamily)
            {
                AddStart(properties, content);
            }
            else if (ordinal < content.Objects.Count)
            {
                AddObject(properties, content, content.Objects[ordinal], elevation, ordinal);
            }
        }

        properties.Add(Property("Anchor (screen pixels)", Number(marker.Position.X) + ", " + Number(marker.Position.Y)));
        properties.Add(Property("Element ID", ElementId(marker.Id)));
        var title = marker.Label.Length > 0 ? marker.Label : category ?? "Marker";
        return new MapInspectionDetails(title, properties);
    }

    /// <summary>A tile's inspection details (see the type remarks).</summary>
    /// <param name="content">What the map was built from.</param>
    /// <param name="column">The tile column.</param>
    /// <param name="row">The tile row.</param>
    /// <returns>The details, outlined by the tile's bitmap rectangle.</returns>
    public static MapInspectionDetails DescribeTile(FalloutWorldMapContent content, int column, int row)
    {
        ArgumentNullException.ThrowIfNull(content);
        var culture = CultureInfo.InvariantCulture;
        var index = row * FalloutMapFile.GridWidth + column;
        var tile = content.Tiles[index];
        var floor = TileWord("floor", tile.FloorId, tile.HasFloor, content.TileNames);
        if (tile.FloorHidden)
        {
            floor += ", hidden (bit 12: the floor renderer skips it)";
        }

        var roof = TileWord("roof", tile.RoofId, tile.HasRoof, content.TileNames);
        if (tile.HasRoof)
        {
            roof += string.Create(culture, $", drawn {FalloutMapLevel2DSource.RoofLift} pixels above the cell");
        }

        if (tile.RoofFlagged)
        {
            roof += ", bit 12 set (the loader clears it)";
        }

        var properties = new List<KeyValuePair<string, string>>(7)
        {
            Property("Category", "Floor tile"),
            Property("Tile (column, row)", string.Create(culture, $"{column}, {row}")),
            Property("Square index", index.ToString(culture)),
            Property("Floor", floor),
            Property("Roof", roof),
            Property("Words (roof, floor)", string.Create(culture, $"0x{tile.Roof:X4}, 0x{tile.Floor:X4}")),
            Property("Elevation", ElevationText(content))
        };
        return new MapInspectionDetails(string.Create(culture, $"Tile {column}, {row}"), properties,
            FalloutWorldFrame.TileBounds(column, row));
    }

    /// <summary>Describes a map occurrence: a marker through the bridge, else a tile.</summary>
    /// <exception cref="ArgumentException">The occurrence is neither a marker nor a tile of this map.</exception>
    private static MapInspectionDetails DescribeOccurrence(FalloutWorldMapContent content, MapDocument document,
        MaterializedMarkerTargets elements, Dictionary<ulong, MapMarker> markers, InspectionTarget target)
    {
        if (elements.TryGetElementId(target, out var id) && markers.TryGetValue(id, out var marker))
        {
            return DescribeMarker(content, document, marker);
        }

        if (elements.TryGetCell(target, out var cell))
        {
            return DescribeTile(content, cell.Column, cell.Row);
        }

        throw new ArgumentException("The occurrence is not a marker or a tile of this Fallout map.", nameof(target));
    }

    /// <summary>The status-line text of an occurrence: a marker's label, or a tile's floor and roof.</summary>
    private static string? HoverText(FalloutWorldMapContent content, MaterializedMarkerTargets elements,
        Dictionary<ulong, MapMarker> markers, InspectionTarget target)
    {
        if (elements.TryGetElementId(target, out var id) && markers.TryGetValue(id, out var marker))
        {
            return marker.Label;
        }

        if (!elements.TryGetCell(target, out var cell))
        {
            return null;
        }

        var tile = content.Tiles[cell.Row * FalloutMapFile.GridWidth + cell.Column];
        return string.Create(CultureInfo.InvariantCulture,
            $"Tile {cell.Column}, {cell.Row}: floor {TileFile(tile.FloorId, tile.HasFloor, content.TileNames)}, roof {TileFile(tile.RoofId, tile.HasRoof, content.TileNames)}");
    }

    /// <summary>The properties of the header's start.</summary>
    private static void AddStart(List<KeyValuePair<string, string>> properties, FalloutWorldMapContent content)
    {
        var map = content.Map;
        properties.Add(Property("Hex (column, row)", Hex((int)map.PlayerHex)));
        properties.Add(Property("Elevation", ElevationText(content)));
        properties.Add(Property("Rotation", map.PlayerRotation.ToString(CultureInfo.InvariantCulture)));
        properties.Add(Property("Source", FileName(content) + " header (+20 hex, +24 elevation, +28 rotation)"));
    }

    /// <summary>The properties of a placed object's record.</summary>
    private static void AddObject(List<KeyValuePair<string, string>> properties, FalloutWorldMapContent content,
        FalloutMapObject item, int elevation, int ordinal)
    {
        var culture = CultureInfo.InvariantCulture;
        properties.Add(Property("Prototype", Prototype(item, content.Prototypes.GetValueOrDefault(item.ProtoId))));
        if (content.Prototypes.GetValueOrDefault(item.ProtoId) is { RecordFormId: { } record })
        {
            properties.Add(Property("Record", string.Create(culture,
                $"{FalloutRecordSource.PrototypeRecordType} 0x{record:X8}")));
        }

        properties.Add(Property("Hex (column, row)", Hex(item.Hex)));
        properties.Add(Property("Elevation", ElevationText(content)));
        properties.Add(Property("Rotation", item.Rotation.ToString(culture)));
        var art = content.ArtFiles.GetValueOrDefault(item.FrameId);
        properties.Add(Property("Art", art is null
            ? string.Create(culture, $"0x{item.FrameId:X8} (its list names no file)")
            : string.Create(culture, $"0x{item.FrameId:X8} ({art}), frame {item.Frame}")));
        properties.Add(Property("Flags", Flags(item)));
        if (item.OffsetX != 0 || item.OffsetY != 0)
        {
            properties.Add(Property("Draw offset", string.Create(culture, $"{item.OffsetX}, {item.OffsetY}")));
        }

        if (item.ScriptId != -1)
        {
            properties.Add(Property("Script", string.Create(culture, $"id 0x{item.ScriptId:X8}, index {item.ScriptIndex}")));
        }

        if (item.Inventory.Count > 0)
        {
            properties.Add(Property("Inventory", string.Create(culture,
                $"stacks {item.Inventory.Count}, items {item.Inventory.Sum(static stack => (long)stack.Quantity)}")));
        }

        if (FalloutWorldMarkers.TryReadExit(item, out var exit))
        {
            properties.Add(Property("Destination", Destination(exit, content.Table)));
        }

        properties.Add(Property("Source", string.Create(culture,
            $"{FileName(content)} elevation {elevation} object {ordinal}")));
    }

    /// <summary>A prototype's id, family, file and name.</summary>
    private static string Prototype(FalloutMapObject item, FalloutWorldPrototype? prototype)
    {
        var culture = CultureInfo.InvariantCulture;
        var family = item.Type is >= FalloutProType.Item and <= FalloutProType.Misc
            ? item.Type.ToString().ToLowerInvariant()
            : "unknown family";
        var text = string.Create(culture, $"0x{item.ProtoId:X8} ({family}, line {item.ProtoId & 0xFFFFFF}");
        if (prototype?.FileName is { } file)
        {
            text += ": " + file;
        }

        text += ")";
        return prototype?.Name is { } name ? text + " " + name : text;
    }

    /// <summary>An exit grid's destination.</summary>
    private static string Destination(FalloutWorldExit exit, FalloutWorldMapTable table)
    {
        var culture = CultureInfo.InvariantCulture;
        if (table.StemOf(exit.Map) is not { } stem)
        {
            return string.Create(culture,
                $"map {exit.Map} (not a map index; its meaning is not established), hex {exit.Hex}, elevation {exit.Elevation}, rotation {exit.Rotation}");
        }

        var elevationName = table.Find(stem)?.ElevationName(exit.Elevation);
        var elevation = elevationName is null
            ? exit.Elevation.ToString(culture)
            : string.Create(culture, $"{exit.Elevation} ({elevationName})");
        var hex = exit.Hex >= 0 && exit.Hex < FalloutMapFile.HexGridWidth * FalloutMapFile.HexGridHeight
            ? Hex(exit.Hex)
            : exit.Hex.ToString(culture);
        return string.Create(culture,
            $"map {exit.Map} ({stem.ToUpperInvariant()}), hex {hex}, elevation {elevation}, rotation {exit.Rotation}");
    }

    /// <summary>A hex index and its column and row on the 200 x 200 grid.</summary>
    private static string Hex(int hex)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"{hex} ({hex % FalloutMapFile.HexGridWidth}, {hex / FalloutMapFile.HexGridWidth})");
    }

    /// <summary>An object's flag word and the bits the renderer reads.</summary>
    private static string Flags(FalloutMapObject item)
    {
        var bits = new List<string>(2);
        if (item.IsHidden)
        {
            bits.Add("hidden: not drawn");
        }

        if (item.IsFlat)
        {
            bits.Add("flat: drawn under the others");
        }

        var word = string.Create(CultureInfo.InvariantCulture, $"0x{item.Flags:X8}");
        return bits.Count == 0 ? word : word + " (" + string.Join(", ", bits) + ")";
    }

    /// <summary>A tile word's art index and the file it names.</summary>
    private static string TileWord(string kind, int artIndex, bool present, IReadOnlyList<string> names)
    {
        return present
            ? string.Create(CultureInfo.InvariantCulture, $"art index {artIndex} ({TileFile(artIndex, true, names)})")
            : string.Create(CultureInfo.InvariantCulture, $"none (art index {artIndex}: no {kind})");
    }

    /// <summary>The file a tile art index names, "none" for an empty one.</summary>
    private static string TileFile(int artIndex, bool present, IReadOnlyList<string> names)
    {
        if (!present)
        {
            return "none";
        }

        return artIndex < names.Count ? names[artIndex] : "past TILES.LST";
    }

    /// <summary>The elevation shown and its automap name.</summary>
    private static string ElevationText(FalloutWorldMapContent content)
    {
        var number = content.Elevation.ToString(CultureInfo.InvariantCulture);
        return content.ElevationName is { } name ? number + " (" + name + ")" : number;
    }

    /// <summary>The map file's name.</summary>
    private static string FileName(FalloutWorldMapContent content)
    {
        return EnginePath.FileName(content.Map.File.Path);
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

    /// <summary>
    ///     The map's inspection: ranked marker hits first, else the tile under the point (see the type remarks). Immutable
    ///     and safe for concurrent queries.
    /// </summary>
    internal sealed class TileInspectionProvider : IInspectionProvider<MapInspectionContext>
    {
        private readonly MaterializedMarkerTargets _elements;
        private readonly MapMarkerInspectionProvider _markers;

        /// <summary>Binds a document to its bridge.</summary>
        /// <param name="document">The map document.</param>
        /// <param name="elements">The bridge, with the selectable tiles as its cells.</param>
        public TileInspectionProvider(MapDocument document, MaterializedMarkerTargets elements)
        {
            ArgumentNullException.ThrowIfNull(document);
            ArgumentNullException.ThrowIfNull(elements);
            _elements = elements;
            _markers = new MapMarkerInspectionProvider(document, elements, static _ => null);
        }

        /// <inheritdoc />
        public InspectionDomain Domain => _markers.Domain;

        /// <inheritdoc />
        public IReadOnlyList<InspectionResult> Query(MapInspectionContext context,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(context);
            var hits = _markers.Query(context, cancellationToken);
            if (hits.Count > 0)
            {
                return hits;
            }

            if (FalloutWorldFrame.TryGetTile(context.Point, out var column, out var row) &&
                _elements.TryGetCellTarget(new MapGridCell(column, row), out var target))
            {
                return [new InspectionResult(target, InspectionHitKind.MapCell)];
            }

            return [];
        }
    }
}
