using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     Content-only NIF admission shared by the model probe and reader. Modern 20.2.0.7 scene and clip keys retain
///     their separate BS bounds. Legacy scene keys are little-endian 20.0.0.4/user 10 or 11 and 20.0.0.5/user 11,
///     all BS 11, with exact key-specific header-type bounds from the preserved census. Every admitted legacy scene
///     block still requires strict decoding and exact tiling; type membership alone proves no field semantics. Since
///     cut-2 package K4 the exact Skyrim LE key, little-endian 20.2.0.7/user 12/BS 83, is a scene-graph key
///     (<see cref="IsSkyrimLeKey" />); a <c>.kf</c> stream at that key is declined (none ships in the five Skyrim LE
///     mesh archives, measured 2026-10-12). Since cut-2 package K5 the exact Skyrim SE key, little-endian
///     20.2.0.7/user 12/BS 100, is a scene-graph key as well (<see cref="IsSkyrimSeKey" />), its <c>.kf</c> streams
///     declined the same way, and since cut-2 package K6 the exact Fallout 4 key, little-endian 20.2.0.7/user 12/BS 130
///     (<see cref="IsFallout4Key" />), its <c>.kf</c> streams declined the same way (the Fallout 4 archives ship none:
///     its animations are Havok <c>.hkx</c> files). Since cut-2 package K7 the exact Fallout 76 key, little-endian
///     20.2.0.7/user 12/BS 155 (<see cref="IsFallout76Key" />), is a scene-graph key too, its <c>.kf</c> streams declined
///     the same way (the Fallout 76 archives ship none either). Since cut-2 package K8 the NetImmerse 4.0.0.2 key
///     (Morrowind; <see cref="IsMorrowindKey" />) is a scene-graph key over its 50 measured scene-graph block types
///     (<see cref="MorrowindBlockTypes" />); its <c>.kf</c> streams (an NiSequenceStreamHelper root) and its two texture
///     files stored as NIFs (an NiPixelData root) are declined (<see cref="MorrowindBlockTypeRejection" />). Since cut-2
///     package K9 the ten Gamebryo 10.x keys Oblivion's meshes use (<see cref="OblivionTenKeys" />,
///     <see cref="IsOblivionTenKey" />: 10.0.1.0 to 10.2.0.0, little-endian) are scene-graph keys among the legacy ones
///     (<see cref="IsLegacySceneGraphKey" />), each over its own measured header-type bound
///     (<see cref="NifModelLegacyGraphScope" />); their <c>.kf</c> streams are declined (<see cref="OblivionTenKfReason" />).
///     Since cut-2 package K10 the three Starfield keys, little-endian 20.2.0.7/user 12 at BS 172, 173 and 175
///     (<see cref="StarfieldBsVersions" />, <see cref="IsStarfieldKey" />), are user-12 scene-graph keys, their
///     <c>.kf</c> streams declined the same way (the Starfield archives ship none: its animations are <c>.af</c>
///     files); BS 174 and BS 170 stay outside.
/// </summary>
/// <remarks>
///     The legacy header has no block sizes or string table. Block 0 decides the bounded probe's provisional kind;
///     the read decides again from the validated footer. Standalone legacy clips remain 20.0.0.4 over the 16 K2 types.
///     A truncated admitted prefix is tentative so the read can report corruption precisely. Unsupported identities
///     and types are declined before legacy measurement can misclassify an out-of-scope layout as corrupt data. The
///     Skyrim LE key stores block sizes, so it takes no header-type bound: its blocks decode as the 20.2.0.7 user-11
///     keys' do (strict for the node, geometry and geometry-data types, tolerant for the rest). The Skyrim SE key
///     (cut-2 package K5), the Fallout 4 key (cut-2 package K6), the Fallout 76 key (cut-2 package K7) and the three
///     Starfield keys (cut-2 package K10) do too. The 4.0.0.2 key (cut-2 package K8) stores no block-type table either:
///     each block is preceded by its own type name, so the probe sees block 0's type (the footer's first root on every
///     retail file) and the read applies the bound to each type as the decoder's measure reaches it, before the block
///     is walked; every block then decodes strictly. The 10.x keys (cut-2 package K9) store a block-type table but no
///     block sizes: the probe and the read take block 0's type for the kind and apply the key's bound to the header's
///     whole table before any block is decoded, and the decoder then measures every block itself
///     (<see cref="NifUnsizedBlockStream" />); 10.0.1.0 stores no BSStreamHeader, so its Num Blocks is the last
///     identity field.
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

    /// <summary>The user version of the Skyrim LE key (cut-2 package K4).</summary>
    public const uint SkyrimLeUserVersion = 12;

    /// <summary>The BS stream version of the Skyrim LE key (cut-2 package K4).</summary>
    public const uint SkyrimLeBsVersion = 83;

    /// <summary>The BS stream version of the Skyrim SE key (cut-2 package K5; its user version is the LE key's 12).</summary>
    public const uint SkyrimSeBsVersion = 100;

    /// <summary>The BS stream version of the Fallout 4 key (cut-2 package K6; its user version is the Skyrim 12).</summary>
    public const uint Fallout4BsVersion = 130;

    /// <summary>The BS stream version of the Fallout 76 key (cut-2 package K7; its user version is the Skyrim 12).</summary>
    public const uint Fallout76BsVersion = 155;

    /// <summary>
    ///     The reason a <c>.kf</c> stream at one of the Starfield keys is declined (cut-2 package K10): the keys are
    ///     admitted as scene graphs only.
    /// </summary>
    public const string StarfieldKfReason =
        LaterCutTwoCategory + ": the Starfield keys (20.2.0.7, user 12, BS 172, 173 and 175) are admitted as scene " +
        "graphs only (cut-2 package K10); no .kf stream of these keys has been measured (the Starfield archives ship " +
        "none: its animations are .af files).";

    /// <summary>The binary version of the Morrowind key (cut-2 package K8): NetImmerse 4.0.0.2, no user or BS version.</summary>
    public const uint MorrowindVersion = NifVersions.NetImmerse4002;

    /// <summary>The root type of a NetImmerse 4.0.0.2 <c>.kf</c> stream (cut-2 package K8).</summary>
    public const string SequenceStreamHelperType = "NiSequenceStreamHelper";

    /// <summary>The root type of a texture stored as a NIF at 4.0.0.2 (cut-2 package K8).</summary>
    public const string PixelDataType = "NiPixelData";

    /// <summary>The reason a NetImmerse 4.0.0.2 <c>.kf</c> stream is declined (cut-2 package K8).</summary>
    public const string MorrowindKfReason =
        LaterCutTwoCategory + ": a NetImmerse 4.0.0.2 .kf stream (an NiSequenceStreamHelper root over " +
        "NiKeyframeController and NiKeyframeData blocks, the pre-10.1 animation layout) is not read; only 4.0.0.2 " +
        "scene graphs are (cut-2 package K8), and the 162 .kf streams of the Morrowind archives are declined.";

    /// <summary>The reason a 4.0.0.2 NiPixelData block is declined (cut-2 package K8).</summary>
    public const string MorrowindPixelDataReason =
        LaterCutTwoCategory + ": NIF 4.0.0.2 block type NiPixelData (pixel data stored in the NIF) is not read; the " +
        "Morrowind archives ship it only as the root of two textures stored as NIFs (meshes/i/tx_crystal_02.nif and " +
        "tx_crystal_03.nif), which are not scene graphs.";

    /// <summary>
    ///     The reason a <c>.kf</c> stream (block 0 an NiSequence) at one of the Gamebryo 10.x keys is declined (cut-2 package
    ///     K9): the keys are admitted as scene graphs only.
    /// </summary>
    public const string OblivionTenKfReason =
        LaterCutTwoCategory + ": the Gamebryo 10.x keys (Oblivion's 10.0.1.0 to 10.2.0.0 meshes) are admitted as scene " +
        "graphs only (cut-2 package K9); a .kf stream at these keys (nine in Oblivion - Meshes.bsa, an " +
        "NiControllerSequence at block 0) is not read: the 10.1.0.106 and 10.2.0.0 NiControllerSequence layouts are not " +
        "mapped.";

    /// <summary>The suffix the evidence description carries for a <c>.kf</c> animation stream.</summary>
    public const string AnimationStreamSuffix = ", .kf animation stream";

    /// <summary>
    ///     The suffix the evidence description carries for a 20.0.0.4 scene graph the reader admits (cut-2 slice K1): its
    ///     nodes are typed and every other block is kept as native state.
    /// </summary>
    public const string LegacySceneGraphSuffix = ", scene graph";

    /// <summary>The reason category of a scene graph at a BS version only animation streams use.</summary>
    public const string AnimationStreamKeyCategory = "animation-stream key";

    /// <summary>
    ///     The reason category of every 20.0.0.4 file the reader does not read: another user or BS version, big-endian
    ///     order, or a block type outside the bound of its kind (the Oblivion-era layouts not measured yet).
    /// </summary>
    public const string LaterCutTwoCategory = "later-cut(2)";

    private const uint FirstVersionWithEndianByte = 0x14000003;

    /// <summary>NIF 10.1.0.106, the version of 83 Oblivion meshes (cut-2 package K9).</summary>
    private const uint Gamebryo101106 = 0x0A01006A;
    private const uint FirstVersionWithBlockSizes = 0x14020005;
    private const uint FirstVersionWithStringTable = 0x14010001;
    private const int MaximumHeaderLine = 60;
    private const string SequenceType = "NiSequence";
    private const string ControllerSequenceType = "NiControllerSequence";

    private static readonly byte[] GamebryoSignature = "Gamebryo File Format, Version "u8.ToArray();
    private static readonly byte[] NetImmerseSignature = "NetImmerse File Format, Version "u8.ToArray();

    /// <summary>The BS versions a scene graph (<c>.nif</c>) is read at.</summary>
    public static IReadOnlyList<uint> SupportedBsVersions { get; } = [14, 21, 26, 32, 34];

    /// <summary>
    ///     The BS stream versions of the three Starfield keys (cut-2 package K10; user version 12, little-endian),
    ///     ascending. Measured 2026-10-13
    ///     (<c>TestOutput/cut2-k10-starfield-nif-reader-20261013/receipts/k10-keys.json</c> and
    ///     <c>k10-census.json</c>): the 120,543 NIF-family entries of the Starfield archives are 20.2.0.7, user 12,
    ///     little-endian at BS 172 (683, every one a BSWeakReferenceNode file), BS 173 (58,137) and BS 175 (61,276),
    ///     all of which tile exactly under nif.xml, and at BS 174 (447, every one a BSWeakReferenceNode file whose node
    ///     holds 8 bytes nif.xml does not describe; nif.xml lists no BS 174), which stays outside. The four loose BS
    ///     170 editor primitives under Data\EditorFiles store their geometry inline and stay outside too.
    /// </summary>
    public static IReadOnlyList<uint> StarfieldBsVersions { get; } = [172, 173, 175];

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
    ///     The historical 69-type K1 skeleton subset, retained for regression controls, in ordinal order: the types the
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

    /// <summary>
    ///     The 50 block types the Morrowind scene graphs use (cut-2 package K8), in ordinal order: every type of the 7,320
    ///     <c>.nif</c> entries of Morrowind.bsa, Tribunal.bsa and Bloodmoon.bsa (Steam, the archives the 2002 to 2003 disc
    ///     trees duplicate byte for byte), all of which tile exactly under nif.xml's 4.0.0.2 fields by an independent walk
    ///     (measured 2026-10-13, <c>TestOutput/cut2-k8-morrowind-reader-20261013/receipts/k8-census.json</c>). The two other
    ///     types the key's files use are <see cref="SequenceStreamHelperType" /> (the 162 <c>.kf</c> streams' root) and
    ///     <see cref="PixelDataType" /> (two textures stored as NIFs); <see cref="MorrowindBlockTypeRejection" /> declines
    ///     both with their own reasons, and any other type as outside this bound.
    /// </summary>
    public static IReadOnlyList<string> MorrowindBlockTypes { get; } =
    [
        "AvoidNode", "NiAlphaController", "NiAlphaProperty", "NiAutoNormalParticles", "NiAutoNormalParticlesData",
        "NiBSAnimationNode", "NiBSPArrayController", "NiBSParticleNode", "NiBillboardNode", "NiCamera", "NiColorData",
        "NiDitherProperty", "NiFloatData", "NiGeomMorpherController", "NiGravity", "NiKeyframeController",
        "NiKeyframeData", "NiMaterialColorController", "NiMaterialProperty", "NiMorphData", "NiNode",
        "NiParticleColorModifier", "NiParticleGrowFade", "NiParticleRotation", "NiParticleSystemController",
        "NiPathController", "NiPlanarCollider", "NiPosData", "NiRotatingParticles", "NiRotatingParticlesData",
        "NiShadeProperty", "NiSkinData", "NiSkinInstance", "NiSourceTexture", "NiSpecularProperty", "NiStringExtraData",
        "NiTextKeyExtraData", "NiTextureEffect", "NiTexturingProperty", "NiTriShape", "NiTriShapeData",
        "NiUVController", "NiUVData", "NiVertWeightsExtraData", "NiVertexColorProperty", "NiVisController", "NiVisData",
        "NiWireframeProperty", "NiZBufferProperty", "RootCollisionNode"
    ];

    /// <summary>
    ///     The ten Gamebryo 10.x keys (cut-2 package K9) as (version, user version, BS version), each little-endian: every
    ///     key Oblivion's 10.x meshes use, all in Oblivion - Meshes.bsa (653 NIF-family entries: 10.0.1.0 41; 10.0.1.2 at
    ///     BS 1 14 and BS 3 9; 10.1.0.101, user 10, BS 4 8; 10.1.0.106, user 10, BS 5 83; 10.2.0.0, user 10, at BS 6 173,
    ///     BS 7 16, BS 8 45, BS 9 233 and BS 11 31), measured 2026-10-13 by
    ///     <c>TestOutput/cut2-k9-oblivion-10x-reader-20261013/scratch/k9_census.py</c> (<c>receipts/k9-census.json</c>; the
    ///     2006 retail disc, the Game of the Year discs, the Shivering Isles disc and the Knights of the Nine installers
    ///     under Sample/Builds hold byte-identical archives, <c>receipts/k9-disc-compare.json</c>). 10.0.1.0 and 10.0.1.2
    ///     store no User Version (nif.xml: since 10.0.1.8), and 10.0.1.0 no BSStreamHeader.
    /// </summary>
    public static IReadOnlyList<(uint Version, uint UserVersion, uint BsVersion)> OblivionTenKeys { get; } =
    [
        (NifVersions.Gamebryo10010, 0, 0), (NifVersions.Gamebryo10012, 0, 1), (NifVersions.Gamebryo10012, 0, 3),
        (NifVersions.Gamebryo101101, 10, 4), (Gamebryo101106, 10, 5), (NifVersions.Gamebryo10200, 10, 6),
        (NifVersions.Gamebryo10200, 10, 7), (NifVersions.Gamebryo10200, 10, 8), (NifVersions.Gamebryo10200, 10, 9),
        (NifVersions.Gamebryo10200, 10, 11)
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

        if (IsMorrowindKey(id.BinaryVersion, id.UserVersion, id.BsVersion, id.IsBigEndian))
        {
            return MorrowindProbe(content, candidate.IsComplete, identityEnd, description);
        }

        // Num Blocks is the last identity field before the BS version, which every key but 10.0.1.0 stores (cut-2 package
        // K9: 10.0.1.0 has no BSStreamHeader, so its Num Blocks ends the identity).
        var hasStreamHeader = NifVersions.HasBsStreamHeader(id.BinaryVersion, id.UserVersion);
        var blockCount = BinaryPrimitives.ReadUInt32LittleEndian(content[(identityEnd - (hasStreamHeader ? 8 : 4))..]);
        var header = NifModelProbeHeader.Read(content, identityEnd, blockCount, id.IsBigEndian,
            id.BinaryVersion >= FirstVersionWithBlockSizes, id.BinaryVersion >= FirstVersionWithStringTable, id.BsVersion,
            hasStreamHeader);
        var complete = header.Status == NifModelProbeHeaderStatus.Complete;
        var examined = header.ExaminedBytes;
        var rootTypes = RootTypes(content, candidate.IsComplete, header, blockCount, id.IsBigEndian, ref examined,
            out var fromFooter);
        var isAnimationStream = rootTypes.Any(IsAnimationRoot);
        var confidence = complete ? ModelProbeConfidence.Confirmed : ModelProbeConfidence.Tentative;
        var length = Math.Clamp(examined, 1, content.Length);
        if (isAnimationStream)
        {
            if (AnimationStreamRejection(id.BinaryVersion, id.UserVersion, id.BsVersion, id.IsBigEndian,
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
        if (IsLegacySceneGraphKey(id.BinaryVersion, id.UserVersion, id.BsVersion, id.IsBigEndian))
        {
            return LegacySceneGraph(id, header, candidate.IsComplete, content.Length, confidence, length, evidence,
                rootTypes.Count > 0);
        }

        if (!IsUserTwelveKey(id.BinaryVersion, id.UserVersion, id.BsVersion, id.IsBigEndian) &&
            !SupportedBsVersions.Contains(id.BsVersion))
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
    ///     The measured Oblivion-era scene-graph identities: the three 20.0.0.x keys and, since cut-2 package K9, the ten
    ///     Gamebryo 10.x keys (<see cref="IsOblivionTenKey" />). Extension does not affect admission.
    /// </summary>
    public static bool IsLegacySceneGraphKey(uint version, uint userVersion, uint bsVersion, bool bigEndian)
    {
        return IsLegacyKfKey(version, userVersion, bsVersion, bigEndian) ||
               (version == NifVersions.Gamebryo20005 && userVersion == 11 && bsVersion == 11 && !bigEndian) ||
               IsOblivionTenKey(version, userVersion, bsVersion, bigEndian);
    }

    /// <summary>
    ///     True for one of the ten Gamebryo 10.x keys (cut-2 package K9, <see cref="OblivionTenKeys" />): exactly its
    ///     version, user version and BS version, little-endian (the versions store no endian byte; a 10.x file is
    ///     little-endian). Their neighbors (another BS or user version, 10.1.0.0, 10.1.0.105, 20.0.0.3) stay outside.
    /// </summary>
    /// <param name="version">The binary version.</param>
    /// <param name="userVersion">The user version.</param>
    /// <param name="bsVersion">The BS stream version.</param>
    /// <param name="bigEndian">Whether the body byte order is big-endian.</param>
    /// <returns>True for a Gamebryo 10.x key.</returns>
    public static bool IsOblivionTenKey(uint version, uint userVersion, uint bsVersion, bool bigEndian)
    {
        return !bigEndian && OblivionTenKeys.Contains((version, userVersion, bsVersion));
    }

    /// <summary>
    ///     True for the exact Skyrim LE key (cut-2 package K4): 20.2.0.7, user 12, BS 83, little-endian. It is the key of
    ///     32,286 of the 32,292 NIF-family entries of the five Skyrim LE mesh archives (the other six are 20.2.0.7 user-11
    ///     leftovers at BS 32 and 34), all scene graphs (none has an animation-sequence root), measured 2026-10-12 by
    ///     <c>TestOutput/cut2-k4-skyrim-le-reader-20261012/scripts/k4_census.py</c>. Neither Skyrim SE (BS 100) nor a
    ///     big-endian file of the key is admitted by it.
    /// </summary>
    /// <param name="version">The binary version.</param>
    /// <param name="userVersion">The user version.</param>
    /// <param name="bsVersion">The BS stream version.</param>
    /// <param name="bigEndian">Whether the body byte order is big-endian.</param>
    /// <returns>True for the Skyrim LE key.</returns>
    public static bool IsSkyrimLeKey(uint version, uint userVersion, uint bsVersion, bool bigEndian)
    {
        return version == SupportedVersion && userVersion == SkyrimLeUserVersion && bsVersion == SkyrimLeBsVersion &&
               !bigEndian;
    }

    /// <summary>
    ///     True for the exact Skyrim SE key (cut-2 package K5): 20.2.0.7, user 12, BS 100, little-endian. It is the key of
    ///     33,467 of the 33,468 NIF-family entries in the eight Skyrim SE archives that hold them (the other is one BS 83
    ///     file in Skyrim - Meshes0.bsa), all scene graphs (none has an animation-sequence root), measured 2026-10-12 by
    ///     <c>TestOutput/cut2-k5-skyrim-se-reader-20261012/scratch/k5_census.py</c> (<c>receipts/k5-census.json</c>).
    ///     Neither Skyrim LE (BS 83), Fallout 4 (BS 130) nor a big-endian file of the key is admitted by it.
    /// </summary>
    /// <param name="version">The binary version.</param>
    /// <param name="userVersion">The user version.</param>
    /// <param name="bsVersion">The BS stream version.</param>
    /// <param name="bigEndian">Whether the body byte order is big-endian.</param>
    /// <returns>True for the Skyrim SE key.</returns>
    public static bool IsSkyrimSeKey(uint version, uint userVersion, uint bsVersion, bool bigEndian)
    {
        return version == SupportedVersion && userVersion == SkyrimLeUserVersion && bsVersion == SkyrimSeBsVersion &&
               !bigEndian;
    }

    /// <summary>
    ///     True for the exact Fallout 4 key (cut-2 package K6): 20.2.0.7, user 12, BS 130, little-endian. It is the key of
    ///     every one of the 235,659 NIF-family entries in the Fallout 4 archives that hold them (Meshes,
    ///     MeshesExtra, Startup, Nvflex, the six DLC Main archives and the Creation Club Main archives), all scene graphs
    ///     (none has an animation-sequence root), measured 2026-10-12 by
    ///     <c>TestOutput/cut2-k6-fallout4-reader-20261012/scratch/k6_census.py</c> (<c>receipts/k6-census.json</c>).
    ///     Neither Skyrim (BS 83, BS 100), Fallout 76 (BS 155), the BS 132 and 139 development streams nor a big-endian
    ///     file of the key is admitted by it.
    /// </summary>
    /// <param name="version">The binary version.</param>
    /// <param name="userVersion">The user version.</param>
    /// <param name="bsVersion">The BS stream version.</param>
    /// <param name="bigEndian">Whether the body byte order is big-endian.</param>
    /// <returns>True for the Fallout 4 key.</returns>
    public static bool IsFallout4Key(uint version, uint userVersion, uint bsVersion, bool bigEndian)
    {
        return version == SupportedVersion && userVersion == SkyrimLeUserVersion && bsVersion == Fallout4BsVersion &&
               !bigEndian;
    }

    /// <summary>
    ///     True for the exact Fallout 76 key (cut-2 package K7): 20.2.0.7, user 12, BS 155, little-endian. It is the key
    ///     of every one of the 102,980 NIF-family entries in the Fallout 76 archives that hold them (99,924 .nif in
    ///     Meshes, StaticMeshes, GeneratedMeshes01 and Startup, and 3,056 .bto in GeneratedMeshes01 and 02; no .btr and
    ///     no .kf), all scene graphs, measured 2026-10-12 by
    ///     <c>TestOutput/cut2-k7-fallout76-reader-20261012/scratch/k7_keys.py</c> (<c>receipts/k7-keys.json</c>). Neither
    ///     Fallout 4 (BS 130), Starfield (BS 170 to 175), the BS 132 and 139 development streams nor a big-endian file of
    ///     the key is admitted by it.
    /// </summary>
    /// <param name="version">The binary version.</param>
    /// <param name="userVersion">The user version.</param>
    /// <param name="bsVersion">The BS stream version.</param>
    /// <param name="bigEndian">Whether the body byte order is big-endian.</param>
    /// <returns>True for the Fallout 76 key.</returns>
    public static bool IsFallout76Key(uint version, uint userVersion, uint bsVersion, bool bigEndian)
    {
        return version == SupportedVersion && userVersion == SkyrimLeUserVersion && bsVersion == Fallout76BsVersion &&
               !bigEndian;
    }

    /// <summary>
    ///     True for one of the three Starfield keys (cut-2 package K10): 20.2.0.7, user 12, BS 172, 173 or 175
    ///     (<see cref="StarfieldBsVersions" />), little-endian. Every NIF-family entry of the Starfield archives at
    ///     those keys is a scene graph (no .kf ships). Neither Fallout 76 (BS 155), the BS 174 BSWeakReferenceNode
    ///     files, the BS 170 editor primitives nor a big-endian file of the keys is admitted by it.
    /// </summary>
    /// <param name="version">The binary version.</param>
    /// <param name="userVersion">The user version.</param>
    /// <param name="bsVersion">The BS stream version.</param>
    /// <param name="bigEndian">Whether the body byte order is big-endian.</param>
    /// <returns>True for a Starfield key.</returns>
    public static bool IsStarfieldKey(uint version, uint userVersion, uint bsVersion, bool bigEndian)
    {
        return version == SupportedVersion && userVersion == SkyrimLeUserVersion &&
               StarfieldBsVersions.Contains(bsVersion) && !bigEndian;
    }

    /// <summary>
    ///     True for the Morrowind key (cut-2 package K8): NetImmerse 4.0.0.2, little-endian (the version has no endian
    ///     byte, user version or BSStreamHeader, so NifParser reports user 0 and BS 0). It is the key of every one of the
    ///     7,482 NIF-family entries of the three Morrowind archives (Steam Morrowind.bsa 5,895, Tribunal.bsa 652,
    ///     Bloodmoon.bsa 935; the Construction Set, Tribunal and Bloodmoon disc trees under Sample/Builds hold the same
    ///     files byte for byte, but for three Construction Set 2002-4-18 leftovers) and of four Oblivion editor markers
    ///     (<c>meshes/marker_arrow.nif</c>, <c>marker_divine.nif</c>, <c>marker_temple.nif</c> and
    ///     <c>marker_travel.nif</c> in Oblivion - Meshes.bsa, names Morrowind ships too), measured 2026-10-13
    ///     (<c>TestOutput/cut2-k8-morrowind-reader-20261013/receipts/k8-census.json</c>, <c>k8-oblivion-4002.json</c>).
    ///     Its neighbors 3.3.0.13 and 4.2.1.0 stay outside.
    /// </summary>
    /// <param name="version">The binary version.</param>
    /// <param name="userVersion">The user version.</param>
    /// <param name="bsVersion">The BS stream version.</param>
    /// <param name="bigEndian">Whether the body byte order is big-endian.</param>
    /// <returns>True for the Morrowind key.</returns>
    public static bool IsMorrowindKey(uint version, uint userVersion, uint bsVersion, bool bigEndian)
    {
        return version == MorrowindVersion && userVersion == 0 && bsVersion == 0 && !bigEndian;
    }

    /// <summary>
    ///     The reason a block type of the Morrowind key is not read (cut-2 package K8), or null when it is one of the 50
    ///     <see cref="MorrowindBlockTypes" />: <see cref="MorrowindKfReason" /> for <see cref="SequenceStreamHelperType" />,
    ///     <see cref="MorrowindPixelDataReason" /> for <see cref="PixelDataType" />, else the <c>later-cut(2)</c> bound
    ///     reason naming the type. The probe applies it to block 0's type, the read to each type as the decoder's measure
    ///     reaches it (before the block is walked), so the two decline the same files.
    /// </summary>
    /// <param name="type">The inline block type name.</param>
    /// <returns>The reason, or null.</returns>
    public static string? MorrowindBlockTypeRejection(string type)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (string.Equals(type, SequenceStreamHelperType, StringComparison.Ordinal))
        {
            return MorrowindKfReason;
        }

        if (string.Equals(type, PixelDataType, StringComparison.Ordinal))
        {
            return MorrowindPixelDataReason;
        }

        return MorrowindBlockTypes.Contains(type, StringComparer.Ordinal)
            ? null
            : string.Create(CultureInfo.InvariantCulture,
                $"{LaterCutTwoCategory}: NIF 4.0.0.2 (user 0, BS 0) is read as a scene graph only over the " +
                $"{MorrowindBlockTypes.Count} block types the Morrowind archives' scene graphs use; {type} is not among " +
                $"them. Admission still requires exact strict decoding of every block.");
    }

    /// <summary>
    ///     True for the Fallout 4 and Fallout 76 keys (cut-2 packages K6 and K7), whose shapes store nif.xml's BSVertexData
    ///     (half-float positions unless the descriptor's Full_Precision bit is set) and keep their vertices themselves,
    ///     whose skins are BSSkin::Instance and BSSkin::BoneData, and whose shaders may name a .bgsm or .bgem material
    ///     file.
    /// </summary>
    /// <param name="version">The binary version.</param>
    /// <param name="userVersion">The user version.</param>
    /// <param name="bsVersion">The BS stream version.</param>
    /// <param name="bigEndian">Whether the body byte order is big-endian.</param>
    /// <returns>True for the Fallout 4 or Fallout 76 key.</returns>
    public static bool IsFalloutVertexDataKey(uint version, uint userVersion, uint bsVersion, bool bigEndian)
    {
        return IsFallout4Key(version, userVersion, bsVersion, bigEndian) ||
               IsFallout76Key(version, userVersion, bsVersion, bigEndian);
    }

    /// <summary>
    ///     True for the user-12 scene keys (<see cref="IsSkyrimLeKey" />, <see cref="IsSkyrimSeKey" />, since cut-2
    ///     package K6 <see cref="IsFallout4Key" />, since cut-2 package K7 <see cref="IsFallout76Key" /> and since
    ///     cut-2 package K10 the three <see cref="IsStarfieldKey" /> keys), whose geometry links its shader and alpha
    ///     properties directly (a Starfield BSGeometry stores the same two links).
    /// </summary>
    /// <param name="version">The binary version.</param>
    /// <param name="userVersion">The user version.</param>
    /// <param name="bsVersion">The BS stream version.</param>
    /// <param name="bigEndian">Whether the body byte order is big-endian.</param>
    /// <returns>True for the Skyrim LE, Skyrim SE, Fallout 4, Fallout 76 or a Starfield key.</returns>
    public static bool IsUserTwelveKey(uint version, uint userVersion, uint bsVersion, bool bigEndian)
    {
        return IsSkyrimKey(version, userVersion, bsVersion, bigEndian) ||
               IsFalloutVertexDataKey(version, userVersion, bsVersion, bigEndian) ||
               IsStarfieldKey(version, userVersion, bsVersion, bigEndian);
    }

    /// <summary>
    ///     True for the three keys whose geometry is a BSTriShape with a BSVertexDesc and per-vertex records: Skyrim SE
    ///     (BSVertexDataSSE, cut-2 package K5), Fallout 4 (BSVertexData, cut-2 package K6) and Fallout 76 (BSVertexData,
    ///     cut-2 package K7).
    /// </summary>
    /// <param name="version">The binary version.</param>
    /// <param name="userVersion">The user version.</param>
    /// <param name="bsVersion">The BS stream version.</param>
    /// <param name="bigEndian">Whether the body byte order is big-endian.</param>
    /// <returns>True for the Skyrim SE, Fallout 4 or Fallout 76 key.</returns>
    public static bool IsVertexDataKey(uint version, uint userVersion, uint bsVersion, bool bigEndian)
    {
        return IsSkyrimSeKey(version, userVersion, bsVersion, bigEndian) ||
               IsFalloutVertexDataKey(version, userVersion, bsVersion, bigEndian);
    }

    /// <summary>True for either Skyrim key: <see cref="IsSkyrimLeKey" /> or <see cref="IsSkyrimSeKey" />.</summary>
    /// <param name="version">The binary version.</param>
    /// <param name="userVersion">The user version.</param>
    /// <param name="bsVersion">The BS stream version.</param>
    /// <param name="bigEndian">Whether the body byte order is big-endian.</param>
    /// <returns>True for the Skyrim LE or SE key.</returns>
    public static bool IsSkyrimKey(uint version, uint userVersion, uint bsVersion, bool bigEndian)
    {
        return IsSkyrimLeKey(version, userVersion, bsVersion, bigEndian) ||
               IsSkyrimSeKey(version, userVersion, bsVersion, bigEndian);
    }

    /// <summary>
    ///     The reason a file whose roots are animation sequences is not read as a <c>.kf</c> stream: at either Skyrim key,
    ///     (cut-2 package K6) the Fallout 4 key, (cut-2 package K7) the Fallout 76 key and (cut-2 package K10) the
    ///     Starfield keys the scene-graph-only decline (no <c>.kf</c> of those keys has been measured: none of the five
    ///     games' archives ships one), otherwise <see cref="LegacyKfBlockTypeRejection" />. Null when the stream is
    ///     read. The probe applies it to the types its header walk read and the read to the whole block table.
    /// </summary>
    /// <param name="version">The binary version.</param>
    /// <param name="userVersion">The user version.</param>
    /// <param name="bsVersion">The BS stream version.</param>
    /// <param name="bigEndian">Whether the body byte order is big-endian.</param>
    /// <param name="blockTypes">The type of every block, in block order (repeats allowed).</param>
    /// <returns>The reason, or null.</returns>
    public static string? AnimationStreamRejection(uint version, uint userVersion, uint bsVersion, bool bigEndian,
        IEnumerable<string> blockTypes)
    {
        ArgumentNullException.ThrowIfNull(blockTypes);
        if (IsSkyrimLeKey(version, userVersion, bsVersion, bigEndian))
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"{LaterCutTwoCategory}: NIF 20.2.0.7, user {SkyrimLeUserVersion}, BS {SkyrimLeBsVersion} is admitted " +
                $"as a scene graph only; no .kf stream of this key has been measured (the Skyrim LE mesh archives " +
                $"ship none).");
        }

        if (IsSkyrimSeKey(version, userVersion, bsVersion, bigEndian))
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"{LaterCutTwoCategory}: NIF 20.2.0.7, user {SkyrimLeUserVersion}, BS {SkyrimSeBsVersion} is admitted " +
                $"as a scene graph only; no .kf stream of this key has been measured (the Skyrim SE archives ship " +
                $"none).");
        }

        if (IsFallout4Key(version, userVersion, bsVersion, bigEndian))
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"{LaterCutTwoCategory}: NIF 20.2.0.7, user {SkyrimLeUserVersion}, BS {Fallout4BsVersion} is admitted " +
                $"as a scene graph only; no .kf stream of this key has been measured (the Fallout 4 archives ship " +
                $"none: its animations are Havok .hkx files).");
        }

        if (IsFallout76Key(version, userVersion, bsVersion, bigEndian))
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"{LaterCutTwoCategory}: NIF 20.2.0.7, user {SkyrimLeUserVersion}, BS {Fallout76BsVersion} is admitted " +
                $"as a scene graph only; no .kf stream of this key has been measured (the Fallout 76 archives ship " +
                $"none: its animations are Havok .hkx files).");
        }

        if (IsStarfieldKey(version, userVersion, bsVersion, bigEndian))
        {
            return StarfieldKfReason;
        }

        return LegacyKfBlockTypeRejection(version, userVersion, bsVersion, bigEndian, blockTypes);
    }

    /// <summary>
    ///     The reason a <c>.kf</c> of the 20.0.0.4 key uses a block type outside <see cref="LegacyKfBlockTypes" />: the
    ///     <c>later-cut(2)</c> decline naming the first such type in ordinal order, as the Python probe's
    ///     <c>legacy_kf_decline</c> names it. Null when the identity is not the key, or every block's type is one of
    ///     the 16. The probe applies it to the types its header walk read, the read to the whole block table, so
    ///     the two gate instruments and the read decline the same files (since cut-2 slice K2 no shipped Oblivion
    ///     <c>.kf</c> of the key: all 2,448 are within the bound). At a Gamebryo 10.x key (cut-2 package K9) every <c>.kf</c>
    ///     is declined with <see cref="OblivionTenKfReason" />, whatever its types, so the probe, the read's block-table check
    ///     and the read after decoding decline the nine retail ones the same way.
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
        if (version == NifVersions.Gamebryo20005)
        {
            return LaterCutTwoCategory + ": NIF 20.0.0.5 is admitted as a scene graph only; no .kf stream " +
                   "of this version has been measured.";
        }

        if (IsOblivionTenKey(version, userVersion, bsVersion, bigEndian))
        {
            return OblivionTenKfReason;
        }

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
    ///     when the identity is not an admitted legacy key, or every block is within its own census bound. Since cut-2
    ///     package K9 the bound of a Gamebryo 10.x key is that key's own (<see cref="NifModelLegacyGraphScope.Types" />).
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
        var allowed = NifModelLegacyGraphScope.Types(version, userVersion, bsVersion);
        if (!IsLegacySceneGraphKey(version, userVersion, bsVersion, bigEndian) ||
            FirstOutside(blockTypes, allowed) is not { } other)
        {
            return null;
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"{LaterCutTwoCategory}: NIF {FormatVersion(version)} (user {userVersion}, BS {bsVersion}) is read as a " +
            $"scene graph only over the {allowed.Count} types in that key's preserved header census; {other} is not " +
            $"among them. Admission still requires exact strict decoding of every block.");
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
    ///     that), or every block is within the bound. Since cut-2 package K9 the Gamebryo 10.x keys take this check too
    ///     (their header has the type table and no block sizes; 10.0.1.0 stores no BSStreamHeader), so a type outside a
    ///     key's bound is declined before the decoder measures any block, and a 10.x <c>.kf</c> is declined
    ///     (<see cref="OblivionTenKfReason" />).
    /// </summary>
    /// <param name="file">The whole file.</param>
    /// <param name="info">NifParser's header.</param>
    /// <returns>The reason, or null.</returns>
    public static string? LegacyBlockTableRejection(ReadOnlySpan<byte> file, NifInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        if (!IsLegacySceneGraphKey(info.BinaryVersion, info.UserVersion, info.BsVersion, info.IsBigEndian) ||
            info.BlockCount <= 0 || !HasHeaderLine(file, out var newline))
        {
            return null;
        }

        var identityEnd = IdentityEnd(newline, info.BinaryVersion, info.UserVersion);
        if (identityEnd > file.Length)
        {
            return null;
        }

        var header = NifModelProbeHeader.Read(file, identityEnd, (uint)info.BlockCount, info.IsBigEndian, false, false,
            info.BsVersion, NifVersions.HasBsStreamHeader(info.BinaryVersion, info.UserVersion));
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
    ///     one of <see cref="AnimationStreamBsVersions" />, a user-12 key (<see cref="IsUserTwelveKey" />), a legacy
    ///     scene-graph key (since cut-2 package K9 the Gamebryo 10.x keys among them), the 4.0.0.2 key, or the
    ///     20.0.0.4 key (whether a file at any of them is read depends on its roots and, at 20.0.0.4, on its block types:
    ///     <see cref="GraphScopeRejection" />,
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

        if (IsLegacySceneGraphKey(version, userVersion, bsVersion, bigEndian) ||
            IsUserTwelveKey(version, userVersion, bsVersion, bigEndian) ||
            IsMorrowindKey(version, userVersion, bsVersion, bigEndian))
        {
            return null;
        }

        if (version is LegacyKfVersion or NifVersions.Gamebryo20005)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"{LaterCutTwoCategory}: NIF {FormatVersion(version)} (user {userVersion}, BS {bsVersion}, " +
                $"{(bigEndian ? "big-endian" : "little-endian")}) is outside the admitted legacy identities: " +
                $"20.0.0.4 at user 10 or 11, and 20.0.0.5 at user 11; all BS 11, little-endian.");
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"other version: NIF {FormatVersion(version)}, user {userVersion}, BS {bsVersion} is outside the reader's " +
            $"keys (20.2.0.7, user 11: a scene graph at BS 14, 21, 26, 32 or 34; a .kf animation stream also at BS 24, " +
            $"25, 27, 28, 30, 31 or 33; and little-endian 20.0.0.4 at user 10 or 11, BS 11: a .kf animation stream or a " +
            $"scene graph, each over its bounded block types; little-endian 20.0.0.5, user 11, BS 11 scene graphs; and " +
            $"little-endian 20.2.0.7, user 12, BS 83 (Skyrim LE), BS 100 (Skyrim SE), BS 130 (Fallout 4), BS 155 " +
            $"(Fallout 76) and BS 172, 173 and 175 (Starfield) scene graphs; and little-endian NetImmerse 4.0.0.2 " +
            $"(Morrowind) scene graphs over their bounded block types; and little-endian Gamebryo 10.0.1.0 (user 0, " +
            $"BS 0), 10.0.1.2 (user 0, BS 1 or 3), 10.1.0.101 (user 10, BS 4), 10.1.0.106 (user 10, BS 5) and " +
            $"10.2.0.0 (user 10, BS 6, 7, 8, 9 or 11) scene graphs over their bounded block types).");
    }

    /// <summary>
    ///     The reason a scene graph (no animation-stream root) is not read: at the 20.0.0.4 key the scene-graph bound
    ///     (<see cref="LegacySceneGraphBlockTypeRejection" />, cut-2 slice K1), null when every block is within it; at
    ///     20.2.0.7 the <c>animation-stream key</c> reason for a BS version only streams use, null when the BS version is
    ///     one a scene graph is read at or the identity is a user-12 key (<see cref="IsUserTwelveKey" />); at the 4.0.0.2
    ///     key (cut-2 package K8) the first block's <see cref="MorrowindBlockTypeRejection" />, null when every block is
    ///     within the bound.
    /// </summary>
    /// <param name="version">The binary version.</param>
    /// <param name="userVersion">The user version.</param>
    /// <param name="bsVersion">The BS stream version.</param>
    /// <param name="bigEndian">Whether the body byte order is big-endian.</param>
    /// <param name="blockTypes">
    ///     The type of every block, in block order (the bounds of the 20.0.0.4 and 4.0.0.2 keys read it).
    /// </param>
    /// <returns>The reason, or null.</returns>
    public static string? GraphScopeRejection(uint version, uint userVersion, uint bsVersion, bool bigEndian,
        IEnumerable<string> blockTypes)
    {
        ArgumentNullException.ThrowIfNull(blockTypes);
        if (IsLegacySceneGraphKey(version, userVersion, bsVersion, bigEndian))
        {
            return LegacySceneGraphBlockTypeRejection(version, userVersion, bsVersion, bigEndian, blockTypes);
        }

        if (IsMorrowindKey(version, userVersion, bsVersion, bigEndian))
        {
            // Cut-2 package K8: the decoder's measure applied the bound type by type already; re-checked here.
            return blockTypes.Select(MorrowindBlockTypeRejection).FirstOrDefault(reason => reason is not null);
        }

        return IsUserTwelveKey(version, userVersion, bsVersion, bigEndian) || SupportedBsVersions.Contains(bsVersion)
            ? null
            : AnimationStreamKeyReason(bsVersion);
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
    ///     <c>NIF 20.0.0.4, user 11, BS 11, little-endian, scene graph</c>.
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

    /// <summary>
    ///     The probe's answer for the 4.0.0.2 key (cut-2 package K8). The stream has no block table: Num Blocks follows the
    ///     version directly and block 0 starts with its own type name, which decides the kind, as block 0 does for the
    ///     legacy keys (the footer's first root is block 0 on all 7,482 retail files). A type
    ///     <see cref="MorrowindBlockTypeRejection" /> declines (the .kf root, a stand-alone texture, a type outside the
    ///     bound) is Unsupported with that reason and the plain identity; any other is Supported with
    ///     <see cref="LegacySceneGraphSuffix" />. A prefix that ends before the name, or a name that cannot be one, stays
    ///     Supported so that the read reports the exact problem.
    /// </summary>
    private static ModelProbeResult MorrowindProbe(ReadOnlySpan<byte> content, bool isComplete, int identityEnd,
        string description)
    {
        var blockCount = BinaryPrimitives.ReadUInt32LittleEndian(content[(identityEnd - 4)..]);
        var identity = new ModelProbeEvidence(0, identityEnd, description);
        if (blockCount == 0)
        {
            return new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Confirmed, identity,
                "malformed header: Num Blocks is 0, so no scene root can exist; reading reports the error.");
        }

        if (content.Length < identityEnd + 4)
        {
            return MorrowindExhausted(isComplete, content.Length, identity, "block 0's type name length");
        }

        var length = BinaryPrimitives.ReadUInt32LittleEndian(content[identityEnd..]);
        if (length is 0 or > NifInlineTypeStream.MaximumTypeNameLength)
        {
            return new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Confirmed, identity,
                string.Create(CultureInfo.InvariantCulture,
                    $"malformed header: block 0's type name declares {length} bytes; reading reports the error."));
        }

        var end = identityEnd + 4 + (int)length;
        if (content.Length < end)
        {
            return MorrowindExhausted(isComplete, content.Length, identity, "block 0's type name");
        }

        var name = content[(identityEnd + 4)..end];
        if (name.IndexOfAnyExceptInRange((byte)0x21, (byte)0x7E) >= 0)
        {
            return new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Confirmed, identity,
                "malformed header: block 0's type name is not printable ASCII; reading reports the error.");
        }

        var type = Encoding.ASCII.GetString(name);
        if (MorrowindBlockTypeRejection(type) is { } rejection)
        {
            return new ModelProbeResult(ModelProbeKind.Unsupported, ModelProbeConfidence.Confirmed,
                new ModelProbeEvidence(0, end, description), rejection);
        }

        return new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Confirmed,
            new ModelProbeEvidence(0, end, DescribeLegacySceneGraph(MorrowindVersion, 0, 0, false)));
    }

    /// <summary>The 4.0.0.2 probe's answer when the content ends inside <paramref name="problem" />.</summary>
    private static ModelProbeResult MorrowindExhausted(bool isComplete, int contentLength,
        ModelProbeEvidence identity, string problem)
    {
        return isComplete
            ? new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Confirmed, identity,
                string.Create(CultureInfo.InvariantCulture,
                    $"truncated: the complete {contentLength}-byte content ends inside {problem}; reading reports the " +
                    $"error."))
            : new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Tentative, identity,
                string.Create(CultureInfo.InvariantCulture,
                    $"The header extends past the {contentLength}-byte probe prefix (the prefix ends inside {problem}); " +
                    $"the block types were not checked."));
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
