# Proposed Shared contract: renderer admission for the native scene viewer (cut 2)

Status: slice R0 of the cut-2 renderer plan, a proposal for the foundation's review, 2026-10-03. Nothing in Shared is
edited. Raised by bethesda for row 15 of `docs/design/model-document-design-20260923.md:757` ("Cut-2 Shared additions
(cameras, lights, markers, SceneRendererAdmission)", owners foundation and bethesda) and design :129 ("The D3D12 viewer
gets `SceneRendererAdmission` in cut 2"). Shared facts are read at the BMT pin `78c4ef42` (`shared/Multitool.Shared`,
written SH below); canonical `e9360352` changes none of the cited files. Mailbox lines (MB) are the live
`INTER-SESSION.md` at canonical `27e22b04`. Receipts are local and gitignored, under
`TestOutput/cut2-renderer-r0-20261003/receipts/`. Labels: **measured** (a receipt), **read** (a file and line),
**assumed** (the reason is stated).

## 0. Summary for the mailbox

- **No BMT ModelDocument reaches a frame of Shared's native presenter.** Measured on the 221 gate-2 NIF dumps: 191
  stop at the material gate on their source render state; the other 30 (13 `.kf` streams, 4 skeletons, 3 VATS camera
  files, 10 effect files whose geometry is native only) carry nothing drawable and stop at the pose evaluator's
  legacy guard on their declared units. Read for the other readers: XnGine `.3D` (identified game), Redguard `.3DC`
  and both Shadowkey shapes stop at the units guard, Starfield `.mesh` (1 m units) at the basis guard.
- **The guards behind the first one are just as total.** All 221 NIF documents also fail the units and the basis
  guards; 191 fail the source-geometry guard; 155 sample a source-form image the texture stage cannot copy. Lifting
  one gate changes nothing a user sees (measured).
- **Root cause (read).** The presenter consumes a legacy-normalized document (`NativeScenePresentation`: "owned
  immutable normalized scene data") and the preparation validates it with the legacy pose guard
  (`SceneSampleEvaluator` -> `ScenePoseEvaluator` -> `SceneValidation.ValidatePose`). Every reader emits the source
  form the design requires, and the only lowering from source form to the portable form is the GLB writer's, internal
  to Media (`ModelGltfLowering`). This corrects the cut-2 renderer plan's R3: non-NIF documents cannot "already be
  routed into the Shared presenter".
- **R1 proposal.** `SceneRendererCapabilities` (data a backend declares) and `SceneRendererAdmission.Plan(document,
  scene, capabilities, options)` -> `SceneRendererPlan` in Core: rows on the existing `ModelFidelityRow` keyed by
  `SceneElementRef`, reusing the writers' feature ids and reason codes where the feature is the same, and a `Blocking`
  list for what cannot be drawn at all. Pure and headless; tests with discriminating controls in Core.Tests.
- **R2 idea.** Today's gates become the default backend's profile, as data. `PreparedScene` plans first, lowers the
  source form for that backend and throws only for `Blocking`; the "Incomplete preview" flyout shows the plan's rows
  beside `document.Diagnostics`. Projected on the same 221 dumps (a model of this proposal, not code): 191 draw with
  rows, 30 are Blocking because nothing is drawable.
- **Asks.** Q1 draw approximations with rows or keep refusing until parity; Q2 who owns R1 and R2 (Bethesda can draft
  under a file claim); Q3 whether R4 is in cut 2; Q4 who lowers the source form; Q5 one feature vocabulary across the
  GLB, Blender and renderer plans; Q6 Approximated without a D3D12-measured bound; Q7 Blocking for "nothing
  drawable". Section 5.

## 1. What Shared's preparation does at `78c4ef42` (read)

### 1.1 Path and order

`NativeScenePresenter.TryShowCoreAsync` runs the adapter's `prepare` callback, then `NativeSceneView.ReplaceAsync`,
which reaches `PreparedScene.CreateAsync` through `NativeSceneRequest.PrepareAsync` (SH
`WinUI.Direct3D12/Scenes/NativeScenePresenter.cs:235-252`, `NativeSceneRequest.cs:100-104`). On any exception the view
is not adopted, the presenter traces `native-preparation-rejected` with the exception text, clears and returns false
(`NativeScenePresenter.cs:254-267`). Inside `PreparedScene` (all paths under SH `src/Slfx77.Multitool.*`):

| Stage | Call (file:line) | What it admits; what it refuses first |
|---|---|---|
| S1 material | `NativeSceneMaterialAdmission.Validate(document, scene)`, `PreparedScene.cs:157`; body `NativeSceneMaterialAdmission.cs:35-64` | `SceneValidation.ValidateStructure` first (:41); sky transmission (:102-121); then a depth-first walk from the scene roots (a stack, so the last root and the last child come first) checking, per reachable primitive, skinned authored-front culling (:132-141), `Source.RequiredPreparation` (:149-152), `SceneAnimatedMaterialSource.Validate` (:153), and the portable profile (:154-157, :163-194) |
| S1 source material | `SceneAnimatedMaterialSource.cs:20-61` | A material with a `Source` needs a render state with no Depth, Stencil, DrawOrder, VertexColorUse or ViewAngleOpacity, cull None or Back, front face counterclockwise and an exact alpha summary (:33-40); then no summary issues (:41-44), source factors equal to the portable factors (:45-50), each layer a unique pure-modulation map (:51-60). A render state without a `Source` is refused too (:24-28) |
| S2 animation | `NativeSceneAnimationAdmission.Validate`, `PreparedScene.cs:158`; `NativeSceneAnimationAdmission.cs:16-62` | Property tracks: visibility, base color, alpha; emission unless unlit; specular color only on metallic-roughness; layer UV kinds only through `SceneAnimatedMaterialSource`; any other kind refused (:57-58) |
| S3 pose | `new SceneSampleEvaluator`, `PreparedScene.cs:159` -> `ScenePoseEvaluator(document)` (`Media/Models/SceneSampleEvaluator.cs:28-34`, `Core/Models/ScenePoseEvaluator.cs:46-49, 73-75`) -> `SceneValidation.ValidatePose(document, false)` (`SceneValidation.cs:75-87`) | `ValidateCore` with legacy interpretation on, source presentation retained, source materials retained only when a clip has property tracks, source coordinates not retained (:100-146). In order: units then basis (`SceneDocumentMetadataValidation.cs:24-35`; legacy basis is absent or exactly +Y up, +Z forward, right-handed, :46-53), cameras, hierarchy, node roles (`SceneNodeSourceValidation.cs:34-38`), layer sets (`SceneLayerSetValidation.cs:25-28`), images (`SceneImageSourceValidation.cs:18-31`), materials (`SceneValidation.cs:263-295`), primitives (source geometry `SceneSourceGeometryValidation.cs:137-142`; empty :377-378; colors :394-395; normals :398-400; tangents :430-435; absolute morphs :446-448), skins (`SceneSkinValidation.cs:101-104, 163-174`) |
| S4 budgets | `CreateWorkspace`, `PreparedScene.cs:160`, 256 MiB sample budget (`NativeScenePresenter.cs:250`) | Not modeled here |
| S5 presentation | `ScenePresentationWorkspace`, only when a node declares a typed billboard, `PreparedScene.cs:164-165`; `Core/Models/ScenePresentationWorkspace.cs:680-711`; `SceneBillboardEvaluator.cs:80-99` | Billboard aim, rotation policy, front, lock frame and roll resolved; no basis-changing animated ancestry; no skinned node under camera presentation |
| S6 pixels | `SceneTexturePixels.PrepareAsync`, `PreparedScene.cs:125-126`; `SceneTexturePixels.cs:94-136` | Repeats S1 and S2 on the pose (:101-102); per sampled image `CopyContent` then `ScenePngAdmission` (:127-131) and authored halving mips (:133-135). `CopyContent` throws for a source-form image before the PNG check (`Core/Models/SceneImage.cs:92-97`) |
| GPU | `SceneWindingPolicy.cs:35-48`; `SceneTextureResources.cs:243-250` | Skinned single-sided authored-front culling; RGBA float32 sampling support |

The warnings flyout binds only `document.Diagnostics` (`NativeScenePresenter.cs:300`,
`NativeSceneDiagnosticControls.cs:88-106, 150-183`), which are "independent of capability admission"
(`Core/Models/ModelDocument.cs:144-145`); no admission result reaches it.

### 1.2 The exact messages (read; placeholders in braces)

| Code used below | Message | Source |
|---|---|---|
| S1.source-render-state | `Native scene material {i} requires source render state requires exact alpha state and ordinary counterclockwise back-face or disabled culling without other raster declarations.` (the doubled "requires" is in the source) | `SceneAnimatedMaterialSource.cs:39-40, 135-138` |
| S1.render-state-without-source | `Native scene material {i} requires source render state requires explicit native interpretation.` | :26-27 |
| S1.portable | `Native scene material {i} ('{name}') requires {feature}. Native materials support unlit, Lambert and explicit metallic-roughness lighting with normal maps.` | `NativeSceneMaterialAdmission.cs:155-157` |
| S2.* | `Native property animation does not implement {kind}.`; `... cannot add emission to the unlit shader profile.`; `Native specular property animation requires the metallic-roughness shader profile.` | `NativeSceneAnimationAdmission.cs:39-58` |
| S3.units | `Declared source units require explicit model-writer conversion before legacy scene interpretation.` | `SceneDocumentMetadataValidation.cs:30-31` |
| S3.basis | `Declared source coordinates require explicit model-writer conversion before legacy scene interpretation.` | :33-34 |
| S3.role | `Node {i} requires explicit source-role or billboard lowering before legacy interpretation.` | `SceneNodeSourceValidation.cs:37-38` |
| S3.layer-sets | `Source layer sets require explicit model-writer lowering before legacy scene interpretation.` | `SceneLayerSetValidation.cs:27-28` |
| S3.source-images | `Source images require explicit model-writer lowering before legacy scene interpretation.` | `SceneImageSourceValidation.cs:23-24` |
| S3.material | `Source render state requires explicit lowering before legacy material consumption.`; `Source material values and layers require explicit lowering before legacy material consumption.` | `SceneValidation.cs:263-266` |
| S3.source-geometry | `Source geometry requires explicit lowering before legacy scene validation or pose evaluation.` | `SceneSourceGeometryValidation.cs:142` |
| S3.normals, tangents | `Vertex normals must be unit length within 0.0001 squared-length tolerance.`; `Tangent directions must be unit length within 0.0001 squared-length tolerance.` | `SceneValidation.cs:400, 431` |
| S3.absolute-morph | `Absolute morph positions require explicit lowering before legacy scene validation or pose evaluation.` | `SceneValidation.cs:447-448` |
| S3.skin | `Each vertex's skin weights must sum to one within 0.0001 tolerance.` (and the negative and repeated-joint forms) | `SceneSkinValidation.cs:164-174` |
| S6.source-image-copy | `Source images require explicit lowering before copying legacy PNG content.` | `SceneImage.cs:95-96` |

One adapter detail decides which message a user sees. BMT's only presenter adapter today, the legacy Shadowkey frame
preview, measures bounds with its own `new ScenePoseEvaluator(scene)` before calling the presenter (BMT
`App/Helpers/ShadowkeyNativePresentation.cs:24-28`). An adapter built that way meets S3 before S1, so for it every
reader's first refusal is the units or basis message.

## 2. Inventory per reader

### 2.1 Method

- **NIF, measured.** `receipts/renderer_gate_census.py` models S1 to S3, S5 and S6 in Python, in the C# order, over the
  221 `dump.json` of `TestOutput/pin-78c4ef42-20261002/gate-2/` (`mesh dump --native` by the BMT `98704ca6` exe at pin
  `78c4ef42`, 2026-10-03 02:24 to 03:12; the 222nd sample, `dlcanch/creatures/chimera/1hpunequip.kf`, has no document
  because the reader declines it without a skeleton), and records each document's first refusal (the message text above,
  placeholders filled) and every gate class it would hit if the earlier ones were lifted. Rerun over the 15 newer dumps
  in `TestOutput/landing-20261003/gate-3/` (the landing build with NiCamera typing): the same first refusal and the same
  gate set on all 15; the only census difference is one camera on `vatscameras/stationary.nif`. Not modeled: S4 budgets,
  hierarchy, native-state targets, the material summary, alpha-summary exactness, curve validation, rigid skins.
  `ValidateStructure` is taken to pass because the GLB plan calls it first (SH `Media/Models/ModelGltfAdmission.cs:21`)
  and all 221 `mesh fidelity` runs completed. One Python process, 38 s, peak working set 109.5 MiB
  (`renderer_gate_census.log`).
- **XnGine, Redguard, Shadowkey, Starfield, read.** No reader-produced dump exists yet: the gate-1c and gate-2
  productions are queued (`TestOutput/landing-20261003/chain12-round4.ps1`), and the harness scratch dumps are
  synthetic, so they are not used.

### 2.2 NIF (`bmt.nif`: cut 1a scene graphs, cut 1b animation, K1 20.0.0.4), measured

First refusal (presenter order): **S1.source-render-state on 191 documents** (105 LE, 86 BE; the first material
index is 0 on 75 of them), **S3.units on 30** (no drawable geometry). Through an adapter like the Shadowkey one:
S3.units on all 221.

| Feature in the documents (BMT reader source) | Documents | Instances | Gate it trips |
|---|---|---|---|
| Declared units 1/69.99125 m (`NifModelReader.cs:311-315`); basis +Z up, +Y forward (`NifModelUnits.cs:41-42`) | 221 | | S3.units, S3.basis |
| Reachable material with a Blinn-Phong `Source` (`NifModelMaterialReader.cs:255-264`), portable summary metallic-roughness | 191 | 1,049 | S1.source-render-state |
| ... with a render state (`NifModelMaterialBuild.cs:65-84`): depth and vertex-color use on every one | 188 | 1,021 | S1, S3.material |
| ... blend and alpha test | 158 | 475 | S1 |
| ... draw order | 95 | 258 | S1 |
| ... view-angle opacity | 65 | 213 | S1 |
| ... stencil with draw mode only (no enabled test) | 25 | 91 | S1 |
| ... without a render state (refused the same way) | 18 | 28 | S1 |
| Portable alpha modes: Opaque 658, Mask 217, Additive 99, Blend 75; lit 831, unlit 218 | | | |
| Layer roles Environment / EnvironmentMask / Parallax (no native map) | 37 / 30 / 3 | 73 / 59 / 3 | S1 layers, if reached |
| Source-form images (DDS 487, DDX 486; recovery derivations 21; missing 16) | 179 | 973 | S3.source-images, S6.source-image-copy |
| Primitives with source geometry: authored normal provenance on all 1,064 (2 flat), the float vertex-color attribute 830, dismember face streams 117, packed-skin point indices 59 | 191 | 1,066 | S3.source-geometry |
| Authored normals not unit within 1e-4 (squared) | 65 | 328 primitives | S3.normals |
| Tangents not unit | 83 | 369 primitives | S3.tangents |
| Node roles Joint 675 (23 documents), Helper 253 (42 documents) | 62 | 928 | S3.role |
| Layer sets (switch, LOD, hidden) | 9 | | S3.layer-sets |
| Skins (23 documents, 134 primitives): weights not summing to 1 / negative / repeated joint | 5 / 3 / 1 | | S3.skin |
| Typed billboards (all pass the first evaluator checks: aim, rigid, front, lock frame resolved by RE-25) | 11 | 56 | none |
| Property tracks: alpha 108, emissive color 63, emissive strength 41, layer offset U 74, V 84, specular color 4, visibility 106 | 34 | 480 | S2 (layer tracks on 16 documents, emission on unlit on 5) |
| Transform curves: linear 3,065, Hermite 278, B-spline 260, counter-warped nlerp 252, TBC 5, Gamebryo Squad 3; Euler 364; morph-weight 199 | 95 animated | | not refused by S2; sampled by the pose evaluator |
| Relative morph targets; no absolute targets | 14 | 201 | none |

Documents hitting each gate class (any order): units 221, basis 221, S1.source-render-state 191, source geometry 191,
S6.source-image-copy 155, legacy material render state 152 (the 34 with property tracks skip that check), source images
147, tangents 83, normals 65, role Helper 40, role Joint 22, layer-track material 16, layer sets 9, legacy material
source 5, emission on unlit 5, skin weight sum 5, negative weight 3, vertex color range 1, repeated joint 1.

The GLB writer already classifies many of these features (same 221 fidelity files; 87 plans carry rows, 134 report a
limitation): `lighting/model` Degraded `lighting.blinn-phong-to-pbr` (57 documents), `render-state/depth` Degraded
`material.depth-unrepresented` (54), `render-state/vertex-color-use` Converted `material.vertex-color-base-modulation`
(54), `coordinates/units` Converted `coordinates.units-float32` and `coordinates/basis` Exact
`coordinates.basis-cardinal` (87), `layers/selection` Metadata (87), `geometry/source-normal-provenance` Metadata (57),
`geometry/normals` Approximated `geometry.normals-normalized` (49), `geometry/tangents` Approximated
`geometry.tangents-normalized` (20), `image.level-zero-png` Converted and `image.lower-mips-omitted` Degraded (52).
Section 3.3 reuses them.

K1 20.0.0.4 scene graphs (read): nodes only, no meshes (`NifModelLegacySceneGraphReader.cs:111-117`), so they pass S1
and S2 and stop at S3.units like the other documents without geometry (assumed from the same code path; none is in the
gate-2 sample).

### 2.3 XnGine `.3D` (`bmt.xngine.3d`, cut 1c), read

- Units: Daggerfall 1/10240, Redguard 1/20480, Battlespire 1/16384, an unidentified game 1
  (`Core/Modeling/Units/ClassicModelUnits.cs:33-42, 106-112`).
- Basis +Y up, +Z forward, right-handed, normalized by the reader (`Xngine/XnGineModelBasis.cs:27-28`): the legacy
  basis, so it passes.
- One node, role Transform (`XnGineModelReader.cs:158`); palettes typed (:165).
- Materials portable, lit metallic-roughness, metallic 0, roughness 1, double-sided, opaque, no `Source`, no render
  state (`XnGineModelMaterials.cs:35-41`): S1 passes.
- Images source-form: the record bytes as the original, an indexed PNG standard payload on a conversion read, a
  `Frame0` derivation for multi-frame records (`XnGineModelTextures.cs:293-295, 447-449`; rule text
  `XnGineModelFormatMetadata.cs:175-192`).
- Primitives: n-gon `Faces`, `PointIndices`, attributes `xngine.uv16` (face corner) and the plane ordinal (face),
  normal provenance Authored, normals `(Nx, -Ny, -Nz) / 256` "exact and NOT normalized" (`XnGineModelGeometry.cs`;
  `(Nx, -Ny, Nz) / 256` with reversed faces until the 2026-10-06 chirality fix,
  `docs/formats/xngine-display-chirality-20261006.md`).
- First refusal: **S3.units** for an identified game. With the game unknown (units 1) no texture resolves, so it is
  **S3.source-geometry**. Behind it: source images (identified games), normals (assumed: the /256 fixed point rarely
  lands within 1e-4 of unit length).
- The writers already drop the same source forms with rows, and gate 1c accepts exactly these (read,
  `tools/scripts/gate1c/g2_scope.json`, committed in `6e97cafe`): `geometry/source-faces`, `geometry/source-points`,
  `geometry/source-attributes/xngine.uv16` and `xngine.plane`, `source/opaque-metadata`, `source/palette`
  (`source.palette-provenance-omitted`). The same holds for `.3DC`.

### 2.4 Redguard `.3DC` (`bmt.redguard.3dc`, cut 1c), read

- Units Redguard actor row 1/20480 (`Redguard3DcModelReader.cs:186`, `ClassicModelUnits.cs:121`); the XnGine basis,
  one Transform node, the XnGine portable materials, palettes (`Redguard3DcModelReader.cs:185-193`).
- No texture bound (the `.3DC` UV encoding is not decoded): placeholder or solid-color materials
  (`Redguard3DcModelFormatMetadata.cs:165-172`).
- Primitives: the `.3D` source geometry, normals zero and Flat (`XnGineModelGeometry.cs:355, 366-368`).
- Morph targets: narrow files relative, wide files `AbsolutePositions` (`Redguard3DcModelPoses.cs:94-96`); one clip of
  Step morph-weight tracks (`Redguard3DcModelAnimation.cs:103-116`).
- First refusal: **S3.units**. Behind it: source geometry; absolute morphs on wide files.

### 2.5 Shadowkey slot and zone (`bmt.shadowkey.mesh`, `bmt.shadowkey.zone`, cut 2), read

- Slot: units 1/512 (`Shadowkey/ShadowkeyModelUnits.cs:39, 82`), mesh basis +Y up, +Z forward (legacy, :89-90); one
  unlit opaque single-sided material per skin with a base texture (`ShadowkeyMeshDocumentBuilder.cs:81-82`); source-form
  skin images (the 0x0RGB block plus an indexed PNG standard payload, `ShadowkeyModelImages.cs:135-137`); several
  skins become Transform nodes in an exclusive layer group (`ShadowkeyMeshModelLayers.cs:92-103`); primitives with
  `PointIndices` and Flat normal provenance (`ShadowkeyMeshModelGeometry.cs:240-243`); frames 1 to N-1 as
  `AbsolutePositions` morph targets (:224); one clip per sequence of Step `SceneMorphTrack`s
  (`ShadowkeyMeshModelAnimation.cs:133-145`). S1 and S2 pass (unlit with only a base map; no property tracks).
  First refusal **S3.units**; behind it layer sets (multi-skin records), source images, source geometry, absolute
  morphs.
- Zone: units 1/512, zone basis +Z up, -Y forward (`ShadowkeyModelUnits.cs:97-98`), the composed placements, palettes
  and layer sets (`ShadowkeyZoneModelReader.cs:91-98`); terrain primitives with quad `Faces` and Flat normals, neutral
  unlit materials (`ShadowkeyZoneTerrain.cs:95-113, 156-159`); the sky node with sky presentation
  (`ShadowkeyZoneComposition.cs:74`), unlit so sky transmission does not apply. First refusal **S3.units**; behind it
  the basis, source images, source geometry.
- The existing BMT Shadowkey route is not these documents: it adapts the legacy `ShadowkeyNeutralSceneAdapter` output,
  which declares no units or basis, and refuses any clip (`ShadowkeyNativePresentation.cs:22-23`).
- Writers' Dropped rows for the same forms (read, the gate-2 scope in
  `tools/scripts/gate2/shadowkey_hop_a.py:1067-1146`, committed in `f66c43d0`): slot
  `geometry.source-point-domain-omitted`, `source.opaque-payloads-omitted`, and on multi-skin records
  `draw.exclusive-layer-morph-omitted`; zone adds `source.palette-provenance-omitted` and
  `geometry.source-polygon-topology-omitted` on the terrain.

### 2.6 Starfield `.mesh` (`bmt.starfield.mesh`, cut 2), read

- Units 1 m (`StarfieldMeshModelUnits.cs:32`; `Core/Games/GameProfiles.cs:161-167`), so the units guard passes; the
  NIF basis +Z up (`StarfieldMeshModelUnits.cs:29`), not legacy.
- LOD levels as Transform nodes in an exclusive layer group (`StarfieldMeshModelLayers.cs:54-76`); one placeholder
  material, lit metallic-roughness, no `Source`, no render state (`StarfieldMeshModelMaterials.cs:21-25`); no images.
- Primitives: source attributes (`starfield.color`, raw UV bits, bone and weight lanes), normal provenance, purpose
  Render (`StarfieldMeshModelGeometry.cs:163-171`); normals and tangents decoded "unnormalized" (rule text
  `StarfieldMeshModelFormatMetadata.cs:107-116`).
- First refusal: **S3.basis**. Behind it: layer sets, source geometry, normals and tangents (assumed: Dec4 decoding
  is not unit length).
- Writers' Dropped rows (read, the gate-2 scope in `tools/scripts/gate2/starfield_hop_a.py:549-591`):
  `geometry.source-attribute-storage-omitted` on each source attribute and `source.opaque-payloads-omitted`.
  Since Shared `04ba9b19` (adopted by BMT at the pin bump to canonical `d0d30834`, cycle 25) the GLB writer drops
  no source attribute of a `.mesh`, so of the two only `source.opaque-payloads-omitted` remains: each source attribute
  is a typed custom accessor `_MULTITOOL_ATTRIBUTE_n` described in the primitive extras' `multitoolVertexAttributes`,
  row Exact `geometry.source-attribute-data-preserved` (SH `Media/Models/SceneGltfVertexAttributes.cs:57-89` and
  `Media/Models/ModelGltfGeometry.cs:964-971`, at `d0d30834`).

### 2.7 Matrix (first refusal in bold; x = trips the gate when the earlier ones are lifted)

| Gate | NIF (measured) | XnGine `.3D` | Redguard `.3DC` | Shadowkey slot | Shadowkey zone | Starfield |
|---|---|---|---|---|---|---|
| S1 material (source, render state) | **191 of 221** | | | | | |
| S2 property tracks | 16 of 221 | | | | | |
| S3 units | x (**30**) | **x** (identified game) | **x** | **x** | **x** | |
| S3 basis | x | | | | x | **x** |
| S3 node roles | 62 | | | | | |
| S3 layer sets | 9 | | | x (several skins) | x (assumed) | x (LODs) |
| S3 source images, S6 copy | 147, 155 | x (identified game) | | x | x | |
| S3 legacy material (source, render state) | 157 | | | | | |
| S3 source geometry | 191 | x (**first when the game is unknown**) | x | x | x | x |
| S3 normals, tangents | 65, 83 | x (assumed) | | | | x (assumed) |
| S3 absolute morphs | | | x (wide files) | x | assumed none | |
| S3 skins | 9 | | | | | |

### 2.8 What this changes in the cut-2 renderer plan

- Its 2.3 is right for NIF (100% refused at S1, now measured) and wrong for the rest: XnGine, Redguard, Shadowkey and
  Starfield documents pass S1 and S2 but not S3, so its R3 (BMT routes non-NIF documents into the presenter now)
  cannot land with today's API: the lowering it needs exists only inside the GLB writer. It needs R2, a public
  lowering, or one of the interim routes of Q4.
- Its 3 ("non-NIF readers admissible today except for clips and absolute morphs") is replaced by section 2.7.

## 3. R1: the contract (proposal; ask)

### 3.1 Types (Core, one file each, 0BSD, additive; namespace proposed `Slfx77.Multitool.Core.Models.Rendering`)

```csharp
// What a backend can draw, as data. No device, shader or pixel handle; tests construct profiles freely.
public sealed record SceneRendererCapabilities
{
    public required string BackendId { get; init; }              // "slfx77.native-scene/1", "bmt.bethesda/1"
    public required SceneRendererCoordinates Coordinates { get; init; } // Legacy (units/basis root), SourceSpace
    public required IReadOnlySet<SceneLightingModel> LightingModels { get; init; } // shaded exactly
    public required IReadOnlySet<SceneAlphaMode> AlphaModes { get; init; }
    public IReadOnlyList<SceneRendererBlendFit> BlendFits { get; init; } = []; // display fits measured on THIS backend
    public SceneRendererRaster Raster { get; init; }             // [Flags] Depth, DepthBias, Stencil, DrawOrder,
                                                                 // CullFront, ClockwiseFront, VertexColorRouting,
                                                                 // ViewAngleOpacity, SkinnedAuthoredFront
    public required IReadOnlySet<SceneTextureLayerRole> TextureRoles { get; init; }
    public bool LayerPrograms { get; init; }                     // ordered, non-modulating layer programs
    public SceneRendererImages Images { get; init; }             // [Flags] Png8, Png16, AuthoredMips,
                                                                 // BlockCompressedUpload, DecodedFromSource
    public SceneRendererGeometry Geometry { get; init; }         // [Flags] AbsoluteMorphs, UnnormalizedDirections,
                                                                 // HdrVertexColors, JointLocalSkins
    public required IReadOnlySet<SceneInterpolation> CurveKinds { get; init; }
    public required IReadOnlySet<ScenePropertyKind> PropertyKinds { get; init; }
    public SceneRendererPresentation Presentation { get; init; } // [Flags] Billboards, Sky, SkyTransmission,
                                                                 // Flipbooks, AuthoredCameras, Lights, Markers
}

public sealed record SceneRendererBlendFit(SceneBlendEquation Equation, ModelFidelityBounds Bound);

public sealed record SceneRendererOptions(ModelLayerSelection Layers);    // reuses Export's layer selection (R15)

public static class SceneRendererAdmission
{
    // Pure: no pixels, no device, no files. Throws only for invalid structure (ValidateStructure) and cancellation.
    public static SceneRendererPlan Plan(ModelDocument document, int sceneIndex,
        SceneRendererCapabilities capabilities, SceneRendererOptions? options = null,
        CancellationToken cancellationToken = default);
}

public sealed class SceneRendererPlan
{
    public ModelDocument Document { get; }
    public int SceneIndex { get; }
    public SceneRendererCapabilities Capabilities { get; }
    public ModelFidelityReport Fidelity { get; }              // every feature instance, unique by (target, feature)
    public IReadOnlyList<ModelFidelityRow> Blocking { get; }  // also in Fidelity; each names what cannot be drawn
    public bool CanDraw => Blocking.Count == 0;
}
```

### 3.2 Plan rules

1. **Validate, then classify.** `ValidateStructure` first, as `ModelGltfAdmission.Plan` does (SH
   `Media/Models/ModelGltfAdmission.cs:21`); everything after it becomes a row, never an exception.
2. **Select what is drawn**, as the GLB plan does (`ModelGltfLayers`, `ModelGltfDrawSelection`): the scene, then the
   layer selection (default-on per R15; explicit ids from the options), then node roles (Joint, Helper, Marker,
   Collision and NoDraw place transforms but draw nothing) and primitive purposes. Hidden and suppressed elements get
   Dropped rows with the writers' reasons.
3. **Classify each drawn feature against the profile**: Exact when the backend declares it; Converted when the plan's
   lowering is lossless (units and basis root, absolute integer morphs to relative, layer selection, render state that
   maps onto the portable summary exactly); Approximated only with a bound measured on this backend
   (`ModelFidelityRow` already refuses an Approximated row without an observed error within its limit,
   `Export/ModelFidelityRow.cs:28-30`); Degraded when the feature is drawn without its effect; Dropped when not drawn;
   pending (null) for pixel work that preparation resolves, as `IModelFidelityResolver` does for the writers.
4. **Blocking is narrow**: nothing drawable in the selection; a drawn material whose `Source.RequiredPreparation` is set
   (the reader produced no portable summary to fall back to); a declared budget the document's counts already exceed.
   A missing capability is never Blocking when a Degraded draw exists.
5. **Bounded rows.** `ModelFidelityReport` caps at 65,536 rows (`ModelFidelityReport.cs:6-7`). Per-instance rows grow
   with primitives times targets (SA-K4 measured 2,622 morph rows on one 70-frame `.3DC`, MB:1771-1775) and a zone
   places up to 1,072 meshes (`ShadowkeyModelFormatMetadata.cs:179-182`), so repeated instances fold into one row per
   (material or primitive, feature), as SA-K4's summarized carrier does for the GLB.
6. **No native kinds.** The plan never compares `SceneNativeState.Kind` strings or reads `ExtrasJson`, as the design
   requires of the writers (design :109).
7. **Coverage stays the reader's.** What a reader keeps native only (NIF particles, Havok and lights; Starfield
   meshlets and cull records; Shadowkey unused vertices and zone records) is not in the typed document and is never
   drawn. The plan states it once, as the GLB plan does (all 87 NIF plans with rows): a Dropped document row
   `source/opaque-metadata` `source.opaque-payloads-omitted`.

### 3.3 Feature vocabulary and the default profile's outcome

Feature ids and reason codes are the GLB writer's wherever the feature is the same (the descriptions are the
renderer's); new codes take a `renderer.` prefix. Outcomes are proposals for the default profile (section 4).

| Gate class today | Feature id | Reason code (reused unless marked new) | Default outcome | NIF documents (measured) |
|---|---|---|---|---|
| S3.units, S3.basis | `coordinates/units`, `coordinates/basis` | `coordinates.units-float32`, `coordinates.basis-cardinal` | Converted, Exact | 221 |
| S3.layer-sets | `layers/selection`; per hidden node `draw/node-mesh` | `layers.static-selection`; `draw.node-layer-hidden` | Converted; Dropped | 9 |
| S3.role; primitive purpose | `draw/node-mesh`; `draw/primitive-purpose` | `draw.node-role-suppressed`; `draw.primitive-purpose-suppressed` | Dropped (transforms kept) | 62; 0 |
| S1 lighting (Blinn-Phong source) | `lighting/model` (document row, design :559) | `lighting.blinn-phong-to-pbr` | Degraded | 191 |
| S1 depth | `render-state/depth` | `material.depth-unrepresented` | Degraded | 188 |
| S1 vertex-color use | `render-state/vertex-color-use` | `material.vertex-color-base-modulation` | Converted (AmbientDiffuse); else Degraded | 188 |
| S1 draw order | `render-state/draw-order` | `material.draw-order-unrepresented` | Degraded | 95 |
| S1 view-angle opacity | `render-state/view-angle-opacity` | `material.view-angle-unrepresented` | Degraded | 65 |
| S1 stencil draw mode | `render-state/stencil-orientation` | `material.stencil-orientation-to-double-sided` | Converted | 25 |
| S1 blend and alpha test | `material/alpha` | the GLB alpha codes; `renderer.blend-display-unmeasured` (new) when no fit is declared | Exact when the alpha summary is exact; else Degraded | 158 |
| S1 layers without a native map | `material/source/layers/#` | `material.layer-stack-unavailable` | Degraded | 37 (environment) |
| S3.source-images, S6 | `pixels`, `mips` | `image.level-zero-png`, `image.lower-mips-omitted`; `renderer.block-compressed-upload` (new) | Converted, pending until decoded; Exact with block upload | 179 |
| S3.source-geometry | `geometry/source-faces`, `geometry/source-points`, `geometry/source-attributes/#`, `geometry/source-normal-provenance` | `geometry.source-polygon-topology-omitted`, `geometry.source-point-domain-omitted`, `geometry.source-attribute-storage-omitted`, `geometry.normal-provenance-retained` | Dropped, Dropped, Dropped, Metadata | 191 |
| S3.normals, tangents | `geometry/normals`, `geometry/tangents` | `geometry.normals-normalized`, `geometry.tangents-normalized` | Approximated (direction exact) | 65, 83 |
| S3.absolute-morph | `geometry/morph-positions` | `geometry.absolute-morph-relative` | Converted (integer sources), Approximated (float32) | 0 (Redguard wide, Shadowkey) |
| S3.skin | `geometry/skin-weights`; `geometry/skin-weights-signed-lane` | `geometry.skin-weights-normalized`; `geometry.skin-weights-signed-lane` | Approximated within 1/255, else Degraded | 9 |
| S2 unsupported property kind | `animation/property-targets/#/{kind}/{layer}` (the GLB form) | `animation.property-unsupported` | Degraded (track not applied) | 5 (emission on unlit); the 16 layer-track documents depend on the lowered map being unique |
| S5 unresolved billboard; sky transmission | `presentation/static`; `material/transmission` (new id) | `presentation.static-source-pose`; `material.transmission-unimplemented` (the GLB files it under `material/alpha`) | Degraded | 0 |
| Skinned authored-front culling | `reflectedFaces/primitive/#/visibility` | `renderer.skinned-authored-front` (new) | Degraded (drawn winding) | 0 (NIF declares DrawnWinding) |
| Nothing drawable | `draw/scene` (new id) | `renderer.no-drawable-geometry` (new) | Blocking | 30 |

### 3.4 Tests and controls (Core.Tests, synthetic documents, no GPU)

Each test asserts rows by (target, feature id, reason code, outcome); each control changes one input and must change
exactly the rows it names.

| Test | Asserts | Control, and why it discriminates |
|---|---|---|
| Blinn-Phong source | Default profile: one Degraded `lighting/model` document row, `CanDraw` | A profile that declares Blinn-Phong turns that row Exact and leaves every other row equal. A plan that ignores the profile fails the first half; a plan that downgrades globally, or keys the row per material, fails the second |
| Render-state members (theory over the seven members) | Default: one Degraded or Converted row per member present, none for absent members | A material with depth alone yields exactly one render-state row. A plan that reports every member whenever a render state exists (what a "RenderState is not null" test would do) fails it |
| Coordinates | NIF units and Z-up: Converted units, Exact basis, not Blocking | A left-handed basis yields Converted `coordinates.basis-reflected`; a non-cardinal basis yields the GLB writer's basis limitation. A units-only check passes both wrongly |
| Layer sets | Exclusive group with one default-on set: Converted selection, hidden members Dropped | An explicit selection draws the other member; an unknown layer id throws, as `ModelWritePlan` does (`Export/ModelWritePlan.cs:34-49`) |
| Absolute morphs | Integer-valued targets: Converted | A target with a fractional coordinate yields Approximated with a 0.5 ulp observed bound; a target equal to the base yields an all-zero delta, so a doubled-geometry lowering is caught |
| Source geometry | Faces, points and attributes: Dropped or Metadata rows, `CanDraw` | A Collision-purpose primitive is Dropped (`draw.primitive-purpose-suppressed`); when it is the only primitive the plan is Blocking. Dropping everything that carries source geometry fails the first half |
| Images | A DDS base map: pending under the default profile; Exact under a block-upload profile | A missing image yields Degraded (drawn untextured), never Blocking. A plan that makes any image problem Blocking fails |
| Property kinds | `MaterialAmbientColor`: Degraded; base color: no row | Specular color on a Lambert material: Degraded under the default profile, no row on metallic-roughness. A kind-only check misses the material dependency |
| Nothing drawable | A skeleton-only document: Blocking `renderer.no-drawable-geometry` | One drawable triangle added: not Blocking |
| Report invariants | Rows unique by (target, feature); every target in its domain (`SceneDocumentMetadataValidation.ValidateTarget`); `Blocking` is a subset of `Fidelity` | A duplicate row is rejected by `ModelFidelityReport` (`ModelFidelityReport.cs:26-28`) |
| Purity (architecture) | `Plan` touches no pixels and no `ExtrasJson` | A document whose image payload accessor throws still plans |

## 4. R2: the default profile and the presenter (idea; ask)

### 4.1 Today's gates as the default profile's data

| Member | Default value | From |
|---|---|---|
| Coordinates | Legacy (the plan's lowering adds the units and basis root) | `SceneDocumentMetadataValidation.cs:24-35` |
| LightingModels | Unlit, Lambert, MetallicRoughness | `NativeSceneMaterialAdmission.cs:165-166` |
| AlphaModes | Opaque, Mask, Blend, Additive | `ScenePipelineVariants.cs:8-26` |
| BlendFits | none (so non-exact blends are Degraded) | design 6.2: Blender's fits do not transfer |
| Raster | cull None or Back, counterclockwise front only | `SceneAnimatedMaterialSource.cs:33-40` |
| TextureRoles | BaseColor, Normal, Occlusion, MetallicRoughness, Specular, Glow, SpecularColor, Transmission | `SceneAnimatedMaterialSource.cs:91-105` |
| LayerPrograms | false (pure modulation only) | :107-129 |
| Images | Png8, Png16, AuthoredMips | `SceneTexturePixels.cs:127-136`, `ScenePngAdmission.cs:71-94` |
| Geometry | relative morphs only; unit directions; unit-range colors | `SceneValidation.cs:394-448` |
| PropertyKinds | NodeVisibility, MaterialBaseColor, MaterialAlpha, MaterialEmissiveColor, MaterialEmissiveStrength, MaterialSpecularColor, the five layer UV kinds | `NativeSceneAnimationAdmission.cs:27-58` |
| Presentation | billboards (resolved), sky without transmission, flipbooks, authored cameras (`8997fc5d`) | `NativeSceneMaterialAdmission.cs:102-121`; `NativeSceneCameraControls.cs:211, 343` |

### 4.2 Presenter integration

- `PreparedScene.PrepareSamples` calls `SceneRendererAdmission.Plan(document, scene, NativeDefault, options)` first,
  throws only when `!CanDraw` (with the Blocking rows in the exception), then prepares a lowered document for the
  backend: the units and basis root, the drawn selection, roles and purposes suppressed, absolute morphs made relative,
  each material's portable summary without its source and render state, each sampled image's standard PNG payload or
  decoded pixels. The existing S1 to S3 checks then hold by construction. The GLB writer already has each of these
  steps (`ModelGltfCoordinates.Apply`, `ModelGltfLayers.Apply`, `ModelGltfDrawSelection`, the absolute-morph
  conversion, the image preparation), internal to Media and visible only to Media.Tests; WinUI.Direct3D12 reaches
  Media only through WinUI. Moving the shared steps to a public Media lowering, or to Core, gives both consumers one
  implementation (design rule: one decode path).
- `NativeSceneDiagnosticControls.Bind(document, plan)`: the InfoBar counts Degraded and Dropped rows beside
  `document.Diagnostics`; the flyout lists them by target and feature; Approximated rows show their bound. Exact,
  Converted and Metadata rows stay out of the warning count.
- No feature flag (R20): the presenter switches over in one change; legacy documents (the Shadowkey adapter, AWE and
  NMT scenes) plan to Exact rows only and draw as today.

### 4.3 Projection over the 221 NIF documents (a model of this proposal, not code)

With the rule of 3.2 item 4 and the outcomes of 3.3: 191 documents draw (0 Blocking among them; no drawn material
carries a `RequiredPreparation`), each with at least the Degraded `lighting/model` and `render-state/depth` rows; 30
are Blocking for having nothing drawable (the 13 `.kf` streams, 4 skeletons, 3 VATS camera files, 10 native-only
effect files). Whether those 30 should show their node hierarchy instead is Q7.

### 4.4 Tests

- The existing gate tests become profile tests (SH `tests/Slfx77.Multitool.WinUI.Direct3D12.Tests/`:
  `NativeSceneMaterialAdmissionTests.cs` 34 cases, `NativeSceneAnimationAdmissionTests.cs` 2,
  `SceneAuthoredMipAdmissionTests.cs` 5; `tests/Slfx77.Multitool.WinUI.Tests/ScenePngAdmissionTests.cs` 16): each
  fixture that throws today must produce a row naming the same feature, and must prepare unless the row is Blocking.
  Control: removing one capability from the profile flips exactly one row.
- A lowering test per step against the GLB writer's own output for the same document (same units root, same
  selection, same relative morphs). Control: a lowering that skips the basis rotation fails on a Z-up document only.
- Owner-run GPU captures (`RUN_GPU_TESTS`, ControlGallery) for two Degraded features, at least 1920x1080.

## 5. Open questions for the foundation

1. **Draw or refuse.** Should the viewer draw approximations with reported rows (the design's writer rule R5 and R13
   by analogy), or keep refusing unsupported features until rendering parity (SH
   `docs/completion-program-2026-09-12.md:80-81`)? `docs/model-export-coordination.md:400-403` asks that source images,
   raw render state and absolute morphs be "admitted or explicitly rejected" by extending the existing admissions;
   this proposal admits them as rows.
2. **Ownership.** Does the foundation own R1 and R2, or does Bethesda draft them under a file claim, as for the GLB
   lowering bundle (MB:1675-1690)? Bethesda asked in MB:1755-1757 (ask 5); no reply is recorded.
3. **R4 in cut 2?** BMT's own backend drawing ModelDocument from render state (design "Later", :733 and :925) needs
   the September 28 donor contracts (SH `docs/native-viewer-migration.md:330-340`). In cut 2, or does cut 2 stop at
   R1 to R3?
4. **Who lowers.** Inside `PreparedScene` (R2, proposed) or in each adapter through a public lowering? Until either
   exists, R3 has four options: wait; a public Media lowering now; a GLB round trip through the GLB writer and the
   public `SceneGlbImporter.Read` (SH `Media/Models/Import/SceneGlbImporter.cs:35`), which is exact for what a GLB
   carries but inherits the writer's refusals (134 of the 221 gate-2 NIF plans, measured) and its PNG cost (assumed);
   or a BMT-side copy of the lowering, which duplicates the writer's steps and is not proposed.
5. **One vocabulary.** The same feature id and reason code in the GLB, Blender and renderer plans wherever the feature
   is the same (outcomes may differ), so `mesh info` and the viewer agree?
6. **Approximated on D3D12.** Without a display-space bound measured on the D3D12 backend, a blend approximation is
   Degraded, never Approximated (design 6.2's Blender fits do not transfer). Agreed?
7. **Nothing drawable.** Blocking, or draw the hierarchy (skeleton, cameras) with a Degraded row?

## 6. Receipts

| File (under `TestOutput/cut2-renderer-r0-20261003/receipts/`) | What |
|---|---|
| `renderer_gate_census.py` | The gate model and census (one process, bounded JSON hook, memory wait, peak working set recorded) |
| `renderer_gate_census.json`, `.txt`, `.log` | 221 gate-2 documents: per-document first refusal, gate hits, feature census, GLB rows; 38 s, 109.5 MiB peak |
| `renderer_gate_census_gate3.json`, `.txt`, `.log` | The 15 landing gate-3 documents; 28.8 MiB peak |
| `schema_peek.py`, `shape_peek2.py` | Dump schema discovery on two small samples |
