# Gate 1a oracle harness: hops B, C and E

Independent Python oracles for the cut-1a writers (design `docs/design/model-document-design-20260923.md`
section 7.2, rows B, C and E, plus "Basis and units"). Every oracle parses the produced bytes itself and
compares them with the exact JSON dump the reader emits; nothing here imports, links or executes writer code.
Standard library plus numpy and Pillow only (Pillow 12.1.0 on this host; its `DdsImagePlugin` decodes
DXT1/BC1, DXT3/BC2, DXT5/BC3, ATI1/BC4U/DX10 BC4_UNORM and ATI2/BC5U/DX10 BC5_UNORM, measured on the smoke
textures and on synthetic files; `dds_decode.py` records which decoder handled each image).

## Files

| File | Purpose |
|---|---|
| `glb_reader.py` | GLB container (12-byte header, JSON and BIN chunks), accessors with componentType/type/normalized/byteStride, sparse accessors and accessors without a bufferView fail loudly, images by bufferView, every `extensions` site recorded. |
| `dds_decode.py` | DDS header parse; Pillow decode to RGBA8; this file's own BC1/BC2/BC3/BC4/BC5 and masked-format decoders as a cross-check (the receipt records the max difference between the two decoders); `swap_bc1_endpoints` for the hop-B control. |
| `package_reader.py` | Blender package v2/v3: `manifest.json`, `streams/*.bin` as `<f4`/`<i4` tuples (attribute streams in their declared type), `images/<sha256>.<ext>` with the manifest SHA-256 verified; `mutate_package` for the controls. |
| `dump_reader.py` | The exact dump (schema 1): vertices, indices, tangents, additional UV sets, skin influences, morph targets, faces, points, attribute streams (base64 with declared component types), images (original / standard / derivation payloads, base64, SHA-256 verified), units, basis, materials, nodes, skins. JSON `-0` is kept as -0.0 (Python's `json` would read it as integer 0). |
| `writer_rules.py` | The writer's declared conversions re-derived from the Shared sources (each function names its source lines): the coordinate parent matrix, normal normalization, weight normalization, four-slot joint sets, index reversal, MASK cutoff, gloss to roughness, sRGB EOTF for primary colors, integer normalization, absolute morph deltas, BC5 Z reconstruction, green inversion and companion packing, double-sided derivation. |
| `hop_b.py` | Hop B: validator, accessors, nodes, materials, images, fidelity rows; four controls. |
| `hop_c.py` | Hop C: package streams and images versus the dump; one control. |
| `hop_e.py` | Hop E: GLB versus package; one control. |
| `run_gate1a.py` | Driver over a `gate1a-artifacts/1` manifest; writes `receipt.json`, `receipt.md` and one `samples/NNNN_<id>/result.json` per sample as soon as it completes. |
| `gate1a_resolve.py` | Cover-manifest resolution (source, alsoIn, Steam Final Data folder, Steam install), SHA-256 checked, with its own v103/v104 BSA reader. |
| `produce_gate1a.ps1` | The production driver (PowerShell 7): runs the BMT exe four times per cover file, one process at a time at BelowNormal priority, records exit codes and per-command `timing` (elapsed seconds; peak working set sampled once per second while the process runs, the OS peak up to the last sample) into `artifacts.json`. |
| `smoke-artifacts.json` | The self-check manifest over the artifacts that already exist under `TestOutput/` (both samples are marked `partial`). |

## How to run

Production (the owner runs the exe; this harness never builds and never launches Blender):

```powershell
pwsh -NoProfile -File tools/scripts/gate1a/produce_gate1a.ps1 -Exe src\BethesdaMultitool\bin\Release\net10.0\BethesdaMultitool.exe -RunOracles
```

Options: `-Manifest` (default: the checked-in `cut1a-cover-manifest.json`), `-SampleRoot` (default
`BETHESDA_TEST_DATA_ROOT` or `C:\dev\Multitool\BethesdaMultitool\Sample`), `-OutRoot`
(default `TestOutput/gate1a-<stamp>`), `-Roles cover,floor`, `-Limit N`, `-Filter <substring>`,
`-TimeoutSeconds 1800`, `-Python python`. Per file the driver runs, in order and one at a time:

```
mesh convert  <input> <out>/model.glb   --format glb --overwrite [--entry e] [--game fnv|fo3] [--platform x360|ps3]
mesh package  <input> <out>/package.zip --overwrite ...
mesh dump     <input> --native --output <out>/dump.json --overwrite ...
mesh fidelity <input> --format glb --json ...            (stdout is fidelity.json)
```

`--game` is fnv or fo3 from the manifest's game (omitted for the Oblivion and Skyrim files, whose units the
reader leaves unestablished); `--platform` is x360 or ps3 for a big-endian key, read off the PRIMARY source
exactly as `Cut1aCoverFile.ConsolePlatform` does, even when the bytes were finally read from the other
console's archive (only byte-identical copies pass the SHA-256 check). No memory or gate option is ever
passed: the exe's own memory gate decides, and a refusal is recorded as that command's exit code. A failed
command leaves its artifact null and the run continues; `artifacts.json` records every exit code and log.

Oracles alone, over an existing artifacts manifest:

```
python tools/scripts/gate1a/run_gate1a.py <OutRoot>/artifacts.json --out <OutRoot>/receipt
```

The validator is located through `shared/Multitool.Shared/tools/vendor/gltf-validator/gltf_validator_tool.py
locate --json`; a validator that is not restored is a hard failure of the run (exit before any hop), never a
skip. `--validator <exe>` overrides the lookup. `--limit` and `--filter` are recorded in the receipt
(`manifest.limit`, `manifest.filter`, `manifest.samplesInManifest`, `manifest.subset`) and the markdown header
says **SUBSET** when the run did not cover the whole manifest. The receipt's `tools.oracle` records the SHA-256
of every script in this directory and the git HEAD, so a receipt can be tied to the oracle that produced it.

Robustness: each hop's `run` catches an `OracleError` (the hop cannot run: `error`) and any other exception
(an oracle defect: `error` plus `traceback`), keeping the checks already recorded; the driver has a second
guard so one sample's exception never discards the samples before it. A sample the manifest declares `partial`
(a GLB-writer refusal or skip, a declined `.kf`) reads not applicable on the hops whose inputs are absent, never
as an error; a missing artifact on a sample not declared partial is a producing-command failure, recorded as an
error and counted in `samplesIncomplete`, which fails the gate. A validator timeout (600 s) or a non-JSON
validator report reads as a hop-B `OracleError`. Each sample's receipt entry is written to
`samples/NNNN_<id>/result.json` as soon as the sample is complete, so an interrupted run leaves the finished
samples on disk and the receipt can be rebuilt from them.

Self-check over the existing smoke artifacts (what this harness was developed against):

```
python tools/scripts/gate1a/run_gate1a.py tools/scripts/gate1a/smoke-artifacts.json --out TestOutput/gate1a-selfcheck-<stamp>
```

## What each hop proves

**Hop B (document to GLB).**
1. *Validator*: the pinned Khronos validator 2.0.0-dev.3.10 reports 0 errors (warnings are recorded; the
   report JSON is saved beside the receipt).
2. *Accessors*: for every primitive (paired by mesh name and the `multitoolPrimitiveName` extra) POSITION,
   TEXCOORD_n, TANGENT and morph deltas equal the dump bit for bit, the sign of zero included (the writer
   copies float bits verbatim, `SceneGltfBuilder.cs` lines 428-433, and the dump keeps `-0`; a `-0`/`+0`
   difference is a mismatch unless `check_geometry` is called with `allow_signed_zero=True`, which no runner
   does); NORMAL equals the dump normal after the
   writer's normalization (`(float)(component / sqrt(double squared length))`, only for non-unit, non-zero
   normals; Flat mode has no NORMAL accessor); COLOR_0 equals the dump vertex colors, or the primary color
   attribute's normalized samples through the sRGB EOTF when the stream declares Srgb (when the consuming
   material takes the writer's blend route, `ModelGltfBlendPlan.TryCreate` re-derived in `writer_rules
   .blend_plan_applies`, COLOR_0 may carry transmission tint instead of the attribute: it is compared, and when
   the copy does not hold it is listed as not compared in `data.colorsNotCompared` and in the check detail,
   never as a writer mismatch); indices equal the dump
   indices, with corners 2 and 3 exchanged when the consuming material declares clockwise fronts; index
   width is uint16 exactly when every index is below 65535; JOINTS_n/WEIGHTS_n equal the influences in
   four-slot sets with weights normalized as `(float)(w / double sum)` when the sum is not 1; skin joints and
   inverse bind matrices equal the dump. Where the writer applies the units factor and the basis rotation
   is checked on the *nodes*: one `multitool coordinates/<root>` parent per kept scene root, its `matrix` equal to
   `orientation * scale(float32(metersPerUnit * scale))` with the exact cardinal rotation of
   `ModelGltfCoordinates.Orientation` (for NIF's +Z up, +Y forward: `(x, y, z) -> (x, z, -y)`), and every
   scene root is such a parent; the vertex accessors themselves stay in source units and basis. Node children,
   mesh and skin bindings follow the writer's static layer selection and draw selection re-derived in
   `writer_rules.layer_plan` (`ModelGltfLayers.Plan`, `ModelGltfDrawSelection.Plan`, Default mode: a member of a
   default-off layer is not needed unless it is a skin joint ancestor, a needed node keeps only its needed children,
   a disabled ancestor survives as transform-only, a node draws its mesh only when reachable from the kept roots with
   an ordinary role and a Render primitive); a child or mesh the writer keeps that the GLB lacks, or drops that the
   GLB keeps, fails the check, and the receipt records how many edges and bindings the selection dropped.
3. *Images*: every GLB texture binding's PNG (Pillow) equals Pillow's decode of the payload the writer selects
   from the dump (original, or a PNG/DDS StandardPayload, or the recovery derivation), after the declared
   transforms: BC5 Z reconstruction (`round-half-away((sqrt(max(0, 1 - x^2 - y^2)) + 1) / 2 * 255)`), green
   inversion `255 - G` for a normal map declared green-down, and companion packing (the single Specular
   layer's declared channel copied into alpha). A companion counts as packed only on the writer's own
   evidence: the layer shape AND a `KHR_materials_specular.specularTexture` binding on the GLB material
   (`ModelGltfNormalCompanion.Derive` falls back to the strict summary, which binds none). When it is packed
   the writer rebinds the specular texture to the prepared normal PNG (`ModelGltfMaterials.Clone` line 440),
   so the oracle expects the specular binding to be that PNG (image identity asserted) and compares it against
   the prepared normal image, whatever the dump's strict summary bound as `specularTexture`. Pass is max
   per-channel difference <= 1/255; the receipt records the maximum difference, the differing pixel count,
   the decoder cross-check, and `bindingsCompared` / `bindingsNotCompared`. A binding whose expectation the
   oracle cannot build (an unreadable payload, a missing payload, an unsupported surface) is a FAILED check
   of kind `expectation`, never a silent skip; the check reads not-applicable only when no binding was
   compared and none failed (an untextured mesh, or materials all on the blend route, whose derived images
   are listed as not compared). `expectation` failures are the oracle's limitation, not the writer's, and the
   receipt labels them so.
4. *Fidelity rows*: the rows of `mesh fidelity --format glb --json` and the GLB's `multitoolFidelity`
   carrier are the same set (target, feature, outcome, reason) with equal bounds, and the values rows declare
   are present in the file: the "stored float32 factor" on the coordinate parents, `(T+0.5)/255` as the
   MASK cutoff, `sqrt(2/(g+2))` as roughness, the normalized-normal observed error re-measured, and the
   green-inversion / scalar-packing / normal-Z rows verified through the image check.

**Hop C (document to package).** Every stream is compared bit for bit with the dump: position, normal,
color (the dump vertex colors, or the primary attribute's normalized samples without EOTF), uv0..uvN,
tangent, indices, faces.sizes/corners, points, skin.joints/weights, every morph target's deltas or
positions, normals and tangents, and every attribute stream's raw bytes and declarations. Every packed
image equals the dump payload its packing decision names (Original, StandardPayload, Derivation, LegacyPng)
with the manifest SHA-256. Units, basis, root scale, node transforms and material declarations are compared.

**Hop E (writer versus writer).** GLB positions, UVs and tangents equal the package streams; GLB indices
equal the package indices after the reversal the package manifest's material front face implies; GLB
normals equal the normalized package normals; packed image bytes equal the dump's Original or
StandardPayload; every GLB PNG equals the pinned Pillow decode of the packed DDS after the declared normal
preparation, within 1/255. Only a material on the writer's blend route (`writer_rules.blend_plan_applies`,
`ModelGltfBlendPlan.TryCreate`) is left uncompared, since the writer derives its images; an absent render state or
a null blend declaration is not blend enabled (`ModelGltfMaterials.Alpha` reads it as disabled).

## What each control proves (each must be detected; a control that passes invalidates the oracle)

| Control | Mutation | Proves |
|---|---|---|
| B: swapped BC1 endpoints re-encoded into a copy of the GLB PNG | The two 565 endpoints of one block of the base-color DDS of the first material the image check compares (not on the blend route) are exchanged in a copy of the payload (saved as `control-bc1-endpoints.dds`): the first block whose exchange moves at least one decoded texel by 2/255 or more, confirmed on the pinned full decode, since a change inside the 1/255 tolerance could never be detected (equal endpoints, near-equal endpoints, or a palette entry no selector references); the pixels that change are spliced into a Pillow decode of the GLB's base-color PNG, re-encoded losslessly and appended to the BIN chunk of a copy of the GLB (`control-bc1-endpoints.glb`, the image's bufferView repointed); the image check runs the pristine expectation against that copy. Not applicable when no compared base color is block-compressed or no block qualifies (a solid-color texture). | The PNG comparison sees a one-block (16-pixel) change in the artifact. |
| B: MASK cutoff written as T/255 | A copy of the GLB JSON chunk (`control-mask-cutoff.glb`) carries `alphaCutoff = T/255` on the first MASK material. | The material check compares the cutoff against the declared `(T+0.5)/255` at float32 precision (for T = 0 the wrong value is 0). |
| B: one-texel UV shift | Every TEXCOORD_0 u in a copy of the GLB BIN chunk (`control-uv-shift.glb`) is shifted by `1/width` of the first texture. | The accessor check is bit-exact; a one-texel shift is detected on the first vertex. |
| B: base-color payload made undecodable in a copy of the dump | In a copy of the dump the base-color image's selected DDS payload has its FourCC rewritten to `XXXX` (any other container: every payload dropped); the GLB is untouched. | An expectation the oracle cannot build FAILS the image check (kind `expectation`) instead of leaving the binding silently uncompared. |
| C: one face index flipped | Corners 2 and 3 of triangle 0 are exchanged in a copy of the indices stream of the first primitive that carries a triangle (`control-face-flipped.zip`). Not applicable when the package has no such primitive (a model with no drawable geometry packages an empty mesh list). | The index stream check is exact and per element. |
| E: one UV swapped in the package only | u and v of the first vertex whose u and v bits differ, searching every UV stream of every primitive, are exchanged in a copy of that stream (`control-uv-swapped.zip`); the GLB is untouched. Not applicable when every vertex of every stream has u == v (an exchange would change nothing). | The writer-versus-writer UV check is exact; a single swapped vertex is detected. |

The runner executes each control on the mutated copy (saved beside the receipt so a reviewer can re-run it by
pointing a manifest at it), records whether the oracle reported a mismatch and the first mismatch it reported.
Two verdicts are kept apart: a hop's `passed` speaks for the artifact (its checks alone) and its `oracleValid`
for the oracle (its controls). A control that was NOT detected marks the hop's oracle INVALID, distinct from an
artifact failure, and fails the gate; a control that is not applicable on a sample (no block-compressed base
color, no MASK material, no TEXCOORD_0) neither passes nor invalidates that hop. At the gate level a control
that no sample exercised is reported NEVER EXERCISED and fails the gate, so the rule "every hop needs a control
that must fail, with the receipt recording that it failed" holds over the run even where single samples cannot
exercise every control.

## Independence argument

- Specifications read: glTF 2.0 (container, accessor and material sections) and the Khronos validator's
  own report; Direct3D block-compression layouts (BC1 to BC5) and the DDS_HEADER / DDS_PIXELFORMAT /
  DDS_HEADER_DXT10 layouts; the Shared dump schema (`shared/Multitool.Shared/docs/model-dump-json.md`);
  the package layout from the Media.Blender remarks (`BlenderPackageWriter.cs`, `BlenderPackageStreams.cs`,
  `BlenderPackageGeometryMapper.cs`, `BlenderPackageImageMapper.cs`) and the vocabulary of
  `tools/blender/readback.py`; the BSA v103/v104 layout.
- Writer sources were *read* to learn the declared conversions and their float32 rounding points
  (`ModelGltfCoordinates.cs`, `ModelGltfGeometry.cs`, `ModelGltfWinding.cs`, `ModelGltfMaterials.cs`,
  `ModelGltfVertexColors.cs`, `ModelGltfNormalMaps.cs`, `ModelGltfNormalCompanion.cs`, `ModelGltfImages.cs`,
  `ModelGltfImageWorkspace.cs`, `ModelGltfResources.cs`, `ModelGltfLowering.cs`, `SceneGltfBuilder.cs`,
  `SceneGltfSkinBuilder.cs`, `ModelGltfCarriers.cs`); `writer_rules.py` cites the line ranges. No writer
  code is executed: no SharpGLTF, no BMT .NET assembly, no Shared assembly, no `dotnet`. The GLB, package
  and dump are parsed from bytes by this harness alone; the DDS decode is Pillow's (cross-checked by this
  harness's own decoder), never the Shared `S3tcDecoder` / `Bc4Bc5Decoder` / `DdsImageDecoder`.
- The only external program the oracles run is the pinned Khronos validator. The production driver runs
  the BMT exe (that is its job) and `gate1a_resolve.py`, which reads archives with its own BSA reader.

## Assumptions that could not be confirmed on the smoke artifacts

- Zero source normals: the writer reconstructs them from incident triangles (`SceneVertexNormals
  .ReconstructMissing`); this harness does not reproduce the accumulator and only checks that such lanes
  are unit length while every other lane is bit-exact. The receipt names the affected primitives.
- Skins, morph targets, additional UV sets, attribute streams, point-domain colors, absolute morphs and
  BC4/BC5 companions were implemented from the sources but no smoke artifact exercises them end to end
  (the upperbody GLB has skins but no dump or package was produced for it).
- Materials on the transmission route (blend enabled) derive material-specific images the harness does
  not reproduce; their bindings are listed as not compared.
- The MASK rule is checked only for the eight-bit Greater path; other alpha algebra is not re-derived.
- `mesh fidelity --format glb --json` output was seen only for `upperbody`; the row comparison against the
  GLB carrier passed there (143 rows).
