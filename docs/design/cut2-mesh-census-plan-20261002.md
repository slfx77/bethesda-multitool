<!-- Implementation plan for the cut-2 `mesh census` command (design section 3.7, the row "mesh census <input...> (cut 2)", and section 7.1). Drafted 2026-10-02 by a read-only planning pass over the primary checkout C:/dev/Multitool/BethesdaMultitool at HEAD 11cf8502 (tree clean apart from the Shared gitlink, which a running chain moves to canonical 78c4ef42). The design (docs/design/model-document-design-20260923.md) stays authoritative; where this plan narrows it, section 11 says why. Nothing was built, tested or launched; the only measurements are two Python census runs, one process at a time, over one 4.2 MB BSA. -->

# Cut-2 `mesh census`: implementation plan

I read the design, the Python oracle (`tools/scripts/nif_feature_probe.py`, `nif_cover.py` with its README, `nif_cover_expectations.py`), the checked-in oracle rows and cover manifests, the `mesh` shell and workflow, every registered reader's probe, format metadata, coverage census, native rows and diagnostics, and the Shared contracts they implement. I changed nothing under `src`, `tests` or Shared. The staged file is this plan alone (`docs/design/cut2-mesh-census-plan-20261002.md`).

- **Checkout:** `C:/dev/Multitool/BethesdaMultitool`, HEAD 11cf8502. The Shared gitlink was being moved to 78c4ef42 while this was written; every Shared file cited below was read from the checked-out submodule and none of the cited contracts (probe, registry, read lifetime, coverage, info and dump operations, memory gate) is touched by that move.
- **Path prefixes:** `BMT/` = `src/BethesdaMultitool/`, `SH/` = `shared/Multitool.Shared/src/`, `T/` = `tests/BethesdaMultitool.Tests/`, `S/` = `T/Core/Modeling/Samples/`, `P` = `tools/scripts/nif_feature_probe.py`, `C` = `tools/scripts/nif_cover.py`.
- **Labels:** **(measured)** was observed in this pass or carries a receipt in the repository; **(assumed)** is a chosen value awaiting an owner ruling; **(inferred)** is reasoning not checked against data.

## 0 Measured baseline

### 0.1 The Python census, run on one archive (measured)

`python P census "Sample/Builds/Fallout - New Vegas (2022-5-24, Steam - Final)/Data/CaravanPack - Main.bsa" --out caravan_cut1a.jsonl` (default scope, details on) and the same with `--scope cut1b --payloads --no-details`. Both runs: 3 files seen, 3 written, 0 declined, 0 with errors, reported as 0.0 s; the detailed JSONL is 49,720 bytes, the detail-free one 4,196 bytes. One record per line, keys in this order:

```
sha256, size, key {headerString, version, userVersion, bsVersion, bigEndian}, keyString ("20.2.0.7/uv11/bs34/LE"),
blockTypes {name: count}, blockCount, tags [sorted "name=value"], details {...}, errors [], declined null|reason,
platform ("pc"), ms, path (relative to source, "meshes/nvdlcpre3/armor/preordleather/preordleatherarmorf.nif"),
source (the archive path)
```

`details` carries `nodes, alpha, shaders, materials, controllers, sequences, geometries, skins, texturing, textureSets, particleData, platform, unparsedTypes, blocks`; with `--no-details` it carries `unparsedTypes` only. The three files are all `20.2.0.7/uv11/bs34/LE`; they emit 29 distinct default-scope tags (for example `alphatest=GREATER/127`, `clamp=PP/WRAP_S_WRAP_T`, `partitions=1..7`, `sf1=FaceGen`, `shadertype=14`, `texslots=0,1,4,5`, `ctrl=NiTransformController->NiNode`, `interp=NiTransformInterpolator`) and, at `--scope cut1b --payloads`, 10 `anim:` tags on the one animated file (`anim:animated`, `anim:clock:negStart`, `anim:clock:zeroLen`, `anim:ctrl:NiTransformController|cycle=CLAMP|active=1|mgr=0`, `anim:key:NiTransformData/xyz/QUADRATIC_KEY`, `anim:key:negTime`, four `anim:state:NiTransformInterpolator/...`). The cut1b scope lost no default-scope tag on any of the three files.

### 0.2 The oracle rows and manifests (measured by reading them)

| File | Rows | Row shape |
|---|---|---|
| `S/cut1a-probe-expectations.jsonl` | 232 | keyed by `sha256`; `entry, role, key, size, resolvedFrom, resolvedStep, declined, platform, tags, errors, header {version, userVersion, bsVersion, bigEndian, blockCount}, blockTypeNames, blockTypeIndices, unparsedTypes`, then the A1 field dictionaries (`avObjects, alpha, materials, stencil, zbuffer, vertexColor, shaders, textureSets, texturing, sourceTextures, geometryData, skins, morphData, morphers, packed`) |
| `S/cut1b-probe-expectations.jsonl.gz` | 230 | the same plus `probeScope: "cut1b"`, `probePayloads: true`, `payloads`, `animation`; `tags` include the `anim:` vocabulary |
| `S/cut1a-cover-manifest.json` | 17 keys, 232 files | `nif_cover.py` schema 2: per key `cover.method` (`milp` on all 17, proved on both stages), roles `cover`, `floor`, `declined-control`, pinned `sha256`, `size`, `source`, `entry`, `alsoIn` |
| `S/cut1b-cover-manifest.json` | the cut-1b keys | schema 2 with the `skeleton` role and pins |
| `S/cut1c-cover-manifest.json` | 31 rows | roles `design, proposed, alternate, declined-control, edge-control`; `tag` (`v2.5, v2.6, v2.7, v5.0, MZ, null`), `container` (`arch3d-bsa, xngine-bsa, rob, loose`), `game`, `controls[]` by name, `storedSha256` and `storedSize` beside the payload pins |
| `S/cut2-starfield-mesh-cover-manifest.json` | 60 cover + 7 edge + 16 controls | per row `cell` (`v2|w0|lod0|nocol|nouv1|m1`) and `tags` from the 19-name vocabulary of `starfield_mesh_probe.secondary_tags` |
| `S/cut2-shadowkey-cover-manifest.json` | 22 slot rows, 9 zone rows, 24 decline controls, 12 synthetic | slot `cell` (`frames=128+|sequences=5+|skins=1|texture=16x16`) and 18-name tags; zone `cell` (`fog=black|grid=128x128|painted=True|palette-key=magenta|sky=counted`) and 12-name tags |

The Shadowkey and Starfield expectation files (46 and 80 lines) open with a header line that states every digest rule and carry no probe-style tag lists; their tags live in the manifests.

### 0.3 What the C# readers expose today (measured by reading the code)

Every registered reader (`BMT/Core/Modeling/BethesdaModelRegistration.cs:67-73`: NIF, Starfield `.mesh`, XnGine `.3D`, Redguard `.3DC`, Shadowkey mesh record, Shadowkey zone) answers the Shared probe (`SH/Slfx77.Multitool.Core/Models/Sources/IModelSourceReader.cs`) with a `ModelProbeResult` whose evidence description is the reader's identity text (`NifModelProbe.Describe`: `NIF 20.2.0.7, user 11, BS 34, little-endian`, plus `, .kf animation stream`; `XnGineModelFormatMetadata.Describe`: `XnGine v2.7 mesh, 8-byte plane headers, 48 points, 34 planes`; `Redguard3DcModelFormatMetadata.Describe`; `Shadowkey mesh record: N frames, N vertices, N faces`; the Starfield walk's `meshlet tail`/`no meshlet tail` note), declares `ModelSourceFormatMetadata` with its variant strings, and returns from `Read` a `ModelReadResult` whose `Coverage` is the independent census (NIF: one `block:{i}` element per header block with the type name as its kind; Starfield: one element per non-empty section; XnGine and `.3DC`: header, points, normals, `plane:{k}`, data areas, unclaimed ranges; Shadowkey: header, `positions:{frame}`, uvs, faces, texture header, `skin:{k}`, `sequence:{k}`) and whose `Document` carries typed state plus native rows: NIF `bmt.nif.header` (version, user version, BS version, block count, `blockTypes`, `blockTypeIndices`, `strings`), `bmt.nif.block` per block (`index, type, offset, size, name, decode {mode, consumed, complete, failure}, node {flags, hidden, transform {orthonormalityError, determinant, rotationRowMajor, scale}, role, palette, ...}, fields` = every decoded field under its nif.xml name, structs nested, arrays over 64 elements summarized as count plus SHA-256, a block's fields over 64 Ki characters summarized as a whole, and a row downgraded to `summarized: "document native-state budget"` when the 256 MiB payload budget runs out), `bmt.nif.material` (facts: alpha, stencil, zBuffer, vertexColor, texturing, shade, textureSet, specular, layers with transforms), `bmt.nif.primitive` (normals, uvSets, vertexColors, tangents, triangles), `bmt.nif.skin`, `bmt.nif.texture`, `bmt.nif.animation.clip` (controlled blocks with resolved `nodeName`, `controllerType`, `controllerId`, `interpolatorId`, `interpolatorRef`, `controllerRef`; per-track `keyType`, `keyCount`, `state`; events); Starfield `bmt.starfield.mesh.header` (`version, sections, indexCount, vertexCount, scale, weightsPerVertex, lodIndexCounts, meshletTail, firstNormalW, normalW, tangentW, uv0NonFinite, uv1NonFinite, unusedVertices`), `.quantization` (`quantizedMaxAbs`), `.meshlets` and `.cull` (counts), `.dec4-sentinels`; Shadowkey `bmt.shadowkey.mesh.header` (`frames, vertices, uvCount, faceCount, textureHeader, skins, width, height, unusedVertices, closed, signedVolumeX6`), `.sequences` (`start, end, rate, length`), `.frames`; XnGine `bmt.xngine.header` (`tag`, the header dwords), `.planes`, `.omitted-planes`, `.unreferenced-points`, `.uv-rule`, `.container`; Redguard `bmt.redguard.3dc.*`; plus every reader's diagnostics (`SceneDiagnostic.Code`).

The reader byte bounds: NIF 256 MiB (`NifModelReader.MaximumSourceBytes`), Starfield `.mesh`, XnGine `.3D` and Redguard `.3DC` 16 MiB (`*FormatMetadata.MaximumSourceBytes`), Shadowkey mesh record and `.zmp` 1 MiB. The probe prefix is 64 KiB (`ModelSourceCandidate.MaximumProbeBytes`). The memory gate admits an item at max(4 GiB, 8 x source bytes + companion allowance + 2 GiB) (`ModelMemoryEstimate`), and `BethesdaModelWorkflow.EstimateMemory` passes the source length (256 MiB when unknown) plus 256 MiB companions plus 512 MiB writer workspace.

## 1 Command shape

```
mesh census <input...> [-e|--entry <path> ...] [--all] [--json] [-o|--output <file.json>] [--overwrite]
                       [--game <name>] [--platform x360|ps3] [--skeleton <file>] [--data-root <dir> ...]
```

- **Inputs** (one or more, each expanded exactly as `mesh convert` expands it, `BMT/Core/Modeling/BethesdaModelWorkflow.cs:462-490`): a loose file (its folder is the source), a directory (recursive, `ModelInputExpansion.DirectoryAsync` over a `FolderAssetSource`, every file a candidate regardless of extension), or an archive by the workflow's own rule (`BethesdaModelWorkflow.IsArchive`: `.bsa` or `.ba2` by extension, opened by content through `AssetBrowseSession.TryOpenGameArchive ?? OpenArchive`, enumerated by `ModelInputExpansion.ContainerAsync`). An archive input requires `--entry` (repeatable, exact entry paths, case-insensitive as the source's path comparer) or `--all` (design section 3.3's rule for containers); `--entry` is accepted only when exactly one archive input is given, several archives take `--all`. Inputs are processed in command-line order, entries in enumeration order.
- **Read-context options** are the siblings' (`MeshCommand.CreateGameOption/CreatePlatformOption/CreateSkeletonOption/CreateDataRootOption`), passed through `BethesdaModelWorkflow.CreateAppOptions` unchanged. There is no scope switch and no selector flag (owner ruling: no flags that switch code over): the census always emits everything the readers expose.
- **Outputs:** the text summary on standard output; `--json` writes the `multitool.mesh-census/1` document to standard output instead; `--output` publishes it as a staged file through `StagedStreamExport.WriteGeneratedAsync` (the `mesh dump --output` pattern, `BethesdaModelWorkflow.DumpToFileAsync`), refusing an existing file without `--overwrite`, a directory, or the input itself; a canceled or failed run publishes nothing.
- **Exit codes:** 0 when every item reached a terminal census row (Supported read, Unsupported, NotAModel found by expansion); 1 when any item Failed, was NotAttempted (memory admission), was Ambiguous, or when an explicitly named input (a file argument or a `--entry`) is NotAModel or unreadable; 2 for a usage error (`MeshCommand.MapUsageExitCode` already maps `mesh` parse errors to 2); 130 on cancellation. An explicitly named Unsupported file exits 0: a decline is census content (the Python census records declined files as rows and exits 0), unlike `mesh info`, where it exits 1 **(assumed, section 11)**.

**Text summary** (bounded: aggregates and the cover, never one line per file):

```
census  <input>: 19,279 entries, 19,101 read, 171 declined, 7 not models, 0 failed, 0 ambiguous  (3m 12s)
key     20.2.0.7/uv11/bs34/BE  reader bmt.nif  files 14,896  block types 150  tags 279  cover 101 (greedy+prune)
        ...one line per key, then per key the cover files: role, size, items, entry, sha256 prefix...
declined 20.2.0.7/uv11/bs33/LE  files 272  control meshes/.../x.kf (14,032 B)
absent  normals=nonunit, anim:key:negTime (beyond 64 keys), ...   (the vocabulary the readers do not expose; section 5)
totals  files 19,279  keys 9  cover files 142  bytes 38.2 MB
```

## 2 The JSON document, schema `multitool.mesh-census/1`

Written by hand with `Utf8JsonWriter` (`MeshCensusJsonWriter`), the way Shared's `ModelInfoJsonFormatter` writes `multitool.mesh-info/1`: no `JsonSerializer` call anywhere on the path, because the CLI is `PublishTrimmed` and reflection-based serialization throws in the shipped exe while passing every in-process test (`CliExeRunner` and the memory note `bmt_cli_trimmed_reflection_json`). Shared's `ModelInfoJsonContext` is `internal` to Shared and cannot be reused from BMT; BMT needs no context of its own because nothing is serialized by type. Property order is fixed, lists are sorted, no timestamps, so two runs over the same inputs give byte-identical documents.

```
{ "schema": "multitool.mesh-census/1",
  "options": {"game", "platform", "skeleton", "dataRoots": [...], "all": bool, "entries": [...]},
  "readers": [{"formatId", "displayName", "variants": [...]}],          // ModelFormatCatalog.Capture, registration order
  "inputs":  [{"path", "kind": "file|directory|archive", "items": N}],
  "files":   [{"input": index, "entry", "source": {"sourceId", "path", "occurrenceId", "provenance"},
               "size", "sha256",                                         // sha256 null for NotAModel (section 4.1)
               "reader": "bmt.nif"|null, "verdict": "Supported|Unsupported|NotAModel|Ambiguous|Failed|NotAttempted|Canceled",
               "confidence": "Confirmed|Tentative"|null, "evidence", "reason",
               "key", "variants": [...],
               "blockTypes": {name: count}|null,
               "tags": [...sorted...],
               "undecidable": [...tag families this file's rows could not decide, section 5.4...],
               "coverage": {"total", "typed", "nativeOnly", "dropped"}|null,
               "nativeRows", "summarizedRows", "diagnostics": N,
               "elapsedSeconds", "memory": {"estimatedBytes", "peakPrivateBytes", "minimumAvailableBytes"}|null}],
  "keys":    [{"key", "reader", "files", "supported", "declined", "failed",
               "blockTypes": {name: filesCarryingIt}, "tags": {tag: filesCarryingIt}}],
  "tags":    {tag: filesCarryingIt},                                     // every key together
  "vocabulary": {"<formatId>": {"absent": [{"family", "reason"}]}},      // static, section 5
  "cover":   {"method": "greedy+prune", "tieRule": "most new items, then fewest bytes, then lowest SHA-256",
              "identity": "sha256",
              "keys": [{"key", "items": {"blockTypes", "tags", "total"}, "candidates", "distinctItemSets",
                        "greedy": N, "pruned": N, "uncovered": [],
                        "files": [{"role": "cover|declined-control", "sha256", "size", "entry", "input",
                                   "itemCount", "alsoIn": [{"input", "entry"}]}]}]},
  "totals":  {"files", "supported", "declined", "notModels", "failed", "ambiguous", "keys", "coverFiles", "coverBytes",
              "elapsedSeconds"} }
```

`files[].memory` is the `ModelMemoryUsage` the gate samples (estimate and peaks); `elapsedSeconds` is per item, the Python `ms` equivalent.

## 3 File blueprint

Only new files, plus one registration line.

| Path | Role |
|---|---|
| `BMT/CLI/Commands/Mesh/MeshCommand.cs` | **The one existing file changed:** `command.Subcommands.Add(MeshCensusCommand.Create());` after the `package` line, and nothing else (the `using` is already `BethesdaMultitool.CLI.Commands.Mesh`, the same namespace, so no using line is needed; the brief allows one). |
| `BMT/CLI/Commands/Mesh/MeshCensusCommand.cs` | `Create()` (arguments, options, `SetAction`), `ExecuteAsync(...)` with the siblings' `GuardAsync` exception mapping, text or JSON output, `--output` publication. |
| `BMT/Core/Modeling/Census/MeshCensusWorkflow.cs` | Input expansion (section 1), companion and skeleton composition through the public `BethesdaModelWorkflow.OpenTextureCompanions`, `CreateAppOptions`, `EstimateMemory`, `IsArchive`; the per-item loop; it re-states the workflow's two private helpers (open one loose file in its folder; open one archive as `BethesdaBrowseSource`) because they are private (section 11, Q1 asks to make them internal). |
| `BMT/Core/Modeling/Census/MeshCensusOperation.cs` | One item: `ModelSourceCandidate.CreateAsync` (64 KiB), `ModelSourceRegistry.Probe`, the memory gate (`ModelMemoryGate.RunAsync` with `EstimateMemory`), `ModelReadLifetime.ReadAsync` with `ModelReadPurpose.Inspection` and `ModelNativeDetail.Metadata`, facts extraction, `RetireAsync` in `finally`; the `ModelDumpOperation` shape (`SH/.../Inspection/Dump/ModelDumpOperation.cs:62-140`), because `ModelInfoResult` does not retain the document and the tags need it. |
| `BMT/Core/Modeling/Census/MeshCensusVerdict.cs` | The verdict enum (section 2). |
| `BMT/Core/Modeling/Census/MeshCensusRecord.cs` | The immutable per-file record; bounded text; `undecidable` families. |
| `BMT/Core/Modeling/Census/MeshCensusFacts.cs` | Reader-agnostic facts from a `ModelReadResult` and a probe result: key, variants, block types, coverage counts, native and summarized row counts, SHA-256 (section 4). |
| `BMT/Core/Modeling/Census/MeshCensusTagger.cs` | Dispatch by `FormatId` to the per-reader taggers; the reader's own `undecidable` accounting. |
| `BMT/Core/Modeling/Census/NifCensusVocabulary.cs` | The enum name tables transcribed from nif.xml exactly as `P` spells them (`ALPHA_FUNCTION`, `TEST_FUNCTION`, `STENCIL_TEST`, `STENCIL_DRAW`, `CLAMP_MODE`, `APPLY_MODE`, `SOURCE_VERTEX_MODE`, `LIGHTING_MODE`, `CYCLE_TYPE`, `KEY_TYPE`, `SHADER_FLAGS1` and `SHADER_FLAGS2` with the two corrected spellings `Parallax_Occlusion` and `No_Transparency_Multisampling`, `SHADER_FAMILY`), with XML docs naming the nif.xml line each came from. |
| `BMT/Core/Modeling/Census/NifCensusBlockFields.cs` | Typed accessors over a `bmt.nif.block` row's `fields` object (scalar, float, ref, string index, nested struct, array-or-summary), returning "undecidable" instead of a value when the array or the block was summarized or its decode is incomplete. |
| `BMT/Core/Modeling/Census/NifCensusPropertyTags.cs` | Section 5.1 rows 1 to 25 (alpha, stencil, z-buffer, material, vertex color, texturing, shader, texture set, texture effect, furniture). |
| `BMT/Core/Modeling/Census/NifCensusNodeTags.cs` | Rows 26 to 37 (hidden, rotation checks, billboard, switch, LOD, geometry streams, packed, skin, the additive linkage). |
| `BMT/Core/Modeling/Census/NifCensusControllerTags.cs` | Rows 38 to 46 and the `anim:ctrl`, `anim:clock`, `anim:seq:*` rows of 5.2. |
| `BMT/Core/Modeling/Census/NifCensusKeyTags.cs` | The `anim:key`, `anim:tbc`, `anim:quad`, `anim:quat`, `anim:bspline`, `anim:state`, `anim:morph`, `anim:text` rows of 5.2. |
| `BMT/Core/Modeling/Census/StarfieldCensusTags.cs`, `ShadowkeyCensusTags.cs`, `XnGineCensusTags.cs` | Section 5.3 (XnGine covers `.3D` and `.3DC`). |
| `BMT/Core/Modeling/Census/MeshCensusAggregates.cs` | Per-key and global counters (section 7.1). |
| `BMT/Core/Modeling/Census/MeshCensusCover.cs` | The greedy-plus-pruning selector over item bitsets (section 7.2). |
| `BMT/Core/Modeling/Census/MeshCensusDocument.cs` | The whole result (inputs, files, keys, tags, vocabulary, cover, totals). |
| `BMT/Core/Modeling/Census/MeshCensusJsonWriter.cs`, `MeshCensusTextWriter.cs` | Section 2 and the text summary. |
| `T/Core/Modeling/Census/*Tests.cs`, `T/CLI/Commands/Mesh/MeshCensusCommandTests.cs`, `MeshCensusExeSmokeTests.cs` | Section 10. |

Every file is one top-level type, under the loose 500-line limit, no `partial` classes, XML docs on every member, US English, no em dashes; inside `string.Create(provider, ...)` every concatenated operand is an interpolated string (the CS1620 trap). The taggers read rows through `System.Text.Json.Nodes` (`JsonNode.Parse` of the row's `PayloadJson`, the way `NifModelOracleSupport.BlockRows` does in the tests), which is reflection-free.

## 4 Per-file derivation

### 4.1 Reader, verdict, key, variants, size, SHA-256

- **reader / verdict / confidence / evidence / reason:** the `ModelSourceSelection` (NotAModel, Ambiguous with every match's format id in `reason`, Unsupported with the match's reason, Supported) and then the read's outcome (Completed, or Failed and Unsupported from a `NotSupportedException` such as a `.kf` with no skeleton, NotAttempted when the gate times out, Canceled).
- **size:** `AssetEntry.Length` (null for an LZSS entry whose decoded length is unknown until extraction; then the read's byte length).
- **sha256:** the reader's own digest of the bytes it read (every registered reader hashes them): the `bmt.nif.header`, `bmt.starfield.mesh.header` and `bmt.shadowkey.mesh.header` rows' `sha256`, else the document's `SourceProvenance` digest; for an Unsupported file the census reads the bytes once under `NifModelReader.MaximumSourceBytes` and hashes them; for NotAModel it is null. The Python hashes every file it walks, but it walks by extension; the C# walks by content and never reads a non-model payload (section 9).
- **key:** NIF: the Python spelling `<version>/uv<user>/bs<bs>/<LE|BE>` from the `bmt.nif.header` row's `version`, `userVersion`, `bsVersion` and `byteOrder` members when read, else parsed from the probe evidence, whose shape is exactly `NifModelProbe.Describe` (a unit test pins the parse against a synthetic Unsupported probe). Starfield: the `StarfieldMeshModelFormatMetadata` variant the header row's `version` and `meshletTail` select. XnGine: `XnGineModelFormatMetadata.DescribeVariant(tag, planeHeaderLength)`; Redguard: `Redguard3DcModelFormatMetadata.DescribeVariant(tag, recordDwords)`; Shadowkey mesh: `StaticVariant` or `AnimatedVariant` by the header row's `frames`; zone: `CountedSkyVariant` or `UncountedSkyVariant`. These classes are `internal` in the same assembly, so the census calls them and the key is the catalog's own text, never a re-spelling.
- **variants:** every catalog variant the file matches (a Shadowkey record with several skins matches `MultiSkinVariant` too).
- **blockTypes:** NIF: counted from the header row's `blockTypes` and `blockTypeIndices` (equal to the coverage elements' kinds, which is what `NifModelCoverage.Census` builds them from); other readers: the coverage element identities with their `:k` ordinals folded (`lod:0, lod:1` count as `lod` x2; `plane:k` as `plane` x N; `positions:k` as `positions` x N), so the table is a type census of the reader's own element kinds. Null for Unsupported and NotAModel: the probe result carries no block table and the census does not re-parse a declined file (section 11, Q3).

### 4.2 Coverage and rows

`coverage` is the `ModelSourceCoverage` counts (the independent denominator). `nativeRows` is `Document.NativeStates.Count`; `summarizedRows` counts `bmt.nif.block` rows carrying `summarized` (budget) or `fields.summarized` (over 64 Ki characters) or an incomplete `decode`, and other readers' rows carrying `summarized: true`.

## 5 Tag vocabulary

The rule for every row: a tag is emitted only when the readers expose the exact fact the Python tag is made of; a family with no source is **absent** (listed under `vocabulary.<formatId>.absent` with the reason, never approximated); a family whose source is present in general but summarized in this file's rows is **undecidable** for the file (listed in `files[].undecidable`). Enum names come from `NifCensusVocabulary` (section 3). "fields" below means the `bmt.nif.block` row's `fields` object under the nif.xml field name; "type" means the block type from the header block table.

### 5.1 Static tags (`P` `extract_tags`, lines 2571-2857)

| # | Python tag | Python source | C# source | Status |
|---|---|---|---|---|
| 1 | `blend=SRC/DST` | NiAlphaProperty flags bit 0, bits 1-4, 5-8 | fields `Flags` of every NiAlphaProperty block (the decoded u16), decoded with the same shifts; cross-checked against `SceneRenderState.Blend` of the materials that inherit it | derivable |
| 2 | `alphatest=FUNC/T` | bit 9, bits 10-12, `Threshold` | fields `Flags`, `Threshold` | derivable |
| 3 | `blend+test=1` | both | same | derivable |
| 4 | `nosorter=1` | bit 13 | fields `Flags` | derivable |
| 5 | `clamp=FAMILY/MODE` | BSShader*LightingProperty `Texture Clamp Mode`; family by type | fields `Texture Clamp Mode`; family from the type through `SHADER_FAMILY` | derivable |
| 6 | `texclamp=MODE` | NiTexturingProperty map `Flags` bits 12-13 | fields of each present map (`Base Texture` ... `Decal 3 Texture`): `Flags` bits 12-13 | derivable |
| 7 | `uvxform=1` | map `Has Texture Transform` | the same map struct's `Has Texture Transform`; also `bmt.nif.material` `layers[].transform` | derivable |
| 8 | `apply=MODE` | NiTexturingProperty `Flags` bits 1-3 | fields `Flags` | derivable |
| 9 | `texslots=...` | BSShaderTextureSet `Textures` non-empty | fields `Textures` (6 entries, under the 64-element inline limit) of the set the shader's `Texture Set` ref names | derivable |
| 10 | `normalalpha=1` | SF1 bit 0 with a non-empty slot 1 | fields `Shader Flags` bit 0 plus row 9 | derivable |
| 11 | `speccompanion=1` | platform `x360` (from `--platform` or a source-path token) and slot 1 ending `_n` | `bmt.platform` = `x360` from `--platform` only (the census infers nothing from paths) plus row 9's name | derivable when `--platform x360` is given; otherwise never emitted and `options.platform` says why (section 11, Q5) |
| 12 | `shadertype=N` | `Shader Type` | fields `Shader Type` | derivable |
| 13 | `sf1=NAME`, `sf2=NAME` | `Shader Flags`, `Shader Flags 2` bits | fields, names from `SHADER_FLAGS1/2` with the two corrected spellings | derivable |
| 14 | `shaderzbuf=test:N/write:N` | SF1 bit 31, SF2 bit 0 | same fields | derivable |
| 15 | `unlit=1` | type BSShaderNoLightingProperty | header block types | derivable |
| 16 | `falloff=1` | NoLighting falloff quadruple rounded to 4 decimals != (1, 0, 1, 0), BS > 26 | fields `Falloff Start Angle`, `Falloff Stop Angle`, `Falloff Start Opacity`, `Falloff Stop Opacity` (the row writes floats round-trip exact), the same rounding in double | derivable |
| 17 | `envscale!=1` | `Environment Map Scale` | fields | derivable |
| 18 | `refraction=1` | PPLighting `Refraction Strength` != 0 | fields | derivable |
| 19 | `emitmult!=1` | NiMaterialProperty `Emissive Mult`, BS > 21 | fields | derivable |
| 20 | `emissive=1` | `Emissive Color` non-zero | fields (a 3-float struct) | derivable |
| 21 | `alpha!=1` | `Alpha` | fields | derivable |
| 22 | `vcolor=src:X/light:Y` | NiVertexColorProperty `Flags` bits 4-5 and bit 3 | fields `Flags` | derivable |
| 23 | `zbuf=test:N/write:N/func:F` | NiZBufferProperty `Flags` bits 0, 1, 2-4 | fields `Flags` | derivable |
| 24 | `stencil=enable:N/draw:MODE/test:FUNC` | NiStencilProperty `Flags` bits 0, 10-11, 12-14 | fields `Flags` | derivable |
| 25 | `texeffect=clamp:MODE/type:N` | NiTextureEffect `Texture Clamping`, `Texture Type` | fields | derivable |
| 26 | `hidden=1` | NiAVObject `Flags` bit 0 | `node.hidden` of every placed block, fields `Flags` bit 0 for an unplaced NiAVObject (the Python tags every parsed one) | derivable |
| 27 | `rot=nonorthonormal` | max over column dots of \|R R^T - I\| > 1e-3, columns in nif.xml storage order | recomputed in double from fields `Rotation` (the 9 stored floats, a nested struct) with the Python's exact formula; **not** the reader's `orthonormalityError`, which dots rows (R R^T versus R^T R differ off the orthonormal set) | derivable |
| 28 | `rot=reflected` | determinant < 0 | the same recomputation | derivable |
| 29 | `billboard=N` | NiBillboardNode `Billboard Mode` | fields `Billboard Mode`; cross-check `SceneBillboard.RawMode` on the placed node | derivable |
| 30 | `switch=1`, `lod=1` | types present | header block types | derivable |
| 31 | `vcolors=1`, `uvsets=N`, `normals=0\|1`, `tangents=1` | NiTriShapeData/NiTriStripsData `Has Vertex Colors`, `BS Data Flags` bit 0 (UV) and bit 12 (tangents), `Has Normals` | the same scalar fields of the NiTri*Data blocks (never NiPSysData, by type), so summarized vertex arrays do not matter | derivable |
| 32 | `normals=nonunit` | up to 64 sampled normals with \|n\|^2 off 1 by > 0.02 | the sampled normals are in the summarized `Normals` array, and no row records a non-unit count | **absent** (recommendation in section 11, Q2) |
| 33 | `packedgeom=1` | type BSPackedAdditionalGeometryData | header block types | derivable |
| 34 | `additive+nonuniformvcolor=1` | additive or mixed blend on a geometry whose stored colors vary, inline NiTri*Data only | the geometry's `Properties` refs (fields, under 64) to its NiAlphaProperty, and the colors: the typed primitive's raw vertex colors when the data block is Typed and its data is NiTri*Data (the reader keeps raw float colors as stored); the uniformity test is exact equality of every color with the first, as the Python's byte comparison is; packed console data never qualifies, by type | derivable for typed inline geometry; undecidable when the data block is NativeOnly (no primitive) |
| 35 | `additive+psys=1` | additive blend on an NiParticleSystem | fields `Properties` of every NiParticleSystem block plus row 1 | derivable |
| 36 | `additive+lit=1` | additive blend with no NoLighting/Sky/Tile shader among the properties | fields `Properties` plus the types | derivable |
| 37 | `skin=1`, `dismember=1`, `partitions=N` | types; NiSkinPartition `Num Partitions` | header block types; fields `Num Partitions` of the partition the instance's `Skin Partition` ref names | derivable |
| 38 | `ctrl=Type->TargetType` | every NiTimeController's `Target` ref | fields `Target` of every block whose type is a controller (the type's `Flags`, `Frequency`, `Phase`, `Start Time`, `Stop Time`, `Target` fields present), type of the target block from the block table | derivable |
| 39 | `ctrlcycle=`, `ctrlinactive=1` | controller `Flags` bits 1-2, bit 3 | fields `Flags` | derivable |
| 40 | `interp=Type` | every interpolator ref reached from a controller, a sequence, a morpher, a look-at or a blend item | fields `Interpolator`, `Visibility Interpolator`, `Interpolators` (morpher), look-at refs, blend `Interp Array Items`; sequence controlled blocks from the `bmt.nif.animation.clip` row (`controlledBlocks[].interpolatorRef`) when the sequence was read, else fields `Controlled Blocks` when under 64 | derivable; undecidable for an unlisted sequence over 64 controlled blocks |
| 41 | `seqctrl=Type`, `cycle=MODE` | sequence controlled blocks' `Controller` refs; `Cycle Type` | the clip row's `controllerRef` per controlled block and `cycleType`; else fields | as row 40 |
| 42 | `uvctrl=OP` | NiTextureTransformController `Operation` | fields | derivable |
| 43 | `matcolor=NAME` | NiMaterialColorController `Target Color` | fields | derivable |
| 44 | `flip=N` | NiFlipController `Num Sources` | fields | derivable |
| 45 | `morph=N` | NiGeomMorpherController `Num Interpolators` | fields | derivable |
| 46 | `furniture=N` | BSFurnitureMarker `Num Positions` | fields | derivable |

### 5.2 Animation tags (`P` `animation_tags`, lines 2857-3094; emitted by the Python only at `--scope cut1b --payloads`)

| Python tag | Python source | C# source | Status |
|---|---|---|---|
| `anim:animated` | a controller type or NiControllerSequence in the header | header block types | derivable |
| `anim:key:<block>/<channel>/<KEY_TYPE>` | a non-empty key group's `Interpolation` | fields: NiTransformData `Num Rotation Keys`, `Rotation Type`, `Translations.Num Keys/Interpolation`, `Scales.*`, `XYZ Rotations[k].*`; NiFloatData, NiPosData, NiBoolData, NiColorData `Data.*`; NiUVData `UV Groups[k].*`; NiVisData `Num Keys` (type 1), all scalars that survive array summarization; the clip row's `tracks[].keyType` cross-checks typed tracks | derivable |
| `anim:key:negTime` | the group's first key time < 0 | `Keys[0].Time` when the group's key array is inline (64 keys or fewer); the typed clip's first key time when the track is Typed (the reader keeps source times) | derivable for typed tracks and short groups; undecidable otherwise |
| `anim:tbc:<channel>` | `Interpolation` == 3 | the scalar | derivable |
| `anim:tbc:<channel>:cneb` | some key's continuity != bias | inline key arrays, or the typed track's `SceneTbcParameters` when Typed | derivable for typed tracks and short groups; undecidable otherwise |
| `anim:quad:<block>/<channel>:fneb` | QUADRATIC keys with Forward != Backward | the same two routes | same |
| `anim:quat:nonUnit`, `dotNeg`, `ge170` (`:unit`) | rotation key values | typed rotation keys (source quaternions) or inline arrays | same |
| `anim:bspline:<type>/<channel>/handle\|absent` | handle scalars | fields `Translation Handle`, `Rotation Handle`, `Scale Handle`, `Float Handle`, `Position Handle` | derivable |
| `anim:state:<type>/<channel>/<state>` | static transform components versus #INV_FLT# and keyed-ness | fields `Transform` (its floats round-trip to -FLT_MAX exactly) plus the keyed-ness of the row above; the typed track's `SceneAnimationChannelState` (NifModelChannelStateMapping) cross-checks Typed tracks | derivable |
| `anim:ctrl:<type>\|cycle=\|active=\|mgr=` | controller `Flags` | fields `Flags` | derivable |
| `anim:clock:sentinel\|negStart\|zeroLen\|phase!=0` | `Start Time`, `Stop Time`, `Phase` | fields (float32 values round-trip) | derivable |
| `anim:seq:cycle=`, `anim:seq:multi` | `Cycle Type`; sequence count | clip row `cycleType` or fields; header block types | derivable |
| `anim:seq:dupTarget` | a node named twice under NiTransformController | clip row `controlledBlocks[].nodeName` and `controllerType`; fields `Controlled Blocks` with the header row's `strings` when the sequence has no clip row and is under 64 blocks | derivable; undecidable as row 40 |
| `anim:seq:cb=<ctrl>\|<interp>\|ctrlRef=y\|n` | controlled block strings and refs | clip row `controllerType`, `interpolatorRef` (type from the block table), `controllerRef` | same |
| `anim:seq:ctrlId=<ctrl>\|<class>` | `Controller ID` classed | clip row `controllerId` | same |
| `anim:morph:embedded=<shape>`, `anim:seq:morph=<shape>` | the weight interpolators' NiFloatData key time bits | typed morph tracks' times when Typed; inline `Data.Keys` otherwise | derivable for typed tracks and short groups; undecidable otherwise |
| `anim:text:crlf\|twoEvents\|empty` | NiTextKeyExtraData values | fields `Text Keys[].Value` (inline under 64) or the clip row's raw `events` | derivable; undecidable over 64 text keys |

### 5.3 The other readers' vocabularies

These readers were sampled by their own cover scripts, whose items are cells and tags rather than probe tags; the census emits the same names so the gate-2 manifests can be compared.

**Starfield `.mesh`** (`tools/scripts/gate2/starfield_mesh_probe.py` `bucket_key` and `secondary_tags`): cell dimensions `v<version>`, `w<weightsPerVertex>`, `lod<count>`, `col|nocol`, `uv1|nouv1`, `m<bucket>` from the header row (`version`, `weightsPerVertex`, `lodIndexCounts`, `sections`, the meshlet count from `bmt.starfield.mesh.meshlets`), bucketed as the script buckets; tags `uv0:absent`, `normals:absent`, `tangents:absent` (sections), `normalW:<set>`, `tangentW:<set>` (header row counts), `unusedVertices` (header row), `uv0NonFinite`, `uv1NonFinite` (header row), `qMaxAbs=32767` (quantization row), `scaleNotPowerOfTwo` (header row `scale`), `probe:Tentative:beforeVertexCount|afterVertexCount` (the probe confidence; the stage is not in the evidence, so only the confidence half is emitted as `probe:Tentative`, and the stage suffix is absent), `normalSentinel`, `tangentSentinel` (dec4-sentinels row), `degenerateTriangles` (absent: no row counts them), `colorAlpha<255`, `colorNotAllSaturated` (derivable from the typed `starfield.color` stream, exact), `weightSum!=65535`, `duplicateNonzeroBone` (derivable from the typed `starfield.weight.k`/`starfield.bone.k` streams, exact), `cullOvershoot` (absent: the cull records are raw bytes with a digest).

**Shadowkey** (`tools/scripts/gate2/shadowkey_probe.py` `slot_cells`, `zone_cells`): slot cells `frames=<class>`, `skins=<class>`, `texture=WxH`, `sequences=<class>` from the mesh header and sequences rows with the script's classes; tags `magenta` (diagnostic `bmt.shadowkey.mesh.magenta-opaque`), `unused-vertices` (header row), `closed`, `closed-negative-volume` (header row `closed`, `signedVolumeX6`), `rate-equals-length`, `rate1-multi-frame`, `static-rate-10`, `frames-outside-sequences` (sequences row), `non-square-texture` (header row), `probe-tentative` (confidence), `duplicate-payload`, `duplicate-name` (census-level: SHA-256 and name repeats across the pack's slots, so only with `--all`), `uv-beyond-texture` (typed UVs past 1, exact), `repeated-position-triangle`, `repeated-index-triangle`, `duplicate-triangle` (typed faces and positions, exact), `unused-uvs` (absent: the UV domain is the vertex domain, every UV is a vertex), `humanoid-table` (absent: no row records it). Zone cells `sky=counted|uncounted` (variant), `painted`, `palette-key`, `fog=black|colored` (fog row), `grid=WxH` (header row); zone tags from the triggers, paths, locks, placements, header and sta rows (`sta`, `paths`, `locks`, `outside-grid`, `on-blocked`, `unterminated-name`, `author-not-default`, `description-not-default`, `pitch-roll-angles`), `sky-rate-10` (sky sequence row), `slot-at-or-above-texture-count` (prototypes row), `sky-uv-variant` (absent).

**XnGine `.3D` and Redguard `.3DC`** (the cut-1c manifest, `S/cut1c-cover-manifest.json`): `tag=<v2.5|v2.6|v2.7>` (header row `tag`), `planeheader=8|10` (the variant), `game=<Daggerfall|Battlespire|Redguard|Unknown>` (the units evidence and the `bmt.xngine.container` row), `container=<arch3d-bsa|xngine-bsa|rob|loose>` (container row), `omitted-planes=N` (`bmt.xngine.omitted-planes`), `unreferenced-points=N`, `unfold=applied|undetermined|none` (`bmt.xngine.uv-rule` and the unfold diagnostics), `repeated-point-faces` and `folded-triangles` (the diagnostics `bmt.xngine.repeated-point-faces`, `bmt.xngine.folded-triangles`), `frames=N` and `frame-records=3|4` (`.3DC` header and frames rows), `unaccounted` (`.3DC` coverage element). The manifest's control names (`arch3d-extracted-loose-ambiguity`, `id-5090-duplicate-group`, ...) are test knowledge, not file tags, and are not emitted.

### 5.4 Undecidable accounting

A tagger records a family as undecidable for a file only when it met a summarization marker (`summarized`, `fields.summarized`, a count-plus-digest array summary, or `decode.complete == false`) on the row the family reads. The marker is required, not merely the absence of a value: a synthetic test (section 10) checks that a 64-child node marks nothing and a 65-child node marks exactly the families that read `Children`.

## 6 Which readers' files carry which tags

| Reader | Files | Tags they can carry |
|---|---|---|
| `bmt.nif` scene graphs (`.nif`, LE and BE, BS 14, 21, 26, 32, 34) | the 20.2.0.7 cover rows of `S/cut1a-cover-manifest.json` | every row of 5.1; the 5.2 rows when controllers are embedded (`anim:animated`, `anim:ctrl`, `anim:clock`, the key rows, `anim:morph:embedded`) |
| `bmt.nif` `.kf` streams (20.2.0.7 BS 14 to 34; 20.0.0.4 user 10 or 11, BS 11) | the cut-1b cover rows, the two legacy `.kf` rows | 5.1 rows 38 to 45 and `cycle=`, `seqctrl=`, `interp=`; every 5.2 row; read only with a skeleton (`--skeleton`, or `skeleton.nif` found by walking up through the companion source), otherwise Unsupported with `NifModelSkeletonResolver.NoSkeletonReason` and no tags |
| `bmt.nif` declined files (NetImmerse 3.x and 4.x, 20.0.0.4 scene graphs, other versions) | the `declined-control` rows | none; key and reason only |
| `bmt.starfield.mesh` | `S/cut2-starfield-mesh-cover-manifest.json` | the Starfield cells and tags of 5.3 |
| `bmt.shadowkey.mesh`, `bmt.shadowkey.zone` | the slot and zone rows | the Shadowkey cells and tags of 5.3 |
| `bmt.xngine.3d`, `bmt.redguard.3dc` | `S/cut1c-cover-manifest.json` | the XnGine and `.3DC` tags of 5.3 |

## 7 Aggregates and the cover

### 7.1 Aggregates

Per key (and over every key): the number of files, Supported reads, declines and failures; `blockTypes` as the number of files carrying each type; `tags` as the number of files carrying each tag. Identity is the SHA-256, so a file present in two inputs counts once and lists both occurrences under `alsoIn`.

### 7.2 The cover selector (mirrors `C` rules 1, 2, 4 and 6; measured in its README)

- **Universe per key:** the items `type:<block type>` and `tag:<tag>` observed on the key's Supported files (`C` rule 1: every distinct tag string is one item, so `partitions=1` and `partitions=2` are two items). Every (key, tag) pair observed is therefore an item of its key, and every (key, block type) pair too.
- **Candidates:** the key's Supported files with a complete read (Failed and Unsupported files are never candidates, `C` rule 6 and the README's error rule), one per SHA-256; files with identical item sets collapse to the smallest of them (size, then SHA-256).
- **Greedy:** repeat: choose the candidate with the most not-yet-covered items, ties by fewest bytes, then by the lowest SHA-256 (ordinal over the lowercase hex); add it; stop when nothing is uncovered or no candidate adds an item. **(the tie rule, stated verbatim in `cover.tieRule`)**
- **Prune (reverse delete):** visit the chosen files largest first (size descending, then original pick order), dropping each one whose items the remaining chosen files still cover.
- **Declined control:** a key with no Supported file and at least one Unsupported file gets one `declined-control` row, the smallest by (size, SHA-256).
- **Not done here:** the exact MILP (stays in `C`, which is what the checked-in manifests were solved with), the `(game, platform)` floor (the C# has no game or platform mapping of sources and infers none), `--include-errors`, `--merge-keys`, pins and skeleton additions. The C# cover is the greedy-plus-pruning companion of the same universe; on the 15-key probe census in the README the pruned greedy was 113 against the exact 105 on bs34 LE and 101 against 94 on bs34 BE, which is the size gap to expect.
- **Determinism:** candidates are presented in (size, SHA-256) order and no timestamps are written, so two runs over the same inputs give identical covers.

## 8 The oracle and the comparison

The oracle is the checked-in expectation rows: `S/cut1a-probe-expectations.jsonl` (tags at the default scope) and `S/cut1b-probe-expectations.jsonl.gz` (tags at `cut1b` with payloads, the `anim:` vocabulary included) for NIF; the gate-2 manifests' cells and tags for Starfield and Shadowkey; the cut-1c manifest's `tag`, `game` and `container` for XnGine and `.3DC`. The C# census imports none of the Python and shells out to nothing: the rows are data read with `JsonNode`, through the existing `Cut1aProbeExpectations`, `Cut1bProbeExpectations`, `Cut2MeshExpectations`, `Cut2ShadowkeyExpectations` and manifest classes.

For each manifest file (`Cut1aCoverManifest.Rows`, `Cut1bCoverManifest.Rows`, the gate-2 and cut-1c rows) the Bucket-B test resolves the pinned bytes through the existing fixture resolvers (SHA-256 verified), builds an `InMemoryAssetSource` item (with the cut-1b manifest's pinned `skeleton.nif` companion for a `.kf`, through `Cut1bSkeletonCompanion`, and `bmt.platform` from the manifest source as `NifModelOracleSupport` sets it), runs `MeshCensusOperation` on it, and compares:

1. **Key and verdict:** the C# key equals the row's `key`; a row with `declined` non-null is Unsupported in the same category (`later-cut(2)`, `other version`), as `NifModelCoverageOracleTests` already checks per category; a `.kf` row reads Supported with the pinned skeleton.
2. **Block types:** the C# `blockTypes` multiset equals the row's `blockTypeNames` indexed by `blockTypeIndices` (count and names).
3. **Tags, three classes:** (a) a family in the reader's static `absent` list is skipped and counted; the test asserts the list equals the one this plan states, so a family that becomes derivable must be removed from the list to be compared (control: adding a derivable family to the list fails the assertion); (b) a family in the file's `undecidable` list is skipped and counted, and the test re-reads the row to confirm a summarization marker is present (control: a planted `undecidable` entry on a file whose rows are inline fails); (c) every other expected tag must be present in the C# tags and every C# tag must be present in the expected tags, two-way, per file.
4. **Controls that must fail:** the row's `tags` with `blend=ONE/ONE` planted on a file that has no blend (the A1 rewrite control of design section 7.2, inverted); one C# tag removed from the record before comparison; one block type count decremented.
5. **Starfield and Shadowkey:** the C# cell strings equal the manifest row's `cell`; derivable tags two-way; absent families skipped and counted, as above. **XnGine:** `tag`, `game` and `container` equal the manifest row's.

The test reports, per reader, the number of tags compared, skipped as absent and skipped as undecidable, so a run in which the undecidable count grows is visible.

## 9 Memory and time bounds

- **One process, one item at a time.** `MeshCensusOperation` keeps the single-active guard of the Shared operations; the workflow awaits each item before opening the next; no parallelism, no `--jobs`.
- **Per item:** 64 KiB probe prefix; admission by the Shared gate at max(4 GiB, 8 x source + 768 MiB + 2 GiB) with `BethesdaModelWorkflow.EstimateMemory` (unknown NIF length counts as 256 MiB), the 60 s admission wait and the 5 s watchdog, so a NotAttempted item stops the input the way design section 3.4 stops a batch; the read is bounded by the reader (NIF 256 MiB; Starfield, XnGine and `.3DC` 16 MiB; Shadowkey 1 MiB) and the document by Shared's budgets (65,536 native rows, 256 MiB native payload); after facts extraction the document and coverage are released and the lifetime retired before the next item opens, so at most one document is alive.
- **No whole-archive extraction:** entries are opened one at a time through the asset source (`ModelSourceItem.OpenReadAsync`), a NotAModel entry costs its 64 KiB prefix only, and an Unsupported entry is read once for its digest under the NIF bound.
- **Retained per file:** one `MeshCensusRecord` (tags, block type counts, a few hundred strings at most) and one item bitset per key for the cover; for the largest archive in the corpus (FNV X360 `Fallout - Meshes.bsa`, 93,936 NIFs in the design's census) that is tens of megabytes **(inferred)**. The JSON is written after the last item (so a canceled run writes nothing), through the staged file when `--output` is given.
- **Time:** the Python probe runs in a few milliseconds per little-endian loose file (its docstring) and the cut-1a cover tool in 3.1 s over 44,586 records (`C` README); the C# full read decodes every block and builds the native rows, so it is slower per file by an amount this pass could not measure (no builds, no runs). Every file row carries `elapsedSeconds`, the text summary prints one progress line per input, and the first measured run over the X360 Meshes BSA sets the figure the gate quotes.

## 10 Tests, each with its control

Default suite (synthetic, `T/Core/Modeling/Census/`, `T/CLI/Commands/Mesh/`):

| Test | Fixture | Asserts | Control that must fail |
|---|---|---|---|
| `NifCensusVocabularyTests` | the tables | the two corrected spellings, the enum orders against literal pins | nif.xml's `Parallax_Occulsion` is not in the table |
| `NifCensusPropertyTagsTests` | `NifMaterialFixtures.Shape` with `AddAlpha(flags, threshold)`, a material, a stencil, a z-buffer and a vertex-color block from `NifTestBlockLayouts` | rows 1 to 25 on known flag words (for example `0x10ED` gives `blend=SRC_ALPHA/INV_SRC_ALPHA`, `alphatest=GREATER/T`, `blend+test=1`) | one flipped bit changes the tag; a summarized row yields `undecidable`, not a tag |
| `NifCensusNodeTagsTests` | nodes with a non-orthonormal and a reflected rotation, a billboard, a switch, an LOD, a skin fixture (`NifSkinFixture`), a packed fixture | rows 26 to 37 | the identity rotation carries neither `rot=` tag; the reader's `orthonormalityError` is not what decides (a matrix with rows orthonormal and columns not, placed so only the Python metric fires) |
| `NifCensusControllerTagsTests` | `NifModelKfFixtures.Kf` and the embedded-controller fixtures of the animation reader tests | rows 38 to 46, `anim:ctrl`, `anim:clock`, `anim:seq:*` | a controlled block with no controller ref flips `ctrlRef=y` to `n` |
| `NifCensusKeyTagsTests` | the key-group fixtures (`NifModelAnimationTestSupport`): TBC with continuity != bias, QUADRATIC with forward != backward, a LINEAR rotation pair 170 degrees apart, a non-unit quaternion, static -FLT_MAX channels | the 5.2 key rows | continuity == bias drops `:cneb`; a 65-key group is `undecidable` on a NativeOnly block and derivable on a Typed track |
| `NifCensusUndecidableTests` | a node with 64 children and one with 65 (the `Fan` fixture shape of `NifModelNativeStateTests`, rebuilt locally) | 64 marks nothing, 65 marks exactly the families reading `Children` | marking a family on an inline row is refused |
| `StarfieldCensusTagsTests`, `ShadowkeyCensusTagsTests`, `XnGineCensusTagsTests` | `StarfieldMeshTestBuilder.Quad` (tail on and off, weights), `ShadowkeyTestBuilder.GoldenAnimated/GoldenStatic/Pack`, `XnGineTestMeshBuilder`, `Redguard3DcTestStackBuilder` | the 5.3 cells and tags | one changed byte (a magenta texel, a sentinel normal, a v2.6 tag) changes exactly the named tag |
| `MeshCensusFactsTests` | synthetic NIF, Starfield and Shadowkey files; a synthetic Unsupported NIF (NetImmerse header line) | key spelling from the header row and from the probe evidence; variants; block type folding; SHA-256; null block types on a decline | the evidence parser rejects a reworded description |
| `MeshCensusCoverTests` | hand-built item sets | greedy 3 then pruned 2 on the README's selftest instance; the three tie rules in isolation (equal gain, fewer bytes wins; equal bytes, lower SHA wins); identical-item-set collapse; the declined control; two runs identical | swapping two sizes flips the choice; removing one chosen file leaves an item uncovered |
| `MeshCensusAggregatesTests` | three records over two keys | counts per key and global, `alsoIn` on a repeated SHA-256 | a changed tag changes the count |
| `MeshCensusJsonWriterTests` | a small document | schema id, property order, determinism (two writes byte-identical), parses with `JsonDocument` | a reordered input changes nothing; a changed tag changes the bytes |
| `MeshCensusCommandTests` | a temp directory with two NIFs and a non-model neighbor, a synthetic v104 BSA holding `NifTestFileBuilder` entries, written with the production `Core.Formats.Bsa` writer the way `MeshArchiveSetTests.WriteBsa` writes one | directory: the neighbor is a NotAModel row, exit 0; explicit non-model: exit 1; archive without `--entry`/`--all`: exit 2; `--entry` with two archives: exit 2; `--output` refuses an existing file, overwrites on request, publishes nothing on cancellation; the registration line is present (`mesh census --help` parses) | the ample injected memory gate makes results host-independent, as the sibling tests do |
| `MeshCensusExeSmokeTests` | `CliExeRunner` on a synthetic NIF | `mesh census <nif> --json` exits 0 with valid JSON under the shipped runtimeconfig | `CliExeRunner.AssertShippedJsonReflectionIsDisabled` |

Bucket-B (`[Trait("Category", TestCategories.BucketB)]`, `[Collection(SequentialIntegrationGroup.Name)]`, `BucketBTestGuard.SkipUnlessEnabled()` first, fixtures through `RealAssetPaths` and the existing resolvers so `BETHESDA_TEST_DATA_ROOT` applies; `Assert.SkipWhen` for an absent fixture, never an early return):

| Test | Rows | Asserts | Control |
|---|---|---|---|
| `MeshCensusNifOracleTests` | `Cut1aCoverManifest.Rows` | section 8 items 1 to 4 against `cut1a-probe-expectations.jsonl` | the four planted mutations |
| `MeshCensusNifAnimationOracleTests` | `Cut1bCoverManifest.Rows` with the pinned skeletons | the same against `cut1b-probe-expectations.jsonl.gz`, `anim:` tags included | same |
| `MeshCensusStarfieldOracleTests`, `MeshCensusShadowkeyOracleTests`, `MeshCensusXnGineOracleTests` | the gate-2 and cut-1c rows | section 8 item 5 | one planted cell dimension |
| `MeshCensusArchiveRunTests` | one small retail BSA (`CaravanPack - Main.bsa`, 3 NIFs, measured above) through the command with `--all --json` | every row Supported, the three keys and 29 default tags measured in 0.1 reproduced, the cover non-empty, peak memory recorded per item | a `--entry` naming a missing entry exits 1 |

Internal-parameter theories are `internal`; every test class is public.

## 11 Open questions, with recommendations

| # | Question | Recommendation |
|---|---|---|
| Q1 | The workflow's archive rule is `.bsa`/`.ba2` by extension (`BethesdaModelWorkflow.IsArchive`) while the archive probe chain opens XnGine BSAs, Redguard `.ROB`, Battlespire `3D.BS6`, Shadowkey `models.huge` and more by content (`ArchiveProbe.Open`); `mesh convert` and `mesh census` therefore reach ROB, `.BS6` and pack slots only as loose files today. The census must mirror the workflow and may not change it. | Keep the census on the workflow's rule now; in cut-1c slice 8 (the pending shell wiring) extend `IsArchive` to the content probe and make `OpenArchive`/`OpenSingleAsync` internal so the census stops re-stating them. |
| Q2 | `normals=nonunit` and the payload-dependent animation families beyond 64 elements are absent or undecidable because the rows summarize long arrays. | Reader-side facts (a NIF-track change, out of this task's paths): a `nonUnitNormalsSampled` count on the primitive row with the Python's sampling rule, and per key group on the data block rows the first time, continuity-equals-bias, forward-equals-backward and the unit/dot/angle summaries of rotation keys. The census then derives them exactly. |
| Q3 | A declined file has no block table in the C# probe result, while the Python lists the header's block types for every declined file; the cover's `declined-control` needs no block types, but the per-key `blockTypes` aggregate of a wholly declined key is empty in C#. | Accept: a declined key's cover is its control file, as in `C` rule 6; if block types of declined files are wanted, expose the probe header walk's type table on the NIF probe (a NIF-track change). |
| Q4 | Exit code of an explicitly named Unsupported file: 0 (census content, this plan) or 1 (`mesh info`'s rule). | 0, because a decline is a census row the cover uses; owner to confirm. Ambiguous stays 1, since 2 is the usage code of a multi-input command. |
| Q5 | `speccompanion=1` depends on the platform; the Python infers it from an `x360`/`ps3` token in the source path, the census never infers. | Keep no inference (owner rulings on heuristics); the Bucket-B test passes the manifest's platform; a corpus census over a console build passes `--platform` explicitly. |
| Q6 | The exact MILP, the `(game, platform)` floor and the manifest pins stay in `C`. | Add a reader for `multitool.mesh-census/1` to `C` later (a Python change, not this task), so one census feeds both selectors; until then the C# cover is a companion, not a replacement, for the checked-in manifests. |
| Q7 | A `.kf` without a reachable skeleton yields no rows and so no tags, while the Python tags it. | Accept; the Bucket-B test reads `.kf` rows with the pinned skeleton. A directory census over bare `.kf` files reports them Unsupported with the reader's reason. |

## 12 Measured versus assumed

- **Measured:** the Python census output shape and the tag census of `CaravanPack - Main.bsa` (0.1); the oracle row shapes and manifest shapes (0.2); every C# row key, probe evidence shape, coverage element identity, diagnostic code and byte bound cited in 0.3 and 5 (read from the sources at 11cf8502); the selector's rules and its README figures (7.2).
- **Assumed:** the exit code of an explicitly named decline (Q4); the per-file retention estimate (section 9); the slower-than-Python read time, unmeasured until a build exists.
- **Not done:** no build, no test run, no execution of the BMT exe, no git write; the staged file is this plan.
