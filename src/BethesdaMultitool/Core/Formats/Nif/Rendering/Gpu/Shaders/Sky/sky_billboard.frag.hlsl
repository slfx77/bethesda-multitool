// The profile selects the moon blend and sampled-alpha exponent. Fallout 3 and New Vegas use
// linear texture alpha. Fallout 4's BSSky Texture shader applies pow(alpha, 2.2) before visibility.

Texture2D    textures[] : register(t0, space1);
SamplerState sSky       : register(s0);

cbuffer Billboard : register(b0)
{
    float4x4 uViewProj;
    float4 uCenterDirRadius;
    float4 uRightHalfSize;
    float4 uUpFade;          // w = fade (0..1)
    float4 uCamPos;          // xyz = camera world pos, w = texture alpha exponent
    float4 uTint;            // rgb = tint, a = base alpha
    uint4  uTexIndex;        // x = bindless texture index
};

struct PSInput
{
    float4 Position : SV_Position;
    float2 vUv      : TEXCOORD0;
};

float4 main(PSInput input) : SV_Target
{
    float4 texel = textures[NonUniformResourceIndex(uTexIndex.x)].Sample(sSky, input.vUv);
    float3 rgb = texel.rgb * uTint.rgb;
    float textureAlpha = saturate(texel.a);
    if (uCamPos.w != 1.0)
        textureAlpha = pow(textureAlpha, uCamPos.w);
    float alpha = textureAlpha * uTint.a * uUpFade.w;
    return float4(rgb, alpha);
}
