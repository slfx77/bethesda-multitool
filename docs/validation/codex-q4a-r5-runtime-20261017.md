# Q4a R5 runtime checkpoint

The Full portable build and source/payload verification passed, but the managed
qualification gate failed. All four groups executed: **61 total, 60 succeeded,
1 failed, 0 skipped**. These execution totals are not acceptance totals.

| Group | Executed | Succeeded | Failed | Skipped | Child / wrapper exit | Result |
| --- | ---: | ---: | ---: | ---: | --- | --- |
| Quest source | 20 | 20 | 0 | 0 | 0 / 1 | Five escaped JUnit theory names differ from saved expectations |
| Quest index | 28 | 27 | 1 | 0 | 2 / 1 | Named optional sound mount throws InvalidDataException |
| Quest retail | 6 | 6 | 0 | 0 | 0 / 1 | Four escaped JUnit theory names differ from saved expectations |
| Music | 7 | 7 | 0 | 0 | 0 / 0 | Current managed selection accepted |

The index failure is in
`NamedOrAmbiguousSoundMount_DoesNotPretendToBeQualifiedNumberedMetadata(false)`.
`ReadSounds` throws InvalidDataException for the unsupported optional directory,
but its filter does not catch that exception. `ReadMaps` has the same gap. The
staged two-file correction adds only that exception to both optional filters and
adds two map cases for incomplete directory and malformed region framing.
The existing failing sound case and original assertions remain. The candidate is
unapplied and needs independent review; its manifest is
`888c124594402cd9199e15a297472b0e1b050866fa9d7321a61de2a2755c3c08`.

HEAD `a2ecd0701cf6d197e664161d6b35e0cc1321d9af`; exact Shared `8a72ce177b087e3de5b90d95fc0e5a29fac032cf`;
snapshot `17b4720a8b22ffc84c2f0d3686f15cda6c7e513d77cb0ff25b61ed2281ed42da`. Post-test check `5e3741/0`
confirms unchanged source and payload. Build `b78648/0` has 2398 warnings,
zero errors; verification `0eb0e1/0` binds 24 documents with no authored-line
diagnostics. Actual test terminals: source `f78871/1`, index `4dbd05/1`,
retail `2265df/1`, music `4576ec/0`. All leases were released with no watchdog
or cleanup intervention.

Windows validation is deferred until the source and reporter issues are repaired.
No GUI, new media or performance evidence was produced. The UI composition remains
unapplied. Full cut 1c, cut 2 and Phase F remain open.

The [runtime archive](evidence/bmt-q4a-r5-runtime-20261017.zip) preserves 49 files
plus inventory with full member readback, SHA-256 `6a5fb9dc94bec9fdcd83a5ae131acdc060597959d95b3c08bc7bd12c90aff034`.
Earlier application and failed-build archives remain separate and unchanged.
