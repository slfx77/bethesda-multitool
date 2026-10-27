using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     What the world viewer's Inspection panel shows for an Oblivion PSP map marker or scene element, and the presentations
///     that carry it.
/// </summary>
/// <remarks>
///     <para>
///         <b>Markers.</b> The title is the marker's label; the properties, read back from the entity through its element
///         identity (<see cref="OblivionPspWorldLegend.TryDecode" />), are the legend category, the class and name, the
///         position and the matrix rows (right, up, at as stored), the entity's ordinal and GUID in the pack entry, the
///         resources it attaches (type, name and authoring path), and for an exit where it leads and whether that zone and
///         entrance exist, for an entrance which exits of the pack land on it. Property names are English, as the World
///         tab's are.
///     </para>
///     <para>
///         <b>Scene.</b> One element, the render world (<see cref="OblivionPspWorldLegend.GeometryElement" />): its resource,
///         its sectors and triangles, how it is drawn and what is assumed about it, its texture binding (the zone's chain,
///         <see cref="OblivionPspTextureChainSummary.Describe" />) and the names no searched dictionary holds ("Untextured
///         as in the game" when the chain is complete, else "Unresolved textures"), its lights, the placed objects, the
///         collision, the screen background its document declares (the zone's frame clear,
///         <see cref="OblivionPspWorldSceneBuilder.FrameClear" />, or why its command 6 gives none), and where the scene
///         opened.
///     </para>
/// </remarks>
internal static class OblivionPspWorldInspection
{
    /// <summary>The category the render world is described under.</summary>
    public const string GeometryCategory = "Zone world";

    /// <summary>How the world is drawn (the materials verifier's section 3), and what is assumed.</summary>
    public const string DrawState =
        "as stored (right-handed, +Y up, counter-clockwise fronts); textures by name (ASCII case-insensitively, as the " +
        "game compares) through the zone's texture chain (see Texture binding; unswizzled), sampled by the bound " +
        "raster's filter word as the GE is; vertex colors are the GE lighting baked per sector (material color times " +
        "prelit unlit, prelit plus the zone's lights lit), modulated by the texture; alpha Blend, Mask or Opaque by " +
        "which sources can be partial; the GE's blend and alpha test (both on), depth and draw order are recorded in " +
        "native rows, not drawn exactly; Assumed: back faces culled (design intent), blend op 0, the inherited depth " +
        "test, the draw order and the 2007-4-27 alpha test";

    /// <summary>How the placed objects are drawn (placed-objects verifier, section 5), and what is approximated.</summary>
    public const string ObjectDrawState =
        "each drawn-class entity's first CLUMP (else its first RWS's first CLUMP) at Lc x E, the clump root's stored " +
        "matrix discarded; lit by the zone's atomic lights (flags & 1) when the geometry carries 0x20; 0xA06 draw " +
        "classes (deferred atomics blended with depth writes off; ADDITIVE ones and those through table entry 0, " +
        "whose blend the game inherits from the previous deferred draw, drawn as alpha blend, and in-place Blend " +
        "atomics without depth writes: approximations); MatFX UVs at the identity, not a time of their animation; " +
        "emitters (0xA07) draw no mesh; placements the game hides at load are in the default-off scene.editor layer " +
        "set; the sky dome as the sky path draws it (camera-centered, first, depth writes off, unlit); fog, particles " +
        "and MatFX dual passes are not drawn";

    /// <summary>How the scene is walked.</summary>
    public const string Walk =
        "on the shown render world (no document collision; the CZoneCollision world is not walked yet)";

    /// <summary>The map presentation of an entry, describing its markers over the materialized bridge.</summary>
    /// <param name="entry">The entry, which offers a map.</param>
    /// <param name="map">The entry's map.</param>
    /// <param name="catalog">The loaded catalog (its links).</param>
    /// <returns>The presentation.</returns>
    public static WorldMapPresentation MapPresentation(WorldEntry entry, OblivionPspWorldMapResult map,
        OblivionPspWorldCatalogResult catalog)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(catalog);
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
            Describe = target => elements.TryGetElementId(target, out var id) && markers.TryGetValue(id, out var marker)
                ? DescribeMarker(map.Zone, catalog, document, marker)
                : throw new ArgumentException("The occurrence is not a marker of this Oblivion PSP zone map.",
                    nameof(target))
        };
    }

    /// <summary>The scene presentation of an entry, describing its one geometry element.</summary>
    /// <param name="entry">The entry, which offers a scene.</param>
    /// <param name="scene">The entry's scene.</param>
    /// <returns>The presentation.</returns>
    public static WorldScenePresentation ScenePresentation(WorldEntry entry, OblivionPspWorldSceneResult scene)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(scene);
        return new WorldScenePresentation(entry, scene.Document)
        {
            DescribeElement = element => DescribeSceneElement(entry, scene, element)
        };
    }

    /// <summary>A marker's inspection details (see the type remarks).</summary>
    /// <param name="zone">The zone the map was built from.</param>
    /// <param name="catalog">The loaded catalog.</param>
    /// <param name="document">The map document holding the marker.</param>
    /// <param name="marker">The marker.</param>
    /// <returns>The details.</returns>
    public static MapInspectionDetails DescribeMarker(OblivionPspWorldZone zone, OblivionPspWorldCatalogResult catalog,
        MapDocument document, MapMarker marker)
    {
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(document);
        var categories = document.Legend.Categories;
        var properties = new List<KeyValuePair<string, string>>(16);
        if (marker.CategoryIndex >= 0 && marker.CategoryIndex < categories.Count)
        {
            properties.Add(Property("Category", categories[marker.CategoryIndex].Label));
        }

        if (OblivionPspWorldLegend.TryDecode(marker.Id, out var ordinal) && ordinal < zone.Entities.Count)
        {
            AddEntity(properties, zone, catalog, zone.Entities[ordinal]);
        }

        properties.Add(Property("Element ID", ElementId(marker.Id)));
        return new MapInspectionDetails(marker.Label.Length > 0 ? marker.Label : "Entity", properties);
    }

    /// <summary>A scene element's inspection details, or null for an identity the scene does not place.</summary>
    /// <param name="entry">The entry the scene belongs to.</param>
    /// <param name="scene">The scene.</param>
    /// <param name="elementId">The element identity.</param>
    /// <returns>The world's details, or null.</returns>
    public static MapInspectionDetails? DescribeSceneElement(WorldEntry entry, OblivionPspWorldSceneResult scene,
        ulong elementId)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(scene);
        if (elementId != OblivionPspWorldLegend.GeometryElement)
        {
            return null;
        }

        var zone = scene.Zone;
        var properties = new List<KeyValuePair<string, string>>(12)
        {
            Property("Category", GeometryCategory),
            Property("Pack entry", string.Create(CultureInfo.InvariantCulture,
                $"{zone.EntryName} ({OblivionPspWorldInstall.PackFileName} entry {zone.Entry.Index})"))
        };
        if (zone.WorldResource is { } resource)
        {
            properties.Add(Property("World resource", resource.AuthoringPath));
        }

        if (zone.World is { } world)
        {
            properties.Add(Property("World", world.Describe()));
        }

        properties.Add(Property("Drawn", DrawState));
        properties.Add(Property("Texture binding", zone.TextureChain.Describe()));
        if (zone.World is { } drawn)
        {
            properties.Add(Property("Lights",
                OblivionPspWorldLights.Read(zone.Entities, zone.LightLayout).Describe(drawn.Flags)));
        }
        if (zone.Textures is { MissingReferences: > 0 } textures)
        {
            var names = string.Join(", ", textures.MissingNames.Take(12)) +
                        (textures.MissingNames.Count > 12 ? ", ..." : string.Empty);
            properties.Add(zone.TextureChain.IsComplete
                ? Property("Untextured as in the game", string.Create(CultureInfo.InvariantCulture,
                      $"{textures.MissingReferences} references to {textures.MissingNames.Count} names that no ") +
                  "dictionary live when this zone loads holds (the game draws them untextured too): " + names)
                : Property("Unresolved textures", string.Create(CultureInfo.InvariantCulture,
                    $"{textures.MissingReferences} references to {textures.MissingNames.Count} names, drawn untextured: ") +
                  names));
        }

        properties.Add(Property("Placed objects", PlacedObjects(zone)));
        properties.Add(Property("Placed objects drawn", ObjectDrawState));
        properties.Add(Property("Collision", zone.Collision switch
        {
            OblivionPspCollisionSource.Separate => "a separate CZoneCollision world",
            OblivionPspCollisionSource.RenderWorld => "the render world (CZoneCollision attaches it)",
            _ => "the render world (no CZoneCollision world is attached)"
        }));
        properties.Add(Property("Walk", Walk));
        properties.Add(Property("Background",
            scene.Document.ScreenBackground is null && zone.ClearColorProblem is { } problem
                ? "none: " + problem + "; the view's own clear color shows where nothing is drawn"
                : ClassicSolidScreenBackground.InspectionText(scene.Document.ScreenBackground)));
        properties.Add(Property("Opens at", scene.Start.Describe()));
        properties.Add(Property("Element ID", ElementId(elementId)));
        return new MapInspectionDetails(entry.Label, properties);
    }

    /// <summary>
    ///     A zone's placed objects counted from its entities and resources alone (no clump is read): the placements of
    ///     drawn classes, those the game hides at load, the sky domes, and the other entities that attach a model not
    ///     drawn here.
    /// </summary>
    /// <param name="zone">The zone.</param>
    /// <returns>The summary.</returns>
    public static string PlacedObjects(OblivionPspWorldZone zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var resources = new Dictionary<Guid, OblivionPspResourceWrapper>();
        foreach (var resource in zone.Resources)
        {
            resources.TryAdd(resource.Guid, resource);
        }

        var placed = 0;
        var hidden = 0;
        var domes = 0;
        var holders = 0;
        foreach (var entity in zone.Entities)
        {
            if (OblivionPspPlacementRules.ChooseModel(entity, guid => resources.GetValueOrDefault(guid)) is null)
            {
                continue;
            }

            var role = OblivionPspPlacementRules.RoleOf(entity.ClassName);
            if (role == OblivionPspPlacementRole.SkyDome)
            {
                domes++;
                continue;
            }

            if (role != OblivionPspPlacementRole.Drawn)
            {
                holders++;
                continue;
            }

            placed++;
            hidden += OblivionPspPlacementRules.HiddenReason(entity) is null ? 0 : 1;
        }

        if (placed + domes + holders == 0)
        {
            return "none";
        }

        var culture = CultureInfo.InvariantCulture;
        var sky = domes > 0
            ? string.Create(culture, $"{domes} sky dome(s), drawn camera-centered by the sky path; ")
            : string.Empty;
        return string.Create(culture, $"{placed} placement(s) of drawn classes, {hidden} of them hidden at load ") +
               "(in the default-off scene.editor layer set); " + sky +
               string.Create(culture, $"{holders} other entity(ies) attach a model not drawn here ") +
               "(data-only classes)";
    }

    private static void AddEntity(List<KeyValuePair<string, string>> properties, OblivionPspWorldZone zone,
        OblivionPspWorldCatalogResult catalog, OblivionPspEntity entity)
    {
        var culture = CultureInfo.InvariantCulture;
        properties.Add(Property("Class", entity.ClassName));
        if (!string.IsNullOrEmpty(entity.Name))
        {
            properties.Add(Property("Name", entity.Name));
        }

        if (entity.Matrix is { } matrix)
        {
            properties.Add(Property("Position (x, y, z)", Vector(matrix.Position)));
            properties.Add(Property("Matrix rows (right; up; at)",
                Vector(matrix.Right) + "; " + Vector(matrix.Up) + "; " + Vector(matrix.At)));
        }

        properties.Add(Property("Entity", string.Create(culture,
            $"{zone.EntryName} entity {entity.Ordinal}, GUID {entity.Guid:D}")));
        foreach (var guid in entity.Attachments)
        {
            var resource = zone.Resources.FirstOrDefault(candidate => candidate.Guid == guid);
            properties.Add(Property("Attaches", resource is null
                ? guid.ToString("D") + " (no resource of the entry)"
                : Describe(resource)));
        }

        if (entity.ClassName == OblivionPspWorldZone.TriggerClass)
        {
            properties.Add(Property("Leads to", LeadsTo(zone, catalog, entity)));
        }
        else if (entity.ClassName == OblivionPspWorldZone.SpawnerClass)
        {
            var name = entity.Name ?? string.Empty;
            var from = catalog.LinksInto(zone.Key, name).Select(link =>
                catalog.Zones.TryGetValue(link.FromKey, out var source) ? source.EntryName : link.FromKey).ToArray();
            properties.Add(Property("Reached from", from.Length == 0
                ? "no exit of this build names this entrance"
                : string.Join(", ", from)));
        }
    }

    private static string LeadsTo(OblivionPspWorldZone zone, OblivionPspWorldCatalogResult catalog,
        OblivionPspEntity entity)
    {
        var link = catalog.LinkOf(zone.Key, entity.Ordinal);
        if (link?.TargetZone is not { Length: > 0 } target)
        {
            return "no zone named";
        }

        if (link.ResolvedKey is null)
        {
            return target + ": no zone entry of this build has that name";
        }

        var resolved = catalog.Zones[link.ResolvedKey].EntryName;
        var name = link.ExactCase ? resolved : resolved + " (the name differs in case)";
        return link.EntranceFound
            ? name + ", entrance " + link.Entrance
            : name + ", entrance " + (link.Entrance ?? "(none)") + " (no CPlayerSpawner there has that name)";
    }

    private static string Describe(OblivionPspResourceWrapper resource)
    {
        var name = resource.Name.Length > 0 ? " '" + resource.Name + "'" : string.Empty;
        return resource.TypeName + name + " (" + resource.AuthoringPath + ")";
    }

    private static string Vector(Vector3 value)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{value.X:0.###}, {value.Y:0.###}, {value.Z:0.###}");
    }

    private static string ElementId(ulong id)
    {
        return string.Create(CultureInfo.InvariantCulture, $"0x{id:X16}");
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }
}
