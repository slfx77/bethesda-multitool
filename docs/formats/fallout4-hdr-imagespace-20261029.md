# Fallout 4 HDR image space (ImageSpaceEffectHDR): eye adaptation, exposure and tonemap

Date 2026-10-29 (read), staged 2026-11-11 (package FO4-NIGHT). Builds: Fallout4.exe 1.10.155 with its PDB ("A"), the
shipped Steam 1.11.240 exe ("Steam"), `Shaders011.fxp` from `Fallout4 - Shaders.ba2` (12,844,936 B), Fallout4.esm
(330,776,576 B). Read by an investigator, verified independently (verifier pass 2: C1 to C20 graded; only CONFIRMED
claims are facts here, a PARTIAL claim only in its confirmed part). Labels: Read, Emulated, Measured, Inferred, Assumed,
Open.

## 1. Why a Fallout 4 night is not black

A night's light inputs are not dark. CommonwealthClear's night DALC mean of the six faces is (18.17, 25.83, 34.00)
bytes, the up face fit (30.67, 43.33, 57.00), SUNLIGHT (53, 70, 87), NAM0 AMBIENT (2, 2, 2) (C18, Measured). Every
group-9 deferred directional pixel shader that evaluates the DALC matrix decodes it by 2.2 (91 of 91, C17), and the
directional light is decoded by 2.2 on the CPU (C13). What makes the night visible is eye adaptation and the tonemap.

## 2. The rules (CONFIRMED)

| id | rule | label |
|---|---|---|
| C1 | `ImageSpaceManager::pInstance` 0x1467220E8; kCurrentEOFData (ImageSpaceData, 176 B) at +0x80; ImageSpaceBaseData 88 B = fHDRDataA[9] at 0, fCinematicDataA[3] at 36, fTintDataA[4] at 48 | Read (A, PDB) |
| C2 | HDR enum: 0 EYE_ADAPT_SPEED, 1 BLOOM_BLUR_RADIUS, 2 BLOOM_THRESHOLD, 3 BLOOM_SCALE, 4 TARGET_LUMINANCE_MIN, 5 TARGET_LUMINANCE_MAX, 6 SUNLIGHT_SCALE, 7 SKY_SCALE, 8 EYE_ADAPT_STRENGTH. By use, [4] is the UPPER exposure bound, [5] the LOWER, [8] the numerator, [1] the curve's E. BMT's IMGS parser reads +16 as AutoExposureMax and +20 as AutoExposureMin, which matches the use | Read |
| C3 | TESImageSpace::Load 0x140399710: HNAM 36 B to +0x20, CNAM 12 B to +0x44, TNAM 16 B to +0x50, DNAM to +0x60; ENAM (56 B) puts e4 into both HDR[4] and HDR[5] and does not write HDR[8]. Census: 292 HNAM records, 1 ENAM-only (DefaultImageSpaceExterior 0x161) | Read + Measured |
| C4 | ImageSpaceEffectHDR::UpdateParams 0x142869A50: c0 = (HDR4, HDR5, HDR8, t), t = HDR1, replaced by 0.02 (0x142C66A40) when HDR1 > 1 (NaN keeps it); c1 = (SAT, 0, CONTRAST, BRIGHTNESS); c2 = (R, G, B, AMOUNT); light-adapt factor k = 1 - powf(1 - 0.01 HDR0, 30 dt) | Read |
| C5 | BSShaderManager::UpdateTimers 0x1403DE9D0 writes fTimerValues at St+0x28; k is 0.01005 to 0.02532 at 60 fps for CommonwealthClear's speeds | Read + Emulated |
| C7 | ClearAdaptedLight 0x142869A20 clears the history; a cleared history snaps the adapted luminance to the current mean; otherwise the adaptation effect runs with t1 = current, t2 = history | Read |
| C8 | Steam 1.11.240: vtable 0x1429158A8, slot 9 = 0x14220A730, the same body (0.02 above 1, 30 dt, 0.01 HDR0, powf) | Read |
| C9 | Sky::UpdateHDRValues 0x140651CF0 calls GetBeginSunriseColors, GetSunriseEnd, GetSunsetBegin, GetEndSunsetColors, then GetTimes; WeightedAdds (0x14284C6F0, linear on every float) the current weather's two scheduled IMSP bands by w x transition and (1 - w) x transition, and the previous weather's pair by (1 - transition). TESWeather::GetImageSpace 0x140658330 falls back to form 0x167. ImageSpaceData::SetBaseData 0x14284CB50 multiplies the tint RGB by the tint amount | Read |
| C10 | ColorTime order: SUNRISE, DAY, SUNSET, NIGHT, EARLY_SUNRISE, LATE_SUNRISE, EARLY_SUNSET, LATE_SUNSET; CommonwealthClear (0002B52A) IMSP follows it | Read + Measured |
| C15 | Tonemap PS group 44 (0xBD5A9C) and the fade variant 45: X = cb2[1].z / (La + 0.001); if X < cb2[1].y (HDR5) then X = HDR5; then if HDR4 < X then X = HDR4; c = scene x X; Hable at x = 2c, `(x(0.15x + 0.05) + 0.2e) / (x(0.15x + 0.5) + 0.06) - 3.333333e`, times `1 / ((0.2e + 19.375999) x 0.040856 - 3.333333e)` (F(11.2)); luma 0.2125/0.7154/0.0721; lerp(L, c, SAT); lerp(c, L x tint, amount); out = CONTRAST (BRIGHTNESS c - La) + La; no saturate, no gamma; alpha-4 pixels pass through | Read |
| C16 (confirmed part) | Group 49 (0xBD7A68): 4 taps of fDownSample1024 (0x1438C9640) with NaN/Inf zeroed by an exponent mask, dp3 luma, an arithmetic box mean (no log); group 53 the 16-tap scalar box (fDownSample1024NoFiltering 0x1438C9680); groups 50 and 52: prev + (cur - prev) k, prev kept when cur is NaN | Read + Emulated |
| C17 | Group 9 tech 0x120202 decodes the DALC matrix by 2.2; SetDirectionalAmbientColors 0x1427D64D0 has no powf | Read + Measured |
| C19 | A float32 model of these rules reproduces 792 of 792 8-bit cells of the investigator's model (R1, R2 and A proxies) | Emulated |

Corrections that travel with the facts (binding):
- K1: `fDaytimeColorExtension` is a GameSetting (initializer 0x1429DA640; exe default 0.5 at 0x143718C00).
  Fallout4.esm authors GMST 0x00176863 = 2.0 (Measured). That the GMST replaces the 0.5 at load is Inferred (the GMST
  load into GameSettingCollection was not traced).
- K2: WeightedAdd is 0x14284C6F0. K3: SetDirectionalAmbientBlend is 0x140652F30.
- K4: "no exposure clamps" is blind at Night and LateSunset (E 1.0004).
- K5: HDR[6] has two more readers (BSEffectShader::SetupGeometry 0x142886AF0, AIProcess::CalculateLightValue).
- The compute adaptation shader g58 has no NaN guard (bHDRinCS defaults false; whether it runs is Open).

## 3. The band schedule

The IMGS band windows end at GetBeginSunriseColors = max(srB - ext, 0) and GetEndSunsetColors = min(ssE + ext, 23.99)
(C11's confirmed rule), quarter ramps NIGHT, EARLY_SUNRISE, SUNRISE, LATE_SUNRISE, DAY and mirrored at dusk. On the
Commonwealth's DefaultClimate (0x15F, TNAM 5/9/17/21 h) with ext 2.0: A 3.0, D 23.0, quarters of 1.5 h. Band peaks:
EarlySunrise 4.5, Sunrise 6.0, LateSunrise 7.5, Day 9 to 17, EarlySunset 18.5, Sunset 20.0, LateSunset 21.5, Night
before 3.0 and from 23.0. ⚠ These hours follow from K1's Inferred override; under the exe's 0.5, 21.5 h is Night.

CommonwealthClear's bands (Fallout4.esm, HNAM [0], [1], [4], [5], [6], [7], [8]; every band BloomThreshold 0.5,
BloomScale 0.2, CNAM 1/1/1, tint amount 0, LUT_CW_ClearDAY.DDS):

| band | IMGS | speed | E | HDR4 (upper) | HDR5 (lower) | sun | sky | mid |
|---|---|---|---|---|---|---|---|---|
| Sunrise | 001955D1 | 5 | 0.02 | 1.9 | 1.0 | 1.0 | 3.5 | 0.18 |
| Day | 00216A9C | 3 | 0.02 | 3.25 | 1.6 | 4.5 | 2.4 | 0.18 |
| Sunset | 001955CF | 5 | 0.02 | 2.0 | 1.0 | 1.5 | 2.5 | 0.18 |
| Night | 001955D0 | 3 | 0.02 | 4.5 | 1.0 | 1.0 | 3.0 | 0.18 |
| EarlySunrise | 001C8576 | 2 | 0.02 | 1.5 | 1.5 | 2.6 | 3.4 | 0.18 |
| LateSunrise | 001955D3 | 2 | 0.02 | 1.5 | 1.5 | 3.5 | 3.4 | 0.18 |
| EarlySunset | 001955D4 | 5 | 0.02 | 2.8 | 1.6 | 4.5 | 3.0 | 0.18 |
| LateSunset | 001955D5 | 5 | 0.02 | 2.0 | 1.0 | 1.0 | 4.2 | 0.18 |

DefaultImageSpace 0x167: (2, 0.02, 0.33, 0.1, 5, 1, 1, 0, 0.18), CNAM 1/1/1, TNAM amount 0. DefaultImageSpaceInterior
0x160: (2, 7, 0.33, 0.1, 5, 0.5, 1.8, 1.5, 0.18). Census: 14 of 292 HNAM records have HDR4 < HDR5 (001BD482, 00072D86,
0003B339 ...), 27 have HDR1 > 1 (00139D89, 00139D71, 000C5DC0 at 7.0), so the clamp order and the 0.02 substitution
are live on retail data. 6 of 71 weathers leave IMSP bands at 0 (20 ids; TCommonwealthMarshOvercast all eight).

## 4. What BMT draws (`GpuTonemapMode.EngineFallout4`)

`GpuTonemapSettings.ForGame(Fallout4)` returns `Fallout4EngineDefaults` (0x167's values under mode 7) for exteriors and
interiors; `FALLOUT_VIEWER_MODERN_IMAGESPACE` selects CreationModern for Fallout 76 only. The CPU reference is
`Fallout4ImageSpaceReference`; the shaders are `tonemap.frag.hlsl` (`ApplyFallout4TonemapCinematic`, the mode-7 branches
of `MapDisplayColor` and `mainAdapt`) and `bloom.frag.hlsl` (`mainFallout4Luminance16`).

- R2 reduction: level 0 reads the full-resolution scene with 16 point taps at (+-1.5, +-0.5) texels, each component
  decoded by 2.2 and zeroed unless finite, projected to luma, weight 1/16; later levels are the 16-tap scalar box; every
  level max(ceil(n/4), 1) down to 1x1, every frame (`ClassicHdrPassPlan.CreateSkyrim(w, h, false, false)`).
- R3 factor: k = 1 - powf(1 - 0.01 speed, 30 dt) on the CPU (`ResolvePerFrameAdaptation`), dt the frame's seconds.
- R4 step: no history snaps to the current value; otherwise prev + (cur - prev) k, prev kept on a NaN cur; no minimum
  step (Skyrim's 1/256 is a different engine).
- R5 exposure: lower bound HDR[5] (AutoExposureMin) first, then upper HDR[4] (AutoExposureMax).
- R6 curve: as C15; E substituted on the GPU and in the reference, the authored value kept in the settings.
- R7 grade: saturation, tint RGB x amount (on the blended amount and RGB), contrast pivoting on the adapted luminance;
  then BMT's display encode pow(saturate(c), 1/2.2).
- R8 scene scales: HDR[6] and HDR[7] enter BMT's gamma scene encoded (x^(1/2.2)), so the composite's decode multiplies
  the linear light and sky by the authored value, whatever the display operator; an authored HDR[7] of 0 is drawn as
  1 (SA-10). Fallout 4 grass draws through the shared reference path, lit by that sun term, so its grass scale
  (`ResolveSceneGrassScale`, read only by the New Vegas and Fallout 3 grass program) stays 1.
- R9 schedule: Fallout 4's IMGS band windows use the color windows widened by the load order's GMST
  (`AtmosphereProfile.ImageSpaceBandsUseColorWindows`); a band whose IMSP is 0 or names no held record takes 0x167
  (`AtmosphereProfile.ImageSpaceBandFallbackFormId`), whose SkyScale 0 is drawn as 1 (SA-10). The colors, clouds and
  stars widen by the same GMST (`UsesAuthoredDaytimeColorExtension`). The world view reads Fallout4.esm's GMSTs, its
  sun and moon GMSTs included, only with the RecordParser schema bridge for Fallout 4 (applied with or after the
  SF-SCHEMA package); without it `fDaytimeColorExtension` is not found and Fallout 4 widens by the exe's 0.5 h.

### 4.1 Expected values

The verified model (dark wall of albedo 0.05 under the side-facing DALC mean, 8-bit after the 1/2.2 encode):

| band | R1 La | R1 E | R1 wall | BMT GammaAces (before) |
|---|---|---|---|---|
| Sunrise | 0.3440 | 1.00 | 10,13,16 | 6,8,10 |
| Day | 0.4345 | 1.60 | 23,28,33 | 12,15,19 |
| Sunset | 0.2445 | 1.00 | 11,14,18 | 7,8,11 |
| Night | 0.0574 | 3.08 | 7,10,13 | 2,3,4 |
| EarlySunrise | 0.1857 | 1.50 | 10,14,17 | 5,7,8 |
| LateSunrise | 0.4731 | 1.50 | 21,24,30 | 11,13,17 |
| EarlySunset | 0.3775 | 1.60 | 20,24,29 | 10,12,16 |
| LateSunset | 0.1789 | 1.00 | 9,12,15 | 5,7,9 |

⚠ R1 is the investigator's proxy with the sky NOT decoded. BMT decodes its whole gamma scene, sky included, and applies
HDR[7] as a multiplier (owner call 7.2 (a)), which is the verifier's R2 proxy. Its rows (VERDICT, Emulated): Night La
0.0059, E 4.50 (the HDR[4] ceiling), wall 8,12,15, lit sky 9,20,26; Sunrise E 1.81, wall 13,17,21; Day E 1.60, wall
23,28,33; Sunset E 2.00, wall 16,19,24; EarlySunrise E 1.50, wall 10,14,17; LateSunrise E 1.50, wall 21,24,30;
EarlySunset E 1.60, wall 20,24,29; LateSunset E 2.00, wall 13,16,20. Compare a GUI capture with the R2 rows; the R1
rows stand for the engine under the unread sky consumer (O-1). Real walls differ from the proxy.

## 5. Stated approximations

- SA-1. BMT lights Fallout 4 in gamma space; the stage decodes by 2.2. Exact for a single product (the C18 identity
  (a^(1/2.2) d)^2.2 = a d^2.2), approximate for sums of terms (proxy night La 0.0588 against 0.0574, walls equal).
- SA-2. The reduction's level sizes, first source and samplers are unread (C14 PARTIAL). BMT's 16 point taps per level
  equal the engine's 4 bilinear taps at +-1 on a uniform image and on texel-aligned multiple-of-4 sources only; they
  differ on the odd ceil(/4) stages. The per-texel decode before filtering and the per-texel non-finite mask are BMT's
  (forced by SA-1); the engine filters first and masks the filtered tap. BMT's mean covers the whole viewport.
- SA-3. No bloom (t1 = 0): the blur chain and its composite weight are unread; `FALLOUT_VIEWER_BLOOM` cannot enable it.
- SA-4. No LUT (every CommonwealthClear band names LUT_CW_ClearDAY.DDS; its consumer is unread).
- SA-5. The display encode pow(1/2.2) is Assumed; the target format and ImageSpaceManager::Gamma are unread.
- SA-6. IMAD modifiers beyond the weather bands, the cinematic fade (group 45) and the HDRCS effect are not drawn.
- SA-7. The alpha-4 pass-through mask (abs(t3.w x 255 - 4) < 0.25) is not modeled; BMT maps every pixel.
- SA-8. dt is BMT's measured frame delta; that fTimerValues[1] is seconds per frame is Inferred.
- SA-9. BMT keeps its history reset contract (clear generation, adaptive mode, target changes); the engine's
  ClearAdaptedLightNextRender callers are not in the confirmed facts.
- SA-10. The no-record defaults keep SkyScale 1, and every authored HDR[7] SkyScale of exactly 0 is drawn as 1: per
  weather band before the bands blend, and for an IMGS picked whole (cell XCIM, worldspace INAM, an explicit pick)
  in the scene sky transform. The HDR[7] consumer is unread (O-1), and 0 under BMT's encoded multiplier would draw a
  black sky, which the game's own sky is not. Fallout4.esm authors 0 in 19 of its 292 HNAM IMGS: DefaultImageSpace
  0x167 (every missing band falls back to it: 6 of 71 weathers have one), IS_CW_ClearNIGHT 0x2330D,
  DiamondCityPastelDAY 0x16CB, ISDiamondCityDay01 0x3684, ISDiamondCityDay02 0x4B44, ISConcordeDay02 0x18759,
  NeutralOvercast_IS 0x1209B0, the Vault111Cryo pair (0x36DCB, 0x1ABF6B), the Diamond City interior sets (0x139D89,
  0x139D71, 0xC5E14, 0xC5DC0), the Concord Museum sets (0x1C904, 0x479EA, 0x44095), MQ203ImageSpaceF4 0xD90F8,
  Vault114ImageSpaceF4 0xB80FA and UtilityKitImageSpace 0x4D3C3. Which weathers, cells and worldspaces reference them
  is not measured. Any other value, 0.25 included, passes through. Two paths are not substituted (Read in the
  code, not run; neither occurs while Fallout4.esm is loaded): a band with no record, when the load order does
  not hold 0x167, blends the picked IMGS's own SkyScale, a 0 included, and only an all-zero blend is drawn as 1;
  a negative authored SkyScale clamps to 0 in the encode (negative values in Fallout4.esm are not counted).
- SA-11. Fallout 4 still uploads the DALC mean, not the directional cube (up-facing surfaces get mean6).
- SA-12. HDR[6]'s BSEffectShader and AIProcess readers are not modeled.
- SA-13. The GMST widens the NAM0 and DALC colors, the clouds and the stars too (that DALC follows the schedule is
  Inferred).
- SA-14. fDaytimeColorExtension: the load order's GMST is taken as the live setting (K1; the GameSettingCollection
  load is untraced, O-5). Without a GMST the exe default 0.5 applies.
- SA-15. A NaN or above-1 AdaptFactor fails the pass's history test and snaps, where the CPU reference would return
  NaN. Only an EyeAdaptSpeed above 100 produces one; the retail maximum is 45 (293 IMGS).
- SA-16. Interiors without an authored IMGS take 0x167's values; Fallout4.esm also ships DefaultImageSpaceInterior
  0x160 (AutoExposureMin 0.5, SunlightScale 1.8, SkyScale 1.5, TonemapE 7), and which one the engine uses is unread.
- SA-17. BMT keeps the adapted luminance and the reduction levels in 16-bit float targets (the engine's formats are
  unread): a step (cur - prev) k smaller than the history's fp16 rounding is lost, so a convergence can stop short of
  its target by up to about ulp / (2k) relative (about 3% at k 0.015, 2% at k 0.025). The exposure then sits that far
  from the engine's steady state, under one 8-bit step on most mid-tones.

## 6. Open

- O-1. How BSSkyShader::SetupGeometry uses HDR[7], and whether the sky colors are decoded by 2.2 (night lit sky 81,115,127
  under R1 against 9,20,26 under R2). Evidence against a plain multiplier: 19 of 292 HNAM IMGS author 0, among them
  IS_CW_ClearNIGHT and NeutralOvercast_IS, whose skies would draw black wherever a weather band, a cell or a
  worldspace selects them (SA-10).
- O-2. The enum names of shader groups 50 to 53 (the content rules do not depend on them).
- O-3. The LUT stage and ImageSpaceManager::Gamma. O-4. The bloom chain.
- O-5. The GMST load into GameSettingCollection (would settle K1's Inferred part).
- O-6. The DALC schedule and face order. O-7. A cell XCIM IMGS against the weather bands in exteriors.
- O-8. A four-IMSP weather's early and late bands (BMT falls back to the main band). O-9. The ENAM-only record's HDR8.
- O-10. Whether Fallout 76 shares this stage (its exe is unread; it keeps GammaAces).
- O-11. The interior default IMGS (0x160 or 0x167).

## 7. Evidence

TestOutput/re-wave-20261029-newgen/FO4-NIGHT: `verify/VERDICT.md` (the binding verdict and score table),
`verify/r2/` (the verifier's rig and record stream), `design/vectors.py` and `vectors.json` (the design's float32
transcription), `stage/stage_vectors.py` (the stager's emulation, reproducing all eight design bands bit for bit),
`stage/imgs_census.txt` and `stage/gmst_group_scan.txt` (the census and the GMST group). Tests:
`Fallout4ImageSpaceReferenceTests`, `Fallout4ImageSpaceSourceContractTests`, `Fallout4NightImageSpaceRetailTests`
(Bucket B), `GpuTonemapPipelineIntegrationTests.Fallout4Frame_MatchesTheCpuReference` (GPU).
