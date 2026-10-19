# Native evidence publication and Notes correction

Current checkpoint: **67/67 selected d07 consumer cases pass independent review `df9062e8`; the new native capture records visible progress and two open layout issues.** The app closed normally, and eleven actual images were applied to [the new feedback card](http://127.0.0.1:8765/index.html#bos-bar-notes-inspector-d07-20261018). The owned server was restarted, all fourteen served files match their published hashes, and the board, lightbox and checklist were verified in Edge (`8234bf/0`, `5d7eb29b`). See [current native results](#current-native-capture-and-publication) below. The full R1–R6 program remains open.

## Historical publication and Notes source checkpoints

The following entries preserve their original checkpoints. Their running, pending and before-correction descriptions are historical; current managed and native status follows at the end.

The [evidence board](http://127.0.0.1:8765/index.html#bos-bar-notes-native-20261018)
now shows the BAR PS2 screenshots with Notes collapsed and expanded, plus the
application's saved native render. The [plan checklist](http://127.0.0.1:8765/progress-20261017.html)
also contains the new captures. Actual Edge screenshots, image enlargement and
the existing feedback selections were checked. All eight previous item objects
and nine feedback events remain unchanged. The new item has no answer; no
feedback was submitted during verification.

![Evidence board in Edge](../../TestOutput/codex-ui-native-publication-runtime-20261018/evidence-board.jpg)

Publication manifest `7e07321b` passed independent review `9bd7adfd` and was
applied at `f46278/0`. Edge initially received a 403 response. The narrow server
correction, manifest `5c48010d`, allows top-level GET document navigation to the
four known HTML entry points. API, Origin, POST/CSRF and embedded-resource
checks remain in place. Whole source review `64c93f7a` accepted it, and all
**25 server tests succeeded, zero skipped, failed or errored** at `59fc11/0`.
Actual application was `75a023/0`; the owned hidden server restart was
`c59665/0`, PID 40552 on loopback port 8765.

Final read-only check `fd7216/0`, receipt
`74606a4a302c845235a7a6b0fdceb01fd242ea4f226a3125c9bba31d5b189ae1`,
matched all five served document/media bodies, two top-level document requests,
three saved Edge screenshots and the original feedback bytes. The initial
receipt attempt `ae62ae/1` stopped at an unavailable Pillow import before any
HTTP request or output; the successful receipt uses JPEG frame metadata.
The original failed browser observation and earlier receipts are preserved.

The [44-file publication archive](evidence/bmt-ui-evidence-publication-20261018.zip)
is 675,583 bytes, SHA256
`51d072ff1a81495690ce8c9b5dd559a6884fa2e233a544f9e342d4b805c9fd8c`.
Full byte/CRC readback passed. Its receipt is
`TestOutput/codex-ui-publication-archive-20261018/receipt.json`, SHA256
`83394ab3fa9b73d321cf72aa21cde5a4f0482f783be48f617fab8a17e5b6b485`.
The large mailbox draft and four server logs are explicitly excluded; complete
source packets, reviews, application/test receipts and browser captures remain.

The captures identified a layout defect: expanding Notes reduced the renderer
from about 402 × 269 to 402 × 56 pixels. Those are screenshot estimates. Notes
R2 changes exactly `AssetBrowserTab.xaml`, `AssetBrowserTab.NativeDocument.cs`
and `AssetBrowserTab.Layout.cs`: a standard scrollable flyout replaces the
inline expander, the button has a localized accessible name, and hiding or
retiring the preview closes the flyout.

Product manifest `663254fb` passed independent source review `947cad24`.
Root preflight `7fd34a/0` checked all packet members/references and the current
bases; actual application `96a51d/0` is recorded in journal
`326ca3ff69f3240d7c61b70d6f9dd57059586cc5bd03dbe2ac7feae377a70174`.
The [24-file Notes archive](evidence/bmt-ui-notes-source-r2-20261018.zip)
preserves R1, its accessibility rejection, R2, both reviews, actual application
and the qualification plan. It is 84,248 bytes, SHA256
`c902ab4a11df59558415145f35da19e6510fb0b649bcf869d3fe6286a65ec209`;
full byte/CRC readback passed with zero mismatches.

At the initial source checkpoint, Notes R2 had **zero builds, zero managed executions and
zero native executions**. BMT HEAD remains `a2ecd0701`, exact Shared `8a72ce17`.
The prior two Full builds and 200/200 managed passes belong to snapshot
`8674056c`, before these three changes. The next chain is one fresh Full Windows
build, retained portable payload verification and ten existing accessibility
and source-contract cases with fresh discovery. Native viewport bounds,
keyboard/focus, localization and lifecycle checks follow managed qualification.
Foundation owns the separate Shared compact-inspection and severity changes;
their qualified adoption and recapture remain separate. The full R1–R6 program
remains unfinished.

The validation successor `b0da877b` passed whole source review `31a9433c`.
Actual inventory `450fac/0` captured 11,630 inputs with exactly the three
reviewed changes, snapshot `cef78b4c`; binding `4dd44727` records that result.
Retained portable verification `9da7ff/0` passed 72 document bindings, receipt
`b8e56a6c`. Full Windows wrapper `bb61ba`, session 23780, is active at this
update; no terminal build result or new managed test pass is recorded yet.
The [23-file validation source archive](evidence/bmt-ui-notes-validation-source-20261018.zip)
is SHA256 `a32b3f4ccf6e102fe17b613fe47aae15ad9488fd0d42725a8feb55c1ca0aebf2`.

The [followup source archive](evidence/bmt-ui-followup-sources-20261018.zip),
SHA256 `cb9eb1c8ac28c97bac7f4fe4ae7af41fb57cc50b3b30f2feade296470cdded07`,
preserves two independently reviewed source-only followups: the native monitor
successor and BMT's severity adoption inventory. The monitor still requires
actual ten-case and fresh Windows receipts. Fifteen factual message sites can
use Information after qualified Shared adoption, while four aggregation paths
must preserve maximum member severity. Texture remap and lookup counts describe
those operations; separate texture failures remain warnings. Neither followup
has executed or changed BMT's pin.


The fresh Windows build is now terminal: `bcd846/0`, receipt `e923ae9e`,
**779 warnings and zero errors**. The normal lease was released. Verifier
`701a8e/1` records 32 document bindings and 376 payload hashes but rejects
three Layout diagnostics (S8949 at lines 69/199, RCS1075 at 192), receipt
`c750386f`. These also occur in the prior build log; the current whole-file
acceptance requirement remains in force. No new Notes tests or native run
occurred. The original outcome is preserved while a one-file correction
receives independent review. The normal window was explicitly released to
Foundation at `85aab7/0`; its Shared qualification chain is active.

The [S0b adoption checkpoint archive](evidence/bmt-s0b-adoption-checkpoint-20261018.zip)
(`22cc35605fd22b03ecc63bfd5b594963628518a4888dadd2a63ad0289039b70f`)
preserves the recovered paired fourteen-failure evidence and qualified native
probe: both old Core cohorts were 23 passed/14 failed; the native probe passed
147 checks with three interaction skips. Current consumer adoption, aggregate
residency and Arena G1/G2 remain open.


### Layout correction and combined Shared adoption

The diagnostic-failed Notes attempt is preserved in [the 12-file runtime archive](evidence/bmt-ui-notes-r2-runtime-20261018.zip), SHA256 `25d39d47e65ac229033923062982651b3b0a6065a17408e39412a49854e2a64e`. Layout R3 was independently rejected because logging a predecessor failure could prevent the next settings write. R4 attempts the current write first, preserves fault observation, and explicitly keeps preferences work independent of source cancellation. Independent review `1f3b6557` accepted it; root applied the one file at `59d28d/0`, journal `8c1433eb`. [Both revisions, reviews and actual application](evidence/bmt-ui-notes-layout-r4-20261018.zip) are archived as `ee2ee2ceed840d9731feb7bcf0fcab0082b7ef5a6e3fc8663938d2b6752be39d` (17 files, 36,140 bytes), independently hash/CRC checked at `f5e53c/0`.

The old-pin validator retry `a09ff925` passes source review `147494de` and is [preserved unexecuted](evidence/bmt-ui-notes-validation-r3-source-review-20261018.zip), SHA256 `cf391d13a82e280f03619efc741c9637a288a69c64a9094dc12238ec118637aa`. Foundation has since qualified and committed Shared `d07da896`, with 13/13 tests, zero skips/failures, Full Core/Windows 763/106 warning counts and zero touched-file findings, and explicitly released its window. Exact range review, explicit Information producers and maximum-severity aggregation are being composed for deliberate BMT adoption. Fresh portable/Windows consumer qualification and native recapture remain open. No BMT pin was moved at this checkpoint.

The [updated checklist](http://127.0.0.1:8765/progress-20261017.html) is verified in Edge. The [14-file publication archive](evidence/bmt-plan-checklist-refresh-20261018.zip), SHA256 `cfe39e10e1125dc131853e690a343113897fe538d5cb7635088bed39050d9f5f`, contains the actual browser screenshots and exact before/after HTML. All nine feedback events are unchanged. The linked BAR screenshots and render remain before-fix evidence; no replacement app capture is claimed.


### Applied Shared and scene severity checkpoint

The clean working Shared checkout is now `d07da896`; actual adoption `2085eb/0`, receipt `28768ec9`, preserves the before/after inventories and verifies every non-Shared input unchanged. BMT HEAD `a2ecd0701` and its committed `8a72ce17` gitlink remain unchanged; the index is empty. Range review `eea2293e` accepts proceeding to consumer qualification.

Severity candidate `371d9445` passes independent source review `929c4589`. Root rechecked all 38 members, 14 references, 16 replacement bases and one absent test path, then applied exactly 17 files at `759df2/0`; application journal `e25e798d`. Fifteen factual sites now use Information and four aggregation paths preserve maximum member severity. Seven test files contain eight selected Facts. No message strings changed.

The first combined runner `d0efc6b8` retains a ten-case discovery guard despite its 53-method/67-case scope. Root found this before execution; its successor must pass independent review. Current builds/executions/succeeded/skipped/failed are all zero, and native recapture remains open. The exact scope is 64 synthetic plus three retail cases. Historical 200-case acceptance and the earlier failed Notes diagnostic receipt remain separate.

D1 reconciliation `1cf98e25` records 11 unchanged bases, six changed bases and 15 absent new paths. The preserved 32-file/162-authored-case candidate needs a coordinated rebase for current draw-route and texture-binding contracts; it has not been applied or executed.


Durable preservation: [severity source/review/application archive](evidence/bmt-scene-note-severity-reviewed-applied-source-20261018.zip), SHA256 `2891d8ba`, and [D1 reconciliation archive](evidence/bmt-d1-d07-reconciliation-20261018.zip), SHA256 `a67e840b`. Full byte readback verified all 59 entries; root independently checked both archive hashes and CRCs at `40be11/0`. [Preservation details](codex-severity-d1-source-preservation-20261018.md).


Runner R2 `c407840f` now passes independent review `54560f35` (root whole read `e31fda/0`). It corrects the discovered-count guard, compares dependency bindings after declaration evidence is included, and requires executable VFS code to match its PDB document. Root snapshot `d650db59` derives from actual 11,690-input capture `37248f33` (`febf74/0`); actual binding `555d8ca2` (`8a574d/0`) records all prior application and adoption terminals. Source preflight is active; no build or test result yet. The normal combined qualification window is claimed. The checklist now reports this state and its served HTML matches the saved file (`cf3852/0`); media and feedback are unchanged.


## Fresh portable build terminal

Actual `46224e/0` passed the fresh Full portable build: 2,943 warnings / zero errors, normal 7.914 GiB physical and 53.494 GiB commit admission, original process absent, lease released, no watchdog or cleanup intervention. `build-result.json` SHA256 `b55e011a861e6fb75682f6928ea072a13991af6e5f1ed05f468082a101f62dee` records identical complete source guards. Root journal row saved at `c39f31`; portable source/deployment verifier session 25496 is active. Windows, 67 selected cases and new native captures remain pending.

Actual Edge reload verified the current checklist, and two browser captures are preserved in [archive bbf4caf1](evidence/bmt-plan-checklist-browser-captures-20261018.zip), 7/7 byte/hash/CRC readbacks. These show the checklist and historical BAR media; they do not add a new BMT capture. [P89 reconciliation archive a51d5d85](evidence/bmt-p89-d07-reconciliation-preserved-20261018.zip) preserves the next source-compatible archive/palette work, 58/58 readbacks. Both earlier adoption-inventory and qualifier-source archives independently passed fresh complete readback (27/27 and 85/85).

## Combined d07 managed qualification accepted

Fresh combined qualification passed at `3e3794/0`, receipt `e80629d2`, and independent final review `df9062e8` accepts **67/67 selected cases across 53 methods: 64 synthetic and three retail, zero skipped or failed**. Full portable `46224e/0` reports 2,943 warnings/zero errors; verifier `75c336/0` binds 126 documents and 93 payload hashes. Full Windows `340bee/0` reports 980 warnings/zero errors; verifier `7aea5b/0` binds 110 documents and 376 payload hashes. Both have zero required-line diagnostics, analyzer crashes or locked-copy warnings. The earlier phase reviews `8f135ef6` and `037f1cf6` are reused unchanged.

Actual snapshot `d650db59` binds 11,690 inputs at BMT `a2ecd0701` / working Shared `d07da896`; the committed gitlink remains `8a72ce17`. Binding `555d8ca2`, corrected runner R2 `c407840f` and actual outcome binding `8246a8e6` retain the original application/adoption chain. Rejected runner R1, historical snapshot `8674056c` and its 200-case results remain separate. The warning totals are recorded, not treated as final quality acceptance.

Actual terminal sequence: portable build `46224e/0`, portable verify `75c336/0`, Windows build `340bee/0`, Windows verify `7aea5b/0`, discovery `9ac7a1/0`, synthetic `1f5ba3/0`, retail `f4c909/0`, final qualifier `3e3794/0`. The seven-step root journal prefix is 1,750 bytes, SHA256 `f48efd0324f2fa6b581c07e9e2b3256a24815c9ed0bb4a62601146053b5f4987`. The full qualifier receipt is `e80629d2c2ebdf4da154a5571a2a23389ccefb8fbfe3f538a18b63e6bffec53f`. Root independently matched all 14 qualification artifacts at `8a5f5a/0`. These results do not supply native, retail-map performance, NIF parity, platform or release acceptance.

## Current native capture and publication

The same qualified d07 consumer produced ten original 1436 × 893 JPEG screenshots and an application-generated **402 × 276 PNG**. BAR PS2 displays 540 nodes, 168,441 triangles, 562 textures and 22 notes; the Shared summary distinguishes 17 warnings and five information entries. Notes opens over the scene, the selected-element row shows `element:302`, and floating inspection details identify the BAR source. Shared details visibly retain separate Information and Warning classifications.

The capture also shows Preview collapsed, Data navigation, and BAR visible again after returning to Assets. Popup dismissal preceded those transitions; they establish the resulting states, not automatic dismissal of an open popup. Root observed Escape returning a visible inspector outline, Tab moving visible focus to Notes and Return opening Notes. Saved accessibility focus often remained `WorkspaceSourcePath`, so authoritative focus return is still unverified.

Two visible issues remain: **focused Notes text clips horizontally, and the Scene notes summary occupies a tall block.** Exact native renderer bounds were not exposed. Source retirement, popup-open lifecycle transitions, compact/theme/localization checks and restart persistence remain separate gates. The earlier 402 × 269 to 402 × 56 figures were screenshot estimates, not measured native rectangles. Independent visual review `facf49a5` and addendum `d95590ce` preserve these distinctions; neither accepts the whole native scope.

The monitor ended at actual `489858/0`, receipt `e6a11045`; closure `ac88595e` records original PID 23876 exit 0, no kill and lease release. Root observed app, owner and outer wrapper absent at `637245/0`. There were 654 periodic samples, with observed peak private memory 854,347,776 bytes (814.77 MiB). The addendum accepts saved process closure; it does not infer continuous peaks or GUI acceptance.

Publication application `c594ba/0`, receipt `4e719ec8`, adds the eleven unchanged media files and feedback card `bos-bar-notes-inspector-d07-20261018`, and updates the checklist. The catalog now has ten cards. All eight original card objects and all nine feedback events remain preserved; no feedback was submitted. **The owned server restart completed at `a2ffa0/0`, and Edge verification completed at `8234bf/0`, receipt `5d7eb29b`.** Previous PID 40552 exited; the replacement server PID 57676 runs hidden on port 8765. All fourteen served files match publication hashes. Edge shows ten items, eight with saved feedback, the new card, Notes lightbox opening and closing, all seven additional Capture details images, and the updated R1–R6 checklist. The nine feedback events remain byte-identical, with no feedback submitted. The earlier server tests above remain evidence for their earlier publication only.

| Current evidence | Exact receipt |
| --- | --- |
| Final managed review | `TestOutput/codex-ui-shared-adoption-managed-peer-review-20261018/review.json` — `df9062e8a4bab8f49ea6852b3045eb1d95a4049c21de138372d41b1413265131` |
| Initial independent visual review | `TestOutput/codex-ui-shared-native-visual-peer-review-20261018/review.json` — `facf49a5a95ef414647fcc00e1819698cbc8b3adc1218c2f4739196ecc136067` |
| Lifecycle, closure and ownership addendum | `TestOutput/codex-ui-shared-native-visual-addendum-peer-review-20261018/review.json` — `d95590ce37fdb296979e9d24f418cc7698859e8b639d795e3ab20df69a71a199` |
| Native monitor closure | `TestOutput/codex-ui-shared-native-capture-20261018/closure.json` — `ac88595e376a8f0dd590f088e7fb4c72abd7cc2fea1756b483091e7c1b00a6a9` |
| Board application | `TestOutput/codex-ui-shared-review-board-runtime-20261018/application.json` — `4e719ec80a68cd77503ded1810ed244b56e7812a75f0c39cc3f1ab2987d4e65c` |
| Board browser/HTTP verification | `TestOutput/codex-ui-shared-review-board-runtime-20261018/publication-verification.json` — `5d7eb29b9e54b1ab153aadb8be93ec2800b3df5afeb51995e60e73b03acf04bf` |

[The durable native/publication archive](evidence/bmt-ui-d07-native-and-publication-20261018.zip), SHA256 `fb8825b92d4786478e68f5d151753ae2991420a334ea9b124b682b3cb5f77f8a`, contains 97 preserved originals plus its manifest (2,467,316 bytes). Full 98-member readback passed at `e07539/0`. It includes the final managed peer review, native monitor source/run/review, original BAR media and closure, independent visual reviews, and board source/runtime/browser evidence.

Foundation returned the OTV-only loan of the normal validation window at 20:10 UTC; no BMT workload has started in the returned window. The next A3 product composition and corrected runner-plan addendum are source-accepted and [preserved together](evidence/bmt-arena-a3-source-successor-20261018.zip), SHA256 `685ae88d788128b6a3f47488f6e2205f0b6817db4dcfd44d1d621a532e1f89f5`. They remain unapplied: 149 authored rows across 18 cohorts, zero fresh A3 executions. The addendum closes the runner-planning finding only; an executable qualifier and actual consumer/native/G1/G2 evidence are still required. All R1–R6 requirements and the existing dependency order remain in force.
