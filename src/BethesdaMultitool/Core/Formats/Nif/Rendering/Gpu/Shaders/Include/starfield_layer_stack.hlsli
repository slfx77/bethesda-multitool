// Starfield CE2 layered materials: the layered shader's MergeMaterialLayers (SF-LAYERS; read from the retail
// "Starfield - Shaders.ba2" shaderspc_dx12_105.fxp, LayeredMaterial-MO_GBUFFER- 0x807, and executed by an independent
// DXIL interpreter; docs/formats/starfield-ce2-layered-shading-20261029.md sections 4 to 7).
//
// This header declares no resources: the caller samples every texture (layer maps, blender masks) and passes the
// values in. Every operation follows the listing's operand order, lerp(b, l, k) is written k * (l - b) + b as its
// FMad, and every intermediate is `precise` so the compiler does not contract a multiply and an add into one mad.
// The CPU statement it is tested against is StarfieldLayerMergeRules (Core/Formats/Nif/Materials).
//
// ABI 1: five layers and four blenders (the opaque route's cap, CommonMaterialEntry). blenders[i - 1] mixes layer i;
// op SF_MERGE_OPERATOR_NONE skips it. The +8 / +12 / +16 channels are named metalness / roughness / occlusion here;
// those names are Inferred, the per-slot operators are Read and Emulated.
#ifndef STARFIELD_LAYER_STACK_HLSLI
#define STARFIELD_LAYER_STACK_HLSLI

#define STARFIELD_LAYER_STACK_ABI 1
#define SF_LAYER_STACK_LAYERS 5
#define SF_LAYER_STACK_BLENDERS 4
#define SF_MERGE_OPERATOR_NONE 255u

// Channel bits (MaterialBlenderEntry +20).
#define SF_CHANNEL_COLOR 1u
#define SF_CHANNEL_NORMAL 2u
#define SF_CHANNEL_REORIENTED_NORMAL 4u
#define SF_CHANNEL_METALNESS 8u
#define SF_CHANNEL_ROUGHNESS 16u
#define SF_CHANNEL_OCCLUSION 32u
#define SF_CHANNEL_BLENDED 59u

// Flag bits (MaterialBlenderEntry +0).
#define SF_FLAG_VERTEX_COLOR 1u
#define SF_FLAG_DETAIL_MASK 2u

// Scalar channel kinds for SfBlendScalar.
#define SF_KIND_COLOR 0u
#define SF_KIND_ROUGHNESS 1u
#define SF_KIND_METALNESS 2u
#define SF_KIND_OCCLUSION 3u

struct SfLayerInput
{
    float3 color;      // tinted (R9)
    float2 normal;     // the map's xy times the layer's normal intensity, no z
    float roughness;   // +12
    float metalness;   // +8
    float occlusion;   // +16
};

// One layer's mixing inputs, in layer order: the MaterialBlenderEntry fields the program loads (+0, +4, +8 sampled,
// +12, +20, +24, +28) plus vertexChannel, which is NOT an entry field: the program reads layer i's selector from
// CommonMaterialEntry +212 bits 2 (i - 1), keyed by layer position, so a caller that permutes entries through the
// +224 slot array resolves it per layer (StarfieldLayerMergeRules.MergeWithSlots states that form).
struct SfBlenderInput
{
    uint op;            // +4 mode, or SF_MERGE_OPERATOR_NONE
    uint flags;         // +0
    float mask;         // the mask texture's red sample (0 without a mask)
    float intensity;    // +12
    uint channels;      // +20
    float position;     // +24 (PositionContrast P)
    float contrast;     // +28 (PositionContrast C)
    uint vertexChannel; // the mixed layer's 2-bit vertex-color channel selector (see above)
};

struct SfMergeResult
{
    float3 color;
    float2 normal;
    float roughness;
    float metalness;
    float occlusion;
};

// C6: the PositionContrast factor (constants 0.999 = 0x3F7FBE77 and 0.001 = 0x3A83126F).
float SfPositionContrast(float m, float h, float p, float c)
{
    precise float hi = min(p * 2.0, 1.0);
    precise float lo = min(max((p + -0.5) * 2.0, 0.0), asfloat(0x3F7FBE77u));
    precise float w = max(hi - lo, asfloat(0x3A83126Fu));
    precise float t = min(max(h - lo, 0.0), w) / w;
    precise float m2 = saturate((m + -1.0) + t * 2.0);
    precise float center = w * 0.5 + lo;
    precise float halfWidth = (c * 0.5) * w;
    precise float hi2 = min(max(center + halfWidth, asfloat(0x3A83126Fu)), 1.0);
    precise float lo2 = min(max(center - halfWidth, 0.0), asfloat(0x3F7FBE77u));
    precise float w2 = max(hi2 - lo2, asfloat(0x3A83126Fu));
    precise float f = min(max(m2 - lo2, 0.0), w2) / w2;
    return f;
}

float SfLerp(float b, float l, float k)
{
    precise float r = k * (l - b) + b;
    return r;
}

float SfMultiply(float b, float l, float k)
{
    precise float r = ((l + -1.0) * k + 1.0) * b;
    return r;
}

float SfOverlay(float b, float l, float k)
{
    precise float r = saturate((b * 2.0) * (k * (l + -0.5) + 0.5));
    return r;
}

float SfLinearLight(float b, float l, float k)
{
    precise float s = l < 0.5 ? b + -1.0 : b;
    precise float r = (saturate(s + l) - b) * k + b;
    return r;
}

// The reoriented normal blend: each z rebuilt from xy; t = (b.xy, b.z + 1), u = (-l.xy, l.z);
// r = t (t . u) / t.z - u, normalized; then normalize(lerp(b, r, w)), xy kept.
float2 SfReoriented(float2 b, float2 l, float w)
{
    precise float bz = sqrt(1.0 - saturate(b.x * b.x + b.y * b.y));
    precise float lz = sqrt(1.0 - saturate(l.x * l.x + l.y * l.y));
    precise float tz = bz + 1.0;
    precise float d = (b.x * -l.x + b.y * -l.y) + tz * lz;
    precise float q = d / tz;
    precise float rx = q * b.x + l.x;
    precise float ry = q * b.y + l.y;
    precise float rz = q * tz - lz;
    precise float s = 1.0 / sqrt((rx * rx + ry * ry) + rz * rz);
    precise float nx = rx * s;
    precise float ny = ry * s;
    precise float nz = rz * s;
    precise float ox = (nx - b.x) * w + b.x;
    precise float oy = (ny - b.y) * w + b.y;
    precise float oz = (nz - bz) * w + bz;
    precise float s2 = 1.0 / sqrt((ox * ox + oy * oy) + oz * oz);
    precise float2 r = float2(ox * s2, oy * s2);
    return r;
}

// C11: a vertex color used as a layer tint: ((((a x + b) x + c) x + d) x + e) x + f times min(1, 99,999.99 x),
// with the listing's exact float32 constants (not float32 of the rounded decimals).
float SfDecodeVertexTint(float x)
{
    precise float v = x * asfloat(0x3DA0AFC8u) + asfloat(0xBE93EEBDu);
    v = v * x + asfloat(0x3F27E468u);
    v = v * x + asfloat(0x3F054C1Eu);
    v = v * x + asfloat(0x3D080968u);
    v = v * x + asfloat(0x3A62EED3u);
    precise float r = min(1.0, x * asfloat(0x47C34FFFu)) * v;
    return r;
}

// Designer-Read, not verified: the normal's z after the loop.
float SfReconstructNormalZ(float2 n)
{
    precise float z = sqrt(1.0 - saturate(n.x * n.x + n.y * n.y));
    return z;
}

float SfBlendScalar(uint op, uint kind, float b, float l, float m, float k, float h, float p, float c)
{
    if (op == 1u)
    {
        return SfLerp(b, l, saturate(k));
    }

    if (op == 2u)
    {
        precise float added = l * k + b;
        return added;
    }

    if (op == 3u)
    {
        return SfLerp(b, l, SfPositionContrast(m, h, p, c));
    }

    if (op == 4u)
    {
        if (kind == SF_KIND_METALNESS)
        {
            return SfLinearLight(b, l, k);
        }

        if (kind == SF_KIND_OCCLUSION)
        {
            return SfMultiply(b, l, k);
        }

        return SfOverlay(b, l, k);
    }

    if (op == 5u)
    {
        return kind == SF_KIND_OCCLUSION ? SfMultiply(b, l, k) : b;
    }

    if (op == 6u)
    {
        return SfMultiply(b, l, k);
    }

    if (op == 7u)
    {
        return SfOverlay(b, l, k);
    }

    if (op == 8u)
    {
        return SfLinearLight(b, l, k);
    }

    return b;
}

float2 SfBlendNormal(uint op, bool reoriented, float2 b, float2 l, float m, float k, float h, float p, float c)
{
    if (op == 2u || op == 4u || op == 5u)
    {
        return SfReoriented(b, l, k);
    }

    if (op == 1u)
    {
        if (reoriented)
        {
            return SfReoriented(b, l, k);
        }

        float weight = saturate(k);
        return float2(SfLerp(b.x, l.x, weight), SfLerp(b.y, l.y, weight));
    }

    if (op == 3u)
    {
        float factor = SfPositionContrast(m, h, p, c);
        if (reoriented)
        {
            return SfReoriented(b, l, factor);
        }

        return float2(SfLerp(b.x, l.x, factor), SfLerp(b.y, l.y, factor));
    }

    if (op == 6u)
    {
        return float2(SfMultiply(b.x, l.x, k), SfMultiply(b.y, l.y, k));
    }

    if (op == 7u)
    {
        return float2(SfOverlay(b.x, l.x, k), SfOverlay(b.y, l.y, k));
    }

    if (op == 8u)
    {
        return float2(SfLinearLight(b.x, l.x, k), SfLinearLight(b.y, l.y, k));
    }

    return b;
}

void SfApplyBlender(inout SfMergeResult r, SfLayerInput l, SfBlenderInput bl, float4 vc, float4 detail)
{
    if (bl.op == SF_MERGE_OPERATOR_NONE || (bl.channels & SF_CHANNEL_BLENDED) == 0u)
    {
        return;
    }

    precise float m = bl.mask * bl.intensity;
    precise float4 v = vc;
    if ((bl.flags & (SF_FLAG_VERTEX_COLOR | SF_FLAG_DETAIL_MASK)) == (SF_FLAG_VERTEX_COLOR | SF_FLAG_DETAIL_MASK))
    {
        v = detail * vc;
    }
    else if ((bl.flags & SF_FLAG_DETAIL_MASK) != 0u)
    {
        m = m * detail.x;
    }

    uint channel = bl.vertexChannel & 3u;
    float selected = channel == 0u ? v.x : (channel == 1u ? v.y : (channel == 2u ? v.z : v.w));
    bool usesVertexColor = (bl.flags & SF_FLAG_VERTEX_COLOR) != 0u;
    precise float k = usesVertexColor ? selected * m : m;
    float h = usesVertexColor ? selected : 0.5;

    if ((bl.channels & SF_CHANNEL_COLOR) != 0u)
    {
        r.color = float3(
            SfBlendScalar(bl.op, SF_KIND_COLOR, r.color.x, l.color.x, m, k, h, bl.position, bl.contrast),
            SfBlendScalar(bl.op, SF_KIND_COLOR, r.color.y, l.color.y, m, k, h, bl.position, bl.contrast),
            SfBlendScalar(bl.op, SF_KIND_COLOR, r.color.z, l.color.z, m, k, h, bl.position, bl.contrast));
    }

    if ((bl.channels & SF_CHANNEL_NORMAL) != 0u)
    {
        r.normal = SfBlendNormal(bl.op, (bl.channels & SF_CHANNEL_REORIENTED_NORMAL) != 0u, r.normal, l.normal,
            m, k, h, bl.position, bl.contrast);
    }

    if ((bl.channels & SF_CHANNEL_ROUGHNESS) != 0u)
    {
        r.roughness = SfBlendScalar(bl.op, SF_KIND_ROUGHNESS, r.roughness, l.roughness, m, k, h, bl.position,
            bl.contrast);
    }

    if ((bl.channels & SF_CHANNEL_METALNESS) != 0u)
    {
        r.metalness = SfBlendScalar(bl.op, SF_KIND_METALNESS, r.metalness, l.metalness, m, k, h, bl.position,
            bl.contrast);
    }

    if ((bl.channels & SF_CHANNEL_OCCLUSION) != 0u)
    {
        r.occlusion = SfBlendScalar(bl.op, SF_KIND_OCCLUSION, r.occlusion, l.occlusion, m, k, h, bl.position,
            bl.contrast);
    }
}

// C3: n = min(count & 15, 5); layer 0 is the base; for i = 1 .. n - 1 the blender assigned to layer i mixes it.
// detail is the detail mask sample (BMT has none: pass float4(1, 1, 1, 1)).
SfMergeResult SfMergeLayers(SfLayerInput layers[SF_LAYER_STACK_LAYERS], SfBlenderInput blenders[SF_LAYER_STACK_BLENDERS],
    uint count, float4 vc, float4 detail)
{
    SfMergeResult r;
    r.color = layers[0].color;
    r.normal = layers[0].normal;
    r.roughness = layers[0].roughness;
    r.metalness = layers[0].metalness;
    r.occlusion = layers[0].occlusion;
    uint n = min(count & 15u, (uint)SF_LAYER_STACK_LAYERS);
    [unroll]
    for (uint i = 1u; i < (uint)SF_LAYER_STACK_LAYERS; ++i)
    {
        if (i < n)
        {
            SfApplyBlender(r, layers[i], blenders[i - 1u], vc, detail);
        }
    }

    return r;
}

#endif
