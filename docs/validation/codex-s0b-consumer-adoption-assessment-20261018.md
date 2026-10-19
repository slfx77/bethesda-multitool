# S0b/A3 consumer-adoption assessment — October 18, 2026

The independent static assessment recommends **Shared `63bdb56a8dc07e63085a2d164a2e8282d68fb599`** for the next deliberate S0b/A3 consumer qualification, after the current UI qualification settles. BMT's consumer pin remains **`8a72ce177b087e3de5b90d95fc0e5a29fac032cf`**. No source or pin was applied, and no build, test, GUI or coordinator operation ran for the assessment.

At the assessment checkpoint, BMT HEAD was `a2ecd0701cf6d197e664161d6b35e0cc1321d9af` with an empty index and clean Shared checkout. Canonical Shared HEAD was `4ab642c43849c0413ecf9f23b4ba617b737d7b18`; its six dirty paths are preserved in the assessment record and were left untouched.

| Proposed endpoint | Range from BMT's pin | Consumer significance |
| --- | --- | --- |
| S0b receipt tip `fe760af4` | 54 paths; 23 under `src/` | Same runtime source as S0b integration `d14adee7`; lacks the regional producer required by saved A3. |
| Recommended `63bdb56a` | 67 paths; 25 under `src/` | Includes `RegionalMapRasterTileSource`, buffer retirement and the declared-level constructor used by A3. |

The assessed range preserves existing public map-control calls and borrowed tile access while adding consumer-owned tile leases and streaming lifecycle handling. Cache caps remain per visible layer; the idle pool remains **48 MiB / 64 arrays per streamer**. The narrow ranges change no package locks, central build/package files, license/notice paths or `Multitool.Build.psm1`. No new BMT project reference was indicated. From the recommended tip to the observed canonical HEAD, the assessed Core/WinUI map and map-test paths have zero changes; later renderer, media, project-reference and licensing changes retain their separate adoption gates.

Historical canonical receipts record **12/12** focused S0b managed passes and **17/17** regional-level cases. Earlier **408 managed / 147 native successes** remain their original evidence; none was replayed. All **91** saved A3 package members, **31** addition/replacement bases or absences and **five** deletion bases matched during assessment. Compose the separately reviewed [repeated-close correction](codex-a3-pane-close-retry-20261017.md) with A3; the underlying candidate alone retains that defect.

The proposed A3 cohort contains **149 authored rows across 18 cohorts**, with **zero new executions in this assessment**. The saved R7 preparation has no `manifest.json`, retains older poster/Scene7 authority and documents obsolete 1/4 GiB admission. A freshly reviewed successor must use the current **6 GiB physical / 4 GiB commit** profile and actual UID discovery/results, bound to settled source and exact proposed pin.

Remaining qualification is Full portable app/tests and Windows builds with isolated compilation, one node, fresh producer/source/PDB/deployment correspondence and diagnostic checks; actual affected synthetic and retail cases; ordinary Arena-load shutdown and close controls; and the five-entry directory/disc matrix, including generated CD `CITYDATA.65`, one cold measurement and five warm runs. Preserve G1 limits: added 2D time ≤1 s, allocation ≤512 MiB, peak growth ≤256 MiB, retained ≤128 MiB; G2 added 3D-first time ≤150 ms. Actual screenshots/converted images, aggregate visible-layer residency, pan/zoom/layers, hide/reactivate, source replacement/close, physical DPI and device-loss checks remain separate gates. Final Linux/publish/consumer acceptance follows at settled broader source/pin.

| Artifact | SHA-256 |
| --- | --- |
| [Independent assessment](../../TestOutput/codex-s0b-consumer-adoption-assessment-20261018/ASSESSMENT.md) | `385ff0a2f3dd48bee4e4bb912ba118558ab35083706cca4176e2340c276222e0` |
| [Exact ranges, receipt identities and base checks](../../TestOutput/codex-s0b-consumer-adoption-assessment-20261018/assessment.json) | `36f4e528b2e1fed461c7923fee4d2c11ddda55d37b83d473b5cd5c9789bc2669` |
| [Preserved assessment archive](evidence/bmt-s0b-consumer-adoption-assessment-20261018.zip) | `197c7735faccdce9191110388fda9e98d7c862f607bd3a0dcf77d97e13ceaf86` |

The archive contains **two files / 55,121 uncompressed bytes**; documentation intake read both members at `2afed6/0`. This batch supplies an adoption recommendation and preserved source evidence; BMT consumer runtime acceptance remains open.
