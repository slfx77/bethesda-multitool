# UI discovery import recovery

Discovery attempt 2 ended **a441fe/1** after normal admission at 6.038 GiB free
physical memory and 49.684 GiB commit headroom. `test_stage` immediately raised
`NameError: os is not defined`. No application discovery or test child launched.
The wrapper and Python worker exited 1, the worker was absent and the lease was
released; no watchdog, cleanup intervention or cleanup failure occurred.

Receipt `efa8925e` and the five-file [failed-attempt archive](evidence/bmt-ui-discovery-attempt2-failed-20261018.zip)
preserve the actual failure. Archive SHA256:
`959422e3c6eca85ec0061fee1cdae6ca7ce3d81ffba5f54db04acf5284a92cda`,
6,874 bytes; full readback passed at `9fe63b/0`. After observed closure, the
three result files were moved intact into `discover-failed-20261018T162518Z`
at `83fe39/0`. The original root terminal journal retains the failed exit.

The narrow correction is staged in
`TestOutput/codex-ui-runner-import-recovery-20261018`, manifest
`4763f34952b45ba496b7b40a6fddc5358b11e0ad92494c7664f4d7c7bc26cab9`.
It supplies the missing standard-library `os` binding to the unchanged original
module, preserving every existing function and acceptance predicate. The
wrapper keeps original source/payload guards, normal admission, deadlines,
memory limits, process cleanup and exact UID/result checks. It additionally
binds the corrected entry and independent review before and after execution.
Original application source, pin, build and verification remain unchanged.

Three extracted-guard controls passed at `98ea64/0`; wrapper syntax passed at
`e07925/0`. These controls reproduced the original NameError, refused execution
without admission, and reached the next statement with admission. They imported
no application runner and launched no process. All six candidate members and 85
references matched at `8939b2/0`. The seven-file [source archive](evidence/bmt-ui-runner-import-recovery-source-20261018.zip)
is 15,062 bytes, SHA256
`ec0dc37194a19ebbf3a9b52398266837d32decbd02d4f4b688f70bccbba4f029`,
and passed complete readback.

Independent whole-source review `3d95bdf3` accepts the correction with no findings.
Root checked all six members, 85 references and the review's complete source
inventory at `01e894/0`; intake `b01745db`, actual binding `c7ffbec2`.
The [review/binding archive](evidence/bmt-ui-runner-import-recovery-reviewed-20261018.zip)
passed full readback: three files / 9,337 bytes, SHA256
`e966a8f10465eb277effe75e1636bfd365b845684193a64e7c583a9bfe59c4b9`.

Foundation's OTV terminal release was consumed and Bethesda claimed the next
normal window at `1ed5d6/0`. Corrected discovery ended `a7be48/0`: 29 closed
children, 152 source methods and 200 unique selected UIDs. Synthetic execution
ended `82cfc3/0` with 197 passed; retail ended `5d5bc0/0` with three passed and
fixtures enabled. Total: **200 executed / 200 succeeded / zero skipped / zero
failed**. All wrappers and workers exited zero and released their leases.

Root reparsed results and compared complete before/after payload and recovery
objects at `b13092/0`, `acf6b1/0` and `15ce16/0`. The inherited PowerShell
serialization-depth warnings remain in console history; the additional full
object comparison passed. Independent saved-runtime review `44f28844`, audit
`1a164f/0`, accepts these results without findings. Root verified all 311 saved
evidence hashes at `ffa265/0`. The [independent runtime review archive](evidence/bmt-ui-import-recovery-tests-peer-review-20261018.zip), SHA256
`eef2d03e7ce8935620756adee4f4db4b63dbcae75c32a2677b1950d8875c994d`,
passed full two-file readback at `e6bfa7/0`.

The [discovery archive](evidence/bmt-ui-corrected-discovery-20261018.zip), SHA256
`a361e1846277e6ea56a4c3ce55da8f99ae5543e9bcd1a23dca6b516f1fbbc5a1`,
and [test archive](evidence/bmt-ui-corrected-tests-20261018.zip), SHA256
`40de6f9570076e4dbbc4303612795f0b391ed81b8ca15f0473705da6b6f7ced6`,
passed complete readback. Original failed and interrupted attempts remain
separate. The success-only journal records the actual accepted sequence.

Full Windows build started at `f05136`, session `33796`; its terminal result,
source/assembly verification and full managed qualifier remain pending. Final
acceptance must retain the corrected entry's binding alongside the original
full qualifier. Current owner UI permission remains valid; fresh desktop
evidence follows qualified payloads.


## Combined managed qualification accepted

Full Windows build `26a920/0` passed with 779 warnings and zero errors under normal 6.901 GiB physical / 55.873 GiB commit admission, Full analyzers, isolated compilation and one node. Source before/after objects match in full. Verifier `37f308/0` accepted 31 source documents, 375 retained payload hashes, six copied Shared dependencies, fresh application Csc and generated-resource/deployment checks. No blocking or changed-line diagnostics; six diagnostics remain on unchanged owned lines.

Final qualifier `455ed2/0` accepted both payloads and all 200 cases. Qualification SHA256: `f5aed04cb40c10320d2c8d1fd9500e8fefd794cac04330dc431cdcdf02b47b60`. Supplemental root intake `4167e567` at `2ab8ab/0` binds the corrected entry and full before/after recovery objects. Independent review `364e9d9f` (`07a27f/0`) accepts the saved managed evidence. The [14-file combined archive](evidence/bmt-ui-combined-managed-20261018.zip), 862,260 bytes, has SHA256 `aa1aefa174ffda6044f3a91b5f663bbf86ac14a3feeb5f71eb314f498a3a1524`; complete readback and all 38 peer evidence hashes passed `fda4d7/0`.

This accepts the source-selected managed batch. Native interactions, full lifecycle/performance/platform acceptance and visual owner review remain separate. The current source/pin are unchanged; manual GUI capture follows under the persistent owner authorization.


## Native BAR capture and layout finding

On the same frozen source and exact Shared pin, the application opened the PS2 BAR level through Explore > Assets and rendered 540 nodes, 168,441 triangles and 562 textures. Notes started collapsed. Expanding Notes reduced the 402-pixel-wide renderer from 269 to 56 pixels high; collapsing restored it. This is a layout defect, and visual acceptance remains open. Two original GUI screenshots and the application's own Save image PNG are retained in `docs/review/evidence/ui-20261018/`. The screenshot byte format is JPEG despite the original `.png` filenames; the native Save image output is PNG (402 × 269).

Monitor session `87242` ended at actual `00bc0c/0`. Receipt `31db419bf7592b7d54fb5b2a88aa18def0a866a929d2ef71d666473d8aebdaf9` records original PID 66164 exit 0, normal 6/4 GiB admission, same-thread lease release at 17:26:15 UTC, no kill, no manual resolution and no failures. Fresh window inventory contained no BMT window; both original app and monitor PIDs were absent. The combined shell observation `8caa09/1` returned 1 because its final Get-Process found neither PID; it is an absence observation, not a failed application exit.

Root intake `7a33e3d0` at `27773b/0` compared both complete admission gate objects and all 375 current payload hashes. All match. The [12-file native capture archive](evidence/bmt-ui-native-capture-20261018.zip), 339,374 bytes, SHA256 `4f9aac79fba60a7e198689723a07691d81ed046d668d0cc00b7d770bcb2cad87`, passed full readback. The monitor's acceptance covers process ownership and closure; it records GUI acceptance false. No new managed tests ran during this capture.

The Foundation normal-window request raced the already admitted native owner. Canonical timing clarification `670e69/0` preserved the active lease; actual closure/release was published at `6d3535/0`. No BMT heavy workload is queued. A narrow Notes layout correction, independent review, another qualified capture and owner review remain next.
