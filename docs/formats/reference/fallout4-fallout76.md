# Settled: Fallout 4 and Fallout 76

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
These topics are settled: do not re-derive what they record. New settled topics for this area go
here, and CLAUDE.md gets only their name.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## From DO NOT RE-INVESTIGATE

- **Localized strings in record views, Fallout 4 / Fallout 76 / Skyrim** (2026-10-29, `f85904c27`;
  docs/formats/localized-strings-record-views-20261029.md holds the loader classes, counts and open items; Read in the
  2019 Fallout4.exe 1.10.155 with its PDB and verified independently; the Fallout 76 and Skyrim kinds are Inferred from
  it and agree on every value). A localized field reads its table by LOADER CLASS, not by signature: INFO NAM1 reads
  .ILSTRINGS; TESDescription's DESC, BOOK CNAM and QUST CNAM read .DLSTRINGS; every other lstring reads .STRINGS (FULL,
  LSCR DESC, DOOR CNAM/ONAM, QUST NNAM/NAM1, INFO RNAM; TERM DESC too, Inferred). A plugin resolves against its OWN
  tables, never a master's; id 0 is "", an id no table holds shows "LOOKUP FAILED! (.<EXT> 0x<ID8>)". ⛔ Near misses: the
  kind by signature (Fallout 4 359 values move, Fallout 76 593) and a master's tables for an override. BMT:
  LStringFieldKinds and SchemaRecordDecoder (Value the text, RawValue the id, DecodedNode.StringTable the table). ⚠
  Still raw: lstrings in an unsigned array inside a group (quest log entries QUST CNAM, INNR WNAM, Fallout 76 QUST
  PEWR), GMST string settings, non-localized plugins. Bucket B: LocalizedNestedStringRetailTests. Qualified by the
  foundation (2026-11-11, `007a3f02c`, together with the profiles below): both builds, the focused tests and 20
  original-asset cases; not yet checked in the GUI.
- **Fallout 4 / Fallout 76 record profiles** (2026-10-29, `f85904c27`; docs/formats/fallout4-record-profiles-20261029.md
  holds the offsets, addresses, counts and open items; Fallout 4 1.10.155 symbol exe and 1.11.240 Steam exe, read and
  verified independently). The quest, weapon, armor and NPC profiles read Fallout 4's own layouts: QUST DNAM 12 B (u16
  flags +0, u8 priority +2, f32 delay +4, u8 type +8); WEAP DNAM 132 B (ammo +0, speed +4, capacity u16 +52, type +54 by
  the PDB's WEAPON_TYPE names, "Gun (9)", secondary damage +55, weight +59, value +63, base damage u16 +67; the
  Secondary Damage row only for type 9 without ammo); DAMA = (DMGT FormID, u32 value) pairs, 8 B in Fallout 4 and 12 B
  in Fallout 76; ARMO DATA 12 B (value, weight, health) and FNAM u16 rating; NPC_ ACBS 20 B, where template-use flag n
  takes TPTA entry n when nonzero, else TPLT (the profile names the rows a template replaces and resolves nothing).
  Armor shows Male and Female World Model from MOD2 and MOD4 (the foundation's integration correction; ARMA MODL stays a
  reference). BMT: Fallout4ProfileFields and a Fallout 4 / Fallout 76 branch at the top of each profile's Build (no
  other game reaches it). ⚠ Fallout 76 takes Fallout 4's reading only where the stored layout is measured unchanged (the
  three DNAM quests, ARMO DATA/FNAM, ACBS, CRDT) and otherwise shows what is stored (QUST DATA and DAMA as hex, the
  170-byte WEAP DNAM as "Data (stored)"). Bucket B: Fallout4ProfileRetailTests. Qualified by the foundation with the
  localized strings above (2026-11-11, `007a3f02c`); not yet checked in the GUI.
- **Fallout 76 object LOD** (2026-10-29, `88f7cefb9`; docs/formats/fallout76-object-lod-20261029.md holds the layouts,
  counts and open items; data Measured and independently verified; selection Read and Emulated in Fallout 4 1.10.155,
  Inferred for Fallout 76). Blocks are named by their SW cell aligned to the .lod ORIGIN, not cell 0. ⚠ Read a
  Matrix44's 16 floats in FILE order (nif.xml's names are column-major); world = node translation + m[12..14], m[15] the
  REFR scale; resource-ID hashes are CRC-32, initial 0, NO final complement; the selection runs in float32. ⛔ Never pair
  a copy with a REFR by nearest position. BMT: Core/WorldData/ObjectLod, `world lod`, and NifDistantObjectInstances (the
  model reader expands a .bto through retained mesh companions). An expanded block converts to a Blender package
  (`07da73559`: its signed BC5 normals are decoded, never dropped or read as unsigned) and to GLB (`64d224071`: a
  scalar companion keeps its own size in a separate alpha image); no native Assets or world LOD drawing;
  texture-array binding open. Bucket B: ObjectLodRetailTests, NifDistantObjectInstancesRetailTests. Qualified by the
  foundation (2026-11-11): both builds, the focused suites, and one original three-tree block saved each way, then
  reopened and rendered in Blender 5.3 (static saved files, not game shading); not yet checked in the GUI.
- **Fallout 4 BSLightingShader materials** (2026-10-29, `de66dc303`;
  docs/formats/fallout4-bslighting-materials-20261029.md; Fallout4.exe 1.10.155 + PDB, confirmed in 1.11.240, +
  Shaders011.fxp, Read): the renderer resolves through Fallout4MaterialPrecedence; the model reader shares its helpers
  (binding, t, EyeCubeMap). A resolved .bgsm REPLACES the block: its WHOLE texture set (string i to engine slot
  [0,1,7,3,4,2,6,5,8]; ⛔ no per-slot block fallback; empty _s = White, empty cube = EyeCubeMap.dds), opacity, specular
  switch, env (byte 57), decal, Double_Sided (⛔ never OR). Alpha: discard a < t, t = f32(f32(ref x 0x3B808081) +
  0x3B80802C), plus 0x3B808081 at ref 4, whatever the stored function, with or without a .bgsm; the D3D12 decoder
  compares GEQUAL against float t, the submesh keeps the byte form (GREATER against the largest discarded byte). ⚠ A
  back face negates only the decoded z (B is NOT flipped). The light is fo4_lighting.hlsli under texture-state bit 23;
  approximated: forward, the sun only, BMT's ambient, shadows and emission, firefly bound kept (SA-1 to SA-20). Model
  tile rule v4 and decoded mesh cache v105: stored tiles and meshes rebuild. Qualified by the foundation (2026-11-11):
  both builds, 372 of 374 focused cases passed (two unrelated Starfield cases skipped), five original Fallout 4 and
  three WARP cases, two 1920 px native CLI captures (metal highlights, a darker roof); no game-frame, export or GUI
  equivalence; the census not rerun; not yet checked in the GUI.
  Default textures (2026-11-11, FO4-DEFAULT-DIFFUSE; 1.10.155 and 1.11, verified independently, settled in part; the
  format document's R12 to R18, SA-4 and O-3). An empty slot 0 binds DefaultTexture_DiffuseMap: 1 x 1, 1 mip, DXGI 28
  R8G8B8A8_UNORM, NOT sRGB, stored 0xffff0080 (memory 80 00 FF FF), sampled (0.501961, 0, 1, 1), a violet; abSRGB = 1
  picks it, not the slot number (slots 0 and 3), on the .bgsm route and (SA-18, Inferred link) the block route. ⚠
  DFPrePass PS 0x3 takes it undecoded while real diffuse files are sRGB-decoded: carry linear (0.501961, 0, 1), or bytes
  (188, 0, 255) beside sRGB textures uploaded as UNORM and never decoded. ⛔ Never the BGRA reading (1, 0, 0.502): the
  NormalMap control refutes it. ⚠ The raw value occurs 7 times in the 1.10 code; only its store is unique. The 11 shapes
  once counted are the power-armor `*Decal_Blank.BGSM` blanks (Alpha 0.0, blended, Decal; OMOD records and 3 load-screen
  STATs): very likely invisible (two links Inferred). Census (Measured): 226,009 NIFs, 1,180,038 lighting shapes, 56
  with an empty slot 0 (14 .bgsm, 28 empty block string, 14 no texture set); 733 more name a file no archive holds
  (Open). BMT since `ca0876149` (R18) binds the default for an empty resolved slot 0 on every path that resolves the
  Fallout 4 surface. ⚠ Bytes (188, 0, 255) (DefaultDiffusePreviewPixel) on the native, GPU sprite and CPU sprite paths,
  which never decode sRGB; linear (128/255, 0, 1) (DefaultDiffuseLinear) in GLB and model-reader base colors: never
  swap them. ⚠ A slot naming a file that fails to load is NOT empty (UsesDefaultDiffuse is false): it keeps BMT's
  missing-texture fallback (white on the native path). The blanks keep their Alpha 0.0 (a blended draw's alpha is
  texel x material alpha), so BMT draws them at alpha 0. Fallout 4 model tiles rebuild once
  (fallout4-default-diffuse/v1); the decoded mesh cache keeps its version. The integrator's native church capture is
  byte-identical before and after: no visual benefit claimed.
- **Fallout 4 HDR image space** (2026-10-29, `575b80b96`; docs/formats/fallout4-hdr-imagespace-20261029.md): a Fallout 4
  night is NOT dark in its light inputs; eye adaptation lights it. ⚠ The exposure clamps to HDR[5] (AutoExposureMin)
  FIRST, then HDR[4] (AutoExposureMax), though HDR[4] is named TARGET_LUMINANCE_MIN (14 IMGS invert them); luma is a box
  mean, not a log average; k = 1 - powf(1 - 0.01 speed, 30 dt), no minimum step. ⚠ fDaytimeColorExtension is a
  GameSetting: Fallout4.esm authors 2.0 (exe 0.5; the override is Inferred); BMT reads it through RecordParser's schema
  bridge, which keeps Fallout 4's typed GMSTs (without the GMST, 0.5 h). BMT: GpuTonemapMode.EngineFallout4,
  Fallout4ImageSpaceReference; expected to draw the emulated R2 (night E 4.5, wall 8,12,15; R1 keeps the sky raw);
  HDR[7] 0 drawn as 1 (SA-10). No bloom, color table (LUT) or fade is DRAWN yet. Since `8ceb7e939` (FO4-BLOOM-LUT,
  slices S1 and S2) the pieces exist and change no picture: the CPU reference of the game's bloom chain and
  color-table stage (Fallout4BloomReference, Fallout4ColorLookupTable with the game's acceptance test and identity,
  the library and the upload planner), and four named table slots with weights in GpuTonemapSettings.Fallout4Luts,
  filled by WeatherImageSpaceEvaluator in the game's order and never renormalized. The draw, bloom on and the GUI
  and command-line wiring are slice S3 (open). ⛔ A named table that no archive holds, or that the loader refuses, draws
  as the identity in the game with its slot's weight, silently (RD-1; Read in 1.10.155 and in the shipped executable):
  on retail data six names are held by no archive, and seven add-on interiors (DLC03Nucleus, DLC06VaultWorkshop, five
  Nuka-World cells) reach one (Measured once). Bucket B: Fallout4NightImageSpaceRetailTests. Qualified by the foundation
  (2026-11-11) with the focused cases (Fallout4ImageSpaceReferenceTests) and the five original Fallout 4 cases; not yet
  checked in the GUI.
  Second read and RD-1 (2026-11-11 and 2026-11-12, FO4-IMGSPACE2 and its follow-up; 1.10.155 and the shipped exe, each
  verified independently, settled in part; section 8 of the format document holds the addresses, tables and open items
  O-12 to O-19). Bloom (Read): a 4x4 box of the linear scene into RT 0x46 (ceil(W/4)), a per-channel bright pass max(D -
  HDR[2], 0) x HDR[3] with a 15-tap vertical Gaussian (sigma 3.5) into RT 0x44, 15 horizontal taps into RT 0x45
  (floor(W/4); all R11G11B10_FLOAT), ADDED to the scene with weight 1 before the exposure and the curve. ⛔ HDR[1]
  BLOOM_BLUR_RADIUS scales nothing in the bloom (the radius is the constant 7; HDR[1] is the curve's E), and HDR[3] is
  no composite weight. Color table (Read): its own pass (effect 0x0F, every world frame) after the tonemap, tint and
  fade; it reads the R11G11B10_FLOAT tonemap target, encodes g = c^(1/2.2) without a saturate, samples uvw = g x 15/16 +
  1/32 in up to four 16^3 volumes (from a 256 x 16 RGB24 strip: u = x mod 16 red, v = y green, w = x div 16 blue;
  linear, clamp) and sums them with their raw weights (the weather's w_A T and w_B T, the outgoing weather's (1 - T) w_A
  and (1 - T) w_B; a cell or room image space one slot of weight 1; an empty name the identity); no gamma follows. ⚠ A
  room transition (smoothstep over 3.0 s) blends the base data old to new but the tables REVERSED (old t, new 1 - t,
  then the new alone); a still shows the destination. Gamma is the literal 1/2.2: no setting, no INI key. ⛔ An interior
  without XCIM or a room image space takes 0x167 DefaultImageSpace, never 0x160 DefaultImageSpaceInterior (1,014 live
  interiors; Read in both executables); BMT already draws 0x167's values there and draws no room image space.
- **Fallout 4 precombined geometry** (`f97edbbcd`; docs/formats/fallout4-precombined-geometry-20261029.md; Fallout4.exe
  1.10.155, verified). A REFR its cell's XCRI lists draws no 3D (not an ACHR or item base); each mesh key draws
  PreCombined\<cell>_<key>_OC.NIF (a cell a DLC plugin defines names its plugin's folder), whose Data Size 0 shapes take
  vertices from <plugin> - Geometry.csg by (Ba2PathHash(stem), INFLATED-stream offset). XCRI's second count is DWORDS,
  not pairs. Instance = s (F p) + t; F's nine file floats are column-vector rows (row-vector M[r][c] = f[3c + r]);
  Fallout 76's Matrix44 file order is row-vector rows: never share the readers. Since `69df4ce08`, as the engine does,
  a listed reference hides whether or not its key's NIF exists, and an absent _OC.NIF draws nothing. BMT's guards: no
  reference hides without a mounted .csg (view and capture publish the art before any bake); ⚠ a key whose NIF
  resolves in no mount keeps its references drawing (and a cell that draws no key then draws all of its listed
  references) unless it is KNOWN absent: no mount holds it ambiguously or failed its check, the once-per-set names
  snapshot of the unmounted .ba2/.bsa in the mounts' folders is complete (strict enumeration and name tables; every
  mesh name read must survive the tolerant index) and lacks it, and no loose copy is in a mount folder no loose mount
  covers (Linux: segments matched case-insensitively, two matches = unknown). An archive outside the mounts' folders is
  never seen. Each key has a mesh origin the decode subtracts. The
  shape builder bounds every vertex field to its descriptor's stride. `render world` buckets placements by position but
  keeps a selected cell's XCRI-listed references with that cell; an owner outside the selection leaves its references
  drawn one by one. Qualified by the foundation (2026-11-11) with the focused cases (PrecombinedShapeBuilderTests,
  WorldReferenceCombinedCaptureCellsTests, WorldCombinedArtPublicationTests) and the 19 selected original-data cases,
  among them PrecombinedRetailTests, Fallout4CombinedObjectRetailTests, Fallout4CombinedObjectDlcRetailTests and
  BsVertexDataDecoderRetailTests; not yet checked in the GUI. Merged models switch (PERF-P1, `25271ec10`): Settings >
  Performance > Merged models, default on; its key Viewer.Detail.MergedModels (workflows.json) is stored only where the
  value differs from the active preset's, so under Faithful only as off; off draws every listed reference from its own
  model, and a 3D view holding a Fallout 4 world reloads its assets at once (RefreshResidentAssets).
  ⚠ UseCombinedObjects is set before SetCombinedArt: changing it alone never rebakes a baked cell. Presets (PERF-P2,
  `8ceb7e939`; on the card from P3): Merged models is on under Faithful and Performance, off under Quality;
  Viewer.Detail.Preset stores performance or quality (absent = Faithful); GameRead stays true under every preset.
  `render world` draws Faithful unless --detail says otherwise (quality draws the listed references one by one; only
  saved reads workflows.json) and prints a detail receipt line (detail.mergedModels with its value and source, preset or
  changed); the 3D view's window captures carry the same fields, and a build whose Merged models is off logs "Merged
  models off ({preset}); ... unlike render world.". The card's place is provisional (owner choices open); not yet
  checked in the GUI.
  Second read (2026-11-11; Fallout4.exe 1.10.155 and 1.11.240, verified independently, settled in part; section 11 of
  the format document holds the addresses, tables and open items). ⚠ A BSMeshLODTriShape's three sizes are CUMULATIVE:
  level L draws triangles [0, 3 x (prims[0] + ... + prims[L-1])), so level 3 is everything and the NEAREST; L = dist >
  d1 x s ? 1 : dist > d2 x s ? 2 : 3 (dist from the fade node's bound center, s = 1.2^log2(r/256), mesh LOD off forces
  3), chosen per merged shape (a BSMergeInstancedTriShape the same); BSTriShape and BSSubIndexTriShape draw everything.
  ⛔ "(0, 0, n) is far-only" is backwards: those pieces draw only up close; BMT applied R9b and the sibling far rule
  (3,151,539 triangles in 2,995 models) until `753d372bd` (the next topic). d1/d2 are settings x
  fMeshLODFadeScalar: compiled 3500/2000 exterior, 2600/1950 interior, 2844/2048 trees; the presets set the exterior
  pair (Low 4000/1600, Medium 6000/3000, High 8000/4000, Ultra 9999999/9999999). A missing _OC.NIF gets no handle,
  marker or log; zero handles cancel the cell's load; the key list drives load and attach; the references stay hidden
  (the 38 of SA-15 in every case, and their cells are empty with the base game; BMT hides them too since `69df4ce08`;
  in the official Load Order with every archive, 22 of the references listed under absent keys exist in the cell that
  lists them, in 14 exterior cells). A missing model file draws NOTHING; Marker_Error.NIF (an 84-vertex upright disc
  in Fallout 4, Fallout 3, New
  Vegas and Skyrim, never a tombstone) replaces only a file the index holds that loads 0 top-level objects, and by
  default that index takes loose files only under STRINGS\ and MESHES\DEBRIS\. BMT at `0c1ad9c3e` draws no marker.
- **Fallout 4 mesh detail steps** (`753d372bd`, FO4-MESHLOD-1; the rule Read in Fallout4.exe 1.10.155, Steam 1.11.240 in
  part, FO4-PRECOMBINE2; section 11 of docs/formats/fallout4-precombined-geometry-20261029.md holds the addresses). A
  BSMeshLODTriShape's three sizes are CUMULATIVE steps: level L draws the first 3 x (sizes[0] + ... + sizes[L - 1])
  indices; level 3, everything, is the NEAREST. BMT draws level 3 everywhere: per reference
  (NifSubmeshExtractor.ExtractBsTriShape takes the first min(sum, Num Triangles) triangles; a sum of 0 draws nothing;
  on retail data the sum equals Num Triangles on every shape) and in merged models (every instance, every segment).
  ⛔ No far rule, no sibling drop, no copy rule, no far flag: each stood in for the unread rule and dropped detail the
  game draws up close. The model reader keeps every stored triangle and its 'lod' fact says the game draws the sum
  (drawnLevel 3, Read). The game picks L = dist > d1 x s ? 1 : dist > d2 x s ? 2 : 3, s = 1.2^log2(r/256); the presets
  set only the exterior pair (Ultra 9999999, so level 3 outdoors except for tree-class models, which use 2844/2048 and
  are not yet identified), interiors 2600/1950. BMT draws no distance step (a later Performance row). ⚠ The decoded-mesh
  disk cache version moved with it (every game's decoded meshes re-decode once: the version is global), and a Fallout
  4-only model tile marker (fallout4-mesh-lod-level3/v1) makes stored Fallout 4 tiles rebuild once while other games
  keep theirs. `export nif`: the 475 far-only models move from the native GLB writer to the shared neutral writer; the
  2,995 mixed models already used it and now carry the regained pieces. BMT now also draws the exact-duplicate triangles the
  copy rules dropped (161 in 0000E095's merged models, 1,073 per reference in Fallout4 - Meshes.ba2) and every far-only
  merged instance at its near twin's transform (complementary detail of the same model, not a copy), as the game does at
  level 3. Open: the tree-class fade nodes, the shadow and reflection passes' level, the BSMergeInstancedTriShape set
  per level, and whether the game's depth test shows the coplanar exact duplicates, MetalIntCeilingA1x1Mid01's coplanar
  panels and workshop_Res01ModernRubble02B's floor slab flickering (a capture in 0000E095 is owed). Bucket B: MeshLodRetailTests, PrecombinedRetailTests,
  BsVertexDataDecoderRetailTests. Not yet checked in the GUI.
- **Fallout 76 terrain LOD** (`76cdbf5a5`; Appalachia.btd Measured; the game's rule Read in the Fallout 76 runtime image
  on 2026-11-12 by two reads, each verified independently, settled in part:
  TestOutput/re-wave-20261029-newgen/FO76-RT-SCOUT and FO76-CLIPMAP; section 8 of
  docs/formats/fallout76-object-lod-20261029.md holds the addresses, tables and open items): BTD levels are NESTED,
  level l is level 0 every 2^l samples (spacing 32 << l); no terrain LOD mesh or texture ships. ⛔ The .lod quadtree
  draws NO land in Fallout 76: its six root updates pass masks without the land bit 0 (0xE2, 2, 2, 0x22,
  2 + (byte << 5), 0xE2; Fallout 4 passes 0x87 and 0xA7 at the matching sites), so it serves object stand-ins only,
  whose reach fBlockMaximumDistance bounds (the multiplier m Open); neither H1 nor H2 describes the game. The ground is
  BGSLODTerrain's clipmap: five levels of 1,024 texels, a texel every 32 << L units; level L holds BTD level L (the
  level-4 base merged with stored levels 3 down to L), color only for L >= 2, ground cover only for L = 0; each level's
  center snaps to the NEAREST 1 / 2 / 4 / 8 / 32 cells. The drawn level is ring membership with a hard switch and level
  0 drawn whole, so the same clipmap draws the loaded cells' ground (that no other land renderer exists is Open): for a
  camera at the center of cell (0,0) the level edges lie 16,384 / 34,816 / 63,488 / 120,832 units out along +x and the
  end at 268,288 (Emulated; the edges move with the snap; by the investigator's derivation the end lies 48 to 80 cells
  out along an axis). ⚠ Only the +x and +y outermost patches of a level sample level L + 1; never a symmetric ring.
  Tessellation follows the projected error at a fixed 960 x 540; which setting is its threshold is NOT SETTLED.
  BGSLODTerrain reads none of the block, tree and split distance settings (the role of fDistantLODFadeRadiusInner and
  Outer is Open). ⚠ The .lod origin (-190, -221) is not the BTD's; its five fields are (-190, -221, 512, 4, 32), and the
  clipmap's coarsest snap step is max(16, the fifth) cells (32 here). ⚠ TERRAIN FILE ORIGIN: cell c's first level-0
  sample is res/2 + 128c (12,864 + 128c in Appalachia), Read at three sites (0x073A245, 0x0735C2D, 0x074F350), never
  128 (c - CellMin): the gap res/2 + 128 CellMin is 64 samples (2,048 units) in Appalachia (201 cells a side) and 0 in
  EXM1PittWorldspace (50). The control for any origin is the file's own per-cell (min, max), the exact range of the
  cell's in-file 129 x 129 samples (Measured): level-4 base, 0 of 40,401 cells outside against 35,601 under
  128 (c - CellMin); level 0 on 406 cells, 0 against 370; 241 placed plants, median 5.6 units off the ground against
  525.1 (the survey's own reader). ⛔ BMT mapped a cell at 128 (c - CellMin), half a cell off on both axes for the near
  and the far ground (heights, texture layers and sets, ground cover, colors), until `2feedf974` (FO76-BTD-ORIGIN):
  since then BtdFile.CellOriginSampleX/Y give res/2 + 128c and every per-cell accessor reads in sample space; the
  per-cell range table is indexed by cell and never moves; a Fallout 76 file whose resolution is not a multiple of 128
  is refused (BMT's refusal, not a game rule). Outside the file every read is 0 (the game's zero fill of a request, Read
  by the investigator only; whether the game draws that area is not read): BMT draws the outer half of Appalachia's east
  and north border cells flat at -700, a wall up to about 35,000 units where the border is high. A quadrant past the map
  (index 2 x cells, 402 in Appalachia) has no texture-set entry (16 bytes 0xFF, no ground-cover mask bits): BMT's
  choice, not read. Starfield keeps 128 (c - CellMin) (Starfield.exe not read; its tables fit it). Bucket B:
  BtdCellOriginRetailTests (Appalachia and the Pitt); at `2feedf974` it and the repinned TerrainLodRetailTests passed 31
  of 31 cases, and Fallout76LazyTerrainLayerTests on the original SeventySix.esm 2 of 2 (the integrator's record,
  docs/complexity/sf-terrain-20261112.json); no picture of the moved ground was compared. ⛔ BMT, uncorrected at
  `2feedf974`, STILL draws the quadtree patches of `76cdbf5a5` and `4fe01788f` (TerrainLodSelection: Fallout 4's split
  at 0.75 x the node half-diagonal, float32, strict, loading within 161,232; TerrainLodPatchKey.BtdLevelForNode: node L
  draws BTD level log2(L) - 1, H2), which are not the game's method: owed to a later package. BMT's own, not the game's:
  patch borders snap to the level-4 line; a cell folds to MinHeight - 2,048 only when admitted with its near
  mesh, else draws unfolded; the fold's SW and NE corner cells take the SW-NE diagonal. BMT: Core/WorldData/TerrainLod,
  `world lod --terrain`. Bucket B: TerrainLodRetailTests. Package B (`4fe01788f`): the 3D world view draws it
  (TerrainLodRenderer12), in perspective live frames and GUI captures only, never in shadows, the water mirror,
  projection modes, the 3D export or the 2D map. ⚠ Until a planned patch uploads, last frame's patches over its area
  stay drawn (TerrainLodDrawnSet), and the capture gate waits on TerrainLodPatchesPending. ⚠ The near terrain's exit
  margin skips a cell only where the lane draws it that frame (a per-call predicate, null elsewhere). The fold is the
  vertex shader's TERRAIN_LOD_FOLD variant, strict on both axes; the plain variant is unchanged. Provisional, not
  owner-approved, not the game's: the near land textures at the patch's level; in BMT distant water, vertex colors, the
  fade between levels and shadows stay OPEN (the game: no fade, a hard switch; the BTD color an overlay tint; far water
  Open).
- **Fallout 76 material swaps** (`973031435`; BMT's code Read; the suffix list is fo76utils'
  (c52da18cbe0b7529673bb1c373a89ee5efa37260, src/rndrbase.cpp:212-253), Inferred for the game (fo76utils, not
  Fallout76.exe, which is not read); the integrator's record
  docs/complexity/fo76-material-swap-callable-cost-20261113.json). An MSWP holds BNAM (original material) then SNAM
  (replacement) pairs, both read as paths below `materials\` (MaterialSwapRecord.NormalizeMaterialPath). A placement
  takes its REFR's XMSP (read only as a 4-byte MSWP FormID), else its base object's MODS (in Fallout 4, 76 and Starfield
  a bare MSWP FormID: RecordCollection.BaseMaterialSwapFormIds); a present XMSP always wins, a zero one included
  (WorldRenderCache, shared by the 3D world view and `render world`). Only placed references take swaps
  (ReferenceMeshDecoder12 is the one caller that passes them): Model Tools, Assets and `render model` draw a NIF's own
  materials. A BNAM with a star expands its FIRST star into 13 concrete keys
  (TerrainTextureRecordHandler.AddMaterialSwapPair): the empty suffix, 01, 01decal, 02, _2sided, _8bit, alpha,
  alpha_2sided, _decal, decal, decal_8bit, noalpha, wet; the SNAM's first star takes the same suffix, and a SNAM without
  a star is the target of all 13. Later stars stay literal, a star in a SNAM whose BNAM has none stays literal, and a
  later pair overwrites an earlier concrete key in either order (MaterialSwapTests). ⛔ No generic glob:
  temp_groundtexture0103.bgsm and the starred key itself are not keys. ⚠ BMT does not check that an expanded original
  exists in the archives (fo76utils does), so an unavailable original may still select an available target (the record's
  limit). A Fallout 76 (BS 155) shape whose original material is a .bgsm or .bgem and whose swapped material resolves to
  nothing (missing, unparseable or an ambiguous selected source) keeps its ORIGINAL material whole: path, textures,
  alpha, two-sided, specular, emission and glow (NifGeometryExtractor; Fallout76MaterialSwapFallbackTests cover .bgsm
  only, the .bgem case is the code's); a read that throws, or a cancellation, still propagates, and an original that
  also resolves to nothing stays an unresolved material. Retail (the integrator's, in SeventySix.esm): CELL 002635CE's
  REFR 00791944, base STAT 001A9777 (ECliffGrass_Str01), has no XMSP; the base's MODS 0017F1AB (LAND_ForestGrass01) maps
  TEMP_GroundTexture01*.bgsm to ForestGrass01*.BGSM, and the island STAT 001A976D uses the same MSWP. ecliffgrassstr01's
  NIF names TEMP_GroundTexture01 at geometry 10 / shader 11, whose shipped 512 px BC3 texture is purple, and the
  exact-only lookup before `973031435` missed the pair (MSWP 002568AD, the MODS of STAT 001A9785 that the first
  identification named, holds the same pair and is the parser tests' source). In the integrator's one-cell
  `render world` capture of Appalachia (-16, -64) at `973031435` the output lists ForestGrass01.bgsm and its diffuse,
  normal and specular DDS read from the original install, and no TEMP_GroundTexture01 read: BMT's selection, not the
  game's activation; not the game's look, not checked in the GUI or in exports. Fallout 4: the expansion has no game
  gate, so a Fallout 4 pair with a star expands too (before, it was stored with its star, so it matched only a material
  path holding that star: Inferred; no Fallout 4 pair with a star was looked for, and no test covers Fallout 4); the
  missing-target fallback is BS 155 only, so Fallout 4 and Starfield keep their earlier behavior there. Skyrim and the
  earlier games have no MSWP.
