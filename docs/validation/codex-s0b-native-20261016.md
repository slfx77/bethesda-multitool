# S0b native qualification — October 16, 2026

**Failed; do not merge or adopt S0b.** The single owner-approved ControlGallery probe ran on isolated source `11568bd5` plus the three frozen aggregate-probe changes, based on canonical Shared `8a72ce17`. It ran from 21:10:27 UTC and completed cleanup by 21:11:21 UTC. The [machine-readable receipt](codex-s0b-native-20261016.json) binds the actual trace, process/watchdog records and deployment guards.

| Result | Executed | Succeeded | Skipped | Failed |
| --- | ---: | ---: | ---: | ---: |
| Native checks | 139 | 138 | 3 separately recorded | 1 |
| Included tile checks | 32 | 31 | 0 | 1 |

The failed check is `tiles-gen2-collections-during-pan`: **23 generation-2 collections in ten seconds, 2.30/s against the 1/s limit**, with 204 tile loads. The counter is process-wide; the trace does not attribute those collections to an individual allocator. All eighteen aggregate-residency checks passed. They do not override the failed pressure gate. The sixteen sampling-candidate rows are measurements and are not blanket parity acceptance.

Both application and outer runner exited **1**. The child exited without watchdog intervention or forced cleanup, was absent afterward, and both coordinator leases were released. Admission was 6.40 GiB available physical memory and 46.87 GiB commit headroom. Exact source and all 651 deployed-file guards matched before launch and after completion. Sampled private-memory maximum was approximately 0.854 GiB; this is a sampled process measurement, not a VRAM or A3 retention result.

The three explicit interaction skips cover native search value, repeated clicks/Inspection selection and native view-mode selection. Physical DPI transitions, device loss, selected adapter, driver VRAM and A3 retail G1/G2 remain unqualified. Fixed offscreen DPI checks do not close those gates. The earlier [managed qualification](codex-s0b-managed-20261016.md) remains bounded to its stated coverage, including fourteen matching baseline failures.

Independent [outcome/allocation review](../../TestOutput/codex-s0b-native-outcome-review-20261016/REVIEW.md) confirms the rejected result, with 1,218 evidence/hash checks across 861 distinct files. It identifies fresh source arrays and straight-alpha conversion copies, while leaving exact allocation attribution unproved. The existing plan promotes the pooled-buffer contract when this gate fails. Next: correct the allocation ownership, qualify the corrected source, then request a new concrete desktop slot. The authorized attempt is consumed; it does not authorize an automatic rerun. Preserve this failed attempt separately from any successor.
