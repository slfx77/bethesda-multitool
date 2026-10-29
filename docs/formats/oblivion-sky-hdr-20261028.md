# Oblivion's sky: cloud layers, color windows, stars, moons and HDR eye adaptation

2026-10-28. Read in Oblivion 1.2.0416 (the 2022-6-18 Steam build's Oblivion.exe, SHA-256 a8f31384...7dc6, image base
0x400000) by an investigator and checked claim by claim by an independent verifier who re-derived each claim from the
bytes, emulated the code under unicorn and disassembled the sky and HDR shaders of the same build's
Data/Shaders/shaderpackage013.sdp with d3dcompiler_47's D3DDisassemble. Only the verifier's CONFIRMED claims are facts
here; the confirmed part of a PARTIAL claim is used, and its correction is a stated approximation or an Open item. A
design review re-read the design's own reads with capstone (REA closed). Data: Oblivion.esm (the installed copy is
byte-identical to the build's), Clouds.nif from Oblivion - Meshes.bsa, the moon textures from Oblivion - Textures -
Compressed.bsa. Receipts: `TestOutput/re-wave-20261028/OB-SKYHDR/` (verify/VERDICT.md, design/, review/design/).
Labels: Read, Emulated, Measured, Inferred, Assumed, Open.

## 1. Summary

- Clouds.nif's root child 0 (CloudDome:0, 289 vertices) is the DNAM texture, NAM0 type 9 and DATA byte 2; child 1
  (CloudDome:1, 145 vertices) is CNAM, type 2 and byte 1.
- At load every cloud vertex's RGB becomes (1, 0, 0) with its alpha kept, so the tint is the layer's NAM0 color for the
  hour. Opacity is texture alpha x vertex alpha x 1.
- Each layer scrolls along V only, by wind/255 x byte/255 x 0.1 per real second, the frame time capped at 0.166 s.
- Every NAM0 window widens by fDaytimeColorExtension (Oblivion.esm 1.0, exe default 0.5), and the stars fade on the
  widened windows.
- The moons draw additively; the all-zero new-moon textures add nothing. A shadow disc in the sky-upper color sits
  behind each moon.
- HDR006 weights the HISTORY by k = speed^clamp(15 dt, 0, 1), the reverse of Fallout 3 / New Vegas, then clamps the
  length from above. Interiors use their own INI set, HNAM lerps through a transition, and nothing resets the history on
  a cell change; only an explicit clear, the reset callback (Inferred to be the device reset), the multi-GPU per-frame
  path, construction and destruction do (H8). A constant view mean never changes the exposure under yaw.

## 2. Cloud layers

| claim | fact | label | address |
|---|---|---|---|
| C1 | Clouds::Initialize (Clouds vtable 0xA56BE0 slot 2, found by RTTI) walks root children 0 and 1 (`[root+0xB0][k]`, checked against the count at +0xB6) and stores them at Clouds+8+4k. A missing child raises "Missing expected geometry layer in Clouds.nif" (0xA56BF0) | Read | 0x53BF07..0x53BF78, 0x53BFFC |
| C3 | The WTHR loader (vtable 0xA47FEC slot 7) stores DNAM at weather+0x18, CNAM at +0x24, NAM0 (0xA0 bytes) at +0x68, DATA (15) at +0x48, HNAM (0x38) at +0x110, FNAM (16) at +0x58 | Read | 0x4EDF20, jump table 0x4EE11C/0x4EE130 |
| C4-C7 | Clouds::Update: layer 0 takes Sky+0xA8 (NAM0 type 9) and DATA byte 2, layer 1 Sky+0x54 (type 2) and byte 1; layer k's texture is weather+(3k+6)x4. Sky::UpdateColors writes Sky+0x3C+12i from NAM0 for all ten types. The type names (9 Clouds-Upper, 2 Clouds-Lower) are UESP's order (Inferred) | Read + Emulated | 0x53B730, 0x53B792..0x53B8EC, 0x53B9D7, 0x5418F0 |
| C8 | Clouds::Initialize builds two (1, 0, 0) color entries; 0x541790 gives child k entry k, creating a missing color array at (1, 1, 1, 1), then overwrites every vertex's RGB and keeps its alpha. Over Clouds.nif: RGB (1, 0, 0) on 289 of 289 and 145 of 145, alpha unchanged on 434 of 434 | Read + Emulated | 0x53BF8D..0x53BFE5, 0x541790 |
| C12 (confirmed part) | SKYCLOUDS.vso: `oD0.rgb = v.x c4 + v.y c5 + v.z c6`, `oD0.w = v.w c4.w`, c4 = BlendColor0 = the cloud property's +0x6C..0x78 for types 0/1/3/5/6/7. Stored vertex RGB never tints | Read | 0x7BB1A7.., 0x7BD710, jump table 0x7BD908 |
| C13 | Opacity = texture alpha x vertex alpha x BC0.w, BC0.w = 1 (fld1). Types other than 0/5/6 blend SRCALPHA/INVSRCALPHA. TES4 WTHR has no opacity field | Read | 0x53B82C, 0x7BD63B |
| C16-C18 | `scroll[k] += Sky+0xC0 x dt x byte/255 x fWeatherCloudSpeedMax` (0.1, not authored in Oblivion.esm); Sky+0xC0 = DATA[0]/255, blended between weathers; dt = [0xB33E9C] from the timer 0x47D170: max(1, delta ms) x 0.001, 0.166 when delta > 166.67 ms, x fGlobalTimeMultiplier (1.0), 0 while paused. Never wrapped. SKYCLOUDS.vso adds it to V only (`add r0.y, v1.y, c12.x`). Clear after one 60 s step: V 0.0438293 (layer 0), 0.0968858 (layer 1) | Read + Emulated | 0x53B8B3..0x53B98B, 0x53FF90 |
| C19 | Nothing in the cloud path depends on the hour beyond the NAM0 band; fSkyBrightness and fSunBrightness reach only number formatting | Read | 0x7BBA95, 0x7BBEC0, 0x7BBFB2 |

The investigator's suggestion that an R-only selector blackened the owner's "fast" layer is not supported: BMT's
former max(R, G, B) selector equals the engine's result on all 434 retail vertices. The black fast layer's cause is
unidentified (Open O-9).

Clouds with HDR on also take SKYTEX.pso's Params.y (stated approximation A-1, section 7).

## 3. Color windows and stars

- C20 (Read + Emulated): Sky::GetBeginSunriseColors / GetEndSunsetColors return `max(0, srB - e)` and
  `min(23.99, ssE + e)` (0x53FC10, 0x53FC90), e = the fDaytimeColorExtension Setting (0xB36668, default 0.5 from the
  ctor 0x9E5FC0; Oblivion.esm authors 1.0). Every NAM0 type is sampled over those windows, the cloud rows 2 and 9
  included. Near miss: e = 0.5 or 0 against 1.0 differs at 9 of 14 sample hours for types 0, 2 and 9; noon and 02:00 are
  identical.
- C21 (Emulated + Read): Stars::Update (0x5444AA..0x54457E) fades the stars from 1 at the widened sunrise begin to 0 at
  its midpoint with sunrise end, and back from the sunset midpoint to 1 at the widened sunset end. DefaultClimate (TNAM
  6 / 10 / 16 / 20 h) with e = 1: 1 up to 5 h, 0.6 at 6, 0.2 at 7, 0 from 8 to 18, 0.2 at 19, 0.6 at 20, 1 from 21.
  Alpha 0 culls the stars (0x54458B); their color is Sky+0x84 (type 6). Stars is Sky+0x24 (vtable 0xA57144, ctor
  0x5442A0, stored at 0x541368).
- The FO4 Stars::Update curve BMT already implements (`ComputeCreationStarVisibility`) equals C21 on 10 of 10 hours over
  the e = 1 windows; the former daylight fade differs on 6 of 10 (0.25 at 08:00 and 18:00).

## 4. Moons

C22-C24 (Read + Measured):

- The moon's NiAlphaProperty flags are 0x200D: blend SRCALPHA/ONE, no alpha test (0x53CEEE..0x53CF37); type 6 is in
  SetupGeometry's additive set (0x53D1E8).
- masser_new.dds and secunda_new.dds are 8x8 DXT1 whose 56 data bytes are all zero: black, so they add nothing.
- A shadow mesh of type 7 (normal blend, 0x53D231) sits behind each moon, textured from 0x53CFB0 ("Textures\Sky\
  MoonShadow.dds", the string at 0xA56CD8: read by the design and the design review), colored Sky+0x3C..0x44 (NAM0 type
  0, sky upper; 0x53C565..0x53C5A5), alpha min(0x53C100(), Stars+0xC) (0x53C31D..0x53C347).
- MoonShadow.dds is DXT3 512 x 512: 198,379 texels have 4-bit alpha 15, 59,665 have alpha 0, and 4,100 have
  intermediate values 1 through 14 (Measured directly from the original DXT3 blocks and independently decoded).
  The partial-alpha texels correct the earlier claim that every non-opaque texel was clear. Every level-0 color
  block's endpoints are 0xFFFF (16,384 of 16,384; Measured while
  staging), so the disc is white and draws in the sky-upper color.
- That the disc hides the stars behind the moon depends on draw order (Inferred; section 6).

## 5. HDR eye adaptation and HDR values

- H1-H4 (confirmed part, Read): HDR006 is `lrp r2, 1-k, AvgLum(s1), Src0(s0)` = `k x s0 + (1 - k) x s1`, k =
  HDRParam.z ^ TimingData.z, with s0 the history (0x802890(`[0xB43328]`) at 0x7BE683) and s1 this frame's 1x1 average
  (+0x118). TimingData.z = clamp(15 dt, 0, 1) (Emulated: 0.104 at 1/144 s, 0.25 at 1/60, 0.5 at 1/30, 1 from 1/15),
  dt from 0x405290 (0 while paused); HDRParam.z = EyeAdaptSpeed (0x507110). Then the length is clamped from above:
  `min(max(.01, l), U) / max(.01, l)`. The 0.01 is a divide guard, not a floor: a vector shorter than 0.01 keeps its
  length.
- B3 (CONFIRMED): BMT's former TES4 form gave k to the CURRENT average (Fallout 3 / New Vegas's ISHDRADAPT operand
  order, FO3-IDENTITY C1/C3). 90% rise after a 0.1 to 0.5 step: engine 0.400 / 0.417 / 0.424 s at 30 / 60 / 144 fps,
  BMT's former form 0.033 / 0 / 0 s.
- H5 (Read): HDR004 composites `scene x T / L + max(bloom x 0.5 / L, 0)`, `L = max(sum(A), T)`, when iBlendType == 2 (its
  default, 0xB06DEC). The scene gain is at most 1.
- H6 (Emulated 0x540850): each HNAM field is used when strictly > 0, else the [BlurShaderHDR] default; during a
  transition every value is `old + Sky+0xD8 x (new - old)`. HNAM+0x20 ("LUM ramp no tex", weather+0x130) goes to
  0xB2C73C, default 1.1. Clear: speed 0.7, upper clamp 1.1, target 1.2.
- H7 (Read; the flag's meaning Inferred): interiors read the [BlurShaderHDRInterior] values from the +4 slots
  (0x40E920..0x40EA1A) through the getters 0x507060..0x5071C5, which select by [0xB43074]; the passes read TargetLUM and
  UpperClamp through them, so a weather's HNAM never reaches an interior frame. 0x4455E0 sets and 0x445A10 clears the flag
  (that these are the interior and exterior attach is Inferred). Confirmed values: speed 0.5, upper clamp 1.0, target
  1.0, bright scale 2.25. Read by the design review at their getters, not confirmed: blur radius 7 (getter 0x5070E0),
  passes 1 (the blur loop's abs([0xB43224]) when [0xB43074] is set, 0x7BE849..0x7BE863), emissive 1 (getter 0x507140),
  bright clamp 0.225 (A-10).
- H8 (Read): the history 0xB43328 is nulled by 0x7C02E0 (from ClearAdaptedLight / "cal" 0x506AD0 and from the callback
  0x405440, Inferred to be the device reset), every frame while [0xB43075] (multi-GPU) is set, by the ctor 0x7C0330, the
  dtor 0x7BDBD0 and static teardown 0xA27550. Otherwise only the per-frame swap at 0x7BE734 writes it. Nothing resets it
  on a cell change.
- H-yaw (Emulated, the verifier's model): with a constant view average, stationary or swept through 360 degrees, every
  candidate rule holds gain 1.000 at 30 / 60 / 144 fps. A changing view mean is followed with tau = 0.187 s, 90% after
  about 0.43 s at any frame rate. A brightness swing at a constant view mean is therefore a BMT defect, and the former
  current weighting (one frame to follow the view mean) fits the owner's report.

Exe Setting defaults (Read while designing, Oblivion_default.ini agrees): [BlurShaderHDR] 0xB06DE4..0xB06E64 (passes 2,
radius 4, bright clamp 0.35, bright scale 1.5, eye adapt 0.7, emissive 1, upper clamp 1, target 1.2, iBlendType 2);
[BlurShaderHDRInterior] 0xB06E6C..0xB06EA4 (passes 1, radius 7, bright clamp 0.225, bright scale 2.25, eye adapt 0.5,
emissive 1, upper clamp 1, target 1).

## 6. Sky draw order (Inferred)

The Sky constructor 0x5411D0 attaches, in order, the atmosphere, the stars, the object at Sky+0x28 (Inferred to be the
sun), the "Moons Root" node and then the clouds to "Sky Root" (NiNode AttachChild, vtable +0x84; Clouds::Initialize
attaches its node through 0x543D30). The investigator's pseudo-code shows the order; that the sky draws in attach order
is Inferred (the sky accumulator's sort is not traced). BMT draws Oblivion's sky in that order: atmosphere and stars,
then the sun, the moon shadows and the moons, then the clouds (A-11).

## 7. What BMT does

| rule | BMT | files |
|---|---|---|
| R1 layer identity | DNAM is layer 0 for Oblivion as for every game; NAM0 [type 9, type 2]; layer k draws on the k-th cloud shape of Clouds.nif, which extracts in root-child order (pinned by OblivionSkyRetailTests); fewer than two cloud shapes logs the engine's message under FALLOUT_VIEWER_SKY_DIAG | MiscEnvironmentHandler, WorldView3DControl.Atmosphere, Tes4SkyCloudRules |
| R2 scroll | DATA bytes [2, 1] as V speeds (CloudSpeedsY; CloudSpeedsX empty); the live renderer's Oblivion frame time is Tes4SkyCloudRules.CloudFrameSeconds | MiscEnvironmentHandler, SkyGeometryRenderer12 |
| R3 selector | Tes4SkyCloudRules.LoadTimeVertexColors at sky load; the shader's max(R, G, B) stays as the fallback for games whose cloud selector is unread | WorldView3DControl.Atmosphere, sky_geo.frag.hlsl (comment) |
| R4 windows | ClimateTiming.DaytimeColorExtensionHours from the GMST; AtmosphereProfile.Tes4 extends its NAM0 and cloud windows with UsesAuthoredDaytimeColorExtension; 0.5 when absent or non-finite | AtmosphereProfile, AtmosphereState, WorldView3DControl.Atmosphere |
| R5 stars | StarVisibility = CreationColorWindows over the R4 windows | AtmosphereProfile |
| R6 adaptation | ClassicAdaptWeighting.History: AdaptFactor = 1 - speed^clamp(15 dt, 0, 1), the speed unclamped; the shader's ADAPT is unchanged | GpuTonemapSettings |
| R7 HDR values | GpuTonemapSettings.ForOblivion: interiors EngineTes4InteriorDefaults; exteriors each weather's effective HNAM, lerped across a transition (BlurPasses the current weather's) | GpuTonemapSettings, WorldView3DControl.Atmosphere |
| R8 cloud ramp | SceneSkyColorTransform.CloudScale = the effective LUM ramp no tex under HDR (the HDR flag alone, as the read gate; the clouds draw only with the exterior sky), else 1; SkyGeometryRenderer12 multiplies the cloud tint | GpuTonemapSettings, SkyGeometryRenderer12 |
| R9 moons | SkyMoonProfile.Oblivion: MoonBlend Additive, no hidden phase, MoonShadowTexturePath; SkyBillboardRenderer12 draws the shadow (alpha PSO, sky-upper color, alpha texel x min(moon fade, stars alpha)) before each additive disc | SkyMoonProfile, SkyBillboardRenderer12, WorldView3DControl.Atmosphere |
| order | Oblivion exteriors: atmosphere and stars, billboards, clouds | WorldView3DControl.Atmosphere |

## 8. Stated approximations

- A-1: the cloud LUM-ramp factor. SKYTEX.pso (shader+0x98, selected at 0x7BD5C5) ends `mul r0.xyz, r0, c4.y`, and with HDR
  on 0x7BD6B6..0x7BD6ED sets Params.y = [0xB2C73C] + prop+0x80 x ([0xB2C740] - [0xB2C73C]) (Read by the verifier and,
  again, by the design review). That 0xB2C73C holds the weather's HNAM+0x20 (<= 0 gives 1.1) rests on the verifier's
  emulation of 0x540850 alone. BMT multiplies Oblivion's cloud RGB by the effective value under HDR, lerped through a
  transition, gated on the HDR flag alone as the read gate is (no interior term: the clouds draw only where the exterior
  sky renders, an interior that behaves like an exterior included); 1 with HDR off (the engine's value there is uninitialized, O-3). 28 of the 37 retail weathers
  brighten clouds by 10 to 50%.
- A-2: pinned captures integrate the scroll without the per-frame 0.166 s cap (a capture has no frame sequence).
- A-3: the offset wraps to [0, 1), where the engine never wraps: identical under REPEAT addressing up to float32 drift
  (0.0438282 after 3,600 steps of 1/60 s against 0.0438293 in one 60 s step).
- A-4: BlurPasses takes the current weather's count during a transition (the engine's int conversion of a lerped count is
  unread).
- A-5: the shadow disc uses the moon billboard's center and half-size (the engine's shadow geometry is unread), and BMT's
  existing TES4 moon fade stands for 0x53C100 (the design's REA read: the moon's angle visibility from +0x74 against
  +0x5C/+0x60, 0 to 1 to 0; not emulated). The moon's own tint is unchanged.
- A-6: TES4 weather transitions keep BMT's cloud velocity lerp and the weighted draws of SKY-15; Clouds::Update's
  per-weather byte blend and SKYTEX's Params.x texture lerp are not reproduced.
- A-7: BMT's interior notion (`IsInterior && !BehavesLikeExterior`) stands for [0xB43074].
- A-8: fGlobalTimeMultiplier = 1.0 and iBlendType = 2 (the exe defaults; BMT reads no Oblivion.ini).
- A-9: an effective speed of 1 or more (none in retail) holds the history, because the shader saturates its weight; the
  engine's lrp would extrapolate.
- A-10: the interior blur radius 7, passes 1, bright clamp 0.225 and emissive 1 are read at their getters by the design
  review, not confirmed by the verifier, and the radius and emissive consumers are untraced. BrightClamp and BrightScale,
  exterior and interior, pass through 0xB2C7A4 (0x507060 divides the clamp by it, 0x5070A0 multiplies the scale), which
  0x6A6AA0..0x6A6AB1 sets to 1.0 under HDR; BMT takes 1.0.
- A-11: the sky draw order of section 6 (Inferred from the attach order).

## 9. Open

- O-1: the writers of 0xB2C7A4: 0x6A6AA0 (reached only through a pointer) writes 1.0 under HDR; its order against the
  four other writers (0x6A6D61, 0x6A6EEB, 0x6A712B, 0x6A71EA) is not traced.
- O-2: whether the pass-3 reduction (0x7BE470, offset tables 0xB2C7A8 / 0xB2C7E8 by [0xB43071]) is an exact mean.
- O-3: clouds with HDR off (shader+0xE4 is never written: the ctor 0x7BA472 zeroes only up to +0xD8).
- O-4: SKYCLOUDSFADE (0xB43164, set at 0x49EBA6) and the Oblivion-plane sky source (SKY-RE-07).
- O-5: whether SKY.pso (the atmosphere) also multiplies by Params.y, and which object types bind it.
- O-6: the lightning flash: with no outgoing weather, UpdateColors adds Sky+0xE4 (the decaying flash computed at
  0x543176..0x5431B4, Inferred to be lightning) to NAM0 type 2's RGB (Read 0x541D42..0x541D9A, Emulated 0x5400E0), so
  the lower layer flashes in a storm. BMT draws no lightning.
- O-7: the owner's "night too bright". No read rule brightens the night: the cloud night bands are the authored ones
  (C19) and the HDR gain is at most 1 (H5); the former daylight star fade showed stars at 25% at 08:00 and 18:00.
- O-8: the engine's integer-millisecond timer; BMT feeds sub-millisecond deltas.
- O-9: the owner's black fast cloud layer (07-14/15). No confirmed claim explains it: BMT's former max(R, G, B) selector
  already equaled the engine on 434 of 434 vertices. The leading hypothesis is the authored NAM0 type 2 night band
  (Clear (4, 12, 23), near black), which the engine draws too (C19); the fast layer (byte 42, CNAM) now sits on
  CloudDome:1, the lower 100-unit cap. The owner's pose and hour are needed with the next capture.
- The stars-under-moon draw order and the sky accumulator's sort (A-11).

## 10. Near misses (counts on the same data)

| near miss | values that differ |
|---|---|
| cloud layers swapped | 16 of the verifier's 40 modeled values |
| no night band; night band x fSkyBrightness 0.5 | 12 of 40 each |
| game-minute base; per frame at 60 fps; scroll along U | 4 of 40 each |
| stored vertex RGB as the selector; R-only weight | 121 of 434 vertices black |
| texture alpha alone (no vertex alpha) | 168 of 434 vertices |
| color windows unwidened (HEAD) or at 0.5 against 1.0 | 27 of 42 (type, hour) samples |
| stars on the daylight fade; on e = 0.5 | 6 of 10; 4 of 10 hours |
| adaptation, bright-half yaw sweep at 60 fps: current weighting; per-second rate; no length clamp | 337; 387; 412 of 600 frames |
| adaptation, a step 0.1 to 0.5 at 60 fps: current weighting | 170 of 600 frames (90% after 0 s, not 0.417 s) |
