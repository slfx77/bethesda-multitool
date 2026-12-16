# Model export: export nif, mesh info and mesh convert

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
A line starting with `#` was a comment in the command list there; each heading says where its
block sat. New notes for this area go here, not into CLAUDE.md.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## Notes that followed `export nif` in the command list

```text
export nif <path> -o <dir>                  # Export NIF model to GLB with the native GlbWriter (NifGlbExportDefaults;
                                            #   the viewer's compatibility preview too). Since 2026-10-24 (`4d088fd45`) only
                                            #   Model Tools > Viewer's Export GLB asks NifGlbNormalizedAdmission: an
                                            #   Oblivion-family (above 4.2.2.0 through 20.0.0.5) little-endian static scene
                                            #   goes through the normalized shared writer (SceneGltfBuilder; it passed the S4
                                            #   corpus and Khronos gate); a skinned scene, a converted big-endian source and
                                            #   every other family fall back to the native writer.
```

## Notes that followed `export npc` in the command list

```text
                                            #   (--dmp / --dmp-equip work here too)
```

## Notes that followed `mesh info` in the command list

```text
mesh info <model> | mesh convert <model> <out>  # The shared model workflow (ModelDocument -> GLB or Blender package;
                                            #   `mesh formats` lists the readers, -e names an archive entry). Cut-2 NIF keys,
                                            #   each EXACT (version/user/BS/endian) and decoded strictly from nif.xml: K4 Skyrim LE
                                            #   20.2.0.7/12/83, K5 Skyrim SE /100, K6 Fallout 4 /130, K7 Fallout 76 /155, K8
                                            #   Morrowind NetImmerse 4.0.0.2, K9 Oblivion Gamebryo 10.x (ten keys: 10.0.1.0/0/0,
                                            #   10.0.1.2/0 BS 1 and 3, 10.1.0.101/10/4, 10.1.0.106/10/5, 10.2.0.0/10 BS 6, 7, 8,
                                            #   9 and 11), K10 Starfield 20.2.0.7/12 BS 172, 173 and 175. Engine rules are
                                            #   Assumed unless an RE doc reads them (Skyrim LE:
                                            #   docs/formats/skyrim-tesv-shader-semantics-20261012.md; Morrowind:
                                            #   docs/formats/morrowind-fixed-function-20261028.md); each game's
                                            #   board lists its open engine questions. ⚠ BS 131 and later store a uint Unknown Int
                                            #   where Process Script was (a four-string header walk misreads every Fallout 76
                                            #   file), and a BS 155 shader stores its data ONLY when its Name holds no string
                                            #   (nif.xml '!$Name'; every non-empty retail Name is a .bgsm/.bgem path, so that file
                                            #   is the only source). ⚠ 4.0.0.2 has no block-type table and no Block Size array:
                                            #   a block's size is what its nif.xml fields consume, walked from the inline type
                                            #   names; bool is 32-bit (Has fields hold pointer-like values). ⚠ 10.x (K9) has
                                            #   a type table but NO Block Size array either: the decoder measures each block
                                            #   from its nif.xml fields; below 10.2.0.0 a 4-byte word precedes every block (not
                                            #   in nif.xml; 0 in every readable retail file; recorded, never interpreted);
                                            #   10.0.1.0 has no BSStreamHeader; NiSkinData links the NiSkinPartition until
                                            #   10.1.0.0, NiSkinInstance from 10.1.0.101. ⚠ Starfield (K10) geometry is an
                                            #   EXTERNAL .mesh named by BSGeometry's LOD slot 0 ('/' read as '\', 'geometries\'
                                            #   and '.mesh' added; the lone .mesh reader decodes it); BS 170+ headers store
                                            #   Unknown Data bytes where Max Filepath was; BS 174's BSWeakReferenceNode holds 8
                                            #   bytes nif.xml does not describe (other version); materials are CE2 layered
                                            #   materials in the .cdb (no .mat file ships): one neutral placeholder per shader
                                            #   Name; skins bind by name outside the file and stay unbound.
                                            #   Oblivion PSP member models (`bf6d96b30`): bmt.oblivionpsp.clump reads
                                            #   a CLUMP, or an RWS's first CLUMP, of a GR.ARC member only through
                                            #   OblivionPspMemberSource (GR.ARC, the build folder with -e, the UMD
                                            #   image;
                                            #   -e <member>/<NNNN>.clump|rws). It declares no pixel-free inspection, so
                                            #   info and validate resolve fidelity and dump reads as Conversion for it;
                                            #   `mesh census` skips it (oblivion-psp.md, the zone scene paragraph).
                                            #   Oblivion Xbox 360 (`160292c46`): the 20.0.0.5 key admits
                                            #   BSPackedAdditionalGeometryData and NiAdditionalGeometryData; packed
                                            #   halves read in the header's byte order (little-endian there), L1/L2
                                            #   typed, L3/L4 native (console-builds.md, Oblivion Xbox 360 static
                                            #   models).
```

## Lit classic exports (`1ff9b2dd2`)

`scene convert` and, for a Shadowkey zone, `mesh convert` take `--light game` (default) or `none`; a bare `--light`,
also before another option, is a usage error, exit 2. `classic level export`, `classic mesh export` and other formats
stay unlit; without app option `bmt.light` (inspection, Assets, world views), no change. Readers lower: Shared's writers
silently write a palette light program in its default palette. Arena: one-level interiors at Static, D1 look (a), in an
ordinary interior the unlit colors, no torch; exteriors, chunks, multi-level maps raw. Battlespire: the level's own
LEVELS.TXT line; Redguard: the plan world. The light row is the first diagnostic (none for Shadowkey on `game`), not in
the file: docs/formats/classic-export-light-20261111.md. Qualified by the foundation (2026-11-11): focused cases
(SceneConvertLightOptionTests, ClassicExportLightTests, ArenaExportLightTests, Bs6SceneModelReaderLightOptionTests,
RedguardSceneModelReaderLightOptionTests, ShadowkeyZoneModelReaderLightOptionTests), 8 original-data cases, two
Battlespire L1 GLBs passing pinned Khronos validation; L1 is Degraded (11,142 triangles exact, 12,585 unbounded), its
Blender export refused for size pending a Shared follow-up; not yet checked in the GUI.

## Khronos validation of GLB exports (`6e04706f4`)

`export nif`, `export npc`, `render npc` in GLB mode and `export creature` check written GLBs through
Shared's `KhronosGltfValidator`. Lookup uses `MULTITOOL_GLTF_VALIDATOR`, the restored per-user copy, then PATH.
To restore the pinned copy from a BMT checkout, run
`python shared/Multitool.Shared/tools/vendor/gltf-validator/gltf_validator_tool.py restore`.
`GLTF_VALIDATOR_EXE` and `tools/gltf_validator_bin` are no longer read.

Each command identifies the validator. Errors and warnings fail validation. If lookup cannot find a usable
validator, export still finishes with an explicit "not validated" status and reason. An unusable report,
process failure or validation timeout is a failure; a written GLB remains on disk. The validation wait has a
five-minute cancellation deadline; lookup and synchronous report processing are outside that deadline.
`export nif` exits 1 for failed validation. NPC and creature batch paths count failed items and retain exit 0.
⚠ That holds for one NPC or creature selected with `--npc` or `--creature`, and for `render npc --glb`: each goes
through its command's batch loop and exits 0 even when its GLB failed, so read its `FAIL:` line or the failed count,
never the exit code (Read: NpcExportPipeline.Run, ExportCreatureCommand.Run; unchanged by `d0c543519`, which made
invalid options and missing inputs exit 1: below).
`mesh convert`, `scene convert`, classic exports and the GUI do not run this validation step.

Qualified on November 12, 2026 (America/Chicago), before commit: `export nif` on the original FNV water bottle
and FO4 sedan, `export npc` on CraigBoone_00092BD2, and `export creature` on CrDeathClaw (0x0001CF9A) all passed
pinned Khronos 2.0.0-dev.3.10 validation with zero errors and warnings. Both NIF GLBs were byte-identical to their
pre-adoption outputs. Deliberately missing validator overrides for the water bottle and Boone preserved those
GLBs and reported "not validated". The combined portable build passed (42 warnings, 0 errors), and 222 focused
tests passed without failures or skips. `render npc --glb` uses the same reviewed NPC pipeline but was not
separately executed in this batch. The affected Windows build also passed (5 warnings, 0 errors; 525.77 seconds).

Local execution reference: TestOutput/gltf-validator-acceptance-r1/attempt-runtime-r1/postintegration-receipt.json
Receipt SHA256: a679b3af4fde279f7057608ade1305f77aff979c24948588b0d9c7a5fc96d61f
Scoped source/cost review: [GLTF validator callable review](../../complexity/gltf-validator-callable-cost-20261112.json).

Windows build log: TestOutput/gltf-validator-acceptance-r1/windows-combined-msbuild.log
Windows build log SHA256: 692e75531bb9fa01d641bf0693f6e960cc7ca21ffb1751c88b7284542643e848

## Exit codes for invalid options and missing inputs (`d0c543519`)

`d0c543519` ("Return failure for invalid export and render prerequisites") changed the handled export-path failures
and `render npc` option errors from exit 0 to exit 1. The non-GLB `render npc` input-path and null-ESM-load cases now
also return 1. These are handled refusals; exception and completed-batch policies remain unchanged. Current cases:

- `export nif`: a NifExportPathResolver.TryResolve refusal ("NIF file not found:", "Input is not a NIF file:", "Data
  root not found:", "Texture source not found:"). Failed validation stays exit 1.
- `export npc` and `render npc --glb`: a NpcExportCommandSupport.TryCreateSettings refusal (a missing `--npc-file`,
  `--dmp-equip` without `--dmp`; in `render npc --glb` also each sprite-only option, such as `--size` or `--wireframe`,
  and `--weapon` with `--no-weapon`), and NpcExportPipeline.Run, which now returns the code: 1 for a missing meshes,
  extra meshes, ESM, texture or DMP file (ValidateInputPaths) and for an ESM that fails to load. `render npc --glb`
  with `--compare-race-fgts` exits 1 too.
- `export creature`: ExportCreatureCommand.Run returns the code: 1 for a missing meshes archive or ESM.
- `render npc`, either route: two or more of `--iso`, `--side` and `--trimetric`. Without `--glb` (the sprite
  route): a missing `--npc-file` (TryLoadNpcFilters), `--dmp-equip` without `--dmp`, and `--compare-race-fgts` with
  `--no-egt` or with no `--npc`/`--npc-file` filter. The non-GLB route now also propagates exit 1 from
  NpcRenderPipeline.Run for a missing meshes archive, extra meshes archive, ESM, texture source or DMP input
  (NpcPipelineHelpers.ValidateInputPaths), or an ESM load that returns null ("Failed to load ESM file").

Unchanged: exit 0 for help, for a plugin with no actor or no match for the selection (both pipelines and
ExportCreatureCommand.Run), and for a completed batch whatever its failed items, one selected actor and an all-failed
batch included (above; the integrator's 13:04 entry: "Per-item failed GLB batch exit0 remains unchanged"). The non-GLB
route also retains exit 0 after native capture completes, when NpcGpuRenderResources.ShouldAbort is set, and after a
completed sprite batch. Thrown errors remain exceptions; the existing option cases include `--portrait`, a Havok
option, `--animation-step` or `--load-order` with `--glb`. Both NpcExportPipeline.Run and NpcRenderPipeline.Run create
the output folder before loading the ESM, so a load that returns null exits 1 and may leave an empty output folder;
input-path refusals happen before folder creation.

Historical acceptance for `d0c543519`: ExportOptionExitCodeTests, 37 synthetic cases. Nif_InvalidPathOptions_ExitOneWithoutOutput (4),
Npc_InvalidOptionsAndPrerequisites_ExitOneWithoutOutput (14: seven problems in `export npc` and in `render npc --glb`),
Creature_MissingRequiredSource_ExitsOneWithoutOutput (2) and RenderGlb_HandledOptionConflicts_ExitOneWithoutOutput (5)
assert exit 1, the error text and no output folder; Help_RemainsSuccessfulWithoutInputsOrOutputs (4),
ValidEmptyPlugin_RemainsSuccessfulWithNoMatchingActors (6), Nif_ValidPathOptionsStillResolveWithoutWritingOutput and
RenderGlb_ExistingThrownOptionErrorStillPropagatesToTheInvoker are the controls. Qualified by the integrator
(docs/complexity/cli-option-exit-codes-review-20261113.json): 37 of 37 within 210 focused cases, and Full portable and
Windows builds with 0 errors. Not covered (the record): GLB content, a successful native render and the per-item
failure policy.

This follow-up adds ten ExportOptionExitCodeTests cases: seven non-GLB prerequisite/option refusals, one null-ESM-load
failure with an empty output directory, and two successful empty-plugin/no-match controls (47 cases in the class).
CliHelpersAnalysisInputTests adds one console-markup escaping case and strengthens the existing unsupported-directory
and missing-path checks to distinguish their messages (19 cases). All 66 focused cases passed with zero skips in
5.773 seconds (10.405 seconds for the wrapper). The Full portable build passed in 719.627 seconds with 15,097 warnings,
zero errors and zero MSB3026 copy warnings. Full Windows compilation passed in 628.612 seconds with 7,577 warnings, zero errors and zero MSB3026 copy warnings. Current-source Linux and GUI workflow qualification remain open. Scoped source/callable review:
[cli-handled-errors-review-20261113.json](../../complexity/cli-handled-errors-review-20261113.json).

## BSVertexData decoded in bulk

The block decoder keeps a BSVertexData or BSVertexDataSSE array of two or more vertices in a little-endian file
packed (`NifPackedStructAdmission`, `NifPackedStructArray`): vertex 0 decodes through the generic nif.xml walk, the
vertex layout is learned from that decode, and the other vertices are one copy of their stored bytes. The model reader
(`NifVertexDataPackedDecoder`) then reads each field the attributes name in one strided pass, and the native-state
digest encodes each vertex from a template of vertex 0 (`NifCanonicalValueEncoder`). Every value, digest, refusal and
fault is the element-by-element decode's; the tests compare the two on every attribute setting at BS 100, 130 and 155.
A short run, a big-endian file or a layout that refuses decodes element by element. The render route
(`BsVertexDataDecoder`) shares the attribute bits (`BsVertexAttributes`) and the value rules (`BsVertexColumns`) and
keeps its own loop over the descriptor's offsets. `NifBsVertexDataBulkBenchmarkTests` (Benchmark, explicit) prints
both paths' times on 100,000 synthetic Fallout 76 vertices.

## Console models: the fields that are not big-endian

Measured December 15, 2026 with a NIF walker of our own (`TestOutput/matrix-plan-20261116/SK-X360-COLLISION/oracle`)
over every model of Skyrim (Xbox 360 disc against the PC disc), New Vegas (Xbox 360 and PlayStation 3) and Fallout 3
(Xbox 360). The games wrote parts of their Havok structures as they lay in the builder's memory, so a "big-endian" file
holds little-endian words. `NifConsoleFieldLayout` names them and `NifValueConverter` obeys it. Swapping one of them
gives no error, only a wrong value.

- **Raw, in the PC's byte order.** The Property of `bhkWorldObjectCInfo` (the three words at +16 of every body and
  phantom: 0, 0, 0x80000000; 44,944 rigid bodies and 207 phantoms, none otherwise; ⚠ the same type in a SHAPE is
  big-endian: the convex vertices and lists of Skyrim and New Vegas), `bhkSimpleShapePhantom.Transform` (207),
  `bhkNiTriStripsShape.Grow By` (75), the first radius and scale of `bhkPackedNiTriStripsShape` (all 13,097 of New
  Vegas and Fallout 3, the collision of most walls and floors), and of Skyrim's `bhkCompressedMeshShape` the user data,
  the first radius, the unknown float and the first scale. ⚠ The Radius Copy and Scale Copy after them ARE
  big-endian, and so is the Transform of `bhkTransformShape` and `bhkConvexTransformShape`.
- **Two ushorts stored as one uint.** Skyrim's `FurniturePosition`: Entry Properties comes before Animation Type on the
  console (raw `00 02 00 01`, on the PC `01 00 02 00`: animation type 1, entry points 2). Also Shader Flags 1 and 2, as
  one 64-bit value (`skyrim-original.md`, "Skyrim on Xbox 360").
- **Byte pairs kept.** `BSPartFlag` and, in Skyrim's NiPSysData, `AspectFlags`: both bytes as on the PC.
- ⚠ **A division in a length.** `bhkCMSChunk.Vertices` is `Num Vertices #DIV# 3` long in nif.xml. The tolerant
  evaluator stops before `#DIV#` and answers three times the count, with no error: 6,569 of Skyrim's 6,576 compressed
  mesh data blocks were swapped as 16-bit numbers from the first chunk's vertices on. The converter compiles such a
  length strictly. The evaluator itself is unchanged (its tests pin what it does).
- **Differences that are no defects**: bytes nif.xml calls unused, the user data word, a chunk's welding values
  (51,617 of 3,397,964 edges were computed apart), half-float rounding, and the order of NiDefaultAVObjectPalette's
  objects.

NifConsoleFieldLayoutTests lays each block out by hand for both platforms; the opt-in
NifSkyrimXboxCollisionTwinRetailTests compares every such block of Skyrim's two discs, and
NifNewVegasXboxCollisionTwinRetailTests the packed shapes of New Vegas's Xbox 360 and PC releases.

## Skyrim Xbox 360 packed meshes

Model Tools converts the original Xbox 360 Skyrim mesh data to a little-endian NIF. Explore > Assets uses the same conversion to prepare the preview and the gallery tile. This route recognizes the big-endian 20.2.0.7 header with user version 12 and Bethesda version 83. It follows each shape’s geometry and skin references, then checks the complete packed channel declaration, the shader identifier and the vertex stride.

The September 27 base game’s mesh archive contains 58,339 packed blocks with 15 distinct channel declarations and 16 uses. A 24-byte declaration carries either static normals and colors (shader 0x06E) or bone weights and indices (0x465). Static triangle lists and strips keep their original topology. In skinned geometry the partition footer selects the vertex-buffer mode. A local buffer stores rows in partition order. A global buffer stores one row per shape vertex, and its face indices must belong to the owning partition. Both use the partition’s bone palette. In Global VB mode the packed bitangent components in declarations 0x675 and 0x677 do not reliably agree with the corresponding PC vertex. The converter omits the paired tangent and bitangent arrays on those shapes and reports partial conversion. It retains their normals, UVs, geometry and skinning. This policy covers 11,939 shapes in 2,985 files. Both a partial note and an exact refusal reach Model Tools, GLB export, the Assets preview and the render command.

A declared static UV stream keeps its finite coordinates. In 22 shapes from 19 files, 383 nonfinite components require individual zero replacements, counted in the note. Where a wide static list's UV slot is unused or indeterminate, it remains omitted. Five static position streams and three static normal streams have authored NaN components at exactly the same vertex coordinates as their PC originals. They are preserved in the converted NIF. 86 files (80 of them first-person armor and clothes) hold 102 shapes with vertices that no local partition maps. Nothing draws those, so the Xbox file has no values for them, and what stands after the mapped rows is leftover memory: the Fish:1 shape in `meshes/clutter/deadanimals/deadsalmon02.nif` maps 51 rows of 54. The PC files leave the very same vertices out of their maps; in six of the shapes their own triangle list still names 18 of the vertices, in 12 triangles without area. The converter refused these files until 2026-12-16; it now reads the mapped rows alone and writes the unused vertices as 0.

For a textured control, open `meshes/landscape/mountains/mountaincliff01.nif` from the original Xbox `Skyrim - Meshes.bsa`, with `Skyrim - Textures.bsa` beside it. Its two parts use `MountainSlab02.dds` and `MountainSlab01.dds`. The texture resolver obtains the corresponding version-five Xbox DDX members from the sibling archive. Both are 1024 × 1024 BC1 with eleven mip levels. Their top mip blocks match the October 6 Steam disc textures. The smallest levels differ between editions.
