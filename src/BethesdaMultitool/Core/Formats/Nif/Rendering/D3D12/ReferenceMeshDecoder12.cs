#if WINDOWS_GUI
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using System.Threading;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Fallout4.Precombined;
using BethesdaMultitool.Core.Formats.Nif.Collision;
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Effects;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Particles;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Formats.SpeedTree;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     Off-render-thread CPU decode for <see cref="ReferenceMeshCache12" />: extracts a model path
///     from the mesh archives and turns it into a <see cref="DecodedNifMesh12" /> (NIF parse/convert
///     /geometry-extract, or procedural SpeedTree generation), plus the decoded-mesh sizing and
///     persistent-payload conversion the cache layers on top. Holds no GPU state — pure data in/out —
///     so multiple decode tasks run it concurrently (the archive extract is lock-free; the
///     missing/skinned tallies are interlocked).
/// </summary>
internal sealed class ReferenceMeshDecoder12
{
    /// <summary>Env-gated per-submesh decode diagnostic (shares FALLOUT_VIEWER_NIF_DROP_DIAG with
    /// the extractor's drop/origin logs): prints the emissive-tint decision, vertex-color state, and
    /// blend modes each decoded submesh ships to the GPU.</summary>
    private static readonly bool DecodeDiagnosticsEnabled =
        Environment.GetEnvironmentVariable("FALLOUT_VIEWER_NIF_DROP_DIAG") == "1";

    private readonly MeshArchiveSet _meshArchives;
    private readonly NifTextureResolver _textureResolver;

    // archive-path (trees\<name>.spt) → recorded tree height (TREE OBND Z-extent), so the procedural
    // SpeedTree generator can size each tree from the ESM data rather than a magic constant.
    private readonly IReadOnlyDictionary<string, float>? _speedTreeHeights;

    // archive-path (trees\<name>.spt) → the leaf atlas from the TREE record's ICON (the engine's
    // authoritative leaf texture; the .spt's own dev-era material often never shipped).
    private readonly IReadOnlyDictionary<string, string>? _speedTreeLeafTextures;

    // archive-path (trees\<name>.spt) → the TREE record's CNAM dimming pair (the engine's canopy-depth
    // darkening inputs, CSpeedTreeRT::Set{Leaf,Branch}DimmingScalar).
    private readonly IReadOnlyDictionary<string, SpeedTreeDimming>? _speedTreeDimming;

    // Oblivion's FlameNode table (design OB-FIRE2), or null outside Oblivion: no flame is planned without it.
    private readonly OblivionFlameForms? _flameForms;

    // Decoded flame STAT models, one per table path (at most 36 keys: the table is the only source of paths). Decode
    // tasks run concurrently, so each entry is a PublicationOnly Lazy (one published decode, no cached exception);
    // every attachment deep-copies the shared model (OblivionFlameAttachment.CloneTransformed), which is never mutated.
    private readonly ConcurrentDictionary<string, Lazy<OblivionFlameModel?>> _flameModels =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>First bsVersion whose NIFs keep geometry in external <c>geometries\*.mesh</c> blobs.</summary>
    private const uint StarfieldBsVersion = 170;

    private int _totalMissingModelPaths;
    private int _totalSkinnedModelPaths;
    private int _totalParseFailedModelPaths;
    private int _totalMissingGeometryBlobs;
    private int _totalDecodeFailedGeometryBlobs;
    private int _totalPrecombinedShapes;
    private int _totalRefusedPrecombinedShapes;
    private int _totalMissingGeometryRecords;
    private int _totalLeftOutFarTriangles;

    // Kill-switch: FALLOUT_VIEWER_NIF_ANIMATION=0 decodes animated/skinned placed NIFs as inert
    // static geometry (pre-v32 behavior). Diagnostic knob — cached entries reflect whichever mode
    // decoded them.
    private static readonly bool NifAnimationEnabled =
        EnvironmentVariables.Get(EnvironmentVariables.Viewer.NifAnimation) != "0";

    /// <summary>Creates a CPU decoder over caller-owned archive and texture sources with optional world record bindings.</summary>
    /// <param name="meshArchives">The mounted model sources, which must outlive decoding.</param>
    /// <param name="textureResolver">The caller-owned texture resolver used during extraction.</param>
    /// <param name="speedTreeHeights">Optional legacy model-height overrides; null preserves natural tree scale.</param>
    /// <param name="speedTreeLeafTextures">Optional TREE-record leaf texture bindings by model path.</param>
    /// <param name="speedTreeDimming">Optional TREE-record canopy dimming and motion settings.</param>
    /// <param name="flameForms">The fixed Oblivion flame STAT table for this decoder, or null to disable attachments.</param>
    public ReferenceMeshDecoder12(
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        IReadOnlyDictionary<string, float>? speedTreeHeights,
        IReadOnlyDictionary<string, string>? speedTreeLeafTextures,
        IReadOnlyDictionary<string, SpeedTreeDimming>? speedTreeDimming = null,
        OblivionFlameForms? flameForms = null)
    {
        _meshArchives = meshArchives;
        _textureResolver = textureResolver;
        _speedTreeHeights = speedTreeHeights;
        _speedTreeLeafTextures = speedTreeLeafTextures;
        _speedTreeDimming = speedTreeDimming;
        _flameForms = flameForms;
    }

    public int TotalMissingModelPaths => Volatile.Read(ref _totalMissingModelPaths);
    public int TotalSkinnedModelPaths => Volatile.Read(ref _totalSkinnedModelPaths);

    /// <summary>
    ///     Model paths whose bytes WERE found but whose NIF failed to parse. Deliberately separate
    ///     from <see cref="TotalMissingModelPaths" /> (an archive miss): the two have opposite causes
    ///     and opposite fixes, and conflating them hid the fact that 100% of Starfield's meshes were
    ///     failing at the header rather than being absent. A null parse is otherwise invisible — it is
    ///     not logged and IS persisted as a negative to the on-disk decoded-mesh cache.
    /// </summary>
    public int TotalParseFailedModelPaths => Volatile.Read(ref _totalParseFailedModelPaths);

    /// <summary>
    ///     Starfield BSGeometry blocks that named an external <c>geometries\*.mesh</c> blob which the
    ///     mounted archives did not contain — the signature of a missing/misclassified meshes archive
    ///     rather than a bad decode.
    /// </summary>
    public int TotalMissingGeometryBlobs => Volatile.Read(ref _totalMissingGeometryBlobs);

    /// <summary>
    ///     Starfield geometry blobs that WERE extracted but failed <c>StarfieldMeshFile</c> decode (or
    ///     decoded to zero triangles). The third failure class beside
    ///     <see cref="TotalMissingGeometryBlobs" /> (archive miss) and
    ///     <see cref="TotalParseFailedModelPaths" /> (NIF header failure) — without it a corrupt blob
    ///     drops silently and the empty model persists to the decoded-mesh disk cache as a negative.
    /// </summary>
    public int TotalDecodeFailedGeometryBlobs => Volatile.Read(ref _totalDecodeFailedGeometryBlobs);

    /// <summary>
    ///     Fallout 4 precombined shapes (Data Size 0 with a packed combined extra) the decoder was asked to build from the
    ///     <c>* - Geometry.csg</c> records (FO4-PRECOMBINE R9), over every precombined decode.
    /// </summary>
    public int TotalPrecombinedShapes => Volatile.Read(ref _totalPrecombinedShapes);

    /// <summary>Precombined shapes refused whole (R9 steps 1 to 4): each is a counted hole, never partial geometry.</summary>
    public int TotalRefusedPrecombinedShapes => Volatile.Read(ref _totalRefusedPrecombinedShapes);

    /// <summary>Objects of refused precombined shapes whose <c>.csg</c> record the mounted geometry set lacks.</summary>
    public int TotalMissingGeometryRecords => Volatile.Read(ref _totalMissingGeometryRecords);

    /// <summary>Triangles of far-only instances left out by the twin rule (R9b), over the built precombined shapes.</summary>
    public int TotalLeftOutFarTriangles => Volatile.Read(ref _totalLeftOutFarTriangles);

    /// <summary>Extracts <paramref name="modelPath" /> from the mesh archives and decodes it into a
    /// <see cref="DecodedNifMesh12" /> (NIF parse or procedural SpeedTree); null when missing or unusable.</summary>
    /// <param name="modelPath">The model path to resolve through the mounted archives.</param>
    /// <param name="overrides">
    ///     Optional MODS alternate-texture overrides (shape name → texture paths, case-insensitive).
    ///     When a decoded submesh's <c>ShapeName</c> matches, its diffuse/normal paths are substituted so
    ///     one shared NIF renders per-base textures (e.g. per-vendor billboard ads). The caller keys the
    ///     mesh cache on a variant of the model path so each override set is its own cached mesh.
    /// </param>
    /// <param name="materialSwaps">
    ///     Optional FO4/FO76 MSWP material swaps (normalized original → replacement <c>.bgsm</c> path).
    ///     Applied inside <see cref="NifGeometryExtractor" /> at material-resolution time — before the
    ///     material's render state is read — so alpha/two-sided/specular/gradient all come from the
    ///     REPLACEMENT material. Same variant-keyed caching contract as <paramref name="overrides" />.
    /// </param>
    /// <param name="gradientMapVOverride">Optional reference gradient row applied during material extraction.</param>
    /// <param name="externalEmittanceColor">Optional resolved external emittance used when extracting materials.</param>
    /// <param name="flameMode">
    ///     Oblivion only: attach the FlameNodes' flames (REFR header bit 7 clear) or detach them (set). Ignored without
    ///     a flame table, and for every stream that is not TES4-era.
    /// </param>
    /// <param name="combinedGeometryOrigin">
    ///     Fallout 4 precombined art only (FO4-PRECOMBINE R8): the mesh origin the decode subtracts from every position
    ///     of a precombined shape. Null for every other model, which then decodes exactly as before.
    /// </param>
    /// <param name="combinedGeometry">
    ///     The <c>* - Geometry.csg</c> records the precombined shapes read (R9); ignored without
    ///     <paramref name="combinedGeometryOrigin" />.
    /// </param>
    public DecodedNifMesh12? DecodeMesh(
        string modelPath,
        IReadOnlyDictionary<string, ShapeTextureOverride>? overrides = null,
        IReadOnlyDictionary<string, string>? materialSwaps = null,
        float? gradientMapVOverride = null,
        Vector3? externalEmittanceColor = null,
        OblivionFlameMode flameMode = OblivionFlameMode.Attach,
        Vector3? combinedGeometryOrigin = null,
        ICombinedGeometryRecordSource? combinedGeometry = null)
    {
        var started = RendererProfilerTrace.IsEnabled ? Stopwatch.GetTimestamp() : 0;
        var lookupPath = NormalizeModelPath(modelPath);
        var result = "missing";
        var nifBytes = 0;
        var submeshCount = 0;

        try
        {
            // No lock needed: MeshArchiveSet.TryExtractFile resolves under its own cache lock and
            // BsaExtractor.ExtractFile is memory-mapped/lock-free, so concurrent decode tasks extract
            // in parallel. This is what actually parallelizes mesh streaming (removing the old coarse
            // archive lock that serialized every decode despite the wider task pool).
            if (!_meshArchives.TryExtractFile(lookupPath, out var nifData, out _) || nifData.Length == 0)
            {
                Interlocked.Increment(ref _totalMissingModelPaths);
                return null;
            }

            nifBytes = nifData.Length;

            // Decoded Havok collision soup (set only on the NIF path below; SpeedTree has none).
            Vector3[]? collisionPositions = null;
            int[]? collisionTriangles = null;
            var collisionProvenance = HavokCollisionProvenance.AbsentOrUnsupported;

            // Keyframe playback rig + per-shape skin inputs (set only for internally-skinned
            // animated NIFs — banners, cloth flags with tracks).
            NifMeshAnimation? animation = null;
            Dictionary<int, Skinning.NifSubmeshSkin>? skinsByShapeIndex = null;
            IReadOnlyDictionary<int, PhysicsLiteSwayDescriptor> physicsLiteRoutes =
                new Dictionary<int, PhysicsLiteSwayDescriptor>();
            // Baked delta tracks for RIGID node-animated statics (no skin): shape block → track.
            IReadOnlyDictionary<int, NifRigidNodeAnimation>? rigidTracksByShapeBlock = null;

            // TES4 flipbooks by host shape block and the attached flames (design OB-FIRE2); null for other streams.
            IReadOnlyDictionary<int, NifFlipbook>? hostFlipbooks = null;
            OblivionFlameAttachmentResult? flames = null;

            NifRenderableModel? model;
            NifInfo? nif = null;
            if (lookupPath.EndsWith(".spt", StringComparison.OrdinalIgnoreCase))
            {
                // SpeedTree tree: the .spt is a procedural recipe, not a NIF. Parse it and generate
                // geometry (branch tubes + scattered leaf cards) via SptGeometryBuilder. Size is
                // data-driven from the TREE record's OBND height; the seed is the .spt's own embedded
                // value (token 2005 == TREE SNAM), falling back to a stable per-path hash.
                var spt = SptFile.TryParse(nifData);
                if (spt is null)
                {
                    result = "spt-parse-failed";
                    return null;
                }

                float? targetHeight = null;
                if (_speedTreeHeights is not null && _speedTreeHeights.TryGetValue(lookupPath, out var h))
                {
                    targetHeight = h;
                }

                // The engine sources the leaf atlas from the TREE record's ICON, not the .spt's dev-era
                // material (which often never shipped). Use it when we have it for this .spt.
                string? leafTexture = null;
                _speedTreeLeafTextures?.TryGetValue(lookupPath, out leafTexture);

                // TREE CNAM canopy-depth dimming: the engine overrides the .spt's leaf-dimming token with
                // the record's LeafDimmingValue and supplies BranchDimmingValue (which has no .spt source).
                float? leafDimming = null;
                float? branchDimming = null;
                var rockSpeed = 1f;
                var rustleSpeed = 1f;
                if (_speedTreeDimming is not null && _speedTreeDimming.TryGetValue(lookupPath, out var dim))
                {
                    leafDimming = dim.Leaf;
                    branchDimming = dim.Branch;
                    rockSpeed = dim.RockSpeed;
                    rustleSpeed = dim.RustleSpeed;
                }

                var seed = spt.General.Token2005 != 0 ? spt.General.Token2005 : StableSeed(lookupPath);
                var sptOptions = SptGeometryOptions.FromEnvironment() with
                {
                    TargetHeight = targetHeight,
                    LeafTextureOverride = leafTexture,
                    LeafDimming = leafDimming,
                    BranchDimming = branchDimming,
                    RockSpeed = rockSpeed,
                    RustleSpeed = rustleSpeed,
                    BillboardTexturePath = SpeedTreeRuntimeLod.BillboardTexturePath(lookupPath),
                    // The live D3D12 viewer re-faces each leaf card to the camera per frame in the
                    // leaf-billboard vertex shader, so emit GPU billboard cards (center + offset).
                    LeafBillboard = true,
                };
                model = SptGeometryBuilder.Build(spt, seed, sptOptions);
            }
            else
            {
                // Cheap endianness probe avoids fully parsing the source NIF just to decide whether it
                // needs big-endian conversion. A determinate probe (true/false) is byte-for-byte the same
                // verdict a full parse would give; null means the header wasn't cheaply readable, so fall
                // back to a full parse. This drops the BE mesh path from three parses (source +
                // convert-internal + converted output) to two.
                var probe = NifParser.TryProbeEndianness(nifData);
                NifInfo? sourceInfo = null;
                bool isBigEndian;
                if (probe.HasValue)
                {
                    isBigEndian = probe.Value;
                }
                else
                {
                    sourceInfo = NifParser.Parse(nifData);
                    if (sourceInfo is null)
                    {
                        result = "parse-failed";
                        Interlocked.Increment(ref _totalParseFailedModelPaths);
                        return null;
                    }

                    isBigEndian = sourceInfo.IsBigEndian;
                }

                if (isBigEndian)
                {
                    var converted = NifConverter.Convert(nifData);
                    if (!converted.Success || converted.OutputData is null)
                    {
                        result = "convert-failed";
                        return null;
                    }

                    nifData = converted.OutputData;
                    nif = NifParser.Parse(nifData);
                    if (nif is null)
                    {
                        result = "converted-parse-failed";
                        Interlocked.Increment(ref _totalParseFailedModelPaths);
                        return null;
                    }
                }
                else
                {
                    // LE source: reuse the fallback parse if we already made one, else parse now.
                    nif = sourceInfo ?? NifParser.Parse(nifData);
                    if (nif is null)
                    {
                        result = "parse-failed";
                        Interlocked.Increment(ref _totalParseFailedModelPaths);
                        return null;
                    }
                }

                // Internally-skinned NIFs (Morrowind banners, FNV cloth flags — skeleton nodes live
                // inside the file) are skinned against their OWN authored node transforms, baking the
                // correct REST pose. Everything else keeps skipping skinning: without an external
                // skeleton there is nothing to pose those against, and bind-pose is today's behavior.
                var animationSignature = NifAnimationEnabled
                    ? NifAnimationDetector.Detect(nifData, nif)
                    : default;

                // Fallout 4 precombined art (FO4-PRECOMBINE R8, R9): a Data Size 0 BS 130 shape with a packed
                // combined extra reads its geometry from the .csg records, stored about the mesh origin. Built only for
                // a renderable that carries an origin, so every other model decodes exactly as before.
                var precombinedModel = combinedGeometryOrigin is { } origin && combinedGeometry is not null &&
                                       nif.BsVersion == 130
                    ? new PrecombinedModelGeometry(combinedGeometry, nifData, nif, origin)
                    : null;

                model = NifGeometryExtractor.Extract(
                    nifData, nif,
                    textureResolver: _textureResolver,
                    bindPoseOnly: false,
                    skipSkinning: !animationSignature.HasInternalSkin,
                    // MSWP per-placement re-skin: substituted where the extractor resolves each
                    // shape's .bgsm, so the replacement material's render state flows through.
                    materialSwaps: materialSwaps,
                    // Placed references get their scene-root world transform from the REFR placement
                    // (RenderableReference.ComposeWorldMatrix). Discard the root node's OWN authored
                    // transform so a non-identity root rotation (e.g. McMarranWalls wallReg at 90°,
                    // monorail curves at 15°) is not injected twice — which rendered those meshes
                    // rotated by the root angle (perpendicular for the 90° walls).
                    treatRootsAsIdentity: true,
                    // Flag geometry under a NiBillboardNode (e.g. NVashpile smoke glow) so the renderer
                    // re-aims it at the camera per frame instead of using the baked-in orientation.
                    collectBillboards: true,
                    // Drop the per-bone proxy boxes on animated cloth (e.g. NV_NCR_Flag.NIF) that
                    // would otherwise render as untextured "havok" blocks beside the flag.
                    dropBoneAttachedShapes: true,
                    // REFR XEMI is placement state. Bake it into this variant-keyed decode so
                    // opaque instancing never shares one external-emittance color across refs.
                    externalEmittanceColor: externalEmittanceColor,
                    // The reference cache also owns placed-object collision. Preserve the decoded
                    // model shell when a NIF has no render geometry so authored collision provenance
                    // can still reach the collision LRU instead of becoming a total negative entry.
                    preserveEmptyModel: true,
                    // Starfield keeps no vertex data in the NIF — BSGeometry blocks name a blob under
                    // geometries\. Supplied only for bsVersion >= 170 so no other game pays an extra
                    // archive probe per shape.
                    externalMeshLoader: nif.BsVersion >= StarfieldBsVersion ? LoadExternalGeometryBlob : null,
                    onExternalMeshDecodeFailure: nif.BsVersion >= StarfieldBsVersion
                        ? _ => Interlocked.Increment(ref _totalDecodeFailedGeometryBlobs)
                        : null,
                    precombinedGeometry: precombinedModel);

                if (precombinedModel is not null)
                {
                    Interlocked.Add(ref _totalPrecombinedShapes, precombinedModel.Shapes);
                    Interlocked.Add(ref _totalRefusedPrecombinedShapes, precombinedModel.RefusedShapes);
                    Interlocked.Add(ref _totalMissingGeometryRecords, precombinedModel.MissingRecords);
                    Interlocked.Add(ref _totalLeftOutFarTriangles, precombinedModel.LeftOutFarTriangles);
                }

                // Oblivion.exe's NiFlipController playback and TESObjectREFR::Load3D's FlameNode attachment (design
                // OB-FIRE2). Both read TES4-era streams only, so every other game decodes byte-identically.
                if (model is not null && NifVersions.IsTes4Era(nif.BinaryVersion))
                {
                    hostFlipbooks = NifFlipbookReader.ReadAll(nifData, nif, out var flipRefusals);
                    if (DecodeDiagnosticsEnabled)
                    {
                        foreach (var refusal in flipRefusals)
                        {
                            Console.WriteLine($"[flip-diag] '{lookupPath}' {refusal}: stored base texture kept");
                        }
                    }

                    if (_flameForms is not null &&
                        OblivionFlameAttachment.Plan(nifData, nif, _flameForms, flameMode) is { HasWork: true } plan)
                    {
                        flames = OblivionFlameAttachment.Apply(model, plan, LoadFlameModel);
                        TraceFlameAttachment(lookupPath, plan, flames);
                    }
                }

                // FNV physics-lite is source-graph data, resolved while the full source graph is
                // available. The parser is deliberately profile-gated to retail
                // 20.2.0.7 / BS34 and returns no routes when ordinary transform animation exists.
                if (FnvHavokConstraintParser.IsPhysicsLiteCandidate(nif))
                {
                    physicsLiteRoutes = PhysicsLiteSway.BuildSourceBlockRoutes(
                        FnvHavokConstraintParser.Parse(nifData, nif));
                }

                // Decode Havok from the same converted buffer while preserving an explicit layer-15
                // authored-none verdict. Absent and unsupported Havok deliberately remain one state:
                // both retain the established visual-mesh fallback.
                var havok = HavokCollisionExtractor.Extract(nifData, nif);
                collisionProvenance = havok.Provenance;
                if (havok.Soup is { } soup)
                {
                    collisionPositions = soup.Positions;
                    collisionTriangles = soup.Triangles;
                }

                // Keyframe playback rig: internally-skinned NIFs with animation tracks carry the
                // bone tree + tracks + per-shape skin inputs so the viewer can re-pose them per
                // frame. The baked vertices above stay REST-POSE — the rig is additive data. Two
                // era collectors feed the SAME model: TES3 per-node NiKeyframeController graphs
                // (Morrowind banners) and modern NiControllerManager idle sequences (FNV cloth
                // flags); a NIF carrying both (none sighted) prefers the per-node graph.
                if (animationSignature.HasInternalSkin &&
                    (animationSignature.HasNodeKeyframeTracks ||
                     animationSignature.HasControllerSequenceTracks))
                {
                    animation = animationSignature.HasNodeKeyframeTracks
                        ? NifNodeKeyframeTrackCollector.Collect(nifData, nif)
                        : null;
                    if (animation is null && animationSignature.HasControllerSequenceTracks)
                    {
                        animation = NifControllerSequenceTrackCollector.Collect(nifData, nif);
                    }

                    if (animation is not null)
                    {
                        skinsByShapeIndex = Skinning.NifSubmeshSkinExporter.Export(nifData, nif, animation);
                        if (skinsByShapeIndex is null)
                        {
                            animation = null; // rig without skinnable shapes — nothing to pose
                        }
                    }
                }
                else if (!animationSignature.HasInternalSkin &&
                         (animationSignature.HasNodeKeyframeTracks ||
                          animationSignature.HasControllerSequenceTracks) &&
                         physicsLiteRoutes.Count == 0)
                {
                    // RIGID node animation: controller-driven nodes with UNSKINNED geometry (the
                    // Goodsprings saloon sign's chains/board, mill wheels). The same collectors
                    // supply the rig; instead of skins, each shape in an animated node's subtree
                    // gets a baked model-space delta track applied at draw time like physics-lite
                    // sway. The rig stays local — DecodedNifMesh12.Animation remains the CPU
                    // skinner's contract and must not carry skinless rigs.
                    var rigidRig = animationSignature.HasNodeKeyframeTracks
                        ? NifNodeKeyframeTrackCollector.Collect(nifData, nif)
                        : null;
                    if (rigidRig is null && animationSignature.HasControllerSequenceTracks)
                    {
                        rigidRig = NifControllerSequenceTrackCollector.Collect(nifData, nif);
                    }

                    if (rigidRig is not null)
                    {
                        rigidTracksByShapeBlock = NifRigidNodeAnimationBaker.Bake(nifData, nif, rigidRig);
                    }
                }
            }

            if (model is null)
            {
                result = "extract-failed";
                return null;
            }
            // WasSkinned is EXPECTED for internally-skinned NIFs now that they rest-pose skin
            // (banners, cloth flags). The old "skinned → reject" guard here was dead code anyway:
            // with skipSkinning:true the flag could never be set on this path. Keep the tally for
            // the diagnostic counter only.
            if (model.WasSkinned)
            {
                Interlocked.Increment(ref _totalSkinnedModelPaths);
            }
            var submeshes = new List<DecodedSubmesh12>(model.Submeshes.Count);
            foreach (var sub in model.Submeshes)
            {
                if (sub.Positions.Length == 0 || sub.Triangles.Length == 0) continue;

                // MODS alternate-texture re-skin: if the base record overrides this named shape, swap in
                // its TXST-resolved paths. Resolved before hasBump so an override normal map is honored.
                var diffusePath = sub.DiffuseTexturePath;
                var normalPath = sub.NormalMapTexturePath;
                var flipbook = hostFlipbooks?.GetValueOrDefault(sub.SourceBlockIndex);
                if (overrides is not null && sub.ShapeName is { Length: > 0 } shapeName &&
                    overrides.TryGetValue(shapeName, out var textureOverride))
                {
                    if (textureOverride.Diffuse is not null)
                    {
                        // A MODS base texture replaces the stored base map, so the stored flip no longer drives it.
                        diffusePath = textureOverride.Diffuse;
                        flipbook = null;
                    }
                    if (textureOverride.Normal is not null) normalPath = textureOverride.Normal;
                }

                var skin = skinsByShapeIndex is not null &&
                           skinsByShapeIndex.TryGetValue(sub.SourceBlockIndex, out var resolvedSkin)
                    ? resolvedSkin
                    : null;
                var sway = !sub.IsBillboard && !sub.IsParticleCloud &&
                           physicsLiteRoutes.TryGetValue(sub.SourceBlockIndex, out var resolvedSway)
                    ? resolvedSway
                    : (PhysicsLiteSwayDescriptor?)null;
                var rigidAnimation = !sub.IsBillboard && !sub.IsParticleCloud &&
                                     rigidTracksByShapeBlock is not null &&
                                     rigidTracksByShapeBlock.TryGetValue(
                                         sub.SourceBlockIndex,
                                         out var resolvedRigidAnimation)
                    ? resolvedRigidAnimation
                    : null;
                var decodedSubmesh = ReferenceSubmeshDecoder12.Decode(
                    sub,
                    new ReferenceSubmeshDecodeOptions12(
                        diffusePath,
                        normalPath,
                        gradientMapVOverride,
                        nif,
                        skin,
                        sway,
                        rigidAnimation,
                        ParticleLiveSettings.Enabled,
                        flipbook));

                if (DecodeDiagnosticsEnabled)
                {
                    var tint = decodedSubmesh.SpecularColor;
                    Console.WriteLine(
                        $"[decode-diag] '{sub.ShapeName}' emissive={sub.IsEmissive} " +
                        $"tint=({tint.X:0.##},{tint.Y:0.##},{tint.Z:0.##}) " +
                        $"matEmissive={sub.EmissiveColor} anim={sub.AnimatedEmissiveColor} " +
                        $"useVtxColors={sub.UseVertexColors} " +
                        $"vtxColors={(sub.VertexColors is null ? "null" : sub.VertexColors.Length.ToString())} " +
                        $"blend={sub.SrcBlendMode}/{sub.DstBlendMode} diffuse={diffusePath ?? "(none)"}");
                }

                submeshes.Add(decodedSubmesh);
            }

            if (flames is not null)
            {
                // Attached flames decode apart from the host loop: no host skin, sway, rigid track or MODS shape
                // override can bind to them (design review DR-04), and their ordinal keys the per-reference phase.
                foreach (var flame in flames.Flames)
                {
                    var flameSubmesh = flame.Submesh;
                    if (flameSubmesh.Positions.Length == 0 || flameSubmesh.Triangles.Length == 0) continue;
                    submeshes.Add(ReferenceSubmeshDecoder12.Decode(
                        flameSubmesh,
                        new ReferenceSubmeshDecodeOptions12(
                            flameSubmesh.DiffuseTexturePath,
                            flameSubmesh.NormalMapTexturePath,
                            Flipbook: flame.Flipbook,
                            FlameAttachmentOrdinal: flame.Ordinal)));
                }
            }

            if (submeshes.Count == 0)
            {
                // A render-empty NIF can still carry authoritative Havok. Keep only those positive
                // collision verdicts; an absent/unsupported empty model remains the established
                // negative decode and may use the cold-path bounds fallback.
                if (collisionProvenance == HavokCollisionProvenance.AbsentOrUnsupported)
                {
                    result = "empty";
                    return null;
                }

                result = "collision-only";
            }

            submeshCount = submeshes.Count;
            if (submeshes.Count > 0)
            {
                result = "success";
            }
            return new DecodedNifMesh12(
                submeshes, collisionPositions, collisionTriangles, collisionProvenance, animation,
                model.ContainsParticleSource);
        }
        finally
        {
            if (started != 0)
            {
                RendererProfilerTrace.Event("resource-event", new Dictionary<string, object?>
                {
                    ["resource"] = "reference-mesh",
                    ["phase"] = "decode",
                    ["path"] = lookupPath,
                    ["result"] = result,
                    ["bytes"] = nifBytes,
                    ["submeshes"] = submeshCount,
                    ["elapsedMs"] = Stopwatch.GetElapsedTime(started).TotalMilliseconds
                });
            }
        }
    }

    /// <summary>Maps persistable mesh fields to cache records without copying geometry or playback buffers.</summary>
    /// <param name="decoded">The decoded mesh supplying the borrowed payload buffers and descriptors.</param>
    /// <returns>New cache records and a submesh list that share the input's persistable data.</returns>
    /// <remarks>Live-only runtime data is omitted. Work and new record storage are linear in submesh count.</remarks>
    public static ReferenceDecodedMeshPayload12 ToPersistentPayload(DecodedNifMesh12 decoded)
    {
        var submeshes = new List<ReferenceDecodedSubmeshPayload12>(decoded.Submeshes.Count);
        foreach (var sub in decoded.Submeshes)
        {
            submeshes.Add(new ReferenceDecodedSubmeshPayload12(
                sub.Vertices,
                sub.Indices,
                sub.DiffuseTexturePath,
                sub.NormalMapTexturePath,
                sub.HasBump,
                sub.AlphaRenderMode,
                sub.AlphaBlend,
                sub.AlphaTest,
                sub.AlphaTestThreshold,
                sub.AlphaTestFunction,
                sub.SrcBlendMode,
                sub.DstBlendMode,
                sub.MaterialAlpha,
                sub.DoubleSided,
                sub.IsEmissive,
                sub.LocalBoundsCenter,
                sub.LocalBoundsRadius,
                sub.IsBillboard,
                sub.SpecularColor,
                sub.Glossiness,
                sub.SpecularEnabled,
                sub.IsLeafBillboard,
                sub.DepthWritingBlend,
                sub.SpecularMapTexturePath,
                sub.GradientMapTexturePath,
                sub.GradientMapV,
                sub.IsDecal,
                sub.EffectTint,
                sub.EffectFalloffParams,
                sub.HasEffectFalloff,
                sub.EnvironmentMapTexturePath,
                sub.EnvironmentMapScale,
                sub.EnvironmentMapSmoothness,
                sub.UvScrollVelocity,
                sub.IsSpeedTreeBranch,
                sub.SpeedTreeWindSpeeds,
                sub.Skin,
                sub.ClampTextureU,
                sub.ClampTextureV,
                sub.IsParticleCloud,
                sub.SoftParticleFalloffDepth,
                sub.MaterialAlphaController,
                sub.PhysicsLiteSway,
                sub.IsLighting30,
                sub.Lighting30GlowMapTexturePath,
                sub.Lighting30EmissionColor,
                sub.Lighting30EmissionMultiplier,
                sub.IsTallGrass,
                sub.ClassicEnvironmentMapTexturePath,
                sub.ClassicEnvironmentMaskTexturePath,
                sub.ClassicEnvironmentMapScale,
                sub.ClassicEnvironmentMapUsesWindowReflection,
                sub.ClassicParallaxHeightMapTexturePath,
                sub.ClassicBasicShaderMode,
                sub.SourceBlockIndex,
                sub.BillboardMode,
                sub.EngineZWriteOff,
                sub.DepthTestOff,
                sub.MaterialDiffuse,
                RigidNodeAnimation: sub.RigidNodeAnimation,
                ClassicEnvironmentMapIsSphereMap: sub.ClassicEnvironmentMapIsSphereMap,
                StarfieldMaterialColor: sub.StarfieldMaterialColor,
                StarfieldMaterialAlpha: sub.StarfieldMaterialAlpha,
                BgsmGlowMapTexturePath: sub.BgsmGlowMapTexturePath,
                BgsmEmissionColor: sub.BgsmEmissionColor,
                UsesExternalEmittance: sub.UsesExternalEmittance,
                ExternalEmittanceInfluence: sub.ExternalEmittanceInfluence,
                IsTreeAnimation: sub.IsTreeAnimation,
                UsesOblivionOrdinarySpecularPolicy: sub.UsesOblivionOrdinarySpecularPolicy,
                OblivionHairLayerTexturePath: sub.OblivionHairLayerTexturePath,
                BillboardNodeFrame: sub.BillboardNodeFrame,
                IsNoLightingShader: sub.IsNoLightingShader,
                Flipbook: sub.Flipbook,
                FlameAttachmentOrdinal: sub.FlameAttachmentOrdinal,
                Fallout4Lighting: sub.Fallout4Lighting,
                StarfieldLayers: sub.StarfieldLayers,
                StarfieldLayerRefusal: sub.StarfieldLayerRefusal));
        }

        return new ReferenceDecodedMeshPayload12(
            submeshes, decoded.CollisionPositions, decoded.CollisionTriangles,
            decoded.CollisionProvenance, decoded.Animation, decoded.ContainsParticleSource);
    }

    /// <summary>Wraps cached mesh fields in runtime descriptors without recopying payload buffers.</summary>
    /// <param name="payload">The cache payload supplying the borrowed geometry and playback data.</param>
    /// <returns>New runtime records and a submesh list sharing the cached data, with live-only fields unset.</returns>
    /// <remarks>Work and new record storage are linear in submesh count; this is not a deep copy.</remarks>
    public static DecodedNifMesh12 FromPersistentPayload(ReferenceDecodedMeshPayload12 payload)
    {
        var submeshes = new List<DecodedSubmesh12>(payload.Submeshes.Count);
        foreach (var sub in payload.Submeshes)
        {
            submeshes.Add(new DecodedSubmesh12(
                sub.Vertices,
                sub.Indices,
                sub.DiffuseTexturePath,
                sub.NormalMapTexturePath,
                sub.HasBump,
                sub.AlphaRenderMode,
                sub.AlphaBlend,
                sub.AlphaTest,
                sub.AlphaTestThreshold,
                sub.AlphaTestFunction,
                sub.SrcBlendMode,
                sub.DstBlendMode,
                sub.MaterialAlpha,
                sub.DoubleSided,
                sub.IsEmissive,
                sub.LocalBoundsCenter,
                sub.LocalBoundsRadius,
                sub.IsBillboard,
                sub.SpecularColor,
                sub.Glossiness,
                sub.SpecularEnabled,
                sub.IsLeafBillboard,
                sub.DepthWritingBlend,
                sub.SpecularMapTexturePath,
                sub.GradientMapTexturePath,
                sub.GradientMapV,
                sub.IsDecal,
                sub.EffectTint,
                sub.EffectFalloffParams,
                sub.HasEffectFalloff,
                sub.EnvironmentMapTexturePath,
                sub.EnvironmentMapScale,
                sub.EnvironmentMapSmoothness,
                sub.UvScrollVelocity,
                sub.Skin,
                sub.IsSpeedTreeBranch,
                sub.SpeedTreeWindSpeeds,
                sub.ClampTextureU,
                sub.ClampTextureV,
                sub.IsParticleCloud,
                sub.SoftParticleFalloffDepth,
                sub.MaterialAlphaController,
                sub.PhysicsLiteSway,
                IsLighting30: sub.IsLighting30,
                Lighting30GlowMapTexturePath: sub.Lighting30GlowMapTexturePath,
                Lighting30EmissionColor: sub.Lighting30EmissionColor,
                Lighting30EmissionMultiplier: sub.Lighting30EmissionMultiplier,
                IsTallGrass: sub.IsTallGrass,
                ClassicEnvironmentMapTexturePath: sub.ClassicEnvironmentMapTexturePath,
                ClassicEnvironmentMaskTexturePath: sub.ClassicEnvironmentMaskTexturePath,
                ClassicEnvironmentMapScale: sub.ClassicEnvironmentMapScale,
                ClassicEnvironmentMapUsesWindowReflection:
                    sub.ClassicEnvironmentMapUsesWindowReflection,
                ClassicEnvironmentMapIsSphereMap: sub.ClassicEnvironmentMapIsSphereMap,
                ClassicParallaxHeightMapTexturePath:
                    sub.ClassicParallaxHeightMapTexturePath,
                ClassicBasicShaderMode:
                    sub.ClassicBasicShaderMode,
                SourceBlockIndex:
                    sub.SourceBlockIndex,
                BillboardMode:
                    sub.BillboardMode,
                EngineZWriteOff: sub.EngineZWriteOff,
                DepthTestOff: sub.DepthTestOff,
                MaterialDiffuse: sub.MaterialDiffuse,
                RigidNodeAnimation: sub.RigidNodeAnimation,
                StarfieldMaterialColor: sub.StarfieldMaterialColor,
                StarfieldMaterialAlpha: sub.StarfieldMaterialAlpha,
                BgsmGlowMapTexturePath: sub.BgsmGlowMapTexturePath,
                BgsmEmissionColor: sub.BgsmEmissionColor,
                UsesExternalEmittance: sub.UsesExternalEmittance,
                ExternalEmittanceInfluence: sub.ExternalEmittanceInfluence,
                IsTreeAnimation: sub.IsTreeAnimation,
                UsesOblivionOrdinarySpecularPolicy: sub.UsesOblivionOrdinarySpecularPolicy,
                OblivionHairLayerTexturePath: sub.OblivionHairLayerTexturePath,
                BillboardNodeFrame: sub.BillboardNodeFrame,
                IsNoLightingShader: sub.IsNoLightingShader,
                Flipbook: sub.Flipbook,
                FlameAttachmentOrdinal: sub.FlameAttachmentOrdinal,
                Fallout4Lighting: sub.Fallout4Lighting,
                StarfieldLayers: sub.StarfieldLayers,
                StarfieldLayerRefusal: sub.StarfieldLayerRefusal));
        }

        return new DecodedNifMesh12(
            submeshes, payload.CollisionPositions, payload.CollisionTriangles,
            payload.CollisionProvenance, payload.Animation, payload.ContainsParticleSource);
    }

    /// <summary>Estimates retained decoded-mesh bytes for the CPU cache admission budget.</summary>
    /// <param name="decoded">The decoded mesh whose retained geometry and playback data are counted.</param>
    /// <returns>A conservative charge for the accounted payloads, including flipbook path characters.</returns>
    /// <remarks>
    ///     Flipbook strings are charged per occurrence even when a live snapshot shares them: disk-cache reads
    ///     allocate independent strings. The same accounting therefore admits fresh and warm payloads consistently.
    /// </remarks>
    public static long EstimateDecodedMeshBytes(DecodedNifMesh12 decoded)
    {
        var vertexSize = System.Runtime.InteropServices.Marshal.SizeOf<GpuMeshUploader.GpuVertex>();
        long total = 0;
        foreach (var submesh in decoded.Submeshes)
        {
            total += (long)submesh.Vertices.Length * vertexSize;
            total += (long)submesh.Indices.Length * sizeof(ushort);
            total += 256;
            if (submesh.ParticleRuntime is not null)
            {
                // Modifier/key lists and retained emitter geometry are CPU-side live state. This is a
                // conservative accounting surcharge; the large indexed mesh arrays dominate and already
                // live on the definition itself rather than the transient frame snapshot.
                total += 4096;
            }
            if (submesh.Flipbook is { } flipbook)
            {
                total += flipbook.EstimateRetainedBytes();
            }
            if (submesh.Skin is { } skin)
            {
                // base positions/normals + packed influences + inverse binds (LRU byte honesty).
                total += (long)skin.BasePositions.Length * sizeof(float);
                total += (long)(skin.BaseNormals?.Length ?? 0) * sizeof(float);
                total += (long)skin.BoneIndices.Length;
                total += (long)skin.BoneWeights.Length * sizeof(float);
                total += (long)skin.InverseBindPoses.Length * 64;
            }
        }

        if (decoded.CollisionPositions is { } cp) total += (long)cp.Length * 12;
        if (decoded.GeneratedTextures is { } textures)
            foreach (var texture in textures.Values)
                foreach (var mip in texture.MipLevels) total += mip.Pixels.LongLength;
        if (decoded.CollisionTriangles is { } ct) total += (long)ct.Length * sizeof(int);
        if (decoded.Animation is { } anim)
        {
            total += anim.Bones.Length * 96L;
            foreach (var track in anim.Tracks)
            {
                if (track is null) continue;
                total += track.RotationKeys.Length * 20L;
                total +=
 (long)track.TranslationKeys.Length * System.Runtime.CompilerServices.Unsafe.SizeOf<NifVec3Key>();
                total += track.ScaleKeys.Length * 8L;
            }
        }

        return total;
    }

    /// <summary>
    ///     Loads a Starfield <c>BSGeometry</c> block's external geometry blob. The NIF stores only the
    ///     two-component hash (e.g. <c>00000042477f47c194db\3cd02fb771e05b4ac1be</c>); the
    ///     <c>geometries\</c> root and <c>.mesh</c> extension are implied and added here.
    ///     <para>
    ///         Deliberately NOT routed through <see cref="NormalizeModelPath" />, which force-prefixes
    ///         <c>meshes\</c> — these blobs live in a sibling tree, and in retail Meshes01 every one of
    ///         the 288,231 of them is under <c>geometries\</c> while no <c>.nif</c> is.
    ///     </para>
    /// </summary>
    private byte[]? LoadExternalGeometryBlob(string meshPath)
    {
        var normalized = meshPath.Replace('/', '\\').Trim().TrimStart('\\');
        if (normalized.Length == 0)
        {
            return null;
        }

        if (!normalized.StartsWith("geometries\\", StringComparison.OrdinalIgnoreCase))
        {
            normalized = "geometries\\" + normalized;
        }

        if (!normalized.EndsWith(".mesh", StringComparison.OrdinalIgnoreCase))
        {
            normalized += ".mesh";
        }

        if (_meshArchives.TryExtractFile(normalized, out var bytes, out _) && bytes.Length > 0)
        {
            return bytes;
        }

        Interlocked.Increment(ref _totalMissingGeometryBlobs);
        return null;
    }

    /// <summary>The published shared decode of one flame STAT model (concurrent candidates may decode; see <see cref="_flameModels" />).</summary>
    private OblivionFlameModel? LoadFlameModel(string modelPath)
    {
        return _flameModels.GetOrAdd(
            modelPath,
            path => new Lazy<OblivionFlameModel?>(() => DecodeFlameModel(path), LazyThreadSafetyMode.PublicationOnly))
            .Value;
    }

    /// <summary>
    ///     Decodes a flame NIF through the host's own branch: big-endian conversion and the same extractor options (the
    ///     flame has no skin, so skinning is skipped), and no flame planning of its own (the retail flame NIFs set
    ///     BSX 0x21 / 0x23, bit 4 clear, and hold no FlameNode).
    /// </summary>
    private OblivionFlameModel? DecodeFlameModel(string modelPath)
    {
        if (!_meshArchives.TryExtractFile(modelPath, out var data, out _) || data.Length == 0)
        {
            return null;
        }

        var nif = NifParser.Parse(data);
        if (nif is null)
        {
            return null;
        }

        if (nif.IsBigEndian)
        {
            var converted = NifConverter.Convert(data);
            if (!converted.Success || converted.OutputData is null)
            {
                return null;
            }

            data = converted.OutputData;
            nif = NifParser.Parse(data);
            if (nif is null)
            {
                return null;
            }
        }

        var model = NifGeometryExtractor.Extract(
            data, nif,
            textureResolver: _textureResolver,
            bindPoseOnly: false,
            skipSkinning: true,
            treatRootsAsIdentity: true,
            collectBillboards: true,
            dropBoneAttachedShapes: true);
        return OblivionFlameModel.FromExtracted(data, nif, model);
    }

    /// <summary>Emits attachment refusals and counts through the independently enabled decode and profiler diagnostics.</summary>
    /// <param name="path">The host model path used to identify the diagnostic.</param>
    /// <param name="plan">The attachment or detach work requested for the host.</param>
    /// <param name="result">The applied work, including omitted flames and removed host shapes.</param>
    private static void TraceFlameAttachment(
        string path, OblivionFlameAttachmentPlan plan, OblivionFlameAttachmentResult result)
    {
        if (DecodeDiagnosticsEnabled)
        {
            foreach (var diagnostic in result.Diagnostics)
            {
                Console.WriteLine($"[flame-diag] '{path}' {diagnostic}");
            }
        }

        if (!RendererProfilerTrace.IsEnabled)
        {
            return;
        }

        RendererProfilerTrace.Event("tes4-flame-attachment", new Dictionary<string, object?>
        {
            ["path"] = path,
            ["mode"] = plan.Mode.ToString(),
            ["flameNodes"] = plan.FlameNodesReached,
            ["attachments"] = plan.Attachments.Count,
            ["flameSubmeshes"] = result.Flames.Count,
            ["droppedHostSubmeshes"] = result.DroppedHostSubmeshes,
            ["diagnostics"] = result.Diagnostics
        });
    }

    public static string NormalizeModelPath(string modelPath) =>
        ReferenceModelPath.Normalize(modelPath);

    /// <summary>
    ///     Stable FNV-1a hash of the model path, used to seed the deterministic SpeedTree generator so
    ///     the same tree type produces identical geometry across decode/cache cycles and process runs.
    /// </summary>
    private static uint StableSeed(string path)
    {
        var hash = 2166136261u;
        foreach (var ch in path)
        {
            hash = (hash ^ char.ToLowerInvariant(ch)) * 16777619u;
        }

        return hash;
    }

}
#endif
