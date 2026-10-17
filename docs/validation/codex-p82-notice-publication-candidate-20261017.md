# P82 notice publication candidate

The unapplied patch preserves 22 exact upstream notice texts (261,897 bytes)
and supplies publish-only items through one imported targets file and two
project imports: 25 paths. Magick.NET-Q16-AnyCPU keeps its existing rule.
The source basis is BMT `3fcb0aa4e`, exact Shared `8a72ce17`.

Four metadata evaluations passed (`18cfd7/0`), using minimal non-SDK projects:
portable main 2 items, Windows main 20, companion-own 2 and unrelated 0.
Each selected item has its expected package/version/relative path, exact bytes,
PreserveNewest publication and exclusion from the single-file bundle. The
companion is intended to receive the main items through its existing project
reference; actual transitive publication is not yet verified.

The initial evaluated import returned empty Link/TargetPath metadata. Root
check `875e82/1` rejected it despite MSBuild exit 0. Repair `e580e6/0` attaches
literal metadata before the item copy. Both attempts and all exact inputs are
preserved. The 22 texts and two project import changes did not change during
that repair. Candidate manifest: `3e89724fa1cdacc836638697fe151faa3a9e2c62b1867423607d25a548b4f7d3`.

Independent review of the concrete patch and placement map is pending. Keep
the current Q4a source transition stable. Before later application, recheck
all 25 bases/absences and 37 named inputs. Final CLI, GUI and audio-companion
publishes must read back the actual notice bytes, including Magick's existing
destination. Linux/RID runtime notices, complete dependency/license coverage,
package-version reconciliation and producer freshness remain open.

No product source was applied; no application build, test, corpus, desktop or
publish workload ran. All 20 dirty runtime/test hashes, the empty index and
exact Shared pin were preserved. This does not close P82 or the full adopted
cut 1c/cut 2/Phase F program.

The archive `02e8ddbc542e7abad3df744f24033a370f7cb2490e179d5897fe693bda946663` preserves 69 evidence files plus inventory and passed
complete byte readback. Originals remain in TestOutput.
