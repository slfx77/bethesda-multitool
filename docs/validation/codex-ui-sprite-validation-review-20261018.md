# UI/sprite validation review

October 18 update: the [applied-state recovery successor](codex-ui-applied-recovery-review-20261018.md)
passes both independent source reviews and all 32 synthetic controls (19 retained
parser checks and 13 new recovery checks, zero skipped/failed). Root binding is
recorded. The separate source owner awaits review and Foundation's heavy-window
release; actual recovery, new builds and application tests remain pending.

The 46 reviewed files are now applied, but application acceptance failed during
the final historical-evidence check (`d50265/1`, session `39251`). No compiler or
application tests ran. Current source snapshot `35ef6208` contains 11,630 inputs;
root reconciliation `19ad1e08` at `cde57c/0` matches the complete inventory, every
replacement and all 45 preserved preimages. HEAD `a2ecd0701`, empty index and exact
clean Shared `8a72ce17` are unchanged.

The failing historical Scene7 receipt hashes the live `Resources.resw` against
its earlier `bc6ca9ab` bytes. That preimage remains preserved, while the current
file correctly matches reviewed replacement `9045f215`. A separate successor
must check historical source inputs against their retained originals and current
source against its reviewed replacements. Original validators and failed outcomes
remain intact; source must not be reapplied or temporarily restored. The missing
`application/receipt.json` is not an accepted application.

All 46 per-file receipts, source snapshot and failed process evidence are preserved
in [the 65-file archive](evidence/bmt-ui-source-applied-guard-failure-20261018.zip),
SHA256 `c74b62a69607f131d4e5cac0552ff2ab526a6e2c18f5746529d6d0eef22ae899`
(606,295 bytes, full readback). The first reconciliation attempt `ec0268/1`
incorrectly assumed all historical live inputs had changed; the separate corrected
auditor verifies unchanged input hashes normally. Neither audit grants runtime
acceptance. Worker and children closed, no watchdog or cleanup intervention, lease
released. Canonical publication `0971eb/0` releases the heavy window and requests
source-only history/recovery repair. Full builds and fresh case discovery follow
only after that recovery passes.

R2 `fb904098` repairs both findings below. Root review `a1879e6f` and peer review
`d5548176` accept the composed source; all 19 synthetic controls pass `0bae6a/0`.
The six wrappers/targets/requirements/comparison files remain byte-identical.
Root `fe2e7a/0` rechecks all source/dependency/target seals, and `b47324/0` verifies
the exact delta and the actual saved UID review against the new predicate.
Actual binding `3c18dd26` and 24-file archive `c35130cb` passed readback `4f607e/0`.

The first root source wrapper failed before launching preflight (`959100/1`):
the borrowed UID capture accepts only its two named guard steps. No source changed;
the worker and lease closed. A separate fixed-command source capture retains the
600-second per-command and 1 MiB stream limits, bounded cleanup and normal lease.
Its second attempt passed full preflight, then failed before replacements because
the new Sprite test directory was absent (`b9f71f/1`, session `63790`). Manual
recovery `12935d/0` preserved the 45 staged temporary files and 62-file archive
`67ec2c3d`, moved only the owned failed application receipt directory, and created
that one intended directory. The third attempt produced the applied state above.

The first validation packet (`19b130d3`) required these two corrections, both
addressed in R2:

- Report XML identifiers from observed values. Root reproduced the unconditional
  distinction claim with both an equal identifier and an absent identifier.
- Require the accepted independent UID runtime review to identify the exact saved
  runtime receipt. Checking a file hash and a separate boolean does not establish
  that relationship.

The first packet, root review and independent review remain preserved.

Root checks `f55b57/0` verify all 11 sealed files, 20 prerequisites, 46 source
transitions, 45 current bases, new-path absence and 66 dependencies. The original
diagnostic scopes remain, with 65 portable and 30 Windows source-document bindings.
Both wrapper patches and the producer adaptation match their complete diffs.
Existing XAML compiler metadata has the required schema and checksum pragma.

Both PowerShell wrappers parse (`56e7b5/0`). All 12 existing synthetic parser
controls pass (`287ec5/0`); two additional controls reproduce the reporting defect
(`44e599/0`). The source inventory declares 200 rows across 152 methods and 29
classes, including three retail rows. These are requirements for later discovery,
not executed application cases.

Root review `a91526c6` and independent review `33b52e5e` both require changes.
Root consumed the complete independent review at `402f37/0`. The 20-file archive
`bmt-ui-sprite-validation-root-review-20261018.zip`, SHA256
`0a039233f11ad05f71102c9cca683dd3b58443df553186db75663a2c1a27fd6b`,
contains the first source packet and root checks; all 60,361 bytes passed readback
at `5f3270/0`. The later independent-review intake is retained separately.

The original source review ran no application test, compiler, full current guard,
source application or desktop work. Later actual application and guard outcomes
are recorded above. BMT has no active or queued heavy job and remains headless.

Parallel P89 source work is preserved in
`TestOutput/codex-p89-archive-inversion-source-20261018`: 86 files, 83 existing bases
and three new paths, with no overlap with the UI/sprite candidate. It retains
`ArchiveReader.Open`, separates `ArchiveHandle` and injects `IArchiveOpener` into
lower readers and their callers. Draft `8ae5a72e` is uncompiled and unapplied;
its private policy proposal retains all four historical allowances. Archive
`bmt-p89-archive-inversion-draft-20261018.zip`, SHA256
`4bce89cf8b1d8ade37d9a87324a1c48ac94bbc816b57c451961f951343227c58`,
preserves 182 files / 968,926 bytes with full readback at `a65008/0`.

Nine focused injection/ownership facts are now staged separately in
`codex-p89-archive-inversion-tests-20261018`, manifest `d021210b`. They are
uncompiled and unexecuted. Four-file archive `8c27b452` passed full readback
at `196bc2/0`; the 86-file parent draft is unchanged.

Independent P89 review `94e00eef` accepts the 86-file draft and nine-fact overlay
at source level, with no blocking findings. Root read the complete review at
`9de07e/0`. The intentional public instance-type migration, contract-file line
ending change and four retained policy allowances remain recorded. Application,
Full compilation, actual tests, layering, remaining reader/corpus/default/platform
qualification are still open. No P89 source or canonical policy was applied.

Root intake `6668147d` at `1a6673/0` rechecks all 86 final files, 83 live bases,
three absent paths, all nine-test dependencies and no overlap with the applied
UI package. Three-file review archive `6710f389` (6,722 bytes) passed full readback.

A separate four-fact supplement, `codex-p89-classic-injection-source-20261018`,
is sealed as `5377c81d`. It covers both Battlespire injected readers, missing-BSI
behavior and successful Daggerfall parsing of 248 entries across 62 regions.
The original nine facts and 86-file draft are untouched. All four new cases are
uncompiled, unexecuted and awaiting independent review. Archive `61173ab4`
(7,049 bytes / four files) passed full readback at `056b50/0`.

The [visual checklist](../review/progress-20261017.html) now records this applied
UI state. Its local server returns the exact updated file, and all 13 relative
asset links exist (`4a691d/0`). October 17 screenshots and converted media remain
unchanged; they do not depict the newly applied source.
