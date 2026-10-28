# Oblivion fire cards: lighting mode 0, legacy stencils, billboard frames

Date: 2026-10-27. Package FIRE-1 (TestOutput/oblivion-fire-billboards-20261026). Binary: Oblivion.exe 1.2.0416
(Steam), SHA-256 a8f313845c1545e9a60e1e995961eef4c033115da9443f6d756341df3c2b7dc6, COFF 0x462392C7, image base
0x00400000. Meshes: the nine TES4 mesh archives of the 2022-6-18 Steam build.

Labels: Read (code or bytes read), Emulated (executed in an emulator over the retail image), Measured (counted over
data), Inferred (follows from Read or Measured facts through a stated link), Assumed (taken without evidence). The rules
below were read and emulated by the design, re-read and re-emulated by the design review, and confirmed by a binding
verifier with its own readers and harness (verify-rules/VERDICT-rules.txt). Claim ids are the design's (D-n) and the
verifier's corrections (C-n).

## 1. NiVertexColorProperty in a TES4 stream (D-1, confirmed)

nif.xml stores Flags (u16) and, through 20.0.0.5, Vertex Mode and Lighting Mode as u32 fields; from 20.1.0.3 both live
in the Flags bits (Lighting Mode bit 3, Source Vertex Mode bits 4-5).

`NiVertexColorProperty::LoadBinary` (vtable 0x00A2FD04 slot 7, 0x00706690) [Read, Emulated]:

- after `NiProperty::LoadBinary` (0x00700AC0) it keeps the Flags word (from 10.0.1.2 the stored u16; below, the
  word NiProperty stashed, byte & 7);
- for streams below 20.1.0.2 (compare 0x14010002 at 0x007066DE) it reads the two u32 fields and packs them:
  flags = (flags & 0xFFCF) | (vertex mode << 4) (0x0070670C..0x00706725), then flags = (flags & 0xFFF7) | (lighting
  mode << 3) (0x00706743..0x0070675B), 16-bit, unmasked (C-2). An out-of-range value spills: the effective lighting
  bit is lighting mode bit 0, the effective source bits are (vertex mode | lighting mode >> 1) & 3. No retail value is
  out of range (0 of 6,003 blocks).

Emulation: 2,304 cases (12 stream versions x 8 Flags x 6 vertex modes x 4 lighting modes) reproduce the flags word and
the bytes consumed (10 below 20.1.0.2, 2 from 20.1.0.2). Rival readings scored: Flags only 1,728 of 2,304 wrong; u32 read
but not packed 1,579; masked packing 780.

Measured: of 24,347 visible TES4 shapes with their own NiVertexColorProperty, the Flags-only reading and the u32 fields
disagree on 19,518; 19,448 store Flags 0 with u32 (2, 1). The Flags-only reading marks 19,643 shapes lighting mode 0,
the u32 fields 191 (in 80 files: vertex mode 0 96, 1 70, 2 25).

## 2. The fixed-function state of lighting mode 0 (D-2 confirmed; D-3 Inferred)

The render-state apply 0x00776880 (callers 0x0076C9CA and 0x0077A196, passing the texturing slot +0x20 and the vertex
color slot +0x24) [Read, Emulated over 3,072 cases]:

- texturing apply mode 0 (APPLY_REPLACE) with a bound base texture: D3DRS_LIGHTING (0x89) FALSE and return
  (0x0077689C..0x007768BF);
- otherwise, lighting bit (flags bit 3) clear and source (bits 4-5) 1 or 3: D3DRS_LIGHTING FALSE
  (0x007768D6..0x007768E9 dispatch, 0x00776A0B..0x00776A2D): the vertex diffuse color shows;
- lighting bit clear and source 0 or 2: if the previous source was 1 the three material sources go back to
  D3DMCS_MATERIAL (states 0x94, 0x93, 0x91; 0x007768EF..0x0077693D); the light flag +0x31 = 0; D3DRS_LIGHTING TRUE
  (0x007769CA); then 0x007763A0 skips every light (0x007763D5) and writes D3DRS_AMBIENT 0xFF000000 (0x00776631): the
  material emissive shows;
- lighting bit set: source 0 all MATERIAL, 1 emissive = COLOR1, 2 ambient and diffuse = COLOR1, lights on.

Rival readings scored: "lighting mode 0 is always unlit" 736 of 3,072 cases wrong; sources {0, 2} and {1, 3} swapped
2,944; lighting bit inverted 2,944.

Inferred (D-3, through documented D3D9 fixed-function behavior, Assumed): with lighting off the vertex RGBA passes
through (opaque white without vertex colors); with lighting on, no lights and zero ambient the lit color is the
material emissive, its alpha from the diffuse source. The texture stage modulates: all 186 textured retail
lighting-mode-0 shapes use APPLY_MODULATE (0 REPLACE, 5 untextured) [Measured].

Open (O-9, verdict C-3): 0x00776880 is reached from NiD3DDefaultShader slot 10 (0x0076C9A0) and NiD3DShader slot 10
(0x0077A150); BSShader's slot 10 (0x00800FE0) reaches it through NiD3DShader; thirteen other BS shaders override slot 10
without reaching it within three direct calls. Which shader the engine binds to a TES4 shape with no BSShaderProperty
was not traced, so "these cards are self-lit" rests on an Inferred link.

## 3. NiStencilProperty below 20.1.0.3 (D-8, D-11 confirmed)

`NiStencilProperty::LoadBinary` (0x00719110) below 20.1.0.2 reads u8 enabled, then function, ref, mask, fail, z-fail,
pass and draw mode as u32 and packs draw mode into flags bits 10-11 (0x007192A3..0x007192AE) [Read, Emulated]. NiStream's
header loader rewrites a Bethesda 10.0.1.2 stream to 10.0.1.1 (0x00712E7F), so NiProperty reads a Flags u16 for every
file through 10.0.1.2: the body after NiObjectNET is 31 bytes at 10.0.1.x and 29 above, Draw Mode its last u32.

The apply (NiDX9RenderState vtable 0x00A8A9F4 slot 8, 0x0077FC50) sets D3DRS_CULLMODE (0x16) from a table indexed by
handedness + 2 x draw mode (0x0077FD23..0x0077FD3A): 0 and 1 cull clockwise or counter-clockwise by handedness, 2 the
reverse, 3 (DRAW_BOTH) D3DCULL_NONE [Read].

Measured: 1,459 visible TES4 shapes in 831 files carry a NiStencilProperty, Draw Mode 3 on all (by version 20.0.0.4
1,027, 20.0.0.5 339, 10.2.0.0 60, 10.1.0.106 17, 10.0.1.2 12, 10.0.1.0 4). A reader of the u16 after NiObjectNET (bits
10-11) gets 0 at 10.0.1.x and 1 elsewhere: Stencil Function 4 makes that word 0x0400.

## 4. NiBillboardNode facing (D-5 Read, D-6 Emulated, both confirmed)

`NiBillboardNode::LoadBinary` (slot 7, 0x00722510) stores the stream's u16 mode (from 10.0.1.2) and ORs bit 3 into it on
every load (0x007225A1; 0x00722570 on older streams) (C-1). Below 10.0.1.2 the mode comes from bits 8-10 of a word the
stream stashed (C-5); no retail TES4 billboard is that old (324 of 324 blocks are 10.1.0.106 or later).

`NiBillboardNode::RotateToCamera` (0x00721B70, called from OnVisible, slot 31 at 0x00722320, with the culler's camera)
[Read]. Object layout: parent +0x1C, local rotation +0x30 (row-major), translation +0x54, scale +0x60, world rotation
+0x64, translation +0x88, scale +0x94, children +0xB0 (count +0xB6), mode +0xDC, time +0xE0.

- W0 = parent world x local (0x0053D7A0; identity parent 0x00718A50).
- mode = word +0xDC & 7 (0x00721BCF); F = identity (0x00B26DC4); above 5 jump to the tail, so 6 and 7 leave the node
  unfaced; jump table 0x00722308: 0 and 3 at 0x00721BF2, 2 and 4 at 0x00721FC2 (not read further, O-4), 1 at
  0x00721EC0, 5 at 0x00722170.
- Mode 1: l = W0^T (c - p) / s (0x00710250, 0x004BF9B0), c the camera, p and s the node's world translation and scale;
  n = sqrt(l.x^2 + l.z^2); below 1e-12 (0x00A7F7D8) F stays identity, else F = [[z', 0, x'], [0, 1, 0], [-x', 0, z']]
  with (x', z') = (l.x, l.z) / n: the node turns about its OWN local Y.
- Mode 5: the world rotation is overwritten with identity; d = (c - p) / s, m = sqrt(d.x^2 + d.y^2), (a, b) = (d.x, d.y)
  / m and F = [[-b, 0, a], [a, 0, b], [0, 1, 0]] (det +1); below 1e-12 the rotation stays identity. W0 is discarded.
- Tail (0x00722292..0x007222AF): world rotation = rotation x F (column-vector); translation and scale untouched; each
  child's +0x60 is called with the time and (mode >> 3) & 1, which LoadBinary forced to 1.

Emulated: 500 random trials per stored value (1, 9, 5, 13) match the rule within 1.22e-5 (a camera 4 units from a node
about 1,000 units out loses float32 digits; the goldens hold within 5e-7). Rivals: BMT's previous erect-and-yaw route
(W0 discarded) misses mode 1 by about 2; Fallout 3's mode 5 (RE-25: Y toward the camera, Z up, det -1) misses by exactly
1; the unmasked mode leaves stored 9 and 13 unfaced (500 of 500 wrong).

Measured: 329 visible TES4 shapes in 66 files sit under a billboard; stored 9: 94, 0: 77, 4: 66, 1: 46, 13: 30, 12: 12,
10: 2, 5: 1, 2: 1 (after & 7: 1: 140, 5: 31, 4: 78, 2: 3, 0: 77; none 6 or 7).

## 5. What BMT does (FIRE-1)

- `NifRenderPropertyReader.ReadVertexColorProperty` reads the stored fields; `NifLegacyEmissiveLightingPolicy.Resolve`
  composes them as LoadBinary does and returns MaterialEmissive (source 0 or 2) or VertexColors (source 1 or 3) for a
  TES4-era stream (above 4.2.2.0 through 20.0.0.5) with no shader property and lighting mode 0, else None. Such a shape
  is emissive: the vertex-color route draws texture x vertex RGBA, the material route texture x the animated or stored
  emissive, black kept, its vertex colors neutralized. The material alpha keeps multiplying on both routes (see A-3).
- `NifRenderPropertyReader.ReadIsDoubleSided` reads Draw Mode as the last u32 through 20.0.0.5 (Flags u16 first through
  10.0.1.2) and keeps the StencilFlags bits from 20.1.0.3. It is shared: the world view, Model Tools, the NPC sprites and
  the GLB and NPC exports all see TES4 DRAW_BOTH shapes double-sided, Oblivion's body meshes included.
- `NifObjectBlockReader.ReadBillboardMode` masks a TES4 stream's mode with 7. The scene-graph walk records, for a TES4
  shape under a mode 1 or 5 billboard, the node's model-space transform before the bake strips its rotation
  (`RenderableSubmesh.BillboardNodeFrame`, persisted in the decoded mesh cache from v101), and
  `NifBillboardFacing.ResolveNodeFrameWorld` faces the card in that frame under the placement, turned about the node
  origin. Fallout 3, New Vegas and Skyrim keep `NifBillboardFacing.ResolveRotation`.

## 6. Stated approximations and open items

- A-1: the brightness ratio of the old lit card (about 0.2) is the verifier's emulation, not a capture.
- A-3: the vertex-color route keeps BMT's material-alpha multiply; with lighting off D3D9 takes no material, so the
  engine may ignore it (Gamebryo's texture-stage setup was not read). The only evidence for the multiply is the
  NiAlphaController on se08towerenergy01 Object01/02; it hides NGon01:0 and se09flamesblocking's DarkBack:0 (SRC_ALPHA /
  ONE, material alpha 0), which the D3D9 reading would show.
- A-5: 20 lighting-mode-0 shapes take their self-illumination from controller sequences BMT does not evaluate; 12 then
  add nothing (black stored emissive, additive). Whether the engine starts those sequences at load was not checked.
- A-6: TES4 modes 6 and 7 keep BMT's rotate-about-up fallback; the engine leaves them unfaced (no retail node).
- A-7: a billboard under another billboard is faced in the outer node's stripped frame.
- A-8: a material-route shape without a NiMaterialProperty draws white (no retail shape).
- A-9: a rigid node animation on a billboard's ancestors moves the node in the engine; BMT faces the rest frame.
- A-10: BMT draws flipbook frame 1 only (the game cycles 20).
- A-11: TES4 stored 12 (12 shapes) and 10 (2 shapes) now face as modes 4 and 2 (the engine's dispatch) through BMT's
  minimum-arc route, the route stored 4 and 2 already took; modes 0, 2, 3 and 4 were read only to the dispatch (O-4).
- O-5: whether Skyrim masks the mode too (RE-25 read the same mask and forced bit for Fallout 3 and New Vegas).
- O-9: the shader that draws a shader-property-less TES4 shape (section 2).
- O-12: vertex mode 2 under lighting mode 0 takes MATERIAL or COLOR1 diffuse by the previous draw; invisible on retail
  (the 25 such shapes have vertex and material alpha 1).
- Not drawn yet: FlameNode attachment (FIRE-2), NiParticleSystem (FIRE-3), the NiFlipController flipbook (FIRE-4), the
  cut-2 mode 5 mapping and lighting-mode-0 split (FIRE-5), the GLB export's lighting mode 0 (FIRE-6).
