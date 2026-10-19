# Closed R3 diagnostic triage and cleanup-token candidate

The completed R3 Full portable build reports **2,401 warning events and zero errors**.
Read-only triage `6480df/0` reconciles 4,802 emitted diagnostic lines with 2,400
distinct text lines. Of those, 543 belong to BMT production, 1,847 to BMT tests,
and ten are retained-pin Shared package advisories. One S8949 line at
`FfmpegPipeRunner.cs:79` occurs four times; every other distinct line occurs twice.
These counts describe diagnostic text, not distinct behavioral problems.

The source is R3 snapshot `da42a5e9`, BMT `a2ecd0701`, exact Shared `8a72ce17`.
Only the two repaired R4 test files differ among the diagnostic source files.
No new compiler run or current R4/P77/P78 acceptance is represented.

| Rule | Distinct text lines |
| --- | ---: |
| xUnit1051 | 719 |
| CA1861 | 396 |
| S8969 | 353 |
| S3358 | 217 |
| S1244 | 130 |
| S6966 | 115 |
| CA1859 | 67 |
| S108 | 27 |
| S6444 | 24 |
| CA1068 | 20 |
| S927 | 20 |
| S8949 | 18 |

The separate one-file candidate makes the existing default `CancellationToken.None`
explicit at the three cleanup calls. It preserves timeout, cancellation, ownership
and stream behavior, with an exact inverse back to current source. Seven existing
static test rows remain unchanged; no tests were executed. Initial staging stopped
on a CRLF-specific anchor before writing candidate or live source; the corrected
writer retains the actual source line endings.

The candidate is unapplied and independent review is requested. Output byte caps
and already-exited-parent descendant ownership remain separate open lifecycle
limits. After R4 settles, any application requires Full source/PDB verification
and actual results for the existing cases. The full quality and callable-review
program remains open.

The [archive](evidence/bmt-p77-r3-diagnostic-triage-20261017.zip) preserves 14 files plus inventory; every member was read back. SHA-256 `9f4af5181fc3b0d62e854adb9d90c959c78e46d2dcd910476c71198c046f7442`.
