# Oblivion PSP world materials and lights, read from the EBOOT (2026-10-15)

**Sources.**
- **Investigator:** `TestOutput/oblivion-psp-materials-re-20261013/REPORT.txt` (with `scripts/`).
- **Binding verifier:** `TestOutput/oblivion-psp-materials-verify-20261014/REPORT.md`. Five groups (render path, sampler, lighting, alpha and cull, cross-build) checked 101 claims against the six boot executables and the six retail `GR.ARC` packs: 73 confirmed, 19 corrected, 2 refuted, 7 unverifiable. Its section 3 is the rule set below, its section 4 what stays inferred, its section 5 the toolkit and group outputs. Where the investigator and the verifier differ, the verifier is binding.
- **Implementation:** `c4c75c04`, package `TestOutput/oblivion-psp-materials-20261015/`. Its NOTES.txt numbers the implemented rules R1 to R14 (section 1), the assumptions A1 to A11 (section 4) and the open questions Q1 to Q5 (section 7); this document cites those numbers. `receipts/check_rules.py` replays exactly these rules over the verifier's own readers on all six packs and reproduces every verifier table; `receipts/check_lift.py` gives the lift census.
- **Labels**, the verifier's: [READ] disassembly a verifier read; [MEASURED] counted from retail data; [INFERRED] read values plus public GE semantics, or a routine nobody traced. "Assumed" marks a rule BMT states without a read; the code labels each one where it is applied.
- Addresses are 2007-1-31 absolute (`PSP_GAME/SYSDIR/EBOOT.BIN`, a relocatable MIPS ELF with code at 0) unless a build is named. Builds: 2006-6-9, 2006-11-21, 2007-1-11, 2007-1-31, 2007-2-1, 2007-4-27.

**Verdict.** Zone worlds draw through the immediate path 0x1EAFC4 (display lists are built only when bits 24..27 of the path's flags word are 1, and nothing sets them; verifier row 1). The GE modulates every texel by a per-vertex color the game sets up per sector and mesh, unlit or lit by the zone's own lights, and samples each texture by the bound RASTER's word, never the material's. BMT draws that on the adapter's one decode path: the GE lighting baked into the vertex colors of unlit materials, the sampled GE levels carried as authored mips, each material classed Blend, Mask or Opaque by which of its applied alpha sources can be partial, and the exact GE state kept in native rows. Code: `Core/Worlds/OblivionPsp/OblivionPspWorldSampler`, `-Alpha`, `-MaterialRules`, `-Lights`, `-Shading`, `-NativeState`, and `Core/Formats/Travels/OblivionPsp/OblivionPspLight`. (Paragraph: verifier sections 1 row 1 and 3; NOTES "What it does".)

## 1. Vertex streams [READ]

From the world flags (verifier 3.1; NOTES R6):

| Stream | Present when |
|---|---|
| Color | world flags & 0x08 (prelit worlds) |
| Normals | world flags & 0x10 |
| UVs | world flags & 0x84 |

A world without 0x84 binds no texture: the path sets up the sampler and the raster only then. The sector arrays tile under this layout on 7,261 of 7,261 sectors (verifier row 4).

## 2. Sampler [READ, MEASURED]

Verifier 3.3 and rows 10 to 20; NOTES R1 to R3; `OblivionPspWorldSampler`, `OblivionPspWorldTextures`.

- **Source word.** The GE gets the bound raster's dictionary header +0x68 word, never the material's texture word: `RwTextureStreamRead` stores the material word only when the texture's reference count is 1, and a texture found in a dictionary is at 2 or more. Rival "the material word wins": its TFLT word differs on 2,029 of 16,495 bound 2007-1-31 materials and its sampling on 10; the code decides.
- **Binding** stays by exact name in the zone's own dictionaries (Assumed, A10; section 6). Stream order supports it (dictionary before world in 72 of 72 entries; 16,495 of 16,495 textured used materials found in their own entry in 2007-1-31).
  ⛔ Superseded 2026-10-19: names compare ASCII a..z folded on both sides (0x218DE0; placed-objects verifier correction C2; docs/formats/oblivion-psp-placed-objects-20261019.md section 6); no retail resolution changes.
  ⛔ Superseded 2026-10-26 for 2006-11-21 and 2007-1-11 (docs/formats/oblivion-psp-texture-binding-20261026.md): the binding is READ there, RenderWare's default find over every live dictionary newest first (the zone's own, then the persistent boot streams; other zones are purged before a zone loads), the last stored raster first. The other four builds keep the own-entry rule, Assumed.
  ⛔ 2026-10-27: READ for every build (the other four builds' persistent lists, docs/formats/oblivion-psp-texture-binding-20261026.md sections 2 and 4a): no world result of 2006-6-9, 2007-1-31, 2007-2-1 or 2007-4-27 changes (2006-6-9's 1,039 references bind in G, its loose NAME.txd searched as on a fresh entry, first stored raster first; the others in their own entry).
- **Mapping** (read, identical at the immediate path 0x1EB454, the display-list builder and the cached-state flush; row 16). For the filter byte f: GE min = f - 1 below 3, else f + 1; GE mag is linear iff f is even. A U or V address nibble u clamps iff `((u >> 1) & u & 1) | ((u >> 2) & 1)`, so RenderWare's wrap (1) and MIRROR (2) repeat (the GE has no mirror) and clamp (3) and border (4) clamp. GE min codes: 0 nearest, 1 linear, 4 nearest within the nearest level, 5 linear within the nearest level, 6 nearest between levels, 7 linear between levels.

| Raster word | TFLT | Mag | Min |
|---|---|---|---|
| 0x1102 | 0xC6000101 | linear | linear (one level) |
| 0x1103 | 0xC6000004 | nearest | nearest within the nearest level |
| 0x1104 | 0xC6000105 | linear | linear within the nearest level |

TWRAP is 0xC7000000 on every bound word: no world material clamps. A filter byte outside 1 to 6 has no GE code under this mapping and is reported (`bmt.oblivionpsp.world.sampler-undefined`), never guessed; none occurs in retail. The verifier's table names 0x1104's min filter "Linear, mip linear" (RenderWare's MIPLINEAR); the confirmed formula gives GE min 5, implemented as such (Q1).

- **Levels** (0x1EB50C; row 19). A raster whose format word carries the MIPMAP bit gets its GE level count from its WIDTH: 512 six, 256 five, 128 four, 64 three, 32 two, any other one (clamped to the stored chain); TMODE's maximum level is the count less one. The bit is +0x00's bit 15 (`RwPspTexture.IsMipmapped`; Assumed A6: the path tests raster +0x23, whose create was not traced; retail agrees 15 of 15 and 5,052 of 5,052). Only a mip min filter (GE 4 to 7) samples below level 0, so a material keeps exactly its sampled levels, carried as `SceneImage` authored mips; with one sampled level a mip code samples as its in-level filter, exactly. Rival "the stored level count": rasters store 7 or 8 levels where the GE is given 3 or 4. Mip selection (TBIAS) is not read.

Bound words counted by value (verifier 3.3; NOTES section 3), with the materials whose sampling differs from the material-word reading and the mip-sampled materials:

| Build | 0x1102 | 0x1103 | 0x1104 | Not in own entry | Material-word sampling differs | Mip-sampled |
|---|---|---|---|---|---|---|
| 2006-6-9 | 1,039 | 0 | 0 | 0 | 0 | 0 |
| 2006-11-21 | 10,563 | 6 | 14 | 1,483 | 6 | 20 |
| 2007-1-11 | 16,288 | 10 | 28 | 30 | 10 | 38 |
| 2007-1-31 | 16,457 | 10 | 28 | 0 | 10 | 38 |
| 2007-2-1 | 16,457 | 10 | 28 | 0 | 10 | 38 |
| 2007-4-27 | 929 | 0 | 0 | 0 | 0 | 0 |

⛔ Since 2026-10-26 (docs/formats/oblivion-psp-texture-binding-20261026.md section 4) the 2006-11-21 and 2007-1-11 rows split: of 2006-11-21's 1,483, 50 bind the persistent stream Body (word 0x1102: 10,613 bound to 0x1102) and 1,433, whose rasters ship only in other zones, stay untextured as in the game; 2007-1-11's 30 bind Body (16,318 bound to 0x1102, none unbound). The other columns, the alpha classes of section 3 included, do not change: the bound warrior rasters and their materials are fully opaque.
⛔ 2026-10-27: the 2006-6-9, 2007-1-31, 2007-2-1 and 2007-4-27 rows do not change: their persistent lists are read now too, and every world reference binds as before (docs/formats/oblivion-psp-texture-binding-20261026.md section 4).

## 3. Alpha [MEASURED]

Verifier 3.4 and rows 45 to 47; NOTES R4; `OblivionPspWorldAlpha`.

- **Applied sources.** The texel, over the material's sampled GE levels; the material alpha, which applies to an unlit sector always and to a lit sector only on a 0x40 world (rows 21 and 24); a prelit corner below 255 on a prelit world.
- **Classes.** Blend if any applied source can be partial (0 < a < 255); Mask if only the texel varies and it is binary; Opaque otherwise. A material alpha of exactly 0 that applies classes as Mask (Assumed A7: it fails GREATER 0 everywhere; no retail material has it). The Mask cutoff (0.5) is an approximation on linear-filtered rasters: the game keeps and blends every fragment above alpha 0, so any cutoff hardens the soft fringe (an approximated fidelity row).
- **Counting over the GE levels** is what reproduces the verifier: the game samples the lower levels of 0x1103 and 0x1104 rasters, where four Hub_1 plants (Plant_01, plant_03, plant_05, plant_05_F) become partial. Level 0 alone is the near miss (2007-1-31: 831 / 510 / 15,341).

| Build | Blend | Mask | Opaque |
|---|---|---|---|
| 2006-6-9 | 65 | 77 | 900 |
| 2006-11-21 | 525 | 429 | 11,321 |
| 2007-1-11 | 831 | 506 | 15,201 |
| 2007-1-31 | 835 | 506 | 15,341 |
| 2007-2-1 | 835 | 506 | 15,341 |
| 2007-4-27 | 16 | 34 | 881 |

Inputs measured in 2007-1-31: material alpha below 255 on 719 textured materials, all on 0x40 worlds (127 x 406, 252 x 201, 198 x 42, 240 x 34, 200 x 20, 178 x 14, 254 x 2); prelit alpha below 255 on 314 vertices, 237 triangles, 56 materials.

## 4. Lights and the baked vertex color [READ, MEASURED; GE arithmetic INFERRED]

Verifier 3.1, 3.2 and rows 21 to 30; NOTES R5 and R7 to R12.

### 4.1 Light entities (`OblivionPspLight`)

- Every entity with a CBaseLight section is a light; its color is the CColorLight section's command 0, RGBA bytes / 255 (the byte round trip is exact for all 256 values).
- **Original layout** (2006-6-9 through 2007-2-1): command 0 type, 1 cone, 2 radius, 3 the flags as an index into {3, 1, 2}. **2007-4-27:** command 0 a NAME, then 1 type, 2 cone, 3 radius, 4 flags, 5 a boolean; a type of 6 or more becomes 0 there. Layout domain check (row 27): the original layout reads 4/4, 110/113 (3 type-0), 171/171, 180/180 and 180/180 command sets; the shifted layout 0 of those and 7/7 in 2007-4-27, where the original reads 0/7.
- **The layout is decided ONCE PER PACK** (`OblivionPspLight.PackLayout`, set on every zone by the catalog builder; Assumed A1): any CBaseLight section with a command 4 or 5 makes the pack 2007-4-27, else the original layout, and a pack without a CBaseLight section has none. Measured: 4 / 113 / 171 / 180 / 180 four-command sections and 6 six-command sections; no retail zone lacks a CBaseLight section, so retail cannot tell this from a per-zone choice (the synthetic tests can). The executable decides it, and PARAM.SFO cannot tell the builds apart.
- **Types:** 1 directional, 2 ambient, 3 point, 4 spot, 5 soft spot; 0 removes the light (a section without a type command creates none); 6 or more keeps the raw RenderWare type byte. Defaults: flags 3, radius 1000, cone 45, white. Retail uses no 4, 5 or 6-and-up value. A repeated command takes its last value and same-name sections merge in stream order (Assumed A11; no retail light repeats a command).
- **World lights** are those whose flags carry 2 (the world flag, bit 1: index 0 or 2). World lights per build: 0 / 65 / 61 / 62 / 62 / 0. A light that does not read is left out with `bmt.oblivionpsp.world.light-unread`.

### 4.2 Gathering (`OblivionPspWorldLights`)

- A world WITHOUT flag 0x20 (rpWORLDLIGHT) draws every sector unlit: the sector callback 0x1F3830 tests [world+8] & 0x20 (0x1F3848..0x1F385C) and, with the bit clear, calls 0x1E93E8(0, 1), which turns GU_LIGHTING off (0x1E9450..0x1E9460) with nothing gathered. Every retail render world sets 0x20, so only the synthetic test sees this gate.
- With the flag (the mask 2 passed at 0x1F3874 to 0x1E9490): global ambient lights accumulate (alpha ignored, each channel clamped at 1); a global directional light is a hardware light; other global types are gathered only. Local (0x80 and up) world lights tied to a sector are hardware lights unless their radius is 0; the tie is "the light's sphere meets the sector box" (Assumed A2: 0x213FF4 not traced; only 2006-11-21 Rhalta_5 depends on it). At most 4 hardware lights, globals first (never reached: retail has at most 2 a sector).
- A sector is LIT iff lights were gathered AND (an ambient was accumulated OR a hardware light is on). Under this rule every sector of every lit zone is lit, except 2006-11-21 Rhalta_5 (15 of 24 sectors).
- Hardware lights (row 26): directional diffuse = its color, L = the light frame's at row negated; point at the frame position, no cone, attenuation 1 / (1 + 5 d^2 / r^2) (k0 1, k1 0, k2 5 / r^2 as the light plugin's constructor sets them; the setters have no caller); no specular. A light's frame is its entity's CSystemCommands matrix, the identity without one, and the lights are the zone entry's own (Assumed A3). Spot, soft-spot and other local types light their sectors but add no term (Assumed A8: their GE setup 0x224898 was not read; none in retail).

### 4.3 The bake (`OblivionPspWorldShading`)

Registers (read, rows 7, 8, 21, 23 and 24): per object AMC black, ALC white, no specular and CMAT = world flags bit 3, so on a prelit world the vertex color (a verbatim copy of the prelit RGBA) is the ambient material. Per mesh, the unlit branch sets ALC to the material color, ALA to its alpha, EMC 0, AMC white and AMA 0xFF with no light on; the lit branch sets EMC = trunc(255 x ambient coefficient x A [x material RGB on a 0x40 world]), DMC = trunc(255 x diffuse coefficient [x material RGB on a 0x40 world]) and ALA = 255 x [material alpha on a 0x40 world]. Every live AMA writer stores 0xFF (verifier 5.3). The texture function is modulate RGBA without doubling, the base color (1, 1, 1, 1), and the surface coefficients are 1 on every used material (A9: read in RenderWare's public order, which the data cannot test). On those registers, by public GE semantics:

```
unlit sector:  rgb = M.rgb x P.rgb                       a = M.a x P.a
lit sector:    rgb = min(1, Pp + EMC + sum of DMC x light x lambert)
               a   = (M.a on a 0x40 world, else 1) x (P.a on a prelit world, else 1)
```

M is the material color over 255; P the prelit color on a 0x08 world, else 1; Pp the prelit RGB on a prelit world and 0 on a greybox world (no CMAT: the ambient material is black). The unlit product applies whatever the 0x40 flag (rival "multiply only with 0x40": identical on retail, the code decides; the adapter before `c4c75c04` applied the material color only with 0x40). A directional light's lambert is max(0, N . L); a point light's max(0, N . (p - v) / d) / (1 + 5 d^2 / r^2). N is the stored normal over 127, normalized; a world without normals (0x10) gets only Pp + EMC. The baked color then takes the existing sRGB-to-linear step into COLOR_0, and every world material is unlit.

**Exactness.** EMC and DMC are truncated to bytes in float32 as the VFPU code does; for a white material EMC = min(255, the ambient bytes): Rhalta_2's A = (30, 30, 30), so its black prelit corner bakes to exactly (30, 30, 30, 255) / 255. A lit sector with only an ambient light (every lit prelit zone of 2007-1-31) therefore bakes exact bytes. The unlit product, the lit sum and its clamp, the attenuation, the light vector's normalization and the GE's rounding are inferred, and the diffuse terms are not quantized (approximated fidelity rows).

**Retail** (verifier 3.1; NOTES section 3, measured by `receipts/check_rules.py`):

| Build | Zones lit (any sector / every sector) | Lit sectors |
|---|---|---|
| 2006-6-9 | 0 / 0 | 0 of 51 |
| 2006-11-21 | 39 / 38 | 906 of 1,560 |
| 2007-1-11 | 42 / 42 | 1,166 of 1,696 |
| 2007-1-31 | 43 / 43 | 1,104 of 1,633 |
| 2007-2-1 | 43 / 43 | 1,104 of 1,633 |
| 2007-4-27 | 0 / 0 | 0 of 222 |

In 2007-1-31, 43 of 72 zones are lit: prelit 19 of 47, all by one ambient; greybox 24 of 25 (5 by an ambient and a directional light, 19 by point lights; CharTestPink unlit). The ambient lift touches 769,467 lit prelit vertices, of which 19,832 are RGB 0 and 331,739 have every channel below 64; a lit black prelit corner becomes A, at most 0x41 on a prelit zone (GlenpointOb_1, 0x411E1E) and 70 on greybox DaggerfallOb_1 (one directional). Only 2006-11-21 lights prelit worlds with directional or point lights: GlenpointOb_2, 3 and 4 and Rhalta_5 (point), rhalta_7 (directional).

## 5. The exact GE state [READ]

Verifier 3.5 and section 4 items 1 to 4; NOTES R13, R14 and section 5; `OblivionPspWorldNativeState`.

| State | Value | Status |
|---|---|---|
| Blend | SRCALPHA / INVSRCALPHA, add (ALPHA 0xDF000032) | Op 0 Assumed (an effect can leave op 2) |
| Alpha test | GREATER, reference 0 (ATST 0xDBFF0006) | Read for 2006-6-9 through 2007-2-1; Assumed for 2007-4-27 |
| Depth test | on | The boot state, inherited, not re-set on the zone path |
| Depth write | on | 0x62548 |
| Cull | back, front = counter-clockwise as stored | Assumed design intent: two reachable unrestored CULLNONE sets (0x7805C in 0x77AFC, 0x900B4 in 0x8FFB8) may reach the world draw; the normals census (counter-clockwise agrees with the stored normal on 445,238 triangles, disagrees on 10,812) puts the outward side |
| Draw order | sector order, then mesh order, unsorted | Assumed (sector order 0x1E7490 not traced) |
| Fog | on (CZone+352 type, +408 color) | Not mapped, not drawn |

The alpha test's provenance follows the PACK's light layout (A1): only a pack read in the original layout records it ReverseEngineered; a 2007-4-27 pack, or a pack without a light (which tells no build), records Assumed.

**Shared gap.** The GE draws world sectors with blending AND the alpha test on together, depth writes on. Shared cannot carry that pair: `SceneMaterialAlphaSummary.Derive` returns no mode for it, a `SceneRenderState` declaring both makes the GLB writer block the material (`material.alpha-lowering-unavailable`), a partial render state makes the writer re-derive the alpha and drop to Opaque, and the native scene renderer reads only DrawOrder and ViewDepthOffset from a render state. So no `SceneRenderState` is declared: the portable alpha mode of section 3 stands in, and the exact state lives in a native row with the uncarried fidelity row `render-state/blend-and-alpha-test`. A Shared lowering for "blend + alpha test GREATER t" (Blend with a discard below t, depth write kept) in the summary, the GLB writer and the native renderer would let BMT carry it (Q5).

**Native rows** (document level, payload version 1; since 2026-10-26 version 2 for the render-state row, which adds a `textureChain` object, and the materials rows, which append the binding columns: docs/formats/oblivion-psp-texture-binding-20261026.md section 5; since 2026-10-27 version 3 for the render-state row, whose `textureChain` gains a `zoneTxd` object):
- `bmt.oblivionpsp.world.render-state`: the table above with each state's provenance, a "binding" state (Assumed; read, ReverseEngineered, for a complete 2006-11-21 or 2007-1-11 chain since 2026-10-26, and since 2026-10-27 for every complete chain that binds no used world material in G), and the fidelity rows. Approximated: `vertex-color/modulate-domain` (the GE modulates in its gamma domain, the viewer in linear), `textures/dictionary-binding`, `textures/zonetxd-fresh-entry` (2026-10-27: the used world materials bound in G, which BMT searches as on a fresh entry; 2006-6-9 only), `material/alpha-mask`, `material/alpha-blend`, `vertex-color/lit-sum`, `vertex-color/hardware-lights`, `lights/sector-ties`, `lights/zone-and-frame`, `sampler/mip-selection`. Uncarried: `render-state/blend-and-alpha-test`, `render-state/depth`, `render-state/cull`, `render-state/draw-order`, `fog`, and `lights/spot` when a spot or other unshaded local light exists (none in retail).
- `bmt.oblivionpsp.world.lights`: the pack's layout, the world's 0x20 flag (`worldLightFlag`), every light entity, the ambient bytes, each sector's lit flag and hardware light ordinals.
- `bmt.oblivionpsp.world.materials` (paged by 256): material word, raster word, TFLT, TWRAP, GE and sampled levels, texel alpha, drawn lit or unlit, the applied material alpha, prelit below opaque, alpha mode.

## 6. Assumed and open

Assumed (labeled in the code; NOTES section 4): A1 the light layout decided once per pack; A2 point-light sector ties by sphere meets box; A3 the zone entry's own lights, each at its entity's frame, hardware lights in entity order, globals first; A4 the GE arithmetic (the lit sum and clamp, CMAT's substitution, the attenuation, modulate rounding, the light vector's normalization, N.L clamped at 0, unquantized diffuse terms); A5 single-sided culling, the inherited depth test, blend op 0, the 2007-4-27 alpha test and the draw order, recorded and not drawn exactly; A6 the MIPMAP bit as +0x00 bit 15; A7 a material alpha of 0 classes Mask; A8 spot and soft-spot lights add no term; A9 the coefficient order; A10 texture binding by exact name in the zone's own entry (the name compare ASCII case-folded since 2026-10-19, section 2; ⛔ READ since 2026-10-26 for 2006-11-21 and 2007-1-11, docs/formats/oblivion-psp-texture-binding-20261026.md, and since 2026-10-27 for the other four builds); A11 repeated commands and merged sections.

**A10 in full.** The game's find 0x218E6C walks every live dictionary, newest first, after the loader clears the current dictionary at 0x0B5BA8. Own-entry binding equals the game's only if the zone's dictionary is the newest when its world is read; stream order supports that (72 of 72). If it fails, 88 bound materials (2007-1-11, 2007-1-31 and 2007-2-1; 43 in 2006-11-21) would take another raster's word, and with it the sampler, GE levels and alpha class. It is labeled in the textures, sampler and model builder remarks, the Inspection panel's draw state, the render-state row's "binding" state and its `textures/dictionary-binding` row, and the materials row note.
⛔ Superseded 2026-10-26 for 2006-11-21 and 2007-1-11 (docs/formats/oblivion-psp-texture-binding-20261026.md): the investigator and the binding verifier read and emulated the find, the dictionary loader, the zone change and the persistent boot streams in both builds. The zone's own dictionary is indeed the newest at its world's read (61 of 61, 71 of 71), and a name it misses binds the newest persistent stream holding it or nothing (the 1,433). The "88 bound materials" risk does not arise: every own-entry binding there is the game's.
⛔ 2026-10-27: read for the other four builds as well (docs/formats/oblivion-psp-texture-binding-20261026.md sections 2 to 4a): the zone's own dictionary is the newest at its world's read in every zone that has one (72 of 72, 72 of 72 and 3 of 3 in 2007-1-31, 2007-2-1 and 2007-4-27), 2006-6-9's zones, which hold none, bind in G, and no world binding of those builds changes, so the risk arises in no build.

Open (NOTES section 7; verifier section 4):
- Q1: the verifier's table cell for 0x1104 ("Linear, mip linear") against the confirmed formula's GE min 5; verifier to confirm.
- Q2: which dictionary resolves 2006-11-21's 1,483 cross-entry references (still untextured); binding them changes 12 materials under the level-0 rule. ⛔ Answered 2026-10-26 (docs/formats/oblivion-psp-texture-binding-20261026.md): 50 bind the persistent stream Body and 1,433 stay untextured as the game draws them; the "12 materials" figure assumed binding all 1,483, and under the read rule no alpha class changes.
- Q3: fog (CZone+352 / +408), the sector draw order and the run-time cull, blend op and depth state.
- Q4: answered (owner; `815afdca7`): the 2D map's default picture is the top view of the 3D scene (docs/formats/oblivion-psp-zone-instances-20261028.md). The stored colors (texture x material with 0x40 x prelit, slope shading on greybox zones) remain its second picture (`OblivionPspWorldMapRaster`), labeled "as stored".
- Q5: the Shared lowering for blend plus alpha test (section 5), if the owner wants the exact state drawn and exported.
- Not traced (verifier 4.9): the clump pipelines 0x1F10A0 and 0x1F3320, so none of this admits a placed CLUMP's material (worlds phase 2); the UI widget 0x101AB8; the AMA writers of the other lit builds are inferred dead by their matching layout (4.10).

## 7. Tests

- Synthetic (default suite), each rule against a near miss that must fail: `OblivionPspLightTests` (layouts, flags, types, the per-pack layout, defaults, last-command-wins), `OblivionPspWorldMaterialRulesTests` (filter and wrap mapping, GE words, undefined bytes, GE levels from the width, the +0x00 mipmap bit, texel alpha over every sampled level, alpha modes, gathering, the 0x20 gate, the unlit multiply, EMC truncation, lit alpha, directional and point terms), `OblivionPspWorldMaterialsSourceTests` (synthetic UMD packs end to end through the source: Glow, Dusk, April and the lightless Quiet), `OblivionPspWorldSourceTests` (the greybox Beta zone now unlit at its baked flat color).
- Bucket B: `OblivionPspWorldMaterialsRetailTests` pins the per-build figures above (layouts, world lights, lit zones and sectors, Blend / Mask / Opaque, bound words by value, mip-sampled materials, zone pins) and 2007-1-31's lift census, Rhalta_2, GlenpointOb_1 and DaggerfallOb_1 bakes; the cycle 15 `OblivionPspWorldRetailTests` pins hold (16,682 primitives, 3,085 images). Cycle 17's run (`TestOutput/bmt-cycle17-20261015/bb-worlds-oblivionpsp/`): 91 of 91 passed.
