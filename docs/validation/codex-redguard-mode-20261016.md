# Redguard bounded mode-path verification — October 16, 2026

The independent A2/A3/A4 experiment supports **52 of 52 conditional mode-path cases**, with zero skipped or
failed cases after corrected checking and independent raw-result review. This is synthetic-callee emulation of
the original executable. Adaptive sky, actual display behavior and visual acceptance remain open. No BMT
production code changed; the context is BMT `6ccc8ea4`, working Shared `8a72ce17`.

The immutable 4,241,144-byte `RG.EXE` has SHA256
`43450fb0fa82091fe4e4e9ad73e16fc35586c1091a25f11cec07d18078255097`, checked before and after.
The maintained coordinator admitted the run at 9.64 GiB available physical memory and 55.68 GiB commit headroom.
The emulator completed in 3.42 seconds, with 75.23 MiB peak sampled private memory and no watchdog rejection.
Its coordinator lease was released; no GUI, game, BIOS or physical input ran.

The first verification attempt remains **rejected**: worker exit 0, checker exit 1, outer exit 1. The checker
overwrote its expected-case map with a request list. The separately preserved correction renames that list and
tests the complete checker across all cases. Its 67 integrated controls pass, including altered inputs and raw
results. It postprocesses the original bytes without rerunning emulation. Independent review imports no candidate
code and verifies all 52 outcomes, all 58 original input hashes and 577 logged synthetic stub conventions.

| Scope | Cases | Supported conclusion |
| --- | ---: | --- |
| A2 resolution selection | 8 | Adjusted selection and requested mode; negative input writes `screen_res=0xFFFFFFFF` but makes no mode call and preserves Perspective. |
| A3 direct dispatch | 21 | Known dimensions, unassigned seeded locals on other branches, fallback calls and same-mode guard. |
| A3 caller/logger chain | 5 | Logging-dependent stale width and pointer-shaped height, with a positive control. |
| A4 mode lookup | 18 | Exact mode matching, banked-only 320×400, VGA/VBE selectors and unsupported/BIOS-failure controls. |

The observed two 307,200-byte framebuffers do not prove arbitrary-resolution safety. The real external callees
remain assumptions. A1/A6/A7, broader B/C/D, adaptive math, viewport/sky behavior, filtering and owner visual
approval still require independent qualification. Redguard's missing-INI default remains an owner decision.

The [machine-readable receipt](codex-redguard-mode-20261016.json) binds the rejected attempt, checker successor
and independent review. The next action is the remaining input/caller/sky verification, before adaptive
implementation or acceptance. All original evidence remains under
`TestOutput/codex-redguard-sky-mode-verification-20261016` and its separate review packages.
