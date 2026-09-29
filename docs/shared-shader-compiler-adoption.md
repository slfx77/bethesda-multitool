# Shared shader compiler adoption

BMT runtime `f38eb5cd`, with dependency locks at `f4ce8fac`, pins Shared
`9a32aa76370c6544be275b0df57c872674be564a`. Its existing production shader entry
point delegates native compilation and compiler identity to Shared. Reference,
terrain, water, sky, sprite, tonemap and debug callers retain their existing API.

`EmbeddedShaderSourceProvider` preserves the flat, case-insensitive manifest
lookup and basename-only include policy. Shared owns each compilation's native
include callback, streams and blobs. The former `EmbeddedShaderInclude` COM
implementation is removed. BMT retains game macros, source variants, cache keys,
stable cached byte arrays, PCF trace evidence, counters, timing and contextual
diagnostics. No game shader or rendering algorithm changed.

The unconditional net10.0 Shaders project reference supports both the portable
test graph and Windows application. The solution includes that project, and
regenerated application/tool locks record its dependencies. Common package
versions are unchanged.

## Evidence

Canonical Shared retains receipts under its ignored
`TestOutput/archive-waveform-20260914`, prefixed `BmtSharedCompiler`:

| Receipt | Result |
| --- | --- |
| `RestorePortable01`, `RestoreSolution01` | Restored both graphs; generated locks committed before builds. |
| `BuildPortable01` | Locked Release succeeds with 729 warnings and zero errors. Three analyzers run out of memory; analysis is incomplete. No changed-file diagnostics. |
| `Tests01` | 65 cases pass, zero failures or skips, with `RUN_SHADER_COMPILE_TESTS=1`: real permutation compilation, inventory, bytecode pack, PCF and eight new adapter cases. |
| `GuiBuild01` | Locked Windows Release succeeds with 114 warnings, zero errors, no analyzer crashes or changed-file diagnostics. |

Both builds and the tests execute committed source `f4ce8fac`. Windows compilation
uses an explicit 8 GiB compiler heap cap; the maintained coordinator's defaults,
isolated compiler and 4 GiB admission rule are unchanged. The portable attempt
uses the normal adaptive heap policy. Its failed analyzers are
`UseExpressionBodyDiagnosticAnalyzer`, Sonar `DeadStores`, and ILLink
`DynamicallyAccessedMembersAnalyzer`; a successful Windows analysis does not close
that portable analysis gap.

The Windows build rejects the stale ANSI-contract pack and generates all **124
permutations**, producing a 1,512,361-byte sidecar through the Shared UTF-8 compiler.
Its `payload.json` records seven actual output hashes and four shader notices
that match the pinned sources. The patched SharpGLTF project resolves from Release.
No GUI launch, rendered-world parity, publish or platform acceptance is claimed.

## Canonical checkout and remaining work

The committed implementation lives in the existing
`C:\dev\Multitool-worktrees\bmt-material-preparation-20260912` checkout. The compiler,
provider, tests and reference changes were also applied as checked patch hunks to
`C:\dev\Multitool\BethesdaMultitool`, preserving its unrelated staged and unstaged
work. Its nested Shared checkout uses the same pin. Two redundant common version
declarations were removed there; its locked application restore passes without
those warnings (`CanonicalRestore01/locked-after-common-versions.json`). This is
a scoped synchronization, not a claim that canonical BMT's older `main` ref or
all its pre-existing modifications match the verified implementation checkout.

The pack's binary codec and byte-array ownership still belong to BMT. Adopting
Shared's read-only bytecode API must preserve cache identity without retaining a
second complete pack. Pipeline, descriptor, submission and world-cache adoption
remain separate production work; game policy, HDR and frame slots remain BMT
responsibilities. Current writer-feature adoption, broader regression/corpus
checks, portable analysis, publishes and the six-milestone program remain open.
