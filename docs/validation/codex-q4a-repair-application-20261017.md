# Q4a/music repair application and stopped builds

The independently reviewed eight-file repair was applied successfully (`527726/0`).
The nine-file component retains the existing MusicProcessor bytes. Source snapshot
`05058c3374806605a48303b2aa48fcbcb7ee7e1eb4ebe56d337a5c30f38f1707`
binds 11,629 inputs at BMT `3f6b7986796060a62115667b6e32ac9369971890`, exact
Shared `8a72ce177b087e3de5b90d95fc0e5a29fac032cf`.

Root matched all 40 sealed files and the returned review before binding (`1f51db/0`)
and passed the current-source preflight (`c216bb/0`). The review is
`f374cc84` / `fffce64a`: source accepted, runtime unaccepted.

Both subsequent Full portable attempts stopped at the unchanged physical-memory
watchdog. They used normal coordinator admission, isolated compilation, one node
and compiler parallelism disabled.

| Attempt | Actual terminal | Physical memory at admission / final sample | Final sampled process-tree private memory | Outcome |
| --- | --- | --- | --- | --- |
| First repaired build | `9786bb/1` | 8.662 / 0.100 GiB | 1.226 GiB | Child -1, wrapper 1; memory watchdog |
| Unchanged retry | `30440b/1` | 11.444 / 0.493 GiB | 2.967 GiB | Child -1, wrapper 1; memory watchdog during test compilation |

Both original processes exited, leases released and cleanup-failure lists are
empty. The four identities in the second attempt's last sample were subsequently
absent (`b01ebd/0`). Full applied-source recheck `06e99a/0` passed after both stops.
The first attempt's four files were retained byte-exactly in
`builds/portable-attempt1-memory-watchdog`; its relocation receipt records the
original paths. The second attempt remains in `builds/portable`.

**Application tests: 0 executed, 0 succeeded, 0 skipped, 0 failed.** No Windows
build, native run, media generation or managed qualification occurred. The partial
second log reports one authored S3218 at `DaggerfallQuestPreviewLimits.cs(261,87)`;
it supplies no complete analyzer totals or accepted payload. The original first
build failure (`63f479/1`, two errors and 2,409 warnings) remains separately preserved.

The next source repair is staged at `b4e7470a`: rename the outer `Subrecords`
constant and its two uses to `MaximumSubrecords`. Its value remains 32,768 and
`TextAdmission.Subrecords` is unchanged. Inverting that identifier rename recovers
the exact source preimage. The repair is unapplied. Foundation has been asked to
stage an R3 validation successor in its exclusive directory; root will review it
before binding or application. All original authored lines and the full 61-case
portable/Windows qualification remain required. Further heavy work waits for a
stable capacity window; admission and watchdog limits are unchanged.

Independent work advanced while compilation ran:

- P82 check `69898e/0` matched 61 sealed files, 37 additional named inputs, both
  replacement bases and all 23 new-path absences. All 22 notice texts match upstream
  bytes (261,897 bytes). Source application and actual publication remain open.
- UI check `82f132/0` matched the 27 replacement bases and 159 named inputs. Two
  metadata-check failures are retained in its receipt. No UI source was applied.
- A separate seven-file condition/actor wording candidate `c01d5425` passed
  independent source review `0cf4eb48` / `87e829bc`. Root consumption `dbe296/0`
  matched all 18 sealed files and seven current preimages. The two production files
  change text only; five existing test files retain all 434 ordered assertion calls.
  GECK attribution and structured status IDs remain. Application and runtime gates
  remain open.
- A3 range check `0cc661/0` confirms proposed Shared `63bdb56a` descends from the
  current pin: six source commits, 67 changed paths, 25 runtime source paths,
  no package-lock or license-path changes. This is a static range observation;
  BMT adoption, source/payload checks and Arena runtime/performance gates remain open.

The [application archive](evidence/bmt-q4a-repair-application-20261017.zip) preserves
106 files plus inventory, SHA-256
`d0092037c041a4904553c4e0a639e126533ce5df74cd139501547d58f4edf66a`.
The [stopped-build follow-up](evidence/bmt-q4a-repair-stopped-builds-20261017.zip)
preserves 21 files plus inventory, SHA-256
`0079b3def856f7ed615280a3eed8520fe2804ec25f04598eb99b349f177f5303`.
Both archives passed full byte readback. They retain the actual receipts, source
packages, failed attempts and returned review; active outputs and corpus binaries
are excluded. Full cut 1c, cut 2 and Phase F remain open.
