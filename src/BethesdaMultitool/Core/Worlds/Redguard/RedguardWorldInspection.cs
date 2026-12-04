using System.Globalization;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Redguard;

/// <summary>
///     What the world viewer's Inspection panel shows for a Redguard map marker or scene element, and the presentations
///     that carry it (slice S6).
/// </summary>
/// <remarks>
///     <para>
///         <b>Markers.</b> The title is the marker's label (its category when it has none); the properties, read back from
///         the marker's RGM row through its element identity (<see cref="RedguardWorldLegend.TryDecode" />), are the legend
///         category, the world position as the RGM stores it in world units (x, height, z; height is minus the engine's
///         Y-down y, and an MPOB row's position is where RG.EXE draws it, pos &gt;&gt; 8), the WLD cell
///         (x &gt;&gt; 8, (65,536 - z) &gt;&gt; 8) when the map has a terrain, the source row (chunk and ordinal), what the
///         row names (object, mesh, world, texture, radius, color, links, routes), for an actor row the frame it is drawn
///         at (<see cref="RestFrameProperty" />, RG-3DC) and the element identity. Property names
///         are English, as the World tab's object properties are. Rotated footprints are not highlighted (the host draws its
///         own outline).
///     </para>
///     <para>
///         <b>Scene.</b> Each drawable static, object or flat uses its map marker's identity and row description. The terrain
///         (<see cref="RedguardWorldLegend.GeometryElement" />) is described by its map file, terrain, the palette the scene
///         reader draws it through, the terrain's light (<see cref="RedguardWorldTerrainLight.Describe" />: the WORLD.INI
///         world, its ambient, sun and SHADE table, and why that world), the sky (<see cref="RedguardWorldSky.Describe" />:
///         what RG.EXE draws behind the scene and from which inputs, or why the viewer's clear color shows), the walk
///         (<see cref="RedguardWalkMotion.Summary" />) and where the scene opened. Undrawn rows and unknown identities have
///         no scene element and no description.
///     </para>
/// </remarks>
internal static class RedguardWorldInspection
{
    /// <summary>The category the composed geometry is described under.</summary>
    public const string GeometryCategory = "Map geometry";

    /// <summary>
    ///     The map presentation of an entry: its document, the materialized marker bridge the host would build itself, and
    ///     the marker descriptions over that bridge.
    /// </summary>
    /// <param name="entry">The entry, which offers a map.</param>
    /// <param name="map">The entry's map (<see cref="RedguardWorldMapBuilder" />).</param>
    /// <returns>The presentation.</returns>
    public static WorldMapPresentation MapPresentation(WorldEntry entry, RedguardWorldMapResult map)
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

    /// <summary>The scene presentation of an entry, describing its individual drawable rows and terrain.</summary>
    /// <param name="entry">The entry, which offers a scene.</param>
    /// <param name="scene">The entry's scene (<see cref="RedguardWorldSceneBuilder" />).</param>
    /// <param name="paletteLights">Whether the terrain is drawn by palette light programs (the haze drawn).</param>
    /// <returns>The presentation.</returns>
    public static WorldScenePresentation ScenePresentation(WorldEntry entry, RedguardWorldSceneResult scene,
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
    /// <param name="level">The level the map was built from.</param>
    /// <param name="document">The map document holding the marker.</param>
    /// <param name="marker">The marker.</param>
    /// <returns>The details.</returns>
    public static MapInspectionDetails DescribeMarker(RedguardWorldLevel level, MapDocument document, MapMarker marker)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(document);
        return DescribeMarker(level, document.Legend, marker);
    }

    private static MapInspectionDetails DescribeMarker(RedguardWorldLevel level, MapLegend legend, MapMarker marker)
    {
        var categories = legend.Categories;
        var category = marker.CategoryIndex >= 0 && marker.CategoryIndex < categories.Count
            ? categories[marker.CategoryIndex].Label
            : null;
        var properties = new List<KeyValuePair<string, string>>(8);
        if (category is not null)
        {
            properties.Add(Property("Category", category));
        }

        if (RedguardWorldLegend.TryDecode(marker.Id, out var kind, out var ordinal))
        {
            AddRow(properties, level, kind, ordinal);
        }

        if (level.Terrain is not null && RedguardWorldFrame.TryGetCell(marker.Position, out var cellX, out var cellZ))
        {
            properties.Add(Property("WLD cell (x, z)", string.Create(CultureInfo.InvariantCulture,
                $"{cellX}, {cellZ}")));
        }

        properties.Add(Property("Element ID", ElementId(marker.Id)));
        var title = marker.Label.Length > 0 ? marker.Label : category ?? "Marker";
        return new MapInspectionDetails(title, properties);
    }

    /// <summary>A scene element's inspection details, or null for an identity the scene does not place.</summary>
    /// <param name="entry">The entry the scene belongs to.</param>
    /// <param name="scene">The scene.</param>
    /// <param name="elementId">The element identity.</param>
    /// <param name="paletteLights">Whether the terrain is drawn by palette light programs (the haze drawn).</param>
    /// <returns>The placed row's or terrain's details, or null.</returns>
    public static MapInspectionDetails? DescribeSceneElement(WorldEntry entry, RedguardWorldSceneResult scene,
        ulong elementId, bool paletteLights = false)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(scene);
        if (elementId != RedguardWorldLegend.GeometryElement)
        {
            return scene.Parts.Markers.TryGetValue(elementId, out var marker)
                ? DescribeMarker(scene.Level, RedguardWorldLegend.Legend, marker)
                : null;
        }

        var level = scene.Level;
        var plan = level.Map.Plan;
        var properties = new List<KeyValuePair<string, string>>(10)
        {
            Property("Category", GeometryCategory),
            Property("Map file", RedguardWorldInstall.MapsDirectoryName + "\\" + level.Map.File.FileName),
            Property("Terrain", level.TerrainName ?? level.TerrainReason ?? "none"),
            Property("Palette (3D)", (level.Map.FxArtDirectory, level.World?.PalettePath) switch
            {
                (null, _) => ScenePalette(plan),
                (_, { } declared) => $"FXART {RedguardWorldInstall.Basename(declared)} from WORLD.INI, with startup fallback",
                _ => "FXART REDGUARD.COL startup fallback"
            })
        };
        if (RedguardWorldTerrainLight.Describe(level, paletteLights) is { } light)
        {
            properties.Add(Property(RedguardWorldTerrainLight.PropertyName, light));
        }

        properties.Add(Property(RedguardWorldSky.PropertyName, RedguardWorldSky.Describe(level)));
        properties.Add(Property("Walk", RedguardWalkMotion.Summary));
        properties.Add(Property("Opens at", scene.Start.Describe()));
        properties.Add(Property("Element ID", ElementId(elementId)));
        return new MapInspectionDetails(entry.Label, properties);
    }

    /// <summary>
    ///     The "Rest frame" property of an actor row (RG-3DC R8): <c>{stem} frame {f} of {N} (RAGR group 0's first frame
    ///     entry)</c>, N the RAAN entry's frame count; for an actor without a rest frame the reason; null for a row that is
    ///     no actor (it names a mesh, or its object owns no RAAN entry). The map's animation table refused, the reason.
    /// </summary>
    /// <param name="animations">The map's animation table.</param>
    /// <param name="row">The MPOB row.</param>
    /// <returns>The property, or null.</returns>
    internal static KeyValuePair<string, string>? RestFrameProperty(RedguardRgmAnimationTable animations,
        RedguardRgmPlacement row)
    {
        ArgumentNullException.ThrowIfNull(animations);
        ArgumentNullException.ThrowIfNull(row);
        if (animations.Reason is { } refused)
        {
            return row.HasMesh && row.MeshStem.Length > 0
                ? null
                : Property("Rest frame", "not read: the map's animation table does not read (" + refused + ")");
        }

        if (animations.ActorFor(row) is not { } actor)
        {
            return null;
        }

        if (actor.RestFrame is not { } rest)
        {
            return Property("Rest frame", "none: " + actor.RestFrameReason);
        }

        return Property("Rest frame", string.Create(CultureInfo.InvariantCulture,
            $"{rest.Stem} frame {rest.Frame} of {actor.Meshes[rest.MeshEntry].FrameCount} (RAGR group 0's first frame entry)"));
    }

    /// <summary>Describes a map occurrence through the presentation's bridge.</summary>
    /// <exception cref="ArgumentException">The occurrence is not a marker of this map.</exception>
    private static MapInspectionDetails DescribeTarget(RedguardWorldLevel level, MapDocument document,
        MaterializedMarkerTargets elements, Dictionary<ulong, MapMarker> markers, InspectionTarget target)
    {
        if (elements.TryGetElementId(target, out var id) && markers.TryGetValue(id, out var marker))
        {
            return DescribeMarker(level, document, marker);
        }

        throw new ArgumentException("The occurrence is not a marker of this Redguard map.", nameof(target));
    }

    /// <summary>The properties a marker's row gives (see the type remarks).</summary>
    private static void AddRow(List<KeyValuePair<string, string>> properties, RedguardWorldLevel level, int kind,
        long ordinal)
    {
        var map = level.Rgm;
        switch (kind)
        {
            case RedguardWorldLegend.Start or RedguardWorldLegend.Marker when ordinal < map.Markers.Count:
            {
                var row = map.Markers[(int)ordinal];
                properties.Add(Position(row.Position.X, -row.Position.Y, row.Position.Z));
                properties.Add(Property("Source", Row("MPMK slot", ordinal)));
                break;
            }
            case RedguardWorldLegend.Entrance or RedguardWorldLegend.WorldEntry or RedguardWorldLegend.Object
                or RedguardWorldLegend.PointMarker or RedguardWorldLegend.Emitter or RedguardWorldLegend.LightObject
                or RedguardWorldLegend.OtherObject when ordinal < map.Placements.Count:
            {
                var row = map.Placements[(int)ordinal];
                properties.Add(Position(row.Position.X >> 8, RedguardWorldFrame.ObjectHeight(row.Position),
                    row.Position.Z >> 8));
                properties.Add(Property("Source", Row("MPOB row", ordinal) +
                                                  string.Create(CultureInfo.InvariantCulture, $", type {row.Type}")));
                properties.Add(Property("Object", row.ObjectName));
                if (row.HasMesh && row.MeshName.Length > 0)
                {
                    properties.Add(Property("Mesh", row.MeshName));
                }

                if (RestFrameProperty(map.Animations, row) is { } rest)
                {
                    properties.Add(rest);
                }

                if (row.Type == 6)
                {
                    properties.Add(Property("World", row.WorldIndex.ToString(CultureInfo.InvariantCulture)));
                }
                else if (row.Type == 4)
                {
                    properties.Add(Property("Light radius", row.LightRadius.ToString(CultureInfo.InvariantCulture)));
                }

                properties.Add(Property("Rotation (x, y, z)", string.Create(CultureInfo.InvariantCulture,
                    $"{row.Rotation.X & 0x7FF}, {row.Rotation.Y & 0x7FF}, {row.Rotation.Z & 0x7FF} of 2048")));
                break;
            }
            case RedguardWorldLegend.Static when ordinal < map.StaticMeshes.Count:
            {
                var row = map.StaticMeshes[(int)ordinal];
                properties.Add(Position(row.Position.X, -row.Position.Y, row.Position.Z));
                properties.Add(Property("Source", Row("MPSO row", ordinal)));
                properties.Add(Property("Mesh", row.MeshName));
                break;
            }
            case RedguardWorldLegend.Flat when ordinal < map.Flats.Count:
            {
                var row = map.Flats[(int)ordinal];
                properties.Add(Position(row.Position.X, -row.Position.Y, row.Position.Z));
                properties.Add(Property("Source", Row("MPSF row", ordinal)));
                properties.Add(Property("Texture", RedguardWorldMarkers.TextureLabel(row)));
                break;
            }
            case RedguardWorldLegend.Light when ordinal < map.Lights.Count:
            {
                var row = map.Lights[(int)ordinal];
                properties.Add(Position(row.Position.X, -row.Position.Y, row.Position.Z));
                properties.Add(Property("Source", Row("MPSL row", ordinal)));
                properties.Add(Property("World", row.WorldIndex == 0
                    ? "0 (the second kind, every world)"
                    : row.WorldIndex.ToString(CultureInfo.InvariantCulture)));
                properties.Add(Property("Radius", row.Radius.ToString(CultureInfo.InvariantCulture)));
                properties.Add(Property("Color (r, g, b)", string.Create(CultureInfo.InvariantCulture,
                    $"{row.Red}, {row.Green}, {row.Blue}")));
                break;
            }
            case RedguardWorldLegend.Rope when ordinal < map.Ropes.Count:
            {
                var row = map.Ropes[(int)ordinal];
                var scale = (double)RedguardWorldFrame.NativeUnitsPerWorldUnit;
                properties.Add(Position(row.Anchor.X / scale, -row.Anchor.Y / scale, row.Anchor.Z / scale));
                properties.Add(Property("Source", Row("MPRP row", ordinal)));
                properties.Add(Property("Anchor mesh", row.AnchorMeshName));
                properties.Add(Property("Links", string.Create(CultureInfo.InvariantCulture,
                    $"{row.LinkCount} x {row.LinkMeshName}")));
                break;
            }
            case RedguardWorldLegend.NavigationNode:
            {
                var (graph, node) = RedguardWorldLegend.SplitNavigation(ordinal);
                if (graph >= map.NavigationMaps.Count || node >= map.NavigationMaps[graph].Nodes.Count)
                {
                    break;
                }

                var row = map.NavigationMaps[graph].Nodes[node];
                properties.Add(Position(row.X, -row.Y, row.Z));
                properties.Add(Property("Source", string.Create(CultureInfo.InvariantCulture,
                    $"WDNM graph {graph}, node {node}")));
                properties.Add(Property("Routes", row.Routes.Count.ToString(CultureInfo.InvariantCulture)));
                break;
            }
            default:
                // A start or marker, object, static, flat, light or rope ordinal past its chunk: no row to read.
                break;
        }
    }

    private static KeyValuePair<string, string> Position(double x, double height, double z)
    {
        return Property("World position (x, height, z)", Number(x) + ", " + Number(height) + ", " + Number(z));
    }

    private static string Row(string chunk, long ordinal)
    {
        return chunk + " " + ordinal.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The 3D palette the scene reader's plan picks first, and which world's plan chose it.</summary>
    private static string ScenePalette(RedguardSceneCompanionPlan plan)
    {
        if (plan.PaletteCandidates.Count == 0)
        {
            return "none";
        }

        return plan.PaletteCandidates[0] + (plan.WorldIndex is { } world
            ? string.Create(CultureInfo.InvariantCulture, $" (world {world}, the scene reader's plan)")
            : " (unregistered map)");
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }

    /// <summary>A world coordinate, without trailing zeros.</summary>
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
