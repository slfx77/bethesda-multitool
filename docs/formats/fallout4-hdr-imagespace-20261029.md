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
- The compute adaptation shader g58 has no NaN guard. The HDRCS effect that would run it is built only under
  bHDRinCS:Display, stored 0 and set by no shipped INI (8.8, Read + Measured), so it does not run by default.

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
  sun and moon GMSTs included, through the RecordParser schema bridge for Fallout 4 (`575b80b96`); without the GMST
  `fDaytimeColorExtension`, Fallout 4 widens by the exe's 0.5 h.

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
- SA-2. The reduction's level sizes are now Read as ceil(n/4) (C23) and its sampler values as real filters (C21: filter
  1 is bilinear, so the engine's 4 taps at +-1 are bilinear); its first source and its level programs are the second
  read's side finding, not verified (8.9). BMT's 16 point taps per level equal the engine's 4 bilinear taps at +-1 on a
  uniform image and on texel-aligned multiple-of-4 sources only; they differ on the odd ceil(/4) stages. The per-texel
  decode before filtering and the per-texel non-finite mask are BMT's (forced by SA-1); the engine filters first and
  masks the filtered tap. BMT's mean covers the whole viewport.
- SA-3. No bloom is drawn (t1 = 0). The game's chain and its composite are Read (C21 to C26, section 8: a 4x4 box, a
  per-channel bright pass, two 15-tap passes, the bloom ADDED to the scene with weight 1 before the exposure). BMT holds
  its CPU reference (Fallout4BloomReference, since `8ceb7e939`) and does not draw it yet; `FALLOUT_VIEWER_BLOOM` cannot
  enable it.
- SA-4. No color table (LUT) is drawn. The game's stage is Read (C27 to C36, section 8: its own pass after the tonemap,
  up to four weighted 16^3 tables, the identity for an empty name and for a missing or refused file). Every
  CommonwealthClear band names LUT_CW_ClearDAY.DDS, which is not an identity (grey 0.5 to 0.5475). BMT holds the CPU
  reference, the game's acceptance test, the identity table, the table library and the upload planner
  (Fallout4ColorLookupTable, Fallout4LutLibrary, Fallout4LutUploadPlanner) and four named table slots with weights
  (GpuTonemapSettings.Fallout4Luts, filled by WeatherImageSpaceEvaluator) since `8ceb7e939`, and draws none of it yet:
  the emulated 0.3 wall of 8.3 is 146 in BMT against the game's 167.
- SA-5. The display encode pow(1/2.2) is now Read as the game's (C37: the literal 1/2.2, no setting). The game applies
  it inside the LUT pass without a saturate; above 1 the clamp addressing returns the table's edge texel, which for the
  identity table equals BMT's saturate (C21, C28). What remains approximate: the game stores the tonemap output in RT 1,
  R11G11B10_FLOAT, before the encode (C35), where BMT encodes straight after the curve; where the game's LUT pass writes
  is PARTIAL (O-12).
- SA-6. IMAD modifiers beyond the weather bands, the cinematic fade (group 45) and the HDRCS effect are not drawn. Their
  entry points are now read (8.8): group 45 replaces group 44 when [ISM+0xD8] > 0 and lerps the graded color to cb2[5]
  by cb2[5].w before the LUT (Read); IMAD values only edit the EOF data that the tonemap, the bloom and the adaptation
  read (the investigator's read; only the bloom's ISM+0x88/+0x8C inputs are verified); HDRCS runs only under
  bHDRinCS:Display, stored 0 and set by no shipped INI (Read + Measured). The IMAD chain addresses and the HDRCS Setup
  and Render addresses are NOT CHECKED (O-17).
- SA-7. The alpha-4 mask (abs(t3.w x 255 - 4) < 0.25) is not modeled; BMT maps every pixel. In the game a masked pixel
  outputs the bloom texture t0, unexposed, alpha 1, not the scene (C26, Read; why is O-16).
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
- SA-11. Fallout 4 still uploads the DALC mean, not the directional cube (up-facing surfaces get mean6). The game
  evaluates the cube per normal, a(n) = T + 0.5 [n.x (C1 - C0) + n.y (C3 - C2) + n.z (C5 - C4)] before its 2.2 decode,
  which the mean T equals only for a normal-independent ambient (Fallout 4 directional ambient in
  reference/fallout4-fallout76.md).
- SA-12. HDR[6]'s BSEffectShader and AIProcess readers are not modeled.
- SA-13. The GMST widens the NAM0 and DALC colors, the clouds and the stars too (that DALC follows the schedule is
  Inferred).
- SA-14. fDaytimeColorExtension: the load order's GMST is taken as the live setting (K1; the GameSettingCollection
  load is untraced, O-5). Without a GMST the exe default 0.5 applies.
- SA-15. A NaN or above-1 AdaptFactor fails the pass's history test and snaps, where the CPU reference would return
  NaN. Only an EyeAdaptSpeed above 100 produces one; the retail maximum is 45 (293 IMGS).
- SA-16. Interiors without an authored IMGS take 0x167's values, which is the game's rule (C39: the cell's XCIM, else
  0x167, never DefaultImageSpaceInterior 0x160 (AutoExposureMin 0.5, SunlightScale 1.8, SkyScale 1.5, TonemapE 7); Read
  in both executables; 1,014 live interiors, C40). What BMT still lacks: the room image space the game consults before
  the cell's XCIM (retail room markers not counted, O-13) and the 3.0 s room transition (C38; a still shows the
  destination).
- SA-17. BMT keeps the adapted luminance and the reduction levels in 16-bit float targets, where the engine's are
  R11G11B10_FLOAT (8.9: Read for the 1x1 targets 0x4B/0x4C and the levels): a step (cur - prev) k smaller than the
  history's fp16 rounding is lost, so a convergence can stop short of its target by up to about ulp / (2k) relative
  (about 3% at k 0.015, 2% at k 0.025). The exposure then sits that far from the exact steady state, under one 8-bit
  step on most mid-tones. The engine's coarser history stalls further by the second read's float11 emulation (NOT
  CHECKED by its verifier; the GPU's rounding mode is Open, O-14), so neither store reaches the exact value.

## 6. Open

- O-1. How BSSkyShader::SetupGeometry uses HDR[7], and whether the sky colors are decoded by 2.2 (night lit sky 81,115,127
  under R1 against 9,20,26 under R2). Evidence against a plain multiplier: 19 of 292 HNAM IMGS author 0, among them
  IS_CW_ClearNIGHT and NeutralOvercast_IS, whose skies would draw black wherever a weather band, a cell or a
  worldspace selects them (SA-10).
- O-2. The enum names of shader groups 50 to 53 (the content rules do not depend on them).
- O-3. The LUT stage and ImageSpaceManager::Gamma: Read (C27 to C37). Still open: where the LUT pass writes (RT 0 if it
  is the last active effect, else RT 2: PARTIAL; RT 0's format NOT CHECKED, the TAA placement Open, O-12), the
  room-transition triggers (PARTIAL, O-13), and below TGetOrCreateStream the absence of a rename or a log, and the
  cache-failure path that keeps the previous table (both Inferred, O-15). O-4. The bloom chain: Read (C21 to C26). Still
  open: why masked pixels output the bloom (O-16) and the GPU's R11G11B10 rounding (O-14).
- O-5. The GMST load into GameSettingCollection (would settle K1's Inferred part).
- O-6. The DALC schedule: the blend's four weights and its two weathers (Inferred) and the loader's band order and fill
  (NOT CHECKED). The face convention is Emulated: record order X+, X-, Y+, Y-, Z+, Z-, each face lighting the opposite
  normal (Fallout 4 directional ambient in reference/fallout4-fallout76.md). O-7. A cell XCIM IMGS against the weather
  bands in exteriors: Read (C39): the weather blend when the world is null or world+0x190 is 0, else the cell's XCIM,
  else 0x167; still open: that +0x190 is LTMP (Inferred, O-18).
- O-8. A four-IMSP weather's early and late bands (BMT falls back to the main band). O-9. The ENAM-only record's HDR8.
- O-10. Whether Fallout 76 shares this stage (its exe is unread; it keeps GammaAces).
- O-11. The interior default IMGS: Read, 0x167, never 0x160 (C39, C40). Still open: that TESWorldSpace +0x190 is LTMP
  (Inferred) and whether TESWorldSpace::Load reads an INAM (O-18).

## 7. Evidence

TestOutput/re-wave-20261029-newgen/FO4-NIGHT: `verify/VERDICT.md` (the binding verdict and score table),
`verify/r2/` (the verifier's rig and record stream), `design/vectors.py` and `vectors.json` (the design's float32
transcription), `stage/stage_vectors.py` (the stager's emulation, reproducing all eight design bands bit for bit),
`stage/imgs_census.txt` and `stage/gmst_group_scan.txt` (the census and the GMST group). Tests:
`Fallout4ImageSpaceReferenceTests`, `Fallout4ImageSpaceSourceContractTests`, `Fallout4NightImageSpaceRetailTests`
(Bucket B), `GpuTonemapPipelineIntegrationTests.Fallout4Frame_MatchesTheCpuReference` (GPU).

## 8. Second read: bloom, the color table, the gamma and the interior default

Read 2026-11-11 (FO4-IMGSPACE2) and 2026-11-12 (RD-1, its follow-up read of five points the first left open). Builds:
"A", the 1.10.155 symbol exe with its PDB; "S", the shipped Steam exe (marked S; RD-1 calls it 1.11.x); `Shaders011.fxp`
from `Fallout4 - Shaders.ba2` (12,844,936 B, SHA-256 13569a49...); `Fallout4 - Misc.ba2`; Fallout4.esm and the six DLC
masters. Each read had an investigator and an independent verifier with its own tools; the verifier's corrections are
the values written here, and what it graded PARTIAL, NOT CHECKED, Inferred or Open keeps that label. Addresses are A
unless marked S; S was recompiled, so S confirmations use constants, strings, settings and vtable slots. Fxp group
numbers are the investigator's and this document's (the verifier's walk counts one higher). One census (8.6) is the main
session's own, Measured once with `impl/measure/lut_census.py`, no second reader yet. Labels: Read, Emulated, Measured,
Inferred, Open.

BMT: the game's rules below are read. Since `8ceb7e939` (FO4-BLOOM-LUT, slices S1 and S2) BMT holds pieces that change
no picture: the CPU reference of the bloom chain (Fallout4BloomReference: the box, the bright pass with the vertical
blur, the horizontal blur, the bilinear sample and the composite, every pass stored through an R11G11B10 store rounded
to nearest as a stated assumption), the CPU reference of the color-table stage (Fallout4ColorLookupTable: the game's
acceptance test, the identity table, the 1/2.2 encode, the sample and the grade), the table library (Fallout4LutLibrary:
`Textures\` + TX00, cached per path, a slot Empty, Loaded, Missing or Refused, every slot but Loaded binding the
identity) and the upload planner, and four named table slots with weights (GpuTonemapSettings.Fallout4Luts, filled by
WeatherImageSpaceEvaluator, never renormalized). BMT DRAWS no bloom, no color table and no fade yet (SA-3, SA-4, SA-6).

### 8.1 Samplers

| id | rule | label |
| --- | --- | --- |
| C21 | BSGraphics::CreateSamplerStateObjects 0x141D510C0 builds the sampler table at 0x14609D1D0, indexed [address 0..3][filter 0..4][LOD 0..15]; BSGraphics::SetDirtyStates 0x141D172E1..0x141D17307 indexes it with the context's per-slot fields (+0x360 address, +0x3A0 filter, +0x460 LOD). Filter 0 = MIN_MAG_MIP_POINT, 1 = MIN_MAG_LINEAR_MIP_POINT (bilinear), 2 = MIN_MAG_MIP_LINEAR, 3 = ANISOTROPIC, 4 = a comparison filter (0x94). Address 0 = CLAMP on U, V and W; 1 = CLAMP, WRAP, CLAMP; 2 = WRAP, CLAMP, CLAMP; 3 = WRAP on all three. S: the same table writer near 0x1418564A6. So the first downsample is an exact 4x4 box, the bloom upsample bilinear, the bright-pass inputs point-sampled, and the LUT linear on all three volume axes with clamp (above 1 it returns the edge texel). The rival reading (1 = trilinear or anisotropic) is refuted: 1 maps to 0x14 | Read (first verifier; the investigator's Inferred meanings replaced) |

### 8.2 The bloom chain

Driver: ImageSpaceEffectHDR::Render 0x142869120. All bloom targets are format 0x1A, R11G11B10_FLOAT (RD-1 Read that
Renderer::CreateRenderTarget passes the number to D3D11 as the DXGI format, C35).

| id | rule | label |
| --- | --- | --- |
| C22 | Passes. (1) HDR slot 4 = manager index 0x66 (fxp group 47, HDRDownSample4) reads the full-resolution scene (filter 1, bilinear) with 4 taps at fDownSample1024 0x1438C9640 = (-1,-1), (1,-1), (1,1), (-1,1) texels, weight 0.25 each, non-finite components zeroed per tap: a 4x4 box into RT 0x46. (2) The bloom effect is manager index 0x25+6 = 0x2B (0x3C with the compute flag 0x146732E57; that nothing writes the flag is the investigator's read), an ImageSpaceEffectBlur: InitEffects 0x1427DC59E..0x1427DC75C calls vtable 0x14309A428 slot 12 SetRadius(7) (+0xB0) and slot 13 SetBrightPass(1) (+0xB4). Blur::Setup 0x14289787A..0x1428978D5 picks program 0x89 (group 82, BrightPassBlur15) for pass 0: it reads RT 0x46 (filter 0, point) and the adapted luminance and writes RT 0x44, vertical. (3) Program 0x78 (group 65, Blur15, byte-identical to group 75) reads RT 0x44 and writes RT 0x45, horizontal. Program identities are Read by content (the only 15-tap bright-pass program is g82); index to group is Inferred-consistent (a constant 54). S: index 0x2B and the literal 7.0 at 0x14220A37D..0x14220A3B9 | Read |
| C23 | Target sizes: RT 0x44 and RT 0x45 are floor(W/4) x floor(H/4) (0x1428969A4); RT 0x46 and the luminance levels are ceil(W/4) x ceil(H/4) (loop 0x142897480). At 1920x1080 all three are 480x270; at 1366x768 RT 0x46 is 342x192 and RT 0x44/0x45 341x192 (RT 0x46 one texel wider whenever W is not a multiple of 4) | Read (the first verifier's correction of the investigator's W/4) |
| C24 | Bright pass, per tap and per channel: max(D - HDR[2], 0) x HDR[3] on the pre-exposure linear quarter image, then the tap weight (group 82: add -cb2[0].x, max 0, mul cb2[0].y, mad weight). Constant 0 = (fBrightPassThresh 0x1438CA588, fBrightPassOffset 0x1438CA58C), uploaded at 0x1428980A5..0x1428980CF; HDR::Render 0x1428696BB..0x1428696E5 fills them from ISM+0x88 = HDR[2] BLOOM_THRESHOLD and ISM+0x8C = HDR[3] BLOOM_SCALE (kCurrentEOFData at ISM+0x80). No knee, no luminance test; HDR[3] multiplies here only. S: 0x14220A38F..0x14220A3B1 | Read |
| C25 | Kernel: 15 taps, w_k = exp(-k^2/24.5) / 8.49648 (sigma 3.5), k = -7..7: 0.015928, 0.027078, 0.042423, 0.061255, 0.081512, 0.099967, 0.112989, 0.117696, then mirrored (sum 1). It is row 6 of aBlurWeights 0x1438CA590 (float[7][60]; the initializer 0x142B4EED0 gives row r sigma (r+1)/2; aBlurSums 1.270671, 2.483732, 3.694370, 4.898031, 6.098780, 7.298055, 8.496480). UpdateParams 0x142897B4F..0x142897EC3 weights row[n-2] + (row[n-1] - row[n-2]) x (1 - (n - fBlurRadius)), and HDR::Render writes fBlurRadius 0x146732E50 = 7.0 every frame (0x142869703; S 0x14220A3B9), so the factor is 1. Offsets k/H for k = -7..7 in pass 0 (stored as (i - 7)/H, i = 0..14; pgBlurWeightsYA 0x146732F50), then k/W in pass 1 (pgBlurWeightsXA 0x146732E60), H and W being RT 0x44's. So HDR[1] BLOOM_BLUR_RADIUS scales nothing in the bloom: it is the curve's E (C4) | Read + Emulated (the initializer run in unicorn by both programs) |
| C26 | Composite, group 44 (group 45 under the fade): add t0 + t1, then multiply by X, then the Hable curve: c = (bloom + scene) x X, weight 1: the bloom is added before the exposure X and the curve. Binding 0x14286981D..0x14286985F: t0 = RT 0x45 sampled at v1 (filter 1, bilinear), t1 = the scene at v1 x cb2[4] (dynamic resolution), t2 = the adapted luminance; t3 = RT 0x1E when 0x1438C9814 (UsePipboyScreenMask) is set, else [[0x146541FA8]+0x38]. Masked pixels (t3.a x 255 = 4, within 0.25) output t0, the BLOOM, unexposed, alpha 1 (why: Open, O-16) | Read |

Near misses:
- A radius-selected blur (Fallout 3, New Vegas, Skyrim): refuted by the constant index 0x2B and fBlurRadius 7.0 written
  every frame; a radius that scales the tap spacing or the pass count is refuted by the row factor 1.
- BLOOM_SCALE as the composite weight (Skyrim's 0.5 / denominator): refuted, it is cb2[0].y in group 82, and group 44
  adds with weight 1.
- A luminance threshold or a knee: refuted, the operations act on .xyz.
- A plain Gaussian (no threshold, weight 1): the 0.3 wall of 8.3 draws 217 by the verifier's run (218 by the
  investigator's) instead of 167; the isolated texel's centre bloom is 0.0673 instead of 0.0022 (investigator).

### 8.3 Emulation: the bloom and the table on one band

Both programs (float64 with R11G11B10 storage) on CommonwealthClear's Day band 00216A9C (BloomThreshold 0.5, BloomScale
0.2, E 0.02, lower 1.6, upper 3.25, mid 0.18) with La 0.4345, so X = 1.6, through LUT_CW_ClearDAY. The bright texel: D =
1.296875 in the quarter image, bright pass 0.159375. The bloom the composite adds at the full-resolution pixel (bilinear
upsample) is 0.002159 at the bright texel and 0.001943 eight pixels right of it; 0.002228 and 0.001877 are the
quarter-texel values (the verifier's correction). The 8-bit values are the ones both programs agree on (Emulated); "BMT
today" is BMT's present Fallout 4 formula (section 4), without bloom and without the table.

| case | game with bloom | game without bloom | BMT today |
| --- | --- | --- | --- |
| Bright texel 20.0 on a 0.05 field | 255 | 255 | 255 |
| Dim pixel 8 px right of it | 64 | 62 | 71 |
| Uniform 2.0 sky | 255 | not run | 238 |
| Sunlit wall (0.6, 0.55, 0.5) | 222,212,202 | 219,211,202 | 183,178,173 |
| Wall 0.3 (below the threshold, no bloom term) | 167 | 167 | 146 |

### 8.4 The color table (LUT) stage

| id | rule | label |
| --- | --- | --- |
| C27 | Order: DrawWorld::Imagespace 0x142857100, when bEOFEnabled 0x1438C5200 (initial 1) is set, runs RenderEffectRange(0, 0x0D, source RT 1, destination RT 1) at 0x14285719F, then RenderEffectRange(0x0F, 0x15, source RT 1, destination [0x146723268]) at 0x1428571D3; with the flag clear it runs ImageSpaceManager::Gamma 0x1427DA920 instead of both (0x1428571F4..0x14285720C). Effect 0x0F (GammaCorrectLUT, program ISGammaLUT, group 18) is therefore its own pass after the tonemap, the cinematic, the tint and the fade (all inside group 44/45) and after effects 4..0x0D. FXAA is effect 0x11; where TAA sits in 0x10..0x15 is Open (O-12) | Read |
| C28 | Program g18: g = exp2(log2(c) x 0.454545), no saturate; uvw = g x 0.9375 + 0.03125; out.rgb = the sum over t3..t6 of the Texture3D sample x cb2[1].xyzw (LUTWeights); alpha passes. GammaCorrectLUT::SetupGeometry 0x142805ED0 (S: vtable 0x14290AEE0 slot 7 = 0x1421AA3A0) binds ISM+0x1A0 if set (SetOverrideLUTData, called only by LoadingMenu::LoadingMenu and ~LoadingMenu), else ISM+0x130; the slot textures +0x50/+0x58/+0x60/+0x68 go to t3..t6 with filter 1 and address 0 (C21), and the weights +0x20..+0x2C are copied raw into LUTWeights (0x142806366..0x14280637A): no renormalization. No gamma follows the pass | Read |
| C29 | Table layout: BSGraphics::Renderer::Create3DTextureFrom2D 0x141D35BF0 (S 0x14183D0F0) accepts only DDPF_RGB (flags & 0x40), 24 bits, width 256 and height 16 (no 'DDS ' magic check), reads the top level from 0x80, or 0x94 with a DX10 header, and builds a 16x16x16 volume of format 0x1C, R8G8B8A8_UNORM. Loop 0x141D35D50..0x141D35DF6: strip (x, y) to u = x mod 16, v = y, w = x div 16 (slice step 0x400); R = src[2], G = src[1], B = src[0], A = 0. So u is red, v green, w blue. The shipped tables are 12,416 B without mips or 16,541 B with 9 mips (level 0 read). Control: the shipped `Textures\Effects\LUTs\ColorLUT.dds` (Fallout4 - Misc.ba2) maps grey 0.2/0.5/0.8 and (0.8, 0.6, 0.4) to themselves under this mapping and the 15/16 + 1/32 coordinates. LUT_CW_ClearDAY: grey 0.5 to 0.5475, 0.2 to 0.1569, (0.8, 0.6, 0.4) to (1.0, 0.6902, 0.2941) | Read + Measured |
| C30 | Identity: BSGraphics::InitImagespaceLUT 0x141D37980 (S 0x14183F500) builds the global volume 0x146542018 (S 0x143D872C8), texel (17x, 17y, 17z, 255), R8G8B8A8_UNORM 16^3; sampled at uvw it returns g exactly. An empty name binds it (UpdateLUTData 0x1427E164C). 0x167 and 0x160 have no TX00, so the default image space draws through the identity | Read |
| C31 | Slots and weights: Sky::UpdateHDRValues 0x140652006..0x140652350 fills the four slots of TESWeather::kImageSpaceLUTData 0x1459D9710 (names at +0x00..+0x18, weights at +0x20..+0x2C): the current weather's band A gets w_A x T; its band B w_B x T, only when w_B > 0; the outgoing weather ([Sky+0x50]), at the same two band indices, (1 - T) x w_A and (1 - T) x w_B when T < 1; the remaining slots an empty name and weight 0; a missing image space falls back to 0x167. These are C9's WeightedAdd weights. Each name is `Textures\` + TX00 (TESImageSpace::GetImagespaceLUTTexture 0x140399C60, literal 0x142C5A490). A cell or room image space: TESImageSpace::GetImageSpaceLUTData 0x140399D30 puts its name in slot 0 with weights (1, 0, 0, 0) | Read |
| C32 | The live table set: ISM+0x130 is the manager's ImageSpaceLUTData; SetLUTData 0x1427DAD60 (S 0x142186570) is `add rcx,0x130; jmp UpdateLUTData`, called every frame at the end of Sky::Update's image-space block. UpdateLUTData 0x1427E1500 (S 0x14218D9F0), per slot: copies the weight unchanged (0x1427E15CE); reuses a slot's texture only when the name pointer is equal (0x1427E1578); an empty name binds the identity (0x1427E164C; S 0x14218DBFA); any other name calls GetOrCreateLUTDataTexture 0x1427DB1F0, a synchronous BSTextureDB entry-cache acquire keyed by the name, then reads [slot]+0x38 with no null test (0x1427E1624..0x1427E162B). Sky::Update calls SetLUTData before UpdateWeather and UpdateHDRValues (0x14064E09D..0x14064EA5D), so the weather table bound in a frame is the previous frame's (irrelevant for stills). Before the first SetLUTData the slots are null with weight 0 (ImageSpaceLUTData constructor 0x14048E8A0), so a pass drawn then would output black (Inferred: never drawn in the world) | Read (RD-1) |
| C33 | A MISSING OR REFUSED TABLE BINDS THE IDENTITY, silently. The creation lambda 0x1427E16C0 always makes an NiTexture (CreateEmpty 0x1427E16D9), calls GetOrCreateStream once (0x1427E1723), calls Create3DTextureFrom2D only when the stream opens (0x1427E1759), and then, whatever happened, binds the identity when +0x38 is null (0x1427E176F..0x1427E1793). Create3DTextureFrom2D returns 0 for an empty stream and for every refused header (zeroed at 0x141D35C3A; tests 0x141D35CAD..0x141D35CD3 jump to 0x141D35ED1; non-zero only at 0x141D35E8D, on the accepted path). So the slot keeps its own weight and contributes weight x g, as an empty name does: nothing goes black, no slot is skipped, no weight is renormalized, the previous table is not kept; the result is cached per name. S: Create3DTextureFrom2D called at 0x14218DCDE in the inlined lambda, the null test and the identity at 0x14218DCF1..0x14218DD12, the return at 0x14183D50A. No log and one name: Read in the lambda, GetOrCreateLUTDataTexture and TGetOrCreateStream 0x141B7EC80 (one ID, one archive lookup, one location call), Inferred below it (PARTIAL, O-15). The install has no loose Data/Textures folder (Measured) | Read (A and S) |
| C34 | Every frame: effect array slot 0x0F holds the LUT object +0x118 (InitEffects 0x1427DB6BB); its IsActive is ImageSpaceEffect::IsActive 0x142803E50 (vtable 0x14308D7A8 slot 8, the effect's byte +8), which the GammaCorrectLUT constructor sets to 1 (0x1427EE9C4; S: [rbx+0x198] = 1 at 0x142198CCC, IsActive 0x1421A8230); PrepareEffectRange 0x1427E1450 only counts IsActive. No store clears it: Measured by the investigator's three scans and by the verifier's own (120 A and 132 S function chunks that reference the ISM singleton, and every ImageSpaceManager and ImageSpaceEffect method of A); a store through a pointer that reaches the effect without the singleton or an ISM method is Inferred absent. So effect 0x0F runs every rendered world frame while bEOFEnabled is set; only the console toggle (0x140520E19, Script::ToggleEOFImageSpace), SetDebugData 0x140534EEE and Main::DrawGamePause (clear 0x140D3E325, restore 0x140D3E44D) clear that flag. No INI setting, no interior or exterior test, no null-table test | Read + Measured (RD-1) |
| C35 | The LUT input is float: BSShaderRenderTargets::Create 0x142896670 creates RT 0x0E, 0x0D, 2 and 1 from one descriptor {W [0x146541F68], H [0x146541F6C], format 0x1A}, and Renderer::CreateRenderTarget 0x141D14E40 copies the format into D3D11_TEXTURE2D_DESC.Format, so RT 1 and RT 2 are DXGI 26, R11G11B10_FLOAT (6-bit mantissas for red and green, 5-bit for blue), at W x H (S: 0x1A at 0x142233EAB). RenderEffectRange 0x1427D9E60 ping-pongs between RT 1 and the swap target [0x1438C5208] = RT 2 and copies back, so the HDR range ends in RT 1 and the LUT pass reads RT 1. Where the LUT pass writes is PARTIAL: the destination [0x146723268] is 0 ([0x146723268] is written only by 0x1428578D0, reached from Main::DrawWorld_PreRender 0x140D3D580 with edx = 0 at 0x140D388C8); the last active effect writes it unless ISM+0x1B5 is set (only the constructor writes it, word 0 at 0x1427D99D8: Inferred 0); that RT 0 is the R8G8B8A8_UNORM back buffer is NOT CHECKED; the exe default of sAntiAliasing:Display is "TAA" and FXAA (effect 0x11) is active only for "fxaa" (BSShaderManager::Initialize 0x1427D56E6..0x1427D5756, Read); the TAA placement is Open (O-12) | Read (RD-1); routing PARTIAL |
| C36 | Geometry: ImageSpaceManager::InitGeometry 0x1427E0E60 (S 0x14218D3C0; vectors 0x142912530, 0x142912510, 0x142912520) builds ONE oversized triangle, positions (-1,1,0), (-1,-3,0), (3,1,0), UVs (0,0), (0,2), (2,0) (static copy ISM+0x28; the dynamic copy +0x38 scales the UVs by the dynamic-resolution factors 0x143850CB8/0x143850CBC, static 1.0, runtime writers not checked: Inferred 1.0). SelectScreenShape 0x1427E14D0 picks the quad +0x40 only when ISM+0x48 is set, which only the constructor writes (the investigator's read). The vertex program before ISGammaLUT is pass-through (o0 = (v0.xyz, 1), o1 = v1); no half-texel offset, so uv = (i + 0.5) / W. At 1366x768 RT 0x44 column 170 is the only one whose tap lands on an RT 0x46 texel edge (171.0): point sampling reads 171 if the interpolation is exact, 170 one ULP short (the GPU decides, O-14). At 1920x1080 every tap lands on a texel center. BMT's tonemap.vert.hlsl draws the same triangle with the same UVs (vertex order differs) | Read (A; S: InitGeometry and its vectors) |
| C37 | Gamma: the literal 1/2.2 (0.454545) in g140 ISGamma, g142 GammaCorrectResize (after a cb2[0] uv scale) and g18; no program reads a constant into the exponent. ImageSpaceManager::Gamma 0x1427DA920 renders effect 0x0E (g140), or 0x10 (g142) when r8b is set. None of the 7 installed INIs (Fallout4_Default, Low, Medium, High, Ultra, LoadAccelerator, Fallout4Prefs) holds a gamma or bHDRinCS key. No setting, no default. Near miss: a user gamma (fGamma or an INI key): no key and no program input (the zero references to the name BSShaderManager::fGamma are NOT CHECKED, moot) | Read + Measured |
| C38 | Transitions. Room or cell image space, Sky::Update 0x14064DA50: a room handle that differs from +0x30 while t == 0 starts one (+0x34 = old, +0x30 = new, t = 1e-5; 0x14064DBF1..0x14064DC04); each frame elapsed (+0x3C) += [0x145B5B6D0] (name and unit, seconds, Inferred), x = clamp(elapsed / fRoomLightingTransitionDuration, 0, 1), t = (3 - 2x) x^2; at t >= 1 +0x34 is cleared and t and elapsed zeroed in the same frame (0x14064DC13..0x14064DC83). The Setting object 0x143718E68 holds 3.0 at +8 and the name "fRoomLightingTransitionDuration"; no master overrides it (Measured by both programs). Base data: ImageSpaceBaseData::Blend 0x14284C8C0 = (1 - t) old + t new. Tables REVERSED: slot 0 = the old table with weight t, slot 1 = the new table with 1 - t (0x14064DF5B..0x14064DFA3), then the new table alone once t reaches 1: the grade starts near the new table, drifts toward the old for 3 s, then pops to the new. S: 0x1406BBB61..0x1406BBBE4 (Setting 0x142F0BBF0), Blend 0x1421EFA40, the reversed stores 0x1406BBE95..0x1406BBEDD. Weather, Sky::UpdateWeather 0x14064E92B..0x14064E9D3: T = (hours now - start) / (fWeatherTransMin + b/255 x (fWeatherTransMax - fWeatherTransMin)), b the byte at weather+0xA6F (field name Inferred), linear, no smoothstep; accelerated T' = T0 + (T - T0) x (fWeatherTransAccel + 1) (0x14064E9A3..0x14064E9CB; the verifier's correction). Exe defaults Max 1.0, Min 0.01, Accel 4.0 (settings 0x143718DB0, 0x143718DC8, 0x143718DE0); Fallout4.esm sets Max 3.0 and Accel 16.0 and no master sets Min (Measured); the four slots cross-fade as C31. The UpdateWeather formula is not re-located in S. A still picture shows the destination only | Read (A and S) + Measured; triggers PARTIAL (below) |

Transition triggers (PARTIAL): the Sky+0x394 bit-8 branch is an immediate switch (old = new = the found room, elapsed 0,
byte 0x146723BAE = 1, the bit cleared; Read); the room key comes from TESObjectCELL::GetRefMultiboundMap 0x1403C2C30 and
a CRC32 lookup of the object 0x140D3CA20 returns (Read), and that it is the camera's room is Inferred;
Sky::ForceNextRoom (inlined at 0x140E9BCC4), StartSkyBlend 0x14064D230, the PlayerCharacter+0x93F condition and the
writer of Sky+0x394 bit 2 are NOT CHECKED (O-13).

Near misses:
- The table in linear light, or before the tonemap: refuted by the effect order and g18's first instruction, the 1/2.2
  encode. A 2D strip with a manual blue blend: refuted, g18 declares texture3d and the loader builds a volume.
- Renormalized or max-blended weights: refuted, the weights are copied raw. A missing table drawn black (a null view, or
  an unfilled volume for a refused file): refuted, +0x38 is always filled and a texture is created only on the accepted
  path. The previous table kept: refuted, a texture is reused only on an equal name pointer; the one exception is
  Inferred (an entry-cache acquire 0x140CB2A10 that returns no entry, status 8, leaves the slot untouched and the
  previous table bound; it is not the missing-file path; 0x1427DB25A..0x1427DB44D, 0x1427E1618).
- Table weights that follow the base data (the new table gets t): refuted by the stores at 0x14064DF8A (t into weight 0,
  the old name) and 0x14064DFA3 (1 - t into weight 1, the new name). A smoothstep for weather: refuted, the code only
  divides.
- An 8-bit tonemap output: refuted, no 8-bit target is in the 0..0x0D ping-pong. The LUT pass skipped when no table is
  named: refuted, IsActive and RenderEffectRange have no such test and empty slots bind the identity. A quad with a
  half-texel shift: refuted, the quad needs ISM+0x48 and there is no offset.

### 8.5 The interior default image space

| id | rule | label |
| --- | --- | --- |
| C39 | TESObjectCELL::GetImageSpaceBaseData 0x1403B5270 (S 0x1404CB350) and GetImageSpaceLUTData 0x1403B52F0 have one shape: an interior whose +0x41 bit 0 (DATA 0x100, use sky lighting) is clear takes its own image space (ExtraDataList::GetImageSpace, the XCIM; LUT via 0x140095730), else form 0x167 (GetFormByNumericID at 0x1403B52AA); a sky-lit interior takes the weather blend 0x1459D96B0 (LUT 0x1459D9710); an exterior (world = cell+0xC8) takes the weather blend when the world is null or world+0x190 is 0, else its XCIM, else 0x167 (world+0x190 = LTMP is Inferred). Sky::Update 0x14064DCAF..0x14064DFCA asks ExtraDataList::GetRoomImageSpace first, then the cell; with neither it sets only the table data (GetImageSpaceLUTData and SetLUTData, 0x14064DDC0..0x14064DDCF). Sky::UpdateHDRValues copies 0x167 into the blend in sky mode [Sky+0x36C] == 0 (0x140651D2A) and returns early for modes 1 and 2. 0x160 is never selected: the only GetFormByNumericID(0x160) is TESDataHandler::GenerateDefaultObjects 0x140111E78, an existence check before MakeDefaultInterior (S: one site, 0x1402E2C7D); the string "DefaultImageSpaceInterior" (0x142C579A0) has one reference, in the same function; 0x167 is used at 9 sites in A and 9 in S; no DOBJ entry names 0x160, 0x161 or 0x167 (396 entries, Measured). A lighting template carries no image space (BGSLightingTemplate::Load 0x1403791E0 compares no image-space subrecord: the investigator's read) | Read (A and S) + Measured |
| C40 | Census, winning CELL records over Fallout4.esm and the six DLC masters in official order: 1,412 interiors, 397 with XCIM, 1,015 without; none sky-lit (0x100) or 0x80; 3 with a nonzero LTMP (no effect: LGTM carries no image space); 1 XCIM names 0x167, none names 0x160. One of the 1,015 is DLCCoast's DELETED override of CELL 001DFB07 (flags 0x40020, no EDID), so the live set that takes 0x167 (room image spaces aside) is 1,014. Per-master counts agree except DLCCoast (96/64 by the verifier, 95/63 by the investigator). The investigator's "only 9 are not storage or copy cells" rests on a name filter and is not a reproducible count (the verifier's stricter filter gives 6) | Measured (two programs; the verifier's correction) |

The two default records (Fallout4.esm; both programs agree byte for byte; DefaultImageSpaceExterior 0x161 is ENAM-only,
14 floats):

| field | 0x167 DefaultImageSpace | 0x160 DefaultImageSpaceInterior |
| --- | --- | --- |
| HNAM (HDR[0] to HDR[8]) | 2, 0.02, 0.33, 0.1, 5, 1, 1, 0, 0.18 | 2, 7 (drawn as 0.02, C4), 0.33, 0.1, 5, 0.5, 1.8, 1.5, 0.18 |
| CNAM (xEdit order: saturation, brightness, contrast) | 1, 1, 1 | 0.9, 1.5, 1.1 |
| TNAM (amount, R, G, B) | 0, 1, 1, 1 | 0, 0, 0, 0 |
| DNAM | 0, 0, 0, 2 | 0, 0, 0, 2 |
| TX00 | none (identity, C30) | none |

BMT: `GpuTonemapSettings.ForGame(Fallout4)` returns Fallout4EngineDefaults (0x167's values, SkyScale drawn as 1, SA-10)
for interiors and exteriors (section 4), so an interior without XCIM already draws the game's record. BMT has no room
image space and no camera room (O-13), and resolves a WRLD INAM step for exteriors that TESWorldSpace::Load may not read
(its 28 compared signatures hold no INAM; one indirect jump leaves it Inferred, O-18).

### 8.6 Which retail tables exist (Measured once)

Measured by the main session on 2026-11-12 with its own record walker and the lane's BA2 reader
(`impl/measure/lut_census.py`, output `lut_census.out.txt`; nothing extracted; no second reader yet) over the installed
game's 79 archives and the seven masters. The identity table `Textures\Effects\LUTs\ColorLUT.dds` is in
`Fallout4 - Misc.ba2` (12,416 B, accepted); one IMGS names it and no interior or weather reaches that record. The
winning IMGS records (334, 250 with a TX00) name 43 distinct tables: 37 exist and pass the acceptance test (35 in
`Fallout4 - Misc.ba2`, 2 in `DLCCoast - Main.ba2`), 0 are refused, and 6 are held by no archive and no loose file
(Fallout4.esm alone: 37 names, 35 accepted, 2 missing). The six (TX00 as stored; the game prefixes `Textures\`):

| TX00 | IMGS | reached by |
| --- | --- | --- |
| `ColorLUT.dds` | 001ED5CC DefaultImageSpaceF4Test2 (Fallout4.esm) | nothing |
| `Effects\LUTsEffects\LUTs\LUT_CW_ClearDAY.DDS` | 001955D2 CW_ClearDAWN_E (Fallout4.esm) | nothing |
| `Effects\LUTs\DLC03ColorLUT_Nucleus.dds` | xx0501CB DLC03_Nucleus (DLCCoast.esm) | 1 interior: DLC03Nucleus xx003A6F |
| `DLC06\Effects\LUTs\DLC06LUT_Interior.dds` | xx00434C DLC06ImageSpaceF4Interior (DLCworkshop03.esm) | 1 interior: DLC06VaultWorkshop xx000F31 |
| `DLC06\Effects\LUTs\ColorLUT_DLC06.dds` | xx001E15 DLC06ImageSpaceF4 (DLCworkshop03.esm) | nothing |
| `DLC04\Effects\LUT\DLC04LUT_Interior.dds` | xx042FC4 DLC04ImageSpaceInterior (DLCNukaWorld.esm) | 5 interiors: DLC04BottlingPlant01 xx01951E, DLC04BradbertonsOffice01 xx00CF63, DLC04GZNukaGalaxy01 xx010CA5, DLC04GZTheater01 xx00DC23, DLC04SafariPrimateHouse xx01E416 |

A substring search of every archive name finds none of them misplaced, and RD-1's verifier (its own name walk, 507,570
names in every BA2) finds none of the three add-on interior names; DLCCoast ships only colorlut_dlc03radstorm,
colorlut_fogmist and colorlut_mistday. Reach: 309 of 1,419 interior cells (this walker's count, one with the deleted
flag, 402 with XCIM; C40 counts winning records) reach an image space that names a table; 302 of those tables exist, and
SEVEN add-on interiors reach a missing one (DLC03Nucleus, DLC06VaultWorkshop and the five Nuka-World cells), which the
game draws through the identity with weight 1 (C31, C33; room image spaces, O-13, aside). The 107 weathers reach 210
distinct image spaces, all resolved; 177 name a table and every one exists, so no weather names a missing table; 29
weathers name no table in any slot.

### 8.7 Worked: DLC03Nucleus, a mid grey

One slot, weight 1, the named file missing (C33), a tonemap output c = 0.2176376 (g = 0.5), Emulated in float32 by both
RD-1 programs: the identity gives 127.50008 before storage; with RT 1 stored as R11G11B10 (R and G 0.216796875; B
0.21875 rounded to nearest, 0.21484375 toward zero) the 8-bit result is 127,127,128 rounded to nearest and 127,127,127
toward zero (the rounding mode is O-14). Near misses: black gives 0,0,0; the previous table kept (LUT_CW_ClearDAY as the
example) gives 139/140 (the investigator's figure, not re-derived by the verifier); no LUT pass at all gives the
identity's value, so a test sees the missing slot contribute weight x g only when it pairs it with a non-identity slot
(the investigator's note).

### 8.8 Fade, modifiers and the compute path: entry points

- Cinematic fade (Read): group 45 replaces group 44 when [ISM+0xD8] > 0 (HDR::Render 0x1428697E6); HDR::UpdateParams
  0x142869B68..0x142869B96 uploads constant 4 = ([ISM+0xDC], [ISM+0xE0], xmm1, [ISM+0xD8]) to cb2[5]; the program ends
  with lerp(graded, cb2[5], cb2[5].w) on xyzw, alpha too, after contrast and brightness and before the LUT. The offsets
  are ISM-relative, kCurrentEOFData+0x58..+0x64; the field names (amount and color) are Inferred. Near miss: "EOF+0xD8",
  the investigator's offset, corrected by the verifier.
- Bloom threshold and scale from the EOF data (Read): ISM+0x88 and ISM+0x8C (C24), so a modifier that edits HDR[2] or
  HDR[3] moves the bloom. Near miss: BLOOM_SCALE as a composite weight (C26 adds with weight 1).
- Tonemap constants c0..c2 (HDR::UpdateParams 0x142869A50, C4) and the adaptation speed (0x142869C79; the investigator's
  "EOF+0x80", base not checked: its "EOF+0xD8" proved ISM-relative) take the modified EOF data. Near miss: an IMAD as a
  separate post pass: refuted by the investigator, it only edits the EOF data the HDR effect reads.
- IMAD chain (the investigator's read; NOT CHECKED by the verifier, O-17): ResetToBaseData 0x1427DABD0 sets
  kCurrentEOFData to the override (ISM+0x68) or the base (ISM+0x60) each frame; ImageSpaceModifierInstanceForm::Apply
  0x140396530, ImageSpaceManager::ApplyModifier 0x1427DACD0, ImageSpaceData::ApplyBaseModifier 0x14284CD20 /
  ApplyModifierData 0x14284CF80, finished by NormalizeColors 0x14284CC20 through FinishApplyModifiers 0x1427DAD50; DOF
  and radial-blur instances 0x1403974B0, 0x140397A80. Near miss: reading these addresses as settled.
- HDRCS (Read + Measured): the compute variant, manager index 4, is built only under bHDRinCS:Display (setting object
  0x1438C9860, stored 0, read by its constructor and HDR's); no shipped INI sets it, so the compute adaptation program
  of section 2's last correction does not run by default. Its Setup 0x1428D3870 and Render 0x1428D3E60 addresses are the
  investigator's, NOT CHECKED. Near miss: taking the compute path as the default.
- The mask t3 (Read): RT 0x1E when 0x1438C9814 (UsePipboyScreenMask) is set, else [[0x146541FA8]+0x38]; a masked pixel
  outputs the bloom texture unexposed (C26). Near miss: reading C15's "alpha-4 pixels pass through" as the scene passing
  through: the binding makes t0 the bloom; why is O-16.

### 8.9 Side findings (the reduction and the adapted luminance)

- The 1x1 adapted-luminance targets 0x4B/0x4C are created with format 0x1A, R11G11B10_FLOAT (a 6-bit mantissa), in the
  same loop as the levels (Read by both programs), not fp16 (SA-17). The investigator's float11 emulation
  (adapt_float11.py: at 60 fps and speed 3 a convergence stops 29% short rising 0.05 to 0.4345 with round to nearest,
  42.5% toward zero, and 55% short falling to 0.0574, 0.5% toward zero; fp16 within 1.8%) is NOT CHECKED by the
  verifier; the rounding mode is Open (O-14).
- The reduction (the investigator's side finding; the verifier read only the ceil sizes, C23): RT 0x46 (the same RGB 4x4
  box that feeds the bloom), then HDRDownSample4RGB2Lum (0x68, 4 bilinear taps) to 120x68 at 1920x1080,
  HDRDownSample16Lum (0x67, 16 point taps) at each ceil(/4) level down to 2x2, and HDRDownSample16LightAdapt (0x6C) to
  1x1 (0x1428693D9..0x1428696A8); groups 48 and 53 are byte-identical programs (SA-2).

### 8.10 Open after this read

- O-12. Where the LUT pass writes: whether the TAA pass (the exe default sAntiAliasing is "TAA") sits inside effects
  0x10..0x15, which decides RT 0 (the back buffer, its R8G8B8A8_UNORM format NOT CHECKED) against RT 2 (R11G11B10_FLOAT)
  for the graded output; the ISM+0x1B5 condition is Inferred 0.
- O-13. The room-transition triggers (ForceNextRoom inlined at 0x140E9BCC4, StartSkyBlend 0x14064D230,
  PlayerCharacter+0x93F, the writer of Sky+0x394 bit 2) and that the room is the camera's (Inferred); how many retail
  room markers carry their own image space (not counted). BMT has no camera room.
- O-14. Device measurements, not reads: the GPU's rounding into R11G11B10 (it decides the worked grey of 8.7 and the
  adaptation stall of 8.9) and its attribute interpolation at the single edge column of a 1366-wide target (C36).
- O-15. Below TGetOrCreateStream (the location traversal 0x141B81910) no rename and no log are Inferred; the
  cache-failure path that keeps the previous table is Inferred; the previous-table rival 139/140 is not re-derived.
- O-16. Why masked pixels (t3.a x 255 = 4) output the bloom texture, and what [[0x146541FA8]+0x38] is.
- O-17. The IMAD chain addresses (ApplyModifier and its callees, ResetToBaseData) and the HDRCS Setup and Render
  addresses: NOT CHECKED. The fade field names at ISM+0xD8..+0xE4: Inferred.
- O-18. That TESWorldSpace +0x190 is LTMP (Inferred) and whether TESWorldSpace::Load's one indirect jump reads an INAM
  (BMT's WRLD INAM step for Fallout 4).
- O-19. The name and unit of the transition clock 0x145B5B6D0 and the runtime writers of the dynamic-resolution factors
  0x143850CB8/0x143850CBC (Inferred: seconds, 1.0); not re-located in S: UpdateWeather's T formula, SelectScreenShape
  and the effect-index store in InitEffects.

### 8.11 Evidence

TestOutput/re-wave-20261029-newgen/FO4-IMGSPACE2: `re/REPORT-from-journal.md` (the investigator), `verify/VERDICT.md`
and `verify/REPORT-from-journal.md` (the binding verdict: settled in part), `impl/measure/MEASUREMENTS.md`,
`lut_census.py` and `lut_census.out.txt` (the table census of 8.6).
TestOutput/re-wave-20261029-newgen/FO4-IMGSPACE2-RD1: `re/REPORT-from-journal.md` (the investigator),
`verify/VERDICT.md` and `verify/REPORT-from-journal.md` (the binding verdict: settled in part; not settled: the
transition triggers, the RT 0 format and the TAA placement, the GPU's R11G11B10 rounding, and no rename below
TGetOrCreateStream).
