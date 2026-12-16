#include "level_vanburen.hlsli"

Texture2D uTexture : register(t0);      // stored bytes, not decoded; white for a surface without one
Texture2D uLightMap : register(t1);     // likewise
SamplerState uTextureSampler : register(s0);
SamplerState uLightMapSampler : register(s1);

// The stored alphas are bytes: what is nearer to 255 than to 254 is opaque.
static const float OpaqueAlpha = 509.0 / 510.0;

float SurfaceAlpha(LevelVertex input, float textureAlpha)
{
    float alpha = input.vColor.a * ((uDrawFlags & VB_TEXTURE_ALPHA) != 0u ? textureAlpha : 1.0);
    return alpha >= OpaqueAlpha ? 1.0 : alpha;
}

// Drops the pixels that the surface's kind and the pass leave out.
void Test(float alpha)
{
    if ((uDrawFlags & VB_ALPHA_TEST) != 0u) clip(alpha > uAlphaCutoff ? 1.0 : -1.0);
    if ((uDrawFlags & VB_BLENDED) != 0u) clip(alpha > 0.0 ? 1.0 : -1.0);
    if ((uDrawFlags & VB_OPAQUE_PART) != 0u) clip(alpha >= 1.0 ? 1.0 : -1.0);
    if ((uDrawFlags & VB_SOFT_PART) != 0u) clip(alpha < 1.0 ? 1.0 : -1.0);
}

float3 DisplayToLinear(float3 value)
{
    return float3(
        value.r <= 0.04045 ? value.r / 12.92 : pow((value.r + 0.055) / 1.055, 2.4),
        value.g <= 0.04045 ? value.g / 12.92 : pow((value.g + 0.055) / 1.055, 2.4),
        value.b <= 0.04045 ? value.b / 12.92 : pow((value.b + 0.055) / 1.055, 2.4));
}

float4 main(LevelVertex input) : SV_Target0
{
    float4 texel = uTexture.Sample(uTextureSampler, input.vTexture);
    float3 light = uLightMap.Sample(uLightMapSampler, input.vLight).rgb;
    float alpha = SurfaceAlpha(input, texel.a);
    Test(alpha);
    float3 color = saturate(uColorScale * texel.rgb * light * input.vColor.rgb);
    return float4(DisplayToLinear(color), (uDrawFlags & VB_BLENDED) != 0u ? alpha : 1.0);
}

// Which draw and triangle a pixel shows, for a click. A see-through pixel counts like an opaque one.
uint4 mainInspection(LevelVertex input, uint primitiveId : SV_PrimitiveID, bool front : SV_IsFrontFace) : SV_Target0
{
    float alpha = SurfaceAlpha(input, uTexture.Sample(uTextureSampler, input.vTexture).a);
    Test(alpha);
    if ((uDrawFlags & VB_FRONT_ONLY) != 0u) clip(front ? 1.0 : -1.0);
    if ((uDrawFlags & VB_BACK_ONLY) != 0u) clip(front ? -1.0 : 1.0);
    uint depth = asuint(input.Position.z);
    return uint4(uInstanceWord, primitiveId + 1u, depth, depth);
}
