using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using BethesdaMultitool.Core.WorldData.ObjectLod;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Catalog;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     Reads bounded Gamebryo keys directly into Shared ModelDocument through one decoded scene pipeline. The
///     content probe owns key and root admission. K3 legacy scenes use strict old-layout decoding for every block,
///     then the same geometry, material, skin, layer and expressible-animation readers as modern scenes. K4 Skyrim LE
///     scenes (20.2.0.7, user 12, BS 83) take the same pipeline; their geometry links its shader and alpha
///     properties directly (<see cref="NifModelPropertyResolver" />) and the Skyrim shaders are typed by
///     <see cref="NifSkyrimShaderMaterial" />. K5 Skyrim SE scenes (20.2.0.7, user 12, BS 100) take it too: their
///     BSTriShape geometry is read from its own vertex data or, when skinned, from its NiSkinPartition's
///     (<see cref="NifSkyrimSeShapeData" />), and the shader rules TESV.exe established are applied as Assumed. K6
///     Fallout 4 scenes (20.2.0.7, user 12, BS 130) take it too: BSTriShape, BSSubIndexTriShape and BSMeshLODTriShape
///     from their own BSVertexData, BSSkin skins from the vertex lanes, and the shaders through the material file their
///     Name names when it resolves (<see cref="NifFallout4ShaderMaterial" />), every Fallout 4 rule Assumed. K7 Fallout 76
///     scenes (20.2.0.7, user 12, BS 155) take it too: BSTriShape and BSSubIndexTriShape from the same BSVertexData
///     behind their Bounding Box, BSSkin skins from the vertex lanes, and the shaders from the material file a named
///     shader names or from an unnamed shader's own data (<see cref="NifFallout76ShaderMaterial" />), every Fallout 76
///     rule Assumed. K8 Morrowind scenes (NetImmerse 4.0.0.2) take it too: the decoder measures the stream, whose blocks
///     carry their own type names and no sizes (<see cref="NifInlineTypeStream" />), each type admitted by
///     <see cref="NifModelProbe.MorrowindBlockTypeRejection" /> before it is walked, and every block then decodes
///     strictly; the geometry under a RootCollisionNode is typed as collision, the controllers that predate interpolators
///     stay native (NiUVController excepted), and the Morrowind rules not read from Morrowind.exe are Assumed. K9 Oblivion
///     Gamebryo 10.x scenes (10.0.1.0 to 10.2.0.0, <see cref="NifModelProbe.OblivionTenKeys" />) take it as legacy scenes:
///     each key's bound is applied to the header's type table before any block is decoded, the decoder measures every
///     block (<see cref="NifUnsizedBlockStream" />: the header stores no block sizes), every block decodes strictly, and
///     the animation stage maps no clip at these keys. K10 Starfield scenes (20.2.0.7, user 12, BS 172, 173 and 175)
///     take the user-12 pipeline: each placed BSGeometry is typed from the external <c>.mesh</c> its LOD slot 0 names,
///     read through this read's companion resolver (<see cref="NifModelTextureSource.ReadStarfieldMesh" />) and built
///     by the lone <c>.mesh</c> reader's decoder and builder (<see cref="NifStarfieldGeometryData" />); its shader
///     names a CE2 material that is not composed, so it draws a neutral placeholder
///     (<see cref="NifStarfieldShaderMaterial" />); its BSSkin skin stays native; BSWeakReferenceNode references are
///     reported, not drawn (<see cref="NifStarfieldSceneFacts" />). The Starfield rules not read from Starfield.exe are
///     Assumed.
/// </summary>
/// <remarks>
///     Original native state and named coverage reasons retain vocabulary gaps, including Havok, particles and
///     texture flips. Legacy tangent attachments keep both raw streams; normal companions have separate engine-
///     convention provenance. A clip stream still requires its independently resolved skeleton. Reader budgets,
///     borrowed source/cache lifetime, cancellation and pixel-free inspection are unchanged.
///     Conversion may additionally recontainerize an admitted finite DXGI10 surface as HALF EXR through
///     <see cref="INifTextureCodec" />. Inspection and preview retain original images without encoding. Source
///     numeric domains and metadata remain unchanged; fallback allocation obeys the shared read-cache budget.
/// </remarks>
public sealed class NifModelReader : IModelSourceReader, IModelSourceFormatMetadataProvider
{
    /// <summary>The largest NIF the reader loads; larger inputs are refused before any allocation beyond it.</summary>
    public const int MaximumSourceBytes = 256 * 1024 * 1024;

    /// <summary>
    ///     The most blocks one file may declare: one native-state row per block plus the header row must fit
    ///     <see cref="ModelDocument.MaximumNativeStates" />, which also keeps the census inside
    ///     <see cref="ModelSourceCoverage.MaximumElements" />. The per-primitive, per-material, per-image, per-skin and
    ///     per-clip rows are checked once they are known (<see cref="CheckRowBudget" />), and a file whose rows together
    ///     exceed the budget is not supported.
    /// </summary>
    public const int MaximumBlocks = ModelDocument.MaximumNativeStates - 1;

    /// <summary>Diagnostic code for a block kept as native state from a partial (tolerant) decode.</summary>
    public const string DecodeIncompleteDiagnostic = "bmt.nif.decode-incomplete";

    private const int MaximumDecodeDiagnostics = 256;

    private readonly INifTextureCodec _codec;

    /// <summary>Creates the reader with the production texture codec.</summary>
    public NifModelReader()
        : this(NifTextureCodec.Instance)
    {
    }

    /// <summary>Creates the reader with an explicit texture codec (a counting seam for tests).</summary>
    internal NifModelReader(INifTextureCodec codec)
    {
        ArgumentNullException.ThrowIfNull(codec);
        _codec = codec;
    }

    /// <inheritdoc />
    public string FormatId => "bmt.nif";

    /// <inheritdoc />
    /// <remarks>
    ///     No stage decodes pixels: DDS descriptors come from header inspection and the BC1 selector scan, and a DDX's
    ///     block relayout is allowed during inspection (plan decisions, 2026-09-24).
    /// </remarks>
    public bool SupportsInspectionWithoutPixelDecoding => true;

    /// <inheritdoc />
    public ModelSourceFormatMetadata FormatMetadata => NifModelFormatMetadata.Description;

    /// <inheritdoc />
    public ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        return NifModelProbe.Probe(candidate);
    }

    /// <inheritdoc />
    public ModelReadResult Read(ModelSourceItem item, ModelReadContext context, CancellationToken cancellationToken)
    {
        return ReadCore(item, context, cancellationToken, allowDistantInstances: true);
    }

    /// <summary>Reads an instanced mesh using this codec, refusing recursive distant-object payloads.</summary>
    internal ModelReadResult ReadObjectLodCompanion(ModelSourceItem item, ModelReadContext context,
        CancellationToken cancellationToken)
    {
        return ReadCore(item, context, cancellationToken, allowDistantInstances: false);
    }

    private ModelReadResult ReadCore(ModelSourceItem item, ModelReadContext context,
        CancellationToken cancellationToken, bool allowDistantInstances)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(context);
        if (item.Reference != context.Item.Reference || !ReferenceEquals(item.Source, context.Item.Source))
        {
            throw new ArgumentException("The reader and context must borrow the same source occurrence.",
                nameof(item));
        }

        var cache = context.CacheScope switch
        {
            NifModelReadCache nif => nif,
            BethesdaModelReadCache composite => composite.Nif,
            _ => throw new ArgumentException(
                "NIF reading requires a fresh BethesdaModelReadCache (or its NifModelReadCache part).", nameof(context))
        };

        cache.Bind(item.Reference);
        cancellationToken.ThrowIfCancellationRequested();
        var units = NifModelUnits.Resolve(context.AppOptions);
        var platform = NifPackedPlatformOption.Resolve(context.AppOptions);
        if (item.Length > MaximumSourceBytes)
        {
            throw new NotSupportedException(
                $"The NIF declares {item.Length} bytes, more than the reader's {MaximumSourceBytes}-byte budget.");
        }

        var bytes = ReadBytes(context.Input, MaximumSourceBytes, cancellationToken);
        var sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var info = NifParser.Parse(bytes)
                   ?? throw new InvalidDataException("The NIF header could not be parsed (truncated or malformed).");
        units = NifModelUnits.Resolve(context.AppOptions, info, item.Reference.Path);
        if (NifModelProbe.ScopeRejection(info.BinaryVersion, info.UserVersion, info.BsVersion, info.IsBigEndian)
            is { } rejection)
        {
            throw new NotSupportedException(rejection);
        }

        if (!allowDistantInstances &&
            (!NifModelProbe.IsFallout76Key(info.BinaryVersion, info.UserVersion, info.BsVersion, info.IsBigEndian) ||
             info.Blocks.Any(static block => block.TypeName == ObjectLodInstancedBlock.InstancedNodeType)))
        {
            throw new NotSupportedException(
                "A distant-object mesh must be a Fallout 76 NIF without nested distant-object instances.");
        }

        if (info.BlockCount > MaximumBlocks)
        {
            throw new NotSupportedException(
                $"The NIF declares {info.BlockCount} blocks, more than the {MaximumBlocks} the model budgets allow.");
        }

        if (NifModelProbe.LegacyBlockTableRejection(bytes, info) is { } legacyRejection)
        {
            throw new NotSupportedException(legacyRejection);
        }

        var schema = NifSchema.LoadEmbedded();
        var morrowind = NifModelProbe.IsMorrowindKey(info.BinaryVersion, info.UserVersion, info.BsVersion,
            info.IsBigEndian);

        // Cut-2 package K8: a 4.0.0.2 stream is measured by the decoder, each inline type admitted before it is walked.
        var decoder = new NifBlockDecoder(schema, info, bytes,
            morrowind ? NifModelProbe.MorrowindBlockTypeRejection : null);
        var footer = decoder.ValidateLayout();
        var census = NifModelCoverage.Census(decoder.Header);
        var isAnimationStream = IsAnimationStream(schema, info, footer);
        if (!isAnimationStream &&
            NifModelProbe.GraphScopeRejection(info.BinaryVersion, info.UserVersion, info.BsVersion, info.IsBigEndian,
                info.Blocks.Select(static block => block.TypeName)) is { } graphRejection)
        {
            throw new NotSupportedException(graphRejection);
        }

        if (isAnimationStream &&
            NifModelProbe.AnimationStreamRejection(info.BinaryVersion, info.UserVersion, info.BsVersion,
                info.IsBigEndian, info.Blocks.Select(static block => block.TypeName)) is { } typeRejection)
        {
            throw new NotSupportedException(typeRejection);
        }

        var legacySceneGraph = !isAnimationStream &&
                               NifModelProbe.IsLegacySceneGraphKey(info.BinaryVersion, info.UserVersion, info.BsVersion,
                                   info.IsBigEndian);
        var blocks = DecodeBlocks(decoder, schema, info, legacySceneGraph || morrowind, cancellationToken);
        var state = new NifModelReadState(item, context.NativeDetail, bytes, sha256, info, schema, decoder, footer,
            blocks);
        if (isAnimationStream)
        {
            return NifModelAnimationStreamReader.Read(FormatId, state, context, cache, census, units, platform,
                cancellationToken);
        }

        var reachable = NifModelCoverage.ReferenceReachability(blocks, footer.Roots, cancellationToken);
        var palette = NifModelPaletteNames.Read(state, reachable, cancellationToken);
        var graph = NifModelNodeReader.Read(state, palette, cancellationToken);
        state.Diagnostics.AddRange(graph.Diagnostics);
        state.Diagnostics.AddRange(palette.Diagnostics);
        AddDecodeDiagnostics(state);

        var billboardSource = NifModelBillboardSource.Resolve(info, context.AppOptions, platform);
        var layers = NifModelLayerReader.Read(state, graph, billboardSource, cancellationToken);
        var skins = new NifModelSkinReader(state, graph, cancellationToken);
        var textures = new NifModelTextureSource(state, context, cache, _codec, cancellationToken);
        var materials = new NifModelMaterialReader(state, graph, textures, cancellationToken);
        var geometry = NifModelGeometryReader.Read(state, graph, materials.Resolve, skins, platform,
            textures.ReadStarfieldMesh, cancellationToken);
        var materialResult = materials.Complete();
        var textureResult = textures.Complete();
        var skinResult = skins.Complete();
        state.Diagnostics.AddRange(geometry.Diagnostics);
        state.Diagnostics.AddRange(materialResult.Diagnostics);
        state.Diagnostics.AddRange(textureResult.Diagnostics);
        state.Diagnostics.AddRange(skinResult.Diagnostics);
        state.Diagnostics.AddRange(layers.Diagnostics);
        state.Diagnostics.AddRange(NifStarfieldSceneFacts.Diagnostics(state, graph));
        var paletteDispositions = NifModelPaletteNames.Dispositions(graph);
        graph = NifModelNodeReader.WithPlacements(graph, new NifModelNodePlacements(geometry.MeshByNode,
            skinResult.SkinByNode, skinResult.JointNodes, layers.BillboardByNode));

        // Cut-1b slice 10: the animation stage runs on the placed graph with the cut-1a targets, unconditionally.
        var targets = NifModelPropertyTargets.FromResults(materialResult, geometry);
        var animation = NifModelAnimationReader.ReadNif(state, graph, targets, platform, cancellationToken);

        // MW-K8 (R6): a 4.0.0.2 file's text keys are typed as Morrowind.exe's parser reads them (rows and diagnostics
        // only; no clip, window or phase follows from them).
        var tes3TextKeys = NifModelTes3TextKeys.Read(state, cancellationToken);
        state.Diagnostics.AddRange(tes3TextKeys.Diagnostics);

        // Cut 2: the cameras, after the animation stage, whose clips decide whether a camera node's rotation is driven.
        var cameras = NifModelCameraReader.Read(state, graph, animation.Clips, cancellationToken);
        CheckRowBudget(blocks.Length, geometry.PrimitiveRows.Count, materialResult.NativeRows.Count,
            textureResult.NativeRows.Count, skinResult.NativeRows.Count, animation.Clips.Count, 0,
            cameras.NativeRows.Count, tes3TextKeys.NativeRows.Count);
        state.Diagnostics.AddRange(NifModelAnimationDiagnostics.ForClassifications(animation.Clips.Count,
            NifModelAnimationCoverage.ClassifyFile(state, animation, cancellationToken)));
        state.Diagnostics.AddRange(
            NifModelBillboardScaleSign.Report(graph, layers, animation.Clips, cancellationToken));
        state.Diagnostics.AddRange(NifModelLinearSlotDiagnostics.Report(graph, animation.Clips, cancellationToken));
        state.Diagnostics.AddRange(cameras.Diagnostics);
        graph = NifModelNodeReader.WithCameras(graph, cameras.PlacementByBlock);

        var distantInstances = NifDistantObjectInstances.Read(state, graph, animation.Clips, context, cache, this,
            cancellationToken);

        var dispositions = MergeDispositions(geometry.Dispositions, materialResult.Dispositions,
            textureResult.Dispositions, skinResult.Dispositions, layers.Dispositions, paletteDispositions,
            animation.Dispositions, cameras.Dispositions);
        if (distantInstances is not null)
        {
            dispositions[distantInstances.BlockIndex] =
                NifModelBlockDisposition.NativeOnly(distantInstances.CoverageReason);
        }

        var particleOnly = NifModelAnimationCoverage.ParticleReach(state, cancellationToken);
        var cameraFovOnly = NifModelAnimationCoverage.CameraFovReach(state, cancellationToken);
        var classifications = new ModelSourceClassification[blocks.Length];
        for (var i = 0; i < classifications.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            classifications[i] = NifModelCoverage.Classify(schema, i, blocks[i].Type,
                graph.OccurrencesByBlock[i].Count > 0, reachable[i],
                dispositions.TryGetValue(i, out var disposition) ? disposition : null, particleOnly.Contains(i),
                cameraFovOnly.Contains(i));
        }

        var clipRows = NifModelAnimationNativeState.Build(state, animation, 0, cancellationToken);
        var prebuiltRows = materialResult.NativeRows.Concat(textureResult.NativeRows).Concat(skinResult.NativeRows)
            .Concat(clipRows).Concat(cameras.NativeRows).Concat(tes3TextKeys.NativeRows).ToArray();
        var nativeStates = NifModelNativeState.Build(state, graph, geometry, prebuiltRows,
            FedTargets(materialResult, textureResult, skinResult, layers), layers.NodeFactsByBlock, cancellationToken);
        var name = Path.GetFileNameWithoutExtension(item.Reference.Path);

        // Cut-2 package K5: proxy joints are appended last, so every stage above saw only the walked nodes.
        var nodes = NifModelNodeReader.WithProxyJoints(graph.Nodes, skinResult.ProxyJoints);
        var document = new ModelDocument(FormatId, name, [new SceneDefinition(name, graph.RootNodeIndices)],
            nodes, geometry.Meshes, materialResult.Materials, textureResult.Images, materialResult.Samplers,
            animation.Clips, sourceIdentity: item.Reference.ToString(), skins: skinResult.Skins,
            diagnostics: state.Diagnostics, units: units, sourceBasis: NifModelUnits.Basis, nativeStates: nativeStates,
            layerSets: layers.LayerSets, cameras: cameras.Cameras)
        {
            SourceProvenance = new SceneSourceProvenance(item.Reference.Path, sha256),
            ReflectedFaces = billboardSource.ReflectedFaces
        };
        var coverage = NifModelCoverage.Build(item.Reference, decoder.Header, census, classifications,
            cancellationToken);
        if (distantInstances is not null)
        {
            document = distantInstances.Compose(document, cancellationToken);
        }

        return new ModelReadResult(document, coverage);
    }

    /// <summary>Copies at most the budget from the borrowed stream and leaves it open on every outcome.</summary>
    /// <exception cref="NotSupportedException">The stream holds more than <paramref name="maximumBytes" />.</exception>
    internal static byte[] ReadBytes(Stream input, int maximumBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        using var output = new MemoryStream();
        var buffer = new byte[64 * 1024];
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = input.Read(buffer, 0, (int)Math.Min(buffer.Length, (long)maximumBytes - output.Length + 1));
            if (count == 0)
            {
                break;
            }

            if (output.Length + count > maximumBytes)
            {
                throw new NotSupportedException(
                    $"The NIF exceeds the reader's {maximumBytes}-byte budget.");
            }

            output.Write(buffer, 0, count);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return output.ToArray();
    }

    /// <summary>
    ///     The native-state row budget (plan section 2.3; cut-1b slice 10; cut 2): one header row, one row per block, per
    ///     emitted primitive, material, image and skin, one <c>bmt.nif.animation.clip</c> row per clip, for a <c>.kf</c>
    ///     the <c>bmt.nif.animation.skeleton</c> row, and one <see cref="NifModelCameraReader.Kind" /> row per camera must
    ///     together fit <see cref="ModelDocument.MaximumNativeStates" />.
    /// </summary>
    /// <param name="blocks">The file's blocks.</param>
    /// <param name="primitives">The primitive rows.</param>
    /// <param name="materials">The material rows.</param>
    /// <param name="images">The image rows.</param>
    /// <param name="skins">The skin rows.</param>
    /// <param name="clips">The clips (one row each).</param>
    /// <param name="skeletonRows">1 for a <c>.kf</c> (its skeleton provenance row), 0 for a scene graph.</param>
    /// <param name="cameras">The typed cameras (one row each; 0 for a <c>.kf</c>).</param>
    /// <param name="textKeyRows">The Morrowind text-key rows (<see cref="NifModelTes3TextKeys" />; 0 elsewhere).</param>
    /// <exception cref="NotSupportedException">The rows exceed the budget.</exception>
    internal static void CheckRowBudget(int blocks, int primitives, int materials, int images, int skins, int clips,
        int skeletonRows, int cameras = 0, int textKeyRows = 0)
    {
        var rowCount = 1L + blocks + primitives + materials + images + skins + clips + skeletonRows + cameras +
                       textKeyRows;
        if (rowCount > ModelDocument.MaximumNativeStates)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"The NIF's {blocks} blocks, {primitives} primitives, {materials} materials, {images} images, " +
                $"{skins} skins, {clips} clips, {skeletonRows} skeleton row(s), {cameras} camera(s) and " +
                $"{textKeyRows} text-key row(s) need more native-state rows than the " +
                $"{ModelDocument.MaximumNativeStates} a document allows."));
        }
    }

    /// <summary>
    ///     Classifies the footer roots (plan section 1, self-check 7; cut-1b slice 10): true for a <c>.kf</c> animation
    ///     stream, whose every root is an NiControllerSequence; false for a scene graph, whose every root must be an
    ///     NiAVObject.
    /// </summary>
    /// <param name="schema">The nif.xml definitions.</param>
    /// <param name="info">NifParser's header and block table.</param>
    /// <param name="footer">The validated footer.</param>
    /// <returns>True for a <c>.kf</c> animation stream.</returns>
    /// <exception cref="NotSupportedException">
    ///     An animation-sequence root sits beside a root that is not an NiControllerSequence (or is itself an NiSequence
    ///     that is not one).
    /// </exception>
    /// <exception cref="InvalidDataException">A scene-graph root is not an NiAVObject.</exception>
    internal static bool IsAnimationStream(NifSchema schema, NifInfo info, NifFooter footer)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(footer);
        string? sequenceRoot = null;
        foreach (var root in footer.Roots)
        {
            var type = info.Blocks[root].TypeName;
            if (NifModelProbe.IsAnimationRoot(type))
            {
                sequenceRoot ??= type;
            }
        }

        if (sequenceRoot is not null)
        {
            foreach (var root in footer.Roots)
            {
                if (!NifModelProbe.IsAnimationStreamRoot(info.Blocks[root].TypeName))
                {
                    throw new NotSupportedException(NifModelProbe.MixedRootsReason(sequenceRoot));
                }
            }

            return true;
        }

        for (var i = 0; i < footer.Roots.Count; i++)
        {
            var root = footer.Roots[i];
            var type = info.Blocks[root].TypeName;
            if (!schema.Inherits(type, "NiAVObject"))
            {
                throw new InvalidDataException(
                    $"NIF footer root {i} is block {root} ({type}), which is not an NiAVObject.");
            }
        }

        return false;
    }

    /// <summary>
    ///     Decodes every block once: NiNode subclasses and the geometry types strictly, every other block tolerantly (a
    ///     strict failure is corrupt input); every block of a 20.0.0.4 scene graph strictly (cut-2 slice K1), and since
    ///     cut-2 package K8 every block of a 4.0.0.2 scene graph.
    /// </summary>
    /// <param name="decoder">The block decoder.</param>
    /// <param name="schema">The nif.xml definitions.</param>
    /// <param name="info">NifParser's header and block table.</param>
    /// <param name="everyBlockStrict">
    ///     True for a 20.0.0.4 scene graph: its header stores no block sizes, so each block's size is the legacy measure
    ///     walk's alone and every block, whatever its type, must decode exactly against it; a block that does not would
    ///     misplace every later block. True for a 4.0.0.2 scene graph too (cut-2 package K8) and for a Gamebryo 10.x scene
    ///     graph (cut-2 package K9, a legacy scene-graph key), whose sizes are the decoder's own measure: the strict decode
    ///     then checks every link against the whole block table.
    /// </param>
    /// <param name="cancellationToken">Observed per block.</param>
    /// <exception cref="InvalidDataException">A strictly decoded block does not decode exactly.</exception>
    internal static NifDecodedBlock[] DecodeBlocks(NifBlockDecoder decoder, NifSchema schema, NifInfo info,
        bool everyBlockStrict, CancellationToken cancellationToken)
    {
        var blocks = new NifDecodedBlock[info.Blocks.Count];
        for (var i = 0; i < blocks.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var type = info.Blocks[i].TypeName;
            var mode = everyBlockStrict || schema.Inherits(type, "NiNode") || NifModelGeometryReader.IsStrictType(type)
                ? NifDecodeMode.Strict
                : NifDecodeMode.Tolerant;
            try
            {
                blocks[i] = decoder.Decode(i, mode);
            }
            catch (NifDecodeException failure)
            {
                throw new InvalidDataException(failure.Message, failure);
            }
        }

        return blocks;
    }

    /// <summary>Adds one diagnostic per block kept from a partial decode (bounded, with one overflow row).</summary>
    internal static void AddDecodeDiagnostics(NifModelReadState state)
    {
        var incomplete = state.Blocks.Where(block => !block.IsComplete).ToList();
        foreach (var block in incomplete.Take(MaximumDecodeDiagnostics))
        {
            var detail = block.Failure?.Message ??
                         (block.Problems.Count > 0
                             ? $"{block.Problems.Count} problem(s), first: {block.Problems[0].Message}"
                             : $"consumed {block.ConsumedBytes} of {block.Size} bytes");
            if (detail.Length > 2048)
            {
                detail = detail[..2048] + " [truncated]";
            }

            state.Diagnostics.Add(new SceneDiagnostic(DecodeIncompleteDiagnostic, DocumentText.Raw(
                $"Block {block.Index} ({block.Type}) is kept as native state from a partial decode: {detail}")));
        }

        if (incomplete.Count > MaximumDecodeDiagnostics)
        {
            state.Diagnostics.Add(new SceneDiagnostic(DecodeIncompleteDiagnostic, DocumentText.Raw(
                $"{incomplete.Count - MaximumDecodeDiagnostics} more block(s) are kept from partial decodes; " +
                "see their bmt.nif.block native state.")));
        }
    }

    /// <summary>
    ///     Merges the sub-readers' coverage decisions. They decide disjoint block kinds (geometry, properties and texture
    ///     sets, source textures, skins, LOD data, object palettes, since cut-1b slice 10 the animation blocks, and since
    ///     cut 2 the placed NiCamera blocks); should two ever decide the same block, Typed wins, and between two
    ///     NativeOnly decisions the earlier argument's.
    /// </summary>
    private static Dictionary<int, NifModelBlockDisposition> MergeDispositions(
        params IReadOnlyDictionary<int, NifModelBlockDisposition>[] decisions)
    {
        var merged = new Dictionary<int, NifModelBlockDisposition>();
        foreach (var decision in decisions)
        {
            foreach (var (block, disposition) in decision)
            {
                if (!merged.TryGetValue(block, out var existing) || (!existing.IsTyped && disposition.IsTyped))
                {
                    merged[block] = disposition;
                }
            }
        }

        return merged;
    }

    /// <summary>
    ///     The element each block that fed typed state without producing a node or feeding a mesh fed, for its native row:
    ///     a property, texture set or source texture its first material, else image; a skin block its first skin; a LOD
    ///     data block its first LOD node occurrence.
    /// </summary>
    private static Dictionary<int, SceneElementRef> FedTargets(NifModelMaterialResult materials,
        NifModelTextureResult textures, NifModelSkinResult skins, NifModelLayerResult layers)
    {
        var targets = new Dictionary<int, SceneElementRef>();
        foreach (var (block, material) in materials.MaterialByFedBlock)
        {
            targets.TryAdd(block, new SceneElementRef(SceneElementKind.Material, material));
        }

        foreach (var (block, image) in textures.ImageByFedBlock)
        {
            targets.TryAdd(block, new SceneElementRef(SceneElementKind.Image, image));
        }

        foreach (var (block, skin) in skins.SkinByFedBlock)
        {
            targets.TryAdd(block, new SceneElementRef(SceneElementKind.Skin, skin));
        }

        foreach (var (block, node) in layers.NodeByFedBlock)
        {
            targets.TryAdd(block, new SceneElementRef(SceneElementKind.Node, node));
        }

        return targets;
    }
}
