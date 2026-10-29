# Fallout 3 / New Vegas: the moon draw and fog by blend class

Date 2026-10-28 (read and verified), staged 2026-10-29 (lane FNV-SKYFX). Evidence:
TestOutput/re-wave-20261028/FNV-SKYFX (the investigator's working files under re/, the independent verifier's
verify/VERDICT.md with its tables, the design and its review). Only the verifier's CONFIRMED claims and the
confirmed parts of its PARTIAL claims are stated here as facts; everything else is labeled.

Labels: Read (traced in code, with the address and image), Emulated (run over real inputs, with counts), Measured,
Inferred, Assumed, Open.

Images:

- X360: the 2010-8-22 Fallout_Release_MemDebug.exe with its PDB (.text 0x82250000).
- PC: the decrypted FalloutNV 1.4 runtime image (sha256 59d8b98c...).
- FO3: Fallout3_PC.exe.
- Shader packages: 48 .sdp files (16 from the New Vegas Steam build, 16 from Fallout 3 2008-9-26 PC, 16 from
  Fallout 3 2026-2-15 Steam).

## 1. The moon

### 1.1 Geometry (A1, A2: Read)

- Moon::Initialize (X360 0x8246A4F8; PC 0x634E20, found by its MoonShadow.dds and Moon.cpp references) builds TWO
  identical quads, v = (+-S, +-S, 0), S = Moon+0x6C, UVs (0,0), (0,1), (1,0), (1,1), vertex colors (1,0,0,1), indices
  0,1,2,2,1,3, both rotated by MakeXRotation(-pi/2) and translated to local (0, 512, 0) on the moon arm.
- "Moon Mesh" (+0x10) carries the one NiAlphaProperty; "Shadow Mesh" (+0x14) none. There is no glare quad: the halo
  is the moon texture's own alpha.
- S is the GMST iMasserSize (iSecundaSize for the unused Secunda): the executable's static defaults are 94 / 40 with
  fade 55 / 45; FalloutNV.esm and Fallout3.esm carry 85 / 240 with fMasserAngleFadeStart 35 and fMasserAngleFadeEnd 20
  (Measured).
- masser_full.dds (the New Vegas Steam build's Fallout - Textures2.bsa) is 512 x 512 DXT5: under the format's
  truncating interpolation 10,281 texels at alpha 255 (an equal-area disc of radius 57.21 px, 0.2235 of the
  half-extent), 154,596 with 0 < alpha < 255, none with rgb 0 (Measured). BMT's own decoder rounds the DXT5
  interpolants and counts 11,294 and 153,583 (Measured from its integer rules).

### 1.2 Blend (A4, A9, A10: Read)

- The alpha property's flags are written (0xEC & 0xFE00 & ~0x2000) | 0x200D = 0x200D (X360 0x8246AE18..2C; FO3
  0x6BF053..6B as (flags & 0xFE0D) | 0x200D): blend on, source (>> 1) & 15 = 6 SRC_ALPHA, destination (>> 5) & 15 = 0
  ONE, bit 13 no sorter.
- SkyShader::SetupGeometryConstants (X360 0x82A921F8..18) calls BSRenderState::SetAlphaBlendFunc(6, 0) for soType 0
  and 6 (SO_SUN, SO_MOON), through NiToD3DAlphaFunc 0x8325B560; PostGeometry 0x82A92258 restores (6, 7). PC 1.4: the
  sky routine 0xB89D80 at 0xB8A13C..51 pushes 0, 0, 6 and calls 0xB97FF0, which sets D3D9 SRCBLEND 5 / DESTBLEND 2
  through the table at 0x11AD8A8. FO3: 0xBA66F5..0A, the same push into 0xBD4230 (table 0x1200368, the PC's).
- So the moon draws SRC_ALPHA / ONE: dst += src.rgb x src.a.
- Control (Measured): on a pure black sky INV_SRC_ALPHA and ONE give the same pixels; at (1, 1, 2) / 255 28.35% of the
  halo texels differ, at (5, 8, 18) / 255 87.12%, at dusk (115, 85, 76) / 255 100%. A black-sky capture cannot see the
  blend.

### 1.3 Pixel (A3, A5 confirmed part: Read + Emulated)

- SO_SUN and SO_MOON map to pass 498 BSSM_SKY_TEXTURE (slot +0x84: SKYT.vso + SKYTEX.pso); SO_MOON_SHADOW to 496
  BSSM_SKY_MOON_STARS_MASK (+0x74: SKYMM.vso + SKYTEX.pso) (X360 GetRenderPasses 0x82A9D738).
- Moon::Update stores the visibility to the moon property's VertexColor.a (X360 0x82469DC4; PC +0x6C at 0x636020).
  VertexColor starts as NiColorA::WHITE. SetupGeometryConstants copies it to BlendColor row 0 for soTypes 0, 1, 3, 5,
  6, 7. SKYT.vso's color is a 3 x 3 matrix over the vertex color, so the stored (1, 0, 0, 1) selects row 0: white x
  visibility (Emulated 100 / 100 in 48 / 48 packages; the near miss, multiplying the stored color, draws a red moon).
- SKYTEX.pso: rgb = texel.rgb x v.rgb [x Params.y], a = texel.a x v.a, linear: no exponent, no threshold; a texel
  whose rgb is exactly 0 gets alpha 0 (none in masser_full) (Emulated 200 / 200 a package).
- Params.y = SkyShader+0xC8 = pLUMRamp[0] under bHDR (X360 0x82A92004..1C; PC 0xB89F9D..AC) scales rgb in packages
  010-019 (FNV and both FO3 builds), not 002-009. ImageSpaceManager::ApplyCurrentParameterData (X360 0x82A7C178)
  writes pLUMRamp[0] only when its bool argument is false; the value at the moon draw is Open.
- SKYTEX.pso and SKYT.vso are byte-identical package for package across New Vegas and both Fallout 3 builds.

### 1.4 Visibility (A6 confirmed part: Read)

- Moon::GetMoonVisibility (X360 0x82469858, PC 0x6366D0), A = fade start, B = fade end: 0 above 180; (t - B) / (A - B)
  on [B, A]; 1 on (A, 180 - A); (180 - B - t) / (A - B) on [180 - A, 180 - B]; else 0. t = 90 + fMasserSpeed (0.25) x
  60 x hours = 90 + 15 h. Visibility <= 0 culls the node (0x82469EA4).
- With the masters' 35 / 20: 19:00 culled, 20:00 and 04:00 at 2/3, 03:00 fully drawn. ("03:00 draws no moon" holds only
  for the executable's 55 / 45: refuted for the shipped game.)

### 1.5 Shadow Mesh (A8: Read)

- Its color is (Sky::SkyColor, min(shadowVis, pStars+0x0C)) (X360 Moon::Update 0x82469E54..94), drawn by pass +0x74,
  whose SetSrcDestBlendRenderState(0, 1) (0x82A91714 -> 0x82A6CA78) writes the raw D3D states (ZERO, ONE): the color is
  unchanged. What the pass's mask does to the stars is Open (BMT draws no mask: SA-M6).

## 2. Fog by blend class

### 2.1 BSShaderNoLighting (B1: Read + Emulated)

- SetupGeometryConstants_FogToggles (X360 0x82ABDE08..60, called at 0x82ABEE20; PC 0xBC9C0B..28, constants 0x01202020
  / 24; FO3 0xBE927C..99, 0x013230C0 / C4) zeroes Toggles, returns on a null property (the design review's capstone
  read of X360 0x82ABDE08..60, `beqlr`; the verifier does not state it), then sets x = 1 when the NiAlphaProperty
  destination nibble (flags >> 5) & 15 is 0 (ONE) and y = 1 when it is 2 (SRC_COLOR). There is NO blend-enable test.
- NOLIGHTTEX, NOLIGHTTEXVC, NOLIGHTMAT and NOLIGHTVCONLY in all 48 packages: (0, 0) lerp(c, FogColor, f); (1, 0)
  c(1 - f); (0, 1) lerp(c, 1, saturate(1.5 f)). NOLIGHTTEXVCPMA outputs rgb (1 - f) a with alpha 1.

### 2.2 Lighting30 (B2 confirmed part: Read + Emulated)

- SetupGeometryConstants_MaterialAlpha (X360 0x82AB0930..50; PC 0xBBEC60..79; FO3 0xBDB1DB..F8) writes c3.z =
  (destination == ONE) and c3.w = (destination == SRC_COLOR); SetupGeometry_Opt (X360 0x82AB1974..A0) writes the
  same toggles only under blend-enable bit 0. That the non-opt setter has no blend-enable test is the designer's
  gate reading, from the investigator's listing (re/l30_materialalpha_disasm.txt lines 197-205), confirmed by the
  design review's read, not by the verifier.
- The fogged SM3000-SM3023 pixel shaders and their 24 twins: (0, 0) lerp(c, F, f); (1, 0) c(1 - f); (0, 1)
  lerp(c, 1, f). No 1.5 constant.
- Not as first stated: SM3037 (15 packages), SM3042 and SM3043 fog by lerp(c, F, f) and ignore c3.z / w.

### 2.3 ShadowLightShader (B3: Read + Emulated)

- No destination-blend reader and no blend-class fog branch: UpdateTogglesConstant (X360 0x82AF2E80) and
  SetupGeometryConstants_Toggles (0x82A65380) read none. In the whole X360 .text, `rlwinm 27,28,31` fed by
  `lhz +0x18` occurs 4 times: Lighting30 MaterialAlpha, Lighting30 _Opt, NoLighting FogToggles and
  BSShader::SetupGeometryAlphaBlending; none is SLS.
- All 107 fogged SLS pixel shaders a package lerp toward their fog input (the interpolated v.rgb), in all 48 packages.

### 2.4 The additive arithmetic (B4: Read + Emulated)

- NOLIGHTTEX computes `mad r2.xyz, t0.w, -r3, r3`, SM3000 `mad r2.xyz, v6.w, -r3, r3`: lerp(c, 0, f) = c(1 - f). No
  FogColor read on that path. Fog is not disabled there ("fog disabled" first differs at f = 0.00393 for c = 1).

### 2.5 Open

- B5: which family (NoLighting, Lighting30, SLS) and which package draws a given mesh is not traced. Settling it
  needs the Lighting30 / SLS technique selection per pass on PC 1.4 and the shader-package choice. That a
  BSShaderNoLightingProperty shape is drawn by BSShaderNoLighting is therefore Inferred.

## 3. What BMT draws

- The moon (SkyMoonProfile.MoonBlend, SkyBillboardRenderer12): Fallout 3 / New Vegas moons draw SRC_ALPHA / ONE, pixel
  alpha = texel.a x visibility, linear. The 2.2 halo exponent and FALLOUT_VIEWER_MOON_HALO are removed for every game
  (for the games other than FO3/FNV that is a stated approximation: their moon shaders are unread). Size, path and
  fade were already the read functions (half-size iMasserSize / 512, the rotated arm, GetMoonVisibility over the load
  order's GMSTs). The tint is white (FO3/FNV WTHR has no moon-glare row). SkyMoonProfile.CompositeMoonTexel states the
  draw on the CPU.
- Fog (ClassicFogRule, reference.frag.hlsl ApplyFog): the per-draw code in vEnvMap.w carries the blend equation (bits
  0-1), the family (bits 2-3) and the toggles (bit 4 ONE, bit 5 SRC_COLOR). FO3/FNV BSShaderNoLightingProperty shapes
  take 2.1's toggles from the destination nibble alone, with the 1.5 scale; every other FO3/FNV draw takes 2.2's
  SM3000-023 form with the _Opt blend gate; every other game keeps BMT's rule (additive c(1 - f), multiplicative
  lerp(c, 1, f), otherwise lerp(c, F, f)) on the equation alone.

Stated approximations: Params.y drawn as 1 (SA-M1); BMT's draw threshold fade > 0.001 (SA-M2, at most 0.26 / 255
added); the Shadow Mesh not drawn (SA-M3, color-identical in its own color write; what dropping it shows is SA-M6);
the moon's scene alpha keeps (ONE, INV_SRC_ALPHA) (SA-M4); the linear moon alpha in Morrowind, Oblivion, Skyrim and
Fallout 4 / 76 (SA-M5, unread); stars behind the FO3/FNV moon disc show through it (SA-M6: BMT draws the stars before
the moons, and the additive disc adds over them where BMT's former alpha composite covered them; the engine draws
the Shadow Mesh through BSSM_SKY_MOON_STARS_MASK with alpha min(shadowVis, the stars' visibility), a pass named for
masking them, but how it masks them is Open, O-M3); the NoLighting family keyed on the property type (SA-F0,
Inferred); the Lighting30 form for every non-NoLighting FO3/FNV draw (SA-F1); SM3037 / 3042 / 3043 drawn with the
toggles (SA-F2); BMT's per-pixel fog amount (SA-F3); NOLIGHTTEXVCPMA not modeled (SA-F4); the multiplicative clamp
before fog kept (SA-F5).

Open: O-M1 pLUMRamp[0] at the moon draw; O-M2 the quad's roll against BMT's camera-facing basis (designer's algebra,
Inferred: about 180 degrees at moonrise, 90 at culmination, 0 at setting); O-M3 the stars mask (SA-M6) and the
moon's order against the clouds; O-F1 the technique selection (B5); O-F2 which passes bind SM3037 / 3042 / 3043; O-F3 how many
retail NoLighting shapes the ungated toggle changes (FalloutNoLightingFogCensusTool measures it); O-F4 the model
viewer's fog code; O-S1 the sun base, which the same (6, 0) override also covers (owner call, not changed).
