# P91 video launcher R1: source review rejected

The launcher candidate `6474657a` has not been executed. Independent whole-source review `b37ca621` rejects it; Foundation is preparing a separate successor. The original candidate, review and earlier passing process controls remain preserved.

Three issues prevent execution:

- The parent creates `runtime/root-stderr.log` before the child checks that `runtime` is empty. Every launch would fail that check.
- Native bridge compilation occurs before coordinator admission and the guarded cleanup block.
- Synchronous issuance and disk-flush work can block the thread that must enforce its deadline. Checking elapsed time after the operation returns does not enforce a deadline.

The review also identifies JSON byte decoding that accepts UTF-16/UTF-32 despite the stated UTF-8 contract.

Root read the whole review at `052d4c/0` and `5e4cdc/0`, then verified all 11 candidate members and 18 references at `522adf/0`. Intake: `TestOutput/codex-p91-video-launcher-root-review-20261018/whole-review-intake.json`, SHA256 `7961d6190f9c24bc34f91d0e0919bebe44da0223f6af4da9bdbd496e0fb10833`.

The [preserved review archive](evidence/bmt-p91-video-launcher-r1-rejected-20261018.zip) contains 15 files / 39,582 bytes and passed full readback at `522adf/0`; SHA256 `3e8f2a094660196396c109b7a237a91d24d4fc8949d81e757fae540eb5333004`.

Application executions in this review: **0**. The [three accepted process controls](codex-p91-video-process-controls-20261018.md) remain separate evidence: 3 executed, 3 succeeded, 0 skipped, 0 failed. Retail video capture and independent output comparison are still pending. BMT remains at `a2ecd0701` with exact Shared `8a72ce17`; this review changed no product source or pin.

Next: independently review the successor, bind its actual source and runtime ownership, then perform the admitted capture and frozen-output comparison. Preserve the rejected R1 without modification.
