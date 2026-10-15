# EGM full-domain validation

The new bounded reader retains every `FREGM002` header field, in either byte order,
both principal-component families, original float scales, packed XYZ shorts
and exact source SHA-256. The geometry-basis version at byte 20 is an identity
field, followed by forty reserved bytes. The retired renderer parser
(`EgmParser`, removed in P71) treated that word as reserved.

The implementation uses documented facts from the primary
[FaceGen format reference](https://facegen.com/dl/sdk/doc/manual/fileformats.html).
It includes no vendor or engine implementation. Encoded input is capped at
16 MiB, the domain at 500,000 vertices and each mode family at 200 entries,
matching the existing carving profile's bounds. Complete encoded length is
validated with wide arithmetic before mode allocation; non-finite scales and
scaled packed displacements fail explicitly. Unknown basis values remain
inspectable identities rather than being silently assigned a game profile.

## Command-line inspection

```text
btool egm inspect <file.egm>
btool egm inspect <file.egm> --json
btool egm inspect <file.egm> --data > <inspection.json>
```

The text form prints the vertex and mode counts, the geometry basis key,
the source SHA-256 and the encoded size. `--json` writes one
`bethesda-multitool/egm-inspection` document (`schemaVersion` 1) with every
header field and the reserved bytes, then each family's modes in source
order with index, scale, exact float32 scale bits and packed component
count. `--data` implies `--json` and adds every packed XYZ value in source
order, so the document rebuilds the accepted file byte for byte. The basis
key stays an opaque identity: the command assigns no game, actor profile,
coordinate frame or TRI/NIF binding. A file that cannot be read or is not
an accepted EGM writes one diagnostic to stderr and exits 1 before anything
reaches stdout.

## Explicit source and shape domain

`EgmShapeDomain.Create` requires the selected TRI and EGM documents, an
explicit expected basis key and exact coefficient family lengths. The EGM
vertex count must equal the selected TRI's V+K. Raw coefficient arrays carry
no self-identifying actor profile; callers remain responsible for supplying
coefficients from a verified matching basis. The function does not infer
that relationship from equal counts.

The result retains two separate full arrays: accumulated shape displacements
and TRI source coordinates plus those displacements. The latter is the
statistical target/reference domain. `ApplyBaseDisplacements` adds only the V
prefix to a copy of explicitly supplied unshaped NIF-local neutral positions.
Both are needed before statistical expressions: shaping the reference domain
alone would leave the displayed neutral mesh unshaped. The caller must supply
the original neutral positions, in the verified corresponding order and frame;
the method cannot identify a previous result or infer coordinate transforms.
It does not apply skinning.

Results own coefficient arrays and carry TRI/EGM hashes, the accepted basis
key and a coefficient hash. The canonical coefficient hash hashes ASCII
`EGMCOEF1`, little-endian uint32 basis, int32 family lengths, then original
float32 coefficient bits in symmetric/asymmetric source order. This retains
signed-zero identity without culture-dependent text formatting. The source
hashes remain separate parts of the provenance record.

Arithmetic multiplies mode scale by coefficient, then each packed component,
and accumulates symmetric then asymmetric modes in source order. It accepts
finite tiny/signed coefficients without epsilon suppression or clamping.
That is a deliberate diagnostic policy: the production render policy
(`EgmLegacyRenderAdapter`) skips coefficients whose magnitude is below `1e-7`
and may return null for nearly zero accumulated results. Compatibility tests
cover ordinary finite coefficients, and a separate tiny-coefficient control
demonstrates the known difference. No renderer behavior is replaced under an
equivalence claim.

## Paired corpus evidence

All 28 FNV head-family TRI/EGM pairs have exact V+K agreement, 50 symmetric
modes, 30 asymmetric modes and basis key `2001060901`. Examples: headhuman
has 1449 = 1211+238 vertices, eyes 245 = 49+196, female heads
2289 = 1211+1078. The pairs are every `meshes\characters\head\*.tri` with an
`.egm` sibling in the retail `Fallout - Meshes.bsa` (2,240 modes in all, and
no head EGM without its TRI). That archive holds 275 EGM files, all on the
same basis key; the DLC and update archives hold none. Proprietary source
bytes are not tracked.

The versioned shared `tools/validation/egm/inspect_pairs.py` reproduces the
pair checks from an explicit extracted directory and records source/mode
hashes. It reads only immediate ordinary pairs, skips linked entries and
reports missing or malformed pairs as failures. The P71 stage's
`egm_digests.py` (under `TestOutput/egm-production-switch-20261008/scripts/`)
reads the archive directly and adds independent float32 morph digests; a
numpy-free re-implementation agrees on all 112 of them.

Private SHA-256 anchors:

| EGM source | SHA-256 |
| --- | --- |
| `headhuman.egm` | `c83a1bd794232edcc77fe5a6e630b1bda3fc16deb83137323b8860734e71fcd0` |
| `eyelefthuman.egm` | `2786dd9ee171cc50ff25714c02bec4031aa81b18b0e2914a478a82c4f02d5915` |
| `headfemale.egm` | `796e512c82240be529b5933c490f64862e432d3112a8c5e017bcb649a1aa0121` |

Set `RUN_BUCKET_B=1` to run `EgmCorpusTests`. It resolves the archive through
`RealAssetPaths` (an explicit test-data root, the staged 2022 Steam build, then
the Steam install) and skips when none exists; it no longer reads
`BMT_EGM_PAIR_ROOT` or `BMT_EGM_PAIR_MANIFEST`. It checks the 275-file census
digest, the 28-pair set and its 2,240 modes, and per pair the source, TRI,
mode-payload and four morph digests through the production read path, plus the
diagnostic shape domain's agreement with the pre-skin result on ordinary
coefficients, including the statistical suffix.

`NpcCompositionPlanner.BuildHeadPlan` requests
`EgmLegacyRenderAdapter.ComputeAccumulatedDeltas(..., egm.VertexCount)` and
stores the full domain in `HeadPreSkinMorphDeltas`; mesh extraction later
consumes the visible prefix. Statistical-domain adoption still requires
source/basis validation, explicit part binding and preservation of
morph-before-skin behavior. No LIP alias, audio origin, face-animation renderer
hook is introduced here (big-endian PlayStation 3 EGMs are read since `24506389`; see the production path).

## Production render path (P71)

Since P71 the NPC render, export and GUI paths read EGM only through
`EgmRenderSource` (the archive set's ordinary lookup, then `EgmReader`) and
evaluate it only through `EgmLegacyRenderAdapter`. `EgmParser`, `EgmMorph`
and the `FaceGenMeshMorpher` evaluator were removed; a frozen copy lives in
the test project as `LegacyEgmRenderOracle`, the bit-pattern oracle.

The adapter keeps the old coefficient policy: the destination is the smaller
of the requested and source vertex counts, each family uses the shorter of
its modes and its coefficients, coefficients below `1e-7` in magnitude are
skipped, and each mode adds its packed components times (scale times
coefficient). `ComputeAccumulatedDeltas` (the base head, before skinning)
sums into a zeroed buffer and returns null unless a component exceeds `1e-9`
in magnitude. `ApplyInPlace` (hair, eyes, face parts and head equipment)
adds each mode's contribution directly to the part's positions, so each
coordinate is rounded after every mode, as before. For finite inputs whose
sums stay finite both are bit-identical to the retired evaluator. Where it
would pass a non-finite coordinate to the mesh, or return none at all because
a NaN coefficient poisoned every component, the adapter fails instead, and a
failure leaves the caller's positions unchanged. It is neither the
packed-head policy of `FaceGenPackedHeadMorpher` nor the diagnostic shape
domain above, and it establishes no coefficient provenance.

An EGM that no archive supplies keeps the old behavior: one warning, and the
part stays unmorphed. An EGM that resolves but fails strict validation is
cached as refused and throws on every use, naming the path, the archive and
the reason, so the actor fails (`FAIL:` in the CLI, an error in the GUI)
instead of rendering unmorphed. The retired parser returned null for most
malformed files, which rendered unmorphed without a word, and accepted a
trailing byte, a NaN scale or a zero vertex count. Every EGM in the retail
New Vegas (PC, 1.0 retail disc and Xbox 360 builds), Fallout 3 and Oblivion
archives passes the strict reader. The PlayStation 3 New Vegas build keeps
all 275 EGMs in its own `FALLOUT - FACEGEN.BSA` (uncompressed), each the PC file
with every u32 header word, float32 scale and int16 component byte-swapped and
the magic and the reserved bytes as stored: all 275 rebuild their PC
counterparts byte for byte (`24506389`). EgmReader chooses the byte order by
framing alone, little-endian first, big-endian when only those header words
frame the input; `EgmDocument.IsBigEndian` records it and `egm inspect` writes
`byteOrder`, so `--data` still rebuilds the source. The Xbox 360 EGMs and every
console EGT and TRI are the PC files themselves. The retired parser could not
read the PlayStation 3 files.

## Authored method costs

Let B be encoded bytes, N=V+K, M the number of source modes and R the number
of nonzero selected coefficients. Counts and arithmetic are bounded before
allocation. These are source-level bounds rather than measured performance:

| Operation | Time | Additional memory |
| --- | --- | --- |
| Header validation and scalar/property access | O(1) | O(1) |
| `EgmReader.Read`, `ReadModes` | O(B) | O(B) retained mode arrays and fixed wrappers |
| `ReadFileAsync` | O(B) plus filesystem costs | O(B) encoded bytes in addition to parsed arrays |
| Document/mode/result constructors | O(1) wrapper work | Owned arrays retained; fixed wrappers |
| `EgmBasisMode.GetDelta` | O(1) | O(1) |
| `EgmShapeDomain.Create`, `Accumulate` | O(M+N+N×R) | O(M+N) coefficient/displacement/reference arrays |
| `ApplyBaseDisplacements` | O(V) | O(V) returned neutral-position copy |
| Coefficient validation/hashing | O(M) | O(1) hash scratch; coefficient arrays are already owned |
| Finite vector check | O(1) per vector | O(1) |

SHA-256 processing and file-stream I/O are delegated BCL operations; I/O waits
are not asserted bounded. Cancellation is checked before file opening and
through the authored parsing/accumulation/copy walks, with at most 4096 scalar
components or vertices between checks in the large inner loops. Canonical
coefficient hashing is synchronous over at most 400 coefficients. Failure
does not expose a partial domain or mutate caller positions.

Independent Python validation passed 28 pairs and all 2,240 mode records.
The initial portable C# build completed with no errors and exposed two new
EGM diagnostics: exact float-zero comparison and synchronous cancellation in an
async test. The former now has a local documented suppression because epsilon
comparison would change the diagnostic policy; the latter awaits cancellation.

The final combined portable build includes full API XML documentation, the
separate `EgmBasisMode.cs` file and those corrections. It completed in 52.81
seconds with zero warnings/errors using the fast `SkipAnalyzers=true` gate.
All eleven EGM tests passed with zero skips in 1.425 seconds, including the
complete paired corpus comparison. All seventeen TRI regression tests also
passed with zero skips in 1.530 seconds. Reports are in shared
`TestOutput/bmt-egm-tests-final.log`, `TestOutput/bmt-tri-tests-egm-final.log`
and the adjacent xUnit report directories. Full analyzer and platform
acceptance are separate gates; these results do not claim renderer adoption or
completed immersive playback.
