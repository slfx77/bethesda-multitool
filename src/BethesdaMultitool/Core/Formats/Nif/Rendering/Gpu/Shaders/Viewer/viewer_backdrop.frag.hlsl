// Viewer background (Settings, Viewer background, the image kind). Samples the person's picture over the fill crop
// (ViewerBackdropImageRules.FillCrop: fill the view, centered, cropped) through the linear clamp sampler (s2) and
// writes, opaque, the texel itself: every standalone scene ends with the plain clamp (BethesdaViewerDisplayTransformPolicy,
// tonemap.frag.hlsl mode 0), which shows it unchanged, so the picture shows as its own sRGB value. The texture is
// R8G8B8A8_UNorm (not sRGB), so a texel is the file's display byte over 255. Its alpha is ignored. Same bindless table
// (t0, space1) the sky billboards sample.

Texture2D    textures[] : register(t0, space1);
SamplerState sClamp     : register(s2);

cbuffer Backdrop : register(b0)
{
    float4 uCrop;      // u0, v0, u1, v1
    uint4  uTexIndex;  // x = bindless texture index (a real uint, never float-packed); y, z, w unused
};

struct PSInput
{
    float4 Position : SV_Position;
    float2 vUv      : TEXCOORD0;
};

float4 main(PSInput input) : SV_Target
{
    float2 uv = lerp(uCrop.xy, uCrop.zw, input.vUv);
    float3 display = textures[uTexIndex.x].Sample(sClamp, uv).rgb;
    return float4(display, 1.0);
}
