# Quest loose-observation source review — October 18, 2026

The four-file correction for QPREVIEW-001 is independently source-reviewed and accepted by the root. It remains **unapplied and uncompiled**. Nine authored test methods declare ten cases; executed/succeeded/skipped/failed counts for this candidate are **0/0/0/0**. No application, corpus or GUI workload ran for this review.

The original finding is an unbounded physical-directory walk behind the quest preview's file-count limit. The candidate adds a concrete `LooseFileSystem.ObserveFilesBounded` operation and routes quest observation through it. One allowance, initialized from the existing **32,768** `CatalogEntries` value, is shared across loose layers. Directory opens and iterator advances, including end probes, consume steps; unmatched prefix entries count too. Active iterators are disposed on completion, cancellation, exceptions and budget exhaustion. Cancellation is cooperative between filesystem calls.

The public `IGameFileSystem`, existing enumeration methods and `GameFileEnumerationPage` contract remain unchanged. A separate internal result reports incomplete observation. Reparse directories and exhausted traversal cannot establish counterpart absence: the selected quest remains `Unavailable`. A complete catalog may contain fewer than 32,768 files because directory work and terminal probes consume the same allowance.

The prospective tests cover small exact/below-budget trees, prefix work, separate result limits, shared allowances, deterministic cancellation, iterator disposal, zero/pre-canceled admission and reparse-directory absence handling. Two link-dependent cases explicitly skip when link creation is unavailable. Whole-service disposal during physical traversal, platform behavior and GUI acceptance remain open.

| Artifact | SHA-256 |
| --- | --- |
| [Candidate manifest](../../TestOutput/codex-quest-loose-observation-candidate-20261018/manifest.json) | `02a2cd8594023eea8769e848852bb7f1ea45933ad9c8e56105ca3f3695405ce3` |
| [Independent whole source review](../../TestOutput/codex-quest-loose-observation-peer-review-20261018/review.json) | `74e74e4868963dee214656088ccb8470c6e66dcabb1b027802e3ab9a7ba3562e` |
| [Root intake](../../TestOutput/codex-quest-loose-observation-peer-review-20261018/root-intake.json) | `c5d061124628fbd2113493abac417a2cfb38c24928384d3f4a25cdb3a03b535a` |
| [Preserved source/review archive](evidence/bmt-quest-loose-observation-reviewed-source-20261018.zip) | `fbdaa70e03c54a556d68d920345ac78f4ace0c1ae45b24f18e7185113a272f40` |

The root intake records **12 member seals, eight references, three existing bases and one new-path absence** checked. Both [patch dry-runs](../../TestOutput/codex-quest-loose-observation-candidate-20261018/staging-checks.json) passed (`79ed75/0`, `c3db34/0`); metadata checks passed `5bfd25/0`. The archive contains **15 files / 198,513 uncompressed bytes**; documentation intake read every member at `2afed6/0`.

P89 composition `b9801de0398895c1d26dbe6962a60ee6ff8e5be5dec343580f823e308f58f720` overlaps only `DaggerfallQuestPreviewIndex.cs`. The [preserved overlay](../../TestOutput/codex-quest-loose-observation-candidate-20261018/p89-overlap.patch) retains P89's archive changes; its before/after hashes are `1e8ef18c25c72f791786ac7e7c5c81915ed06c7bd3a50f89bc35ec00c8dd16f9` / `0c63a16b1ec632aff11adf50efb0e1efcacec92a445bc56e73bdb28294611969`. Integrate that overlap in one chosen order after the frozen UI qualification, rechecking exact bases and the resulting composition. Then run Full analyzer builds, fresh nonzero discovery, all ten new cases and existing quest/VFS regressions through normal coordinator/watchdog ownership. Record skips separately; runtime acceptance remains open.
