using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The read both Daggerfall scene readers share once their blocks are placed (cut-2 SCENE-3D plan, slice S3): the
///     fail-closed pre-pass count, every model's mesh and every flat's sprite resolved once per distinct id or record, the
///     composition, and the document re-stated under the reader's format id with the scene's native rows, diagnostics and
///     include layer sets.
/// </summary>
/// <remarks>
///     <para>
///         The document: the composition under the reader's format id and the scene's name, with the meshes' units and
///         basis, the source's path and SHA-256 as provenance, the composed nodes, meshes, materials, images, palettes and
///         extras, the six conventional layer sets (<see cref="SceneLayerKinds" />, all empty but the default-off
///         <c>scene.editor</c>, which holds the models FALL.EXE does not keep, below: the TEXTURE.199 markers, lights and
///         actions are native rows, the lights and actions until SA-L1 and SA-L2, and the ceilings are part of the placed
///         meshes, so the default-on <c>scene.ceilings</c> lists nothing), each distinct placed
///         document's native rows and diagnostics once (re-targeted through its first placement), and the scene's own rows
///         (<see cref="DaggerfallSceneNativeState" />) and diagnostics (<see cref="DaggerfallSceneDiagnostics" />). No
///         reflected-face rule is declared: the placed documents declare none, and nothing is reflected, every placement
///         being a rotation in the scene's proper frame (<see cref="DaggerfallSceneUnits.FrameEvidence" />).
///     </para>
///     <para>
///         A TEXTURE.199 flat is no billboard (<see cref="DaggerfallRdbMarkers" />, B5): FALL.EXE turns it into a kind-0x22
///         marker object drawn only with the <c>marker</c> option, so the scene resolves no sprite for it (TEXTURE.199 is
///         never read) and keeps it in the markers row (<see cref="DaggerfallSceneNativeState.MarkersKind" />) with its role,
///         its positions and, in a dungeon, its serial (<see cref="DaggerfallDungeonSerials" />). A record-10 flat outside the
///         dungeon's start slot is no marker at all (FALL.EXE creates no object) and keeps only its flats row, with the
///         reason; a block read alone keeps its record-10 flat as a start marker and says why.
///     </para>
///     <para>
///         Every mesh is read in the scene's texture context (<see cref="DaggerfallSceneInputs.TextureVariants" />, B5): its
///         planes draw the TEXTURE sets FALL.EXE's sub_145CD picks in a dungeon of that climate and table, which the meshes
///         row states (<see cref="DaggerfallSceneNativeState.MeshesKind" />).
///     </para>
///     <para>
///         A flat outside TEXTURE.199 whose byte +0xA is 0x1D is a person object (<see cref="DaggerfallPersonFlats" />, B5):
///         FALL.EXE draws it like every other RDB flat, so it stays the flat's billboard, and the scene adds a persons row
///         (<see cref="DaggerfallSceneNativeState.PersonsKind" />) with its faction and what FLATS.CFG's gate would do, for
///         which it reads FLATS.CFG once, only when a loaded person exists; its byte +0xA is no action.
///     </para>
///     <para>
///         An object in a list FALL.EXE never loads (<see cref="DaggerfallSceneBlock.LoadedListsRuleId" />) is not drawn by
///         default; it keeps its native row with the reason, and the scene reports it
///         (<see cref="DaggerfallSceneDiagnostics.UnloadedObjects" />). So does a model FALL.EXE creates and deletes
///         again, a 703 or 704 reference slot in a dungeon block off the grid origin
///         (<see cref="DaggerfallSceneBlock.GridDeletionRuleId" />, <see cref="DaggerfallScenePlacedBlock.IsDeleted" />,
///         reported as <see cref="DaggerfallSceneDiagnostics.GridDeletedModels" />); a block read alone has no grid entry
///         and deletes nothing.
///     </para>
///     <para>
///         Editor layer (owner ruling 2026-10-14): every model among them
///         (<see cref="DaggerfallScenePlacedBlock.IsEditorModel" />) is resolved after the kept objects and placed after
///         them (<see cref="DaggerfallSceneComposition.EditorPlacements" />, named <c>unloaded:&lt;k&gt;</c> or
///         <c>deleted:&lt;k&gt;</c>) at the matrix a kept model takes, and their helper roots are exactly the members of the
///         default-off <see cref="DaggerfallSceneBlock.EditorLayerSet" />. So the default selection draws and exports what
///         FALL.EXE keeps, and a viewer's Layers settings or <c>--include editor</c> show the rest; its native row names
///         the placement (<c>editorIdentity</c>) and the meshes row counts it (<c>editorPlacements</c>). A model among them
///         whose slot names no numbered id or whose mesh does not resolve is not placed there: the slot and mesh
///         diagnostics count it with the kept models' failures, its row's <c>editorIdentity</c> is null and its reason
///         says why (<see cref="DaggerfallSceneResolvedBlock.EditorFailure" />; no retail model does this). A flat or a
///         light the game never loads places nothing (no retail flat sits in an unloaded list; lights are native rows
///         until SA-L1).
///     </para>
///     <para>
///         Inspection (<see cref="ModelReadPurpose.Inspection" />) decodes no pixel: the mesh reads and the sprites build their
///         images from headers alone and never reach the codec.
///     </para>
/// </remarks>
internal static class DaggerfallSceneReading
{
    /// <summary>Resolves, composes and re-states one scene (see the type remarks).</summary>
    /// <param name="item">The scene occurrence.</param>
    /// <param name="context">The read context.</param>
    /// <param name="codec">The pixel codec.</param>
    /// <param name="inputs">The placed blocks and the scene's identity.</param>
    /// <param name="sceneRows">The reader's own extra rows (the dungeon record), placed before the block rows.</param>
    /// <param name="extraDiagnostics">The reader's own diagnostics (unresolved dungeon blocks).</param>
    /// <param name="cancellationToken">Cancels resolution, composition and the census.</param>
    /// <returns>The document and the resolved blocks (for the reader's census).</returns>
    /// <exception cref="NotSupportedException">The scene exceeds an enforced count, or places nothing.</exception>
    public static (ModelDocument Document, IReadOnlyList<DaggerfallSceneResolvedBlock> Blocks) Read(ModelSourceItem item,
        ModelReadContext context, IXnGineTextureCodec codec, DaggerfallSceneInputs inputs, IReadOnlyList<SceneNativeState> sceneRows,
        IReadOnlyList<SceneDiagnostic> extraDiagnostics, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(codec);
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(sceneRows);
        ArgumentNullException.ThrowIfNull(extraDiagnostics);
        var prePass = DaggerfallSceneMemory.Measure(inputs.Placed, inputs.BlocksAreTheSource, cancellationToken);
        var meshes = new DaggerfallSceneMeshes(item, inputs.Name, context, codec, inputs.TextureVariants,
            cancellationToken);
        var flats = new DaggerfallSceneFlats(item, context, codec,
            prePass.DistinctFlatArchives * DaggerfallSceneMemory.TextureFileBound + DaggerfallSceneMemory.PaletteAllowance,
            cancellationToken);
        var kept = new List<DaggerfallSceneResolvedBlock>(inputs.Placed.Count);
        foreach (var placed in inputs.Placed)
        {
            cancellationToken.ThrowIfCancellationRequested();
            kept.Add(Resolve(placed, meshes, flats, cancellationToken));
        }

        // The editor layer's meshes resolve after every kept one, so a scene without editor models resolves, orders and
        // composes exactly as before the layer existed.
        var resolved = new List<DaggerfallSceneResolvedBlock>(kept.Count);
        foreach (var block in kept)
        {
            cancellationToken.ThrowIfCancellationRequested();
            resolved.Add(block with { EditorMeshes = ResolveEditorModels(block.Placed, meshes, cancellationToken) });
        }

        var placements = DaggerfallSceneComposition.Placements(resolved);
        if (placements.Count == 0)
        {
            var objects = inputs.Placed.Sum(static placed => placed.Block.Objects.Count);
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"'{inputs.Name}' places none of the {objects} objects of its {inputs.Placed.Count} placed block(s): no " +
                $"mesh or sprite resolves through the companions (ARCH3D.BSA, TEXTURE.nnn)."));
        }

        var editorPlacements = DaggerfallSceneComposition.EditorPlacements(resolved);
        var composed = DaggerfallSceneComposition.Compose(inputs.Name, [.. placements, .. editorPlacements],
            item.Reference.ToString(), cancellationToken);
        var flatsConfig = resolved.Any(static block => block.Placed.Block.Objects.Any(entry =>
            entry.Object.Flat is { } flat && DaggerfallPersonFlats.IsRdbPerson(flat) && block.Placed.Block.IsLoaded(entry)))
            ? DaggerfallPersonFlats.ReadConfig(item, context, cancellationToken)
            : DaggerfallFlatsConfigLookup.NotNeeded;
        var document = Restate(item, context, inputs, composed, resolved, meshes.Resolved, flats.Resolved, sceneRows,
            extraDiagnostics, flatsConfig, cancellationToken);
        return (document, resolved);
    }

    /// <summary>
    ///     Refuses a <c>bmt.game</c> option that names another game than Daggerfall (absent and <c>auto</c> pass): RDB blocks
    ///     and MAPS.BSA dungeons are Daggerfall's, so the user asserted a game the source cannot belong to.
    /// </summary>
    /// <param name="options">The read's app options.</param>
    /// <exception cref="ArgumentException">The option names another game.</exception>
    public static void RequireDaggerfall(IReadOnlyDictionary<string, string> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.TryGetValue(BethesdaModelRegistration.GameOption, out var value) ||
            string.Equals(value.Trim(), "auto", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (XnGineGameIdentity.TryParseXnGineGame(value, out var game) && game == BethesdaGame.Daggerfall)
        {
            return;
        }

        throw new ArgumentException(
            $"A Daggerfall dungeon block or dungeon is Daggerfall's; the {BethesdaModelRegistration.GameOption} option '{value}' names another game.",
            nameof(options));
    }

    /// <summary>Retains the borrowed dependencies and checks cancellation even when a resolver returns no candidates.</summary>
    /// <param name="context">The operation's context.</param>
    /// <returns>The same context with a cancellation-aware resolver.</returns>
    public static ModelReadContext WithCancellationAwareResolver(ModelReadContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new ModelReadContext(context.Item, context.Input, context.CacheScope, context.NativeDetail,
            context.AppOptions, async (owner, name, token) =>
            {
                token.ThrowIfCancellationRequested();
                var result = await context.CompanionResolver(owner, name, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                return result;
            }, context.Purpose);
    }

    /// <summary>Resolves every object of one placed block through the scene-wide resolvers.</summary>
    private static DaggerfallSceneResolvedBlock Resolve(DaggerfallScenePlacedBlock placed, DaggerfallSceneMeshes meshes,
        DaggerfallSceneFlats flats, CancellationToken cancellationToken)
    {
        var count = placed.Block.Objects.Count;
        var objectMeshes = new DaggerfallSceneMesh?[count];
        var objectFlats = new DaggerfallSceneFlat?[count];
        var reasons = new string?[count];
        foreach (var entry in placed.Block.Objects)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!placed.IsKept(entry))
            {
                // FALL.EXE never loads this list (DaggerfallSceneBlock.LoadedListsRuleId) or deletes this model off the
                // grid origin (DaggerfallSceneBlock.GridDeletionRuleId): nothing is resolved for it here, so it is not
                // drawn by default; a model among them resolves in ResolveEditorModels for the default-off editor layer
                // set and the pre-pass charges it; its native row carries the reason.
                continue;
            }

            if (entry.Object.Model is { } model)
            {
                if (placed.Block.ModelId(model, out var reason) is { } id)
                {
                    objectMeshes[entry.Ordinal] = meshes.Resolve(id);
                }
                else
                {
                    reasons[entry.Ordinal] = reason;
                }
            }
            else if (entry.Object.Flat is { } flat && !DaggerfallRdbMarkers.IsMarker(flat))
            {
                // A TEXTURE.199 marker is no billboard (DaggerfallRdbMarkers): it resolves no sprite and keeps its rows.
                objectFlats[entry.Ordinal] = flats.Resolve(flat.TextureArchive, flat.TextureRecord);
            }
        }

        return new DaggerfallSceneResolvedBlock(placed, objectMeshes, objectFlats, reasons);
    }

    /// <summary>
    ///     Resolves the mesh of every model of one placed block that FALL.EXE does not keep
    ///     (<see cref="DaggerfallScenePlacedBlock.IsEditorModel" />), for the default-off editor layer set
    ///     (<see cref="DaggerfallSceneBlock.EditorLayerSet" />); a slot that names no numbered id resolves nothing (its native
    ///     row keeps the reason the game does not keep it).
    /// </summary>
    private static DaggerfallSceneMesh?[] ResolveEditorModels(DaggerfallScenePlacedBlock placed,
        DaggerfallSceneMeshes meshes, CancellationToken cancellationToken)
    {
        var editorMeshes = new DaggerfallSceneMesh?[placed.Block.Objects.Count];
        foreach (var entry in placed.Block.Objects)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (placed.IsEditorModel(entry) && entry.Object.Model is { } model &&
                placed.Block.ModelId(model, out _) is { } id)
            {
                editorMeshes[entry.Ordinal] = meshes.Resolve(id);
            }
        }

        return editorMeshes;
    }

    private static ModelDocument Restate(ModelSourceItem item, ModelReadContext context, DaggerfallSceneInputs inputs,
        ModelCompositionResult composed, IReadOnlyList<DaggerfallSceneResolvedBlock> resolved,
        IReadOnlyList<DaggerfallSceneMesh> meshes, IReadOnlyList<DaggerfallSceneFlat> flats,
        IReadOnlyList<SceneNativeState> sceneRows, IReadOnlyList<SceneDiagnostic> extraDiagnostics,
        DaggerfallFlatsConfigLookup flatsConfig, CancellationToken cancellationToken)
    {
        var culture = CultureInfo.InvariantCulture;
        var scene = composed.Document;
        var firstMaps = DaggerfallSceneComposition.FirstMaps(composed);
        var native = new List<SceneNativeState>(scene.NativeStates);
        var placedDiagnostics = new List<(string Owner, SceneDiagnostic Diagnostic)>();
        var placementCounts = new Dictionary<DaggerfallSceneMesh, int>(ReferenceEqualityComparer.Instance);
        var editorPlacementCounts = new Dictionary<DaggerfallSceneMesh, int>(ReferenceEqualityComparer.Instance);
        foreach (var block in resolved)
        {
            foreach (var entry in block.Placed.Block.Objects)
            {
                if (block.Meshes[entry.Ordinal] is { } mesh)
                {
                    placementCounts[mesh] = placementCounts.GetValueOrDefault(mesh) + 1;
                }

                if (block.EditorMesh(entry.Ordinal) is { } editorMesh)
                {
                    editorPlacementCounts[editorMesh] = editorPlacementCounts.GetValueOrDefault(editorMesh) + 1;
                }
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
                ["editorPlacements"] = editorPlacementCounts.GetValueOrDefault(mesh),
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

        native.AddRange(sceneRows);
        var blockSlots = new Dictionary<DaggerfallSceneBlock, List<int>>(ReferenceEqualityComparer.Instance);
        foreach (var block in resolved)
        {
            if (!blockSlots.TryGetValue(block.Placed.Block, out var slots))
            {
                slots = [];
                blockSlots.Add(block.Placed.Block, slots);
            }

            if (block.Placed.Slot is { } slot)
            {
                slots.Add(slot);
            }
        }

        foreach (var (block, slots) in blockSlots)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var occurrence = inputs.BlockOccurrences.TryGetValue(block, out var owner) ? owner : item;
            native.Add(DaggerfallSceneNativeState.Block(block, occurrence.Reference, slots, context.NativeDetail));
        }

        foreach (var block in resolved)
        {
            cancellationToken.ThrowIfCancellationRequested();
            native.Add(DaggerfallSceneNativeState.Placements(block));
            native.Add(DaggerfallSceneNativeState.Flats(block));
            native.Add(DaggerfallSceneNativeState.Markers(block, inputs.Serials));
            if (DaggerfallSceneNativeState.Persons(block, flatsConfig) is { } persons)
            {
                native.Add(persons);
            }

            native.Add(DaggerfallSceneNativeState.Lights(block));
            native.Add(DaggerfallSceneNativeState.Actions(block));
        }

        native.Add(DaggerfallSceneNativeState.Meshes(meshRows, inputs.TextureVariants));

        var sceneDiagnostics = SceneDiagnostics(resolved, flats, scene, inputs.Serials, flatsConfig, culture);
        sceneDiagnostics.InsertRange(0, extraDiagnostics);
        var diagnostics = new List<SceneDiagnostic>(scene.Diagnostics);
        if (diagnostics.Count + placedDiagnostics.Count + sceneDiagnostics.Count + 1 <= ModelDocument.MaximumDiagnostics)
        {
            diagnostics.AddRange(placedDiagnostics.Select(static entry => entry.Diagnostic));
        }
        else
        {
            foreach (var group in placedDiagnostics.GroupBy(static entry => entry.Diagnostic.Code, StringComparer.Ordinal))
            {
                var owners = group.Select(static entry => entry.Owner).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                diagnostics.Add(new SceneDiagnostic(group.Key, DocumentText.Raw(string.Create(culture,
                    $"raised by {owners.Count} placed document(s): {string.Join(", ", owners.Take(16))}" +
                    $"{(owners.Count > 16 ? ", ..." : string.Empty)} (aggregated; read a mesh alone with mesh info for its message)")),
                    group.Max(static entry => entry.Diagnostic.Severity)));
            }

            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.MeshDiagnosticsAggregated,
                string.Create(culture,
                    $"{placedDiagnostics.Count} diagnostics of the placed documents are aggregated by code to stay inside the " +
                    $"document's {ModelDocument.MaximumDiagnostics}-diagnostic bound")));
        }

        diagnostics.AddRange(sceneDiagnostics);

        // Every include set is empty but the editor set, which holds the models FALL.EXE does not keep (owner ruling
        // 2026-10-14, DaggerfallSceneBlock.EditorLayerSet); the TEXTURE.199 markers are native rows, not nodes
        // (DaggerfallRdbMarkers).
        var editorIdentities = DaggerfallSceneComposition.EditorPlacements(resolved)
            .Select(static placement => placement.Identity).ToHashSet(StringComparer.Ordinal);
        var editorMembers = DaggerfallSceneComposition.HelperRoots(composed, editorIdentities);
        var layerSets = SceneLayerKinds.CreateLayerSets(kind =>
            string.Equals(kind, SceneLayerKinds.Editor, StringComparison.Ordinal) ? editorMembers : []);
        return new ModelDocument(inputs.FormatId, scene.Name, scene.Scenes, scene.Nodes, scene.Meshes,
            materials: scene.Materials, images: scene.Images, samplers: scene.Samplers, animations: scene.Animations,
            defaultSceneIndex: scene.DefaultSceneIndex, sourceIdentity: item.Reference.ToString(),
            extrasJson: scene.ExtrasJson, skins: scene.Skins, diagnostics: diagnostics, units: DaggerfallSceneUnits.Units,
            sourceBasis: DaggerfallSceneUnits.Basis, nativeStates: native,
            layerSets: scene.LayerSets.Concat(layerSets), palettes: scene.Palettes, cameras: scene.Cameras)
        {
            SourceProvenance = new SceneSourceProvenance(item.Reference.Path, inputs.Sha256),
            ReflectedFaces = scene.ReflectedFaces
        };
    }

    private static List<SceneDiagnostic> SceneDiagnostics(IReadOnlyList<DaggerfallSceneResolvedBlock> resolved,
        IReadOnlyList<DaggerfallSceneFlat> flats, ModelDocument scene, DaggerfallDungeonSerials? serials,
        DaggerfallFlatsConfigLookup flatsConfig, CultureInfo culture)
    {
        var diagnostics = new List<SceneDiagnostic>();
        var slotFailures = 0;
        var unresolvedMeshes = new List<DaggerfallSceneMesh>();
        var unresolvedMeshPlacements = 0;
        var unresolvedFlatPlacements = 0;
        var placedFlats = 0;
        var scaledFlats = 0;
        var lights = 0;
        var actions = 0;
        var unloadedModels = 0;
        var unloadedFlats = 0;
        var unloadedLights = 0;
        var unloadedBlocks = new List<string>();
        var deletedModels = 0;
        var deletedSlots = new List<string>();
        var unloadedInEditor = 0;
        var deletedInEditor = 0;
        var editorSlotFailures = 0;
        var editorSlotReasons = new List<string>();
        var editorUnresolvedPlacements = 0;
        foreach (var block in resolved)
        {
            foreach (var entry in block.Placed.Block.Objects)
            {
                var value = entry.Object;
                if (value.Light is not null)
                {
                    lights++;
                }

                // A model FALL.EXE does not keep is placed in the editor layer set once its mesh resolves; one that is not
                // counts with the kept models' failures, so a missing mesh is reported, never silently absent.
                if (block.Placed.IsEditorModel(entry))
                {
                    if (block.IsPlacedInEditorLayer(entry.Ordinal))
                    {
                        if (block.Placed.Block.IsLoaded(entry))
                        {
                            deletedInEditor++;
                        }
                        else
                        {
                            unloadedInEditor++;
                        }
                    }
                    else if (block.EditorMesh(entry.Ordinal) is { } editorMesh)
                    {
                        editorUnresolvedPlacements++;
                        unresolvedMeshPlacements++;
                        if (!unresolvedMeshes.Contains(editorMesh))
                        {
                            unresolvedMeshes.Add(editorMesh);
                        }
                    }
                    else
                    {
                        editorSlotFailures++;
                        slotFailures++;
                        if (block.EditorFailure(entry) is { } failure)
                        {
                            editorSlotReasons.Add(failure);
                        }
                    }
                }

                // A marker's byte +0xA is its creature payload's +0x24 (DaggerfallRdbMarkers.RoleEvidence) and a person's
                // 0x1D marks the person (DaggerfallPersonFlats): neither is an action.
                if (value.Model?.Action is not null || (value.Flat is { } flatAction && flatAction.Action != 0 &&
                                                        !DaggerfallRdbMarkers.IsMarker(flatAction) &&
                                                        !DaggerfallPersonFlats.IsRdbPerson(flatAction)))
                {
                    actions++;
                }

                if (!block.Placed.Block.IsLoaded(entry))
                {
                    if (value.Model is not null)
                    {
                        unloadedModels++;
                    }
                    else if (value.Flat is not null)
                    {
                        unloadedFlats++;
                    }
                    else
                    {
                        unloadedLights++;
                    }

                    if (!unloadedBlocks.Contains(block.Placed.Block.Name))
                    {
                        unloadedBlocks.Add(block.Placed.Block.Name);
                    }

                    continue;
                }

                if (block.Placed.IsDeleted(entry))
                {
                    deletedModels++;
                    var placed = block.Placed;
                    var label = string.Create(culture,
                        $"{placed.Block.Name} (slot {placed.Slot}, grid ({placed.GridX}, {placed.GridZ}))");
                    if (!deletedSlots.Contains(label))
                    {
                        deletedSlots.Add(label);
                    }

                    continue;
                }

                if (value.Model is not null)
                {
                    if (block.Meshes[entry.Ordinal] is not { } mesh)
                    {
                        slotFailures++;
                    }
                    else if (!mesh.IsResolved)
                    {
                        unresolvedMeshPlacements++;
                        if (!unresolvedMeshes.Contains(mesh))
                        {
                            unresolvedMeshes.Add(mesh);
                        }
                    }
                }
                else if (value.Flat is { } flatValue && !DaggerfallRdbMarkers.IsMarker(flatValue))
                {
                    if (block.Flats[entry.Ordinal] is { IsResolved: true } flat)
                    {
                        placedFlats++;
                        if (flat.ScaleX != 0)
                        {
                            scaledFlats++;
                        }
                    }
                    else
                    {
                        unresolvedFlatPlacements++;
                    }
                }
            }
        }

        if (slotFailures > 0)
        {
            var reasons = resolved.SelectMany(static block => block.SlotReasons).OfType<string>().Concat(editorSlotReasons)
                .Distinct(StringComparer.Ordinal).Take(8);
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.SlotUnresolved, string.Create(culture,
                $"{slotFailures} model object(s){EditorShare(editorSlotFailures, culture)} name a reference slot that " +
                $"holds no numbered ARCH3D id and are kept in {DaggerfallSceneNativeState.PlacementsKind} only: " +
                $"{string.Join("; ", reasons)}")));
        }

        if (unresolvedMeshPlacements > 0)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.MeshUnresolved, string.Create(culture,
                $"{unresolvedMeshPlacements} model placement(s){EditorShare(editorUnresolvedPlacements, culture)} of " +
                $"{unresolvedMeshes.Count} ARCH3D id(s) resolve to no placeable mesh and are kept in " +
                $"{DaggerfallSceneNativeState.PlacementsKind} only: " +
                $"{string.Join("; ", unresolvedMeshes.Take(16).Select(static mesh => mesh.RequestedName + " (" + mesh.Reason + ")"))}" +
                $"{(unresolvedMeshes.Count > 16 ? "; ..." : string.Empty)}")));
        }

        if (unresolvedFlatPlacements > 0)
        {
            var names = flats.Where(static flat => !flat.IsResolved).ToList();
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.FlatUnresolved, string.Create(culture,
                $"{unresolvedFlatPlacements} flat(s) name a sprite that resolves to nothing: " +
                $"{string.Join("; ", names.Take(16).Select(static flat => flat.Name + " (" + flat.Reason + ")"))}")));
        }

        var unloaded = unloadedModels + unloadedFlats + unloadedLights;
        if (unloaded > 0)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.UnloadedObjects, string.Create(
                culture,
                $"{unloaded} object(s) ({unloadedModels} model(s), {unloadedFlats} flat(s), {unloadedLights} light(s)) of " +
                $"{unloadedBlocks.Count} block(s) ({string.Join(", ", unloadedBlocks.Take(16))}" +
                $"{(unloadedBlocks.Count > 16 ? ", ..." : string.Empty)}) sit in object lists FALL.EXE never loads; they " +
                $"are kept as native rows with the reason and not drawn by default, {unloadedInEditor} of the " +
                $"{unloadedModels} model(s) among them placed in the default-off {DaggerfallSceneBlock.EditorLayerSet} " +
                $"layer set (possibly cut content, an open question): {DaggerfallSceneBlock.LoadedListsEvidence}")));
        }

        if (deletedModels > 0)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.GridDeletedModels, string.Create(
                culture,
                $"{deletedModels} model(s) in {deletedSlots.Count} block slot(s) off the dungeon's grid origin " +
                $"({string.Join(", ", deletedSlots.Take(16))}{(deletedSlots.Count > 16 ? ", ..." : string.Empty)}) name " +
                $"a reference slot whose first {DaggerfallSceneBlock.SlotClassCharacters} characters read " +
                $"{DaggerfallSceneBlock.GridDeletedClass703} or {DaggerfallSceneBlock.GridDeletedClass704}; FALL.EXE " +
                $"creates them and deletes them again, so they are kept as native rows with the reason, {deletedInEditor} " +
                $"of them placed only in the default-off {DaggerfallSceneBlock.EditorLayerSet} layer set: " +
                $"{DaggerfallSceneBlock.GridDeletionEvidence}")));
        }

        var wrapped = flats.Where(static flat => DaggerfallSceneFlats.FactorWraps(flat.ScaleX)).ToList();
        if (wrapped.Count > 0)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.FlatScaleWrapped, string.Create(
                culture,
                $"{wrapped.Count} flat sprite(s) carry a scale word for which 256 + scale is not positive, so FALL.EXE's " +
                $"16-bit factor (256 + scale) & 0xFFFF applies as the engine computes it (no retail record does this): " +
                $"{string.Join("; ", wrapped.Take(16).Select(static flat => DaggerfallSceneFlats.WrapNote(flat)))}" +
                $"{(wrapped.Count > 16 ? "; ..." : string.Empty)}")));
        }

        if (placedFlats > 0)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.FlatPresentation, string.Create(
                culture,
                $"{placedFlats} flat(s) are billboard quads drawn as FALL.EXE draws them: {DaggerfallSceneFlats.SizeRule} " +
                $"({scaledFlats} carry a non-zero scale); anchor {DaggerfallSceneFlats.AnchorRule}; facing " +
                $"{DaggerfallSceneFlats.FacingEvidence}; {DaggerfallSceneFlats.TransparencyEvidence}; still approximate: the " +
                $"GLB writer keeps the rest pose (Degraded), the engine animates multi-frame records where the quad shows " +
                $"frame 0, and the engine's light level is not modeled (TEXTURE.{DaggerfallSceneFlats.FullBrightArchive} " +
                $"excepted, drawn full bright)")));
        }

        if (MarkerDiagnostic(resolved, serials, culture) is { } markers)
        {
            diagnostics.Add(markers);
        }

        if (PersonDiagnostic(resolved, flatsConfig, culture) is { } persons)
        {
            diagnostics.Add(persons);
        }

        var frame0 = flats.Where(static flat => flat.IsFrame0).Select(static flat => flat.Name).ToList();
        if (frame0.Count > 0)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.FlatFrame0, string.Create(culture,
                $"{frame0.Count} flat sprite(s) hold more than frame 0 and show frame 0 (derivation " +
                $"{XnGineModelTextures.Frame0Recipe}, Degraded in both writers): {string.Join(", ", frame0.Take(16))}")));
        }

        if (lights > 0)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.LightsNative, string.Create(culture,
                $"{lights} light(s) are kept as native rows ({DaggerfallSceneNativeState.LightsKind}: position, radius, two " +
                $"undecoded words) until Shared's SceneLight (SA-L1); none is drawn")));
        }

        if (actions > 0)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.ActionsNative, string.Create(culture,
                $"{actions} object(s) carry an action (a model's chained action record, or a flat's action byte); they are " +
                $"kept as native rows ({DaggerfallSceneNativeState.ActionsKind}, {DaggerfallSceneNativeState.FlatsKind}) " +
                $"until Shared's SceneMarker (SA-L2); nothing moves in the exported rest pose")));
        }

        var distinctImages = scene.Images.Select(static image => image.Source?.Original?.Sha256)
            .Distinct(StringComparer.Ordinal).Count();
        if (distinctImages < scene.Images.Count)
        {
            diagnostics.Add(new SceneDiagnostic(DaggerfallSceneDiagnostics.ImagesPerMesh,
                DocumentText.Raw(string.Create(culture,
                $"{scene.Images.Count} image rows carry {distinctImages} distinct originals: an image used by several " +
                $"placed meshes is carried once per mesh document (the composer shares resources per document); each " +
                $"draws identically")), SceneDiagnosticSeverity.Information));
        }

        return diagnostics;
    }

    /// <summary>
    ///     The share of an unresolved count that belongs to models FALL.EXE does not keep, whose placement the default-off
    ///     editor layer set misses (<see cref="DaggerfallSceneResolvedBlock.EditorFailure" />): empty when there are none.
    /// </summary>
    private static string EditorShare(int count, CultureInfo culture)
    {
        return count == 0
            ? string.Empty
            : string.Create(culture,
                $" ({count} of them models FALL.EXE does not keep, missing from the default-off " +
                $"{DaggerfallSceneBlock.EditorLayerSet} layer set)");
    }

    /// <summary>
    ///     The TEXTURE.199 marker diagnostic (<see cref="DaggerfallRdbMarkers" />): how many loaded markers the scene keeps as
    ///     rows, by role, how many record-10 flats FALL.EXE creates no object for, how many start markers of a block read
    ///     alone it keeps, and whether their serials are known; null when the scene holds no TEXTURE.199 flat.
    /// </summary>
    private static SceneDiagnostic? MarkerDiagnostic(IReadOnlyList<DaggerfallSceneResolvedBlock> resolved,
        DaggerfallDungeonSerials? serials, CultureInfo culture)
    {
        var roles = new SortedDictionary<DaggerfallRdbMarkerRole, int>();
        var notCreated = 0;
        var aloneStarts = 0;
        foreach (var block in resolved)
        {
            foreach (var entry in block.Placed.Block.Objects)
            {
                if (entry.Object.Flat is not { } flat || !DaggerfallRdbMarkers.IsMarker(flat) ||
                    !block.Placed.Block.IsLoaded(entry))
                {
                    continue;
                }

                var created = DaggerfallRdbMarkers.IsCreated(block.Placed, flat);
                if (created is false)
                {
                    notCreated++;
                    continue;
                }

                aloneStarts += created is null ? 1 : 0;
                var role = DaggerfallRdbMarkers.RoleOf(flat.TextureRecord);
                roles[role] = roles.GetValueOrDefault(role) + 1;
            }
        }

        var markers = roles.Values.Sum();
        if (markers + notCreated == 0)
        {
            return null;
        }

        var tally = string.Join(", ", roles.Select(static pair =>
            string.Create(CultureInfo.InvariantCulture, $"{pair.Value} {DaggerfallRdbMarkers.Name(pair.Key)}")));
        var serialText = serials switch
        {
            null => "a block read alone has no serials (the root serial and the counters are the dungeon's)",
            { IsKnown: true } => "each with the serial FALL.EXE gives it (" + DaggerfallDungeonSerials.RuleId + ")",
            _ => "their serials are not given: " + serials.Reason
        };
        return DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.EditorFlats, string.Create(culture,
            $"{markers} TEXTURE.199 marker flat(s) ({tally}) are kept in {DaggerfallSceneNativeState.MarkersKind} with " +
            $"their roles and positions and drawn as nothing, as FALL.EXE draws its kind-0x22 markers only while the " +
            $"marker option or the automap sets [0x1A5C25] ({DaggerfallRdbMarkers.RuleId}); {serialText}; {notCreated} " +
            $"record-10 flat(s) outside the dungeon's start slot create no object at all and keep only their flats row; " +
            $"{aloneStarts} start marker(s) of a block read alone are kept as markers ({DaggerfallRdbMarkers.AloneStartNote}); " +
            $"the scene shows the load state: at run time records 15 and 16 become monsters, record 19 a drawn treasure " +
            $"pile and record 20 a TEXTURE.206 record that stays a marker; {DaggerfallRdbMarkers.Evidence}"));
    }

    /// <summary>
    ///     The person diagnostic (<see cref="DaggerfallPersonFlats" />, B5): how many loaded person flats the scene draws as
    ///     their flats' billboards and how many FLATS.CFG's gate would hide; null when the scene holds no loaded person.
    /// </summary>
    private static SceneDiagnostic? PersonDiagnostic(IReadOnlyList<DaggerfallSceneResolvedBlock> resolved,
        DaggerfallFlatsConfigLookup flatsConfig, CultureInfo culture)
    {
        var gates = new SortedDictionary<DaggerfallPersonGate, int>();
        var persons = 0;
        var drawn = 0;
        foreach (var block in resolved)
        {
            foreach (var entry in block.Placed.Block.Objects)
            {
                if (entry.Object.Flat is not { } flat || !DaggerfallPersonFlats.IsRdbPerson(flat) ||
                    !block.Placed.Block.IsLoaded(entry))
                {
                    continue;
                }

                persons++;
                drawn += block.Flats[entry.Ordinal] is { IsResolved: true } ? 1 : 0;
                var gate = DaggerfallPersonFlats.Gate(flatsConfig, flat.TextureArchive, flat.TextureRecord);
                gates[gate] = gates.GetValueOrDefault(gate) + 1;
            }
        }

        if (persons == 0)
        {
            return null;
        }

        var unknown = gates.GetValueOrDefault(DaggerfallPersonGate.Unknown) > 0
            ? string.Create(culture,
                $"; FLATS.CFG was not read ({flatsConfig.Reason}), so whether the gate would hide " +
                $"{gates[DaggerfallPersonGate.Unknown]} of them is not known")
            : string.Empty;
        return DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.Persons, string.Create(culture,
            $"{persons} flat(s) outside TEXTURE.199 carry byte +0xA = 0x1D, so FALL.EXE makes each a kind-8 person " +
            $"(sub_845f1) drawn like every RDB flat; the scene shows {DaggerfallPersonFlats.DefaultState}, so {drawn} are " +
            $"drawn as their flats' billboards; {gates.GetValueOrDefault(DaggerfallPersonGate.Parental)} carry FLATS.CFG's " +
            $"'?' flag and are hidden when DAGGER.GRD exists or when the dungeon is built while a save loads, which the " +
            $"scene does not show; {gates.GetValueOrDefault(DaggerfallPersonGate.Unlisted)} have a texture FLATS.CFG does " +
            $"not list, for which the gate reads byte 6 of linear address 0 (never hidden under DOSBox-X){unknown} " +
            $"(retail, the 187 blocks read alone: 79 persons, 3 '?' and 39 unlisted); kept in " +
            $"{DaggerfallSceneNativeState.PersonsKind} ({DaggerfallPersonFlats.RuleId})"));
    }
}
