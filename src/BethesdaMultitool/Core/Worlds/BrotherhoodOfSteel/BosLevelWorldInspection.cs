using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     What the world viewer's Inspection panel shows for a Brotherhood of Steel map marker or scene element, and the
///     presentations that carry it.
/// </summary>
/// <remarks>
///     <para>
///         <b>Markers.</b> A map's markers are the level's <c>Player1</c> placements (<see cref="BosLevelWorldMapBuilder" />),
///         described by their category, placement index, stored position and angle, properties, whether the 3D view opens
///         there, the automap texel under them and its GS alpha (what shows the map and the world agree), how the automap is
///         stored, what the map's layers show (<see cref="BosLevelWorldMapBuilder.LayersNote" />, or
///         <see cref="BosLevelWorldMapBuilder.AutomapOnlyNote" /> without its raster tiles) and what the automap layer shows
///         (<see cref="BosLevelWorldMapBuilder.StaticNote" />). The placed objects and actors
///         (<see cref="BosLevelWorldMapBuilder.Placed" />, bos-level-instances) are described by their category, placement,
///         name, class, record, stored position and angle and whether the 3D view draws them (<see cref="DrawnIn3D" />:
///         the scene's own outcome once the level's parts are read, else what the record checks decide, conditionally,
///         review D-13).
///     </para>
///     <para>
///         <b>Scene.</b> A Brotherhood of Steel scene places one element per part (bos-level-instances, design 3.B.7): the
///         level's world (<see cref="BosLevelWorldIds.GeometryElement" />), described by its long name and directory code,
///         its level file, the console the scene reader chose from the world's content, its world and placement counts, how
///         the ground, the walls and the walk are taken and what of the engine's walk the world view cannot reproduce, what
///         the 3D view leaves out, the screen background its document declares (the black clear,
///         <see cref="BosLevelClearBackground.Summary" />, else <see cref="NoBackground" />) and where the scene opened; the
///         ground, every placed object and actor and every drawn held weapon, described by the scene's element table
///         (<see cref="BosLevelWorldElementTable" />, titled by the placement's name); any other identity (a start marker
///         carried over from 2D) has no scene element and no description. Property names are English, as the World tab's
///         are.
///     </para>
/// </remarks>
internal static class BosLevelWorldInspection
{
    /// <summary>The category the level's world geometry is described under.</summary>
    public const string GeometryCategory = "Level geometry";

    /// <summary>How the scene's ground is taken.</summary>
    public const string Ground =
        "the engine's radius floor search at 22.68 (SLUS_205.39 0x001A98A0, the player's ground at spawn 0x00143EE4 and " +
        "after every physics substep 0x00181FA4): the highest walkable sample (obstruction and skip bits clear) whose " +
        "corner lies within 22.68 of the column, whatever the feet's height; drawn as the collision terraces " +
        "(scene.collision), turned off by default";

    /// <summary>What blocks the walk.</summary>
    public const string Walls =
        "the engine's swept circle at 22.68 over the ground samples (0x001A9F38 from 0x00182840): every obstruction " +
        "sample, and every sample 12 or more above the floor under the feet, stops the move at its first contact, and " +
        "the rest slides along it; a move ending where the floor is more than 12 above the feet is refused " +
        "(0x00181FAC); no drawn geometry and no ceiling, as in the engine";

    /// <summary>What the 3D view does not draw (review D-7: actors pose at frame 0 of their rest animation since S9c).</summary>
    public const string NotDrawn =
        "the actors' animation past frame 0 of their rest animation, the environment reflection, the water's ripple; the " +
        "placement markers are non-drawing nodes (scene.markers); the game's automap is one of the 2D layers";

    /// <summary>The Background line of a scene whose document declares no screen background.</summary>
    public const string NoBackground = "none: the view's own clear color shows past the level's edge";

    /// <summary>How a placed object, actor or held weapon is lit in the 3D view (design 3.B.7).</summary>
    public const string ObjectLighting =
        "the viewer's default light (a lit material: metallic 0, roughness 1); the game's character lighting " +
        "(setCharAmbient and the char lights, bos-vertex-lighting-20261013.md) is not applied";

    /// <summary>A marker's "Drawn in 3D" line before the level's scene is loaded (review D-13).</summary>
    public const string DrawnIfItsMeshDraws =
        "yes if its mesh resolves and keeps a visible triangle within the level's budgets: its record passes the " +
        "drawn-class checks (the fields read, a mesh tag set, a class-3 +0xC0 of 0), and the 3D scene, not loaded yet, " +
        "decides the rest";

    /// <summary>
    ///     The map presentation of an entry: its document, the materialized marker bridge the host would build itself, and
    ///     the start descriptions over that bridge.
    /// </summary>
    /// <param name="entry">The entry, which offers a map.</param>
    /// <param name="map">The entry's map (<see cref="BosLevelWorldMapBuilder" />).</param>
    /// <returns>The presentation.</returns>
    public static WorldMapPresentation MapPresentation(WorldEntry entry, BosLevelWorldMapResult map)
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

    /// <summary>A start, object or actor marker's inspection details (see the type remarks).</summary>
    /// <param name="map">The map the marker belongs to.</param>
    /// <param name="marker">The marker.</param>
    /// <returns>The details.</returns>
    public static MapInspectionDetails DescribeMarker(BosLevelWorldMapResult map, MapMarker marker)
    {
        ArgumentNullException.ThrowIfNull(map);
        var culture = CultureInfo.InvariantCulture;
        var categories = map.Document.Legend.Categories;
        var category = marker.CategoryIndex >= 0 && marker.CategoryIndex < categories.Count
            ? categories[marker.CategoryIndex].Label
            : null;
        var properties = new List<KeyValuePair<string, string>>(12);
        if (category is not null)
        {
            properties.Add(Property("Category", category));
        }

        if (BosLevelWorldIds.TryDecode(marker.Id, out var kind, out var placed, out _) &&
            kind is BosLevelWorldElementKind.Object or BosLevelWorldElementKind.Actor &&
            map.Level.Placements is { } placedList && placed < placedList.Entries.Count)
        {
            AddPlaced(properties, map.Level, placedList.Entries[placed]);
        }
        else if (BosLevelWorldMapBuilder.TryDecodeStart(marker.Id, out var index) && map.Level.Placements is { } list &&
                 index < list.Entries.Count)
        {
            var placement = list.Entries[index];
            properties.Add(Property("Placement", index.ToString(culture)));
            properties.Add(Property("Position (x, y, z)",
                string.Create(culture, $"{placement.X:0.###}, {placement.Y:0.###}, {placement.Z:0.###}")));
            properties.Add(Property("Angle", string.Create(culture,
                $"{placement.Angle} ({placement.Angle * 360.0 / BosLevelWorldFrame.AngleUnitsPerTurn:0.##} degrees from +x toward +y)")));
            properties.Add(Property("Properties",
                placement.Properties.Count == 0 ? "none" : string.Join("; ", placement.Properties)));
            properties.Add(Property("Opens the 3D view",
                marker.CategoryIndex == BosLevelWorldMapBuilder.OpeningStartCategory ? "yes" : "no"));
            properties.Add(Property("Automap texel", AutomapTexel(map, placement.X, placement.Y)));
        }

        properties.Add(Property("Automap", AutomapSummary(map.Automap)));
        properties.Add(Property("Map shows", map.Tiles is null
            ? BosLevelWorldMapBuilder.AutomapOnlyNote
            : BosLevelWorldMapBuilder.LayersNote));
        properties.Add(Property("Automap layer shows", BosLevelWorldMapBuilder.StaticNote));
        properties.Add(Property("Element ID", "0x" + marker.Id.ToString("X16", culture)));
        var title = marker.Label.Length > 0 ? marker.Label : category ?? "Marker";
        return new MapInspectionDetails(title, properties);
    }

    /// <summary>
    ///     A marker's "Drawn in 3D" line (review D-13): the scene's outcome for the placement once the level's parts are
    ///     read (yes, or no with the reason), else <see cref="DrawnIfItsMeshDraws" />.
    /// </summary>
    /// <param name="level">The loaded level.</param>
    /// <param name="placementIndex">The placement's index.</param>
    /// <returns>The line.</returns>
    public static string DrawnIn3D(BosLevelWorldLevel level, int placementIndex)
    {
        ArgumentNullException.ThrowIfNull(level);
        if (level.Elements is not { } table)
        {
            return DrawnIfItsMeshDraws;
        }

        if (!table.TryGetOutcome(placementIndex, out var outcome))
        {
            return "no: the scene's placed-object pass did not reach this placement";
        }

        return outcome.IsDrawn
            ? "yes"
            : string.Create(CultureInfo.InvariantCulture, $"no ({outcome.Kind}): {outcome.Reason}");
    }

    /// <summary>How an automap is stored, for the Inspection panel.</summary>
    /// <param name="automap">The automap.</param>
    /// <returns>The summary.</returns>
    public static string AutomapSummary(BosAutomap automap)
    {
        ArgumentNullException.ThrowIfNull(automap);
        var culture = CultureInfo.InvariantCulture;
        return automap.Form switch
        {
            BosAutomapForm.Ps2Direct => string.Create(culture,
                $"PS2 PSMT4, {automap.Width} x {automap.Height} texels, one direct PSMT4 transfer (16-color CLUT)"),
            BosAutomapForm.Ps2Swizzled => string.Create(culture,
                $"PS2 PSMT4, {automap.Width} x {automap.Height} texels, uploaded as the PSMT4 pages' memory image ({automap.TransferWidth} x {automap.TransferHeight} PSMCT32 words in {automap.TexelPackets} IMAGE packets; 16-color CLUT)"),
            _ => string.Create(culture,
                $"Xbox P8, {automap.Width} x {automap.Height} texels (256-color palette; alpha read as a' / 2, assumed)")
        };
    }

    /// <summary>The scene presentation of an entry, describing each of its elements (see the type remarks).</summary>
    /// <param name="entry">The entry, which offers a scene.</param>
    /// <param name="scene">The entry's scene (<see cref="BosLevelWorldSceneBuilder" />).</param>
    /// <returns>The presentation.</returns>
    public static WorldScenePresentation ScenePresentation(WorldEntry entry, BosLevelWorldSceneResult scene)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(scene);
        return new WorldScenePresentation(entry, scene.Document)
        {
            DescribeElement = element => DescribeSceneElement(entry, scene, element)
        };
    }

    /// <summary>A scene element's inspection details, or null for an identity the scene does not place.</summary>
    /// <param name="entry">The entry the scene belongs to.</param>
    /// <param name="scene">The scene.</param>
    /// <param name="elementId">The element identity.</param>
    /// <returns>The geometry's details, or null.</returns>
    public static MapInspectionDetails? DescribeSceneElement(WorldEntry entry, BosLevelWorldSceneResult scene,
        ulong elementId)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(scene);
        if (elementId != BosLevelWorldIds.GeometryElement)
        {
            return scene.Elements.TryGetElement(elementId, out var element)
                ? new MapInspectionDetails(element.Title, element.Properties)
                : null;
        }

        var culture = CultureInfo.InvariantCulture;
        var level = scene.Level;
        var summary = level.Summary;
        var world = level.World;
        var placements = level.Placements is { } list
            ? string.Create(culture, $"{list.Entries.Count} entries, {list.Entries.Count(static p => p.IsPosition)} of them positions")
            : "none read: " + level.PlacementProblem;
        var properties = new List<KeyValuePair<string, string>>(14)
        {
            Property("Category", GeometryCategory),
            Property("Level", summary.Label),
            Property("Level file", summary.Directory.DataFilePath),
            Property("Console", level.Level.Platform == BosPlatform.Ps2 ? "PS2" : "Xbox"),
            Property("World", string.Create(culture,
                $"{world.Elements.Count} elements, {world.Ground.Records.Count} ground records")),
            Property("Placements", placements),
            Property("Ground", Ground),
            Property("Walls", Walls),
            Property("Walk", BosLevelWorldWalkMotion.Summary),
            Property("Walk not reproduced", BosLevelWorldWalkMotion.NotReproduced),
            Property("Not drawn", NotDrawn),
            Property("Background", scene.Document.ScreenBackground is BosLevelClearBackground
                ? BosLevelClearBackground.Summary
                : NoBackground),
            Property("Opens at", scene.Start.Describe()),
            Property("Element ID", "0x" + elementId.ToString("X16", culture))
        };
        return new MapInspectionDetails(entry.Label, properties);
    }

    /// <summary>The texel under a world point and the GS alpha there, or that the point lies outside the automap.</summary>
    private static string AutomapTexel(BosLevelWorldMapResult map, float x, float y)
    {
        var culture = CultureInfo.InvariantCulture;
        var column = (int)Math.Floor(map.Placement.Column(x));
        var row = (int)Math.Floor(map.Placement.Row(y));
        if (column < 0 || row < 0 || column >= map.Automap.Width || row >= map.Automap.Height)
        {
            return string.Create(culture, $"column {column}, stored row {row}: outside the automap");
        }

        var alpha = map.Automap.GsAlphaAt(column, row);
        var drawn = alpha >= BosAutomap.DrawnAlpha ? "drawn" : "never drawn";
        return string.Create(culture, $"column {column}, stored row {row} (row 0 south), GS alpha {alpha}: {drawn}");
    }

    /// <summary>The rows of an object or actor marker (see the type remarks), after its category.</summary>
    private static void AddPlaced(List<KeyValuePair<string, string>> properties, BosLevelWorldLevel level,
        BosPlacement placement)
    {
        var culture = CultureInfo.InvariantCulture;
        properties.Add(Property("Placement", placement.Index.ToString(culture)));
        if (placement.Record is { } record)
        {
            properties.Add(Property("Class", BosLevelWorldElementTable.ClassText(record.Type)));
            properties.Add(Property("Record",
                string.Create(culture, $"key 0x{record.Hash:X8}, record {record.Index} of the level file")));
        }

        properties.Add(Property("Position (x, y, z)", BosLevelWorldElementTable.PositionText(placement)));
        properties.Add(Property("Angle", BosLevelWorldElementTable.AngleText(placement.Angle)));
        if (placement.Properties.Count > 0)
        {
            properties.Add(Property("Properties", string.Join("; ", placement.Properties)));
        }

        properties.Add(Property("Drawn in 3D", DrawnIn3D(level, placement.Index)));
    }

    /// <summary>A marker's details; an occurrence that is not one of the map's markers is refused.</summary>
    private static MapInspectionDetails DescribeTarget(BosLevelWorldMapResult map, MaterializedMarkerTargets elements,
        Dictionary<ulong, MapMarker> markers, InspectionTarget target)
    {
        if (elements.TryGetElementId(target, out var id) && markers.TryGetValue(id, out var marker))
        {
            return DescribeMarker(map, marker);
        }

        throw new ArgumentException("The occurrence is not a marker of this Brotherhood of Steel level map.",
            nameof(target));
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }
}
