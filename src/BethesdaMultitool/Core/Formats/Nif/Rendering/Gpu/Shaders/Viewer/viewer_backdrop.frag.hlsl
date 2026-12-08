// Viewer background (Settings, Viewer background, the image kind). Samples the person's picture over the fill crop
// (ViewerBackdropImageRules.FillCrop: fill the view, centered, cropped) through the linear clamp sampler (s2) and
// writes, opaque, the scene value the scene's canonical display transform (BethesdaViewerDisplayTransformPolicy) shows
// as the picture's own sRGB value. Under GammaAces (uTexIndex.y = 1) that is the inverse of GammaAces per channel, the
// same expression as BethesdaViewerPresentationPolicy.InverseGammaAces; under the plain clamp of a Fallout 3 or New
// Vegas actor (uTexIndex.y = 0) it is the texel itself, which the clamp (tonemap.frag.hlsl mode 0) shows unchanged.
// The texture is R8G8B8A8_UNorm (not sRGB), so a texel is the file's display byte over 255. Its alpha is ignored. Same
// bindless table (t0, space1) the sky billboards sample.

Texture2D    textures[] : register(t0, space1);
SamplerState sClamp     : register(s2);

cbuffer Backdrop : register(b0)
{
    float4 uCrop;      // u0, v0, u1, v1
    uint4  uTexIndex;  // x = bindless texture index (a real uint, never float-packed); y = 1 inverts GammaAces, 0 not
};

struct PSInput
{
    float4 Position : SV_Position;
    float2 vUv      : TEXCOORD0;
};

// display -> mapped (power 2.2) -> the root, 0 or more, of (2.43 m - 2.51) x^2 + (0.59 m - 0.03) x + 0.14 m = 0
// (the ACES fit solved for x) -> scene (power 1 / 2.2).
float3 InverseGammaAces(float3 display)
{
    float3 m = pow(saturate(display), 2.2);
    float3 a = 2.43 * m - 2.51;
    float3 b = 0.59 * m - 0.03;
    float3 c = 0.14 * m;
    float3 x = (-b - sqrt(max(b * b - 4.0 * a * c, 0.0))) / (2.0 * a);
    return pow(max(x, 0.0), 1.0 / 2.2);
}

float4 main(PSInput input) : SV_Target
{
    float2 uv = lerp(uCrop.xy, uCrop.zw, input.vUv);
    float3 display = textures[uTexIndex.x].Sample(sClamp, uv).rgb;
    return float4(uTexIndex.y != 0u ? InverseGammaAces(display) : display, 1.0);
}
