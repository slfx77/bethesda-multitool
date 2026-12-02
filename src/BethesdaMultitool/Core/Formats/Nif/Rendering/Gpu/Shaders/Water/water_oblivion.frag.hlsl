// Oblivion water pixel shader — rebuilt 2026-08-17 against the regenerated permutation dumps
// (tools/GhidraProject/oblivion_water_shaders/*.asm, both decoders agreeing): the body color
// blends Deep→Shallow by the VIEW ANGLE (N·V), the reflection is the engine's RT-free
// WATER003/WATER013 additive composition (body + Schlick·Reflectivity·mix — NO sky term; the
// full crossfade belongs to the planar-RT variants only), and the specular is a single
// saturated sun glint. The normal path follows the machine-bound near variant WATER007
// (surface animation at worldXY/1365.33, ×atten² far flattening at 8192); past the ripple
// envelope the math converges to WATER013's LOD sheet (N=(0,0,1), no textures) by construction.
// Selected by WaterProfile.PixelShaderFile for BethesdaGame.Oblivion.

#include "water_common.hlsli"

float4 main(PSInput input) : SV_Target
{
    float t = uCamPosTime.w;
    // Scene sun: from the shared atmosphere CB when lighting is on (tracks time-of-day/weather),
    // else the static fallback so water is unchanged in the lighting-off state.
    bool lit = uSunColorLighting.w > 0.5;
    float3 sunDir = lit ? normalize(uSunDirIntensity.xyz) : kSunDir;
    float3 sunCol = lit ? uSunColorLighting.rgb : kSunColor;
    // Retail PC writes FUN_00544b00() * 100 into SunDir.w (tes4_sun_position_decompiled.txt
    // 663-664), then WATER007 applies mov_sat to c2.w (oblivion_water_pkg013.asm 388/570).
    // The shared atmosphere CB carries the normalized visibility, so reproduce both operations
    // here: TES4's glint stays fully enabled through all but the final 1% of the sun fade.
    float sunGate = lit ? saturate(uSunDirIntensity.w * 100.0) : 1.0;
    uint noiseIndex = uNoiseParams.x;
    // Surface tile: uSurface0.x is game-resolved by WaterRenderer12.ResolveSurfaceUvScale — for
    // Oblivion the WATER007 VS interpolant t7.zw = worldXY · (3/4096), i.e. a 4096/3 ≈ 1365.33
    // world-unit tile hard-wired in the water VS (oblivion_water_shaders asm; the ini's
    // fSurfaceTileSize=2048 feeds the mesh UV, which WATER007 hands to the DisplacementMap).
    // fNoiseScale remains the ISNOISENORMALMAP normal-DETAIL scale used by the procedural fallback.
    float fUVScale = max(uSurface0.x, 1.0);
    float fNoiseScale = max(asfloat(uNoiseParams.z), 1.0);
    float fMacro = 1.0 / fUVScale;               // surface world tile → UV cycles
    float fDetail = fNoiseScale / fUVScale;      // fine normal-detail scale (procedural fallback)
    float F0 = saturate(uSurface0.y);            // WATR FresnelAmount (TES4 FresnelRI.x)
    float reflectivity = saturate(uSurface0.z);  // WATR ReflectivityAmount (TES4 VarAmounts.y)

    // Surface -> camera (FNV EyePos - worldPos); an orthographic view looks along its forward at every pixel.
    float3 eye = WaterEyeVector(input.vWorldPos);
    float distXY = length(eye.xy);
    float3 V = normalize(eye);

    // FNV depthT = water-column thickness from the scene depth map, normalized over DepthFalloff.
    // When the host hands us the scene depth SRV (uDepthParams.x != 0xFFFFFFFF) we reproduce that
    // exactly: linearize the sampled scene depth and this water fragment's own depth, take the
    // view-space gap, and normalize by DepthFalloffStart/End (uSurface1.yz). Occlusion against
    // nearer opaque geometry: WATER_HARDWARE_OCCLUSION compiles rely on the read-only DSV's
    // per-sample GreaterEqual test (antialiased silhouettes); legacy compiles discard here at
    // pixel rate. Falls back to a view-angle proxy when no depth SRV is set.
    uint depthIndex = uDepthParams.x;
    float depthT;
    float column = 0.0;    // view-space gap to the surface the water is OVER (only when sampled)
    float waterDist = 0.0; // linearized view distance to the water surface (vertical-column conversion)
    if (depthIndex == 0xFFFFFFFFu)
    {
        depthT = saturate(dot(float3(0, 0, 1), V));
    }
    else
    {
        float near = asfloat(uDepthParams.y);
        float far = asfloat(uDepthParams.z);
        uint depthSampleCount = max((uint)uRenderOrigin.w, 1u);
        // sceneNdc is the surface the water is layered OVER, with MSAA occluder samples excluded
        // (see LoadSceneDepth); occluderNdc is the unfiltered nearest, for the clip below only.
        float occluderNdc;
        float sceneNdc = LoadSceneDepth(
            depthIndex, (int2)input.Position.xy, depthSampleCount, input.Position.z, occluderNdc);
        float sceneDist = LinearizeDepth(sceneNdc, near, far);
        waterDist = LinearizeDepth(input.Position.z, near, far);
        column = sceneDist - waterDist;           // >0: water over a floor
#if !WATER_HARDWARE_OCCLUSION
        // 3D-2 tie-break: bias the occlusion test toward KEEPING the water (uDepthParams.w world units) so
        // a shoreline where water and terrain are ~coplanar (column ≈ 0 ± sub-ULP depth noise) resolves to
        // water instead of flickering. The bias is tiny vs DepthFalloff, so genuinely occluded water
        // (column far negative) is still discarded. Hardware-occlusion compiles skip this: the pixel-rate
        // binary clip aliases at MSAA'd mesh silhouettes, while the read-only DSV's GreaterEqual test
        // rejects per sample (and covers the same coplanar tie-break in hardware). This is the one
        // consumer that wants the UNFILTERED nearest sample — it asks "is anything in front of me?",
        // not "what am I over?" — so it tests occluderNdc rather than the shading column.
        clip(LinearizeDepth(occluderNdc, near, far) - waterDist + asfloat(uDepthParams.w));
#endif
        float start = uSurface1.y;                 // DepthFalloffStart
        float end = uSurface1.z;                   // DepthFalloffEnd
        depthT = saturate((column - start) / max(end - start, 1e-3));
    }

    // OBLIV-2 lava: emissive, no Fresnel/reflection/specular. The DATA Shallow/Deep colors are the molten
    // body (bright crust -> darker by depth); output them at full brightness with a slow spatial pulse so a
    // flow reads as lava rather than reflective water. Opaque. uSurface1.w is the lava flag (1 = lava).
    if (uSurface1.w > 0.5)
    {
        float3 lava = lerp(uShallow.rgb, uDeep.rgb, depthT);
        float pulse = 0.9 + 0.1 * sin(t * 1.5 + (input.vWorldPos.x + input.vWorldPos.y) * 0.001);
        // No output saturate: the HDR scene target holds the lava glow (×1.3) so the tonemap rolls
        // it off instead of clipping it flat. The tonemap's own saturate is the final clamp.
        return float4(ApplyFog(lava * pulse * 1.3, input.vWorldPos), 1.0);
    }

    // (An FNV noiseFade ramp used to be declared here and never read. TES4 has no counterpart term:
    //  its far-field flattening IS the squared 1 - distXY/8192 attenuation applied below, which
    //  reaches zero at the same 8192-unit envelope by a different expression.)

    // FNV WATER000 surface normal — engine PS (WATER000.pso lines 90-96), reproduced exactly:
    //   r3 = noise.xyz*2-1 ; r3 = r3*depthT + (0,0,1) ; r3.xy *= distFade ; N = normalize(r3)
    // Adding the (0,0,1) z-bias IN THE SHADER (engine const c7.xxww) — rather than rebuilding
    // z = sqrt(1 - |xy|^2) — is the fix for the harsh "blips": when the summed perturbation magnitude
    // exceeded 1, the rebuilt z collapsed to 0, tilting the normal flat/horizontal and smearing the sun
    // glint into elongated streaks. The z-bias keeps the normal near-vertical, so the surface reads as
    // gentle ripples. The engine pre-composites its 3 noise layers (ISNOISESCROLLANDBLEND) into one
    // texture and taps it once. uNormalIndices.w marks that recovered precomposited input; Skyrim and
    // allocation-failure fallbacks retain the direct authored-layer path below.
    float3 pert;
    // Oblivion's NormalMap path is separate from FNV's precomposited-noise path. WATER000 unpacks
    // the current global water00..31 animation frame directly, attenuates XY by
    // (1-horizontalDistance/8192)^2, then normalizes; it does NOT multiply the normal by the
    // water-column factor or add FNV's (0,0,1) bias. WATR TNAM is the separate DetailMap below.
    if (noiseIndex == 0xFFFFFFFFu)
    {
        pert = float3(RipplePerturb(input.vWorldPos.xy, t), 1.0);
    }
    else
    {
        float2 legacyUv = input.vWorldPos.xy * fMacro + uLegacySurface0.zw * t;
        pert = gWaterTextures[NonUniformResourceIndex(noiseIndex)]
            .Sample(gOblivionWaterSampler, legacyUv).xyz * 2.0 - 1.0;
    }
    // Ripple distance attenuation, ported exactly from WATER000.pso (oblivion_water_pkg019.asm,
    // regenerated 2026-08-08 with the fixed decoder):
    //   def c14, 2, -1, 0, -0.000122070312       (-0.000122070312 = -2^-13 = -1/8192 EXACTLY)
    //   mad_sat r2.w, r1.w, c14.w, -c14.y   -> saturate(1 - dist/8192)
    //   mul r3.w, r2.w, r2.w                -> squared
    //   mul r0.xy, r3.w, r0                 -> perturbation.xy *= atten^2 (Z untouched)
    // The linear term reaches ZERO at exactly 8192 world units — the same two-cell envelope FNV
    // expresses as its noiseFade ramp — and past it the whole far field is intentionally FLAT.
    //
    // CORRECTION 2026-08-08: this comment previously claimed "the asm carries no _sat" and called
    // our saturate() an out-of-envelope guard rather than engine math. That was an artifact of the
    // 2026-07-06 dump, whose decoder dropped every destination modifier (93 saturating
    // instructions across the WATER family printed unsaturated). The shipped bytecode saturates
    // in hardware: saturate() here IS the recovered instruction, verified by raw-token decode
    // (dst token 0x80180002, DSTMOD bit 20 set) and by two independent disassemblers agreeing.
    float oblivionLinearDistanceAtten = saturate(1.0 - distXY * 0.0001220703125);
    float oblivionDistanceAtten = oblivionLinearDistanceAtten * oblivionLinearDistanceAtten;
    pert.xy *= oblivionDistanceAtten;

    // WATER007's local wading normal (pkg013 lines 612-633). The engine samples DisplacementMap s4
    // at t6, decodes both normal sources with 2*x-1, applies the .1 radial floor, lerps the already
    // distance-faded global normal toward the displacement normal, then normalizes ONCE. The host
    // routes this only for TES4 with bUseWaterDisplacements/Ripples enabled and a valid source.
    uint displacementIndex = uOblivionDisplacement.x;
    float displacementRadius = asfloat(uOblivionDisplacement.y);
    float displacementAmount = asfloat(uOblivionDisplacement.z);
    if (uOblivionDisplacement.w != 0u &&
        displacementIndex != 0xFFFFFFFFu &&
        displacementRadius > 0.0 &&
        displacementAmount > 0.0)
    {
        // Retail t6 is the local 0..1 UV of a player-centred 1024-unit quad. World XY is affine on
        // that horizontal mesh, so the camera-as-player proxy can reconstruct the same coordinate
        // without widening every water vertex/instance ABI: centre=.5, edges at +/-512.
        float2 displacementUv =
            (input.vWorldPos.xy - uCamPosTime.xy) * (1.0 / 1024.0) + float2(0.5, 0.5);
        float displacementDistance = length(displacementUv - float2(0.5, 0.5));
        float displacementRamp = saturate(max(
            0.1,
            2.0 * displacementDistance / displacementRadius));
        float displacementWeight = (1.0 - displacementRamp) * displacementAmount;
        if (displacementWeight > 0.0)
        {
            float3 displacementNormal =
                gWaterTextures[NonUniformResourceIndex(displacementIndex)]
                    .Sample(gOblivionWaterSampler, displacementUv).xyz * 2.0 - 1.0;
            pert = lerp(pert, displacementNormal, displacementWeight);
        }
    }
    float3 N = normalize(pert);

    float ndotv = saturate(dot(N, V));


    // Oblivion body color: lerp(Deep, Shallow, N·V) — the view ANGLE picks the body tint
    // (grazing = deep, top-down = shallow); Oblivion's PS has no depth-column body term and no
    // body sun modulation (sun enters via the specular only).
    float3 body = lerp(uDeep.rgb, uShallow.rgb, ndotv);

    // Reflected view vector — used for the sun specular below.
    float3 R = reflect(-V, N);

    // Schlick fresnel: F0 + (1-F0)*(1-NdotV)^5, F0 = WATR FresnelAmount (FresnelRI.x).
    float F = F0 + (1.0 - F0) * pow(1.0 - ndotv, 5.0);
    // VarAmounts.z — the engine's runtime fresnel FLOOR (max(VarAmounts.z, Schlick), WATER000
    // asm 139). DECOMPILE-RESOLVED (Oblivion.exe FUN_00499570 fills the global; FUN_004ed660 is
    // the getter; the console "set water opacity" handler FUN_0050d8e0 writes the same slot):
    // VarAmounts.z = WATR ANAM Opacity / 100 — per water type. Vanilla: DefaultWater 100 (fully
    // floored/opaque), dungeon/sewer/oil waters 85. The recovered max feeds alpha only; applying
    // it to the RGB Fresnel interpolation was the washed-out TES4 mismatch fixed earlier.
    float alphaFresnel = max(asfloat(uNoiseParams.w), saturate(F));

    // Two engine-faithful reflection arms, selected by whether a mirrored-SCENE reflection target
    // is bound (Video settings "Water reflections" ON renders one; uReflectionParams.x = 1):
    //
    //  ON  — WATER007 (the machine-bound planar-RT permutation, oblivion_water_pkg013.asm
    //        586-701): perturb the surface position in WORLD units by the distance-proportional
    //        wobble N.xy · (saturate(d·0.0002)·2496 + 4) (def c13 = 2496/4, c4.z = 0.0002),
    //        project through the mirror view-projection, texldp-style divide, then
    //          refl  = lerp(ReflectionColor, rt, Reflectivity)   (asm 677-680)
    //          color = lerp(body, refl, SchlickF)                (asm 687 — the FULL crossfade)
    //        The crossfade is correct ONLY because the RT holds the mirrored SCENE — feeding it a
    //        sky-only stand-in was the "huge reflections dominating" defect.
    //
    //  OFF — WATER003/WATER013 RT-free composition (003 near / 013 LOD, IDENTICAL sequence):
    //          color = body + F · Reflectivity · lerp(body, ReflectionColor, 1 − Reflectivity)
    //        an ADDITIVE term bounded by the authored ReflectionColor with NO sky term —
    //        body-dominated up close, brightening only toward grazing.
    float3 color;
    if (uWaterReflection.x != 0xFFFFFFFFu && uReflectionParams.x != 0u)
    {
        float wobble = saturate(distXY * 0.0002) * 2496.0 + 4.0;
        float3 reflPos = float3(input.vWorldPos.xy + N.xy * wobble, input.vWorldPos.z);
        float4 reflClip = mul(uReflectionViewProj, float4(reflPos - uRenderOrigin.xyz, 1.0));
        float2 reflUv = reflClip.xy / max(reflClip.w, 1e-4);
        reflUv = float2(reflUv.x * 0.5 + 0.5, reflUv.y * -0.5 + 0.5);
        float3 rt = gWaterTextures[NonUniformResourceIndex(uWaterReflection.x)]
            .SampleLevel(gWaterClampSampler, saturate(reflUv), 0).rgb;
        float3 refl = lerp(uReflection.rgb, rt, reflectivity);
        color = lerp(body, refl, F);
        // WATER007 adds the sun glint UNsaturated (asm 691 is a plain mad) — the HDR target
        // carries the headroom the RT variant was authored against.
        float sunSpec7 = pow(saturate(dot(R, sunDir)), max(uSurface1.x, 1.0));
        color += sunSpec7 * sunCol * sunGate;
    }
    else
    {
        color = body + F * reflectivity * lerp(body, uReflection.rgb, 1.0 - reflectivity);

        // Oblivion single specular: pow(dot(reflect(-V,N), SunDir), Sun Power) × SunColor ×
        // sat(SunDir.w) — no sky-glint term. WATER003/013 add it SATURATED (mad_sat), clamping the
        // composite before the detail lerp and fog; ps_2_1 has no HDR headroom here.
        float sunSpec = pow(saturate(dot(R, sunDir)), max(uSurface1.x, 1.0));
        color = saturate(color + sunSpec * sunCol * sunGate);
    }

    // WATER000.pso asm 116-121/166: WATR TNAM is the separate DetailMap (s2), sampled at the
    // scrolling normal UV plus N.xy*0.1. Its exact blend factor is the UNSQUARED distance term
    // (1-horizontalDistance/8192) times VarAmounts.w = DATA.TextureBlend/100. The normal itself
    // uses the squared distance term above; conflating those two attenuations changes mid-distance
    // detail substantially. A missing/empty TNAM skips this term, matching retail DefaultWater.
    if (uNormalIndices.y != 0xFFFFFFFFu && uLegacySurface1.z != 0.0)
    {
        // SAME UV BASE as the NormalMap — WATER000.pso (oblivion_water_pkg019.asm, regenerated
        // 2026-08-08 with the fixed decoder, cross-checked by two independent disassemblers):
        //   add   r2.xy, t6, c0/*Scroll*/          <- the NormalMap UV (t6 = mesh texcoord0)
        //   texld r0, r2, s1/*NormalMap*/
        //   mad   r1.xy, r3/*N*/, c4.xxxx, r2      <- DetailMap UV = N.xy*0.1 + THAT SAME r2
        //   texld r1, r1, s2/*DetailMap*/
        // with def c4 = (0.1, 0.0002, 2496.0, 4.0): the 0.1 normal offset is exact and WATER000
        // applies no extra divisor between the two samplers.
        // CORRECTION 2026-08-08: this block previously multiplied fMacro by 4.75 citing ini
        // [Water] fTileTextureDivisor, and the first removal rationale called that key
        // "MORROWIND's". Both provenance claims were wrong: Oblivion_default.ini:209 ships
        // fTileTextureDivisor=4.7500 in ITS OWN [Water] section (fSurfaceTileSize=2048 is :210).
        // The key is real; it just does not act between NormalMap and DetailMap in this PS — if
        // it acts anywhere, it is in the engine's water-grid MESH UV generation, which is the
        // still-open recovery item for this file's world-derived UV stand-in.
        float2 detailUv = input.vWorldPos.xy * fMacro + uLegacySurface0.zw * t + N.xy * 0.1;
        float3 detail = gWaterTextures[NonUniformResourceIndex(uNormalIndices.y)]
            .Sample(gOblivionWaterSampler, detailUv).rgb;
        color = lerp(color, detail, oblivionLinearDistanceAtten * uLegacySurface1.z);
    }

    // Oblivion WATER000 shore alpha (pkg019 asm 139-173; def c13=(0.25,-0.2,-0.55), c12.x=1/0.35):
    //   alphaBase = lerp(0.25, max(VarAmounts.z, F), depth)
    //   s         = saturate(1 − (depth − 0.2)/0.35)
    //   alpha     = alphaBase · (1 − s³)            — 0 below 0.2 column, cubic shore fade to 0.55,
    //                                                 then ≈floored fresnel (largely opaque + reflective)
    // The engine's DepthMap is a dedicated 0..1 water-depth target normalized over the ini
    // [Water] uDepthRange = 125 world units (Oblivion_default.ini, adjacent to bUseWaterDepth=1 —
    // INI-derived; the depth-pass generator itself is undecompiled). `column` is a VIEW-SPACE depth
    // gap along the pixel ray, which exaggerates vertical water depth ~2-3× at typical pitches (the
    // old hand-calibrated /512 was silently compensating for that, and left genuinely shallow urban
    // water — IC canals are ≤ 362 units deep — permanently inside the shore-fade band, i.e. mostly
    // transparent). Convert to a VERTICAL column first (world z varies linearly with view depth
    // along a ray), then normalize by uDepthRange so the 0.2..0.55 shore band spans a fixed
    // 25..69 world units of water at every view angle. Without a scene-depth SRV there is no column
    // (the N·V proxy is unrelated and zero at grazing angles, which would erase the surface) —
    // fall back to deep-water behavior (aDepth = 1).
    float verticalColumn = WaterVerticalColumn(column, input.vWorldPos, waterDist);
    float aDepth = (depthIndex == 0xFFFFFFFFu) ? 1.0 : saturate(verticalColumn / 125.0);
    float alphaBase = lerp(0.25, alphaFresnel, aDepth);
    float shoreS = saturate(1.0 - (aDepth - 0.2) * 2.857143);
    float alpha = alphaBase * (1.0 - shoreS * shoreS * shoreS);
    // Oblivion WATER000 surface fog: the engine's payload filler (FUN_007dcbd0, decompiled in
    // tools/GhidraProject/oblivion_water_fog_source_decompiled.txt) fills c9 FogParam AND the fog
    // color from ONE struct — the SCENE fog property (color @+0x20, near @+0x2c, far @+0x30):
    //     FogParam.x = far;  FogParam.y = far − near;  visibility = saturate((far − d) / (far − near))
    // The WATR DATA fog range is the UNDERWATER range (never read by the per-frame WATR filler;
    // DefaultWater authors FogNear = −8192, which fog-washed the whole surface when used here —
    // "water looks like fog"). Keep the linear engine formula on the scene distances; do NOT use
    // ApplyFog (its powered Skyrim curve + far-color lerp is not the recovered TES4 composite).
    if (uFogColorFogEnabled.w > 0.5 && uAtmosphereParams.z > uAtmosphereParams.y)
    {
        float viewDist = length(input.vWorldPos - uCamPosTime.xyz);
        float visibility = saturate((uAtmosphereParams.z - viewDist) /
                                    max(uAtmosphereParams.z - uAtmosphereParams.y, 1.0));
        color = lerp(uFogColorFogEnabled.rgb, color, visibility);
    }
    return float4(color, alpha);
}
