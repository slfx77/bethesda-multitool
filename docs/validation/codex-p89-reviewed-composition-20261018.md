# P89 archive inversion composition

The reviewed archive implementation and both test additions are now combined in
one private package, `TestOutput/codex-p89-reviewed-composition-20261018`.

- 88 source paths: 83 existing files and five new files.
- All final bytes match their reviewed parents; all 83 current bases match and
  all five new destinations are absent.
- No overlap with the 46 applied UI/sprite paths.
- Thirteen new authored tests: nine opener/ownership tests and four classic-reader
  tests. Zero tests executed and zero application files changed by this batch.
- The public dispatch name remains `ArchiveReader.Open`.
- The private Shared policy proposal retains all four historical allowances;
  canonical policy remains unchanged.

Composition and full archive readback passed at `d93a2f/0`. The complete patch
passes `git apply --check` at `151a9d/0`. Manifest SHA256:
`b9801de0398895c1d26dbe6962a60ee6ff8e5be5dec343580f823e308f58f720`.

The [184-file archive](evidence/bmt-p89-reviewed-composition-20261018.zip) is
987,510 bytes, SHA256
`9c356c515e41479e7413fe1e01f882aee0b32f6d0033714df4e7279923d17002`.
It contains the exact originals and replacements, parent manifests and reviews,
complete patch, changed-line scope, authored test inventory and private policy
proposal. Every archived file passed byte-for-byte readback.

Observed BMT source remains `a2ecd0701`, exact clean Shared `8a72ce17` and empty
index. The component source reviews remain `94e00eef` and `229404da`.
Independent composition review `9e38d011` accepted this assembled package at
source level. Root read the complete review at `a09a01/0` and rechecked all 183
sealed members at `89356c/0`. Review archive `8ae6fe63` preserves both the P89
and P91 monitor reviews plus intake, with full byte readback. Four patch-added
brace/blank positions differ from the diagnostic map's alignment; all executable
and documentation additions are covered. Application follows the
current UI recovery/qualification, fresh source guards and canonical policy
coordination. Full portable, Windows, companion and tool builds, complete
affected tests, real archives, semantic layering and platform acceptance remain.
The thirteen new tests are only part of the required affected coverage.
