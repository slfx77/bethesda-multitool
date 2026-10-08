using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The read of an RMB exterior scene once its blocks are placed (cut-2 SCENE-3D plan, slice S4), a block read alone or
///     a location's cells: the fail-closed pre-pass count, every model's mesh resolved once per distinct ARCH3D id through
///     the RDB scene's mesh resolver (<see cref="DaggerfallSceneMeshes" />), every one of the block's own flats resolved once
///     per distinct sprite through the RDB scene's flat builder in its RMB style (<see cref="DaggerfallSceneFlats" />,
///     <see cref="DaggerfallSceneFlatStyle.RmbBlock" />), the composition through Shared's <c>ModelSceneComposer</c> with the
///     transforms of <see cref="DaggerfallRmbSceneUnits" />, and the document re-stated under the reader's format id with
///     the scene's native rows, diagnostics and include layer sets, as the RDB scene re-states its own
///     (<see cref="DaggerfallSceneReading" />).
/// </summary>
/// <remarks>
///     <para>
///         Placements, in block order then object order (<see cref="DaggerfallRmbSceneBlock.Objects" />): each sub-block's
///         exterior models (<see cref="DaggerfallRmbSceneUnits.SubBlockModelMatrix" />), the block's own models
///         (<see cref="DaggerfallRmbSceneUnits.MiscModelMatrix" />) and the block's own flats
///         (<see cref="DaggerfallRmbSceneUnits.MiscFlatMatrix" />), identities <see cref="DaggerfallRmbScenePlacedBlock.Identity" />.
///         A sub-block's exterior flat is never resolved (its composition was not read) and keeps its native row; the
///         interior sets, the ground and scenery grids and the automap stay in the block row.
///     </para>
///     <para>
///         A block that places nothing (retail: 22 blocks with no sub-block, model or flat, only ground and scenery) is
///         read, not declined: the document holds the composer's empty scene, the block's rows and a diagnostic saying so
///         (<see cref="DaggerfallRmbSceneDiagnostics.NothingPlaced" />), so <c>scene info</c> and a world viewer see the
///         block. Lights do not exist in an RMB; actions neither.
///     </para>
///     <para>
///         The document: the composition under the reader's format id and the scene's name, the RMB units
///         (<see cref="DaggerfallRmbSceneUnits.Units" />) and the XnGine basis, the source's path and SHA-256 as provenance,
///         the five default-off include layer sets (<see cref="SceneLayerKinds" />: <c>scene.editor</c> holds the helper
///         roots of the editor flats' placements, the other four are empty), each distinct placed document's native rows and
///         diagnostics once (re-targeted through its first placement), and the scene's own rows
///         (<see cref="DaggerfallRmbSceneNativeState" />) and diagnostics. No reflected-face rule is declared: every
///         placement is a rotation in the scene's proper frame (<see cref="DaggerfallRmbSceneUnits.FrameEvidence" />).
///         Inspection decodes no pixel.
///     </para>
/// </remarks>
internal static class DaggerfallRmbSceneReading
{
    /// <summary>Resolves, composes and re-states one scene (see the type remarks).</summary>
    /// <param name="context">The read context; its item is the scene occurrence whose companions resolve.</param>
    /// <param name="codec">The pixel codec.</param>
    /// <param name="inputs">The placed blocks and the scene's identity.</param>
    /// <param name="sceneRows">The reader's own extra rows (a location's layout), placed before the block rows.</param>
    /// <param name="extraDiagnostics">The reader's own diagnostics (a location's unresolved blocks).</param>
    /// <param name="cancellationToken">Cancels resolution, composition and the census.</param>
    /// <returns>The document and the resolved blocks (for the reader's census).</returns>
    /// <exception cref="NotSupportedException">The scene exceeds an enforced count.</exception>
    public static (ModelDocument Document, IReadOnlyList<DaggerfallRmbSceneResolvedBlock> Blocks) Read(
        ModelReadContext context, IXnGineTextureCodec codec, DaggerfallRmbSceneInputs inputs,
        IReadOnlyList<SceneNativeState> sceneRows, IReadOnlyList<SceneDiagnostic> extraDiagnostics,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(codec);
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(sceneRows);
        ArgumentNullException.ThrowIfNull(extraDiagnostics);
        var item = context.Item;
        var prePass = DaggerfallRmbSceneMemory.Measure(inputs.Placed, inputs.BlocksAreTheSource, cancellationToken);
        var meshes = new DaggerfallSceneMeshes(item, context, codec,
            "placed by the Daggerfall RMB exterior scene " + inputs.Name + " (RMB blocks place Daggerfall's ARCH3D meshes)",
            cancellationToken);
        var flats = new DaggerfallSceneFlats(item, context, codec,
            prePass.DistinctFlatArchives * DaggerfallSceneMemory.TextureFileBound + DaggerfallSceneMemory.PaletteAllowance,
            DaggerfallSceneFlatStyle.RmbBlock, cancellationToken);
        var resolved = new List<DaggerfallRmbSceneResolvedBlock>(inputs.Placed.Count);
        foreach (var placed in inputs.Placed)
        {
            cancellationToken.ThrowIfCancellationRequested();
            resolved.Add(Resolve(placed, meshes, flats, cancellationToken));
        }

        var placements = Placements(resolved, out var editorIdentities);
        if (placements.Count > ModelSceneComposer.MaximumPlacements)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"'{inputs.Name}': {placements.Count} placed models and flats exceed the composer's " +
                $"{ModelSceneComposer.MaximumPlacements} placements."));
        }

        var composed = ModelSceneComposer.Compose(inputs.Name, placements, DaggerfallRmbSceneUnits.Units,
            DaggerfallSceneUnits.Basis, item.Reference.ToString(), cancellationToken);
        var rows = new DaggerfallRmbSceneRows(context, inputs, sceneRows, editorIdentities);
        var document = Restate(composed, resolved, meshes.Resolved, flats.Resolved, rows, extraDiagnostics,
            cancellationToken);
        return (document, resolved);
    }

    /// <summary>Resolves every object of one placed block through the scene-wide resolvers.</summary>
    private static DaggerfallRmbSceneResolvedBlock Resolve(DaggerfallRmbScenePlacedBlock placed,
        DaggerfallSceneMeshes meshes, DaggerfallSceneFlats flats, CancellationToken cancellationToken)
    {
        var count = placed.Block.Objects.Count;
        var objectMeshes = new DaggerfallSceneMesh?[count];
        var objectFlats = new DaggerfallSceneFlat?[count];
        foreach (var entry in placed.Block.Objects)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry.Model is { } model)
            {
                objectMeshes[entry.Ordinal] = meshes.Resolve(model.ModelId);
            }
            else if (entry is { Kind: DaggerfallRmbSceneObjectKind.MiscFlat, Flat: { } flat })
            {
                objectFlats[entry.Ordinal] = flats.Resolve(flat.TextureArchive, flat.TextureRecord);
            }
        }

        return new DaggerfallRmbSceneResolvedBlock(placed, objectMeshes, objectFlats);
    }

    /// <summary>The placements of every placed object, in block order then object order.</summary>
    private static List<ModelScenePlacement> Placements(List<DaggerfallRmbSceneResolvedBlock> blocks,
        out HashSet<string> editorIdentities)
    {
        var placements = new List<ModelScenePlacement>();
        var editors = new HashSet<string>(StringComparer.Ordinal);
        foreach (var block in blocks)
        {
            var placed = block.Placed;
            foreach (var entry in placed.Block.Objects)
            {
                var identity = placed.Identity(entry);
                if (entry.Model is { } model && block.Meshes[entry.Ordinal] is { Placement: { } mesh })
                {
                    var transform = placed.Block.SubBlockOf(entry) is { } sub
                        ? DaggerfallRmbSceneUnits.SubBlockModelMatrix(sub, model, placed.Column, placed.Row)
                        : DaggerfallRmbSceneUnits.MiscModelMatrix(model, placed.Column, placed.Row);
                    placements.Add(new ModelScenePlacement(identity, mesh, transform));
                }
                else if (entry.Flat is { } flat && block.Flats[entry.Ordinal] is { Placement: { } quad } sprite)
                {
                    placements.Add(new ModelScenePlacement(identity, quad,
                        DaggerfallRmbSceneUnits.MiscFlatMatrix(flat, placed.Column, placed.Row)));
                    if (sprite.IsEditor)
                    {
                        editors.Add(identity);
                    }
                }
            }
        }

        editorIdentities = editors;
        return placements;
    }

    private static ModelDocument Restate(ModelCompositionResult composed, List<DaggerfallRmbSceneResolvedBlock> resolved,
        IReadOnlyList<DaggerfallSceneMesh> meshes, IReadOnlyList<DaggerfallSceneFlat> flats, DaggerfallRmbSceneRows rows,
        IReadOnlyList<SceneDiagnostic> extraDiagnostics, CancellationToken cancellationToken)
    {
        var scene = composed.Document;
        var firstMaps = DaggerfallSceneComposition.FirstMaps(composed);
        var native = new List<SceneNativeState>(scene.NativeStates);
        var placedDiagnostics = new List<(string Owner, SceneDiagnostic Diagnostic)>();
        var meshRows = MeshRows(resolved, meshes, firstMaps, native, placedDiagnostics, cancellationToken);
        foreach (var flat in flats)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (flat is { Document: { } document, Placement: { } placement } && firstMaps.TryGetValue(placement, out var map))
            {
                foreach (var state in document.NativeStates)
                {
                    native.Add(DaggerfallSceneNativeState.Retarget(state, map.Map(state.Target)));
                }

                placedDiagnostics.AddRange(document.Diagnostics.Select(diagnostic => (flat.Name, diagnostic)));
            }
        }

        native.AddRange(rows.SceneRows);
        var blockCells = new Dictionary<DaggerfallRmbSceneBlock, List<int>>(ReferenceEqualityComparer.Instance);
        foreach (var block in resolved)
        {
            if (!blockCells.TryGetValue(block.Placed.Block, out var cells))
            {
                cells = [];
                blockCells.Add(block.Placed.Block, cells);
            }

            if (block.Placed.Cell is { } cell)
            {
                cells.Add(cell);
            }
        }

        foreach (var (block, cells) in blockCells)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var occurrence = rows.Inputs.BlockOccurrences.TryGetValue(block, out var owner) ? owner : rows.Context.Item;
            native.Add(DaggerfallRmbSceneNativeState.Block(block, occurrence.Reference, cells, rows.Context.NativeDetail));
        }

        foreach (var block in resolved)
        {
            cancellationToken.ThrowIfCancellationRequested();
            native.Add(DaggerfallRmbSceneNativeState.Placements(block));
            native.Add(DaggerfallRmbSceneNativeState.Flats(block));
        }

        native.Add(DaggerfallRmbSceneNativeState.Meshes(meshRows));
        var sceneDiagnostics = DaggerfallRmbSceneReport.Diagnostics(resolved, flats, scene, rows.EditorIdentities.Count);
        sceneDiagnostics.InsertRange(0, extraDiagnostics);
        var diagnostics = Merge(scene.Diagnostics, placedDiagnostics, sceneDiagnostics);
        var editorMembers = DaggerfallSceneComposition.HelperRoots(composed, rows.EditorIdentities);
        var layerSets = SceneLayerKinds.CreateLayerSets(kind =>
            string.Equals(kind, SceneLayerKinds.Editor, StringComparison.Ordinal) ? editorMembers : []);
        var item = rows.Context.Item;
        return new ModelDocument(rows.Inputs.FormatId, scene.Name, scene.Scenes, scene.Nodes, scene.Meshes,
            materials: scene.Materials, images: scene.Images, samplers: scene.Samplers, animations: scene.Animations,
            defaultSceneIndex: scene.DefaultSceneIndex, sourceIdentity: item.Reference.ToString(),
            extrasJson: scene.ExtrasJson, skins: scene.Skins, diagnostics: diagnostics,
            units: DaggerfallRmbSceneUnits.Units, sourceBasis: DaggerfallSceneUnits.Basis, nativeStates: native,
            layerSets: scene.LayerSets.Concat(layerSets), palettes: scene.Palettes, cameras: scene.Cameras)
        {
            SourceProvenance = new SceneSourceProvenance(item.Reference.Path, rows.Inputs.Sha256),
            ReflectedFaces = scene.ReflectedFaces
        };
    }

    /// <summary>
    ///     One row per distinct mesh (id, companion, placements, outcome), adding each placed mesh document's native rows
    ///     once, re-targeted through its first placement, and collecting its diagnostics.
    /// </summary>
    private static JsonArray MeshRows(List<DaggerfallRmbSceneResolvedBlock> resolved,
        IReadOnlyList<DaggerfallSceneMesh> meshes, IReadOnlyDictionary<ModelDocument, ModelCompositionMap> firstMaps,
        List<SceneNativeState> native, List<(string Owner, SceneDiagnostic Diagnostic)> placedDiagnostics,
        CancellationToken cancellationToken)
    {
        var placementCounts = new Dictionary<DaggerfallSceneMesh, int>(ReferenceEqualityComparer.Instance);
        foreach (var block in resolved)
        {
            foreach (var mesh in block.Meshes.OfType<DaggerfallSceneMesh>())
            {
                placementCounts[mesh] = placementCounts.GetValueOrDefault(mesh) + 1;
            }
        }

        var meshRows = new JsonArray();
        foreach (var mesh in meshes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = new JsonObject
            {
                ["id"] = mesh.Id,
                ["requested"] = mesh.RequestedName,
                ["companion"] = mesh.Item?.Reference.Path,
                ["recordBytes"] = mesh.RecordBytes,
                ["placements"] = placementCounts.GetValueOrDefault(mesh),
                ["resolved"] = mesh.IsResolved,
                ["reason"] = mesh.Reason
            };
            if (mesh is { Document: { } document, Placement: { } placement } && firstMaps.TryGetValue(placement, out var map))
            {
                row["nativeRows"] = new JsonArray(native.Count, document.NativeStates.Count);
                foreach (var state in document.NativeStates)
                {
                    native.Add(DaggerfallSceneNativeState.Retarget(state, map.Map(state.Target)));
                }

                row["diagnosticCodes"] = new JsonArray(document.Diagnostics
                    .Select(static diagnostic => (JsonNode?)diagnostic.Code).ToArray());
                placedDiagnostics.AddRange(document.Diagnostics.Select(diagnostic => (mesh.RequestedName, diagnostic)));
            }

            meshRows.Add((JsonNode)row);
        }

        return meshRows;
    }

    /// <summary>
    ///     The document's diagnostics: the composition's, the placed documents' own (aggregated by code when they would
    ///     exceed the document's bound, as the RDB scene does), then the scene's.
    /// </summary>
    private static List<SceneDiagnostic> Merge(IReadOnlyList<SceneDiagnostic> composed,
        List<(string Owner, SceneDiagnostic Diagnostic)> placed, List<SceneDiagnostic> scene)
    {
        var culture = CultureInfo.InvariantCulture;
        var diagnostics = new List<SceneDiagnostic>(composed);
        if (diagnostics.Count + placed.Count + scene.Count + 1 <= ModelDocument.MaximumDiagnostics)
        {
            diagnostics.AddRange(placed.Select(static entry => entry.Diagnostic));
        }
        else
        {
            foreach (var group in placed.GroupBy(static entry => entry.Diagnostic.Code, StringComparer.Ordinal))
            {
                var owners = group.Select(static entry => entry.Owner).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                diagnostics.Add(DaggerfallSceneDiagnostics.Create(group.Key, string.Create(culture,
                    $"raised by {owners.Count} placed document(s): {string.Join(", ", owners.Take(16))}" +
                    $"{(owners.Count > 16 ? ", ..." : string.Empty)} (aggregated; read a mesh alone with mesh info for its message)")));
            }

            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.MeshDiagnosticsAggregated,
                string.Create(culture,
                    $"{placed.Count} diagnostics of the placed documents are aggregated by code to stay inside the " +
                    $"document's {ModelDocument.MaximumDiagnostics}-diagnostic bound")));
        }

        diagnostics.AddRange(scene);
        return diagnostics;
    }
}

/// <summary>What the RMB re-statement needs beside the composition (<see cref="DaggerfallRmbSceneReading" />).</summary>
/// <param name="Context">The read context (its item is the scene occurrence).</param>
/// <param name="Inputs">The placed blocks and the scene's identity.</param>
/// <param name="SceneRows">The reader's own extra rows.</param>
/// <param name="EditorIdentities">The identities of the editor flats' placements.</param>
internal sealed record DaggerfallRmbSceneRows(
    ModelReadContext Context,
    DaggerfallRmbSceneInputs Inputs,
    IReadOnlyList<SceneNativeState> SceneRows,
    IReadOnlySet<string> EditorIdentities);
