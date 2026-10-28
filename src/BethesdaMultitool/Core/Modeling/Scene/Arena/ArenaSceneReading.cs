using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>
///     The read both Arena scene readers share once their levels are known (cut-2 SCENE-3D plan, slice S5): every level's
///     .INF resolved once per name, each level assembled by <see cref="ArenaSceneAssembler" /> (the one voxel mesher) and
///     adapted into the document frame (<see cref="ArenaSceneGeometry" />), its slots textured through PAL.COL
///     (<see cref="ArenaSceneTextures" />), its flats drawn as camera-plane billboards (<see cref="ArenaSceneFlats" />,
///     slice B11), and the document stated with the scene's native rows, diagnostics and include layer sets.
/// </summary>
/// <remarks>
///     <para>
///         The document: one scene per level, each holding one node at identity with the level's mesh (one primitive per
///         texture slot and sub-mesh) whose children are the level's flat nodes, one billboard per flat the game draws;
///         the default scene is the reader's default level. The flats' images, materials, palette, sampler and meshes
///         follow the voxel faces' (the faces of every level are built first), so the faces keep the element indices they
///         had before the flats were drawn. Its units and basis are <see cref="ArenaSceneUnits" />'s, its provenance the
///         source's path and SHA-256. Nothing is reflected, so no reflected-face rule is declared.
///     </para>
///     <para>
///         Layer sets (<see cref="SceneLayerKinds" />): the five default-off include sets are empty (an Arena level has no
///         light, collision, editor or terrain node, and its markers, the flat markers included, stay native rows until
///         Shared's SceneMarker, SA-L2), and the default-on <c>scene.ceilings</c> lists each level's ceiling node
///         (2026-10-09). The interior ceiling the assembly builds over every voxel that is not a solid wall
///         (<see cref="ArenaSceneAssembler.HasInteriorCeiling" />) leaves the level's mesh for a mesh of its own
///         (<see cref="ArenaSceneGeometry.Primitives" />) on a node at identity named
///         <see cref="ArenaSceneGeometry.CeilingName" />, the level node's last child. The ceiling meshes and nodes follow
///         every other mesh and node, so every other element keeps its index, and a document whose levels build no ceiling
///         is what it was apart from the empty set.
///     </para>
///     <para>
///         Companions: one store per scene (<see cref="ArenaSceneMemory.SceneCompanionAllowance" />) serves the .INF
///         files, the images, the flat sprites and PAL.COL, each asked for once by its source-native basename.
///     </para>
///     <para>
///         Inspection (<see cref="ModelReadPurpose.Inspection" />) decodes no pixel: the images and flat sprites are
///         described from their headers alone and never reach the codec.
///     </para>
///     <para>
///         Palette light (adoption 7.2, <see cref="ArenaScenePaletteLight" />): when the inputs carry the world view's
///         request (<see cref="ArenaSceneInputs.Light" />) and the read is a one-level, non-inspection read, the level's
///         state is its interior's (<see cref="ArenaSceneLightMoment.Interior" />) or the exterior's moment from the
///         request; the level's faces then split by light group (<see cref="ArenaSceneGeometry.LitPrimitives" />), its
///         slots and flats take programmed materials, the environment is built, the document is checked with
///         <see cref="ScenePaletteLightValidation.CheckDocument" /> and only then published. A refusal before the build (an
///         exterior without a moment, an inspection read, several levels) reads unlit in the same pass; a failure after
///         it (a light table or PAL.COL missing, a legacy copy over its pixel budget, a check failing) reads again unlit;
///         both say why in the <see cref="ArenaScenePaletteLight.DiagnosticCode" /> diagnostic and in a
///         <see cref="ArenaScenePaletteLight.RowKind" /> row whose <c>drawn</c> is false (the Inspection reads its lighting
///         line from that row). A read without a request carries neither.
///     </para>
/// </remarks>
internal static class ArenaSceneReading
{
    /// <summary>The geometry statement every document carries once.</summary>
    public const string GeometryStatement =
        "voxel faces as ArenaSceneAssembler builds them (OpenTESArena's MapGeneration bit fields, MIT, ported, with " +
        "ACD.EXE's rules where read): walls *CEILING / 128 voxels tall (100 / 128 without one), MAP2 storeys outdoors " +
        "only, 99 units each, 1 to 4 by the 0x80 and 0x8000 bits, a closed door as the voxel's four wall faces, raised " +
        "platforms from A.EXE's tables as the game loads them, and an interior's ceiling only when it carries no MAP2; " +
        "every texture laid as ACD.EXE lays it (wall column 0 at the left edge seen from outside, edge plates mirrored " +
        "where the game mirrors them, floors and ceilings with rows west and columns south, caps with rows west and " +
        "columns north, platform sides the game's row window; a north edge plate's inner side as the game shows it from " +
        "rows south of the plate, where from the plate's own row it reads the other way); normals " +
        "Flat; textures opaque through PAL.COL as the 3D pane draws them; undefined wall and MAP2 roof textures are " +
        "replaced by opaque unlit black, an owner-approved presentation choice limited to those existing cap faces, " +
        "not a reconstruction of the game's stale texture-page contents; authored platform caps and ceilings retain " +
        "their textures; a chasm's walls are its neighbors' faces down " +
        "to the water line read from the wall texture (98 when dry), as ACD.EXE draws them, closed by one static, unlit " +
        "surface (frame 0 of WATERANI.RCI or LAVAANI.RCI, rows 36 to 72, mirrored in world space) or a flat PAL.COL 0x70 " +
        "fill where the game copies the animated frame in screen space; light levels, fog, the sky and door motion are " +
        "not modeled";

    /// <summary>
    ///     Refuses a <c>bmt.game</c> option that names another game than Arena (absent and <c>auto</c> pass): MIF maps and
    ///     RMD chunks are Arena's, so the user asserted a game the file cannot belong to.
    /// </summary>
    /// <param name="options">The read's app options.</param>
    /// <exception cref="ArgumentException">The option names another game.</exception>
    public static void RequireArena(IReadOnlyDictionary<string, string> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.TryGetValue(BethesdaModelRegistration.GameOption, out var value) ||
            string.Equals(value.Trim(), "auto", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(value.Trim(), nameof(BethesdaGame.Arena), StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        throw new ArgumentException(
            $"An Arena map or wilderness chunk is Arena's; the {BethesdaModelRegistration.GameOption} option '{value}' names another game.",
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

    /// <summary>Builds the document (see the type remarks).</summary>
    /// <param name="item">The source occurrence.</param>
    /// <param name="context">The read context.</param>
    /// <param name="codec">The pixel codec.</param>
    /// <param name="inputs">The levels and the reader's own rows.</param>
    /// <param name="cancellationToken">Cancels resolution, assembly and the rows.</param>
    /// <returns>The document and what each level built.</returns>
    /// <exception cref="NotSupportedException">No level builds a face.</exception>
    public static (ModelDocument Document, IReadOnlyList<ArenaSceneLevelResult> Levels) Read(ModelSourceItem item,
        ModelReadContext context, IArenaSceneTextureCodec codec, ArenaSceneInputs inputs,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(codec);
        ArgumentNullException.ThrowIfNull(inputs);
        if (inputs.Light is not { } request)
        {
            return Completed(Build(item, context, codec, inputs, null, null, cancellationToken));
        }

        var refusal = ArenaScenePaletteLight.Refusal(inputs, context.Purpose);
        if (refusal is null)
        {
            var lit = Build(item, context, codec, inputs, request, null, cancellationToken);
            if (lit.Environment is { } environment)
            {
                request.Publish(environment);
                return Completed(lit);
            }

            if (lit.Failure is null)
            {
                return Completed(lit);
            }

            refusal = lit.Failure;
        }

        return Completed(Build(item, context, codec, inputs, null, refusal, cancellationToken));
    }

    /// <summary>
    ///     One pass of the read (see the type remarks): lit when <paramref name="request" /> is given and the level's state
    ///     resolves, unlit otherwise, <paramref name="notLit" /> naming why the lighting is not drawn.
    /// </summary>
    private static BuildResult Build(ModelSourceItem item, ModelReadContext context, IArenaSceneTextureCodec codec,
        ArenaSceneInputs inputs, ArenaSceneLightRequest? request, string? notLit, CancellationToken cancellationToken)
    {
        var store = new XnGineCompanionFiles(item, context, ArenaSceneMemory.SceneCompanionAllowance, cancellationToken);
        ArenaSceneLightMoment? moment = null;
        var infs = new ArenaSceneInfs(store);
        var textures = new ArenaSceneTextures(context, store, codec, cancellationToken);
        var meshes = new List<SceneMesh>(inputs.Levels.Count);
        var built = new List<BuiltLevel>(inputs.Levels.Count);
        var split = new LitSplit();
        foreach (var level in inputs.Levels)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var inf = infs.Resolve(level);
            if (request is not null && moment is null && notLit is null)
            {
                (moment, notLit) = MomentOf(request, level, inf);
            }

            var assembly = ArenaSceneAssembler.Assemble(level.Planes, inf.Textures, level.Kind, level.Label,
                waterLines: textures.WaterLines(inf));
            var (faces, ceiling) = moment is not null
                ? ArenaSceneGeometry.LitPrimitives(assembly, level.Label,
                    (record, group) => textures.LitMaterialFor(inf, record, group), cancellationToken)
                : ArenaSceneGeometry.Primitives(assembly, level.Label, record => textures.MaterialFor(inf, record),
                    cancellationToken);
            if (moment is not null)
            {
                split.Add(assembly, faces, ceiling);
            }

            int? meshIndex = null;
            if (faces.Count > 0)
            {
                meshes.Add(new SceneMesh(level.Label, faces));
                meshIndex = meshes.Count - 1;
            }

            built.Add(new BuiltLevel(level, inf, assembly.Census, meshIndex,
                faces.Concat(ceiling).Sum(static primitive => primitive.Indices.Count / 3), ceiling));
        }

        if (meshes.Count == 0 && built.TrueForAll(static level => level.Ceiling.Count == 0))
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"'{inputs.Name}' builds no voxel face in any of its {inputs.Levels.Count} level(s)."));
        }

        // The flats' elements follow the voxel faces' (see the type remarks).
        var flats = new ArenaSceneFlats(context, store, codec, textures.Images.Count, textures.Materials.Count,
            textures.Palettes.Count, textures.Samplers.Count, meshes.Count, cancellationToken);
        if (moment is not null)
        {
            flats.EnablePaletteLight();
        }

        var scenes = new List<SceneDefinition>(inputs.Levels.Count);
        var nodes = new List<SceneNode>(inputs.Levels.Count);
        var results = new List<ArenaSceneLevelResult>(inputs.Levels.Count);
        var flatRows = new List<SceneNativeState>(inputs.Levels.Count);
        var flatCounts = new List<int>(inputs.Levels.Count);
        foreach (var level in built)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sceneIndex = scenes.Count;
            var nodeIndex = nodes.Count;
            var placed = flats.Place(level.Level, level.Inf, sceneIndex, nodeIndex + 1);
            nodes.Add(LevelNode(level.Level.Label, nodeIndex, placed.Nodes.Count, level.MeshIndex, null));
            nodes.AddRange(placed.Nodes);
            flatCounts.Add(placed.Nodes.Count);
            scenes.Add(new SceneDefinition(level.Level.Label, [nodeIndex]));
            flatRows.AddRange(placed.Rows);
            results.Add(new ArenaSceneLevelResult(level.Level, level.Inf,
                string.IsNullOrWhiteSpace(level.Level.InfoName), level.Census, level.Inf.Textures.Ceiling.Scale,
                sceneIndex, nodeIndex, level.MeshIndex, level.Triangles));
        }

        meshes.AddRange(flats.Meshes);

        // The ceilings follow every other mesh and node (see the type remarks), so nothing else moves.
        var ceilingNodes = new List<int>();
        for (var k = 0; k < built.Count; k++)
        {
            if (built[k].Ceiling.Count == 0)
            {
                continue;
            }

            var result = results[k];
            var name = ArenaSceneGeometry.CeilingName(result.Level.Label);
            meshes.Add(new SceneMesh(name, built[k].Ceiling));
            var ceilingMesh = meshes.Count - 1;
            var ceilingNode = nodes.Count;
            nodes.Add(new SceneNode(name, Matrix4x4.Identity, meshIndex: ceilingMesh)
            {
                Role = SceneNodeRole.Transform
            });
            nodes[result.NodeIndex] = LevelNode(result.Level.Label, result.NodeIndex, flatCounts[k], result.MeshIndex,
                ceilingNode);
            ceilingNodes.Add(ceilingNode);
            results[k] = result with { CeilingNodeIndex = ceilingNode, CeilingMeshIndex = ceilingMesh };
        }

        ScenePaletteLightEnvironment? environment = null;
        var lightRows = new List<SceneNativeState>();
        var lightDiagnostics = new List<SceneDiagnostic>();
        if (moment is not null)
        {
            var (lit, failure) = Light(store, textures, flats, moment, inputs.Levels[0].Planes.Width, split, lightRows,
                lightDiagnostics);
            if (failure is not null)
            {
                return new BuildResult(null, results, null, failure);
            }

            environment = lit;
        }
        else if (notLit is not null)
        {
            lightDiagnostics.Add(ArenaSceneDiagnostics.Create(ArenaScenePaletteLight.DiagnosticCode,
                ArenaScenePaletteLight.NotDrawnNote(notLit)));
            lightRows.Add(new SceneNativeState(new SceneElementRef(SceneElementKind.Document),
                ArenaScenePaletteLight.RowKind, ArenaScenePaletteLight.PayloadVersion,
                ArenaScenePaletteLight.NotDrawnRow(notLit).ToJsonString()));
        }

        var native = new List<SceneNativeState> { inputs.SourceRow };
        native.AddRange(results.Select(ArenaSceneNativeState.Level));
        native.AddRange(infs.Resolved.Select(inf => ArenaSceneNativeState.Inf(inf, context.NativeDetail)));
        native.AddRange(flatRows);
        IReadOnlyDictionary<string, int>? markers = null;
        if (inputs.Map is { } map)
        {
            native.Add(ArenaSceneNativeState.Markers(map, results, out var counts, cancellationToken));
            markers = counts;
        }

        native.AddRange(textures.Rows());
        native.AddRange(flats.Rows());
        native.AddRange(lightRows);
        var diagnostics = new List<SceneDiagnostic>(inputs.SourceDiagnostics);
        diagnostics.AddRange(Diagnostics(results, textures, markers));
        diagnostics.AddRange(flats.Diagnostics());
        diagnostics.AddRange(lightDiagnostics);
        var document = new ModelDocument(inputs.FormatId, inputs.Name, scenes, nodes, meshes,
            materials: textures.Materials.Concat(flats.Materials), images: textures.Images.Concat(flats.Images),
            samplers: textures.Samplers.Concat(flats.Samplers),
            defaultSceneIndex: Math.Clamp(inputs.DefaultLevel, 0, scenes.Count - 1),
            sourceIdentity: item.Reference.ToString(), diagnostics: diagnostics, units: ArenaSceneUnits.Units,
            sourceBasis: ArenaSceneUnits.Basis, nativeStates: native,
            layerSets: SceneLayerKinds.CreateLayerSets(kind =>
                string.Equals(kind, SceneLayerKinds.Ceilings, StringComparison.Ordinal) ? ceilingNodes : []),
            palettes: textures.Palettes.Concat(flats.Palettes))
        {
            SourceProvenance = new SceneSourceProvenance(item.Reference.Path, inputs.Sha256)
        };
        if (environment is { } validated)
        {
            var problems = ScenePaletteLightValidation.CheckDocument(document,
                id => string.Equals(id, validated.Id, StringComparison.Ordinal) ? validated : null);
            if (problems.Count > 0)
            {
                return new BuildResult(null, results, null,
                    "the palette light programs do not validate: " + string.Join(" ", problems));
            }
        }

        return new BuildResult(document, results, environment, null);
    }

    /// <summary>The document and levels of a pass that built one.</summary>
    private static (ModelDocument Document, IReadOnlyList<ArenaSceneLevelResult> Levels) Completed(BuildResult result)
    {
        return (result.Document ?? throw new InvalidOperationException(
            "An Arena scene pass without palette light failed: " + result.Failure), result.Levels);
    }

    /// <summary>
    ///     A level's light state for a request: an interior's own (fog or not, from its .INF), an exterior's the request's
    ///     moment, or why an exterior has none.
    /// </summary>
    private static (ArenaSceneLightMoment? Moment, string? Reason) MomentOf(ArenaSceneLightRequest request,
        ArenaSceneLevel level, ArenaSceneInf inf)
    {
        if (!ArenaFlatRules.IsExterior(level.Kind, level.MifLevel is { Map2.Length: > 0 }))
        {
            return (ArenaSceneLightMoment.Interior(inf.Textures.Ceiling.FogInterior), null);
        }

        return request.Exterior is { } exterior
            ? (exterior, null)
            : (null, request.ExteriorReason ??
                     "an exterior's light follows the moment its sky shows, and this exterior has none");
    }

    /// <summary>
    ///     Builds a lit pass's environment and gives every programmed material its program (see the type remarks): the
    ///     LGT of the state (NORMAL.LGT, or FOG.LGT in fog), PAL.COL as the textures expand it, the flats' lights and every
    ///     programmed image; adds the native row and the drawn diagnostic.
    /// </summary>
    private static (ScenePaletteLightEnvironment? Environment, string? Failure) Light(XnGineCompanionFiles store,
        ArenaSceneTextures textures, ArenaSceneFlats flats, ArenaSceneLightMoment moment, int width, LitSplit split,
        List<SceneNativeState> rows, List<SceneDiagnostic> diagnostics)
    {
        if (textures.PaletteLightRefusal is { } textureBudget)
        {
            return (null, textureBudget);
        }

        var lightName = moment.Fog ? ArenaScenePaletteLight.FogLightFileName : ArenaSkyRules.NormalLightFileName;
        var lightFile = store.TryRead(lightName, out var reason);
        if (lightFile is null)
        {
            return (null, lightName + " is unavailable: " + reason);
        }

        ArenaLightTable table;
        try
        {
            table = ArenaLightTable.Parse(lightFile.Bytes);
        }
        catch (InvalidDataException error)
        {
            return (null, lightFile.FileName + " does not read as a light table: " + error.Message);
        }

        if (textures.ColPalette() is not { } palette)
        {
            return (null, textures.PaletteReason ?? "PAL.COL is unavailable");
        }

        try
        {
            var flatDigests = flats.PrepareLegacyImages();
            if (flats.PaletteLightRefusal is { } flatBudget)
            {
                return (null, flatBudget);
            }

            var id = ArenaScenePaletteLight.EnvironmentId(moment, width, lightFile.Sha256, palette, flats.LightSources,
                textures.LitImageDigests.Concat(flatDigests));
            var images = new List<ScenePaletteIndexImage>(textures.LitIndexImages());
            images.AddRange(flats.LitIndexImages());
            var environment = ArenaScenePaletteLight.Environment(id, width, moment, table, lightFile, palette,
                flats.LightSources, images);

            ScenePaletteLightProgram Program(ArenaSceneLightGroup group, string digest, int? transparent)
            {
                return ArenaScenePaletteLight.Program(group, moment, id, digest, transparent);
            }

            textures.FinishPaletteLight(Program);
            flats.FinishPaletteLight(Program);
            var counts = new Dictionary<ArenaSceneLightGroup, int>();
            foreach (var (group, count) in textures.LitCounts.Concat(flats.LitCounts))
            {
                counts[group] = counts.GetValueOrDefault(group) + count;
            }

            var cost = new ArenaSceneLightCost(textures.LitImageDigests.Count + flatDigests.Count,
                textures.LitLegacyBytes + flats.LitLegacyBytes, split.StreamBytes, split.Primitives, split.Unsplit);
            rows.Add(new SceneNativeState(new SceneElementRef(SceneElementKind.Document), ArenaScenePaletteLight.RowKind,
                ArenaScenePaletteLight.PayloadVersion,
                ArenaScenePaletteLight.Row(environment, moment, lightFile, flats.LightSources, counts, cost)
                    .ToJsonString()));
            diagnostics.Add(ArenaSceneDiagnostics.Create(ArenaScenePaletteLight.DiagnosticCode,
                ArenaScenePaletteLight.DrawnNote(moment, environment, counts.Values.Sum())));
            return (environment, null);
        }
        catch (Exception error) when (error is ArgumentException or InvalidDataException)
        {
            return (null, "the palette light environment does not build: " + error.Message);
        }
    }

    private static List<SceneDiagnostic> Diagnostics(IReadOnlyList<ArenaSceneLevelResult> results,
        ArenaSceneTextures textures, IReadOnlyDictionary<string, int>? markers)
    {
        var culture = CultureInfo.InvariantCulture;
        var diagnostics = new List<SceneDiagnostic>
        {
            ArenaSceneDiagnostics.Create(ArenaSceneDiagnostics.GeometryAssumed, GeometryStatement)
        };
        var unavailable = results.Where(static result => !result.Inf.IsResolved)
            .Select(static result => result.Inf).Distinct().ToList();
        if (unavailable.Count > 0)
        {
            var levels = results.Count(static result => !result.Inf.IsResolved);
            diagnostics.Add(ArenaSceneDiagnostics.Create(ArenaSceneDiagnostics.InfUnavailable, string.Create(culture,
                $"{levels} level(s) draw untextured (white): their .INF is unavailable: " +
                $"{string.Join("; ", unavailable.Take(16).Select(static inf => inf.RequestedName + " (" + inf.Reason + ")"))}")));
        }

        var defaults = results.Where(static result => result.DefaultInf).ToList();
        if (defaults.Count > 0)
        {
            var names = defaults.Select(static result => result.Inf.RequestedName).Distinct(StringComparer.Ordinal);
            diagnostics.Add(ArenaSceneDiagnostics.Create(ArenaSceneDiagnostics.DefaultInf, string.Create(culture,
                $"{defaults.Count} level(s) name no .INF (a city block, a whole city or a wilderness chunk), which the " +
                $"game picks at run time from the location's climate and the weather; they are textured through " +
                $"{string.Join(", ", names)}, the presentation default the 3D pane and classic level export use " +
                $"(temperate, clear)")));
        }

        if (textures.PaletteReason is { } paletteReason)
        {
            diagnostics.Add(ArenaSceneDiagnostics.Create(ArenaSceneDiagnostics.PaletteUnavailable, string.Create(culture,
                $"{paletteReason}; no slot that uses it carries an image")));
        }

        if (textures.Unresolved.Count > 0)
        {
            diagnostics.Add(ArenaSceneDiagnostics.Create(ArenaSceneDiagnostics.TextureUnresolved, string.Create(culture,
                $"{textures.Unresolved.Count} texture slot(s) resolve to no image and keep a white material: " +
                $"{string.Join("; ", textures.Unresolved.Take(16).Select(static slot => slot.Label + " (" + slot.Reason + ")"))}" +
                $"{(textures.Unresolved.Count > 16 ? "; ..." : string.Empty)}")));
        }

        var clamped = results.Sum(static result => result.Census.ClampedTextureIds);
        if (clamped > 0)
        {
            diagnostics.Add(ArenaSceneDiagnostics.Create(ArenaSceneDiagnostics.TextureClamped, string.Create(culture,
                $"{clamped} voxel texture id(s) wrap modulo 64 or fall back to slot 0, as the game resolves them " +
                $"(ArenaInfVoxelTextures.ResolveIndex); each level row counts its own")));
        }

        var chasms = results.Sum(static result => result.Census.MissingChasmTextures);
        var platforms = results.Sum(static result => result.Census.MissingPlatformTextures);
        if (chasms + platforms > 0)
        {
            diagnostics.Add(ArenaSceneDiagnostics.Create(ArenaSceneDiagnostics.DirectiveTextureMissing,
                string.Create(culture,
                    $"{chasms} chasm(s) and {platforms} raised platform(s) name a *CHASM, *BOXCAP or *BOXSIDE texture " +
                    $"their .INF never declares; those faces draw with {ArenaSceneTextures.MissingMaterialName}")));
        }

        var unknown = results.Sum(static result => result.Census.UnknownVoxels);
        if (unknown > 0)
        {
            diagnostics.Add(ArenaSceneDiagnostics.Create(ArenaSceneDiagnostics.UnknownVoxels, string.Create(culture,
                $"{unknown} MAP1 voxel(s) carry the undocumented high nibble 0xC, 0xE or 0xF, which the reference leaves " +
                $"unrendered; they are counted in each level row and not drawn")));
        }

        var zero = results.Sum(static result => result.Census.Map2ZeroTexture);
        if (zero > 0)
        {
            diagnostics.Add(ArenaSceneDiagnostics.Create(ArenaSceneDiagnostics.Map2ZeroTexture, string.Create(culture,
                $"{zero} MAP2 voxel(s) carry a zero texture byte (their meaning is not established) and build no storey")));
        }

        if (markers is not null && markers.Values.Sum() > 0)
        {
            diagnostics.Add(ArenaSceneDiagnostics.Create(ArenaSceneDiagnostics.MarkersNative, string.Create(culture,
                $"{markers.Values.Sum()} marker(s) " +
                $"({string.Join(", ", markers.Where(static pair => pair.Value > 0).Select(static pair => pair.Key + " " + pair.Value))}) " +
                $"are kept as native rows ({ArenaSceneNativeState.MarkersKind}) with their voxel and document position " +
                $"until Shared's SceneMarker (SA-L2); scene.markers is empty")));
        }

        var undecoded = results.Where(static result => result.Level.MifLevel is not null)
            .SelectMany(static result => result.Level.MifLevel!.UndecodedChunks.Keys).ToList();
        if (undecoded.Count > 0)
        {
            diagnostics.Add(ArenaSceneDiagnostics.Create(ArenaSceneDiagnostics.UndecodedChunks, string.Create(culture,
                $"{undecoded.Count} undecoded chunk(s) ({string.Join(", ", undecoded.Distinct(StringComparer.Ordinal))}) " +
                $"are kept raw in the map row and listed in their level rows")));
        }

        var empty = results.Where(static result => result.MeshIndex is null).Select(static result => result.Level.Label)
            .ToList();
        if (empty.Count > 0)
        {
            diagnostics.Add(ArenaSceneDiagnostics.Create(ArenaSceneDiagnostics.LevelEmpty, string.Create(culture,
                $"{empty.Count} level(s) build no voxel face and hold a node without a mesh: {string.Join(", ", empty)}")));
        }

        return diagnostics;
    }

    /// <summary>
    ///     A level's node: at identity, its faces' mesh, its flats as its first children and its ceiling node, if any, as
    ///     its last.
    /// </summary>
    private static SceneNode LevelNode(string label, int nodeIndex, int flats, int? meshIndex, int? ceilingNode)
    {
        var children = Enumerable.Range(nodeIndex + 1, flats);
        if (ceilingNode is { } ceiling)
        {
            children = children.Append(ceiling);
        }

        return new SceneNode(label, Matrix4x4.Identity, children, meshIndex) { Role = SceneNodeRole.Transform };
    }

    /// <summary>One level's voxel pass: its .INF, the assembly's census, its mesh, triangle count and ceiling.</summary>
    /// <param name="Level">The level.</param>
    /// <param name="Inf">The .INF it resolved through.</param>
    /// <param name="Census">The voxel assembly's census.</param>
    /// <param name="MeshIndex">The level's mesh of its voxel faces, or null when it builds no face.</param>
    /// <param name="Triangles">The triangles the level builds, its ceiling's included.</param>
    /// <param name="Ceiling">The interior ceiling's primitives, empty when the level builds none.</param>
    private sealed record BuiltLevel(
        ArenaSceneLevel Level,
        ArenaSceneInf Inf,
        ArenaSceneCensus Census,
        int? MeshIndex,
        int Triangles,
        IReadOnlyList<ScenePrimitive> Ceiling);

    /// <summary>
    ///     What a lit pass's light groups add to the faces (<see cref="ArenaSceneLightCost" />): the primitives, those the
    ///     same sub-meshes make unlit (a face and a ceiling primitive per sub-mesh holding each) and the inner-side streams.
    /// </summary>
    private sealed class LitSplit
    {
        public long StreamBytes { get; private set; }

        public int Primitives { get; private set; }

        public int Unsplit { get; private set; }

        public void Add(ArenaSceneAssembly assembly, IReadOnlyList<ScenePrimitive> faces,
            IReadOnlyList<ScenePrimitive> ceiling)
        {
            Primitives += faces.Count + ceiling.Count;
            foreach (var primitive in faces.Concat(ceiling))
            {
                foreach (var stream in primitive.Attributes)
                {
                    if (string.Equals(stream.Name, ArenaScenePaletteLight.InnerSideStream, StringComparison.Ordinal))
                    {
                        StreamBytes += (long)stream.Count * 2 * sizeof(int);
                    }
                }
            }

            for (var subMesh = 0; subMesh < assembly.Mesh.SubMeshes.Count; subMesh++)
            {
                var quads = assembly.Mesh.SubMeshes[subMesh].Vertices.Count / 4;
                var ceilingQuads = subMesh < assembly.CeilingQuads.Count ? assembly.CeilingQuads[subMesh].Count : 0;
                Unsplit += (quads > ceilingQuads ? 1 : 0) + (ceilingQuads > 0 ? 1 : 0);
            }
        }
    }

    /// <summary>What one pass built: the document, or why a lit pass must be read again unlit.</summary>
    /// <param name="Document">The document, or null after a lit pass failed.</param>
    /// <param name="Levels">What each level built.</param>
    /// <param name="Environment">The validated environment of a lit pass, or null.</param>
    /// <param name="Failure">Why a lit pass failed after its build, or null.</param>
    private sealed record BuildResult(
        ModelDocument? Document,
        IReadOnlyList<ArenaSceneLevelResult> Levels,
        ScenePaletteLightEnvironment? Environment,
        string? Failure);
}
