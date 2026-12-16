# Backlog — Skyrim (TES5, LE + SE)

Status verified 2026-07-18 against git HEAD, retail assets, decompile evidence, and headless captures. See `BACKLOG_SUMMARY.md`.

**Status legend:** 🔴 Open · 🔶 Partial · 🟡 Verify (code present — confirm in GUI; ⚠ = uncommitted) · ✅ Done · ⚪ By design

> Resolved rows archived 2026-08-11 → archive/game-skyrim-resolved.md

> **Updated 2026-07-28 — post-restructure path + provenance audit:** the 2026-07-27 architecture
> pass (`c58e057f`…`9f80a1c7`; ledger `docs/research/architecture_review_2026_07.md`) moved files
> this board cites (bare `file:line` refs still resolve by name). Line refs written before
> 2026-07-27 refer to pre-restructure revisions. Pre-2026-07-28 ⚠ uncommitted markers are
> historical — work dated ≤07-25 landed in `3ed104af`; 07-26/27 work landed in the
> `23adba72`…`9f80a1c7` cluster.

**Depends on shared streams:** `shared-effects-foliage` (fire/gems, trees, waterfalls), `shared-water` (TundraStream, ice z-fight), `shared-sky-lighting` (clouds, over-bright effects). Memory: `skyrim_esm_viewer_three_bugs` (water/textures/names FIXED), `skyrim_localized_fullname_garbage`. Skyrim uses NIF trees, NOT `.spt`.

> **Rendering parity REOPENED 2026-07-14:** canonical evidence lives in
> [`notes/2026-07-14-rendering-port-adversarial-audit.md`](notes/2026-07-14-rendering-port-adversarial-audit.md).
> Skyrim owns fixtures for **HDR-08**, **SKY-04/07/08/10..15**, modern/effect-material
> **FX-05..09/13/14/16**, and **WATER-04/05**. It does not own legacy `.spt` findings. Existing parser,
> NIF switch-child, and water-plane fixes remain valid foundations; their broader visual “done” claims
> do not close the canonical IDs.

> **Implementation checkpoint through 2026-07-18:** the installed `Clouds.nif` trace confirmed source-order
> binding and SKY-10 now binds sparse layers by source index; authored celestial/DALC inputs, three-normal
> water, BSEffect alpha/UV, and the supported local particle corrections are implemented. SKY-08 now
> routes Masser and Secunda through TESV's recovered rotated-arm paths (24 h/55 degrees and 20 h/40
> degrees respectively), including the 90-degree initial arm, corrected matrix sign, independent 35→20
> degree angular disc fades, and runtime speed/Z-offset/fade GMST overrides. The sun now uses the
> separate raw billboard path and shipped 425/600 quad defaults; celestial RGBX padding no longer gates
> visibility. Missing or authored-zero cloud motion now remains still. SKY-15's bounded path blends one
> shared current/outgoing offset and coalesces equal textures; its exact unlike-texture transition remains
> partial. Stars currently use the equivalent Creation color-window midpoint schedule, but a direct
> Skyrim binary check and retail capture remain open. The phase shader also remains open. Skyrim WTHR
> IMGS multiplicative sunlight-scale and additive sky-bias semantics now feed the default GammaACES path.
> The incomplete CreationModern
> display path and live-particle increment remain opt-in through `FALLOUT_VIEWER_MODERN_IMAGESPACE` and
> `FALLOUT_VIEWER_LIVE_PARTICLES`; exact exposure/Tonemap-E/LUT/bloom and broader retail captures remain open.

> **Latest-build GUI validation 2026-07-15 — acceptance failed:** `WRCastleMainBuilding01LOD` is
> missing; lighting is saturated green with a cyan sky; `PineShrub02.nif` lacks detail; blowing-snow
> effects are too bright at night; grass is partial/floating with distant white hot pixels; and fire is
> a flat soft glow. Canonical mapping:
> [`notes/2026-07-15-latest-build-gui-regression-pass.md`](notes/2026-07-15-latest-build-gui-regression-pass.md).

---

## Remaining — needs work / verification (🔴 / 🔶 / 🟡)

### 🔴 Rendering-port parity fixtures (canonical audit cross-reference)
- The fixed SkyrimClear 02:00/07:30/12:00/18:30 sweep now records authored bands, celestial state, DALC,
  scene scales, resolved fog/lighting colors, and image-space selection. One cloudy weather at the same
  hours plus the colored sparse-layer binding oracle remain.
- The installed `Clouds.nif` trace confirmed 29 root children in source order and sparse slots 15/19/20
  matching those source shapes; binding now uses the preserved source index (SKY-10). Pass = a colored
  per-layer capture confirms that each sparse source layer controls its authored shape.
- Add a clear-to-cloudy half-transition fixture. It must log each current/outgoing source index, texture,
  blended motion, shared offset, and weight; equal textures must produce one sheet. Unlike textures remain
  SKY-15 until the recovered equation eliminates duplicated independently scrolling sheets and background
  leakage. The rejected 2026-07-15 revised-camera artifact
  `0B13B5A89DC435F02F0BDC9216087DFD924CE2C092610EC7FC198973C7FB4C54` exposes a geometry/culling failure
  and remains a negative control, not visual acceptance.
- Bind three distinguishable normal inputs on Skyrim water and verify each independently; capture
  TundraStream/river plus a classic BSEffect asset with alpha and UV transform. Visual status remains
  🟡 until the clear/cloudy, water, and effect GUI comparisons are accepted.
- **2026-09-02 source checkpoint:** the video-settings ripple gate flattened only `NoiseIndex`, while
  Skyrim's direct three-layer shader branch samples `uNormalIndices.xyz`; disabling ripples therefore
  left all three authored maps animated. The generic water binding now substitutes the flat normal into
  all three ordered Skyrim slots before uniform upload, with a compiler-free CPU/shader contract test.
  Ripples-on output is unchanged, and this does not replace the outstanding Tundra/river capture.

### 🟡 `WRCastleMainBuilding01LOD` suffix-classification fix landed — ⚠ GUI distance check owed
- Retail `STAT 0x0008FC40` / `REFR 0x0005D2BE` resolves
  `Architecture\WhiteRun\WRBuildings\WRCastleMainBuilding01LOD.nif`; extraction retains both submeshes
  (2,346 vertices / 1,324 triangles and 8 / 4), and the direct D3D12 fixture submits both.
- Root cause was the generic filename-only `*LOD.nif` imposter heuristic. Skyrim now exempts that suffix
  while explicit `\LOD\` paths remain imposters; the WhiterunWorld full-detail sibling does not make
  Tamriel's authored LOD redundant. Current GUI verification at the reported distance remains required.

### 🟡 Skyrim's reflections landed (December 15, 2026)
- Armor, glass, ice and other surfaces with environment mapping (BSLightingShaderProperty type 1) add a cube picture.
  BMT read that pass only for Fallout 3 and New Vegas, so Skyrim's shiny surfaces looked dull.
- Read in the Special Edition's shaders011.fxp: color + cube(2 (N.V) N - V) x mask x the block's scale x the same light
  that reaches the color, where the mask is the red of slot 5 or, without one, the alpha of the normal map. Unlike Fallout
  4, the direction is the ordinary mirrored one.
- Open: eyes (type 16) use the same equation with the direction from the eyeball's center (EyeCenter of the block, moved
  with the head) in place of the normal. The mesh's own normals are no stand-in: in 51 eye meshes of Skyrim.esm they are 27
  degrees off on average. BMT draws eyes without a reflection until that center reaches the shader.
- Open: the game fades the reflection out with distance, like the highlight; BMT keeps it at every distance.

### 🟡 Skyrim saturated green/cyan lighting correction landed — ⚠ retail GUI comparison owed
- Skyrim now retains WTHR/IMGS semantics while using GammaACES, applies authored Sunlight Scale
  multiplicatively and Sky Scale as the recovered additive sky bias, applies that bias to the
  visible/procedural sky consistently, and uploads the full six-face DALC cube by default.
- **2026-09-02 interior correction:** Skyrim's exact 92-byte CELL XCLL and LGTM DATA layouts are now
  retained, including the directional ambient cube, far fog/max/fades, and embedded inheritance flags.
  The schema-primary viewer bridge also preserves the 97 typed LGTM records it previously parsed and then
  discarded. Retail-backed focused tests pass 7/7 and legacy regressions pass 110/110. A rebuilt
  Dragonsreach frame proves Show-Sky interior classification, XCIM `0x00036ED2`, directional-ambient
  upload, authored 0..6300 fog, settled coverage, and the shipped 99-entry DXBC pack. The image is
  materially corrected but still shows a muddy yellow/green directional cast and lacks retail-like haze,
  so this row remains open. Evidence: `TestOutput/current-goal/02-skyrim/dragonsreach-xcll92-post-fix-20260902/`.
- **2026-09-03 external-emittance correction:** REFR `0x000DCD2A`
  (`Effects\Ambient\FXAmbBeamXbDustBig02.nif`) proved the remaining saturated green volume was an
  effect mesh, not fog or postprocessing. The viewer had baked REGN `FXLightRegionSunlight`'s persisted
  RCLR `#35D200` into the mesh. `TESV.exe`/`TESV.map` instead prove that CELL managed-node update follows
  the region's deterministic RDWT and writes time-blended WTHR row 9 (Effect Lighting; noon `#CEFCFF`)
  into the runtime color. XEMI is now draw-time placement state for opaque/blended BSEffect and
  Lighting30 paths, with fail-closed legacy-game/unresolved handling and cache v92. The exact retail NIF
  and current-fix slice pass 115/115; analyzer builds have zero errors. A fixed-pose final capture removes
  the green volume at 100% coverage while retaining the effect. Evidence:
  `TestOutput/current-goal/02-skyrim/green-cast-xemi-fix-20260903/`.
- **2026-09-03 HNAM[7] sky-bias correction:** recovered `BSSkyShader` behavior proves Skyrim applies
  HNAM[7] as an additive linear-RGB bias after authored atmosphere/cloud modulation, not as a
  multiplier; HNAM[6] remains the separate multiplicative sunlight scale. The old multiply made the
  fixed SkyrimClear noon sky nearly black. The corrected fixed-pose production capture reaches 100%
  settled coverage, loads all 101 shipped DXBC entries, and reports `sceneSkyScale=1`,
  `sceneSkyBias=0.235`, `sceneSkyOperation=add`, and `sceneSunlightScale=2.7`. Focused validation passes
  207/207 and the analyzer-enabled builds pass. Evidence:
  `TestOutput/current-goal/02-skyrim/hnam7-sky-bias-20260903/`.
- An identical `--capture-no-fog` control records requested/effective fog disabled and removes the
  cyan cast from distant terrain and architecture while leaving the corrected sky intact. This proves
  the cast at this long camera range is SkyrimClear's authored distance-fog contribution; it does not
  close camera-matched retail fog acceptance or justify retuning the weather from an unmatched shot.
- **2026-09-03 WATER-05 route correction:** the fractional-alpha
  `Skyrim-ClassicRtFreeWaterStandIn` is replaced by a dedicated blend-disabled Skyrim permutation.
  It samples a copied opaque main-scene colour target plus scene depth, composites RGB in the water
  shader, and writes alpha 1, matching the source-proven `BSWaterShader` output architecture. Both
  fixed Frozen Marsh captures select
  `skyrim-bswater-opaque-scene-snapshot` / `...refraction-main-scene-approx-scene-depth-1x`, settle
  with no pending work, and load all 102 shipped DXBC permutations without runtime compilation.
  Visual acceptance is still blocked: the grazing fixture exposes severe stretched black/white
  reference geometry, which also contaminates the water snapshot, and the water itself remains too
  uniform/pale. Diagnose that geometry against `Sample/Skyrim/TESV.exe` + `TESV.map`, then repeat the
  same fixture before judging the remaining water approximation. Evidence:
  `TestOutput/current-goal/02-skyrim/skyrim-water-opaque-refraction-20260903/`.
- **2026-09-06 WATER-05 depth/fog follow-up:** [six current native frames and measurements](../../TestOutput/current-goal/02-skyrim/water-depth-contract-diagnosis-20260906/native-optics-01.md)
  use the corrected above-LAND grazing pose and registered optical/control regions. The recovered
  equations darken the water; topdown mask contrast falls from 9.34 to 0.28, while grazing contrast
  rises from 6.61 to 7.95. Every baseline-to-candidate non-water control also brightens (up to five
  RGB byte levels topdown, one grazing/crown), although those controls repeat exactly within the
  candidate. The 458-case/analyzer/106-shader gate passes; 105 shader blobs are identical and only
  the Skyrim water pixel shader changes. Strict image repeat still fails on 998/2,043 pixels by
  at most one byte level. Shared post-processing is a source-supported explanation for broader
  control changes, not a measured cause. Ordinary baseline repeat, remaining normal/pass inputs,
  matched retail and current user acceptance remain open.
- This closes the bounded black-sky HNAM defect, not this full parity row. Fog/haze, water, exterior and
  interior visual acceptance, city-LOD verification, the remaining sky/effect gates, and a
  camera-matched retail verdict remain open.
- Fixed SkyrimClear captures at 02:00, 07:30, 12:00, and 18:30 all resolve their authored IMGS bands and
  directional ambient. The old flat cyan haze is materially reduced; noon snowy terrain remains cool.
  That residual matches SkyrimClear's authored cool fog/+Z ambient and distance-fog envelope, so no
  speculative material retint was added. In-game parity and exact CreationModern exposure/LUT/bloom
  remain the acceptance gate.

### 🟡 `Landscape\Plants\PineShrub02.nif` double-sided fix landed — ⚠ GUI silhouette check owed
- The retail asset extracts one healthy 1,871-vertex / 1,419-triangle submesh and authors
  `SLSF2 Double_Sided` without a `NiStencilProperty`. Runtime and export paths now honor that shader flag,
  and disk-cache version 65 invalidates stale culled payloads.
- The direct retail D3D12 fixture submits the detailed mesh; near/far in-world silhouette confirmation
  remains.

### 🟡 Grass double-sided and distance corrections landed — ⚠ placement/hot-pixel GUI check owed
- Twenty-three of twenty-six sampled retail Skyrim grass NIFs use `BSLightingShaderProperty`'s
  `Double_Sided` flag without `NiStencilProperty`; runtime/export/cache paths now preserve that state.
- Skyrim's retail default distance envelope now ends at 4,500 units (3,500 start + 1,000 range), directly
  limiting distant cutout hot pixels. A fixed-cell near/mid/far GUI run must still confirm terrain
  placement/floating and the reported white specks.

### 🟡 Fire billboard/atlas corrections landed — ⚠ live flame-structure check owed
- Retail fire cards decode billboard modes `3,3,3,1`; mode 3 now uses full 3D AlwaysFaceCenter rotation,
  camera-forward state reaches every live/capture/export/headless path, and billboard transforms retain
  uniform scale. Direct before/after captures change the former horizontal smear into a structured flame.
- Retail particle fudge could also push edge frames to 15.992/63.190 on 16/64-frame atlases and reject
  entire placed effects. The sampled frame window is now normalized to the atlas first; a repeated
  SkyrimClear world run removed all four campfire/forge decode failures and raised shadow draws 771→796.
  Live GUI animation, ordered-card depth/blend, atlas timing, and final bloom remain the acceptance gate.

### 🟡 Skyrim snow/effect alpha composition corrected — ⚠ final night intensity unaccepted
- Source: part9.txt + user latest-build GUI pass 2026-07-15
  (`Effects\FXAmbSnowBlowingPlane.nif`) · Shared-ref: `shared-sky-lighting`
- TESV's named effect is intentionally unlit, but recovered BSEffect base alpha is now multiplied by
  `NiMaterialProperty` alpha instead of being overwritten. The retail snow cards retain their authored
  `0.6/0.4/0.4/0.6` opacity, three standard-alpha sheets plus one additive whisp, and the direct D3D12
  fixture submits all four textured cards.
- Do not add speculative scene-lighting or night dimming: the retail Lit permutation remains disabled.
  An in-world day/night HDR comparison is still required for final fog, exposure, bloom, external-
  emittance context, and perceived-intensity acceptance. Cloud behavior remains a separate SKY item.

### 🔶 Clouds drift diagonally "gaining altitude" (SkyrimClear) — base motion fixed; SKY-15 transition partial
- Source: part9.txt · Shared-ref: `shared-sky-lighting`
- Evidence: `5facef3d` retains sparse texture-layer ordinals, decodes legacy velocity bytes as
  `(byte-127)/127`, and applies TESV's two 0.1 scroll factors. Installed `SkyrimClear` capture and 67
  focused weather/atmosphere tests are green.
- **SKY-10 follow-up implemented:** the installed `Clouds.nif` trace confirmed 29 root children in
  source order, including sparse weather slots 15/19/20 mapping to the correspondingly numbered shapes.
  Geometry binding now uses the preserved source index; a colored per-layer GUI capture remains owed.
- Missing and authored-zero QNAM/RNAM motion now stays still rather than receiving invented fallback
  drift. SKY-15's bounded transition uses one blended speed/shared offset and collapses equal textures to
  one draw; unlike textures still use weighted straight-alpha draws pending the exact recovered
  dual-texture equation and an accepted clear/cloudy retail transition.

### 🔶 Cut-2 model reader (K4, K4b, K5): open after the TESV.exe reverse engineering

Rules: `docs/formats/skyrim-tesv-shader-semantics-20261012.md` (investigator + verifier, 2026-10-12).

- The technique fallback models the pixel-shader map only; FindLoadedTechniqueID also needs a vertex shader (extract
  the 220 lighting vertex-shader ids from `shaders001.fxp`). One HearthFires drawable (an unskinned eye) differs from
  the verifier's two-map result until then.
- Multiple_Textures: TESV.exe skips the whole texture set when it is set (0x00E30B17); BMT keeps the flag raw (0
  retail). Decide before a file sets it. MakeValidForRendering's Vertex_Colors-against-data comparison
  (0x00E31269..0x00E312A7) is not traced (flag and data agree on 55,084 of 55,084 retail drawables).
- The effect DetermineTechniqueID is not modeled: 8 drawables of `sprigganfxtestunified.nif` request a pixel shader that
  does not ship (the engine would skip the pass); BMT reads them as drawn.
- Inferences kept: the environment mask's red channel under the Eye and MLP techniques; the decal depth-write drop on
  effect shaders; the symbol build standing in for the encrypted retail TESV.exe.
- Shared carriers that would make the `approximated`/`uncarried` rows exact: a smoothstep view-angle curve (2,414
  falloffs), emission in the light sum (2,287 drawables), normal-map space (13,732 model-space shaders), a VC.g-weighted
  tint (11,089 hair tints), an overlay tint (762 skin tints), an environment term with its lighting rule, LOD index
  ranges (2,458 BSLODTriShape).
- Skyrim SE (K5): every TESV.exe rule is carried over as Assumed; SkyrimSE.exe is not read. Open there: the technique
  selection and the shipped shader set; the Vertex_Colors gate (flag or descriptor bit); Eye_Data on 3,319
  BSDynamicTriShape; Triangles or Triangles Copy and Global VB; the vertex-data Bone Indices' meaning; BSDynamicTriShape
  Vertices.w (taken as the bitangent X); Full_Precision; the environment fallback and EnvMap_Light_Fade; the falloff and
  emission rules; the BSLODTriShape level; the NiSkinPartition two FaceGen skin instances share (27 shapes).
- The LE tree trunks K4 does not draw (their triangles live only in the partitions); a file with non-finite source data
  is refused whole (LE 28 drawables in 15 files, SE 5 files); shader controllers stay native (2,349 lighting, 3,842
  effect); `.kf` at the key is declined.

## Remaining — verify in GUI (🟡)

- 🟡 Reference-mesh Z-fighting on distant architecture — render-origin fold now **committed** (`fe830cae`); refs verified drawing correctly on all paths headless; the z-fight itself is view-dependent — GUI confirm. [part9]

---

> 1 by-design decisions (do NOT chase) → archive/game-skyrim-resolved.md
