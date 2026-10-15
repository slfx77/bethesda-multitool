# Bethesda Multitool — Feedback Backlog (verified 2026-06-29; re-baselined 2026-07-02; counts re-baselined 2026-07-28)

> **CURRENT GOAL — 2026-09-02:** finish the six classic rendering/animation/actor workstreams in
> [`CURRENT_GOAL.md`](CURRENT_GOAL.md): NIF/KF animation; Skyrim parity; FO4 parity including
> procedural powerlines; Oblivion water; literal FNV advertising-sign lighting plus FO3/FNV sky and
> sunrise/sunset; and Oblivion FaceGen/Actors rendering. The index is deliberately thin; owning game,
> shared, and feature boards remain the source of truth.
>
> **DEFERRED, NOT CANCELLED — FO76/Starfield frame budget and parity:** the 60-FPS program is now
> [`feature-viewer-performance.md`](feature-viewer-performance.md). The accepted FO76 baseline is
> 44.5809 FPS (42.29 contended repeat); the incremental batch rebuild has landed, heavy captures remain
> gated on at least 15 GiB free RAM, and Starfield has no accepted settled performance run.

> **NEW BOARD 2026-10-14:** Fallout 3 has its own board, [`game-fallout3.md`](game-fallout3.md) (owner OD-12);
> its rows used to sit on `game-falloutnv.md`. The frozen counts below do not include it.

> **RESTRUCTURED 2026-08-11 — the boards now hold ONLY remaining work.** After the user's gallery
> review (88 verdicts, `verify_checklist_2026_07_28.csv` + `review_gallery_2026_08_10_r2.xlsx`),
> everything resolved moved verbatim to `archive/<board>-resolved.md` (16 files, 1,620 lines) in two
> passes: (1) whole ✅/⚪ `###` rows; (2) `## Done` sections, `## By design` sections, ✅ bullets in
> the verify-in-GUI lists, and `### …(✅)` subsections whose marker sat at the end of the heading.
> Active boards fell 6,340 → 4,643 lines and keep only 🔴/🔶/🟡 rows plus ❌/⚠ do-not-reopen
> sentinels. **There is no "Done" section on any board by design — if you are looking for a landed
> fix, grep `archive/`.**
>
> **EASIEST-FIRST PASS 2026-08-13:** archived the stale FO3/FNV command-table wiring row and stale
> crash row; landed/archived Layers→Overlays organization, collision labels, draw-distance tooltip,
> projection backdrop/hint, and the already-2-second toast; surfaced TES3 multiline SCTX; classified
> FLOR; wired four EsmAnalyzer commands; removed the unused D3D11 binding; corrected the stale
> Michelle-barter assertion to honor the engine-extracted `ShowBarterMenu` / `sbm` identity; corrected false
> D3D11/CI/README comments; made the nominal Release solution actually build the app/tools in Release;
> added both omitted auxiliary test suites to CI; landed the first tiled-export working-set fix, its
> UI-thread CPU follow-up, and a conservative known-cell-footprint repair; refreshed the reviewed Skyrim
> schema to 124 records / zero source-parser failures with nine `wbFromVersion` gates, recovered `SMQN`
> and `MOVT`, and pinned its v27/v28 movement alignment; lowered the sole TES5 `wbBelowVersion`
> wrapper into an exclusive v35 `SNDR.FNAM` ceiling with v34/v35/null/known-zero decode coverage; and
> lowered Skyrim's direct literal `ECZN.DATA` form-version decider into exact `<34` / `>=34` arms,
> with 8/12-byte layout checks and raw fallback for unknown or contradictory version evidence; and
> preserved authored-NONCOLLIDABLE
> provenance through collision cache v73. The tiled settle loop now avoids intermediate GPU/CPU
> readbacks; 3D tiled output now traverses rows serpentine and overlaps one bounded background PNG save
> with the next tile's rendering. The 2D tiled path now reuses that traversal while preserving physical
> filenames/bounds and historical row-major manifest order, but remains synchronous. Its shared pre-picker
> plan now rejects overflowing/unrepresentable spans, tile products, float world edges, and the large-coordinate
> cancellation that endpoint-only checks missed in the current float transform. Explicit Tiled output keeps its
> tile+manifest contract even for one tile. A path-only picker preserves an existing target until publication;
> reruns invalidate only a marker/strict-legacy companion proven to belong to the exporter, and reject selecting
> one of its child tiles. Each PNG and final manifest use same-directory atomic replacement, while per-tile Win2D
> inputs are disposed across construction/overlay/save failures. Cancel or encode failure preserves prior/successful
> PNGs without falsely blessing a mixed tile set. The performance effects remain
> runtime-A/B hypotheses; serpentine changes only row-boundary adjacency. Projection
> export no longer resets the live SpeedTree wind rig, and Oblivion blended grass
> now has an instanced route (measured performance verdict still owed). The latest partial slices add
> evidence-bounded P-key console commands from Morrowind through FO4 (including classic Oblivion's
> retail-extracted COC/COW/SetPos/SetAngle signatures), per-axis DPI metrics for the analytic collision/export lines,
> and per-cascade sun-shadow submission telemetry; full-pose/runtime A/B, the fixed-function overlays,
> and the shadow behavior verdict remain active. Dependent settings now grey their requested children
> without destroying latent values, with shortcut guards; the same parent/category policy now reaches
> live picking and selection outlines, profiler capture + telemetry, HUD counters, walk collision, and
> the collision overlay. GUI confirmation and the deliberately terrain-independent grounding policy
> remain active. The Inspection panel now also exposes session-only `Authored / Shown / Hidden`
> previews for selected supported mesh/LIGH placements, with a scene-wide recovery action. The same
> per-reference state now reaches placed-light emission, discovered embedded-NIF water publication, and
> stationary-shadow identity (including load generation and post-reculled Z extent) as well as pixels,
> picking, and collision. Cold-load NIF-water discovery while Meshes starts hidden, behavioral host-transition
> coverage, isolate/blink, and live GUI confirmation remain active. A classic FO3/FNV IMGS writer audit also replaced the lossy split emission with a
> packed-DNAM path that retains all semantic fields and endian-normalized post-body words. An adversarial
> pass rejected its first, self-confirming mask-offset assumption and pinned the corrected terminal lane
> against paired PC/official-Xbox records. FO3/FNV GUI HDR-off now selects a standalone clamp-before-grade
> cinematic pass after base IMGS + weather IMAD resolution, without exposure/adaptation/bloom or HDR-only
> scene multipliers. Its adversarial follow-up preserved every advertised diagnostic operator override,
> fixed the omitted grass-dimmer neutralization for “Imagespace: None,” and corrected the UI/capture claims;
> screen Fade, classic BlurShader Bloom, and live GUI A/B remain open. The latest recorded pre-2026-08-14
> full run passed 7,608 / 175 expected skips / 0 fail (7,783 total); it is a dated snapshot, not the
> current test inventory. The hash-pinned Fallout 76
> MiscClient gate separately passes 7,194/7,194 PEX parse/decompile, and the product command reports
> zero failures and zero unstructured branches. The HDR
> policy/reference/source evidence passes 92/92,
> the export traversal/pipeline evidence set passes 26/26, and the cross-surface
> visibility/water contracts pass 60/60 (the earlier evidence
> set remains 83/83); auxiliary suites remain 28/28 + 65/65 and real shader compilation 15/15;
> the analyzer-enabled solution build has 0 errors and no source-analyzer warnings; two pre-existing
> companion-app MSB3277 WebView2/WinUI dependency-resolution warnings remain. One
> earlier full run had one non-reproduced failure whose verbose runner output did not retain the test name;
> it was followed by three green full runs and is not counted as proof of a clean run. Counts below were
> not recomputed for this small pass.
>
> Post-cleanup census (### rows): oblivion 25 · falloutnv 14 · sky-lighting 14 · effects-foliage 13 ·
> 3d-viewer-ui 13 · fallout4 13 · collision-walk 10 · water 9 · skyrim 8 · morrowind 5 · infra 6 ·
> 2d-viewer 5 · fo76 1 · features 10 (+ `fnv_backlog_validation.md`, a validation ledger, untouched).
> Deliberate keeps: three `## By design` sections survive on falloutnv / water / sky-lighting because
> each contains a **⚠ REOPENED** item — by-design that the user reopened, i.e. active work under a
> stale heading. The stale `feature-command-tables.md` `✅/🔶` wiring row was archived 2026-08-13
> after current code and 12 focused tests proved that no FO3/FNV wiring remained. Its later FO3 data
> residual is now also archived: a hash-pinned retail extractor supplies the exact 237-callback map instead
> of projecting FNV commands into FO3 CTDA space. The AVIF/new-WRLD reservation-liveness row was also
> archived after two byte-deterministic current-tree corpus passes preserved all affected v150 allocator
> boundaries and passed structural/reference validation; this is not a whole-output parity claim.
> Counts below this line predate the cleanup.

> **Updated 2026-07-28 — post-restructure path + provenance audit (all 18 boards + all 26 notes).**
> The 2026-07-27 architecture pass (`c58e057f`…`9f80a1c7`, 17 commits; ledger
> `docs/research/architecture_review_2026_07.md`) reorganized the tree: shaders into
> `Gpu/Shaders/{Grass,Include,Overlay,Post,Reference,Sky,Sprite,Terrain,Water}/`
> (`water.frag.hlsl` SPLIT per-game; `reference_grass_tes4.*` RENAMED
> `Grass/reference_grass_oblivion.*`), `Rendering/Camera/` dissolved into `D3D12/` + topical dirs
> (7 true camera files remain), `Esm/Analysis/` + `Runtime/Readers/Specialized/` split,
> `App/Controls/{WorldView3D,WorldMap}/` + `App/Tabs/SingleFile/` created, EsmAnalyzer commands
> regrouped, tests re-mirrored (550 renames total; per-file map:
> `git diff -M --name-status c58e057f~1..9f80a1c7`).
> **This audit rewrote stale paths in place across every board and note**, corrected stale status
> rows (Morrowind doors ✅ `b4d2b2fb`; rotate glyphs ✅ `f501fca7`; Havok label 🔶 with a NEW
> regression — the `3ed104af` Export panel reintroduced "Havok collision" at
> `WorldView3DExportPanel.xaml:89-90`), and re-baselined the counts table below.
> Line-ref caveat: line numbers written before 2026-07-27 refer to pre-restructure revisions —
> files moved wholesale so they largely remain valid, EXCEPT refs into the carved/split files
> (`WorldView3DControl.Profiling.cs`, the de-partialed `ReferenceRendererConstants12`, and
> `water.frag.hlsl`, whose refs carry "pre-split" annotations).
> Provenance: pre-07-28 ⚠ uncommitted markers are historical — work dated ≤07-25 landed in
> `3ed104af`; 07-26/27 work landed in `23adba72`…`9f80a1c7` (this supersedes the next block's
> "only the A2C routing is uncommitted" line — that landed too, then the A2C reroute was REVERTED
> 2026-07-26 by user decision; grass NIFs are soft-card by design).
> The architecture ledger's own §5 open items (Starfield schema cliff; dialogue-contract
> extraction; skin.*-onto-.hlsli port; deferred Handlers/Models/tests-Plugin splits; 29 non-generated
> source files >1,000 LOC) and §6 verification debt (1 pre-existing RUN_BUCKET_B failure with a
> decision owed: FnvTerrainNormalMap census pin 5,523→6,022; GUI verifies owed: FNV+Skyrim tonemap,
> per-game water smoke, grass A/B via
> `FALLOUT_VIEWER_PER_GAME_GRASS_SHADER=0`) are first-class backlog input not yet folded into the
> stream files. §5's profile-threshold rule is not queued work. The concrete `wbFromVersion` loss and
> TES5's sole `wbBelowVersion` wrapper are fixed in generator/runtime transport and reviewed FO4 +
> Skyrim generated output. Skyrim Worldspace
> Bounds has signature-level `NAM0`/`NAM9` recovery, not full field modeling: the inner `IsSF1`
> conditionals stay raw. Skyrim's `IsSSE` wrapper is edition-keyed; its nested `wbFromVersion(43)`
> cannot safely lower to a form-version gate while LE and SE share one identity, so raw preservation
> is intentional. Other-game regeneration and write-side selection remain active. Historical
> update blocks below refer to the previous frozen 2026-07-02 table; the table itself is now
> re-baselined 2026-07-28.

> **⚠ Updated 2026-07-25/26 — user feedback batch (8 rounds) + COMMIT-STATUS CORRECTION.**
> **Read this first before triaging anything below.** `3ed104af` ("feat: schema-driven hybrid
> endianness, water/grass rendering fixes, 3D export tab") **committed the entire Oblivion GUI round,
> the export overhaul, and the FNV water/collision batch.** Every row in this backlog still marked
> "⚠ uncommitted" for that work is stale — those items are **GUI-verdict owed, not implementation
> owed**. At that point, the only work still uncommitted was the TES4 grass→A2C cutout routing
> (`ReferenceRenderer12.IsGrassCutout`); it later landed and was reverted by user decision (see the
> 2026-07-28 provenance note above).
>
> Of the ~40 items in the user's 2026-07-25 batch (Oblivion 1+2, New Vegas 1-4, General), ~26 are
> already implemented and awaiting verdicts. **Twelve new rows were added 2026-07-25/26:**
> - `shared-3d-viewer-ui` — the historical **A2C fractional-alpha / `Premultiplied` swapchain**
>   discriminator is no longer work: `AlphaMode.Ignore` closed that mechanism. It does not explain the
>   remaining grass or fixed-function overlay residuals; overlay colour on HDR monitors (🟡, needs user
>   monitor data — there is NO HDR/wide-gamut code path); settings-panel restructure (Projection →
>   Camera, Lighting → Lights/Time/Weather/Post-processing); Layers → "Overlays" + Visibility
>   subsections; dependent-disable cascades; P-key in-game teleport command; tiled-export perf
>   (root-caused: the per-tile cover cylinder is inflated by the whole worldspace Z span).
> - `shared-2d-viewer` — **REOPENED** (was Complete): 2D exporter → tab; FNV/FO3 markers at 55% size
>   (regression from `a1df7043`, archive DDS padding, not the metrics unification).
> - `shared-collision-walk` — authored-Havok-only vegetation policy now reaches the cache boundary and
>   authored-NONCOLLIDABLE provenance survives persistent caching; bounded collision-LRU
>   rehydration/terminal-failure state and visibility-toggle enforcement are implemented. Windows
>   forced-eviction/retail walk validation and material-variant cache identity remain.
> - `shared-effects-foliage` — the old claim that FNV reproduces neither the GRASS2000 per-instance
>   dimmer nor N·L is stale: the viewer now carries a baked dimmer and LAND-normal lighting through
>   `FnvGrassLighting` and the FNV grass shader. GUI brightness, exact retail RNG/tint/timer recovery,
>   and the shadow-policy mismatch remain; FLOR classification landed, while ACTI-flora is a product decision.
> - `shared-sky-lighting` — **HDR-09 bounded current-grade fix landed; GUI/runtime A/B owed.** FO3/FNV
>   GUI HDR-off now switches to a standalone cinematic-only composite after full IMGS/weather-IMAD
>   resolution, with no exposure/adaptation/bloom/emissive scaling. Screen Fade, classic BlurShader
>   Bloom/parallel parameters, and live FO3/FNV acceptance remain open; Oblivion is exempt.
> - `game-oblivion` — the arenaspectator row is **rewritten**: the user meant DEFORMATION, not missing
>   shapes. We skin TES4 meshes from the NIF's internal bone STUBS (measured 97.6-unit vertex
>   displacement, 280 bad edges) while the real bind pose is in the external `skeleton.nif` (measured
>   0.00 displacement). FNV controls show zero distortion, so it is TES4-specific.
>
> Two engine claims in this batch were adversarially framed and are decompile-grounded: HDR-09 and the
> TES4 skinning root cause. Memory: `user_feedback_triage_2026_07_25`,
> `walk_collision_trees_only_policy`.

> **Updated 2026-07-18 — bounded Skyrim current-tree batch:** Skyrim-specific filename-only `*LOD.nif`
> classification no longer hides `WRCastleMainBuilding01LOD`; `BSLightingShaderProperty.Double_Sided`
> now reaches runtime/export/cache paths for `PineShrub02` and 23/26 sampled grass NIFs; the retail grass
> envelope hard-ends at 4,500 units; modern billboard modes, full 3D facing, uniform scale, and camera-
> forward propagation restore structured fire cards; BSEffect base alpha now composes with material alpha
> for the named snow planes; and fudged particle-atlas windows no longer reject placed campfire/forge
> effects. Skyrim WTHR sunlight/sky scales now feed default GammaACES and its six-face DALC cube uploads
> by default. Four fixed-hour SkyrimClear captures materially improve the prior flat cyan/green atmosphere;
> authored cool fog still dominates the distant snowy viewpoint, so in-game visual acceptance remains
> 🟡 rather than Done. Focused tests and both cross-platform/Windows profiler builds pass. Frozen counts
> below remain historical and were not recalculated.
>
> **Updated 2026-07-16 — bounded FNV current-tree batch:** retail D3D12 gates now pass for the
> `NVGreenGrass01/02/03` texture/cutout correction, while `SandDust02` now has exact per-target
> material-alpha replacement semantics and a corrected current-tree D3D12 composite; only its placed
> clock/overlap GUI verdict remains. The exact
> WATER003 RT-free Potomac night ROI, bounded Prospector neon Bloom, recovered cloud velocity/time
> integration, and visible moon-phase ordering/wrap. Runtime- and retail-census-backed camera-grid
> CELL XCIM / WRLD INAM selection (the base master contains no adjacent exterior different-IMGS boundary),
> selected-instance Authored/On/Off state (including the exact Hoover XESP chain), continuous horizontal
> walk collision, effect-only OBND exclusion, 4x-depth soft particles, shared checkerboard terrain/grass
> topology, and the physics-lite renderer hook also landed. An exact 55-xref engine census confines IMGS
> `EmissiveMult` to Lighting30 material emittance/glow, so the unsupported blanket NoLighting multiply is
> removed. These results move named rows to Verify where noted; grass distance/wind, full water RT parity,
> layered-dust source/Bloom, broad material response beyond the bounded corrections, and placed GUI checks
> remain Partial/Open. Evidence is under `TestOutput/fnv-completion/`.
> A follow-up Hoover census exonerates the current authored-state path: all renderable battle effects are
> disabled, and the fixed four-cell capture has no particle draws or explosion spam. The general walk
> ceiling regression now has a feet-anchored 48-unit placed-ground window; its focused 26-test collision
> matrix and Windows Release build pass, with live staircase/jump acceptance still owed.
>
> **Updated 2026-07-16 — `shared-2d-viewer` closed:** all three Partial rows and all three
> GUI-verification rows are now Done. The closure adds viewport culling for cached terrain/water
> tiles; unified live/hit/hover/export/accessibility marker metrics; and executable top-down gates for
> static-cache behavior, interior ceiling clipping, lighting A/B, and real placed SpeedTree geometry.
> Retail FNV/Oblivion D3D12 runs and settled PNGs are retained under
> `TestOutput/shared-2d-completion/`; the final suite is 5,114 total / 5,034 passed / 80 expected
> asset-or-GPU-gated skips / 0 failed. The frozen 2026-07-02 table below remains historical.
>
> **Updated 2026-07-15 — latest-build GUI regression pass:** The user-visible acceptance ledger is
> [`notes/2026-07-15-latest-build-gui-regression-pass.md`](notes/2026-07-15-latest-build-gui-regression-pass.md).
> It records all 38 observations across Oblivion, FNV, Skyrim LE, FO4, and shared behavior. Latest-GUI
> evidence supersedes synthetic/headless completion claims: affected WATER-01/02/03/06,
> HDR-02/05/07, SKY-02/09/11, FX-11, grass, sun shadows, activation state, collision/walk, and material
> items are **REOPENED/PARTIAL** as named in their owning files. New tasks include TES4 PGRD display,
> AnvilWorld (-45,-8), Ahdarji dialogue coverage, selected-instance enabled state, effect-volume
> collision, Skyrim/FO4 named mesh/material regressions, true always-on-top navmesh, and game/zoom-aware
> marker sizing. Frozen counts below remain historical and were not recalculated.
>
> Two former nonissues are explicitly overturned: TES4's lack of NAVM does not satisfy the requested
> PGRD/pathgrid overlay, and coplanar navmesh depth bias does not satisfy the requested always-on-top
> overlay. Skyrim effect meshes may be engine-unlit, but their final night intensity remains a visual
> parity task. The pre-existing dirty `src/DDXConv` submodule was left untouched; `docs/backlog/` is
> ignored by `.gitignore`, so these backlog corrections do not appear in ordinary `git status` output.
>
> **Bounded current-tree follow-up:** safe fallback for all-zero TES4 HNAM, Oblivion waterfall
> NiPSysData/excludeT parsing plus additive-foam preservation, authored LAND VNML shading, per-speaker
> indexing of shared dialogue topics, post-tonemap/camera-relative collision cages, depth-disabled NAVM
> overlay, and Oblivion zoom-aware marker sizing now have focused code/test evidence. Their owning rows
> remain 🔶 Partial/🟡 Verify until the exact latest-build GUI repros pass; AnvilWorld geometry, TES4
> PGRD ingestion, full Ahdarji coverage, and the broader HDR/waterfall/terrain/dialogue visuals remain open.
>
> **Late bounded follow-up 2026-07-16:** Oblivion phase index 0 is suppressed for both moons, sky-
> geometry scalar masks use max(R,G,B), and TES4/FO3/FNV cloud speeds use unsigned legacy magnitudes
> with the recovered wind-scaled 0.1 contract. FNV walk-mode cold OBND fallback now excludes Effects-
> category/`effects\` paths, covering the two named Havok-free effect NIFs without weakening real
> collision. FO4 GPU texture keys now share the resolver canonicalizer; a pre-fix trace audit measured
> 32 duplicate entries / 66.4 MiB. Current four-cell/no-shadow profiling settles at 2.25–2.70 ms in a
> fixed-pose control but 32.71–46.39 ms in orbit, dominated by 29.71–43.52 ms of reference work. The
> Static profiler did not apply its requested Boston camera, so Boston motion, Sun Shadows, and material
> parity remain Partial/Open rather than accepted.
>
> **Updated 2026-07-14 — Rendering port adversarial audit:** The canonical, cross-game finding
> registry is [`notes/2026-07-14-rendering-port-adversarial-audit.md`](notes/2026-07-14-rendering-port-adversarial-audit.md).
> It reopens objectively mismatched C++/shader → C#/HLSL behavior across HDR/bloom (`HDR-01..08`),
> weather/sky/celestials (`SKY-01..15`), particles/effects (`FX-01..16`), water (`WATER-01..08`),
> and legacy SpeedTree (`SPT-01..08`), while pinning seven confirmed nonissues (`CHECK-01..07`).
> Remediation waves are: parity guardrails → lossless contracts → high-impact exact fixes → remaining
> legacy parity → opt-in architectural replacements → cross-game capture/performance acceptance.
> Prior “done” evidence is retained, but the shared-stream conclusions it overreached are marked
> **REOPENED/PARTIAL**. Counts below remain the frozen 2026-07-02 baseline and were not recalculated.
>
> **Updated 2026-07-15 — adversarial implementation follow-up:** FNV classic HDR now uses the
> recovered recursive DS16→ADAPT chain, one retained-level BPBLUR, fresh-average bloom alpha, and the
> corrected near-black adaptation denominator. Validated FNV DMP layouts retain the runtime `Sky`
> current/outgoing WTHR pair and weight and apply it consistently to the proven atmosphere, wind, DALC,
> celestial-input, and classic weather-IMAD consumers. The separate IMAD clock remains unknown, but
> invariant curve components still apply while genuinely time-varying components fail neutral.
> Celestial presentation now separates raw billboard `SunPos` from FO4's light-only shadow floor,
> projects shipped direct-quad sizes, ignores RGBX padding for visibility, and uses the recovered FO4
> star fade. Missing/zero cloud speed no longer receives invented drift. Equal-texture weather transitions
> now use one blended cloud offset/draw; unlike textures remain **SKY-15** pending their recovered pixel
> equation. These are bounded code/test corrections, not retail visual acceptance: HDR-05/06 and
> SKY-01/02/04/07/08/15 remain at their canonical
> Verify/Partial states. Frozen counts below remain unchanged.
> Current strict-state noon smokes now match the requested FO3 and FNV records, and Oblivion has a
> valid strict-state frame; none is a completed visual sweep. Skyrim exposed geometry/culling failure
> evidence and both revised FO4 cameras remain invalid. FO76 retail assets are installed locally now,
> but the outstanding GUI/capture acceptance has not been run. Exact hashes and retained negative controls
> are recorded in the canonical audit/capture ledger.
>
> **Current-tree final gate — 2026-07-15:** Release `net10.0`, Windows Release application, and Windows
> Release profiler builds succeeded. The full synthetic suite is 5,058 total / 4,978 passed / 80 expected
> asset-dependent skips / 0 failed; the GPU slice is 8 total / 6 passed / 2 expected Bucket-B skips /
> 0 failed; the affected shader matrix is 2/2. Frozen backlog counts below remain unchanged, and retail
> visual sweeps remain open.
>
> **Updated 2026-07-14 — Backlog Program v2:** Skyrim, authored NIF water, the scoped
> picking/collision work, Papyrus, grass, and the named FO76/infra slices have landed. The FO76
> baked-LOD toggle remains explicitly held; GUI confirmations and labeled fidelity follow-ups remain.
>
> **Updated 2026-07-14 (user batch, 17 items, all investigated → 15 notes in `notes/2026-07-14-*`):**
> **General (7 entries):** walk-mode staircase→roof clip (`shared-collision-walk`, CONFIRMED: ground
> ray anchored at eye height + MAX selection); and in `shared-3d-viewer-ui` — settings-panel polish
> trio (expander first-open bounce / lost header glyphs E706/E81E/E890/E809 / no panel surface
> brush), Export-as-third-right-panel-tab (L), rotate-90° buttons need the HUD's dark backing,
> Shift+Drag rotate hint missing (HUD + tooltip), and move+turn camera jitter (race DISPROVED —
> unsmoothed dt vs displacement-quantized rotation beat; dt smoothing first). **Oblivion (9 entries
> in `game-oblivion`):** HDR washout CONFIRMED (FNV desert-filter defaults + WTHR HNAM never parsed
> → neutral-cinematic OblivionHdr path); residual hot pixels (clamp only inside the spec block —
> emissive + matte paths unbounded); BravilWorld terrain seams (authored VNML normals parsed but
> never rendered — per-cell one-sided recompute; VHGT decode verified correct) + BravilWorld water
> missing CONFIRMED (TES4 child worldspaces never inherit water via WNAM, 30/84 worldspaces null,
> Has-Water cell flag ignored); WaterfallFoam01 opaque (SEIsland parallax demotion over-fires on
> additive HILIGHT — gate on dst==7, S); Waterfall02 invisible (NiPSysData measure-walk swallows the
> trailing water NiTriStrips in all three waterfall NIFs); MiscMoth01 wings (renderer exonerated —
> retail DXT1 is authored opaque; in-game oracle decides); weeping-willow dark gradient (topological
> canopy dimmer on hanging fronds — oracle + MakeLeaf decompile) and forsythia elongated branches
> (per-ring bend MAGNITUDE never decompile-verified — both-binary derivation round; pairs with the
> willow item).
>
> **Updated 2026-07-08:** FO4 **cubemap environment mapping landed** (`11663249`, game-fallout4) —
> the "flat/matte metal" root cause; 2,381 of 6,616 BGSMs enable it. Cube DDS parse (incl. BA2-v7
> caps-folded + uncompressed BGRA), TextureCube bindless alias (space2), fo76utils-exact shader term
> masked by `_s.R` / smoothness × `_s.G`. Mesh cache v29, texture cache v4 (full warm re-decode once).
> NEW item logged: FO4 glass (`NukaColaGlass.BGEM`) renders as an untextured white blob. GUI confirm
> owed on the metal/gloss look.

> **Updated 2026-07-06 (Oblivion burn-down, complete):** `game-oblivion` is effectively CLEARED — all
> seven planned workstreams landed + committed + headless-verified: cell-(0,0) (TES4 dummy-cell
> structural classification), interior/LOD rotation (TES4 applies scene-root transforms —
> `NifVersions.IsTes4Era` gate), SEIsland transparency (TES4 parallax apply-mode alpha = height map),
> NifConverter-tab textures (GLB path lacked the NiTexturingProperty fallback + content-flag
> discovery), lava verification (water now renders in `--capture-frame` + `--capture-z` aim), the FULL
> scripting stream (`feature-scripting` Oblivion ✅ at 99.0% SCTX match; `feature-command-tables`
> S1+S2+Oblivion ✅), and the Oblivion water-shader decompile (`shared-water`,
> `WaterShaderVariant.OblivionWater000`). Cross-game bonus: the schema generator's `wbByteColors` was
> 3-byte (should be RGB+pad) — every post-color field in every generated schema was shifted; fixed +
> all seven schemas regenerated. NEW item logged in `shared-sky-lighting`: Oblivion-realm skies
> resolve to pure black at noon. Remaining Oblivion-adjacent: that sky item + the user-verdict
> verifies (trees gallery, plants category).

> **Updated 2026-07-02 (headless verification sweep):** The 2026-06-29→07-01 commit batch (~30 commits: SpeedTree LOD0 rebuild, particle/effect shaders `005018b9`, water profiles `f9de7f97`, moon/twilight `d7969b4f`, per-game ambient `5c9ba76b`, MODS `aaebff7a`, render-origin fold `fe830cae`) was verified headless on an RTX 4080 via BethesdaRendererProfiler — **the "no GPU on the dev box" note below is stale**. Results + gallery: `TestOutput/verify-2026-07-01/REVIEW.md`. Highlights: ~20 items closed (FNV mesh batch, clouds, noon horizon, Skyrim fire-gems, TundraStream water, Oblivion ArchGate/ManiaSm25/LTEX/IC-water, Morrowind VTEX/coast water, FO4 names/CommonwealthClear); **SPT-not-rendering is resolved** (world path decodes+uploads placed .spt; Oblivion trees render upright/textured in both harnesses — user gallery verdict owed per the adversarial mandate); **the "too dark at midday" reopen has a smoking gun** (BillboardTallNV hour sweep: noon darker than unlit, 18h brighter than noon → ambient feed / sun-elevation curve suspect); NV_BarrelPile03 emissive clamp FAIL-confirmed; SEIsland still partially transparent; Skyrim exteriors fog-drowned even on SkyrimClear (new audit input). Lighting-relative verdicts are HELD for the adversarial audit. Session roadmap: `~/.claude/plans/i-m-working-on-a-crispy-lemur.md`.
>
> **Updated 2026-06-29 (part9 expansion):** `part9.txt` grew with a SpeedTree note, two click-through items, new Oblivion meshes/cells, and a batch of new NV items. All merged below — see the new entries in `shared-collision-walk`, `shared-water`, `shared-sky-lighting`, `shared-effects-foliage`, `shared-infra`, `game-oblivion`, `game-falloutnv`. Notable: the part9 "missing cell (0,0)" report (Toddland/SETheFringe) is a **separate** cell→worldspace linkage bug — the earlier phantom-(0,0) fix (`c6a98a3d`) is cleared as the cause, so that Oblivion item moved Done→Open.
>
> **Updated 2026-06-29 (lighting reopen + 2 feature streams):** Per user, the FNV "lighting is engine-faithful / dark walls by-design" conclusion is **REOPENED adversarially** — it's genuinely too dark at times; see the new top item in `shared-sky-lighting` (re-verify the decompile, ambient sourcing, and tonemap rather than trusting the by-design claim). Added two larger net-new feature streams: `feature-scripting` (Papyrus for Skyrim+/FO4/FO76; Oblivion + Morrowind Obscript; FO3/FNV already done) and `feature-nif-tabs` (game-aware textures in the NifConverter tab + replace the WebView/GLB preview with the D3D12 renderer, keeping GLB export).

Audit of the 11 feedback files in `../` (`bugs.txt`, `bugs2.txt`, `bugs3.txt`, `part3`–`part9.txt`, `future_scope.txt`). Each distinct item was deduplicated, cross-referenced against git HEAD + code + `MEMORY.md` topic files, and bucketed for per-game / per-stream delegation. Source `.txt` files are left untouched.

## Status legend

| Tag | Meaning | Action for a delegated session |
|---|---|---|
| 🔴 **Open** | No fix evidence in code | Implement |
| 🔶 **Partial** | Some aspects landed, others missing | Finish the named gap |
| 🟡 **Verify** | Code present, but it's a visual bug re-reported in a late file (or it's uncommitted) | Confirm in the live GUI; **commit if uncommitted** |
| ✅ **Done** | Committed + evidence, not re-reported | Don't redo |
| ⚪ **By design** | Engine-faithful / intentional | Don't chase |

A commit ≠ "Done" for a GUI-visual bug you can still see — those are 🟡 so the owning session confirms in-app.

## ~~⚠ Read first — large uncommitted working tree~~ RESOLVED 2026-07-02

The previously-flagged ~50–64 file WIP tree is fully committed (2026-07-01 batch through `3010963f`, plus `fe830cae` render-origin fold, `1e871867` schema-bridge parse skip, `2c7bd251` bucket-query test fix). Only the `src/DDXConv` submodule carries inner modifications (left untouched — owner decision needed). A stale test expectation (`WorldRenderCache_QueryPlacementCandidates…`, failing since the `80b08e39` no-OBND fallback raise on 2026-06-24) was root-caused and fixed; the suite is green.

## Counts per bucket (re-baselined 2026-07-28)

Counts are item-verdicts per file. Game files **cross-reference** shared streams (the same systemic root, a different game's symptom), so totals intentionally overlap. Counting rule: an item is a `###` heading or top-level bullet whose text LEADS with a status emoji; nested sub-bullets, `<details>` superseded copies, struck-through headings, ⚠-led rows, and "(none)" placeholders are excluded.

> Re-baselined 2026-07-28 during the post-restructure audit (previous frozen 2026-07-02 baseline:
> Work 94 / Verify 85 / Done 60 / By-design 8 — boards grew many rows between the two baselines,
> so deltas are NOT progress measures). For per-item status the individual stream/game files and
> the dated `notes/` registries (2026-07-14 audit + 2026-07-15 GUI pass) remain the source of truth.

| Bucket | 🔴 Open | 🔶 Partial | 🟡 Verify | ✅ Done | ⚪ By design |
|---|---:|---:|---:|---:|---:|
| **Shared streams** | | | | | |
| `shared-2d-viewer` | 2 | — | — | 30 | 1 |
| `shared-3d-viewer-ui` | 14 | 2 | 22 | 18 | 1 |
| `shared-water` | 1 | 5 | 6 | 10 | — |
| `shared-sky-lighting` | 2 | 7 | 14 | 6 | — |
| `shared-effects-foliage` | 4 | 4 | 13 | 1 | 1 |
| `shared-collision-walk` | 5 | 5 | 12 | 6 | — |
| `shared-infra` | — | 1 | 10 | 12 | 1 |
| **Per-game** | | | | | |
| `game-morrowind` | 3 | 2 | 3 | 5 | 1 |
| `game-oblivion` | 3 | 11 | 12 | 11 | 2 |
| `game-skyrim` | 1 | 1 | 7 | 10 | 2 |
| `game-falloutnv` | 2 | 5 | 23 | 16 | — |
| `game-fallout4` | 5 | 6 | 6 | 24 | — |
| `game-fallout76` | — | 1 | 2 | 8 | 2 |
| **Feature streams (larger / net-new)** | | | | | |
| `feature-scripting` | 1 | — | — | 2 | — |
| `feature-nif-tabs` | 1 | 1 | 1 | 1 | — |
| `feature-command-tables` | 4 | 1 | — | 3 | 1 |
| `feature-viewer-performance` | — | 1 | — | — | — |
| **Totals** | **48** | **53** | **131** | **163** | **12** |

**Headline:** a great deal is already done or merely needs in-GUI confirmation. The genuine net-new implementation work concentrates in: **SpeedTree/effects/foliage**, **FO4 PBR materials + LOD + Havok**, **per-game water shaders + NIF-water geometry**, **interior lighting + grass**, a handful of **3D-viewer UX** polish items, the optional **TES3 SCDT decompiler**, **native NIF animation + Oblivion Actors/FaceGen**, and the **reopened adversarial lighting** investigation. The FO76/Starfield 60-FPS program remains active backlog work but is deferred behind `CURRENT_GOAL.md`; its accepted FO76 baseline is 44.5809 FPS. Skyrim/FO4 Papyrus and Oblivion Obscript are archived complete.

## Dependency matrix (per-game → shared streams)

A per-game session should pull its file **plus** the shared files marked ✓. Fixing a shared root often resolves several games' symptoms at once.

| | 2d-viewer | 3d-ui | water | sky-lighting | effects-foliage | collision-walk | infra |
|---|:-:|:-:|:-:|:-:|:-:|:-:|:-:|
| Morrowind | | ✓ | ✓ | | ✓ | | |
| Oblivion | | | ✓ | | ✓ | ✓ | |
| Skyrim | | | ✓ | ✓ | ✓ | | ✓ |
| Fallout NV | | | ✓ | ✓ | ✓ | ✓ | |
| Fallout 3 | ✓ | | ✓ | ✓ | ✓ | | |
| Fallout 4 | | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| Fallout 76 | | | ✓ | ✓ | ✓ | | ✓ |

**Highest cross-game leverage** (do these shared streams first / give them dedicated sessions):
1. `shared-effects-foliage` — SpeedTree (Oblivion/FNV), fire-gem (Skyrim/FNV), sparse trees (Skyrim/FO4), grass. ⚠ Under an adversarial-handoff mandate — treat prior `.spt` "done" claims as suspect; re-derive from PC+360 decompilation.
2. `shared-water` — NIF-water geometry (circle/rotation) + per-game shaders touch FNV/FO4/Morrowind/Skyrim.
3. `shared-sky-lighting` — interior lighting, cloud scroll (FO4/Skyrim), grass.
4. `shared-collision-walk` — FO4 `bhkCompressedMeshShape` unblocks FO4 collision + no-collision-camera.

## Suggested delegation slices (parallel-safe)

Each is one session, mostly independent:

- **S-EFFECTS** — `shared-effects-foliage` (+ cross-ref game tree/effect lists). Biggest single lever; SpeedTree re-derivation is its own deep task.
- **S-WATER** — `shared-water` (NIF-water geometry rework + per-game shader/tuning).
- **S-SKYLIGHT** — `shared-sky-lighting` (interior lighting, cloud motion, grass).
- **S-3DUI** — `shared-3d-viewer-ui` (toolbar/grid/projection polish; mostly small, many 🟡 verify).
- **S-INFRA** — `shared-infra` (BA2 perf, progress monotonicity, map-marker BSA-first/FO76 tint,
  DMP terrain render, and a build-keyed `TES*` locator if loaded-grid enumeration is resumed;
  runtime NAVM discovery plus the enumerator-owned pAllForms/heap reads are now VA-safe and
  test-pinned, and the false `TESWorldSpace+16` grid route was removed).
- **G-FO4** — `game-fallout4` (BGSM PBR + LOD + Havok cluster; high-value, three Opens share one root).
- **G-MW / G-OB / G-SK / G-NV / G-FO76** — per-game files; pull the ✓ shared files above.
- **F-SCRIPTS** — `feature-scripting`. Fallout 76 now passes the hash-pinned 7,194-script retail
  parse/decompile gate, but its trailing state-reference table and function bits 2–7 remain
  uninterpreted. The other optional slice is TES3 `SCDT`: add a Morrowind-specific bytecode
  decoder/table only if dialect evidence supports it. Multiline `SCTX` already surfaces; Oblivion
  Obscript and Skyrim/FO4 Papyrus are archived complete.
- **F-NIFTABS** — `feature-nif-tabs`. The shared native D3D12 host is now the normal Mesh/Actors path
  and GLB export remains separate. Finish deterministic external-skeleton/KF discovery and Animation-tab
  UX; unblock Oblivion actor population through the game-specific 20-byte record path; retain the
  texture-source/BA2 state boundary.
- **F-FRAMEBUDGET (deferred)** — `feature-viewer-performance`. Resume only with at least 15 GiB free
  RAM and a quiet-host candidate/control matrix; preserve fidelity/render distance and measure delivered
  Present-to-Present FPS separately for FO76 and Starfield.

> Note: `game-falloutnv` is mostly 🟡 (GUI verdicts owed) rather than net-new. `game-fallout76` is nearly done. `game-fallout4` and `shared-effects-foliage` hold the most net-new implementation.

## Files

- `shared-2d-viewer.md`, `shared-3d-viewer-ui.md`, `shared-water.md`, `shared-sky-lighting.md`, `shared-effects-foliage.md`, `shared-collision-walk.md`, `shared-infra.md`
- `game-morrowind.md`, `game-oblivion.md`, `game-skyrim.md`, `game-fallout3.md`, `game-falloutnv.md`, `game-fallout4.md`, `game-fallout76.md`
- `feature-scripting.md`, `feature-nif-tabs.md`, `feature-command-tables.md`, `feature-viewer-performance.md` (feature streams; each active board states its narrowed remaining scope)
- `CURRENT_GOAL.md` — non-canonical priority index; it links to the owning boards and is excluded from the item census.
- `notes/` — dated per-item investigation notes (`YYYY-MM-DD-*.md`), one per user-reported finding. The canonical cross-game registries are `notes/2026-07-14-rendering-port-adversarial-audit.md` and `notes/2026-07-15-latest-build-gui-regression-pass.md`; stream/game files cite the relevant note per item.

Active boards contain only `## Remaining` work (Open/Partial/Verify, with concrete evidence and examples).
Resolved rows live in the matching `archive/*-resolved.md` file; dated investigation history stays under
`notes/`. A board may retain a narrowly scoped design note where it constrains remaining work, but it must
not grow a `Done` section that duplicates the archive.

## Method notes / caveats

- **Chronology = signal.** Items re-reported in part7/8/9 are treated as still-open even where an earlier commit exists. `part9.txt` was never submitted to a session — all of it is open.
- ~~**No GPU on the dev box**~~ **STALE (2026-07-02):** the box has an RTX 4080 and the headless profilers drive the real D3D12 stack — visual items CAN be verified headless (≤512px for AI inspection); interactive/temporal items still need the GUI.
- A couple of sub-agents over-attributed commits or over-claimed "Done"; those were downgraded to 🟡/🔶 here when the symptom was re-reported after the cited commit or the fix is uncommitted.
- "By design" items to NOT chase: DMP terrain-region reader (correct — it's a capture/render issue), 2D map's lossy 33×33 vertex-color/region grids, Win2D for the 2D map. Oblivion PGRD ingestion/rendering is implemented and user-verified, so the former "no navmesh" instruction is retired. **NOTE:** FNV flat-ambient "dark day walls" was previously on this list but is now **reopened adversarially** (`shared-sky-lighting`) — the user reports it's genuinely too dark, so don't treat the decompile-faithful claim as settled.
