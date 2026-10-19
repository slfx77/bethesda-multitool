# Severity and D1 source preservation, 2026-10-18

The reviewed severity candidate, independent product review, final test-scope receipts and D1 reconciliation are now preserved in new evidence archives. Originals remain unchanged in TestOutput. These archives preserve source/application provenance; they add no build, test or native acceptance.

| Archive | Source files | Source bytes | ZIP entries | ZIP bytes | SHA-256 |
| --- | ---: | ---: | ---: | ---: | --- |
| [bmt-scene-note-severity-reviewed-applied-source-20261018.zip](evidence/bmt-scene-note-severity-reviewed-applied-source-20261018.zip) | 51 | 1103477 | 53 | 279538 | `2891d8ba8e03b0d2de9d73b2072b76b6402722406bbc0dcdc07ea34ff4834b3b` |
| [bmt-d1-d07-reconciliation-20261018.zip](evidence/bmt-d1-d07-reconciliation-20261018.zip) | 4 | 52061 | 6 | 16805 | `a67e840bb81800e54a97e258bf54b85a8ef6dad3a683a1c23ffc652816031cc8` |

All 55 source files and four archive metadata files were decompressed and compared byte for byte and by SHA-256: **59/59 readbacks**, zero CRC/hash/byte mismatches. Each ZIP contains an internal archive manifest with every input path, size and hash. Existing candidate, reconciliation, review-audit and test-selection seals were checked against the captured bytes. The [preservation receipt](evidence/bmt-scene-note-severity-d1-preservation-20261018.json) records the exact counts and hashes.

Severity provenance includes the 19-row application journal (`e25e798d…`, 17 files applied), the exact 421-byte root-journal snapshot (`f14365b5…`: shared-adopt `2085eb/0`, severity-apply `759df2/0`), adoption receipt (`28768ec9…`) and adoption stages (`e20e7966…`). The accepted independent product review is `929c4589…`; candidate is `371d9445…`. Final test selection is 53 methods / 67 source-expected cases (64 synthetic, three retail), awaiting actual execution/discovery at the time of those receipts. The provisional selection and its final successor are both retained.

D1 reconciliation manifest `1cf98e25…` retains all 32 comparisons to qualified Shared d07: 11 unchanged bases, six changed bases, 15 additions absent and zero integrated candidate files. D1 remains unapplied; 162 historical authored cases are not executed results. The reconciliation archive references the preserved older D1 package/reviews without recopying them. Adoption's large before/after source inventories are likewise referenced by their original receipt, not copied in this bounded archive.

No production, pin, index, ledger, continuation or mailbox was changed. No build, test, helper import or native/UI execution occurred. No original was removed.
