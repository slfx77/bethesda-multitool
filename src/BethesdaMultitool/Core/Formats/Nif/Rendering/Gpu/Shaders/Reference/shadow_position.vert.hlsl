// Sun-shadow depth replay for static opaque casters: position in, SV_Position out.
//
// reference_instanced.vert.hlsl (SHADOW_CARD_LIGHT_FACING) is the general shadow vertex shader. It fetches every
// vertex attribute and writes about twenty interpolants that a depth-only pass never reads. This shader serves only
// the casters for which that shader computes nothing but the plain transform: opaque (no pixel shader), static
// (no leaf card, SpeedTree, tall-grass or spline wind, skin or animation), and with a texture-state y of zero,
// which keeps it out of the SpeedTree branch decode that also runs for the Starfield and Skyrim hair tags. For
// them the position below is the same expression the general shader evaluates:
//   worldPos = mul(world, float4(aPosition, 1)); worldPos.w = 1; Position = mul(uViewProj, worldPos).
//
// The constant buffers repeat the general shader's leading members so every offset this shader reads is the same:
// uViewProj at 0 of b0, uInstanceBase at 64 of b1. The input layout has the one position element at offset 0 of the
// shared vertex stride.

cbuffer PerFrame : register(b0)
{
    float4x4 uViewProj;
};

cbuffer InstanceDraw : register(b1)
{
    float4 uAlphaState;
    float4 uRenderState;
    float4 uTextureState;
    uint4  uTexIndices;
    uint   uInstanceBase;
};

StructuredBuffer<float4x4> uInstanceWorlds : register(t8);

struct VSInput
{
    float3 aPosition : TEXCOORD0;
};

float4 main(VSInput input, uint instanceId : SV_InstanceID) : SV_Position
{
    float4x4 world = uInstanceWorlds[uInstanceBase + instanceId];
    float4 worldPos = mul(world, float4(input.aPosition, 1.0));
    worldPos.w = 1.0;
    return mul(uViewProj, worldPos);
}
