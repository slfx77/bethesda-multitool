using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Materials;

/// <summary>
///     What the extraction knows about a submesh that the stack itself does not hold (B1 d, g and u).
/// </summary>
/// <param name="MeshUvTransformed">True when the extractor transformed the mesh UVs before the stack (a static texture transform, a resolved base texture transform or a scroll velocity): the stack needs the raw .mesh UV0 (B1 d, <c>uv-base:</c>).</param>
/// <param name="BaseUvAnimated">True when the material's base layer resolves a UV-offset loop with a nonzero velocity (B1 d).</param>
/// <param name="HasCompleteOrNoVertexColors">True when the .mesh COLOR stream is absent or holds exactly 4 bytes a vertex (B1 g). An absent stream draws white paint (1, 1, 1, 1), as the game's buffer does (8.9, Read: SF-MESH-STREAMS).</param>
/// <param name="HasSecondUvSet">True when the .mesh holds a second UV array (the game's stream type 3, SF-MESH-STREAMS): a layer or mask on channel Two then reads it, which BMT does not carry yet. Without it the game reads its default (0, 1) (B1 u).</param>
internal readonly record struct StarfieldLayerStackBaseFacts(
    bool MeshUvTransformed,
    bool BaseUvAnimated,
    bool HasCompleteOrNoVertexColors,
    bool HasSecondUvSet);

/// <summary>One drawn layer of a stack (B9 to B11, B14 to B16).</summary>
/// <param name="Color">The layer's color slot (texture set slot 0) as the database resolved it.</param>
/// <param name="Normal">The layer's normal slot (texture set slot 1).</param>
/// <param name="TintLerp">True for the Lerp tint mode (MaterialOverrideColorType 1), false for Multiply (B10).</param>
/// <param name="TintFromVertex">True when the layer material's ParamBool 0 takes the tint from the vertex color (C11 decode in the shader).</param>
/// <param name="TintRgba8">The constant tint as the game's CPU stores it (<see cref="StarfieldBlenderParameterMap.EncodeConstantTint" />); 0 for a vertex tint.</param>
/// <param name="NormalIntensity">The layer's normal intensity, clamped to [0, 1] (B11).</param>
/// <param name="UvTransform">(h(scale.x), h(scale.y), h(offset.x), h(offset.y)) of the layer's own UV stream, h the binary16 rounding (B14).</param>
/// <param name="Clamp">True when the layer's stream addresses Clamp (B15); Wrap and Border wrap.</param>
/// <param name="ColorConstant">The RGBA8 texel the shader draws instead of a color sample (stored sRGB bytes): a replacement's packed word, 0xFF000000 for an absent color on a texture set, 0xFFFFFFFF without one; null when the slot has a path (B16).</param>
/// <param name="NormalConstant">The two SNORM bytes (x byte 0, y byte 1) of a normal replacement, 0 for an absent normal; null when the slot has a path (B16).</param>
/// <param name="SamplesSecondUv">True when the layer samples UV channel Two. Today rule u admits that only on a mesh without the second set, so the shader substitutes the game's default (0, 1); once BMT carries the set (S5) the shader reads it instead (Read: SF-MESH-STREAMS).</param>
internal readonly record struct StarfieldDrawLayer(
    StarfieldMaterialSlot Color,
    StarfieldMaterialSlot Normal,
    bool TintLerp,
    bool TintFromVertex,
    uint TintRgba8,
    float NormalIntensity,
    Vector4 UvTransform,
    bool Clamp,
    uint? ColorConstant,
    uint? NormalConstant,
    bool SamplesSecondUv = false);

/// <summary>One drawn descriptor of a stack (B2 to B5, B8, B14, B15).</summary>
/// <param name="Input">The merge input (B3 with B4's root values, or B5's gap descriptor). For a sampled mask its <c>Mask</c> is 1 and the shader multiplies the sample; for a constant it is the constant's red byte / 255.</param>
/// <param name="Mask">The blender's mask slot (texture slot 0); empty for the gap descriptor.</param>
/// <param name="MaskConstant">The RGBA8 texel the shader reads instead of a mask sample (the mask reads byte 0): a replacement's packed word, 0xFFFFFFFF for an absent mask; null when the slot has a path (B8).</param>
/// <param name="UvTransform">The mask's stream (the blender's UV stream) as <see cref="StarfieldDrawLayer.UvTransform" />; the identity for the gap descriptor.</param>
/// <param name="Clamp">True when the blender's stream addresses Clamp.</param>
/// <param name="SamplesSecondUv">True when the mask samples UV channel Two. Today rule u admits that only on a mesh without the second set, so the shader substitutes the game's default (0, 1); once BMT carries the set (S5) the shader reads it instead (Read: SF-MESH-STREAMS). False for the gap descriptor (its stream is the identity, channel One).</param>
internal readonly record struct StarfieldDrawBlender(
    StarfieldMergeBlenderInput Input,
    StarfieldMaterialSlot Mask,
    uint? MaskConstant,
    Vector4 UvTransform,
    bool Clamp,
    bool SamplesSecondUv = false);

/// <summary>A stack <see cref="StarfieldBlenderParameterMap.TryBuild" /> accepted: what the renderer draws.</summary>
/// <param name="DrawnCount">n, the game's drawn count (B6), 2 to 5 (a category-6 model stops at 4; a plant takes 0x807's cap 5, and every retail plant counts 2).</param>
/// <param name="Layers">Layers 0 .. n - 1, layer 0 the base.</param>
/// <param name="Blenders">Descriptors 0 .. n - 2; descriptor i - 1 mixes layer i (B7).</param>
/// <param name="Notes">The stated approximations and facts of this draw, each starting with a fixed prefix (N1).</param>
internal sealed record StarfieldLayerStackDraw(
    int DrawnCount,
    IReadOnlyList<StarfieldDrawLayer> Layers,
    IReadOnlyList<StarfieldDrawBlender> Blenders,
    IReadOnlyList<string> Notes);

/// <summary>
///     Starfield.exe's CPU packing of a CE2 layer stack into what the layered program reads (SF-LAYERS Part B, N1): the
///     one place SF-E2a's parameter table lives, the eligibility rule B1, the drawn count of SF-E4, the constants of
///     SF-E3 and the CPU mirrors of the shader's color-space and tint arithmetic.
/// </summary>
/// <remarks>
///     <para>
///         Read in Starfield.exe 1.16.244.0 (SF-E2a <c>SF-E2A/verify/VERDICT.md</c>, SF-E3, SF-E4; addresses per row):
///         flags bit 0 = ParamBool 5 and bit 1 = ParamBool 7 (rows 1, 2); the operator is the BlendMode ordinal with
///         Height stored as Linear (row 3); intensity = MaterialParamFloat 4, position 2, contrast 3, raw (rows 5, 8 to
///         10; floats 0 and 1 are never uploaded); the channel word takes ParamBool 0, 3, 4, 1, 2, 6 to bits 0..5 (row 7);
///         an unauthored component takes the code root's value, set at 0x142539D00 (mode), 0x14253A050 (floats,
///         0x144F05D00 / 0x144F044E8), 0x14253A130 (bools, 0x01010101 / 0x00010001), 0x142539DD0 (channel) and
///         0x142539F80 (mask); the gap descriptor of an empty BlenderID slot inside the count is the descriptor's
///         initial values (row 18, R-1); an absent mask binds white (row 4).
///     </para>
///     <para>
///         O1: a layer past the count would read GPU entry 0; the game's count never reaches it (SF-E4, Read). O3: that
///         the code root's values reach an unauthored blender through dbID 3 rests on the database loader's id mapping
///         (Inferred, strengthened): every drawn stack, and the black class (0x2AA7, 0x340D), rest on it, so a draw that
///         takes a root value says so in its notes. AC5: CharacterCombine swaps the layer's textures for ones BMT does
///         not have (channel bits 0x1, 0x8, 0x10), so such a descriptor refuses the stack.
///     </para>
///     <para>
///         The gap descriptor and the past-count rule follow the read packer, not Part A's layer-keyed view: descriptor
///         d is BlenderID slot d's values when that slot is set, else the gap descriptor, for d below the number of set
///         slots 0..3; layer i is mixed by descriptor i - 1.
///     </para>
///     <para>
///         The six owner choices (<see cref="OwnerAnswerRevision" />) were read in Starfield.exe November 12
///         (SF-PARTB-SIX, SF-MESH-STREAMS): unset blender fields take the root values (8.1 a); a layer or mask on
///         channel Two of a mesh without the second UV set samples the default (0, 1), a mesh with it is refused until
///         BMT carries the set (8.4); the core list draws, and VegetationStandard2Layer draws standing still: its vertex
///         program adds wind that moves positions only, which BMT does not draw, and the stored mesh is the game's pose
///         for a plant drawn on its own in still air (8.6, owner November 13, SF-PLANTS-STILL); an unset replacement
///         takes the inherit reading (8.8, B1 j retired, its predicate kept as <see cref="HasUnsetReplacement" />); a
///         mesh without vertex colors reads white (8.9); a stack with no color draws (8.10, decided where the submesh is
///         built).
///     </para>
/// </remarks>
internal static class StarfieldBlenderParameterMap
{
    /// <summary>
    ///     The answer in force for each owner call that changes what a stack draws, in the card's order: 8.1 a, 8.4,
    ///     8.6, 8.8, 8.9, 8.10 (8.2 is a stated rule). Each value follows the game as read in Starfield.exe November 12
    ///     (SF-PARTB-SIX, SF-MESH-STREAMS); 8.6 is the core list plus VegetationStandard2Layer drawn standing still
    ///     (owner, November 13; SF-PLANTS-STILL). Changing an answer changes this string and bumps the decoded-mesh
    ///     cache's DecoderVersion in the same commit; the model tile identity of a Starfield scene carries it.
    /// </summary>
    internal const string OwnerAnswerRevision = "8.1a=root;8.4=default01;8.6=core+veg2;8.8=inherit;8.9=white;8.10=draw";

    /// <summary>
    ///     The note every drawn VegetationStandard2Layer stack carries first (SF-PLANTS-STILL): the game moves a plant's
    ///     positions in the wind (Read, SF-PLANTS), and BMT draws the stored mesh, the game's pose for a plant drawn on
    ///     its own in still air (the fade distance's constants and the distant stand-ins are not read).
    ///     <see cref="HasStillPlant" /> reads it.
    /// </summary>
    internal const string WindNote =
        "wind: not drawn, the plant stands still (Read: the game moves its positions in the wind and keeps the stored mesh only with no wind or past its fade distance)";

    /// <summary>B1 d's flag bit 0 of a descriptor: the mask is weighted by the vertex color.</summary>
    private const uint VertexColorFlag = 1;

    /// <summary>B1 f: the CharacterCombine channel bits whose textures the game swaps (AC5).</summary>
    private const uint CharacterCombineSwapChannels = 0x19;

    /// <summary>B5's channel word.</summary>
    private const uint GapChannels = 0x3B;

    private const uint AbsentColorOnTextureSet = 0xFF000000u;
    private const uint AbsentColorWithoutTextureSet = 0xFFFFFFFFu;
    private const uint AbsentMask = 0xFFFFFFFFu;

    /// <summary>The code root's MaterialParamFloat 0..4 (0x14253A050).</summary>
    private static readonly float[] RootFloats = [0f, 0.05f, 0.5f, 1f, 1f];

    /// <summary>The code root's ParamBool 0..7 (0x14253A130): channels 63, flags 0.</summary>
    private static readonly bool[] RootBools = [true, true, true, true, true, false, true, false];

    /// <summary>
    ///     The six ShaderModel names of the game's category 6 (SF-E4). Read November 12 (SF-PARTB-SIX, verified):
    ///     the game draws them with its StandardMaterial program (0x806; 0x04000806 for a count of 1), not with
    ///     LayeredMaterial 0x807 as SF-E4 said; its merge code equals 0x807's apart from a layer cap of 4. Ordinal.
    /// </summary>
    internal static IReadOnlySet<string> CategorySixShaderModels { get; } = new[]
    {
        "1LayerStandard", "2LayerStandard", "3LayerStandard", "4LayerStandard", "BaseMaterial", "Terrain1Layer"
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    ///     The models whose stacks draw (8.6): the category-6 models whose count can exceed 1 on retail. Ordinal.
    /// </summary>
    internal static IReadOnlySet<string> CoreShaderModels { get; } = new[]
    {
        "2LayerStandard", "3LayerStandard", "4LayerStandard"
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    ///     Category 8 (Vegetation technique): its multi-layer pixel program 0x20000808 is LayeredMaterial's 0x807
    ///     program (8903b289) and 0x30000808 its 0x20000807 (9972bf33), Read; its vertex program 50bce251 passes the
    ///     merge's inputs (UV0, UV2, color) as LayeredMaterial's 06abca93 does and adds wind that moves the position only
    ///     (Read, SF-PLANTS), which BMT does not draw. Admitted at B1 c on the Deferred route, standing still (owner,
    ///     November 13; SF-PLANTS-STILL); its draws carry <see cref="WindNote" />. Ordinal.
    /// </summary>
    internal static IReadOnlySet<string> VegetationLayeredShaderModels { get; } = new[]
    {
        "VegetationStandard2Layer"
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    ///     B5: the descriptor an empty BlenderID slot inside the count packs (its initial values): Additive, flags 1,
    ///     intensity 1, channels 0x3B, position 0, contrast 0, channel Red, white mask.
    /// </summary>
    internal static StarfieldMergeBlenderInput GapDescriptor { get; } = new(
        StarfieldMergeOperator.Additive,
        VertexColorFlag,
        1f,
        1f,
        GapChannels,
        0f,
        0f,
        (int)StarfieldMaterialColorChannel.Red);

    /// <summary>
    ///     B4: a blender with no authored component (Linear, flags 0, intensity 1, channels 63, position 0.5, contrast
    ///     1, channel Red, white mask); <see cref="MapBlender" /> of such a blender equals it.
    /// </summary>
    internal static StarfieldMergeBlenderInput RootDescriptor { get; } = new(
        StarfieldMergeOperator.Linear,
        0u,
        1f,
        RootFloats[4],
        63u,
        RootFloats[2],
        RootFloats[3],
        (int)StarfieldMaterialColorChannel.Red);

    /// <summary>
    ///     B1 d, g and u: the base facts of one extracted submesh, the COLOR and second-set facts read from the submesh
    ///     itself (its own .mesh). g passes when the COLOR stream is absent (white paint, 8.9) or holds exactly 4 bytes a
    ///     vertex, and only on a BSGeometry (any other shape has no .mesh stream to judge); the second-set fact is
    ///     <see cref="Rendering.RenderableSubmesh.StarfieldMeshHasSecondUvSet" /> (8.4).
    /// </summary>
    /// <param name="submesh">The extracted submesh, after the extractor's UV bakes.</param>
    /// <param name="isBsGeometry">True when the source block is a BSGeometry.</param>
    /// <param name="meshUvTransformed">The extractor transformed the mesh UVs (B1 d).</param>
    /// <param name="baseUvAnimated">The base layer resolves a moving UV-offset loop (B1 d).</param>
    /// <returns>The facts TryBuild reads.</returns>
    internal static StarfieldLayerStackBaseFacts BaseFactsFor(
        Rendering.RenderableSubmesh submesh,
        bool isBsGeometry,
        bool meshUvTransformed,
        bool baseUvAnimated)
    {
        ArgumentNullException.ThrowIfNull(submesh);
        var colors = submesh.StarfieldMeshVertexColors;
        var completeOrNone = colors is null || colors.LongLength == (long)submesh.VertexCount * 4;
        return new StarfieldLayerStackBaseFacts(
            MeshUvTransformed: meshUvTransformed,
            BaseUvAnimated: baseUvAnimated,
            HasCompleteOrNoVertexColors: isBsGeometry && completeOrNone,
            HasSecondUvSet: submesh.StarfieldMeshHasSecondUvSet);
    }

    /// <summary>
    ///     True when any of <paramref name="submeshes" /> draws a Starfield plant stack (its draw carries
    ///     <see cref="WindNote" />): the Assets preview line and Model Tools then say that no wind is drawn
    ///     (SF-PLANTS-STILL). A refused stack, a submesh without one and any other model give false.
    /// </summary>
    /// <param name="submeshes">The scene's submeshes, as extracted.</param>
    /// <returns>True when a plant stack is drawn.</returns>
    internal static bool HasStillPlant(IEnumerable<Rendering.RenderableSubmesh> submeshes)
    {
        ArgumentNullException.ThrowIfNull(submeshes);
        foreach (var submesh in submeshes)
        {
            if (submesh.StarfieldLayers?.Draw is { } draw && draw.Notes.Contains(WindNote, StringComparer.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     B1: decides once, at extraction, whether <paramref name="stack" /> draws, and builds the draw. Checks run in
    ///     the order a, b, c, d, u, e, f, g; the first failure is <paramref name="refusal" /> and the submesh keeps the
    ///     base layer. Every text starts with its fixed prefix.
    /// </summary>
    /// <param name="stack">Part A's stack, with the Part B members.</param>
    /// <param name="baseFacts">What the extraction knows about the submesh (B1 d, g and u).</param>
    /// <param name="draw">The draw when accepted, else null.</param>
    /// <param name="refusal">The first failed check's text when refused, else empty.</param>
    /// <returns>True when the stack draws.</returns>
    internal static bool TryBuild(
        StarfieldLayerStack stack,
        in StarfieldLayerStackBaseFacts baseFacts,
        [MaybeNullWhen(false)] out StarfieldLayerStackDraw draw,
        out string refusal)
    {
        ArgumentNullException.ThrowIfNull(stack);
        draw = null;
        refusal = Refuse(stack, baseFacts, out var n);
        if (refusal.Length != 0)
        {
            return false;
        }

        // B1 u has refused channel Two on a mesh with the second set, so a drawn element on Two samples the game's
        // default (0, 1) (part-b2, 8.4). The gap descriptor keeps false: its stream is the identity, channel One.
        var layers = new StarfieldDrawLayer[n];
        for (var i = 0; i < n; i++)
        {
            layers[i] = MapLayer(stack.Layers[i]) with
            {
                SamplesSecondUv = stack.Layers[i].Uv.Channel == StarfieldMaterialUvChannel.Two
            };
        }

        var blenders = new StarfieldDrawBlender[n - 1];
        for (var d = 0; d < n - 1; d++)
        {
            blenders[d] = MapDescriptor(stack, d);
            if (IsSlotSet(stack, d) && BlenderAt(stack, d) is { } blender)
            {
                blenders[d] = blenders[d] with
                {
                    SamplesSecondUv = blender.Uv.Channel == StarfieldMaterialUvChannel.Two
                };
            }
        }

        draw = new StarfieldLayerStackDraw(n, layers, blenders, CollectNotes(stack, n, layers, blenders));
        return true;
    }

    /// <summary>
    ///     B6: the game's drawn count. For a category-6 model: min(L_m, c + 1, 4), L_m the LayerID slots 0..4 whose layer
    ///     has a material (<c>MaterialLayerSlotMask</c>) and c the set BlenderID slots 0..3 (<c>BlenderSlotMask</c>).
    ///     A stack built without a model reads as BaseMaterial, as Part A's reader does for an unauthored one.
    /// </summary>
    internal static int ReadLayerCount(StarfieldLayerStack stack)
    {
        ArgumentNullException.ThrowIfNull(stack);
        var materialLayers = BitOperations.PopCount((uint)(stack.MaterialLayerSlotMask & 0x1F));
        var descriptors = DescriptorCount(stack);
        if (CategorySixShaderModels.Contains(ModelOf(stack)))
        {
            return Math.Min(Math.Min(materialLayers, descriptors + 1), 4);
        }

        // Another category: its cut is not read. BMT keeps min(L_m & 15, 5, c + 1). VegetationStandard2Layer (category
        // 8) draws at this count; its program 0x807 caps at 5, equal to this formula's cap (Measured), and all 98 retail
        // roots count 2 under both formulas (Measured); the game's CPU cut for category 8 is not read.
        return Math.Min(Math.Min(materialLayers & 15, StarfieldLayerStack.OpaqueLayerCap), descriptors + 1);
    }

    /// <summary>
    ///     B3 with B4: one authored blender's merge input. Height and an unauthored mode are Linear (never Part A's
    ///     <see cref="StarfieldLayerMergeRules.OperatorFor" />); the floats are raw; an unauthored component takes the
    ///     code root's value. Mask (B8): a constant's red byte / 255, 1 for an absent mask, and 1 for a sampled mask
    ///     (the shader multiplies the sample).
    /// </summary>
    internal static StarfieldMergeBlenderInput MapBlender(StarfieldStackBlender blender)
    {
        ArgumentNullException.ThrowIfNull(blender);
        var mode = blender.Mode ?? StarfieldLayerBlendMode.Linear;
        var op = mode == StarfieldLayerBlendMode.Height
            ? StarfieldMergeOperator.Linear
            : (StarfieldMergeOperator)(byte)mode;
        return new StarfieldMergeBlenderInput(
            op,
            PackFlags(blender.Bools),
            MaskValue(blender.Mask),
            FloatOrRoot(blender.Floats, 4),
            PackChannels(blender.Bools),
            FloatOrRoot(blender.Floats, 2),
            FloatOrRoot(blender.Floats, 3),
            (int)(blender.Channel ?? StarfieldMaterialColorChannel.Red));
    }

    /// <summary>
    ///     B3 row 5: the channel word, ParamBool 0, 3, 4, 1, 2, 6 to bits 0..5 (SF-E2a row 7); an unauthored bool takes
    ///     the code root's value.
    /// </summary>
    internal static uint PackChannels(IReadOnlyList<bool?> bools)
    {
        ArgumentNullException.ThrowIfNull(bools);
        return Bit(bools, 0) |
               (Bit(bools, 3) << 1) |
               (Bit(bools, 4) << 2) |
               (Bit(bools, 1) << 3) |
               (Bit(bools, 2) << 4) |
               (Bit(bools, 6) << 5);
    }

    /// <summary>
    ///     B3 rows 1 and 2: flags bit 0 = ParamBool 5 (vertex color), bit 1 = ParamBool 7 (detail mask) (SF-E2a rows 1,
    ///     2); an unauthored bool takes the code root's value (both false).
    /// </summary>
    internal static uint PackFlags(IReadOnlyList<bool?> bools)
    {
        ArgumentNullException.ThrowIfNull(bools);
        return Bit(bools, 5) | (Bit(bools, 7) << 1);
    }

    /// <summary>
    ///     B10: a constant layer tint as the game's CPU stores it (SF-E2a rows 16, 17): each RGB channel clamped to
    ///     [0, 1], decoded from sRGB (pow((x + 0.055) x 0.9478673, 2.4) when 0.04045 &lt; x, else x x 0.07739938),
    ///     clamped, x 255 and rounded half to even (the rounding mode Assumed); alpha clamped, x 255, rounded. R in the
    ///     low byte. The shader reads byte / 255.
    /// </summary>
    internal static uint EncodeConstantTint(Vector4 color)
    {
        return TintByte(color.X) |
               ((uint)TintByte(color.Y) << 8) |
               ((uint)TintByte(color.Z) << 16) |
               ((uint)UnormByte(color.W) << 24);
    }

    /// <summary>An RGBA8 word (R in the low byte) as four bytes / 255, the way the shader reads a constant.</summary>
    internal static Vector4 UnpackRgba8(uint rgba8)
    {
        return new Vector4(
            (byte)rgba8 / 255f,
            (byte)(rgba8 >> 8) / 255f,
            (byte)(rgba8 >> 16) / 255f,
            (byte)(rgba8 >> 24) / 255f);
    }

    /// <summary>
    ///     B10's tint modes, the CPU mirror of the shader: Multiply = tint.rgb x texel.rgb; Lerp = tint.a x (tint.rgb -
    ///     texel.rgb) + texel.rgb (the FMad unfused, each step rounded to float32). The texel is linear (B23).
    /// </summary>
    /// <param name="linearTexel">The layer's color in linear light.</param>
    /// <param name="tint">The tint as the shader reads it (a constant's bytes / 255, or the decoded vertex color).</param>
    /// <param name="lerp">True for Lerp, false for Multiply.</param>
    internal static Vector3 ApplyTint(Vector3 linearTexel, Vector4 tint, bool lerp)
    {
        if (!lerp)
        {
            return new Vector3(Mul(tint.X, linearTexel.X), Mul(tint.Y, linearTexel.Y), Mul(tint.Z, linearTexel.Z));
        }

        return new Vector3(
            Add(Mul(tint.W, Sub(tint.X, linearTexel.X)), linearTexel.X),
            Add(Mul(tint.W, Sub(tint.Y, linearTexel.Y)), linearTexel.Y),
            Add(Mul(tint.W, Sub(tint.Z, linearTexel.Z)), linearTexel.Z));
    }

    /// <summary>B11: the TextureSet's MaterialParamFloat 0 clamped to [0, 1]; 1 when absent (or no texture set).</summary>
    internal static float NormalIntensity(float? authored)
    {
        return authored is { } value ? StarfieldLayerMergeRules.Saturate(value) : 1f;
    }

    /// <summary>B14: binary16 rounded to nearest even, back in float32 (the game's half2 stream words).</summary>
    internal static float ToBinary16(float value) => (float)(Half)value;

    /// <summary>The shader's UV arithmetic, uv x t.xy + t.zw in float32 (B14; a CPU mirror for tests).</summary>
    internal static Vector2 ApplyUvTransform(Vector2 uv, Vector4 transform)
    {
        return new Vector2(Add(Mul(uv.X, transform.X), transform.Z), Add(Mul(uv.Y, transform.Y), transform.W));
    }

    /// <summary>
    ///     The game's default for UV channel Two on a mesh without the second set (stream type 3 reads (0, 1) at every
    ///     vertex; Read: SF-MESH-STREAMS, SF-VS-STANDARD).
    /// </summary>
    internal static Vector2 SecondUvDefault => new(0f, 1f);

    /// <summary>
    ///     The CPU mirror of the shader's <c>SfStackCoordinate</c>: a layer or mask that samples channel Two reads
    ///     <see cref="SecondUvDefault" /> through its own transform, any other reads <paramref name="uv" /> (UV0).
    /// </summary>
    internal static Vector2 LayerCoordinate(Vector2 uv, Vector4 transform, bool samplesSecondUv) =>
        ApplyUvTransform(samplesSecondUv ? SecondUvDefault : uv, transform);

    /// <summary>B23 decode: c &lt;= 0.04045: c / 12.92; else ((c + 0.055) / 1.055)^2.4.</summary>
    internal static float SrgbToLinear(float c)
    {
        return c <= 0.04045f ? Div(c, 12.92f) : MathF.Pow(Div(Add(c, 0.055f), 1.055f), 2.4f);
    }

    /// <summary>B23 re-encode: l &lt;= 0.0031308: 12.92 l; else 1.055 l^(1 / 2.4) - 0.055.</summary>
    internal static float LinearToSrgb(float l)
    {
        return l <= 0.0031308f ? Mul(12.92f, l) : Sub(Mul(1.055f, MathF.Pow(l, 1f / 2.4f)), 0.055f);
    }

    /// <summary>
    ///     B1 j's predicate, kept as a counter (8.8's inherit answer, read, retires the refusal): a
    ///     drawn mask (descriptor 0 .. <paramref name="drawnCount" /> - 2) or a drawn upper layer's color or normal
    ///     (layer 1 .. <paramref name="drawnCount" /> - 1) resolves to an enabled replacement with an unauthored checked
    ///     component (<see cref="StarfieldLayerStack.DefaultedReplacementSlots" />).
    /// </summary>
    internal static bool HasUnsetReplacement(StarfieldLayerStack stack, int drawnCount)
    {
        ArgumentNullException.ThrowIfNull(stack);
        foreach (var name in stack.DefaultedReplacementSlots)
        {
            if (TryParseSlotName(name, out var isBlender, out var index) &&
                (isBlender ? index <= drawnCount - 2 : index >= 1 && index <= drawnCount - 1))
            {
                return true;
            }
        }

        return false;
    }

    private static string Refuse(StarfieldLayerStack stack, in StarfieldLayerStackBaseFacts baseFacts, out int n)
    {
        n = 0;

        // a. The stack resolves (Part A's prefixes and texts). Part A's `uv-channel:` issue names every slot off
        // channel One, drawn or not; B1 u decides from the drawn elements only (part-b2).
        foreach (var issue in stack.Issues)
        {
            if (issue.StartsWith("layer-gap:", StringComparison.Ordinal) ||
                issue.StartsWith("blend-mode-unknown:", StringComparison.Ordinal) ||
                issue.StartsWith("malformed:", StringComparison.Ordinal))
            {
                return issue;
            }
        }

        if (!stack.IsResolved)
        {
            return "malformed: the stack is not resolved (an unknown path or an unreadable object)";
        }

        // b. The game's count (B6) and the descriptor count (B2).
        var descriptors = DescriptorCount(stack);
        if (descriptors == 0)
        {
            return "no-blender: the root sets no BlenderID slot 0..3";
        }

        n = ReadLayerCount(stack);
        if (n < 2)
        {
            return Invariant($"one-layer: the game counts {n} layer(s) with a material and draws its single-layer program");
        }

        var materialSlots = stack.MaterialLayerSlotMask & 0x1F;
        var packed = (1 << n) - 1;
        if ((materialSlots & packed) != packed || stack.Layers.Count < n)
        {
            var slots = string.Join(
                ", ",
                Enumerable.Range(0, 5)
                    .Where(slot => (materialSlots & (1 << slot)) != 0)
                    .Select(slot => slot.ToString(CultureInfo.InvariantCulture)));
            return Invariant($"layer-slots: the layers with a material are slots {slots}; the game packs slots 0..{n - 1}");
        }

        // c. The model (8.6: the core list, and the plants standing still) first, then the route (RESOLUTIONS U5).
        // VegetationStandard2Layer's pixels are the layered merge's 0x807 (Read); its vertex program adds wind, positions
        // only (Read, SF-PLANTS), which BMT does not draw: the stored mesh is the game's pose for a plant drawn on its
        // own in still air (owner, November 13). It skips the category-6 checks and meets the route check like every
        // model.
        var model = ModelOf(stack);
        var plant = VegetationLayeredShaderModels.Contains(model);
        if (!plant && !CategorySixShaderModels.Contains(model))
        {
            return Invariant($"shader-model: {model} is not a model BMT draws through the layered merge");
        }

        if (!plant && !CoreShaderModels.Contains(model))
        {
            return Invariant(
                $"shader-model: {model} is category 6 but off the list (a count above 1 is not measured for it)");
        }

        if (stack.ShaderRoute != StarfieldMaterialShaderRoute.Deferred)
        {
            return Invariant(
                $"shader-model: {model} is on the {stack.ShaderRoute} route; only its Deferred draw is read");
        }

        // The descriptors 0 .. n - 2 the draw reads: a set slot needs its blender record (always present when Part A
        // read the slot).
        for (var d = 0; d < n - 1; d++)
        {
            if (IsSlotSet(stack, d) && BlenderAt(stack, d) is null)
            {
                return Invariant($"malformed: BlenderID slot {d} is set but has no blender record");
            }
        }

        // d. No drawn layer scrolls or flips (the base from the base facts), and the mesh UVs reach the stack raw.
        for (var i = 0; i < n; i++)
        {
            if (stack.Layers[i].IsFlipbook)
            {
                return Invariant($"uv-animation: layer {i} is a flipbook");
            }

            var moving = i == 0 ? baseFacts.BaseUvAnimated : (stack.UvAnimatedLayerMask & (1 << i)) != 0;
            if (moving)
            {
                return Invariant($"uv-animation: layer {i} has a UV-offset loop with a nonzero velocity");
            }
        }

        if (baseFacts.MeshUvTransformed)
        {
            return "uv-base: the extractor transformed the mesh UVs before the stack (it needs the raw UV0)";
        }

        // u. The UV channel of every DRAWN layer (the base included) and every SET drawn mask (part-b2, 8.4): Zero and
        // Three have no read source; Two reads the mesh's second UV set, which BMT does not carry yet, so it draws only
        // on a mesh without the set, where the game reads its default (0, 1) (Read: SF-MESH-STREAMS). The gap
        // descriptor is never checked: its stream is the identity, channel One.
        for (var i = 0; i < n; i++)
        {
            var refusal = UvChannelRefusal("layer", i, stack.Layers[i].Uv.Channel, baseFacts.HasSecondUvSet);
            if (refusal.Length != 0)
            {
                return refusal;
            }
        }

        for (var d = 0; d < n - 1; d++)
        {
            if (IsSlotSet(stack, d) && BlenderAt(stack, d) is { } blender)
            {
                var refusal = UvChannelRefusal("mask", d, blender.Uv.Channel, baseFacts.HasSecondUvSet);
                if (refusal.Length != 0)
                {
                    return refusal;
                }
            }
        }

        // e. No drawn layer and no read mask addresses Mirror (BMT has no mirror sampler).
        for (var i = 0; i < n; i++)
        {
            if (stack.Layers[i].Uv.AddressMode == StarfieldMaterialTextureAddressMode.Mirror)
            {
                return Invariant($"address-mirror: layer {i} addresses Mirror");
            }
        }

        for (var d = 0; d < n - 1; d++)
        {
            if (BlenderAt(stack, d) is { } blender && IsSlotSet(stack, d) &&
                blender.Uv.AddressMode == StarfieldMaterialTextureAddressMode.Mirror)
            {
                return Invariant($"address-mirror: mask {d} addresses Mirror");
            }
        }

        // f. No read descriptor swaps textures (CharacterCombine with channel bits 0x19, AC5).
        for (var d = 0; d < n - 1; d++)
        {
            if (BlenderAt(stack, d) is { } blender && IsSlotSet(stack, d))
            {
                var input = MapBlender(blender);
                if (input.Operator == StarfieldMergeOperator.CharacterCombine &&
                    (input.Channels & CharacterCombineSwapChannels) != 0)
                {
                    return Invariant(
                        $"character-combine: descriptor {d} swaps the layer's textures (channel bits {input.Channels})");
                }
            }
        }

        // B1 j would sit here, after f and before g, only under owner choice 5's hold-back answer
        // (RESOLUTIONS U11): `replacement-default:` when HasUnsetReplacement(stack, n). Retired under the inherit
        // answer (8.8, read November 12).

        // g. A truncated COLOR stream. A mesh without one draws white paint (1, 1, 1, 1), as the game's buffer does
        // (8.9, Read: SF-MESH-STREAMS); the decoder uploads 0xFF bytes for a drawn stack.
        if (!baseFacts.HasCompleteOrNoVertexColors)
        {
            return "vertex-colors: the mesh COLOR stream does not hold 4 bytes for every vertex";
        }

        return string.Empty;
    }

    /// <summary>B1 u for one drawn element: its refusal text, or empty when its channel draws.</summary>
    private static string UvChannelRefusal(
        string target,
        int index,
        StarfieldMaterialUvChannel channel,
        bool meshHasSecondUvSet)
    {
        if (channel is StarfieldMaterialUvChannel.Zero or StarfieldMaterialUvChannel.Three)
        {
            return Invariant(
                $"uv-channel: {target} {index} samples UV channel index {(int)channel}, whose source is not read");
        }

        if (channel == StarfieldMaterialUvChannel.Two && meshHasSecondUvSet)
        {
            return Invariant(
                $"uv-second-set: {target} {index} samples the mesh's second UV set, which BMT does not carry yet");
        }

        return string.Empty;
    }

    private static StarfieldDrawLayer MapLayer(StarfieldStackLayer layer)
    {
        var tint = layer.Tint.IsResolved
            ? layer.Tint
            : new StarfieldMaterialColorPolicy(
                true,
                false,
                StarfieldMaterialColorOverrideMode.Lerp,
                new Vector4(1f, 1f, 1f, 0f));
        uint? colorConstant = HasPath(layer.Color)
            ? null
            : layer.Color.ReplacementRgba ??
              (layer.HasTextureSet ? AbsentColorOnTextureSet : AbsentColorWithoutTextureSet);
        uint? normalConstant = null;
        if (!HasPath(layer.Normal))
        {
            normalConstant = layer.Normal.ReplacementRgba.HasValue ? layer.NormalReplacementSnorm ?? 0u : 0u;
        }
        return new StarfieldDrawLayer(
            layer.Color,
            layer.Normal,
            tint.OverrideMode == StarfieldMaterialColorOverrideMode.Lerp,
            tint.UsesVertexColorAsTint,
            tint.UsesVertexColorAsTint ? 0u : EncodeConstantTint(tint.Color),
            NormalIntensity(layer.HasTextureSet ? layer.NormalIntensity : null),
            UvTransform(layer.Uv),
            layer.Uv.AddressMode == StarfieldMaterialTextureAddressMode.Clamp,
            colorConstant,
            normalConstant);
    }

    private static StarfieldDrawBlender MapDescriptor(StarfieldLayerStack stack, int d)
    {
        if (!IsSlotSet(stack, d) || BlenderAt(stack, d) is not { } blender)
        {
            return new StarfieldDrawBlender(
                GapDescriptor,
                default,
                AbsentMask,
                UvTransform(StarfieldMaterialUvStream.Identity),
                false);
        }

        return new StarfieldDrawBlender(
            MapBlender(blender),
            blender.Mask,
            HasPath(blender.Mask) ? null : blender.Mask.ReplacementRgba ?? AbsentMask,
            UvTransform(blender.Uv),
            blender.Uv.AddressMode == StarfieldMaterialTextureAddressMode.Clamp);
    }

    private static List<string> CollectNotes(
        StarfieldLayerStack stack,
        int n,
        StarfieldDrawLayer[] layers,
        StarfieldDrawBlender[] blenders)
    {
        var notes = new List<string>();
        if (VegetationLayeredShaderModels.Contains(ModelOf(stack)))
        {
            notes.Add(WindNote);
        }

        var usesRootValue = false;
        for (var d = 0; d < n - 1; d++)
        {
            if (IsSlotSet(stack, d) && BlenderAt(stack, d) is { } blender && TakesRootValue(blender))
            {
                usesRootValue = true;
            }
        }

        if (usesRootValue)
        {
            notes.Add("defaults: root binding Inferred (O3)");
        }

        var materialLayers = BitOperations.PopCount((uint)(stack.MaterialLayerSlotMask & 0x1F));
        if (materialLayers > n)
        {
            notes.Add(Invariant($"past-count: layers {n}..{materialLayers - 1} not drawn (the game's cut, Read)"));
        }

        if (layers.Any(layer => !layer.TintFromVertex))
        {
            notes.Add("tint-mode: +28 bit Inferred");
        }

        var baseUv = stack.Layers[0].Uv;
        if (baseUv.Scale != Vector2.One ||
            baseUv.AddressMode != StarfieldMaterialTextureAddressMode.Wrap ||
            !IsWhole(baseUv.Offset.X) ||
            !IsWhole(baseUv.Offset.Y))
        {
            notes.Add("base-uv: drawn with its own stream (today's base layer ignores it)");
        }

        foreach (var binding in stack.UvBindings)
        {
            var drawn = binding.IsMask
                ? binding.Index >= 0 && binding.Index < n - 1 && IsSlotSet(stack, binding.Index)
                : binding.Index >= 0 && binding.Index < n;
            if (!drawn)
            {
                continue;
            }

            var target = binding.IsMask ? "mask" : "layer";
            var text = Invariant(
                $"uv-binding: {target} {binding.Index} {binding.Binding} drawn static (run-time value not evaluated)");
            if (!notes.Contains(text, StringComparer.Ordinal))
            {
                notes.Add(text);
            }
        }

        if (stack.UvBindingsUnread)
        {
            notes.Add("uv-binding: directory unread");
        }

        if (HasDrawnDefaultedReplacement(stack, n))
        {
            notes.Add("replacement-default: inherit reading (Inferred)");
        }

        if (stack.Layers.Take(n).Any(layer => !layer.Color.IsResolved && layer.HasTextureSet))
        {
            notes.Add("absent-color: game constant (black on a texture set)");
        }

        for (var k = 1; k < n; k++)
        {
            var layer = stack.Layers[k];
            var blender = blenders[k - 1];
            if (!layer.Color.IsResolved &&
                layer.HasTextureSet &&
                !layer.Normal.IsResolved &&
                IsSlotSet(stack, k - 1) &&
                !blender.Mask.IsResolved &&
                blender.Input == RootDescriptor)
            {
                notes.Add(Invariant(
                    $"defaults-only-layer: layer {k} has no color, normal or mask of its own and its mixer takes the root values (a template's empty layer; black over the albedo)"));
            }
        }

        if (layers.Any(layer => layer.SamplesSecondUv) || blenders.Any(blender => blender.SamplesSecondUv))
        {
            notes.Add("uv-second-set: no second UV set on the mesh; channel Two reads the game's default (0, 1) (Read)");
        }

        notes.Add("linear-merge: loaded-texture view Inferred");
        return notes;
    }

    /// <summary>A drawn slot (layers 0 .. n - 1, the base included; set descriptors 0 .. n - 2) is named unset.</summary>
    private static bool HasDrawnDefaultedReplacement(StarfieldLayerStack stack, int n)
    {
        foreach (var name in stack.DefaultedReplacementSlots)
        {
            if (TryParseSlotName(name, out var isBlender, out var index) &&
                (isBlender ? index <= n - 2 && IsSlotSet(stack, index) : index <= n - 1))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Parses Part A's <c>layer {k} color</c>, <c>layer {k} normal</c> and <c>blender {j} mask</c>.</summary>
    private static bool TryParseSlotName(string name, out bool isBlender, out int index)
    {
        isBlender = false;
        index = -1;
        var parts = name.Split(' ');
        if (parts.Length != 3 ||
            !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out index))
        {
            return false;
        }

        if (parts[0] == "blender" && parts[2] == "mask")
        {
            isBlender = true;
            return true;
        }

        return parts[0] == "layer" && parts[2] is "color" or "normal";
    }

    private static bool TakesRootValue(StarfieldStackBlender blender)
    {
        if (blender.Mode is null || blender.Channel is null)
        {
            return true;
        }

        // Floats 0 and 1 are never uploaded, so their absence takes nothing.
        for (var index = 2; index < StarfieldLayerStack.BlenderFloatCount; index++)
        {
            if (index >= blender.Floats.Count || blender.Floats[index] is null)
            {
                return true;
            }
        }

        for (var index = 0; index < StarfieldLayerStack.BlenderBoolCount; index++)
        {
            if (index >= blender.Bools.Count || blender.Bools[index] is null)
            {
                return true;
            }
        }

        return false;
    }

    private static int DescriptorCount(StarfieldLayerStack stack)
    {
        return BitOperations.PopCount((uint)(stack.BlenderSlotMask & 0xF));
    }

    private static bool IsSlotSet(StarfieldLayerStack stack, int slot)
    {
        return slot is >= 0 and < 4 && (stack.BlenderSlotMask & (1 << slot)) != 0;
    }

    private static StarfieldStackBlender? BlenderAt(StarfieldLayerStack stack, int slot)
    {
        return slot >= 0 && slot < stack.Blenders.Count ? stack.Blenders[slot] : null;
    }

    private static string ModelOf(StarfieldLayerStack stack)
    {
        return stack.ShaderModel ?? "BaseMaterial";
    }

    private static bool HasPath(StarfieldMaterialSlot slot)
    {
        return slot.TexturePath is { Length: > 0 };
    }

    private static float MaskValue(StarfieldMaterialSlot mask)
    {
        return !HasPath(mask) && mask.ReplacementRgba is { } rgba ? (byte)rgba / 255f : 1f;
    }

    private static Vector4 UvTransform(StarfieldMaterialUvStream stream)
    {
        return new Vector4(
            ToBinary16(stream.Scale.X),
            ToBinary16(stream.Scale.Y),
            ToBinary16(stream.Offset.X),
            ToBinary16(stream.Offset.Y));
    }

    private static bool IsWhole(float value)
    {
        return float.IsFinite(value) && MathF.Floor(value) == value;
    }

    private static float FloatOrRoot(IReadOnlyList<float?> floats, int index)
    {
        return index < floats.Count && floats[index] is { } value ? value : RootFloats[index];
    }

    private static uint Bit(IReadOnlyList<bool?> bools, int index)
    {
        var value = index < bools.Count && bools[index] is { } authored ? authored : RootBools[index];
        return value ? 1u : 0u;
    }

    private static byte TintByte(float channel)
    {
        var x = StarfieldLayerMergeRules.Saturate(channel);
        var decoded = 0.04045f < x
            ? MathF.Pow(Mul(Add(x, 0.055f), 0.9478673f), 2.4f)
            : Mul(x, 0.07739938f);
        return UnormByte(decoded);
    }

    private static byte UnormByte(float value)
    {
        return (byte)MathF.Round(Mul(StarfieldLayerMergeRules.Saturate(value), 255f), MidpointRounding.ToEven);
    }

    private static string Invariant(FormattableString text)
    {
        return FormattableString.Invariant(text);
    }

    private static float Mul(float a, float b)
    {
        return (float)(a * b);
    }

    private static float Add(float a, float b)
    {
        return (float)(a + b);
    }

    private static float Sub(float a, float b)
    {
        return (float)(a - b);
    }

    private static float Div(float a, float b)
    {
        return (float)(a / b);
    }
}
