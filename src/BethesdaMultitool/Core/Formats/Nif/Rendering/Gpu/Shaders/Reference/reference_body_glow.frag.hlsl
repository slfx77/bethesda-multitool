// The membrane programs of Skyrim's effect shader (pixel programs 0x807A, 0x804A, 0x12807A, 0xA807A and 0x1A807A).
#include "atmosphere.hlsli"
#include "body_glow.hlsli"

Texture2D textures[] : register(t0, space1);
SamplerState sDiffuse : register(s0);
SamplerState sNormalMap : register(s1);
SamplerState sStrip : register(s2);

bool Has(uint flag)
{
    return (uGlowFlags.x & flag) != 0u;
}

float3 SurfaceNormal(GlowVarying input)
{
    float3 normal = input.Normal;
    // Skin has its normals in the space of the model; on everything else the glow ignores the normal map.
    if (Has(GlowModelSpaceNormals))
    {
        float3 map = textures[uGlowTextures.z].Sample(sNormalMap, input.Uv).xzy * 2.0 - 1.0;
        normal = map.x * input.Tangent + map.y * input.Bitangent + map.z * input.Normal;
    }
    return normal * rsqrt(max(dot(normal, normal), 1e-12));
}

float2 FillUv(GlowVarying input)
{
    float2 uv = input.Uv * uGlowUv.zw + uGlowUv.xy;
    if (Has(GlowAroundBody))
    {
        float2 place = input.World.xy - uGlowOrigin.xy;
        float around = abs(atan2(place.x, dot(place, place) > 1e-8 ? place.y : 1.0)) / 3.14159265;
        uv = float2(around * uGlowUv.z + uGlowUv.x, (input.World.z - uGlowShape.x) * uGlowShape.y);
    }
    return uv;
}

float4 main(GlowVarying input) : SV_Target
{
    float partOpacity = 1.0;
    if (Has(GlowTestsPartOpacity | GlowTakesPartOpacity))
    {
        partOpacity = textures[uGlowTextures.w].Sample(sDiffuse, input.Uv).a;
        if (Has(GlowTestsPartOpacity)) clip(partOpacity - uGlowOrigin.z);
        if (!Has(GlowTakesPartOpacity)) partOpacity = 1.0;
    }

    float3 toEye = normalize(uCameraPosFogPower.xyz - input.World);
    float edge = pow(max(saturate(1.0 - dot(SurfaceNormal(input), toEye)), 1e-5), uGlowShape.z);
    float4 rim = uGlowEdge * edge;
    float4 fill = float4(0.0, 0.0, 0.0, 1.0);
    if (Has(GlowHasTexture)) fill = textures[uGlowTextures.x].Sample(sDiffuse, FillUv(input));
    if (Has(GlowIgnoresTextureOpacity)) fill.a = 1.0;

    float fillOpacity = fill.a * uGlowFill.a;
    float opacity = fillOpacity + rim.a;
    if (Has(GlowOpacityFromStrip))
    {
        fillOpacity = uGlowFill.a;
        opacity = textures[uGlowTextures.y].SampleLevel(sStrip, float2(fill.a, uGlowFill.a + rim.a), 0).a;
    }

    float3 color = (fill.rgb + uGlowFill.rgb) * fillOpacity + rim.rgb * rim.a;
    if (Has(GlowColorFromStrip))
    {
        color = textures[uGlowTextures.y].SampleLevel(sStrip, float2(fill.g, uGlowFill.r), 0).rgb * uGlowShape.w;
    }
    return float4(color, saturate(opacity) * partOpacity);
}
