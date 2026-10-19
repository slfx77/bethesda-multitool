# PSP post-copy independent review — October 17 UTC

Independent review accepts the saved bounded extraction: 34 controls succeeded, zero skipped or failed; one extraction produced two fixed windows, 428 bytes and 107 word slots, with zero unknown words. Target, worker and outer exits are zero, the owned Jobs drained and coordinator leases released. These are historical executions, not new runs. The source checkpoint was BMT `6744d9d0` / Shared `8a72ce17`.

The review confirms the first callee's masks `0x1`, `0x2` and `0x20000` and the caller-relative store at `+0x1C`. Branch-likely delay slots select flags from false comparison conditions; this is not an unqualified greater-than-or-equal or exceptional-floating-point interpretation. The second callee stores its initially read byte OR3 after pointer stores and reloads. Aliases may matter, so this is not asserted to be a fresh read-modify-write.

The three unresolved saved call targets are `0x208E70`, `0x208DF0` and `0x208F04`. Their bodies, relocation behavior, aliases, ownership, final transforms and native placement remain open. No adapter change or production admission follows. Existing materials implementation remains separate.

Review manifest `468378be2427e9784192261a3b3dcea01646d8202675e2fb12e3d89e430b6730` binds 808 saved-evidence assertions over 57 paths, including full readback of both earlier evidence ZIPs and the corrected `0x00A62824` word. The original transcription error and rejected run remain preserved. The audit exited zero (tool chunk `e80079`), without importing a disassembler or accessing corpus originals. The complete independent report and audit are preserved in the companion ZIP with full readback verification.

See the [root observations](codex-psp-postcopy-observations-20261016.md) and [original execution checkpoint](codex-continuation-checkpoint-20261016-late.md). Their pending-review wording remains historical. This review closes bounded extraction/outcome and saved-word review only, not PSP placement, renderer or full-program acceptance.
