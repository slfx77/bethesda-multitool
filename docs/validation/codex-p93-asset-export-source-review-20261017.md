# Asset selection export: manual callable review

This source review covers `Core/AssetBrowse/AssetExportService.cs`: three explicit
methods and three anonymous bodies. It also reads the existing nine declared test
cases, the `IGameFileSystem` bounded-read contract, Shared `AssetPath.Normalize`,
and the immediate DDX conversion entry. No application source changed and no tests
were executed. The current quest/music Full build remains a separate workload.

Let N be selected path references, P provenance entries, U distinct selected paths,
L the total length of normalized path text, and K the number of path segments.
Source enumeration, filesystem calls, conversion and progress callbacks have
their own costs; the service does not make them constant-time or cancellable.

| Body | Managed work | Auxiliary storage |
| --- | --- | --- |
| ExportAsync, outer body | O(N) selection materialization plus provenance normalization/dictionary construction; expected O(P + provenance-key characters), with dictionary collision behavior separate. Directory normalization is proportional to its path text. | O(N) borrowed string references, O(P) dictionary entries plus normalized keys, and captured worker state. Enumeration is eager and has no service-level item-count bound. |
| Provenance key selector | O(key length), through the actual linear normalization implementation. | O(key length) when replacement or canonicalization allocates. |
| Provenance value selector | O(1) reference access. | O(1); value string is borrowed. |
| ExportAsync worker | Expected hash lookup work proportional to path text, plus destination-prefix construction, source reads, conversion, writes/flush/rename and callbacks. Hash collision costs are separate. Each accepted distinct item is processed serially. | O(U) visited/result entries and retained path/error text, plus current input, converted output and decoder workspace. The captured N/P collections remain alive. |
| ThrowIfInputReplacement | O(source + relative + destination text lengths), with at most one directory-existence query. | O(source + relative text lengths) for normalized/combined path strings. |
| ResolveDestination | O(relative text + sum of constructed prefix lengths), plus O(K) filesystem metadata calls. Repeated Path.Combine copies make a deeply segmented path potentially quadratic in its character count. | O(root + relative text) live local strings/segments; cumulative allocation follows the prefix-length sum. |

The 512 MiB constant is the per-item stored/expanded **read** limit delegated to
`TryReadAllBytesBounded`. It is not a cap on the complete operation, converted DDS
size or converter workspace. Input and converted arrays can overlap in lifetime.
The immediate `DdxConverter.ConvertFromMemoryWithResult` takes no output budget
or cancellation token; the full parser/codec resource bound remains separate.

Preservation and lifecycle behavior read from the current source:

- Both preliminary metadata and actual successful-read provenance are checked
  against the output path. The actual-read check is necessary after a failed
  override falls through to another source.
- Cancellation is checked before each item, after reading, after conversion and
  before final publication. `OperationCanceledException` is excluded from the
  per-item catch. The synchronous read/conversion/write/flush calls themselves
  do not receive this token.
- A unique sibling temporary file uses CreateNew; the final rename honors the
  overwrite option. Already published items survive later cancellation/failure.
- The existing path checks reject root/child reparse points at observation time.
  They compare lexical paths, not filesystem object identities; ancestor links,
  hard links and concurrent path replacement require separate filesystem work
  before a stronger preservation claim is made.
- A temporary-file deletion failure can escape the finally block and end the
  batch. A progress callback can throw after an item has been published. The
  declared tests cover successful cleanup after publication failure and ordinary
  callbacks, not those two failure paths. Preserve this as a lifecycle finding.

Existing declared coverage is seven Facts plus one two-row Theory: provenance,
deduplication/continued failures, traversal/input/overwrite protection, corrupt
DDX, actual-read input protection for loose/archive sources, cancellation during
read, publication failure cleanup, and cancellation after success. Their presence
is not a fresh execution result.

At settled source, reconcile these six manually identified bodies and their
fingerprints with the semantic DevTools inventory. Complete converter resource,
filesystem identity, cleanup-failure and callback-failure qualification alongside
the applicable lifecycle/performance gates. This document records a scoped P93
review, not complete P93, P94, operation parity or platform acceptance.
