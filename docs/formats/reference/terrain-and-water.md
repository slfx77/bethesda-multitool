# Settled: terrain and water rules, Oblivion to Skyrim

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
These topics are settled: do not re-derive what they record. New settled topics for this area go
here, and CLAUDE.md gets only their name.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## From DO NOT RE-INVESTIGATE

- **Child-worldspace terrain, Fallout 3 / New Vegas / Skyrim** (2026-10-22, TestOutput/pnam-parent-terrain-20261022):
  WRLD PNAM bit 0 (PU_LAND) makes EVERY exterior cell of the child LOAD its SOURCE worldspace's same-grid LAND
  (heights, normals, colors, layers), own LAND included: the parent, or further up while each world has bit 0 and a
  parent (no gap skipping); no LAND there = CreateLandscape's flat grid at the default land height (Skyrim: the
  source's). TESObjectLAND::Attach3D then CULLS quad q (0 SW, 1 SE, 2 NW, 3 NE) when (remapped AND the cell's
  reference list is empty: own children + world persistent refs keyed (int)x >> 12) OR XCLC byte 8 bit q, and in
  Skyrim all four when WRLD DATA 0x10. Collision is built first, so the heights stay. Fallout 3: 166 of 205 cells
  culled, Skyrim 191 of 350 + 5 partly. CellRecord.HiddenLandQuadrants is that mask (the 3D view, picking and the 2D
  map honor it; the planner writes XCLC byte 8 from LandHideFlags, never the mask). Read in the FNV X360 2010-8-22
  MemDebug (PDB), Skyrim LE TESV.exe (.map) and the 2021 Fallout 3 PC exe (names by shape); the cull emulated in all
  three, 0 disagreements. Own values sit in OwnLandHeightmap/OwnLandVisualData. A per-plugin parse applies the rule
  to that plugin ALONE: a DLC without the source LAND holds the flat default. So every load order must apply it again
  over the merged records: LoadOrderSelectionView does, and after RecordCollection.MergeWith call
  CellLinkageHandler.ApplyParentLandRulesToMergedRecords (the World Map and both profilers do; without it Skyrim's
  official DLCs put 20 child cells at z -27,000). XCLC byte 8 merges as the WINNING record's only: TESObjectCELL::Load
  re-creates the exterior data with its hide bits 0 before each XCLC (CreateCellData; Read in New Vegas, Fallout 3 and
  Skyrim, though retail Skyrim cannot tell: every official XCLC there is 12 bytes), so an 8-byte override hides
  nothing; only a dump cell (BMT reads no runtime ext+8) takes the Load Order's byte. A dump
  preview keeps the terrain its capture already selected (captured LAND, optional master hole-fill) and recomputes
  only the hide flags and the cull (ApplyParentLandRulesToMergedRecords preserveEffectiveTerrain, the World Map and
  the renderer profiler for a dump). No New Vegas child sets bit 0 (all
  0x0004); TES4 keeps its WNAM rule for the terrain; Oblivion's own cull: next bullet.
- **Oblivion remap cull** (2026-10-27, `4a1bfc90e`;
  docs/formats/oblivion-remap-cull-20261027.md): in Oblivion 1.2.0416 (read and emulated, binding verifier) every LAND
  of a world whose WNAM resolves carries 0x400 from SetCell (no PNAM in TES4), reads none of its own geometry and loads
  the ROOT ancestor's same-grid LAND, and TESObjectLAND::Attach3D culls the Land node of ALL FOUR quads when the cell's
  object list is empty or its CELL DATA has 0x08 (read for an exterior only there; XCLC is 8 bytes, no hide bits). The
  list: own REFR/ACHR/ACRE (an ESM's type 9 group, type 10 only before type 9 or alone, never type 8; an ESP's every
  group, the ESP listing path Inferred; no fresh deleted or non-bound NAME; disabled ones count) plus the world's
  persistent refs keyed by fistp (round half to even; the x87 mode in play Inferred) >> 12, Fallout 3's key, not New
  Vegas's truncation. Collision is built first and stays; the Water node is a sibling and stays; whether the culled
  Land node carries the grass is Open (no QuadNodeChild caller attaches under it). BMT: HiddenLandQuadrants All or 0,
  set in the parse's TES4 branch and recomputed by the Oblivion branch of ApplyParentLandRulesToMergedRecords (each
  changed cell copied; a dump preview culls too). Oblivion.esm: 1,668 of the 2,001 gridded cells of its 30 WNAM
  children hidden whole (1,654 empty, 14 DATA 0x08; the 12 XCLC-less CELLs at (0,0) included), 333 drawn, none
  elsewhere; the ten official plugins change none. Stated: BMT maps groups 8/9/10 in any order and keeps deleted and
  non-bound references (0 retail cells); its terrain is still the TES4 rule (own LAND in 212 drawn cells, 175 unlike
  the root's). Water: see Exterior cell water.
- **Flat default plane, Fallout 3 / New Vegas / Skyrim / Oblivion** (2026-10-26, TestOutput/flat-default-land-20261026;
  docs/formats/landscape-default-plane-20261026.md): in a world that does not remap its LAND (FO3/NV/Skyrim: no PNAM
  bit 0 parent; Oblivion: no WNAM that resolves) a gridded CELL with no LAND (GetLand makes one) or whose LAND has no
  VHGT draws TESObjectLAND::CreateLandscape's grid: 4 x 17 x 17 at 128, normals (0,0,1), colors (1,1,1,0), z = the
  world's OWN DNAM land height, else -2048.0 (Oblivion: always -2048, it has no DNAM). A VHGT-less LAND keeps its own
  VCLR/BTXT/ATXT over it (Read in Skyrim and Oblivion, Inferred in FO3/NV). Texture = a default built in code, no
  form: FO3/NV Landscape\DirtWasteland01(_N), Skyrim Landscape\Dirt02(_N) (BMT had Dirt01), Oblivion
  Textures\Landscape\Default.DDS (BMT had TerrainHDDirt01); it is also the base of every BTXT-less quadrant and
  FormID-0 ATXT, and a plane's quads take no neighbor layer. Hidden only by XCLC byte 8 bits and Skyrim WRLD DATA 0x10
  (the empty-list cull needs the remap bit); Oblivion never culls it. Water stays iff the plane lies below it (Exterior
  cell water: the stored has-water bit decides nothing). Read and emulated in NV 1.4, FO3 2021, X360 2010-8-22, the TESV.map exe (2013-07-17; the shipped 1.9.32 dump holds the same Dirt02 defaults) and Oblivion 1.2.0416; 80 of
  86 claims verified, none refuted. BMT: LandHeightmap.Origin EngineDefaultNoLand/NoHeights (EngineDefaultRemapped for
  the PNAM case) and CellRecord.HasLandRecord from every LAND header (DATA-only LANDs in, Oblivion relics out);
  EngineDefaultLandScope: a dump None, a lone plugin only under its own CELLs and in no world a missing parent may
  remap, the Load Order view (FO3/NV/Skyrim plugins) wherever it knows the LAND (not under a missing master's CELLs,
  not in a world whose parent a missing master may hold). The merged helper re-derives the plane over a MergeWith
  fold, Oblivion included, and takes the fold as a complete order (it has no master list, so an absent master's CELLs
  and worlds may get planes); MergeCellPair lets the base LAND through a NoLand plane. Owner bound
  (CellLinkageHandler.LandlessCellPlaneRadius = 2): a LAND-less CELL with no reference gets a plane only within 2
  cells of authored content; CELL-less grids get none. Views draw it (the 2D textured layer, in every game and in
  dumps, tiles only cells with terrain); framing, capture subjects, record reports, exports and the dmp-to-esm planner
  ignore it. Stated gaps: tiling (BMT 8 a cell, engine UV 16/24), LOD,
  Skyrim's stale LoadedLandData base (a recycled object shifts any LAND drawn without VHGT, the remapped default
  included; frequency Open), islands and CELL-less grids a player would load.
- **Land triangulation, Fallout 3 / New Vegas / Skyrim / Oblivion** (2026-10-27,
  83f5ef45f; docs/formats/landscape-triangulation-20261027.md): quadrant square (c, r),
  counted from the quadrant's SW vertex, is DRAWN with the SW-NE diagonal (v00-v11) when c + r is even and SE-NW when
  odd. Skyrim builds one 512-triangle list (InitSDM, TESV.map image 0x0050F1A6; the shipped 1.9.32 the same bytes) that
  every quadrant's NiTriShape copies; Oblivion stores one 1,021-index strip (0x00B08BA8, MakeLandTriStrips 0x004BFF00)
  that FO3 and NV copy byte for byte (NV X360 big-endian). 16 and 32 are even, so quadrant, cell and world parity agree:
  it IS BMT's AlternatingCheckerboard, TerrainSurfaceTopology.ForGame for all four. ForRenderCache hands it to
  TerrainRenderer12 (drawing, shadows, mirror, the 2D overlay's depth pre-pass) and TerrainRaycaster (picking); `render
  world-terrain` and `render world` pass ForGame(game), so they draw every game as the live view (before 2026-10-27 the
  fixed diagonal in every game). The height query (GetCoordData + plane) takes the same triangle in every build read
  (ev-6); in Skyrim (ev-7, the TESV.map image) grass, COC placement and footsteps use it. Skyrim grass
  (GrassScatterProfile = the checkerboard; CreateGrass read in the TESV.map image, the shipped build's grass path
  Inferred): the slope gate and fit to slope take that triangle's unit face normal; ON the 128-unit lattice (truncated X
  and Y both multiples of 128) a compare against stale stack bytes may hand them the stored vertex normal instead (Read
  and Emulated; in play Open; BMT takes the face normal). Oblivion's CreateGrass is read too (`8415f3437`; the Oblivion
  grass bullet below). Since `d9be3b412` the World view's walk and ortho focus stand on the drawn triangle too
  (TerrainHeightSampler over the render cache's ForRenderCache topology; the walk's placed-mesh candidates unchanged); a
  caller without a render cache and every other game keep the bilinear sample. Still bilinear in every game, each an
  owner-approved follow-up: the 2D textured layer and the shoreline mask. GetCoordData gives an interior grid line and
  the 1-unit band after it to the PREVIOUS square (ev-15). Skyrim's grass takes that square since `10c508b2f`
  (TrySampleTriangle with TerrainGridLineOwner.PreviousSquare, the profile's GrassScatterProfile.GridLineOwner, on the
  world render cache's grass): on such a line its slope gate and fit to slope read the previous square's face normal,
  and in the band a blade stands on that square's plane, extrapolated. By the dated note's model of the nine Falkreath
  cells of SkyrimGrassCheckerboardRetailTests about a third of the placements sit on such a line: 5,951 of 24,046 change
  their lean and 256 of 25,442 candidates change pass or fail at the slope gate; no position changes. The walk
  (TerrainHeightSampler) and the Fallout 3 and New Vegas grass keep the square after the line (heights agree on the line
  and can differ in the band; SA-3, owner call OC-4: whether their CreateGrass slope reads that triangle's normal is
  unread); Oblivion's grass takes the previous square on its own path (Tes4GrassLand). The grass as drawn is not yet
  looked at in the app window. Retail: 54.1% (Skyrim.esm) and 41.9% (Oblivion.esm) of squares are not planar; the even
  half
  moved, by |twist| / 2 at the center (Skyrim.esm p99 88, max 1,016 units). Open, not settled here: COLLISION, a Havok
  sampled heightfield (17 x 17 a quadrant) emulated SW-NE in EVERY square in all four games with the rays not re-run, so
  equal to the drawn surface on even squares only; Skyrim SE's drawing use of its identical list; the 0xC00 checkerboard
  list's one other reader, a save-path normal rebuild (Oblivion Read; the NV name by analogy Inferred).

- **Exterior cell water, Fallout 3 / New Vegas / Skyrim / Oblivion** (2026-10-27, `4a1bfc90e`;
  docs/formats/exterior-cell-water-20261027.md): CELL Load forces has-water ON for every exterior (a created cell too;
  Read in NV X360, Skyrim and Oblivion, Inferred for the FO3 and NV PC), so the stored DATA bit decides nothing; after
  LoadVertices the loader KEEPS it iff the minimum of the WHOLE LAND the cell loaded (culled quadrants included; the
  source's for a PNAM child, the root's for a WNAM child, the flat default without LAND/VHGT) is STRICTLY below
  GetWaterHeight() (equality and NaN dry; then GetWaterHeight is -FLT_MAX). The cull never touches water: one bit a
  cell, and in Skyrim (DefaultProceduralWater.NIF, 1,089 vertices, -2048..2048, at the cell CENTER) and Oblivion (a
  grid-slot object at the center, extent Inferred) one surface covers it, so a kept cell's hidden quadrants show water
  (FO3/NV: BGSAutoWater polygons from the LAND triangles crossing the plane, side Inferred). GetWaterHeight: FO3/NV
  XCLW unless exactly FLT_MAX, else the cell's OWN world's DNAM water, else 0.0 (PNAM bit 3 = water TYPE only); Skyrim
  XCLW rounded at load below 2^31 (-FLT_MAX, -2^31 -> -2147483648.0: dry), else the PNAM bit 0 chain's DNAM water
  (none: 0.0); Oblivion XCLW else 0.0, every world. Read in FO3 2021, NV 1.4 and X360, TESV.map and 1.9.32, Oblivion
  1.2.0416; emulated, binding verifier. Hidden cells: Oblivion keeps 542 of 1,668, Skyrim 51 of 220 (47 at Tamriel's
  -14,000), FO3 0 of 166, NV 0 of 1. BMT: WorldWaterCatalog + EngineCellWater over EVERY exterior cell of the four
  games on the heights BMT holds (none: the world's default land height), CellRecord.StoredWaterHeight the raw XCLW;
  3D one quad per kept cell (37,580 / 27,560 / 9,588 / 16,917 under-land quads gone, and the floating sheets over cells
  BMT holds no terrain in: Skyrim Blackreach, the New Vegas Freeside worlds, Fallout 3 DCStreet02); 2D masks fill a
  kept cell's hidden quadrants, HeightmapRenderer.GetHiddenLandWaterCells admits one hidden whole (2D, exports, `world
  preview` with the water on). Grass gates against the value AFTER the recompute (a dropped cell at -FLT_MAX, passed
  as float.MinValue; the binding verifier's lean, timing Open); Oblivion's grass keeps BMT's route (its CreateGrass
  gates on 0x004CACE0, read by the investigator alone as XCLW under CELL DATA bit 1, else -FLT_MAX: the Oblivion grass
  bullet's SA-7). Stated: the FO3/NV decision takes the engine's height, the drawn height BMT's PNAM bit 3 route (0
  retail cells differ; official DLC orders not censused); Skyrim's 48 kept cells hidden only by the empty list draw the
  first attach (a loading screen's AttachAllLand3D would draw their land: the auto-water REFR joins the list);
  Oblivion's 3 drawn cells decide on BMT's own LAND; MossMotherCavernWorld's 9,999,999 is none. The windowless `render
  world-terrain` and `render world` draw that water only with --water (`91d5763e5`; the 3D view's admission over the
  selected cells, so a hidden cell's kept water frames the capture).

- **Skyrim land after a loading screen** (2026-11-11, `11a8afb39`; exterior-cell-water-20261027.md section 7; TESV.exe
  2013-07-17 Read and Emulated; the AppCulled skip Inferred; 1.9.32 and quickloads Open): a PNAM bit 0 child cell culled
  whole only for its empty reference list, whose water EngineCellWater.KeepsWater keeps, is DRAWN, hidden only by its
  XCLC byte 8 bits, CellRecord.LandShownAfterLoadingScreen set (cell panel "Shown"); one whose bits hide all four, or in
  a WRLD DATA 0x10 world, stays hidden whole, unflagged. On a loading-screen arrival the land's first Attach3D follows
  the auto-water reference. Owner's choice: also where a cell streamed in while walking stays hidden in game. A
  CreateLandscape stand-in keeps the cull unless EngineDefaultLandScope.SourceLandComplete; ⚠ a MergeWith fold lacking
  the source master counts as complete and draws such a cell flat. Skyrim.esm: 48 drawn, 143 hidden whole, 3 hidden
  cells keep water; supersedes "draw the first attach" and 191, 51 above. FO3/FNV unchanged. Qualified by the foundation
  (2026-11-11) with the focused cases and both Skyrim originals (WaterOverHiddenLandRetailTests,
  PnamParentLandRetailTests); not yet checked in the GUI.
