# Schema compiler-memory diagnostic, October 5, 2026

The isolated ABBA experiment completed four successful Development compilations.
Moving each generated record expression into an ordinal private helper reduced
mean sampled compiler private memory by 76.30%. This supports reviewing the
generator change; the subsequent application measurements below have a separate
scope and do not establish full application or startup acceptance.

| Arm | Shape | Compiler private peak MiB | Owned-tree working-set peak MiB | Monitored seconds |
| --- | --- | ---: | ---: | ---: |
| A1 | Original | 1,972.586 | 2,328.246 | 34.038 |
| B1 | Per-record helpers | 469.039 | 840.121 | 34.455 |
| B2 | Per-record helpers | 462.832 | 829.723 | 33.198 |
| A2 | Original | 1,959.180 | 2,318.691 | 39.107 |

Every compile exited zero with zero warnings/errors and no watchdog stop. These
are sampled peaks, not continuous high-water marks or managed-heap measurements.
The nominal sample interval was one second; the largest observed interval was
1.243 seconds. Monitored durations include orchestration overhead. Two observations
per shape do not establish a general throughput improvement.

The source snapshot binds BMT `8162c81e07c1e6e65a6d06886e02d9057cfb5e12` and
actual Shared `deaa9e951bfaef493d97b600d6752a71e64ee39e`. Each arm contains seven
generated schemas plus the actual `RecordSchema.cs`, and only the three named SDK
generated compile items. Independent reconstruction recovers all original bytes
and the order of all 739 expressions. Nine discriminating controls pass, covering
omitted, duplicated, reordered, substituted and extra source content.

The actual application and arm captures match 23 analyzer DLL hashes and 21
selected Development options. Both shapes include the same two ILLink analyzer
items, with trim/single-file/AOT analysis switches false as in the application.
No analyzer was disabled. This does not assert equality of every compiler input,
reference or generated MSBuild property in the smaller diagnostic project.

The diagnostic uses SDK 10.0.401, isolated serial compilation, workstation GC,
conserve-memory 9, a 3 GiB heap cap, maintained 4 GiB admission, a 2 GiB free-memory
floor and a 3.75 GiB sampled owned-tree private/working-set stop. The full
application remains at a 6 GiB heap cap and 10 GiB admission. No unrelated process
was stopped and no application safeguard was lowered.

Historical failures remain: `schema-memory-1` stopped at Python executable
resolution before controls; `schema-memory-2` refused the two missing ILLink
analyzer items before Csc. The successful runner overlay fixes those diagnostic
issues and retains input equality checks. Neither failure is discarded or counted
as a successful original/partitioned measurement.

Evidence is retained under
[`TestOutput/adopted-plan-20261005/schema-memory/schema-memory-3/`](../../TestOutput/adopted-plan-20261005/schema-memory/schema-memory-3/summary.json).
The [detailed review](../../TestOutput/schema-memory-report-20261005/REPORT.md) and
[65-file evidence inventory](../../TestOutput/schema-memory-report-20261005/evidence.json)
record exact bytes, times, source, analyzer and runner bindings. Review manifest
SHA256: `50f7f17e33801f6a8738f5795432aa59794b526ee9210af5099b8e00ddd0046e`.
Frozen experiment manifest SHA256:
`262e46c483e9d1c9f86311338770082fd593fe2eea1e3b41b489c656f00b99b9`.

The result does not attribute the full application OOM to a particular analyzer
or prove that partitioning alone resolves it.

The subsequent `schema-runtime/schema-runtime-1/` run completes ten phases under
the maintained admission/monitor. Ten independent source-oracle controls and six
observer control groups pass. All four separately loaded ABBA assemblies produce
the same 62,892,395-byte public graph and match the independent original-source
value graph. Record order, reference topology, repeated root identity and compiled
initializer metadata match. All 739 source expressions remain exact. The observer
build reports three artifact-only warnings and zero errors. Recorded explicit
initializer and warm-getter timings do not measure natural application startup.

Production component `c917bc2c52bff7b27e0eea5815393fc6406b9e8e` changes only the
emitter, seven generated schemas and one test class. It preserves eager ordered
initialization and adds one ordinal private helper per record. It does not
regenerate external definitions. `schema-generator-2/` passes all four new and
five inherited cases with zero skips; its Development build has three existing
linked-helper warnings, zero errors and no new component findings. The first run
also passed nine cases; its one new test-only allocation warning was repaired and
its receipt remains intact.

[`schema-partition-checkpoint.json`](../../TestOutput/adopted-plan-20261005/schema-partition-checkpoint.json)
binds the component commit, source/runtime checks, generator receipts and retained
test DLLs. The original 95 inherited source pins were unchanged at that checkpoint.

Subsequent source6 binds BMT `eef91b6d`, actual Shared `deaa9e95`, 10,239 source
files and the matching Development profile. The real portable application build
passes with 1,076 warnings, zero errors, eight actual compiler invocations and
3,488 application compile items. MSBuild takes 685.88 seconds; the monitor takes
692.229 seconds. Sampled compiler private memory peaks at 3.078 GiB, owned-tree
private memory at 3.232 GiB and working set at 3.583 GiB. Its source-specific
diagnostic uses a 3 GiB managed heap cap, 6 GiB admission, 3.75 GiB tree limits and
the maintained serial coordinator. This does not establish a global minimum heap
or justify changing the normal 6 GiB heap / 10 GiB application admission policy.

The matching test build passes with 1,465 warnings, zero errors and three actual
compiler invocations alongside eight exact incremental reuses. MSBuild takes
371.51 seconds. Eleven project DLL/PDB bindings and the complete 178-file runtime
tree pass the source/input/payload audit. No AD0001/AD0002 exception is present in
either build. Retained audit failures and their separately qualified repairs are
not erased or counted as successes.

The actual focused run registers 1,410 cases across 47 classes: 1,407 pass, two
Battlespire scene cases fail and one malformed retail NIF explicitly skips.
Pre/post source verification passes. The failures are a malformed test fixture
and repeated source metadata exhausting the composition cap; the aggregate is
unaccepted. See `TestOutput/round5-schema-focused-failure-20261005/receipt.json`
(SHA256 `e31b79c77ce6a9596463f5a88b31d35da93b91ecea58fa8b73fbd17570698d26`)
and `round5-schema-test-validation-20261005/test-build-1/test-build-audit.json`
(SHA256 `e1239d68681fc92742f7fe846d77f6c780408e1559d3a8b7db1df0fe5632eef8`).
Subsequent topical commits and two test repairs make this a historical source
receipt. Fresh validation is required for changed sources. Windows Full, GUI,
Linux, consumer and startup acceptance remain open.
