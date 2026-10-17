# Q4a/music first-build repair

The reviewed nine-file Q4a/music component was applied at main `ac3b8d0ea`, exact
Shared `8a72ce17`, snapshot `28c672fa` (11,629 source inputs). The first Full
portable build failed with **2 errors and 2,409 warnings** (`63f479/1`). The two
errors pass xUnit ValueTasks directly to Task.WhenAll. Eighteen distinct introduced
diagnostics include those errors. **No application tests or Windows build ran.**
The child and wrapper exited 1; the original process is absent and the coordinator
lease released. No watchdog or cleanup intervention occurred.

The separate repair is sealed at `e38e2338a1297608fb357731281558df4361320c3cd8eb827b93d121d9577dcd`.
Eight files change within the original nine-file component. The two values each
use AsTask once; remaining changes address the introduced analyzer findings.
Assertions, budgets and the 61 expected test identities are retained.
The full original authored-line diagnostic scope remains required.

Read-only audit `4049e7/0` matched 11,629 current sources, 107 retained prerequisites,
36 source/PDB bindings and 20 pure failure-predicate controls. These are author
checks, not application test executions. Independent repair review, actual source
application, fresh Full portable/Windows producer checks and all 61 successful
cases remain open. Existing historical R6, failed P1 and accepted Scene7 evidence
retain their original scope; the failed build provides no accepted payload.

The [evidence archive](evidence/bmt-q4a-music-first-build-repair-20261017.zip) preserves 184 files plus
inventory: original sealed inputs, actual binding/application/source snapshot,
parser controls, failed build logs/receipt, root exits and the unapplied repair.
Every archived byte was read back and matched. SHA-256
`006c3bde32f9db0bd9d7b19d7fec189a53b629ac9059ebb6e5e0e62703a4ed99`. Build binaries and corpus originals are excluded.

No desktop or native acceptance occurred. A3, P82 and the full cut 1c/cut 2/Phase F
program remain open. The returned A3 source review is recorded separately in its
[pane-close receipt](codex-a3-pane-close-retry-20261017.md).
