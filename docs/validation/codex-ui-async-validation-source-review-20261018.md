# Async ZIP validation and application source review

## Discovery attempt 2 stopped before tests

Actual `a441fe/1` reached normal admission but failed immediately on a missing
`os` import. No application discovery/test child ran. The failed receipt,
original terminal journal and preserved result directory remain intact. The
[narrow import recovery](codex-ui-runner-import-recovery-20261018.md) awaits
independent review; the accepted portable build and verification below remain
unchanged. Foundation now owns the released normal window.

## Fresh portable qualification passed

Full portable build ended `d4b99b/0`, with 1,854 warnings and zero errors.
Normal admission, isolated compilation and one node were retained; the process
was absent and its lease released, with no watchdog or cleanup intervention.
Actual verification ended `4e877c/0`: all 66 source/PDB bindings passed, no
blocking or changed-line diagnostics, fresh test Csc, and matching deployed
assemblies. Unchanged application Csc was reused only through the exact saved
producer and current payload correspondence checks.

Build `89538e14`, verification `8fb8a8a2`. The
[portable archive](evidence/bmt-ui-async-portable-20261018.zip) preserves five files /
147,633 compressed bytes, SHA256
`89ef66bc8f7cb1c1be007743c353bd4fec3bd3f2ea2758f733dd27165b716417`;
full byte readback passed `94b8da/0`.

The first discovery invocation lost its tool handle and ended without a wrapper
or result receipt. Direct process inventory `d3d8c6/0` found no remaining worker
or wrapper; its empty output directory is preserved as
`results/discover-interrupted-20261018T161013Z`. Exit status is unknown and it
has no accepted discovery/test outcome. Interruption receipt `ac8e02b3` is retained.
A fresh discovery attempt launched in session 66972 at `4a1dbe`; no source,
wrapper, previous build or verification bytes changed. Actual tests and Windows
qualification remain open. Owner UI automation permission at 11:08/11:09 AM is
saved; no desktop action has started under it.

## R3 actual source transition passed

Actual terminal **1cc982/0** completed the reviewed one-test correction under
normal 6/4 GiB admission. The full predecessor check passed in 175.326 seconds.
Only `SpriteRenderPreservationTests.cs` changed from `0218c77c` to `ef7c223e`;
all 11,630 before/after source inputs match the expected inventory. The worker
and wrapper exited 0, the process was absent and the lease released, with no
watchdog or cleanup intervention. BMT `a2ecd0701`, empty index and clean Shared
`8a72ce17` remain.

Actual application `783c3784`, wrapper `d31d425b`, snapshot `8674056c`, transition
binding `3df820db` and validation binding `1a5e5431` are retained. The
[runtime archive](evidence/bmt-ui-async-source-r3-runtime-20261018.zip)
preserves 13 files / 613,801 compressed bytes, SHA256
`2e33bc82aa0acbca0d2bd776fc2c41e95fc8d67359dd46079b4fc0afdf31eaf5`;
full byte readback passed `f64bc3/0`.

At this source-transition checkpoint, the fresh Full portable build launched
in session 78578. Its later successful build and source/PDB/deployment results
are recorded above; discovery, synthetic/retail tests and Windows qualification
remain pending actual outcomes. Original R2
failure and all earlier receipts below stay unchanged. The separately recorded
P91 process controls have now passed 3/3 (`794a82/0`).

## Preserved R2 failure and R3 preparation

The admitted R2 source operation ended **149c55/1 before mutation**. Its full
predecessor check passed in 217.724 seconds, but the next snapshot read hit the
helper's default 1 MiB JSON limit. The already sealed inventory is 1,877,961
bytes. The test remains `0218c77c`; no mutation observation, application result or
new snapshot was created. Wrapper `054b0984` records process/wrapper exit 1,
no watchdog or cleanup intervention, and released lease. All three recorded
processes were absent at `552353/0`.

Fresh owner R3 `309012c3` changes only that call to the exact 1,877,961-byte
bound. The global JSON default, all other reads, child stream limits, full source
guards, replacement operation and wrapper remain unchanged. Three metadata
controls pass at `a31cec/0`: default limit rejects, one-byte-short rejects,
exact bound loads all 11,630 entries. Receipt `f5b4d9a` remains separate from the
47 unchanged validator controls. Source application and application tests remain zero.

Independent R3 review `f314abd9` accepts the one-line correction with no findings,
composing the original whole-owner review `56b66a39`. Root intake `3d57e671` at
`629d47/0` rechecked all five owner members, 17 references, the 17-member/60-reference
validation packet, exact one-line source and AST delta, and unchanged wrapper.
HEAD, empty index, clean Shared pin and live test preimage still match. Fresh run
binding `df71e1b3` is prepared; the operation has not started. Foundation owns the
GFC validation window. After its terminal release, claim the next normal window
and repeat the complete current-source preflight. Preserve the failed R2 attempt.

Evidence archives passed full byte readback:

- [R2 owner review and actual binding](evidence/bmt-ui-async-owner-review-binding-20261018.zip): three files / 4,420 bytes, SHA256 `e958299cdd4f42cccb0f8b3dc2d2f6b1a599a3711f39fe1d566c03b1fa14d88d`.
- [R2 failed source attempt](evidence/bmt-ui-async-source-r2-failure-20261018.zip): seven files / 10,659 bytes, SHA256 `56aa7d8a46d16ce4241e2860b769c8e1699739139b8f9dbb0f6cd8c2888d7712`.
- [R3 source and size controls](evidence/bmt-ui-async-source-r3-candidate-20261018.zip): seven files / 14,713 bytes, SHA256 `a7828b3c0748f990a17ce72bfe1d0a177d5c0c1c09b5eaa22245e52a1bfdc992`.

- [R3 reviews and fresh run binding](evidence/bmt-ui-async-source-r3-review-binding-20261018.zip): four files / 7,000 bytes, SHA256 `1f80c9571c7e939986572b3738a92f28299efd15bb5e61504f8e0a8d8c3a8821`; full byte readback `dd8587/0`.

## Mixed-case analyzer IDs checked

The Foundation diagnostic-filter finding prompted a targeted audit of BMT's
unchanged sealed parser `1ed4b993`. At `107d96/0`, all five metadata controls
passed: mixed-case `xUnit1051` on an authored line, the same warning outside that
line scope, analyzer crash, locked copy and missing build summary. Zero skipped
or failed. Only the sealed diagnostic function ran; no producer module, source
guard, compiler, application test or desktop was invoked.

Reprocessing the complete preserved UI build log `0e257686` exactly reproduced
all fields of rejected verification `c0791922`: 2,397 summary warnings, 748 unique
mixed-case xUnit diagnostic lines and the same two S6966 findings in scope.
Historical rejection stays unchanged. This establishes that the mixed-case
filter defect is absent from this BMT parser; no parser or product change was made.
The fresh corrected-source build and application tests remain outstanding.

[Audit archive](evidence/bmt-ui-diagnostic-case-audit-20261018.zip): seven files /
4,608 bytes, SHA256 `bee001c0a62879c4b852921563052210f33ef9d8dcb16a692d65ab23f1e655ee`,
full byte readback `2e5194/0`; receipt `87c2ad9d`. These five controls are separate
from the earlier 47 validator controls and the unexecuted three P91 process cases.

## Validation R2 and preserved owner history

Current R2 `51d18443` passes independent delta review `6e227e84` and root composed
review `a68666e0`, retaining complete original review `3001c197`. All 17 members
and 60 references match. R2 restores the full current inventory before historical
checks and repeats it afterwards; admission uses the existing finite, type-safe
predicate. Original 200 selections, fresh test Csc and historical rejected
`c0791922` remain unchanged.

All **47 validator controls passed**, zero skipped or failed: 19 parser controls
at `82372d/0`, 13 recovery controls at `fc0796/0`, and 15 async controls at
`974c81/0`. These are synthetic predicate checks; application test executions
remain zero. Receipt `6128da2b` and the
[control archive](evidence/bmt-ui-async-controls-runtime-20261018.zip)
retain four files / 3,114 bytes, SHA256
`e62d6c75d032f7bab4550abe43a4210e57353cc5f6d4e293f65b385f1deaa833`.
Full byte readback passed `3ea727/0`.

Source owner `74070fff` passed whole independent review `56b66a39` and root
intake `3db9f7ea`. Actual binding `0e52eb4d` preceded its admitted launch in
session 97827. Its terminal failure and corrected R3 are recorded above.
Original owner `4b376f38` remains held; the live test is still `0218c77c`.

The [R2 source and review archive](evidence/bmt-ui-async-validation-r2-source-review-20261018.zip)
preserves 27 files / 99,036 bytes, SHA256
`5ae4f42cae9ac51964c742104f46e789880c567de5a9a4b2ccc4c09d5d0c33e3`.
Full readback passed `18fc37/0`.
Next: consume independent R3 owner review, bind the actual admitted one-file operation,
then qualify fresh portable/test and Windows payloads, discover actual case IDs and
run the complete affected synthetic and retail cohorts. Native/platform gates remain.

## Preserved R1 rejection

The initial root acceptance of validation successor `f7e08618` is withdrawn.
Independent review found that the historical/UID traversal preceded the first
complete current-source inventory guard. The root composed review at `ff8a79/0`
missed that ordering regression. Foundation is preparing a corrected R2.
The staged application owner `4b376f38` is held because it pins the rejected
successor. Neither has been executed. The live sprite test remains `0218c77c`; BMT remains
`a2ecd0701` with exact clean Shared `8a72ce17`.

| Check | Result |
| --- | --- |
| Validation files / referenced inputs | 16 / 57; all hashes match (`f034a8/0`) |
| Original helper files / definitions unchanged | 6 / 15, byte-exact |
| Test requirements | Original 200 source-declared selections retained |
| Test assembly | Fresh Csc required from the current build log |
| Portable application reuse | Exact original producer and current PE/PDB/deployment correspondence required |
| Historical verifier | `c0791922` remains rejected for its two S6966 findings |
| Source controls authored | 19 existing + 13 existing + 12 new |
| Controls executed for this successor | 0 |
| New application/build/test/native executions | 0 |

Root review SHA256:
`964fa5c63b34313d9df647c7ca97159f37c681b036440846078b6240530dad28`.
The review checked all changed/new helper bodies, exact unchanged parent code,
Python syntax, requirements/target inverses, current-versus-saved compiler-line
use, and absence of future source snapshots, bindings and outcome files.

The new application owner `4b376f38` adapts the existing reviewed recovery owner.
It first runs the fixed predecessor current-source check, then replaces only the
reviewed sprite test after checking its preserved preimage. It records the actual
mutation before evaluating the complete new 11,630-input inventory. Its source
snapshot and application result are future outputs, never prefilled outcomes.
Normal 6 GiB physical / 4 GiB commit admission, 600-second child and 1 MiB streams,
1,200-second owner, 0.5/2 GiB emergency floors and existing cleanup remain.
A partial failure requires reconciliation; the runner does not retry or restore.

Canonical publication `14de63/0` (`23f61c3d`) requests the independent application
owner review after the validation successor review and before the P91 adapter
review. Foundation retains the DSP build window. No BMT workload is queued.

The [source archive](evidence/bmt-ui-async-validation-source-review-20261018.zip)
preserves the validation packet, root review and application owner: 23 files /
87,170 bytes, SHA256
`2d01fb9e109b5fad42a7ad726f2c4455665478a2cde71fc798cdecfdde4bd381`.
Full byte readback passed `ddab64/0`. Originals and the rejected verifier remain
separate and unchanged. No new visual evidence was produced.

Acceptance correction `b14f9005` is preserved alongside the original review in
[this correction archive](evidence/bmt-ui-async-validation-review-correction-20261018.zip),
SHA256 `51fd95aaef7a3018b1f6186644dda7e0ec5812facc42087ec336f83e168fd1ee`. Full readback passed.
Canonical publication `fe06a8/0` (`0960dae5`) withdraws the initial acceptance
and holds the dependent owner review. The original source archive is unchanged.

Next: consume the corrected R2 and its complete independent review, adapt the
owner in a fresh packet, execute controls and bind the actual operation. Apply
only during the next released normal window. After actual process closure, record the transition and run Full portable
qualification, fresh discovery, synthetic/retail cases and Full Windows checks.
Native, platform, performance and full-program acceptance remain open.
