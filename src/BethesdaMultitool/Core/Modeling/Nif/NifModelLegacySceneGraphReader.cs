using System.Globalization;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     Cut-2 slice K1: the 20.0.0.4 scene-graph path of <see cref="NifModelReader" /> (the remaining-keys plan, slice K1).
///     A little-endian 20.0.0.4 file at user 10 or 11, BS 11 whose roots are NiAVObjects and whose every block uses one of
///     <see cref="NifModelProbe.LegacySceneGraphBlockTypes" /> (the 69 types the 34 Oblivion 20.0.0.4 skeletons use) is
///     read for its node hierarchy only, the way <see cref="NifModelAnimationStreamReader" /> reads a <c>.kf</c>'s
///     skeleton (owner ruling D12), so that a 20.0.0.4 <c>.kf</c> can bind to its 20.0.0.4 skeleton.
/// </summary>
/// <remarks>
///     <list type="number">
///         <item>
///             Decoding: the header stores no Block Size array, so NifParser's legacy measure walk sized every block, and
///             the reader decoded every block strictly against that size (<see cref="NifModelReader.DecodeBlocks" />): a
///             block of any type that does not walk exactly is corrupt input, never a partial native row, because one
///             wrong size would misplace every later block.
///         </item>
///         <item>
///             Typed: the nodes, through the one node reader every key uses (<see cref="NifModelNodeReader" />: names,
///             now also the inline names of this key, transforms by the TRS rule, the hierarchy from the footer roots,
///             roles), the palette names (<see cref="NifModelPaletteNames" />) and the hidden-flag layer sets of
///             <see cref="NifModelLayerReader" /> (no switch, LOD or billboard type is in the bound). Units and basis are
///             the reader's (<see cref="NifModelUnits" />; the game comes from the game option, as for every key).
///         </item>
///         <item>
///             Native: every other block keeps its decoded 20.0.0.4 fields in its <c>bmt.nif.block</c> row and is
///             NativeOnly (<see cref="NifModelCoverage.ClassifyLegacySceneGraph" />): Havok, particles and extra data
///             with their category reasons, every other type, the placed NiTriShape and NiTriStrips included (their nodes
///             are placed, their geometry is not read at this version), with
///             <see cref="NifModelCoverage.LegacyNodesOnlyReason" />.
///             The geometry, material, texture, skin, animation and camera readers do not run: their typed views are
///             shaped for 20.2.0.7, and this version's shapes are read from later cut-2 slices.
///         </item>
///         <item>
///             One <see cref="NodesOnlyDiagnostic" /> states that the document holds the nodes only and counts the blocks
///             kept native, so a converted 20.0.0.4 mesh never passes for a complete one.
///         </item>
///     </list>
/// </remarks>
internal static class NifModelLegacySceneGraphReader
{
    /// <summary>Diagnostic code stating that a 20.0.0.4 scene graph was read for its nodes only.</summary>
    public const string NodesOnlyDiagnostic = "bmt.nif.legacy-nodes-only";

    /// <summary>Reads one 20.0.0.4 scene graph whose blocks are all decoded and whose roots are NiAVObjects.</summary>
    /// <param name="formatId">The reader's format id.</param>
    /// <param name="state">The read state (every block decoded strictly).</param>
    /// <param name="context">The read context (app options for the billboard source key).</param>
    /// <param name="census">The header census.</param>
    /// <param name="units">The document units.</param>
    /// <param name="platform">The platform the read resolved.</param>
    /// <param name="cancellationToken">Observed per stage.</param>
    /// <returns>The document and its coverage.</returns>
    /// <exception cref="InvalidDataException">The hierarchy is corrupt (a cycle, a non-finite transform).</exception>
    /// <exception cref="NotSupportedException">The rows exceed the document budget.</exception>
    public static ModelReadResult Read(string formatId, NifModelReadState state, ModelReadContext context,
        IReadOnlyList<ModelSourceElement> census, SceneUnits units, NifPackedPlatformSelection platform,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(formatId);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(census);
        ArgumentNullException.ThrowIfNull(units);
        ArgumentNullException.ThrowIfNull(platform);
        var item = state.Item;
        var reachable = NifModelCoverage.ReferenceReachability(state.Blocks, state.Footer.Roots, cancellationToken);
        var palette = NifModelPaletteNames.Read(state, reachable, cancellationToken);
        var graph = NifModelNodeReader.Read(state, palette, cancellationToken);
        state.Diagnostics.AddRange(graph.Diagnostics);
        state.Diagnostics.AddRange(palette.Diagnostics);
        NifModelReader.AddDecodeDiagnostics(state);

        var billboardSource = NifModelBillboardSource.Resolve(state.Info, context.AppOptions, platform);
        var layers = NifModelLayerReader.Read(state, graph, billboardSource, cancellationToken);
        state.Diagnostics.AddRange(layers.Diagnostics);
        var paletteDispositions = NifModelPaletteNames.Dispositions(graph);
        graph = NifModelNodeReader.WithPlacements(graph, new NifModelNodePlacements(new Dictionary<int, int>(),
            new Dictionary<int, int>(), new HashSet<int>(), layers.BillboardByNode));
        NifModelReader.CheckRowBudget(state.Blocks.Count, 0, 0, 0, 0, 0, 0);

        var classifications = new ModelSourceClassification[state.Blocks.Count];
        for (var i = 0; i < classifications.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            NifModelBlockDisposition? disposition = null;
            if (layers.Dispositions.TryGetValue(i, out var layer))
            {
                disposition = layer;
            }
            else if (paletteDispositions.TryGetValue(i, out var named))
            {
                disposition = named;
            }

            classifications[i] = NifModelCoverage.ClassifyLegacySceneGraph(state.Schema, i, state.Blocks[i].Type,
                graph.OccurrencesByBlock[i].Count > 0, reachable[i], disposition);
        }

        state.Diagnostics.Add(NodesOnly(classifications));
        var fedTargets = layers.NodeByFedBlock.ToDictionary(static pair => pair.Key,
            static pair => new SceneElementRef(SceneElementKind.Node, pair.Value));
        var nativeStates = NifModelNativeState.Build(state, graph, EmptyGeometry(), [], fedTargets,
            layers.NodeFactsByBlock, cancellationToken);
        var name = Path.GetFileNameWithoutExtension(item.Reference.Path);
        var document = new ModelDocument(formatId, name, [new SceneDefinition(name, graph.RootNodeIndices)],
            graph.Nodes, [], sourceIdentity: item.Reference.ToString(), diagnostics: state.Diagnostics, units: units,
            sourceBasis: NifModelUnits.Basis, nativeStates: nativeStates, layerSets: layers.LayerSets)
        {
            SourceProvenance = new SceneSourceProvenance(item.Reference.Path, state.Sha256),
            ReflectedFaces = billboardSource.ReflectedFaces
        };
        var coverage = NifModelCoverage.Build(item.Reference, state.Header, census, classifications,
            cancellationToken);
        return new ModelReadResult(document, coverage);
    }

    /// <summary>
    ///     The nodes-only diagnostic: how many blocks are Typed, how many NativeOnly, and the native count per reason, so
    ///     the document says what it does not hold.
    /// </summary>
    private static SceneDiagnostic NodesOnly(IReadOnlyList<ModelSourceClassification> classifications)
    {
        var typed = classifications.Count(static c => c.Kind == ModelSourceCoverageKind.Typed);
        var byReason = classifications
            .Where(static c => c.Kind != ModelSourceCoverageKind.Typed)
            .GroupBy(static c => c.Reason ?? "", StringComparer.Ordinal)
            .OrderBy(static g => g.Key, StringComparer.Ordinal)
            .Select(static g => string.Create(CultureInfo.InvariantCulture, $"{g.Count()} '{g.Key}'"));
        return new SceneDiagnostic(NodesOnlyDiagnostic, DocumentText.Raw(string.Create(CultureInfo.InvariantCulture,
            $"NIF 20.0.0.4 scene graph read for its nodes only (cut-2 slice K1): {typed} block(s) typed, " +
            $"{classifications.Count - typed} kept as native state ({string.Join("; ", byReason)}). Geometry, " +
            $"materials, textures, skins and animation of this version are read from later cut-2 slices.")));
    }

    /// <summary>A geometry result with nothing in it (the K1 read types no geometry).</summary>
    private static NifModelGeometryResult EmptyGeometry()
    {
        return new NifModelGeometryResult([], new Dictionary<int, int>(), new Dictionary<int, int>(),
            new Dictionary<int, int>(), new Dictionary<int, NifModelBlockDisposition>(), [], []);
    }
}
