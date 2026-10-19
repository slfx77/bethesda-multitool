# P82 resource and data-file reconciliation

The read-only audit inspected 1,286 resource, data and notice files outside the
DLL/EXE/SO/DYLIB set covered by the earlier output audit. It matched 1,255 files
to exact existing copies and retained 31 unresolved records. No application,
build, test or publish ran; source and output files were unchanged.

| Existing output | Inspected | Package copies | Repository copies | Renamed license | Intermediate copies | Unresolved |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Portable application | 57 | 0 | 44 | 1 | 7 | 5 |
| Windows application | 622 | 237 | 327 | 1 | 48 | 9 |
| Windows audio companion | 607 | 237 | 327 | 1 | 25 | 17 |
| Total | 1,286 | 474 | 698 | 3 | 80 | 31 |

Counts refer to files in each output, including repeated copies across outputs.
The package search covered 82 exact restored versions. The 237 package matches
in each Windows output come from Windows App SDK AI (33), Foundation (21),
Interactive Experiences (4), Search (1), Widgets (1) and WinUI (177). Their
resource files retain exact bytes; this does not establish notice completeness.

The renamed license is SharpGLTF's upstream `LICENSE`, distributed as
`notices/SharpGLTF.Core/LICENSE.txt`. All three copies match the source and the
distribution project is hash-bound. Eighty remaining files match existing
`obj/x64/Release` intermediates, including transformed XAML. Those comparisons
establish copy equality, not a fresh compiler invocation or source semantics.
Every matching path is retained rather than selecting a unique producer.

The 31 unresolved records are application dependency/runtime manifests, PRI
bundles, the application shader pack and XML documentation. Their exact bytes
are recorded and all remain present in their output directories. The nested
portable `win-x64` tree, debug symbols and
the earlier binary set are explicitly outside this supplement.

Actual audit `a0af63/0` hashed 2,498 inputs. Separate intermediate/renamed-file
supplement `372650/0` hashed 217 inputs. These counts may overlap. Final metadata
checks do not prove concurrent immutability. Both original classifications and
the supplement are preserved in the archive; no binary payloads were copied.

This extends the [runtime/notice reconciliation](codex-p82-runtime-notice-reconciliation-20261017.md)
at BMT `f6714c4ae` and exact Shared `8a72ce17`. The completed
[bounded independent review](../../TestOutput/codex-p82-runtime-notice-peer-review-20261017/findings.md)
accepts the historical reports as internally consistent byte-inventory evidence.
Its [exact-input manifest](../../TestOutput/codex-p82-runtime-notice-peer-review-20261017/exact-input-manifest.json)
has SHA256 `e41f748deb28830d569f9629b0b4e765b40a4059361dd9906e78527b72c8cae2`.
P82 remains open for full notice reconciliation and actual P84/P85/P86 publish
readback at settled source and pin. Existing build directories are not publication
evidence.
