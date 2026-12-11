using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Modeling.Scene;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     Builds the <c>ModelDocument</c> a zone's scene draws: the render world's triangles in stored coordinates, one
///     primitive per material, with the textures, samplers, vertex colors and alpha the PSP GE draws them with; then the
///     zone's placed objects (<see cref="OblivionPspPlacedObjectModel" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Geometry.</b> Every atomic sector's triangle list (a, b, c, material), the BINMESH strips having been checked
///         against it when the world was read; the 39 retail list triangles with a repeated corner are left out (they cover
///         nothing). Positions, winding (counter-clockwise front) and texture coordinates (set 0; v = 0 the raster's top row)
///         as stored: no mirror, no axis swap (<see cref="OblivionPspWorldFrame" />). Node 0 (<see cref="WorldNode" />) at
///         the identity holds the world's one mesh, one primitive per material that has a triangle, vertices split per
///         sector and material as the world stores them; the world's materials come first, index-aligned with its list.
///     </para>
///     <para>
///         <b>Placed objects</b> follow, in the whole-zone document (<see cref="Build" />, the model key
///         <see cref="OblivionPspWorldIds.Zone" />), as further scene roots, one node per placement with its atomics as
///         children, their meshes, materials and images after the world's (images shared by raster name); the viewer's
///         scene draws them as separate instances instead (<see cref="OblivionPspZoneModelParts" />), its world part
///         (<see cref="BuildWorldPart" />) holding the render world and the sky domes. The placements the game hides
///         at load, and any atomic whose stored flags lack rpATOMICRENDER, are in the default-off <c>scene.editor</c> layer
///         set (<see cref="LayerSets" />), which the Oblivion PSP adapter opens turned off. The zone's sky domes follow as
///         the last roots, each a camera-centered sky subtree drawn first (<see cref="OblivionPspPlacedObjectModel" />).
///     </para>
///     <para>
///         <b>Color</b> (read from the EBOOT; materials verifier REPORT.md section 3): every material is unlit with base
///         color (1, 1, 1, 1), and each vertex carries the color the GE lighting outputs for its sector and material
///         (<see cref="OblivionPspWorldShading" />): unlit sectors the material color times the prelit color, lit sectors
///         (the zone's own lights, <see cref="OblivionPspWorldLights" />) the prelit color plus the ambient and light terms,
///         sRGB-decoded. The texture modulates it (TFUNC modulate RGBA, no doubling), which an unlit material does.
///     </para>
///     <para>
///         <b>Textures and samplers</b> (<see cref="OblivionPspWorldTextures" />, <see cref="OblivionPspWorldSampler" />):
///         by name, ASCII case-insensitively as the game compares (0x218DE0), through the zone's texture chain
///         (<see cref="OblivionPspTextureChain" />: the zone's own dictionaries, then a recognized pack's persistent streams
///         newest first, then the loose NAME.txd as G on a fresh entry; read for every build), sampled by the BOUND
///         RASTER's word,
///         never the material's; a mip min filter carries the GE's levels as authored mips. A name no dictionary live when
///         the zone loads holds leaves its material untextured as the game draws it, with one information
///         <see cref="TextureUnboundCode" /> diagnostic per name; one the chain cannot settle (an unrecognized pack, part of
///         the chain unread) or a raster that does not decode leaves it untextured with one
///         <see cref="TextureUnresolvedCode" /> warning per problem; a binding past an unread part of the chain is drawn with
///         a <see cref="TextureBindingUncertainCode" /> warning, and a recognized pack whose persistent streams do not all
///         read carries one <see cref="PersistentStreamsUnreadCode" /> warning (an unrecognized pack gets neither). A world
///         without texture coordinates (flags 0x84) binds none.
///     </para>
///     <para>
///         <b>Alpha and draw state</b> (<see cref="OblivionPspWorldAlpha" />): Blend, Mask (cutoff
///         <see cref="AlphaCutoff" />) or Opaque per material; single-sided (back faces culled, counter-clockwise fronts:
///         Assumed design intent). The GE's own state (blend and alpha test both on, depth, cull, draw order) and what the
///         document carries only approximately are the native rows of <see cref="OblivionPspWorldNativeState" />.
///     </para>
/// </remarks>
internal static class OblivionPspWorldModelBuilder
{
    /// <summary>The document's source format.</summary>
    public const string FormatId = "bmt.oblivionpsp.world";

    /// <summary>The code of a texture the material names but the zone cannot draw, and the game may (warning).</summary>
    public const string TextureUnresolvedCode = "bmt.oblivionpsp.world.texture-unresolved";

    /// <summary>
    ///     The code of a texture no dictionary live when the zone loads holds (a recognized pack): untextured, as the game
    ///     draws it (information, one per name).
    /// </summary>
    public const string TextureUnboundCode = "bmt.oblivionpsp.world.texture-unbound";

    /// <summary>
    ///     The code of a binding found past a part of the chain that does not read: the game may bind another raster.
    /// </summary>
    public const string TextureBindingUncertainCode = "bmt.oblivionpsp.world.texture-binding-uncertain";

    /// <summary>The code of a recognized pack whose persistent streams do not all read (once per document).</summary>
    public const string PersistentStreamsUnreadCode = "bmt.oblivionpsp.world.persistent-streams-unread";

    /// <summary>The code of a bound raster whose filter byte has no GE filter, drawn with the viewer's filtering.</summary>
    public const string SamplerUndefinedCode = "bmt.oblivionpsp.world.sampler-undefined";

    /// <summary>The code of a light entity that does not read, left out of the lighting.</summary>
    public const string LightUnreadCode = "bmt.oblivionpsp.world.light-unread";

    /// <summary>
    ///     The cutoff of a Mask material: its texels are 0 or 255, so any cutoff in (0, 1] keeps the same texels; only the
    ///     filtered fringe the game blends differs (an approximation the render-state row records).
    /// </summary>
    public const float AlphaCutoff = 0.5f;

    /// <summary>The name of the world's node.</summary>
    public const string NodeName = "world";

    /// <summary>The world's node: the document's first node and first scene root.</summary>
    public const int WorldNode = 0;

    /// <summary>The default-off layer set holding the placements the game hides at load (and any unrendered atomic).</summary>
    public const string EditorLayerSet = SceneLayerKinds.LayerIdPrefix + SceneLayerKinds.Editor;

    /// <summary>The first-frame export document (the whole-zone model key <see cref="OblivionPspWorldIds.Zone" />).</summary>
    /// <param name="geometry">The zone's loaded geometry.</param>
    /// <param name="sourceIdentity">The document's source identity (the pack path and entry).</param>
    /// <param name="cancellationToken">Observed per sector and per texture.</param>
    /// <returns>The document.</returns>
    public static ModelDocument Build(OblivionPspWorldGeometry geometry, string sourceIdentity,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceIdentity);
        var content = new OblivionPspModelContent();
        var (rules, problems) = AppendWorld(geometry, content, cancellationToken);
        var objects = OblivionPspPlacedObjectModel.Append(geometry, content, cancellationToken);
        var nativeStates = OblivionPspWorldNativeState.Rows(geometry, rules);
        nativeStates.AddRange(OblivionPspPlacedObjectNativeState.Rows(geometry, objects));
        return new ModelDocument(FormatId, geometry.Zone.EntryName,
            [new SceneDefinition(geometry.Zone.EntryName, objects.Roots.Prepend(WorldNode).Concat(objects.SkyRoots))],
            content.Nodes, content.Meshes, content.Materials, content.Images, content.Samplers,
            animations: content.Animations, sourceIdentity: sourceIdentity,
            diagnostics: Diagnostics(geometry, problems, objects.Diagnostics), units: OblivionPspWorldFrame.DocumentUnits,
            sourceBasis: OblivionPspWorldFrame.DocumentBasis, nativeStates: nativeStates,
            layerSets: LayerSets(objects.HiddenNodes));
    }

    /// <summary>
    ///     The world part of a zone's split scene (the model key <see cref="OblivionPspWorldIds.World" />;
    ///     <see cref="OblivionPspZoneModelParts" />): node 0 the render world, then the sky domes exactly as the whole-zone
    ///     document carries them; the diagnostics the whole-zone document carries, in its order (the placed objects' from
    ///     <paramref name="tally" />, which has counted every placement, in entity order, before this call); the world's
    ///     native rows and the placed objects' node-free summary row
    ///     (<see cref="OblivionPspPlacedObjectNativeState.SummaryRow" />), the placement and atomic pages staying in the
    ///     whole-zone document.
    /// </summary>
    /// <param name="geometry">The zone's loaded geometry.</param>
    /// <param name="sourceIdentity">The document's source identity (the pack path and entry).</param>
    /// <param name="images">The zone's image table.</param>
    /// <param name="rules">The pack's blend table rule.</param>
    /// <param name="tally">The zone's placed-object counts, every placement already counted.</param>
    /// <param name="inPlaceBlendAtomics">The placed atomics drawn in place through a Blend or Additive material.</param>
    /// <param name="cancellationToken">Observed per sector, texture and dome.</param>
    /// <returns>The document.</returns>
    public static ModelDocument BuildWorldPart(OblivionPspWorldGeometry geometry, string sourceIdentity,
        OblivionPspZoneImages images, OblivionPspBlendTableRules rules, OblivionPspPlacedObjectModel.Tally tally,
        int inPlaceBlendAtomics, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceIdentity);
        ArgumentNullException.ThrowIfNull(images);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(tally);
        var content = new OblivionPspModelContent(images, playMatFx: true);
        var (worldRules, problems) = AppendWorld(geometry, content, cancellationToken);
        var hidden = new List<int>();
        var skyRoots = OblivionPspPlacedObjectModel.AppendSkyDomes(geometry, content,
            new Dictionary<OblivionPspPlacedObjectModel.MaterialKey, int>(), rules, tally, hidden, cancellationToken);
        var nativeStates = OblivionPspWorldNativeState.Rows(geometry, worldRules);
        if (OblivionPspPlacedObjectNativeState.SummaryRow(geometry, inPlaceBlendAtomics) is { } summary)
        {
            nativeStates.Add(summary);
        }

        return new ModelDocument(FormatId, geometry.Zone.EntryName,
            [new SceneDefinition(geometry.Zone.EntryName, skyRoots.Prepend(WorldNode))],
            content.Nodes, content.Meshes, content.Materials, content.Images, content.Samplers,
            animations: content.Animations, sourceIdentity: sourceIdentity,
            diagnostics: Diagnostics(geometry, problems, tally.Diagnostics()),
            units: OblivionPspWorldFrame.DocumentUnits, sourceBasis: OblivionPspWorldFrame.DocumentBasis,
            nativeStates: nativeStates, layerSets: LayerSets(hidden.AsReadOnly()));
    }

    /// <summary>
    ///     One <see cref="PersistentStreamsUnreadCode" /> warning when a recognized pack's persistent streams do not all read;
    ///     none otherwise, an unrecognized pack included.
    /// </summary>
    /// <param name="chain">The zone's texture chain.</param>
    /// <returns>The diagnostics.</returns>
    public static IReadOnlyList<SceneDiagnostic> PersistentStreamDiagnostics(OblivionPspTextureChain chain)
    {
        ArgumentNullException.ThrowIfNull(chain);
        if (chain.Persistent.List is not { } list || chain.Persistent.Problems.Count == 0)
        {
            return [];
        }

        return
        [
            new SceneDiagnostic(PersistentStreamsUnreadCode, DocumentText.Raw(
                "the persistent streams of " + list.Build + " do not all read (" +
                string.Join("; ", chain.Persistent.Problems) + "): a name they may hold is reported unresolved, not " +
                "untextured as in the game, and a binding past them carries a warning"))
        ];
    }

    /// <summary>
    ///     The document's layer sets: the six conventional sets (<see cref="SceneLayerKinds" />), the placements the game
    ///     hides at load in the default-off <c>scene.editor</c> set (<see cref="EditorLayerSet" />), the placements that
    ///     enclose the zone (a placement part's: <see cref="OblivionPspZoneModelParts.IsCeiling" />) in the default-on
    ///     <c>scene.ceilings</c> set, every other set empty.
    /// </summary>
    /// <param name="hiddenNodes">The hidden placements' nodes and the unrendered atomics' nodes.</param>
    /// <param name="ceilingNodes">The enclosing placements' nodes, or null for none (the whole-zone document's).</param>
    /// <returns>The layer sets.</returns>
    public static IReadOnlyList<SceneLayerSet> LayerSets(IReadOnlyList<int> hiddenNodes,
        IReadOnlyList<int>? ceilingNodes = null)
    {
        ArgumentNullException.ThrowIfNull(hiddenNodes);
        return SceneLayerKinds.CreateLayerSets(kind => kind switch
        {
            SceneLayerKinds.Editor => hiddenNodes,
            SceneLayerKinds.Ceilings => ceilingNodes ?? [],
            _ => []
        });
    }

    /// <summary>
    ///     Adds the render world's materials (first, index-aligned with the world's list), its one mesh and node 0
    ///     (<see cref="WorldNode" />, at the identity) to an empty document's lists.
    /// </summary>
    /// <param name="geometry">The zone's loaded geometry.</param>
    /// <param name="content">The document's lists, empty.</param>
    /// <param name="cancellationToken">Observed per texture and per sector.</param>
    /// <returns>The world's material rules and the sampler problems its materials raised.</returns>
    private static (IReadOnlyList<OblivionPspWorldMaterialRule> Rules, List<SceneDiagnostic> Problems) AppendWorld(
        OblivionPspWorldGeometry geometry, OblivionPspModelContent content, CancellationToken cancellationToken)
    {
        var rules = OblivionPspWorldMaterialRules.Resolve(geometry, cancellationToken);
        var problems = new List<SceneDiagnostic>();
        foreach (var rule in rules)
        {
            cancellationToken.ThrowIfCancellationRequested();
            SceneTextureBinding? binding = null;
            if (rule is { Texture: { } texture, Sampler: { } sampler })
            {
                binding = new SceneTextureBinding(content.Image(texture), content.Sampler(sampler));
                if (!rule.SamplerDefined)
                {
                    problems.Add(new SceneDiagnostic(SamplerUndefinedCode, DocumentText.Raw(
                        "texture '" + texture.Name + "' is sampled by the raster word " +
                        OblivionPspWorldSampler.Describe(texture.FilterAddressing) +
                        ", whose filter byte has no GE filter; drawn with the viewer's filtering")));
                }
            }

            var name = rule.Material.Texture?.Name ??
                       string.Create(CultureInfo.InvariantCulture, $"material {rule.Index}");
            content.Materials.Add(new SceneMaterial(name, Vector4.One, binding, rule.AlphaMode, AlphaCutoff,
                doubleSided: false, unlit: true));
        }

        var primitives = Primitives(geometry, cancellationToken);
        int? worldMesh = null;
        if (primitives.Count > 0)
        {
            worldMesh = content.Meshes.Count;
            content.Meshes.Add(new SceneMesh(geometry.Zone.EntryName, primitives));
        }

        content.Nodes.Add(new SceneNode(NodeName, Matrix4x4.Identity, meshIndex: worldMesh));
        return (rules, problems);
    }

    /// <summary>The document's diagnostics: the world's, then the placed objects', at most the document's bound.</summary>
    private static IEnumerable<SceneDiagnostic> Diagnostics(OblivionPspWorldGeometry geometry,
        List<SceneDiagnostic> problems, IReadOnlyList<SceneDiagnostic> objectDiagnostics)
    {
        return geometry.GetTextureProblems()
            .Select(static problem => new SceneDiagnostic(TextureUnresolvedCode, DocumentText.Raw(problem)))
            .Concat(geometry.GetUnboundTextures().Select(static text =>
                new SceneDiagnostic(TextureUnboundCode, DocumentText.Raw(text), SceneDiagnosticSeverity.Information)))
            .Concat(geometry.GetBindingWarnings().Select(static warning =>
                new SceneDiagnostic(TextureBindingUncertainCode, DocumentText.Raw(warning))))
            .Concat(PersistentStreamDiagnostics(geometry.Chain))
            .Concat(problems)
            .Concat(geometry.Lights.Problems.Select(static problem =>
                new SceneDiagnostic(LightUnreadCode, DocumentText.Raw(problem))))
            .Concat(objectDiagnostics)
            .Take(ModelDocument.MaximumDiagnostics);
    }

    /// <summary>One primitive per material with a triangle, vertices split per sector (see the type remarks).</summary>
    private static List<ScenePrimitive> Primitives(OblivionPspWorldGeometry geometry,
        CancellationToken cancellationToken)
    {
        var world = geometry.World;
        var builders = new PrimitiveBuilder?[world.Materials.Count];
        var remap = new int[ushort.MaxValue + 1];
        var stamp = new int[ushort.MaxValue + 1];
        var generation = 0;
        var byMaterial = new List<RwWorldTriangle>();
        for (var sectorIndex = 0; sectorIndex < world.Sectors.Count; sectorIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sector = world.Sectors[sectorIndex];
            var lighting = geometry.SectorLighting[sectorIndex];
            byMaterial.Clear();

            // Grouped by material, stored order kept within a material (OrderBy is stable).
            byMaterial.AddRange(sector.Triangles.Where(static triangle => !triangle.IsDegenerate)
                .OrderBy(static triangle => triangle.Material));
            var current = -1;
            PrimitiveBuilder? builder = null;
            foreach (var triangle in byMaterial)
            {
                if (triangle.Material != current)
                {
                    current = triangle.Material;
                    builder = builders[current] ??= new PrimitiveBuilder(current);
                    generation++;
                }

                foreach (var corner in (ReadOnlySpan<ushort>)[triangle.A, triangle.B, triangle.C])
                {
                    if (stamp[corner] != generation)
                    {
                        stamp[corner] = generation;
                        var color = OblivionPspWorldShading.VertexColor(world.Flags, sector, corner,
                            world.Materials[current], geometry.Lights, lighting);
                        var uv = sector.TexCoords.Count > 0 ? sector.TexCoords[0][corner] : Vector2.Zero;
                        remap[corner] = builder!.Add(new SceneVertex(sector.Positions[corner], Vector3.Zero,
                            OblivionPspWorldShading.Linear(color), uv));
                    }

                    builder!.Indices.Add(remap[corner]);
                }
            }
        }

        var primitives = new List<ScenePrimitive>();
        foreach (var builder in builders)
        {
            if (builder is not null)
            {
                primitives.Add(builder.ToPrimitive(world));
            }
        }

        return primitives;
    }

    /// <summary>Gathers one material's vertices and indices across sectors.</summary>
    private sealed class PrimitiveBuilder(int material)
    {
        private readonly List<SceneVertex> _vertices = [];

        public List<int> Indices { get; } = [];

        public int Add(SceneVertex vertex)
        {
            _vertices.Add(vertex);
            return _vertices.Count - 1;
        }

        public ScenePrimitive ToPrimitive(RwWorld world)
        {
            // Every material is unlit (its lighting is baked into the vertex colors), so no normal is shaded: flat.
            var name = world.Materials[material].Texture?.Name ??
                       string.Create(CultureInfo.InvariantCulture, $"material {material}");
            return new ScenePrimitive(name, _vertices, Indices, material, normalMode: SceneNormalMode.Flat);
        }
    }
}
