# P82 generated-output follow-up

The read-only follow-up identifies the 31 outstanding files from the
[resource inventory](codex-p82-resource-assets-20261017.md) and finds eight
companion copies that differ from the current producer outputs. Final companion
validation must rebuild and verify these at settled source and Shared pin.

At BMT `c40d15efa` / exact Shared `8a72ce17`, audit `e62ae8/0` hashed 89 inputs,
rechecked all hashes and preserved the source, index and outputs. No application,
build, test, publish or desktop workload ran. The later
[bounded independent review](../../TestOutput/codex-p82-runtime-notice-peer-review-20261017/findings.md)
accepts this historical follow-up and its resource/runtime parents as internally
consistent byte-inventory evidence. Its
[exact-input manifest](../../TestOutput/codex-p82-runtime-notice-peer-review-20261017/exact-input-manifest.json)
has SHA256 `e41f748deb28830d569f9629b0b4e765b40a4059361dd9906e78527b72c8cae2`.
Current producer and publication acceptance remain open.

| Existing output | Files examined | Paths in saved build file lists | Exact copies in owning project's build trees or shader cache | Differences from current x64 producer |
| --- | ---: | ---: | ---: | ---: |
| Portable | 5 | 5 | 5 | 0 |
| Windows | 9 | 8 | 7 | 0 |
| Audio companion | 17 | 17 | 9 | 8 |

Counts describe output copies, not unique assets. The 31 files comprise seven
dependency manifests, seven runtime configurations, seven resource indexes,
nine XML documentation files and one shader pack. Manifest project identities
and XML assembly names match their recorded projects. The shader pack is absent
from the saved output file list but byte-matches the explicit project shader
cache; its generation and copy targets are retained in the input hashes.

The differing companion copies are:

- `BethesdaMultitool.pri` and `Slfx77.Multitool.WinUI.pri`.
- `BethesdaMultitool.xml`, `Slfx77.Multitool.Core.xml`,
  `Slfx77.Multitool.Media.Processing.xml`, `Slfx77.Multitool.Media.xml`,
  `Slfx77.Multitool.WinUI.Direct3D12.xml` and `Slfx77.Multitool.WinUI.xml`.

All eight files exist, with both hashes retained. Three documentation files
also match older owning-project build copies; this does not make them equal
to the current x64 producer. No copy was replaced or removed.

Saved file lists establish recorded output paths. Copy equality does not
establish the build that produced the current bytes, current source binding,
profile or publication. Resource-index and shader semantics were not decoded.
The earlier 1,255 exact matches remain historical audit evidence; this follow-up
does not promote all 1,286 files to a freshness or publication pass.

The [receipt](codex-p82-generated-assets-20261017.json) binds the audit terminal
and [archive](evidence/bmt-p82-generated-assets-20261017.zip), which preserves
three evidence files plus inventory with complete readback. P82 notice and
license reconciliation and final publish readback remain open. The full cut 1c/cut 2/Phase F program is unchanged.
