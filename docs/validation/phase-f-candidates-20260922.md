# Phase F: the four reviewed candidates, rebased and built, September 22, 2026

Status: in progress. Base: BMT `8e324dc52c4c89c1d4dd4d1f240f5585669c4866` (the route B caption overlay accepted by
the user), Shared `20e4e2c0fb2d304ed60c05e48d8c97a9a730b684`, DDXConv `805ef26b`. The four candidates were written on
2026-09-21 against `e38d0e30` and never compiled; this record covers their rebase onto the current HEAD, the
independent verification of each rebase, the recipes derived for the two builds, and the builds themselves.

The owner's admission ruling of 2026-09-22 ("Bypass the coordinator for now. This is the only GUI tool being worked on
at the moment.") is applied unchanged: every lease is taken with `-MinFreeGB 0` and every receipt states it; mutexes,
isolated compilation, the GC environment, the 12 GiB compiler heap cap, one MSBuild node, locked restore, the serial
analyzer response file and normal analyzers are retained.

## Rebase (workflow `wf_db8118b8-9c8`, eleven agents, no tree writes)

One agent per candidate regenerated or merged it under `TestOutput/<candidate>-rebase-20260922`, then one or two
adversarial verifiers per candidate tried to refute the rebase against HEAD, and one agent derived the recipes.

| Candidate | Rebase route | Files | Verified | Findings that changed the plan |
|---|---|---|---|---|
| `ui-adoption-analyzer-fixes-20260921` | `prepare.py` re-run against HEAD (its stale `source-before.json` set aside) | 9 changed | two lenses, survives | `AssetGalleryProjectionTests.cs` regenerated from HEAD keeps the three `CheckFeedback_` cases; after-texts preserve each file's line-ending census (one file is mixed 114 CRLF / 19 LF, one all CRLF) so they are written byte for byte |
| `psp-resource-bounds-20260921` | `prepare.py` re-run (tree-sitter) | 1 changed, 1 new (20 cases) | one lens, survives | the reader has no production caller at HEAD; the correction is exercised through the RenderWare/Travels test consumers; the original `review.json` keeps the peer-review block |
| `gallery-retirement-window-20260921` | three-way merge of the stale bases onto HEAD (`MainWindow.xaml.cs` after route B, `ExploreTab.xaml.cs`, `Resources.resw` add/add at the same anchor) | 4 changed | two lenses, survives | `AssetBrowserTab.Gallery.cs` is shared with the analyzer fixes, so its retirement property is applied as a hunk on the analyzer-fixed text, never as a whole file; follow-ups recorded below |
| `flc-native-consumer-20260921` | `prepare.py` re-run | 2 changed, 5 new (15 cases) | one lens, **refuted**: CS1503 | the candidate's `TryOpenBytes(ReadOnlySpan<byte>, string)` passes the span to `DaggerfallVidFile.Parse(byte[], string)`, the only overload at HEAD; the owner fix widens the helper to `byte[]` (both callers already hold one) and is applied at batch 2 time, recorded as an owner correction, not as the reviewed candidate |

Recipes: `TestOutput/phase-f-analyzer-fixes-20260922` (batch 1) and `TestOutput/phase-f-stage-a-20260922` (batch 2),
derived from the fourth caption attempt's helpers plus the stage-a recipe and the FLC native probe, with the exact
counts re-measured at HEAD: the carried 40-class filter yields **427** cases (the 424 of 2026-09-21 plus the three
`CheckFeedback_` cases of `a373d931`), so batch 2 expects **474** (427 + 15 `FlicPreviewPreparationTests` + 20
`OblivionPspResourceBoundsTests` + 12 existing `OblivionPspResourceReaderTests`). Both runners keep the instructed
minimums (424 / 471) and fail on any count other than 427 / 474. Both freezes bind HEAD `8e324dc5`, so batch 1 is not
committed before batch 2 runs; the commits follow batch 2.

## Batch 1: analyzer fixes (nine files)

Applied byte for byte from the rebase manifest after checking every file's HEAD hash. Freeze: 56 source inputs, 15
helpers, delta exactly the nine files. Portable build (`net10.0`, tests-only, normal analyzers): exit 0 in 731 s, no
copy-lock line, `Verified 56 source inputs and 15 helpers`. Warning delta against the accepted fourth attempt's
portable build, per log line: CA1068 6 -> 0, S3877 2 -> 0, S5034 6 -> 0 (the fixes), CA1861 134 -> 132 (the constant
array in `AssetGalleryProjectionTests`); no CA1001 or S2931 appeared on `ThumbnailCacheObservation` after it dropped
`IDisposable`. The remaining lines (CA1859, CA1861, CA5350, RCS1139, S108, S1854) are inherited test-project warnings.
PDB audits and the correspondence receipt bound 56 frozen inputs with exit 0.

Focused tests: 427 passed, 0 failed, 0 skipped on Windows (`--max-threads 1`, `RUN_BUCKET_B=1`, fail on skips) and
the same 427 under WSL on ext4 with the seven managed binaries unchanged; accessibility 2 and 2. Windows publish:
exit 0 in 537 s, no copy-lock line; warning lines S3264 x1 and WIN2D0001 x3, the CA1068 and S3877 lines of the
inherited six gone. Seven PDB audits (same document counts as the caption attempts), correspondence bound to
56 frozen inputs, published-output audit passed with the actual `--no-gui --help` returning 0 in 2.23 s and
unchanged bytes; executable `publish/windows-phase-f-analyzer-fixes/BethesdaMultitool.exe`, SHA-256
`f73c2a32b8210d7e2d2556fb20ecbda6dd46100a912d00b273661cd0c09e0a61`.

## Batch 2: PSP bounds + gallery retirement + FLC Stage A (thirteen stage files on top of batch 1)

Prerequisite: the profiler lock (`src/BethesdaRendererProfiler/packages.lock.json`) refreshed through the coordinator
wrapper with `--force-evaluate`; exactly the three `Microsoft.NET.ILLink.Tasks` lines changed (10.0.11 -> 10.0.12),
and the Shared submodule's five lock files, rewritten with different line endings by the re-evaluation, were restored
byte for byte. Applied on top of batch 1 with every whole file checked against its recorded HEAD hash: the PSP
reader and its new test file, the three gallery-retirement files, the retirement property merged as a hunk into the
analyzer-fixed `AssetBrowserTab.Gallery.cs`, the seven FLC files, then the owner fix in `ClassicVideoClip.cs`
(`TryOpenBytes(byte[] bytes, string name)`, `bytes.Length == 0`). Two recipe corrections before the freeze, both
recorded here because the freeze hashes its helpers: the freeze helper compared the profiler lock's ILLink versions
including its RID-specific dependency group, which carries no ILLink entry (`None`), against the application lock's
filtered set, so the parity assertion could never pass and its message crashed on sorting `None`; the comparison now
filters both sides the same way. The driver script gained a skip for an already-applied tree.

Freeze: 67 source inputs, 22 helpers; preflight confirmed batch 1's 427+2 on both runtimes and its published audit.
Portable build: exit 0 in 661 s, no copy-lock line, `Verified 67 source inputs and 22 helpers`. Warning census
against batch 1: unchanged except four new lines, all in the new `FlicPreviewPreparationTests.cs` (S5034 x2 at
lines 177 and 197, a `DisposeAsync().AsTask()` consumed twice on purpose to prove idempotent retirement; S3358 at
358, a nested ternary in the test double's `EnumerateFiles`; S3877 at 370, the test double's `Dispose` throwing an
injected failure, which is the point of that double). They are test-only style findings of the same families the
analyzer-fixes batch cleared elsewhere; they ride with the next batch that builds the test project rather than a
dedicated build (see follow-ups).

Focused tests: 474 passed, 0 failed, 0 skipped on Windows and the same 474 under WSL on ext4; accessibility 2 and
2. Windows publish (the first compilation of `AssetFlicPreview.cs`, the merged retirement gate in
`AssetBrowserTab.Gallery.cs`, `MainWindow.xaml.cs` after its three-way merge, `ExploreTab.xaml.cs` and the resw
entry): exit 0 in 505 s, no copy-lock line, warning lines exactly batch 1's (S3264 x1, WIN2D0001 x3), no new
App-side diagnostic.

Publish audits, profiler build and native probe: pending.

## Follow-ups recorded by the verifiers (not in these batches)

- Pin the new `WindowResources_CloseBlocked.Text` key in `LocalizedTextValueTests` beside the existing
  `ShadowkeyNative_CloseBlocked.Text` pin, which no source references any more after the gate change.
- `ExploreTab.NativeResourcesRetired` is unreferenced after the gate change; delete it or update the
  `EnableShadowkeyPreview` doc comment.
- On a blocked close, `DisposeWindowOwnersAsync` now throws before the caption input handlers are detached; the
  retained window keeps them attached, which is harmless while it lives, but a later pass could detach first.
- `ThumbnailCacheObservation` keeps `_disposed` and `ObjectDisposedException` after losing `IDisposable`; a rename to
  match `CompleteBrowserRetirement` is cosmetic.
- Clear the four analyzer lines in `FlicPreviewPreparationTests.cs` (hold each `DisposeAsync()` in a local before
  `AsTask()`, extract the nested ternary, suppress S3877 on the test double's throwing `Dispose` with a
  justification) in the next batch that compiles the test project.
- `FlicPreviewPreparation` and `AssetFlicPreview` create linked cancellation sources from a snapshot token that can
  already be disposed (`ObjectDisposedException` rather than `OperationCanceledException` on that race); the probe
  window's `async void OnLoaded` awaits `CloseAsync` unguarded.
