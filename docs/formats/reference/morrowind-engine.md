# Settled: Morrowind engine rules

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
These topics are settled: do not re-derive what they record. New settled topics for this area go
here, and CLAUDE.md gets only their name.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## From DO NOT RE-INVESTIGATE

- **Morrowind fixed-function rules** (2026-10-28, `96a527a4e`; docs/formats/morrowind-fixed-function-20261028.md;
  Morrowind.exe Steam 2026-6-15, plain x86 PE, base 0x400000, read by an investigator and an independent verifier):
  SPECULAR is never on for a NIF (SetState 0x6b82a0 reads only the static default NiSpecularProperty [0x7de3d8], Flags
  0). NiZBufferProperty: ZWRITEENABLE = Flags bit 1, ZFUNC = bit 0 ? the function : ALWAYS, ZENABLE never from a
  property; 4.0.0.2 stores no function, the creator 0x6e76c0 sets TestFunc 3 = LESSEQUAL (map 0x6b7d70); retail Flags 1
  on 1,069 blocks and 3 on 307 (⛔ not 1,070: a raw scan read particle payload in bloodsplat3.nif as a property).
  NiVertexColorProperty (Vertex Mode, Lighting Mode) through the apply 0x6bb200: (0, 1) ignores vertex colors, (1, 0)
  draws them unlit, (2, 1) ambient + diffuse lit; retail (0, 1) x 553, (1, 0) x 1. ⚠ A shape without its own property
  keeps BMT's draw: 0x417880 attaches 'worldRoot vertexColorProperty' (2, 1) and 'worldObjectRoot zBufferProperty'
  (Flags 3) above placed references (the designer's read, not verified: Inferred). Textures: ResolveFile 0x47a960 swaps
  ONLY .tga/.bmp to .dds, tried first, then as stored (ModelDocument; the legacy resolvers keep their any-extension
  rule, owner call 7.4, except that NifGpuTextureResolver, in every game, also takes a .tga/.bmp name's .dds spelling
  first and, only when none exists, decodes the stored TGA or BMP in one read, as the Construction Set discs' 2,158
  .tga and 1,752 .bmp in Data Files\Textures need: CS-TGA-TEXTURES, 2026-11-29; their smaller mip levels are BMT's
  box filter, the engine's unread): 4,367 of 4,420 retail names resolve; archives Morrowind.bsa then [Archives] 0,
  1 ... searched from the LAST HIT (0x4936a0), so 53 byte-different duplicate names depend on lookup history (BMT
  keeps its file-name order, owner call 7.3). Every collision root is SetAppCulled at attach (0x4f16cc) and no code
  culls an AvoidNode (K8-5c): NifSceneGraphWalker walks an AvoidNode as a node, but every shape beneath a
  RootCollisionNode stays out, so in_lava_1024's AvoidNode26 (under RootCollisionNode25) draws nothing. Text keys: 150
  groups (0x78a970), kinds
  (0x78b0a8), names table[kind + 8 key] (0x78abc8) and each group's OWN key list (0x78b300; the design review's and the
  stager's read, not in the verifier's verdict); frames ROUND(float32(time x 15)) (the product stored to a float before
  its fistp, 0x4c34a6), half to even (x87 control word Assumed); typed as bmt.nif.tes3-text-keys rows with every note
  (parts past 1,024 notes or the row budget; a model whose notes pass ModelDocument.MaximumNativeStates or one payload's
  characters is refused; a bad-note quotation stops at 256 characters), no playback (.kf not read; the 668 retail bad
  notes are head models' Talk/Blink). The vertex-color rows, the specular rule and the .dds-first order rest on PARTIAL
  verdicts' confirmed parts. BMT: NifTes3FixedFunctionPolicy in the world extractor and the standalone
  NifExportExtractor scene (Model Tools > Viewer, the Assets preview, `render model`), NifModelMaterialReader and
  NifModelTextureSource (ModelDocument), Tes3AnimationGroups, NifModelTes3TextKeys; decoded mesh cache v104. The
  standalone scene now also keeps the world extractor's NiUVController scroll in every game (NifUvScrollResolver:
  endpoint slopes, not the stored tangent handles). Open: the passive-decor clip (K8-6b), 0x6bb6c0, the lookup history,
  the AvoidNode look (O-7). Qualified by the foundation (2026-10-29): 18 hierarchy and 4 original UV cases beside 343
  synthetic and 29 original ones retained, and the `render model --time` lava and oil captures; general curve and
  original-game parity and O-7's coplanarity are open; not yet checked in the GUI.
- **Morrowind actors drawn from their body parts** (2026-11-16, `ec56ade1d`; MW-ACTORS-READS A and B, Morrowind.exe
  Steam 2026-6-15, each read repeated by an independent reader; the Xbox executable is not read). The skeleton is the
  plan's x file, else its plain file (the x file first is OURS), at its stored pose. A part hangs under the PARENT of
  its slot node with the node's stored translation and rotation, never its scale; Weapon Bone and Shield Bone carry
  their parts themselves, with identity. A rigid part is placed by one rule (Read: the MW-ACTORS-LEFT re-read of
  Morrowind.exe Steam 2026-6-15, checked by a second reader,
  TestOutput/matrix-plan-20261116/MW-ACTORS-LEFT/reread/READ.md and reread-verify/VERIFY.md; `f94b666a7`), in rows with
  S the shape's own stored transform, K the part file's nodes between the shape and its root, N the slot node's stored
  translation and rotation, P the parent bone's world and D = diag(-1, 1, 1): a NiNode root, right or unsided, S x K x N
  x P (the root's own translation, rotation and scale dropped); a NiNode root on the left, S x K x D x N x P; a mesh
  root, right or unsided, S x N x P; a mesh root on the left, S x D x N x P. The model cache entry builder 0x4ed6c0
  keeps a first top-level NiNode not named "Bip01" (any case) as the model and drops every other top-level object;
  otherwise it makes a NEW NiNode at the identity and puts the top-level nodes or geometry into it without touching
  their transforms (a NiNode named "Bip01" is wrapped alone and keeps its own transform), so a mesh root keeps S below
  the wrapper. The per-use loader 0x4ef8d0 resets the root it hands out to scale 1, identity and zero, and the part
  attach 0x473ea0 writes N on that root and attaches it under P. On the left the mirror node is built from the cached
  model, so the mirror sits between S x K and N for both kinds of root. `ec56ade1d` dropped N for a mesh root on a right
  or unsided slot, which hung those pieces at the bone joint in the bone's axes (braynas hlervu's neck, groin, right
  forearm, upper arm and upper leg; lord cluttermonkey's neck, groin, right forearm, knee, ankle and pauldron). Measured
  on Morrowind.bsa's meshes\a\, b\ and c\ (TestOutput/matrix-plan-20261116/MW-ACTORS-LEFT/measure/root-census.out): 270
  of the 1,370 part NIFs are mesh-rooted (27, 154, 89), 90 of them with a transform of their own; no NiNode root of the
  1,100 has a scale other than 1, and the 194 whose first root is a NiNode named Bip01 all hold skinned geometry
  (package-logs/check.out and roots.out); Tribunal's and Bloodmoon's archives are not counted. BMT tests the root's type
  only; every part NIF there has one top-level object, so the name test is not exercised. On these files S x N x P and N
  x S x P land within about a unit of each other; only "S replaced" is excluded by them (12.66 off on b_n_dark
  elf_m_upper leg against 2.43): the order rests on the program. A NiAVObject is stored translation, rotation (the rows
  of R in v' = R v), scale, then velocity (Read). OPEN: the root scale of a NiNode root on a LEFT slot (the mirror node
  copies the cached model's root scale; BMT keeps the stored scale), moot for Morrowind.bsa's parts (no scale other than
  1). On a left node (side 1) a rigid part is mirrored, world = parent x N x diag(-1, 1, 1), its translation not
  mirrored; Shield Bone is a right-side node, so a shield is never mirrored. The mirrored part's winding is reversed by
  BMT (OURS: the program's stencil setting on the mirror node is not read). A part NIF that holds a skinned geometry
  gives its slot only the skinned shapes found under its "Bip01" object, by the name "Tri " + Right/Left/nothing (the
  slot node's side) + the BODY part's name, then the same with " 0", " 1", ... up to the first missing number, each
  searched depth first with the children from the last to the first; an unskinned shape found by name is not drawn.
  Every skinned shape of the shipped meshes\a\, b\ and c\ NIFs hangs under "Bip01" (measured, 1,033 of 1,033). A skinned
  part NIF WITHOUT a "Bip01" object is drawn whole, on its own bones, under the slot node's parent, its root
  counter-scaled (the read; none shipped). A NIF without skinned geometry is drawn whole. The NPC skeleton's own
  geometry is never drawn; a creature hides only its "Tri Shadow" and "Tri Bip" shapes. The race scale enters at the
  skeleton root as diag(W, W, H) (W the RADT weight, H the height of the actor's sex); skinned parts are skinned once
  from the scaled bones, rigid parts inherit it; creatures get none. Skinned vertices of Morrowind actor scenes blend
  linearly (BethesdaViewerSkinPose12.UsesLinearSkinning); raw-NIF previews of Morrowind files carry game Unknown and
  keep their existing blend (a known gap). A creature loads its x file (`X<stem>.NIF`)
  as an NPC does (read twice; BMT since MW-XBOX-ACTORS): both vtables hold the load 0x4f0400, which asks the x test
  0x4f0790, and when it says yes loads `Meshes\X<stem>.NIF` with no way back to the plain file, else the plain file. The
  test is 0x47d640: the plain NIF is there and `X<stem>.KF` is too; with Morrowind.ini [General] SkipKFExtraction set
  (0x7c93cc, 0 by default) only the KF is asked, and without it a missing or old KF is extracted from the plain NIF
  first (0x47d0c0). Measured (TestOutput/matrix-plan-20261116/MW-XBOX-ACTORS/oracle): of the Steam masters' 89 creature
  models 87 have both files and draw the same shapes at the same stored pose (largest vertex distance 0), golden
  saint.nif and liche.nif only the plain one; the Xbox archives hold only the x file (50 of 51 models in 2002, 83 of 86
  on Game of the Year), so until then the app refused 257 of 260 and 387 of 396 creatures there. The Xbox models'
  "Tri Shadow" shapes lost their names, so the name rule cannot find them, but all 249 nameless shapes of its 86 creature
  models (Game of the Year) carry the hidden flag, which the reader honors: 80 of the 86 draw the PC model's list of
  shapes, name for name, and the other six differ by the art (merged bear claws and wolf bodies). Built and drawn in the Actors tab on the committed build's program (UI Automation look
  TestOutput/evidence-20261116/looks/out/17-mw-actors-npc-v4; the same five on trial build 30t, -v1): braynas hlervu,
  farusea salas, lord cluttermonkey, ughash gro-batul and ordinator wander, each scene ready (26 to 51 parts). Seen by
  our scripted looks; whether each piece sits on its limb is not judged by them, and the owner has not looked.
- **Morrowind text is Windows-1252** (2026-11-17, `1aba20c38`; measured on the stored bytes, not read in Morrowind.exe):
  every string of a TES3 plugin's records, ids included, decodes through `EsmStringUtils.DecodeGameText` (Windows-1252,
  every byte one character, the five undefined bytes 0x81, 0x8D, 0x8F, 0x90 and 0x9D to the C1 control of the same
  value): the TES3 cursor (`Tes3Cursor`, trailing whitespace still trimmed), the script source
  (`Tes3SubrecordDecoder.DecodeScriptSource`, untrimmed), the Records tab's tree (`SchemaRecordDecoder.Decode(...,
  tes3Text: true)`, passed by `Tes3RecordParser` only; it also reads the schema's BOOK TEXT, declared a localized
  string, as its text, and ends a fixed-width field at its first NUL, as the cursor does: 196 such fields of
  Morrowind.esm hold stale bytes after it), the TES3 header (`EsmLoadOrderResolver`), a PC Morrowind archive's entry
  names (`MorrowindBsaParser`), the record id `export scripts` checks (`Tes3ScriptSource`, the cursor's rule), and, as
  before, `Tes3InfoDetailReader` and `Tes3RecordDataReader`. Before `1aba20c38` the others decoded ASCII and read '?'
  for every byte above 0x7F. The field table (`Tes3SubrecordDecoder`) also reads an INFO's NAME, its response, as text
  whatever its bytes: before, one with a byte above 0x7E or a line break showed as hex, and one of 4 bytes or fewer as
  numbers. Left outside: `MorrowindWeatherIni` reads Morrowind.ini as UTF-8 (`File.ReadAllText`), `Tes3SubrecordUtils`
  reads the four-byte signatures as ASCII, and `Tes3BsaHash` folds a character by its low byte, so a path with a byte
  0x80 to 0x9F (above U+00FF once decoded) names no nameless Xbox entry (none in the corpus). Measured 2026-11-17
  (TestOutput/matrix-plan-20261116/MW-TEXT-ENCODING/measure/out-census2.txt): string subrecords holding such a byte,
  Morrowind.esm 130 (BOOK TEXT 122, INFO NAME 1, NAME 3, FNAM 3, SCPT SCTX 1), Tribunal.esm 10 (BOOK 6, INFO NAME 2,
  INFO BNAM 1, SCTX 1), Bloodmoon.esm 43 (BOOK 2, INFO NAME 40, SCTX 1), the 2002 Xbox master 130 as Steam, the GOTY
  Xbox master 176 (BOOK 124, INFO NAME 43, NAME 3, FNAM 3, SCTX 3); bytes 0x93 and 0x94 (curly quotes, thousands), 0x92,
  0xAD, 0xE9, 0xEF, 0xFA, 0x85, all defined; no undefined byte and no trailing 0xA0 in any string; the Xbox masters
  store the same bytes (129 of 130 high-byte strings byte-identical between Steam and the 2002 master, 130 of 130 with
  GOTY). No cell, region, path, class, faction, rank, description, GMST string, script variable or topic name holds one.
  The id rule: an id decodes as Windows-1252 on every route, so a key and a reference read by different readers are the
  same string; ids compare `OrdinalIgnoreCase` as before, which folds non-ASCII letters too, while the game folds ASCII
  letters only (MW-CHOICE-LINKS): no pair of ids on the masters differs only in a non-ASCII letter's case, so the
  folding was not changed. Three ids hold a high byte (SPEL "wulfharth’s cups" with 0x92, NPC_ "yatúr gro-shak" and
  "atúlg gro-largúm" with 0xFA), and no subrecord of the five masters refers to any of them. A non-Western release may
  store another code page; none is in the corpus. Tests: Tes3TextEncodingTests (default suite) and the opt-in
  Tes3TextEncodingRetailTests. Seen in the app window on November 20, 2026 by a UI Automation look
  (TestOutput/evidence-20261116/looks/out/35-record-views-mw-encoding-b40r): the titles "Wulfharth’s Cups" (U+2019) and
  "Yatúr gro-Shak" (U+00FA), read by code point.
- **Morrowind cells merge by grid and name** (2026-11-30, MW-MERGED-CELLS; measured on the stored bytes, not read in
  Morrowind.exe): a load order folds a later plugin's CELL into the earlier one's when an exterior cell has the same
  grid (DATA x, y) or an interior the same NAME (ignoring case, as BMT compares TES3 ids). The Steam Morrowind.esm,
  Tribunal.esm and Bloodmoon.esm hold 1,404 + 18 + 173 exterior and 1,134 + 103 + 103 interior CELL records and fold
  to 1,559 grids and 1,328 names, exactly the GOTY Xbox master's sets
  (TestOutput/matrix-plan-20261116/MW-MERGED-CELLS/tools/measure_cells.out.txt). Before, each plugin's cells kept
  their load-stamped FormIDs and the FormID-keyed merge listed 1,595 exterior cells and 1,340 interiors (look 109, D1);
  the 3D view, one cell a grid, already counted 1,559. BMT: `Tes3CellMerge` in `RecordCollection.MergeWith`, for two
  TES3 collections only. The later file is the higher load stamp (a synthetic FormID's high byte), so Explore > Maps
  (the Load Order merged over the opened file) and the Records and Dialogue tabs (under it) fold alike; the folded
  cell keeps the earliest file's FormID (a door that led to a later file's copy is pointed at it) and takes
  `MergeCellPair`'s rule. Each header field the later file stores wins (Ours: the 33 cells more than one master holds
  have the same NAME, flags, region and water in every master, so the masters cannot tell later-wins from
  earlier-wins). Every CELL stores NAME and DATA, so the later file's name and flags win even where its NAME is empty:
  an exterior then reads as its "[x,y]" id and leaves its town's marker and Cell links (OpenMW 0.51's
  `Store<ESM::Cell>::load` replaces both too). Both files' references stay (no TES3 reference FormID is shared): in
  those 33 cells no later reference names a master's reference by its FRMR high byte and none carries DELE, so the
  union equals the FRMR rule; it differs from the GOTY master in one cell, "Dagoth Ur, Facility Cavern" (239 against
  238: each expansion adds a teleport_enabler, GOTY holds one). The earlier LAND stays unless the later file has its
  own (neither expansion has a LAND at a shared grid). The synthesized location markers are derived again from the
  merged cells (`Tes3LocationMarkers`): 95 names, where the three plugins' own markers were 100. Open: FRMR master
  indices, MVRF/CNDT moved references and DELE on a reference or a CELL are not read, and both files' references
  stay, so a plugin that moves, changes or deletes a master's reference now shows it twice in the 3D view and in its
  cell's object list (at its old and its new place, or not deleted), where the 3D view, one cell a grid, drew one
  file's copy before (the 2D overview drew every copy before too). The three masters hold none of them. The
  follow-up: keep FRMR on each reference and key references by (content file, index).
  What a reference places is found by id among the 19 record types a cell can hold, and no other (2026-12-15,
  TES3-PLACED-BASES; TestOutput/matrix-plan-20261116/TES3-PLACED-BASES/oracle): ids are unique only within a type, and
  229 ids that Morrowind.esm places are dialogue topics too. Until then the topic, the later record, was the base of
  428 placed creatures, 245 people and 20 weapons there (794 objects on the GOTY Xbox master), and those actors
  counted as plain objects. A placed creature draws its one model in the 3D view (863 of Morrowind.esm, where 435 were
  missing; RenderableReference.DrawsOwnModel) at the product of the record's XSCL and the reference's, as the game
  places it (Morrowind.exe 0x4c6915, 0x4dc920, 0x4f0f88); its loader also rounds a stored scale to two decimals and
  keeps it within 0.5 to 2.0 (0x4f0ea0), which no scale of the masters needs. A placed person is not drawn. Open: an
  expansion's reference to an actor of Morrowind.esm keeps the plain type after the load-order merge (60 creatures and
  4 people of Tribunal, 4 people of Bloodmoon).
- **Morrowind land texture blending** (2026-12-01; Morrowind.exe Steam, SHA-256
  `eac72e1b3524ee0012d080d3c2e2e00e401464e41ee54f9afd6aaaadf2c221f5`, read with REA and Ghidra 12.1.4 by an investigator,
  reconciled by a second reading, and the C# checked against the assembly instruction by instruction by a third,
  independent reader; the pseudocode, assembly and an index are in
  `Multitool.Shared/TestOutput/foundation-tools/morrowind-land-re/`). Each cell is a root with 16 block nodes of 16
  NiTriShapes (0x412bf0), one per 512-unit texture square: 25 vertices (5 x 5 at 128 units, a square-edge vertex
  repeated in each square), 32 triangles from one shared table whose quad (row r, column c) is split south-west to
  north-east when r + c is even (DAT_007caf2c, built at 0x4ca3c0), and UVs `u = c / 4`, `v = r / 4`, so a land
  texture repeats once per square, 16 times a cell, aligned to the square grid. Each square has one
  NiTexturingProperty: its own LTEX as the base map and at most one partner as the decal (map slot 6), weighted by a
  per-vertex alpha of 0, 127 or 255 written into the VCLR colour's alpha byte (0x6ed070). The rule, 0x4cd460: S is the
  square's texture, N, W and NW the textures at P + (0, 512), P + (-512, 0) and P + (-512, 512), P being the square's
  south-west corner + (1, 1) (in the neighbouring land on the north row and west column; for the north-west corner
  square the diagonal land only when the north and west lands both exist, since the exterior pass 0x48e150 hands the
  blend that land only then, and otherwise the point falls outside the land it is looked up in); 0 is the default
  texture, an unavailable sample or a deleted LTEX (record flag 0x20; none in the masters).
  Case A (N, W, NW all 0): no property
  when S is 0, else the partner is the default with v20-v24, v15, v16, v0, v5, v10 = 255 and v17-v19, v1, v6, v11 = 127.
  Otherwise: N != S makes N the partner (v20-v24 = 255, v15-v19 = 127); then W != S makes W the partner when none was
  found (v0, v5, v10, v15, v20 = 255; v1, v6, v11, v16, v21 = 127), adds the west edge when N == W, and leaves the west
  edge hard when N != W (v15 = 0, v20 = 255, v16 = 127, v21 = 255); with W == S and no partner, NW != S makes NW the
  partner of the corner alone (v20 = 255, v21 = v15 = 127, v16 = 0) and ends there; a corner step then rewrites v20,
  v21, v15 and v16 by which of N, W and NW the partner equals (`MorrowindLandTexturing.BlendCorner`). A square never
  blends toward its east or south neighbour: each texture shows a quarter square (128 units) east and south of its own
  square, and transitions are 256 units wide. More than two textures per square is not supported: where N and W differ
  from S and from each other the west edge is a hard seam, and the corner vertex v16 takes 0 or 127 where a bilinear
  table gives a quarter. Cell borders, 0x4cbf10 (after a first pass, 0x4cc490, without neighbours): a north-row or
  west-column square is blended again with its neighbour lands only when its N or NW (W or NW) sample across the
  border is not the default, which changes nothing except at the north-west corner square, left to the north pass
  whenever a north land exists: with a north land whose N and NW samples are the default, the corner keeps case A
  even when its west neighbour is textured. LAND DATA bit 0x04 gates all of it: VTEX is read only under it (0x4cac10,
  at 0x4cad3b) and neither pass runs on a land without it (0x4cc4d9; 0x4cbf10 on entry), so such a land draws the
  default texture with no blend at all and its neighbours read it as the default; with the flag and no VTEX the grid
  stays -1 (the default) and the passes still run. In the Steam masters 86 LANDs have the flag without a VTEX, 39 have
  neither (heights or colours only) and none has a VTEX without the flag (measured on the stored bytes). BMT:
  `MorrowindLandTexturing` (the rule and the border passes; "land exists" is read as the neighbour cell having a LAND:
  heights, colours or the texture flag), the TES3 parser's `VtexTextureFormIds` (256 entries under the flag, all 0
  without a VTEX; null without the flag), `MorrowindLandSquareMesh` (6,400 vertices for the 65 grid,
  index ranges per quadrant), `TerrainTriangleTopology.MorrowindTextureSquares` (`ForGame(Morrowind)`; the vertex
  shader rebuilds positions from a fifth grid root constant, `uSquareQuads`),
  `CellTerrainTextureSet.FromMorrowindSquares`
  (base `1 - alpha`, partner `alpha`, which the shader's weighted sum makes `lerp(base, partner, alpha)`), a diffuse
  scale of 16 repeats a cell, and the 2D map's `WorldMapMorrowindSquareBlitter` (the same alphas across the drawn
  triangle; the single-cell detail view takes the cell's neighbours too, as the engine never draws a cell alone).
  Before, BMT gave each shared grid vertex one texture: squares sat 64 units west and south of nominal,
  with 128-unit transitions, and textures repeated every 1,024 units. Pinned by MorrowindLandTexturingTests,
  MorrowindLandSquareMeshTests, Tes3LandVtexTests and TerrainSurfaceTopologyTests. The draw (read 2026-12-01 in the
  NiDX8 renderer and re-derived by an adversarial second reader; `morrowind-land-re/decal/`): a square with a partner
  draws twice, because the pass builder 0x6b41b0 (no Ghidra function) opens a new pass for every decal map with no caps
  fallback; a base-only square takes the one-pass shortcut 0x6b57b0. Pass 0 is the base with COLOROP and ALPHAOP
  MODULATE(TEXTURE, DIFFUSE) and no blending; pass 1 is the decal with the same ops (0x6b56b0, tables 0x6b90e0, written
  by 0x6c1b00), blended SRCALPHA / INVSRCALPHA by the pass's alpha property (0x6b8480 from 0x6b5640). Lighting is on
  with ambient and diffuse taken from the vertex colour (NiVertexColorProperty source 2 on the world root, 0x418779;
  0x6bb200), so `pixel = Dv.rgb * lerp(base.rgb, decal.rgb, decal.a * vertexAlpha / 255)`, Dv the lit vertex colour,
  fogged alike in both passes (0x6b8a00), no specular. Inferred: that the lit diffuse alpha is the vertex alpha (D3D8's
  COLORVERTEX default; the renderer never writes it for land). The decal's own alpha is 1 throughout the masters: the
  132 land textures they name that exist, and the default `_land_default.dds`, are DXT1 with no transparent texel at any
  mip (the other two named, tx_ma_sandstone02 and tx_lavacrust00, do not exist), so BMT's blend by the vertex alpha
  alone is exact there; a plugin land texture with alpha would differ. BMT's terrain blends stored (gamma-encoded)
  values, as the framebuffer does. Projected-light and projected-shadow texture effects add multiply passes (ZERO /
  SRCCOLOR) that BMT does not draw. Inferred: that a square without a property draws the default texture through an
  ancestor's property. Not modelled: the game's
  streaming state: 0x48e150 passes only neighbours inside the loaded 3 x 3 exterior grid, so a cell on its west column
  or north row keeps its first-pass (or an older) border blend, fading to the default where the neighbour is not loaded,
  until the grid moves; BMT draws every cell with its neighbours loaded. Nor a deleted LTEX: BMT still resolves a VTEX
  index to it, where the engine draws the default (no master deletes one). VHGT and VNML are read only under LAND DATA
  bit 0x01 and VCLR only under 0x02 (0x4caf40); no master stores one without its bit. A LAND without heights keeps the
  template every block is reset to first (0x4cbdf0 from 0x4ca3c0): flat at Z -2048, far under the sea. 104 master LANDs
  have no heights: 98 in Morrowind.esm (17 in the ocean column at grid x 23, most of the rest in rows y -19 to -8) and 6
  in Bloodmoon.esm. BMT follows both bits and draws such a land flat at -2048 (`Tes3LandDraft.Reads`, `DrawnHeights`;
  pinned by Tes3CellWaterTests).
- **Morrowind exterior sea** (2026-12-01; Morrowind.exe Steam, SHA-256
  `eac72e1b3524ee0012d080d3c2e2e00e401464e41ee54f9afd6aaaadf2c221f5`, read with REA and Ghidra 12.1.4 and re-derived by
  an adversarial second reader; `Multitool.Shared/TestOutput/foundation-tools/morrowind-land-re/water/`). The sea is one
  Water Node of flat tiles at local Z 0 (0x51e240; the pixel-shader lake 0x51deb0 shares the node), placed by 0x51ba20
  at the player's cell centre with Z the constant -1.0 (0xbf800000 at 0x51ba5d). Only a loaded interior replaces it
  (0x51ba6f): an interior cell's water level at +0x90, or 0.0 for one that behaves like an exterior (0x4e28b0); a cell
  without the has-water flag 0x02 culls the sea. So in an exterior the sea is at Z -1 and an exterior cell's own water
  height is never read; SetWaterLevel and ModWaterLevel write -1 again there (0x505770 opcodes 0x191 and 0x192). Land
  and sea share one ancestor, worldRoot (zero translation, unit scale, 0x417880): the Water Node is its child, and every
  node between it and a land square (WorldLandscapeRoot, the cell root from 0x4133a0, the block nodes from 0x412bf0) has
  Z translation 0. The frame clears before the world (0x6cc780 with 7, in 0x41c400) and not again before the sea, which
  draws in its own camera Click after the world on the same depth buffer (0x51c550). On the plain path its states are
  depth test LESSEQUAL, no depth write, SRCALPHA / INVSRCALPHA and no bias (0x51d790, 0x6b82a0); its alpha is ini
  [Water] World Alpha (0x421100). Land at exactly Z 0 therefore draws over the sea (given enough depth precision; the
  near plane and depth format were not read): 179 land triangles of the masters lie exactly at 0, 21 of them by the
  Seyda Neen lighthouse in cell (-2, -10), where a sea at 0 tied the land and showed through it. BMT: the TES3 exterior
  worldspace's default water height (`Tes3RecordParser.MorrowindExteriorSeaHeight`); the water catalog gives the
  exterior world that sea (`WorldWaterSelection.SeaHeight`) and every exterior cell reports it, while the 3D view draws
  it once, not per cell (`WorldSpatialIndex` adds no per-cell quad under a sea): as the game's tile lattice
  (`MorrowindSeaLattice`, `MorrowindExteriorSea`, from Morrowind.ini [Water] read as the engine reads it,
  `MorrowindWaterIni`: half tile = 12288 / SurfaceTileCount by integer division, repeats = max(1, half tile /
  (TileTextureDivisor x frame width)), TileTextureDivisor taken as its leading integer, so the shipped ini's 10 and
  "4.75" give 2456-unit tiles and a 1228-unit texture period, anchored at the camera's cell as the game anchors at the
  player's), covering BMT's draw distance (the game covers its loaded 3 x 3 grid: the allowed draw-distance increase),
  with no depth bias; the 3D water still wins an exact tie (GreaterEqual), as the game's later LESSEQUAL pass does. The
  2D map draws the same sea from above (`MapWaterLook`, `MorrowindSeaSurface`): frame 00 at the lattice UV with a fixed
  anchor (cell 0, 0) so the static map does not shift while panning, at World Alpha, lit by the map's hour, wherever the
  drawn ground (`DrawnTerrainSurface`, the native 65 grid on the game's triangles) lies at or below the sea and over
  every grid with no CELL or LAND; no shoreline band, blur or fixed coverage. Pinned by
  Tes3ParsingTests.BuildWorldspaces_SeedsTheEnginesExteriorSeaHeight, MorrowindWaterIniTests, MorrowindSeaLatticeTests,
  MorrowindSeaCatalogTests, MorrowindExteriorSeaTests and WorldSpatialIndex3DTests. Interiors (`water/` section 4): a
  cell's level starts at 0.0 (0x4db500); the loader 0x4bd670 ORs the has-water flag 0x02 into an exterior's or a
  behave-like-exterior cell's flags; Load 0x4dcbb0 reads INTV (an int32, made a float) and WHGT (a float) in file order,
  the later winning, only for an interior without 0x80; a later record without either keeps the earlier level, and a
  later record that makes an interior 0x80 zeroes it. Morrowind.esm stores INTV (193 interiors with the has-water flag),
  Tribunal and Bloodmoon WHGT. BMT follows this (`Tes3CellWater`: the parser reads both in order, keeps a level only on
  an interior, gives a behave-like-exterior interior the has-water flag and 0.0, and the 3D view and water catalog place
  a flooded interior that never stored a level at 0.0; pinned by Tes3CellWaterTests). An exterior keeps its stored flags
  in BMT, where the bit decides nothing. Not modelled: the pixel-shader lake (0x65d6b0) writes depth, swaps the blend
  factors (INVSRCALPHA / SRCALPHA) and draws once with depth bias 3 (0x65dc00); a CELL whose flags do not fit a byte,
  which the loader reports corrupt and makes an interior; the sea's light (BMT's shader keeps its labelled stand-in, the
  lights affecting the Water Node not read); SurfaceTexture and SurfaceFrameCount (BMT loads water00 to water31);
  Vivec's canal water, a NIF shape with its own material that BMT still draws with the sea's look.
- **Morrowind places on the 2D map** (2026-12-09, MW-MAP-LABELS; measured on the stored bytes). Morrowind has no
  map-marker records, but the game DOES mark its places (2026-12-15, MW-MAP-MARKERS, read in the Steam Morrowind.exe):
  the world map is a 512 x 512 picture of 9-pixel cells (left = 256 + 9 x grid X, top = 256 - 9 x grid Y; 0x4C81C0), and
  0x4C8540 paints in EVERY named exterior cell a hollow square, pixels 2 to 6, one pixel thick, color (202, 165, 96).
  The merged masters give 126 squares for 95 names. `Tes3LocationMarkers.NamedCells` supplies those cells to
  `world markers`, the 2D overview and 2D PNG export. The overview draws the original outline at 5/9 of a cell
  with a 1/9-cell line, with minimum screen sizes of five pixels and one pixel respectively. Each square
  selects the one place with that NAME. Labels sit beside one visible square per place where they fit. All
  the squares for the selected or hovered place use the accent color. The Locations filter controls the layer.
  `door_icon.dds` is the local map's door icon and `compass.dds` is the player's arrow.
  The places belong to the synthetic TES3 exterior worldspace. They use one logical position per distinct
  exterior cell NAME, at the mean of the named cell centers. The square geometry uses each actual cell
  center. The label means for Vos and Vivec fall outside their own named cells. View in 3D chooses a linked
  doorway in a named cell, with the nearest named cell's center as the fallback.
  Steam and the 2002 Xbox master each have 82 names over 106 named exterior cells. Xbox GOTY has 95 over
  126. The original outline was measured on Steam. Bethesda uses that same presentation for Xbox data.
  `MorrowindPlaceMarkerRetailTests` verifies original named cells and `MorrowindLocationSquareTests`
  pins the outline proportions, overlapping hits and the label grouping at two export scales.
