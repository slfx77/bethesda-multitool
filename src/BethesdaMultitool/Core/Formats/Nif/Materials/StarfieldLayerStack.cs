using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Materials;

/// <summary>
///     Starfield.exe's <c>BSMaterial::BlendMode</c> ordinals, the value a CE2 blender's
///     <c>BSMaterial::BlendModeComponent</c> names (SF-LAYERS C7; docs/formats/starfield-ce2-layered-shading-20261029.md
///     section 8).
/// </summary>
/// <remarks>
///     Read in Starfield.exe 1.16.244.0 at 0x140225260..0x1402253B7, entries 0x30 bytes apart: Height 0 (name at
///     0x144B5B6E8), Linear 1 (0x144D6CBE0), Additive 2 (0x144D55328), PositionContrast 3 (0x144D79920),
///     CharacterCombine 4 (0x144D79938), Skin 5 (0x144B532A0). The layered shader's mode switch uses the same numbers
///     (3 is the two-window factor, 5 touches only the normal and the +16 channel); that the CPU writes the ordinal
///     unchanged is Inferred. The shader also has cases 6 to 8, which no name reaches (see
///     <see cref="StarfieldMergeOperator" />). ⚠ This is NOT <see cref="StarfieldMaterialAlphaBlenderMode" />, whose
///     AlphaSettings ordinals put Linear at 0: never cast between the two.
/// </remarks>
internal enum StarfieldLayerBlendMode : byte
{
    Height = 0,
    Linear = 1,
    Additive = 2,
    PositionContrast = 3,
    CharacterCombine = 4,
    Skin = 5
}

/// <summary>
///     One CE2 <c>UVStreamID</c> target as authored: its scale, offset, UV channel and texture address mode. A zero
///     stream link is <see cref="Identity" /> (CE2's constructor default).
/// </summary>
internal readonly record struct StarfieldMaterialUvStream(
    Vector2 Scale,
    Vector2 Offset,
    StarfieldMaterialUvChannel Channel,
    StarfieldMaterialTextureAddressMode AddressMode)
{
    /// <summary>The constructor-default stream: scale 1, offset 0, channel One (UV0), Wrap.</summary>
    internal static StarfieldMaterialUvStream Identity { get; } = new(
        Vector2.One,
        Vector2.Zero,
        StarfieldMaterialUvChannel.One,
        StarfieldMaterialTextureAddressMode.Wrap);
}

/// <summary>
///     One layer of a CE2 layer stack, resolved through the same <c>layer → MaterialID → TextureSetID</c> chain the
///     layer-0 resolver uses (SF-LAYERS R2).
/// </summary>
/// <param name="Slot">The root's <c>LayerID</c> slot: 0 is the base surface, layer i is mixed by blender slot i - 1.</param>
/// <param name="LayerObject">The layer object's dbID.</param>
/// <param name="Color">Texture-set slot 0.</param>
/// <param name="Normal">Texture-set slot 1.</param>
/// <param name="Opacity">Texture-set slot 2.</param>
/// <param name="Roughness">Texture-set slot 3. The merge's +12 channel (channel bit 4); the name is Inferred (C5 / K5).</param>
/// <param name="Metalness">Texture-set slot 4. The merge's +8 channel (bit 3); the name is Inferred.</param>
/// <param name="Occlusion">Texture-set slot 5. The merge's +16 channel (bit 5); the name is Inferred.</param>
/// <param name="Tint">The layer material's color policy (Color, MaterialOverrideColorType, ParamBool slot 0).</param>
/// <param name="IsFlipbook">True when the layer material's FlipbookComponent enables animated UVs.</param>
/// <param name="Uv">The layer's UV stream.</param>
internal sealed record StarfieldStackLayer(
    int Slot,
    uint LayerObject,
    StarfieldMaterialSlot Color,
    StarfieldMaterialSlot Normal,
    StarfieldMaterialSlot Opacity,
    StarfieldMaterialSlot Roughness,
    StarfieldMaterialSlot Metalness,
    StarfieldMaterialSlot Occlusion,
    StarfieldMaterialColorPolicy Tint,
    bool IsFlipbook,
    StarfieldMaterialUvStream Uv);

/// <summary>
///     One CE2 blender as AUTHORED: its raw components, each with presence (SF-LAYERS R3).
/// </summary>
/// <remarks>
///     ⚠ UNVERIFIED (C8, the SF-E2 question): which <c>MaterialParamFloat</c> is the PositionContrast position or
///     contrast, which <c>ParamBool</c> is the vertex-color flag, the detail flag or a channel bit, the constructor
///     defaults of an unauthored component and the CPU's packing into the shader's MaterialBlenderEntry. These values
///     are therefore never interpreted here and never the engine's packed entry. The root blender object
///     (<c>materials\layered\root\blenders.mat</c>) owns none of these components (Measured), so a null entry has no
///     file-held default.
/// </remarks>
/// <param name="Slot">The root's <c>BlenderID</c> slot j; the blender mixes layer j + 1 (C3; the slot mapping is Inferred).</param>
/// <param name="BlenderObject">The blender object's dbID.</param>
/// <param name="Mode">The BlendModeComponent mapped by name to the engine ordinal; null when absent or unknown.</param>
/// <param name="Floats">MaterialParamFloat slots 0..4: the nearest authoring object's value; null where no object of the chain authors that slot (a fieldless DIFF authors nothing), and null too where the nearest authoring object's component cannot be read (unresolved: the stack then has a <c>malformed:</c> issue naming the slot and <c>IsResolved</c> false, so a null is "absent" only in a resolved stack).</param>
/// <param name="Bools">ParamBool slots 0..7, as <paramref name="Floats" />: null for absent, and for unresolved only in a stack whose <c>IsResolved</c> is false.</param>
/// <param name="Mask">The blender's texture slot 0 (its mask) or an enabled replacement.</param>
/// <param name="Channel">The ColorChannelTypeComponent, null when absent.</param>
/// <param name="Uv">The blender's UV stream.</param>
internal sealed record StarfieldStackBlender(
    int Slot,
    uint BlenderObject,
    StarfieldLayerBlendMode? Mode,
    IReadOnlyList<float?> Floats,
    IReadOnlyList<bool?> Bools,
    StarfieldMaterialSlot Mask,
    StarfieldMaterialColorChannel? Channel,
    StarfieldMaterialUvStream Uv);

/// <summary>
///     A CE2 material's layer stack as the database holds it (SF-LAYERS R1). Part A stores it; no renderer draws it
///     yet (docs/formats/starfield-ce2-layered-shading-20261029.md).
/// </summary>
/// <param name="IsResolved">The stack's well-formed flag: false when the path is unknown, any graph object of the stack is malformed, or a blender parameter slot is unresolved; the lists then hold what was read.</param>
/// <param name="Layers">The inherited LayerID slots 0..L-1; a gap stops the list there (a <c>layer-gap:</c> issue).</param>
/// <param name="Blenders">Blenders[j] is the blender for layer j + 1, null when that BlenderID slot is absent or zero.</param>
/// <param name="DrawnCount">min(L &amp; 15, 5): the opaque merge's cap (CommonMaterialEntry; C3).</param>
/// <param name="TranslucencyDrawnCount">min(L &amp; 15, 6): the translucency merges' cap; recorded, no BMT route uses it.</param>
/// <param name="Issues">Diagnostics, each starting with a fixed prefix (<c>layer-gap:</c>, <c>blender-missing:</c>, <c>blend-mode-unknown:</c>, <c>over-five-layers:</c>, <c>uv-channel:</c>, <c>malformed:</c>; an unresolved blender parameter slot is a <c>malformed:</c> issue).</param>
internal sealed record StarfieldLayerStack(
    bool IsResolved,
    IReadOnlyList<StarfieldStackLayer> Layers,
    IReadOnlyList<StarfieldStackBlender?> Blenders,
    int DrawnCount,
    int TranslucencyDrawnCount,
    IReadOnlyList<string> Issues)
{
    /// <summary>The opaque route's layer cap (CommonMaterialEntry, retail GBUFFER: n = UMin(count &amp; 15, 5)).</summary>
    internal const int OpaqueLayerCap = 5;

    /// <summary>The translucency merges' layer cap (EyeMouthTranslucencyMaterialEntry).</summary>
    internal const int TranslucencyLayerCap = 6;

    /// <summary>The number of authored MaterialParamFloat slots a blender carries (0..4).</summary>
    internal const int BlenderFloatCount = 5;

    /// <summary>The number of authored ParamBool slots a blender carries (0..7).</summary>
    internal const int BlenderBoolCount = 8;

    /// <summary>An unknown material path: nothing resolved, no issue.</summary>
    internal static StarfieldLayerStack Unresolved { get; } = new(false, [], [], 0, 0, []);
}

/// <summary>
///     Counts over the compiled database for the retail pin (StarfieldLayerStackRetailTests). Rules: a referenced
///     blender is any non-zero BlenderID value; a file-backed root is a distinct value of the resource map whose
///     extension is <c>mat</c> and whose directory is not <c>materials\layered\root</c>; values inherit per (class,
///     slot) down <c>GetEffectiveBaseObject</c>; a mask is present when the texture-path replay of slot 0 yields a path.
/// </summary>
/// <param name="ReferencedBlenders">Distinct non-zero BlenderID targets.</param>
/// <param name="BlendersRootedAtBlendersRoot">Referenced blenders whose base chain ends at <c>materials\layered\root\blenders.mat</c>.</param>
/// <param name="RootBlenderOwnedComponents">Blender components (mode, floats, bools, textures, channel, UV stream) the root blender object owns itself.</param>
/// <param name="EffectiveModes">Per referenced blender, by <see cref="ModeBucket" />: indices 0..5 the modes, 6 unauthored, 7 an unknown name.</param>
/// <param name="FileBackedRoots">File-backed <c>.mat</c> roots.</param>
/// <param name="MultiLayerRoots">Roots with two or more effective layers.</param>
/// <param name="RootsOverFiveLayers">Roots with more than five layers.</param>
/// <param name="RootsWithLayerGaps">Multi-layer roots whose LayerID slots are not 0..L-1.</param>
/// <param name="ReadSlots">Blender slots 0..min(L, 5) - 2 of multi-layer roots that hold a blender.</param>
/// <param name="EmptyReadSlots">Those slots that hold none.</param>
/// <param name="ReadSlotModes">The read slots' blenders by <see cref="ModeBucket" />.</param>
/// <param name="RootsWithUnauthoredReadSlot">Multi-layer roots with an unauthored mode in a read slot.</param>
/// <param name="RootsWithLayerOffUvOne">Multi-layer roots with a layer whose UV stream is not channel One.</param>
/// <param name="RootsWithBlenderOffUvOne">Multi-layer roots with a blender whose UV stream is not channel One.</param>
/// <param name="BlendersOnMultiLayerRoots">Every effective blender slot of the multi-layer roots.</param>
/// <param name="BlendersWithoutMask">Those blenders whose mask texture path is empty.</param>
/// <param name="ReadPositionContrastFloatPresence">Read PositionContrast blenders whose float 2 and float 3 both resolve, by (float 2, float 3) presence: (no, no), (no, yes), (yes, no), (yes, yes).</param>
/// <param name="ReadPositionContrastUnresolvedFloats">Read PositionContrast blenders whose float 2 or float 3 is unresolved (its nearest authored component cannot be read); counted here and in no presence bucket.</param>
/// <param name="BlendParamComponents">BlendParamFloat and BlendParamBool components read (counted, never interpreted).</param>
internal readonly record struct StarfieldLayerStackCensus(
    int ReferencedBlenders,
    int BlendersRootedAtBlendersRoot,
    int RootBlenderOwnedComponents,
    IReadOnlyList<int> EffectiveModes,
    int FileBackedRoots,
    int MultiLayerRoots,
    int RootsOverFiveLayers,
    int RootsWithLayerGaps,
    int ReadSlots,
    int EmptyReadSlots,
    IReadOnlyList<int> ReadSlotModes,
    int RootsWithUnauthoredReadSlot,
    int RootsWithLayerOffUvOne,
    int RootsWithBlenderOffUvOne,
    int BlendersOnMultiLayerRoots,
    int BlendersWithoutMask,
    IReadOnlyList<int> ReadPositionContrastFloatPresence,
    int ReadPositionContrastUnresolvedFloats,
    int BlendParamComponents)
{
    /// <summary>The mode-bucket count: six modes, unauthored, unknown.</summary>
    internal const int ModeBuckets = 8;

    /// <summary>The bucket of a blender with no BlendModeComponent in its chain.</summary>
    internal const int UnauthoredBucket = 6;

    /// <summary>The bucket of a blender whose nearest BlendModeComponent names no BlendMode (or is unreadable).</summary>
    internal const int UnknownBucket = 7;

    /// <summary>The bucket for a resolved mode, or for an unauthored or unknown one.</summary>
    internal static int ModeBucket(StarfieldLayerBlendMode? mode, bool unknown)
    {
        if (unknown)
        {
            return UnknownBucket;
        }

        return mode is { } value ? (int)value : UnauthoredBucket;
    }
}
