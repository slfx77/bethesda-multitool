using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>Where a placed atomic landed in the document.</summary>
/// <param name="Node">Its node.</param>
/// <param name="Mesh">Its mesh, or null when its geometry has no triangle to draw.</param>
/// <param name="InPlaceBlend">
///     Whether it draws in place (depth writes on in the game) through a material lowered to Blend, which writes no depth.
/// </param>
internal readonly record struct OblivionPspAtomicNode(int Node, int? Mesh, bool InPlaceBlend);

/// <summary>What the placed objects added to a zone's document.</summary>
/// <param name="Roots">The placement nodes, the scene's further roots, in placement order.</param>
/// <param name="SkyRoots">
///     The sky domes' nodes, scene roots each beginning a camera-centered sky subtree, in entity order.
/// </param>
/// <param name="HiddenNodes">
///     The default-off editor layer set's members: the nodes of the placements the game hides at load and their atomics',
///     and those of the atomics whose stored flags lack rpATOMICRENDER.
/// </param>
/// <param name="PlacementNodes">Each placement's node, index-aligned (null for a model that does not read).</param>
/// <param name="AtomicNodes">
///     Each drawn atomic's node, mesh and in-place Blend flag (<see cref="OblivionPspAtomicNode" />), keyed by placement
///     and atomic index.
/// </param>
/// <param name="Diagnostics">The placed objects' diagnostics.</param>
internal sealed record OblivionPspPlacedObjectOutput(
    IReadOnlyList<int> Roots,
    IReadOnlyList<int> SkyRoots,
    IReadOnlyList<int> HiddenNodes,
    IReadOnlyList<int?> PlacementNodes,
    IReadOnlyDictionary<(int Placement, int Atomic), OblivionPspAtomicNode> AtomicNodes,
    IReadOnlyList<SceneDiagnostic> Diagnostics);

/// <summary>What one placement added to a document (<see cref="OblivionPspPlacedObjectModel.AppendPlacement" />).</summary>
/// <param name="Root">The placement's node.</param>
/// <param name="HiddenNodes">
///     Its nodes in the default-off editor layer set: every node when the game hides it at load, else the atomics whose
///     stored flags lack rpATOMICRENDER.
/// </param>
/// <param name="Atomics">Each drawn atomic's index in the clump and where it landed, in clump order.</param>
internal sealed record OblivionPspPlacementEmission(
    int Root,
    IReadOnlyList<int> HiddenNodes,
    IReadOnlyList<(int Atomic, OblivionPspAtomicNode Node)> Atomics)
{
    /// <summary>Every node the placement added: its root, then its atomics' nodes.</summary>
    public IEnumerable<int> Nodes => Atomics.Select(static atomic => atomic.Node.Node).Prepend(Root);
}

/// <summary>
///     Adds a zone's placed objects to its <c>ModelDocument</c> (<see cref="OblivionPspWorldModelBuilder" />): in the
///     whole-zone document (<see cref="OblivionPspWorldIds.Zone" />) one node per placement at E, or, in a placement part
///     (<see cref="OblivionPspZoneModelParts" />), one root node at the identity whose scene instance carries E; one child
///     node per drawn atomic at Lc (so the atomic's world is Lc x E, row vectors, as <see cref="OblivionPspPlacementRules" />
///     states), a mesh per atomic in its stored model coordinates, materials as the GE draws them
///     (<see cref="OblivionPspAtomicDrawClass" />), the GE lighting baked into the vertex colors.
/// </summary>
/// <remarks>
///     <para>
///         <b>Hidden at load</b>: a placement the game hides (<see cref="OblivionPspPlacementRules.HiddenReason" />) is drawn
///         only in the default-off <c>scene.editor</c> layer set (its node and its atomics' nodes), which the Oblivion PSP
///         adapter opens turned off, as other hidden content is; so is an atomic whose stored flags lack rpATOMICRENDER
///         (<see cref="OblivionPspPlacedAtomic.IsRendered" />; none in retail). <b>Emitters</b> (0xA07 index of 0 or more)
///         get no node: the game never draws their mesh.
///     </para>
///     <para>
///         <b>Geometry</b>: the geometry's triangles (v0, v1, v2) as stored, those with a repeated corner left out, grouped
///         by material slot (stored order kept), counter-clockwise fronts as the world's (both agree with their BINMESH
///         strips under the same rule). Positions in the clump's model space, the node chain placing them; a mesh per
///         atomic, so a clump drawn twice is two meshes (its vertex colors are lit per placement). The vertex colors come
///         from the atomic's world matrix and lighting as the placement was read
///         (<see cref="OblivionPspPlacedAtomic.World" />, <see cref="OblivionPspPlacedAtomic.Lighting" />), never from the
///         root transform a caller passes to <see cref="AppendPlacement" />, which only places the root node.
///     </para>
///     <para>
///         <b>Color</b>: every material is unlit with base color (1, 1, 1, 1); each vertex carries the GE lighting output
///         (<see cref="OblivionPspWorldShading.Shade" />) with the GEOMETRY's flags: unlit = material x prelit; lit (the zone's
///         atomic lights, <see cref="OblivionPspWorldLights.GatherAtomic" />) = prelit + EMC + the diffuse terms at the vertex's
///         world position and normal (the normal transformed by the atomic's world matrix and renormalized: the GE's
///         renormalization under scale is not established, an approximation), sRGB-decoded.
///     </para>
///     <para>
///         <b>Textures</b>: by name through the zone's texture chain, the world's (<see cref="OblivionPspZoneTextures" />: the
///         zone's own dictionaries, then a recognized pack's persistent streams newest first, then the loose NAME.txd as
///         G on a fresh entry; ASCII case-insensitively; Assumed for placed objects: no class or UI stream loaded after the
///         persistent ones, and no dictionary created between the zone's own and the model, holds the name), sampled by
///         the bound raster's +0x68 word through the world mapping
///         (<see cref="OblivionPspWorldSampler" />), bound only when the geometry carries texture coordinates (flags 0x84, as
///         the immediate path binds), the coordinates through the MatFX UV transform at the first authored key and
///         additional offset curves for a resolved channel with a fixed affine basis. A name that does
///         not resolve leaves the material untextured, with a diagnostic naming the problem: information
///         (<see cref="TextureUnboundCode" />) when no dictionary live when the zone loads holds it, as the game draws it
///         too, else a warning (<see cref="TextureUnresolvedCode" />); a binding past an unread part of the chain carries a
///         warning (<see cref="TextureBindingUncertainCode" />).
///     </para>
///     <para>
///         <b>Alpha and draw state</b>: an in-place or default-callback atomic takes the world's classes
///         (<see cref="OblivionPspWorldAlpha" />, with geometry flags; ⚠ one lowered to Blend writes no depth where the game
///         writes it, since Shared ties the depth write to the alpha mode); a deferred atomic draws through its table entry
///         (<see cref="OblivionPspBlendTableRules" />, chosen by the pack's persistent-stream row): Additive for entries 2,
///         3 and 5 (ALPHA(ADD, SRC_ALPHA, FIX) with DFIX 0xFFFFFF, out = src x As + dst, depth writes off, as Shared's
///         Additive draws it; <see cref="AdditiveCode" />), Opaque for entry 4, Blend otherwise (the deferred flush writes
///         no depth, as Shared's Blend does); an in-place-table atomic likewise, except through entry 0, which keeps the
///         world's classes. ⚠ Table 0 inherits the previously flushed item's blend
///         (<see cref="OblivionPspBlendTableRules.InheritsFlushBlend" />) and is drawn Blend over its own alpha; the June 2006
///         build's entry 3 subtracts (REVERSE_SUBTRACT) and is drawn Blend (<see cref="SubtractiveCode" />); the GE adds
///         stored 8-bit values where Shared adds linear ones into an sRGB target (stated). Two-sided when the atomic's cull is
///         CULLNONE. The deferred list's order (reverse push, unsorted), the zone fog on in-place atomics, the exact blend
///         words and these approximations are native rows (<see cref="OblivionPspPlacedObjectNativeState" />).
///     </para>
///     <para>
///         <b>Sky domes</b> (<see cref="OblivionPspPlacedObjectSet.SkyDomes" />; verdict claim 18): each dome is a root node
///         at the identity carrying Shared's camera-centered sky presentation, which adds the camera's translation as the
///         sky path's RwFrameTranslate does and draws the subtree first, depth test and writes off (the game writes no
///         depth there and draws it right after the frame clear, so its depth test passes everywhere); its atomics are the
///         children at Lc, in the order the sky path draws them (<see cref="SkyDrawOrder" />), which Shared keeps for sky
///         draws. Meshes, materials and the approximations above are the placed objects'; the sky path's fog
///         (FOGENABLE 1 around the dome) is not drawn. Atomics without rpATOMICRENDER are in the default-off editor set.
///     </para>
/// </remarks>
internal static class OblivionPspPlacedObjectModel
{
    /// <summary>A placed material texture the zone cannot draw, and the game may (warning).</summary>
    public const string TextureUnresolvedCode = "bmt.oblivionpsp.objects.texture-unresolved";

    /// <summary>
    ///     A placed material texture no dictionary live when the zone loads holds (a recognized pack): untextured, as the
    ///     game draws it (information, one per name).
    /// </summary>
    public const string TextureUnboundCode = "bmt.oblivionpsp.objects.texture-unbound";

    /// <summary>
    ///     A placed binding found past a part of the chain that does not read: the game may bind another raster.
    /// </summary>
    public const string TextureBindingUncertainCode = "bmt.oblivionpsp.objects.texture-binding-uncertain";

    /// <summary>A placed model that does not read and is not drawn.</summary>
    public const string ModelUnreadCode = "bmt.oblivionpsp.objects.model-unread";

    /// <summary>
    ///     The additive atomics (table entries 2, 3 and 5), drawn with Shared's additive blend (information, with the stated
    ///     equation and domain caveats).
    /// </summary>
    public const string AdditiveCode = "bmt.oblivionpsp.objects.additive";

    /// <summary>The June 2006 build's subtractive atomics (table entry 3), drawn as alpha blend (warning).</summary>
    public const string SubtractiveCode = "bmt.oblivionpsp.objects.subtractive";

    /// <summary>MatFX materials whose primary motion is represented by a static sample or an unresolved binding.</summary>
    public const string UvAnimationCode = "bmt.oblivionpsp.objects.uv-animation";

    /// <summary>MatFX dual passes outside the supported blend or texture binding.</summary>
    public const string DualPassCode = "bmt.oblivionpsp.objects.dual-pass";

    /// <summary>Skinned atomics, drawn in their stored (bind) pose.</summary>
    public const string SkinCode = "bmt.oblivionpsp.objects.skin-bind-pose";

    /// <summary>Fog-volume placements whose layer atomics are not decoded.</summary>
    public const string FogVolumeCode = "bmt.oblivionpsp.objects.fog-volume";

    /// <summary>Lit atomics whose geometry carries nonfinite normals.</summary>
    public const string NormalsCode = "bmt.oblivionpsp.objects.nonfinite-normals";

    /// <summary>A bound raster whose filter byte has no GE filter.</summary>
    public const string SamplerUndefinedCode = "bmt.oblivionpsp.objects.sampler-undefined";

    /// <summary>The placements hidden at load (information).</summary>
    public const string HiddenCode = "bmt.oblivionpsp.objects.hidden-at-load";

    /// <summary>The emitter atomics, whose mesh is not drawn (information).</summary>
    public const string EmittersCode = "bmt.oblivionpsp.objects.emitters";

    /// <summary>The atomics whose stored flags lack rpATOMICRENDER, drawn only in the editor set (information).</summary>
    public const string UnrenderedCode = "bmt.oblivionpsp.objects.not-rendered";

    /// <summary>The sky domes drawn as camera-centered sky subtrees (information).</summary>
    public const string SkyCode = "bmt.oblivionpsp.objects.sky-dome";

    /// <summary>The geometry flags that carry texture coordinates (one or two sets): the immediate path's 0x84.</summary>
    public const uint TexturedFlags = RwGeometry.TexturedFlag | RwGeometry.Textured2Flag;

    /// <summary>The geometry flag that modulates by the material color (0x40, the world's bit).</summary>
    public const uint ModulateFlag = RwWorldFlags.ModulateMaterialColor;

    /// <summary>How many names a summary diagnostic lists before "and N more".</summary>
    private const int Listed = 8;

    /// <summary>Adds the placed objects (see the type remarks).</summary>
    /// <param name="geometry">The zone's loaded geometry.</param>
    /// <param name="content">The document's lists, the world already in them.</param>
    /// <param name="cancellationToken">Observed per placement.</param>
    /// <returns>What was added.</returns>
    public static OblivionPspPlacedObjectOutput Append(OblivionPspWorldGeometry geometry, OblivionPspModelContent content,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(content);
        var placements = geometry.Objects.Placements;
        var roots = new List<int>();
        var hidden = new List<int>();
        var placementNodes = new int?[placements.Count];
        var atomicNodes = new Dictionary<(int Placement, int Atomic), OblivionPspAtomicNode>();
        var materials = new Dictionary<MaterialKey, int>();
        var rules = OblivionPspBlendTableRules.For(geometry.Chain.Persistent.List);
        var tally = new Tally(rules);
        for (var index = 0; index < placements.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var placement = placements[index];
            if (AppendPlacement(placement, placement.Placement, placement.Label, content, materials, rules, tally) is not
                { } emission)
            {
                continue;
            }

            placementNodes[index] = emission.Root;
            roots.Add(emission.Root);
            hidden.AddRange(emission.HiddenNodes);
            foreach (var (atomic, landed) in emission.Atomics)
            {
                atomicNodes.Add((index, atomic), landed);
            }
        }

        var skyRoots = AppendSkyDomes(geometry, content, materials, rules, tally, hidden, cancellationToken);
        return new OblivionPspPlacedObjectOutput(roots.AsReadOnly(), skyRoots, hidden.AsReadOnly(),
            placementNodes, atomicNodes, tally.Diagnostics());
    }

    /// <summary>
    ///     Adds one placement (counted in <paramref name="tally" /> first, as every placement is, its model read or not):
    ///     its root node at <paramref name="rootTransform" />, named <paramref name="label" />, and one child node per drawn
    ///     atomic at Lc with its mesh (see the type remarks). The whole-zone document passes E and the placement's label; a
    ///     placement part passes the identity (its instance carries E). The vertex colors never read the root transform.
    /// </summary>
    /// <param name="placement">The placement.</param>
    /// <param name="rootTransform">The root node's local transform.</param>
    /// <param name="label">The root node's name and the prefix of its atomics' node and mesh names.</param>
    /// <param name="content">The document's lists.</param>
    /// <param name="materials">The document's placed materials by identity.</param>
    /// <param name="rules">The pack's blend table rule.</param>
    /// <param name="tally">The counts the zone's diagnostics report.</param>
    /// <returns>What was added, or null when the placement's model does not read (nothing is added).</returns>
    public static OblivionPspPlacementEmission? AppendPlacement(OblivionPspPlacement placement, Matrix4x4 rootTransform,
        string label, OblivionPspModelContent content, Dictionary<MaterialKey, int> materials,
        OblivionPspBlendTableRules rules, Tally tally)
    {
        ArgumentNullException.ThrowIfNull(placement);
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(materials);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(tally);
        tally.Count(placement);
        return placement.Clump is null
            ? null
            : AppendClump(label, rootTransform, placement.Atomics, placement.IsHidden, content, materials, rules,
                tally);
    }

    /// <summary>
    ///     Adds one model's placed atomics (<see cref="AppendPlacement" /> after counting a placement; a model read alone,
    ///     <see cref="OblivionPspMemberModel" />, after counting it with <see cref="Tally.CountModel" />): its root node at
    ///     <paramref name="rootTransform" />, named <paramref name="label" />, and one child node per drawn atomic at Lc with
    ///     its mesh (see the type remarks), the meshes and materials counted in <paramref name="tally" />. Every node is in
    ///     the default-off editor set when <paramref name="hidden" />, else the atomics whose stored flags lack
    ///     rpATOMICRENDER. The vertex colors never read the root transform.
    /// </summary>
    /// <param name="label">The root node's name and the prefix of its atomics' node and mesh names.</param>
    /// <param name="rootTransform">The root node's local transform.</param>
    /// <param name="atomics">The placed atomics, in clump order.</param>
    /// <param name="hidden">Whether the game hides the model at load.</param>
    /// <param name="content">The document's lists.</param>
    /// <param name="materials">The document's placed materials by identity.</param>
    /// <param name="rules">The pack's blend table rule.</param>
    /// <param name="tally">The counts the document's diagnostics report.</param>
    /// <param name="skeleton">
    ///     The clump's hierarchy, whose nodes are then added below the root and joined to the skinned atomics; null leaves
    ///     every skinned atomic a plain mesh, as a zone's placements are.
    /// </param>
    /// <returns>What was added.</returns>
    public static OblivionPspPlacementEmission AppendClump(string label, Matrix4x4 rootTransform,
        IReadOnlyList<OblivionPspPlacedAtomic> atomics, bool hidden, OblivionPspModelContent content,
        Dictionary<MaterialKey, int> materials, OblivionPspBlendTableRules rules, Tally tally,
        OblivionPspSkeleton? skeleton = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentNullException.ThrowIfNull(atomics);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(materials);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(tally);
        var drawn = atomics.Where(static atomic => atomic.DrawClass.DrawsMesh).ToArray();
        var node = content.Nodes.Count;
        var firstJoint = node + 1 + drawn.Length;
        content.Nodes.Add(new SceneNode(label, rootTransform,
            Enumerable.Range(node + 1, drawn.Length).Concat(JointsBelow(skeleton, -1, firstJoint))));
        var hiddenNodes = new List<int>();
        if (hidden)
        {
            hiddenNodes.Add(node);
        }

        var landed = new List<(int Atomic, OblivionPspAtomicNode Node)>(drawn.Length);
        foreach (var atomic in drawn)
        {
            var skin = SkinOf(atomic, skeleton);
            var mesh = Mesh(label, atomic, content, materials, rules, tally, skin);
            int? meshIndex = null;
            int? skinIndex = null;
            if (mesh is not null)
            {
                meshIndex = content.Meshes.Count;
                content.Meshes.Add(mesh);
                if (skin is not null)
                {
                    skinIndex = content.Skins.Count;
                    content.Skins.Add(new SceneSkin(AtomicLabel(label, atomic),
                        Enumerable.Range(firstJoint, skin.InverseBinds.Count), skin.InverseBinds));
                }
            }

            var atomicNode = content.Nodes.Count;
            content.Nodes.Add(new SceneNode(AtomicLabel(label, atomic), atomic.BelowRoot, meshIndex: meshIndex,
                skinIndex: skinIndex));
            landed.Add((atomic.Index,
                new OblivionPspAtomicNode(atomicNode, meshIndex, BlendsInPlace(atomic, mesh, content))));
            if (hidden || !atomic.IsRendered)
            {
                hiddenNodes.Add(atomicNode);
            }
        }

        for (var joint = 0; joint < (skeleton?.Nodes.Count ?? 0); joint++)
        {
            var bone = skeleton!.Nodes[joint];
            content.Nodes.Add(new SceneNode(string.Create(CultureInfo.InvariantCulture, $"bone {bone.Id}"), bone.Local,
                JointsBelow(skeleton, joint, firstJoint)));
        }

        return new OblivionPspPlacementEmission(node, hiddenNodes.AsReadOnly(), landed.AsReadOnly());
    }

    /// <summary>
    ///     Adds the zone's sky domes (see the type remarks), each counted in <paramref name="tally" />: a root node at the
    ///     identity carrying the camera-centered sky presentation, its drawn atomics in the sky path's order
    ///     (<see cref="SkyDrawOrder" />) at Lc; the unrendered atomics' nodes join <paramref name="hidden" />.
    /// </summary>
    /// <param name="geometry">The zone's loaded geometry.</param>
    /// <param name="content">The document's lists.</param>
    /// <param name="materials">The document's placed materials by identity.</param>
    /// <param name="rules">The pack's blend table rule.</param>
    /// <param name="tally">The counts the zone's diagnostics report.</param>
    /// <param name="hidden">The document's editor-set members, which this appends to.</param>
    /// <param name="cancellationToken">Observed per dome.</param>
    /// <returns>The domes' root nodes, in entity order.</returns>
    public static IReadOnlyList<int> AppendSkyDomes(OblivionPspWorldGeometry geometry, OblivionPspModelContent content,
        Dictionary<MaterialKey, int> materials, OblivionPspBlendTableRules rules, Tally tally, List<int> hidden,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(materials);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(tally);
        ArgumentNullException.ThrowIfNull(hidden);
        var skyRoots = new List<int>();
        foreach (var dome in geometry.Objects.SkyDomes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            tally.Count(dome);
            if (dome.Clump is null)
            {
                continue;
            }

            var drawn = SkyDrawOrder(dome.Atomics.Where(static atomic => atomic.DrawClass.DrawsMesh));
            var node = content.Nodes.Count;
            content.Nodes.Add(new SceneNode(dome.Label, Matrix4x4.Identity, Enumerable.Range(node + 1, drawn.Count),
                presentation: new SceneNodePresentation(isSky: true)));
            skyRoots.Add(node);
            tally.CountSky(drawn.Count);
            foreach (var atomic in drawn)
            {
                var mesh = Mesh(dome.Label, atomic, content, materials, rules, tally);
                int? meshIndex = null;
                if (mesh is not null)
                {
                    meshIndex = content.Meshes.Count;
                    content.Meshes.Add(mesh);
                }

                var atomicNode = content.Nodes.Count;
                content.Nodes.Add(new SceneNode(AtomicLabel(dome.Label, atomic), atomic.BelowRoot,
                    meshIndex: meshIndex));
                if (!atomic.IsRendered)
                {
                    hidden.Add(atomicNode);
                }
            }
        }

        return skyRoots.AsReadOnly();
    }

    /// <summary>
    ///     The order the sky path draws a dome's atomics (2007-1-31 EBOOT, read 2026-10-26;
    ///     TestOutput/psp-sky-dome-20261026/RE-walk-order.md): the dome is a CLONE (RpClumpClone 0x1D7F0C at 0x17220), and
    ///     the clone's atomic list is in stream order (the stream reader adds each atomic at the head of the read clump's
    ///     list, RpClumpAddAtomic 0x1D8178, and the clone walks that list from the head adding each copy at the head
    ///     again); RpClumpRender 0x1D78E8 walks it from the head, drawing each in-place atomic as it comes and pushing each
    ///     deferred one, and the flush that follows at once (0x159C20 -> 0x158124) draws the pushed ones last in, first out.
    /// </summary>
    /// <param name="atomics">The dome's drawn atomics, in clump (stream) order.</param>
    /// <returns>The atomics in draw order: the in-place ones in stream order, then the deferred ones in reverse.</returns>
    public static IReadOnlyList<OblivionPspPlacedAtomic> SkyDrawOrder(IEnumerable<OblivionPspPlacedAtomic> atomics)
    {
        ArgumentNullException.ThrowIfNull(atomics);
        var walk = atomics.ToArray();
        return walk.Where(static atomic => !atomic.DrawClass.IsDeferred)
            .Concat(walk.Where(static atomic => atomic.DrawClass.IsDeferred).Reverse())
            .ToArray();
    }

    /// <summary>
    ///     The portable alpha mode of a placed atomic's material (see the type remarks): a deferred atomic, and an
    ///     in-place-table atomic through an entry other than 0, by what its table entry draws
    ///     (<see cref="OblivionPspBlendTableRules.Of" />): Opaque for an opaque entry, Additive for an additive one, Blend for
    ///     every other (inherited, alpha, subtractive, fade); every other atomic the world's classes.
    /// </summary>
    /// <param name="rules">The pack's blend table rule.</param>
    /// <param name="draw">The atomic's draw class.</param>
    /// <param name="texel">The bound raster's texel alpha, Opaque when nothing binds.</param>
    /// <param name="materialAlpha">The material color's alpha byte.</param>
    /// <param name="materialAlphaApplies">Whether the GE multiplies it in (unlit, or lit with the geometry's 0x40).</param>
    /// <param name="prelitBelowOpaque">Whether a prelit corner of the material's triangles is below 255.</param>
    /// <returns>The mode.</returns>
    public static SceneAlphaMode AlphaMode(OblivionPspBlendTableRules rules, OblivionPspAtomicDrawClass draw,
        OblivionPspTexelAlpha texel, byte materialAlpha, bool materialAlphaApplies, bool prelitBelowOpaque)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return rules.Of(draw) switch
        {
            OblivionPspTableBlend.Opaque => SceneAlphaMode.Opaque,
            OblivionPspTableBlend.Additive => SceneAlphaMode.Additive,
            null => OblivionPspWorldAlpha.Mode(texel, materialAlpha, materialAlphaApplies, prelitBelowOpaque),
            _ => SceneAlphaMode.Blend
        };
    }

    /// <summary>The document nodes of a hierarchy node's children, or of its topmost nodes for -1.</summary>
    private static IEnumerable<int> JointsBelow(OblivionPspSkeleton? skeleton, int parent, int firstJoint)
    {
        return skeleton is null
            ? []
            : Enumerable.Range(0, skeleton.Nodes.Count).Where(joint => skeleton.Nodes[joint].Parent == parent)
                .Select(joint => firstJoint + joint);
    }

    /// <summary>
    ///     An atomic's skin when the hierarchy can move it: one bone a node, and the atomic at the clump's root (every
    ///     retail skinned atomic is: Measured, PSP-ACTORS/stage2/heads.py), since a joined mesh ignores its own node's place.
    /// </summary>
    private static OblivionPspSkin? SkinOf(OblivionPspPlacedAtomic atomic, OblivionPspSkeleton? skeleton)
    {
        const float tolerance = 0.0001f;
        if (skeleton is null || !atomic.IsSkinned ||
            OblivionPspSkin.TryRead(atomic.Geometry, out _) is not { } skin ||
            skin.InverseBinds.Count != skeleton.Nodes.Count)
        {
            return null;
        }

        var offset = atomic.BelowRoot - Matrix4x4.Identity;
        for (var row = 0; row < 4; row++)
        {
            for (var column = 0; column < 4; column++)
            {
                if (MathF.Abs(offset[row, column]) > tolerance)
                {
                    return null;
                }
            }
        }

        return skin;
    }

    /// <summary>A node label for an atomic: its placement's (or part's) label and its index.</summary>
    private static string AtomicLabel(string label, OblivionPspPlacedAtomic atomic)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{label} atomic {atomic.Index}");
    }

    /// <summary>
    ///     Whether an atomic the game draws in place, with depth writes on, has a material lowered to Blend or Additive,
    ///     neither of which writes depth in Shared (the approximated native row <c>depth/in-place-blend</c>).
    /// </summary>
    private static bool BlendsInPlace(OblivionPspPlacedAtomic atomic, SceneMesh? mesh, OblivionPspModelContent content)
    {
        return mesh is not null && !atomic.DrawClass.IsDeferred && mesh.Primitives.Any(primitive =>
            primitive.MaterialIndex is { } material &&
            content.Materials[material].AlphaMode is SceneAlphaMode.Blend or SceneAlphaMode.Additive);
    }

    /// <summary>One atomic's mesh: a primitive per material slot with a triangle, or null without one.</summary>
    private static SceneMesh? Mesh(string label, OblivionPspPlacedAtomic atomic,
        OblivionPspModelContent content, Dictionary<MaterialKey, int> materials, OblivionPspBlendTableRules rules,
        Tally tally, OblivionPspSkin? skin = null)
    {
        var geometry = atomic.Geometry.Geometry;
        var bySlot = new List<RwTriangle>?[atomic.Materials.Count];
        foreach (var triangle in geometry.Triangles)
        {
            if (triangle.V0 == triangle.V1 || triangle.V1 == triangle.V2 || triangle.V0 == triangle.V2)
            {
                continue;
            }

            (bySlot[triangle.MaterialIndex] ??= []).Add(triangle);
        }

        tally.CountAtomic(atomic);
        var shading = new AtomicShading(atomic);
        var primitives = new List<ScenePrimitive>();
        for (var slot = 0; slot < bySlot.Length; slot++)
        {
            if (bySlot[slot] is not { } triangles)
            {
                continue;
            }

            var material = atomic.Materials[slot];
            var texture = shading.Textured ? material.Texture?.Texture : null;
            var mode = MaterialMode(atomic, material, triangles, shading, texture, rules);
            var motion = material.UvMotion;
            var primaryPlayback = content.PlayMatFx && texture is not null && motion is not null
                ? OblivionPspUvPlayback.TryCreate(motion.Animation, motion.PrimaryTrack, mode) : null;
            var doubleSided = atomic.DrawClass.Cull == OblivionPspAtomicCull.None;
            var name = MaterialName(material);
            var materialIndex = MaterialIndex(name, texture, mode, doubleSided, primaryPlayback, content, materials, tally);
            var primary = motion is not null
                ? OblivionPspMatFxUvTransform.FromParameters(motion.Animation.Sample(motion.PrimaryTrack, 0))
                : OblivionPspMatFxUvTransform.Rest;
            primitives.Add(Primitive(name, material, triangles, shading, materialIndex, primary, skin));

            var secondaryDrawn = false;
            if (content.PlayMatFx && shading.Textured && material.SecondaryTexture?.Texture is { } second && motion is
                { SecondaryTrack: { } track })
            {
                // The original temporarily disables depth writes and binds the second texture and UV matrix.
                // Shared's additive pass supplies the same factors in its linear blend domain.
                var playback = OblivionPspUvPlayback.TryCreate(motion.Animation, track, SceneAlphaMode.Additive);
                var transform = OblivionPspMatFxUvTransform.FromParameters(motion.Animation.Sample(track, 0));
                var passName = second.Name + " (MatFX second pass)";
                var passMaterial = MaterialIndex(passName, second, SceneAlphaMode.Additive, doubleSided, playback,
                    content, materials, tally);
                primitives.Add(Primitive(passName, material, triangles, shading, passMaterial, transform, skin));
                secondaryDrawn = true;
            }

            tally.CountMaterial(atomic, material, primaryPlayback is not null, secondaryDrawn);
        }

        return primitives.Count == 0
            ? null
            : new SceneMesh(AtomicLabel(label, atomic), primitives);
    }

    private static SceneAlphaMode MaterialMode(OblivionPspPlacedAtomic atomic, OblivionPspPlacedMaterial material,
        List<RwTriangle> triangles, AtomicShading shading, OblivionPspDecodedTexture? texture,
        OblivionPspBlendTableRules rules)
    {
        var prelitBelow = shading.Prelit is { } prelit && triangles.Any(triangle =>
            prelit[triangle.V0 * 4 + 3] < byte.MaxValue || prelit[triangle.V1 * 4 + 3] < byte.MaxValue ||
            prelit[triangle.V2 * 4 + 3] < byte.MaxValue);
        var applies = !atomic.Lighting.IsLit || shading.Modulate;
        return AlphaMode(rules, atomic.DrawClass, texture?.Alpha ?? OblivionPspTexelAlpha.Opaque,
            material.Color.Alpha, applies, prelitBelow);
    }

    /// <summary>Whether a native mesh can use the geometry's stored first coordinate set.</summary>
    internal static bool HasTextureCoordinates(RwGeometry geometry) =>
        (geometry.Flags & TexturedFlags) != 0 && geometry.UvSets.Length > 0;

    private static int MaterialIndex(string name, OblivionPspDecodedTexture? texture, SceneAlphaMode mode,
        bool doubleSided, OblivionPspUvPlayback? playback, OblivionPspModelContent content,
        Dictionary<MaterialKey, int> materials, Tally tally)
    {
        int? image = null;
        int? sampler = null;
        if (texture is not null)
        {
            image = content.Image(texture);
            sampler = content.Sampler(OblivionPspWorldSampler.Sampler(texture.FilterAddressing,
                texture.SampledLevels.Count, out var defined));
            if (!defined)
            {
                tally.SamplerUndefined.Add(texture.Name);
            }
        }

        var key = new MaterialKey(name, image, sampler, mode, doubleSided, playback?.Animation, playback?.TrackIndex);
        if (materials.TryGetValue(key, out var index))
        {
            return index;
        }

        var binding = image is { } imageIndex && sampler is { } samplerIndex
            ? new SceneTextureBinding(imageIndex, samplerIndex)
            : (SceneTextureBinding?)null;
        index = content.Materials.Count;
        if (playback is not null && binding is { } animatedBinding)
        {
            content.Materials.Add(OblivionPspUvPlayback.CreateMaterial(name, animatedBinding, mode,
                OblivionPspWorldModelBuilder.AlphaCutoff, doubleSided));
            content.Animations.Add(playback.CreateClip(index));
        }
        else
        {
            content.Materials.Add(new SceneMaterial(name, Vector4.One, binding, mode,
                OblivionPspWorldModelBuilder.AlphaCutoff, doubleSided, unlit: true));
        }
        materials.Add(key, index);
        return index;
    }

    private static ScenePrimitive Primitive(string name, OblivionPspPlacedMaterial material, List<RwTriangle> triangles,
        AtomicShading shading, int materialIndex, OblivionPspMatFxUvTransform uvTransform, OblivionPspSkin? skin)
    {
        const int stride = OblivionPspSkin.WeightsPerVertex;
        var bones = new List<int>();
        var weights = new List<float>();
        var vertices = new List<SceneVertex>();
        var indices = new List<int>(triangles.Count * 3);
        var remap = new Dictionary<int, int>();
        foreach (var triangle in triangles)
        {
            foreach (var corner in (ReadOnlySpan<int>)[triangle.V0, triangle.V1, triangle.V2])
            {
                if (!remap.TryGetValue(corner, out var vertex))
                {
                    vertex = vertices.Count;
                    vertices.Add(shading.Vertex(material, corner, uvTransform));
                    remap.Add(corner, vertex);
                    for (var slot = corner * stride; skin is not null && slot < (corner + 1) * stride; slot++)
                    {
                        bones.Add(skin.Bones[slot]);
                        weights.Add(skin.Weights[slot]);
                    }
                }

                indices.Add(vertex);
            }
        }

        return new ScenePrimitive(name, vertices, indices, materialIndex,
            skinInfluences: skin is null ? null : new SceneSkinInfluences(stride, bones, weights),
            normalMode: SceneNormalMode.Flat);
    }

    /// <summary>A placed material's name: its texture's, else its slot.</summary>
    private static string MaterialName(OblivionPspPlacedMaterial material)
    {
        return material.Material.Texture?.Name ??
               string.Create(CultureInfo.InvariantCulture, $"material {material.Slot}");
    }

    /// <summary>A material's identity in the document: placed materials that draw alike share one.</summary>
    internal readonly record struct MaterialKey(
        string Name,
        int? Image,
        int? Sampler,
        SceneAlphaMode Mode,
        bool DoubleSided,
        OblivionPspUvAnimation? UvAnimation,
        int? UvTrack);

    /// <summary>What one atomic's vertices are shaded with.</summary>
    private sealed class AtomicShading
    {
        private readonly OblivionPspPlacedAtomic _atomic;
        private readonly RwGeometry _geometry;

        public AtomicShading(OblivionPspPlacedAtomic atomic)
        {
            _atomic = atomic;
            _geometry = atomic.Geometry.Geometry;
            var flags = _geometry.Flags;
            Textured = HasTextureCoordinates(_geometry);
            Modulate = (flags & ModulateFlag) != 0;
            Prelit = (flags & RwGeometry.PrelitFlag) != 0 ? _geometry.Colours : null;
            Normals = atomic.Lighting.IsLit && (flags & RwGeometry.NormalsFlag) != 0 ? _geometry.Normals : null;
        }

        /// <summary>Whether the geometry binds a texture: flags 0x84 and a coordinate set.</summary>
        public bool Textured { get; }

        /// <summary>Whether the geometry modulates by the material color (0x40).</summary>
        public bool Modulate { get; }

        /// <summary>The prelit RGBA, or null.</summary>
        public byte[]? Prelit { get; }

        /// <summary>The normals the lighting reads (lit atomics only), or null.</summary>
        private Vector3[]? Normals { get; }

        /// <summary>One vertex for a material: stored position, flat normal, baked linear color, transformed UV.</summary>
        public SceneVertex Vertex(OblivionPspPlacedMaterial material, int corner, OblivionPspMatFxUvTransform uvTransform)
        {
            var lighting = _atomic.Lighting;
            var position = _geometry.Positions[corner];
            Vector3? normal = Normals is { } normals
                ? OblivionPspWorldShading.Unit(Vector3.TransformNormal(normals[corner], _atomic.World))
                : null;
            var prelit = Prelit is { } colors ? OblivionPspWorldShading.Prelit(colors, corner) : (Vector4?)null;
            var color = OblivionPspWorldShading.Shade(_geometry.Flags, prelit, normal,
                Vector3.Transform(position, _atomic.World), material.Color, lighting.Ambient, lighting.IsLit,
                lighting.HardwareLights);
            var uv = Textured ? uvTransform.Apply(_geometry.UvSets[0][corner]) : Vector2.Zero;
            return new SceneVertex(position, Vector3.Zero, OblivionPspWorldShading.Linear(color), uv);
        }
    }

    /// <summary>
    ///     The counts the diagnostics report, the additive and subtractive ones by the pack's blend table rule. One tally
    ///     serves every document of a zone's split (<see cref="OblivionPspZoneModelParts" />), so its diagnostics are the
    ///     whole-zone document's.
    /// </summary>
    /// <param name="rules">The pack's blend table rule.</param>
    internal sealed class Tally(OblivionPspBlendTableRules rules)
    {
        private readonly List<string> _refused = [];
        private readonly List<string> _texture = [];
        private readonly List<string> _unbound = [];
        private readonly List<string> _uncertain = [];
        private int _additive;
        private int _dual;
        private int _emitters;
        private int _fog;
        private int _hidden;
        private int _nonfinite;
        private int _skinned;
        private int _skyAtomics;
        private int _skyDomes;
        private int _subtractive;
        private int _unrendered;
        private int _uvAnimated;
        private int _uvSampled;

        public HashSet<string> SamplerUndefined { get; } = new(StringComparer.Ordinal);

        public void CountSky(int atomics)
        {
            _skyDomes++;
            _skyAtomics += atomics;
        }

        public void Count(OblivionPspPlacement placement)
        {
            CountModel(placement.Label, placement.Problem, placement.IsHidden,
                OblivionPspPlacementRules.FogEffectClasses.Contains(placement.Entity.ClassName), placement.Atomics);
        }

        /// <summary>
        ///     Counts one model as a placement is counted: its problem (a model-unread line labeled
        ///     <paramref name="label" />), whether it is hidden at load or a fog volume, its emitter and unrendered atomics,
        ///     and the texture problems and warnings of its drawn atomics' materials.
        /// </summary>
        /// <param name="label">The model's label.</param>
        /// <param name="problem">Why the model, or one of its atomics, is not drawn; null for none.</param>
        /// <param name="hidden">Whether the game hides it at load.</param>
        /// <param name="fogVolume">Whether it is a fog-volume placement.</param>
        /// <param name="atomics">Its placed atomics.</param>
        public void CountModel(string label, string? problem, bool hidden, bool fogVolume,
            IReadOnlyList<OblivionPspPlacedAtomic> atomics)
        {
            ArgumentNullException.ThrowIfNull(label);
            ArgumentNullException.ThrowIfNull(atomics);
            if (problem is not null)
            {
                _refused.Add(label + ": " + problem);
            }

            _hidden += hidden ? 1 : 0;
            _fog += fogVolume ? 1 : 0;
            _emitters += atomics.Count(static atomic => !atomic.DrawClass.DrawsMesh);
            _unrendered += atomics.Count(static atomic => atomic.DrawClass.DrawsMesh && !atomic.IsRendered);
            foreach (var texture in atomics.Where(static atomic => atomic.DrawClass.DrawsMesh)
                         .SelectMany(static atomic => atomic.Materials)
                         .Select(static material => material.Texture).OfType<OblivionPspMaterialTexture>())
            {
                if (texture.Warning is { } warning)
                {
                    _uncertain.Add(warning);
                }

                if (texture.Problem is not { } textureProblem)
                {
                    continue;
                }

                if (texture.Outcome == OblivionPspTextureOutcome.Unbound)
                {
                    _unbound.Add(textureProblem);
                }
                else
                {
                    _texture.Add(textureProblem);
                }
            }
        }

        public void CountAtomic(OblivionPspPlacedAtomic atomic)
        {
            _additive += rules.IsAdditive(atomic.DrawClass) ? 1 : 0;
            _subtractive += rules.IsSubtractive(atomic.DrawClass) ? 1 : 0;
            _skinned += atomic.IsSkinned ? 1 : 0;
            if (atomic.Lighting.IsLit && atomic.Geometry.Geometry.Normals is { } normals &&
                normals.Any(static normal =>
                    !(float.IsFinite(normal.X) && float.IsFinite(normal.Y) && float.IsFinite(normal.Z))))
            {
                _nonfinite++;
            }
        }

        public void CountMaterial(OblivionPspPlacedAtomic atomic, OblivionPspPlacedMaterial material,
            bool primaryAnimated, bool secondaryDrawn)
        {
            if (!atomic.IsMatFx || material.Plugins.MatFx is not { } matFx)
            {
                return;
            }

            _uvAnimated += material.Plugins.HasUvAnimation && material.UvMotion is null ? 1 : 0;
            _uvSampled += !primaryAnimated && material.UvMotion is not null ? 1 : 0;
            _dual += !secondaryDrawn && matFx.Dual is not null ? 1 : 0;
        }

        public List<SceneDiagnostic> Diagnostics()
        {
            var culture = CultureInfo.InvariantCulture;
            var diagnostics = new List<SceneDiagnostic>();
            if (_refused.Count > 0)
            {
                diagnostics.Add(Warning(ModelUnreadCode,
                    string.Create(culture, $"{_refused.Count} placed model(s) are not drawn: ") + Join(_refused)));
            }

            diagnostics.AddRange(_texture.Distinct(StringComparer.Ordinal)
                .Select(static problem => Warning(TextureUnresolvedCode, problem)));
            diagnostics.AddRange(_uncertain.Distinct(StringComparer.Ordinal)
                .Select(static warning => Warning(TextureBindingUncertainCode, warning)));
            diagnostics.AddRange(_unbound.Distinct(StringComparer.Ordinal)
                .Select(static text => Information(TextureUnboundCode, text)));
            if (_additive > 0)
            {
                diagnostics.Add(Information(AdditiveCode, string.Create(culture,
                    $"{_additive} placed atomic(s) blend additively (0xA06 b = 2, 3 or 5: SRCALPHA / ONE, table ") +
                    "0x2E38B0 entries 2 and 3, 0x158724 and 0x158780), deferred after the world with depth writes off: " +
                    "drawn with Shared's additive blend. Stated: the GE adds the stored 8-bit values where the viewer " +
                    "adds linear values into an sRGB target, so a glow over a lit wall can differ by about 10 to 15 " +
                    "levels of 255; and a subtractive particle flushed before them (fx mode 2, 0x166ED8) would leave the " +
                    "game's blend equation subtractive. Particles are not drawn, so BMT draws the ADD the game draws " +
                    "whenever none precedes them."));
            }

            if (_subtractive > 0)
            {
                diagnostics.Add(Warning(SubtractiveCode, string.Create(culture,
                    $"{_subtractive} placed atomic(s) through table entry 3 of the June 2006 build subtract ") +
                    "(REVERSE_SUBTRACT, 0x138434: the frame less the source times its alpha); Shared has no " +
                    "subtractive blend: drawn as alpha blend, a stated approximation."));
            }

            if (_uvSampled > 0 || _uvAnimated > 0)
            {
                diagnostics.Add(Warning(UvAnimationCode, string.Create(culture,
                    $"MatFX UVs: {_uvSampled} primary channel(s) sampled at the first authored key, " +
                    $"{_uvAnimated} unresolved binding(s) drawn at identity. The game advances the UV matrix before drawing.")));
            }

            if (_dual > 0)
            {
                diagnostics.Add(Warning(DualPassCode, string.Create(culture,
                    $"{_dual} MatFX dual pass(es) (effect 6, 0x1C1E60: a second texture and the matrix at ") +
                    "data+0x30) are not drawn; their first pass is."));
            }

            if (_skinned > 0)
            {
                diagnostics.Add(Warning(SkinCode, string.Create(culture,
                    $"{_skinned} skinned atomic(s) are drawn in their stored (bind) pose; the game poses them ") +
                    "through the HAnim hierarchy (0x1CCA08, not traced)."));
            }

            if (_fog > 0)
            {
                diagnostics.Add(Warning(FogVolumeCode, string.Create(culture,
                    $"{_fog} CFogEffect / CFogEffectGround placement(s): their clone is drawn; the fog-volume ") +
                    "layer atomics and the draw override 0x6D040 (activation 0x6C8A0) are not decoded."));
            }

            if (_nonfinite > 0)
            {
                diagnostics.Add(Warning(NormalsCode, string.Create(culture,
                    $"{_nonfinite} lit atomic(s) carry nonfinite normals; those vertices take no diffuse term.")));
            }

            if (SamplerUndefined.Count > 0)
            {
                diagnostics.Add(Warning(SamplerUndefinedCode,
                    "placed textures sampled by a raster word whose filter byte has no GE filter (drawn with the " +
                    "viewer's filtering): " + Join(SamplerUndefined.Order(StringComparer.Ordinal).ToList())));
            }

            if (_hidden > 0)
            {
                diagnostics.Add(Information(HiddenCode, string.Create(culture,
                    $"{_hidden} placement(s) are hidden at load (system command 4 non-zero, or a CSceneObject ") +
                    "command 0 of 0): drawn only in the default-off scene.editor layer set."));
            }

            if (_emitters > 0)
            {
                diagnostics.Add(Information(EmittersCode, string.Create(culture,
                    $"{_emitters} particle-emitter atomic(s) (0xA07 index of 0 or more) draw no mesh (0x165978); ") +
                    "their particles are not drawn."));
            }

            if (_unrendered > 0)
            {
                diagnostics.Add(Information(UnrenderedCode, string.Create(culture,
                    $"{_unrendered} atomic(s) store flags without rpATOMICRENDER (0x04), which the world render ") +
                    "(0x1E43DC) never draws: drawn only in the default-off scene.editor layer set."));
            }

            if (_skyDomes > 0)
            {
                diagnostics.Add(Information(SkyCode, string.Create(culture,
                    $"{_skyDomes} sky dome(s) with {_skyAtomics} drawn atomic(s), as the sky path 0x62474 draws them: ") +
                    "the clone's root frame replaced by the camera's translation (identity rotation; the entity's " +
                    "matrix discarded), drawn first with depth writes off, in-place atomics in stream order (the " +
                    "clone's walk) and the deferred ones flushed at once, last in first out; unlit; the sky path's " +
                    "fog is not drawn. Their additive, UV-animation and dual-pass atomics are in the counts above."));
            }

            return diagnostics;
        }

        private static SceneDiagnostic Warning(string code, string text)
        {
            return new SceneDiagnostic(code, DocumentText.Raw(text));
        }

        private static SceneDiagnostic Information(string code, string text)
        {
            return new SceneDiagnostic(code, DocumentText.Raw(text), SceneDiagnosticSeverity.Information);
        }

        private static string Join(List<string> items)
        {
            var listed = string.Join("; ", items.Take(Listed));
            return items.Count > Listed
                ? listed + string.Create(CultureInfo.InvariantCulture, $"; and {items.Count - Listed} more")
                : listed;
        }
    }
}
