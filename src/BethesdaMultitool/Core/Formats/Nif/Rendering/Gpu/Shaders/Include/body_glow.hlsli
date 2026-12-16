#ifndef BODY_GLOW_HLSLI
#define BODY_GLOW_HLSLI

// One glow over one part of a ghost. The layout is that of BodyGlowConstants12.
cbuffer GlowDraw : register(b1)
{
    float4x4 uGlowWorld;
    float4 uGlowEdge;      // rgb = color at the outline, a = its opacity now
    float4 uGlowFill;      // rgb = color over the surface, a = its opacity now
    float4 uGlowShape;     // x = height of the feet, y = 1 / height of the person, z = power of the edge, w = strength of the strip
    float4 uGlowUv;        // xy = offset now, zw = scale
    uint4 uGlowTextures;   // x = fill, y = strip, z = the part's normal map, w = the part's own texture
    float4 uGlowOrigin;    // xy = where the person stands, z = alpha test of the part
    uint4 uGlowFlags;      // x = the flags below
    float4 uGlowPadding[5];
};

static const uint GlowHasTexture = 1u;
static const uint GlowColorFromStrip = 2u;
static const uint GlowOpacityFromStrip = 4u;
static const uint GlowAroundBody = 8u;
static const uint GlowIgnoresTextureOpacity = 16u;
static const uint GlowModelSpaceNormals = 32u;
static const uint GlowTestsPartOpacity = 64u;
static const uint GlowTakesPartOpacity = 128u;

struct GlowVarying
{
    float4 Position : SV_Position;
    float3 World : TEXCOORD0;
    float3 Normal : TEXCOORD1;
    float3 Tangent : TEXCOORD2;
    float3 Bitangent : TEXCOORD3;
    float2 Uv : TEXCOORD4;
};

#endif
