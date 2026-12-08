// Oblivion (TES4) grass vertex shader — a transcription of retail GRASS2020.vso.
//
// Source: Oblivion Data\Shaders\shaderpackage019.sdp, disassembled clean-room by
// tools/scripts/sdp_disasm.py; the full listing (all 31 GRASS shaders, with the CTAB constant
// names quoted below) is tools/GhidraProject/oblivion_grass_shaderpackage019_disassembled.txt.
//
// WHY THIS FILE EXISTS. The shared reference shaders light every game through one path,
// `BaseMap * (Ambient + NdotL * Sunlight)`, using the mesh's own normal. A grass blade card is
// near-vertical, so with a high sun `dot(N, L)` collapses to ~0 and the whole carpet falls to
// ambient while the terrain beneath it takes full sun — the "grass is too dark" the user reported
// against retail in-game oracles. Retail does something structurally different that no uniform can
// express: it computes the lighting IN THE VERTEX SHADER, from the TERRAIN normal rather than any
// surface normal, and the pixel shader ADDS ambient to it rather than multiplying.
//
// RETAIL (GRASS2020.vso), with CTAB names — c0 DiffuseDir, c1 DiffuseColor, c6 AmbientColor,
// c7 AddlParams, c5 AlphaParam, c20..c21 InstanceData:
//     frc r0, c20[a0.w]           ; fractional part of the instance record
//     add r0.xyz, r0, -0.5
//     mul r2.xyz, r0.w, v1        ; per-instance dimmer * vertex colour
//     add r0.xyz, r0, r0          ; 2*(frac - 0.5)  -> the decoded normal (see below)
//     dp3 r0.x, c0, r0            ; dot(DiffuseDir, N)
//     max/min -> saturate
//     mul r2.xyz, r2, r2.w        ; * saturate(N.L)
//     mul r2.xyz, r2, c1          ; * DiffuseColor
//     mul oT5.xyz, r2, c7.x       ; * AddlParams.x
//     mov oT4, c6                 ; ambient travels separately, UNattenuated
//
// THAT `frc` IS A NORMAL DECODE, NOT NOISE. Oblivion.exe's CreateGrass (0x004EA8A0) stores each
// component of the key vertex's normal as min((N + 1) / 2, 0.97) in the fractional XYZ of the
// floored instance position, so `2 * (frac(p) - 0.5)` recovers min(N, 0.94); AddGrass (0x007C4F50)
// puts floor(heightRange * u * 100) plus the per-instance dimmer in [0, 0.99] in W (OB-GRASS, read
// and emulated, verified; docs/formats/oblivion-grass-creategrass-20261028.md).
//
// THE RECORD RIDES THE WORLD MATRIX'S w-LANES, as FO3/FNV's does (reference_grass_fnv.vert.hlsl):
// Tes4GrassPlacementBuilder writes the decoded normal (2 (frac(P) - 0.5), quantized by P's own float
// precision exactly as the engine's is) into M14..M34 and frac(W) into M44, read here as HLSL
// world[3] (CPU System.Numerics ROWS become HLSL COLUMNS). The yaw and the height scale GRASS2020
// derives from the same record (c = 2 (frac((x + y) * f32(1/17)) - 0.5), s = +sqrt(1 - c^2) about Z;
// 1 + 0.01 W ScaleMask) are composed into the matrix by the CPU from the engine's rules, and its
// translation is the packed position itself (`add r1.xyz, r0, c20[a0.w]`). The CPU takes x and y as the
// record's ABSOLUTE world position: that c20 holds the AddGrass record unchanged is Inferred (stated
// approximation SA-13; the upload from 0x00812510 to c20 is unread, Open O-10). The normal decode survives any
// integer rebase, the yaw does not (an offset K with K mod 17 != 0 turns every blade).
//
// DELIBERATE DEVIATIONS, none of them invented values:
//   * Exterior HDR writes the active weather's effective GrassDimmer to c7.x
//     (Oblivion.exe 0x540DEC, 0x7E9206). WTHR HNAM[12] defaults to fGrassDimmer (1.3).
//     The non-HDR/preview compatibility scale remains 1.
//   * The per-instance dimmer frac(InstanceData).w IS applied, as GRASS2020's `mul r2.xyz, r0.w, v1`.
//     Do NOT substitute FNV's frac(W)*0.75+0.25 remap: that is a different variant.
//   * Fog is left to the shared per-pixel ApplyFog in the paired pixel shader. Retail computes a
//     per-VERTEX linear fog into COLOR0 (oD0), but our fog stage keeps grass coherent with the
//     terrain it sits on.
//   * oT5.w, retail's smooth distance envelope, IS applied (EvaluateTes4GrassDistanceFade below).
//     GRASS2020.vso derives d = length(clipPos), the four-component clip-space length
//     (`dp4 r2.w, r0, r0` / `rsq` / `rcp`, disassembly lines 81-85), and computes the two-sided
//     linear ramp
//         oT5.w = saturate((d - AlphaParam.x) / AlphaParam.y)
//               * (1 - saturate((d - AlphaParam.z) / AlphaParam.w))
//     (`add r1.xy, r2.w, -c5.xzzw` / `rcp c5.y` / `rcp c5.w` / `mul` / `max 0` / `min 1` /
//     `add r0.w, -r1.y, 1` / `mul oT5.w, r1.x, r0.w`, lines 86-97); every paired pixel shader
//     multiplies it into the blended output alpha (GRASS2002.pso line 2670, and the same closing
//     `mul` in GRASS2003-2008 at lines 2707/2742/2790/2918/3051/3184). d here is that length with
//     this renderer's clip x and y and the engine's D3D9 z: BMT's depth is reversed-Z, and the
//     engine's z_c = (w - n) f / (f - n) is about w - n, so d = sqrt(x^2 + y^2 + 2 w^2) drops the
//     unread near distance n (stated approximation SA-6; x and y follow the viewer's field of view
//     and aspect, not the game's). At screen center d is about sqrt(2) x depth, so the fade starts
//     about 1,414 depth units ahead. The CPU hard cull stays the horizontal 3000
//     (GrassDistanceCullPolicy).
//
// FALSIFIABLE PREDICTION for the oracle pass: because the defect is `dot(cardNormal, sunDir)`
// collapsing at high sun, the correction must be LARGEST at noon and near-nil at low sun. If a low
// sun changes as much as noon does, this diagnosis is wrong.

// TWO ABIs, ONE TEXT. GRASS_INSTANCED compiles this program against the instanced axis (the world
// matrix comes from the t8 StructuredBuffer indexed by SV_InstanceID, and b1 is the per-BATCH
// InstanceDraw layout); without it, against the per-draw axis (world matrix at the head of b1).
// The two b1 layouts are the same 256 bytes but every shared field sits 64 bytes apart because the
// instanced struct drops uWorld — so the cbuffer really must be declared twice; there is no prefix
// that serves both. Everything below the declarations is shared, which is the point: the recovered
// GRASS2020 lighting has exactly one implementation and cannot drift between the two routes.
//
// Oblivion grass draws through the INSTANCED route by default (ReferenceRenderer12 routes IsGrass
// submeshes there). The per-draw variant remains live for the residual cases the instanced axis
// cannot express — a billboarded submesh, which needs a unique camera-facing matrix per placement,
// and one carrying a NiAlphaController, whose material alpha is sampled per draw.
cbuffer PerFrame : register(b0)
{
    float4x4 uViewProj;
};

#ifdef GRASS_INSTANCED
// Per-batch constants — the FULL shared InstanceDraw layout. The offsets are load-bearing
// (uTextureState @32, uInstanceBase @64), so the whole struct is declared verbatim rather than
// truncated, exactly as reference_grass_fnv.vert.hlsl does.
cbuffer InstanceDraw : register(b1)
{
    float4 uAlphaState;   // x = test threshold, y = comparison function, z = material alpha
    float4 uRenderState;
    float4 uTextureState; // z bit1 = clamp U, bit2 = clamp V (sampler selection)
    uint4  uTexIndices;   // x = diffuse
    uint   uInstanceBase;
    float2 uUvScroll;
    uint   uWindMatrixValid;
    float4 uSpecular;
    float4 uCameraRight;
    float4 uCameraUp;
    float4 uWind;
    float4 uEffectTint;
    float4 uEffectFalloff;
    float4 uEnvMap;
    float4 uSoftParticle;
    float4 uTallGrassWind;
    float4 uSpecularLodBounds;
    float4 uSpecularLodParams;
};

StructuredBuffer<float4x4> uInstanceWorlds : register(t8);
#else
// Prefix of the shared PerDraw CB (b1). Declaring only the leading fields is the established
// practice in this shader family and is layout-safe: HLSL reads the same byte offsets.
cbuffer PerDraw : register(b1)
{
    float4x4 uWorld;
    float4 uAlphaState;   // x = test threshold, y = comparison function, z = material alpha
    float4 uRenderState;
    float4 uTextureState; // z bit1 = clamp U, bit2 = clamp V (sampler selection)
    uint4  uTexIndices;   // x = diffuse
};
#endif

// Shared Atmosphere CB (b3). Retail CTAB mapping for the three fields this VS consumes:
// uSunDirIntensity.xyz = DiffuseDir, uSunColorLighting = DiffuseColor (w = lightingEnabled),
// uAmbientColor.rgb = AmbientColor.
#include "atmosphere.hlsli"

struct VSInput
{
    float3 aPosition    : TEXCOORD0;
    float3 aNormal      : TEXCOORD1;
    float2 aTexCoord    : TEXCOORD2;
    float4 aVertexColor : TEXCOORD3;
    float3 aTangent     : TEXCOORD4;
    float3 aBitangent   : TEXCOORD5;
};

struct VSOutput
{
    float4 Position : SV_Position;
    float2 vTexCoord : TEXCOORD0;
    // Retail oT4 / oT5.rgb. Kept as SEPARATE interpolants rather than pre-summed because the pixel
    // shader must add them (lit = oT5 + oT4) — folding them here would turn retail's additive
    // composition into whatever the consumer does with a single value.
    nointerpolation float3 vGrassAmbient : TEXCOORD1;
    float3 vGrassDiffuse : TEXCOORD2;
    nointerpolation float4 vAlphaState   : TEXCOORD3;
    nointerpolation float4 vTextureState : TEXCOORD4;
    nointerpolation uint4  vTexIndices   : TEXCOORD5;
    float3 vWorldPos : TEXCOORD6;
    // Retail oT5.w: the two-sided distance envelope, multiplied into the blended alpha by the FS.
    float vGrassDistanceFade : TEXCOORD7;
};

// Retail AlphaParam (c5) is CPU-driven; the recovered fill for its fade-OUT pair (c5.zw) is the
// shipped Oblivion_default.ini [Grass] envelope — fGrassStartFadeDistance=2000 with
// fGrassEndDistance=3000, i.e. range 1000 (TES4 authors an END distance; there is no
// fGrassFadeRange, cross-checked against the Oblivion Remastered PDB setting names). These are the
// SAME values GrassScatterProfile.ForGame(Oblivion) hands the CPU hard cull, which stays
// authoritative at the 3000 end. They are compile-time constants because the envelope is per-game
// static, not per-draw, and the blended PerDraw CB is full at its 256-byte CBV allocation
// (ReferenceRendererConstants12.PerDrawConstants). Raising the distance is a USER decision, not a
// shader default.
static const float GrassFadeOutStart = 2000.0;
static const float GrassFadeOutRange = 1000.0;
// The fade-IN pair (c5.xy) is the CPU's fixed (0, 0): 0x004EBDA0 calls 0x007C2960(0, 0,
// fGrassStartFadeDistance, fGrassEndDistance), giving c5 = (0, 0, 2000, 1000) (OB-GRASS C17). A zero
// range keeps that factor at 1, as retail's rcp(0) does for d > 0 (Inferred from vs_2_0 semantics).
static const float GrassFadeInStart = 0.0;
static const float GrassFadeInRange = 0.0;

/// Retail GRASS2020.vso oT5.w (disassembly lines 86-97):
/// saturate((d - A.x) / A.y) * (1 - saturate((d - A.z) / A.w)).
float EvaluateTes4GrassDistanceFade(float cameraDistance)
{
    float fadeIn = GrassFadeInRange > 0.0
        ? saturate((cameraDistance - GrassFadeInStart) / GrassFadeInRange)
        : 1.0;
    float fadeOut = 1.0 - saturate((cameraDistance - GrassFadeOutStart) / GrassFadeOutRange);
    return fadeIn * fadeOut;
}

/// Retail oT5.rgb: frac(W) * vertex color * saturate(N.L) * DiffuseColor (AddlParams.x = 1). The
/// placement normal is the decoded one, used as decoded (not renormalized, and never above 0.94 in a
/// component, which the CPU decode already respects: a flat-ground tuft lights at 0.94, not 1.0).
float3 EvaluateTes4GrassDiffuse(float3 vertexRgb, float3 placementNormal, float dimmer)
{
    float ndotl = saturate(dot(uSunDirIntensity.xyz, placementNormal));
    float grassScale = uGrassSunColorScale.w > 0.0 ? uGrassSunColorScale.w : 1.0;
    return vertexRgb * dimmer * ndotl * uSunColorLighting.rgb * grassScale;
}

#ifdef GRASS_INSTANCED
VSOutput main(VSInput input, uint instanceId : SV_InstanceID)
#else
VSOutput main(VSInput input)
#endif
{
    VSOutput o;

#ifdef GRASS_INSTANCED
    float4x4 world = uInstanceWorlds[uInstanceBase + instanceId];
#else
    // The per-draw route's billboard and animated matrices keep the placement's w-lanes
    // (GrassInstancePayload.CarryFrom in ReferenceRenderer12), so both routes read one record.
    float4x4 world = uWorld;
#endif
    // The engine's per-instance record: xyz = the decoded normal, w = frac(W), the dimmer.
    float4 payload = world[3];

    float4 worldPos = mul(world, float4(input.aPosition, 1.0));
    // The record lives in the lanes that would otherwise contribute to w; restore the affine value
    // before anything downstream uses it.
    worldPos.w = 1.0;
    o.Position = mul(uViewProj, worldPos);
    o.vWorldPos = worldPos.xyz;
    o.vTexCoord = input.aTexCoord;

    float3 placementNormal = payload.xyz;

    if (uSunColorLighting.w < 0.5)
    {
        // Lighting-off toolbar toggle. Without this arm the toggle would silently stop applying to
        // grass the moment it moved onto its own shader. Mirrors AtmosphereLight's legacy branch,
        // evaluated against the placement normal so grass stays consistent with the terrain.
        float legacyLambert = saturate(dot(placementNormal, normalize(float3(0.5, 0.5, 1.0))));
        o.vGrassAmbient = 0.4.xxx;
        o.vGrassDiffuse = (0.6 * legacyLambert).xxx * input.aVertexColor.rgb;
    }
    else
    {
        o.vGrassAmbient = uAmbientColor.rgb;
        o.vGrassDiffuse = EvaluateTes4GrassDiffuse(input.aVertexColor.rgb, placementNormal, payload.w);
    }

    // Retail's d = length(clipPos) (OB-GRASS C17) with the engine's z_c taken as w (SA-6, see the
    // header): this renderer's reversed-Z clip z is not the engine's.
    float4 clipPos = o.Position;
    o.vGrassDistanceFade = EvaluateTes4GrassDistanceFade(
        sqrt(dot(clipPos.xy, clipPos.xy) + 2.0 * clipPos.w * clipPos.w));

    o.vAlphaState = uAlphaState;
    o.vTextureState = uTextureState;
    o.vTexIndices = uTexIndices;
    return o;
}
