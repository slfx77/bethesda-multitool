using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Xngine;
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
///         extras, the five default-off include layer sets (<see cref="SceneLayerKinds" />: <c>scene.editor</c> holds the
///         helper roots of the editor flats' placements, the other four are empty, lights and actions staying native rows
///         until SA-L1 and SA-L2), each distinct placed document's native rows and diagnostics once (re-targeted through its
///         first placement), and the scene's own rows (<see cref="DaggerfallSceneNativeState" />) and diagnostics
///         (<see cref="DaggerfallSceneDiagnostics" />). No reflected-face rule is declared: the placed documents declare
///         none, and nothing is reflected, every placement being a rotation in the scene's proper frame
///         (<see cref="DaggerfallSceneUnits.FrameEvidence" />).
///     </para>
///     <para>
///         An object in a list FALL.EXE never loads (<see cref="DaggerfallSceneBlock.LoadedListsRuleId" />) resolves
///         nothing and is not drawn; it keeps its native row with the reason, and the scene reports it
///         (<see cref="DaggerfallSceneDiagnostics.UnloadedObjects" />). So does a model FALL.EXE creates and deletes
///         again, a 703 or 704 reference slot in a dungeon block off the grid origin
///         (<see cref="DaggerfallSceneBlock.GridDeletionRuleId" />, <see cref="DaggerfallScenePlacedBlock.IsDeleted" />,
///         reported as <see cref="DaggerfallSceneDiagnostics.GridDeletedModels" />); a block read alone has no grid entry
///         and deletes nothing.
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
        var meshes = new DaggerfallSceneMeshes(item, inputs.Name, context, codec, cancellationToken);
        var flats = new DaggerfallSceneFlats(item, context, codec,
            prePass.DistinctFlatArchives * DaggerfallSceneMemory.TextureFileBound + DaggerfallSceneMemory.PaletteAllowance,
            cancellationToken);
        var resolved = new List<DaggerfallSceneResolvedBlock>(inputs.Placed.Count);
        foreach (var placed in inputs.Placed)
        {
            cancellationToken.ThrowIfCancellationRequested();
            resolved.Add(Resolve(placed, meshes, flats, cancellationToken));
        }

        var placements = DaggerfallSceneComposition.Placements(resolved, out var editorIdentities);
        if (placements.Count == 0)
        {
            var objects = inputs.Placed.Sum(static placed => placed.Block.Objects.Count);
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"'{inputs.Name}' places none of the {objects} objects of its {inputs.Placed.Count} placed block(s): no " +
                $"mesh or sprite resolves through the companions (ARCH3D.BSA, TEXTURE.nnn)."));
        }

        var composed = DaggerfallSceneComposition.Compose(inputs.Name, placements, item.Reference.ToString(),
            cancellationToken);
        var document = Restate(item, context, inputs, composed, resolved, meshes.Resolved, flats.Resolved,
            editorIdentities, sceneRows, extraDiagnostics, cancellationToken);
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
                // grid origin (DaggerfallSceneBlock.GridDeletionRuleId): no mesh or sprite is resolved for it, so it is
                // neither drawn nor charged; its native row carries the reason.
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
            else if (entry.Object.Flat is { } flat)
            {
                objectFlats[entry.Ordinal] = flats.Resolve(flat.TextureArchive, flat.TextureRecord);
            }
        }

        return new DaggerfallSceneResolvedBlock(placed, objectMeshes, objectFlats, reasons);
    }

    private static ModelDocument Restate(ModelSourceItem item, ModelReadContext context, DaggerfallSceneInputs inputs,
        ModelCompositionResult composed, IReadOnlyList<DaggerfallSceneResolvedBlock> resolved,
        IReadOnlyList<DaggerfallSceneMesh> meshes, IReadOnlyList<DaggerfallSceneFlat> flats,
        IReadOnlySet<string> editorIdentities, IReadOnlyList<SceneNativeState> sceneRows,
        IReadOnlyList<SceneDiagnostic> extraDiagnostics, CancellationToken cancellationToken)
    {
        var culture = CultureInfo.InvariantCulture;
        var scene = composed.Document;
        var firstMaps = DaggerfallSceneComposition.FirstMaps(composed);
        var native = new List<SceneNativeState>(scene.NativeStates);
        var placedDiagnostics = new List<(string Owner, SceneDiagnostic Diagnostic)>();
        var placementCounts = new Dictionary<DaggerfallSceneMesh, int>(ReferenceEqualityComparer.Instance);
        foreach (var block in resolved)
        {
            foreach (var entry in block.Placed.Block.Objects)
            {
                if (block.Meshes[entry.Ordinal] is { } mesh)
                {
                    placementCounts[mesh] = placementCounts.GetValueOrDefault(mesh) + 1;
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
            native.Add(DaggerfallSceneNativeState.Lights(block));
            native.Add(DaggerfallSceneNativeState.Actions(block));
        }

        native.Add(DaggerfallSceneNativeState.Meshes(meshRows));

        var sceneDiagnostics = SceneDiagnostics(resolved, flats, scene, editorIdentities.Count, culture);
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
                diagnostics.Add(DaggerfallSceneDiagnostics.Create(group.Key, string.Create(culture,
                    $"raised by {owners.Count} placed document(s): {string.Join(", ", owners.Take(16))}" +
                    $"{(owners.Count > 16 ? ", ..." : string.Empty)} (aggregated; read a mesh alone with mesh info for its message)")));
            }

            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.MeshDiagnosticsAggregated,
                string.Create(culture,
                    $"{placedDiagnostics.Count} diagnostics of the placed documents are aggregated by code to stay inside the " +
                    $"document's {ModelDocument.MaximumDiagnostics}-diagnostic bound")));
        }

        diagnostics.AddRange(sceneDiagnostics);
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
        IReadOnlyList<DaggerfallSceneFlat> flats, ModelDocument scene, int editorPlacements, CultureInfo culture)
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
        foreach (var block in resolved)
        {
            foreach (var entry in block.Placed.Block.Objects)
            {
                var value = entry.Object;
                if (value.Light is not null)
                {
                    lights++;
                }

                if (value.Model?.Action is not null || (value.Flat is { } flatAction && flatAction.Action != 0))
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
                else if (value.Flat is not null)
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
            var reasons = resolved.SelectMany(static block => block.SlotReasons).OfType<string>()
                .Distinct(StringComparer.Ordinal).Take(8);
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.SlotUnresolved, string.Create(culture,
                $"{slotFailures} model object(s) name a reference slot that holds no numbered ARCH3D id and are kept in " +
                $"{DaggerfallSceneNativeState.PlacementsKind} only: {string.Join("; ", reasons)}")));
        }

        if (unresolvedMeshPlacements > 0)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.MeshUnresolved, string.Create(culture,
                $"{unresolvedMeshPlacements} model placement(s) of {unresolvedMeshes.Count} ARCH3D id(s) resolve to no " +
                $"placeable mesh and are kept in {DaggerfallSceneNativeState.PlacementsKind} only: " +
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
                $"are kept as native rows with the reason and not drawn (possibly cut content, an open question): " +
                $"{DaggerfallSceneBlock.LoadedListsEvidence}")));
        }

        if (deletedModels > 0)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.GridDeletedModels, string.Create(
                culture,
                $"{deletedModels} model(s) in {deletedSlots.Count} block slot(s) off the dungeon's grid origin " +
                $"({string.Join(", ", deletedSlots.Take(16))}{(deletedSlots.Count > 16 ? ", ..." : string.Empty)}) name " +
                $"a reference slot whose first {DaggerfallSceneBlock.SlotClassCharacters} characters read " +
                $"{DaggerfallSceneBlock.GridDeletedClass703} or {DaggerfallSceneBlock.GridDeletedClass704}; FALL.EXE " +
                $"creates them and deletes them again, so they are kept as native rows with the reason and not drawn: " +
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

        if (editorPlacements > 0)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.EditorFlats, string.Create(culture,
                $"{editorPlacements} editor flat(s) (TEXTURE.199, whose own header names the set \" Editor Requred " +
                $"Flats\") are placed in the default-off {SceneLayerKinds.LayerId(SceneLayerKinds.Editor)} layer set; " +
                $"--include editor draws them")));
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
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.ImagesPerMesh, string.Create(culture,
                $"{scene.Images.Count} image rows carry {distinctImages} distinct originals: an image used by several " +
                $"placed meshes is carried once per mesh document (the composer shares resources per document); each " +
                $"draws identically")));
        }

        return diagnostics;
    }
}
