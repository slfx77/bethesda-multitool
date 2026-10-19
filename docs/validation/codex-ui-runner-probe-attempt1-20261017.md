# UI runner probe attempt 1: initial verification timeout

Actual wrapper terminal c2595c/1. The initial existing R5 source/payload verifier exceeded the probe child's 120-second deadline (120.068 seconds). No discovery or application test ran: executed/succeeded/failed/skipped are all zero, and this is not accepted validation. Both child streams were empty; the reason for the slow verification remains undetermined.

Worker and wrapper exited1. The outer watchdog did not fire; the inner child deadline did. Direct child and worker handles retired, both PIDs were absent on subsequent observation, coordinator lease released, and no cleanup intervention/failure was recorded. The 46 synthetic parser controls remain separate successful evidence. No source/pin edits were made by this attempt; a complete post-attempt source/payload guard was not run.

Preserve this attempt before any retry. The next investigation should collect bounded timing/stack data from the unchanged verifier under normal admission. Do not relax or bypass the verification predicates, infer an application pass, or rebuild to hide this failure. R6 source-only authoring and the palette adapter review may continue independently.

Archive `docs/validation/evidence/bmt-ui-runner-probe-attempt1-20261017.zip`, SHA256 `c7c6412c1e6b78e43e1b1cecd40f1f5d6c6992b0b76252942a8841696d53828a`, 8727 bytes, 8 files plus inventory, full readback. The source/review archive remains separate.
