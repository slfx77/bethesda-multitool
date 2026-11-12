# BMT foundation adoption - current managed checkpoint

## Selected-material reuse and larger Fallout 4 capture — November 11, 2026

Selected-asset material reads now reuse a bounded 4,096-entry LRU. Each hit checks
the current source identity and replays the original selected-read receipts into
the active scope without growing read history. Failed or malformed reads remain
retryable; source replacement invalidates the cached value. Texture dependencies
and legacy resolution retain their existing behavior. Four CLI calls now forward
their existing cancellation tokens during BSA output, XMA conversion and classic
map rendering. Shared remains pinned to `995eab2a41a41479f86880e8c8b49d989832f56b`.

The four owned runtime/test paths match source manifest
`8272a4ba9ee2e82730434e1f213677f385c42efbb6b4c785877d896ac229658b`.
One coherent batch passes: portable 48 warnings/zero errors (3m20.50s), all 64
focused cases without skips (27.760s, including 17 new material-cache cases), and
Windows 47 warnings/zero errors (4m46.89s). Compiled copies and both inherited
working files were checked unchanged. These Fast checks do not clear analyzer debt.

The previously refused original Commonwealth 3x3 capture now passes with the
same 4,096-receipt limit intact: 13,895 placed objects, seven unresolved model
paths, 38.909s on the hardware renderer. The inspected 1920x1920 image covers
cells x=7..9/y=-4..-2 at 21:30 under CommonwealthClear and automatic imagespace.
It uses the native orthographic world camera. Water, sky, fog, shadows, placed
lights and runtime weather transitions remain outside this capture; paged CSG
read coverage and the reported missing assets are not qualified by this success.
[Actual capture and command record](../TestOutput/resume-classic-lit-export-20261111/material-cache-r1/capture/).
PNG SHA256: `08ec2679124b9c9e71b0d8fd30421ffceb0eafda37185f608dbd3d662c7c9735`.

The existing lit/plain Battlespire GLBs were also rendered with a closer matching
perspective camera, fitting the evaluated vertices inside 90% of a 1920x1080
frame. Both pictures were inspected; source GLB bytes, geometry, materials,
lighting and the 35/55-degree view are unchanged. This improves review framing,
not lighting fidelity. [Matching saved-file pictures](../TestOutput/resume-classic-lit-export-20261111/framed-r2/).
Independent L1 Blender output, lighting fidelity, GUI/Linux acceptance and the
remaining milestone obligations stay open.

## Classic scene lighting exports and wider-world diagnosis — November 11, 2026

Classic `scene convert` now defaults to game-light texture baking for Arena,
Battlespire and Redguard; `--light none` retains plain colors. Shadowkey zone
`mesh convert` exposes the same choice for its static light. Invalid light values,
including an adjacent option token, fail before opening the source. Existing
inspection commands and legacy classic export aliases retain their behavior.
Shared stays pinned exactly to `995eab2a41a41479f86880e8c8b49d989832f56b`.

The 31 owned paths are qualified against source manifest
`1195beff96f439f112c26d5adc7fd873f88a6760adff8bc3d8164118b6628571`:
112 distinct focused cases pass across the initial and corrected runs; all eight
selected original-data cases pass without skips. The final portable build has
48 warnings/zero errors (3m12.61s); the Windows build has48 warnings/zero errors
(5m37.47s). The first Windows invocation refused an incomplete restore target;
adding the wrapper's `-Full` correctly includes the Windows target. Both inherited
working paths are byte-exact. These are affected checks, not complete acceptance.

Actual Battlespire L1 saved GLBs were independently reopened in Blender and
rendered at1920x1080 with the same camera and lighting recipe. Both pass Khronos
Validator2.0.0-dev.3.10 with zero errors and warnings:

| Output | Bytes | SHA256 |
| --- | ---: | --- |
| Game-light GLB | 22,184,804 | `b9ec1d78f9155aaae73ec30011716e89d423b9282c145cf6bf5c50aa0f66568f` |
| Plain-color GLB | 4,742,284 | `fd247b67e120943a46fe8455e335b8c68d9c716f4aa4ab7f0841b2fcd4e79f87` |

[Lit saved-file render](../TestOutput/resume-classic-lit-export-20261111/saved-r1/game-glb.png),
[plain-color control](../TestOutput/resume-classic-lit-export-20261111/saved-r1/none-glb.png),
and [validation/reopen results](../TestOutput/resume-classic-lit-export-20261111/saved-r1/glb-evidence.json).
The lighting bake retains the L1 LEVELS.TXT reference state (A1024, not underwater).
It is explicitly Degraded:11,142 triangles have an exact light result;12,585 have
no proved bound. It does not reproduce per-pixel, animated, camera-relative or
underwater lighting. These pictures show exported-file behavior, not game parity.
Arena's recommended ordinary-interior NearPlayer default equals plain colors;
the owner's Arena choice and later lighting stages remain open.

The independent L1 Blender conversion refused `Source carrier member index
exceeds 4 MiB` before launching Blender. No `.blend` was produced or accepted.
Investigation identifies a Shared package scalability limit, including more than
16,384 stream members for this scene. Limits and metadata retention are unchanged;
GLB success does not qualify the independent Blender route.

The current Fallout4 3x3 diagnostic identifies the earlier refusal: CPU material/
texture history reaches4,881 receipts and truncates its4,096-entry history; mesh
history804 and GPU history1,693 remain untruncated, with complete GPU receipts.
No larger-region image was accepted. A bounded selected-material cache repair is
next; the refusal gate remains intact. Full GUI, Linux, lighting fidelity, animated
conversion and the remaining milestone acceptance remain open.

## Fallout 4 placed worlds and current Windows delivery — November 11, 2026

The current integration pins Shared `995eab2a41a41479f86880e8c8b49d989832f56b`.
It admits native `render world` for a standalone original PC Fallout 4 full
master without dependencies, using the existing terrain, atmosphere/material
routes and [precombined geometry](formats/fallout4-precombined-geometry-20261029.md).
XCRI-listed references use available combined art; unavailable art retains the
individual-reference fallback. Selected physical-cell ownership survives spatial
rebucketing. Selecting only a neighboring cell does not import the outside
owner's entire combined mesh. Source records remain unchanged.

The cache now invalidates old placement lists before publishing a new generation
and verifies the installed array before publishing a spatial index. Malformed CSG
vertex descriptors receive bounded refusal. Logical EOF validation uses the
recorded source length, not page padding in a Windows mapping.

Qualification applies to the 64-path frozen candidate based on BMT `7352ee21b`,
now committed as `f97edbbcd1911732991227333b3a14bf6628df75`, plus the exact Shared
pin; the two inherited working paths remain unchanged:

- Portable builds pass. The initial focused run retained 282 passing cases;
  the corrected header suite passes all 29 cases. The 19 selected original-data
  cases pass across the affected runs: CSG indexes, CDX cell/type keys, 825
  precombined models, 250 transformed bounds checks, inline decoder comparisons,
  and original CLI source admission. The CDX test correction masks the interior
  flag, matching both independent scripts; every expected count remains unchanged.
- One locked Full Windows publish passes with 22,429 warnings and zero errors
  in 14m35.56s. The log contains 22,400 unique warning lines; these remain quality
  debt, not an acceptance waiver. All nine owned assembly/PDB source checks,
  published notices and CLI startup pass.
- The original Stormhold PNG converts identically with the stock, rebuilt and
  restored native image library. The stock library is restored. This is the
  bounded published PNG replacement gate, not all-codec or Linux qualification.
- An inspected 1920x1920 hardware capture of Commonwealth cell (7,-4), at21.5h,
  draws2,159 placed objects with zero unresolved model paths in23.774s.
  [Actual image](../TestOutput/resume-fo4-night-cli-20261111/placed-capture-cell-r1/commonwealth-21_5-placed-cell.png).
  It shows the cell's buildings and combined art. A3x3 capture fails after42.159s
  because source-read evidence is incomplete; no image was accepted for that run.
  The current error does not distinguish history truncation from GPU receipt
  completeness. That larger-region failure remains open.

[Exact source freeze and portable logs](../TestOutput/resume-fo4-night-cli-20261111/placed-integration-r3/),
[Windows qualification](../TestOutput/resume-fo4-night-cli-20261111/windows-delivery/qualify-r1/result.json),
and [native replacement](../TestOutput/resume-fo4-night-cli-20261111/windows-delivery/native-r1/result.json)
retain the full identities. Qualification SHA256 is
`c119ad06694906265046cf91f31518b5d0372b7a29517de6cfb724418e61d658`.

Local native-image material binding now passes for that committed checkpoint and
published executable SHA256
`7dd2acf07a5f042f1a1153f5ae36bbea3c779e1916242bbf77b1d40fe87b7e90`.
The [application sidecar](../../_local-delivery-20261111/BethesdaMultitool/win-x64/IMAGE-NATIVE-SOURCE.md)
links to the existing common material set, without payload copies. Its final
[inventory](../../_local-delivery-20261111/native-image-source/inventory-provenance.json)
SHA256 is `30a607b4f8a1e06e7bd6aa0b655dfddbefdb3496d2026fbeb35cd2ba4184632d`.
All four application bindings and 21 material inputs verified before and after
the guarded whole-root move to `_local-delivery-20261111-movecheck-bmt`.
The original root was restored in `finally` and verified again; the temporary
root is absent. Existing bindings, history, stock native files and original
notices remain intact. Native replacement receipt SHA256 is
`58ed241650d77d00175f146579234ddd4811dd0b9e9ef0775b41c87d0dfbccff`.
This closes the selected Windows native-image local binding and movable-link
check. Other component/platform terms, Linux qualification and reconstructed
Linux relink instructions remain separate; public distribution and its actual
source-access and recipient-term obligations are not established by this check.

Remaining limitations: paged CSG reads are excluded from source-read receipts;
first-bake filesystem probing needs measured performance work; diagnostic counters
can race with obsolete bakes. Capture is orthographic and lacks sky, fog, shadows,
placed lights and weather transitions. Explicit FO4 load orders and actor
preparation remain unsupported. GUI acceptance, full rendering parity, Linux
and the remaining quality, licensing and release obligations remain open.

## Prior canonical normalization-bound adoption — November 11, 2026

BMT now records exact Shared `fee94feb96ec10d26d1966a4dcebf225fa032939`, following
its qualified `765d29a9` FO4 terrain/material batch. The four Core production
changes tighten Granny proof bounds; existing public contracts, tolerances and
work limits are preserved. Clean AWE-consumer qualification passes 258 Core,
40 application and 10 Blender cases, with actual PE/PDB/source binding.

BMT has no current production Granny proof producer, so this uses that shared
numerical qualification; BMT compilation is folded into its next normal feature
batch. No new BMT build, render or published-binary identity is claimed. The two
inherited working files remain byte-exact. FO4 review images remain tied to BMT
`8ed5f0ce` and Shared `765d29a9`.


Runtime checkpoint `c994a2709cc57aff7bb87a615314f7ea5f2c1083` on canonical main records exact Shared `4821b836a68d686455f34cc1e48e5a06d060213f`. Five Full targets and all **197 cases / 155 methods** passed with zero errors or changed-hunk diagnostics. The batch returned normally at 2026-10-23T14:35:32.8966461+00:00; no timeout, forced stop or cleanup failure. This is scoped managed consumer qualification; GUI, fidelity and release gates remain open.

The five runtime commits preserve 61 source/test paths plus the Shared gitlink. README, CLAUDE and AGENTS were excluded and remain unchanged. The stopped peer's inherited work and foundation repairs retain their recorded provenance. Only the completed source stack matches the combined qualification.

| Source group | Implemented | Managed qualification | Separate acceptance |
| --- | --- | --- | --- |
| LAND/PNAM: 36 paths | Inherited parent/own/effective terrain provenance, hidden masks, encoders and map/terrain/picking adapters. Five overlapping foundation repairs preserve selected dump/captured terrain and optional master hole-fill while recomputing hide/cull; default plugin remapping stays intact. | App/Tests/Windows and both changed profilers passed; 110 synthetic cases/91 methods. | Actual DMP, 2D/3D drawing/picking, retail parent rules and recorded engine/provenance limits. |
| Disc: 11 paths | Retains inherited extent, bounded allocation and Xbox/CD corrections and tests. Application format adapters remain application-owned. | Same build batch; 46 synthetic cases/33 methods. | Changed retail tests do not establish excluded BoS/cutscene/mesh/corpus execution. |
| NIF: 4 paths plus Shared pin | Carries authored anisotropy intent/raw maximum into the existing Shared sampler. R2 early guard removes the observed nested conditional without changing policy. | Passed in the combined batch; 18 cases/10 methods, including 8 new metadata cases. | Real materials/native appearance and broader exports; production normalized NIF admission remains conservative. |
| Export: 8 paths | Shared staging and retained workflow hold original input until GUI/CLI action/output retirement drains; raw failures and explicit retry survive. | Passed in the combined batch; 15 cases/13 methods, including 6 new workflow cases. | Actual picker/export/song cancellation, replacement/shutdown and CLI interaction. |
| ASF: 2 paths | Projects Shared first-audio metadata into the existing CLI wrapper; removes duplicate binary walking. Unsigned fields, header order, opaque private extensions, signature routing and decode refusal remain. | Passed in the combined batch; 8 cases/8 methods, including 2 new regressions. | No WMA decoder, real-track listening/playback or GUI qualification is introduced. |

The five LAND repair paths are inside the 36-path group, not five extra paths. Deliver whole coherent groups and preserve the inherited inventory and separate before/after repair/export provenance. Record the single Shared gitlink with NIF; export and ASF follow that adoption. Only the completed source stack can match the combined qualified snapshot; intermediate commits have no standalone qualification from this batch.

R1 failed as a whole. Portable reported 1,086 warnings/0 errors and Tests 1,991/0; their PDB bindings passed, Windows was interrupted and zero tests ran. Separate root evidence reconciles watchdog/process/reader/slot/HOLD retirement without changing failed receipts. Later NIF/ASF edits leave old app/Tests products historical. Editing the S3358 at old NIF line 173 does not retrospectively clear the R1 warning.

Earlier shared browser/check selection, image/media and native-host integrations retain their own source-bound evidence. This batch does not re-audit every BMT destination. World shaders/streaming, Records/Reports/saves/load order/cross-record navigation, character/dialogue rules, NIF/SpeedTree/Shadowkey/Oblivion PSP/Granny adapters, repacking/DDX/DMP/carving must preserve their existing separate statuses. None is declared newly complete or universally missing here.

All six milestone obligations and original requirement identifiers remain: preservation; builds/shell; browsing/media/operations; native scenes/maps/portraits; domain features; quality/rollout. TB1–TB6, the 512 MiB thumbnail budget, native UI, Windows-first codecs and later orientation/rendering corrections stay applicable. GUI, real animation/material/export fidelity, repository-wide diagnostics/complexity/graphs/duplication, measured bottlenecks, third-party/distribution licensing and locked platform builds/publishes remain separate gates. Selected portable tests do not establish application or release readiness.

**Validation:** portable547 warnings/0errors (5:59.84), Tests1991/0 (4:26.27), Windows859/0 (8:35.31), Map2DProfiler16/0 (0:10.65), RendererProfiler17/0 (0:13.15). All five changed-hunk diagnostic sets are empty. Current source/PDB, deployed pairs, PRI and shader packs qualify; the 23-minute batch closed all process/readers/test leases and removed its matching scheduling HOLD. Existing repository-wide warning debt remains. [Qualification](validation/foundation-adoption-20261023.json), [scoped cost record](complexity/foundation-adoption-20261023.json).

Runtime delivery: `cf25683a40db079b47f8f840261f9604bafa46f1` (land), `dcefac4a6c772c81dbd887414cbe5dc89ba86e5d` (disc), `885b48d2e8d2c8f9ef8c47364062511a0f86badd` (nif-and-shared-pin), `d16d93f77b1acc34f28f30e5af202d5f7a3c9cca` (asset-export), `c994a2709cc57aff7bb87a615314f7ea5f2c1083` (asf). No public operation occurred.

Traceability: [original application notes](C:/dev/Multitool/Feedback/BMT-NMT-AMT_Notes.txt), [thumbnail notes](C:/dev/Multitool/Feedback/npc_thumbs.txt), [destination map](C:/dev/Multitool/Multitool.Shared/docs/application-migration-workflows.md), [canonical current record](C:/dev/Multitool/Multitool.Shared/WORKING-STATE.md). Later accepted corrections prevail; this handoff is subordinate to those records.

Exact inputs: [R2 plan](C:/dev/Multitool/BethesdaMultitool/TestOutput/foundation-adoption-20261023/controls-r2/plan.disabled.json), [64-file freeze](C:/dev/Multitool/BethesdaMultitool/TestOutput/foundation-adoption-20261023/controls-r2/source-freeze.json), [three-source repair](C:/dev/Multitool/BethesdaMultitool/TestOutput/foundation-adoption-20261023/r2-source-repair.json), [R1 partial receipt](C:/dev/Multitool/BethesdaMultitool/TestOutput/foundation-adoption-20261023/r1-partial-qualification.json). Committed qualification and cost records reference the original inventories without duplicating source or payloads.

## November 11, 2026: Starfield schema and environment integration

The 81-path candidate over `a8b2b73c2`, retaining Shared
`1733868e9acce5af76b8e813e53f2ebd9c292db7`, integrates
[SF-SCHEMA](formats/starfield-record-layouts-20261029.md),
[FO4-NIGHT](formats/fallout4-hdr-imagespace-20261029.md),
[SF-LAYERS Part A](formats/starfield-ce2-layered-shading-20261029.md),
[SK-SPAN metadata and wording](formats/shadowkey-6r51-zone-textures-20261026.md),
and the [xEdit attribution and MPL-2.0 notice](../THIRD_PARTY_LICENSES).
The environment-option comment now identifies Fallout 76's opt-in stand-in;
Fallout 4 uses its recovered image-space route independently. The two inherited
paths are excluded from the candidate. The exact
[r4 source scope](../TestOutput/resume-fo4-materials-20261111/runtime-source-scope-r4.json)
records their identities alongside the owned paths.

[Generator r2](../TestOutput/resume-fo4-materials-20261111/schema-generator-r2/generator-result.json)
passed 122 cases: 202 records parsed, zero parse failures and zero unexpected
recursive unknown members. SF1-only constructor factories reduced the generated
C# to 860,946 bytes while preserving expanded schema metadata/order and fresh
allocation; all seven legacy generator output identities remain unchanged.
The generation uses the pinned xEdit definitions, not a Starfield executable read.

[Runtime r3](../TestOutput/resume-fo4-materials-20261111/combined-runtime-r3/)
passed the locked Fast portable/test build (30 warnings, zero errors; 3m07.29s),
531 focused cases, five original Fallout 4 cases, the layer source check,
the original layer census, five windowless GPU cases and the layer shader-compile
case, all without skips. The small-master loader case passed; the full declared-gate
census failed on GPOF value-arm selection and SECH echo markers. That failed result
is retained. The subsequent decoder correction uses the qualified GPOF layout's
TNAM selector and leading echo markers, with generated-schema regressions and a
[targeted original replay](../tests/BethesdaMultitool.Tests/Core/Formats/Esm/RecordModel/StarfieldSchemaParseIntegrationTests.cs).

Current [r4](../TestOutput/resume-fo4-materials-20261111/combined-runtime-r4/)
passes the locked portable/test build (30 warnings, zero errors; 3m06.08s),
all 51 affected decoder cases, the targeted 20-record original replay and both
full declared-gate census/small-master cases across all 14 masters (7m08.591s).
The Windows build passes with 47 warnings and zero errors in 5m04.68s.
Every test phase has zero skips. Final source/inherited-file checks pass; this
checkpoint commits the 81 owned paths plus this handoff and preserves the two
inherited paths and peer documentation. Previously passing r3 shader, GPU and
unrelated behavior phases are reused; they were not rerun for the decoder fix.

The declared Starfield gate covers the documented layouts and decode checks;
it does not establish full Starfield semantics or fidelity. Layer Part A supplies
CPU/HLSL preparation; the renderer still draws layer 0. Shadowkey span metadata
and wording do not implement screen-span drawing. The xEdit notice preserves the
upstream terms and source directions; actual delivery source availability remains
a release obligation. GUI acceptance, other-platform qualification, Full analyzer
and release quality, broader fidelity and the separate slow-open measurement remain
open. This batch does not supersede those limits or the historical qualification above.


## November 11, 2026: Fallout 4 terrain CLI and material references

The twelve-path follow-up over `575b80b96`, consuming canonical Shared
`765d29a9f6d45dc93af05bafb18564c44dba57fb`, admits standalone original Fallout 4
terrain capture through the existing modern weather, GMST, IMGS and HDR route.
The authored two-hour daylight extension participates in both lighting and
imagespace selection. Explicit imagespace choices remain atomic, neutral `none`
keeps its existing behavior, and placed references/load-order inputs remain
refused until their separate implementation qualifies.

The first actual capture exposed an omitted source binding: LTEX `0014EC5C`
links TXST `0014EC5E`, whose MNAM names `Landscape\Ground\DebrisGroundTile.BGSM`
without an inline TX00. TXST now retains that path; the existing shared terrain
lookup returns it when inline diffuse is absent, and the existing asset/material
resolver loads its actual diffuse. Existing inline texture precedence and strict
missing-material failure are preserved. LTEX.MNAM remains its distinct MATT ID.
This also repairs the shared lookup used by the GUI; actual GUI acceptance is
separate. Normal-map extraction from this material and full material parity are
not claimed by the diffuse repair.

The initial candidate passed105 focused CLI cases and one original Commonwealth
case, portable79warnings/zeroerrors3m58.24 and Windows48warnings/zeroerrors5m29.29.
The material repair passes39 affected cases (5.432s) and the augmented original
case (14.388s), all with zero skips. Its corrected portable build passes
30warnings/zeroerrors3m22.65 and Windows47warnings/zeroerrors5m09.04. The unchanged
105 CLI cases are reused rather than rerun. Frozen source identities and logs are
in [material-r2](../TestOutput/resume-fo4-night-cli-20261111/material-r2/).

Two actual1920x1920 windowless captures pass using original Commonwealth cell
(7,-4), hour21.5, CommonwealthClear and automatic imagespace, with the same
orthographic fit and texture inputs: normal recovered Fallout4 display and a
child-process-only ACES control. Nine selected texture/material reads resolve,
including three original BGSM references. Both images were visually inspected;
the Fallout4 display retains lighter dusk detail than the control. They show
terrain only, without placed objects, water, fog, sky, shadows or local lights.
This is CLI capture and selected source-binding acceptance, not complete world,
GUI or original-game visual equivalence. Current clean consumer integration,
Full publish/diagnostics, Linux and remaining fidelity gates retain their own
open status. Both inherited paths and peer documentation remain preserved.

## November 11, 2026: Fallout 76 terrain selection and CLI reporting

The frozen 26-path terrain package A is integrated unchanged, consuming canonical
Shared `0a91f0be3b2a1b50628748b193af70395e1e3ef6`. It adds bounded H2 terrain
selection, coarser BTD patches and optional `world lod --terrain` reporting.
Existing output without `--terrain` remains unchanged.

One locked Fast portable build passes with 97 warnings, zero errors (8m20.56s).
All 136 test executions / 135 distinct cases pass without skips: fixture 1,
terrain/CLI 67, existing behavior 36, image/export consumers 10, original terrain
17 and original object selection 5. The Windows application build passes with
48 warnings, zero errors (18m27.35s); source and compiled-copy guards pass with
no MSB3026. Evidence: [FO76 terrain A](../TestOutput/resume-fo76-terrain-a-20261111/).
The test admission used 2 GiB managed heap / 4 GiB commit headroom; Windows used
3 GiB / 4.5 GiB, both with one node and the unchanged 1 GiB physical floor.
Only waiting wrappers were retired before these workloads started; no failed
compiler attempt or repeated passed test phase is hidden by those adjustments.

This accepts selection, patch construction and reporting, not native terrain
rendering or original-game visual parity. The H2 level mapping and Fallout 4
split rule remain inferred for Fallout 76. Edge clamping, two stray fold-end
triangles, distant water, fade and shadows retain their recorded limitations.
Native world view package B is separate. The three inherited AGENTS, actor-speech
and failed L1 Blender-count paths remain byte-exact and outside this commit.
