using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The read of an RMB exterior scene once its blocks are placed (cut-2 SCENE-3D plan, slice S4), a block read alone or
///     a location's cells: the fail-closed pre-pass count, every model's mesh resolved once per distinct ARCH3D id through
///     the RDB scene's mesh resolver (<see cref="DaggerfallSceneMeshes" />), every drawn flat resolved once per distinct
///     sprite through the RDB scene's flat builder, the block's own and the scenery in its RMB block style and the
///     sub-blocks' in its RMB sub-block style (<see cref="DaggerfallSceneFlats" />, <see cref="DaggerfallSceneFlatStyle" />),
///     the ground built once for the scene (<see cref="DaggerfallRmbSceneGround" />), the composition through Shared's
///     <c>ModelSceneComposer</c> with the transforms of <see cref="DaggerfallRmbSceneUnits" />, and the document re-stated
///     under the reader's format id with the scene's native rows, diagnostics and include layer sets, as the RDB scene
///     re-states its own (<see cref="DaggerfallSceneReading" />).
/// </summary>
/// <remarks>
///     <para>
///         Placements, in block order then object order (<see cref="DaggerfallRmbSceneBlock.Objects" />): each sub-block's
///         exterior models (<see cref="DaggerfallRmbSceneUnits.SubBlockModelMatrix" />) and drawn exterior flats
///         (<see cref="DaggerfallRmbSceneUnits.SubBlockFlatMatrix" />), the block's own models
///         (<see cref="DaggerfallRmbSceneUnits.MiscModelMatrix" />) and drawn flats
///         (<see cref="DaggerfallRmbSceneUnits.MiscFlatMatrix" />), identities <see cref="DaggerfallRmbScenePlacedBlock.Identity" />,
///         then the block's scenery flats (<see cref="DaggerfallRmbSceneUnits.SceneryMatrix" /> at the map vertex the stamp
///         writes each to, one row south on a block whose ground is shifted, identities <c>scenery:&lt;cell&gt;</c>); after
///         every block, the ground document at identity (<c>ground</c>), whose nodes carry each block's grid offset. What
///         FALL.EXE does with each flat in its default state decides whether it is drawn
///         (<see cref="DaggerfallRmbSceneFlatPlan" />, RE-31): TEXTURE.199 editor markers are kept in the markers row
///         (<see cref="DaggerfallRmbSceneNativeState.MarkersKind" />), never billboarded; a skipped texture word keeps its
///         native row. A block flat with a faction word is the person object FALL.EXE makes of it (B5,
///         <see cref="DaggerfallPersonFlats" />), drawn as the flat's billboard and kept in the persons row
///         (<see cref="DaggerfallRmbSceneNativeState.PersonsKind" />) with what FLATS.CFG's gate would do, for which the
///         scene reads FLATS.CFG once, only when it holds a person. The interior sets and the automap stay in the block
///         row.
///     </para>
///     <para>
///         The climate set (<see cref="DaggerfallRmbSceneInputs.Climate" />) gives the ground set, the scenery's nature set,
///         the nature remap of the block's own flats and the meshes' texture context (B5: an exterior of the climate's digit
///         under the weather option, <see cref="DaggerfallRmbSceneModelReader.TextureVariants" />, so the meshes draw the
///         sets FALL.EXE's sub_145CD picks); the scene states it in its presentation row
///         (<see cref="DaggerfallRmbSceneNativeState.PresentationKind" />), with the engine state it shows (by day, marker
///         option off).
///     </para>
///     <para>
///         A block that places nothing (retail: 22 blocks with no sub-block, model or flat, only ground and scenery) is
///         read, not declined: its ground and scenery are placed and a diagnostic says it places no model or flat
///         (<see cref="DaggerfallRmbSceneDiagnostics.NothingPlaced" />), so <c>scene info</c> and a world viewer see the
///         block. Lights do not exist in an RMB; actions neither. An objects-only read
///         (<see cref="DaggerfallRmbSceneInputs.ObjectsOnly" />, a Daggerfall wilderness's city blocks) builds no ground and
///         resolves no scenery cell, so it places neither, its <c>scene.terrain</c> set is empty and its ground diagnostic
///         says the wilderness terrain draws both.
///     </para>
///     <para>
///         The document: the composition under the reader's format id and the scene's name, the RMB units
///         (<see cref="DaggerfallRmbSceneUnits.Units" />) and the XnGine basis, the source's path and SHA-256 as provenance,
///         the six conventional layer sets (<see cref="SceneLayerKinds" />: <c>scene.terrain</c> holds the helper
///         roots of the ground and the scenery flats, as the Redguard scene's terrain; the other four include sets are
///         empty, the markers being a native row, not nodes, and so is the default-on <c>scene.ceilings</c>, the ceilings
///         being part of the placed meshes), each distinct placed document's native rows and diagnostics once (re-targeted
///         through its first placement), and the scene's own rows (<see cref="DaggerfallRmbSceneNativeState" />) and
///         diagnostics. No reflected-face rule is declared: every placement is a rotation in the scene's proper frame
///         (<see cref="DaggerfallRmbSceneUnits.FrameEvidence" />). Inspection decodes no pixel.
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
        var prePass = DaggerfallRmbSceneMemory.Count(inputs.Placed, inputs.BlocksAreTheSource, inputs.Climate,
            cancellationToken);
        var variants = DaggerfallRmbSceneModelReader.TextureVariants(inputs.Climate, context.AppOptions);
        var meshes = new DaggerfallSceneMeshes(item, context, codec,
            "placed by the Daggerfall RMB exterior scene " + inputs.Name + " (RMB blocks place Daggerfall's ARCH3D meshes)",
            variants, cancellationToken);
        var stores = new DaggerfallRmbSceneFlatStores(item, context, codec, prePass, cancellationToken);
        var ground = inputs.ObjectsOnly
            ? DaggerfallRmbSceneGroundResult.None
            : DaggerfallRmbSceneGround.Build(item, context, codec, inputs.Climate, inputs.Placed, cancellationToken);
        var resolved = new List<DaggerfallRmbSceneResolvedBlock>(inputs.Placed.Count);
        foreach (var placed in inputs.Placed)
        {
            cancellationToken.ThrowIfCancellationRequested();
            resolved.Add(Resolve(placed, inputs.Climate, meshes, stores, ground, inputs.ObjectsOnly, cancellationToken));
        }

        var placements = Placements(resolved, ground, out var terrainIdentities);
        if (placements.Count > ModelSceneComposer.MaximumPlacements)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"'{inputs.Name}': {placements.Count} placed models, flats and ground exceed the composer's " +
                $"{ModelSceneComposer.MaximumPlacements} placements."));
        }

        var composed = ModelSceneComposer.Compose(inputs.Name, placements, DaggerfallRmbSceneUnits.Units,
            DaggerfallSceneUnits.Basis, item.Reference.ToString(), cancellationToken);
        var flatsConfig = resolved.Any(static block => block.FlatPlans.Any(static plan =>
            plan?.Role == DaggerfallRmbSceneFlatRole.Person))
            ? DaggerfallPersonFlats.ReadConfig(item, context, cancellationToken)
            : DaggerfallFlatsConfigLookup.NotNeeded;
        var rows = new DaggerfallRmbSceneRows(context, inputs, sceneRows, terrainIdentities, ground, flatsConfig,
            variants);
        var document = Restate(composed, resolved, meshes.Resolved, stores.Resolved, rows, extraDiagnostics,
            cancellationToken);
        return (document, resolved);
    }

    /// <summary>
    ///     Resolves every object and scenery cell of one placed block through the scene-wide resolvers (no scenery cell in an
    ///     objects-only read, whose scenery the wilderness terrain draws).
    /// </summary>
    private static DaggerfallRmbSceneResolvedBlock Resolve(DaggerfallRmbScenePlacedBlock placed,
        DaggerfallRmbClimate climate, DaggerfallSceneMeshes meshes, DaggerfallRmbSceneFlatStores stores,
        DaggerfallRmbSceneGroundResult ground, bool objectsOnly, CancellationToken cancellationToken)
    {
        var count = placed.Block.Objects.Count;
        var objectMeshes = new DaggerfallSceneMesh?[count];
        var objectFlats = new DaggerfallSceneFlat?[count];
        var plans = new DaggerfallRmbSceneFlatPlan?[count];
        foreach (var entry in placed.Block.Objects)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry.Model is { } model)
            {
                objectMeshes[entry.Ordinal] = meshes.Resolve(model.ModelId);
                continue;
            }

            var plan = DaggerfallRmbSceneFlatPlan.Of(entry, climate);
            plans[entry.Ordinal] = plan;
            if (plan is { IsDrawn: true })
            {
                objectFlats[entry.Ordinal] = stores.Resolve(entry.Kind, plan.Archive, plan.Record);
            }
        }

        var scenery = new List<DaggerfallRmbSceneScenery>();
        var cells = placed.Block.Block.GroundScenery;
        var sceneryCells = objectsOnly ? 0 : cells.Count;
        for (var index = 0; index < sceneryCells; index++)
        {
            var raw = cells[index].Raw;
            var vertex = DaggerfallRmbSceneGround.StampedVertex(index, placed.GroundShifted);
            if (vertex >= 0 && DaggerfallRmbSceneGround.IsScenery(raw))
            {
                var record = DaggerfallRmbSceneGround.SceneryRecord(raw);
                scenery.Add(new DaggerfallRmbSceneScenery(index, vertex, raw, climate.NatureArchive, record,
                    stores.ResolveScenery(climate.NatureArchive, record)));
            }
        }

        var drawable = DaggerfallRmbSceneGround.DrawnTileCount(placed.Block.Block, placed.GroundShifted) > 0;
        var drawn = ground.Draws(placed);
        return new DaggerfallRmbSceneResolvedBlock(placed, objectMeshes, objectFlats, plans, scenery, drawn,
            drawable && !drawn ? ground.Reason : null);
    }

    /// <summary>The placements of every placed object, scenery flat and the ground, and the terrain layer's identities.</summary>
    private static List<ModelScenePlacement> Placements(List<DaggerfallRmbSceneResolvedBlock> blocks,
        DaggerfallRmbSceneGroundResult ground, out HashSet<string> terrainIdentities)
    {
        var placements = new List<ModelScenePlacement>();
        var terrain = new HashSet<string>(StringComparer.Ordinal);
        foreach (var block in blocks)
        {
            var placed = block.Placed;
            foreach (var entry in placed.Block.Objects)
            {
                var identity = placed.Identity(entry);
                var sub = placed.Block.SubBlockOf(entry);
                if (entry.Model is { } model && block.Meshes[entry.Ordinal] is { Placement: { } mesh })
                {
                    var transform = sub is not null
                        ? DaggerfallRmbSceneUnits.SubBlockModelMatrix(sub, model, placed.Column, placed.Row)
                        : DaggerfallRmbSceneUnits.MiscModelMatrix(model, placed.Column, placed.Row);
                    placements.Add(new ModelScenePlacement(identity, mesh, transform));
                }
                else if (entry.Flat is { } flat && block.Flats[entry.Ordinal] is { Placement: { } quad })
                {
                    var transform = sub is not null
                        ? DaggerfallRmbSceneUnits.SubBlockFlatMatrix(sub, flat, placed.Column, placed.Row)
                        : DaggerfallRmbSceneUnits.MiscFlatMatrix(flat, placed.Column, placed.Row);
                    placements.Add(new ModelScenePlacement(identity, quad, transform));
                }
            }

            foreach (var scenery in block.Scenery.Where(static candidate => candidate.Sprite.IsResolved))
            {
                var identity = block.Identity(scenery);
                placements.Add(new ModelScenePlacement(identity, scenery.Sprite.Placement!,
                    DaggerfallRmbSceneUnits.SceneryMatrix(scenery.Vertex, placed.Column, placed.Row)));
                terrain.Add(identity);
            }
        }

        if (ground.Placement is { } groundDocument)
        {
            placements.Add(new ModelScenePlacement(DaggerfallRmbSceneGround.PlacementIdentity, groundDocument,
                Matrix4x4.Identity));
            terrain.Add(DaggerfallRmbSceneGround.PlacementIdentity);
        }

        terrainIdentities = terrain;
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

        if (rows.Ground is { Document: { } groundDocument, Placement: { } groundPlacement } &&
            firstMaps.TryGetValue(groundPlacement, out var groundMap))
        {
            foreach (var state in groundDocument.NativeStates)
            {
                native.Add(DaggerfallSceneNativeState.Retarget(state, groundMap.Map(state.Target)));
            }

            placedDiagnostics.AddRange(groundDocument.Diagnostics.Select(static diagnostic =>
                (DaggerfallRmbSceneGround.PlacementIdentity, diagnostic)));
        }

        native.Add(DaggerfallRmbSceneNativeState.Presentation(rows.Inputs.Climate, rows.TextureVariants,
            rows.Inputs.ObjectsOnly));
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
            native.Add(DaggerfallRmbSceneNativeState.Markers(block));
            if (DaggerfallRmbSceneNativeState.Persons(block, rows.FlatsConfig) is { } persons)
            {
                native.Add(persons);
            }

            native.Add(DaggerfallRmbSceneNativeState.Scenery(block));
        }

        native.Add(DaggerfallRmbSceneNativeState.Meshes(meshRows));
        var sceneDiagnostics = DaggerfallRmbSceneReport.Diagnostics(resolved, flats, scene, rows.Ground,
            rows.Inputs.Climate, rows.FlatsConfig);
        sceneDiagnostics.InsertRange(0, extraDiagnostics);
        var diagnostics = Merge(scene.Diagnostics, placedDiagnostics, sceneDiagnostics);
        var terrainMembers = DaggerfallSceneComposition.HelperRoots(composed, rows.TerrainIdentities);
        var layerSets = SceneLayerKinds.CreateLayerSets(kind =>
            string.Equals(kind, SceneLayerKinds.Terrain, StringComparison.Ordinal) ? terrainMembers : []);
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
                diagnostics.Add(new SceneDiagnostic(group.Key, DocumentText.Raw(string.Create(culture,
                    $"raised by {owners.Count} placed document(s): {string.Join(", ", owners.Take(16))}" +
                    $"{(owners.Count > 16 ? ", ..." : string.Empty)} (aggregated; read a mesh alone with mesh info for its message)")),
                    group.Max(static entry => entry.Diagnostic.Severity)));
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
/// <param name="TerrainIdentities">The identities of the ground's and the scenery flats' placements.</param>
/// <param name="Ground">The scene's ground.</param>
/// <param name="FlatsConfig">The FLATS.CFG the scene's persons were looked up in (B5), or why it was not read.</param>
/// <param name="TextureVariants">The texture context the scene's meshes were read in (B5).</param>
internal sealed record DaggerfallRmbSceneRows(
    ModelReadContext Context,
    DaggerfallRmbSceneInputs Inputs,
    IReadOnlyList<SceneNativeState> SceneRows,
    IReadOnlySet<string> TerrainIdentities,
    DaggerfallRmbSceneGroundResult Ground,
    DaggerfallFlatsConfigLookup FlatsConfig,
    DaggerfallTextureVariants TextureVariants);
