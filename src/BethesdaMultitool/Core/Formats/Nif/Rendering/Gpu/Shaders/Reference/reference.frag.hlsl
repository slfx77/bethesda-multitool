// v3 Phase 3 placed-object pixel shader. Samples the diffuse texture, applies alpha-test for
// foliage / fence / wire-mesh REFRs, modulates by vertex color and Lambert lighting using the
// same hardcoded sun direction as terrain (keeps the scene visually coherent).
//
// 4a — bindless: `textures[]` is an unbounded array indexed by the per-instance
// `TexIndices.x` (diffuse) / `.y` (normal). Slot indices come from
// GpuTextureCache12.Entry.BindlessIndex. NonUniformResourceIndex tells the compiler
// adjacent pixels in a quad may sample different textures (true when bucket walk
// interleaves multiple meshes via ExecuteIndirect in 4b).

// space1 so the unbounded array doesn't collide with the legacy terrain/water SRV table
// or the reference instance root SRV in space0.
Texture2D    textures[]   : register(t0, space1);
// space2 ALIASES the same bindless heap slots as space1 (both ranges start at the table head in
// GpuRootSignature12) — a slot holding a TextureCube SRV (FO4 environment maps) is indexed here
// with the SAME bindless index the 2D array uses elsewhere. Only index a slot through this
// declaration when the C# side has confirmed the promoted descriptor IS a cube (vEnvMap.x >= 0).
TextureCube  cubemaps[]   : register(t0, space2);
// space3 is a third alias over the same descriptor heap for R32_FLOAT multisampled scene depth.
// Per-draw slot encoding selects this declaration only when the descriptor is Texture2DMS.
Texture2DMS<float> depthTexturesMsaa[] : register(t0, space3);
SamplerState sDiffuse     : register(s0); // wrap, anisotropic (set in C#)
SamplerState sNormalMap   : register(s1); // wrap, anisotropic (set in C#)
SamplerState sMorrowindSphere : register(s9); // original NiTextureEffect TRILERP, WRAP/WRAP
SamplerState sPalette     : register(s2); // CLAMP, linear — palette + cubemap lookups
SamplerState sShadowPoint : register(s3); // CLAMP, point — sun-shadow-map depth taps (PCF)
SamplerState sClampUWrapV : register(s4); // BGSM/BGEM TileU off, TileV on
SamplerState sWrapUClampV : register(s5); // BGSM/BGEM TileU on, TileV off
SamplerState sClampUV     : register(s6); // BGSM/BGEM TileU/TileV both off

cbuffer PerFrame : register(b0) { float4x4 uViewProj; }

// Per-sample luminance ceiling for authored emissive/glow output. High enough that every ordinary
// glow product (goo ×2 tint × EmissiveMult 1.2 ≈ 2.4, neon 2-4) passes untouched with bloom-worthy
// headroom, low enough to bound extreme Lighting30 emittance spikes on sub-pixel triangles — the
// distant-mesh "isolated white dot" fireflies. Tuned per the 2026-07-14 hot-pixel audit (~4-8 band).
static const float kEmissiveLumaCap = 6.0;

#include "atmosphere.hlsli"
#include "fo76_lighting.hlsli"
#define TES3_REFERENCE_PLACED_ATTENUATION 1
#include "scene_lighting.hlsli"
#include "fog.hlsli"

// Skyrim BSLightingShader constant fog: q is the linear near→far distance, then the powered amount is
// capped by FNAM max opacity. That SAME amount blends near→far fog color and the surface→fog result.
// Legacy weather binds far=near/max=1, reducing exactly to its old single-color powered fog.
// The surface-to-fog step then depends on the blend class (FNV-SKYFX; ClassicFogRule states the same decode on the
// CPU). blendOperation is the per-draw fog code: bits 0-1 the blend equation (0 standard, 1 additive, 2
// multiplicative), bits 2-3 the family (0 BMT's generic rule, 1 a Fallout 3 / New Vegas BSShaderNoLightingProperty
// shape, 2 every other Fallout 3 / New Vegas draw), bit 4 the engine's Toggles.x / c3.z (destination ONE) and bit 5
// its Toggles.y / c3.w (destination SRC_COLOR). Fallout 3 / New Vegas, read: BSShaderNoLighting sets the toggles
// from the NiAlphaProperty destination nibble with no blend-enable test and fogs c(1 - f) under x and
// lerp(c, 1, saturate(1.5 f)) under y (B1); Lighting30's SM3000-023 group fogs c(1 - f) and lerp(c, 1, f) (B2), its
// _Opt setter gating the toggles on blend enable, the form every non-NoLighting draw takes here (stated
// approximation SA-F1: ShadowLightShader lerps toward its fog input for every class, B3). The additive path is
// lerp(c, 0, f): fog is not disabled there (B4). Other games keep BMT's own rule: ADDITIVE (dst ONE) fades toward
// black, since lerping an added contribution toward the fog color injects fog-colored light at any distance (the
// Strip's night dome washing out the wasteland view, backlog A8); MULTIPLICATIVE (dst * src) toward its white
// neutral. A multiplicative equation clamps its source to the normalized legacy output range first (BMT's rule,
// SA-F5): allowing HDR values above one turns a dimming layer into a glow.
float3 ApplyFog(float3 color, float3 worldPos, float blendOperation)
{
    uint code = (uint)round(blendOperation);
    uint equation = code & 3u;
    if (equation == 2u)
    {
        color = saturate(color);
    }

    if (uFogColorFogEnabled.w < 0.5)
    {
        return color;
    }

    float amount = FogAmountAtDistance(length(worldPos - uCameraPosFogPower.xyz));
    float3 fogRgb = FogColorForAmount(amount);
    uint family = (code >> 2) & 3u;
    if (family == 0u)
    {
        return equation == 1u
            ? color * (1.0 - amount)
            : equation == 2u
                ? lerp(color, 1.0, amount)
                : lerp(color, fogRgb, amount);
    }

    if ((code & 16u) != 0u)
    {
        return color * (1.0 - amount);
    }

    if ((code & 32u) != 0u)
    {
        return lerp(color, 1.0, family == 1u ? saturate(1.5 * amount) : amount);
    }

    return lerp(color, fogRgb, amount);
}

// The blend equation alone (bits 0-1 of the fog code), for the soft-particle neutral.
uint FogBlendEquation(float code) { return ((uint)round(code)) & 3u; }

#include "shadow_sampling.hlsli"

// The ambient light (rgb) that reaches a surface facing unitNormal, at full strength.
float3 AtmosphereAmbient(float3 unitNormal)
{
    // FNV basic SLS lighting: finalRGB = BaseMap * (Ambient + NdotL*Sunlight), ambient at FULL strength.
    // pc_basic_sls_shader_disassembly.txt's `mad r1, NdotL, PSLightColor, AmbientColor` has no scale
    // constant in ANY SLS variant, and Sun::Update stores the NAM0 Ambient band into the light's m_kAmb
    // unscaled (atmosphere_decompiled.txt:1911). An earlier reading applied a 0.3 "ambient scale" here
    // (fRam8323ca10) — REFUTED 2026-07-02: that constant is the LIGHTNING-FLASH ambient boost fraction.
    // Sky::SetColor ADDS 0.3·flashIntensity to the blended band (fadds at atmosphere_decompiled.txt:
    // 3385-3391, clamped to the weather's Lightning Color bytes) and the flash decays to zero within
    // seconds (Sky::Update :4365-4371) — it never multiplies the band. Steady-state engine ambient is the
    // pure time-blended NAM0 Ambient band; the night look is authored INTO the bands (FNV's bright
    // moonlit Night ambient is vanilla-faithful), so no scale is needed for nights either.
    // uAmbientColor.w carries GameProfile.AmbientLightScale (engine value 1.0; kept as a per-game knob);
    // falls back to 1.0 when the slot is unset (legacy/headless paths).
    float kAmbientScale = uAmbientColor.w > 0.0001 ? uAmbientColor.w : 1.0;
    float3 ambient = uAmbientColor.rgb;
    if (uDirectionalAmbientMode.x > 0.5)
    {
        // Skyrim retail BSLightingShader: dp4 each row of the CPU-packed DirectionalAmbient
        // float3x4 against the normalized world-space normal with homogeneous w=1.
        float4 ambientNormal = float4(unitNormal, 1.0);
        ambient = float3(
            dot(uSkyrimDirectionalAmbientRow0, ambientNormal),
            dot(uSkyrimDirectionalAmbientRow1, ambientNormal),
            dot(uSkyrimDirectionalAmbientRow2, ambientNormal));
    }
    else if (uAmbientPositiveX.w > 0.5)
    {
        float3 normalSquared = unitNormal * unitNormal;
        ambient = (unitNormal.x >= 0.0 ? uAmbientPositiveX.rgb : uAmbientNegativeX.rgb) * normalSquared.x +
                  (unitNormal.y >= 0.0 ? uAmbientPositiveY.rgb : uAmbientNegativeY.rgb) * normalSquared.y +
                  (unitNormal.z >= 0.0 ? uAmbientPositiveZ.rgb : uAmbientNegativeZ.rgb) * normalSquared.z;
    }
    return ambient * kAmbientScale;
}

// Per-pixel light factor (rgb) for a world-space normal. When lighting is disabled
// (uSunColorLighting.w == 0) this returns the EXACT legacy flat shade — scalar 0.4 + 0.6*lambert
// against the old fixed sun — so toggling lighting off is pixel-identical to the pre-atmosphere
// viewer. Enabled: colored ambient + sun·(N·L)·sunShadow (shadow = 1.0 whenever the shadow pass
// is off, preserving the exact pre-shadow output), energy-bounded so a fully sunlit surface lands
// near the legacy max (~1.0) instead of blowing out.
float3 AtmosphereLight(
    float3 N, float3 worldPos, float2 pixelPosition, float sunShadow,
    float3 materialEmission, bool hdrActive)
{
    if (uSunColorLighting.w < 0.5)
    {
        float legacyLambert = saturate(dot(N, normalize(float3(0.5, 0.5, 1.0))));
        // Keep the legacy OFF diagnostic byte-identical when emission is zero while retaining the
        // engine's SDR boundary: clamp ambient+emission before adding the direct Lambert term.
        float3 legacyAmbient = 0.4.xxx + materialEmission;
        if (!hdrActive)
        {
            legacyAmbient = min(legacyAmbient, 1.0);
        }
        return max(legacyAmbient + 0.6 * legacyLambert, 0.0);
    }

    // Lighting30Shader::SetupGeometryConstants_Emittance folds no-glow emission into AmbientColor.
    // In SDR it clamps that componentwise sum before direct lights; HDR keeps the authored range.
    float3 ambient = AtmosphereAmbient(normalize(N)) + materialEmission;
    if (!hdrActive)
    {
        ambient = min(ambient, 1.0);
    }

    float ndotl = saturate(dot(N, uSunDirIntensity.xyz));
    float3 shade = ambient +
        uSunColorLighting.rgb * (ndotl * sunShadow) +
        PlacedLightContribution(N, worldPos, pixelPosition);
    // Negative LIGH records subtract illumination but never produce physically meaningless
    // negative scene radiance.
    return max(shade, 0.0);
}

struct PSInput
{
    float4 Position     : SV_Position;
    float3 vWorldNormal : TEXCOORD0;
    float2 vTexCoord    : TEXCOORD1;
    float4 vVertexColor : TEXCOORD2;
    float3 vTangent     : TEXCOORD3;
    float3 vBitangent   : TEXCOORD4;
    nointerpolation float4 vAlphaState  : TEXCOORD5;
    nointerpolation float4 vRenderState : TEXCOORD6;
    nointerpolation float4 vTextureState : TEXCOORD7;
    nointerpolation uint4  vTexIndices  : TEXCOORD8;
    float3 vWorldPos    : TEXCOORD9;
    nointerpolation float4 vSpecular   : TEXCOORD10; // xyz = tint, w = Phong exponent (0 = none)
    nointerpolation float4 vEffectTint    : TEXCOORD11; // rgb = BGEM tint, w = 1 falloff, 2 strip opacity, 3 both
    nointerpolation float4 vEffectFalloff : TEXCOORD12; // startAngle/stopAngle/startOp/stopOp
    nointerpolation float4 vEnvMap        : TEXCOORD13; // x = cube slot (<0 none), y = scale, z = smoothness, w = blend operation
    nointerpolation float4 vSoftParticle  : TEXCOORD14; // encoded depth slot/view, near, far, signed soft depth
    nointerpolation float vSpecularLodFade : TEXCOORD15; // classic FNV direct-sun specular only
    float2 vMorrowindSphereUv : TEXCOORD21;
    float3 vFnvActiveAdtBaseLight : TEXCOORD16; // SLS2000 normalized tangent-space Sun vector
    float vFnvActiveAdtFogAmount : TEXCOORD20; // SLS2000 vertex COLOR1.w, perspective-interpolated
    nointerpolation float4 vHeatmap : TEXCOORD17; // FormID heatmap: rgb = ramp tint, w = active
    bool   IsFrontFace  : SV_IsFrontFace;
};

// Fail-closed fast path for the dominant FO4/FO76-style opaque material tuple. The C# classifier
// admits only wrap-addressed, non-effect, non-emissive materials with declared normal, specular,
// and modern environment maps. Keeping a separate entry signature matters: the all-games shader
// consumes twenty interpolator registers even when most branches are uniformly false, while this
// path carries only the values used by the retained equations.
#if REFERENCE_MODERN_STANDARD
struct ModernStandardPSInput
{
    float4 Position     : SV_Position;
    float3 vWorldNormal : TEXCOORD0;
    float2 vTexCoord    : TEXCOORD1;
    float4 vVertexColor : TEXCOORD2;
    float3 vTangent     : TEXCOORD3;
    float3 vBitangent   : TEXCOORD4;
#if REFERENCE_MODERN_STANDARD_ALPHA_GREATER
    nointerpolation float4 vAlphaState : TEXCOORD5;
#endif
    nointerpolation float4 vRenderState : TEXCOORD6;
    nointerpolation float4 vTextureState : TEXCOORD7;
    nointerpolation uint4 vTexIndices : TEXCOORD8;
    float3 vWorldPos : TEXCOORD9;
    nointerpolation float4 vSpecular : TEXCOORD10;
    nointerpolation float4 vEnvMap : TEXCOORD13;
    nointerpolation float vSpecularLodFade : TEXCOORD15;
#if REFERENCE_MODERN_STANDARD_DOUBLE_SIDED
    bool IsFrontFace : SV_IsFrontFace;
#endif
};
#endif

// Starfield materials currently expose only the diffuse and (when present) derived-normal facts
// needed for an exact specialization. Keep that family separate from REFERENCE_MODERN_STANDARD:
// its eligibility contract requires zero uniform specular power and no specular/environment
// textures, so carrying or evaluating the FO4/FO76 reflection terms would only add dead work.
#if REFERENCE_STARFIELD_DIFFUSE_LIT
struct StarfieldDiffuseLitPSInput
{
    float4 Position     : SV_Position;
    float3 vWorldNormal : TEXCOORD0;
    float2 vTexCoord    : TEXCOORD1;
    float4 vVertexColor : TEXCOORD2;
    float3 vTangent     : TEXCOORD3;
    float3 vBitangent   : TEXCOORD4;
#if REFERENCE_STARFIELD_DIFFUSE_LIT_ALPHA_GREATER
    nointerpolation float4 vAlphaState : TEXCOORD5;
#endif
    nointerpolation float4 vRenderState : TEXCOORD6;
    nointerpolation float4 vTextureState : TEXCOORD7;
    nointerpolation uint4 vTexIndices : TEXCOORD8;
    float3 vWorldPos : TEXCOORD9;
    // CE2-expanded RGB + linear Lerp weight. It is material composition, never opacity.
    nointerpolation float4 vStarfieldMaterialColor : TEXCOORD10;
    // SF-LAYERS Part B: the drawn layer stack's record index (0 = no stack; the draw constant's SoftParticle.y).
    nointerpolation float vStarfieldLayerStack : TEXCOORD14;
#if REFERENCE_STARFIELD_DIFFUSE_LIT_DOUBLE_SIDED
    bool IsFrontFace : SV_IsFrontFace;
#endif
};

// SF-LAYERS Part B: the layer merge (Part A) and the stack draw (record table at t11, space0). Included after
// textures[], sDiffuse, sNormalMap and sClampUV, which the sampling half of the draw include reads.
#include "starfield_layer_stack.hlsli"
#include "starfield_layer_stack_draw.hlsli"
#endif

// Reversed-Z [1,0] depth to positive perspective view distance (world units), identical to
// water.frag's scene-column conversion. Eligible effects explicitly reject occluded fragments and
// feather intersections; a read-only DSV remains bound so all ordinary blends keep hardware depth.
float LinearizeSceneDepth(float ndcZ, float nearPlane, float farPlane)
{
    // A far plane below zero marks a parallel view, whose depth is linear already.
    if (farPlane < 0.0) return lerp(-farPlane, nearPlane, ndcZ);
    return (nearPlane * farPlane) /
        max(nearPlane + ndcZ * (farPlane - nearPlane), 1e-4);
}

float ResolveSceneDepthFeather(PSInput input)
{
    float encodedSlot = input.vSoftParticle.x;
    if (encodedSlot == 0.0)
    {
        return 1.0; // ordinary blend or an ortho/direct-NIF hardware-only path
    }

    bool multisampled = encodedSlot < 0.0;
    uint depthSlot = (uint)(abs(encodedSlot) - 1.0);
    float sceneNdc;
    if (multisampled)
    {
        uint depthWidth, depthHeight, sampleCount;
        depthTexturesMsaa[NonUniformResourceIndex(depthSlot)]
            .GetDimensions(depthWidth, depthHeight, sampleCount);
        sceneNdc = 0.0;
        [loop]
        for (uint sampleIndex = 0; sampleIndex < sampleCount; sampleIndex++)
        {
            // Reversed-Z: the maximum sample is the nearest opaque surface. Choosing it avoids a
            // soft effect bleeding through one covered sample at an MSAA silhouette.
            sceneNdc = max(sceneNdc,
                depthTexturesMsaa[NonUniformResourceIndex(depthSlot)]
                    .Load((int2)input.Position.xy, sampleIndex));
        }
    }
    else
    {
        sceneNdc = textures[NonUniformResourceIndex(depthSlot)]
            .Load(int3((int2)input.Position.xy, 0)).r;
    }
    float sceneDistance = LinearizeSceneDepth(
        sceneNdc, input.vSoftParticle.y, input.vSoftParticle.z);
    float fragmentDistance = LinearizeSceneDepth(
        input.Position.z, input.vSoftParticle.y, input.vSoftParticle.z);
    float sceneGap = sceneDistance - fragmentDistance;

    // Reproduce the scene PSO's reversed-Z GreaterEqual test. A tiny world-space keep bias makes
    // an equal/coplanar tie deterministic without allowing genuinely hidden effects through.
    clip(sceneGap + 0.01);

    float falloffDepth = abs(input.vSoftParticle.w);
    return falloffDepth > 0.0
        ? saturate(max(sceneGap, 0.0) / falloffDepth)
        : 1.0;
}

#if REFERENCE_PROJECTED_DECAL
#include "projected_decal.hlsli"
#define MaterialSample(map, state, uv) map.SampleGrad(state, uv, gDecalUvDx, gDecalUvDy)
#else
#define MaterialSample(map, state, uv) map.Sample(state, uv)
#endif

bool PassAlphaTest(float alpha, float threshold, float functionId)
{
    if (functionId < 0.0) return true;

    int fn = (int)round(functionId);
    if (fn == 0) return true;                  // ALWAYS
    if (fn == 1) return alpha < threshold;     // LESS
    if (fn == 2) return abs(alpha - threshold) <= (0.5 / 255.0); // EQUAL
    if (fn == 3) return alpha <= threshold;    // LEQUAL
    if (fn == 4) return alpha > threshold;     // GREATER
    if (fn == 5) return abs(alpha - threshold) > (0.5 / 255.0);  // NOTEQUAL
    if (fn == 6) return alpha >= threshold;    // GEQUAL
    return false;                              // NEVER / invalid
}

// vTextureState.z is an exact integer bitfield carried through a float constant:
// bit 0 = specular map present, bit 1 = clamp U, bit 2 = clamp V,
// bit 3 = TexIndices.w is a classic Lighting30 glow map, bit 4 = Lighting30 route,
// bit 5 = TallGrassShaderProperty (consumed by the reference vertex shaders),
// bit 6 = classic FO3/FNV environment pass, bit 7 = TexIndices.z is its custom mask,
// bit 9 = classic SLS2058/bit-21 window-reflection direction, bit 10 = FNV active
// ID193/BSSM_ADT zero-local-light route, bit 11 = its Toggles.x vertex-RGB branch,
// bit 12 = FNV runtime TallGrass no-sun-shadow (retail's GRASS pixel-shader family never
// samples a sun/world shadow map; set only on the FNV branch of ResolveTextureState),
// bit 13 = FO3/FNV runtime SpeedTree LEAF-CARD no-sun-shadow (retail STLEAF*.vso declare no
// shadow input at all and STLEAF2000/2001.pso bind only DiffuseMap),
// bit 14 = the classic env texture is a TES3/TES4-era NiTextureEffect 2D SPHERE map sampled
// from the view-space reflection vector via textures[], never the cubemaps[] alias
// bit 15 = TexIndices.z is Starfield layer-0 slot-2 opacity (RED coverage, never tint alpha),
// bit 16 = regular-lighting FO4/FO76 BGSM emission (EffectFalloff.xyz factor, .w glow slot + 1),
// bit 17 = TREE_ANIM, bit 18 = FO4 bendable-spline wind
// (vertex alpha is wind displacement data, never pixel coverage)
// bits 20/21/22 = original TESV skin / model-space normal / authored Facegen head,
// bit 23 = a Fallout 4 BSLightingShaderProperty surface drawn with the read Fallout4.exe light pass (FO4-MATERIALS;
// vSpecular then carries constant 1 = smoothness, specular scale, backlight, rolloff, and vEnvMap.y the env scale).
// Without bit 20, bit 22 marks a Fallout 4 or 76 actor's skin and EffectFalloff is the body color and its weight.
// Facegen head uses EffectFalloff.z/w for detail/tint descriptor indices; x/y retain SSS parameters.
// (bit 8 is classic parallax).
uint MaterialTextureFlags(float packedState)
{
    return (uint)round(packedState);
}

// bit 19 = a positive resident TES4 actor-hair LayerMap in TexIndices.z.
bool HasOblivionHairLayer(float packedState)
{
    return (((uint)round(packedState)) & 524288u) != 0u;
}

bool HasMaterialSpecularMap(float packedState)
{
    return (MaterialTextureFlags(packedState) & 1u) != 0u;
}

bool HasLighting30GlowMap(float packedState)
{
    return (MaterialTextureFlags(packedState) & 8u) != 0u;
}

bool IsLighting30Material(float packedState)
{
    return (MaterialTextureFlags(packedState) & 16u) != 0u;
}

bool HasClassicEnvironmentMap(float packedState)
{
    return (MaterialTextureFlags(packedState) & 64u) != 0u;
}

bool HasStarfieldOpacityMap(float packedState)
{
    return (MaterialTextureFlags(packedState) & 32768u) != 0u;
}

bool HasBgsmEmission(float packedState)
{
    return (MaterialTextureFlags(packedState) & 65536u) != 0u;
}

bool IsTreeAnimationMaterial(float packedState)
{
    return (MaterialTextureFlags(packedState) & 131072u) != 0u;
}

bool IsBendableSplineWindMaterial(float packedState)
{
    return (MaterialTextureFlags(packedState) & 262144u) != 0u;
}

bool HasClassicEnvironmentMask(float packedState)
{
    return (MaterialTextureFlags(packedState) & 128u) != 0u;
}

bool HasClassicParallax(float packedState)
{
    return (MaterialTextureFlags(packedState) & 256u) != 0u;
}

bool UsesClassicEnvironmentWindowReflection(float packedState)
{
    return (MaterialTextureFlags(packedState) & 512u) != 0u;
}

bool UsesFnvActiveAdtBaseLighting(float packedState)
{
    return (MaterialTextureFlags(packedState) & 1024u) != 0u;
}

bool UsesFnvActiveAdtBaseVertexColor(float packedState)
{
    return (MaterialTextureFlags(packedState) & 2048u) != 0u;
}

bool HasFnvGrassNoSunShadow(float packedState)
{
    return (MaterialTextureFlags(packedState) & 4096u) != 0u;
}

bool HasSpeedTreeLeafNoSunShadow(float packedState)
{
    return (MaterialTextureFlags(packedState) & 8192u) != 0u;
}

bool HasClassicSphereMapEnvironment(float packedState)
{
    return (MaterialTextureFlags(packedState) & 16384u) != 0u;
}

// Skyrim (CachedSubmesh12.SkyrimLane): the two low bits of vEnvMap.z tell how the surface reflects (1 as usual, 2 around
// the middle of an eyeball), the rest is the slot + 1 of its back light.
uint SkyrimReflection(float lane)
{
    return (uint)max(lane, 0.0) & 3u;
}

// Skyrim's soft light: the positive difference of two smoothsteps, one of them reaching past the edge of the light.
float SkyrimSoftLight(float facing, float rolloff)
{
    float a = saturate(facing);
    float u = saturate((facing + rolloff) / (1.0 + rolloff));
    return saturate(u * u * (3.0 - 2.0 * u) - a * a * (3.0 - 2.0 * a));
}

// bit 23 = Fallout 4 BSLightingShaderProperty surface (FO4-MATERIALS; fo4_lighting.hlsli).
bool IsFallout4Lighting(float packedState)
{
    return (MaterialTextureFlags(packedState) & 8388608u) != 0u;
}

// bit 22 without bit 20 = a Fallout 4 or 76 actor's skin (fo4_lighting.hlsli, Fo4SkinTint).
bool IsFallout4SkinTint(float packedState)
{
    return (MaterialTextureFlags(packedState) & 5242880u) == 4194304u;
}

// EffectTint.w -1 = Fallout 4 (bit 23) or 76 hair; EffectFalloff.w is its strand texture's index + 1, or 0.
bool HasHairLight(float4 effectTint)
{
    return effectTint.w < -0.5;
}

// Specular.w -2 = a Fallout 76 surface with both of its light textures loaded; Specular.x is the index of _l + 1 and
// Specular.y says how _r is stored (0 = as it is, 1 = sRGB, 2 = one channel).
bool HasFallout76Surface(float4 specular)
{
    return specular.w < -1.5 && specular.w > -3.0;
}

float4 SampleMaterialTexture(uint slot, float2 uv, float packedState)
{
    uint addressing = (MaterialTextureFlags(packedState) >> 1u) & 3u;
    if (addressing == 1u)
        return MaterialSample(textures[NonUniformResourceIndex(slot)], sClampUWrapV, uv);
    if (addressing == 2u)
        return MaterialSample(textures[NonUniformResourceIndex(slot)], sWrapUClampV, uv);
    if (addressing == 3u)
        return MaterialSample(textures[NonUniformResourceIndex(slot)], sClampUV, uv);
    return MaterialSample(textures[NonUniformResourceIndex(slot)], sDiffuse, uv);
}

float4 SampleMaterialNormal(uint slot, float2 uv, float packedState)
{
    uint addressing = (MaterialTextureFlags(packedState) >> 1u) & 3u;
    if (addressing == 1u)
        return MaterialSample(textures[NonUniformResourceIndex(slot)], sClampUWrapV, uv);
    if (addressing == 2u)
        return MaterialSample(textures[NonUniformResourceIndex(slot)], sWrapUClampV, uv);
    if (addressing == 3u)
        return MaterialSample(textures[NonUniformResourceIndex(slot)], sClampUV, uv);
    return MaterialSample(textures[NonUniformResourceIndex(slot)], sNormalMap, uv);
}

// FO3/FNV SM3003 AnisoMap lookup (textures\effects\aniso.dds, Fallout3.exe fo3_decomp2.txt:1794-1797): the alpha at
// float2(dot(N', L), dot(N', H)) (SM3003.pso:90, 92, 104, 111). The engine's address mode for its s4 is unread and the
// coordinates are dot products in -1..1, so this samples with clamp (sClampUV, s6; DESIGN-2 OPEN 2).
float SampleFalloutHairAniso(uint slot, float2 uv)
{
    return textures[NonUniformResourceIndex(slot)].Sample(sClampUV, uv).a;
}

float CalculateMaterialTextureLod(uint slot, float2 uv, float packedState)
{
    uint addressing = (MaterialTextureFlags(packedState) >> 1u) & 3u;
    if (addressing == 1u)
        return textures[NonUniformResourceIndex(slot)].CalculateLevelOfDetail(sClampUWrapV, uv);
    if (addressing == 2u)
        return textures[NonUniformResourceIndex(slot)].CalculateLevelOfDetail(sWrapUClampV, uv);
    if (addressing == 3u)
        return textures[NonUniformResourceIndex(slot)].CalculateLevelOfDetail(sClampUV, uv);
    return textures[NonUniformResourceIndex(slot)].CalculateLevelOfDetail(sDiffuse, uv);
}

// PC-final SM3004 simple parallax. Height is sampled ONCE at the original UV, then the exact
// hardcoded `(height * 0.04 - 0.02)` offset is projected through the normalized tangent-space
// eye vector. The serialized BSShaderPPLightingProperty POM scale is not part of this permutation.
float2 ResolveClassicParallaxUv(PSInput input)
{
    if (!HasClassicParallax(input.vTextureState.z))
    {
        return input.vTexCoord;
    }

    float tangentLengthSquared = dot(input.vTangent, input.vTangent);
    float bitangentLengthSquared = dot(input.vBitangent, input.vBitangent);
    float normalLengthSquared = dot(input.vWorldNormal, input.vWorldNormal);
    float3 basisLengthSquared = float3(
        tangentLengthSquared, bitangentLengthSquared, normalLengthSquared);
    if (!all(isfinite(basisLengthSquared)) ||
        min(tangentLengthSquared, min(bitangentLengthSquared, normalLengthSquared)) <= 1e-8)
    {
        return input.vTexCoord;
    }

    float3 tangent = input.vTangent * rsqrt(tangentLengthSquared);
    float3 bitangent = input.vBitangent * rsqrt(bitangentLengthSquared);
    float3 geometricNormal = input.vWorldNormal * rsqrt(normalLengthSquared);
    float3 eyeMinusWorldPosition = uCameraPosFogPower.xyz - input.vWorldPos;
    if (!all(isfinite(eyeMinusWorldPosition)))
    {
        return input.vTexCoord;
    }

    float3 viewTs = float3(
        dot(tangent, eyeMinusWorldPosition),
        dot(bitangent, eyeMinusWorldPosition),
        dot(geometricNormal, eyeMinusWorldPosition));
    float viewTsLengthSquared = dot(viewTs, viewTs);
    if (!isfinite(viewTsLengthSquared) || viewTsLengthSquared <= 1e-8)
    {
        return input.vTexCoord;
    }

    viewTs *= rsqrt(viewTsLengthSquared);
    float height = SampleMaterialTexture(
        input.vTexIndices.z, input.vTexCoord, input.vTextureState.z).r;
    return input.vTexCoord + viewTs.xy * (height * 0.04 - 0.02);
}

#if REFERENCE_MODERN_STANDARD
float4 main(ModernStandardPSInput input) : SV_Target
{
    // This PSO family is main-scene only. Water-mirror replay maps every specialized PSO back to
    // an established uber mirror twin, where the non-neutral clip plane remains enforced. Omitting
    // the main pass's identically-neutral clip here leaves opaque variants free of any discard and
    // restores the hardware's clean early-Z path; cutout variants retain only their authored test.

    // Eligibility guarantees wrap addressing and no palette/parallax/effect route.
    float4 sample = textures[NonUniformResourceIndex(input.vTexIndices.x)]
        .Sample(sDiffuse, input.vTexCoord);
#if REFERENCE_MODERN_STANDARD_ALPHA_GREATER
    // Retail TREE_ANIM PS 0x01800801 does not declare COLOR0 alpha: output alpha is
    // DiffuseSampler.a * material alpha. The raw vertex alpha remains available to the VS as its
    // wind-displacement weight, but never thins the cutout silhouette.
    float sampleAlpha = saturate(sample.a * ((IsTreeAnimationMaterial(input.vTextureState.z) ||
                                              IsBendableSplineWindMaterial(input.vTextureState.z))
        ? input.vAlphaState.z
        : input.vVertexColor.a));
    // Byte-for-byte predicate used by PassAlphaTest for function 4 (GREATER).
    if (!(sampleAlpha > input.vAlphaState.x)) discard;
#endif

    float3 normal = normalize(input.vWorldNormal);
    bool flipTangentBasis = false;
#if REFERENCE_MODERN_STANDARD_DOUBLE_SIDED
    flipTangentBasis = !input.IsFrontFace;
    if (flipTangentBasis)
    {
        normal = -normal;
    }
#endif

    float4 normalSample = textures[NonUniformResourceIndex(input.vTexIndices.y)]
        .Sample(sNormalMap, input.vTexCoord);
    float3 mapN;
    if (input.vTextureState.x > 0.5)
    {
        // BC5_SNORM SRVs already return signed XY. BC5_UNORM still needs the conventional
        // [0,1] -> [-1,1] remap. TextureState.x carries the live cache entry's decode mode.
        float2 xy = input.vTextureState.x > 1.5
            ? normalSample.rg
            : normalSample.rg * 2.0 - 1.0;
        mapN = float3(xy, sqrt(saturate(1.0 - dot(xy, xy))));
    }
    else
    {
        mapN = normalSample.rgb * 2.0 - 1.0;
    }

    // A declared FO4/FO76 specular map is part of the classifier contract, so the generic
    // material-bit test and default-mask route are both impossible here.
    float2 specSample = textures[NonUniformResourceIndex(input.vTexIndices.z)]
        .Sample(sDiffuse, input.vTexCoord).rg;
    float specMask = specSample.r;
    float specSmoothScale = specSample.g;

    mapN.xy *= input.vRenderState.z;
    float tLenSq = dot(input.vTangent, input.vTangent);
    float bLenSq = dot(input.vBitangent, input.vBitangent);
    if (tLenSq > 1e-6 && bLenSq > 1e-6)
    {
        float3 T = input.vTangent * rsqrt(tLenSq);
        float3 B = input.vBitangent * rsqrt(bLenSq);
        if (flipTangentBasis)
        {
            B = -B;
        }
        float3x3 TBN = float3x3(T, B, normal);
        normal = normalize(mul(mapN, TBN));
    }

    float sunShadow = uSunColorLighting.w >= 0.5
        ? ShadowFactor(input.vWorldPos)
        : 1.0;
    bool hdrActive = uSkyHorizon.w >= 0.5;
    float3 shade = AtmosphereLight(
        normal, input.vWorldPos, input.Position.xy, sunShadow, 0.0, hdrActive);
    float3 lit = sample.rgb * shade * input.vVertexColor.rgb;

    // Reuse the identical normalized view vector across the two retained modern reflection terms.
    float3 V = normalize(uCameraPosFogPower.xyz - input.vWorldPos);
    if (uSunColorLighting.w >= 0.5 && input.vSpecular.w > 0.0 && specMask > 0.0)
    {
        float3 H = normalize(uSunDirIntensity.xyz + V);
        float specTerm = pow(saturate(dot(normal, H)), max(input.vSpecular.w, 1.0));
        float spec = specMask * specTerm * input.vSpecularLodFade;
        float ndotl = dot(normal, uSunDirIntensity.xyz);
        if (ndotl <= 0.2) spec *= max(ndotl + 0.5, 0.0);
        lit += uSunColorLighting.rgb * (spec * uSunDirIntensity.w * sunShadow);
        // Preserve the uber shader's pre-environment per-sample ceiling.
        lit = min(lit, 1.0);
    }

    // Classification uses the AUTHORED environment-map capability, not residency. The x/y gate
    // remains so a cold 2D placeholder never gets indexed through the TextureCube alias and late
    // cube promotion starts contributing without rebuilding the batch.
    if (uSunColorLighting.w >= 0.5 && input.vEnvMap.x >= 0.0 && input.vEnvMap.y > 0.0 &&
        specMask > 0.0)
    {
        float smoothness = saturate(input.vEnvMap.z * specSmoothScale);
        uint cubeSlot = (uint)input.vEnvMap.x;
        float cubeW, cubeH;
        uint cubeMips;
        cubemaps[NonUniformResourceIndex(cubeSlot)].GetDimensions(0, cubeW, cubeH, cubeMips);
        float3 reflectDir = reflect(-V, normal);
        float3 env = cubemaps[NonUniformResourceIndex(cubeSlot)]
            .SampleLevel(sPalette, reflectDir,
                (1.0 - smoothness) * max((float)cubeMips - 1.0, 0.0)).rgb;
        float nDotV = abs(dot(normal, V));
        float rEnv = 1.0 - min(smoothness, 0.999);
        float kEnv = rEnv * rEnv * 0.5;
        float gEnv = nDotV / (nDotV + kEnv - nDotV * kEnv);
        lit += min(env * saturate(shade) * (input.vEnvMap.y * specMask * gEnv), 1.0);
    }

    // Every admitted material is ordinary non-emissive opaque/cutout, so this is the generic
    // shader's generalized firefly ceiling and normal fog branch after compile-time folding.
    lit = min(lit, 1.0);
    return float4(ApplyFog(lit, input.vWorldPos, 0.0), 1.0);
}

#elif REFERENCE_STARFIELD_DIFFUSE_LIT
float4 main(StarfieldDiffuseLitPSInput input) : SV_Target
{
    // As above, mirror replay never executes this specialized family. The ordinary scene binds the
    // neutral clip plane, so carrying its dynamic clip would add a discard-capable instruction to
    // every pixel without changing coverage and can inhibit early depth rejection.

    // Eligibility guarantees wrap addressing and excludes palette, parallax, effect, emissive,
    // specular-map, and environment-map routes.
    float4 sample = textures[NonUniformResourceIndex(input.vTexIndices.x)]
        .Sample(sDiffuse, input.vTexCoord);
#if REFERENCE_STARFIELD_DIFFUSE_LIT_ALPHA_GREATER
    // CE2 AlphaSettings samples layer-0 texture-set slot 2 RED. Material tint alpha is a Lerp
    // weight and never coverage; the diffuse alpha remains only as a fail-closed legacy fallback.
    float sampleAlpha = HasStarfieldOpacityMap(input.vTextureState.z)
        ? textures[NonUniformResourceIndex(input.vTexIndices.z)].Sample(sDiffuse, input.vTexCoord).r
        : saturate(sample.a);
    // Byte-for-byte predicate used by PassAlphaTest for function 4 (GREATER).
    if (!(sampleAlpha > input.vAlphaState.x)) discard;
#endif

    float3 normal = normalize(input.vWorldNormal);
    bool flipTangentBasis = false;
#if REFERENCE_STARFIELD_DIFFUSE_LIT_DOUBLE_SIDED
    flipTangentBasis = !input.IsFrontFace;
    if (flipTangentBasis)
    {
        normal = -normal;
    }
#endif

    // SF-LAYERS Part B (B12): a draw with a layer stack record (index 1 or more) takes its albedo and its
    // tangent-space normal from the merged stack; every layer, the base included, samples at its own record
    // transform. The cut-out sample above keeps the raw UV0 and s0. The merged normal already carries each
    // layer's normal intensity, so vRenderState.z is not applied again. TBN, light and fog are shared.
    bool starfieldLayerStack = input.vStarfieldLayerStack > 0.5;
    SfStackResult stack = (SfStackResult)0;
    bool applyMapN = false;
    float3 mapN = float3(0.0, 0.0, 1.0);
    if (starfieldLayerStack)
    {
        stack = SfSampleStack((uint)round(input.vStarfieldLayerStack), input.vTexCoord, input.vVertexColor);
        mapN = stack.normal;
        applyMapN = true;
    }
    else if (input.vRenderState.y > 0.5)
    {
        // HasBump remains a uniform per-draw choice within this family. This permits Starfield's
        // diffuse-only and derived-normal materials to share the same four PSOs without a fifth axis.
        float4 normalSample = textures[NonUniformResourceIndex(input.vTexIndices.y)]
            .Sample(sNormalMap, input.vTexCoord);
        if (input.vTextureState.x > 0.5)
        {
            float2 xy = input.vTextureState.x > 1.5
                ? normalSample.rg
                : normalSample.rg * 2.0 - 1.0;
            mapN = float3(xy, sqrt(saturate(1.0 - dot(xy, xy))));
        }
        else
        {
            mapN = normalSample.rgb * 2.0 - 1.0;
        }

        mapN.xy *= input.vRenderState.z;
        applyMapN = true;
    }

    if (applyMapN)
    {
        float tLenSq = dot(input.vTangent, input.vTangent);
        float bLenSq = dot(input.vBitangent, input.vBitangent);
        if (tLenSq > 1e-6 && bLenSq > 1e-6)
        {
            float3 T = input.vTangent * rsqrt(tLenSq);
            float3 B = input.vBitangent * rsqrt(bLenSq);
            if (flipTangentBasis)
            {
                B = -B;
            }
            float3x3 TBN = float3x3(T, B, normal);
            normal = normalize(mul(mapN, TBN));
        }
    }

    float sunShadow = uSunColorLighting.w >= 0.5
        ? ShadowFactor(input.vWorldPos)
        : 1.0;
    bool hdrActive = uSkyHorizon.w >= 0.5;
    float3 shade = AtmosphereLight(
        normal, input.vWorldPos, input.Position.xy, sunShadow, 0.0, hdrActive);
    // TextureState.w tags the two recovered CE2 affine colour operations. Constant Lerp carries
    // shader-ready RGB + weight through the draw constant; vertex Lerp consumes external-mesh C
    // exactly as NifSkope's recovered stf_default shader does. Vertex alpha is shader data here,
    // never coverage. Every other admitted Starfield material retains Multiply. A layer stack
    // candidate's base-layer fallback (SF-LAYERS Part B, B17) adds two Multiply tags because its
    // vertex buffer carries the raw COLOR: -5 multiplies by the constant tint in the material color
    // lane, -6 by the vertex color (the same product as the default arm, tagged so the shadow pass
    // and the shared shader never read its alpha as coverage).
    float3 albedo = input.vTextureState.w == -2.0
        ? lerp(sample.rgb, input.vStarfieldMaterialColor.rgb, input.vStarfieldMaterialColor.a)
        : input.vTextureState.w == -3.0
            ? lerp(sample.rgb, input.vVertexColor.rgb, input.vVertexColor.a)
            : input.vTextureState.w == -5.0
                ? sample.rgb * input.vStarfieldMaterialColor.rgb
                : input.vTextureState.w == -6.0
                    ? sample.rgb * input.vVertexColor.rgb
                    : sample.rgb * input.vVertexColor.rgb;
    if (starfieldLayerStack)
    {
        // The merged stack, re-encoded into the gamma-encoded scene by SfSampleStack (B23).
        albedo = stack.albedo;
    }
    float3 lit = albedo * shade;

    // CE2 stores the lighting result with logarithmic luminance. Preserve values above one
    // in the viewer's scene target so the later display pass can distinguish highlights.
    return float4(ApplyFog(lit, input.vWorldPos, 0.0), 1.0);
}
#else
#if REFERENCE_CAPTURE_COVERAGE
float4 ShadeReferenceCapture(PSInput input)
#elif REFERENCE_PROJECTED_DECAL
float4 ShadeProjectedDecal(PSInput input)
#else
float4 main(PSInput input) : SV_Target
#endif
{
    // Mirror-pass clip plane (b3 uClipPlane, origin-relative space; neutral (0,0,0,1) = no-op).
    clip(dot(input.vWorldPos.xyz, uClipPlane.xyz) + uClipPlane.w);

    // Do this before texture/lighting work. Only explicitly eligible effects carry an encoded depth
    // slot; ordinary transparent draws rely exclusively on the simultaneously bound read-only DSV.
    float sceneDepthFeather = ResolveSceneDepthFeather(input);

    float2 materialUv = ResolveClassicParallaxUv(input);

    float4 sample = SampleMaterialTexture(
        input.vTexIndices.x, materialUv, input.vTextureState.z);

    // Recovered TES4 SM3/SM3LL hair LayerMap. Admission proves actor Hair, raw source
    // green/alpha1 and a positive resident color texture. Keep both filtered inputs independent:
    // filtering a precomposited atlas changes the alpha-weighted strand color. Coverage remains
    // the original BaseMap alpha; neither layer alpha nor normal alpha replaces it.
    if (HasOblivionHairLayer(input.vTextureState.z))
    {
        float4 hairLayer = SampleMaterialTexture(
            input.vTexIndices.z, materialUv, input.vTextureState.z);
        sample.rgb = lerp(sample.rgb, hairLayer.rgb, hairLayer.a);
    }

    // FO4/FO76 grayscale-to-palette (vTextureState.w >= 0 = the material's GradientMapV row): the
    // palette lookup REPLACES the diffuse RGB — the raw base texture is authoring data (FO4's
    // lavender bricks). u = diffuse GREEN channel, v = row × vertexColor RED (fo76utils
    // getDiffuseColor_sRGB_G); the vertex RGB must then NOT re-modulate (red was consumed as the
    // row selector), so it is neutralized here. Alpha is untouched (still drives the cutout).
    float3 vertexRgb = input.vVertexColor.rgb;
    float hairSource = 0.0;
    if (input.vTextureState.w >= 0.0)
    {
        hairSource = sample.r;
        // CLAMP sampler + explicit mip 0 (fo76utils getPixelBC_Inline(u, v, 0)): GradientMapV is
        // commonly exactly 1.0 (bottom palette row) — a wrap sampler wraps v=1.0 back to row 0,
        // which shipped palettes fill with a rainbow hue strip. And the dependent UV (u = diffuse
        // green) has garbage screen-space derivatives, so implicit-mip Sample would blend palette
        // rows together through the mip chain.
        float2 gradUv = float2(sample.g, input.vTextureState.w * input.vVertexColor.r);
        sample.rgb = textures[NonUniformResourceIndex(input.vTexIndices.w)].SampleLevel(sPalette, gradUv, 0).rgb;
        vertexRgb = 1.0;
    }

    // Negative TextureState.w values are CPU-authored material union tags; FO4/FO76
    // gradient rows are non-negative and the ordinary sentinel is -1. Apply CE2's recovered
    // material-wide operation here as well as in the specialized Starfield PS, because valid
    // .mat draws that need blending, decals, non-wrap addressing, or another unaudited feature
    // deliberately fall back to this shared shader. Vertex alpha is the Lerp weight, never coverage,
    // and the two CE2 Multiply fallbacks of a layer stack (SF-LAYERS Part B, B17: -5 constant tint in
    // the EffectFalloff lane, -6 vertex tint; the vertex buffer carries the raw COLOR) never read it either.
    bool starfieldConstantLerp = input.vTextureState.w == -2.0;
    bool starfieldVertexLerp = input.vTextureState.w == -3.0;
    bool starfieldConstantMultiply = input.vTextureState.w == -5.0;
    bool starfieldVertexMultiply = input.vTextureState.w == -6.0;
    bool starfieldMaterialLerp = starfieldConstantLerp || starfieldVertexLerp || starfieldConstantMultiply || starfieldVertexMultiply;
    bool originalSkyrimHair = input.vTextureState.w == -4.0;
    // FO3/FNV hair (FalloutHairMaterialPolicy): -7 is SM3002, -8 is SM3003 with the AnisoMap lobe.
    bool classicFalloutHair = input.vTextureState.w == -7.0 || input.vTextureState.w == -8.0;
    if (starfieldConstantLerp)
    {
        sample.rgb = lerp(sample.rgb, input.vEffectFalloff.rgb, input.vEffectFalloff.a);
        vertexRgb = 1.0;
    }
    else if (starfieldVertexLerp)
    {
        sample.rgb = lerp(sample.rgb, input.vVertexColor.rgb, input.vVertexColor.a);
        vertexRgb = 1.0;
    }
    else if (starfieldConstantMultiply)
    {
        sample.rgb *= input.vEffectFalloff.rgb;
        vertexRgb = 1.0;
    }

    // The vertices of a Skyrim eye carry the direction from the eyeball's middle as their third axis, and in red which way
    // that axis ran (BethesdaViewerSkyrimEyes12).
    bool skyrimEye = HasClassicEnvironmentMap(input.vTextureState.z) &&
        !HasClassicSphereMapEnvironment(input.vTextureState.z) && SkyrimReflection(input.vEnvMap.z) == 2u;
    if (skyrimEye)
    {
        vertexRgb = 1.0;
    }

    bool originalSkyrimSkin = (MaterialTextureFlags(input.vTextureState.z) & (1u << 20u)) != 0u;
    // Normal space is independent of skin tint/SSS. BS100 scenes carry the K5-assumed TESV RBG rule.
    bool modelSpaceNormal = (MaterialTextureFlags(input.vTextureState.z) & (1u << 21u)) != 0u;
    bool originalSkyrimFacegenHead = originalSkyrimSkin &&
        (MaterialTextureFlags(input.vTextureState.z) & (1u << 22u)) != 0u;

    // BGEM effect tint (fo76utils getDiffuseColor_Effect): rgb ×= baseColor × baseColorScale.
    // (1,1,1) for every non-effect material, so this is a no-op outside effect shapes. Without it
    // (and the falloff below) crossed-plane mist blobs rendered full-white on every plane and
    // additively clipped whole scenes.
    if (originalSkyrimSkin)
    {
        float3 d = sample.rgb;
        if (originalSkyrimFacegenHead)
        {
            // Original p800c07: Facegen0 (slot 6) supplies tint, Facegen1 (slot 3) detail.
            // Preserve both authored samples; baked FaceGen does not consume actor QNAM.
            float3 tint = SampleMaterialTexture(
                (uint)input.vEffectFalloff.w, materialUv, input.vTextureState.z).rgb;
            float3 detail = SampleMaterialTexture(
                (uint)input.vEffectFalloff.z, materialUv, input.vTextureState.z).rgb;
            float3 overlay = d * tint;
            overlay += overlay;
            overlay = mad(overlay, -d, overlay);
            overlay = mad(d, d, overlay);
            sample.rgb = overlay * ((detail + float3(1.0 / 255.0, 0.0, 1.0 / 255.0)) * 3.984375);
        }
        else
        {
            // Original FacegenRGBTint overlay, then the literal shader RGB scale.
            sample.rgb = (d * d + 2.0 * d * input.vEffectTint.rgb * (1.0 - d)) *
                float3(1.01171875, 0.99609375, 1.01171875);
        }
    }
    else if (IsFallout4SkinTint(input.vTextureState.z))
    {
        sample.rgb = Fo4SkinTint(sample.rgb, input.vEffectFalloff);
    }
    else if (!originalSkyrimHair && !classicFalloutHair)
    {
        sample.rgb *= input.vEffectTint.rgb;
    }

    if (originalSkyrimHair)
    {
        // TESV Hair pc00001: diffuse lighting uses lerp(1, TintColor, VC.g).
        // Vertex red/blue are not diffuse multipliers; coverage alpha and the independent
        // specular term below keep their original paths. Never substitute diffuse alpha for g.
        vertexRgb = lerp(1.0, input.vEffectTint.rgb, input.vVertexColor.g);
    }

    float3 hairTint = 1.0;
    if (classicFalloutHair)
    {
        // SM3002.pso:152-154 and SM3003.pso:57-60: tint = 2 * (VC.g * (HairTint - 0.5) + 0.5), which is
        // lerp(1, 2 * HairTint, VC.g); vEffectTint carries 2 * HCLR (white without an actor, HairTint 0.5 under
        // DESIGN-2 OPEN 4). Only COLOR0.g is declared (SM3002.pso:12, SM3003.pso:14): red and blue are not
        // multipliers. The albedo is lerp(Base, Layer, Layer.a) * tint (SM3002.pso:155-158, SM3003.pso:249-251).
        hairTint = lerp(1.0, input.vEffectTint.rgb, input.vVertexColor.g);
        vertexRgb = hairTint;
    }

    bool fnvActiveAdtBase = UsesFnvActiveAdtBaseLighting(input.vTextureState.z);
    bool fnvActiveAdtBaseVertexColor = UsesFnvActiveAdtBaseVertexColor(input.vTextureState.z);
    // ClassicFogRule tags Fallout 3 and New Vegas world materials independently of whether fog is enabled.
    bool falloutStandard = (((uint)round(input.vEnvMap.w) >> 2) & 3u) == 2u;
    bool treeAnimation = IsTreeAnimationMaterial(input.vTextureState.z);
    bool bendableSplineWind = IsBendableSplineWindMaterial(input.vTextureState.z);
    // The bounded active ADT route is opaque and Toggles.x consumes vertex RGB only. Its output
    // alpha is BaseMap.a * material alpha (the runtime gate requires material alpha == 1).
    float vertexCoverageAlpha = (treeAnimation || fnvActiveAdtBase || starfieldMaterialLerp)
        ? 1.0
        : input.vVertexColor.a;
    if (bendableSplineWind)
    {
        vertexCoverageAlpha = 1.0;
    }
#if REFERENCE_PROJECTED_DECAL
    float sampleAlpha = HasStarfieldOpacityMap(input.vTextureState.z)
        ? SampleDecalOpacity(input.vTexIndices.z)
        : saturate(sample.a * vertexCoverageAlpha);
#else
    float sampleAlpha = HasStarfieldOpacityMap(input.vTextureState.z)
        ? SampleMaterialTexture(input.vTexIndices.z, materialUv, input.vTextureState.z).r
        : saturate(sample.a * vertexCoverageAlpha);
#endif

    // Alpha-test branch — controlled per-draw so foliage with NiAlphaProperty bit 9 set
    // discards transparent pixels rather than rendering them as opaque. Full NIF comparison
    // function is preserved; function < 0 disables testing for opaque and blended draws.
    // A shape that is BOTH blended (vAlphaState.w > 0.5) AND alpha-tested is depth-writing-blend
    // foliage (e.g. NVSeaPlant02): test the TEXTURE alpha alone, not the vertex-color-modulated
    // alpha. Its (binary) leaf mask must survive the test so only the transparent card background
    // discards, while the low vertex-color alpha stays a soft underwater fade applied to outAlpha —
    // testing the modulated alpha would push the whole leaf below the threshold and blank the plant.
    float testAlpha = treeAnimation
        ? saturate(sampleAlpha * input.vAlphaState.z)
        : input.vAlphaState.w > 0.5 && !HasStarfieldOpacityMap(input.vTextureState.z)
            ? sample.a
            : sampleAlpha;

    bool falloutLeaf = falloutStandard && input.vTextureState.y > 1.5;
    if (falloutLeaf)
    {
        // STLEAF2000/2001 feed DiffuseMap.a directly to the regular alpha test.
        testAlpha = sample.a;
    }
    else if (input.vTextureState.y > 1.5)
    {
        // Other games retain their existing coverage correction on alpha-tested leaf cards.
        float leafLod = CalculateMaterialTextureLod(
            input.vTexIndices.x, materialUv, input.vTextureState.z);
        if (testAlpha > 0.25)
        {
            testAlpha = saturate(testAlpha * (1.0 + leafLod * 0.25));
        }
    }

#if ALPHA_TO_COVERAGE
    // Grass-cutout A2C variant (only ever paired with an AlphaToCoverageEnable + MSAA PSO):
    // GREATER/GEQUAL cutouts trade the binary discard for a screen-space-sharpened coverage
    // gradient written to SV_Target.a — the hardware dithers it across the MSAA samples, so the
    // blade silhouette antialiases. Every other comparison function keeps the plain discard so a
    // mixed batch can never mis-render. The branch condition is per-draw (nointerpolation), so
    // the fwidth below is quad-uniform-safe (no divergent helper lanes).
    // KNOWN LIMITATION (GrassWasteland02 "floating shard", characterized 2026-07-23): GW02 is a
    // dense-bush crossed-quad card whose blade-TOP triangles map to OPAQUE texels of the shared
    // atlas (GrassWastelandComp01.dds bush cell) and render solid at the FINEST mip (an in-shader
    // viz proved coverage=1 at LOD~0, high raw alpha — NOT a coarse-mip average). The solid tops
    // face the camera only when looking DOWN at the grass; eye-level view cuts out correctly. It is
    // NOT a coverage-formula bug (proportional + LOD-gated fades both tried and rejected — they wash
    // near grass and the tops report low LOD). Reproduces identically on PC-Final assets. The
    // dark tint of the tops (unexplained: lighting on up-facing normals vs a dark texel) is the open
    // question; do not re-tune coverage here without that + a retail-engine reference.
    float a2cCoverage = 1.0;
    bool a2cActive = false;
    int a2cFn = (int)round(input.vAlphaState.y);
    if (input.vAlphaState.y >= 0.0 && (a2cFn == 4 || a2cFn == 6))
    {
        // Same Castaño mip alpha-coverage compensation (and load-bearing 0.25 floor) as the SPT
        // leaf path above — grass mips decay alpha with distance identically. Grass never enters
        // the leaf branch (vTextureState.y == 0), so this cannot double-apply.
        float a2cLod = CalculateMaterialTextureLod(
            input.vTexIndices.x, materialUv, input.vTextureState.z);
        float a2cAlpha = testAlpha;
        if (a2cAlpha > 0.25)
        {
            a2cAlpha = saturate(a2cAlpha * (1.0 + a2cLod * 0.25));
        }
        // Sharpen the authored threshold into a ~1px gradient (fwidth BEFORE any discard so the
        // derivative's helper lanes are still live).
        a2cCoverage = saturate(
            (a2cAlpha - input.vAlphaState.x) / max(fwidth(a2cAlpha), 1e-4) + 0.5);
        a2cActive = true;
        if (a2cCoverage <= 0.0) discard;
    }
    else if (!PassAlphaTest(testAlpha, input.vAlphaState.x, input.vAlphaState.y))
    {
        discard;
    }
#else
    if (!PassAlphaTest(testAlpha, input.vAlphaState.x, input.vAlphaState.y)) discard;
#endif

    float3 normal = normalize(input.vWorldNormal);
    // These Fallout material routes light the authored basis on either face of a two-sided triangle. The FO3/FNV hair
    // programs declare no vFace (SM3002.pso:11-20, SM3003.pso:13-23); the tag stands outside the falloutStandard test
    // because the actor viewer passes the generic fog code.
    bool falloutAuthoredBasis = (falloutStandard && (IsLighting30Material(input.vTextureState.z) || fnvActiveAdtBase)) || classicFalloutHair;
    bool flipTangentBasis = input.vRenderState.x > 0.5 && !input.IsFrontFace && !falloutAuthoredBasis;
    // FO4-MATERIALS R7 (C25, DFPrePass PS 0x2): on a back face Fallout4.exe negates only the decoded tangent-space z,
    // so the geometric-normal row flips and T and B do not. The Fallout 4 route therefore keeps the geometric normal
    // here and flips z in Fo4DecodeNormal (or the whole normal when no map perturbs it, the engine's flat default).
    bool fallout4Lighting = IsFallout4Lighting(input.vTextureState.z);
    bool fallout4NormalApplied = false;
    if (flipTangentBasis && !fallout4Lighting)
    {
        normal = -normal;
    }

    // FNV: the normal-map ALPHA channel is the per-texel specular mask (decompile-confirmed in
    // SLS2047.pso — the engine's specular SLS variant). Captured here from the same sample the bump
    // uses; 0 ⇒ no specular (the default when there's no normal map, or for alpha-less BC5).
    float specMask = 0.0;
    // FO3/FNV SM3003 tangent-space n = normalize(2 * (NormalMap.rgb - 0.5)) (SM3003.pso:68-72); flat without a map.
    float3 falloutHairMapN = float3(0.0, 0.0, 1.0);
    // Classic FO3/FNV SLS environment mapping uses this alpha when no custom slot-5 mask exists.
    // The engine's default flat normal is opaque, so shapes without a sampled normal retain 1.
    float normalMapAlpha = 1.0;
    // FO4 _s GREEN channel: per-texel smoothness multiplier (fo76utils drawPixel_FO4:
    // smoothness = material smoothness × _s.G). 1 when no _s map is bound.
    float specSmoothScale = 1.0;
    float fnvActiveAdtBaseNdotL = 0.0;
    if (input.vRenderState.y > 0.5)
    {
        float4 normalSample = SampleMaterialNormal(
            input.vTexIndices.y, materialUv, input.vTextureState.z);
        float3 mapN;
        if (modelSpaceNormal)
        {
            mapN = normalSample.xzy * 2.0 - 1.0;
            normalMapAlpha = normalSample.a;
            // Only the explicit original skin material binds its slot7 mask here.
            if (originalSkyrimSkin)
            {
                specMask = SampleMaterialTexture(
                    input.vTexIndices.z, materialUv, input.vTextureState.z).r;
            }
        }
        else if (fallout4Lighting)
        {
            // C25: xy = rg * 2 - 1 from the map's red and green whatever its format, z rebuilt, no bump scale. A
            // BC5_SNORM view already returns signed values, so it is mapped back to the UNORM range first.
            float2 fallout4Rg = input.vTextureState.x > 1.5 ? normalSample.rg * 0.5 + 0.5 : normalSample.rg;
            mapN = Fo4DecodeNormal(fallout4Rg, !flipTangentBasis);
        }
        else if (input.vTextureState.x > 0.5)
        {
            float2 xy = input.vTextureState.x > 1.5
                ? normalSample.rg
                : normalSample.rg * 2.0 - 1.0;
            mapN = float3(xy, sqrt(saturate(1.0 - dot(xy, xy))));
            // BC5/ATI2 carries no alpha — the per-texel mask lives in the material's _s map,
            // sampled below when bound. No _s map ⇒ mask stays 0 (a uniform mask blows out scenes).
        }
        else
        {
            mapN = normalSample.rgb * 2.0 - 1.0;
            normalMapAlpha = normalSample.a;
            specMask = normalMapAlpha; // DXT5 _n.dds alpha = per-texel specular intensity mask
        }

        // FO4/FO76 specular map (_s.dds): R = per-texel specular mask, replacing the normal-map
        // alpha that BC5 lacks; G = per-texel smoothness (feeds the env-map term's gloss/mip).
        // Bound at TexIndices.z, flagged by vTextureState.z.
        if (HasMaterialSpecularMap(input.vTextureState.z))
        {
            float2 specSample = SampleMaterialTexture(
                input.vTexIndices.z, materialUv, input.vTextureState.z).rg;
            specMask = specSample.r;
            specSmoothScale = specSample.g;
        }

        if (fnvActiveAdtBase)
        {
            // PC-final package013 SLS2000.pso: normalize the unscaled RGB normal sample, consume
            // the interpolated per-vertex normalized light directly without re-normalizing it, and apply
            // the shipped dp3_sat_pp before the Ambient + PSLightColor*NdotL aggregate below.
            float3 activeAdtNormal = normalize(normalSample.rgb * 2.0 - 1.0);
            fnvActiveAdtBaseNdotL = saturate(dot(activeAdtNormal, input.vFnvActiveAdtBaseLight));
        }

        // Bethesda's DDS normals are already in the DirectX convention consumed by the authored
        // tangent/bitangent basis. Green is flipped only when exporting these maps to glTF/OpenGL.
        // The active SLS2000 branch above has no bump-strength constant; this scale belongs only to
        // the viewer's remaining combined-material route.
        if (!originalSkyrimSkin && !modelSpaceNormal && !fallout4Lighting)
        {
            mapN.xy *= input.vRenderState.z;
        }
        if (classicFalloutHair)
        {
            falloutHairMapN = normalize(mapN);
        }

        // Only perturb when there's a usable tangent basis. SpeedTree bark carries a normal map but NO
        // tangents (the tube generator emits none), so vTangent is zero — normalize(0) = NaN, which
        // produced garbage per-pixel normals and a "deformed"/ribboned trunk once culling stopped hiding
        // the bark. With a degenerate tangent, fall back to the geometric normal (flat bark, no bump).
        float tLenSq = dot(input.vTangent, input.vTangent);
        float bLenSq = dot(input.vBitangent, input.vBitangent);
        if (modelSpaceNormal)
        {
            // N/T/B carry posed model Z/X/Y, NOT a UV tangent frame. Preserve the complete
            // weighted linear basis; normalize only the combined sampled model direction.
            normal = normalize(mapN.x * input.vTangent + mapN.y * input.vBitangent +
                mapN.z * input.vWorldNormal);
            if (flipTangentBasis) normal = -normal;
        }
        else if (tLenSq > 1e-6 && bLenSq > 1e-6)
        {
            float3 T = input.vTangent * rsqrt(tLenSq);
            float3 B = input.vBitangent * rsqrt(bLenSq);
            if (skyrimEye)
            {
                B = cross(normal, T) * (input.vVertexColor.r > 0.5 ? 1.0 : -1.0);
            }
            if (flipTangentBasis && !fallout4Lighting)
            {
                B = -B;
            }
            float3x3 TBN = float3x3(T, B, normal);
            normal = normalize(mul(mapN, TBN));
            fallout4NormalApplied = fallout4Lighting;
        }
    }

    if (fallout4Lighting && flipTangentBasis && !fallout4NormalApplied)
    {
        // No map perturbed the normal: the engine's flat default decodes to z ~ 1 and negates it (SA-5).
        normal = -normal;
    }

    // FO4-MATERIALS R7 (C15, C25): _s.R scales the specular mask and _s.G the smoothness; an empty smooth/spec slot is
    // the engine's White default (1, 1), never "no specular".
    float2 fallout4SmoothSpec = float2(1.0, 1.0);
    if (fallout4Lighting && HasMaterialSpecularMap(input.vTextureState.z))
    {
        fallout4SmoothSpec = SampleMaterialTexture(
            input.vTexIndices.z, materialUv, input.vTextureState.z).rg;
    }

    // Fallout 76 (DFPrePass 0416): the part of the light that the surface reflects is missing from its color.
    bool fallout76Surface = HasFallout76Surface(input.vSpecular) && !fallout4Lighting &&
        input.vRenderState.w <= 0.5 && uSunColorLighting.w >= 0.5;
    if (fallout76Surface)
    {
        float3 reflectance = kFo76HairReflectance;
        if (!HasHairLight(input.vEffectTint))
        {
            reflectance = SampleMaterialTexture(input.vTexIndices.z, materialUv, input.vTextureState.z).rgb;
            reflectance = input.vSpecular.y > 1.5
                ? reflectance.rrr
                : input.vSpecular.y > 0.5
                    ? Fo4SrgbToLinear(reflectance)
                    : reflectance;
        }

        float2 smoothOcclusion = SampleMaterialTexture(
            (uint)(input.vSpecular.x - 0.5), materialUv, input.vTextureState.z).rg;
        gFo76Surface.Active = true;
        gFo76Surface.F0 = reflectance;
        gFo76Surface.Roughness = Fo76Roughness(smoothOcclusion.r);
        gFo76Surface.Occlusion = smoothOcclusion.g;
        gFo76Surface.View = normalize(uCameraPosFogPower.xyz - input.vWorldPos);
        sample.rgb *= LightToEncoded(1.0 - reflectance);
    }

    // View-angle falloff of the effect shader: opacity ramps startOpacity→stopOpacity as |N·V| crosses
    // startAngle→stopAngle (cosines; a negative span works through the same formula), eased in and out as in the
    // vertex shaders of Skyrim and Fallout 4. This is what fades an effect plane out at grazing
    // view angles — the term that keeps a crossed-plane mist blob's side planes invisible.
    float viewOpacity = 1.0;
    if (fmod(input.vEffectTint.w, 2.0) > 0.5)
    {
        float3 viewDir = normalize(uCameraPosFogPower.xyz - input.vWorldPos);
        float nv = abs(dot(normal, viewDir));
        float span = input.vEffectFalloff.y - input.vEffectFalloff.x;
        float t = (span * span < 1e-8) ? 0.5 : saturate((nv - input.vEffectFalloff.x) / span);
        viewOpacity = lerp(input.vEffectFalloff.z, input.vEffectFalloff.w, t * t * (3.0 - 2.0 * t));
        sampleAlpha = saturate(sampleAlpha * viewOpacity);
    }

    // Shared atmosphere lighting (rgb). Lighting-off path inside AtmosphereLight reproduces the
    // legacy `0.4 + 0.6*lambert` scalar exactly, so the OFF state is pixel-identical to before.
    // SpeedTree leaf cards need NO special lighting branch here: the engine's STLEAF chain is
    // o1 = dimmer × (Ambient + Diff·saturate(N·L)·SunDimmer) — the per-corner puffed normal comes
    // from the leaf-billboard VS, and the per-leaf canopy-depth dimmer (CIdvBranch::MakeLeaf's
    // LeafVertexColorHelp product) is baked into the vertex color, which multiplies into `lit`
    // below exactly like the engine's packed-attribute frc. (An earlier wrap-lighting stand-in
    // lived here while the dimmer was missing.)
    bool fullBright = input.vRenderState.w > 0.5;
    // The read Fallout 4 light pass runs with scene lighting on; the lighting-off diagnostic keeps the legacy flat shade.
    bool fallout4Lit = fallout4Lighting && !fullBright && uSunColorLighting.w >= 0.5;
    // NoLighting bypasses both scene lighting and its shadow lookup. This is also what keeps that
    // branch entirely independent of Lighting30's IMGS EmissiveMult input. FNV TallGrass draws
    // (runtime bit 12) skip the sun-cascade lookup here: retail shadows only grass's SUN term
    // (GRASS2002.pso), which this shader's single shade term cannot express — the per-game grass
    // shader implements the real split, and this path is its fallback.
    // FO3/FNV SpeedTree LEAF CARDS (runtime bit 13) skip it because retail leaf cards receive no
    // shadow term at all (STLEAF*.vso declare no ShadowProj; STLEAF2000/2001.pso bind only
    // DiffuseMap). They still CAST — this is the receive side only. Suppressing it also removes the
    // per-card bisection caused by the shadow pass re-facing cards to a light-perpendicular basis
    // while this pass faces them at the camera (see RuntimeSpeedTreeLeafNoSunShadowFlag).
    float sunShadow = !fullBright && !fnvActiveAdtBase
            && !HasFnvGrassNoSunShadow(input.vTextureState.z)
            && !HasSpeedTreeLeafNoSunShadow(input.vTextureState.z) && uSunColorLighting.w >= 0.5
        ? ShadowFactor(input.vWorldPos)
        : 1.0;
    // Tracks whether this (non-full-bright) shape carries authored Lighting30 emittance — those
    // keep HDR headroom for bloom and are exempt from the generalized per-sample ceiling below.
    bool authoredGlow = false;
    float3 shade;
    if (fullBright)
    {
        // Emissive / full-bright shapes — unaffected by scene lighting. Their color is the
        // MATERIAL EMISSIVE glow tint (× mult) modulating the texture, the FO3/FNV
        // SHADER_NOLIGHTING output: BarrelPile03's goo sheets are a white radial gradient
        // (shared\shadefade01.dds) × green (0.05, 1, 0) × 2 — without the tint they clip to
        // pure white. The decoder rides the tint in vSpecular.rgb (specular is force-disabled
        // on emissive shapes, so the slot is free); shapes without a material carry (1,1,1).
        // Recovered SLS1003/SLS1004 NoLighting shaders do not bind IMGS EmissiveMult. The exact
        // FalloutNV MemDebug xref is in Lighting30Shader::SetupGeometryConstants_Emittance, where
        // HDR hdrData[3] scales NiMaterial emittance/glow-map constants instead. Applying it here
        // brightened every fullbright dust/effect surface merely because the exterior IMGS is 1.2.
        shade = input.vSpecular.rgb;
    }
    else
    {
        bool lighting30 = IsLighting30Material(input.vTextureState.z);
        bool hasLighting30Glow = lighting30 && HasLighting30GlowMap(input.vTextureState.z);
        bool hdrActive = uSkyHorizon.w >= 0.5;
        float3 emission = 0.0;
        if (lighting30)
        {
            // vEffectFalloff is a layout-preserving union for this mutually-exclusive material
            // family: raw selected RGB (NiMaterial or XEMI) + NiMaterial emission multiplier.
            emission = input.vEffectFalloff.rgb;
            authoredGlow = dot(emission, 1.0) > 0.0;
            if (hdrActive)
            {
                emission *= input.vEffectFalloff.w * uCameraOrigin.w;
            }
            else if (hasLighting30Glow)
            {
                // SDR glow setup clamps EmittanceColor itself. The no-glow path instead clamps the
                // ambient+raw-emission sum inside AtmosphereLight.
                emission = min(emission, 1.0);
            }
        }

        if (fnvActiveAdtBase)
        {
            // Active ID193/BSSM_ADT, package013 SLS2000.pso instruction tail:
            //   dp3_sat NdotL; mad Ambient + PSLightColor*NdotL; max aggregate with zero.
            // It has no bump-strength constant, shadow sampler, placed-light loop, directional
            // ambient cube, emission term, or uAmbientColor.w scale.
            shade = max(
                uAmbientColor.rgb + uSunColorLighting.rgb * fnvActiveAdtBaseNdotL,
                0.0);
        }
        else
        {
            // FO4-MATERIALS SA-7: the Fallout 4 route takes BMT's ambient and placed lights (Lambert) here with the sun
            // removed (a zero sun shadow), and lights the sun through Fo4DirectionalLight below.
            shade = AtmosphereLight(
                normal, input.vWorldPos, input.Position.xy, fallout4Lit ? 0.0 : sunShadow,
                hasLighting30Glow ? 0.0 : emission,
                hdrActive);
            if (fallout76Surface)
            {
                // DFComposite 0032: occlusion takes its share of every light, the sun's and the lamps' too.
                shade *= LightToEncoded(gFo76Surface.Occlusion.xxx);
            }
            if (skyrimEye && uSunColorLighting.w >= 0.5)
            {
                // Special Edition's 0x10000601 takes the ambient light of the eyeball, not of the mapped normal.
                shade += AtmosphereAmbient(normalize(input.vBitangent)) - AtmosphereAmbient(normal);
            }
            if (originalSkyrimSkin && input.vEffectFalloff.y > 0.5 && uSunColorLighting.w >= 0.5)
            {
                // Original pa00c07 Sss, added to the ordinary directional Lambert term before diffuse/VC multiplication. The
                // sun's shadow covers that term only (Special Edition's 0x4006401).
                float soft = SkyrimSoftLight(dot(normal, uSunDirIntensity.xyz), input.vEffectFalloff.x);
                float3 subsurface = SampleMaterialTexture(
                    input.vTexIndices.w, materialUv, input.vTextureState.z).rgb;
                shade += uSunColorLighting.rgb * soft * subsurface;
            }
            if (input.vTextureState.w <= -16.0 && uSunColorLighting.w >= 0.5)
            {
                // SkyrimSideLight: the sun where it does not face the surface, as Special Edition's lit programs with 0x400
                // (soft), 0x800 (rim) and 0x1000 (back) in their id add it. The shadow covers none of it (0x6401, 0x6801, 0x7001).
                uint sideCode = (uint)round(-16.0 - input.vTextureState.w);
                uint backSlot = (uint)max(input.vEnvMap.z, 0.0) >> 2u;
                float facing = dot(normal, uSunDirIntensity.xyz);
                float3 side = 0.0;
                if (sideCode > 0u)
                {
                    float amount = SkyrimSoftLight(facing, (sideCode & 4095u) * 0.01);
                    if (sideCode > 4095u)
                    {
                        float3 toEye = normalize(uCameraPosFogPower.xyz - input.vWorldPos);
                        float outline = max(1.0 - saturate(dot(normal, toEye)), 1e-4);
                        amount += pow(outline, ((sideCode >> 12u) - 1u) * 0.01) * saturate(-dot(toEye, uSunDirIntensity.xyz));
                    }
                    side = amount * SampleMaterialTexture(input.vTexIndices.w, materialUv, input.vTextureState.z).rgb;
                }
                if (backSlot > 0u)
                {
                    side += saturate(-facing) * SampleMaterialTexture(backSlot - 1u, materialUv, input.vTextureState.z).rgb;
                }
                shade += uSunColorLighting.rgb * side;
            }
        }
        if (hasLighting30Glow)
        {
            float3 glow = SampleMaterialTexture(
                input.vTexIndices.w, input.vTexCoord, input.vTextureState.z).rgb;
            shade += glow * emission;
        }
    }

    // Vertex color modulates the diffuse (vertexRgb is pre-neutralized for gradient shapes) —
    // NIFs use it for art-direction tints (e.g. dusty rocks, painted billboards).
    float3 baseLit = sample.rgb * shade;
    // SLS2000 Toggles.x selects BaseMap * vertexRgb * shade; otherwise it omits vertexRgb.
    // ApplyFog below remains the viewer's single common fog stage.
    float3 lit = fnvActiveAdtBaseVertexColor
        ? baseLit * vertexRgb
        : fnvActiveAdtBase
            ? baseLit
            : baseLit * vertexRgb;

    // FO4-MATERIALS R7 to R9 (C25, C27, C28): albedo = diffuse x vertex color, s = sat(smoothness x _s.G),
    // mask = sat(scale x _s.R); the sun through the read light pass; color = albedo x (ambient + acc) + spec.
    float3 fallout4Acc = 0.0;
    float fallout4S = 0.0;
    float fallout4Mask = 0.0;
    float3 fallout4View = float3(0.0, 0.0, 1.0);

    // R20, hair: the strand direction through the authored tangent frame, read against the camera's axes.
    bool hairLit = HasHairLight(input.vEffectTint) && !fullBright && uSunColorLighting.w >= 0.5;
    float hairMask = 0.0;
    float3 hairStrand = normalize(input.vWorldNormal);
    float hairViewX = 0.0;
    float3 hairEye = float3(0.0, 0.0, 1.0);
    if (hairLit)
    {
        hairEye = normalize(uCameraPosFogPower.xyz - input.vWorldPos);
        float3 cameraRight = normalize(uViewProj[0].xyz);
        float3 cameraUp = normalize(uViewProj[1].xyz);
        float3 cameraForward = normalize(cross(cameraRight, cameraUp));
        cameraForward = dot(cameraForward, hairEye) > 0.0 ? -cameraForward : cameraForward;
        float hairTLenSq = dot(input.vTangent, input.vTangent);
        float hairBLenSq = dot(input.vBitangent, input.vBitangent);
        if (input.vEffectFalloff.w > 0.5)
        {
            float3 strandTexel = SampleMaterialTexture(
                (uint)(input.vEffectFalloff.w - 0.5), materialUv, input.vTextureState.z).rgb;
            if (hairTLenSq > 1e-6 && hairBLenSq > 1e-6)
            {
                float3 strand = normalize(fallout4Lighting
                    ? strandTexel * 2.0 - 1.0
                    : float3(strandTexel.rg * 2.0 - 1.0, -1.0));
                hairStrand = normalize(strand.x * input.vTangent * rsqrt(hairTLenSq) +
                    strand.y * input.vBitangent * rsqrt(hairBLenSq) + strand.z * hairStrand);
                hairMask = strandTexel.b;
            }
        }

        if (fallout4Lighting)
        {
            // Fallout 4 keeps the direction in an 8-bit target without negative values, so each view axis is cut at 0.
            hairViewX = max(dot(hairStrand, cameraRight), 0.0);
            hairStrand = hairViewX * cameraRight + max(dot(hairStrand, cameraUp), 0.0) * cameraUp +
                max(dot(hairStrand, cameraForward), 0.0) * cameraForward;
        }
        else if (dot(hairStrand, cameraForward) < 0.0)
        {
            hairStrand = -hairStrand;
        }
    }

    if (fallout4Lit && hairLit)
    {
        // Fallout 4: no smoothness or mask (their target holds the direction) and no rolloff; the light that reaches the
        // palette color is capped by the gray texel, which gives the strands their depth.
        float3 hairAlbedo = sample.rgb * vertexRgb;
        float3 hairSun = uSunColorLighting.rgb * sunShadow;
        float hairNL = dot(normal, uSunDirIntensity.xyz);
        float hairLight = LightToLinear(max(hairNL, 0.0).xxx).x;
        float hairTL = dot(hairStrand, uSunDirIntensity.xyz);
        float hairTV = dot(hairStrand, hairEye);
        float hairDiffuse = LightToEncoded(Fo4HairDiffuse(LightToLinear(hairSource.xxx).x, hairLight, hairTL, hairTV).xxx).x;
        float hairBack = pow(saturate(1.0 - saturate(dot(hairEye, normal))), 0.01) *
            saturate(dot(hairEye, -uSunDirIntensity.xyz)) * saturate(hairNL) * (1.0 - hairViewX);
        lit = hairAlbedo * (shade + hairSun * (hairDiffuse + hairBack) +
            hairSun * hairAlbedo * (hairSource * saturate(-hairNL)));
        lit = LightToEncoded(LightToLinear(lit) +
            LightToLinear(hairSun) * Fo4HairHighlight(hairLight, hairTL, hairTV));
    }
    else if (fallout4Lit)
    {
        float3 fallout4Albedo = sample.rgb * vertexRgb;
        fallout4S = saturate(input.vSpecular.x * fallout4SmoothSpec.g);
        fallout4Mask = saturate(input.vSpecular.y * fallout4SmoothSpec.r);
        fallout4View = normalize(uCameraPosFogPower.xyz - input.vWorldPos);
        float3 fallout4Spec = 0.0;
        Fo4DirectionalLight(normal, uSunDirIntensity.xyz, fallout4View, uSunColorLighting.rgb * sunShadow,
            fallout4Albedo, fallout4S, fallout4Mask, input.vSpecular.z, input.vSpecular.w, fallout4Acc, fallout4Spec);
        lit = fallout4Albedo * (shade + fallout4Acc) + fallout4Spec;
    }

    if (hairLit && !fallout4Lighting && hairMask > 0.0)
    {
        // Fallout 76: the strand light adds to the diffuse light of every pixel the sun reaches, and the ordinary highlight
        // gives way to it by the mask.
        if (dot(normal, uSunDirIntensity.xyz) * sunShadow > 0.0001)
        {
            float3 hairReached = LightToLinear(sample.rgb * vertexRgb * uSunColorLighting.rgb * sunShadow);
            lit = LightToEncoded(LightToLinear(lit) + hairReached * hairMask *
                Fo76HairDiffuse(dot(hairStrand, uSunDirIntensity.xyz), dot(hairStrand, hairEye)));
        }
        specMask *= 1.0 - hairMask;
    }

    if (fallout76Surface)
    {
        // The highlights of the sun and the lamps, and the surroundings in the direction the eye sees reflected. This
        // renderer has no pictures of the surroundings, so the ambient light of that direction stands for them.
        float3 toEye = gFo76Surface.View;
        float sunReached = max(dot(normal, uSunDirIntensity.xyz), 0.0) * sunShadow * (1.0 - hairMask);
        float3 shine = gFo76PlacedHighlight + LightToLinear(uSunColorLighting.rgb) * (sunReached / kFo76SunShare) *
            Fo76Highlight(normal, uSunDirIntensity.xyz, toEye, gFo76Surface.F0, gFo76Surface.Roughness);
        float facing = abs(dot(normal, toEye));
        float2 weights = Fo76ReflectionWeights(gFo76Surface.Roughness, facing);
        shine += LightToLinear(AtmosphereAmbient(reflect(-toEye, normal))) / kFo76AmbientShare *
            (gFo76Surface.F0 * weights.x + weights.y) * Fo76ReflectionOcclusion(facing, gFo76Surface.Occlusion);
        lit = LightToEncoded(LightToLinear(lit) + shine);
    }

    // FO3/FNV hair sun specular, SM3003 (TextureState.w -8, demoted to -7 while the AnisoMap is not resident). It has
    // no Blinn term and never reads NiMaterial glossiness (SM3003.pso:68-116, 247-253):
    //   Ns = normalize(n * 0.5 + (0, 0, 1)) (|c6.xxxx| and |c6.yyzw| at 73, then 74-75, 77);
    //   Nsh = normalize(Ns + (-0.05, 0, 0)) (c4.x at 76, then 78);
    //   A(N') = AnisoMap(float2(dot(N', L), dot(N', H))).a;
    //   sun = (tint * A(Nsh) + 0.7 * A(Ns)) * LightData[0] * max(L.z, 0) * ToggleNumLights.w (101-105, 107, 111-116;
    //   0.7 is c4.z at 112);
    //   the sum is scaled by VC.g and NormalMap.a * LightData[1].w at the end (247-248).
    // The shadow is SM3015's lerp(1, ShadowMap, ShadowMask.x) on the sun term (SM3015.pso:89-91, 114). LightData[1].w
    // is stood in by vSpecularLodFade and ToggleNumLights.w is 1 (DESIGN-2 OPEN 3); the world renderer fades a -8 draw
    // although its vSpecular.w is 0 (TakesSpecularLodFade in FalloutHairMaterialPolicy), and the actor viewer passes 1.
    // The point-light lobes, which take 0.15 * tint + 0.2 (SM3003.pso:57-60, c5 = (0.3, 0.2) on the half tint) on the
    // shifted lobe (88-95), wait for a classic point-light specular (DESIGN-2 OPEN 6). The gate holds only per-draw
    // values, and both AnisoMap lookups run for every pixel of the draw before any per-pixel test, as the listing
    // samples unconditionally: a pixel without a usable tangent basis samples through a zero row and drops the result.
    // The mask is applied at the end, and only a pixel that takes the term gets the per-sample ceiling, as in the sun
    // specular block below. The tangent-space dot products are taken in world space with Ns and Nsh carried through
    // the authored T, B, N without renormalizing.
    if (input.vTextureState.w == -8.0 && uSunColorLighting.w >= 0.5 && input.vRenderState.y > 0.5 &&
        input.vRenderState.w <= 0.5)
    {
        float hairTLenSq = dot(input.vTangent, input.vTangent);
        float hairBLenSq = dot(input.vBitangent, input.vBitangent);
        bool hairBasisUsable = hairTLenSq > 1e-6 && hairBLenSq > 1e-6;
        float3x3 hairTbn = float3x3(
            input.vTangent * rsqrt(max(hairTLenSq, 1e-6)),
            input.vBitangent * rsqrt(max(hairBLenSq, 1e-6)),
            normalize(input.vWorldNormal));
        float3 hairSoftT = normalize(falloutHairMapN * 0.5 + float3(0.0, 0.0, 1.0));
        float3 hairShiftT = normalize(hairSoftT + float3(-0.05, 0.0, 0.0));
        float3 hairSoft = mul(hairSoftT, hairTbn);
        float3 hairShift = mul(hairShiftT, hairTbn);
        float3 hairL = uSunDirIntensity.xyz;
        float3 hairV = normalize(uCameraPosFogPower.xyz - input.vWorldPos);
        float3 hairH = normalize(hairV + hairL);
        float hairShifted = SampleFalloutHairAniso(input.vTexIndices.w,
            float2(dot(hairShift, hairL), dot(hairShift, hairH)));
        float hairSoftened = SampleFalloutHairAniso(input.vTexIndices.w,
            float2(dot(hairSoft, hairL), dot(hairSoft, hairH)));
        if (hairBasisUsable && specMask > 0.0)
        {
            float3 hairLobes = (hairTint * hairShifted + 0.7 * hairSoftened) * uSunColorLighting.rgb *
                max(dot(hairTbn[2], hairL), 0.0) * uSunDirIntensity.w;
            lit += hairLobes * sunShadow * input.vSpecularLodFade * specMask * input.vVertexColor.g;
            // The same per-sample ceiling as the sun specular block below.
            lit = min(lit, 1.0);
        }
    }

    // FNV sun specular — grounded in the engine's specular SLS pixel shader (SLS2047.pso):
    //   spec = NormalMap.a * pow(saturate(N·H), shininess); a soft N·L ramp fades it on grazing/
    //   back-lit faces; the specular color is the LIGHT color (no per-material specular tint).
    // The per-texel mask (normal-map alpha) is the key correctness fix vs the old always-on
    // Blinn-Phong: the engine only highlights where the material's spec mask is bright (metal/wet
    // trim), not the whole surface — which is why specular previously read as far too strong. Gated on
    // scene lighting on, a normal map present (the mask's source), the material's Specular flag
    // (vSpecular.w > 0 via NifSpecularPolicy), a non-zero mask, and a non-emissive shape. The
    // exponent is the authored material glossiness: FNV PC UpdateTogglesConstant reads material+0x38
    // into Toggles.z / c27.z (30 when absent), matching the named Xbox function. LightColors/c3 uses
    // light diffuse/dimmers, not material specular RGB. See fnv-skinned-draw-20261008.md section 10.
    // Skyrim's BSLightingShader has its own highlight, marked by w = -4 - exponent and the same as its skin's: the color
    // and the strength of the material count, nothing fades it toward the dark side and nothing cuts it off.
    bool skyrimHighlight = originalSkyrimSkin || input.vSpecular.w < -3.0;
    if (!fallout4Lighting && uSunColorLighting.w >= 0.5 && input.vRenderState.y > 0.5 &&
        (input.vSpecular.w > 0.0 || skyrimHighlight) && input.vRenderState.w <= 0.5 && specMask > 0.0)
    {
        float3 V = normalize(uCameraPosFogPower.xyz - input.vWorldPos);
        float3 H = normalize(uSunDirIntensity.xyz + V);
        float exponent = originalSkyrimSkin ? input.vSpecular.w
            : skyrimHighlight ? -4.0 - input.vSpecular.w : max(input.vSpecular.w, 1.0);
        float specTerm = pow(saturate(dot(normal, H)), exponent);
        float spec = specMask * specTerm * input.vSpecularLodFade;
        // SLS2047 soft ramp: below N·L 0.2, scale by (N·L + 0.5) (→ 0 by N·L −0.5); full above.
        float ndotl = dot(normal, uSunDirIntensity.xyz);
        if (!skyrimHighlight && ndotl <= 0.2) spec *= max(ndotl + 0.5, 0.0);
        // Specular is pure sun light, so the sun shadow gates it too (×1.0 when shadows are off).
        lit += uSunColorLighting.rgb * (spec * uSunDirIntensity.w * sunShadow) *
            (skyrimHighlight ? input.vSpecular.rgb : 1.0.xxx);
        // Firefly bound: pre-HDR the 8-bit target clamped every MSAA SAMPLE to 1 before the resolve
        // averaged it; the float target lost that, so sub-pixel spec glints on distant silhouettes
        // rode through at full magnitude (the "hot pixels at a distance" regression). Restore the
        // per-sample ceiling exactly where the aliasing lives — this block is gated non-emissive
        // (vRenderState.w <= 0.5), so authored HDR glow (neon/goo) is untouched.
        if (!skyrimHighlight) lit = min(lit, 1.0);
    }

    // FO3/FNV classic PP-lighting environment pass — recovered retail SLS2057 equation:
    //   mask = custom slot-5 RED when present, otherwise normal-map ALPHA
    //   rgb += cube(reflect(-V,N)) * mask * EnvMapScale * AmbientColor.w
    // with optional vertex color modulation. AmbientColor.w is this material's alpha payload.
    // This deliberately has no FO4 _s.G smoothness, Fresnel/geometry term, or explicit cube mip.
    // TES3's ordinary sphere pass selects TEXTURE and blends ONE/ONE after the base pass.
    if (input.vEnvMap.z < 0.0 && HasClassicSphereMapEnvironment(input.vTextureState.z) &&
        input.vEnvMap.x >= 0.0 && uSunColorLighting.w >= 0.5)
    {
        uint sphereSlot = (uint)input.vEnvMap.x;
        lit += textures[NonUniformResourceIndex(sphereSlot)].Sample(sMorrowindSphere, input.vMorrowindSphereUv).rgb;
    }
    else if (uSunColorLighting.w >= 0.5 && HasClassicEnvironmentMap(input.vTextureState.z) &&
        input.vRenderState.w <= 0.5 && input.vEnvMap.x >= 0.0 && input.vEnvMap.y > 0.0)
    {
        float classicEnvMask = normalMapAlpha;
        if (HasClassicEnvironmentMask(input.vTextureState.z))
        {
            classicEnvMask = SampleMaterialTexture(
                input.vTexIndices.z, input.vTexCoord, input.vTextureState.z).r;
        }

        if (classicEnvMask > 0.0)
        {
            float3 V = normalize(uCameraPosFogPower.xyz - input.vWorldPos);
            // SLS2057 ENVMAP uses the ordinary incident vector. BSShaderFlags bit 21 selects
            // SLS2058 ENVMAP_W, whose first normalize negates that vector before reflection.
            float3 reflectDir = UsesClassicEnvironmentWindowReflection(input.vTextureState.z)
                ? reflect(V, normal)
                : reflect(-V, normal);
            if (skyrimEye)
            {
                reflectDir = reflect(-V, normalize(input.vBitangent));
            }
            uint envSlot = (uint)input.vEnvMap.x;
            float3 env;
            if (HasClassicSphereMapEnvironment(input.vTextureState.z))
            {
                // TES3/TES4-era NiTextureEffect ENVIRONMENT_MAP + CG_SPHERE_MAP: a 2D sphere map
                // authored for the fixed-function EYE-SPACE reflection lookup (chrome-ball photo:
                // sky at the top of the image). The PS carries no pure view matrix, so the eye
                // basis is rebuilt per pixel from the view ray and world up (Z-up world): right =
                // up × forward, upv = forward × right, +Z_eye toward the camera. This matches true
                // eye space exactly at screen center and deviates only by the pixel's off-axis
                // angle — imperceptible for glass/window glints — while staying camera-roll-free.
                // UV is the classic sphere-map projection m = 2·sqrt(Rx² + Ry² + (Rz+1)²),
                // uv = R.xy/m + 0.5, with v flipped for D3D's top-down texture convention.
                // C# guarantees this slot is a plain 2D SRV (EnvMapState requires a resident
                // NON-cube for the sphere route), so textures[] is the correct alias here.
                float3 forward = -V;
                float3 rightBasis = cross(float3(0.0, 0.0, 1.0), forward);
                rightBasis = dot(rightBasis, rightBasis) > 1e-6
                    ? normalize(rightBasis)
                    : float3(1.0, 0.0, 0.0);
                float3 upBasis = cross(forward, rightBasis);
                float3 rv = float3(
                    dot(reflectDir, rightBasis),
                    dot(reflectDir, upBasis),
                    dot(reflectDir, V));
                float m = max(
                    2.0 * sqrt(rv.x * rv.x + rv.y * rv.y + (rv.z + 1.0) * (rv.z + 1.0)), 1e-4);
                float2 sphereUv = float2(0.5 + rv.x / m, 0.5 - rv.y / m);
                env = textures[NonUniformResourceIndex(envSlot)].Sample(sPalette, sphereUv).rgb;
            }
            else
            {
                env = cubemaps[NonUniformResourceIndex(envSlot)].Sample(sPalette, reflectDir).rgb;
            }
            // Skyrim's BSLightingShader type 1 (SkyrimReflection 1) adds its reflection times the light that reaches the color.
            float3 envLight = SkyrimReflection(input.vEnvMap.z) != 0u ? shade : vertexRgb * input.vAlphaState.z;
            lit += env * envLight * (classicEnvMask * input.vEnvMap.y);
        }
    }

    // FO4 cubemap environment reflections — the dominant "shiny" term for FO4 metal/gloss
    // (BGSM slot 4 + fEnvironmentMappingMaskScale). Grounded in fo76utils drawPixel_FO4 /
    // calculateLighting_FO4: e = cube(Fo4EnvironmentDirection) at mip (1−smoothness)·maxMip, with
    // smoothness = material smoothness × _s.G; the term adds e · envMapScale · specLevel · g,
    // where specLevel = _s.R (the same per-texel mask specular uses) and
    // g = N·V / (N·V + kEnv − N·V·kEnv), kEnv = (1−smoothness)²/2. Gates: scene lighting on,
    // normal map + _s map bound (fo76utils draws NO env term without textureS), non-emissive,
    // and a PROMOTED TextureCube descriptor (vEnvMap.x stays −1 until the cube is GPU-resident,
    // so this never indexes a 2D descriptor through the cube alias). Fallout 4 has its own term below, and a
    // Fallout 76 surface with its reflectance texture reflects the surroundings instead of a cube of its material.
    // fo76utils multiplies by a constant envColor = 1.0 (its renders are always-day); this viewer
    // modulates by the scene shade factor instead — a labeled stand-in pending an FO4
    // BSLightingShader decompile — so night metal doesn't reflect a daylight cube at full strength.
    if (!fallout4Lighting && uSunColorLighting.w >= 0.5 && input.vRenderState.y > 0.5 &&
        !fallout76Surface && HasMaterialSpecularMap(input.vTextureState.z) &&
        input.vRenderState.w <= 0.5 && input.vEnvMap.x >= 0.0 && input.vEnvMap.y > 0.0 &&
        specMask > 0.0)
    {
        float3 V = normalize(uCameraPosFogPower.xyz - input.vWorldPos);
        float smoothness = saturate(input.vEnvMap.z * specSmoothScale);
        uint cubeSlot = (uint)input.vEnvMap.x;
        float cubeW, cubeH;
        uint cubeMips;
        cubemaps[NonUniformResourceIndex(cubeSlot)].GetDimensions(0, cubeW, cubeH, cubeMips);
        float3 env = cubemaps[NonUniformResourceIndex(cubeSlot)].SampleLevel(sPalette,
            Fo4EnvironmentDirection(V, normal), (1.0 - smoothness) * max((float)cubeMips - 1.0, 0.0)).rgb;
        float nDotV = abs(dot(normal, V));
        float rEnv = 1.0 - min(smoothness, 0.999);
        float kEnv = rEnv * rEnv * 0.5;
        float gEnv = nDotV / (nDotV + kEnv - nDotV * kEnv);
        // Firefly bound (see the sun-specular block): EnvMapScale reaches 8, so the addend is
        // genuinely unbounded — cap it at the old per-sample LDR ceiling. Non-emissive-gated.
        lit += min(env * saturate(shade) * (input.vEnvMap.y * specMask * gEnv), 1.0);
    }

    // FO4-MATERIALS R10 (C28): the Fallout 4 environment, only under Environment_Mapping (a resident cube), weighted
    // 3 x mask x min(1, sqrt(sat(s - 0.3))) x envScale and lit by the diffuse light (BMT's ambient + the sun's acc,
    // owner call 7.4), at lod 6 (1 - s) + depth / 512 with the radial view distance as the depth (SA-14).
    if (fallout4Lit && input.vEnvMap.x >= 0.0 && input.vEnvMap.y > 0.0)
    {
        float fallout4EnvWeight = Fo4EnvironmentWeight(fallout4Mask, fallout4S, input.vEnvMap.y);
        if (fallout4EnvWeight > 0.0)
        {
            uint fallout4CubeSlot = (uint)input.vEnvMap.x;
            float3 fallout4Direction = Fo4EnvironmentDirection(fallout4View, normal);
            float fallout4Lod = Fo4EnvironmentLod(fallout4S, length(uCameraPosFogPower.xyz - input.vWorldPos));
            // The game reads this level even where the cube shrinks on screen and smooths the sparkle over its frames. A
            // still picture has one frame, so the level is never finer than the size on screen asks for.
            fallout4Lod = max(fallout4Lod, cubemaps[NonUniformResourceIndex(fallout4CubeSlot)]
                .CalculateLevelOfDetail(sPalette, fallout4Direction));
            float3 fallout4Env = cubemaps[NonUniformResourceIndex(fallout4CubeSlot)]
                .SampleLevel(sPalette, fallout4Direction, fallout4Lod).rgb;
            lit += fallout4Env * fallout4EnvWeight * (shade + fallout4Acc);
        }
    }

    // Regular FO4/FO76 BGSM glow remains scene-lit and adds its authored emission after the
    // diffuse/specular/environment terms (fo76utils calculateLighting_FO4/FO76 + glowMap). It must
    // not use the full-bright IsEmissive branch. This mutually-exclusive constant union carries
    // effective emissiveColor.rgb * scale in xyz and an optional slot-2 bindless index + 1 in w;
    // keeping the descriptor out of TexIndices.w lets a gradient palette coexist with glow.
    if (HasBgsmEmission(input.vTextureState.z))
    {
        float3 bgsmEmission = input.vEffectFalloff.rgb;
        // Skyrim's BSLightingShader adds its glow to the light, before the surface's color takes it. The lane's w is then
        // negative: -1 without a glow map, else -(slot + 2).
        bool skyrimGlow = input.vEffectFalloff.w < 0.0;
        float bgsmGlowMap = skyrimGlow ? -1.0 - input.vEffectFalloff.w : input.vEffectFalloff.w;
        if (bgsmGlowMap > 0.5)
        {
            uint bgsmGlowSlot = (uint)round(bgsmGlowMap - 1.0);
            bgsmEmission *= SampleMaterialTexture(
                bgsmGlowSlot, materialUv, input.vTextureState.z).rgb;
        }

        if (skyrimGlow)
        {
            bgsmEmission *= sample.rgb * vertexRgb;
        }

        lit += bgsmEmission;
        authoredGlow = dot(bgsmEmission, 1.0) > 0.0;
    }

    // Generalized firefly bound: the sun-specular clamp above only reaches shapes that enter that
    // block (lighting + normal map + specular flag + mask). Matte shapes still alias — sub-pixel
    // triangles at distance modulate sun·(N·L) and the unbounded point-light sum per MSAA sample,
    // which the pre-HDR 8-bit target used to clamp at 1 before the resolve averaged it. Restore
    // that ceiling for every shape without authored glow, after ALL lighting terms. Full-bright
    // NoLighting shapes and Lighting30 emittance keep their HDR headroom (that's bloom's input —
    // flattening it is the regression the HDR program exists to avoid).
    // Active SLS2000 clamps only the aggregate shade's lower bound. Its final RGB has no
    // upper clamp, with fog enabled or disabled; preserve that HDR input to the fog composite.
    // The existing viewer firefly bounds remain unchanged for every fallback material.
    if (!fnvActiveAdtBase)
    {
        if (!fullBright && !authoredGlow)
        {
            lit = min(lit, 1.0);
        }
        else
        {
            // Emissive firefly cap: authored glow keeps HDR headroom for bloom, but a sub-pixel glow
            // triangle (welkynd stones, gate fire, glow-map windows at distance) can ride an extreme
            // Lighting30 emittance product (EmissiveMult × HDR scale × glow map) into single MSAA
            // samples as isolated white dots. Bound its LUMINANCE at a high ceiling — hue-preserving
            // scale, never a flat saturate (that would flatten neon/goo/fire and pre-empt bloom).
            // Ordinary glow (goo ~2.4, neon 2-4) passes untouched.
            float glowLuma = dot(lit, float3(0.299, 0.587, 0.114));
            if (glowLuma > kEmissiveLumaCap)
            {
                lit *= kEmissiveLumaCap / glowLuma;
            }
        }
    }

    // SLS2000 always writes BaseMap.a * AmbientColor.a. The bounded route requires the latter
    // (material alpha) to be exactly one, but BaseMap alpha remains observable in the render target.
    float outAlpha = fnvActiveAdtBase
        ? sampleAlpha
        : input.vAlphaState.w > 0.5
            ? saturate(sampleAlpha * input.vAlphaState.z)
            : 1.0;
    float opacityFeather = sceneDepthFeather;
    if (input.vEffectTint.w > 1.5 && input.vAlphaState.w > 0.5)
    {
        // Skyrim SE's effect pixel shaders 0x180043 and 0x140043: opacity = strip(texture.a, every other opacity
        // together).a. The fade of a soft effect is one of them, and what it leaves below 0.003 is not drawn.
        float fadedOpacity = vertexCoverageAlpha * viewOpacity * sceneDepthFeather;
        if (input.vSoftParticle.w != 0.0) clip(fadedOpacity - 0.003);
        opacityFeather = 1.0;
        float2 stripUv = float2(sample.a, fadedOpacity * input.vAlphaState.z);
        outAlpha = textures[NonUniformResourceIndex(input.vTexIndices.w)].SampleLevel(sPalette, stripUv, 0).a;
    }
#if ALPHA_TO_COVERAGE
    if (a2cActive)
    {
        // SV_Target.a is the coverage mask under AlphaToCoverageEnable — the ROP dithers it
        // across the MSAA samples. RGB replaces covered samples; the PSO preserves greater
        // destination alpha so hair cannot erase the opacity of an already drawn head.
        outAlpha = a2cCoverage;
    }
#endif
    // The recovered ADT fog is one final RGB blend using the interpolated vertex result.
    // Its source-proven finite lane never also runs generic radial fog; output alpha is untouched.
    float3 outputRgb;
    if (fnvActiveAdtBase && uFogColorFogEnabled.w >= 0.5)
    {
        outputRgb = lerp(lit, uFogColorFogEnabled.rgb, input.vFnvActiveAdtFogAmount);
    }
    else
    {
        outputRgb = ApplyFog(lit, input.vWorldPos, input.vEnvMap.w);
    }
    if (input.vHeatmap.w > 0.5)
    {
        // FormID-heatmap debug overlay: REPLACE the lit result with the exact palette color so the
        // hue reads as pure data (authoring order). Fog is deliberately skipped for tinted pixels —
        // hazing toward the fog color would shift the perceived hue with distance and corrupt the
        // read. Alpha-test/coverage above already ran, and outAlpha is kept, so cutout silhouettes
        // and blend fades still shape the tinted surface; the soft-particle feather below remains a
        // pure visibility term on top.
        outputRgb = input.vHeatmap.rgb;
    }
    if (abs(input.vSoftParticle.w) > 0.0)
    {
        if (FogBlendEquation(input.vEnvMap.w) == 2u)
        {
            // Multiplicative dst*src effects disappear toward WHITE, their blend-neutral source.
            outputRgb = lerp(1.0, outputRgb, sceneDepthFeather);
            outAlpha *= opacityFeather;
        }
        else if (input.vSoftParticle.w > 0.0)
        {
            // SRC_ALPHA / SRC_ALPHA_SATURATE equations derive RGB contribution from output alpha.
            outAlpha *= opacityFeather;
        }
        else
        {
            // ONE-source additive (and other color-factor) effects need RGB itself to approach zero.
            outputRgb *= sceneDepthFeather;
            outAlpha *= opacityFeather;
        }
    }
    return float4(outputRgb, outAlpha);
}
#if REFERENCE_CAPTURE_COVERAGE
// A2C consumes output-zero alpha even when its RTV is null. Covered scene samples must
// store opacity one in output one, otherwise resolving applies coverage to alpha twice.
struct ReferenceCaptureOutput
{
    float4 Coverage : SV_Target0;
    float4 Color : SV_Target1;
};

ReferenceCaptureOutput main(PSInput input)
{
    float4 shaded = ShadeReferenceCapture(input);
    ReferenceCaptureOutput output;
    output.Coverage = float4(0.0, 0.0, 0.0, shaded.a);
    output.Color = float4(shaded.rgb, 1.0);
    return output;
}
#endif
#if REFERENCE_PROJECTED_DECAL
struct ProjectedDecalOutput
{
    float4 Color : SV_Target0;
    uint Coverage : SV_Coverage;
};

// The vertex stage gives the box's point and its axes: across in the tangent, down in the bitangent, into the surface in
// the normal, each as long as the box. The point's place in the box is in the coordinates and the red of the color, and
// how strongly the decal shows in the green.
ProjectedDecalOutput main(PSInput input)
{
    gDecalAcross = input.vTangent;
    gDecalDown = input.vBitangent;
    gDecalInto = input.vWorldNormal;
    DecalSurface surface = FindDecalSurface(input.Position, input.vWorldPos,
        float3(input.vTexCoord, input.vVertexColor.r), input.vSoftParticle);

    float opacity = input.vVertexColor.g;
    float2 step = 1.0 / float2(dot(gDecalAcross, gDecalAcross), dot(gDecalDown, gDecalDown));
    float2 stepX = float2(dot(surface.StepX, gDecalAcross), dot(surface.StepX, gDecalDown)) * step;
    float2 stepY = float2(dot(surface.StepY, gDecalAcross), dot(surface.StepY, gDecalDown)) * step;
    PlaceDecalPicture(surface.Uvw.xy, stepX, stepY);

    input.vWorldPos = surface.Position;
    input.vWorldNormal = surface.Normal;
    input.vTangent = normalize(gDecalAcross - surface.Normal * dot(gDecalAcross, surface.Normal));
    input.vBitangent = normalize(gDecalDown);
    input.vTexCoord = gDecalUv;
    input.vVertexColor = 1.0;
    input.vSoftParticle = 0.0;
    input.IsFrontFace = true;

    ProjectedDecalOutput output;
    output.Color = ShadeProjectedDecal(input);
    output.Color.a *= opacity;
    clip(output.Color.a - 4.0 / 255.0);
    output.Coverage = surface.Coverage;
    return output;
}
#endif
#endif
