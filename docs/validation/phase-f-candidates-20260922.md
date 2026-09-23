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

Publish audits passed (seven PDB receipts, correspondence, published audit with `--no-gui --help` in 2.04 s). Profiler
build (`-Full -Isolated`, normal analyzers): exit 0 in 162 s, eight PDB receipts, correspondence with the profiler
executable `c621f753…`.

**Native FLC probe: not accepted.** The recipe's launcher (`run-native-probe.ps1`, inherited from the candidate)
timed out at 130 s with an empty report (`native-flc/`). Two manual runs behaved the same, so the hidden window
style the launcher uses was not the cause. A heap dump of a hung instance (`dotnet-dump collect --type Heap`,
then `dumpheap -type Exception`, `pe`, and `dumpvc` on the async state machines) showed: the probe had played
MAGE.CEL through the finite and replay checks, its `WaitAsync("loop end approach")` had timed out, and on cleanup
`StopObserving` had called `MediaPlayer.PlaybackSession` on the player the consumer had already retired
(`COMException` E_ABORT), so `RetireAsync` threw, the shared `WindowLifetime` deferred the close ("Window closure
remains deferred while native resources require the mounted window.") and the report writer in `OnClosed` never
ran. The probe was hardened (commit pending with the FLC work): the observer detaches before cancellation and
tolerates a retired player, a deferred close still writes the report and ends the process, and every wait samples
the native clock into a `trace` field. Rebuilt with the compiler server and analyzers skipped (the user's ruling of
2026-09-22) in 184 s and rerun (`TestOutput/phase-f-flc-probe-20260922/p1`): 14.9 s, exit 1, report written.

The report isolates a real playback defect, not a probe timing assumption: with looping enabled after the first
end of stream, the native clock wraps every 700 to 750 ms instead of at the clip's 1,065 ms (positions 112 ->
363 -> 74 -> 318 -> 559 -> 34 -> 300 -> 543 -> 222 …, nineteen native seek completions in twelve seconds), which
is about ten of the fifteen frames per loop. The first, non-looping playthrough ended correctly at 1,065 ms.
A nine-agent investigation (three angles, six adversarial verifications) converged on one surviving cause: the shared
bridge answers the native sample request that follows the last frame with end-of-stream immediately
(`DecodedMediaStreamSource.PublishEnd`, ungated), while Media Foundation has already pulled four to six samples
ahead of its presentation clock and ends or loops the presentation on the source's end without presenting the
samples it still holds. It is not loop-specific: the finite run's `MediaEnded` also arrived at a clock of about
760 to 777 ms and the reported 1,065 ms was the end snap. Refuted along the way: the FLC decoder (returns null
only after frame 14; seek to 0 resets exactly), the buffer budget (`Processed` fires at ingestion, so the 2-sample
budget is a memory bound, not a presentation bound), the missing frame-rate hint, the zero `BufferTime`, and a
sink-side marker theory (indistinguishable from the engine-side one from outside Windows).

Fix (Shared branch `bethesda/decoded-eos-presentation-v1` from the pin `20e4e2c`, in this worktree's submodule
checkout): the bridge records the end of the last sample it published per track, the owning `NativeMediaSession`
lends it the player's `MediaPlaybackSession` (attached after the seek coordinator, detached on retirement), and
the request that would carry end-of-stream is held until the presentation clock has passed that end, bounded by a
pure `NativeEndOfStreamGate` (remaining presentation plus 250 ms of slack, at most 5 s of running clock; a paused
clock holds until the request is retired by seek, stop or shutdown). The gate is linked into the Core tests like
the buffer budget and pinned by six cases.

**Resource-starvation crash (2026-09-22, about 17:45 local).** The verification cycle `p2` started the profiler build
through the wrapper with the admission gate bypassed (the owner's afternoon ruling, applied to every build that day),
the compiler server and two MSBuild nodes, at 1.64 GB free; the machine ran out of memory and crashed. The owner
reported it after the reboot. Both repositories pass `git fsck` and every edited file is intact; `p2` holds only
the partial build log. From that point this session runs every build, test and publish through the wrapper's
default 4 GiB gate, on one MSBuild node, one at a time, and never lets a sub-agent build; the bypass ruling is
treated as withdrawn. The cycle was rerun as `p3` under those settings.

**`p3` (profiler build 275 s, gated at 9.07 GB free, one node; probe 7.2 s, exit 0): all thirteen checks passed**
(`native-metadata-MAGE.CEL`, `initial-paused-clock`, `consumer-default-loops`, `finite-input-ended`,
`loop-restarts-and-advances`, `half-frame-seek`, `overlap-pause-cancels-resume`, `pane-return-does-not-resume`,
`native-metadata-KING.FLC`, `source-replacement-retired-first`, `blocked-source-retained`,
`canceled-source-never-adopts`, `clear-has-no-current-player`), released, window closed, seven original reads of
6,293,084 bytes as the recipe requires, every source disposed exactly once. The clock trace shows the finite run
ending at 1,071 ms (the true end plus one poll) instead of about 770 ms, and the loop wrapping from 1,022 ms to
13 ms, the full 1,065 ms period, with seven native seek completions instead of nineteen. The bridge's own trace,
captured by the probe's new listener, reads `DecodedEnd published track=video lastEnd=10650000 clock=10709814
heldRunning=301 polls=19`: the end was held for the 300 ms the pipeline still had queued and released once the
clock passed the last sample. This closes the native probe gate for FLC Stage A. The gate's nine cases plus the
four buffer-budget cases pass (13 of 13, `Slfx77.Multitool.Core.Tests` built through the gated wrapper on one
node; the wrapper's `--` separator did not reach the runner, so the executable was run directly). Shared commit
`71e738cf4aed6eb543f2e421897ddeddbf9c1589` on `bethesda/decoded-eos-presentation-v1`; BMT's submodule pin moves to it.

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
