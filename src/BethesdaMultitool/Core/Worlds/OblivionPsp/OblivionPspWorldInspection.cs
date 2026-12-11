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
///         entrance exist, for an entrance which exits of the pack land on it; a drawn placement's marker adds the
///         placement block its 3D element shows (<see cref="PlacementProperties" />). Property names are English, as the
///         World tab's are.
///     </para>
///     <para>
///         <b>Scene.</b> Two kinds of element. The render world (<see cref="OblivionPspWorldLegend.GeometryElement" />,
///         instance 0): its resource, its sectors and triangles, how it is drawn and what is assumed about it, its texture
///         binding (the zone's chain, <see cref="OblivionPspTextureChainSummary.Describe" />) and the names no searched
///         dictionary holds ("Untextured as in the game" when the chain is complete, else "Unresolved textures"), its
///         lights, the placed objects, the collision, the screen background its document declares (the zone's frame clear,
///         <see cref="OblivionPspWorldSceneBuilder.FrameClear" />, or why its command 6 gives none), and where the scene
///         opened. Each drawn placement (its entity marker's identity, <see cref="OblivionPspWorldLegend.Element" />): the
///         entity's lines and the placement block, computed when the scene was built (no placement, clump or document is
///         kept alive by the presentation).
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
        "matrix discarded, each its own scene element (click it, or select its marker in 2D); lit by the zone's atomic " +
        "lights (flags & 1) when the geometry carries 0x20; 0xA06 draw classes (deferred atomics with depth writes " +
        "off; additive table entries drawn with Shared's additive blend, those through table entry 0, whose blend the " +
        "game inherits from the previous deferred draw, drawn as alpha blend, and in-place Blend atomics without depth " +
        "writes: approximations); resolved MatFX UVs at their first authored key; emitters (0xA07) draw no " +
        "mesh; placements the game hides at load are in the default-off scene.editor layer set; sky-dome models held " +
        "by scene objects in the default-on scene.ceilings set (the top view hides them); the sky dome as the sky path " +
        "draws it (camera-centered, first, depth writes off, unlit); fog, particles and MatFX dual passes are not drawn";

    /// <summary>How the scene is walked.</summary>
    public const string Walk =
        "on the shown render world (no document collision; the CZoneCollision world is not walked yet)";

    /// <summary>The category a placed object's element is described under, when its entity has no legend category.</summary>
    public const string PlacementCategory = "Placed object";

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

        var placements = map.Placements;
        return new WorldMapPresentation(entry, document)
        {
            Elements = elements,
            Describe = target => elements.TryGetElementId(target, out var id) && markers.TryGetValue(id, out var marker)
                ? DescribeMarker(map.Zone, catalog, document, marker, placements)
                : throw new ArgumentException("The occurrence is not a marker of this Oblivion PSP zone map.",
                    nameof(target))
        };
    }

    /// <summary>The scene presentation of an entry, describing its render world and its placements.</summary>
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
    /// <param name="placements">The zone's placement instances, or null to describe the entity alone.</param>
    /// <returns>The details.</returns>
    public static MapInspectionDetails DescribeMarker(OblivionPspWorldZone zone, OblivionPspWorldCatalogResult catalog,
        MapDocument document, MapMarker marker, IReadOnlyList<OblivionPspPlacementInstance>? placements = null)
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
            if (placements?.FirstOrDefault(candidate => candidate.EntityOrdinal == ordinal) is { } placement)
            {
                properties.AddRange(placement.Properties);
            }
        }

        properties.Add(Property("Element ID", ElementId(marker.Id)));
        return new MapInspectionDetails(marker.Label.Length > 0 ? marker.Label : "Entity", properties);
    }

    /// <summary>A scene element's inspection details, or null for an identity the scene does not place.</summary>
    /// <param name="entry">The entry the scene belongs to.</param>
    /// <param name="scene">The scene.</param>
    /// <param name="elementId">The element identity.</param>
    /// <returns>The world's or a placement's details, or null.</returns>
    public static MapInspectionDetails? DescribeSceneElement(WorldEntry entry, OblivionPspWorldSceneResult scene,
        ulong elementId)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(scene);
        if (elementId != OblivionPspWorldLegend.GeometryElement)
        {
            return DescribePlacement(scene, elementId);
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

        properties.Add(Property("Placed objects", PlacedObjects(zone) + "; each drawn placement is its own element " +
                                                  "(click it)"));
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

    /// <summary>
    ///     A drawn placement's Inspection lines, the same in 2D and 3D: its model, its hidden state, its ceiling membership,
    ///     its atomics (each one's draw class, blend, lighting and texture slots), its model key and its heading.
    /// </summary>
    /// <param name="placement">The placement, whose model reads.</param>
    /// <param name="modelKey">The model key its instance draws, or null.</param>
    /// <param name="ceiling">Whether it is in the ceilings layer set.</param>
    /// <returns>The lines.</returns>
    public static IReadOnlyList<KeyValuePair<string, string>> PlacementProperties(OblivionPspPlacement placement,
        string? modelKey, bool ceiling)
    {
        ArgumentNullException.ThrowIfNull(placement);
        var culture = CultureInfo.InvariantCulture;
        var resource = placement.Model.Resource;
        var properties = new List<KeyValuePair<string, string>>(12)
        {
            Property("Model", Describe(resource) + (placement.Model.Kind == OblivionPspPlacedModelKind.Rws
                ? "; the RWS's first CLUMP (0x17134)"
                : "; the first rwID_CLUMP the entity attaches (0x185ADC)")),
            Property("Model GUID", resource.Guid.ToString("D", culture)),
            Property("Hidden at load", placement.HiddenReason is { } reason
                ? reason + "; drawn only in the default-off scene.editor layer set (turn it on in Layers)"
                : "no"),
            Property("Ceiling", ceiling
                ? "yes: a sky-dome model (a drawn material names a texture containing 'sky'), drawn in 3D at its " +
                  "placement as the game adds it to the world, in the default-on scene.ceilings layer set, left out of " +
                  "the top view"
                : "no")
        };
        var drawn = placement.Atomics.Where(static atomic => atomic.DrawClass.DrawsMesh).ToArray();
        properties.Add(Property("Atomics", string.Create(culture,
            $"{drawn.Length} drawn, {placement.Atomics.Count - drawn.Length} emitter(s) (no mesh), ") +
            string.Create(culture, $"{drawn.Count(static atomic => !atomic.IsRendered)} without rpATOMICRENDER")));
        foreach (var atomic in drawn)
        {
            properties.Add(Property(string.Create(culture, $"Atomic {atomic.Index}"), DescribeAtomic(atomic)));
        }

        if (modelKey is not null)
        {
            properties.Add(Property("Model key", modelKey + (OblivionPspZoneModelParts.IsLit(placement)
                ? " (its own: lit, so its colors depend on its placement)"
                : " (shared by this zone's unlit placements of the resource with the same hidden state)")));
        }

        properties.Add(Property("Heading", OblivionPspWorldMarkers.Heading(placement.Entity.Matrix?.At ?? Vector3.Zero) is
            { } heading
            ? string.Create(culture, $"{heading * 180 / Math.PI:0.##} degrees from map +X toward +Y ") +
              "(the matrix's at row, the model's +Z; that it is the front is Assumed)"
            : "none: the at row is vertical"));
        return properties.AsReadOnly();
    }

    /// <summary>A placement element's details, or null for an identity the scene places no placement for.</summary>
    private static MapInspectionDetails? DescribePlacement(OblivionPspWorldSceneResult scene, ulong elementId)
    {
        var placement = scene.Instances.FirstOrDefault(instance => instance.ElementId == elementId);
        if (placement is null)
        {
            return null;
        }

        var zone = scene.Zone;
        var properties = new List<KeyValuePair<string, string>>(16);
        if (placement.EntityOrdinal < zone.Entities.Count)
        {
            var entity = zone.Entities[placement.EntityOrdinal];
            var category = OblivionPspWorldLegend.Category(entity.ClassName);
            var categories = OblivionPspWorldLegend.Legend.Categories;
            properties.Add(Property("Category",
                category >= 0 && category < categories.Count ? categories[category].Label : PlacementCategory));
            AddEntity(properties, zone, null, entity);
        }

        properties.AddRange(placement.Properties);
        properties.Add(Property("Element ID", ElementId(elementId)));
        return new MapInspectionDetails(placement.Label, properties);
    }

    /// <summary>One drawn atomic's line: its draw class, its blend, its lighting and its texture slots.</summary>
    private static string DescribeAtomic(OblivionPspPlacedAtomic atomic)
    {
        var culture = CultureInfo.InvariantCulture;
        var draw = atomic.DrawClass;
        var parts = new List<string>(6) { draw.Kind.ToString() };
        if (draw.Reason != OblivionPspDeferralReason.None)
        {
            parts.Add("deferred by " + draw.Reason);
        }

        if (draw.BlendTable is { } table)
        {
            parts.Add(string.Create(culture, $"blend table {table}") + table switch
            {
                OblivionPspAtomicDrawClass.InheritedTable =>
                    " (sets no blend: the previous flushed item's; drawn as alpha blend, an approximation)",
                OblivionPspAtomicDrawClass.AdditiveTable or OblivionPspAtomicDrawClass.AdditiveThenGuTable or
                    OblivionPspAtomicDrawClass.AdditiveFixTable => " (additive)",
                OblivionPspAtomicDrawClass.OpaqueTable => " (opaque, no depth writes in the game; drawn opaque)",
                _ => string.Empty
            });
        }

        parts.Add("cull " + draw.Cull);
        parts.Add(atomic.Lighting.IsLit
            ? string.Create(culture,
                $"lit (ambient {Vector(atomic.Lighting.Ambient)}, {atomic.Lighting.HardwareLights.Count} hardware light(s))")
            : "unlit");
        if (atomic.IsSkinned)
        {
            parts.Add("skinned, drawn in its bind pose");
        }

        if (atomic.IsMatFx)
        {
            parts.Add(atomic.Materials.Any(static material => material.UvMotion is not null)
                ? "MatFX, UV animation sampled at 0 s"
                : "MatFX, identity UV transform");
        }

        var slots = atomic.Materials.Select(static material => string.Create(CultureInfo.InvariantCulture,
            $"slot {material.Slot} ") + TextureText(material)).ToArray();
        if (slots.Length > 0)
        {
            parts.Add(string.Join(", ", slots));
        }

        return string.Join("; ", parts);
    }

    /// <summary>A material slot's texture outcome.</summary>
    private static string TextureText(OblivionPspPlacedMaterial material)
    {
        if (material.Material.Texture?.Name is not { } name)
        {
            return "untextured";
        }

        if (material.Texture is not { } texture)
        {
            return "'" + name + "'";
        }

        var uncertain = texture.Warning is null ? string.Empty : ", binding uncertain";
        return texture.Outcome switch
        {
            OblivionPspTextureOutcome.Bound when texture.Binding is { } binding => string.Create(
                CultureInfo.InvariantCulture,
                $"'{name}' bound ({binding.Role}, {binding.EntryName}, raster {binding.RasterOrdinal})") + uncertain,
            OblivionPspTextureOutcome.Bound => "'" + name + "' bound" + uncertain,
            OblivionPspTextureOutcome.Unbound => "'" + name + "' unbound (untextured, as in the game)",
            OblivionPspTextureOutcome.Unresolved => "'" + name + "' unresolved (untextured)",
            OblivionPspTextureOutcome.Undecodable => "'" + name + "' undecodable (untextured)",
            _ => "'" + name + "'"
        };
    }

    private static void AddEntity(List<KeyValuePair<string, string>> properties, OblivionPspWorldZone zone,
        OblivionPspWorldCatalogResult? catalog, OblivionPspEntity entity)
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

        if (catalog is null)
        {
            // A placement element: a drawn class is never a trigger or a spawner.
            return;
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
