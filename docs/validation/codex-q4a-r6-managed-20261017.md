# Quest preview and music: managed qualification

The R6 retry passed both Full builds and all 63 focused tests. Final qualification `e867f1/0` rechecked the complete source freeze, both current payloads and the exact four test cohorts. Its receipt is `b72d1420a7450783d51629668e0bb9ec09baada4d745c9583bfdc4bb73d5ff96`.

Source: BMT `a2ecd0701cf6d197e664161d6b35e0cc1321d9af`, exact Shared `8a72ce177b087e3de5b90d95fc0e5a29fac032cf`, applied snapshot `97bdb637fd92a942037d57efc56779510315f45b8ac4f717a45c49551a984835` covering 11,629 inputs. The existing dirty worktree and empty index were preserved.

| Build | Build terminal | Verification terminal | Warnings | Errors | Bound source documents |
| --- | --- | --- | ---: | ---: | ---: |
| Portable | `bcc9f8/0` | `838eb9/0` | 2,398 | 0 | 24 |
| Windows | `47ad6c/0` | `817ca1/0` | 782 | 0 | 14 |

Both builds used Full analyzers, isolated compilation and one node. No diagnostics occur on the authored lines; no analyzer crash or locked-copy warning was accepted. Fresh compiler invocations, PE/PDB/source, intermediate/output and deployment checks passed. Windows verification is `5d5f8b556c697354ebae4a5a7492dbd9763b4bee2824f2a132a2ff243e47f038`.

| Cohort | Executed | Succeeded | Skipped | Failed | Terminal |
| --- | ---: | ---: | ---: | ---: | --- |
| Quest source | 20 | 20 | 0 | 0 | `a3cdb1/0` |
| Quest index | 30 | 30 | 0 | 0 | `4f0532/0` |
| Quest retail, fixtures enabled | 6 | 6 | 0 | 0 | `91e9e5/0` |
| Music | 7 | 7 | 0 | 0 | `1a75b2/0` |
| **Total** | **63** | **63** | **0** | **0** | |

Each test receipt checks exact identities, console and JUnit results, process exit and the payload before and after execution. Admission required 6 GiB physical memory and the existing commit threshold. No watchdog or cleanup intervention occurred; recorded processes ended and leases were released. The wrappers' two depth-2 diagnostic serialization warnings are preserved; complete depth-12 receipts supplied the checks.

The selected quest preparation and managed music-worker behavior pass. Quest host wiring, navigation, playback, Q5 and complete quest coverage remain open. Native process closure, bounded stream allocation, measured memory headroom, decoded PRI semantics, GUI interaction and performance remain separate requirements. This batch contains no P91 adapter execution and creates no new visual media.

The original R5 result remains 61 executed / 60 succeeded / one failed. The first R6 attempt remains a memory-watchdog stop with no tests executed. Their separate evidence archives are unchanged.

The [runtime archive](evidence/bmt-q4a-r6-managed-20261017.zip) preserves 62 files plus inventory, including the nine applied source files, both builds and all four result sets. Every member passed readback at `e9b34b/0`: SHA-256 `a4e8bdcc0cee1d476facfd577c27ae78fb8b1b218423676953ca3b1a9362a49b`, 632,719 bytes. Root summary `d52fe36f` and the full terminal journal are under `TestOutput/codex-q4a-r6-retry-execution-20261017`.

Independent completed-evidence review `fb0b9359`, read in full at `86b41a/0`, agrees with the 63 frozen identities, all success counts, terminal journal, producer/source seals and exact Shared pin. It checked saved data and 24 unique current source texts; it did not rerun the application, repeat the full source census or independently parse the PE/PDBs again. Root rechecked its input hashes at `f3693c/0`. The review is preserved in the [UID R2 review archive](evidence/bmt-ui-runner-probe-r2-reviewed-20261017.zip).

The heavy window was released to Foundation through canonical publication `3ceae48b` at `1c0dba/0`; no BMT workload is queued. The [UID runner is now reviewed and bound](codex-ui-runner-probe-r2-reviewed-20261017.md) to this actual qualification. Its execution follows Foundation's terminal release. The UI/sprite package, sprite zero-frame correction and dialogue prompt overlay remain unapplied. The full cut 1c, cut 2 and Phase F plan remains active.
