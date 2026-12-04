using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Catalog;
using Slfx77.Multitool.Core.Models.Composition;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     The Redguard map scene reader, <c>bmt.redguard.rgm</c> (cut-2 SCENE-3D plan, slice S2; design appendix C.1,
///     "Redguard RGM and WLD"): one <c>maps\*.RGM</c>, read as one composed 3D document of its placed statics, objects,
///     flats and terrain, registered in the <c>scene</c> registry only (<see cref="BethesdaSceneRegistration" />).
/// </summary>
/// <remarks>
///     <para>
///         Reading: the game option must be absent, <c>auto</c> or Redguard; the map is read under
///         <see cref="MaximumSourceBytes" /> and prepared by <see cref="RedguardSceneSource" /> (strict chunk framing, the
///         MPOB, MPSO and MPSF rows; every other chunk an exact native span). Its companions come through the context's
///         resolver, on the map's behalf, into one bounded store (<see cref="RedguardSceneMemory.SceneCompanionAllowance" />):
///         WORLD.INI decides the plan (<see cref="RedguardSceneCompanionPlan" />: the first world registering the map,
///         its palette and terrain; an unregistered map falls back to same-stem names), then the map's own ROB is
///         validated whole and only the requested segments are copied (<see cref="RedguardSceneArchive" />). Each distinct
///         requested name becomes one cut-1c document (<see cref="RedguardSceneMeshes" />: an inline segment through the
///         XnGine reader, an empty one through the loose <c>.3DC</c>), each distinct flat key one billboard quad
///         (<see cref="RedguardSceneFlats" />), the plan's WLD one terrain document (<see cref="RedguardSceneTerrain" />),
///         and the placements are composed through Shared's <c>ModelSceneComposer</c>
///         (<see cref="RedguardSceneComposition" />) with the transforms of <see cref="RedguardSceneUnits" />. Every pixel the
///         scene decodes is charged against one scene-wide budget (<see cref="RedguardSceneTextureCodec" />). A map that
///         places nothing at all is declined (NotSupported).
///     </para>
///     <para>
///         The document: the composition re-stated under this format id and the map's stem, with the meshes' units and
///         basis, the map's path and SHA-256 as provenance, the composed nodes, meshes, materials, images, palettes, clips
///         and extras, the six conventional layer sets (<see cref="RedguardSceneLayers" />: the terrain in
///         <c>scene.terrain</c>, the others empty because lights, markers and collision stay native and the ceilings are
///         part of the placed meshes), each distinct placed
///         document's native rows and diagnostics once (re-targeted through its first placement), and the scene's own rows
///         (<see cref="RedguardSceneNativeState" />) and diagnostics (<see cref="RedguardSceneDiagnostics" />). The census
///         is every chunk and every placement row (<see cref="RedguardSceneCoverage" />).
///     </para>
///     <para>
///         Actors (RG-3DC, 2026-10-28). No animated object's MPOB row names a mesh (656 of 656 retail rows), so before
///         RG-3DC no actor was drawn. An MPOB row whose object owns RAAN entries and has a rest frame (R8, RAGR group 0's
///         first frame entry through RAAN's flat frame table, <see cref="RedguardSceneSource.ObjectRestFrames" />) places
///         a still of that frame (<see cref="RedguardSceneMeshes.ResolveFrame" />) at the row's transform, as any object
///         (R9). Scripts are not run, so every such row is drawn (owner call 7.1, recommendation (a)); a refused animation
///         table draws the map without actors and says why.
///     </para>
///     <para>
///         Inspection (<see cref="ModelReadPurpose.Inspection" />) decodes no pixel: the mesh reads, the flats and the
///         terrain build their images from record headers alone and never reach the codec, so
///         <see cref="SupportsInspectionWithoutPixelDecoding" /> holds.
///     </para>
///     <para>
///         Light (B6, 2026-10-10, docs/formats/redguard-rg-exe-scape-shading-20261010.md). Flats are full-bright in every
///         read, as RG.EXE draws every retail flat (<see cref="RedguardSceneFlats.LightEvidence" />). The terrain is drawn
///         with its raw texels unless the reader carries a <see cref="RedguardSceneTerrainLight" />, which only the
///         Redguard world source passes (the internal constructor), on a <see cref="ModelReadPurpose.Preview" /> read: then
///         the terrain is shaded under that WORLD.INI world's sun as RG.EXE shades the scape
///         (<see cref="RedguardSceneTerrainShading" />), so the world view draws the game's light and a conversion keeps
///         the raw texels unless it asks for the export light (below). Statics and objects are drawn as before: RG.EXE's
///         model lighting was not traced.
///     </para>
///     <para>
///         Export light (LIT-EXPORT stage 1, design 2.3 and 5). A reader without the world view's light (the registered
///         one, or one made by <see cref="ForExport" />) reads <see cref="ClassicExportLight.AppOption" /> on every read
///         (an unknown value throws). With <c>game</c> on any read but an inspection it shades the terrain as the world
///         view does, by the per-(record, row) variants and never by palette light programs (no haze, stated A1), under
///         the export's world: the world <see cref="ForExport" /> names (a Maps entry's own world), else the map's plan
///         world (the first WORLD.INI world that registers it: a map read as a file has no entry to name another). The
///         variants sample Nearest (<see cref="RedguardSceneTerrainShading.Export" />) and the light row is the document's
///         FIRST diagnostic: <see cref="ClassicExportLight.BakedRow" /> naming the world, its SHADE table and its palette,
///         or <see cref="ClassicExportLight.NotAppliedRow" /> with why (<see cref="ClassicExportLight.NoWorldReason" /> for
///         a map no world of a read WORLD.INI registers, <see cref="ClassicExportLight.NoRegistryReason" /> with the
///         registry's status when WORLD.INI is absent or refused; either keeps its raw texels). One world per file
///         (stated A8). With <c>none</c>, without the option, or on an inspection, the read is exactly the read before. The world view's reader (a
///         terrain light from the internal constructor) never reads the option, and its terrain light is still refused on
///         any read but a Preview read, with the same error.
///     </para>
/// </remarks>
public sealed class RedguardSceneModelReader : IModelSourceReader, IModelSourceFormatMetadataProvider
{
    /// <summary>The largest map the reader loads (<see cref="RedguardSceneFormat.MaximumSourceBytes" />).</summary>
    public const int MaximumSourceBytes = RedguardSceneFormat.MaximumSourceBytes;

    private readonly IXnGineTextureCodec _codec;
    private readonly RedguardSceneTerrainLight? _terrainLight;
    private readonly RedguardSceneTerrainLight? _exportWorld;

    /// <summary>Creates the reader with the production pixel codec and no terrain light (the raw texels).</summary>
    public RedguardSceneModelReader()
        : this(XnGineTextureCodec.Instance, null)
    {
    }

    /// <summary>Creates the reader with a given pixel codec (a spy in tests) and no terrain light.</summary>
    /// <param name="codec">Every pixel operation the mesh, flat and terrain reads perform.</param>
    internal RedguardSceneModelReader(IXnGineTextureCodec codec)
        : this(codec, null)
    {
    }

    /// <summary>
    ///     Creates the reader a world view reads a map with: the production pixel codec and the WORLD.INI world whose light
    ///     shades the terrain (see the type remarks).
    /// </summary>
    /// <param name="terrainLight">The world whose light shades the terrain.</param>
    internal RedguardSceneModelReader(RedguardSceneTerrainLight terrainLight)
        : this(XnGineTextureCodec.Instance, terrainLight ?? throw new ArgumentNullException(nameof(terrainLight)))
    {
    }

    /// <summary>Creates the reader with a given pixel codec and terrain light.</summary>
    /// <param name="codec">Every pixel operation the mesh, flat and terrain reads perform.</param>
    /// <param name="terrainLight">The world whose light shades the terrain, or null for the raw texels.</param>
    internal RedguardSceneModelReader(IXnGineTextureCodec codec, RedguardSceneTerrainLight? terrainLight)
        : this(codec, terrainLight, null)
    {
    }

    private RedguardSceneModelReader(IXnGineTextureCodec codec, RedguardSceneTerrainLight? terrainLight,
        RedguardSceneTerrainLight? exportWorld)
    {
        ArgumentNullException.ThrowIfNull(codec);
        _codec = codec;
        _terrainLight = terrainLight;
        _exportWorld = exportWorld;
    }

    /// <summary>
    ///     The reader an export of one world's entry reads a map with (see the type remarks): with <c>bmt.light=game</c>
    ///     the terrain is shaded under <paramref name="world" /> instead of the plan world; it is marked as an export
    ///     request, so a conversion read accepts it, and every read without the option is the registered reader's.
    /// </summary>
    /// <param name="world">The entry's WORLD.INI world and why it was chosen; it carries no palette light publisher.</param>
    /// <param name="codec">Every pixel operation the reads perform, or null for the production codec.</param>
    /// <returns>The reader.</returns>
    /// <exception cref="ArgumentException">The world carries a palette light publisher (an export draws no program).</exception>
    internal static RedguardSceneModelReader ForExport(RedguardSceneTerrainLight world, IXnGineTextureCodec? codec = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (world.PublishPaletteLight is not null)
        {
            throw new ArgumentException(
                "An export's terrain light draws the per-(record, row) variants and carries no palette light publisher.",
                nameof(world));
        }

        return new RedguardSceneModelReader(codec ?? XnGineTextureCodec.Instance, null, world);
    }

    /// <summary>
    ///     The terrain light of the plan world, for an export of a map read as a file: the first WORLD.INI world that
    ///     registers the map, or null for a map no world registers.
    /// </summary>
    /// <param name="plan">The map's companion plan.</param>
    /// <param name="stem">The map's stem.</param>
    /// <returns>The light, or null.</returns>
    internal static RedguardSceneTerrainLight? PlanWorldLight(RedguardSceneCompanionPlan plan, string stem)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(stem);
        return plan.WorldIndex is { } world
            ? new RedguardSceneTerrainLight(world, string.Create(CultureInfo.InvariantCulture,
                $"the plan world, the first WORLD.INI world that registers {stem}: a map read as a file has no entry " +
                $"to name another"))
            : null;
    }

    /// <inheritdoc />
    public string FormatId => RedguardSceneFormat.FormatId;

    /// <inheritdoc />
    public bool SupportsInspectionWithoutPixelDecoding => true;

    /// <inheritdoc />
    public ModelSourceFormatMetadata FormatMetadata => RedguardSceneFormat.Metadata;

    /// <inheritdoc />
    public ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        return RedguardSceneModelProbe.Probe(candidate);
    }

    /// <inheritdoc />
    public ModelReadResult Read(ModelSourceItem item, ModelReadContext context, CancellationToken cancellationToken)
    {
        return ReadWithPlacements(item, context, cancellationToken, out _, out _);
    }

    /// <summary>
    ///     The map read plus its already-resolved placements, for a world view that identifies each RGM row.
    ///     Documents are immutable and shared between repeated placements; no input stream escapes the read.
    /// </summary>
    internal ModelReadResult ReadWithPlacements(ModelSourceItem item, ModelReadContext context,
        CancellationToken cancellationToken, out IReadOnlyList<ModelScenePlacement> scenePlacements,
        out RedguardSceneParts sceneParts, RedguardFxSceneArt? fxArt = null)
    {
        scenePlacements = [];
        sceneParts = null!;
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(context);
        if (item.Reference != context.Item.Reference || !ReferenceEquals(item.Source, context.Item.Source))
        {
            throw new ArgumentException("The reader and context must borrow the same source occurrence.", nameof(item));
        }

        cancellationToken.ThrowIfCancellationRequested();
        RequireRedguard(context.AppOptions);
        if (_terrainLight is not null && context.Purpose != ModelReadPurpose.Preview)
        {
            throw new ArgumentException(
                "A Redguard terrain light is a world view's presentation and needs a Preview read; a conversion or an " +
                "inspection keeps the raw texels.", nameof(context));
        }

        // The export light (see the type remarks): only a reader without the world view's light reads the option.
        var export = _terrainLight is null &&
                     ClassicExportLight.ModeOf(context.AppOptions) == ClassicExportLightMode.Game &&
                     context.Purpose != ModelReadPurpose.Inspection;

        if (item.Length > MaximumSourceBytes)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"The map declares {item.Length} bytes, more than the reader's {MaximumSourceBytes}-byte budget."));
        }

        context = WithCancellationAwareResolver(context);
        var fileName = Path.GetFileName(item.Reference.Path);
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var source = RedguardSceneSource.Read(context.Input, fileName, cancellationToken);
        var store = new XnGineCompanionFiles(item, context, RedguardSceneMemory.SceneCompanionAllowance,
            cancellationToken);
        var (plan, registry) = ReadPlan(store, stem, cancellationToken);
        var terrainSlots = plan.TerrainCandidate is null ? 0 : 1;
        if ((long)source.ComposedPlacementCount + terrainSlots > ModelSceneComposer.MaximumPlacements)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"'{fileName}' places {source.ComposedPlacementCount} meshes, actors and flats and {terrainSlots} " +
                $"terrain, more than the composer's {ModelSceneComposer.MaximumPlacements} placements; no mesh companion " +
                $"was loaded."));
        }

        var requested = source.MeshNames.Concat(source.ActorMeshNames).Where(RedguardSceneRob.IsSegmentName).ToArray();
        var archive = RedguardSceneArchive.Read(store, plan.ArchiveName, requested, cancellationToken);
        var codec = new RedguardSceneTextureCodec(_codec, RedguardSceneMemory.TextureWorkingAllowance,
            cancellationToken);
        var meshSource = new RedguardSceneMeshSource(plan.ArchiveName);
        try
        {
            var meshes = new RedguardSceneMeshes(item, fileName, context, codec, meshSource, store, archive,
                cancellationToken, fxArt);
            var staticMeshes = new RedguardSceneMesh[source.Statics.Count];
            for (var k = 0; k < staticMeshes.Length; k++)
            {
                staticMeshes[k] = meshes.Resolve(source.Statics[k].MeshName);
            }

            var objectMeshes = new RedguardSceneMesh?[source.Objects.Count];
            for (var k = 0; k < objectMeshes.Length; k++)
            {
                var row = source.Objects[k];
                if (row.HasMesh && row.MeshStem.Length > 0)
                {
                    objectMeshes[k] = meshes.Resolve(row.MeshStem);
                }
                else if (source.ObjectRestFrames[k] is { } rest)
                {
                    objectMeshes[k] = meshes.ResolveFrame(rest.Stem, rest.Frame);
                }
            }

            var paletteFacts = archive.PaletteFacts();
            var fxFlats = fxArt is null ? null : new RedguardFxSceneBillboards(fxArt, source, cancellationToken);
            var flats = new RedguardSceneFlats(item, context, codec, paletteFacts, cancellationToken, fxFlats);
            var flatQuads = new RedguardSceneFlat[source.Flats.Count];
            for (var k = 0; k < flatQuads.Length; k++)
            {
                flatQuads[k] = flats.Resolve(source.Flats[k].TextureArchive, source.Flats[k].TextureRecord);
            }

            var terrainLight = export ? _exportWorld ?? PlanWorldLight(plan, stem) : _terrainLight;
            var terrain = RedguardSceneTerrain.Read(item, context, codec, store, plan, paletteFacts, terrainLight,
                cancellationToken, fxArt);
            SceneDiagnostic? exportRow = null;
            if (export && terrainLight is not null)
            {
                (terrain, exportRow) = RedguardSceneTerrainShading.Export(terrain, plan, terrainLight, stem,
                    cancellationToken);
            }
            else if (export)
            {
                exportRow = ClassicExportLight.NotAppliedRow(NoWorldReasonOf(registry));
            }

            var placements = RedguardSceneComposition.Placements(source, staticMeshes, objectMeshes, flatQuads, terrain);
            if (placements.Count == 0)
            {
                throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                    $"'{fileName}' places none of its {source.Statics.Count} statics, {source.Objects.Count} objects and " +
                    $"{source.Flats.Count} flats and no terrain: nothing resolves through the companions ({archive.ArchiveName}: " +
                    $"{archive.Reason ?? "available"})."));
            }

            var composed = RedguardSceneComposition.Compose(stem, placements, item.Reference.ToString(),
                cancellationToken);
            RedguardSceneLayers.RequireNoSourceLayerSets(composed.Document);
            var companions = Companions(plan, registry, archive, terrain);
            var parts = new RedguardSceneParts(source, staticMeshes, objectMeshes, flatQuads,
                meshes.Resolved, flats.Resolved, terrain, archive, companions);
            var document = Restate(item, context, parts, composed, cancellationToken);
            if (exportRow is not null)
            {
                // The export's light row goes first: the convert report shows the first source diagnostics.
                document = ClassicExportLight.WithRow(document, exportRow);
            }

            var coverage = RedguardSceneCoverage.Build(item.Reference, source, staticMeshes, objectMeshes, flatQuads,
                cancellationToken);
            scenePlacements = placements;
            sceneParts = parts;
            return new ModelReadResult(document, coverage);
        }
        finally
        {
            meshSource.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    /// <summary>
    ///     Refuses a <c>bmt.game</c> option that names another game than Redguard (absent and <c>auto</c> pass): RGM maps
    ///     are Redguard's, so the user asserted a game the file cannot belong to.
    /// </summary>
    /// <param name="options">The read's app options.</param>
    /// <exception cref="ArgumentException">The option names another game.</exception>
    internal static void RequireRedguard(IReadOnlyDictionary<string, string> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.TryGetValue(BethesdaModelRegistration.GameOption, out var value) ||
            string.Equals(value.Trim(), "auto", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (XnGineGameIdentity.TryParseXnGineGame(value, out var game) && game == BethesdaGame.Redguard)
        {
            return;
        }

        throw new ArgumentException(
            $"An RGM map is Redguard's; the {BethesdaModelRegistration.GameOption} option '{value}' names another game.",
            nameof(options));
    }

    /// <summary>Retains the borrowed dependencies and checks cancellation even when a resolver returns no candidates.</summary>
    private static ModelReadContext WithCancellationAwareResolver(ModelReadContext context)
    {
        return new ModelReadContext(context.Item, context.Input, context.CacheScope, context.NativeDetail,
            context.AppOptions, async (owner, name, token) =>
            {
                token.ThrowIfCancellationRequested();
                var result = await context.CompanionResolver(owner, name, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                return result;
            }, context.Purpose);
    }

    /// <summary>
    ///     The companion plan: from WORLD.INI when it resolves and reads, else the unregistered fallback, with the
    ///     registry's outcome for the map row.
    /// </summary>
    private static (RedguardSceneCompanionPlan Plan, JsonObject Registry) ReadPlan(XnGineCompanionFiles store,
        string stem, CancellationToken token)
    {
        var mapName = stem + RedguardSceneFormat.MapExtension;
        var registry = store.TryRead(RedguardWorldIni.FileName, out var reason);
        token.ThrowIfCancellationRequested();
        if (registry is null)
        {
            return (RedguardSceneCompanionPlan.WithoutRegistry(mapName),
                new JsonObject { ["status"] = "absent", ["reason"] = reason });
        }

        try
        {
            using var stream = new MemoryStream(registry.Bytes, false);
            var plan = RedguardSceneCompanionPlan.Read(stream, mapName, token);
            return (plan, new JsonObject
            {
                ["status"] = "read",
                ["companion"] = registry.Identity,
                ["sha256"] = registry.Sha256,
                ["length"] = registry.Bytes.Length,
                ["worldIndex"] = plan.WorldIndex
            });
        }
        catch (InvalidDataException error)
        {
            return (RedguardSceneCompanionPlan.WithoutRegistry(mapName), new JsonObject
            {
                ["status"] = "refused",
                ["reason"] = error.Message,
                ["companion"] = registry.Identity,
                ["sha256"] = registry.Sha256
            });
        }
    }

    /// <summary>
    ///     Why an export finds no world for the map: <see cref="ClassicExportLight.NoWorldReason" /> only when WORLD.INI
    ///     was read and no world registers the map; otherwise <see cref="ClassicExportLight.NoRegistryReason" /> with the
    ///     registry's status and reason (absent beside the map, or refused by the plan parser).
    /// </summary>
    /// <param name="registry">The registry outcome <see cref="ReadPlan" /> records.</param>
    /// <returns>The reason.</returns>
    private static string NoWorldReasonOf(JsonObject registry)
    {
        var status = registry["status"]?.GetValue<string>();
        if (string.Equals(status, "read", StringComparison.Ordinal))
        {
            return ClassicExportLight.NoWorldReason;
        }

        return ClassicExportLight.NoRegistryReason + " (WORLD.INI is " + status + ": " +
               (registry["reason"]?.GetValue<string>() ?? "no reason given") + ")";
    }

    /// <summary>The companion outcomes the map row records.</summary>
    private static JsonObject Companions(RedguardSceneCompanionPlan plan, JsonObject registry,
        RedguardSceneArchive archive, RedguardSceneTerrainResult terrain)
    {
        return new JsonObject
        {
            ["registry"] = registry,
            ["plan"] = new JsonObject
            {
                ["archive"] = plan.ArchiveName,
                ["worldIndex"] = plan.WorldIndex,
                ["paletteCandidates"] = new JsonArray(plan.PaletteCandidates.Select(static name => (JsonNode?)name)
                    .ToArray()),
                ["terrainCandidate"] = plan.TerrainCandidate,
                ["terrainOptional"] = plan.TerrainIsOptional,
                ["paletteRule"] = "the mesh, flat and terrain texture reads choose the palette themselves through the " +
                                  "ROB's facts: WORLD.INI's palette for the map, then <stem>.COL, then art_pal.col"
            },
            ["rob"] = new JsonObject
            {
                ["name"] = archive.ArchiveName,
                ["companion"] = archive.File?.Identity,
                ["sha256"] = archive.File?.Sha256,
                ["length"] = archive.File?.Bytes.Length,
                ["segments"] = archive.Directory?.EntryCount,
                ["selected"] = archive.Directory?.Selected.Count,
                ["reason"] = archive.Reason
            },
            ["terrain"] = new JsonObject
            {
                ["requested"] = terrain.RequestedName,
                ["optional"] = terrain.IsOptional,
                ["companion"] = terrain.File?.Identity,
                ["sha256"] = terrain.Source?.Sha256,
                ["placed"] = terrain.IsResolved,
                ["quads"] = terrain.Quads,
                ["reason"] = terrain.Reason
            }
        };
    }

    private static ModelDocument Restate(ModelSourceItem item, ModelReadContext context, RedguardSceneParts parts,
        ModelCompositionResult composed, CancellationToken cancellationToken)
    {
        var culture = CultureInfo.InvariantCulture;
        var scene = composed.Document;
        var firstMaps = RedguardSceneComposition.FirstMaps(composed);
        var native = new List<SceneNativeState>(scene.NativeStates);
        var placedDiagnostics = new List<(string Owner, SceneDiagnostic Diagnostic)>();
        var placementCounts = new Dictionary<RedguardSceneMesh, int>(ReferenceEqualityComparer.Instance);
        foreach (var placed in parts.StaticMeshes.Concat<RedguardSceneMesh?>(parts.ObjectMeshes))
        {
            if (placed is not null)
            {
                placementCounts[placed] = placementCounts.GetValueOrDefault(placed) + 1;
            }
        }

        var meshRows = new List<JsonObject>();
        foreach (var mesh in parts.Meshes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = MeshRow(mesh, placementCounts.GetValueOrDefault(mesh));
            if (mesh is { Document: { } document, Placement: { } placement } &&
                firstMaps.TryGetValue(placement, out var map))
            {
                row["nativeRows"] = document.NativeStates.Count;
                Keep(native, placedDiagnostics, mesh.Name, document, map);
                row["diagnosticCodes"] = new JsonArray(document.Diagnostics
                    .Select(static diagnostic => (JsonNode?)diagnostic.Code).ToArray());
            }

            meshRows.Add(row);
        }

        foreach (var flat in parts.Flats)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (flat is { Document: { } document, Placement: { } placement } &&
                firstMaps.TryGetValue(placement, out var map))
            {
                Keep(native, placedDiagnostics, string.Create(culture, $"TEXTURE.{flat.Archive:D3}#{flat.Record}"),
                    document, map);
            }
        }

        if (parts.Terrain is { Document: { } ground, Placement: { } groundPlacement } &&
            firstMaps.TryGetValue(groundPlacement, out var groundMap))
        {
            Keep(native, placedDiagnostics, ground.Name, ground, groundMap);
        }

        native.Add(RedguardSceneNativeState.Map(parts.Source, item.Reference, context.NativeDetail, parts.Companions));
        native.AddRange(RedguardSceneNativeState.Statics(parts.Source, parts.StaticMeshes));
        native.AddRange(RedguardSceneNativeState.Objects(parts.Source, parts.ObjectMeshes));
        native.AddRange(RedguardSceneNativeState.Flats(parts.Source, parts.FlatQuads));
        native.AddRange(RedguardSceneNativeState.Lights(parts.Source, cancellationToken, out var lights));
        native.AddRange(RedguardSceneNativeState.Markers(parts.Source, cancellationToken, out var markers));
        native.AddRange(RedguardSceneNativeState.Meshes(meshRows));

        var sceneDiagnostics = SceneDiagnostics(parts, scene, lights, markers, culture);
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
                    $"{(owners.Count > 16 ? ", ..." : string.Empty)} (aggregated; read one alone with mesh info for its message)")),
                    group.Max(static entry => entry.Diagnostic.Severity)));
            }

            diagnostics.Add(RedguardSceneDiagnostics.Create(RedguardSceneDiagnostics.PlacedDiagnosticsAggregated,
                string.Create(culture,
                    $"{placedDiagnostics.Count} diagnostics of the placed documents are aggregated by code to stay inside " +
                    $"the document's {ModelDocument.MaximumDiagnostics}-diagnostic bound")));
        }

        diagnostics.AddRange(sceneDiagnostics);
        var terrainMembers =
            RedguardSceneComposition.PlacementNodes(composed, RedguardSceneComposition.TerrainIdentity);
        return new ModelDocument(RedguardSceneFormat.FormatId, scene.Name, scene.Scenes, scene.Nodes, scene.Meshes,
            materials: scene.Materials, images: scene.Images, samplers: scene.Samplers, animations: scene.Animations,
            defaultSceneIndex: scene.DefaultSceneIndex, sourceIdentity: item.Reference.ToString(),
            extrasJson: scene.ExtrasJson, skins: scene.Skins, diagnostics: diagnostics, units: RedguardSceneUnits.Units,
            sourceBasis: RedguardSceneUnits.Basis, nativeStates: native,
            layerSets: RedguardSceneLayers.Create(terrainMembers), palettes: scene.Palettes, cameras: scene.Cameras)
        {
            SourceProvenance = new SceneSourceProvenance(item.Reference.Path, parts.Source.Sha256),
            ReflectedFaces = scene.ReflectedFaces
        };
    }

    /// <summary>Keeps a placed document's native rows (re-targeted through its first placement) and diagnostics once.</summary>
    private static void Keep(List<SceneNativeState> native, List<(string Owner, SceneDiagnostic Diagnostic)> diagnostics,
        string owner, ModelDocument document, ModelCompositionMap map)
    {
        foreach (var state in document.NativeStates)
        {
            native.Add(RedguardSceneNativeState.Retarget(state, map.Map(state.Target)));
        }

        diagnostics.AddRange(document.Diagnostics.Select(diagnostic => (owner, diagnostic)));
    }

    /// <summary>One distinct mesh name's native row.</summary>
    private static JsonObject MeshRow(RedguardSceneMesh mesh, int placements)
    {
        return new JsonObject
        {
            ["name"] = mesh.Name,
            ["origin"] = mesh.Origin.ToString(),
            ["segment"] = mesh.Segment is { } segment
                ? new JsonObject
                {
                    ["name"] = segment.Name,
                    ["index"] = segment.Index,
                    ["entryCount"] = segment.EntryCount,
                    ["headerOffset"] = segment.HeaderOffset,
                    ["payloadOffset"] = segment.PayloadOffset,
                    ["payloadLength"] = segment.Payload.Length,
                    ["payloadSha256"] = Convert.ToHexStringLower(SHA256.HashData(segment.Payload.Span)),
                    ["typeWord"] = segment.TypeWord,
                    ["headerHex"] = Convert.ToHexStringLower(segment.Header.Span)
                }
                : null,
            ["loose"] = mesh.Loose is { } loose
                ? new JsonObject
                {
                    ["companion"] = loose.Reference.ToString(),
                    ["path"] = loose.Reference.Path,
                    ["sha256"] = mesh.LooseSha256
                }
                : null,
            ["document"] = mesh.Document?.SourceFormat,
            ["frame"] = mesh.Frame,
            ["placements"] = placements,
            ["resolved"] = mesh.IsResolved,
            ["reason"] = mesh.Reason
        };
    }

    private static List<SceneDiagnostic> SceneDiagnostics(RedguardSceneParts parts, ModelDocument scene, int lights,
        int markers, CultureInfo culture)
    {
        var diagnostics = new List<SceneDiagnostic>();
        var source = parts.Source;
        if (parts.Archive.Directory is null)
        {
            diagnostics.Add(RedguardSceneDiagnostics.Create(RedguardSceneDiagnostics.ArchiveUnavailable,
                string.Create(culture,
                    $"the map's {parts.Archive.ArchiveName} is unavailable ({parts.Archive.Reason}), so none of its " +
                    $"{source.Statics.Count} statics and objects with a mesh is placed; their rows stay native")));
        }

        var registryStatus = parts.Companions["registry"]?["status"]?.GetValue<string>();
        if (!string.Equals(registryStatus, "read", StringComparison.Ordinal))
        {
            diagnostics.Add(RedguardSceneDiagnostics.Create(RedguardSceneDiagnostics.RegistryUnavailable,
                string.Create(culture,
                    $"WORLD.INI is {registryStatus} ({parts.Companions["registry"]?["reason"]?.GetValue<string>()}): the map " +
                    $"is treated as unregistered (same-stem palette and optional same-stem WLD)")));
        }

        var unresolved = parts.StaticMeshes.Where(static mesh => !mesh.IsResolved)
            .Concat(parts.ObjectMeshes.Where(static mesh => mesh is { IsResolved: false }).Select(static mesh => mesh!))
            .ToList();
        if (unresolved.Count > 0)
        {
            var names = unresolved.Distinct<RedguardSceneMesh>(ReferenceEqualityComparer.Instance).ToList();
            diagnostics.Add(RedguardSceneDiagnostics.Create(RedguardSceneDiagnostics.MeshUnresolved,
                string.Create(culture,
                    $"{unresolved.Count} static and object row(s) of {names.Count} mesh name(s) resolve to no placeable " +
                    $"mesh and are kept in {RedguardSceneNativeState.StaticsKind} and {RedguardSceneNativeState.ObjectsKind} " +
                    $"only: {string.Join("; ", names.Take(16).Select(static mesh => mesh.Name + " (" + mesh.Reason + ")"))}" +
                    $"{(names.Count > 16 ? "; ..." : string.Empty)}")));
        }

        var placeholders = parts.Meshes.Where(static mesh =>
            mesh is { IsResolved: true, Origin: RedguardSceneMeshOrigin.Placeholder, Frame: null }).ToList();
        if (placeholders.Count > 0)
        {
            var uses = parts.StaticMeshes.Concat<RedguardSceneMesh?>(parts.ObjectMeshes)
                .Count(mesh => mesh is not null && placeholders.Contains(mesh));
            var detail = placeholders[0].Document!.SourceFormat == RedguardFxSceneMesh.Format
                ? "the 3dfx scene displays frame 0 of each loose mesh"
                : "the rest pose is frame 0 while the placeholder's bounds row names frame 1 (853 of 853 retail map " +
                  "placeholders; which frame RG.EXE draws for such a row is Open, O-4), the later frames are the .3DC " +
                  "reader's Step pose clip, and its UV and actor-scale qualifications stay that reader's diagnostics";
            diagnostics.Add(RedguardSceneDiagnostics.Create(RedguardSceneDiagnostics.PlaceholderKeyframe,
                string.Create(culture,
                    $"{uses} placement(s) of {placeholders.Count} empty ROB segment(s) are drawn from their loose .3DC: {detail}: " +
                    $"{string.Join(", ", placeholders.Take(16).Select(static mesh => mesh.Name))}")));
        }

        AddActorDiagnostics(diagnostics, parts, culture);
        var nonmesh = Enumerable.Range(0, source.Objects.Count).Count(k =>
            source.Objects[k] is var row && (!row.HasMesh || row.MeshStem.Length == 0) &&
            source.ObjectRestFrames[k] is null);
        if (nonmesh > 0)
        {
            diagnostics.Add(RedguardSceneDiagnostics.Create(RedguardSceneDiagnostics.ObjectsNative,
                string.Create(culture,
                    $"{nonmesh} object row(s) name no mesh and draw no actor (markers, emitters, lights, world entries, " +
                    $"objects without a rest frame) and are kept in {RedguardSceneNativeState.ObjectsKind} until Shared's " +
                    $"SceneMarker (SA-L2); none is drawn")));
        }

        var unplacedFlats = parts.FlatQuads.Count(static flat => !flat.IsResolved);
        if (unplacedFlats > 0)
        {
            var keys = string.Join("; ", parts.Flats.Where(static flat => !flat.IsResolved).Take(16)
                .Select(static flat => string.Create(CultureInfo.InvariantCulture,
                    $"{(flat.SizeSource == RedguardFxSceneBillboards.SizeSource ? "TEXBSI" : "TEXTURE")}.{flat.Archive:D3}#{flat.Record} ({flat.Reason})")));
            diagnostics.Add(RedguardSceneDiagnostics.Create(RedguardSceneDiagnostics.FlatUnresolved,
                string.Create(culture, $"{unplacedFlats} flat(s) name a texture that resolves to nothing: {keys}")));
        }

        var wrappedFlats = parts.Flats.Where(static flat => RedguardSceneFlats.FactorWraps(flat.ScaleWord)).ToList();
        if (wrappedFlats.Count > 0)
        {
            var notes = string.Join("; ", wrappedFlats.Take(16).Select(static flat => string.Create(
                CultureInfo.InvariantCulture,
                $"TEXTURE.{flat.Archive:D3}#{flat.Record} scale {flat.ScaleWord}: factor " +
                $"{RedguardSceneFlats.NativeUnitsPerTexel(flat.ScaleWord)}, " +
                $"{(flat.IsResolved ? "a 16-bit-wrapped giant drawn at that size" : "drawn as nothing (kept as a native row)")}")));
            diagnostics.Add(RedguardSceneDiagnostics.Create(RedguardSceneDiagnostics.FlatScaleWrapped,
                string.Create(culture,
                    $"{wrappedFlats.Count} flat key(s) carry a scale word for which 256 + scale is not positive, so " +
                    $"RG.EXE's 16-bit factor (256 + scale) & 0xFFFF applies as the engine computes it (no retail record " +
                    $"does this): {notes}{(wrappedFlats.Count > 16 ? "; ..." : string.Empty)}")));
        }

        var hardwareFlats = parts.FlatQuads.Count(static flat =>
            flat.IsResolved && flat.SizeSource == RedguardFxSceneBillboards.SizeSource);
        if (hardwareFlats > 0)
        {
            diagnostics.Add(RedguardSceneDiagnostics.Create(RedguardSceneDiagnostics.FlatPresentation,
                string.Create(culture, $"{hardwareFlats} RGFX billboard(s) show TEXBSI frame zero at their MPSF positions. " +
                    $"The scene uses the active palette, source color key, and FLAT opacity. Per-instance brightness, " +
                    $"fog and animation timing are omitted.")));
        }
        var placedFlats = parts.FlatQuads.Count(static flat => flat.IsResolved) - hardwareFlats;
        if (placedFlats > 0)
        {
            var scaledFlats = parts.FlatQuads.Count(static flat => flat is { IsResolved: true, ScaleWord: not 0 });
            diagnostics.Add(RedguardSceneDiagnostics.Create(RedguardSceneDiagnostics.FlatPresentation,
                string.Create(culture,
                    $"{placedFlats} flat(s) are billboard quads drawn as RG.EXE draws them: {RedguardSceneFlats.SizeRule} " +
                    $"({scaledFlats} carry a non-zero scale word); facing {RedguardSceneFlats.FacingEvidence}; full-bright " +
                    $"(unlit): {RedguardSceneFlats.LightEvidence}; still approximate: the GLB writer keeps the rest pose " +
                    $"(Degraded), the engine cycles multi-frame records where the quad shows frame 0, the engine's per-flat " +
                    $"haze is not drawn, and camera lean and shake are not modeled")));
        }

        var terrain = parts.Terrain;
        if (terrain.RequestedName is not null && !terrain.IsResolved && (!terrain.IsOptional || terrain.File is not null))
        {
            diagnostics.Add(RedguardSceneDiagnostics.Create(RedguardSceneDiagnostics.TerrainUnresolved,
                string.Create(culture,
                    $"the terrain {terrain.RequestedName} the companion plan names is not placed: {terrain.Reason}")));
        }

        if (lights > 0)
        {
            diagnostics.Add(RedguardSceneDiagnostics.Create(RedguardSceneDiagnostics.LightsNative, string.Create(culture,
                $"{lights} light(s) are kept as native rows ({RedguardSceneNativeState.LightsKind}: world, position, " +
                $"radius, color) until Shared's SceneLight (SA-L1); none is drawn and scene.lights is empty")));
        }

        if (markers > 0)
        {
            diagnostics.Add(RedguardSceneDiagnostics.Create(RedguardSceneDiagnostics.MarkersNative, string.Create(culture,
                $"{markers} marker(s) are kept as native rows ({RedguardSceneNativeState.MarkersKind}) until Shared's " +
                $"SceneMarker (SA-L2); scene.markers is empty")));
        }

        var ropes = DeclaredRows(source, "MPRP");
        if (ropes > 0)
        {
            diagnostics.Add(RedguardSceneDiagnostics.Create(RedguardSceneDiagnostics.RopesNative, string.Create(culture,
                $"{ropes} rope or chain row(s) (MPRP) are kept as a native span in {RedguardSceneNativeState.MapKind}; " +
                $"no rope is drawn")));
        }

        var collision = source.Chunks.Where(static chunk => chunk.Tag == "RAVC").Sum(static chunk => chunk.Length / 9);
        if (collision > 0)
        {
            diagnostics.Add(RedguardSceneDiagnostics.Create(RedguardSceneDiagnostics.CollisionNative,
                string.Create(culture,
                    $"{collision} collision sphere(s) (RAVC, anchored at model vertices whose model is not established) " +
                    $"are kept as a native span in {RedguardSceneNativeState.MapKind}; scene.collision is empty")));
        }

        var animation = source.Chunks.Where(static chunk => chunk.Tag == "RAGR").Sum(static chunk => (long)chunk.Length);
        if (animation > 0)
        {
            diagnostics.Add(RedguardSceneDiagnostics.Create(RedguardSceneDiagnostics.AnimationUndecoded,
                string.Create(culture,
                    $"RAGR ({animation} bytes): only each animated object's group 0 is read, for the frame it first shows " +
                    $"(R8); its clips are kept as a native span in {RedguardSceneNativeState.MapKind} and no RAGR " +
                    $"animation is played (actors are stills)")));
        }

        // Only images with an original count: a shaded terrain's variants (a world view's) are produced PNGs.
        var originals = scene.Images.Where(static image => image.Source?.Original is not null).ToList();
        var distinctImages = originals.Select(static image => image.Source!.Original!.Sha256)
            .Distinct(StringComparer.Ordinal).Count();
        if (distinctImages < originals.Count)
        {
            diagnostics.Add(new SceneDiagnostic(RedguardSceneDiagnostics.ImagesPerDocument,
                DocumentText.Raw(string.Create(culture,
                    $"{originals.Count} image rows carry {distinctImages} distinct originals: a texture used by several " +
                    $"placed documents is carried once per document (the composer shares resources per document); each " +
                    $"draws identically")), SceneDiagnosticSeverity.Information));
        }

        return diagnostics;
    }

    /// <summary>
    ///     The actor diagnostics: the Information <see cref="RedguardSceneDiagnostics.ActorRestFrames" /> when the map has
    ///     actor rows, and the Warning <see cref="RedguardSceneDiagnostics.AnimationsUnread" /> when the animation table was
    ///     refused.
    /// </summary>
    private static void AddActorDiagnostics(List<SceneDiagnostic> diagnostics, RedguardSceneParts parts,
        CultureInfo culture)
    {
        var source = parts.Source;
        if (source.Animations.Reason is { } refused)
        {
            diagnostics.Add(RedguardSceneDiagnostics.Create(RedguardSceneDiagnostics.AnimationsUnread,
                string.Create(culture,
                    $"the map's animation table (RAHD, RAAN, RAGR) does not read ({refused}), so no actor is drawn")));
            return;
        }

        var actorRows = source.ObjectActors.Count(static actor => actor is not null);
        if (actorRows == 0)
        {
            return;
        }

        var drawn = 0;
        var stills = new HashSet<RedguardSceneMesh>(ReferenceEqualityComparer.Instance);
        var reasons = new SortedDictionary<string, int>(StringComparer.Ordinal);
        for (var k = 0; k < source.Objects.Count; k++)
        {
            if (source.ObjectActors[k] is not { } actor)
            {
                continue;
            }

            if (parts.ObjectMeshes[k] is { IsResolved: true } mesh)
            {
                drawn++;
                stills.Add(mesh);
                continue;
            }

            var reason = actor.RestFrameReason ?? parts.ObjectMeshes[k]?.Reason ?? "unresolved";
            reasons[reason] = reasons.GetValueOrDefault(reason) + 1;
        }

        var missing = string.Join("; ", reasons.Take(8).Select(static pair =>
            string.Create(CultureInfo.InvariantCulture, $"{pair.Value} x {pair.Key}")));
        diagnostics.Add(new SceneDiagnostic(RedguardSceneDiagnostics.ActorRestFrames, DocumentText.Raw(string.Create(
            culture,
            $"{drawn} actor row(s) drawn at their RAGR group-0 rest frame, {stills.Count} distinct (mesh, frame) stills; " +
            $"{actorRows - drawn} row(s) without a drawn rest frame{(missing.Length > 0 ? ": " + missing : string.Empty)}; " +
            $"scripts are not run, so every actor row is drawn")), SceneDiagnosticSeverity.Information));
    }

    /// <summary>The u32 row count every chunk of a tag declares, summed (0 when absent or too short to hold one).</summary>
    private static long DeclaredRows(RedguardSceneSource source, string tag)
    {
        long total = 0;
        foreach (var chunk in source.Chunks)
        {
            if (chunk.Tag == tag && chunk.Length >= 4)
            {
                total += BinaryPrimitives.ReadUInt32LittleEndian(source.Bytes.Span.Slice(chunk.Offset, 4));
            }
        }

        return total;
    }
}
