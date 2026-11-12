using System.Numerics;
using System.Runtime.CompilerServices;

namespace BethesdaMultitool.Core.Formats.Nif.Materials;

/// <summary>
///     The layered shader's per-blender operator: the six <see cref="StarfieldLayerBlendMode" /> ordinals, which cast
///     directly, plus the three cases the shader's switch also holds (no BlendMode name reaches them) and
///     <see cref="None" /> for an absent blender.
/// </summary>
/// <remarks>Any other value leaves every channel unchanged, as the shader's switch does.</remarks>
internal enum StarfieldMergeOperator : byte
{
    Height = 0,
    Linear = 1,
    Additive = 2,
    PositionContrast = 3,
    CharacterCombine = 4,
    Skin = 5,
    Multiply = 6,
    Overlay = 7,
    LinearLight = 8,
    None = 255
}

/// <summary>
///     One layer's inputs to the merge: its color already tinted (R9), its normal map's xy already multiplied by the
///     layer's normal intensity (no z), and its three scalar channels.
/// </summary>
/// <param name="Color">The tinted layer color.</param>
/// <param name="Normal">The normal's xy, times the layer's normal intensity.</param>
/// <param name="Roughness">The +12 channel (channel bit 4); the name is Inferred.</param>
/// <param name="Metalness">The +8 channel (channel bit 3); the name is Inferred.</param>
/// <param name="Occlusion">The +16 channel (channel bit 5); the name is Inferred.</param>
internal readonly record struct StarfieldMergeLayerInput(
    Vector3 Color,
    Vector2 Normal,
    float Roughness,
    float Metalness,
    float Occlusion);

/// <summary>
///     The inputs that mix one layer: the shader's MaterialBlenderEntry fields (+0 flags, +4 mode, the mask sample
///     (the heap index at +8 sampled, red channel; the CPU binds white for an absent mask (SF-E2a row 4); 0 only for a
///     heap index 0, which the CPU never writes), +12 intensity, +20 channel bits, +24 and +28 the
///     PositionContrast parameters; C3: the program loads only offsets 0, 4, 8, 12, 20, 24 and 28 of an entry) plus
///     the 2-bit vertex-color channel selector of the LAYER this input mixes.
/// </summary>
/// <remarks>
///     <para>
///         The selector is not a MaterialBlenderEntry field: the program reads it from CommonMaterialEntry +212, bits
///         2 (i - 1) .. 2 (i - 1) + 1 for layer i (C3), so it is keyed by layer position and does not move with a
///         blender entry when the slot array at +224 permutes the entries. In a layer-ordered list (the
///         <c>Merge</c> overloads and the HLSL include's <c>SfMergeLayers</c>) <c>VertexChannel</c> is that
///         layer's selector, resolved on the CPU;
///         <see cref="StarfieldLayerMergeRules.MergeWithSlots" /> takes the +212 word instead and ignores it.
///     </para>
///     <para>
///         How BMT's authored blender values (<see cref="StarfieldStackBlender" />) become these is the CPU packing,
///         read (SF-E2a): StarfieldBlenderParameterMap builds them from the database (MapBlender, GapDescriptor).
///     </para>
/// </remarks>
/// <param name="Operator">The mode (+4).</param>
/// <param name="Flags">Bit 0 the vertex-color flag, bit 1 the detail-mask flag (+0).</param>
/// <param name="Mask">The mask texture's red sample. The CPU binds white for an absent mask (SF-E2a row 4); 0 only for a heap index 0, which the CPU never writes.</param>
/// <param name="Intensity">The mask intensity (+12).</param>
/// <param name="Channels">The channel bits (+20): 0 color, 1 normal, 2 the reoriented-normal modifier, 3 +8, 4 +12, 5 +16.</param>
/// <param name="Position">The PositionContrast position P (+24).</param>
/// <param name="Contrast">The PositionContrast window width C (+28).</param>
/// <param name="VertexChannel">The mixed layer's vertex-color channel selector (its low two bits: 0 R .. 3 A).</param>
internal readonly record struct StarfieldMergeBlenderInput(
    StarfieldMergeOperator Operator,
    uint Flags,
    float Mask,
    float Intensity,
    uint Channels,
    float Position,
    float Contrast,
    int VertexChannel);

/// <summary>The merged values: color, normal xy (z is rebuilt after the loop) and the three scalar channels.</summary>
/// <param name="Color">The merged color.</param>
/// <param name="Normal">The merged normal's xy.</param>
/// <param name="Roughness">The merged +12 channel.</param>
/// <param name="Metalness">The merged +8 channel.</param>
/// <param name="Occlusion">The merged +16 channel.</param>
internal readonly record struct StarfieldMergeResult(
    Vector3 Color,
    Vector2 Normal,
    float Roughness,
    float Metalness,
    float Occlusion);

/// <summary>
///     The CPU statement of Starfield's <c>MergeMaterialLayers</c>, read from the retail shader package
///     (<c>Starfield - Shaders.ba2</c>, <c>shaderspc_dx12_105.fxp</c>, program LayeredMaterial-MO_GBUFFER- 0x807) and
///     executed by an independent DXIL interpreter over the whole program: 307,200 of 307,200 values bit-exact per
///     program (SF-LAYERS C3, C5, C6, C11; docs/formats/starfield-ce2-layered-shading-20261029.md sections 4 to 7).
///     Read November 12 (SF-PARTB-SIX, verified): the category-6 models (2/3/4LayerStandard) are drawn by
///     StandardMaterial 0x806, whose merge code matches this program's on 1,513 of 1,571 normalized lines (a layer
///     cap of 4, a fixed bias register, two bindings and the output tail differ); the interpreter was not run on it.
/// </summary>
/// <remarks>
///     <para>
///         Float discipline: every operation is rounded to float32 in the listing's operand order (the verifier's
///         model), an FMad is unfused, and no fused multiply-add is used. The explicit casts in <see cref="Mul" />,
///         <see cref="Add" />, <see cref="Sub" /> and <see cref="Div" /> pin that rounding: C# allows a higher
///         intermediate precision, a float cast does not.
///     </para>
///     <para>
///         This is the oracle the HLSL include <c>starfield_layer_stack.hlsli</c> is tested against. Nothing in
///         production calls it yet (SF-LAYERS Part B draws the merge; a future GLB bake may use it on the CPU).
///     </para>
///     <para>
///         Listing lines (verify cache <c>r_LayeredMaterial_4_807.ll</c>): the layer count 330-332, the slot loads
///         665-668, PositionContrast 1010-1053 (color), 888-921 (normal), 1058-1094 (+12), 1279-1315 (+16), the vertex
///         tint polynomial 472-511 and 542-581.
///     </para>
/// </remarks>
internal static class StarfieldLayerMergeRules
{
    /// <summary>The opaque route's layer cap.</summary>
    internal const int OpaqueLayerCap = 5;

    /// <summary>The translucency merges' layer cap.</summary>
    internal const int TranslucencyLayerCap = 6;

    /// <summary>Channel bit 0: the color.</summary>
    internal const uint ColorChannel = 1;

    /// <summary>Channel bit 1: the normal.</summary>
    internal const uint NormalChannel = 2;

    /// <summary>Channel bit 2: Linear and PositionContrast normals use the reoriented blend.</summary>
    internal const uint ReorientedNormalBit = 4;

    /// <summary>Channel bit 3: the +8 channel (metalness, Inferred name).</summary>
    internal const uint MetalnessChannel = 8;

    /// <summary>Channel bit 4: the +12 channel (roughness, Inferred name).</summary>
    internal const uint RoughnessChannel = 16;

    /// <summary>Channel bit 5: the +16 channel (ambient occlusion, Inferred name).</summary>
    internal const uint OcclusionChannel = 32;

    /// <summary>The five blended channels; a blender with none of them is skipped.</summary>
    internal const uint BlendedChannelMask = 59;

    /// <summary>Flag bit 0: k = vc x m and h = vc for the selected vertex-color channel.</summary>
    internal const uint VertexColorFlag = 1;

    /// <summary>Flag bit 1: the detail mask scales the mask (alone) or the vertex color (with bit 0).</summary>
    internal const uint DetailMaskFlag = 2;

    // The listing's constants as float32 bit patterns (doubles 0x3FEFF7CEE0000000 and 0x3F50624DE0000000).
    private static readonly float WindowCeiling = BitConverter.Int32BitsToSingle(0x3F7FBE77); // 0.999
    private static readonly float WindowFloor = BitConverter.Int32BitsToSingle(0x3A83126F); // 0.001

    // C11: the vertex-tint polynomial's six coefficients and its low-end factor, exactly as the listing holds them
    // (doubles 0x3FB415F900000000, 0xBFD27DD7A0000000, 0x3FE4FC8D00000000, 0x3FE0A983C0000000, 0x3FA1012D00000000,
    // 0x3F4C5DDA60000000 and 0x40F869FFE0000000). ⚠ Not float32 of the rounded decimals 0.0784603 ... 0.000865680:
    // all six of those differ, and the polynomial they give differs on 253 of 256 byte values (review finding D1).
    private static readonly float TintA = BitConverter.Int32BitsToSingle(0x3DA0AFC8); // 0.0784603
    private static readonly float TintB = BitConverter.Int32BitsToSingle(unchecked((int)0xBE93EEBD)); // -0.288931
    private static readonly float TintC = BitConverter.Int32BitsToSingle(0x3F27E468); // 0.655829
    private static readonly float TintD = BitConverter.Int32BitsToSingle(0x3F054C1E); // 0.520693
    private static readonly float TintE = BitConverter.Int32BitsToSingle(0x3D080968); // 0.0332121
    private static readonly float TintF = BitConverter.Int32BitsToSingle(0x3A62EED3); // 0.000865680
    private static readonly float TintLowFactor = BitConverter.Int32BitsToSingle(0x47C34FFF); // 99,999.99

    /// <summary>
    ///     The SHADER's switch value for an authored mode (the C7 ordinals cast directly); null is
    ///     <see cref="StarfieldMergeOperator.None" />. Not the CPU rule: on the CPU, Height and an unauthored mode become
    ///     Linear (SF-E2a; StarfieldBlenderParameterMap.MapBlender never calls this).
    /// </summary>
    internal static StarfieldMergeOperator OperatorFor(StarfieldLayerBlendMode? mode)
    {
        return mode is { } value ? (StarfieldMergeOperator)(byte)value : StarfieldMergeOperator.None;
    }

    /// <summary>
    ///     C6, the PositionContrast factor: a position window from P, then a contrast window of width C around its
    ///     center (constants 0.999 and 0.001).
    /// </summary>
    /// <param name="m">The mask (sample x intensity, times the detail red with flag bit 1 alone).</param>
    /// <param name="h">The selected vertex-color channel with flag bit 0, else 0.5.</param>
    /// <param name="p">The position P.</param>
    /// <param name="c">The contrast C: 1 the softest edge, 0 a step.</param>
    internal static float PositionContrastFactor(float m, float h, float p, float c)
    {
        var hi = MathF.Min(Mul(p, 2f), 1f);
        var lo = MathF.Min(MathF.Max(Mul(Add(p, -0.5f), 2f), 0f), WindowCeiling);
        var w = MathF.Max(Sub(hi, lo), WindowFloor);
        var t = Div(MathF.Min(MathF.Max(Sub(h, lo), 0f), w), w);
        var m2 = Saturate(Add(Add(m, -1f), Mul(t, 2f)));
        var center = Add(Mul(w, 0.5f), lo);
        var halfWidth = Mul(Mul(c, 0.5f), w);
        var hi2 = MathF.Min(MathF.Max(Add(center, halfWidth), WindowFloor), 1f);
        var lo2 = MathF.Min(MathF.Max(Sub(center, halfWidth), 0f), WindowCeiling);
        var w2 = MathF.Max(Sub(hi2, lo2), WindowFloor);
        return Div(MathF.Min(MathF.Max(Sub(m2, lo2), 0f), w2), w2);
    }

    /// <summary>lerp(b, l, k) as the listing's FMad: k (l - b) + b.</summary>
    internal static float Lerp(float b, float l, float k)
    {
        return Add(Mul(k, Sub(l, b)), b);
    }

    /// <summary>The shader's multiply: b (1 + k (l - 1)).</summary>
    internal static float MultiplyBlend(float b, float l, float k)
    {
        return Mul(Add(Mul(Add(l, -1f), k), 1f), b);
    }

    /// <summary>The shader's overlay: saturate(2 b (0.5 + k (l - 0.5))).</summary>
    internal static float Overlay(float b, float l, float k)
    {
        return Saturate(Mul(Mul(b, 2f), Add(Mul(k, Add(l, -0.5f)), 0.5f)));
    }

    /// <summary>The shader's linear light: lerp(b, saturate(s + l), k), s = b - 1 when l &lt; 0.5, else b.</summary>
    internal static float LinearLight(float b, float l, float k)
    {
        var s = l < 0.5f ? Add(b, -1f) : b;
        return Add(Mul(Sub(Saturate(Add(s, l)), b), k), b);
    }

    /// <summary>
    ///     The reoriented normal blend with weight w: each z rebuilt from its xy; t = (b.xy, b.z + 1), u = (-l.xy, l.z);
    ///     r = t (t . u) / t.z - u, normalized; then normalize(lerp(b, r, w)), xy kept.
    /// </summary>
    internal static Vector2 Reoriented(Vector2 b, Vector2 l, float w)
    {
        var bz = MathF.Sqrt(Sub(1f, Saturate(Add(Mul(b.X, b.X), Mul(b.Y, b.Y)))));
        var lz = MathF.Sqrt(Sub(1f, Saturate(Add(Mul(l.X, l.X), Mul(l.Y, l.Y)))));
        var tz = Add(bz, 1f);
        var d = Add(Add(Mul(b.X, -l.X), Mul(b.Y, -l.Y)), Mul(tz, lz));
        var q = Div(d, tz);
        var rx = Add(Mul(q, b.X), l.X);
        var ry = Add(Mul(q, b.Y), l.Y);
        var rz = Sub(Mul(q, tz), lz);
        var s = Rsqrt(Add(Add(Mul(rx, rx), Mul(ry, ry)), Mul(rz, rz)));
        var nx = Mul(rx, s);
        var ny = Mul(ry, s);
        var nz = Mul(rz, s);
        var ox = Add(Mul(Sub(nx, b.X), w), b.X);
        var oy = Add(Mul(Sub(ny, b.Y), w), b.Y);
        var oz = Add(Mul(Sub(nz, bz), w), bz);
        var s2 = Rsqrt(Add(Add(Mul(ox, ox), Mul(oy, oy)), Mul(oz, oz)));
        return new Vector2(Mul(ox, s2), Mul(oy, s2));
    }

    /// <summary>
    ///     C11: a vertex color used as a layer tint, ((((a x + b) x + c) x + d) x + e) x + f times min(1, 99,999.99 x),
    ///     within 0.000700 of the exact sRGB decode over the 256 byte values (x^2.2 differs by up to 0.008507). The
    ///     alpha is used as stored.
    /// </summary>
    /// <param name="x">One color channel as the shader receives it (an 8-bit stream value / 255).</param>
    internal static float DecodeVertexTint(float x)
    {
        var v = Add(Mul(x, TintA), TintB);
        v = Add(Mul(v, x), TintC);
        v = Add(Mul(v, x), TintD);
        v = Add(Mul(v, x), TintE);
        v = Add(Mul(v, x), TintF);
        return Mul(MathF.Min(1f, Mul(x, TintLowFactor)), v);
    }

    /// <summary>
    ///     The normal's z after the loop: sqrt(1 - saturate(x^2 + y^2)). ⚠ Designer-Read, not verified: the verifier's
    ///     rig stops at the block that starts this rebuild (review finding D4).
    /// </summary>
    internal static float ReconstructNormalZ(Vector2 normal)
    {
        return MathF.Sqrt(Sub(1f, Saturate(Add(Mul(normal.X, normal.X), Mul(normal.Y, normal.Y)))));
    }

    /// <summary>Merges with no detail mask (BMT has none: detail = (1, 1, 1, 1), SA-6).</summary>
    /// <param name="layers">Layer 0 is the base; layer i is mixed by <paramref name="blenders" />[i - 1]. A layer past the span reads zeros.</param>
    /// <param name="blenders">The blender for each layer i >= 1 in layer order; null (or past the span) skips that layer (SA-4).</param>
    /// <param name="count">The stored layer count; n = min(count &amp; 15, cap).</param>
    /// <param name="vertexColor">The vertex color as the shader receives it.</param>
    /// <param name="cap">5 on the opaque route, 6 on the translucency merges.</param>
    internal static StarfieldMergeResult Merge(
        ReadOnlySpan<StarfieldMergeLayerInput> layers,
        ReadOnlySpan<StarfieldMergeBlenderInput?> blenders,
        int count,
        Vector4 vertexColor,
        int cap = OpaqueLayerCap)
    {
        return Merge(layers, blenders, count, vertexColor, Vector4.One, cap);
    }

    /// <summary>C3 and C5: the loop over layers 1 .. n - 1 with the blender assigned to each layer.</summary>
    /// <param name="layers">Layer 0 is the base; a layer past the span reads zeros.</param>
    /// <param name="blenders">The blender for each layer i >= 1 in layer order; null or past the span skips it.</param>
    /// <param name="count">The stored layer count.</param>
    /// <param name="vertexColor">The vertex color.</param>
    /// <param name="detail">The detail mask sample (CommonMaterialEntry +32/+36).</param>
    /// <param name="cap">The layer cap.</param>
    /// <exception cref="ArgumentException"><paramref name="layers" /> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="cap" /> is outside 1..15.</exception>
    internal static StarfieldMergeResult Merge(
        ReadOnlySpan<StarfieldMergeLayerInput> layers,
        ReadOnlySpan<StarfieldMergeBlenderInput?> blenders,
        int count,
        Vector4 vertexColor,
        Vector4 detail,
        int cap)
    {
        if (layers.IsEmpty)
        {
            throw new ArgumentException("The merge needs layer 0.", nameof(layers));
        }

        if (cap is < 1 or > 15)
        {
            throw new ArgumentOutOfRangeException(nameof(cap), cap, "The layer cap is 1 to 15.");
        }

        var n = Math.Min(count & 15, cap);
        var baseLayer = layers[0];
        var color = baseLayer.Color;
        var normal = baseLayer.Normal;
        var roughness = baseLayer.Roughness;
        var metalness = baseLayer.Metalness;
        var occlusion = baseLayer.Occlusion;
        for (var i = 1; i < n; i++)
        {
            var assigned = i - 1 < blenders.Length ? blenders[i - 1] : null;
            if (assigned is not { } blender || (blender.Channels & BlendedChannelMask) == 0)
            {
                continue;
            }

            var layer = i < layers.Length ? layers[i] : default(StarfieldMergeLayerInput);
            var m = Mul(blender.Mask, blender.Intensity);
            var v = vertexColor;
            if ((blender.Flags & (VertexColorFlag | DetailMaskFlag)) == (VertexColorFlag | DetailMaskFlag))
            {
                v = new Vector4(
                    Mul(detail.X, vertexColor.X),
                    Mul(detail.Y, vertexColor.Y),
                    Mul(detail.Z, vertexColor.Z),
                    Mul(detail.W, vertexColor.W));
            }
            else if ((blender.Flags & DetailMaskFlag) != 0)
            {
                m = Mul(m, detail.X);
            }

            var selected = Component(v, blender.VertexChannel & 3);
            var usesVertexColor = (blender.Flags & VertexColorFlag) != 0;
            var k = usesVertexColor ? Mul(selected, m) : m;
            var h = usesVertexColor ? selected : 0.5f;
            var op = blender.Operator;
            var p = blender.Position;
            var c = blender.Contrast;
            if ((blender.Channels & ColorChannel) != 0)
            {
                color = new Vector3(
                    BlendScalar(op, ScalarChannel.Color, color.X, layer.Color.X, m, k, h, p, c),
                    BlendScalar(op, ScalarChannel.Color, color.Y, layer.Color.Y, m, k, h, p, c),
                    BlendScalar(op, ScalarChannel.Color, color.Z, layer.Color.Z, m, k, h, p, c));
            }

            if ((blender.Channels & NormalChannel) != 0)
            {
                normal = BlendNormal(
                    op, (blender.Channels & ReorientedNormalBit) != 0, normal, layer.Normal, m, k, h, p, c);
            }

            if ((blender.Channels & RoughnessChannel) != 0)
            {
                roughness = BlendScalar(op, ScalarChannel.Roughness, roughness, layer.Roughness, m, k, h, p, c);
            }

            if ((blender.Channels & MetalnessChannel) != 0)
            {
                metalness = BlendScalar(op, ScalarChannel.Metalness, metalness, layer.Metalness, m, k, h, p, c);
            }

            if ((blender.Channels & OcclusionChannel) != 0)
            {
                occlusion = BlendScalar(op, ScalarChannel.Occlusion, occlusion, layer.Occlusion, m, k, h, p, c);
            }
        }

        return new StarfieldMergeResult(color, normal, roughness, metalness, occlusion);
    }

    /// <summary>
    ///     The engine's form (C3): blender entries in a buffer, an explicit slot array and the layer-keyed vertex-color
    ///     channel word. The blender for layer i is entry <paramref name="slots" />[i - 1] (CommonMaterialEntry
    ///     +224 + 4 (i - 1)); the channel layer i selects is (<paramref name="vertexChannelBits" /> &gt;&gt; 2 (i - 1))
    ///     &amp; 3 (CommonMaterialEntry +212), whichever entry the slot names. A slot outside the buffer skips that layer.
    /// </summary>
    /// <param name="layers">Layer 0 is the base; a layer past the span reads zeros.</param>
    /// <param name="entries">The blender entries; their own <see cref="StarfieldMergeBlenderInput.VertexChannel" /> is ignored.</param>
    /// <param name="slots">Entry index for each layer i >= 1, in layer order.</param>
    /// <param name="vertexChannelBits">The +212 word: two bits per layer, layer 1 in bits 0 and 1.</param>
    /// <param name="count">The stored layer count.</param>
    /// <param name="vertexColor">The vertex color.</param>
    /// <param name="detail">The detail mask sample.</param>
    /// <param name="cap">The layer cap.</param>
    internal static StarfieldMergeResult MergeWithSlots(
        ReadOnlySpan<StarfieldMergeLayerInput> layers,
        ReadOnlySpan<StarfieldMergeBlenderInput> entries,
        ReadOnlySpan<int> slots,
        uint vertexChannelBits,
        int count,
        Vector4 vertexColor,
        Vector4 detail,
        int cap = OpaqueLayerCap)
    {
        var assigned = new StarfieldMergeBlenderInput?[slots.Length];
        for (var i = 0; i < slots.Length; i++)
        {
            if ((uint)slots[i] >= (uint)entries.Length)
            {
                continue;
            }

            // Slot 16 and later mix no layer (n is at most 15); keep the shift inside the 32-bit word.
            var channel = i < 16 ? (int)((vertexChannelBits >> (2 * i)) & 3u) : 0;
            assigned[i] = entries[slots[i]] with { VertexChannel = channel };
        }

        return Merge(layers, assigned, count, vertexColor, detail, cap);
    }

    /// <summary>saturate as the shader computes it: NaN gives 0.</summary>
    internal static float Saturate(float x)
    {
        if (float.IsNaN(x) || x < 0f)
        {
            return 0f;
        }

        return x > 1f ? 1f : x;
    }

    private static float BlendScalar(
        StarfieldMergeOperator op, ScalarChannel channel, float b, float l, float m, float k, float h, float p,
        float c)
    {
        switch (op)
        {
            case StarfieldMergeOperator.Linear:
                return Lerp(b, l, Saturate(k));
            case StarfieldMergeOperator.Additive:
                return Add(Mul(l, k), b);
            case StarfieldMergeOperator.PositionContrast:
                return Lerp(b, l, PositionContrastFactor(m, h, p, c));
            case StarfieldMergeOperator.CharacterCombine:
                return channel switch
                {
                    ScalarChannel.Metalness => LinearLight(b, l, k),
                    ScalarChannel.Occlusion => MultiplyBlend(b, l, k),
                    _ => Overlay(b, l, k)
                };
            case StarfieldMergeOperator.Skin:
                return channel == ScalarChannel.Occlusion ? MultiplyBlend(b, l, k) : b;
            case StarfieldMergeOperator.Multiply:
                return MultiplyBlend(b, l, k);
            case StarfieldMergeOperator.Overlay:
                return Overlay(b, l, k);
            case StarfieldMergeOperator.LinearLight:
                return LinearLight(b, l, k);
            default:
                return b;
        }
    }

    private static Vector2 BlendNormal(
        StarfieldMergeOperator op, bool reoriented, Vector2 b, Vector2 l, float m, float k, float h, float p,
        float c)
    {
        switch (op)
        {
            case StarfieldMergeOperator.Additive:
            case StarfieldMergeOperator.CharacterCombine:
            case StarfieldMergeOperator.Skin:
                return Reoriented(b, l, k);
            case StarfieldMergeOperator.Linear:
                if (reoriented)
                {
                    return Reoriented(b, l, k);
                }

                var weight = Saturate(k);
                return new Vector2(Lerp(b.X, l.X, weight), Lerp(b.Y, l.Y, weight));
            case StarfieldMergeOperator.PositionContrast:
                var factor = PositionContrastFactor(m, h, p, c);
                return reoriented
                    ? Reoriented(b, l, factor)
                    : new Vector2(Lerp(b.X, l.X, factor), Lerp(b.Y, l.Y, factor));
            case StarfieldMergeOperator.Multiply:
                return new Vector2(MultiplyBlend(b.X, l.X, k), MultiplyBlend(b.Y, l.Y, k));
            case StarfieldMergeOperator.Overlay:
                return new Vector2(Overlay(b.X, l.X, k), Overlay(b.Y, l.Y, k));
            case StarfieldMergeOperator.LinearLight:
                return new Vector2(LinearLight(b.X, l.X, k), LinearLight(b.Y, l.Y, k));
            default:
                return b;
        }
    }

    private static float Component(Vector4 value, int index)
    {
        return index switch
        {
            0 => value.X,
            1 => value.Y,
            2 => value.Z,
            _ => value.W
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Mul(float a, float b)
    {
        return (float)(a * b);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Add(float a, float b)
    {
        return (float)(a + b);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Sub(float a, float b)
    {
        return (float)(a - b);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Div(float a, float b)
    {
        return (float)(a / b);
    }

    private static float Rsqrt(float x)
    {
        return Div(1f, MathF.Sqrt(x));
    }

    private enum ScalarChannel : byte
    {
        Color,
        Roughness,
        Metalness,
        Occlusion
    }
}
