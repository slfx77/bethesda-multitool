# D-2, Arena XMIDI and palette consumer qualification — October 16, 2026

The bounded consumer checkpoint passes and is committed locally:

- `213882c0`: D-2 missing companion-binding handling and deliberate exact Shared `8a72ce17` adoption.
- `076f176b`: Arena XMIDI 120 Hz scheduling and explicit loop-export policies.
- `83a8d9f3`: Arena screen-palette routing, CLI override and localized preview selection.

The builds ran at BMT `6ccc8ea4` plus exact working-source hashes. Portable snapshot `250140a9` and Windows
successor snapshot `1b6ed644` distinguish the one GUI-only signature correction. All qualified runtime source
bytes remained identical through the three commits. Nothing was pushed or released.

| Check | Observed result |
| --- | --- |
| Full portable/test build | 2,400 warnings, zero errors; no introduced-line, analyzer-crash or locked-copy findings; 29 source/PDB bindings and deployed payloads match. |
| Full Windows successor | 783 warnings, zero errors; same diagnostic gates pass; 13 source/PDB bindings, six deployed payload hashes and embedded resources match. |
| Selected consumer tests | 444 executed, 444 succeeded, zero skipped/failed; 29 process exits are zero. Includes 103 retail executions. |
| Separate Morrowind P74 follow-up | Two executed and succeeded, zero skipped/failed, exact unchanged retail fixture. |
| Windows-only correction continuity | All 216 before/after hashes match, including 29 portable sources, 62 payloads and prior test receipts. No test replay was needed. |

The 444 cases comprise XMIDI 110, palette 229, D-2/material/domain 59 and other affected publication/input/UI
metadata checks 46. XMIDI includes serialized output against 177 independent schedules and a 107-sequence CD
census. Palette coverage includes 47 new cases and 182 existing regressions, with 101 retail executions. These
internal references and subsets are not additional test executions. Separate Python oracle checks passed 123
unittest cases and 169 synthetic expectations.

The first portable build was rejected for nine introduced diagnostics. The first Windows build was rejected
for CA1068 despite zero errors. Both remain preserved; reviewed corrections preceded accepted qualification.
The lower Windows warning count is not a claim that 208 warnings were fixed. Independent audits confirm the
portable/retail outcomes and exact Windows successor; scoped post-build UI review finds no introduced actionable
issue.

GUI palette interaction, screen-reader/theme/DPI/rapid-switch behavior, synth/listening, native parity/admission,
saved Blender, full-suite/final platform and publication gates remain open. D-2 does not complete existing
companion-derived image preservation. S0b remains separate and rejected at its native GC gate.

The [machine-readable receipt](codex-bmt-consumer-20261016.json) binds source snapshots, commits, corrected and
rejected builds, tests, continuity and independent review. The [P74 receipt](codex-p74-retail-20261016.md) records
its separately qualified retail scope.
