using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.RenderWare;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>One drawn placement's instance in a zone's split scene (<see cref="OblivionPspZoneModelParts" />).</summary>
/// <param name="PlacementIndex">The placement's index in <see cref="OblivionPspPlacedObjectSet.Placements" />.</param>
/// <param name="EntityOrdinal">Its entity's ordinal in the zone entry.</param>
/// <param name="ElementId">The instance's element identity: its entity marker's (<see cref="OblivionPspWorldLegend.Element" />).</param>
/// <param name="ModelKey">The model key its document is read by (<see cref="OblivionPspZoneModelParts.KeyOf" />).</param>
/// <param name="Transform">E, the placement (finite affine: the stored fourth column forced to (0, 0, 0, 1)).</param>
/// <param name="LocalBounds">The model-space box around its drawn atomics' bounding spheres, or null (framing only).</param>
/// <param name="Ceiling">Whether it is in the ceilings layer set (<see cref="OblivionPspZoneModelParts.IsCeiling" />).</param>
/// <param name="Hidden">Whether the game hides it at load (its document puts every node in scene.editor).</param>
/// <param name="Label">The placement's label (its class, name and ordinal).</param>
/// <param name="Properties">
///     Its Inspection lines (<see cref="OblivionPspWorldInspection.PlacementProperties" />), computed once when the scene is
///     built so the presentation keeps no placement, clump or document alive.
/// </param>
internal sealed record OblivionPspPlacementInstance(
    int PlacementIndex,
    int EntityOrdinal,
    ulong ElementId,
    string ModelKey,
    Matrix4x4 Transform,
    Bounds3? LocalBounds,
    bool Ceiling,
    bool Hidden,
    string Label,
    IReadOnlyList<KeyValuePair<string, string>> Properties);

/// <summary>
///     The documents a zone's split scene draws, built once from one loaded geometry: the world part (the render world and
///     the sky domes, <see cref="OblivionPspWorldModelBuilder.BuildWorldPart" />) and one document per distinct placement
///     model key, with the instance list that places them.
/// </summary>
/// <remarks>
///     <para>
///         <b>The rule</b> (psp-map-and-picking design R1 to R3; docs/formats/oblivion-psp-zone-instances-20261028.md). The
///         game attaches a CLONE of each drawn-class entity's model and adds it to the zone world (activation 0x429AC ->
///         0x42944 -> RpWorldAddClump 0x1E72A0, OblivionPspPlacementRules), one object per entity; the scene mirrors that
///         with one instance per placement whose model reads, in entity order, hidden ones included, its element identity
///         the entity marker's (<see cref="OblivionPspWorldLegend.Element" />) and its transform E. Its document holds one
///         root node at the IDENTITY with the drawn atomics as children at Lc, so the composed world is Lc x I x E =
///         Lc x E, what the whole-zone document draws (the vertex colors are baked from the atomic's world as read, never
///         from the root: <see cref="OblivionPspPlacedObjectModel.AppendPlacement" />).
///     </para>
///     <para>
///         <b>Sharing</b> (<see cref="KeyOf" />). A placement any of whose drawn atomics' geometry carries 0x20 (lit: its
///         colors depend on E) owns its document, <see cref="OblivionPspWorldIds.Entity" />; every other placement shares
///         the document of its resource GUID, hidden state and ceiling membership, <see cref="OblivionPspWorldIds.Model" />:
///         exact, since an unlit vertex color is material x prelit and never reads E (OblivionPspWorldShading), normals are
///         read only for lit atomics, and the draw class, alpha mode and textures depend on the atomic and the zone only.
///         Retail (MEASURED, TestOutput/psp-map-and-picking-20261027/stage/out/ceiling_BUILD.json, the verifier's readers):
///         21 / 343 / 450 / 495 / 495 / 66 model keys over the six builds, the world parts included, at most 11 / 31 / 32 /
///         41 / 41 / 33 a zone.
///     </para>
///     <para>
///         <b>Ceilings</b> (<see cref="IsCeiling" />; owner call 7.2, the fallback (c) by the census). Sky-dome MODELS held by
///         ordinary <c>CSceneObject</c> placements are drawn at E in 3D (the game adds them to the world) and put in the
///         default-on <c>scene.ceilings</c> set, which the top view hides; drawn there their up-facing fronts paint 3.6 to
///         29 times the footprint. The membership is by name: a drawn atomic's material names a texture containing "sky",
///         ASCII case folded (0 / 24 / 22 / 23 / 23 / 0 placements). ⚠ The enclosure rule the design proposed (the drawn
///         atomics' world bounding spheres together contain the world box's eight corners, <see cref="Encloses" />) selects a
///         strict subset, 0 / 24 / 19 / 20 / 20 / 0: it misses the 2007 builds' RhaltaOb_6 50, RhaltaOb_7 77 and RhaltaOb_8
///         66 cloud layers, which sit above the ground; the resource-name oracle the design named finds 2 (2006-11-21) and
///         0 elsewhere (the resources are unnamed). The name rule is a stated approximation (Inferred: the game knows no
///         ceiling).
///     </para>
///     <para>
///         The documents share one zone image table (<see cref="OblivionPspZoneImages" />, a raster encoded once) and one
///         diagnostic tally: every placement is emitted in entity order (a later placement of an already built shared key,
///         and a placement whose model reads under a placement matrix that is not finite affine, which is no instance,
///         into a scratch document that is discarded) and the sky domes last, so the world part's diagnostics and summary
///         row are the whole-zone document's.
///     </para>
/// </remarks>
internal sealed class OblivionPspZoneModelParts
{
    /// <summary>The texture-name fragment that marks a sky-dome model (ASCII case folded).</summary>
    public const string SkyTextureFragment = "sky";

    private readonly IReadOnlyDictionary<string, ModelDocument> _models;

    private OblivionPspZoneModelParts(OblivionPspWorldZone zone, ModelDocument world,
        IReadOnlyList<OblivionPspPlacementInstance> instances, IReadOnlyDictionary<string, ModelDocument> models)
    {
        Zone = zone;
        World = world;
        WorldKey = OblivionPspWorldIds.World(zone.EntryName);
        Instances = instances;
        _models = models;
    }

    /// <summary>The zone.</summary>
    public OblivionPspWorldZone Zone { get; }

    /// <summary>The world part's model key (<see cref="OblivionPspWorldIds.World" />).</summary>
    public string WorldKey { get; }

    /// <summary>The world part: the render world and the sky domes.</summary>
    public ModelDocument World { get; }

    /// <summary>The placement instances, in entity order.</summary>
    public IReadOnlyList<OblivionPspPlacementInstance> Instances { get; }

    /// <summary>How many placement documents the parts hold (the distinct placement model keys).</summary>
    public int PlacementDocumentCount => _models.Count;

    /// <summary>The document a model key names: the world part, or a placement part of this zone.</summary>
    /// <param name="modelKey">A model key.</param>
    /// <param name="model">The document on success.</param>
    /// <returns>False for a key this zone's parts do not hold.</returns>
    public bool TryGetModel(string modelKey, [NotNullWhen(true)] out ModelDocument? model)
    {
        ArgumentNullException.ThrowIfNull(modelKey);
        if (string.Equals(modelKey, WorldKey, StringComparison.Ordinal))
        {
            model = World;
            return true;
        }

        return _models.TryGetValue(modelKey, out model);
    }

    /// <summary>Builds the parts (see the type remarks).</summary>
    /// <param name="geometry">The zone's loaded geometry.</param>
    /// <param name="sourceIdentity">Every document's source identity (the pack path and entry).</param>
    /// <param name="cancellationToken">Observed per placement.</param>
    /// <returns>The parts.</returns>
    public static OblivionPspZoneModelParts Build(OblivionPspWorldGeometry geometry, string sourceIdentity,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceIdentity);
        var instances = Plan(geometry);
        var byIndex = instances.ToDictionary(static instance => instance.PlacementIndex);
        var images = new OblivionPspZoneImages();
        var rules = OblivionPspBlendTableRules.For(geometry.Chain.Persistent.List);
        var tally = new OblivionPspPlacedObjectModel.Tally(rules);
        var models = new Dictionary<string, ModelDocument>(StringComparer.Ordinal);
        var placements = geometry.Objects.Placements;
        var inPlaceBlend = 0;
        for (var index = 0; index < placements.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var placement = placements[index];
            if (!byIndex.TryGetValue(index, out var instance))
            {
                // Not an instance. A model that does not read is counted only, as the whole-zone document counts it; a
                // model that reads under a placement that is not a finite affine matrix is still emitted, into a scratch
                // document that is discarded, because the whole-zone document emits it and its meshes feed the tally and
                // the in-place Blend count.
                var scratch = OblivionPspPlacedObjectModel.AppendPlacement(placement, Matrix4x4.Identity,
                    placement.Label, new OblivionPspModelContent(images, playMatFx: true),
                    new Dictionary<OblivionPspPlacedObjectModel.MaterialKey, int>(), rules, tally);
                inPlaceBlend += scratch?.Atomics.Count(static atomic => atomic.Node.InPlaceBlend) ?? 0;
                continue;
            }

            var label = PartLabel(placement, instance.ModelKey);
            var content = new OblivionPspModelContent(images, playMatFx: true);
            var emission = OblivionPspPlacedObjectModel.AppendPlacement(placement, Matrix4x4.Identity, label, content,
                new Dictionary<OblivionPspPlacedObjectModel.MaterialKey, int>(), rules, tally) ?? throw
                new InvalidOperationException("A planned placement's model no longer reads.");
            inPlaceBlend += emission.Atomics.Count(static atomic => atomic.Node.InPlaceBlend);
            if (models.ContainsKey(instance.ModelKey))
            {
                continue;
            }

            models.Add(instance.ModelKey, new ModelDocument(OblivionPspWorldModelBuilder.FormatId, label,
                [new SceneDefinition(label, [emission.Root])], content.Nodes, content.Meshes, content.Materials,
                content.Images, content.Samplers, animations: content.Animations, sourceIdentity: sourceIdentity,
                units: OblivionPspWorldFrame.DocumentUnits, sourceBasis: OblivionPspWorldFrame.DocumentBasis,
                layerSets: OblivionPspWorldModelBuilder.LayerSets(emission.HiddenNodes,
                    instance.Ceiling ? emission.Nodes.ToArray() : null)));
        }

        var world = OblivionPspWorldModelBuilder.BuildWorldPart(geometry, sourceIdentity, images, rules, tally,
            inPlaceBlend, cancellationToken);
        return new OblivionPspZoneModelParts(geometry.Zone, world, instances, models);
    }

    /// <summary>
    ///     The placement instances of a zone, without building a document (the map's inspection reads them too): every
    ///     placement whose model reads and whose placement is a finite affine matrix, in entity order.
    /// </summary>
    /// <param name="geometry">The zone's loaded geometry.</param>
    /// <returns>The instances.</returns>
    public static IReadOnlyList<OblivionPspPlacementInstance> Plan(OblivionPspWorldGeometry geometry)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        var zone = geometry.Zone;
        var placements = geometry.Objects.Placements;
        var instances = new List<OblivionPspPlacementInstance>(placements.Count);
        for (var index = 0; index < placements.Count; index++)
        {
            var placement = placements[index];
            if (placement.Clump is null || !SceneAffineTransform.IsFiniteAffine(placement.Placement))
            {
                continue;
            }

            var ceiling = IsCeiling(placement);
            var key = KeyOf(zone.EntryName, placement, ceiling);
            instances.Add(new OblivionPspPlacementInstance(index, placement.Entity.Ordinal,
                OblivionPspWorldLegend.Element(placement.Entity.Ordinal), key, placement.Placement,
                LocalBounds(placement), ceiling, placement.IsHidden, placement.Label,
                OblivionPspWorldInspection.PlacementProperties(placement, key, ceiling)));
        }

        return instances.AsReadOnly();
    }

    /// <summary>
    ///     A placement's model key (see the type remarks): its own <see cref="OblivionPspWorldIds.Entity" /> when it is lit
    ///     (<see cref="IsLit" />), else the shared <see cref="OblivionPspWorldIds.Model" /> of its resource, hidden state and
    ///     ceiling membership.
    /// </summary>
    /// <param name="entryName">The zone's entry name.</param>
    /// <param name="placement">The placement.</param>
    /// <param name="ceiling">Whether it is in the ceilings layer set.</param>
    /// <returns>The model key.</returns>
    public static string KeyOf(string entryName, OblivionPspPlacement placement, bool ceiling)
    {
        ArgumentNullException.ThrowIfNull(placement);
        return IsLit(placement)
            ? OblivionPspWorldIds.Entity(entryName, placement.Entity.Ordinal)
            : OblivionPspWorldIds.Model(entryName, placement.Model.Resource.Guid, placement.IsHidden, ceiling);
    }

    /// <summary>Whether any drawn atomic's geometry carries 0x20 (rpGEOMETRYLIGHT): its colors then depend on E.</summary>
    /// <param name="placement">The placement.</param>
    /// <returns>True for a lit placement.</returns>
    public static bool IsLit(OblivionPspPlacement placement)
    {
        ArgumentNullException.ThrowIfNull(placement);
        return placement.Atomics.Any(static atomic =>
            atomic.DrawClass.DrawsMesh && (atomic.Geometry.Geometry.Flags & RwWorldFlags.Light) != 0);
    }

    /// <summary>
    ///     Whether a placement is in the ceilings layer set (see the type remarks): a drawn atomic's material names a texture
    ///     containing <see cref="SkyTextureFragment" />, ASCII case folded.
    /// </summary>
    /// <param name="placement">The placement.</param>
    /// <returns>True for a sky-dome model.</returns>
    public static bool IsCeiling(OblivionPspPlacement placement)
    {
        ArgumentNullException.ThrowIfNull(placement);
        return placement.Atomics.Where(static atomic => atomic.DrawClass.DrawsMesh)
            .SelectMany(static atomic => atomic.Materials)
            .Any(static material => material.Material.Texture?.Name is { } name &&
                                    name.Contains(SkyTextureFragment, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     The design's enclosure rule, kept as the census's near miss (see the type remarks): the drawn atomics' world
    ///     bounding spheres together contain all eight corners of the render world's header box; false when the box or every
    ///     sphere is not finite.
    /// </summary>
    /// <param name="placement">The placement.</param>
    /// <param name="world">The zone's world facts, or null.</param>
    /// <returns>True when the spheres enclose the box.</returns>
    public static bool Encloses(OblivionPspPlacement placement, OblivionPspWorldSummary? world)
    {
        ArgumentNullException.ThrowIfNull(placement);
        if (world is null || !Finite(world.Inf) || !Finite(world.Sup))
        {
            return false;
        }

        var spheres = placement.Atomics
            .Where(static atomic => atomic.DrawClass.DrawsMesh && Finite(atomic.SphereCenter) &&
                                    float.IsFinite(atomic.SphereRadius) && atomic.SphereRadius >= 0)
            .Select(static atomic => (Center: atomic.SphereCenter, Radius: (double)atomic.SphereRadius))
            .ToArray();
        if (spheres.Length == 0)
        {
            return false;
        }

        foreach (var x in (ReadOnlySpan<float>)[world.Inf.X, world.Sup.X])
        {
            foreach (var y in (ReadOnlySpan<float>)[world.Inf.Y, world.Sup.Y])
            {
                foreach (var z in (ReadOnlySpan<float>)[world.Inf.Z, world.Sup.Z])
                {
                    var corner = new Vector3(x, y, z);
                    if (!spheres.Any(sphere => Distance(corner, sphere.Center) <= sphere.Radius))
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    }

    /// <summary>
    ///     A placement part's model-space bounds: per drawn atomic the geometry's sphere carried through Lc
    ///     (<see cref="OblivionPspPlacementRules.WorldSphere" /> with the atomic's <c>BelowRoot</c>), the box of center plus
    ///     and minus radius, unioned; null without a finite sphere. Framing and culling before the mesh loads only.
    /// </summary>
    /// <param name="placement">The placement.</param>
    /// <returns>The bounds, or null.</returns>
    public static Bounds3? LocalBounds(OblivionPspPlacement placement)
    {
        ArgumentNullException.ThrowIfNull(placement);
        var minimum = new Vector3(float.PositiveInfinity);
        var maximum = new Vector3(float.NegativeInfinity);
        var any = false;
        foreach (var atomic in placement.Atomics.Where(static atomic => atomic.DrawClass.DrawsMesh))
        {
            var (center, radius) = OblivionPspPlacementRules.WorldSphere(atomic.Geometry.Geometry.BoundingSphere,
                atomic.BelowRoot);
            var extent = new Vector3(radius);
            if (!Finite(center) || !float.IsFinite(radius) || radius < 0 || !Finite(center - extent) ||
                !Finite(center + extent))
            {
                continue;
            }

            minimum = Vector3.Min(minimum, center - extent);
            maximum = Vector3.Max(maximum, center + extent);
            any = true;
        }

        return any ? new Bounds3(minimum, maximum) : null;
    }

    /// <summary>
    ///     A placement part's name: the placement's label for its own document, else the model it shares (its kind and its
    ///     resource's name, or its GUID when the resource is unnamed).
    /// </summary>
    private static string PartLabel(OblivionPspPlacement placement, string modelKey)
    {
        if (!modelKey.Contains("/" + OblivionPspWorldIds.ModelPart + "/", StringComparison.Ordinal))
        {
            return placement.Label;
        }

        var resource = placement.Model.Resource;
        var name = resource.Name.Length > 0 ? resource.Name : resource.Guid.ToString("D", CultureInfo.InvariantCulture);
        return placement.Model.Kind.ToString() + " '" + name + "'";
    }

    private static bool Finite(Vector3 value)
    {
        return float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
    }

    private static double Distance(Vector3 a, Vector3 b)
    {
        var x = (double)a.X - b.X;
        var y = (double)a.Y - b.Y;
        var z = (double)a.Z - b.Z;
        return Math.Sqrt(x * x + y * y + z * z);
    }
}
