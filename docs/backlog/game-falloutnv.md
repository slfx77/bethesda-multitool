# Backlog — Fallout New Vegas

Status verified 2026-07-17 against the current tree, recovered FO3/FNV code/shaders, xEdit layouts, and retail
record/NIF samples. See `BACKLOG_SUMMARY.md`.

**Status legend:** 🔴 Open · 🔶 Partial · 🟡 Verify (code present — confirm in GUI; ⚠ = uncommitted) · ✅ Done · ⚪ By design

> Resolved rows archived 2026-08-11 → archive/game-falloutnv-resolved.md

> **Fallout 3 has its own board since 2026-10-14** (owner OD-12): [`game-fallout3.md`](game-fallout3.md). Rows here
> that name FO3 (its controls and identity checks) stay as cross-references; work only Fallout 3 needs lives there.

> **Updated 2026-07-28 — post-restructure path + provenance audit:** the 2026-07-27 architecture
> pass (`c58e057f`…`9f80a1c7`; ledger `docs/research/architecture_review_2026_07.md`) moved files
> this board cites (bare `file:line` refs still resolve by name; shaders now live under
> `Gpu/Shaders/<topic>/`, EsmAnalyzer commands under `Commands/<topic>/`). Line refs written before
> 2026-07-27 refer to pre-restructure revisions. Pre-2026-07-28 ⚠ uncommitted markers are
> historical — work dated ≤07-25 landed in `3ed104af`; 07-26/27 work landed in the
> `23adba72`…`9f80a1c7` cluster.

FNV is the project's primary/best-supported game. **Depends on shared streams:** `shared-effects-foliage` (the bulk — effects, SPT, soft-shadows), `shared-water`, `shared-sky-lighting`.

> **2026-07-01/02:** the previously-uncommitted working tree is fully committed (SpeedTree/particle/water/atmosphere batch through `3010963f`, render-origin fold `fe830cae`). Headless verification sweep results in `TestOutput/verify-2026-07-01/REVIEW.md`.

> **Rendering parity REOPENED 2026-07-14:** canonical evidence lives in
> [`notes/2026-07-14-rendering-port-adversarial-audit.md`](notes/2026-07-14-rendering-port-adversarial-audit.md).
> FO3/FNV own the primary repros for **HDR-02..07**, **SKY-02/04/06..08/11/12/15**,
> **FX-01..11/14**, **WATER-05/06/08**, and **SPT-01..08**. The gamma-space operation and
> byte-identical default fallback records remain pinned as CHECK-01/02; the corrected audit does not
> authorize replacing those with modern linear-space behavior.

> **Implementation checkpoint 2026-07-15:** the corrected classic HDR/bloom path and confirmed local
> weather, sky, particle/effect, water, and SpeedTree slices pass their focused automated matrix. The
> runtime FNV path now resolves the current/outgoing weather pair and blend weight; unknown-time IMAD
> evaluation applies invariant components and neutralizes only varying components. Live
> controller-driven particles and runtime tree LOD remain opt-in through
> `FALLOUT_VIEWER_LIVE_PARTICLES` and `FALLOUT_VIEWER_SPT_RUNTIME_LOD`. The fixed-pose ledger passes the
> SpeedTree performance gate but fails the live-particle CPU/allocation gate. Strict current-binary
> FO3/FNV state smokes exist, while full weather/time visual sweeps, the 512-entry wind-table binary
> oracle, and the canonical current-tree final gate remain open.

> **Latest-build GUI validation 2026-07-15 — acceptance failed:** grass is untextured/malformed/floating;
> water is black at night; `SandDust02` remains opaque; lighting is flat/high-contrast; Prospector neon
> bloom is excessive; activator/effect initial states are wrong; two effect volumes support walk mode;
> layered dust glows; clouds remain too fast; `CliffVerti_C2` collision is not respected; and outdoor
> imagespace appears stuck orange. Canonical mapping and duplicate decisions:
> [`notes/2026-07-15-latest-build-gui-regression-pass.md`](notes/2026-07-15-latest-build-gui-regression-pass.md).
>
> **Current-tree FNV follow-up through 2026-07-17:** named retail gates now cover grass cutout alpha,
> `SandDust02` material-alpha replacement, independent SimpleColor RGB/alpha evaluation, its attached
> NoLighting policy, and current-binary direct plus placed Authored/Off captures,
> Potomac WATER003 low-light output, Prospector neon Bloom,
> cloud integration, and visible moon phases under `TestOutput/fnv-completion/`. CELL XCIM / WRLD INAM
> imagespace selection, a per-instance **Authored / On / Off** preview, continuous horizontal walk
> collision, effect-only OBND exclusion, shared FNV checkerboard terrain/grass topology, and physics-lite
> constrained-subtree rendering also landed. The FNV-only 8,000-unit grass hard end, recovered
> 16-slot terrain-normal path, and retail-derived TallGrass wind path have since joined that bounded
> slice. Retail `GRASS2000` recovery also closes the supposed 7,000–8,000 smooth-fade follow-up: its
> coverage gate remains fully on for every positive envelope value and turns off only at the endpoint.
> A deterministic retail `WastelandNV` capture matrix now verifies TallGrass strength/time response,
> camera-relative phase invariance in the tested foreground, and animated shadow replay; evidence is in
> `TestOutput/fnv-completion/fnv-tallgrass-wind-retail-20260716/evidence.md`.
> A separate fixed-pose `WastelandNV` matrix now verifies the recovered classic direct-light
> `SunlightDimmer` route: `NVDefaultExterior` 1.1 × `NVWastelandIS` 1.1 resolves to 1.21 only for
> exterior HDR, while imagespace-off and HDR-off both return the effective scene scale to 1. Evidence is
> in `TestOutput/fnv-completion/fnv-sunlight-dimmer-retail-20260716/evidence.md`.
> The classic adapted-light history contract is now bounded too: routine CELL/XCIM/INAM transitions
> preserve one history key, while only an explicit clear generation changes it. A same-process retail
> boundary/clear matrix passes 3/3 captures and 51/51 assertions at
> `TestOutput/fnv-completion/fnv-adaptation-history-retail-20260716/evidence.md`.
> The classic weather-imagespace clock is now bounded as well. Retail uses opposite fixed-noon
> schedules: PNAM/NAM0 reaches HighNoon at 12:00, while WTHR IMAD reaches Day. The viewer now uses
> that exact identity and boundary schedule, treats a present zero HighNoon color as authored, and
> follows the manager's aggregate-once weather-tint premultiplication. A discriminating
> `NVColoradoRiverWeather` matrix passes 3/3 captures and 64/64 assertions with exact adapter IDs,
> weights, TargetLum, tint, climate timing, and scene sunlight at
> `TestOutput/fnv-completion/fnv-weather-imagespace-bands-retail-20260716/evidence.md`.
> The final `SandDust02` headless boundary is deliberately narrower than “opacity fixed.” The corrected
> current frame is brighter—not less opaque—than the frozen pre-change frame because the old
> `Color1.W * FadeEnvelope` happened to be alpha-equivalent for this asset's `0/1/0` endpoints, while
> the current path restores the two skipped RGB windows and honors `BSShaderNoLightingProperty`.
> A complete eight-reference census and isolated Goodsprings Authored/Off capture find no duplicates,
> overlap, XESP/enable-parent error, or draw fan-out. Evidence:
> `TestOutput/fnv-completion/fnv-sanddust-current-gpu-20260717/evidence.md` and
> `TestOutput/fnv-completion/fnv-sanddust-placed-audit-20260717/evidence.md`.
> These are current-tree results, not blanket completion: full water reflection/refraction-target
> parity, effect/scene GUI intersections, broad material response, live
> boundary transitions, interactive physics-sway verification, and a current GUI verdict on grass
> morphology/floating and perceived motion remain.

---

## Remaining — needs work (🔴 / 🔶)

### 🟡 Interior 16-light cap raised to 64 (interim) — LANDED 2026-08-10; GUI verdict owed; engine-parity volumes remain
- Source: user 2026-08-07 — 16-light limit too low, lights popping in interiors. User ruling: go to
  ENGINE-PARITY LIGHT VOLUMES (per-object bound-relative selection, no count cap — decompile-proven in
  `fnv_retail_light_order_decompiled_xenon.txt`); that remains the successor workstream (W-F/F3).
- **Interim LANDED:** `WorldView3DControl.PointLights.cs` split `MaxPlacedLightsPerCell` into
  Interior=64 / Exterior=16 with invariant Frame(64) ≥ Interior ≥ Exterior. Interiors were hard-limited
  by the per-cell cap alone (the interior branch never applies the frame cap); 16 popped lights in
  dense interiors (casinos). Exterior counts byte-identical ⇒ the recovered `fnv-active-adt-base`
  eligibility (`PlacedLightCount == 0`) cannot flip. No shader edit (uPointLights is unbounded; loop
  bound is runtime). Contracts: `tests/.../Lighting/PlacedLightCapTests.cs`.
- Popping *within* interiors >64 lights persists until the parity selection lands (no hysteresis in the
  distance top-N — deliberate: selection redesign belongs to the successor).

### 🟡 Fog/skybox hard horizon seam — Part A+C LANDED 2026-08-10; GUI verdict owed
- Source: user 2026-08-07 — fog doesn't affect the skybox; sharp cutoff at the horizon. **Retail does
  NOT fog the sky** (shipped `SKY.pso` = vertexColor × Params.y, no fog variant); the divergence was
  our fallback dome's horizon COLOUR: `Lerp(SkyLower, AuthoredHorizon, HorizonGlow·0.7)` = saturated
  SkyLower at noon, not the authored NAM0 Horizon row that `Atmosphere::Update` writes unconditionally
  (asm 0x8246884C–0x82468924).
- **Part A LANDED:** `sky_geo.frag.hlsl` FO3/FNV-gated 3-row elevation ramp (uSkyHorizon at dir.z==0 →
  uSkyLower over ~12° → uSkyUpper at zenith), other games bit-identical (pinned by
  `FnvFallbackSkyHorizonSourceContractTests`); gate flag = `SkyGeoConstants.FallbackRampFlag`
  (uint4.y), per-game check in `SkyGeometryRenderer12`. ⚠ The ~12° band width is an approximation
  (procedural dome has no authored vertex weights) — only the ROW MAPPING is decompile-grounded.
- **Part C LANDED:** capture parity line now logs `fogColor/fogNear/fogFar/fogPower/fogAtFar`.
- Part B (fog band on the dome) stays CUT — `FogAmountAtDistance(fogFar)` collapses to 1.0 on FO3/FNV.
  Verified capture: `TestOutput/wave-verify/nv1_horizon.png` (smooth horizon at the NV-5 pose); water
  planar reflection sanity: `nv_water_sky_ab.png` (sky edit renders mirrored into it — composes clean).

### 🔴 User batch 2026-07-25 — FNV cross-references (canonical rows live in the shared streams)
- **Grass renders brightly** → `shared-effects-foliage`, new row. Retail `GRASS2000.vso` multiplies
  BOTH the grass ambient and diffuse by a per-instance dimmer `frac(W)*0.75+0.25` ∈ [0.25,1] and takes
  N·L from a per-instance pseudo-random direction. **Premise correction 2026-08-13:** the viewer now
  carries a baked per-instance dimmer and LAND-normal N·L through `FnvGrassLighting`,
  `GrassPlacementBuilder`, and `reference_grass_fnv.vert.hlsl`; the old “reproduces neither” claim is
  false. What remains is the current GUI brightness verdict, exact retail RNG/tint/timer recovery, and
  the known shadow-policy mismatch (retail applies no shadow term; the viewer still attenuates its sun
  term). No pose supplied; ask before capturing. NOT in tension with the 2026-07-24 “dark card tops”
  note — that is a steep top-down observation of `GrassWasteland02`, a different measurement.
- **Map markers tiny on the 2D map** → `shared-2d-viewer`, new row. Regression from `a1df7043`, not
  from the marker-metrics work: retail FNV/FO3 world-map DDS icons are 64×64 with ink in a centred
  35×35 box, the draw normalizes on full texture height → 16 → 8.75 DIP (0.547× linear). Affects the
  live map AND PNG export. FO3 identical.
- **Water shader disappears from some angles** (pose 31725.8, 62140.9, z 3263.1, yaw 182.6, pitch
  −13.3, hour 12) → still 🔴 OPEN, unchanged. Not the Lake Mead `SV_InstanceID` batch bug (fixed in
  `3ed104af`, and that defect is angle-independent). Water culling is XY-radius-only with
  `CullMode.None`, so rotating in place cannot cull. Needs a headless yaw/pitch sweep at the pose.
- **Plant meshes collidable / walk-through** → `shared-collision-walk`, two new rows. User policy is
  decided ("Trees should, nothing else") and the enforcement discriminator is authored Havok, NOT
  record type — FNV's TREE record has 37,570 placements of which **zero** are named `Tree*` and 37,568
  are shrubs/bushes.
- **Collision computed with meshes off** → `shared-collision-walk`, new row (walk collision reads none
  of `_showReferences` / `_hiddenCategories`).
- **Collision overlay on HDR monitors / wrong colour** → `shared-3d-viewer-ui`. Line-AA half DONE in
  `3ed104af`; the colour half is most likely the premultiplied-alpha row, and there is no HDR/wide-gamut
  code path at all. Needs monitor details from the user.
- **HDR toggle also disables imagespace** → `shared-sky-lighting` **HDR-09**: the bounded current-grade
  cinematic-only path has landed; screen Fade/classic BlurShader Bloom and live FNV acceptance remain.
- **Tiled export slow / Goodsprings ref relocation / export washout** → export rows in
  `shared-3d-viewer-ui`; the washout and the grass export toggle are ✅ DONE in `3ed104af`.

### 2026-07-17 New Vegas open inventory — visual acceptance versus technical gaps

**Live GUI / retail visual acceptance (bounded implementation and headless evidence already exist):**

- Grass texture/cutout, placement, 8,000-unit endpoint, wind, shadows, and the FNV no-yaw morphology
  transform pass their named gates; recheck floating/shape and perceived motion in the current GUI.
- Recheck WATER003 night appearance and reconstructed WATER001, terrain-versus-mesh lighting/material
  response, Prospector neon Bloom, cloud speed, `CliffVerti_C2` walk collision, effect-volume OBND
  exclusion, camera-cell/region imagespace, and Activator Authored/On/Off behavior against retail.
- Judge the single isolated `SandDust02` puff against retail without assuming lower opacity; reproduce
  the scripted Hidden Valley 23:00 dust event, and inspect HalfViz/soft-particle terrain or water
  intersections, distant additive fog, and physics-lite sway in motion.
- Confirm FNV moon phase/path/shadow presentation, water rotation stability, and the older named
  mesh/picking fixtures that are marked Verify below. These are acceptance checks, not license to
  replace recovered equations on taste alone.

**Unimplemented or under-recovered technical work:**

- Recover the shipped active PS2/PS3 Lighting30/ADT/3X and grouped DiffusePt2/3 material/light pass
  contract, including exact point-light attenuation resources/order and remaining dimmer consumers.
- Complete water's selective refraction-content mask, planar reflection target, and per-visible-cell
  multi-WATR batching instead of the current camera-cell-global material choice.
- Complete unlike-texture weather-transition topology (`SKY-15`) and the remaining full runtime
  weather/HDR transition sweep; retain adapted-light history continuity while doing so.
- Complete modern live `NiPS*` families/controller timing and meet the live-particle performance gate;
  keep the supported path opt-in until then. Resolve billboard/pivot origins only where a placed retail
  comparison disproves the authored transform.
- Recover exact retail grass RNG/per-instance tint and timer units, plus the remaining FO3/FNV
  SpeedTree 512-entry wind-table oracle and production runtime LOD transition policy.

`SandDust02` placement multiplicity, controller replacement, SimpleColor evaluation, and attached
NoLighting selection are **not** in the technical-gap list after this pass; only its live perceived-
opacity comparison remains open.

### 🔴 Rendering-port parity fixtures (canonical audit cross-reference)
- Weather/HDR: sweep `NVWastelandClear` and one overcast weather at dawn/noon/sunset/night, logging
  ONAM bytes, semantic color/IMAD endpoints, cinematic flags/order, adaptation state, and bloom stages.
  Include a runtime climate-default transition rather than only explicit previews: its current/outgoing
  FormIDs and weight must drive weather consumers while classic adapted-light history remains continuous
  until an explicit clear. At half weight, a
  cloud layer must use one blended shared offset; equal textures coalesce to one draw, while differing
  textures remain a SKY-15 recovery gate.
- Effects: `FXDustWhirlWind01` is the gate — **the bounded gate now passes**. Its face-surface system emits
  normal-aligned particles from indexed faces and never exceeds capacity 19; its separate capacity-200
  sprite system exposes all sixteen 0.25×0.25 atlas cells. The installed-retail structural matrix passes
  34/34, and two independent D3D12 processes produce pixel-identical decoded 512×512 frames (`AE=0`,
  9,173 non-checker pixels, two submesh draws). Evidence:
  `TestOutput/fnv-completion/fnv-fxdust-retail-20260716/evidence.md`. Live-particle/in-world visual
  acceptance remains separate from this deterministic baked/direct-NIF fixture.
- Water/trees: Lake Mead normal/grazing/night frames plus calm/windy `WastelandShrub01.spt`. Pass =
  recovered alpha/body lighting/noise prepass and bark/leaf wind rates without regressing geometry.
  FO3 runs the corresponding record census and representative shader/asset smoke tests.

### 🔶 WATER003 RT-free night response fixed; complete reflection/refraction parity remains
- Source: user latest-build GUI pass 2026-07-15 · Canonical owner: `shared-water`.
- The exact no-reflection/no-refraction `WATER003` permutation uses authored reflection color `c4`
  directly—without the `Reflectivity` multiplier used by `WATER000`'s reflection-target path—and lights
  the body with the recovered normalized 1:4:1 sun direction. The current FNV RT-free branch now follows
  that equation without reintroducing an invented ambient floor.
- Retail same-process Potomac evidence passes 39/39 assertions with 81 water draws per frame. The fixed
  water-band ROI is median RGB/luma 32/43/12/38 at noon and 9/17/10/15 at night (night gates: luma >=10,
  green >=12), at `TestOutput/fnv-completion/fnv-water-night-water003-retail-20260716/`.
- The default 4x-MSAA path no longer drops scene depth. It uses the root signature's Texture2DMS alias,
  resolves the nearest reversed-Z sample before linearization, and truthfully reports
  `FnvWater003RtFree-scene-depth-msaa4x`. The exact 4-cell control keeps 81 draws and passes 39/39 with
  noon 134/129/85/130 and night 18/17/21/18; the default 16-cell run passes 39/39 with 1,089 draws.
  Evidence: `TestOutput/fnv-completion/fnv-water-msaa-depth-retail-20260716/evidence.md`.
- That fixed capture still selected the wrong material because CELL XCWT was not retained. WastelandNV's
  WRLD NAM2 is Potomac (`0x00030009`), while the exact matrix camera CELL `0x000DDCF8` at grid `(19,12)`
  authors NVCleanWater (`0x001009CA`). The parser/model now retain XCWT, and the current FNV camera CELL's
  resolvable override wins before the WRLD fallback. Capture telemetry reports the effective FormID,
  editor ID, source (`cell-xcwt` / `worldspace-nam2`), and CELL identity.
- Crossing between cells that select the same WATR is allocation-free after lookup; a different WATR
  rebinds only the appearance and normal-map indices, leaving water instances/spatial data resident.
  This remains a camera-cell-global approximation: adjacent visible cells do not yet retain different
  materials in separate draw batches. Exact parser/resolver/merge/retail coverage and census evidence:
  `TestOutput/fnv-completion/fnv-water-xcwt-retail-20260716/evidence.md`.
- **Bounded WATER001 refraction correction:** eligible generated CELL water now snapshots opaque scene
  color and runs the recovered projective distortion, inverse scene-fog, body/reflection/specular, and
  final-fog composite. Strict preflight requires one finite visible plane height and effective WATR,
  perspective view, camera above water, authored fog/depth/distortion inputs, scene depth, and a valid
  snapshot. Placed NIF water remains WATER003, and local nonfinite/out-of-range samples fail closed.
  The retail-authored NVCleanWater positive fixture passes 25/25 at native 4x and 25/25 at forced 1x,
  reporting exact `FnvWater001Reconstructed-opaque-snapshot-main-scene-depth-approx-{msaa4x,1x}` routes.
  The unchanged four-cell retail matrix passes 53/53 and remains WATER003 with the pinned
  `mixed-visible-water-types` reason. No D3D12 errors were emitted. Evidence:
  `TestOutput/fnv-completion/fnv-water001-synthetic-4x-20260717/`,
  `TestOutput/fnv-completion/fnv-water001-synthetic-1x-20260717/`, and
  `TestOutput/fnv-completion/fnv-water001-retail-fallback-final-20260717/`.
- Keep this Partial: the available main depth approximates retail's selectively populated refraction
  content mask; planar reflection, multi-WATR visible-cell batching, and an in-engine visual comparison
  remain separate parity work. WATER-08's two-pass noise prepass is already implemented and gated—do not
  reopen it from stale wording.

### 🔶 Lighting/material response is too flat and too high-contrast
- Source: user latest-build GUI pass 2026-07-15 · Shared refs: HDR-04/06/07 and material shader paths.
- Compare the same named meshes with HDR/imagespace disabled and enabled, logging diffuse, normal/TBN,
  parallax, specular mask/power, emissive, and pre/post-grade values. This broad visual item is not closed
  by the ambient-scale fix or by proving any one normal/specular branch exists.
- **Bounded classic-specular correction:** the old decoder required a non-black
  `NiMaterialProperty.SpecularColor`, silently disabling valid FO3/FNV
  `BSShaderPPLightingProperty` specular permutations. Recovered `SLS2047.pso` instead uses
  `NormalMap.a`, gloss, and light color and never reads that material tint. The new policy keys on the
  authored Specular flag plus a usable normal/TBN path. Exact retail gates enable all three flagged
  `CliffVerti_C2.nif` shapes despite their black material color, keep the Prospector main shell disabled
  because its flag is clear, and pass 5/5 focused tests. This fixes one dormant branch only; it does not
  promote the broad row beyond Partial or prove the final highlight strength visually.
- **Bounded terrain-normal correction:** FNV LAND layers now resolve
  `LTEX → TNAM → TXST TX01` for all 16 material slots and blend normal samples with the same weights and
  UVs as diffuse. The shader preserves Bethesda/DirectX green, applies a heightfield TBN, and gates the
  feature to FNV. The retail census covers 5,523 unique worldspace/grid tiles (5,535 CELL records), 81
  LAND-used LTEX records, 57 TX01 paths, and no broken semantic chains; payloads are 33 BC3, 20 BC1,
  3 BC2, one absent, and no BC5 in the base master. The absent `Landscape\BurntGround01_N.dds` uses the
  flat-normal placeholder. Exact implementation, test, and retail A/B evidence is in
  `TestOutput/fnv-completion/fnv-terrain-normal-grass-distance-retail-20260716/evidence.md`.
- **Bounded classic-SunlightDimmer correction:** the exact manager trace copies `hdrData[11]` into the
  scene-light global, and both recovered 3.x and legacy lighting-property paths multiply directional RGB
  only under `bHDR && !bInterior`. Ambient, placed/point, emissive, sky/billboard, SDR, and interior
  consumers bypass it. The viewer now applies that same guard after the authored light-property dimmer
  and fade rather than treating the value as a display exposure. In the active retail Wasteland chain,
  WRLD INAM selects `NVDefaultExterior` (`1.1`) and noon `NVWastelandClear` selects
  `NVWastelandIS` (`×1.1`), giving 1.21. The fixed-scene scenario passes 3/3 captures and 50/50
  assertions with resolved/effective scales `1.21/1.21`, `1/1`, and `1.3/1` for HDR+imagespace,
  imagespace-off, and HDR-off respectively; deterministic captures use `AdaptFactor=1`. Evidence:
  `TestOutput/fnv-completion/fnv-sunlight-dimmer-retail-20260716/evidence.md`.
- Recovered `SLS1003/1004` do **not** support multiplying every no-lighting shape by active imagespace
  `EmissiveMult`. The exact MemDebug census finds 55 `pImageSpaceManager` references and confines the shader
  consumer to `Lighting30Shader::SetupGeometryConstants_Emittance`: while HDR is active, `hdrData[3]`
  scales NiMaterial emittance/glow-map constants. No NoLighting shader reads it, so the blanket fullbright
  multiplier is removed. `NifLighting30EmissionPolicy` and the D3D12 route now implement that scoped
  Lighting30 lit-emittance/glow consumer: the Prospector gate changes 4,521 pixels at `EmissiveMult`
  0→16, while the 18-layer `NVSandStorm` NoLighting control remains pixel-identical (AE=0). Evidence:
  `TestOutput/fnv-completion/fnv-lighting30-gpu-20260716/evidence.md`. Separately, recovered `SLS1009`
  samples normal-map RGB without a green-channel flip.
  The live reference, skinned, and software paths now preserve authored green, matching the existing
  export contract that flips Bethesda DirectX normals only when converting them to glTF/OpenGL. An
  asymmetric recovered-equation fixture pins the direction (`N·L` 0.59 authored versus -0.01 flipped),
  and both embedded DirectX shaders are source- and compile-gated.
- **Bounded classic specular-LOD correction:** FNV now uses the exact configured `500/300` default
  envelope and `fLODAdjust=1` over authored sphere-surface distance. Serialized NiBounds survive
  transform/decode/cache v56 with a deterministic vertex fallback; instanced draws evaluate per
  placement in the VS, blended draws carry the same CPU result in the existing PerDraw ABI, and only
  the direct Sun specular term consumes the fade. The PC-final `Fallout - Meshes.bsa` census covers
  33,454 specular properties across 10,139 meshes and finds zero retail STINGER cases. Equation,
  bounds, ABI, cache, shader-scope, and focused validation evidence is in
  `docs/fnv_specular_lod_engine_parity.md`.
- **Classic basic diffuse-bump audit correction:** strict BS34 `BSShaderPPLightingProperty` materials
  with diffuse, normal, UV, and usable tangent data retain an audit-only classification for the
  recovered SLS1009/SLS1013 PS1 family. Shader-package numbers are stage-local: PS 1010 is the fog permutation,
  while PS 1013 and VS 1012 are the vertex-color variants. Both packed operands are unpacked to signed
  space; the raw, unsaturated `dp3` feeds `Ambient + dot * PSLightColor`. SLS1009 returns
  `BaseMap * shade`; SLS1013 returns `BaseMap * vertexRgb * shade`. Vertex alpha is not an input to
  that family. Specular, environment, parallax/POM, glow, emittance, FaceGen/hair, particles,
  SpeedTree, refraction, decals, LOD, skinned, and malformed-basis families fail closed.
  Transformed N/T/B data now preserves authored vector magnitude rather than normalizing it, and the
  mode survives decoded-mesh cache v60. A complete PC-final `Fallout - Meshes.bsa` census parsed all
  14,881 NIFs with zero errors and found 4,696 eligible submeshes: 538 SLS1009 and 4,158 SLS1013 across
  1,772 assets. All are BS34 materials, which structurally omit per-material Ambient/Diffuse RGB; all
  eligible MaterialAlpha values are 1.0. The v60 transform audit has zero rows above `1e-5` raw-vs-baked
  basis-length error (maximum `2.3841858e-7`).
  **2026-07-17 correction:** MemDebug places pass IDs 700/701 inside its explicit unused-pass range.
  `GetRenderPasses` chooses the PS1 builder only at shader tier 1, while the captured PC retail run reports
  `BSSM_SV_2_A`, PS 3.0, and 3.0 Lighting. Runtime activation is therefore disabled; the prior Primm
  draw counts and 112/112 matrix are superseded as shipped-tier parity evidence. The fixture now requires
  zero SLS1009/SLS1013 submissions and observable `active-shader-tier-unrecovered` fallback. The legacy
  SLS1001 point pass uses separable XY/Z attenuation-map samples, but it is unused too; active retail
  selection goes through ADT, grouped DiffusePt2/3, and eligible 3X-lighting families whose full contract
  is not yet recovered.
- **2026-09-05 literal-ad base-lighting follow-up:** the active pass-193 ADT route now admits the
  ordinary material subset's authored GREATER cutouts, while preserving its fog/projected-shadow,
  local-light, blend, alpha/controller and classifier restrictions. It does not activate the dormant
  PS1 family above. Installed fixtures pin Atomic Wrangler REFR `0x00177F9B`, block 16 / `BB04:13`,
  MODS index 1 / TXST `0x0016A885`, effective diffuse/normal maps and threshold 90/function 4;
  Primm's measured eligible set is now blocks 15/21/25. A current same-binary h09/day0/t0 four-arm
  native matrix proves exact-target direct submission and runtime flags 16→3088, unchanged authored
  alpha constants, all 106 shipped shaders without runtime compile, and raw-clean settled scope.
  Both modes repeat byte-identically. The pre-registered sign-interior region changes 52,261 pixels
  with normalized RGB RMSE 0.00908421; sky/ground controls are unchanged. Independent native reviews
  preserve the artwork/relief/frame/support but cannot rank the subtle difference as a retail win.
  The local gate passes 537 tests, retains only the 102-warning test baseline, and builds Windows
  with 0 warnings/errors. [Evidence and renders](../../TestOutput/current-goal/05-fo3-fnv-sky-ads/advertisement-alpha-eligibility-20260905/README.md).
  Keep default-state lighting unaccepted: SLS2000 fog uses a per-vertex forward-clip interpolator,
  not the current per-pixel world-distance fog, and its exact FNV constant upload remains unproven.
- **2026-09-06 finite-fog follow-up:** the retained PC writer now joins end/span/power packing to
  the projected vertex-fog consumer. An isolated [1,501-case/analyzer/107-shader gate](../../TestOutput/current-goal/validation/fnv-finite-fog-20260906/gate-01/README.md)
  passes with zero skips or owned diagnostics, unchanged compiled SKIN shaders and eight joined
  generic shader interfaces. The [first baseline native render](../../TestOutput/current-goal/validation/fnv-finite-fog-20260906/baseline-01-failure.md)
  then exposes an admission defect: NVWastelandClear resolves near −10, far 200000 and power 0.6,
  but the candidate policy and capture validator require nonnegative near. The PC writer supports
  the signed start. The [three-file signed-start successor](../../TestOutput/current-goal/validation/fnv-finite-fog-20260906/gate-02/README.md)
  now passes 1,521 tests with zero skips, CPU/Windows analyzer builds with no owned diagnostics,
  and byte identity of all 107 compiled shaders. The failed wrapper and original frame remain.
  Candidate profiler reuse/analyzer checks now pass, as does the [fresh four-arm baseline](../../TestOutput/current-goal/validation/fnv-finite-fog-20260906/baseline-02.md)
  with exact PNG/BGRA repeats. The [completed eight-image comparison](../../TestOutput/current-goal/validation/fnv-finite-fog-20260906/native-analysis-02/README.md)
  passes exact candidate repeats and whole-frame fog-off preservation. Fog-on changes 129,040 RGB
  pixels (RMSE 0.655590 byte levels), including coherent modest darkening in the sign/frame/pole.
  Registered road/building/sky controls and all alpha are unchanged. The eight regions precede
  candidate capture; whole-frame changes outside them are retained. The [15-file integration](../../TestOutput/current-goal/validation/fnv-finite-fog-20260906/live-integration-01/README.md)
  is now applied to shared source, retaining existing cable-shadow diagnostics. The [integrated producer](../../TestOutput/current-goal/validation/fnv-finite-fog-20260906/integrated-gate-01-recovery/README.md)
  passes 1,525 tests and both analyzer builds after explicit recovery of an input-monitor path error;
  the original failed monitor remains preserved. Profiler reuse passes, and [four fresh native images](../../TestOutput/current-goal/validation/fnv-finite-fog-20260906/native-analysis-integrated-01/README.md)
  match the accepted isolated candidate byte for byte. This closes the bounded integration check.
  Retail projected-shadow texture generation/binding and state-matched retail/user review remain open.
- **2026-09-06 retail acquisition:** the [owned outdoor pilot](../../TestOutput/current-goal/retail-reference-index-20260906/fnv-runtime-02/README.md)
  retains 25 original client images, loads clean-list save #183 and reaches the Atomic Wrangler
  billboard. Source-qualified Sky samples and a numeric-ID console query agree on `000FFC88`;
  world/player/clock queries and unchanged original save/configuration checks are retained.
  Unpaused and console camera FOV samples differ. A [four-image native comparison and original-image overlay](../../TestOutput/current-goal/validation/fnv-finite-fog-20260906/retail-camera-review-01/index.html)
  now support the unpaused 75-degree authored projection through aligned nearby landmarks. Both
  native camera pairs repeat byte for byte; the 55-degree hypothesis enlarges and crops the sign.
  Native brightness and limited far geometry remain visibly different. Shadow/authored-sky settings,
  day/animation/display adaptation and full photometry are not matched. GPU presented-draw identity
  remains unproven. The owned normal-close request ends with `0xC0000005`, recorded
  as an unresolved shutdown failure. No matched-retail or current-user verdict is claimed.
- **2026-09-06 atmosphere discriminator:** the [four-arm authored/procedural sky comparison](../../TestOutput/current-goal/validation/fnv-finite-fog-20260906/retail-authored-sky-review-01/index.html)
  holds the aligned camera and all other capture settings fixed. Both pairs repeat byte-identically;
  the authored arm resolves one atmosphere NIF layer. Its preregistered road region remains entirely
  unchanged, while sign/ground brightness still differs from retail. The separately labeled
  post-capture upper-sky region becomes brighter and its retail RGB RMSE worsens from 30.235 to
  36.355 byte levels. Keep the authored route opt-in. This does not establish the cause of the
  remaining lighting difference or justify tuning HDR constants without matched retail state.
- Keep this broad row Partial: active-tier lighting/pass parity, remaining dimmer consumers, and an
  in-engine visual comparison are separate acceptance work.

### 🟡 FNV cloud velocity/time integration — transition defect corrected; live-engine verdict owed
- Source: user latest-build GUI pass 2026-07-15 · Canonical finding: SKY-02.
- **Current-tree follow-up:** FNV `Clouds::Update` evidence identifies ONAM as an unsigned magnitude and
  applies `0.1 * weatherWindSpeed/255` before time integration. The parser/resolver now preserves that
  contract instead of applying the shared signed-midpoint approximation. A pinned t=0/t=10 retail run
  retains four stable source identities, with two moving layers at 0.003998462 and 0.004998078 UV/s and
  offsets 0.03998462 / 0.049980782 at t=10; 36/36 assertions pass. Evidence:
  `TestOutput/fnv-completion/catalog-fnv-cloud-motion-retail-20260716/`.
- **2026-07-17 correction:** 360 MemDebug and the decrypted PC retail runtime agree that transition motion
  is `0.1 * lerp(ONAMout, ONAMcur, w) * lerp(windOut, windCur, w) * afSecondsPassed`. The viewer was
  blending endpoint products, which is identical only at static endpoints or when one channel is equal.
  The synthetic 0→255 midpoint was therefore 0.05 instead of 0.025 UV/s. The FNV resolver now blends ONAM
  and DATA wind independently before multiplying; static weather remains unchanged. The same executables
  show empty ONAM defaults to byte `0x33`, while a nonempty out-of-range lookup reuses slot zero.
- A PC-final census confirms 63/63 WTHRs carry four-byte ONAM. The real `NVWastelandClear` →
  `NVHooverFinalBattle` midpoint now resolves to 0.008581315 UV/s instead of the old 0.009196463 (7.17%
  fast). Focused synthetic tests pass 25/25 and opt-in `FnvCloudMotionRetailTests` passes 1/1. The earlier
  36/36 profiler artifact remains useful same-process integration evidence, not an independent engine
  oracle. Evidence: `TestOutput/fnv-completion/fnv-cloud-motion-transition-retail-20260717/evidence.md`.
  Keep the row at Verify only for a live GUI-versus-engine motion comparison; unlike-texture weather
  transitions remain SKY-15 work.
- USER 2026-08-11: 'Fixed?' — tentative, keep on the list.

### 🟡 Havok-driven NIFs use bounded physics-lite sway; interactive visual verification owed
- Source: user report 2026-07-14 (animation session wrap-up)
- Evidence: the NIF animation pipeline (`ffde4a36` and kin) plays KEYFRAME data — TES3 per-node
  NiKeyframeController graphs and NiControllerManager idle sequences. FNV's dangly props (a couple
  of the Prospector Saloon's signs, hanging lamps, some corpses/chains) carry NO keyframe tracks:
  in-engine they swing because their bhkRigidBodies hang on bhkHingeConstraint/bhkLimitedHinge/
  ragdoll constraints and the Havok sim moves them. Our viewer draws their authored rest pose,
  motionless.
- Scope remains intentionally physics-lite rather than a full Havok integration: constrained rigid bodies
  receive a deterministic, authored-limit-safe ambient sway through the existing per-instance transform
  upload path.
- Note: distinguish from the NiControllerManager signs already handled (idle-named sequences play);
  a sign is physics-driven exactly when its manager/sequence set is absent but a hinge constraint
  links its swinging subtree to the fixture.
- **Current-tree integration:** the FO3/FNV Havok 660 parser decodes hinge, limited-hinge, and ragdoll
  ownership, pivots/axes, and angular limits. The mesh cache retains the constrained visual subtree map,
  and instance-ring uploads apply sway to those sources only, including blended/reused/shadow draws;
  disabling Animations returns the authored rest pose. Exact retail tests pin the office-light limited
  hinge and ragdoll ownership, while the Goodsprings saloon sign proves ordinary transform animation stays
  on its existing keyframe path. Focused gates pass 25/25; interactive amplitude/taste remains Verify.
- USER 2026-08-11: 'Not started? No noticable difference.' — sway is landing but not perceptible in the
  GUI; amplitude/visibility needs a look before this can close.

### 🔶 Effects need work — unresolved origins/intersections remain; `SandDust02` direct and placed contracts pass
- Source: part9.txt + latest-build GUI pass 2026-07-15 · Shared-ref: `shared-effects-foliage`
- **Progress 2026-07-11 (`b8fe0fc0`):** added a per-effect origin diagnostic (`FALLOUT_VIEWER_NIF_DROP_DIAG=1`
  logs each system's resolved placement) + fixed the volume-emitter frame (was correct only for direct-child
  emitter objects; now re-derived from the scene-graph walk). Diagnostic findings: `SandDust02` spawns near
  origin (correct); `HDWaterJet01` = two jets at large AUTHORED offsets (Hoover Dam spillways, not a bug in
  isolation); `FXDustWhirlWind01` tornado at (-1115,49,-227) mesh emitter; `FXMistLow01` = a single mesh (NO
  particle system) so its placement is mesh/billboard, not particle.
- What's left outside `SandDust02`: per-effect origin, soft-intersection, and visual-overdraw acceptance
  for `FXMistLow01Long`, `FXSmokeMed01`, `HDWaterJet01`, and the broader placed set. The former fixed
  `BuildBillboardWorld -π/2`
  residual is now a winding-derived authored-front-axis correction, pinned by synthetic windings and
  the retail direct-NIF fixture; its in-world visual result remains 🟡 Verify. Additive-fog attenuation
  has landed separately below and is no longer a deferred implementation item.
- **`SandDust02` final bounded audit 2026-07-17:** the earlier aggregate GPU gate proved that the three
  tracks were parsed, but not that all three targets contributed. Retail `sStorm03:0` and `sStorm04:0`
  initialize their `NiMaterialProperty` alpha to zero, while the viewer multiplied that zero by the
  controller sample; only `ParticleCloud` could make the old t=2.3333 image differ. Recovered FNV
  `NiAlphaController::Update` (`0x82DCB390`) instead writes the interpolator result directly to target
  `+0x3C` and increments revision `+0x44`. The D3D12 draw path now uses replacement semantics, and the
  retail structural gate pins effective t=2.3333 alpha separately as `sStorm03=0.5`, `sStorm04=0.25`,
  and `PCloud01=0.05`, all with authored `SRC_ALPHA / INV_SRC_ALPHA`.
- `PCloud01`'s `BSPSysSimpleColorModifier` now evaluates RGB and alpha independently. Retail RGB moves
  Color0→Color1 over 0.2→0.4 and Color1→Color2 over 0.6→0.8; alpha uses FadeIn 0.1 / FadeOut 0.9 with
  endpoints `0/1/0`. For this exact asset the superseded `Color1.W * FadeEnvelope` is accidentally
  alpha-equivalent (maximum dense-sweep difference one float32 ULP), so the correction is **not** a
  lower-opacity change. The prior path skipped both RGB windows and did not explicitly retain the
  attached `BSShaderNoLightingProperty`; the current t=2.3333 frame is consequently brighter, not
  dimmer, while remaining independent of scene lighting and the rejected blanket IMGS
  `EmissiveMult` multiply. The aggregate image cannot apportion the brightness delta between the RGB
  and lighting-policy corrections; blend factors are unchanged.
- The exact current-binary direct gate leaves t=0 neutral, changes 63,340 pixels at t=2.3333 with three
  controller draws in `[0.05,0.5]`, and isolates PCloud at t=5.3333. The full placed census finds one
  `FXDust02` base and eight WastelandNV references: all Authored On, scale 1, with no XESP/enable parent,
  duplicate cell membership, exact-position pair, or overlapping 298-unit bounds. The nearest pair is
  2,203.11 units apart. At the isolated Goodsprings reference, Authored versus forced Off changes exactly
  one visible reference and three blended/controller-bound submesh draws; 98.97% of changed pixels fall
  in the dust-puff ROI. Placement multiplicity and activation/fan-out are therefore exonerated.
- Evidence:
  `TestOutput/fnv-completion/sanddust-alpha-retail-20260716/replace-semantics-audit.md`,
  `TestOutput/fnv-completion/fnv-sanddust-current-gpu-20260717/evidence.md`, and
  `TestOutput/fnv-completion/fnv-sanddust-placed-audit-20260717/evidence.md`. Do **not** mark perceived
  opacity fixed: a matched current-GUI versus retail view of the isolated puff remains the only open
  `SandDust02` item; live-particle opt-in behavior was intentionally outside the placed capture.
  The separate Hoover audit exonerates current authored-state and aggregate performance: no battle effect
  draws or particle owners reach the 4-cell capture, and reference GPU time is 2.53 ms median. A stronger
  per-effect attribution scenario remains optional instrumentation, not evidence of a renderer defect.
- **Soft-particle foundation:** the normal D3D12 scene now defaults to supported 4x MSAA, exposes the
  typeless depth buffer as an `R32_FLOAT Texture2DMS` SRV, and samples it in deferred blended effects with
  blend-neutral fade targets. Policy/math/shader tests cover the two named FNV mist/dust paths; an actual
  in-world geometry intersection and the broader effect set still require GUI verification.
- **Layered-dust premise refuted:** the named retail storm NIFs are standard `SRC_ALPHA / INV_SRC_ALPHA`,
  not multiplicative. Direct GPU controls show the 18-layer `NVSandStorm.NIF` dims a gray backdrop, while
  pale `NVLimestoneDustStormHalfViz.NIF` can brighten gray and dim white; true multiplicative bedding
  controls remain correct. Evidence: `TestOutput/fnv-completion/layered-dust-retail-20260716/evidence.md`.
  The exact `pImageSpaceManager` census finds no NoLighting consumer: `EmissiveMult` is read only by the
  HDR Lighting30 material-emittance/glow setup. The unsupported blanket unlit multiply is therefore removed.
  Exact ESM/script linkage further shows that `HVDustStorm` is not a climate/region weather: four event
  scripts select it only at `GameHour > 21 || GameHour < 6`, enable the ten initially-disabled
  `HVSandStormNight01REF`..`10REF` placements, and play `NVSandStormNight.NIF`; daytime restores clear
  weather and disables them. The exact night asset dims the weather's Night ambient in the direct GPU
  gate. Remaining acceptance is a scripted 23:00 GUI ROI/Bloom/overdraw comparison, plus a separate
  HalfViz haze taste check—not a forced multiplicative reclassification.

### 🔶 Landscape less lit than meshes ~9AM–1PM — terrain-normal path landed; matched visual remains
- Source: part9.txt · Shared-ref: `shared-sky-lighting`
- Evidence: terrain/mesh ambient is unified, and FNV terrain now consumes the complete 16-slot
  `LTEX → TNAM → TXST TX01` normal chain with shared diffuse weights/UVs and a heightfield TBN. Focused,
  neighboring, full-suite, and exact retail A/B gates pass; see
  `TestOutput/fnv-completion/fnv-terrain-normal-grass-distance-retail-20260716/evidence.md`.
- What's left: compare the same high-sun pose against the retail engine and reconcile any remaining
  terrain-vs-mesh brightness through the broad HDR/material row; the implementation gate alone does not
  close the reported visual mismatch.

### 🔶 Moon/day plumbing fixed; complete sun/moon path profile REOPENED as SKY-08
- User 2026-07-13: "Moon is not affected by the day slider. It should change phases, possibly position"
  + "sun and moon don't follow the same paths as in-engine".
- **Moon**: FNV's engine moon is "Masser" and Textures2.bsa ships the FULL 8-phase masser_* set — our
  profile used the unreferenced legacy skymoonfull.dds, so PhaseTextureOrFull always drew the full disc.
  Now: masser phase set with the engine's FULL-first cycle anchor (day 0 = full; new at phase 4, skipped —
  masser_new is a black stub), orbit from the decompiled Moon ctor constants (speed 0.25×60°/h = exact
  24h period, inclination 35° → culmination ≈55°). Day slider now visibly phases the moon (day-sweep
  verified: TestOutput/verify-2026-07-13/session-i/i4-crops.png). NOTE engine-true: FNV Masser has NO
  day-to-day position drift — the day slider changes phase only.
- **Sun**: routed through the engine triangle wave with the FNV ESM GMSTs (fSunXExtreme=800,
  fSunYExtreme=−100 → noon apex ≈83°, slightly south) — supersedes the fitted 50° arc. Expect visibly
  higher noon sun + shorter midday shadows; re-examine the midday terrain-vs-mesh item under it. The
  billboard now preserves the recovered raw path separately from lighting and projects the shipped
  750/800 base/glare quads by raw path length. Retail NAM0 RGBX fourth bytes are commonly zero and are
  retained for evidence, but no longer make the sun/stars/moons disappear.
- **2026-09-03 FNV pass-order/blend correction:** the recovered retail route submits atmosphere/stars,
  then the sun base with source-alpha/inverse-source-alpha blending, then clouds, then source-alpha/one
  glare. The former viewer route put both sun layers after clouds and made both additive. A fixed hour-9
  production capture is 100% settled with no pending streaming, loads all 101 shipped DXBC permutations
  without runtime HLSL compilation, and visibly restores a distinct disc and cloud detail through the
  formerly blown-out center. Focused implementation tests pass 27/27 and the combined option/fog/sky/
  shader-pack gate passes 84/84. Evidence and retail/before/after sheets:
  `TestOutput/current-goal/05-fo3-fnv-sky-ads/sun-pass-order-fix-20260903/`. This closes the identified
  pass defect only: the supplied retail screenshot does not establish an exact matching state, current
  exposure/color still differs, and FO3 controls plus sunrise/sunset acceptance remain open.
- **2026-09-03 full-cycle replay and HDR correction:** the production `fnv-celestial` scenario passes
  170/170 assertions across nine 1920x1080 captures and loads the 101-permutation shipped DXBC pack
  without runtime source compilation. Night phase/wrap, sunrise, sun/cloud staging, and sunset remain
  coherent after the pass correction. Morning/noon/afternoon output P95 is 238/251/229, but this does
  **not** prove overexposure: the camera is nearly all sky, the percentile is dominated by authored
  bright-cloud coverage/phase, and available retail sky references reach P95 230/P99 253. A fresh
  oracle audit finds the current HDR/adaptation, blur/bloom, imagespace constants, and sky exclusion of
  SunlightScale consistent with retained FNV shaders. The exact source-proven mismatch is instead that
  retail initializes authored `Atmosphere.nif` while the viewer defaults to procedural atmosphere.
  The requested fixed-state `FALLOUT_VIEWER_AUTHORED_SKY=0/1` discriminator is now complete. Both
  1.25-cell runs are raw-clean and symmetric (30 cells, 13,337 candidates, 21 instances, 67 drawn
  references, 18 submesh draws, and no queued decode/upload/texture/terrain work), and both load the
  same 102 shipped DXBC permutations without source compilation. The authored dome changes nearly the
  whole frame (`0.0774628` normalized RMSE), restores stronger cloud/sky separation, reduces the
  procedural gray-purple wash, and leaves a distinct sun disc visible through the cloud layer. This is
  directionally closer to the available retail daylight shots, but not retail acceptance because none
  matches the camera, weather, hour, animation clock, and display pipeline. Keep the authored path
  opt-in until a matched horizon-oriented retail gate justifies default promotion; do not tune HDR from
  this unmatched comparison. Full evidence, hashes, source oracle, and canonical contact sheet:
  `TestOutput/current-goal/05-fo3-fnv-sky-ads/authored-atmosphere-ab-20260903/`.
- GUI confirm: phase look across the day slider, noon sun height/shadow direction (south side correct?).
- **Current-tree visible-moon gate:** the scenario camera now aims at the recovered 2am moon direction and
  measures a tight moon window. Nine retail captures pass 170/170 assertions; bright-pixel signals order
  full > partial > new as 1,615 > 437 > 1, and day 24 wraps to the day-0 full signal (1,615). Evidence:
  `TestOutput/fnv-completion/catalog-fnv-celestial-retail-tight-roi-20260716/`. This validates visible phase
  selection/wrap, not the full cross-game SKY-08 orbit/shadow/star oracle.
- **Audit boundary:** the phase modulo/texture selection work remains valid (CHECK-03), but the
  recovered FNV rotated-arm orbit, 90-degree initial state, matrix sign, and 55→45 degree disc fade are
  now independently regression-tested; speed/Z-offset/fade GMST overrides are wired. SKY-08 stays
  partial for the shadow/stars mask, Skyrim Sun binary oracle/star-controller/phase-mask work, and the
  FO76 oracle—not because FNV
  still uses the old hand-authored orbit or shared sun-intensity fade.

### 🔶 Moon glow/"halo" too opaque — FIXED 2026-07-11 (`15dbb3da`); OVERTUNED per user 2026-08-11
- Source: part9.txt · Shared-ref: `shared-sky-lighting`
- Fixed: the sky billboard shader raises texel alpha to a glow-suppression exponent (`uCamPos.w`, floored
  at 1) — the disc (alpha~1) is untouched, the low-alpha glow halo is driven toward transparent. Sun
  passes exponent 1 (identity). Moon = 2.2, `FALLOUT_VIEWER_MOON_HALO`-overridable. Verified by paired
  hour-19 before/after crops (`a4-moon-compare.png`). User GUI taste-tune of the exponent owed.
- USER 2026-08-11: 'Fixed. Maybe too much? Doesn't seem to have a halo at all now.' — re-opened as
  OVERTUNED: the 2.2 suppression exponent likely kills the halo entirely; back it toward 1
  (`FALLOUT_VIEWER_MOON_HALO` override exists for tuning).

### 🔶 Effects not affected by fog — FIXED 2026-07-13 (`42561fed`); OVERTUNED per user 2026-08-11
- Source: part9.txt + user 2026-07-13 (Strip night glow washing out the wasteland view) · Shared-ref: `shared-effects-foliage`
- Additive draws (dst blend ONE) now fade ×(1−f) toward BLACK in ApplyFog instead of lerping toward
  the fog color (which ADDED fog-colored light at distance). Flag rides EnvMapState.w → vEnvMap.w on
  both instanced + blended paths. GUI confirm: the Strip glow from the wasteland at night should
  attenuate with distance now (bloom is the remaining polish for its close-up >1 intensity).
- **Bloom foundation LANDED 2026-07-13 (`ade63727`), topology superseded by HDR-05:** the original
  BrightPassBlur plumbing made the close-up >1 glow roll into a soft halo, but its repeated H/V passes
  were not the recovered FNV topology. The current path uses recursive DS16 reduction to 1x1 for ADAPT,
  retains the first quarter-resolution level, and performs exactly one diagonal-row BPBLUR draw. The GUI
  Bloom toggle (`55ac204b`) and `FALLOUT_VIEWER_BLOOM=0` remain the required retail A/B; visual acceptance
  is still open.
- USER 2026-08-11: 'Fixed, though maybe too much? Seems barely noticable now.' — OVERTUNED: the ×(1−f)
  additive fade appears to be attenuating effects far too aggressively; likely the same defect making
  effects 'barely visible' per the `shared-effects-foliage` board's fog-row verdict.

## Remaining — verify in GUI (🟡)

> **Headless sweep 2026-07-01** (`TestOutput/verify-2026-07-01/REVIEW.md`, RTX 4080, post-`fe830cae` build): most of this section verified headless and closed below; items left 🟡 are interactive/temporal or held for the lighting audit.

- 🔶 `BillboardTallNV.NIF` dark at midday — the full-strength ambient correction remains valid, but
  SKY-06 reopens the generic six-band color blend: recovered FNV color selection does not interpolate
  Midnight. Semantic channel-specific SKY-06 selection has landed and is regression-tested; noon
  readability evidence (`fnv-fixed/02-lit12.png`) remains, and the retail time sweep must now verify it.
  See `shared-sky-lighting`. [part9]
  - USER 2026-08-11: 'Semi-fixed. Lighting is still stranged. Maybe because these models swap out
    textures?' — leave open; investigate the texture-swap hypothesis alongside the SKY-06 sweep.
  - Current-goal raw control 2026-09-02: the installed `BillboardTallNV.NIF` renders successfully
    through the production CPU path in four sides with its baked Fancy Lads artwork, metal back,
    lights, and support frame under
    `TestOutput/current-goal/05-fo3-fnv-sky-ads/raw-billboardtallnv-baseline-20260902/`. This proves
    raw mesh/material visibility and identifies the artwork-bearing side.
  - Current-goal placed-reference proof 2026-09-02: the production level viewer now resolves the
    exact Atomic Wrangler `MODS -> TXST` override and visibly renders its cowgirl/bar/casino artwork,
    cracked surface normal, frame, lamps, and support. The accepted centered and right-third frames,
    terminal scope telemetry, exact commands/hashes, and a supplied-retail/current contact sheet are
    under `TestOutput/current-goal/05-fo3-fnv-sky-ads/atomic-wrangler-sky-20260902/`. This closes the
    literal-ad identity/material gate, not the broader lighting row: the current daylight scene is
    brighter/yellower than the user's different-sign retail reference. Fixed-pose hours 18 and 19
    now sit beside the user's two dusk references in
    `retail-dusk-vs-context-h18-h19-contact.png`; hour 19 closely reproduces the lavender sky, peach
    clouds, warm horizon, and dimmed terrain, while hour 18 does not reproduce the separate
    brown-haze state whose retail weather/hour are unknown. The apparent white terrain void is a
    rejected camera diagnostic, not missing streaming: its camera was 50.6875 units below retail
    LAND `0x000DDFB7`, exposing the sky through back-face-culled terrain. All runs loaded 99 shipped
    DXBC permutations with no runtime HLSL compilation. Full ad-lighting acceptance still needs the
    unrecovered projected-shadow permutation; FO3 controls and the broader temporal sky sweep remain open.
- 🔶 Sunset/sunrise band — the 2026-07-11 continuity fix (`5ef99f32`) established that hour 19 lies
  inside FNV's authored 18–20 sunset and fixed the real snap at sunset end by decaying the horizon glow
  through civil twilight, then holding zero in deep night. FNV Midnight is not sampled as a color band.
  The temporal GUI time-lapse remains open. [part8, part9]
  - USER 2026-08-11: 'Semi-fixed. Transition is fine, but doesn't really look like it does in-game.' —
    continuity accepted; in-game appearance parity still open.

---

## By design (⚪)

- ⚠ **REOPENED:** "too dark by day" was previously parked here as engine-faithful flat ambient — now reopened **adversarially** per user (it's genuinely too dark at times). See the adversarial re-audit in `shared-sky-lighting`; the FNV "landscape less lit ~9AM–1PM" item above is part of this.
