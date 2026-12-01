# New Vegas daylight: the hour-to-Lighting30 constant chain

Date 2026-10-28 (read and verified), staged 2026-10-29 (lane FNV-DAYLIGHT). Evidence:
TestOutput/re-wave-20261028/FNV-DAYLIGHT (the investigator's re/REPORT.txt, round 2; the independent verifier's
verify/VERDICT.md and verify/three_hours_verify.json; the design and its review). Only the verifier's CONFIRMED claims
are stated here as facts; PARTIAL claims are stated with the part that holds, and everything else is labeled.

Labels: Read (traced in code, with the address and image), Emulated (run over real inputs), Measured, Inferred,
Assumed, Open.

Images:

- X360: Fallout_Release_MemDebug.exe 2010-8-22 with its PDB (0x82xxxxxx / 0x83xxxxxx).
- PC: the FalloutNV 1.4 runtime image (0x00xxxxxx / 0x01xxxxxx).
- April dumps: Sample/MemoryDumps/Fallout_Release_MemDebug.xex.dmp (exe 2010-04-05, hour 17.10602) and Jacobstown.dmp
  (2010-04-08, hour 12.26169). Their code images are earlier builds than the PDB; their globals were located by
  matching functions and are given as "April".
- ESM: Data/FalloutNV.esm and the nine DLC and pack masters of the 2022-5-24 Steam build.

## 1. What the game does

### 1.1 Colors (C1 to C5: Read in both builds, Emulated against both dumps)

- Sky::UpdateColors (X360 0x8246F608; PC 0x0063B120, 0x0063BB40): mode 0 sets fixed defaults (sun 0.95 / 0.85 / 0.85,
  ambient 0.35 / 0.35 / 0.43), mode 1 takes the cell's colors; otherwise Sky::FillColorBlend chooses two bands and a
  weight, and SkyColor[i] (Sky+0x3C+12i) for each of the ten NAM0 types comes from weather+0x118+(6i+slot)x4. Ambient is
  type 3, sunlight type 4; +0xC0 (SunSpecularColor) := +0x6C (sunlight).
- Sky::FillColorBlend (X360 0x8246E040; PC 0x0063B630): over begin = max(SRB - 0.5, 0) and end = min(SSE + 0.5, 23.99)
  (0x41BFEB85): begin < h < SRE gives sunrise blended toward night before the leg's midpoint, toward day after it;
  SRE <= h <= 12 day to high noon; 12 <= h <= SSB high noon to day (noon is Sky+0x12C = 12.0); SSB < h < end sunset
  blended toward day before the midpoint, toward night after it; any other hour inside (begin, end) is the data-error
  Warning (string 0x8204F778) with day alone; every other hour is night. Weights [wp, (1-w)p, (1-p)w, (1-p)(1-w)].
- fDaytimeColorExtension = 0.5 is a GameSettingCollection setting (X360 .data 0x8323CA34, initializer 0x83130528; live
  April 0x832B6018 = 0.5; PC 0x011CCBDC). No retail New Vegas master carries the GMST.
- Sky::SetColor (X360 0x8246EEF0; PC 0x0063C690): the weighted byte sum times 0.003921569, the lightning flash only for
  types 3 and 4 with no last weather, then clamped.
- Control: a float32 model of all of this reproduces the live SkyColor[0..9] of both April dumps, 30 of 30 channels each,
  maximum error 5.96e-8 (Sky objects 0x445578B0 and 0x457EDBE0). Near miss: the day slot alone matches 15 of 30.

### 1.2 The sun light (C6, C18 to C20: Read in both builds, live controls in both dumps)

- Sun::Update copies SkyColor[3] -> m_kAmb (+0xF4), SkyColor[4] -> m_kDiff (+0x100) and SunSpecularColor -> m_kSpec
  (+0x10C) UNSCALED (X360 0x82475748..0x824757C0). Nothing later writes the light's colors or m_fDimmer; the disc alpha
  reaches only the billboard and the glare. The live light colors are bit-exact in both dumps.
- The LIGHT is not the sun DISC. On the day leg h in [srMid - T/2, ssMid + T/2] (T = fSunAlphaTransTime), x = (1 - 2t) X.
  The disc and glare nodes sit at (x, fSunYExtreme, |X| - |x|), but the light's local rotation row 0 is
  normalize(-x, fSunYExtreme, fSunZExtreme), on an identity matrix of 48-byte VMX rows at light+0x40, so m_kWorldDir is
  that vector (X360 0x82475574..0x8247573C, fneg 0x82475630, Y from 0x8323CB74, Z from 0x8323CB80; PC
  0x006421D4..0x006422EE, Z Setting 0x011CCEB4, Y Setting 0x011CCF0C, FCHS 0x006422A7, normalize 0x004A0C10).
- Lighting30Shader::SetupGeometryConstants_Lights then negates the direction, moves it into the geometry's model space
  and normalizes it before the pixel shader reads it as PSLightDir c18: X360 fneg 0x82AAD1BC / C4 / C8,
  D3DXVec3TransformNormal 0x82AAD1E4, D3DXVec3Normalize 0x82AAD1F0; PC FCHS 0x00BBC3A9 / B8 / C6 in the loop that starts
  at 0x00BBC39C (edi = 0x01201C90) and stores back with stride 0x20 over the directional count, then 0x00EE6DF2,
  0x00EE6DEC and 0x004A0C10.
- So a surface is lit, in world space, FROM L = normalize(x, -fSunYExtreme, -fSunZExtreme), which is
  normalize(x, 100, 100) under FalloutNV.esm's GMSTs 800 / -100 / -100. L's elevation is 12.1 deg at 09:00, 33.4 deg at
  12:00 and 9.8 deg at 18:00 under NVDefaultClimate; the disc's are 36.2, 77.5 and 21.5 deg.
- Controls: Jacobstown.dmp's Lighting30 block (April 0x834E5288) holds PSLightDir[0] = (0.512374, 0.607237, 0.607237),
  exactly -m_kWorldDir for an unrotated geometry; in the MemDebug dump it is a z-preserving rotation of it. A float32
  model of Sun::Update reproduces both dumps' sun root within 3.05e-5 and m_kWorldDir within 2.47e-8 and 1.08e-8.
  Near misses, maximum miss MemDebug / Jacobstown: normalize(disc) 1.76 / 1.59; -normalize(disc) 0.376 / 0.745; the
  compiled defaults 1.87 / 0.891; x sign flipped 1.91 / 1.02; (-x, -Y, -Z) 0.408 / 1.21.
- The night legs run x from -X back to +X through the same code (X360 0x824755AC..0x82475610). That the sun light keeps
  shining at night, with the night-slot sunlight color, is Inferred from that code path: no dump runs at night, and the
  light's presence in a Lighting30 draw's slot 0 at night is not traced (Open, O-7). A night dump, or a read of where
  the sun's ShadowSceneLight is added to or removed from the light list, would close it.
- GMSTs (C17): fSunXExtreme / fSunYExtreme / fSunZExtreme compile to -400 / 25 / -100 (X360 .data 0x8323CB68/74/80; PC
  0x0104F34C / 0x010181E8 / 0x01024100, initializer 0x00F590D0); GMSTs 0xA16 / 0xA17 / 0xA18 = 800 / -100 / -100 are in
  FalloutNV.esm only (live 800 / -100 / -100 in both dumps and the PC image). Fallout3.esm carries the same three values
  and no Fallout 3 DLC overrides them (Measured, designer census D2); Fallout3_PC.exe runs the same Sun::Update
  (section 4).

### 1.3 The constants (C7, C8 partial, C9, C11, C12 partial, C14)

- SetLight routes type 0x11 (Lighting30) by bPointLight (+0xF4) to SetPointLight3x or SetDirectionalLight3x (X360
  0x82A5F680). SetupGeometryConstants_Lights (0x82AACD18): f = BSShaderProperty+0x74 (fForcedDarkness); slot 0 goes to
  SetDirectionalLight3x (0x82AACE3C), slots 1+ to SetPointLight3x (0x82AACE8C); pass ids 0x17E..0x185 send slot 0 to
  SetPointLight3x (0x82AACDE8).
- Products (the confirmed part of C8): AmbientColor = m_kAmb x d x f, w 1; PSLightColor[0] = m_kDiff x d x f x
  fLODDimmer x [bHDR && !bInterior ? fSunlightDimmer : 1], w = fShadowLODDimmer (X360 0x82A5F228, gate
  0x82A5F434..0x82A5F460; PC 0x00B70DE0, 0x00BB95E0, 0x00BBB790). Live in both dumps: bHDR 1, bInterior 0,
  fSunlightDimmer 1.21, PSLightColor[0] = 1.21 x m_kDiff. The sun's ShadowSceneLight holds fLODDimmer 1.0 and
  fShadowLODDimmer 0.0 (C9). Sun::Initialize stores m_fDimmer 1.0 (C10's -1.0 is overwritten at 0x82474408).
- fSunlightDimmer (X360 0x832B3414) is written by Renderer::Init 0x82320680, SetSkyParam 0x823FA3C0, the
  BSShaderManager constructor 0x82A39D94 and ImageSpaceManager::ApplyCurrentParameterData 0x82A7C29C (from +0x40).
- PC register map (the confirmed part of C12): AmbientColor c1, PSLightColor c3+i, PSLightDir c18, PSLightPosition
  c19..c21. The land pixel shader (SLS2128) binds the same c1, c3 and c18 as the mesh shaders: there is no landscape
  feed of its own. The raw bytecode saturates every N.L (dp3_sat; the text disassembly drops the modifier); the light
  SUM is mad_sat in only 14 of 124 SLS pixel shaders of package 002 and 8 of 119 in package 019, not in SLS2128.
- Point lights (C14): point count = min(n, iMaxLights) - 1 with iMaxLights 20 (.data 0x8325BF2C): at most 19 point lights
  in one draw's constants after the sun in slot 0 (0x82AACF9C..0x82AACFCC); SetPointLight3x rejects index 0x14
  (0x82A5F50C). No camera term enters the count. The reach test is BoundWithinLightRadius 0x82A8A228 and the sort key
  (|P - C| - r) / R (0x82A8A3F8); the order is one reader's (descending, C13 PARTIAL) and which 19 survive when more
  reach one draw is Open (O-4).

### 1.4 The three-hour table (verifier, NVWastelandClear under NVDefaultClimate, HDR off)

| hour | ambient (c1) | sun (c3) | engine L |
|---|---|---|---|
| 09:00 | 0.352941 0.426471 0.556863 | 1.0 0.890196 0.666667 | (0.955330, 0.208979, 0.208979) |
| 12:00 | 0.388235 0.470588 0.603922 | 1.0 0.890196 0.666667 | (0.628539, 0.549972, 0.549972) |
| 18:00 | 0.341176 0.411765 0.541176 | 1.0 0.890196 0.666667 | (-0.970714, 0.169875, 0.169875) |
| 18:30 | 0.491765 0.534118 0.704314 | 1.0 0.805490 0.530196 | (-0.975612, 0.155211, 0.155211) |
| 19:30 | 0.709020 0.707451 0.927843 | 0.930196 0.692549 0.425098 | (-0.982357, 0.132240, 0.132240) |

At 09:00, 12:00 and 18:00 BMT's former constants already equalled these on an N.L = 1 face; the visible difference was
the direction. BMT's former disc-as-light lit flat ground at 12:00 by up to 108.7/255 brighter, left north and east
walls at ambient where the engine lights them (up to 140.2/255), and its visibility fade darkened a lit face by 63.8 and
177.9/255 at 18:30 and 19:30; the unextended windows moved the dusk colors by 9.6 and 30.0/255.

## 2. What BMT does (since this package)

- New Vegas (AtmosphereProfile.FalloutNewVegas, SunPathModel.FalloutNewVegasLight): Resolved.SunWorldDirection is
  FalloutNewVegasSunLight.Direction = normalize(x, -fSunYExtreme, -fSunZExtreme) at every hour, through
  SkySunProfile.ResolveNewVegasLightDirection (each GMST override if finite, else the masters' 800 / -100 / -100);
  Resolved.SunBillboardDirection keeps the disc's triangle position. fSunZExtreme is read from the load order.
- New Vegas SunColor is the NAM0 Sunlight band unscaled (C6). SunIntensity stays the disc visibility for its other
  consumers (A-1). Without an authored NAM0 Sunlight row the placeholder palette keeps the daylight fade (A-12).
- New Vegas NAM0 colors (all ten types; type 9 by inference from C1) sample over the 0.5 h widened windows; the cloud
  layers' colors and opacities stay on the authored windows (AtmosphereProfile.CloudColorUsesExtendedWindows; no read
  covers Clouds::Update), and the fog distance day fraction keeps the plain factor (FNV-DAYLIGHT did not read
  Sky::UpdateFog; FO3-SUN reports the widened windows there, not adopted).
- The b3 lane SunDirIntensity.xyz carries L to reference.frag.hlsl and terrain_textured.frag.hlsl (Lighting30 draws, c18:
  Read); the ADT tangent-space sun, grass and the sun shadow take the same lane (Inferred); the FNV water shaders' sun
  vector is unread and follows L (Open, owner call 7.2); the 2D hillshade follows the 3D light. No shader changed: BMT
  already saturates N.L and leaves the sum unsaturated, as SLS2128 does. The four reference_classic_skin pixel shaders
  read the same lane but are Oblivion's path, not New Vegas draws.
- New Vegas exterior cells take PlacedLightFrameBudget.ExteriorCellCap = the 64-light frame budget instead of 16 a cell.
- `render world` and `render world-terrain` take `--hour` (and `--weather`) for Fallout 3 and New Vegas and upload the
  same b3 constants the 3D view packs (AtmosphereConstants12, WorldAtmosphereCaptureContext).
- Fallout 3 takes the same rules since FO3-SUN (2026-12-01, section 4): AtmosphereProfile.Fallout3 spells out New
  Vegas's values (the light vector, the unscaled color, the widened NAM0 windows, the clouds and fog unchanged).

## 3. Stated approximations and Open items

Approximations:

- A-1: SunIntensity (b3 SunDirIntensity.w) stays the disc visibility. It gates the classic specular term, the water sun
  gates and the moon fallback fade; the engine's specular takes m_kSpec unscaled (C6), so at dusk and night BMT's
  specular is too weak.
- A-2: fForcedDarkness, the LOD dimmer and the sun's m_fDimmer are taken as 1 (C9 live; C10 resolved to 1.0; "all
  ordinary play" Inferred).
- A-3: the HDR sun factor is the active IMGS's SunlightDimmer; the live 1.21 matches no retail IMGS (O-1).
- A-4: the SLS variants that saturate the light sum are not distinguished.
- A-5: BMT shades in world space with world normals; the engine transforms L into model space per geometry. Equal under
  uniform scales (Inferred).
- A-6: the 64-light frame budget, nearest the camera, is BMT's GPU bound (a 64-bit tile mask), with no engine
  counterpart; interiors keep 64 a cell, other games 16 a cell.
- A-7: the night leg's x is BMT's linear wrap (the code path Read, the parameter Inferred).
- A-8: climate windows pass through BMT's normalization, which clamps no retail climate (Measured, 46 climates); the
  data-error branch is not modeled.
- A-9: weather transitions stay BMT's lerp of two resolved states (linear in the weights, as FillColorBlend's sum is; the
  direction does not depend on the weather).
- A-10: grass and the sun shadow follow L (Inferred); the shadow cascade fit at 7 to 12 degrees of elevation is not
  qualified.
- A-11 (CLI): with `--hour` there are no shadows, fog, sky or placed lights; one weather, no transition, no modifier
  clock; the HDR lane is on (the capture renders HDR), so Lighting30 takes no SDR ambient clamp. Placed objects take
  the 3D view's material route in that state (lighting on, no projected sun shadow, fog off, no placed lights): the
  capture sets the reference renderer's active ADT gate as the viewer does each frame, so ordinary New Vegas
  materials draw on the SLS2000 route, not the "lighting-disabled" fallback.
- A-12: a New Vegas or Fallout 3 weather without an authored NAM0 Sunlight row keeps BMT's placeholder palette and its
  daylight fade; the engine's mode-0 defaults (sun 0.95 / 0.85 / 0.85, ambient 0.35 / 0.35 / 0.43) belong to a sky
  mode BMT does not model.

Open:

- O-1: the source of the live fSunlightDimmer 1.21 (read ImageSpaceManager::ApplyCurrentParameterData's +0x40 source in
  an April dump).
- O-2: the X360 write-back of the negated, transformed direction (VMX after 0x82AAD224); the live data shows the result.
- O-3: X360 Lighting30 pixel-shader microcode saturation.
- O-4: which point lights survive when more than 19 reach one geometry, and whether the rest are dropped or drawn in
  another pass. A Bucket-B census of how often more than 19 reach one reference's bound should come first.
- O-5: the FNV water shaders' sun vector (lane FNV-WATER).
- O-6: closed 2026-12-01 by FO3-SUN (section 4): Fallout 3's Sun::Update light vector, FillColorBlend extension and
  constant negation are New Vegas's.
- O-7: the night light was never exercised by a dump.
- O-8: whether New Vegas's cloud colors take FillColorBlend's widened weights (Clouds::Update and the sky shader's cloud
  color are unread); BMT keeps them on the authored windows. FO3-SUN (section 4) reports the widened windows in both
  games (not re-verified, not adopted).
- O-9: whether Sky::UpdateHDRValues' IMAD band weights use the widened windows; BMT's classic weather grade keeps the
  authored windows, so with one `--hour` the colors and the grade (both games) can disagree by up to 0.5 h at dusk.
  FO3-SUN (section 4) reports the widened windows in both games (not re-verified, not adopted).

## 4. Fallout 3 (FO3-SUN, 2026-12-01)

Image: Sample/ReverseEngineering/Fallout 3 (PC)/Fallout3_PC.exe 1.7.0.4 (plain x86, base 0x400000, the identity sweep's
image). Evidence: TestOutput/matrix-plan-20261116/FO3-SUN (the read's read/READ.md; the package's own re-read of the
Sun::Update, FillColorBlend and Lighting30 ranges, measure/v01 to v03, and its float32 model, measure/m02). All Read
unless labeled.

- Sun::Update (Sun vtable slot 3, 0x6C92D0): the day leg runs from b = (SRE + SRB) / 2 - T / 2 to
  e = T / 2 + (SSE + SSB) / 2 (0x6C9708..0x6C97C5); x = (1 - 2 (h - b) / (e - b)) X inside it, and the night legs are
  x = (2 (h - e) / (24 - (e - b)) - 1) X after it and (2 (24 - e + h) / (24 - (e - b)) - 1) X before it
  (0x6C99BE..0x6C9A42). The disc and glare nodes take (x, Y, |X| - |x|) (0x6C9A80..0x6C9A98); the light's local
  rotation column 0 takes normalize(-x, Y, Z) (xorps 0x6C9A71, normalize 0x5969C0 called at 0x6C9AB8), which
  NiDirectionalLight::UpdateWorldData 0xCA73C0 copies into m_kWorldDir (+0xF0). Settings: the Setting objects
  fSunXExtreme / fSunYExtreme / fSunZExtreme at 0x01105034 / 40 / 4C (values at +4: 0x01105038 / 44 / 50, compiled
  -400 / 25 / -100; Fallout3.esm's GMSTs 0xA16..0xA18 are 800 / -100 / -100), fSunAlphaTransTime at 0x01105028 (value
  0x0110502C = 2.0).
- Colors: SkyColor[3] (Sky+0x60), SkyColor[4] (Sky+0x6C) and the sun specular (Sky+0xC0) are copied into the light's
  m_kAmb (+0xC8), m_kDiff (+0xD4) and m_kSpec (+0xE0) unscaled (0x6C9B03..0x6C9B60); the disc alpha reaches only the
  disc and glare properties (0x6C990D, 0x6C9975).
- Sky::FillColorBlend 0x6C2DD0: begin = max(0, SRB - e) (GetBeginSunriseColors 0x6C3130), end = min(23.99, SSE + e)
  (GetEndSunsetColors 0x6C31A0), e = fDaytimeColorExtension (Setting object 0x01104EC0, value 0x01104EC4 = 0.5; no
  Fallout 3 master authors the GMST, Measured); New Vegas's sunrise and sunset legs, midpoints and weights;
  SRE <= h <= SSB is day alone. Four slots a type (weather + 0xE0 + (4 type + slot) x 4), no high noon and no
  data-error Warning. Sky::UpdateColors 0x6C5CE0 runs one FillColorBlend for all ten types (0x6C5F27..0x6C5FE4), and
  Sky::SetColor 0x6C5260 sums the weighted bytes and multiplies by 0.003921569.
- Stated approximation: the Setting is a GameSetting (vtable 0xF3C25C, the class of the sun GMSTs Fallout3.esm
  overrides), so a plugin GMST would change Fallout 3's width; BMT keeps 0.5 h, as for New Vegas (no Fallout 3 master
  authors it).
- Lighting30's lights setup 0xBDA820 negates each component (xorps 0xBDAABC / 0xBDAACA / 0xBDAADD), calls
  D3DXVec3TransformNormal (thunk 0xD7AC2D, d3dx9_42) and D3DXVec3Normalize (thunk 0xD7AC21), then normalizes inline
  (0xBDAB07..0xBDAB74). So a surface is lit from L = normalize(x, -fSunYExtreme, -fSunZExtreme), as in New Vegas.
- The one difference: Fallout 3 has no high-noon slot. Every retail Fallout 3 weather stores four bands (45 of 45 NAM0
  are 160 bytes over the six masters, Measured), and BMT's sampler pivots on 12:00 only for an authored HighNoon band,
  so it gives Fallout 3's result.
- The Xbox 360 master (2008-8-22) stores WastelandClear's NAM0 with each color word byte-reversed, and the same TNAM
  and GMSTs (Measured). Its executable is not read: the Xbox 360 rule is Inferred from this read and New Vegas's
  Xbox 360 read.
- BMT: AtmosphereProfile.Fallout3 spells out New Vegas's values; SunPathModel.FnvTriangleWave and
  AtmosphereState.FnvSunPathDirection are gone. Pinned by Fallout3SunLightTests (synthetic, against the float32
  model) and Fallout3DaylightRetailTests (opt-in: the PC master against the model, the Xbox 360 master against the PC
  master, and the 45-weather census).

WastelandClear 0x00064609 under WastelandClimate 0x00017907 (5 / 9 / 16 / 20 h, color windows 4.5 to 20.5; the model,
HDR off), and the largest change from BMT's former Fallout 3 rules in 1/255:

| hour | ambient (c1) | sun (c3) | engine L | change: ambient, sun |
|---|---|---|---|---|
| 05:15 | 0.261438 0.394771 0.427451 | 0.448366 0.354248 0.219608 | (0.979687, 0.141797, 0.141797) | 6.7, 114.3 |
| 06:00 | 0.244444 0.436601 0.427451 | 0.724183 0.414379 0.109804 | (0.984732, 0.123091, 0.123091) | 5.3, 184.7 |
| 12:00 | 0.254902 0.529412 0.619608 | 1.0 0.807843 0.666667 | (0.399004, 0.648381, 0.648381) | 0, 0 |
| 16:30 | 0.259259 0.498039 0.578649 | 0.970370 0.722440 0.548148 | (-0.961130, 0.195230, 0.195230) | 1.3, 3.8 |
| 18:00 | 0.272331 0.403922 0.455773 | 0.881482 0.466231 0.192593 | (-0.978866, 0.144605, 0.144605) | 5.2, 114.3 |
| 19:30 | 0.276688 0.368627 0.430937 | 0.481046 0.351634 0.242266 | (-0.981614, 0.134972, 0.134972) | 1.8, 122.7 |
| 20:15 | 0.277996 0.356863 0.428322 | 0.249673 0.308497 0.307625 | (-0.974817, 0.157691, 0.157691) | 1.0, 78.7 |
| 02:00 | 0.278431 0.352941 0.427451 | 0.172549 0.294118 0.329412 | (0.839140, 0.384606, 0.384606) | 0, 84.0 |

BMT's former light was the disc's direction by day and (0, 0, -1) at night: at 12:00 it differs from L by 0.78 in its
largest component.

Not adopted here, for both games (the read reports each; an owner or foundation call): the star alpha, the cloud
colors, the fog day weight and the image-space band weights over the widened windows; the 64-light frame budget for
Fallout 3 exteriors (Fallout 3 caps point lights at 19 as New Vegas does); the night light stays O-7.
