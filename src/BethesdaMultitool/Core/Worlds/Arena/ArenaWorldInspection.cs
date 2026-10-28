using System.Globalization;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>
///     What the world viewer's Inspection panel shows for an Arena map marker or scene element, and the presentations that
///     carry it (slice S5).
/// </summary>
/// <remarks>
///     <para>
///         <b>Markers.</b> The title is the marker's label (its category when it has none); the properties are the legend
///         category, the voxel as the game numbers it (column 0 at the east edge, row 0 at the north edge, the numbers the
///         grid labels and A.EXE's "Your position is %d, %d" print), the native position (x runs west, z south, 128 per
///         voxel, as MHDR, LOCK, TRIG and TARG store them) and the element identity; the highlight is the marker's voxel
///         footprint. Property names are English, as the World tab's object properties are.
///     </para>
///     <para>
///         <b>Scene.</b> An Arena scene places one element, the level's voxel geometry
///         (<see cref="ArenaWorldLegend.GeometryElement" />), described by its size in voxels and the scene's background
///         (a generated city's or wilderness window's exterior sky, else why the viewer's clear color shows;
///         <see cref="ArenaWorldSky.Describe" />); any other identity (a map marker carried over from 2D) has no scene
///         element and no description.
///     </para>
/// </remarks>
internal static class ArenaWorldInspection
{
    /// <summary>The category the level geometry is described under.</summary>
    public const string GeometryCategory = "Level geometry";

    /// <summary>
    ///     The map presentation of an entry: its document, the materialized marker bridge the host would build itself, and
    ///     the marker descriptions over that bridge.
    /// </summary>
    /// <param name="entry">The entry, which offers a map.</param>
    /// <param name="document">The entry's map document (<see cref="ArenaWorldMapBuilder" />).</param>
    /// <returns>The presentation.</returns>
    public static WorldMapPresentation MapPresentation(WorldEntry entry, MapDocument document)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(document);
        var elements = new MaterializedMarkerTargets(document.Domain, document.Layers);
        var markers = new Dictionary<ulong, MapMarker>();
        foreach (var marker in document.Layers.SelectMany(static layer => layer.Markers))
        {
            markers[marker.Id] = marker;
        }

        return new WorldMapPresentation(entry, document)
        {
            Elements = elements,
            Describe = target => DescribeTarget(document, elements, markers, target)
        };
    }

    /// <summary>The scene element property naming the scene's lighting (<see cref="ArenaWorldSceneResult.Lighting" />).</summary>
    public const string LightingProperty = "Lighting";

    /// <summary>The scene presentation of an entry, describing its one geometry element and the scene's background.</summary>
    /// <param name="entry">The entry, which offers a scene.</param>
    /// <param name="scene">The entry's scene and its background (<see cref="ArenaWorldSceneBuilder" />).</param>
    /// <returns>The presentation.</returns>
    public static WorldScenePresentation ScenePresentation(WorldEntry entry, ArenaWorldSceneResult scene)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(scene);
        return new WorldScenePresentation(entry, scene.Document)
        {
            DescribeElement = element => DescribeSceneElement(entry, scene, element)
        };
    }

    /// <summary>A marker's inspection details (see the type remarks).</summary>
    /// <param name="document">The map document holding the marker.</param>
    /// <param name="marker">The marker.</param>
    /// <returns>The details.</returns>
    public static MapInspectionDetails DescribeMarker(MapDocument document, MapMarker marker)
    {
        ArgumentNullException.ThrowIfNull(document);
        var categories = document.Legend.Categories;
        var category = marker.CategoryIndex >= 0 && marker.CategoryIndex < categories.Count
            ? categories[marker.CategoryIndex].Label
            : null;
        var width = Voxels(document.Bounds.Width);
        var depth = Voxels(document.Bounds.Height);
        var properties = new List<KeyValuePair<string, string>>(4);
        if (category is not null)
        {
            properties.Add(new KeyValuePair<string, string>("Category", category));
        }

        if (ArenaWorldFrame.TryGetVoxel(width, depth, marker.Position.X, marker.Position.Y, out var column,
                out var row))
        {
            properties.Add(new KeyValuePair<string, string>("Voxel (column, row)",
                string.Create(CultureInfo.InvariantCulture, $"{column}, {row}")));
        }

        var nativeX = width * (double)ArenaWorldFrame.UnitsPerVoxel - marker.Position.X;
        properties.Add(new KeyValuePair<string, string>("Native position (x, z)",
            Number(nativeX) + ", " + Number(marker.Position.Y)));
        properties.Add(new KeyValuePair<string, string>("Element ID", ElementId(marker.Id)));
        // An unrotated footprint with area is the highlight; the voxel markers have one, start points have none.
        MapRectangle? highlight = marker is { Footprint: { Width: > 0, Height: > 0 } footprint, Heading: null }
            ? new MapRectangle(marker.Position.X + footprint.Left, marker.Position.Y + footprint.Top, footprint.Width,
                footprint.Height)
            : null;
        var title = marker.Label.Length > 0 ? marker.Label : category ?? "Marker";
        return new MapInspectionDetails(title, properties, highlight);
    }

    /// <summary>A scene element's inspection details, or null for an identity the scene does not place.</summary>
    /// <param name="entry">The entry the scene belongs to.</param>
    /// <param name="scene">The scene and its background.</param>
    /// <param name="elementId">The element identity.</param>
    /// <returns>The level geometry's details (its category, size, the scene's background and its identity), or null.</returns>
    public static MapInspectionDetails? DescribeSceneElement(WorldEntry entry, ArenaWorldSceneResult scene,
        ulong elementId)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(scene);
        if (elementId != ArenaWorldLegend.GeometryElement)
        {
            return null;
        }

        var extent = scene.Document.Bounds.Maximum - scene.Document.Bounds.Minimum;
        return new MapInspectionDetails(entry.Label,
        [
            new KeyValuePair<string, string>("Category", GeometryCategory),
            new KeyValuePair<string, string>("Size (voxels)",
                string.Create(CultureInfo.InvariantCulture, $"{Voxels(extent.X)} x {Voxels(extent.Z)}")),
            new KeyValuePair<string, string>(ArenaWorldSky.PropertyName, ArenaWorldSky.Describe(scene)),
            new KeyValuePair<string, string>(LightingProperty, scene.Lighting ?? "not stated"),
            new KeyValuePair<string, string>("Element ID", ElementId(elementId))
        ]);
    }

    /// <summary>Describes a map occurrence through the presentation's bridge.</summary>
    /// <exception cref="ArgumentException">The occurrence is not a marker of this map.</exception>
    private static MapInspectionDetails DescribeTarget(MapDocument document, MaterializedMarkerTargets elements,
        Dictionary<ulong, MapMarker> markers, InspectionTarget target)
    {
        if (elements.TryGetElementId(target, out var id) && markers.TryGetValue(id, out var marker))
        {
            return DescribeMarker(document, marker);
        }

        throw new ArgumentException("The occurrence is not a marker of this Arena map.", nameof(target));
    }

    /// <summary>Whole voxels in a native-unit extent.</summary>
    private static int Voxels(double extent)
    {
        return (int)Math.Round(extent / ArenaWorldFrame.UnitsPerVoxel, MidpointRounding.AwayFromZero);
    }

    /// <summary>A native coordinate, without trailing zeros.</summary>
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
