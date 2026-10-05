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
| Shared GLB bundle analyzer cleanup | Validated before reconciliation; merged-source validation pending | Cleanup commit `fc23a113`: 55/55 passed, zero failures/skips, pinned source/payload hashes verified. Canonical `75da4b4c` merged into owned branch as `d00f986a`, with no conflicts or bundle-file changes. Rebuild/test the merged source before Foundation integration and a deliberate consumer pin update. Receipts: `TestOutput/adopted-plan-20261005/shared-coordination/`. |
| Round-4 K1/T1/A4/B1 and gate-1c C# | Validated and checkpointed by topic | Commits `dea4f7e7`, `cf870e4e`, `0e295746`, `8b9d351d`, `98325367`. Development build: 0 errors, 2,660 warnings; 1,216 focused cases: 1,215 passed, 0 failed, 1 known malformed-retail-NIF skip. Source and payload hashes match. Some native console output was truncated, so this does not close the analyzer audit. Receipt: `TestOutput/adopted-plan-20261005/round4-development-retry/checkpoint-receipt.json`. |
| Gate-1a/gate-1c oracle repairs | Validated | Existing 222-row baseline and 32-row classic replay; these are not full Blender or revised Gate-2 acceptance. |
| Revised target-aware Gate-2 | Integrated candidate; production acceptance pending | Version `model-export-targets/2` / `gate2-receipt/2` adds separate Default and All outputs and source-derived omission scope. Harness checks passed; review is adding exact selected primitive/material membership and per-artifact refusal controls. Preserve historical 26 Starfield and 16 Shadowkey S failures. Real production exports and reopened Blender retention remain open. |
| K2 | Integrated candidate; managed validation pending | Complete staging at `TestOutput/cut2-nif-k2-20261005/`. Independent anomaly classification distinguishes 8,811 unproved control-norm assumptions from one retained source NaN. Python subtype controls passed; managed/retail acceptance awaits the combined build. |
| S0/S1 | Integrated candidate; managed and retail validation pending | `TestOutput/cut2-scene-s0s1-20261005/`: 45 files, bounded primary/companion archive extraction, cancellation and pixel-memory admission. Declared 28 synthetic, 58 neighboring regression, 2 retail cases; no claim of executed C# scene acceptance yet. |
| P60/P61/P62/P72 speech | Integrated candidate; managed validation pending | `TestOutput/phasef-speech-core-20261005/`: source-preserving negative delay and winning-definition diagnostics, timing replay and cursor controls. Engine timing and GUI playback acceptance remain separate. |
| Mesh layer invocation | Integrated candidate; managed validation pending | `TestOutput/mesh-layer-options-20261005/`: convert/fidelity `--layers default|all|id,...`, typed Shared selection, preserved independent Blender options. |
| Blender retention carriers and renderer preparation | Coordination pending | Bethesda root registration now routes to Codex thread `01a10893-5659-7951-abb5-fdbaa6995e08`. Exact Blender file ownership and R1/R2/source preparation requested through the canonical mailbox; a checkpoint-row update is not an ownership agreement. |
| Remaining waves | Planned | Detailed package requirements remain active; shared contracts and retail evidence gate dependent acceptance. |
