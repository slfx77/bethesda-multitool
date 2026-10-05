using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The bounded content probe behind <see cref="NifModelReader.Probe" /> and the scope rule
///     <see cref="NifModelReader.Read" /> shares with it (plan section 6, slice 2; cut-1b slice 10; cut 2). Recognition
///     needs the NIF header line ("Gamebryo File Format, Version " or "NetImmerse File Format, Version " with a newline in
///     the first 60 bytes, as NifParser requires); the file extension is never consulted.
/// </summary>
/// <remarks>
///     <para>
///         Supported: a scene graph at 20.2.0.7, user 11, BS 14, 21, 26, 32 or 34, in either byte order; since cut-1b
///         slice 10 a <c>.kf</c> animation stream (a root that is an NiSequence, the read requiring every root to be an
///         NiControllerSequence) at 20.2.0.7, user 11 and any of the BS versions <see cref="AnimationStreamBsVersions" />
///         lists, the scene-graph ones plus BS 24, 25, 27, 28, 30, 31 and 33, which only animation streams use; and since
///         cut 2 the one pre-20.2.0.5 key the reader reads, little-endian 20.0.0.4 at user 10 or 11, BS 11
///         (<see cref="IsLegacyKfKey" />), as a <c>.kf</c> animation stream whose blocks all use one of the 16 types
///         measured at this version (<see cref="LegacyKfBlockTypes" />: the eight of the five FNV-shipped files, exact
///         tiling in <c>TestOutput/cut2-prep-20260928/kf2004</c>, and since cut-2 slice K2 the eight more the Oblivion
///         <c>.kf</c> use, exact tiling of all 2,448 Oblivion 20.0.0.4 <c>.kf</c> in
///         <c>TestOutput/cut2-nif-k2-20261003</c>) and, since cut-2 slice K1, as a scene graph whose blocks all use
///         one of the 69 types the 34 Oblivion 20.0.0.4 skeletons use (<see cref="LegacySceneGraphBlockTypes" />,
///         measured 2026-10-03, <c>TestOutput/cut2-remaining-plans-20261003/receipts/obl_skeleton_types.txt</c>; exact
///         tiling of all 34 and of <c>triggers/collisionboxstatic.nif</c> in
///         <c>TestOutput/cut2-nif-k1-20261003</c>), read for its nodes (<see cref="NifModelLegacySceneGraphReader" />).
///         That identity is the Oblivion-era identity, not the FNV files' alone: 2,448 <c>.kf</c> of Oblivion's mesh
///         archives carry it (2,008 at user 11, 440 at user 10; 1,834 in <c>Oblivion - Meshes.bsa</c>, 614 in
///         <c>DLCShiveringIsles - Meshes.bsa</c>; measured 2026-10-04 with the Python probe,
///         <c>TestOutput/cut2-nif-k2-20261003/receipts/k2_measure.json</c>), 1,762 of them over the first eight types and
///         686 also over the eight K2 added, so every one of them is within the bound since K2; a stream with any other
///         type stays <c>later-cut(2)</c> until that layout is measured (<see cref="LegacyKfBlockTypeRejection" />), and a
///         scene graph with a type outside the 69 the same way (<see cref="LegacySceneGraphBlockTypeRejection" />). Both
///         are the rules the Python probe's <c>legacy_kf_decline</c> applies (the scene-graph one at its scope
///         <c>cut2</c>), so the gate instruments decline the same files. Unsupported with a stated reason: any other
///         20.0.0.4 file (<c>later-cut(2)</c>: a block type outside the bound of its kind, and a 20.0.0.4 file at another
///         user or BS version or in big-endian order), a 20.2.0.7 scene graph at an animation-only BS version
///         (<c>animation-stream key</c>) and every other version (<c>other version</c>).
///     </para>
///     <para>
///         The root is taken from the footer when the whole file is in the prefix and the header carries the Block Size
///         array (20.2.0.5 and later), and from block 0 (the Gamebryo convention) otherwise. A 20.0.0.4 header has no
///         Block Size array and no string table, so the probe never reaches its footer: block 0 decides, an NiSequence
///         there being the <c>.kf</c> kind and anything else the scene-graph kind, and the read decides again from the
///         real footer (<see cref="NifModelReader.IsAnimationStream" /> and the version-aware
///         <see cref="GraphScopeRejection" />). Each bound is decided on the block types the header walk read (every
///         retail header of this key fits the prefix many times over: the five FNV <c>.kf</c> headers are under 0x1D0
///         bytes, the 34 skeletons' under 0x400); should the prefix run out inside the type indices, the types read so far
///         decide and the read decides again over the whole block table, before any block is decoded
///         (<see cref="LegacyBlockTableRejection" />).
///     </para>
///     <para>
///         Confidence is Confirmed when the header lies wholly inside the prefix, Tentative when it does not (the prefix
///         ran out, or the content is complete but the header is truncated or implausible). A supported key stays
///         Supported in those cases, so the read reports the precise corruption instead of the probe hiding it; an
///         animation-only BS version whose footer the prefix does not reach is Supported and Tentative for the same
///         reason (a block-0 root is only a convention), the read deciding from the footer, and so is a 20.0.0.4 file
///         whose block 0 is beyond the prefix. The evidence description is the header identity, for example
///         <c>NIF 20.2.0.7, user 11, BS 34, little-endian</c>, with <see cref="AnimationStreamSuffix" /> appended for a
///         <c>.kf</c> stream and <see cref="LegacySceneGraphSuffix" /> for an admitted 20.0.0.4 scene graph; a 20.0.0.4
///         file declined for a block type keeps the plain identity. Shared's info formatter prints it beside the format.
///     </para>
/// </remarks>
internal static class NifModelProbe
{
    /// <summary>The binary version the reader reads, 20.2.0.7.</summary>
    public const uint SupportedVersion = 0x14020007;

    /// <summary>The user version the reader reads.</summary>
    public const uint SupportedUserVersion = 11;

    /// <summary>
    ///     The one pre-20.2.0.5 binary version the reader reads (cut 2), and only little-endian at
    ///     <see cref="LegacyKfUserVersions" /> and <see cref="LegacyKfBsVersion" />: a <c>.kf</c> animation stream over
    ///     <see cref="LegacyKfBlockTypes" />, or (cut-2 slice K1) a scene graph over <see cref="LegacySceneGraphBlockTypes" />.
    /// </summary>
    public const uint LegacyKfVersion = NifVersions.Gamebryo20004;

    /// <summary>The BS stream version of the 20.0.0.4 key.</summary>
    public const uint LegacyKfBsVersion = 11;

    /// <summary>The suffix the evidence description carries for a <c>.kf</c> animation stream.</summary>
    public const string AnimationStreamSuffix = ", .kf animation stream";

    /// <summary>
    ///     The suffix the evidence description carries for a 20.0.0.4 scene graph the reader admits (cut-2 slice K1): its
    ///     nodes are typed and every other block is kept as native state.
    /// </summary>
    public const string LegacySceneGraphSuffix = ", scene graph (nodes typed)";

    /// <summary>The reason category of a scene graph at a BS version only animation streams use.</summary>
    public const string AnimationStreamKeyCategory = "animation-stream key";

    /// <summary>
    ///     The reason category of every 20.0.0.4 file the reader does not read: another user or BS version, big-endian
    ///     order, or a block type outside the bound of its kind (the Oblivion-era layouts not measured yet).
    /// </summary>
    public const string LaterCutTwoCategory = "later-cut(2)";

    private const uint FirstVersionWithEndianByte = 0x14000003;
    private const uint FirstVersionWithBlockSizes = 0x14020005;
    private const uint FirstVersionWithStringTable = 0x14010001;
    private const int MaximumHeaderLine = 60;
    private const string SequenceType = "NiSequence";
    private const string ControllerSequenceType = "NiControllerSequence";

    private static readonly byte[] GamebryoSignature = "Gamebryo File Format, Version "u8.ToArray();
    private static readonly byte[] NetImmerseSignature = "NetImmerse File Format, Version "u8.ToArray();

    /// <summary>The BS versions a scene graph (<c>.nif</c>) is read at.</summary>
    public static IReadOnlyList<uint> SupportedBsVersions { get; } = [14, 21, 26, 32, 34];

    /// <summary>The 20.2.0.7 user-11 BS versions only <c>.kf</c> animation streams use; read as <c>.kf</c> streams only.</summary>
    public static IReadOnlyList<uint> AnimationStreamOnlyBsVersions { get; } = [24, 25, 27, 28, 30, 31, 33];

    /// <summary>Every BS version a 20.2.0.7 <c>.kf</c> animation stream is read at, ascending (the two lists above together).</summary>
    public static IReadOnlyList<uint> AnimationStreamBsVersions { get; } = [14, 21, 24, 25, 26, 27, 28, 30, 31, 32, 33, 34];

    /// <summary>
    ///     The user versions of the 20.0.0.4 key (of the five FNV-shipped <c>.kf</c> three store 10 and two 11; of the
    ///     2,448 Oblivion 20.0.0.4 <c>.kf</c> 440 and 2,008; the 34 Oblivion 20.0.0.4 skeletons all store 11).
    /// </summary>
    public static IReadOnlyList<uint> LegacyKfUserVersions { get; } = [10, 11];

    /// <summary>
    ///     The 16 block types the 20.0.0.4 <c>.kf</c> read is bounded to, spelled as the Python probe's
    ///     <c>LEGACY_KF_TYPES</c>: first the eight the five FNV-shipped files use, whose 20.0.0.4 layouts were checked against
    ///     nif.xml by exact tiling (<c>TestOutput/cut2-prep-20260928/kf2004</c>); then (cut-2 slice K2) the eight the 686
    ///     Oblivion 20.0.0.4 <c>.kf</c> outside those use, in the order of the files using them (NiFloatInterpolator 682,
    ///     NiFloatData 527, NiBSplineCompFloatInterpolator 207, NiBoolInterpolator 89, NiBoolData 17, NiPoint3Interpolator
    ///     3, NiPosData 3, NiBSplineTransformInterpolator 1). nif.xml gives each of those, and every struct it reaches, the
    ///     same shape at 20.0.0.4 as at 20.2.0.7 (NiQuatTransform's TRS Valid flags end at 10.1.0.109, a bool is one byte
    ///     since 4.1.0.1), and all 2,448 Oblivion 20.0.0.4 <c>.kf</c> tile exactly under it by the independent Python walk
    ///     and an nif.xml-driven walk, block for block. Independent cover values are retained, while 8,811 assumed
    ///     rotation-control norm checks and one source NaN are documented rather than normalized
    ///     (<c>TestOutput/cut2-nif-k2-20261005/REPORT.md</c>). Their keys use the same views as at 20.2.0.7
    ///     (<see cref="NifModelAnimationSource" />). A stream of the key identity whose blocks use any other type is
    ///     declined by <see cref="LegacyKfBlockTypeRejection" /> until that layout is measured.
    /// </summary>
    public static IReadOnlyList<string> LegacyKfBlockTypes { get; } =
    [
        "NiControllerSequence", "NiTextKeyExtraData", "NiStringPalette", "NiTransformInterpolator", "NiTransformData",
        "NiBSplineCompTransformInterpolator", "NiBSplineData", "NiBSplineBasisData", "NiFloatInterpolator",
        "NiFloatData", "NiBSplineCompFloatInterpolator", "NiBoolInterpolator", "NiBoolData", "NiPoint3Interpolator",
        "NiPosData", "NiBSplineTransformInterpolator"
    ];

    /// <summary>
    ///     The 69 block types the 20.0.0.4 scene-graph read is bounded to (cut-2 slice K1), in ordinal order: the types the
    ///     34 Oblivion 20.0.0.4 <c>skeleton.nif</c> and <c>skeletonbeast.nif</c> of <c>Oblivion - Meshes.bsa</c> use
    ///     (measured 2026-10-03, <c>TestOutput/cut2-remaining-plans-20261003/receipts/obl_skeleton_types.txt</c>), which
    ///     include all nine of FNV and FO3's <c>triggers/collisionboxstatic.nif</c>. Every one walks exactly at 20.0.0.4,
    ///     BS 11 on all 35 files, by the independent Python walk (the probe's <c>LEGACY_SCENE_GRAPH_TYPES</c>, the same set)
    ///     and by an nif.xml-driven walk, block for block (<c>TestOutput/cut2-nif-k1-20261003/IMPLEMENTATION.md</c>). A
    ///     scene graph of the key identity with any other type is declined by
    ///     <see cref="LegacySceneGraphBlockTypeRejection" /> until that layout is measured.
    /// </summary>
    public static IReadOnlyList<string> LegacySceneGraphBlockTypes { get; } =
    [
        "BSBound", "BSParentVelocityModifier", "BSXFlags", "NiAlphaController", "NiAlphaProperty",
        "NiBSBoneLODController", "NiBoolData", "NiBoolInterpolator", "NiBoolTimelineInterpolator", "NiColorData",
        "NiFlipController", "NiFloatData", "NiFloatInterpolator", "NiGeomMorpherController", "NiMaterialColorController",
        "NiMaterialProperty", "NiMorphData", "NiNode", "NiPSysAgeDeathModifier", "NiPSysBoundUpdateModifier",
        "NiPSysBoxEmitter", "NiPSysColorModifier", "NiPSysCylinderEmitter", "NiPSysData", "NiPSysEmitterCtlr",
        "NiPSysEmitterDeclinationCtlr", "NiPSysEmitterInitialRadiusCtlr", "NiPSysEmitterLifeSpanCtlr",
        "NiPSysEmitterSpeedCtlr", "NiPSysGravityModifier", "NiPSysGrowFadeModifier", "NiPSysMeshEmitter",
        "NiPSysModifierActiveCtlr", "NiPSysPositionModifier", "NiPSysRotationModifier", "NiPSysSpawnModifier",
        "NiPSysSphereEmitter", "NiPSysUpdateCtlr", "NiParticleSystem", "NiPoint3Interpolator", "NiPosData",
        "NiSourceTexture", "NiStencilProperty", "NiStringExtraData", "NiTextKeyExtraData", "NiTexturingProperty",
        "NiTransformController", "NiTransformData", "NiTransformInterpolator", "NiTriShape", "NiTriShapeData",
        "NiTriStrips", "NiTriStripsData", "NiVertexColorProperty", "NiVisController", "NiZBufferProperty",
        "bhkBlendCollisionObject", "bhkBlendController", "bhkBoxShape", "bhkCapsuleShape", "bhkCollisionObject",
        "bhkConvexVerticesShape", "bhkLimitedHingeConstraint", "bhkMalleableConstraint", "bhkRagdollConstraint",
        "bhkRigidBody", "bhkRigidBodyT", "bhkSphereShape", "bhkStiffSpringConstraint"
    ];

    /// <summary>Probes one bounded candidate.</summary>
    public static ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var content = candidate.Content;
        if (!HasHeaderLine(content, out var newline))
        {
            return ModelProbeResult.NotAModel;
        }

        var identity = NifParser.ProbeVersionInfo(content.ToArray());
        if (identity is not { } id || IdentityEnd(newline, id.BinaryVersion, id.UserVersion) > content.Length)
        {
            return new ModelProbeResult(ModelProbeKind.Unsupported, ModelProbeConfidence.Tentative,
                new ModelProbeEvidence(0, content.Length, "NIF header line without complete version fields"),
                string.Create(CultureInfo.InvariantCulture,
                    $"truncated: the {content.Length}-byte content ends before the NIF version fields are complete."));
        }

        var identityEnd = IdentityEnd(newline, id.BinaryVersion, id.UserVersion);
        var description = Describe(id.BinaryVersion, id.UserVersion, id.BsVersion, id.IsBigEndian);
        if (ScopeRejection(id.BinaryVersion, id.UserVersion, id.BsVersion, id.IsBigEndian) is { } rejection)
        {
            return new ModelProbeResult(ModelProbeKind.Unsupported, ModelProbeConfidence.Confirmed,
                new ModelProbeEvidence(0, identityEnd, description), rejection);
        }

        // The key has a fixed identity layout: version, endian byte, user version, Num Blocks, BS version.
        var blockCount = BinaryPrimitives.ReadUInt32LittleEndian(content[(identityEnd - 8)..]);
        var header = NifModelProbeHeader.Read(content, identityEnd, blockCount, id.IsBigEndian,
            id.BinaryVersion >= FirstVersionWithBlockSizes, id.BinaryVersion >= FirstVersionWithStringTable);
        var complete = header.Status == NifModelProbeHeaderStatus.Complete;
        var examined = header.ExaminedBytes;
        var rootTypes = RootTypes(content, candidate.IsComplete, header, blockCount, id.IsBigEndian, ref examined,
            out var fromFooter);
        var isAnimationStream = rootTypes.Any(IsAnimationRoot);
        var confidence = complete ? ModelProbeConfidence.Confirmed : ModelProbeConfidence.Tentative;
        var length = Math.Clamp(examined, 1, content.Length);
        if (isAnimationStream)
        {
            if (LegacyKfBlockTypeRejection(id.BinaryVersion, id.UserVersion, id.BsVersion, id.IsBigEndian,
                    BlockTypes(header)) is { } typeRejection)
            {
                // The key identity over a block type outside the measured ones: later-cut(2), as the Python probe
                // declines it; the evidence is the plain identity.
                return new ModelProbeResult(ModelProbeKind.Unsupported, confidence,
                    new ModelProbeEvidence(0, length, description), typeRejection);
            }

            var streamEvidence = new ModelProbeEvidence(0, length,
                DescribeAnimationStream(id.BinaryVersion, id.UserVersion, id.BsVersion, id.IsBigEndian));
            return ByHeaderStatus(header, candidate.IsComplete, content.Length, confidence, streamEvidence);
        }

        var evidence = new ModelProbeEvidence(0, length, description);
        if (IsLegacyKfKey(id.BinaryVersion, id.UserVersion, id.BsVersion, id.IsBigEndian))
        {
            return LegacySceneGraph(id, header, candidate.IsComplete, content.Length, confidence, length, evidence,
                rootTypes.Count > 0);
        }

        if (!SupportedBsVersions.Contains(id.BsVersion))
        {
            if (fromFooter)
            {
                return new ModelProbeResult(ModelProbeKind.Unsupported, confidence, evidence,
                    AnimationStreamKeyReason(id.BsVersion));
            }

            // Only an animation stream uses this BS version, but the footer is beyond the prefix (block 0 is only the
            // Gamebryo convention for the root): the read decides from the footer, as it reports any corruption the
            // probe cannot see.
            return new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Tentative, evidence,
                string.Create(CultureInfo.InvariantCulture,
                    $"The footer roots are not within the {content.Length}-byte probe content; NIF 20.2.0.7, user 11, " +
                    $"BS {id.BsVersion} is read only as a .kf animation stream, which the read checks."));
        }

        return ByHeaderStatus(header, candidate.IsComplete, content.Length, confidence, evidence);
    }

    /// <summary>
    ///     True for the one pre-20.2.0.5 identity the reader reads (cut 2): little-endian 20.0.0.4 at user 10 or 11,
    ///     BS 11, as a <c>.kf</c> animation stream over <see cref="LegacyKfBlockTypes" />
    ///     (<see cref="LegacyKfBlockTypeRejection" />) or, since cut-2 slice K1, as a scene graph over
    ///     <see cref="LegacySceneGraphBlockTypes" /> (<see cref="LegacySceneGraphBlockTypeRejection" />). It is the
    ///     Oblivion-era identity (598 of 600 sampled Oblivion <c>.kf</c>, 34 of the 36 Oblivion skeletons), of which FNV
    ///     ships six files; the decoder's legacy header branch (<c>NifHeaderLayout</c>) reads exactly this identity.
    /// </summary>
    /// <param name="version">The binary version.</param>
    /// <param name="userVersion">The user version.</param>
    /// <param name="bsVersion">The BS stream version.</param>
    /// <param name="bigEndian">Whether the body byte order is big-endian (endian byte 0).</param>
    /// <returns>True for the 20.0.0.4 key.</returns>
    public static bool IsLegacyKfKey(uint version, uint userVersion, uint bsVersion, bool bigEndian)
    {
        return version == LegacyKfVersion && !bigEndian && LegacyKfUserVersions.Contains(userVersion) &&
               bsVersion == LegacyKfBsVersion;
    }

    /// <summary>
    ///     The reason a <c>.kf</c> of the 20.0.0.4 key uses a block type outside <see cref="LegacyKfBlockTypes" />: the
    ///     <c>later-cut(2)</c> decline naming the first such type in ordinal order, as the Python probe's
    ///     <c>legacy_kf_decline</c> names it. Null when the identity is not the key, or every block's type is one of
    ///     the 16. The probe applies it to the types its header walk read, the read to the whole block table, so
    ///     the two gate instruments and the read decline the same files (since cut-2 slice K2 no shipped Oblivion
    ///     <c>.kf</c> of the key: all 2,448 are within the bound).
    /// </summary>
    /// <param name="version">The binary version.</param>
    /// <param name="userVersion">The user version.</param>
    /// <param name="bsVersion">The BS stream version.</param>
    /// <param name="bigEndian">Whether the body byte order is big-endian.</param>
    /// <param name="blockTypes">The type of every block, in block order (repeats allowed).</param>
    /// <returns>The reason, or null.</returns>
    public static string? LegacyKfBlockTypeRejection(uint version, uint userVersion, uint bsVersion, bool bigEndian,
        IEnumerable<string> blockTypes)
    {
        ArgumentNullException.ThrowIfNull(blockTypes);
        if (!IsLegacyKfKey(version, userVersion, bsVersion, bigEndian) ||
            FirstOutside(blockTypes, LegacyKfBlockTypes) is not { } other)
        {
            return null;
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"{LaterCutTwoCategory}: NIF 20.0.0.4 (user {userVersion}, BS {bsVersion}) is read as a .kf animation " +
            $"stream only over the {LegacyKfBlockTypes.Count} block types measured at this version " +
            $"({string.Join(", ", LegacyKfBlockTypes)}); {other} is not among them, and the other Oblivion-era layouts " +
            $"are read from cut 2 as they are measured.");
    }

    /// <summary>
    ///     The reason a scene graph of the 20.0.0.4 key uses a block type outside
    ///     <see cref="LegacySceneGraphBlockTypes" /> (cut-2 slice K1): the <c>later-cut(2)</c> decline naming the first
    ///     such type in ordinal order, as the Python probe's <c>legacy_kf_decline</c> names it at scope <c>cut2</c>. Null
    ///     when the identity is not the key, or every block's type is one of the 69.
    /// </summary>
    /// <param name="version">The binary version.</param>
    /// <param name="userVersion">The user version.</param>
    /// <param name="bsVersion">The BS stream version.</param>
    /// <param name="bigEndian">Whether the body byte order is big-endian.</param>
    /// <param name="blockTypes">The type of every block, in block order (repeats allowed).</param>
    /// <returns>The reason, or null.</returns>
    public static string? LegacySceneGraphBlockTypeRejection(uint version, uint userVersion, uint bsVersion,
        bool bigEndian, IEnumerable<string> blockTypes)
    {
        ArgumentNullException.ThrowIfNull(blockTypes);
        if (!IsLegacyKfKey(version, userVersion, bsVersion, bigEndian) ||
            FirstOutside(blockTypes, LegacySceneGraphBlockTypes) is not { } other)
        {
            return null;
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"{LaterCutTwoCategory}: NIF 20.0.0.4 (user {userVersion}, BS {bsVersion}) is read as a scene graph only " +
            $"over the {LegacySceneGraphBlockTypes.Count} block types the 34 Oblivion 20.0.0.4 skeletons use (measured; " +
            $"its nodes typed, every other block kept as native state); {other} is not among them, and the other " +
            $"Oblivion-era layouts are read from cut 2 as they are measured.");
    }

    /// <summary>
    ///     The read's bound for the 20.0.0.4 key before any block is decoded (cut-2 slice K1). The header has no Block
    ///     Size array, so NifParser sizes every block with its legacy measure walk; a block whose layout that walk cannot
    ///     size empties the block list, and the decoder would then report corrupt input where the file is merely outside
    ///     the measured layouts. This walks the header again (<see cref="NifModelProbeHeader" />) for the type of every
    ///     block and applies the bound of the kind block 0 names, exactly as the probe and the Python probe do: the
    ///     <c>.kf</c> bound (<see cref="LegacyKfBlockTypeRejection" />) when block 0 is an NiSequence, else the scene-graph
    ///     bound (<see cref="LegacySceneGraphBlockTypeRejection" />). The read decides again from the real footer once the
    ///     layout is validated. Null when the identity is not the key, the header cannot be walked (the decoder reports
    ///     that), or every block is within the bound.
    /// </summary>
    /// <param name="file">The whole file.</param>
    /// <param name="info">NifParser's header.</param>
    /// <returns>The reason, or null.</returns>
    public static string? LegacyBlockTableRejection(ReadOnlySpan<byte> file, NifInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        if (!IsLegacyKfKey(info.BinaryVersion, info.UserVersion, info.BsVersion, info.IsBigEndian) ||
            info.BlockCount <= 0 || !HasHeaderLine(file, out var newline))
        {
            return null;
        }

        var identityEnd = IdentityEnd(newline, info.BinaryVersion, info.UserVersion);
        if (identityEnd > file.Length)
        {
            return null;
        }

        var header = NifModelProbeHeader.Read(file, identityEnd, (uint)info.BlockCount, info.IsBigEndian, false, false);
        if (header.Status != NifModelProbeHeaderStatus.Complete || header.BlockTypeIndices.Count == 0)
        {
            return null;
        }

        var types = BlockTypes(header).ToList();
        return IsAnimationRoot(types[0])
            ? LegacyKfBlockTypeRejection(info.BinaryVersion, info.UserVersion, info.BsVersion, info.IsBigEndian, types)
            : LegacySceneGraphBlockTypeRejection(info.BinaryVersion, info.UserVersion, info.BsVersion,
                info.IsBigEndian, types);
    }

    /// <summary>
    ///     The reason a header identity is outside every key the reader reads, or null when it is 20.2.0.7, user 11 at
    ///     one of <see cref="AnimationStreamBsVersions" />, or the 20.0.0.4 key (whether a file at either is read depends
    ///     on its roots and, at 20.0.0.4, on its block types: <see cref="GraphScopeRejection" />,
    ///     <see cref="LegacyKfBlockTypeRejection" />). Used by the probe and, as a <see cref="NotSupportedException" />
    ///     message, by the read.
    /// </summary>
    /// <param name="version">The binary version.</param>
    /// <param name="userVersion">The user version.</param>
    /// <param name="bsVersion">The BS stream version.</param>
    /// <param name="bigEndian">Whether the body byte order is big-endian.</param>
    /// <returns>The reason, or null for a key the reader reads.</returns>
    public static string? ScopeRejection(uint version, uint userVersion, uint bsVersion, bool bigEndian)
    {
        if (version == SupportedVersion && userVersion == SupportedUserVersion &&
            AnimationStreamBsVersions.Contains(bsVersion))
        {
            return null;
        }

        if (IsLegacyKfKey(version, userVersion, bsVersion, bigEndian))
        {
            return null;
        }

        if (version == LegacyKfVersion)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"{LaterCutTwoCategory}: NIF 20.0.0.4 (user {userVersion}, BS {bsVersion}, " +
                $"{(bigEndian ? "big-endian" : "little-endian")}) is outside the one 20.0.0.4 key read, little-endian at " +
                $"user 10 or 11, BS 11 (the Oblivion-era identity: a .kf animation stream over the " +
                $"{LegacyKfBlockTypes.Count} block types measured at this version, or a scene graph over the " +
                $"{LegacySceneGraphBlockTypes.Count} block types of the 34 Oblivion skeletons); the other Oblivion-era " +
                $"identities are read from cut 2.");
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"other version: NIF {FormatVersion(version)}, user {userVersion}, BS {bsVersion} is outside the reader's " +
            $"keys (20.2.0.7, user 11: a scene graph at BS 14, 21, 26, 32 or 34; a .kf animation stream also at BS 24, " +
            $"25, 27, 28, 30, 31 or 33; and little-endian 20.0.0.4 at user 10 or 11, BS 11: a .kf animation stream or a " +
            $"scene graph, each over its measured block types).");
    }

    /// <summary>
    ///     The reason a scene graph (no animation-stream root) is not read: at the 20.0.0.4 key the scene-graph bound
    ///     (<see cref="LegacySceneGraphBlockTypeRejection" />, cut-2 slice K1), null when every block is within it; at
    ///     20.2.0.7 the <c>animation-stream key</c> reason for a BS version only streams use, null when the BS version is
    ///     one a scene graph is read at.
    /// </summary>
    /// <param name="version">The binary version.</param>
    /// <param name="userVersion">The user version.</param>
    /// <param name="bsVersion">The BS stream version.</param>
    /// <param name="bigEndian">Whether the body byte order is big-endian.</param>
    /// <param name="blockTypes">The type of every block, in block order (the bound of the 20.0.0.4 key reads it).</param>
    /// <returns>The reason, or null.</returns>
    public static string? GraphScopeRejection(uint version, uint userVersion, uint bsVersion, bool bigEndian,
        IEnumerable<string> blockTypes)
    {
        ArgumentNullException.ThrowIfNull(blockTypes);
        if (IsLegacyKfKey(version, userVersion, bsVersion, bigEndian))
        {
            return LegacySceneGraphBlockTypeRejection(version, userVersion, bsVersion, bigEndian, blockTypes);
        }

        return SupportedBsVersions.Contains(bsVersion) ? null : AnimationStreamKeyReason(bsVersion);
    }

    /// <summary>The reason text of <see cref="GraphScopeRejection" /> for an animation-only BS version.</summary>
    public static string AnimationStreamKeyReason(uint bsVersion)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"{AnimationStreamKeyCategory}: NIF 20.2.0.7, user 11, BS {bsVersion} is read only as a .kf animation " +
            $"stream (its roots NiControllerSequence blocks); a scene graph is read at BS 14, 21, 26, 32 and 34.");
    }

    /// <summary>
    ///     The reason a file whose roots mix an animation sequence with other blocks, or name an NiSequence that is not an
    ///     NiControllerSequence, is not read.
    /// </summary>
    public static string MixedRootsReason(string rootType)
    {
        return $"{AnimationStreamKeyCategory}: the footer names an {rootType} root beside roots that are not all " +
               "NiControllerSequence blocks; a .kf animation stream is read only when every root is an " +
               "NiControllerSequence.";
    }

    /// <summary>True for NiSequence and its subclasses (NiControllerSequence), the root type of a .kf stream.</summary>
    public static bool IsAnimationRoot(string typeName)
    {
        return NifSchema.LoadEmbedded().Inherits(typeName, SequenceType);
    }

    /// <summary>True for NiControllerSequence and its subclasses, the root type a <c>.kf</c> stream is read from.</summary>
    public static bool IsAnimationStreamRoot(string typeName)
    {
        return NifSchema.LoadEmbedded().Inherits(typeName, ControllerSequenceType);
    }

    /// <summary>The header identity, for example <c>NIF 20.2.0.7, user 11, BS 34, little-endian</c>.</summary>
    public static string Describe(uint version, uint userVersion, uint bsVersion, bool bigEndian)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"NIF {FormatVersion(version)}, user {userVersion}, BS {bsVersion}, " +
            $"{(bigEndian ? "big-endian" : "little-endian")}");
    }

    /// <summary>
    ///     The header identity of a <c>.kf</c> animation stream, for example
    ///     <c>NIF 20.2.0.7, user 11, BS 24, little-endian, .kf animation stream</c>.
    /// </summary>
    public static string DescribeAnimationStream(uint version, uint userVersion, uint bsVersion, bool bigEndian)
    {
        return Describe(version, userVersion, bsVersion, bigEndian) + AnimationStreamSuffix;
    }

    /// <summary>
    ///     The header identity of an admitted 20.0.0.4 scene graph (cut-2 slice K1), for example
    ///     <c>NIF 20.0.0.4, user 11, BS 11, little-endian, scene graph (nodes typed)</c>.
    /// </summary>
    public static string DescribeLegacySceneGraph(uint version, uint userVersion, uint bsVersion, bool bigEndian)
    {
        return Describe(version, userVersion, bsVersion, bigEndian) + LegacySceneGraphSuffix;
    }

    /// <summary>A binary version in dotted form, for example 0x14020007 as <c>20.2.0.7</c>.</summary>
    public static string FormatVersion(uint version)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"{version >> 24}.{(version >> 16) & 0xFF}.{(version >> 8) & 0xFF}.{version & 0xFF}");
    }

    /// <summary>
    ///     The probe's answer for a file of the 20.0.0.4 key whose block 0 is not a sequence (cut-2 slice K1): declined
    ///     when a block type the header walk read is outside <see cref="LegacySceneGraphBlockTypes" /> (the plain
    ///     identity as evidence), else Supported with <see cref="LegacySceneGraphSuffix" /> by the header status. When the
    ///     prefix ran out before block 0's type, the kind is not known: Supported and Tentative with the plain identity,
    ///     the read deciding over the whole block table.
    /// </summary>
    private static ModelProbeResult LegacySceneGraph(NifParser.NifVersionProbe id, NifModelProbeHeader header,
        bool isComplete, int contentLength, ModelProbeConfidence confidence, int length, ModelProbeEvidence evidence,
        bool blockZeroRead)
    {
        if (LegacySceneGraphBlockTypeRejection(id.BinaryVersion, id.UserVersion, id.BsVersion, id.IsBigEndian,
                BlockTypes(header)) is { } typeRejection)
        {
            return new ModelProbeResult(ModelProbeKind.Unsupported, confidence, evidence, typeRejection);
        }

        if (!blockZeroRead)
        {
            return ByHeaderStatus(header, isComplete, contentLength, confidence, evidence);
        }

        var graphEvidence = new ModelProbeEvidence(0, length,
            DescribeLegacySceneGraph(id.BinaryVersion, id.UserVersion, id.BsVersion, id.IsBigEndian));
        return ByHeaderStatus(header, isComplete, contentLength, confidence, graphEvidence);
    }

    /// <summary>The Supported result for a header status: Confirmed and silent when complete, else Tentative with the problem.</summary>
    private static ModelProbeResult ByHeaderStatus(NifModelProbeHeader header, bool isComplete, int contentLength,
        ModelProbeConfidence confidence, ModelProbeEvidence evidence)
    {
        return header.Status switch
        {
            NifModelProbeHeaderStatus.Complete => new ModelProbeResult(ModelProbeKind.Supported, confidence, evidence),
            NifModelProbeHeaderStatus.Exhausted when !isComplete => new ModelProbeResult(
                ModelProbeKind.Supported, confidence, evidence, string.Create(CultureInfo.InvariantCulture,
                    $"The header extends past the {contentLength}-byte probe prefix (the prefix ends inside " +
                    $"{header.Problem}); the rest of the header was not checked.")),
            NifModelProbeHeaderStatus.Exhausted => new ModelProbeResult(ModelProbeKind.Supported, confidence,
                evidence, string.Create(CultureInfo.InvariantCulture,
                    $"truncated: the complete {contentLength}-byte content ends inside {header.Problem}; " +
                    $"reading reports the error.")),
            _ => new ModelProbeResult(ModelProbeKind.Supported, confidence, evidence,
                $"malformed header: {header.Problem}; reading reports the error.")
        };
    }

    private static bool HasHeaderLine(ReadOnlySpan<byte> content, out int newline)
    {
        newline = content[..Math.Min(MaximumHeaderLine, content.Length)].IndexOf((byte)0x0A);
        return newline > 0 &&
               ((content.StartsWith(GamebryoSignature) && newline > GamebryoSignature.Length) ||
                (content.StartsWith(NetImmerseSignature) && newline > NetImmerseSignature.Length));
    }

    /// <summary>
    ///     One past the identity fields NifParser.ProbeVersionInfo reads: version, the endian byte (since 20.0.0.3), the
    ///     user version (since 10.0.1.8), Num Blocks and, when the BSStreamHeader gate holds, the BS version.
    /// </summary>
    private static int IdentityEnd(int newline, uint version, uint userVersion)
    {
        var position = newline + 1 + 4;
        if (version >= FirstVersionWithEndianByte)
        {
            position += 1;
        }

        if (NifVersions.HasUserVersion(version))
        {
            position += 4;
        }

        position += 4;
        if (NifVersions.HasBsStreamHeader(version, userVersion))
        {
            position += 4;
        }

        return position;
    }

    /// <summary>
    ///     The root block types: every footer root when the whole file is in the prefix, the header carries the Block
    ///     Size array and its footer reads cleanly (<paramref name="fromFooter" /> true), otherwise block 0 when its type
    ///     index was read, otherwise none.
    /// </summary>
    private static List<string> RootTypes(ReadOnlySpan<byte> content, bool isComplete, NifModelProbeHeader header,
        uint blockCount, bool bigEndian, ref int examined, out bool fromFooter)
    {
        fromFooter = false;
        var types = header.BlockTypeNames;
        var indices = header.BlockTypeIndices;
        if (header.Status == NifModelProbeHeaderStatus.Complete && isComplete && header.HasBlockSizes)
        {
            var footerOffset = (long)header.HeaderEnd + header.BlockSizes.Sum(size => (long)size);
            if (footerOffset <= content.Length - 4)
            {
                try
                {
                    var footer = NifFooterReader.Read(content, bigEndian, (int)footerOffset, (int)blockCount);
                    examined = content.Length;
                    fromFooter = true;
                    return footer.Roots.Select(root => types[indices[root]]).ToList();
                }
                catch (InvalidDataException)
                {
                    // A broken footer is the read's to report; fall back to the block-0 convention here.
                }
            }
        }

        return indices.Count > 0 ? [types[indices[0]]] : [];
    }

    /// <summary>The type of every block whose type index the header walk read, in block order.</summary>
    private static IEnumerable<string> BlockTypes(NifModelProbeHeader header)
    {
        return header.BlockTypeIndices.Select(index => header.BlockTypeNames[index]);
    }

    /// <summary>
    ///     The first block type outside <paramref name="bound" /> in ordinal order, or null when every type is in it.
    /// </summary>
    private static string? FirstOutside(IEnumerable<string> blockTypes, IReadOnlyList<string> bound)
    {
        return blockTypes.Where(type => !bound.Contains(type, StringComparer.Ordinal)).Min(StringComparer.Ordinal);
    }
}
