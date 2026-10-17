# A3 map-pane repeated-close correction

The staged Arena integration can reject the next install after a source closes twice.
The second call sets its closing flag again and returns an already-completed task;
attachment then refuses. A four-line candidate returns the completed close first.
Failed and canceled cleanup still retain the same owners for an explicit retry.

The diagnostic compiles the actual full pane source with handwritten API doubles and
runs on one synchronization-context thread. Original: **10 executed, 8 succeeded,
0 skipped, 2 failed**. Corrected: **10 executed, 10 succeeded, 0 skipped, 0 failed**.
Both original failures are reproduced at the pane's attachment guard. Original child
exit 1 is preserved; the diagnostic supervisor accepts that exact failure population.
Corrected child/wrapper exits are zero (`bad775/0`). Source/PDB and just-built assembly
hashes agree. Concurrent callers, fresh-source close, failed/canceled source cleanup,
host failure and terminal retirement ordering are also covered by the doubles.

Full-profile **SDK-analyzer** diagnostic builds each report eight warnings in the
doubles, zero pane diagnostics/errors, no analyzer crashes or locked copies. They do
not opt into BMT's application Sonar/Roslynator package group and are not BMT Full-build
acceptance. Normal 1 GiB physical/4 GiB commit admission, one node, isolated compilation,
locked build restore and watchdogs were used. All jobs are terminal; leases released.
The initial CRLF staging refusal and malformed restore property are preserved.

Candidate package `90385131` leaves the original A3 package `d6699106`, live source,
twenty dirty runtime/test files and exact Shared `8a72ce17` unchanged. One-file overlay
source is `a4f7ef21`. No application, native WinUI/Shared execution, corpus or desktop
work occurred. Actual native retry and paused ordinary Arena load controls, five-entry
cold/five-warm G1/G2, aggregate residency and consumer adoption remain open.

The Q4a/music and P82 independent source reviews have meanwhile returned clear within
scope: `6dad1292`/`4ed7131c` and `c278b6cd`/`2f14648b`. Q4a live preflight/application,
fresh Full portable/Windows builds and 61 cases are next. P82 publication remains later.

The [evidence archive](evidence/bmt-a3-pane-close-retry-20261017.zip) preserves 60
files plus inventory, including source, diagnostic projects/locks, original failures,
logs, both peer reviews and affected ledger versions; binaries are excluded.
SHA-256 `ae4733e5019e4edcc2294d0e2cb2b5c1d45da4edbae6990ebada411bf6deff6f`. Full byte readback matched every member.
Independent A3 overlay review has now returned: manifest `fe8e3fa3`, review
`50fb3ec6`, static review accepted and runtime acceptance false. The peer matched
all 45 sealed inputs and the four-line delta; it inspected the recorded diagnostic
outcomes without replaying them. Root verified the returned review inputs (`459bdf/0`).
The [returned-review archive](evidence/bmt-a3-pane-close-review-20261017.zip), SHA-256
`cf85d4ae52854119a7dfb90280832569e04efa26ac514c7bb0c8b6c1d966ca73`, preserves
four files plus inventory with full byte readback (`5516a8/0`). The overlay still
depends on the unapplied A3 parent. Native acceptance and the complete adopted
program remain open.
