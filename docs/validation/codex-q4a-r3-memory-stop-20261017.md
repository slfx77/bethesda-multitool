# Q4a R3 application and memory-stopped build

The independently reviewed R3 package is applied. Its only source change renames
the outer `Subrecords` constant and two uses to `MaximumSubrecords`; the value
32,768 and `TextAdmission.Subrecords` remain unchanged. The other eight component
files and all 61 test identities are retained byte-for-byte.

Source: `a2ecd0701cf6d197e664161d6b35e0cc1321d9af`. Exact Shared: `8a72ce177b087e3de5b90d95fc0e5a29fac032cf`.
Applied snapshot: `da42a5e986d2933925389fc26e820a2e9f01cd0f371caf2e4ae73f3e31bcf9b0` (11,629 source inputs).

Independent review `905b9e/0` matched all 40 sealed files, nine current preimages,
45 historical references and the exact source/helper patches. The initial review
comparison failure `3a46e9/1` is preserved; it compared CRLF source text to an LF
patch. Normalized patch comparison and exact source-byte checks then passed.
Binding `e7e6b1/0`, full preflight `f7f569/0`, 45 parser controls `f04b8a/0` and
application `d3cace/0` passed. Source review does not supply runtime qualification.

Full portable build `9c0f57/1` ran from 23:16:02 to 23:30:19 UTC on October 17.
It reached test compilation before the unchanged physical-memory watchdog stopped
it. Admission had 10.701 GiB physical memory and 49.298 GiB commit headroom. The
final sample had 0.460 GiB physical memory, 42.422 GiB commit headroom and 1.897 GiB
process-tree private memory; sampled peak tree private memory was 4.324 GiB.
Child exit was -1 and wrapper exit was 1. The original process is absent, the lease
is released and cleanup failures are empty. Four final sampled PID/start identities
were separately confirmed absent (`863e9d/0`). This observation covers those identities.

The partial log reports no authored-line diagnostics, but compilation did not
finish and there is no accepted current payload or complete analyzer total.
Application tests: **0 executed, 0 succeeded, 0 skipped, 0 failed**. No Windows
build, native run or new media evidence was produced. The previous R2 memory stops
`9786bb/1` and `30440b/1`, and original failure `63f479/1`, remain separately preserved.

Post-stop source guard `4f5d5a/0` matched all 11,629 inputs. All 29 dirty runtime/test
paths still match the applied snapshot, the index is empty and the Shared pin is
unchanged. HEAD is retained so the existing binding remains usable; this checkpoint
does not create a documentation commit during the unfinished qualification batch.

The [evidence archive](evidence/bmt-q4a-r3-memory-stop-20261017.zip) contains 132 evidence files
plus inventory, with full byte readback. SHA-256: `aa71bcb6067dd92fb903a1014347e930034f155b7b2ff47fbf6756ed9509d1fa`.
It preserves the package, independent review, root binding/application, controls,
closed build logs, actual terminal journal and post-stop checks. Historical parent
archives remain authoritative for their own results.

Next: use a sustained capacity window for another normal-admission attempt, first
preserving the stopped build directory explicitly. Keep the Full analyzer profile,
isolated compilation, one node, original watchdogs, fresh producer/PDB/deployment
checks and all 61 cases. Do not treat the partial log as an acceptance. Cut 1c,
cut 2, Phase F, UI wording and other staged packages remain open.
