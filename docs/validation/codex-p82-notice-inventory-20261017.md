# P82 dependency and notice inventory

At BMT `f68a477de51becb6ca4b568c01ad04463fa8a012`, runtime base `1de0c3c07`, exact
Shared `8a72ce177b087e3de5b90d95fc0e5a29fac032cf`, the current local inventory covers
**39 lockfiles and 79 package versions**. P82 remains open for runtime/native
notice reconciliation, canonical donor-license disposition and the final
P84/P85/P86 published artifacts.

The unchanged Shared inventory tool ran successfully (`8d6091/0`) against BMT
and its pinned Shared checkout. It records 38 literal `packages.lock.json`
files. BMT's separate `packages.net10.0.lock.json` adds 21 already-inventoried
package versions across 24 framework uses; it adds no version to the total.
The original tool output and this supplement are retained separately.

Of the 79 package declarations, 59 use license expressions, 18 name present
local license files, and two use legacy license URLs (Win2D and Windows SDK
BuildTools). All 79 restored nuspec files were present. The audit records
46 cached notice files and hashes 295 input files. Package metadata is an
inventory input, not an artifact distribution verdict. Build/test/analyzer
uses remain visible and are not counted as shipped runtime dependencies.

The current portable and Windows build directories contain 41 and 65 notice
files. Their dependency manifests declare runtime assets from 18 and 33
package versions. These are build directories, not settled publish outputs;
the audit neither validates every declared asset nor treats stale output
files as current publish contents. Root `LICENSE` and `THIRD_PARTY_LICENSES`
are absent from these build directories. The main project explicitly copies
them on publish, keeps notices outside single-file bundles, and requires the
restored Magick.NET `Notice.txt` for publishing. Actual output readback remains
necessary, including the companion application.

DDXConv's complete license body is contained in root `THIRD_PARTY_LICENSES`.
Its two direct package versions are already covered by the inventory. The
root notice file does not name Spectre.Console, System.CommandLine, Vortice,
NAudio, Whisper.net, WebView2 or WindowsAppSDK. Some dependencies have separate
Shared notices; those must be reconciled with exact runtime and native output
contents before calling the distribution notice set complete.

Both Bethesda donor MIT notices are present at the BMT pin. In canonical
Shared, `WinUI.Direct3D12/LICENSE.BMT.txt` has a pre-existing tracked worktree
deletion, while its adjacent provenance notice still references the file and
the ownership ledger explicitly excludes pending Direct3D12 licensing work.
The Shell notice remains; its canonical/pinned byte difference is only CRLF
normalization. No license/provenance file, consumer pin or peer change was
altered. Foundation was asked to reconcile the existing deletion with its
ownership disposition before future adoption.

The successful local audit is `96c5f9/0`; evidence lives in
`TestOutput/codex-p82-notice-inventory-20261017`. Two initial audit-script failures
are retained: an incorrect assumption that the canonical notice existed
(`d85bec/1`), and a Windows path-key separator mismatch (`a746ce/1`). The final
script handles both. No restore, build, application test, publish, GUI or
network workload ran for this audit, and no license terms changed.

Next actions:

1. Reconcile the inventory with exact runtime and native notices, keeping
   genuine third-party notices and DDXConv intact.
2. Resolve the canonical Direct3D12 and remaining Shell ownership scopes;
   retain the current pin until deliberate qualified adoption.
3. Audit the actual P84/P85/P86 CLI, GUI and companion publications, including
   readable notice placement outside single-file bundles.

No P82 final acceptance is recorded.

After this inventory was archived, Foundation located the October 9 disposition
and committed its clarification as Shared `c92b81f4`. The Direct3D12 deletion is
an intentional pending transition of eligible owned adaptations to 0BSD. The
existing owner authorization is sufficient for that scope; the remaining work
is the per-file imported-code review and consistent notice, package metadata
and distribution updates. The deletion is neither restored nor treated as a
completed relicense. [Follow-up receipt](codex-p82-notice-followup-20261017.json).
