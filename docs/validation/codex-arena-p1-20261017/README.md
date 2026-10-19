# Arena palette desktop check — October 16 evening / October 17 UTC

The palette-switch check failed with an application crash. The initial automatic
palette preview was observed, but changing to HIGHROCK.IMG was not accepted.
Computer Use stopped when the owner returned; no further desktop attempt is authorized
by this record.

## Evidence to review

Open the [interactive gallery](../../review/README.md) for images and per-item feedback.

- [Initial ARENARW.IMG preview](01-arenarw-automatic.png): Automatic selected,
  `Palette: PAL.COL`, 16 × 16 image, and the corresponding gallery thumbnail.
- [Initial accessibility tree](01-arenarw-automatic.txt): the preview palette
  selector is named `Preview screen palette` / `Assets.Image.Palette`.
- [Last cached menu image](02-last-cached-palette-menu.png): HIGHROCK.IMG is under
  the pointer. This cached image does **not** establish a successful selection,
  completed rendering, or a responsive application.
- [Raw desktop receipt](../../../TestOutput/codex-arena-p1-r4-visible-01/receipt.json):
  application exit `-1073741189` (`0xC000027B`), wrapper exit 1, no forced
  termination, original process absent, both coordinator leases released, and
  all three before/under-lease/after source and payload guards successful.
- [Memory dump](C:/Users/mmc99/AppData/Local/CrashDumps/BethesdaMultitool.exe.49200.dmp):
  976,279,817 bytes (about 931 MiB), PID 49200, written October 16 at 10:49:14 PM
  Chicago time. The original remains in place.

The PID-specific application log records an unhandled XAML `COMException`,
`0x8000FFFF` / `Catastrophic failure`, at 10:49:02 PM. Windows Application Error
records the same process in `Microsoft.UI.Xaml.dll` with stowed exception
`0xC000027B`. These facts identify the failure, but do not yet establish its cause.
An offline debugger pass completed October 17 at 04:04 UTC (actual `1332f4/0`).
The original dump's before/after SHA256 is
`39b6470a15ed20a3d9ef1c44795c23319106caffeea26343cdadf47489cec431`.
All debugger/worker/outer exits were zero; the owned Job drained and its admission
lease was released. It recovered the stowed stack. Microsoft XAML symbols
are needed to name those frames; the reported `WRONG_SYMBOLS` bucket is a symbol
resolution failure. Saved output is under
`TestOutput/codex-p1-offline-cdb-20261017/runs/analysis-01`.

A second offline pass (`87bf14/0`) loaded the matching local XAML PDB and named
the stowed call path: `ItemContainerGenerator::StartAtImpl`,
`ComboBox::SetContentPresenter` / `PrepareContainerForItemOverride`, then
`CarouselPanel::GenerateAndMeasureItemsInViewport`. All process exits were zero,
the Job drained, the lease was released, and the original dump hash stayed the
same. The output is under
`TestOutput/codex-p1-offline-cdb-symbols-20261017/runs/analysis-01`.
The next source review concerns rebuilding palette items during preview completion.
The stack identifies the failing native operation; the source trigger and repair
still require qualification.

## Qualified prerequisites

| Check | Actual result | Scope |
| --- | --- | --- |
| Full portable build and binding | Accepted; 1,855 graph warnings, zero errors or introduced-line findings | 15 source/PDB document bindings; retained main-producer evidence explicitly identified |
| Full Windows build and binding | Accepted; 783 graph warnings, zero errors or introduced-line findings | Fresh main compilation; 9 document bindings |
| Cleanup tests | 56 executed / 56 succeeded / 0 skipped / 0 failed | 17 new synthetic cases and 39 existing compatibility cases |
| Observer controls | 33 expected outcomes matched | 15 process, 9 command-parser, 9 bound-record cases; six child exits zero, tracked fixture-build processes absent, lease released |

The build warning totals are graph observations, not a claim of warning reduction.
Expected failure/termination outcomes inside observer controls are distinct from
application acceptance. See the [managed qualification](../../../TestOutput/codex-browser-cleanup-validation-r6-20261017/managed-qualification.json)
and [observer controls receipt](../../../TestOutput/codex-arena-p1-r4-controls-01/controls-result.json).

All application observations bind BMT `6744d9d0b0c474b21a29cd817993c2cbb42b0e87`,
clean Shared pin `8a72ce177b087e3de5b90d95fc0e5a29fac032cf`, and applied cleanup
source snapshot `d36581ba57474fdf5d352b173b006e16815e57092c1ccb5475de3635f498ee5e`.
The desktop deployment guard covered 956 files and 9 positive P1 documents.

The Arena directory opened successfully and showed 2,807 files in the tree and
2,631 gallery entries. This is an observed UI count, not a corpus census.
The tested anchor was `E:/SteamLibrary/steamapps/common/The Elder Scrolls Arena/ARENA`.

Frame/sheet retention, embedded-palette selector hiding, source replacement,
stale completion, theme coverage and successful keyboard palette navigation
remain unverified by this attempt. The existing 229 P1 tests remain historical
and are not added to the new 56 cleanup tests. Shared adoption, A3/G1/G2,
performance, other platform acceptance and the full continuation program remain open.
