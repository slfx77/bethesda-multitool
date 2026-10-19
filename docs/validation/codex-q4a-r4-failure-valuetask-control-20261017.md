# Q4a R4 failed build and focused compiler correction

The R4 Full portable build failed: **2,392 warnings and two CS1061 errors**, actual child/wrapper exit 1 (`6985c7`). The added `.AsTask()` calls were invalid because `PrepareAsync` already returns `Task<DaggerfallQuestPreview>`. The original S5034 remained. No application tests or Windows build ran. No watchdog intervened; the original process exited and the coordinator lease was released.

The post-failure source guard (`d0e451/0`) matches all 11,629 inputs at HEAD `a2ecd0701`, exact Shared `8a72ce17`, snapshot `d09684e0`. The historical source review missed the return-type error; it is preserved rather than rewritten as a successful repair.

Four isolated compiler observations retain the actual Full csc references, analyzers, configuration and serial compiler response. Private single-file outputs preserve the friend-assembly name. These are compiler controls, not project or runtime qualification:

| Observation | Actual exit | Result |
| --- | --- | --- |
| Initial baseline `da2f73` | 1 | Two CS2001 setup errors from lost comma-path quoting; invalid control, preserved |
| Correctly quoted baseline `ff6448` | 1 | Reproduces both CS1061 errors and S5034 |
| Named Task candidate `439f3b` | 0 | Removes errors; S5034 remains, rejected |
| Single-consumption candidate `bb7905` | 0 | No test-file diagnostics; only isolated-assembly CA1016 |

The final candidate removes the two invalid conversions, starts both exception observers, and awaits each returned ValueTask exactly once. Both Prepare operations have already started and passed the two-operation barrier; all original assertions and attributes remain. It is unapplied, awaiting independent review and coherent R5 staging. The coordinator used normal 1 GiB physical / 4 GiB commit admission; watchdogs remained in effect. Every control released its lease and its original process exited without cleanup intervention.

Next: independently review the exact candidate and successor helpers, rebind current source, apply, then run the unchanged Full portable build, fresh producer/PDB/deployment checks, all 61 original cases, and Windows qualification. The heavy window is released while source staging is pending. No new owner media or GUI acceptance was produced. Full cut 1c, cut 2 and Phase F remain open.

The companion JSON and lossless archive retain exact receipts, failed attempts, source bytes, arguments, logs and a fully verified inventory.
