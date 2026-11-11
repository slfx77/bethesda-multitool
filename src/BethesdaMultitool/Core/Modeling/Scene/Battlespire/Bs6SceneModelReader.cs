using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Core.Worlds.Battlespire;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Catalog;
using Slfx77.Multitool.Core.Models.Composition;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     The Battlespire level scene reader, <c>bmt.battlespire.bs6</c> (cut-2 SCENE-3D plan, slice S1; design section 3.8
///     and appendix C.1, "BS6 (flats become billboards)"): one level, a loose <c>.BS6</c> or a BS6.BSA entry, read as one
///     composed 3D document of its placed meshes and flats, registered in the <c>scene</c> registry only
///     (<see cref="BethesdaSceneRegistration" />).
/// </summary>
/// <remarks>
///     <para>
///         Reading: the game option must be absent, <c>auto</c> or Battlespire; the level is read under
///         <see cref="Bs6SceneFormat.MaximumSourceBytes" />, parsed by BMT's <c>Bs6File</c> and located chunk by chunk
///         (<see cref="Bs6SceneLevel" />; a GNRL chunk that does not span the level is refused). Each distinct LFIL name an
///         in-range OBJD uses is read once as its cut-1c XnGine document (<see cref="Bs6SceneMeshes" />, through the
///         context's companion resolver: 3D.BSA, 3D.BS6, loose), each distinct sprite of a FLAD GAME.EXE draws becomes one
///         billboard quad document (<see cref="Bs6SceneSprites" />, BSI.BSA), a FLAD it turns into a marker (object type
///         0x22, <see cref="Bs6FlatRules" />; 2,182 of the 2,272 retail FLADs) stays a native row
///         (<see cref="Bs6SceneNativeState.MarkersKind" />) and is never drawn, and the placements are composed through
///         Shared's <c>ModelSceneComposer</c> (<see cref="Bs6SceneComposition" />) with the transforms of
///         <see cref="Bs6SceneUnits" />. A level that places nothing at all is declined (NotSupported).
///     </para>
///     <para>
///         The document: the composition re-stated under this format id and the level's stem, with the meshes' units and
///         basis, the level's path and SHA-256 as provenance, the composed nodes, meshes, materials, images, palettes and
///         extras, the six conventional layer sets (<see cref="SceneLayerKinds" />; all empty: lights stay native rows
///         until SA-L1, a level has no marker, collision, editor or terrain node yet, and its ceilings are part of its
///         meshes, so the default-on <c>scene.ceilings</c> lists nothing), each distinct placed
///         document's native rows and diagnostics once (re-targeted through its first placement), and the scene's own
///         rows (<see cref="Bs6SceneNativeState" />) and diagnostics (<see cref="Bs6SceneDiagnostics" />). The census is
///         every chunk (<see cref="Bs6SceneCoverage" />). The per-item cache scope is passed to the mesh reads, which
///         take no state from it.
///     </para>
///     <para>
///         Inspection (<see cref="ModelReadPurpose.Inspection" />) decodes no pixel: the mesh reads and the sprites build
///         their images from headers alone and never reach the codec, so <see cref="SupportsInspectionWithoutPixelDecoding" />
///         holds; everything else is the same document a conversion read builds.
///     </para>
///     <para>
///         Lit (plan slice B10, owner decision OD-6): a reader created with a level's light
///         (<see cref="BattlespireLevelLight" />, which only the world view's source passes) draws every mesh face and drawn
///         flat at the HTBL row GAME.EXE gives it from the level ambient and the level's LITD point lights, through unlit
///         texture variants (<see cref="Bs6SceneLighting" />): each placement and drawn flat is lit on its own, placements
///         that draw the same rows share one document, and the composed scene binds one image row per variant
///         (<see cref="Bs6SceneLightBindings" />). It adds the lighting row (<see cref="Bs6SceneNativeState.LightingKind" />)
///         and notes. A read that decodes no pixel is never lit. The registered reader (<c>scene</c>, <c>mesh convert</c>,
///         GLB) has no light and, without the export light option, builds exactly the document it built before.
///     </para>
///     <para>
///         Exports (LIT-EXPORT stage 1): a read without a light of its own whose app options carry
///         <see cref="ClassicExportLight.AppOption" /> = <c>game</c> (a conversion's default; never an inspection) is read
///         lit by the level's OWN LEVELS.TXT line, found as the world view finds it: the first line whose level file has the
///         level's stem (<c>BattlespireWorldSource</c>), asked of the companion resolver as <c>LEVELS.TXT</c> beside the
///         level, its light <see cref="BattlespireWorldSource.LightOf" />. The read draws the world view's variants with the
///         export's two differences (<see cref="Bs6SceneLighting" />: texel 0 keyed on colour-keyed textures and flats,
///         Nearest samplers) and states its light row FIRST (<see cref="ClassicExportLight.BakedRow" />). A level no line
///         names (retail L4_OLD), or one read where no single LEVELS.TXT answers, is read unlit with the row
///         <see cref="ClassicExportLight.NotAppliedRow" /> (<see cref="ClassicExportLight.NoLevelsLineReason" />). With
///         <c>none</c> the read is today's unlit read with no row (the workflow adds the unlit export's row). A reader
///         created with a light (the world view's) ignores the option.
///     </para>
///     <para>
///         Palette light programs (palette light Stage A, adoption 7.4): a lit reader also given a drawing
///         <see cref="Bs6ScenePaletteLightRequest" /> (the world view's, when its palette light registry is attached) draws
///         the level by Shared programs instead of the variants (<see cref="Bs6ScenePaletteLight" />): one document per mesh
///         and per sprite, each OBJD's placement node named <see cref="Bs6ScenePaletteLight.PlacementName" /> and recorded in
///         the read's environment, which the reader checks with <see cref="ScenePaletteLightValidation.CheckDocument" /> and
///         then publishes through the request. A read whose programs do not build or check is read again with the variants,
///         and its notes say why.
///     </para>
/// </remarks>
public sealed class Bs6SceneModelReader : IModelSourceReader, IModelSourceFormatMetadataProvider
{
    /// <summary>The largest level the reader loads (<see cref="Bs6SceneFormat.MaximumSourceBytes" />).</summary>
    public const int MaximumSourceBytes = Bs6SceneFormat.MaximumSourceBytes;

    private readonly IXnGineTextureCodec _codec;
    private readonly BattlespireLevelLight? _light;
    private readonly Bs6ScenePaletteLightRequest? _paletteLight;

    /// <summary>Creates the reader with the production pixel codec.</summary>
    public Bs6SceneModelReader()
        : this(XnGineTextureCodec.Instance)
    {
    }

    /// <summary>Creates the reader with a given pixel codec (a spy in tests).</summary>
    /// <param name="codec">Every pixel operation the mesh and sprite reads perform.</param>
    internal Bs6SceneModelReader(IXnGineTextureCodec codec)
        : this(codec, null)
    {
    }

    /// <summary>Creates a lit reader with the production pixel codec (the world view's, see the type remarks).</summary>
    /// <param name="light">The level's light, or null for the unlit reader.</param>
    internal Bs6SceneModelReader(BattlespireLevelLight? light)
        : this(XnGineTextureCodec.Instance, light)
    {
    }

    /// <summary>
    ///     Creates a lit reader with the production pixel codec that draws by palette light programs when
    ///     <paramref name="paletteLight" /> draws (the world view's, see the type remarks).
    /// </summary>
    /// <param name="light">The level's light, or null for the unlit reader.</param>
    /// <param name="paletteLight">The world view's palette light inputs, or null for the variants.</param>
    internal Bs6SceneModelReader(BattlespireLevelLight? light, Bs6ScenePaletteLightRequest? paletteLight)
        : this(XnGineTextureCodec.Instance, light, paletteLight)
    {
    }

    /// <summary>Creates the reader with a given pixel codec and, for a lit read, the level's light.</summary>
    /// <param name="codec">Every pixel operation the mesh and sprite reads perform.</param>
    /// <param name="light">The level's light, or null for the unlit reader.</param>
    internal Bs6SceneModelReader(IXnGineTextureCodec codec, BattlespireLevelLight? light)
        : this(codec, light, null)
    {
    }

    /// <summary>Creates the reader with a given pixel codec, the level's light and the palette light inputs.</summary>
    /// <param name="codec">Every pixel operation the mesh and sprite reads perform.</param>
    /// <param name="light">The level's light, or null for the unlit reader.</param>
    /// <param name="paletteLight">The world view's palette light inputs, or null; read only with a light.</param>
    internal Bs6SceneModelReader(IXnGineTextureCodec codec, BattlespireLevelLight? light,
        Bs6ScenePaletteLightRequest? paletteLight)
    {
        ArgumentNullException.ThrowIfNull(codec);
        _codec = codec;
        _light = light;
        _paletteLight = light is null ? null : paletteLight;
    }

    /// <inheritdoc />
    public string FormatId => Bs6SceneFormat.FormatId;

    /// <inheritdoc />
    public bool SupportsInspectionWithoutPixelDecoding => true;

    /// <inheritdoc />
    public ModelSourceFormatMetadata FormatMetadata => Bs6SceneFormat.Metadata;

    /// <inheritdoc />
    public ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        return Bs6SceneModelProbe.Probe(candidate);
    }

    /// <inheritdoc />
    public ModelReadResult Read(ModelSourceItem item, ModelReadContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(context);
        if (item.Reference != context.Item.Reference || !ReferenceEquals(item.Source, context.Item.Source))
        {
            throw new ArgumentException("The reader and context must borrow the same source occurrence.", nameof(item));
        }

        cancellationToken.ThrowIfCancellationRequested();
        RequireBattlespire(context.AppOptions);
        if (item.Length > MaximumSourceBytes)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"The level declares {item.Length} bytes, more than the reader's {MaximumSourceBytes}-byte budget."));
        }

        context = WithCancellationAwareResolver(context);
        var bytes = ReadBounded(context.Input, MaximumSourceBytes, cancellationToken);
        var exportLight = ClassicExportLight.ModeOf(context.AppOptions);
        if (_light is null && exportLight == ClassicExportLightMode.Game &&
            context.Purpose != ModelReadPurpose.Inspection)
        {
            return ReadExport(item, context, bytes, cancellationToken);
        }

        var paletteLight = _light is not null && context.Purpose != ModelReadPurpose.Inspection ? _paletteLight : null;
        if (paletteLight is { Draws: true })
        {
            try
            {
                return Build(item, context, bytes, _light, paletteLight, null, cancellationToken);
            }
            catch (Exception error) when (error is InvalidDataException or ArgumentException or
                                              InvalidOperationException)
            {
                // The programs did not build or check: the same level with the baked variants, the reason in its notes.
                paletteLight = paletteLight with { Refusal = "the programs do not build or check: " + error.Message };
            }
        }

        return Build(item, context, bytes, _light, paletteLight, null, cancellationToken);
    }

    /// <summary>
    ///     An export read (see the type remarks): lit by the level's own LEVELS.TXT line with the export's variants and its
    ///     light row first, or, when no line names the level, unlit with the not-applied row first.
    /// </summary>
    private ModelReadResult ReadExport(ModelSourceItem item, ModelReadContext context, byte[] bytes,
        CancellationToken cancellationToken)
    {
        var fileName = Path.GetFileName(item.Reference.Path);
        var (row, reason) = LevelsLine(item, context, fileName, cancellationToken);
        if (row is null)
        {
            var unlit = Build(item, context, bytes, null, null, null, cancellationToken);
            return new ModelReadResult(ClassicExportLight.WithRow(unlit.Document,
                ClassicExportLight.NotAppliedRow(reason ?? ClassicExportLight.NoLevelsLineReason)), unlit.Coverage);
        }

        var light = BattlespireWorldSource.LightOf(row);
        var state = string.Create(CultureInfo.InvariantCulture,
            $"Battlespire {BattlespireWorldIds.Stem(fileName)}, {light.Source}, A {light.Ambient}, not under water");
        return Build(item, context, bytes, light, null, state, cancellationToken);
    }

    /// <summary>
    ///     The level's own LEVELS.TXT line (see the type remarks): the first line whose level file has the level's stem, in
    ///     the one <c>LEVELS.TXT</c> the companion resolver answers beside the level; null with the reason when there is
    ///     none (<see cref="ClassicExportLight.NoLevelsLineReason" />, followed by why when no table reads). The match is on
    ///     the stem alone: a later level of a name a line already names, which the world view leaves unlit
    ///     (<c>BattlespireWorldSource.LineOf</c>, Repeat above 0), takes the first level's line here, since a read cannot
    ///     tell whether its occurrence is the first of its name (stated in the format document, 2.2; no retail install
    ///     repeats a name).
    /// </summary>
    private static (BattlespireLevelRow? Row, string? Reason) LevelsLine(ModelSourceItem item, ModelReadContext context,
        string fileName, CancellationToken cancellationToken)
    {
        var culture = CultureInfo.InvariantCulture;
        var name = BattlespireLevelTable.FileName;
        IReadOnlyList<ModelSourceItem> found;
        try
        {
            found = context.CompanionResolver(item, name, cancellationToken).AsTask().GetAwaiter().GetResult();
        }
        catch (ArgumentException error)
        {
            return (null, ClassicExportLight.NoLevelsLineReason + " (the companion resolver refused " + name + ": " +
                          error.Message + ")");
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (found.Count != 1)
        {
            return (null, ClassicExportLight.NoLevelsLineReason + (found.Count == 0
                ? " (no " + name + " answers beside the level)"
                : string.Create(culture, $" ({found.Count} files answer {name})")));
        }

        if (found[0].Length > BattlespireLevelTable.MaximumBytes)
        {
            return (null, ClassicExportLight.NoLevelsLineReason + string.Create(culture,
                $" ({name} declares {found[0].Length} bytes, more than the {BattlespireLevelTable.MaximumBytes} read)"));
        }

        byte[] table;
        try
        {
            using var stream = found[0].OpenReadAsync(cancellationToken).AsTask().GetAwaiter().GetResult();
            table = ReadBounded(stream, BattlespireLevelTable.MaximumBytes, cancellationToken);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or
                                          NotSupportedException)
        {
            return (null, ClassicExportLight.NoLevelsLineReason + " (" + name + " does not read: " + error.Message + ")");
        }

        var stem = BattlespireWorldIds.Stem(fileName);
        foreach (var row in BattlespireLevelTable.Parse(table).Rows)
        {
            if (string.Equals(row.Stem, stem, StringComparison.Ordinal))
            {
                return (row, null);
            }
        }

        return (null, ClassicExportLight.NoLevelsLineReason);
    }

    /// <summary>
    ///     Builds the level's document from its bytes (see the type remarks): lit by <paramref name="light" />, by palette
    ///     light programs when <paramref name="paletteLight" /> draws, as an export with its light row first when
    ///     <paramref name="exportState" /> is given.
    /// </summary>
    /// <exception cref="InvalidDataException">A programmed read does not check (its message lists the problems).</exception>
    private ModelReadResult Build(ModelSourceItem item, ModelReadContext context, byte[] bytes,
        BattlespireLevelLight? light, Bs6ScenePaletteLightRequest? paletteLight, string? exportState,
        CancellationToken cancellationToken)
    {
        var fileName = Path.GetFileName(item.Reference.Path);
        var level = Bs6SceneLevel.Parse(bytes, fileName);
        var file = level.File;
        _ = Bs6SceneMemory.Measure(file, cancellationToken);
        var lighting = light is not null && context.Purpose != ModelReadPurpose.Inspection
            ? new Bs6SceneLighting(light, file.Lights, paletteLight, exportState is not null)
            : null;
        var meshes = new Bs6SceneMeshes(item, fileName, context, _codec, lighting, cancellationToken);
        var sprites = new Bs6SceneSprites(item, context, _codec, cancellationToken);

        var objectMeshes = new Bs6SceneMesh?[file.Objects.Count];
        for (var k = 0; k < objectMeshes.Length; k++)
        {
            var index = file.Objects[k].MeshIndex;
            if (index >= 0 && index < file.MeshNames.Count)
            {
                objectMeshes[k] = meshes.Resolve(file.MeshNames[index]);
            }
        }

        // GAME.EXE makes a FLAD whose FILN matches one of its nine marker tests object type 0x22, which it never draws:
        // such a FLAD stays a native row (a marker, with its kind) and its sprite is never asked for (Bs6FlatRules).
        var flatSprites = new Bs6SceneSprite?[file.Flats.Count];
        var flatMarkers = new Bs6FlatMarkerRule?[file.Flats.Count];
        for (var k = 0; k < flatSprites.Length; k++)
        {
            var spriteName = file.Flats[k].FileName;
            if (string.IsNullOrEmpty(spriteName))
            {
                continue;
            }

            flatMarkers[k] = Bs6FlatRules.MarkerRuleOf(spriteName);
            if (flatMarkers[k] is null)
            {
                flatSprites[k] = sprites.Resolve(spriteName);
            }
        }

        // A lit read lights every placement and drawn flat on its own, in OBJD and then FLAD order (the load order the
        // HTBL-less textures inherit by); an unlit read places each mesh's and sprite's one shape.
        lighting?.BeginPlacements(level.Sha256, meshes.Resolved.Select(static mesh => mesh.Placement)
            .Concat(sprites.Resolved.Select(static sprite => sprite.Placement)).OfType<ModelDocument>());
        var objectDocuments = new ModelDocument?[objectMeshes.Length];
        for (var k = 0; k < objectDocuments.Length; k++)
        {
            if (objectMeshes[k] is { Placement: { } shape })
            {
                objectDocuments[k] = lighting?.PlaceObject(shape, file.Objects[k], k, cancellationToken) ?? shape;
            }
        }

        var flatDocuments = new ModelDocument?[flatSprites.Length];
        for (var k = 0; k < flatDocuments.Length; k++)
        {
            if (flatSprites[k] is { Placement: { } shape })
            {
                flatDocuments[k] = lighting?.PlaceFlat(shape, file.Flats[k]) ?? shape;
            }
        }

        var environment = lighting?.BuildEnvironment();
        var programmed = lighting?.DrawsPrograms == true;
        var placements = Bs6SceneComposition.PlaceDocuments(file, objectDocuments, flatDocuments, programmed);
        if (placements.Count == 0)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"'{fileName}' places none of its {file.Objects.Count} placements and {file.Flats.Count} flats: no mesh " +
                $"or sprite resolves through the companions (3D.BSA, 3D.BS6, loose .3D, BSI.BSA)."));
        }

        var name = Path.GetFileNameWithoutExtension(fileName);
        var composed = Bs6SceneComposition.Compose(name, placements, item.Reference.ToString(), cancellationToken);
        var document = Restate(item, context, level, composed,
            new PlacedDocuments(objectMeshes, flatSprites, objectDocuments, flatDocuments), flatMarkers, meshes.Resolved,
            sprites.Resolved, lighting, cancellationToken);
        if (environment is not null)
        {
            var problems = ScenePaletteLightValidation.CheckDocument(document,
                id => string.Equals(id, environment.Id, StringComparison.Ordinal) ? environment : null);
            if (problems.Count != 0)
            {
                throw new InvalidDataException(string.Join(" ", problems));
            }

            paletteLight!.Publish(environment);
        }

        if (exportState is not null && lighting is not null)
        {
            // The export's light row goes first: the convert report shows the first source diagnostics.
            document = ClassicExportLight.WithRow(document, lighting.ExportRow(exportState));
        }

        var coverage = Bs6SceneCoverage.Build(item.Reference, level,
            objectMeshes.Select(static mesh => mesh is { IsResolved: true }).ToList(),
            objectMeshes.Select((mesh, k) => mesh is { IsResolved: true } ? null : ObjectReason(file, k, mesh)).ToList(),
            flatSprites.Select(static sprite => sprite is { IsResolved: true }).ToList(),
            flatSprites.Select((sprite, k) => sprite is { IsResolved: true } ? null : FlatReason(flatMarkers[k], sprite))
                .ToList(),
            cancellationToken);
        return new ModelReadResult(document, coverage);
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
    ///     Copies at most <paramref name="maximumBytes" /> from a stream and leaves it open.
    /// </summary>
    /// <param name="input">The stream.</param>
    /// <param name="maximumBytes">The budget.</param>
    /// <param name="cancellationToken">Cancels between reads.</param>
    /// <returns>The bytes.</returns>
    /// <exception cref="NotSupportedException">The stream holds more than <paramref name="maximumBytes" />.</exception>
    internal static byte[] ReadBounded(Stream input, int maximumBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumBytes);
        cancellationToken.ThrowIfCancellationRequested();
        using var output = new MemoryStream();
        var buffer = new byte[64 * 1024];
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = input.Read(buffer, 0, (int)Math.Min(buffer.Length, (long)maximumBytes - output.Length + 1));
            cancellationToken.ThrowIfCancellationRequested();
            if (count == 0)
            {
                break;
            }

            if (output.Length + count > maximumBytes)
            {
                throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                    $"The input exceeds its {maximumBytes}-byte budget."));
            }

            output.Write(buffer, 0, count);
        }

        return output.ToArray();
    }

    /// <summary>
    ///     Refuses a <c>bmt.game</c> option that names another game than Battlespire (absent and <c>auto</c> pass): BS6
    ///     levels are Battlespire's, so the user asserted a game the file cannot belong to.
    /// </summary>
    /// <param name="options">The read's app options.</param>
    /// <exception cref="ArgumentException">The option names another game.</exception>
    internal static void RequireBattlespire(IReadOnlyDictionary<string, string> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.TryGetValue(BethesdaModelRegistration.GameOption, out var value) ||
            string.Equals(value.Trim(), "auto", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (XnGineGameIdentity.TryParseXnGineGame(value, out var game) && game == BethesdaGame.Battlespire)
        {
            return;
        }

        throw new ArgumentException(
            $"A BS6 level is Battlespire's; the {BethesdaModelRegistration.GameOption} option '{value}' names another game.",
            nameof(options));
    }

    /// <summary>Why a FLAD is not placed: a marker GAME.EXE never draws, or its sprite's reason.</summary>
    private static string FlatReason(Bs6FlatMarkerRule? marker, Bs6SceneSprite? sprite)
    {
        return marker is not null
            ? "a marker ('" + marker.Name + "'): " + Bs6FlatRules.MarkerReason + "; kept in " +
              Bs6SceneNativeState.MarkersKind
            : sprite?.Reason ?? "the flat names no sprite";
    }

    private static string ObjectReason(Bs6File file, int k, Bs6SceneMesh? mesh)
    {
        var index = file.Objects[k].MeshIndex;
        return index < 0 || index >= file.MeshNames.Count
            ? string.Create(CultureInfo.InvariantCulture,
                $"IDFI {index} indexes outside the level's {file.MeshNames.Count}-name mesh list")
            : mesh?.Reason ?? "the mesh did not resolve";
    }

    private static ModelDocument Restate(ModelSourceItem item, ModelReadContext context, Bs6SceneLevel level,
        ModelCompositionResult composed, PlacedDocuments placed, IReadOnlyList<Bs6FlatMarkerRule?> flatMarkers,
        IReadOnlyList<Bs6SceneMesh> meshes, IReadOnlyList<Bs6SceneSprite> sprites, Bs6SceneLighting? lighting,
        CancellationToken cancellationToken)
    {
        var culture = CultureInfo.InvariantCulture;
        var scene = composed.Document;
        var objectMeshes = placed.ObjectMeshes;
        var flatSprites = placed.FlatSprites;
        var firstMaps = Bs6SceneComposition.FirstMaps(composed);
        var native = new List<SceneNativeState>(scene.NativeStates);
        var placedDiagnostics = new List<(string Owner, SceneDiagnostic Diagnostic)>();
        var meshRows = new JsonArray();
        var placementCounts = new Dictionary<Bs6SceneMesh, int>(ReferenceEqualityComparer.Instance);
        foreach (var mesh in objectMeshes)
        {
            if (mesh is not null)
            {
                placementCounts[mesh] = placementCounts.GetValueOrDefault(mesh) + 1;
            }
        }

        // A mesh's or sprite's native rows are re-targeted through the first placement of it, the document that
        // placement places: its shape in an unlit read, its first lit document in a lit one (lighting only appends, so
        // the shape's indices hold in every lit document).
        var firstMeshDocuments = FirstDocuments(objectMeshes, placed.ObjectDocuments);
        var firstSpriteDocuments = FirstDocuments(flatSprites, placed.FlatDocuments);
        foreach (var mesh in meshes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = new JsonObject
            {
                ["name"] = mesh.ListName,
                ["requested"] = mesh.RequestedName,
                ["companion"] = mesh.Item?.Reference.Path,
                ["recordBytes"] = mesh.RecordBytes,
                ["placements"] = placementCounts.GetValueOrDefault(mesh),
                ["resolved"] = mesh.IsResolved,
                ["reason"] = mesh.Reason
            };
            if (mesh.Document is { } document && firstMeshDocuments.TryGetValue(mesh, out var first) &&
                firstMaps.TryGetValue(first, out var map))
            {
                row["nativeRows"] = new JsonArray(native.Count, document.NativeStates.Count);
                foreach (var state in document.NativeStates)
                {
                    native.Add(Bs6SceneNativeState.Retarget(state, map.Map(state.Target)));
                }

                row["diagnosticCodes"] = new JsonArray(document.Diagnostics
                    .Select(static diagnostic => (JsonNode?)diagnostic.Code).ToArray());
                placedDiagnostics.AddRange(document.Diagnostics.Select(diagnostic => (mesh.RequestedName, diagnostic)));
            }

            meshRows.Add((JsonNode)row);
        }

        foreach (var sprite in sprites)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (sprite.Document is { } document && firstSpriteDocuments.TryGetValue(sprite, out var first) &&
                firstMaps.TryGetValue(first, out var map))
            {
                foreach (var state in document.NativeStates)
                {
                    native.Add(Bs6SceneNativeState.Retarget(state, map.Map(state.Target)));
                }

                placedDiagnostics.AddRange(document.Diagnostics.Select(diagnostic => (sprite.Name, diagnostic)));
            }
        }

        native.Add(Bs6SceneNativeState.Level(level, item.Reference, context.NativeDetail));
        native.Add(Bs6SceneNativeState.Placements(level, objectMeshes, lighting?.DrawsPrograms == true));
        native.Add(Bs6SceneNativeState.Flats(level, flatSprites, flatMarkers));
        native.Add(Bs6SceneNativeState.Markers(level, flatMarkers));
        native.Add(Bs6SceneNativeState.Lights(level));
        native.Add(Bs6SceneNativeState.Meshes(meshRows));
        var sceneDiagnostics = SceneDiagnostics(level, objectMeshes, flatSprites, flatMarkers, sprites, scene, culture);
        Bs6SceneLightSharing? sharing = null;
        if (lighting is not null)
        {
            // One image row per variant: the composer copies each lit document's images (Bs6SceneLightBindings).
            sharing = Bs6SceneLightBindings.Share(scene);
            native.Add(lighting.NativeRow(sharing));
            sceneDiagnostics.AddRange(lighting.Diagnostics(sharing));
        }

        // An export keeps one more place for its light row, which the read puts first after this.
        var reserved = lighting is { Export: true } ? 2 : 1;
        var diagnostics = new List<SceneDiagnostic>(scene.Diagnostics);
        if (diagnostics.Count + placedDiagnostics.Count + sceneDiagnostics.Count + reserved <=
            ModelDocument.MaximumDiagnostics)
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

            diagnostics.Add(Bs6SceneDiagnostics.Create(Bs6SceneDiagnostics.MeshDiagnosticsAggregated, string.Create(culture,
                $"{placedDiagnostics.Count} diagnostics of the placed documents are aggregated by code to stay inside the " +
                $"document's {ModelDocument.MaximumDiagnostics}-diagnostic bound")));
        }

        diagnostics.AddRange(sceneDiagnostics);
        var materials = sharing?.Materials ?? scene.Materials;
        var samplers = scene.Samplers;
        if (lighting is { Export: true })
        {
            // An export samples its variants Nearest (Bs6SceneLighting.NearestSamplers).
            (materials, samplers) = Bs6SceneLighting.NearestSamplers(materials, scene.Images, samplers);
        }

        return new ModelDocument(Bs6SceneFormat.FormatId, scene.Name, scene.Scenes, scene.Nodes, scene.Meshes,
            materials: materials, images: scene.Images, samplers: samplers,
            animations: scene.Animations,
            defaultSceneIndex: scene.DefaultSceneIndex, sourceIdentity: item.Reference.ToString(),
            extrasJson: scene.ExtrasJson, skins: scene.Skins, diagnostics: diagnostics, units: Bs6SceneUnits.Units,
            sourceBasis: Bs6SceneUnits.Basis, nativeStates: native,
            layerSets: scene.LayerSets.Concat(SceneLayerKinds.CreateLayerSets(static _ => [])),
            palettes: scene.Palettes, cameras: scene.Cameras)
        {
            SourceProvenance = new SceneSourceProvenance(item.Reference.Path, level.Sha256),
            ReflectedFaces = scene.ReflectedFaces
        };
    }

    /// <summary>The document each owner's first placement places, by owner.</summary>
    private static Dictionary<T, ModelDocument> FirstDocuments<T>(IReadOnlyList<T?> owners,
        IReadOnlyList<ModelDocument?> documents)
        where T : class
    {
        var first = new Dictionary<T, ModelDocument>(ReferenceEqualityComparer.Instance);
        for (var k = 0; k < owners.Count; k++)
        {
            if (owners[k] is { } owner && documents[k] is { } document)
            {
                first.TryAdd(owner, document);
            }
        }

        return first;
    }

    private static List<SceneDiagnostic> SceneDiagnostics(Bs6SceneLevel level, IReadOnlyList<Bs6SceneMesh?> objectMeshes,
        IReadOnlyList<Bs6SceneSprite?> flatSprites, IReadOnlyList<Bs6FlatMarkerRule?> flatMarkers,
        IReadOnlyList<Bs6SceneSprite> sprites, ModelDocument scene, CultureInfo culture)
    {
        var file = level.File;
        var diagnostics = new List<SceneDiagnostic>();
        var outOfRange = file.Objects.Count(placed => placed.MeshIndex < 0 || placed.MeshIndex >= file.MeshNames.Count);
        if (outOfRange > 0)
        {
            diagnostics.Add(Bs6SceneDiagnostics.Create(Bs6SceneDiagnostics.PlacementOutOfRange, string.Create(culture,
                $"{outOfRange} placement(s) index outside the level's {file.MeshNames.Count}-name mesh list and are kept in " +
                $"{Bs6SceneNativeState.PlacementsKind} only")));
        }

        var unresolved = objectMeshes.Where(static mesh => mesh is { IsResolved: false }).ToList();
        if (unresolved.Count > 0)
        {
            var names = unresolved.Select(static mesh => mesh!).DistinctBy(static mesh => mesh.ListName,
                StringComparer.OrdinalIgnoreCase).ToList();
            diagnostics.Add(Bs6SceneDiagnostics.Create(Bs6SceneDiagnostics.MeshUnresolved, string.Create(culture,
                $"{unresolved.Count} placement(s) of {names.Count} mesh name(s) resolve to no placeable mesh and are kept " +
                $"in {Bs6SceneNativeState.PlacementsKind} only: " +
                $"{string.Join("; ", names.Take(16).Select(static mesh => mesh.ListName + " (" + mesh.Reason + ")"))}" +
                $"{(names.Count > 16 ? "; ..." : string.Empty)}")));
        }

        var unplacedFlats = flatSprites.Count(static sprite => sprite is { IsResolved: false });
        if (unplacedFlats > 0)
        {
            var names = sprites.Where(static sprite => !sprite.IsResolved).ToList();
            diagnostics.Add(Bs6SceneDiagnostics.Create(Bs6SceneDiagnostics.FlatUnresolved, string.Create(culture,
                $"{unplacedFlats} flat(s) name a sprite that resolves to nothing: " +
                $"{string.Join("; ", names.Take(16).Select(static sprite => sprite.Name + " (" + sprite.Reason + ")"))}")));
        }

        var markers = flatMarkers.OfType<Bs6FlatMarkerRule>().ToList();
        if (markers.Count > 0)
        {
            var census = markers.GroupBy(static rule => rule.Name, StringComparer.Ordinal)
                .OrderByDescending(static group => group.Count()).ThenBy(static group => group.Key, StringComparer.Ordinal)
                .Select(group => string.Create(culture, $"{group.Key} x{group.Count()}"));
            diagnostics.Add(Bs6SceneDiagnostics.Create(Bs6SceneDiagnostics.FlatMarkers, string.Create(culture,
                $"{markers.Count} FLAD(s) are markers, kept in {Bs6SceneNativeState.MarkersKind} with their kind and " +
                $"position and not drawn ({string.Join(", ", census)}): {Bs6FlatRules.MarkerReason}")));
        }

        var placedFlats = flatSprites.Count(static sprite => sprite is { IsResolved: true });
        if (placedFlats > 0)
        {
            diagnostics.Add(Bs6SceneDiagnostics.Create(Bs6SceneDiagnostics.FlatPresentation, string.Create(culture,
                $"{placedFlats} flat(s) are billboard quads drawn as GAME.EXE draws them in its default state: anchor " +
                $"{Bs6SceneSprites.AnchorRule}; facing {Bs6SceneSprites.FacingEvidence}; size " +
                $"{Bs6SceneSprites.SizeRuleId}, {Bs6SceneSprites.SizeRule}; other game states are recorded per flat " +
                $"(stateNote in {Bs6SceneNativeState.FlatsKind}), not applied; still approximate: the GLB writer keeps " +
                $"the rest pose (Degraded), and the engine cycles multi-frame sprites where the quad shows frame 0")));
        }

        var scaled = file.Flats.Where((flat, k) => flatSprites[k] is { IsResolved: true } && flat.Scale != 0).Count();
        if (scaled > 0)
        {
            diagnostics.Add(Bs6SceneDiagnostics.Create(Bs6SceneDiagnostics.FlatScaleUnapplied, string.Create(culture,
                $"{scaled} placed flat(s) carry a non-zero SCAL; it is kept in {Bs6SceneNativeState.FlatsKind} and not " +
                $"applied (SCAL is not the size: GAME.EXE adds a constant 0 to a FLAT's size, 0x3DBBE, and SCAL is 0 on " +
                $"2,262 of 2,272 retail flats)")));
        }

        var frame0 = sprites.Where(static sprite => sprite.IsFrame0).Select(static sprite => sprite.Name).ToList();
        if (frame0.Count > 0)
        {
            diagnostics.Add(Bs6SceneDiagnostics.Create(Bs6SceneDiagnostics.FlatFrame0, string.Create(culture,
                $"{frame0.Count} flat sprite(s) hold more than frame 0 and show image 0 frame 0 (derivation " +
                $"{XnGineModelTextures.Frame0Recipe}, Degraded in both writers): {string.Join(", ", frame0.Take(16))}")));
        }

        if (file.Lights.Count > 0)
        {
            diagnostics.Add(Bs6SceneDiagnostics.Create(Bs6SceneDiagnostics.LightsNative, string.Create(culture,
                $"{file.Lights.Count} light(s) are kept as native rows ({Bs6SceneNativeState.LightsKind}: position, " +
                $"brightness, radius) until Shared's SceneLight (SA-L1); none is drawn")));
        }

        // A lit read's variants are derived images with no original; they are counted by the lighting notes.
        var originals = scene.Images.Where(static image => image.Source?.Original is not null).ToList();
        var distinctImages = originals.Select(static image => image.Source?.Original?.Sha256)
            .Distinct(StringComparer.Ordinal).Count();
        if (distinctImages < originals.Count)
        {
            diagnostics.Add(new SceneDiagnostic(Bs6SceneDiagnostics.ImagesPerMesh,
                DocumentText.Raw(string.Create(culture,
                $"{originals.Count} image rows carry {distinctImages} distinct originals: an image used by several " +
                $"placed meshes is carried once per mesh document (the composer shares resources per document); each " +
                $"draws identically")), SceneDiagnosticSeverity.Information));
        }

        return diagnostics;
    }

    /// <summary>Per OBJD and per FLAD: what it resolved to and the document it places (null for none).</summary>
    /// <param name="ObjectMeshes">Per OBJD, its mesh resolution.</param>
    /// <param name="FlatSprites">Per FLAD, its sprite resolution.</param>
    /// <param name="ObjectDocuments">Per OBJD, the document it places.</param>
    /// <param name="FlatDocuments">Per FLAD, the document it places.</param>
    private sealed record PlacedDocuments(
        IReadOnlyList<Bs6SceneMesh?> ObjectMeshes,
        IReadOnlyList<Bs6SceneSprite?> FlatSprites,
        IReadOnlyList<ModelDocument?> ObjectDocuments,
        IReadOnlyList<ModelDocument?> FlatDocuments);
}
