using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>One material slot of a placed atomic's geometry, with its plugins and its texture's resolution.</summary>
/// <param name="Slot">The slot's index in the geometry's material list (the index its triangles name).</param>
/// <param name="Material">The material.</param>
/// <param name="Plugins">Its MatFX, 0xA01 and UV-animation plugins.</param>
/// <param name="Texture">Its texture's resolution (<see cref="OblivionPspZoneTextures" />), null when untextured.</param>
internal sealed record OblivionPspPlacedMaterial(
    int Slot,
    RwClumpMaterial Material,
    OblivionPspMaterialPlugins Plugins,
    OblivionPspMaterialTexture? Texture)
{
    /// <summary>The material's color and coefficients as the GE lighting reads them.</summary>
    public OblivionPspMaterialColor Color => OblivionPspMaterialColor.Of(Material);

    /// <summary>The material's resolved animation in the owning RWS, if the source names it unambiguously.</summary>
    public OblivionPspMatFxMotion? UvMotion { get; init; }

    /// <summary>The independently resolved dual-pass texture for the verified SRCALPHA / ONE draw.</summary>
    public OblivionPspMaterialTexture? SecondaryTexture { get; init; }
}

/// <summary>One atomic of a placed clump: its geometry, plugins, transform, draw class and lighting.</summary>
/// <param name="Index">The atomic's index in the clump.</param>
/// <param name="Atomic">The atomic.</param>
/// <param name="Geometry">Its geometry.</param>
/// <param name="Plugins">Its 0xA06, 0xA07 and MatFX plugins.</param>
/// <param name="GeometryPlugins">Its geometry's 0xA03 and skin plugins.</param>
/// <param name="BelowRoot">Lc: the frames from the atomic's up to, not including, the root.</param>
/// <param name="World">Lc x E: the atomic's world matrix (row vectors).</param>
/// <param name="DrawClass">How 0xA06 draws it.</param>
/// <param name="SphereCenter">Its world bounding sphere's center.</param>
/// <param name="SphereRadius">Its world bounding sphere's radius.</param>
/// <param name="Lighting">The lights it gathers.</param>
/// <param name="Materials">Its geometry's material slots, index-aligned.</param>
internal sealed record OblivionPspPlacedAtomic(
    int Index,
    RwClumpAtomic Atomic,
    RwClumpGeometry Geometry,
    OblivionPspAtomicPlugins Plugins,
    OblivionPspGeometryPlugins GeometryPlugins,
    Matrix4x4 BelowRoot,
    Matrix4x4 World,
    OblivionPspAtomicDrawClass DrawClass,
    Vector3 SphereCenter,
    float SphereRadius,
    OblivionPspAtomicLighting Lighting,
    IReadOnlyList<OblivionPspPlacedMaterial> Materials)
{
    /// <summary>Whether it draws through the MatFX pipeline (its 0x120 word is 1).</summary>
    public bool IsMatFx => Plugins.MatFx == 1;

    /// <summary>Whether its geometry is skinned (drawn in its stored, bind pose: an approximation).</summary>
    public bool IsSkinned => GeometryPlugins.Skin;

    /// <summary>
    ///     Whether its stored flags carry rpATOMICRENDER (<see cref="OblivionPspPlacementRules.AtomicRenderFlag" />): the
    ///     world render draws only such atomics (0x1E43DC), so one without it is drawn only in the default-off editor set.
    /// </summary>
    public bool IsRendered => (Atomic.Flags & OblivionPspPlacementRules.AtomicRenderFlag) != 0;
}

/// <summary>A placed object: a drawn-class entity, its model and its placement, hidden at load or not.</summary>
internal sealed class OblivionPspPlacement
{
    /// <summary>The entity.</summary>
    public required OblivionPspEntity Entity { get; init; }

    /// <summary>The model it attaches.</summary>
    public required OblivionPspModelChoice Model { get; init; }

    /// <summary>E: the entity's command-1 rows with the fourth column (0, 0, 0, 1).</summary>
    public required Matrix4x4 Placement { get; init; }

    /// <summary>Why the game hides it at load (<see cref="OblivionPspPlacementRules.HiddenReason" />), or null.</summary>
    public string? HiddenReason { get; init; }

    /// <summary>The RWS's top level when the model comes from one, else null.</summary>
    public OblivionPspRwsStream? Stream { get; init; }

    /// <summary>The model's clump, or null when it does not read (<see cref="Problem" /> says why).</summary>
    public RwClump? Clump { get; init; }

    /// <summary>Why the model is not drawn, or null.</summary>
    public string? Problem { get; init; }

    /// <summary>The clump's atomics, in clump order (empty when the clump does not read).</summary>
    public IReadOnlyList<OblivionPspPlacedAtomic> Atomics { get; init; } = [];

    /// <summary>Whether the game hides it at load.</summary>
    public bool IsHidden => HiddenReason is not null;

    /// <summary>A short label: the class, the entity's name when it has one, and its ordinal.</summary>
    public string Label => string.IsNullOrEmpty(Entity.Name)
        ? string.Create(CultureInfo.InvariantCulture, $"{Entity.ClassName} {Entity.Ordinal}")
        : string.Create(CultureInfo.InvariantCulture, $"{Entity.ClassName} '{Entity.Name}' {Entity.Ordinal}");
}

/// <summary>An entity that attaches a model this path does not draw as a placed object, kept for inspection.</summary>
/// <param name="EntityOrdinal">The entity's ordinal.</param>
/// <param name="ClassName">Its class.</param>
/// <param name="Role">Why it is not drawn here.</param>
/// <param name="Kind">Where its model would come from.</param>
internal sealed record OblivionPspModelHolder(
    int EntityOrdinal,
    string ClassName,
    OblivionPspPlacementRole Role,
    OblivionPspPlacedModelKind Kind);

/// <summary>
///     A model's clump as read from the bytes of the entry that holds its resource
///     (<see cref="OblivionPspPlacedObjectSet.ReadClumpBytes" />): the RWS top level when the model is one, the clump, or
///     why it does not read. Nothing is decoded beyond the clump.
/// </summary>
/// <param name="Stream">The RWS's top level when the model comes from one and it reads, else null.</param>
/// <param name="Clump">The clump, or null when the model does not read.</param>
/// <param name="Refusal">Why the model does not read (the zone path's problem text), or null.</param>
internal readonly record struct OblivionPspClumpBytes(OblivionPspRwsStream? Stream, RwClump? Clump, string? Refusal);

/// <summary>
///     The placed objects of one Oblivion PSP zone (placed-objects verifier VERDICT.txt section 5): every entity of a drawn
///     class that attaches a model (<see cref="OblivionPspPlacementRules" />), its clump read (from the CLUMP resource, or
///     the first CLUMP chunk of the RWS, <see cref="OblivionPspRwsStream" />), every atomic placed, classed, lit and
///     textured; the zone's sky domes (<see cref="SkyDomes" />); and the entities whose attached model is data
///     (<see cref="Holders" />).
/// </summary>
/// <remarks>
///     <para>
///         Retail (MEASURED, verdict claim 6 and the verifier's d02 table; zone entries only): placements of drawn classes
///         with a model 56 / 956 / 1,394 / 1,448 / 1,448 / 148 in the six builds, of which hidden at load 0 / 0 / 0 / 22 / 22
///         / 40 (every one a <c>CContainerBehaviour</c> with command 4 = 0xFFFFFFFF); atomics 140 / 2,679 / 3,732 / 3,814 /
///         3,814 / 425, every one storing flags 5 (rpATOMICCOLLISIONTEST | rpATOMICRENDER; verifier d11); every clump reads
///         under the reader's strict rules but one: Hub_1's effect clump (2006-11-21 to 2007-2-1), whose unlit geometry
///         carries 5 NaN normals, read with <see cref="RwClumpNormalPolicy.AllowNonfinite" />.
///     </para>
///     <para>
///         <b>Sky domes</b> (verdict claim 18, READ): the zone's sky path 0x62474 replaces the dome clone's root frame by a
///         translation to the camera (RwFrameTranslate 0x2142D0 with combine 0: identity rotation), so a dome is read
///         with E = the identity and no hide rule, and Shared's camera-centered sky presentation adds the camera's
///         translation (<see cref="OblivionPspPlacedObjectModel" />); the entity's own command-1 matrix is discarded. A dome
///         atomic is drawn unlit: the game lights a lit dome geometry at the camera, which a static document cannot place
///         (none of the retail domes is lit). Retail (MEASURED, TestOutput/psp-sky-dome-20261026/census): 0 / 10 / 20 / 22 /
///         22 / 2 domes in the six builds, every one an RWS with one CLUMP, 562 atomics in all (0 / 65 / 157 / 169 / 169 /
///         2), none lit, none an emitter, every dome's command 4 = 0; 53 of the 76 entity matrices rotate, which the sky
///         path discards.
///     </para>
/// </remarks>
internal sealed class OblivionPspPlacedObjectSet
{
    private OblivionPspPlacedObjectSet(IReadOnlyList<OblivionPspPlacement> placements,
        IReadOnlyList<OblivionPspPlacement> skyDomes, IReadOnlyList<OblivionPspModelHolder> holders)
    {
        Placements = placements;
        SkyDomes = skyDomes;
        Holders = holders;
    }

    /// <summary>A zone without placed objects.</summary>
    public static OblivionPspPlacedObjectSet Empty { get; } = new([], [], []);

    /// <summary>The placements, in entity order, hidden ones included.</summary>
    public IReadOnlyList<OblivionPspPlacement> Placements { get; }

    /// <summary>
    ///     The zone's <c>CSkyDome</c> entities that attach a model, in entity order, each read as the sky path draws it:
    ///     E the identity, never hidden, unlit (see the type remarks).
    /// </summary>
    public IReadOnlyList<OblivionPspPlacement> SkyDomes { get; }

    /// <summary>The entities whose attached model is data (never drawn), in entity order.</summary>
    public IReadOnlyList<OblivionPspModelHolder> Holders { get; }

    /// <summary>Reads a zone's placed objects (see the type remarks).</summary>
    /// <param name="zone">The zone.</param>
    /// <param name="entryBytes">The zone entry's bytes.</param>
    /// <param name="textures">The zone's texture resolver, shared with its world.</param>
    /// <param name="lights">The zone's lights.</param>
    /// <param name="cancellationToken">Observed per entity.</param>
    /// <returns>The placed objects.</returns>
    public static OblivionPspPlacedObjectSet Read(OblivionPspWorldZone zone, byte[] entryBytes,
        OblivionPspZoneTextures textures, OblivionPspWorldLights lights, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(entryBytes);
        ArgumentNullException.ThrowIfNull(textures);
        ArgumentNullException.ThrowIfNull(lights);
        var resources = new Dictionary<Guid, OblivionPspResourceWrapper>();
        foreach (var resource in zone.Resources)
        {
            resources.TryAdd(resource.Guid, resource);
        }

        var placements = new List<OblivionPspPlacement>();
        var skyDomes = new List<OblivionPspPlacement>();
        var holders = new List<OblivionPspModelHolder>();
        foreach (var entity in zone.Entities)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var model = OblivionPspPlacementRules.ChooseModel(entity, guid => resources.GetValueOrDefault(guid));
            if (model is null)
            {
                continue;
            }

            var role = OblivionPspPlacementRules.RoleOf(entity.ClassName);
            if (role == OblivionPspPlacementRole.Drawn)
            {
                placements.Add(ReadPlacement(entity, model, entryBytes, textures, lights, sky: false));
            }
            else if (role == OblivionPspPlacementRole.SkyDome)
            {
                skyDomes.Add(ReadPlacement(entity, model, entryBytes, textures, lights, sky: true));
            }
            else
            {
                holders.Add(new OblivionPspModelHolder(entity.Ordinal, entity.ClassName, role, model.Kind));
            }
        }

        return placements.Count == 0 && skyDomes.Count == 0 && holders.Count == 0
            ? Empty
            : new OblivionPspPlacedObjectSet(placements.AsReadOnly(), skyDomes.AsReadOnly(), holders.AsReadOnly());
    }

    private static OblivionPspPlacement ReadPlacement(OblivionPspEntity entity, OblivionPspModelChoice model,
        byte[] entryBytes, OblivionPspZoneTextures textures, OblivionPspWorldLights lights, bool sky)
    {
        // The sky path replaces the dome's root frame by the camera translation (see the type remarks).
        var placement = sky ? Matrix4x4.Identity : OblivionPspPlacementRules.Placement(entity);
        var hidden = sky ? null : OblivionPspPlacementRules.HiddenReason(entity);
        var read = ReadClumpBytes(model, entryBytes);
        if (read.Clump is not { } clump)
        {
            return Refused(entity, model, placement, hidden, read.Stream, read.Refusal ?? "its model does not read");
        }

        var (atomics, problem) = PlaceAtomics(clump, placement, textures, sky ? null : lights, read.Stream);
        return new OblivionPspPlacement
        {
            Entity = entity,
            Model = model,
            Placement = placement,
            HiddenReason = hidden,
            Stream = read.Stream,
            Clump = clump,
            Problem = problem,
            Atomics = atomics
        };
    }

    /// <summary>
    ///     Reads a model's clump from the bytes of the entry that holds its resource, as a placed object's is read: the CLUMP
    ///     resource's payload, or the first CLUMP chunk (0x10) of the RWS resource's top level, read with nonfinite normals
    ///     allowed (see the type remarks). No texture is resolved and no raster decoded.
    /// </summary>
    /// <param name="model">The model.</param>
    /// <param name="entryBytes">The bytes of the entry that holds the model's resource.</param>
    /// <returns>The RWS top level (for an RWS model), the clump, or why the model does not read.</returns>
    public static OblivionPspClumpBytes ReadClumpBytes(OblivionPspModelChoice model, byte[] entryBytes)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(entryBytes);
        ReadOnlySpan<byte> payload = entryBytes.AsSpan(model.Resource.PayloadOffset, model.Resource.PayloadLength);
        OblivionPspRwsStream? stream = null;
        if (model.Kind == OblivionPspPlacedModelKind.Rws)
        {
            stream = OblivionPspRwsStream.TryRead(payload, out var streamError);
            if (stream?.FirstClump is not { } chunk)
            {
                return new OblivionPspClumpBytes(stream, null, stream is null
                    ? "its RWS does not read: " + streamError
                    : "its RWS holds no CLUMP chunk (0x10), so the game attaches no model");
            }

            payload = OblivionPspRwsStream.Bytes(payload, chunk);
        }

        var clump = RwClumpReader.TryRead(payload, RwClumpNormalPolicy.AllowNonfinite, out var error);
        return clump is null
            ? new OblivionPspClumpBytes(stream, null, "its CLUMP does not read: " + error)
            : new OblivionPspClumpBytes(stream, clump, null);
    }

    /// <summary>
    ///     Places a clump's atomics in clump order under a placement E, as the placed objects are placed: each atomic at Lc
    ///     (its frames up to, not including, the root), its materials' textures resolved and decoded through
    ///     <paramref name="textures" />, its draw class and lighting read (see the type remarks). An atomic whose frame chain
    ///     does not reach the root is not placed, and the problem says so.
    /// </summary>
    /// <param name="clump">The clump.</param>
    /// <param name="placement">E: the placement (the identity for a sky dome and for a model read alone).</param>
    /// <param name="textures">The resolver the materials' names bind through.</param>
    /// <param name="lights">The lights the atomics gather, or null to draw every atomic unlit.</param>
    /// <param name="stream">The model's own RWS resource, for material animation bindings.</param>
    /// <returns>The placed atomics, in clump order, and the problem, or null.</returns>
    public static (IReadOnlyList<OblivionPspPlacedAtomic> Atomics, string? Problem) PlaceAtomics(RwClump clump,
        Matrix4x4 placement, OblivionPspZoneTextures textures, OblivionPspWorldLights? lights,
        OblivionPspRwsStream? stream = null)
    {
        ArgumentNullException.ThrowIfNull(clump);
        ArgumentNullException.ThrowIfNull(textures);
        var atomics = new List<OblivionPspPlacedAtomic>(clump.Atomics.Count);
        string? problem = null;
        for (var index = 0; index < clump.Atomics.Count; index++)
        {
            var atomic = clump.Atomics[index];
            if (OblivionPspPlacementRules.BelowRoot(clump.Frames, atomic.FrameIndex) is not { } below)
            {
                problem ??= "an atomic's frame chain does not reach the clump's root frame 0; that atomic is not placed";
                continue;
            }

            atomics.Add(ReadAtomic(index, atomic, clump.Geometries[atomic.GeometryIndex], below, placement, textures,
                lights, stream));
        }

        return (atomics.AsReadOnly(), problem);
    }

    /// <summary>
    ///     One atomic; null <paramref name="lights" /> draws it unlit (a sky dome's, see the type remarks, and a model read
    ///     alone's).
    /// </summary>
    private static OblivionPspPlacedAtomic ReadAtomic(int index, RwClumpAtomic atomic, RwClumpGeometry geometry,
        Matrix4x4 below, Matrix4x4 placement, OblivionPspZoneTextures textures, OblivionPspWorldLights? lights,
        OblivionPspRwsStream? stream)
    {
        var world = OblivionPspPlacementRules.World(below, placement);
        var plugins = OblivionPspClumpPlugins.Atomic(atomic);
        var geometryPlugins = OblivionPspClumpPlugins.Geometry(geometry);
        var materials = new OblivionPspPlacedMaterial[geometry.Materials.Count];
        var alphaBelowOpaque = false;
        for (var slot = 0; slot < materials.Length; slot++)
        {
            var material = geometry.Materials[slot];
            var materialPlugins = OblivionPspClumpPlugins.Material(material);
            var motion = plugins.MatFx == 1 && stream is not null
                ? OblivionPspMatFxMotion.Resolve(stream, materialPlugins)
                : null;
            alphaBelowOpaque |= (material.ColorRgba >> 24) < byte.MaxValue;
            materials[slot] = new OblivionPspPlacedMaterial(slot, material, materialPlugins,
                material.Texture is { } texture ? textures.Resolve(texture.Name) : null)
            {
                UvMotion = motion,
                SecondaryTexture = motion?.SecondaryTrack is not null && materialPlugins.MatFx?.Dual is
                    { SourceBlend: 5, DestinationBlend: 2, TextureName: { Length: > 0 } name }
                    ? textures.Resolve(name)
                    : null
            };
        }

        var drawClass = OblivionPspAtomicDrawClass.Of(plugins.Draw, plugins.EmitterIndex, geometryPlugins.Defer,
            alphaBelowOpaque);
        var (center, radius) = OblivionPspPlacementRules.WorldSphere(geometry.Geometry.BoundingSphere, world);
        var lighting = lights?.GatherAtomic(geometry.Geometry.Flags, center, radius) ?? OblivionPspAtomicLighting.Unlit;
        return new OblivionPspPlacedAtomic(index, atomic, geometry, plugins, geometryPlugins, below, world, drawClass,
            center, radius, lighting, materials);
    }

    private static OblivionPspPlacement Refused(OblivionPspEntity entity, OblivionPspModelChoice model,
        Matrix4x4 placement, string? hidden, OblivionPspRwsStream? stream, string problem)
    {
        return new OblivionPspPlacement
        {
            Entity = entity,
            Model = model,
            Placement = placement,
            HiddenReason = hidden,
            Stream = stream,
            Problem = problem
        };
    }
}
