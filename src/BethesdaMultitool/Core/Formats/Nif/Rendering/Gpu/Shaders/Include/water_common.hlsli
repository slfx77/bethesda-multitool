// Shared plumbing for the per-game water pixel shaders (water_fnv / water_oblivion /
// water_fo4 / water_morrowind / water_fnv001 .frag.hlsl): the full-superset Uniforms cbuffer (b0) — every
// variant binds the same CPU-side layout, so member order and registers are append-only and
// shared verbatim — plus the bindless texture/sampler declarations, the PSInput contract, the
// static sun fallback, and the noise/depth helpers each variant taps.
#ifndef WATER_COMMON_HLSLI
#define WATER_COMMON_HLSLI

cbuffer Uniforms : register(b0)
{
    float4x4 uViewProj;
    float4 uShallow;     // rgb in 0..1   (DNAM ShallowColor / FNV c2)
    float4 uDeep;        // rgb in 0..1   (DNAM DeepColor    / FNV c3)
    float4 uReflection;  // rgb in 0..1   (DNAM ReflectionColor / FNV c4)
    float4 uCamPosTime;  // xyz = camera world pos (FNV EyePos c1), w = elapsed seconds
    uint4 uNoiseParams;  // x = NNAM bindless index (0xFFFFFFFF = none), y = world units/tile,
                         // z = fNoiseScale bits, w = WATR ANAM opacity/100 bits (Oblivion VarAmounts.z)
    float4 uSurface0;    // NormalsUvScale, FresnelAmount(=F0), ReflectivityAmount, Shininess(spec exp)
    float4 uSurface1;    // SunPower, DepthFalloffStart, DepthFalloffEnd, w = lava flag (1 = emissive lava)
    float4 uLayer1;      // per noise layer: UvScale, WindDirDeg, WindSpeed, AmpScale
    float4 uLayer2;
    float4 uLayer3;
    uint4 uDepthParams;  // x = scene-depth SRV bindless index (0xFFFFFFFF = none), y/z = near/far bits,
                         // w = depth-occlusion tie-break bias (world units, asfloat) — water wins coplanar ties
    float4 uRenderOrigin; // xyz = camera-relative render origin; w = scene-depth sample count
    // ---- FO4-family union constants (appended so every earlier variant's offsets are untouched).
    // The default/architectural paths use FO4 meanings; FO76_WATER_OPTICS documents its two RGB
    // reinterpretations below. ----
    // SKYRIM_OPAQUE_REFRACTION only: these two unused FO4 registers carry DepthControl.xyzw
    // and (above-water FogFar, FogSpan, FogPower, authored-enable). No shared ABI offset changes.
    float4 uFo4Spec;     // x = Sun Specular Magnitude, y = Silt Amount, z = Shallow Alpha, w = Deep Alpha
    float4 uFo4Ranges;   // x/y = Color Shallow/Deep Range, z/w = Alpha Shallow/Deep Range
                         //       (multipliers of Depth Amount; retail authors them ≈1.0)
    float4 uFo4DarkSilt; // FO4: rgb = DNAM silt Dark Color (unshadowed ambient add);
                         // FO76_WATER_OPTICS: rgb = exact float BaseColor. Both: w = Depth Amount.
    uint4 uNormalIndices; // ordered normal sources; Oblivion repurposes y as WATR TNAM DetailMap
    float4 uLegacySurface0; // Oblivion: WaveAmplitude, WaveFrequency, ScrollXSpeed, ScrollYSpeed
    float4 uLegacySurface1; // Oblivion: FogNear, FogFar, TextureBlend, WindVelocity
    // Registers of the removed FO4/FO76 architectural water. Only uModernLightSilt is still read;
    // the other three keep the layout so every later register retains its offset.
    uint4 uModernIndices;   // body/coverage, composited normal, gloss/flow, depth LUT
    uint4 uModernTechnique; // x = recovered technique ID, y = TextureCube index, z = point-light cap
    float4 uModernParams;   // glossScaleA/B, neutral outputAlpha, neutral alphaTestThreshold
    float4 uModernLightSilt;// FO4 architecture: retained LightSilt rgb;
                            // FO76_WATER_OPTICS: exact float3 ChannelOpacity. w = normal magnitude.
    // Shared opaque-scene/refraction snapshot tail. Appended after the established 416-byte prefix
    // so every existing WATER003/Oblivion/FO4/Morrowind constant retains its exact register. FNV
    // WATER001 uses w for its generated-cell plane; Skyrim needs only x/y/z.
    uint4 uFnvWater001Snapshot; // x = opaque SceneColor Texture2D index, y/z = dimensions,
                                // w = asuint(horizontal generated-cell plane height)
    float4 uFnvWater001Surface; // UnderwaterFogNear/Far, AboveWaterFogAmount, DistortionAmount
    // Planar sky-reflection target (mirrored-camera sky pass). Appended at the tail; every earlier
    // constant keeps its register. y/z are the SCENE viewport dimensions (not the target's) because
    // the lookup is a normalized screen-space UV — the target may be rendered at any resolution.
    uint4 uWaterReflection;     // x = reflection SceneColor Texture2D index (0xFFFFFFFF = none),
                                // y/z = scene viewport dimensions, w = asuint(UV distortion scale)
    // Appended (matching the C# struct tail): the mirror pass's view-projection (origin-relative)
    // and the scene-content flag (uReflectionParams.x = 1 ⇒ the RT holds mirrored SCENE content —
    // Oblivion's projective WATER007 arm applies; 0 ⇒ sky-only screen-UV semantics).
    // yzw = asuint(view forward x framing distance) for an orthographic view (the 2D map's top-down overlay and the
    // 3D export, with their own depth bound), all zero for a perspective view: see WaterViewIsOrthographic below.
    float4x4 uReflectionViewProj;
    uint4 uReflectionParams;
    // Dedicated append-only Starfield WATR tail. These are exact decoded source values, but the
    // consumer is explicitly a viewer approximation: CE2 Water DXIL/material/CUR3 bindings remain
    // unresolved. CPU mirror: StarfieldWaterFrameUniforms (13 registers).
    float4 uStarfieldSurface;     // roughness, normal magnitude, shallow/deep normal falloff
    float4 uStarfieldDepthFlow;   // depth amount, flowmap scale, oceanness, surface-effect falloff
    float4 uStarfieldLayer1;      // UV scale, wind direction, wind speed, amplitude
    float4 uStarfieldLayer2;
    float4 uStarfieldLayer3;
    float4 uStarfieldLayerFalloffsFlags; // three noise falloffs, asfloat(FNAM byte)
    float4 uStarfieldLinearVelocity;     // xyz NAM0, w = present
    float4 uStarfieldAngularVelocity;    // xyz NAM1, w = present
    float4 uStarfieldDisplacement0;      // force, velocity, falloff, dampener
    float4 uStarfieldDisplacement1;      // starting size, underwater fog amount/near/far
    float4 uStarfieldAbsorption;         // authored RGB absorption ranges
    float4 uStarfieldConcentrations;     // phytoplankton, sediment, yellow matter, oceanness
    float4 uStarfieldUnderwaterColor;    // authored RGBA, for future underwater-volume rendering
    // Append-only TES4 WATER007 displacement-normal consumer. Retail binds this source as s4 and
    // BlendRadius.xy as c12. x = bindless source (0xFFFFFFFF = none), y/z = asuint(radius/amount),
    // w = host route enabled. The WATERDISPLACE simulation that produces the source remains open.
    uint4 uOblivionDisplacement;
    // Append-only: the cloud sheets a parallel view's water mirrors (MirrorCloudSheets below). x to w are the
    // bindless textures in drawing order (0xFFFFFFFF = no sheet); each register below is a sheet's tint and its shift.
    uint4 uCloudSheets;
    float4 uCloudSheetTints[4];
};

// Shared scene atmosphere (b3). CPU mirror: WorldView3DControl.AtmosphereConstants,
// bound once per frame for the whole scene. Water reads the sun dir/color from here so its specular
// and body-lighting track the time-of-day/weather sun like the rest of the scene (P3). When lighting
// is disabled (uSunColorLighting.w == 0) it falls back to the static kSunDir/kSunColor below, so the
// water looks exactly as it did pre-atmosphere.
#include "atmosphere.hlsli"

// Skyrim constant fog: the same powered, FNAM-capped amount blends near→far fog color and then
// surface→fog. Legacy weather binds far=near/max=1.
float3 ApplyFog(float3 color, float3 worldPos)
{
    if (uFogColorFogEnabled.w < 0.5)
    {
        return color;
    }

    // Water renders in absolute world space (its ripple UVs are world-anchored), so the fog distance
    // uses water's OWN absolute camera (uCamPosTime.xyz) rather than the shared atmosphere camera, which
    // is zeroed in camera-relative mode (1G). The fog power (uCameraPosFogPower.w) is position-free.
    float dist = length(worldPos - uCamPosTime.xyz);
    float q = saturate((dist - uAtmosphereParams.y) / max(uAtmosphereParams.z - uAtmosphereParams.y, 1.0));
    float amount = min(pow(q, max(uCameraPosFogPower.w, 0.01)), saturate(uFogFarColorMax.w));
    float3 fogRgb = lerp(uFogColorFogEnabled.rgb, uFogFarColorMax.rgb, amount);
    return lerp(color, fogRgb, amount);
}

// Bindless texture table (slot 4, space1) shared with terrain/references. The NNAM normal map
// lives at uNoiseParams.x (FNV NoiseMap, sampler s2). s0 is the shared anisotropic-wrap sampler.
Texture2D gWaterTextures[] : register(t0, space1);
// space3 aliases the same bindless heap slots for R32_FLOAT Texture2DMS scene-depth descriptors.
// uRenderOrigin.w selects this declaration only when the host supplied sampleCount > 1.
// Explicitly bounded rather than `[]`: the UNBOUNDED form miscompiled/misresolved on the deployed
// driver — sampleinfo/ldms through the unbounded 2DMS array intermittently returned unrelated low
// heap slots (the live view's depth) instead of the indexed slot, while the space1 unbounded
// Texture2D array resolved the same indices correctly. A bounded declaration emits different
// (reliable) DXBC indexing.
//
// ⚠ The bound MUST be >= the descriptor heap's persistent capacity (WorldView3DControl.Device.cs,
// `persistentCapacity`). Depth SRVs are persistent slots, the root-signature range is UNBOUNDED
// (GpuRootSignature12: NumDescriptors = uint.MaxValue), so this literal is the ONLY thing bounding
// the array — indexing past it is an out-of-bounds descriptor read (wrong texture, or device
// removal), not a compile error. It read 16384 while the persistent region was widened to 49152,
// and stayed correct only because depth SRVs happen to be allocated early in the bump region.
// `WaterDepthArrayBoundTests` pins the two together so they cannot drift again.
Texture2DMS<float> gWaterDepthTexturesMsaa[49152] : register(t0, space3);
SamplerState gWaterSampler : register(s0);
// The FNV WATER001 / Skyrim refraction snapshots and FO4's generated LUT/cubemap paths all use the
// root signature's clamp sampler. Keep it outside the FO4 guard so classic permutations can bind it.
SamplerState gWaterClampSampler : register(s2);
// Oblivion.exe FUN_007DC1A0 applies FILTER_BILERP to all WATER samplers. Its D3D9 state path
// (FUN_00771640(1) -> FUN_00773100 -> FUN_0077B610) resolves the NormalMap and DetailMap to
// linear min/mag, no mip filtering, and wrap addressing. The generated NormalMap has one level.
SamplerState gOblivionWaterSampler : register(s8);

// The view the host drew with. uReflectionParams.yzw is zero for every perspective view; the 2D map's
// top-down overlay (WorldView3DControl.TopDown.cs) and the 3D export (WorldView3DControl.Export3D.cs) set
// it to their orthographic view forward when they bind their own scene depth, through WaterRenderer12.SetOrthographicSceneDepth.
bool WaterViewIsOrthographic()
{
    return any(uReflectionParams.yzw != 0u);
}

float3 WaterOrthographicForward()
{
    return normalize(asfloat(uReflectionParams.yzw));
}

// A ripple's shift of the mirrored target's UV as a shift of the reflected ray: the target covers the live
// view's 60 degrees, 2 tan(30 degrees) of ray slope per unit of UV.
static const float kMirrorUvToRaySlope = 1.1547;

// The clouds a parallel view's water mirrors: the lit weather's own sheets over the sky, laid on the world exactly as
// the 2D map lays them (MapWaterClouds.cs holds the owner's choice of December 22 and the same numbers). A parallel
// view mirrors one point of the sky at every pixel, so without them its water is one flat colour with nothing in it
// (owner report of December 22 on the isometric export).
static const float kCloudSheetSpan = 57344.0;     // world units one sheet spans: 14 cells
static const float kCloudCopySpan = 34979.84;     // the turned copy: 0.61 of that
static const float kCloudCopyShare = 0.4;
static const float2 kCloudCopyAxis = float2(0.764842187, 0.644217687); // cos, sin of 0.7
static const float kCloudRippleShift = 1100.0;    // world units a ripple's slope moves the mirrored cloud

float3 MirrorCloudSheets(float3 sky, float2 worldXY, float2 slope)
{
    // Filtered to the pixel, not to the ripple's jump between two pixels.
    float2 dx = ddx(worldXY);
    float2 dy = ddy(worldXY);
    float unitsPerPixel = max(min(length(dx), length(dy)), 1e-3);
    float strength = saturate((log2(4096.0 / unitsPerPixel) - 2.6) / 1.4);

    float2 at = worldXY + slope * kCloudRippleShift;
    float2x2 turn = float2x2(kCloudCopyAxis.x, -kCloudCopyAxis.y, kCloudCopyAxis.y, kCloudCopyAxis.x);
    float2 uv = at / kCloudSheetSpan;
    float2 copyUv = mul(turn, at) / kCloudCopySpan + float2(0.31, 0.17);
    float2 copyDx = mul(turn, dx) / kCloudCopySpan;
    float2 copyDy = mul(turn, dy) / kCloudCopySpan;
    [unroll]
    for (uint i = 0; i < 4; i++)
    {
        uint index = uCloudSheets[i];
        [branch]
        if (index != 0xFFFFFFFFu)
        {
            float shift = uCloudSheetTints[i].w;
            Texture2D sheet = gWaterTextures[NonUniformResourceIndex(index)];
            float4 pattern = lerp(
                sheet.SampleGrad(gWaterSampler, uv + float2(shift, 0.0), dx / kCloudSheetSpan, dy / kCloudSheetSpan),
                sheet.SampleGrad(gWaterSampler, copyUv + float2(0.0, shift), copyDx, copyDy), kCloudCopyShare);
            // Past the last level the sampler clamps to it: the sheet's average colour.
            float4 texel = lerp(sheet.SampleLevel(gWaterSampler, uv, 20.0), pattern, strength);
            sky = lerp(sky, texel.rgb * uCloudSheetTints[i].rgb, saturate(texel.a));
        }
    }

    return sky;
}

// Planar sky reflection, replacing the 2-row gradient stand-in when a target is bound.
//
// Retail WATER000 samples a planar ReflectionMap RT (sky + scene) and scales it by c5.w
// ReflectivityAmount; a 2-row vertical gradient cannot reproduce the cloud-shaped mottling, warm
// tint or sun glitter that reflection carries, which is why our water read flat and subdued.
//
// The target is the sky drawn with the view's Z axis MIRRORED. Under that mirror the pixel at a
// given screen position holds the sky along reflect(eyeDir, up) — exactly the direction a flat
// water surface reflects there — so the correct lookup is the fragment's OWN screen UV, and no
// per-plane setup is needed: the dome is at infinity, so one target serves every water height.
// The ripple normal perturbs the UV, which is what makes waves visible in the reflection.
//
// A 3D export's tile binds one too: the sky of the camera that frames the same picture (OrthoViewProjBuilder,
// BuildFramingSkyViewProjTile), since along its own parallel rays every pixel would see one point of the sky.
float3 SampleSkyReflection(float2 screenPos, float3 N, float3 R, float2 worldXY)
{
    // 2-row stand-in, retained as the fallback (no target bound, or the sky is disabled).
    float3 skyRay = R;
    if (WaterViewIsOrthographic())
    {
        // A parallel view without a target (the 2D map's overlay) looks up what one would show: the sky along the
        // flat surface's mirror direction, moved by the ripple only as far as it moves the target's UV below. Along
        // the ripple normal's own reflection each wave swung toward the horizon colour, a pattern the live view's
        // water does not have (owner report of December 21).
        skyRay = reflect(WaterOrthographicForward(), float3(0.0, 0.0, 1.0));
        skyRay.xy += N.xy * asfloat(uWaterReflection.w) * kMirrorUvToRaySlope;
        skyRay = normalize(skyRay);
    }

    float3 gradient = lerp(uSkyHorizon.rgb, uSkyTopSkyEnabled.rgb, saturate(skyRay.z));
    if (WaterViewIsOrthographic())
    {
        gradient = MirrorCloudSheets(gradient, worldXY, N.xy);
    }

    if (uWaterReflection.x == 0xFFFFFFFFu || uWaterReflection.y == 0u || uWaterReflection.z == 0u)
    {
        return gradient;
    }

    float2 uv = screenPos / float2((float)uWaterReflection.y, (float)uWaterReflection.z);
    uv += N.xy * asfloat(uWaterReflection.w);
    // Clamp sampler + saturate: a perturbed UV must never wrap to the opposite edge of the sky.
    return gWaterTextures[NonUniformResourceIndex(uWaterReflection.x)]
        .SampleLevel(gWaterClampSampler, saturate(uv), 0).rgb;
}

// FO3/FNV's DNAM-driven scroll/blend + normal reconstruction now runs in the explicit
// water_noise.comp.hlsl prepass. This helper remains for Skyrim's independently-authored normal maps
// and for a soft fallback if the prepass cannot reserve transient GPU constants in a saturated frame.
// FNV passes the live scene SunDir (c12) / SunColor (c13). P3 feeds those from the shared b3
// atmosphere CB (uSunDirIntensity / uSunColorLighting) when lighting is enabled, so water tracks the
// time-of-day/weather sun; when lighting is OFF these static constants stand in (the pre-atmosphere
// look — same direction the terrain shader used). P5 additionally tints the reflection with the
// atmosphere sky (uSkyTop/uSkyHorizon) when the skybox is on (see main()).
static const float3 kSunDir = float3(0.40824829, 0.40824829, 0.81649658); // normalize(0.5,0.5,1)
static const float3 kSunColor = float3(1.0, 0.97, 0.9);

struct PSInput
{
    float4 Position  : SV_Position;
    float3 vWorldPos : TEXCOORD0;
};

// Procedural fallback when the worldspace has no NNAM texture (proto/test worlds).
float2 RipplePerturb(float2 p, float t)
{
    const float2 dir1 = float2(0.80, 0.60);
    const float2 dir2 = float2(-0.50, 0.86);
    const float f1 = 0.0040;
    const float f2 = 0.0072;
    float2 grad =
        dir1 * f1 * cos(dot(p, dir1) * f1 + t * 1.3) +
        dir2 * f2 * cos(dot(p, dir2) * f2 - t * 0.9);
    return -grad * 45.0;
}

// One scrolling noise octave -> its raw xyz perturbation in [-1,1]. The FNV NoiseMap
// (genaratednoise01.dds) is a full-range RGB noise, NOT a blue-biased normal map — the engine adds the
// (0,0,1) z-bias in the pixel shader (see main()), so all three channels are the perturbation (engine
// WATER000.pso: `texld r3,v7,s2; mad r3.xyz,r3,2,-1`).
// `layer.x` is consumed by the classic prepass as fTexScale=max(1,ceil(fHeightUVScale*.01)); this
// direct fallback uses its caller-provided world frequency instead. `layer.w` remains the authored
// fAmplitude weight.
float3 SampleNoiseLayer(uint idx, float2 worldXy, float freq, float4 layer, float t)
{
    // layer = (UvScale[displacement fHeightUVScale, NOT used for noise], WindDirDeg, WindSpeed, fAmplitude).
    // Engine ISNOISESCROLLANDBLEND: each layer scrolls the noise in its own UV by WindSpeed·dt along WindDir°,
    // weighted by fAmplitude (UpdateWaterNoise, RE-recovered — no fudge multiplier on the scroll rate).
    float rad = radians(layer.y);
    // Compass-style direction: UpdateWaterNoise accumulates X with sin and Y with cos.
    float2 dir = float2(sin(rad), cos(rad));
    float2 uv = worldXy * freq + dir * (layer.z * t);
    return (gWaterTextures[NonUniformResourceIndex(idx)].Sample(gWaterSampler, uv).xyz * 2.0 - 1.0) * layer.w;
}

// Surface -> camera. A perspective view looks from uCamPosTime.xyz. An orthographic view has no point
// camera: every pixel is seen along -forward, from the distance at which a perspective camera frames the same
// picture (the 2D map's overlay hands one unit, so its pixels keep the nearest level of detail).
float3 WaterEyeVector(float3 worldPos)
{
    if (WaterViewIsOrthographic())
    {
        return -asfloat(uReflectionParams.yzw);
    }
    return uCamPosTime.xyz - worldPos;
}

// The distance the ripples fade with: the engines' horizontal distance to a point camera. Straight down that is zero
// under the camera and grows outward; an orthographic picture has no such center, so every pixel takes the whole
// distance and a wide picture's ripples fade to flat instead of repeating over it.
float WaterRippleDistance(float3 eye)
{
    return WaterViewIsOrthographic() ? length(eye) : length(eye.xy);
}

// Reversed-Z [1,0] depth -> positive view-space distance (world units). The scene uses reversed-Z
// (CameraState.ReverseZ): z=1 -> near, z=0 -> far. Both the sampled scene depth and this water
// fragment's own SV_Position.z are reversed, so linearizing both with this gives correct distances.
// An orthographic projection is linear: ndc = 1 - (d - near) / (far - near) (TopDownViewProjBuilder;
// its CPU twin is TopDownViewProjBuilder.ViewDistanceFromDepth).
float LinearizeDepth(float ndcZ, float near, float far)
{
    if (WaterViewIsOrthographic())
    {
        return near + (1.0 - ndcZ) * (far - near);
    }
    return (near * far) / max(near + ndcZ * (far - near), 1e-4);
}

// The scene point a water fragment is layered over, from the two linearized distances: along the
// ray from the camera (perspective), or straight on along the view (orthographic).
float3 WaterScenePoint(float3 worldPos, float sceneDist, float waterDist)
{
    if (WaterViewIsOrthographic())
    {
        return worldPos + WaterOrthographicForward() * (sceneDist - waterDist);
    }
    float rayScale = sceneDist / max(waterDist, 1e-4);
    return uCamPosTime.xyz + (worldPos - uCamPosTime.xyz) * rayScale;
}

// A view-depth water column as a vertical one: world Z changes along the pixel's ray by
// |worldPos.z - camera.z| / waterDist per unit of view depth (perspective), by |forward.z|
// (orthographic).
float WaterVerticalColumn(float column, float3 worldPos, float waterDist)
{
    if (WaterViewIsOrthographic())
    {
        return column * abs(WaterOrthographicForward().z);
    }
    return column * abs(worldPos.z - uCamPosTime.z) / max(waterDist, 1e-3);
}

// Resolves the scene depth under a water fragment, returning the SHADING depth — the surface the
// water is genuinely layered over — and handing back the unfiltered nearest sample in
// `nearestNdc` for the legacy pixel-rate occlusion clip.
//
// The two are not the same thing on an MSAA target, and conflating them is what fringed every mesh
// standing in water. A partially covered silhouette pixel holds two unrelated populations of
// samples: the OCCLUDING MESH (nearer than the water) and the bed the water is over (farther).
// Taking the nearest across all of them handed the mesh's depth to the whole pixel, so
// `column = sceneDist - waterDist` collapsed to ~0 and the fragment shaded as shoreline — pale,
// flat-normalled and over-transparent — in a one-pixel rim around the mesh.
//
// Those occluder samples were never the water's to shade. The hardware GreaterEqual test against
// the host's read-only DSV already rejects the water there, per SAMPLE, which is precisely what
// antialiases the silhouette; the surviving samples are exactly the ones at or behind the water,
// so `waterNdc` (this fragment's own reversed-Z depth) reproduces that same test and the shading
// resolve takes the nearest sample among the survivors. On any pixel with no occluder — every
// pixel that is not on a silhouette — the two results coincide and the shading is bit-unchanged.
//
// The unfiltered value stays available because the pre-hardware-occlusion path genuinely wants the
// occluder: its pixel-rate clip is asking "is anything in front of me?", not "what am I over?".
float LoadSceneDepth(
    uint depthIndex,
    int2 pixel,
    uint suppliedSampleCount,
    float waterNdc,
    out float nearestNdc)
{
    if (suppliedSampleCount <= 1u)
    {
        // Single-sample: no partial coverage, so there is no second population to separate. A lone
        // occluding sample means the hardware rejects this fragment outright and nothing it shades
        // is visible, so the unfiltered value stands — non-MSAA output is unchanged by this split.
        nearestNdc = gWaterTextures[NonUniformResourceIndex(depthIndex)].Load(int3(pixel, 0)).r;
        return nearestNdc;
    }

    // The depth index is wave-UNIFORM (a per-draw CB scalar), so index the MSAA alias directly.
    uint depthWidth, depthHeight, descriptorSampleCount;
    gWaterDepthTexturesMsaa[depthIndex]
        .GetDimensions(depthWidth, depthHeight, descriptorSampleCount);
    nearestNdc = 0.0;
    float nearestBehindNdc = 0.0;
    bool anyBehind = false;
    [loop]
    for (uint sampleIndex = 0; sampleIndex < descriptorSampleCount; sampleIndex++)
    {
        float sampleNdc = gWaterDepthTexturesMsaa[depthIndex].Load(pixel, sampleIndex);
        // Reversed-Z: maximum is the nearest covered opaque sample.
        nearestNdc = max(nearestNdc, sampleNdc);
        // Reversed-Z again: `<= waterNdc` is at or behind the water — the same GreaterEqual the
        // hardware depth test applies, so this is exactly the set of samples the water survives on.
        if (sampleNdc <= waterNdc)
        {
            nearestBehindNdc = max(nearestBehindNdc, sampleNdc);
            anyBehind = true;
        }
    }

    // Every sample occludes: the hardware rejects the fragment entirely, so nothing this returns
    // reaches the target. Return the water's own depth (a zero column) rather than the initial 0.0,
    // which is the reversed-Z FAR plane and would shade the doomed fragment as infinitely deep.
    return anyBehind ? nearestBehindNdc : waterNdc;
}

#endif // WATER_COMMON_HLSLI
