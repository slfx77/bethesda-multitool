# Backlog — Fallout 76

Status verified 2026-07-15 against git HEAD, recovered FO76/FO4-family shader evidence, xEdit layouts,
and retail records/assets. See `BACKLOG_SUMMARY.md`.

**Status legend:** 🔴 Open · 🔶 Partial · 🟡 Verify (code present — confirm in GUI; ⚠ = uncommitted) · ✅ Done · ⚪ By design

> Resolved rows archived 2026-08-11 → archive/game-fallout76-resolved.md

> **Updated 2026-07-28 — post-restructure path + provenance audit:** the 2026-07-27 architecture
> pass (`c58e057f`…`9f80a1c7`; ledger `docs/research/architecture_review_2026_07.md`) reorganized
> the rendering/shader tree (`WaterShaderVariant.Fo4Water` now compiles
> `Gpu/Shaders/Water/water_fo4.frag.hlsl`). Pre-2026-07-28 ⚠ uncommitted markers are historical —
> work dated ≤07-25 landed in `3ed104af`; 07-26/27 work landed in the `23adba72`…`9f80a1c7` cluster.

**Depends on shared streams:** `shared-sky-lighting` (weather bands/clouds/celestials/image space),
`shared-water` (FO4-family water completion), `shared-effects-foliage` (modern particles and BGEM
effects), `shared-infra` (BA2 perf, the `.bgsm` material/texture-resolver fix shared with FO4), and
`feature-viewer-performance` (the deferred FO76/Starfield delivered-60-FPS target and measurement gate).
Memory: `fo76_untextured_meshes_root_cause`, `ba2_parser_cleanroom_gpl`, `copy_queue_texture_streaming`.

> **Rendering parity REOPENED 2026-07-14:** canonical evidence lives in
> [`notes/2026-07-14-rendering-port-adversarial-audit.md`](notes/2026-07-14-rendering-port-adversarial-audit.md).
> FO76 owns fixtures for **HDR-08**, **SKY-01/03..05/07/11..15**, modern/effect-material
> **FX-05..10/12/14..16**, and **WATER-07**. Correct archive support and FO4-family routing remain
> done; the complete rendering behaviors are shared partial work.

> **Implementation checkpoint 2026-07-15:** semantic eight-band weather/cloud contracts and the local
> authored sky/BGEM corrections are implemented. SKY-15's shared-offset/equal-texture correction is
> present in the common path, but its unlike-texture equation and FO76 behavior are unverified. FO4
> evidence cannot close the FO76 retail gate. Retail assets are installed locally now, but the required
> FO76 visual/capture acceptance has not been run. Modern image-space, live particles, and FO4-family
> water remain bounded opt-ins through `FALLOUT_VIEWER_MODERN_IMAGESPACE`,
> `FALLOUT_VIEWER_LIVE_PARTICLES`, and `FALLOUT_VIEWER_MODERN_WATER`; installed-asset/Bucket-B,
> storm-sweep and modern-water acceptance remain open. Performance acceptance is now owned by
> [`feature-viewer-performance.md`](feature-viewer-performance.md); its accepted current FO76 baseline
> is 44.5809 FPS and cannot be inferred from this game's visual fixtures.

---

## Remaining — rendering parity (🔴 / 🔶)

### 🔶 FO76 modern sky/effect/water fixtures (canonical audit cross-reference)
- Sweep clear plus storm weather at all eight semantic bands, logging raw QNAM/RNAM U8 layers,
  transition colors, Sun/Sun Glare/Moon Glare/Stars, full DALC directions, and image-space/bloom state.
- Include a half-transition whose layer telemetry proves one blended shared offset and equal-texture
  coalescing; differing textures remain a SKY-15 oracle/capture gate. FO76 retail assets are available in
  the current local environment, but synthetic fixtures still cannot replace retail visual acceptance or
  justify inference from FO4.
- Capture representative BGEM effects at authored HDR scale/alpha/UV/external-emittance values and one
  modern particle-family asset. Missing retail assets remain Bucket-B; synthetic metadata fixtures stay CI-safe.
- Run FO76 water techniques through the FO4-family smoke matrix. DNAM parsing and variant routing pass
  only the family-selection gate; dynamic maps, composite normal, cubemap/gloss, depth LUT, shadows,
  point lights, and technique alpha remain WATER-07.

### 🔶 Cut-2 model reader (K7): Fallout76.exe not read

The BS 155 key reads through the model reader (cut-2 K7, `af2751ec`; 102,980 retail files, 11 refused);
every engine rule below is Assumed from BMT's renderer or nif.xml until Fallout76.exe is read (no PDB in the corpus).
Receipts: `TestOutput/cut2-k7-fallout76-reader-20261012/receipts/`.

- Material precedence with a missing material file: 269 lighting and 147 effect placements name a .bgsm/.bgem the archives
  do not hold, and 2 name a JSON .bgsm that BgsmMaterial refuses as unparsed (a named shader stores no data, so the file is
  the only source).
- The alpha-test compare and threshold scale and the blend-factor numbering (as Fallout 4's).
- The PBR lighting model: the renderer lights by the reflectance (_r) and lighting (_l) maps since December 15
  (docs/formats/reference/fallout4-fallout76.md, Fallout 76 surface light); open are probe pictures in the reflection,
  the blue channel of _l, the bit for a colored reflectance, the light through thin surfaces, and the maps in GLB and .blend.
- Emission (the glow map, emittance color and multiplier; the glow-only
  multiplier on 106 files); the environment term (texture-set slot 4 cube maps on 519 shapes, BGEM env maps); the
  model-space normal decode (1 data block, 3 BGSM files).
- The decal depth bias (DECAL / DYNAMIC_DECAL on 6,763 lighting and 1,485 effect data blocks, 784 BGSM files); the effect
  falloff curve, Lighting Influence and Soft Falloff Depth.
- LOD objects: which texture-array layer a shape samples (Has Texture Arrays on 95,693 lighting data blocks) and the
  generated LOD texture in slot 7; how a BSDistantObjectInstancedNode's resource hashes name the instanced meshes, and its
  transforms' convention (802 nodes, 15,655 instances, 954,495 transforms; the copies are not drawn).
- BSSkin::Instance Scales (not all one on the 21,635 FaceGen skins); BSSubIndexTriShape segments and the .ssf files
  (startIndexOther on 18,523); FaceGen Eye_Data, whose offset nibble differs from nif.xml's struct on 1,030 of 1,030
  generated eye shapes (the eye float is native only).
- meshes/scol/seventysix.esm/cm003f16ba.nif: 2 BSTriShape blocks whose descriptor puts the UVs 24 bytes in with a stride
  that matches Data Size exactly, a layout nif.xml does not describe (refused until read).
- The half-to-float conversion of vertex positions: 9 Meshes files (16 shapes) store exponent-31 halves; on the six
  fake-distance terrain files they continue the half grid past 65,504 and the float32 Bounding Boxes end exactly at
  +/-131,008 (exponent 31 read as an ordinary exponent), but the two storm-cloud files' values fall outside their boxes
  (refused until Fallout76.exe's conversion is read).
- The unit factor (RE-1 follow-up).
- BMT's renderer, not the model reader: BgsmMaterial's renderer-facing glow gate reads EOF-24, which misses the glowmap
  byte on the 150 terrain BGSMs (it sits at EOF-36) and reads another value on 3, and the glow-only fallback scale (+13) is
  not the stored multiplier on 98 of 106 files. The reader takes the stored values; the renderer's are unchanged.
- Shared carriers K7 wants: normal-map space (P1), the view-angle opacity curve (P3), emission in the light sum (P4), the
  environment rule (P5), lighting-model carriers (P12), primitive segments (X3), a material-source reference, instancing,
  texture arrays.

## Remaining: terrain (🔴), read in the runtime image 2026-11-12

### 🔴 The terrain sample origin is half a cell off in Appalachia (verified; design running)

- The game starts cell c at BTD sample `res/2 + 128c` on each axis (Read at three sites: 0x073A245, 0x0735C2D,
  0x074F350). `BtdFile` uses `128 (c - CellMin)`. The gap is `D = res/2 + 128 x CellMin`: 64 samples (2,048 units) for
  Appalachia (201 cells), 0 for EXM1PittWorldspace (50 cells) and for the synthetic test files, so no present test sees it.
- Controls (all Measured): the file's own per-cell (min, max) against the level-4 base: 0 of 40,401 cells outside under
  the game's mapping, 35,601 under BMT's; against level-0 samples of 406 cells: 0 against 370; 241 placed plants (FLOR)
  in 54 cells: median distance from the ground 5.6 units against 525.1. The stored pair is the exact range of a cell's
  129 x 129 samples, so the "not a tight bound" note above `GetCellHeightRange` is false.
- Heights, land textures and ground cover move by D samples, colors by D/4, the quadrant maps by D/64; the per-cell
  height table does not move. A cell then crosses tiles when `(k & 7) == 7`. Edge traps: the last row and column read
  64 samples past the file (the game zero-fills), and the NE quadrants of the last cell index entry 402 of a 402-entry map.
- Starfield stays as it is: three files (9 x 9, 14 x 14, 3 x 3) fit BMT's present mapping.
- Evidence: `TestOutput/re-wave-20261029-newgen/FO76-CLIPMAP` (STATUS.txt, verify/VERDICT.md row 4) and
  `FO76-BTD-ORIGIN` (survey/SURVEY.md, design/). The foundation was told 2026-11-12 05:55; staging waits for its word.

### 🔴 The distant ground is not drawn by the game's method (verified in part; redesign prepared)

- The game draws near and far ground with the BGSLODTerrain clipmap: five levels of 1,024 texels, level L holding BTD
  level L, each centre snapped to the nearest 1 / 2 / 4 / 8 / 32 cells, the drawn level by ring membership with a hard
  switch, level 0 whole; the quadtree carries no land. BMT draws quadtree patches by Fallout 4's split rule
  (`76cdbf5a5`, `4fe01788f`).
- Open reads: which setting is the tessellation threshold (the constant-buffer packer; REA window 1), the layer blend
  formula, the per-row patch ranges, cracks on the -x and -y outer rows, far water, whether another land renderer exists.
- Evidence: `TestOutput/re-wave-20261029-newgen/FO76-RT-SCOUT` and `FO76-CLIPMAP` (STATUS.txt, verify/VERDICT.md).
  Design lane prepared: `FO76-CLIPMAP-DRAW` (after the origin correction). The presets' Fallout 76 rows follow from it.

## Remaining — verify in GUI (🟡)

- 🟡 NIF + terrain textures (default terrain, white NIFs) — prior headless verification stands (`2a395a20` BTD base layer on real Appalachia.btd, `a5c92b3d` .bgsm); the 2026-07-01 Appalachia frame capture was inconclusive (default bookmark sits in the sky — `fo76/01-appalachia-terrain-512.png`); GPU-in-viewer confirmation owed. Note the frame capture DID resolve worldspace 'Appalachia' by name (localization pipeline healthy). Shared-ref `shared-infra`. [part4]
- 🟡 First-visit async mesh placeholder/pop-in — cold assets no longer block the render frame, but the bounded
  streaming policy deliberately shows a placeholder until a first-seen asset is decoded/uploaded. Confirm the
  transition and camera-pan stability in the GUI on Appalachia.

---

> 1 by-design decisions (do NOT chase) → archive/game-fallout76-resolved.md
