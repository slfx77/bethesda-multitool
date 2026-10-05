# Return to Claude: BMT Shared Foundation Implementation

Prepared October 5, 2026 at the owner's request to return implementation to Claude. This is a transfer of unfinished work, not program completion. Codex stopped new implementation and did not start another build after that request.

## Read first

1. Read the current canonical `C:/dev/Multitool/Multitool.Shared/INTER-SESSION.md`, not the consumer's pinned copy or queued historical notification hashes. Last content read before this handoff publication was SHA256 `aad216229e121be13038d3285e45da6afa05683d3e43369c1c9b06b0ddb3aef3`; the handoff publication will change it.
2. Continue the [adopted completion plan and package ledger](design/bmt-shared-foundation-remainder-20261005.md). It governs all remaining cut 1c, cut 2 and Phase F work; a passing component does not complete the program.
3. Resume the immediate Shared snapshot checkpoint described below. Its test-only repair is applied but has **not** been rebuilt. Current test DLLs belong to the preceding failed fixture. Do not run `--no-build` and call that validation of the repair.
4. Preserve the dirty BMT scene implementation, five dirty Shared snapshot paths, ignored candidates, old worktree, intentional deletions and every historical failure. No reset, clean, wholesale copy, push, tag or release.

Detailed original requirements remain in `TestOutput/cut2-remaining-plans-20261003/README.md` and `TestOutput/phasef-status-20261003/WORK-PACKAGES.md`. The older [session handoff](session-handoff-20260925.md) remains historical evidence; its old “next steps” are superseded by the adopted plan and this document.

## Where Codex picked up

Codex recovered Claude session `0260887b-8cfa-44d9-9419-927f83483067`, “BMT Shared Foundation Implementation,” and reconciled it with the primary BMT checkout on October 4. Chain 12 and chain 13 were already terminal. Their `done` markers did not mean all gates passed. The recovery checkpoint is BMT `34cb88e6`; the owner subsequently adopted the revised remainder at `f644b73a`.

Inherited state included uncheckpointed round-4 K1/T1/A4/B1 work; 55 pending Shared cleanup tests; interrupted K2, S0/S1 and speech candidates; real Gate-2 scope failures; and an unintegrated Shared GLB bundle. Existing successful chain tests were recovered as historical evidence, not rerun or represented as current-source acceptance.

The two owner revisions are binding: include **Starfield NIF composition** alongside `.mesh`; use **target-appropriate exports**, with compact selected-content GLBs and exact ModelDocument source retention in ModelDocument/`.blend`, accompanied by explicit fidelity reporting. Default and All-layer GLBs have separate source-derived expectations. An exporter cannot authorize its own omissions. Saved `.blend` files must be reopened; intermediate ZIP retention alone is insufficient.

## Current checkouts and ownership

| Checkout | Source at handoff preparation | State |
| --- | --- | --- |
| `C:/dev/Multitool/BethesdaMultitool` | `main`, `225e470d6c97e1f8e5b0c65dd7c4aae857ade4b1` before the handoff-only commit | 45 existing modified/untracked scene-related paths; preserve them. The handoff commit changes documentation only. |
| BMT `shared/Multitool.Shared` | tracked and actual `deaa9e951bfaef493d97b600d6752a71e64ee39e` | Clean; newer canonical changes are not adopted. |
| Owned Shared worktree `C:/dev/Multitool-worktrees/shared-glb-lowering-20261003` | branch `bethesda/glb-lowering-bundle-v1`, `39cbf5c2c080b82d8eccc5ac408af79a19d9a9b7` | Exactly five dirty snapshot paths below; test-only successor applied. |
| Canonical `C:/dev/Multitool/Multitool.Shared` | `83b71fca` after dump merge `4effb51e` | Foundation's dirty coordination, lockfiles and intentional license deletion remain untouched. Read live status before any action. |

Foundation retains Shared R1/R2 renderer capability/admission, reusable source preparation and AWE adoption. Its latest live update claims `ModelGltfSignedLanes.cs`, `ModelGltfGeometry.cs`, `ModelGltfDuplicateJointTests.cs`, `ScenePresentationWorkspace.cs`, `SceneRestPreviewBoundsTests.cs` and AWE admission/presenter files for duplicate-joint weight bounds and reuse of rest-framing bounds. Those changes are in progress and unaccepted; the five-file snapshot grant remains Bethesda-owned. Foundation began its own work during handoff preparation; no such process belongs to this retiring Bethesda session. Bethesda owns game readers and BMT adapters. Shared work requires exact-file coordination; the current snapshot grant is already in the canonical mailbox. Do not move Foundation's checkout or another consumer's pin.

Codex is the currently registered `bethesda` author, thread `01a10893-5659-7951-abb5-fdbaa6995e08`. The return publication uses that identity. The relay's Bethesda delivery will be switched to `external` so new updates do not consume this parked Codex thread. This preserves the registration until the resumed Claude root registers its **actual** author identity:

```powershell
python C:/dev/Multitool/Multitool.Shared/tools/scripts/inter_session.py register --role bethesda --thread YOUR_ACTUAL_CLAUDE_SESSION_UUID --delivery external
python C:/dev/Multitool/Multitool.Shared/tools/scripts/inter_session.py status
```

Do not run the placeholder literally or register a delegate. The shared watcher stays running for Foundation. External delivery does not start or verify Claude's independent watcher. See canonical `docs/inter-session-coordination.md`; publish complete drafts with the expected current hash, preserving Foundation's text. Do not auto-acknowledge every notification with another publication.

## What was accomplished

These are bounded results. The adopted ledger contains full evidence paths and exclusions.

| Work | Result and acceptance boundary |
| --- | --- |
| Recovered gate defects | `aa54a264` preserves signed zero during classic dump augmentation; `9f2f48b7` fixes camera-only and empty-unlit-extension controls. Existing 222-row gate-1a and 32-sample gate-1c replays pass. These were replays, not regenerated exports or full Blender acceptance. Historical Starfield 26 and Shadowkey 16 strict-scope failures remain preserved. |
| Inherited Shared GLB cleanup/bundle | Reconciled and integrated by Foundation at `65d1fd37`; 55 cleanup plus 51 incoming/bundle cases pass. Fresh Full build has 697 baseline warnings, zero errors/analyzer crashes. Finite duplicate-weight guard `623669f8` has separate 43-case evidence. |
| Round-4 checkpoints | Topical BMT commits `dea4f7e7` K1, `cf870e4e` texture numeric domains, `0e295746` Blender options, `8b9d351d` removal of disproved Shadowkey sky decoding, `98325367` independent cut-1c scope. Development build passes; 1,215 pass, zero fail, one known malformed-retail skip of 1,216 selected cases. Some original console output was truncated, so not a final analyzer audit. |
| Target-aware export gates | `eff722d7` introduces `model-export-targets/2` and `gate2-receipt/2`; 324 synthetic checks pass. `36b3c375` retains strict rigid-dependency refusal; 99 affected checks pass. `90cad3fa` adds source-derived All-layer eligibility; 347 independent checks pass. Production exports, native rigid proof and derived-image Hop E remain open. |
| Exact Blender source carriers | Owned `a28126f1`/`d8a48348`, canonical `3b2a38f6`: 1,446 module cases pass with 34 explicit exclusions. A separate real Blender export/reopen case exercises 23 saved-file mutations and four literal selection checks. Native geometry degradation remains distinct from retained metadata. Follow-up `0edb62da` corrects a report flag only. |
| All-layer GLB eligibility | Owned `7273e7d6`, canonical `75588088`: 96 layer/rigid plus 56 cleanup cases pass, zero skips/failures; seven actual serialized GLBs included. Full 697 warnings/zero errors. General shared-root alternatives and complete consumer parity remain open. |
| Blender image handling | Owned `acf279c7`, canonical `078c9fd1`: 1,537 module passes, 35 explicit exclusions; separate producer and saved-file regression cases pass. Thirty-four Blender 5.1.1 launches qualify two supplied HALF fixtures, two SNORM refusals and 15 discriminating faults. Signed/HDR pixels and signed zero survive actual save/reopen for those fixtures. Not format-wide or retail acceptance. |
| Finite HALF OpenEXR encoder | Owned `99eb3465`, canonical `2b62c8ba`: 37 focused cases pass, including an exhaustive finite-word sweep counted as one case. Four actual encoder calls feed a source-bound package/native chain with 34 Blender launches and 16 chain controls. Consumer adapters remain staged. |
| Borrowed HALF DDS view | Owned `e9a03e80`, canonical `cd2718b9`: 75 focused plus 170 neighboring cases pass, zero skips/failures. Full 697 warnings/zero errors. Explicit source interpretation and raw declarations retained; unsupported layouts are not silently coerced. |
| Compiler memory | BMT `c917bc2c` partitions schema initialization without deleting its 739 expressions. Four bounded ABBA compiles show 76.30% lower mean sampled compiler private memory in that subset; nine generator cases, ten oracle controls and six observer groups pass. See `docs/validation/schema-compiler-memory-20261005.md`; this is not a whole-application performance claim. |
| Round-5 application execution | Source6 application/test Development builds pass with 1,076/1,465 warnings and zero errors/analyzer exceptions. Exact selection: 1,410 registered, 1,409 executed, **1,407 pass / two fail / one known skip**. Aggregate remains failed. Source/payload correspondence covers 10,239 source and 178 runtime files. |
| Scoped round-5 commits | `9ab09212` checkpoints the tested Shared pin; `52748711` K2 has 48 direct passes; `4713578c` speech has 43; `3026bc7a` layer invocation has 15. These use independently passing source6 class subsets and do not accept its failed aggregate. K2 separates 8,811 unproved control-norm assumptions from one retained source NaN. Speech engine timing and GUI playback remain open. |
| Composition metadata repair | Owned `87cbb010`, canonical `1531b5d3`: reference-identity deduplication retains every placement, scene and all twelve ranges under unchanged caps. Final 34 focused plus 60 neighboring cases pass. First eight fixture failures preserved; repair changed the fixture, not production limits. Ordinary valid UTF-16 is the qualified domain. Actual BMT 45-level/L8 checks still need adoption and rerun. |
| Classic artifact bridge | BMT `1dfbb0dd`: 13 Python controls pass for gate1a/gate1c manifests. Initial recorder failure is retained and adjudicated. No native-gate completion implied. |
| Conversion-purpose source dump | Owned `39cbf5c2`, canonical `4effb51e`: explicit Inspection/Conversion overload preserves original Inspection defaults. Fresh Full 757 inherited warnings/zero errors; 31 focused plus 59 neighboring passes. Foundation verified the 2,624-hash checkpoint, 2,337 source files, 105 runtime files and five DLL groups without duplicate execution. Both zero-test prelaunch memory refusals are retained. |
| Redguard source evidence | Twenty-seven collector controls and 27 sampled maps pass: 4,161 statics, 1,552 eligible objects, 956 flats, six terrain maps. The canceled initial collection remains preserved. Managed scene composition is staged and unexecuted. |

Do not sum these rows into a single current-suite total: source revisions differ and some selections overlap.

## Exact point of interruption: Shared same-read source snapshot

Separate dump/package reads create distinct companion source GUIDs. The accepted design captures the exact validated `read.Document` from the **same Conversion read**, before writer Plan, into an optional borrowed stream. It preserves the old nine-argument constructor, cache/source ownership, cancellation and late-publication behavior. A package/source pair qualifies only after Converted, exit zero and successful caller-owned sidecar publication. A ZIP surviving sidecar failure is an incomplete pair.

The existing Foundation grant covers exactly these five dirty files in the owned Shared worktree:

```text
src/Slfx77.Multitool.Media.Blender/Operations/ModelPackageRequest.cs
src/Slfx77.Multitool.Media.Blender/Operations/ModelPackageOperation.cs
tests/Slfx77.Multitool.Media.Blender.Tests/ModelPackageRequestTests.cs
tests/Slfx77.Multitool.Media.Blender.Tests/ModelPackageOperationTests.cs
docs/blender-source-carriers.md
```

Original stage: `TestOutput/package-source-snapshot-candidate-20261005/`, manifest `f583fa73ed575ddb0e2dbacc91b0e602f91f8457297b7f5e6ed98ec7a9111b44`. It is integrated, not committed. No Core/schema/result/writer/preparation/readback paths are granted by this change.

Evidence under `TestOutput/package-source-snapshot-validation-20261005/`:

- `source.json`: SHA256 `40d78d807450b78b3842ce77f31bd11acc91a84e8309e3714559690c6e3b3271`, 1,778 files. This is the **pre-repair** source.
- `build-1/`: Full succeeds, four fresh compiler groups, 417 warnings/zero errors. Root verified all four PDBs, 14 source/runtime content groups and 109 runtime files. One new CS8631 test warning needed repair. Independent compiler review: `package-source-snapshot-build-review-20261005/`, manifest `80ca3dc792546f19b27bf08ebc6219437239634f337c08c3cda88ed3f946b1b5`.
- `payload.json`: SHA256 `67b6d5d4410ee4dd97799cb9855a080c071e86d4a3618d931dbe5900e5bfdb5f`, four producer/intermediate/consumer DLL groups and 109 runtime files. It still describes the pre-repair binaries.
- `focused-1/`: actual **45 pass / one fail / zero skip of 46**, native exit 2. The Metadata fixture fails; Full passes. Historical JUnit hash `60076821233082c2db745b90e465607f612c062bf1794d37ee13d1a6c1b259ec`.
- `neighbors-1/`: interrupted before observed admission, **zero executed cases**, not a passing 33-case receipt. Tool session 83379 was lost during queued input; no native/monitor terminal receipt survived. Last observed free memory was 3.67 GiB against admission 6. Both exact recorded process IDs 32296 and 30640 were absent on repeated inspection; no process was killed. Interruption receipt SHA256 `bfed4607d483283879f7f6045203d3a442089f78ad774c69976a13ddde7e4c4c`; subsequent source/payload checks matched the pre-repair evidence. Do not invent an exit code or success for this attempt.

The failure came from `Full ? new ReadOnlyMemory<byte>(...) : null`: the untyped null arm can convert through a null byte array into present-empty memory. `SceneNativeState` intentionally distinguishes absent from empty. The **test-only repair is already applied**:

- Frozen stage `package-source-snapshot-fixture-repair-20261005/`; manifest `df425c51d478d6c24cbf4dbfc6ca543afa42f1b2fd02b85ea914e9c06049a75f`.
- Only `ModelPackageOperationTests.cs` changed, from `0f31bb21ba7cbf3a347514ff673dd2364ed4730695f081be1eab9172eed9aa84` to `ca961cddea9ce1dd375bddcb5eaf4dc9b2052089186a0168a460537652e2770b`.
- Explicit nullable null; direct absent/empty/four-byte assertions; `rawByteLength` checks; result-reason diagnostics; ordered `Assert.Collection` replaces the nullable equality warning. Test declarations remain 46 focused plus 33 neighbors. No production behavior or budget changed.
- Root verified the manifest and diff and wrote `fixture-repair-integration.json`, SHA256 `433506206fa1e1615d3296ae67a24a4e824065e5017522111c955e53df729696`.
- **No fresh source capture, build-2, payload-v2 or repaired tests have run.** The initial independent review incorrectly called the old ternary explicitly nullable; retain that review as historical and use the actual failure/repair evidence.

The source-only successor runner is `TestOutput/package-source-snapshot-validation-runners-v2-20261005/`; its [RUN.md](../TestOutput/package-source-snapshot-validation-runners-v2-20261005/RUN.md) specifies exact pins and next commands. Root verified all 32 manifest members: `e3809512dc5cce158ad86411816971d709695b2aafb454e730688743b037d1dc`. Build manifest: `475a08404fce20c036fa30fefa9de29f3237c9e4d55f3abad3a8fda4c500d36b`; test manifest: `e986e423d590e468b1ca570f3c44a0f7dfe4fc6841a1041f10ed259c7d02b047`. Reverify before use; no execution is implied. The original runner intentionally refuses the changed test hash. Capture a fresh `source-v2.json`, build to fresh `build-2/`, audit actual compiler/profile/analyzer inputs and warnings, verify PDB/runtime correspondence, capture fresh payload, then run fresh 46/33 selections. Incremental reuse of unchanged runtime dependencies is valid only with correspondence to qualified build-1; do not force unnecessary recompilation. Commit exactly the five granted files only after validation, then ask Foundation to integrate via the canonical mailbox and hold tested payloads for peer review.

## Work staged next to that checkpoint

All paths below are local ignored `TestOutput/` directories. “Declared” counts are not execution claims.

| Candidate | State and next action |
| --- | --- |
| `conversion-dump-bmt-consumer-20261005/` | Three-path `--purpose inspection|conversion` CLI/workflow stage, 15 declared managed cases. Manifest `18fd5f5fcb64f367a986c4831c15c7d43600f135b2ffd2985d0757474ca40c22`. Apply before the nine-path sidecar overlay. |
| `package-source-snapshot-bmt-consumer-20261005/` | Nine-path overlay, manifest `415a6eed6bfa0a689e027997754f43307351858e07010c0fe63e9bad3a6bdf2d`; combined ten distinct BMT paths with purpose stage, disjoint from K3/HALF114. Adds same-call staged sidecar and producer pair checks, known collision checks before destructive opens, old-sidecar preservation and explicit incomplete-pair failure. Twenty-one managed cases remain unexecuted. Independent review `81063234a9fa52b126f06698ff929d295624d9b880b3a8c5e900a1a4e01024fe` found no source blocker. |
| `package-source-snapshot-producer-validation-20261005/run-1/` | Root actually passed **65 in-process PowerShell observations**, zero managed/native/application executions. Root receipt `80a7ebd7236803905f3c4a787b0d6a72b6e4286c5e552b34e8dd7cfe8084b05e`; source unchanged. Console projection printed null fields because of OrderedDictionary/Select-Object; the saved complete JSON is correct and `display-note.md` explains it. Do not rerun solely for cosmetic display. |
| `hop-d-version-feature-plan-20261005/MAP.md` | Maps versions 8–17 to missing native fields and independent controls. Live Hop D still admits only through v7. v8 Palette; v9 authored rest visibility; v10 cameras; v11 transmission; v12 animations; v13 layout/rotations; v14 bones/weights/bounds; v15 normals/corner transport; v16 evaluated root; v17 actual rest `matrix_channel`. Carrier retention cannot waive native refusal. |
| `hop-d-v8-palette-20261005/` | Five-path stage, manifest `30c19325624bf4b202bafa0d91b92394346fdcf7044293334853089f359af19f`; unintegrated. |
| `hop-d-v8-palette-numeric-controls-20261005/` | Two-path successor, manifest `73ce78ca386084ac06549aa47f47c750970f7edb7a6831a184dbbe64c54b4631`, preserves raw JSON negative zero during Palette mutation. Apply after v8 stage; 89 narrow declared observations, none executed. Full harness launches fake processes; do not confuse it with the narrow pure helper. |
| `hop-d-source-carrier-20261005/` | Five-path source-bound Hop D stage, manifest `29f51123fbf7a53dda29c7a93e95f3239aba764a0537dc7ae7617b729e94b05d`, composed after v8 and numeric stage. Sixteen unit methods plus 13 existing bridge regressions remain unexecuted. Exact current-source sidecar, package members, actual launch/script/saved-blend/readback hashes are required; native v9+ stays refused. **Not ready to integrate:** review below found three ZIP defects. |
| `hop-d-source-carrier-independent-review-20261005/` | Frozen manifest `95b1eb150bb5f1f70df0edccb583d03a0406db62b42c862e854ead1c038d5100`. Defects: ZipFile allocates central directory before bounds; flags 5/6 can raise an uncaught NotImplementedError; `ZipInfo.filename` already truncates NUL. Repair exactly source_carrier.py and test_source_carrier.py with bounded raw metadata preflight and independent malformed controls. **No ZIP repair source files were written before handoff.** [STATUS.md](../TestOutput/hop-d-source-carrier-zip-repair-wip-20261005/STATUS.md) records exact bases and remaining work; its transcribed review hash has an extra c, corrected here against actual bytes. Proposed 4 MiB directory/8 MiB metadata bounds are unimplemented/unqualified. A small forced-ZIP64 envelope is not inherently over-budget; support it or explicitly identify an unsupported envelope, after checking actual producer headers. |
| `hop-d-source-carrier-fake-fixtures-20261005/` | In-progress successor, **not accepted or integrated**. Authorized exact test paths: selfcheck_blender_harness.py atop numeric stage, plus fake_blender.py and fake_bpy.py. Existing three-sample retail-shaped fake fixtures lack required source pairs. Preserve native assertions; independently author originals before packaging; persist real Text carriers through fake save/reopen; call production Shared readback unchanged. Never fabricate successful flags or add fake-only bypasses. Consult [WIP.md](../TestOutput/hop-d-source-carrier-fake-fixtures-20261005/WIP.md); root verified the three base/candidate pairs against `wip-hashes.json` SHA256 `ee5cec47942edf814c5379f44a39f0c949271d879a0ff0d408389e246da106d2`. Eight proposed observations and line-ending finalization remain unreviewed/unexecuted. |

No new real Blender hop for these snapshot/Hop D candidates has run.

## Larger staged backlog and known failures

- **BMT scenes:** 45 dirty paths are the S0/S1 candidate, including six tracked changes, scene commands/readers/tests and `bs6_scene_oracle.py`. Source6 failed the 45-level composition case at the Shared metadata character cap; separate L8 passed. The tiny-frame synthetic fixture was malformed before its budget assertion. Its two-file fixture/cancellation repair is integrated but unvalidated. Adopt qualified metadata source, rebuild, and rerun both original 45-level and L8 checks; never weaken the retail oracle. Historical failed receipt: `round5-schema-focused-failure-20261005/receipt.json`.
- **Known skip:** `nvslave_02_go.nif` has source NiNode109 Translation.x NaN. Keep the explicit source-malformation skip; do not silently normalize it.
- **K3/HALF/morph:** `cut2-k3-half-morph-composition-v3-20261005/`, manifest `4f3eea5d802892078a64f10d14feceb34bdbd0f88558fd551a5204f41a3efd83`: 114 paths, 38 existing bases/76 additions. Integration map v3 has 20 direct classes/569 declared cases; extended selection 63 classes/1,634, plus separately invoked HALF producer. All uncompiled/unexecuted. Deliberately adopt a qualified Shared revision containing `20431f21` or successor before applying this graph. Preserve composition order and exact bases.
- **K4:** `cut2-nif-k4-property-links-20261005/`, three additions, 38 declared cases, manifest `4061d35014985440073d2c0b57ca14512d07b9463d6ba911589ba8be6960aac6`. Source-only prerequisite, not reader/retail completion.
- **Source7:** `round5-source7-preparation-design-20261005/` is explicitly `INCOMPLETE-DO-NOT-CAPTURE`, with unsettled head/pin/inventory. It is not current-source proof. Source6's hardcoded historical verifier cannot certify today's tree either. Include the disjoint BMT purpose/sidecar paths and their cases when settling a new source selection.
- **Phase F:** shell P50–52 (27 paths, 24 focused +37 regressions), P57 waveform (seven paths, 18 cases), P58 FLC/CEL (four paths, 43 +17), P74 TES3 layering (16 paths, 14 new/39 focused/three retail), individual BTR/BTO (17 cases), EGM (six paths, 14 inspect/16 adapter/one corpus with 28 pairs/2,240 modes), and BC6H oracle (four test paths, 12 CPU/nine GPU) remain staged and uncompiled. Exact stage locations are in the governing ledger.
- **S2 Redguard:** 16 source additions plus six retail tests; 33 managed facts remain unexecuted despite the successful independent collector described above.
- Missing retail evidence, publication-dependent clone/CI checks, Windows Full/default tests, GUI/CLI/Transcriber publish audits, Linux locked restore/tests/publish, actual GUI lifetime/cache/speech interactions, callable review, performance and licensing remain open. macOS is untested. No requirement was silently deferred.

## Validation and resumption rules

- One root-owned heavy process at a time. Delegates prepare bounded source/reviews only. Match restore/build/test analyzer profiles. Do not reuse a stale DLL after source edits.
- Current bounded Shared diagnostic runner policy: Full/Release/net10.0, isolated serial build, heap 3 GiB, admission 6 GiB, both global slots, tree private/working-set ceiling 3.75 GiB, early free stop 2.5 GiB, mandatory stop 2 GiB, nominal one-second telemetry/max gap two seconds, 900-second admission/runtime limits. No automatic retries. Do not lower admission or kill unrelated processes. Normal BMT heap-6/admission-10 policy is unchanged. Blender requires at least 6 GiB.
- The 65 small in-process PowerShell controls used the user's 4 GiB floor and both slots; this did not reduce managed validation's 6 GiB policy.
- Receipts bind exact source, pin, analyzer profile, runtime content and actual JUnit counts. Preserve failed/zero-test attempts in their own directories. A successful startup, count-only oracle, or package-derived expected source is insufficient.
- PowerShell 7; no `2>&1`. Use binary-safe tools for byte edits. Some earlier MTP stdout includes non-UTF8 progress bytes; read ASCII summary fields and UTF8 JUnit rather than assuming the entire stream is UTF8.
- Never access `tcrf.net` or subdomains through any tool, browser, proxy or delegate. Existing local supplied material may be read.

Suggested first session: register/read live coordination; verify these checkout and dirty-file identities; inspect the frozen runner-v2 handoff; qualify the applied snapshot fixture repair and checkpoint those five Shared paths. Then coordinate canonical integration and deliberate BMT adoption before compiling the combined scene/K3/HALF/purpose/sidecar work. Independently complete and validate the Hop D ZIP/fake-fixture successors; keep native version limits and actual saved-file acceptance explicit.

The full adopted program remains unfinished. No source was discarded, no public operation occurred, and no active validation run is being handed to Claude.

Machine-readable checkout, dirty-path, source-hash and staged-manifest inventory: [state.json](../TestOutput/claude-return-handoff-20261005/state.json). It records pre-documentation-commit identity and is not a build/test receipt.
