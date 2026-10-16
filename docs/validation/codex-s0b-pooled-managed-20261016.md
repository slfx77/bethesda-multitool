# S0b pooled raster tiles: managed qualification, 2026-10-16

The corrected pooled implementation passed 408 managed cases: 19 Core lease,
28 Media pixels, and 361 complete WinUI tests. Every selected identity matched
the frozen inventory with zero failures/skips, actual process and wrapper exits
zero, no watchdog or cleanup intervention, and released coordinator leases.
This is managed acceptance; native performance and canonical adoption remain open.

| Full build | Provenance | Warnings / errors | Positive PDB source bindings |
|---|---|---:|---:|
| Core.Tests | Original accepted process reused; new source/payload verification | 732 / 0 | 11 |
| Media.Tests | Original accepted process reused; new source/payload verification | 278 / 0 | 9 |
| WinUI.Tests | Fresh build after the reviewed private-type correction | 35 / 0 | 64 |
| ControlGallery | Fresh pooled build | 563 / 0 | 24 |

All four accepted build logs have no introduced-line diagnostics, analyzer
crashes, or copy failures. Warning totals are observations, not a regression gate.
The initial WinUI CA1859 rejection is preserved and has not been relabeled.

The isolated Shared source is HEAD `11568bd5ae3d864e929f12b9d45ae5c8a8b59717`
plus the explicitly guarded candidate. The corrected 5,025-file source snapshot
differs from the original only in private declarations in MapTileBufferPool and
MapTileUploadMailbox. Neither file is in the actual transitive Core/Media compile
closures (2,285 / 2,016 source paths), allowing the original builds and unchanged
payloads to be reused with explicit provenance. Their original process receipts
still name the original freeze; r2 verification receipts name the corrected freeze.

Exact evidence:

- Managed controls: `ddbc14b1f03a56249930f54f35dbeb480157558ad0ccaf08927a67fe4e108a1a`.
- Corrected snapshot: `81f30654cd29644ff7394fc36f7081cd6f7c9355c53dfba79eacddcf458e5fd1`.
- Managed qualification: `3a4392562d73d4ff9fa4ab5ef95d1ab7cecde737454148418fae809e0c877fce`.
- Original qualification package and rejected attempt remain under
  `TestOutput/codex-s0b-pooled-validation-20261016`; corrected receipts are under
  `TestOutput/codex-s0b-pooled-validation-r2-20261016`.
- Independent exact source/payload/receipt/console/JUnit audit:
  `TestOutput/codex-s0b-pooled-outcome-r2-review-20261016/audit-01.json`.

Process-absence receipts cover the original launched root handles, not arbitrary
surviving descendants. Test private-memory sampling covers the root test process;
build sampling observes the matched process tree periodically. The deployed
managed/root payload qualification does not by itself establish the complete
native/subdirectory runtime closure. Native launcher r2 requires its own full
recursive Gallery deployment freeze and positive nine-document probe binding.

The prior native attempt remains failed at 23 Gen2 collections in 10 seconds
(2.30/sec). Its unchanged acceptance limit is <=1/sec under the same pan. A future
freshly approved native run must pass all 147 checks, the exact three required
interaction skips, all four frame-cost checks, and terminal cleanup. The existing
207 parser controls remain creditable only with exact source/package/receipt and
actual-exit hashes; they are not native evidence.

Physical transitions, device loss, actual adapter/DPI, native residency, A3
cumulative memory/lifecycle acceptance, and canonical Shared adoption remain
separate gates. No prior desktop authorization transfers to the successor.
