# Poster v5 Windows build — October 17, 2026

The pending Windows production build and deployment verification passed.
No application or test source changed in this batch. The original application
result remains **143 executed, 140 succeeded, zero skipped, three failed**.

Source: documentation checkpoint `8056e6543`, runtime `1de0c3c07`, exact clean
Shared `8a72ce177b087e3de5b90d95fc0e5a29fac032cf`, 11,620-input freeze
`f054da97ce1acf00183d135d9afb9144a953ffe305447618ef61add2b4ed9266`.
The existing reviewed R3 harness `bad637be` ran unchanged.

| Gate | Actual result | Terminal |
| --- | --- | --- |
| Full Windows build, isolated compiler, one node | 783 warnings, zero errors; fresh main compilation | `f59d9a/0` |
| Source/PDB/deployment verification | 30 source documents, four generated XAML/XBF paths, six copied Shared dependencies, 387 payload hashes | `418eb8/0` |
| Diagnostics within the reviewed change scope | Zero introduced-line or other owned findings, analyzer crashes or locked-copy warnings | `418eb8/0` |
| Current receipt/source/pin capture | Unchanged source freeze and exact clean Shared pin | `3b9db9/0` |
| Evidence archive and full readback | 50 evidence files plus inventory; every source and ZIP entry matches | `a8adbf/0` |

The build reported 12 minutes 13.55 seconds. Normal admission required 1 GiB
physical and 4 GiB commit headroom; admission observed 7.779/49.644 GiB. Across
264 samples, tree-private memory peaked at 4.295 GiB, physical availability stayed
at or above 3.602 GiB and commit headroom at or above 45.361 GiB. Child and wrapper
exited zero, no watchdog or cleanup intervention occurred, and the lease released.
Process-absence evidence covers the original launched process handle; the memory
figures are periodic samples, as recorded by the reviewed harness.

Generated XAML checks bind the actual compiler inputs, PDB checksums, save-state
paths and matching obj/embed/deployed XBF bytes. Embedded en-US fallback bytes
and logical resource name match exactly. The 2,501,616-byte PRI and authored
fallback resource-list entry are retained; decoded PRI/XBF semantic parity and
native/subdirectory runtime closure remain outside this build gate.

There were **zero test or GUI executions in this batch**. Whole poster acceptance,
the three failed test cases, useful DAG2 poster appearance, Scene7 capture and
Arena A3 qualification remain open. The staged retail repair is unapplied. A
bounded independent review was requested from Foundation in the canonical mailbox
(`9ca663/0`), preserving every peer byte; Bethesda retains application and workload
ownership. The new media and existing feedback state remain as recorded in the
[media receipt](codex-poster-melty-media-20261017.md).

[Structured receipt](codex-poster-windows-build-20261017.json), SHA256
`6dbf227fddf5414bd264c5b87d6d92a23764d0d303350c8139264fbfe0f9f8f6`.
[Evidence archive](evidence/bmt-poster-windows-build-20261017.zip): 2,032,960 bytes,
SHA256 `4378e1aec75ada1da6da6b3b0dfef00d5dcc2e66aa0b743432eb8415ee49d37c`.
The archive retains the build logs, receipt, verification, reviewed harness inputs,
independent static review, exact root terminal prefix and peer-review request.
Compiled payload files remain in place with their hashes retained. Earlier failed
attempts and package evidence remain in their existing archives and original paths.

Next: complete the independent repair review, apply only its accepted changes,
execute the three repaired facts, and reconcile the prior 140 successful cases
through the saved exact-source/dependency rules. Full cut 1c, cut 2 and Phase F
remain active.
