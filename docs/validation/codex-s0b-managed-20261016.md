# S0b managed qualification — October 16, 2026

The isolated S0b successor at `11568bd5ae3d864e929f12b9d45ae5c8a8b59717`, based on canonical Shared `8a72ce177b087e3de5b90d95fc0e5a29fac032cf`, passes its bounded managed checks. Three uncommitted aggregate-cache probe changes are included in the frozen source hashes. S0b is not merged or adopted by BMT. The original source/worktree and its receipts remain preserved.

| Validation | Executed | Succeeded | Skipped | Failed | Exit |
| --- | ---: | ---: | ---: | ---: | ---: |
| Core maps | 142 | 142 | 0 | 0 | 0 |
| Entire managed WinUI test assembly, 17 classes | 314 | 314 | 0 | 0 | 0 |
| Focused Core baseline comparison | 37 | 23 | 0 | 14 | 2 |
| Same focused Core candidate comparison | 37 | 23 | 0 | 14 | 2 |

The 314 WinUI cases already include 58 map cases. Do not add those again. The fourteen Core failures have matching identities, assertions and non-reflection frames at the current baseline and candidate; they remain failures. Both Core Full builds report 773 warnings, zero errors and the same 768 unique diagnostics. This is not a full Core suite or a rerun at the historical parent.

Full WinUI-test and ControlGallery builds report 34 and 563 warnings respectively, zero errors, and no added-line, analyzer-crash or locked-copy findings. Exact source/PE/PDB/deployment checks pass, binding 41 documents for the test qualification and 16 for Gallery. Test runs use normal admission and watchdogs; console results, unique JUnit cases and process exits agree. The machine-readable [receipt](codex-s0b-managed-20261016.json) pins the source snapshot, build logs, verifiers and result receipts.

At this managed checkpoint, the fourteen original and eighteen aggregate native tile checks were unexecuted. The subsequent [native attempt](codex-s0b-native-20261016.md) failed its GC-pressure gate: 31/32 tile checks passed. A successful Gallery build does not establish physical interaction, actual DPI transitions, device loss, A3 first-draw latency or G1/G2 memory/time acceptance. The per-source cache cap counts decoded RGBA rather than driver VRAM. The native attempt's additional guard covers all 651 deployed files; dynamically loaded OS/driver modules remain outside that closure.

Next: correct the failed native gate through reviewed buffer ownership, qualify the successor and obtain a new concrete desktop slot before another probe. Integration and deliberate consumer adoption remain blocked. BMT's recorded pin remains `1d2b9f18`; its separately qualified D-2 working checkout at `8a72ce17` has not acquired S0b.
