// The second skin of light over a ghost. The position is computed as in reference.vert.hlsl, so it lies on the body.
#include "body_glow.hlsli"

cbuffer PerFrame : register(b0)
{
    float4x4 uViewProj;
};

struct GlowInput
{
    float3 Position : TEXCOORD0;
    float3 Normal : TEXCOORD1;
    float2 Uv : TEXCOORD2;
    float4 Color : TEXCOORD3;
    float3 Tangent : TEXCOORD4;
    float3 Bitangent : TEXCOORD5;
};

GlowVarying main(GlowInput input)
{
    GlowVarying output;
    float4 world = mul(uGlowWorld, float4(input.Position, 1.0));
    output.Position = mul(uViewProj, world);
    output.World = world.xyz;
    output.Normal = mul((float3x3)uGlowWorld, input.Normal);
    output.Tangent = mul((float3x3)uGlowWorld, input.Tangent);
    output.Bitangent = mul((float3x3)uGlowWorld, input.Bitangent);
    output.Uv = input.Uv;
    return output;
}
