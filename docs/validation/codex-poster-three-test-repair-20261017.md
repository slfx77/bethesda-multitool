# Poster test repair — October 17, 2026

The two independently reviewed test repairs are applied, and all **three fresh
executions passed: zero skipped, zero failed**. The Daggerfall fact ran its entire
17-VID loop. The original run remains **143 executed / 140 succeeded / zero
skipped / three failed**; it has not been relabeled or replayed as a passing run.

Source checkpoint `6af24294f` retains runtime base `1de0c3c07` and exact clean
Shared `8a72ce17`. The complete recorded 11,620-input comparison found exactly
the two reviewed test overlays. Application `2ddc1b/0` binds snapshot
`ad16dba3270a9ef94d7a0b340d2196611be7870f7eb4c4961fe4a7a5b01d6ed6`
and application receipt `913a315c6bccd8530dbf6297c84dc1927d87f55786b402beb3a3c9680c747a2e`.
Production code and the Shared pin did not change in this batch.

| Fresh fact | Result | Actual root terminal |
| --- | --- | --- |
| DaggerfallVidPostersAreThePlayersFrame | 1 succeeded; all 17 named VIDs | `308116/0` |
| FalloutTacticsBinkPosterIsThePlayersFrame | 1 succeeded; death.bik timestamp/pixel sequence | `50db79/0` |
| OnlyASmackerPostersRecipeCarriesAPresentation | 1 succeeded; recipe v5 | `1572a8/0` |

Each selector was discovered separately as exactly one case and ran through the
freshly bound executable, with parsed console/JUnit agreement, normal admission,
watchdogs, child/wrapper exit zero and released leases. The two retail facts had
Bucket B enabled. The repaired expectations retain the original timing and
retired-clock controls; only DAG2 and death use the added measured-sequence helper.

The normal Full, isolated, one-node build passed (`2d5494/0`) with **2,399 warnings
and zero errors**. It naturally compiled the application, tools/Shared,
EsmAnalyzer and tests. Verification `1cb6cd/0` bound **147 source/PDB documents
and 106 payload files**, with zero introduced-line, other-owned, analyzer-crash
or locked-copy findings. This warning total covers fresh producers and is not a
warning-regression comparison with the earlier incremental build. The completed
Windows build was reused explicitly: all **387 payload hashes** still matched
(`e34609/0`), and no new Windows build ran.

Implementation review `33ca8630` accepts the exact retail `a6cb1a3a` and Smacker
`98cc07cf` candidates. Harness review `01284395` independently verified the
generated diagnostic maps and required their exact snapshot/application hashes
at acceptance. The final verifier enforces those hashes. Its first narrow fresh
producer check failed (`f37d3e/1`) on a newly generated apphost; that result and
both earlier supplements remain preserved. The final four-project supplement
`4a1025b6` passed actual verification and eleven rejection/branch controls.
Its separate peer review is requested and was pending when this receipt was saved.

The inherited source-extension inventory omitted tools/Shared/CliStrings.resx.
This batch explicitly binds it, checks its committed Git blob at both source
baselines, and matches the generated resource bytes embedded in the tool assembly.
Decoded source-to-resource semantic parity is not claimed. Process absence and
periodic memory samples retain their documented original-handle/tree limits.

Historical reconciliation `6b9500/0` reproduces all 143 original identities,
counts, process receipts and actual root exits, including the earlier reviewed
checker amendments. **Carrying forward the 140 successes remains unaccepted.**
The current external retail fixture identities are not established by source
hashes. Finish the explicit callable/fixture/producer reconciliation and final
independent review before poster qualification or a Scene7/A3 authority successor.
Native appearance, DAG2 poster usefulness and the full adopted program remain open.

No GUI workload or new screenshot, converted media, audio or video was produced
in this batch. Existing visual/listening material remains on the
[media review page](../review/media-20261017.html).

The [machine receipt](codex-poster-three-test-repair-20261017.json) has SHA256
`969eb62569dc9ea5ea94778d5e335f8f1a1d376a557a479047c6f372a1fe8e7c`.
The [preservation archive](evidence/bmt-poster-three-test-repair-20261017.zip)
contains 121 evidence files plus its inventory, 1,079,435 bytes, SHA256
`16dacd60a6c48e408398127f0617f8f8af05cb99b4f6915a69573f51d142d1e0`.
Creation and complete source/ZIP readback passed `5fe0fe/0`; separate root
readback passed `eee12b/0`. It preserves the
applied tests, candidate preimages, source/review/control packages, build/test
receipts and historical reconciliation, with no compiled payload or corpus copies.
