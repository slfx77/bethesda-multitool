# Scene7 build findings and staged repair

The Scene7 Full test build succeeded, but verification rejected two warnings in
the new test. No Scene7 test, image capture or visual acceptance ran.

At BMT `dd879762c` and exact Shared `8a72ce17`, the independently reviewed R6
qualification `73a4b023` and extension R4 `b7830dca` were authorized and applied.
The one-file addition bound source snapshot `7587b315` with 11,621 inputs. All
55 parser controls passed. Build `349635/0` used Full analyzers, isolated
compilation, one node and disabled project-reference rebuilding. It completed
with 1,856 warnings, zero errors, child/wrapper exit zero, no watchdog and a
released coordinator lease.

Verification `69ae7c/1` bound 39 source documents, then rejected S6618 at test
line 115 and CA1861 at line 193. There were no analyzer crashes, errors or
locked-copy findings. The failed verification and original source remain
preserved; the build is not an accepted quality checkpoint.

The staged R7 repair changes only this test's invariant label formatting to
`string.Create` and moves the same six constant diagnostic strings to a static
readonly array. All assertions, observations and image checks are unchanged.
The staged source hash is `ac76091a`; the applied source remains `d21fa423`.
Root audit `c0b05d/0` checked all 11,621 current inputs, 452 immutable parent
artifacts and seven bounded positive/negative checks. The new transition
requires the exact rejected source and actual successful-build/failed-verifier
terminals, 100 unchanged production payloads and 387 Windows reuse files.
Exactly six rebuilt test outputs are excluded from production carry-forward.

Independent review is requested for qualification R7 `45484ea2`, extension R5
`dd825dac` and gallery R3 `a1b6512a`. The build, verifier, parser controls,
process handling, runner and final qualifier are unchanged. R7 has no actual
authorization, source application or workload yet. Its next steps are exact
review binding, one-file repair, Full rebuild/verification and one enabled
Scene7 observation producing the actual selected PNG.

The gallery successor also corrects an obsolete requirement for 143 fresh
poster tests. It binds the actual accepted parent: 134 historical synthetic
successes plus nine fresh passes. Original 143/140/0/3 stays rejected. Ten count
controls passed (`74e4a1/0`). Existing eight cards, five feedback records,
66 recovered answers and media remain untouched. Gallery generation and
server activation have not occurred.

Archive `5dfe36bd` preserves 172 evidence files plus inventory, including the
actual R6 attempt, its independent source review and the unapplied successors.
Full source/ZIP readback: `364cf7/0`. No binaries or corpus media were copied.
The separate [P82 output audit](codex-p82-runtime-notice-reconciliation-20261017.md)
matched 611 declared third-party assets and 14 build-content copies; its
independent review and final publication checks remain open.

Scene7 counts are **0 executed / 0 succeeded / 0 skipped / 0 failed**.
Native rendering, owner appearance, general performance and the full adopted
cut 1c/cut 2/Phase F program remain open. No Shared pin, production source,
desktop session or public release changed in this batch.
