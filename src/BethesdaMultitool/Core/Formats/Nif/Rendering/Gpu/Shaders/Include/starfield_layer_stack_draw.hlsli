// Starfield CE2 layered materials, the draw (SF-LAYERS Part B, N4): the record of one drawn stack, the pure evaluation
// of its layers in linear light and the sampling wrapper the Starfield diffuse-lit reference family calls.
//
// The record is BMT's own layout, not the engine's: StarfieldLayerStackRecordGpu (448 bytes) in
// Core/Formats/Nif/Rendering/D3D12/StarfieldLayerStackBinding12.cs, written by StarfieldLayerStackRecordTable.WriteRecord
// and bound at root slot 13 (t11, space0). Record 0 is a zero record; the slot is bound every frame (to the frame
// constants, with every index 0, when the ring cannot hold the zero record); a draw passes its own index (1 or more)
// and never 0.
//
// Layer flags: bit 0 Lerp tint (B10), bit 1 vertex tint (C11), bit 2 clamp (B15, s6), bits 4..5 the normal decode mode
// (0 rgb x 2 - 1, 1 BC5 UNORM rg x 2 - 1, 2 BC5 SNORM rg; z dropped, B9), bit 6 a sampled normal, bit 7 color constant
// (colorIndex holds the RGBA8 texel, B16), bit 8 normal constant (normalIndex holds the two SNORM bytes), bit 9 the
// sampled color file is stored sRGB (B23; read only when bit 7 is clear), bit 10 the layer samples UV channel Two
// (part-b2). Blender word: bits 0..1 the vertex channel, bit 2 clamp, bit 3 mask constant (maskIndex holds the RGBA8
// texel; the mask reads its byte 0, B8), bit 4 the sampled mask file is stored sRGB (read only when bit 3 is clear),
// bit 5 the mask samples UV channel Two (part-b2).
//
// Color space (B23): colors are decoded from stored sRGB with the exact piecewise function after filtering (SA-B18),
// tinted and merged in linear light, and the merged color is re-encoded into BMT's gamma-encoded scene before the
// light. Normals are never decoded. The loaded-texture view is Inferred.
//
// The evaluation half (the record, SfEvaluateStack, the conversions) declares no resource and compiles in a compute
// probe that defines SF_LAYER_STACK_DRAW_EVALUATE_ONLY (StarfieldLayerStackDrawWarpTests runs it on WARP against the
// CPU statement). The sampling half needs the pixel shader's textures[], sDiffuse, sNormalMap and sClampUV
// (reference.frag.hlsl declares them before it includes this file) and implicit derivatives.
#ifndef STARFIELD_LAYER_STACK_DRAW_HLSLI
#define STARFIELD_LAYER_STACK_DRAW_HLSLI

#include "starfield_layer_stack.hlsli"

struct SfStackLayerGpu
{
    uint colorIndex;
    uint normalIndex;
    uint flags;
    float normalIntensity;
    float4 tint;
    float4 uvTransform;
};

struct SfStackBlenderGpu
{
    uint op;
    uint flags;
    uint maskIndex;
    float intensity;
    uint channels;
    float position;
    float contrast;
    uint word;
    float4 maskUvTransform;
};

struct SfStackRecordGpu
{
    uint count;
    uint pad0;
    uint pad1;
    uint pad2;
    SfStackLayerGpu layers[SF_LAYER_STACK_LAYERS];
    SfStackBlenderGpu blenders[SF_LAYER_STACK_BLENDERS];
};

// The merged albedo (linear out of SfEvaluateStack, re-encoded out of SfSampleStack) and the merged tangent-space
// normal with its z rebuilt (B12). Nothing else: the +8 / +12 / +16 channels are not drawn (SA-B22).
struct SfStackResult
{
    float3 albedo;
    float3 normal;
};

// B23 decode: c <= 0.04045: c / 12.92; else ((c + 0.055) / 1.055)^2.4.
float3 SfSrgbToLinear(float3 c)
{
    precise float3 low = c / 12.92;
    precise float3 high = pow((c + 0.055) / 1.055, 2.4);
    return float3(
        c.x <= 0.04045 ? low.x : high.x,
        c.y <= 0.04045 ? low.y : high.y,
        c.z <= 0.04045 ? low.z : high.z);
}

// B23 re-encode: l <= 0.0031308: 12.92 l; else 1.055 l^(1 / 2.4) - 0.055.
float3 SfLinearToSrgb(float3 l)
{
    precise float3 low = 12.92 * l;
    precise float3 high = 1.055 * pow(l, 1.0 / 2.4) - 0.055;
    return float3(
        l.x <= 0.0031308 ? low.x : high.x,
        l.y <= 0.0031308 ? low.y : high.y,
        l.z <= 0.0031308 ? low.z : high.z);
}

// B16: a color constant is the texel's stored sRGB bytes (R in the low byte) / 255, decoded like a sample.
float3 SfConstantColor(uint rgba8)
{
    precise float3 stored = float3(rgba8 & 255u, (rgba8 >> 8u) & 255u, (rgba8 >> 16u) & 255u) / 255.0;
    return SfSrgbToLinear(stored);
}

// B16: a normal constant is two SNORM bytes (x byte 0, y byte 1), each signed byte / 127 clamped to -1.
float2 SfConstantNormal(uint snorm2)
{
    int x = ((int)(snorm2 << 24u)) >> 24;
    int y = ((int)(snorm2 << 16u)) >> 24;
    precise float2 n = float2(x, y) / 127.0;
    return max(n, float2(-1.0, -1.0));
}

// B10: Multiply tint.rgb x texel; Lerp tint.a x (tint.rgb - texel) + texel (each step rounded, the FMad unfused).
float3 SfApplyLayerTint(float3 texel, float4 tint, bool lerp)
{
    if (lerp)
    {
        precise float3 lerped = tint.a * (tint.rgb - texel) + texel;
        return lerped;
    }

    precise float3 multiplied = tint.rgb * texel;
    return multiplied;
}

// B9: a constant normal is its xy as is; a sampled normal is decoded by its mode (2: BC5 SNORM rg; 1: BC5 UNORM
// rg x 2 - 1; 0: rgb x 2 - 1 with z dropped); a layer with neither is flat (0, 0).
float2 SfDecodeLayerNormal(uint flags, float4 n)
{
    if ((flags & 256u) != 0u)
    {
        return n.xy;
    }

    if ((flags & 64u) == 0u)
    {
        return float2(0.0, 0.0);
    }

    if (((flags >> 4u) & 3u) == 2u)
    {
        return n.xy;
    }

    precise float2 signedNormal = n.xy * 2.0 - 1.0;
    return signedNormal;
}

// Pure: colors[i] is layer i's color in linear light (a decoded sample or SfConstantColor), normals[i] its normal
// sample (or SfConstantNormal in xy under flags bit 8), masks[j] blender j's mask value (its decoded red sample or its
// constant's byte 0 / 255), vc the vertex color as the shader receives it. B10's tint, B9 and B11's normal, B7's merge
// through Part A's SfMergeLayers (detail (1, 1, 1, 1), B18; scalar channels 0, SA-B22) and B12's z. The albedo stays
// linear.
SfStackResult SfEvaluateStack(SfStackRecordGpu r, float4 colors[5], float4 normals[5], float masks[4], float4 vc)
{
    SfLayerInput layers[SF_LAYER_STACK_LAYERS];
    [unroll]
    for (uint l = 0u; l < (uint)SF_LAYER_STACK_LAYERS; ++l)
    {
        SfStackLayerGpu layer = r.layers[l];
        float4 tint = layer.tint;
        if ((layer.flags & 2u) != 0u)
        {
            tint = float4(SfDecodeVertexTint(vc.x), SfDecodeVertexTint(vc.y), SfDecodeVertexTint(vc.z), vc.w);
        }

        layers[l].color = SfApplyLayerTint(colors[l].rgb, tint, (layer.flags & 1u) != 0u);
        precise float2 scaledNormal = SfDecodeLayerNormal(layer.flags, normals[l]) * layer.normalIntensity;
        layers[l].normal = scaledNormal;
        layers[l].roughness = 0.0;
        layers[l].metalness = 0.0;
        layers[l].occlusion = 0.0;
    }

    SfBlenderInput blenders[SF_LAYER_STACK_BLENDERS];
    [unroll]
    for (uint b = 0u; b < (uint)SF_LAYER_STACK_BLENDERS; ++b)
    {
        blenders[b].op = r.blenders[b].op;
        blenders[b].flags = r.blenders[b].flags;
        blenders[b].mask = masks[b];
        blenders[b].intensity = r.blenders[b].intensity;
        blenders[b].channels = r.blenders[b].channels;
        blenders[b].position = r.blenders[b].position;
        blenders[b].contrast = r.blenders[b].contrast;
        blenders[b].vertexChannel = r.blenders[b].word & 3u;
    }

    SfMergeResult merged = SfMergeLayers(layers, blenders, r.count, vc, float4(1.0, 1.0, 1.0, 1.0));
    SfStackResult result;
    result.albedo = merged.color;
    result.normal = float3(merged.normal, SfReconstructNormalZ(merged.normal));
    return result;
}

// UV channel Two (stream type 3, SF-MESH-STREAMS): rule u admits it only on a mesh without the second set, whose
// stream the game fills with its default (0, 1) at every vertex. The coordinate is then constant over the draw
// and its derivatives are zero. When BMT carries the set (S5), this reads TEXCOORD0.zw instead.
float2 SfStackCoordinate(float2 uv, float4 t, bool samplesSecondUv)
{
    precise float2 source = samplesSecondUv ? float2(0.0, 1.0) : uv;
    precise float2 placed = source * t.xy + t.zw;
    return placed;
}

#ifndef SF_LAYER_STACK_DRAW_EVALUATE_ONLY
StructuredBuffer<SfStackRecordGpu> uStarfieldLayerStacks : register(t11, space0);

// B15: Clamp samples with s6 (clamp U and V); Wrap and Border with the wrap samplers (s0 color and mask, s1 normal).
float4 SfSampleLayerColor(uint slot, float2 uv, bool clamp)
{
    if (clamp)
    {
        return textures[NonUniformResourceIndex(slot)].Sample(sClampUV, uv);
    }

    return textures[NonUniformResourceIndex(slot)].Sample(sDiffuse, uv);
}

float4 SfSampleLayerNormal(uint slot, float2 uv, bool clamp)
{
    if (clamp)
    {
        return textures[NonUniformResourceIndex(slot)].Sample(sClampUV, uv);
    }

    return textures[NonUniformResourceIndex(slot)].Sample(sNormalMap, uv);
}

// The draw: record index (never 0), the raw mesh UV0 and the vertex color. Every layer, layer 0 included, samples at
// its own record transform uv x t.xy + t.zw (B14) with the sampler its clamp bit selects; every mask at its blender's
// transform. The cut-out sample before this call keeps today's raw UV0 (B12). The returned albedo is re-encoded.
SfStackResult SfSampleStack(uint index, float2 uv, float4 vc)
{
    SfStackRecordGpu r = uStarfieldLayerStacks[index];
    uint count = min(r.count, (uint)SF_LAYER_STACK_LAYERS);
    float4 colors[SF_LAYER_STACK_LAYERS];
    float4 normals[SF_LAYER_STACK_LAYERS];
    float masks[SF_LAYER_STACK_BLENDERS];
    [unroll]
    for (uint z = 0u; z < (uint)SF_LAYER_STACK_LAYERS; ++z)
    {
        colors[z] = float4(0.0, 0.0, 0.0, 0.0);
        normals[z] = float4(0.0, 0.0, 0.0, 0.0);
    }

    [unroll]
    for (uint w = 0u; w < (uint)SF_LAYER_STACK_BLENDERS; ++w)
    {
        masks[w] = 0.0;
    }

    // [unroll(5)] bounds the data-dependent count so the gradient samples inside the loop compile (FXC unrolls to
    // five guarded copies instead of refusing a gradient in a loop of unknown length).
    [unroll(SF_LAYER_STACK_LAYERS)]
    for (uint i = 0u; i < count; ++i)
    {
        float2 layerUv = SfStackCoordinate(uv, r.layers[i].uvTransform, (r.layers[i].flags & 1024u) != 0u);
        bool clamp = (r.layers[i].flags & 4u) != 0u;
        if ((r.layers[i].flags & 128u) != 0u)
        {
            colors[i] = float4(SfConstantColor(r.layers[i].colorIndex), 1.0);
        }
        else
        {
            float4 colorSample = SfSampleLayerColor(r.layers[i].colorIndex, layerUv, clamp);
            float3 linearColor = (r.layers[i].flags & 512u) != 0u ? SfSrgbToLinear(colorSample.rgb) : colorSample.rgb;
            colors[i] = float4(linearColor, colorSample.a);
        }

        if ((r.layers[i].flags & 256u) != 0u)
        {
            normals[i] = float4(SfConstantNormal(r.layers[i].normalIndex), 0.0, 0.0);
        }
        else if ((r.layers[i].flags & 64u) != 0u)
        {
            normals[i] = SfSampleLayerNormal(r.layers[i].normalIndex, layerUv, clamp);
        }
    }

    [unroll(SF_LAYER_STACK_BLENDERS)]
    for (uint j = 0u; j + 1u < count; ++j)
    {
        if ((r.blenders[j].word & 8u) != 0u)
        {
            masks[j] = (float)(r.blenders[j].maskIndex & 255u) / 255.0;
        }
        else
        {
            float2 maskUv = SfStackCoordinate(uv, r.blenders[j].maskUvTransform, (r.blenders[j].word & 32u) != 0u);
            float maskRed = SfSampleLayerColor(r.blenders[j].maskIndex, maskUv, (r.blenders[j].word & 4u) != 0u).r;
            masks[j] = (r.blenders[j].word & 16u) != 0u ? SfSrgbToLinear(maskRed.xxx).x : maskRed;
        }
    }

    SfStackResult result = SfEvaluateStack(r, colors, normals, masks, vc);
    // Stated approximation: the merged linear albedo is re-encoded and lit UNCLAMPED. An Additive merge, or a
    // LinearLight or Multiply intensity above 1, can leave [0, 1] (above white, or negative through the low arm). The
    // game writes the merge to its G-buffer, whose format and clamp are not read (Open); no clamp is assumed here.
    result.albedo = SfLinearToSrgb(result.albedo);
    return result;
}
#endif

#endif
