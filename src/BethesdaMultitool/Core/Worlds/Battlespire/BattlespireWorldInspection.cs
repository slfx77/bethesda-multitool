using System.Globalization;
using BethesdaMultitool.Core.Formats.Battlespire;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>
///     What the world viewer's Inspection panel shows for a Battlespire map marker or scene element, and the presentations
///     that carry it (slice S6).
/// </summary>
/// <remarks>
///     <para>
///         <b>Markers.</b> The title is the marker's label (its category when it has none); the properties, read back from
///         the marker's row through its element identity (<see cref="BattlespireWorldLegend.TryDecode" />), are the legend
///         category, the source row (group, ordinal and, when the level's chunks are located, the chunk as the scene's census
///         names it), the world position (x, height, z; height is minus the stored Y-down y) and the POSI as stored, what the
///         row names (sprite, mesh, light values, IDNB), what GAME.EXE does with a FLAD (a marker it never draws, or a drawn
///         flat and what other game states do to it) and the element identity. Property names are English, as the World
///         tab's object properties are.
///     </para>
///     <para>
///         <b>Scene.</b> A Battlespire scene places one element, the level's composed geometry
///         (<see cref="BattlespireWorldLegend.GeometryElement" />), described by its level, its rows, the light it is drawn
///         with (plan slice B10), the walk (<see cref="BattlespireWalkMotion.Summary" />), the screen background its
///         document declares (the frame clear, <see cref="BattlespireWorldSceneBuilder.FrameClear" />, read back through
///         <see cref="ClassicSolidScreenBackground.InspectionText" />) and where the scene opened; any other identity (a map
///         marker carried over from 2D) has no scene element and no description.
///     </para>
/// </remarks>
internal static class BattlespireWorldInspection
{
    /// <summary>The category the composed geometry is described under.</summary>
    public const string GeometryCategory = "Level geometry";

    /// <summary>The note on the first start marker when the 3D view opens there.</summary>
    public const string OpensHereNote =
        "the 3D view opens here: GAME.EXE's loader keeps the first start marker at [0x3C338C], and LoadMap drops the " +
        "feet onto the topmost placed surface from 64 above to 1,024 below it";

    /// <summary>The note on a FLAD a STRU record of kind 0x65 names, where the 3D view opens.</summary>
    public const string RecordOpensHereNote =
        "the 3D view opens here: a STRU record of kind 0x65 makes GAME.EXE's loader store this FLAD at [0x3C338C] over " +
        "the first start marker, and LoadMap drops the feet onto the topmost placed surface from 64 above to 1,024 " +
        "below it";

    /// <summary>What a lit scene's light leaves out (plan slice B10), after its rows.</summary>
    public const string LitNote =
        "faces and drawn flats baked unlit at the HTBL rows of that ambient plus the level's LITD point lights (each face " +
        "sampled once, at its centroid); the player light, object-carried lights, the LITD flicker and haze not applied";

    /// <summary>Why a level no LEVELS.TXT line names is drawn unlit.</summary>
    public const string UnlitNote =
        "none: no LEVELS.TXT line names this level, so GAME.EXE gives it no ambient; drawn at full HICL light and shaded " +
        "by the viewer's light, as read";

    /// <summary>
    ///     The map presentation of an entry: its document, the materialized marker bridge the host would build itself, and
    ///     the marker descriptions over that bridge.
    /// </summary>
    /// <param name="entry">The entry, which offers a map.</param>
    /// <param name="map">The entry's map (<see cref="BattlespireWorldMapBuilder" />).</param>
    /// <returns>The presentation.</returns>
    public static WorldMapPresentation MapPresentation(WorldEntry entry, BattlespireWorldMapResult map)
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
            Describe = target => DescribeTarget(map.Level, document, elements, markers, target)
        };
    }

    /// <summary>The scene presentation of an entry, describing its one geometry element.</summary>
    /// <param name="entry">The entry, which offers a scene.</param>
    /// <param name="scene">The entry's scene (<see cref="BattlespireWorldSceneBuilder" />).</param>
    /// <returns>The presentation.</returns>
    public static WorldScenePresentation ScenePresentation(WorldEntry entry, BattlespireWorldSceneResult scene)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(scene);
        return new WorldScenePresentation(entry, scene.Document)
        {
            DescribeElement = element => DescribeSceneElement(entry, scene, element)
        };
    }

    /// <summary>A marker's inspection details (see the type remarks).</summary>
    /// <param name="level">The level the map was built from.</param>
    /// <param name="document">The map document holding the marker.</param>
    /// <param name="marker">The marker.</param>
    /// <returns>The details.</returns>
    public static MapInspectionDetails DescribeMarker(BattlespireWorldLevel level, MapDocument document,
        MapMarker marker)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(document);
        var categories = document.Legend.Categories;
        var category = marker.CategoryIndex >= 0 && marker.CategoryIndex < categories.Count
            ? categories[marker.CategoryIndex].Label
            : null;
        var properties = new List<KeyValuePair<string, string>>(10);
        if (category is not null)
        {
            properties.Add(Property("Category", category));
        }

        if (BattlespireWorldLegend.TryDecode(marker.Id, out var kind, out var ordinal))
        {
            AddRow(properties, level, kind, ordinal);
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
    public static MapInspectionDetails? DescribeSceneElement(WorldEntry entry, BattlespireWorldSceneResult scene,
        ulong elementId)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(scene);
        if (elementId != BattlespireWorldLegend.GeometryElement)
        {
            return null;
        }

        var level = scene.Level.Summary;
        var culture = CultureInfo.InvariantCulture;
        var properties = new List<KeyValuePair<string, string>>(10)
        {
            Property("Category", GeometryCategory),
            Property("Level", level.DescribeSource()),
            Property("Placements (OBJD)", string.Create(culture,
                $"{level.Placements - level.PlacementsOutOfRange} of {level.Placements} index the {level.MeshNames}-name mesh list")),
            Property("Flats (FLAD)", string.Create(culture,
                $"{level.DrawnFlats} drawn as billboards, {level.Markers} markers never drawn")),
            Property("Lights (LITD)", string.Create(culture, $"{level.Lights}, kept as native rows, not drawn")),
            Property("Light", scene.Light is { } light ? light.Describe() + "; " + LitNote : UnlitNote),
            Property("Walk", BattlespireWalkMotion.Summary),
            Property("Background", ClassicSolidScreenBackground.InspectionText(scene.Document.ScreenBackground)),
            Property("Opens at", scene.Start.Describe()),
            Property("Element ID", ElementId(elementId))
        };
        return new MapInspectionDetails(entry.Label, properties);
    }

    /// <summary>Describes a map occurrence through the presentation's bridge.</summary>
    /// <exception cref="ArgumentException">The occurrence is not a marker of this map.</exception>
    private static MapInspectionDetails DescribeTarget(BattlespireWorldLevel level, MapDocument document,
        MaterializedMarkerTargets elements, Dictionary<ulong, MapMarker> markers, InspectionTarget target)
    {
        if (elements.TryGetElementId(target, out var id) && markers.TryGetValue(id, out var marker))
        {
            return DescribeMarker(level, document, marker);
        }

        throw new ArgumentException("The occurrence is not a marker of this Battlespire level.", nameof(target));
    }

    /// <summary>The properties a marker's row gives (see the type remarks).</summary>
    private static void AddRow(List<KeyValuePair<string, string>> properties, BattlespireWorldLevel level, int kind,
        long ordinal)
    {
        var file = level.File;
        if (kind <= BattlespireWorldLegend.DrawnFlat)
        {
            if (ordinal < file.Flats.Count)
            {
                AddFlat(properties, level, (int)ordinal);
            }

            return;
        }

        if (kind == BattlespireWorldLegend.Placement && ordinal < file.Objects.Count)
        {
            var row = file.Objects[(int)ordinal];
            properties.Add(Property("Source", Row(level, "OBJD", (int)ordinal)));
            AddPosition(properties, row.Position);
            properties.Add(Property("Mesh (LFIL)", BattlespireWorldMarkers.PlacementLabel(file, row)));
            properties.Add(Property("IDFI", Number(row.MeshIndex)));
            properties.Add(Property("ANGS (x, y, z)", string.Create(CultureInfo.InvariantCulture,
                $"{row.Angles.X}, {row.Angles.Y}, {row.Angles.Z} of 2048")));
            properties.Add(Property("IDNB", Number(row.Id)));
        }
        else if (kind == BattlespireWorldLegend.Light && ordinal < file.Lights.Count)
        {
            var row = file.Lights[(int)ordinal];
            properties.Add(Property("Source", Row(level, "LITD", (int)ordinal)));
            AddPosition(properties, row.Position);
            properties.Add(Property("Brightness (BRIT)", Number(row.Brightness)));
            properties.Add(Property("Radius (RADI)", Number(row.Radius)));
            properties.Add(Property("IDNB", Number(row.Id)));
        }
    }

    /// <summary>A FLAD's properties: row, position, sprite and what GAME.EXE does with it.</summary>
    private static void AddFlat(List<KeyValuePair<string, string>> properties, BattlespireWorldLevel level, int ordinal)
    {
        var row = level.File.Flats[ordinal];
        properties.Add(Property("Source", Row(level, "FLAD", ordinal)));
        AddPosition(properties, row.Position);
        properties.Add(Property("Sprite (FILN)", row.FileName));
        if (level.FlatRules[ordinal] is { } rule)
        {
            properties.Add(Property("GAME.EXE", string.Create(CultureInfo.InvariantCulture,
                $"object type 0x{Bs6FlatRules.MarkerObjectType:X2}, a {rule.Name} marker it never draws ({rule.Evidence})")));
            if (level.StartMarker is { } start && ordinal == start.FlatOrdinal)
            {
                properties.Add(Property("3D view", start.IsFirstStart ? OpensHereNote : RecordOpensHereNote));
            }
        }
        else
        {
            properties.Add(Property("GAME.EXE", string.Create(CultureInfo.InvariantCulture,
                $"object type 0x{Bs6FlatRules.FlatObjectType:X2}, drawn as a flat centered on its POSI")));
            if (Bs6FlatRules.StateNoteOf(row.FileName) is { } note)
            {
                properties.Add(Property("Other game states", note));
            }
        }

        properties.Add(Property("SCAL", Number(row.Scale)));
        properties.Add(Property("IDNB", Number(row.Id)));
    }

    private static void AddPosition(List<KeyValuePair<string, string>> properties, Bs6Vector position)
    {
        properties.Add(Property("World position (x, height, z)", Number(position.X) + ", " +
                                                                Number(BattlespireWorldFrame.Height(position)) + ", " +
                                                                Number(position.Z)));
        properties.Add(Property("POSI (x, y, z; y down)", Number(position.X) + ", " + Number(position.Y) + ", " +
                                                          Number(position.Z)));
    }

    /// <summary>A row's source: its group, ordinal and, when located, its chunk (<c>FLAD 3, chunk@6699</c>).</summary>
    private static string Row(BattlespireWorldLevel level, string group, int ordinal)
    {
        var row = group + " " + ordinal.ToString(CultureInfo.InvariantCulture);
        return level.ChunkOf(group, ordinal) is { } chunk ? row + ", " + chunk : row;
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }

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
