# Poster and music evidence — October 17, 2026

The [media page](../review/media-20261017.html) contains three matched 80-second
music clips and four actual poster PNGs. The existing review board links to it.
The live catalog, five feedback records and 66 recovered answers remain intact.
New per-item feedback cards are prepared but not active: automatic approval
review rejected the owned server restart with **“blocked by policy”**, before
execution. The catalog was restored; no alternate stop was attempted.

Static delivery passed for both pages and all seven media files, with exact
source bytes and three HTTP range checks (`3e5e97/0`). Browser visual verification
did not complete: the new Edge tab returned “Foreign request”; the existing tab
could not reattach. No browser or server security settings changed.

## Source and scope

BMT `6b21a3201e1fd30495ffc42a4c2441afa628d1ed` is a documentation-only descendant
of runtime `1de0c3c07dd2e41947c3d863be1f70ff0f49ac77`. The existing candidate
source remains frozen at `f054da97ce1acf00183d135d9afb9144a953ffe305447618ef61add2b4ed9266`.
Shared remains exact and clean at `8a72ce177b087e3de5b90d95fc0e5a29fac032cf`.
This batch changed no application or test source and adopted no Shared tip.
The final current-source/payload guard (`22fe9d/0`) rechecked all 11,620 frozen
inputs and retained portable verification `0bdd4fc0` successfully before commit.

## Poster observation

Private observer build `7966b2/0` passed Full analyzers with zero warnings and
errors, isolated compilation and one node. Corrected binding `99cb71/0`
matched actual compilation, private deployment and source/PDB identity. The
earlier binder failure `4bb39f/1` remains recorded: it confused the compiler's
`/warnaserror+:AD0001,AD0002` option with an emitted analyzer diagnostic.

The actual two-fixture run `30d051/0` produced the four displayed PNGs through
the current poster producer. Both fixtures matched the first eligible frame
under the existing policy, including exact RGBA and timestamp. Each ran in a
120-second, 2 GiB owned Job, with normal 4/4 GiB admission, zero target/worker/
wrapper exits, Job drainage, lease release and unchanged input/payload guards.

| Source | Initial frame | Selected frame | Observed appearance |
| --- | ---: | ---: | --- |
| DAG2.VID, 256 × 200 | 0 s | 1.0068027 s | Nearly black, with sparse bright pixels |
| death.bik, 800 × 600 | 0.9 s | 1.0666666 s | Skeleton visible during a dark opening fade |

DAG2's selected mean byte intensity is 0.0048046875 with range 238. The current
range criterion accepts it despite its appearance. death.bik's selected mean
is 4.986683333333334 with range 16. Root inspected the PNGs; policy observation
does not settle poster usefulness or owner visual acceptance.

The original R3 application test result remains **143 executed, 140 succeeded,
zero skipped, three failed**. Its two retail expectations and stale Smacker
v4 expectation have not been changed or rerun. Windows, final poster acceptance,
Scene7 capture and Arena A3 qualification remain open.

The subsequent [Windows build checkpoint](codex-poster-windows-build-20261017.md)
passed Full build/deployment verification (`f59d9a/0`, `418eb8/0`): 783 warnings,
zero errors or introduced findings, 30 source documents and four generated XAML
paths. It changed no application/test source and ran no tests or GUI; the original
143/140/0/3 result and remaining acceptance gates above are unchanged.

## MeltySynth and matched music

The original controls compile `ccf746/1` failed with one CA2000 error. The
successor adds a narrow ownership annotation around an allocation already
transferred to a disposable owner, preserving executable behavior. The
independent original source review remains saved; root reviewed this annotation
and fixed output-path delta. The delegate stopped at its usage limit before a
final seal, so no completed independent review of that delta is claimed.

| Execution | Result | Terminal receipt |
| --- | --- | --- |
| Private controls build | Full, zero warnings/errors; two source/PDB bindings | `df30c9/0`, binding `3eccc5/0` |
| Actual linked writer controls | 27 executed, 27 succeeded, zero skipped/failed | `1c7ada/0` |
| Private renderer build | Full, zero warnings/errors; one source/PDB binding | `cc559c/0`, binding `2f9360/0` |
| Fixed input pinning | Four stable input/tool records | `2f9360/0` |
| Full music render | 3,751,439 stereo frames, 85.06664399 s | `970039/0` |
| WAV readback and alignment | Exact header/frame/finite-sample checks; three decoded sources | `47d3e4/0` |
| Matched listening clips | Three clips, each 3,528,000 decoded frames / 80 s | `3b1225/0` |

Both private builds used isolated compilation, one node and current normal
coordinator admission (1 GiB physical / 4 GiB commit). Runtime work used normal
4/4 GiB admission and owned 2 GiB Jobs: 60 seconds for controls and 180 seconds
for rendering/analysis/clips, with bounded outer deadlines. All successful
runtime targets, workers and wrappers exited zero; Jobs drained, leases closed,
and exact input/package guards remained satisfied.

The render uses the saved 12,657-byte `OVSN_127.MID`
(`24adbecf4a6c6e79c9f0746bc4050d973bace83f19bab215bb611cf70ea9fe4a`),
GeneralUser GS bank `9575028c7a1f589f5770fccc8cff2734566af40cd26ed836944e9a5152688cfe`
and installed MeltySynth 2.4.1 DLL
`66d6bdc28c35e26f1c894d0b47d0280ca700afcccfc28467643177eeeb342999`.
Settings: 44.1 kHz stereo float32, block 64, polyphony 64, master gain 0.5,
reverb and chorus enabled, speed 1, no loop. The full 30,011,570-byte WAV is
preserved at SHA256 `6bdbddd55277629cf762681d504b8cfc5ffbbb2b1c08529bb95d8bcc61d5fe13`.
Independent readback found all samples finite, peak 0.4545804560184479 and zero
samples outside ±1. The sequence-end flag remained false at the sampled block
boundary; the file duration and sample extent are measured separately.

Alignment reuses the saved onset-envelope method. Game-to-DOSMid correlation
is 0.6022364561 at the displayed 46.70-second lag; DOSMid-to-MeltySynth is
0.6967589348 at the displayed 0.10-second lag. The actual helper hop is 551
samples at 11,025 Hz, rather than exactly 50 ms. Cuts use its exact winning
offsets: game 2,062,944, DOSMid 4,408 and MeltySynth 0 samples at 44.1 kHz.
Alignment resolution is 2,204 samples; no sample-accurate phase match is claimed.

The three clips use identical 192 kbps MP3 encoding and zero added gain.
Each decodes gaplessly to exactly 3,528,000 stereo frames. Original relative
levels remain: the comparison measures MeltySynth about 4.3 dB louder.
The saved game and DOSMid FLACs, full float render, lossless cuts and decode
readbacks all remain in place. This is listening material, not audible owner
acceptance, a new converter run, application synth integration, master-128 or FM
implementation.

## Preservation and next action

[Archive](evidence/bmt-poster-melty-media-20261017.zip): **44,942,726 bytes**, SHA256
`5b5bf10542d76b6c1168bde21841714a88486feecb339233826e4a1a2d591566`.
Root archive/readback `4eb174/0` matched all 670 evidence files against their
originals and the ZIP entries (671 entries including inventory, 60,346,208 raw
evidence bytes). The archive retains the candidate generations, saved reviews,
initial failures, private payloads, actual receipts, journal prefix, four PNGs,
full float WAV and three MP3s. Its 106 named exclusions are generated compiler
intermediates and reproducible PCM cuts/readbacks, each hashed in the inventory
and retained in place. External corpus/tool inputs remain pinned originals.
This is root full readback, not a new independent delegate acceptance.

The separate [feedback proposal](evidence/bmt-media-review-proposal-20261017.zip)
(`7458dbe2`, 13,884 bytes, `861e2e/0`) prepares all three new cards while preserving
the eight current card objects. It includes exact current bases, seven media
hashes and the static-delivery/doc-update scripts. Its eight entries passed full
readback. It changed no live catalog or feedback and still needs independent
review and activation through the existing server workflow.

The [retail test repair candidate](evidence/bmt-poster-retail-measured-repair-20261017.zip)
is now staged: manifest `03d11b50`, archive `ba37944a`, 37,294 bytes, 14 entries
with full root readback (`34a784/0`). It pins the two DAG2 and six death frame
timestamps/RGBA hashes from the observation, retaining the 17-video timing table,
retired-clock checks, death dimensions/count/duration/default position and all
existing common helpers. Only the two failed retail bodies, one dedicated helper
and one using change. The initial draft's six CRCRLF separators were normalized;
that draft is preserved. The candidate has **zero builds and zero executions**,
is unapplied and awaits independent review alongside the existing Smacker fix.

Next: activate the prepared feedback cards when the existing server restart is
available; settle poster appearance, independently review the minimal test
repairs, run the three repaired facts and required Windows qualification, then
continue Scene7/A3. Keep the music listening decision separate from synth
integration and the saved master-128/FM work. Full cut 1c, cut 2 and Phase F remain
active; all earlier limits and dependency edges remain in force.
