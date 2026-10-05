# BMT Shared Foundation: adopted completion plan

Adopted by the owner on 2026-10-05. This document governs the remaining cut 1c, cut 2, and Phase F program.
Completing a milestone does not complete the program. The September architecture survey remains complete.

## Sources and status rules

Use the detailed packages in `TestOutput/cut2-remaining-plans-20261003/` and
`TestOutput/phasef-status-20261003/WORK-PACKAGES.md`, with the corrections here and in
[the current handoff](../session-handoff-20260925.md#3l-2026-10-04-codex-continuation-of-bmt-shared-foundation-implementation).
Those local package documents describe historical checkouts; their status and pin tables are not current acceptance.
Keep their package identifiers. Each package progresses through planned, staged, integrated, and validated;
externally blocked identifies a specific unresolved dependency, not completion. Every receipt identifies its source,
Shared pin, analyzer profile, executed cases, and limitations. Preserve previous receipts when a contract changes.

The owner explicitly includes Starfield NIF composition alongside Starfield `.mesh`. Exports are target appropriate:
compact GLBs, with exact ModelDocument source state retained in ModelDocument and `.blend` under the existing
native-detail policy. This does not promise a byte-for-byte copy of every original container.

## Export and rendering contracts

- GLB and Blender are independent writers of one ModelDocument; neither route limits the other.
- Version the revised export gates. The default GLB gate checks selected drawable content. An additional all-layer
  GLB gate checks all alternatives, resource dependencies, scene membership, exclusivity, and the default scene.
- Derive omissions from source and invocation, never from the output's own fidelity rows. An allowance applies only
  to independently identified resources outside the selected drawable closure; broad reason-code allowances fail.
- Preserve unused Shadowkey surface declaration identities, image bytes, and mappings in ModelDocument and the saved
  `.blend`. Do not invent triangle texture assignments. Report their target-appropriate omission from GLB.
- Preserve Blender-inexpressible faces in a versioned reconstructable carrier: original face identity/order, ordered
  corners, attributes, and source-domain references. Report degraded native geometry separately from exact Metadata.
- Reopen the final `.blend` and independently read its retained resources and carriers. Package preservation alone
  does not establish saved-file preservation.
- Keep strict renderer admission until parity is demonstrated. Shared source preparation and admission precede
  normalized BMT previews. Inspection without drawable geometry is not successful rendering.
- Retain legacy export, preview, and capture implementations until production-path parity and final-consumer checks
  pass, including Khronos validation where applicable. Do not introduce test-only feature flags.

## Implementation sequence

| Wave | Work and completion boundary |
| --- | --- |
| 1. Inherited checkpoints | Run the 55 pending Shared cleanup tests against pinned source and payload hashes; rebuild only on drift. Review and checkpoint round-4 K1/T1/A4/B1 and gate-1c changes in topical commits. Reconcile the GLB bundle against current canonical Shared, integrate through its owner, then deliberately update the BMT pin and affected receipts. |
| 2. Interrupted candidates and gates | Complete K2 retail integration, negative controls, and anomaly classification; finish S0/S1 companion, cancellation, memory and independent scene tests; finish speech staging with the adopted contracts. Implement target-aware export gates and retention carriers. Run remaining Blender hops for cut 1c and cut 2. |
| 3. Independent foundation adoption | P50-P52 shell registration, status, source ownership and reload; P73/P74 layering; P76 trimming; P91 independent repacker oracle; P44 classic maps; P56 thumbnail/cache producers; P57 waveform; P58 video adapters; P60-P64 speech; P70/P71 EGM. Serialize shared hot files while independent packages advance. |
| 4. Model and scene coverage | K3 Oblivion, K4 Skyrim LE, K5 Skyrim SE, K6 Fallout 4, K7 Fallout 76, K8 Morrowind, K9 Oblivion 10.x, then K10 Starfield NIF after its geometry/material prerequisites. Complete T2-T5 signed/HDR textures and Blender qualification. Continue scenes BS6, Redguard, Daggerfall dungeons/blocks, Arena, Shadowkey. Integrate Shared settings, lights/markers, source preparation and renderer admission before dependent previews. |
| 5. Dependent product behavior | P53/P54 tool-tab integration/localization; P59 actor modes; P46 portraits; P47 animation; P65/P66 speech playback; P67 dialogue styling; P68 other-game voice bindings; P69 Skyrim FUZ/xWMA/LIP/actors/HKX; P45 picking; P44 world maps; P48/P49 rendering workloads/lifecycle; P42 capture parity. Retain P21-P25 blend/alpha-test, NoLighting, PS3 texture and tangent work, P36 Granny, P37 SpeedTree and P38 PSP prerequisites. Retire duplicate routes only after parity. |
| 6. Quality and final acceptance | Finish P75 executable-operation parity and remaining P89 layering; P77-P82 analyzer/duplicate/type organization/documentation/US English/licensing; P93 all-authored-callable review; P94 measured performance. Run P83-P88 and P92 final Windows/Linux build, test, publish and consumer matrix at settled source/pin. P95 external clone/CI evidence remains open until the Shared pin is published. |

### Adopted interfaces and defaults

- Shared owns pure renderer capabilities/admission plans, existing fidelity vocabulary and explicit blocking reasons.
  Decoding and source preparation live in Media, reused without a GLB round trip or a BMT-only copy.
- BMT owns game readers and thin CLI adapters over Shared model operations. Shared changes require existing
  coordination and exact-file claims; do not overwrite another session's dirty files.
- Accept individual `.btr`/`.bto` inputs through `mesh convert`. Pursue skeleton-plus-clip GLB support independently
  of Blender. Keep one generic production `mesh` command, including SpeedTree.
- Speech preserves finite negative resolved delay as source information, but preview scheduling refuses unsupported
  negative-delay semantics. Malformed overridden definitions remain diagnostics; a valid winning definition resolves.
  Ambiguous winning duplicates remain errors. Cursor/replay agreement is not independent engine timing proof.
- Preserve texture numeric domains. Quantization requires measured bounds; clipping reports degradation. Qualify
  Blender decoding with actual pixel readback; introduce fallback payloads only for demonstrated gaps.
- Preserve primary source/load order on same-source reload, the 512 MiB persistent cache, and media-clock seeking.
  A new saved-workspace feature is outside this remainder. Use cross-process cache tests plus milestone GUI checks.
- Keep later-cut sequencing for large worlds and advanced renderer work. Keep all authored callables in the review
  scope, prioritized by risk; do not redefine it as changed-method-only review. Preserve third-party licensing,
  including DDXConv. No PS3 repacking, OTV reconstruction, or unrelated CorpusTool redesign is added.

## Execution and acceptance

- Preserve current changes, intentional deletions, the old worktree, candidates and historical receipts. Work on BMT
  `main`; checkpoint topical batches locally, with explicit paths. No push, tag or release.
- One heavy process at a time: build/test admission at 4 GiB, Blender at 6 GiB, single build node, BelowNormal,
  watchdogs preserved. Delegates stage bounded work; the main session owns heavy validation.
- Use matching restore/build/test analyzer profiles. Development is normal local validation; Full is required for
  final build/publish. Treat analyzer exceptions and stale runtime payloads as failed validation.
- Use sampled feature-and-value covers and independent oracles. Missing retail fixtures explicitly skip or block the
  applicable acceptance row. Do not replace a discriminating assertion with a count or shared implementation check.
- Export controls reject missing selected geometry, omitted alternatives, combined exclusive LODs, changed default
  scene, swapped surface/image mappings, and altered face corners with unchanged counts.
- Exercise actual GUI interaction, cancellation, source replacement, lifetime, cache persistence and speech
  pause/seek/stop. Startup does not satisfy interaction acceptance.
- Complete Windows Full/default tests, GUI/CLI/Transcriber publish audits and Linux locked restore/tests/publish
  smoke. macOS remains explicitly untested unless qualified. Missing retail evidence and publication-dependent
  clone/CI checks remain open. Every adopted requirement must be accepted or explicitly deferred by the owner before
  the program can be marked complete.

## Live execution ledger

Initial implementation state: BMT `34cb88e6`; inherited round-4 source changes integrated but not checkpointed.
The canonical Shared repository continues advancing independently; select and validate its actual tip at integration.

| Package | State | Current evidence or next action |
| --- | --- | --- |
| Adopted governing plan | Integrated | This document and handoff link; no implementation completion implied. |
| Shared GLB bundle analyzer cleanup | Validated and integrated in canonical Shared; BMT adoption pending | Foundation merged bundle `570b8665` at `65d1fd37`; its runtime/test/build inputs match the qualified source. Fresh Full rebuild: 697 warnings matching recorded per-project totals, zero errors/analyzer crashes. Cleanup 55/55 and incoming/bundle 51/51 cases pass without skips; source and producer/consumer DLL hashes match. Foundation validated finite duplicate-weight guard `623669f8`: Full 697 warnings/zero errors and 43 focused cases pass; its receipt labels partial build-output capture. Deliberate BMT pin adoption and consumer qualification remain open. Receipts: `TestOutput/adopted-plan-20261005/shared-compatibility-{full,cleanup,incoming}-1/` and canonical `docs/validation/glb-bundle-integration-20261005.json`. |
| Round-4 K1/T1/A4/B1 and gate-1c C# | Validated and checkpointed by topic | Commits `dea4f7e7`, `cf870e4e`, `0e295746`, `8b9d351d`, `98325367`. Development build: 0 errors, 2,660 warnings; 1,216 focused cases: 1,215 passed, 0 failed, 1 known malformed-retail-NIF skip. Source and payload hashes match. Some native console output was truncated, so this does not close the analyzer audit. Receipt: `TestOutput/adopted-plan-20261005/round4-development-retry/checkpoint-receipt.json`. |
| Gate-1a/gate-1c oracle repairs | Validated | Existing 222-row baseline and 32-row classic replay; these are not full Blender or revised Gate-2 acceptance. |
| Revised target-aware Gate-2 | Synthetic controls validated and checkpointed; production acceptance pending | Commit `eff722d7`, contract `model-export-targets/2` / `gate2-receipt/2`: separate Default/All outputs, source-derived omissions and ordered membership, portable sampling, bounded source image recipes and animation. `gate-oracle-validation-8/` passes 324 cases/expectations; `36b3c375` adds strict retained-rigid-dependency refusal, with 99 affected checks passing in `gate-oracle-validation-9/`. Earlier failures remain preserved. Historical loading-screen replay compares two formerly skipped images exactly; the two-row filter still fails overall because the BE artifact row is partial. Native rigid proof and Hop E derived-image comparison remain open. Preserve historical 26 Starfield and 16 Shadowkey S failures; fresh production exports and reopened Blender retention remain required. |
| K2 | Integrated candidate; managed validation pending | Complete staging at `TestOutput/cut2-nif-k2-20261005/`. Independent anomaly classification distinguishes 8,811 unproved control-norm assumptions from one retained source NaN. Python subtype controls passed; managed/retail acceptance awaits the combined build. |
| S0/S1 | Integrated candidate; managed and retail validation pending | `TestOutput/cut2-scene-s0s1-20261005/`: 45 files, bounded primary/companion archive extraction, cancellation and pixel-memory admission. Declared 28 synthetic, 58 neighboring regression, 2 retail cases; no claim of executed C# scene acceptance yet. |
| P60/P61/P62/P72 speech | Integrated candidate; managed validation pending | `TestOutput/phasef-speech-core-20261005/`: source-preserving negative delay and winning-definition diagnostics, timing replay and cursor controls. Engine timing and GUI playback acceptance remain separate. |
| Mesh layer invocation | Integrated candidate; managed validation pending | `TestOutput/mesh-layer-options-20261005/`: convert/fidelity `--layers default|all|id,...`, typed Shared selection, preserved independent Blender options. |
| Combined K2/S0-S1/speech/layer managed validation | Pending; memory constrained | The 1,410-case selection has not run from new binaries. Both 2.5 and 3.5 GiB compiler-cap attempts exhausted memory; earlier pressure stops and unadmitted attempts remain preserved. Read-only diagnosis found no maintained configuration drift or new giant initializer; historical successful Development compilers used 4.17-4.37 GiB private memory, without proving current minimum heap. The serial isolated heap-6/admission-10 GiB attempt waited about six minutes below admission and was cancelled before compilation. `round5-development-cap6/` retains the cancellation, exact source-4/pin preflight, zero compiler output and unchanged-source result. No safeguards were lowered or unrelated processes stopped. Fresh admission/build and all managed/retail checks remain required. |
| Blender retention carriers | Validated bounded component; integrated in canonical Shared, BMT adoption pending | Owned commits `a28126f1` and `d8a48348` are integrated at canonical `3b2a38f6`; source/receipt correspondence is recorded in canonical `docs/validation/blender-carrier-integration-20261005.json`. Full runtime/test warning baselines remain 103/112, zero errors; the full module passes 1,446 executed cases with 34 explicit exclusions. Separate Blender 5.1 export/reopen passes one explicit case containing 23 saved/reopened mutation controls and four literal selection checks, zero skips. Missing native texture nodes, empty trees, null pointers and same-count pointer swaps are discriminating failures. Source/payload/executable hashes and the commit bridge match. Canonical follow-up `0edb62da` corrects only the source-dump-only summary flag, with four parser/helper checks; no fresh Blender run is implied. Owned reconciliation, consumer adoption, retail Shadowkey, broad native restoration, peak memory and full renderer acceptance remain open. Prior failures are retained. |
| All-layer GLB coverage | Bounded component validated and integrated in canonical Shared; consumer adoption pending | Test repair `a5c10900` and eligibility `7fc6ca3d`, reconciled at owned `7273e7d6`, are integrated canonical `75588088`. Fresh Full Release build retains 697 aggregate baseline warnings, zero errors. All 96 layer/rigid cases pass, including 22 new eligibility cases, seven serialized GLBs and six rigid cases; separate cleanup passes 56 including the finite-weight overflow control. These are 152 distinct cases with zero skips/failures and verified source/producer/consumer hashes. Metadata-only clips retain exact clocks/palettes and source-pose geometry without fabricated animation; unsupported Euler, generic palette and direct-graph paths still refuse transactionally. Foundation verifies all 1,777 recorded source-file hashes and receipt/JUnit correspondence in `docs/validation/glb-all-layer-integration-20261005.json`, without claiming a new run. BMT counterpart `90cad3fa` passes 347 independent gate checks. Prior failures remain preserved. General shared-root alternatives and full production acceptance remain open. |
| Renderer capabilities and reusable preparation | Foundation-owned dependency | Foundation owns R1/R2 and reusable source preparation; BMT integration follows agreed contracts and strict parity. Inspection of an undrawable document does not establish preview acceptance. |
| P50/P51/P52 shell | Staged; not integrated | `TestOutput/phasef-shell-20261005/` contains registration, source/status ownership and same-source reload repairs; active 512 MiB cache retained. Declared 24 focused cases plus 37 regressions require root validation and actual GUI interactions. |
| P57 waveform | Staged; not integrated | `TestOutput/phasef-p57-20261005/`: seven files composed after the P51 shell stage, with independent PCM waveform cursors, native pass-through and Shared media-clock seeking. Eighteen declared tests remain unexecuted. GUI compilation, playback/seek/source lifetime, layout/accessibility and persistent-cache validation remain open. |
| P58 classic video | Non-Arena FLC/CEL component staged; not integrated | `TestOutput/phasef-p58-flc-20261005/`: four files preserve strict content admission, source ownership and same-read fallback while removing the game-profile restriction. Forty-three declared cases remain unexecuted. Bink, Smacker, VID/MVE adapters, native A/V interaction and timer retirement remain open. |
| P74 TES3 layering | Staged; not integrated | `TestOutput/phasef-p74-20261005/`: move TES3 dispatch to the semantic loader, repair callers, preserve ownership/cancellation/game behavior. Managed and retail validation remains required. |
| Individual BTR/BTO invocation | Staged; not integrated | `TestOutput/mesh-terrain-inputs-20261005/` adds 17 content-routing controls to existing production behavior. Retail model qualification remains in the appropriate K4-K7 packages. |
| K3 Oblivion scene models | Reader and managed migration staged; independent collection validated | `TestOutput/cut2-nif-k3-20261005/` declares 61 new synthetic plus three retail cases, unexecuted. The independent oracle passes 30 schema-enabled and two K2 methods; its initial 46-input collection has exact tiling/footer roots and zero failures. The revised bounded K1 extractor passes 19 controls, then refreshes all 34 remaining old K1 references with exact pins, 1,610,194 decoded bytes, zero failures, 6.85 seconds and 61,235,200-byte peak working set. Receipts: `k3-k1-bounds-controls-1/` and `k3-k1-refresh-1/` under the adopted-plan output. This does not qualify managed projection or typed/native classification. Retained-field migration, component-level TRS controls, companion measurements and C# comparisons remain required. |
| T4/T5 Blender image qualification | Eight-path candidate integrated; preliminary checks pass, review repairs pending | `TestOutput/t4-pixels-1/`: two real Blender 5.1.1 processes load, pack, save and freshly reopen all fixtures. Five of nine pristine fixtures qualify: BC7 UNORM/sRGB/hidden RGB and HALF/FLOAT EXR. BC5 SNORM, RGBA8 SNORM, DX10 half DDS and legacy half DDS have no usable pixel readback. Three native and eleven judge controls detect their fault; four native and one judge controls remain blocked by pristine failure. Source/spec/fixture/executable hashes match under at least 6 GiB admission. Foundation granted seven selection/guard/test paths plus the existing alpha-mode fake fixture. The eight granted paths from `TestOutput/cut2-texture-admission-20261005/` are integrated on owned Shared `7273e7d6`: supplied HALF EXR eligibility and native-buffer refusal, with SNORM explicitly unqualified absent a source-bound precision contract. Preliminary Full build passes with zero errors and 217 warnings (two new findings require repair); all 23 affected Python methods and 82 focused managed cases pass. The broader module passes 1,488 executed cases with 34 explicit exclusions, source and producer/consumer hashes unchanged. Receipts: `image-python-1/`, `image-build-full-1/`, `image-focused-1/` and `image-module-1/` under the adopted-plan output. Review identified missing DDS pitch/alpha-declaration controls; repair is staged separately and these first results do not validate it or establish final acceptance. No pixel fidelity follows from header validity. Generic numeric codecs and EXR encoding need separate Shared ownership. Full package/source-derived fallback, retail/material sampling, other layouts and complete T4/T5 remain open. |
| BC6H independent oracle | Source-only candidate staged; uncompiled and unexecuted | `TestOutput/cut2-bc6h-warp-oracle-20261005/` contains four new test-only files, six independently hand-packed mode-11 vectors, 12 declared CPU cases and nine opt-in GPU cases. The proposed WARP typed-load/readback path compares literal source-derived Float32 values and nine negative observations. No GPU, Blender or format-wide acceptance is claimed. Other modes, retail textures and signed/HDR production handling remain open. |
| P70/P71 EGM | Inspect and compatibility-adapter candidates staged; not integrated | `TestOutput/phasef-egm-20261005/`: six files declare 14 inspect and 16 strict-document/legacy-compatibility cases, plus the existing corpus case. Reconstructable source data and explicit legacy epsilon/truncation policy remain distinct. Production renderer dispatch is unchanged. Actual actor coefficient-basis provenance, the 28-pair/2,240-mode population, shape-target/Boone pixels, GUI/cache and published CLI checks remain open. |
| K1 retained-source migration after K3 | Partial candidate staged; no managed acceptance | `TestOutput/cut2-nif-k1-retained-migration-20261005/` replaces assertions for 20 exact refreshed rows, covering 6,097 original blocks: 1,229 proposed typed nodes and 4,868 individually justified native-only blocks, zero dropped. Full raw bytes/extents and component TRS are checked independently, with 240 declared mutation observations; none has executed. The additional test-only `cut2-nif-k1-constant-migration-20261005/` stage covers six constant-interpolator graphs: 2,206 source blocks, 1,065 required tracks (672 Constant, 393 NotDriven), and 162 declared new/reused mutation observations, none executed. Eight other rows remain unchanged for keyed interpolation, particles and geometry. Root verifies hash composition of all five K3/migration stages across 49 resulting repository paths with zero drift in `k3-composition-preflight-1.json`; no C# integration or semantic acceptance follows. Fresh Oblivion engine equivalence remains unproved. Source tiling alone never authorizes classification. |
| S2 Redguard source preparation | Source candidate staged; eight independent Python controls validated | `TestOutput/cut2-scene-redguard-20261005/`: 16 additions, no live integration or scene registration. Bounded RGM/ROB/INI/WLD ownership, placements and companion requests have 27 unexecuted managed facts. Root passes all eight independent Python methods, zero skips/failures, unchanged 40 source/contract pins and 23,814,144-byte peak working set in `redguard-source-controls-1/`. Fresh retail collection is being prepared; source ceilings are not retail-qualified. Full composition, selected companion resolution, terrain/sprites, Shared settings/markers/preparation/admission and GUI preview remain open. |
| Remaining waves | Planned | Detailed package requirements remain active; shared contracts and retail evidence gate dependent acceptance. |
