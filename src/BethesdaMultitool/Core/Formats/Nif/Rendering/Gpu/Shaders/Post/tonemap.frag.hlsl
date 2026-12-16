// Tonemap resolve pass. Samples the HDR scene color (R16G16B16A16_FLOAT, values may exceed 1 —
// emissive glow, sun specular) and maps it to the 8-bit display range.
//
// Eight operators (uParams0.z = mode):
//   0 LegacyClamp — plain saturate in this composite. Morrowind and the static
//     FALLOUT_VIEWER_HDR=0 8-bit scene-target kill-switch land here.
//   1 GammaAces — decode 2.2 -> exposure -> ACES filmic -> encode 1/2.2. The scene renders in
//     gamma space (engine-faithful for these D3D9-era games; no sRGB SRVs anywhere), so the
//     curve must run in display-linear and re-encode — running ACES directly on gamma values
//     lifted midtones and desaturated ("washed out"). Stand-in for FO76 until its imagespace
//     stage is ported.
//   2 EngineFo3Fnv — the classic FO3/FNV/TES4 engine HDR stage, decompile-grounded from shipped ISHDR*
//     SM3 shaders + ImageSpaceEffectHDR (docs/research/fnv_engine_hdr_imagespace.md):
//       L = sum(adaptedAvgSceneColor.rgb)   (avg pass below; steady-state = fully adapted eye)
//       denom = max(L, TargetLUM)                     // eye-adapt exposure, never brightens
//       c = scene * (TargetLUM/denom) + bloom * (0.5/denom)   // ISHDRBLENDINSHADER composite
//       cinematic: saturation -> tint -> contrast/brightness (IMGS cinematic block)
//     bloom (t2) = the BrightPassBlur chain output (bloom.frag.hlsl); uParams3.z gates the term.
//     Operates on gamma-space values exactly like the engine — no decode/encode by design.
//   3 CreationModern: default-off Fallout 76 opt-in. FO4-family auto exposure (authored
//     min/max/middle-gray), cinematic, tint and scene sunlight/sky scales are active. Tonemap-E,
//     Skyrim White/EyeAdaptStrength, LUT grading and modern bloom topology remain neutral until
//     their shader/resource oracles are recovered.
//   4 CinematicFo3Fnv — standalone non-HDR FO3/FNV cinematic grade over a clamped LDR scene;
//     no exposure, adapted-average sample, or bloom.
//   5 ClassicSdrBloom — the classic launcher's middle "Bloom" state: SDR clamp + bright-pass
//     bloom at neutral exposure + classic grade. Stand-in for the unrecovered LDR [BlurShader].
//   6 EngineSkyrim — shipped Oldrim BSImagespaceShaderHDRTonemapBlendCinematic equation, exact staged
//     ceil(/4) reduction, exact two-lane light adaptation, and the recovered separable bloom effect.
//     An identified PC Special Edition source uses its stock Reinhard display RGB. Upstream bloom and adaptation use the Oldrim preview.
//   7 EngineFallout4: Fallout 4's ImageSpaceEffectHDR (FO4-NIGHT; Shaders011.fxp group 44 at 0xBD5A9C, C15):
//     X = HDR[8] / (La + 0.001) raised to HDR[5] then lowered to HDR[4], Hable at x = 2c over F(11.2), saturation,
//     the premultiplied tint and contrast pivoting on the adapted luminance La. BMT's scene is gamma-encoded, so the
//     composite decodes it by 2.2 first (SA-1) and encodes the result by 1/2.2 (SA-5); the reduction (bloom.frag.hlsl
//     mainFallout4Luminance16) decodes too. No bloom, LUT or fade.
//
// mainAdapt consumes the classic recursive DownSample16 chain's 1x1 result, or performs Skyrim's
// fused final 16-tap reduction + ADAPT when history exists. mainAvg is only the modern stand-in.

Texture2D    uHdr    : register(t0);
Texture2D    uAvgLum : register(t1);
Texture2D    uBloom  : register(t2);
SamplerState uSampler : register(s0);

cbuffer TonemapParams : register(b0)
{
    float4 uParams0; // x = exposure, y = enabled (>=0.5), z = mode, w = TargetLUM
    float4 uParams1; // x = Saturation, y = ContrastAvgLum, z = Contrast, w = Brightness
    float4 uParams2; // xyz = Tint color, w = TintAmount
    float4 uParams3; // x = UpperLUMClamp, y = AdaptFactor(current weight), z = bloom, w = retained cinematic flags (classic shader does not consume)
    float4 uParams4; // modern: x/y exposure min/max, z middle gray, w Tonemap-E; Skyrim: x fast factor, yz source texel
    float4 uParams5; // modern: x white, y eye strength, z receive-bloom threshold, w family (0 Skyrim/1 FO4); classic: -1 TES4
};

// ACES filmic tonemap (Krzysztof Narkowicz's fitted approximation of the ACES RRT+ODT).
float3 AcesFilmic(float3 x)
{
    const float a = 2.51;
    const float b = 0.03;
    const float c = 2.43;
    const float d = 0.59;
    const float e = 0.14;
    return saturate((x * (a * x + b)) / (x * (c * x + d) + e));
}

struct PSInput
{
    float4 Position : SV_Position;
    float2 vUv      : TEXCOORD0;
};

float3 ApplyClassicCinematic(float3 c)
{
    // Both shipped FO3/FNV cinematic shaders execute every authored term; the retained operation
    // mask is manager metadata and is not bound/read by either pixel shader.
    float luma = dot(c, float3(0.299, 0.587, 0.114));
    c = lerp(luma.xxx, c, uParams1.x);
    c = lerp(c, luma * uParams2.xyz, uParams2.w);
    return uParams1.z * (uParams1.w * c - uParams1.y) + uParams1.y;
}

float3 ApplySkyrimTonemapBlendCinematic(float3 scene, float3 bloom)
{
    // Installed Oldrim 1.9.32 imagespace002.fxp pair 13. Keep the shader's 0.2125/0.7154/0.0721
    // coefficients and operation order; this is not the nearby 0.2126 Rec.709 approximation.
    const float3 SkyrimLuma = float3(0.2125, 0.7154, 0.0721);
    float2 adapted = uAvgLum.Sample(uSampler, float2(0.5, 0.5)).xy;
    float adaptedSlow = adapted.x;
    float adaptedFast = adapted.y;
    float luminance = dot(scene, SkyrimLuma);
    bool specialEdition = uParams5.w > 1.5;
    if (specialEdition) luminance = max(luminance, 0.00001);
    float q = luminance * (adaptedFast / adaptedSlow);
    float mapped = q * (1.0 + q / (uParams5.x * uParams5.x)) / (1.0 + q);
    if (specialEdition)
    {
        // ImageSpaceEffectHDR::UpdateParams scales the authored white before squaring it.
        float white = 1.1 * uParams5.x;
        mapped = q * (1.0 + q * (1.0 / (white * white))) / (1.0 + q);
    }
    if (luminance < 0.0)
    {
        mapped = 0.0;
    }

    float3 hdr = scene * (mapped / luminance)
        + bloom * saturate(uParams5.z - mapped);
    float gray = dot(hdr, SkyrimLuma);
    float3 graded = lerp(gray.xxx, hdr, uParams1.x);
    graded = lerp(graded, gray * uParams2.xyz, uParams2.w);
    float3 rgb = uParams1.z * (uParams1.w * graded - adaptedSlow) + adaptedSlow;
    return specialEdition ? saturate(rgb) : rgb;
}

// Fallout 4's BSImagespaceShaderHDRTonemapBlendCinematic on the linear scene (FO4-NIGHT C15, C4, C9): the exposure
// X = HDR[8] / (La + 0.001) (uParams4.z) raised to HDR[5] (uParams4.x) first, then lowered to HDR[4] (uParams4.y);
// Hable at x = 2c over F(11.2) with E = HDR[1] (uParams4.w; 0.02 above 1); saturation, the tint premultiplied by its
// amount (ImageSpaceData::SetBaseData) and contrast (brightness c - La) + La. No saturate and no gamma here: the
// display encode follows in MapDisplayColor (SA-5). Bloom (t1) is not drawn (SA-3); the alpha-4 pass-through is not
// modeled (SA-7).
float3 ApplyFallout4TonemapCinematic(float3 linearScene)
{
    const float3 Fallout4Luma = float3(0.2125, 0.7154, 0.0721);
    float adapted = uAvgLum.Sample(uSampler, float2(0.5, 0.5)).x;
    float exposure = uParams4.z / (adapted + 0.001);
    if (exposure < uParams4.x)
    {
        exposure = uParams4.x;
    }
    if (uParams4.y < exposure)
    {
        exposure = uParams4.y;
    }

    float toe = uParams4.w > 1.0 ? 0.02 : uParams4.w;
    float3 v = linearScene * exposure;
    float3 x = v + v;
    float3 curve = (x * (v * 0.3 + 0.05) + toe * 0.2) / (x * (v * 0.3 + 0.5) + 0.06) - toe * 3.333333;
    float3 c = curve * (1.0 / ((toe * 0.2 + 19.375999) * 0.040856 - toe * 3.333333));

    float luminance = dot(c, Fallout4Luma);
    c = uParams1.x * (c - luminance) + luminance;
    float3 tint = uParams2.xyz * uParams2.w;
    c = uParams2.w * (luminance * tint - c) + c;
    return uParams1.z * (uParams1.w * c - adapted) + adapted;
}

float4 MapDisplayColor(float4 hdr, PSInput input)
{
    // OFF / legacy: composite passthrough. Only the static infrastructure kill-switch also restores
    // the old 8-bit scene target and its per-sample clamp timing.
    if (uParams0.y < 0.5 || uParams0.z < 0.5)
    {
        return float4(saturate(hdr.rgb), hdr.a);
    }

    // EngineFallout4 (mode 7) dispatches before every lower mode test: the Skyrim test below would take it as mode
    // 6 and the modern range as mode 3. The gamma scene is decoded by 2.2 first (SA-1).
    if (uParams0.z >= 6.5)
    {
        float3 linearScene = pow(max(hdr.rgb, 0.0), 2.2) * uParams0.x;
        return float4(pow(saturate(ApplyFallout4TonemapCinematic(linearScene)), 1.0 / 2.2), hdr.a);
    }

    if (uParams0.z < 1.5)
    {
        // GammaAces: the curve expects linear light; the scene is gamma-encoded.
        float3 lin = pow(max(hdr.rgb, 0.0), 2.2);
        lin = AcesFilmic(lin * uParams0.x);
        return float4(pow(lin, 1.0 / 2.2), hdr.a);
    }

    // EngineSkyrim is numerically above ClassicSdrBloom, so it must dispatch before mode >= 4.5.
    if (uParams0.z >= 5.5)
    {
        float3 bloom = uParams3.z > 0.5
            ? uBloom.Sample(uSampler, input.vUv).rgb
            : 0.0;
        float3 c = ApplySkyrimTonemapBlendCinematic(hdr.rgb * uParams0.x, bloom);
        return float4(c, hdr.a);
    }

    // ClassicSdrBloom (mode 5) — the classic launcher's middle "Bloom" state: SDR clamp at
    // NEUTRAL exposure + the bright-pass bloom term + the classic grade (neutral for Oblivion).
    // Retail's LDR [BlurShader] topology is unrecovered; this stand-in reuses the recovered
    // bright-pass chain over the clamped scene with the engine composite's 0.5 bloom weight and
    // denom = 1 (no eye-adapt scaling — uAvgLum is deliberately never sampled here). Placed
    // before the mode-4 window so its extraction stays clean, and before the >=2.5 modern range
    // that would otherwise swallow mode 5.
    if (uParams0.z >= 4.5)
    {
        float3 sdrBloom = uParams3.z * uBloom.Sample(uSampler, input.vUv).rgb;
        float3 sdr = saturate(hdr.rgb) * uParams0.x + sdrBloom * 0.5;
        return float4(saturate(ApplyClassicCinematic(sdr)), hdr.a);
    }

    // ImageSpaceEffectCinematic is the FO3/FNV alternate selected when engine HDR is off. Its
    // source is the already-clamped LDR scene, and it does not sample the HDR exposure/bloom inputs.
    // Keep this branch before the numeric CreationModern dispatch: mode 4 would otherwise be
    // swallowed by the >=2.5 modern range.
    if (uParams0.z >= 3.5 && uParams0.z < 4.5)
    {
        return float4(saturate(ApplyClassicCinematic(saturate(hdr.rgb))), hdr.a);
    }

    if (uParams0.z >= 2.5)
    {
        float3 adapted = uAvgLum.Sample(uSampler, float2(0.5, 0.5)).rgb;
        float exposure = 1.0;
        if (uParams5.w > 0.5) // FO4 family; Skyrim exposure equation is not recovered.
        {
            float adaptedLuma = dot(adapted, float3(0.2126, 0.7152, 0.0722));
            float lo = min(uParams4.x, uParams4.y);
            float hi = max(uParams4.x, uParams4.y);
            exposure = clamp(uParams4.z / max(adaptedLuma, 1e-6), lo, hi);
        }
        float3 c = max(hdr.rgb, 0.0) * exposure * uParams0.x;
        return float4(saturate(ApplyClassicCinematic(c)), hdr.a);
    }

    // EngineFo3Fnv — ISHDRBLENDINSHADER[CIN] on gamma-space values.
    float3 adapted = uAvgLum.Sample(uSampler, float2(0.5, 0.5)).rgb;
    float4 bloomSample = uBloom.Sample(uSampler, input.vUv);
    // FO3/FNV carry the adapted sum through BPBLUR alpha. TES4's separate HDR005 bright pass and
    // HDR000/1/2 blur programs write alpha=1, while HDR004 samples adapted RGB independently.
    bool tes4SeparateBloom = uParams5.w < -0.5;
    float lum = uParams3.z > 0.5 && !tes4SeparateBloom
        ? bloomSample.a
        : adapted.r + adapted.g + adapted.b;
    float denom = max(lum, uParams0.w);
    float3 bloom = uParams3.z * bloomSample.rgb;
    float3 bloomTerm = bloom * (0.5 / denom);
    if (tes4SeparateBloom)
    {
        // TES4 HDR004 applies a component-wise max after scaling the bloom sample.
        bloomTerm = max(bloomTerm, 0.0);
    }
    float3 c = (hdr.rgb * (uParams0.w / denom) + bloomTerm) * uParams0.x;

    return float4(saturate(ApplyClassicCinematic(c)), hdr.a);
}

float4 main(PSInput input) : SV_Target
{
    return MapDisplayColor(uHdr.Sample(uSampler, input.vUv), input);
}

// Transparent actor captures resolve covered opaque samples and source-over blends into
// associated RGB. Recover straight color BEFORE the nonlinear display curve, not afterward
// from quantized PNG bytes. The caller admits only nonadaptive, bloom-free operators.
float4 mainStraightAlpha(PSInput input) : SV_Target
{
    float4 hdr = uHdr.Sample(uSampler, input.vUv);
    if (hdr.a <= 0.0)
    {
        return 0.0;
    }
    hdr.rgb /= hdr.a;
    return MapDisplayColor(hdr, input);
}

// The same for a picture with surfaces that add light (a ghost, a flame). They leave the opacity alone, so
// light can be brighter than the opacity under it. A picture file cannot add light to its background; it gets
// as much opacity as the light is bright, which is exact over black.
float4 mainAddedLight(PSInput input) : SV_Target
{
    float4 hdr = uHdr.Sample(uSampler, input.vUv);
    float3 shown = MapDisplayColor(float4(max(hdr.rgb, 0.0), 1.0), input).rgb;
    float light = max(shown.r, max(shown.g, shown.b));
    return light > hdr.a ? float4(shown / light, light) : mainStraightAlpha(input);
}

// ADAPT temporally blends against the PREVIOUS adapted average (t1, the other ping-pong 1x1 target),
// then applies the recovered vector-length upper clamp. uParams3.y is this frame's CURRENT weight;
// a value greater than one marks a reset frame whose previous texture must not be sampled.
float4 ApplyAdapt(float3 averageColor)
{
    float3 adapted = averageColor;
    if (uParams3.y <= 1.0)
    {
        float3 previous = uAvgLum.SampleLevel(uSampler, float2(0.5, 0.5), 0).rgb;
        adapted = lerp(previous, adapted, saturate(uParams3.y));
    }

    // ISHDRADAPT does not raise vectors shorter than 0.01. Both numerator and denominator use the
    // same 0.01 floor, so the low-length scale is one unless UpperLUMClamp is itself lower.
    float len = length(adapted);
    float safeLen = max(len, 0.01);
    float clamped = min(safeLen, uParams3.x);
    adapted *= clamped / safeLen;
    return float4(adapted, 1.0);
}

float2 ApplySkyrimAdapt(float luminance)
{
    // A value greater than one is the shared explicit no-history sentinel. Retail's clear path seeds
    // both lanes from the newly reduced luminance before normal temporal updates begin.
    float2 adapted = luminance.xx;
    if (uParams3.y <= 1.0)
    {
        float2 previous = uAvgLum.SampleLevel(uSampler, float2(0.5, 0.5), 0).xy;
        float2 delta = luminance.xx - previous;
        // Pair 21 routes Param.w (slow) to Avg.x and Param.z (fast) to Avg.y.
        float2 factors = float2(uParams3.y, uParams4.x);
        float2 stepMagnitude = min(
            abs(delta),
            max(abs(delta * factors), float2(1.0 / 256.0, 1.0 / 256.0)));
        adapted = previous + sign(delta) * stepMagnitude;
    }

    return adapted;
}

float SkyrimFinalLuminance(float2 uv)
{
    // Pair 21 consumes fDownSample1024NoFiltering: a row-major 4x4 grid with half-texel offsets and
    // the exact 1/16 payload in every entry. uParams4.yz is the retained reduction source texel size.
    float weight = asfloat(0x3D800000u);
    float luminance = 0.0;
    [unroll]
    for (int y = 0; y < 4; y++)
    {
        [unroll]
        for (int x = 0; x < 4; x++)
        {
            float2 offset = float2((float)x - 1.5, (float)y - 1.5);
            luminance += uHdr.SampleLevel(uSampler, uv + offset * uParams4.yz, 0).r * weight;
        }
    }
    return luminance;
}

// Classic t0 is already 1x1. Skyrim normally fuses its last 16-tap reduction into this pass; the
// no-history sentinel identifies retail's first-frame path, which instead directly seeds from the
// 1x1 value produced by slot 6.
float4 mainAdapt(PSInput input) : SV_Target
{
    // EngineFallout4 (FO4-NIGHT R4): groups 50/52 compute prev + (cur - prev) k and keep prev when cur is NaN (C16);
    // the no-history sentinel (> 1) is the cleared-history snap (C7). A NaN factor fails the history test and snaps
    // too (SA-15). One scalar lane, written to every channel.
    if (uParams0.z >= 6.5)
    {
        float current = uHdr.SampleLevel(uSampler, float2(0.5, 0.5), 0).r;
        float adaptedLuminance = current;
        if (uParams3.y <= 1.0)
        {
            float previous = uAvgLum.SampleLevel(uSampler, float2(0.5, 0.5), 0).r;
            adaptedLuminance = isnan(current) ? previous : previous + (current - previous) * uParams3.y;
        }
        return float4(adaptedLuminance.xxx, 1.0);
    }

    if (uParams0.z >= 5.5)
    {
        float luminance = uParams3.y > 1.0
            ? uHdr.SampleLevel(uSampler, float2(0.5, 0.5), 0).r
            : SkyrimFinalLuminance(input.vUv);
        float2 adapted = ApplySkyrimAdapt(luminance);
        return float4(adapted, luminance, 1.0);
    }

    float3 averageColor = uHdr.SampleLevel(uSampler, float2(0.5, 0.5), 0).rgb;
    return ApplyAdapt(averageColor);
}

// Modern stand-in only: sparse 16x16 grid mean until the Creation-era reduction is recovered.
float4 mainAvg(PSInput input) : SV_Target
{
    const int GridSize = 16;
    float3 sum = 0.0;
    [loop]
    for (int y = 0; y < GridSize; y++)
    {
        [loop]
        for (int x = 0; x < GridSize; x++)
        {
            float2 uv = (float2(x, y) + 0.5) / GridSize;
            sum += uHdr.SampleLevel(uSampler, uv, 0).rgb;
        }
    }

    return ApplyAdapt(sum / (GridSize * GridSize));
}
