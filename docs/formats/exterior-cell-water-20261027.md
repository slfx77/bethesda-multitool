# Exterior cell water: Fallout 3, New Vegas, Skyrim and Oblivion

2026-10-27. Whether an exterior cell shows water, and at what height, as the engines decide it at load; how the land
cull (`oblivion-remap-cull-20261027.md`, `landscape-default-plane-20261026.md` and the child-worldspace terrain rule)
meets it; and BMT's model. Receipts: TestOutput/water-hidden-land-20261027 (the investigator's evidence lane, the
integration census, the binding verifier and the design review). Revised 2026-11-11: section 7's Skyrim arrival path,
read and emulated by an investigator and a binding verifier (TestOutput/owner-followups-20261111/SKY-LOADLAND, re and
verify), and the Skyrim counts that move now that BMT draws those cells' land.

Labels: Read (the executable's code read), Emulated (its bytes run under an emulator over chosen inputs), Measured
(counted in the plugin bytes), Inferred, Assumed. Builds: Fallout 3 PC (the 2021 executable), New Vegas PC 1.4 and the
Xbox 360 2010-8-22 MemDebug build (PDB), Skyrim's TESV.map build (2013-07-17) and the shipped 1.9.32 executable,
Oblivion 1.2.0416.

## 1. Summary

- CELL Load forces has-water on for every exterior cell, so the DATA bit 0x02 a record stores decides nothing.
- After LoadVertices the loader keeps has-water exactly when the minimum of the whole LAND the cell loaded (culled
  quadrants included) lies strictly below GetWaterHeight(). Equality and NaN are dry; once the bit is clear,
  GetWaterHeight returns -FLT_MAX.
- The land cull never reads or writes the water. The engine keeps one has-water bit a cell, so a kept cell's hidden
  quadrants show water, and a dropped cell shows none anywhere.
- GetWaterHeight differs by game: Fallout 3 and New Vegas read XCLW unless it is exactly FLT_MAX, else the cell's own
  world's DNAM water, else 0.0; Skyrim reads XCLW as rounded at load when below 2^31, else the DNAM water at the end of
  the PNAM bit 0 parent chain (0.0 without one); Oblivion reads XCLW, else 0.0, in every world.

## 2. Has-water at load (R1)

TESObjectCELL::Load sets has-water for every exterior cell (New Vegas X360 0x82388938..0x82388950, `ori r10, r11, 2`
at 0x8238894C; Skyrim TESV.map 0x005122A4..0x005122BA; Oblivion 0x004CD6F1..0x004CD6F7), and a cell created for a grid
without a CELL record has it on too (X360 0x822AEA94; Skyrim SetHasWater(1) at 0x00459708; Oblivion 0x00447273). Read
in those three builds; the Fallout 3 PC and New Vegas PC CELL Load were not re-read and are Inferred the same. The
forcing matters on PC: both PC LoadCellData blocks leave a cell dry when the bit is clear on entry (emulated).

Retail cannot tell the forcing from "the stored bit gates the recompute": every hidden cell stores DATA 0x02, and among
block cells only Skyrim's 5 BloatedMansGrottoWorld cells lack it (all dry either way). "The stored bit decides" (no
recompute) would water 166 / 1 / 169 / 1,126 hidden cells the games leave dry (Fallout 3 / New Vegas / Skyrim /
Oblivion).

## 3. The recompute in each loader (R2 to R4)

- Fallout 3 and New Vegas: after LoadVertices(1), has-water := min < GetWaterHeight(), strict; NaN water, or no loaded
  land data, leaves the cell dry. LoadCellData gates the recompute on the first load; TES::LoadGridCell recomputes on
  every grid load, which is monotone (once dropped, GetWaterHeight is -FLT_MAX). X360 LoadCellData 0x823645B4,
  0x823645D4..0x8236466C, LoadGridCell 0x822AB19C..0x822AB248; Fallout 3 PC 0x005CD64D..0x005CD6B9 (comiss, seta); New
  Vegas PC 0x005286D0..0x00528763 (fcompp; test ah, 5; jp). Emulated: 20 cases a build, 0 mismatches; "<=" fails 2,
  "a culled land drops its water" 2, "relative z" 1, "the drawn quadrants only" 2, "the stored bit" 8.
- Skyrim: TES::LoadGridCell sets HasWater := min < GetWaterHeight() after LoadVertices(1, 1), strict, unordered dry
  (TESV.map 0x0044B5CF..0x0044B62B); the shipped 1.9.32 LoadCellData does the same unless its +0x31 byte is set
  (0x004B4456..0x004B44C1). Emulated: 23 cases (map) and 21 (1.9.32), 0 mismatches. "<=" would keep the 14
  LabyrinthianMazeWorld cells whose land minimum equals the water (-2,048).
- Oblivion: the grid loader keeps has-water iff the water (XCLW, else 0.0) is above GetMinMaxLandHeight of the loaded
  LAND (strict; -2048 without LAND flag 0x1; FLT_MAX without loaded data), and when it drops it hides the grid slot's
  water object (0x004442A9..0x00444303; 0x00482150, 0x00499FF0). Emulated: 14 cases, 0 mismatches.

## 4. The land minimum, and which LAND (R5)

The minimum is GetMinMaxLandHeight of the whole loaded LAND: the LoadedLandData cache, else the four quads' blocks
(stored z plus base), else the default world height for a LAND without VHGT or a created one. A culled quadrant's low
vertex counts. Default world height: Fallout 3 and New Vegas the cell's own world's DNAM land height, else -2048 (no
parent rule); Skyrim the PNAM bit 0 chain's; Oblivion -2048. The LAND is the one the cell loads: the source
worldspace's for a PNAM bit 0 child (Fallout 3, New Vegas, Skyrim), the root ancestor's for a WNAM child (Oblivion),
CreateLandscape's flat grid without a LAND or VHGT. The source or root LAND comes from block cells only (the engine's
grid table; a persistent cell's XCLC (0, 0) is never it; 33,570 of 33,570 Oblivion.esm OFST entries name the block
CELL). X360 0x82375628, 0x82375408, 0x8236FE08 -> 0x823BF578; Fallout 3 0x00723910 / 0x007237C0 / 0x007462A0 ->
0x007CA400; New Vegas 0x0053F440 / 0x0053F390 / 0x0053A550; Skyrim 0x0050DEA0, 0x0050DDF0, 0x00506710, 0x0050A550 ->
0x005544F0; Oblivion 0x004C46B0.

Near misses: "relative z" fails a case with relative minimum -200 over base 1000 in both builds; "the drawn quadrants'
minimum" fails emulated cases and, on cells hidden whole, flips Skyrim 51 or 160 (cells hidden at the first attach) and
Oblivion 542 or 1,126 whichever way its empty case is completed.

## 5. GetWaterHeight per game (R6 to R8)

- Fallout 3 and New Vegas: -FLT_MAX unless has-water and exterior; XCLW unless exactly FLT_MAX (NaN is kept, and so is
  dry); else the cell's own world's DNAM water; a world without DNAM holds 0.0 (InitializeData). WRLD PNAM bit 3
  inherits only the water TYPE (GetWaterType). X360 0x82382AA8 (XCLW at +0x60, the FLT_MAX test at 0x82382AD0),
  0x823BF580 (+0xD4), DNAM 0x823C4AB0/B4, InitializeData 0x823C4588 (0.0) and 0x823C4598 (-2048.0), the raw XCLW store
  0x82389184, GetWaterType 0x823C0538; Fallout 3 0x00746050 / 0x007CA410, initializer 0x007C7B0F / 0x007C7B19; New
  Vegas 0x005471E0 / 0x0054DDD0 / 0x004536E0. A PNAM bit 0 walk (Skyrim's rule) would water 27 Fallout 3 hidden cells
  (GNRroofWorld 26, Oasis 1).
- Skyrim: XCLW (+0x44) when below 2^31, else the world default, which walks GetParentWorld(PU_LAND) (a parent and PNAM
  bit 0) to the chain's end and returns that world's DNAM water (0.0 without DNAM). CELL Load stores an XCLW below
  2^31 rounded: trunc (cvttsd2si; out of range gives int.MinValue) plus 1 when the fraction is at least 0.5, so
  10623.6 becomes 10624, -5050.7 becomes -5050, 0.5 becomes 1, and -FLT_MAX and -2^31 become -2147483648.0 (dry).
  Values at or above 2^31, and NaN, are kept and later replaced by the default. TESV.map 0x00516631..0x00516641,
  0x00554530 -> 0x00554790 -> +0x10C; 1.9.32 0x004C0710..0x004C0743, the walk 0x004F0930, the XCLW case
  0x004C4A9C..0x004C4AD2 -> 0x00455920 (0.5 at 0x0107ACB0), _ftol2's SSE2 path 0x00F52689. Emulated on 17 inputs
  under two control words, 0 mismatches; the x87 int64 rival differs on 6. "The child's own default" flips 107 hidden
  and 123 drawn cells.
- Oblivion: the XCLW extra (type 4), else 0.0, whatever the world (0x004CACE0 -> 0x0041E210 / 0x0041F870, fldz at
  0x0041F87B).

## 6. Water geometry, the cull and one decision a cell (R9, R10)

- Skyrim: one clone a cell of `meshes\water\defaultproceduralwater.nif`'s first child (1,089 vertices, x and y
  -2048..2048, z 0) on a placeable-water reference at the cell CENTER (GetWorldOffsetForBlock adds 2048) at z =
  GetWaterHeight: it covers exactly the cell (the reference constructed at 0x006FDFAF in GeneratePlaceableWater
  0x006FD720; 0x006FD527, given here before as that constructor, lies inside the BGSAutoWater constructor 0x006FD4C0;
  Clone 0x006FD6FB, SetTranslate 0x006FE088; measured).
- Oblivion: one grid-slot object translated to the cell center at the water height (0.0 when dry), shown iff has-water
  (GridCellArray::Set 0x00482170 -> 0x0049A000); its mesh extent is Inferred.
- Fallout 3 and New Vegas: BGSAutoWater polygons from the LAND triangles of all four quads that cross the plane, one
  placeable-water reference each (X360 GeneratePlaceableWaterForCell 0x822EEC10); which side the polygons cover is
  Inferred. GatherLineSegments adds the LAND base only when WRLD DATA 0x80 is set (none in Fallout3.esm; only
  WastelandNV in FalloutNV.esm).
- The land cull writes only the four Land nodes (Fallout 3 and New Vegas set or clear APP_CULLED each pass, Skyrim
  SetAppCulled, Oblivion ORs it) and never reads the water. One has-water bit a cell (X360 +0x34 bit 1, Skyrim +0x2C
  bit 1, Oblivion +0x24 bit 1). "Per quadrant" would flip 6 of 671 hidden Skyrim quadrants (in 3 kept cells; 29 of 863
  in 20 at the first attach) and 418 of 6,672 Oblivion ones (in 228 kept cells).

## 7. Side effects: the auto-water reference and the cull (R11); WRLD DATA 0x80

Fallout 3, New Vegas and Skyrim add the auto-water reference to the cell's reference list (the list the cull reads)
after the land is loaded (X360 AddReference 0x823985EC / 0x82398648; Skyrim the call at 0x006FE1DF in
GeneratePlaceableWater 0x006FD720, AddReference 0x005271C0 putting it at the head of the cell's list at +0x4C in both
its branches, 0x00527243 and 0x00527334; read and emulated).

Skyrim's arrival path, Read and Emulated in TESV.exe 2013-07-17 (the TESV.map build; the shipped 1.9.32 not checked):

- TESObjectLAND::ShouldQuadBeCulled 0x005096A0 culls a quad when GetHideLand holds, or when the LAND is remapped (flag
  0x400) and the cell's list at +0x4C is empty; the list's item is compared to null only (no type, temporary or
  persistence filter). UpdateCullState 0x005097A0 sets each quad node's AppCulled (bit 0 of +0x98) from it, and every
  Attach3D 0x00508F30 of a cell with 3D runs it again, so a later Attach3D draws a quad an earlier one culled once a
  reference is listed (and culls it again when the list empties). Its only other caller is the console's
  ToggleCellNode 2 (TES::ShowCellNode).
- A loading-screen arrival (a door, fast travel, MoveTo, a save load) opens the loading menu
  (HandlePositionPlayerRequest), runs SetWorldSpace on a worldspace change, then TES::LeaveInterior, which re-inits the
  grid and loads each cell through TES::LoadGridCell 0x0044B410: LoadVertices(1, 1) does not attach the land while the
  loading menu is open (0x00507A5F..0x00507A6B), SetHasWater decides the water, and GeneratePlaceableWaterForCell
  lists the auto-water reference. LeaveInterior's GridCellArray::AttachAllLand3D (0x0044DF7D) then makes the land's
  FIRST Attach3D, with the reference listed: a kept cell is hidden by GetHideLand alone. A cell the background
  ExteriorCellLoader loaded earlier attached and culled with no menu open, and the same AttachAllLand3D evaluates it
  again with its reference listed: the same result.
- AttachAllLand3D 0x004A6F20 does nothing while the grid's byte +0x20 is set and sets it after its pass (0x004A6FD3). Of
  the 111 functions of GridCell.obj and GridArray.obj, three others write that byte, each to 0: the GridCellArray
  constructor (0x004A6AB3), SetCenter when the center moves (0x004A6DC8), and ClearItem (0x004A6E78) for each slot
  holding a cell, through Detach, DetachAll and TES::DetachGridCells, whose callers are SetWorldSpace, LoadInterior,
  ClearAllCells and ClearOldestBufferedCell. So a worldspace change always clears it. AttachAllLand3D has two call
  sites: TES::LeaveInterior (0x0044DF7D) and Main_InitStartCell (0x00789552, a new game with no start cell).
- While the player walks, a cell streams in through LoadGridCell or the background loader (LoadCellData 0x004FFE30)
  with the menu closed: its land attaches and is culled before the reference is listed, and nothing per frame or per
  grid shift runs the cull again (Read). It stays hidden until the next loading-screen arrival.

Of Skyrim's 51 kept hidden cells at the first attach, 48 are hidden by the empty list alone (WindhelmWorld 18,
SolitudeWorld 11, KatariahWorld 8, WindhelmPitWorldspace 7, RiftenWorld 3, WhiterunDragonsreachWorld 1; XCLC byte 8 = 0,
no WRLD DATA 0x10), so their land shows when a loading screen lifts; the water is kept either way. The other 3
(WindhelmWorld 0x0003837C, 0x0003837F, 0x00038382) store XCLC byte 8 = 15 and stay hidden. BMT draws all 48 as after a
loading-screen arrival, at the owner's request, also where the game would keep a cell hidden because it streamed in
while walking (SA-4). Open: that the renderer skips a node whose AppCulled bit is set (Inferred, unread); a quickload
into the same worldspace whose grid stays loaded (ClearCellsIfTargetNotLoaded 0x0076383C unread: its cells would keep
their cull state); the shipped 1.9.32. Fallout 3 and New Vegas: their arrival path is not read.

## 8. Grass (R12)

The water-reading grass code runs outside the loader's LoadVertices path: New Vegas X360
TESTerrainLODManager::UpdateGrassForCell (GetWaterHeight at 0x823BAF54); Skyrim BGSGrassManager::AddCellGrass (calls
GetWaterHeight 0x00516600 at 0x0048FBF5) from TES::UpdateCurrentGridCell and AddCellGrassTask::Run. The binding
verifier leans to "the grass sees the recomputed bit" (a dropped cell gates against -FLT_MAX); whether it reads the
value before or after the recompute is not established. A kept cell's grass compares GetWaterHeight itself: in Fallout 3
and New Vegas the own world's DNAM water (else 0.0) the rule decided by, never BMT's drawn PNAM bit 3 route height
(O-1 holds for the drawn surface only), so a cell whose route fails still gates against its own DNAM water. Oblivion's
Attach3D grass builder (0x004C0640..0x004C1022) calls no GetWaterHeight.

## 9. Retail census (Measured; each master parsed alone; two independent walkers, 0 disagreements)

| Master | Hidden (whole / part) | Kept hidden | Drawn cells kept | Notes |
|---|---|---|---|---|
| Fallout3.esm | 166 / 0 | 0 | 3,348 of 41,792 | ParadiseFalls (-6, 23): BMT drew 10,500 under land from 14,624; the engine reads 0.0 |
| FalloutNV.esm | 0 / 1 | 0 | 1,649 of 30,095 | TheStripWorldNew (4, 2): land from 568 over 0.0 |
| Skyrim.esm | 163 / 9 (211 / 9 at the first attach) | 3, all at -14,000 (51 at the first attach) | 6,390 of 16,770 | MarkarthWorld's 8 hidden quads go; 14 equality cells dry |
| Oblivion.esm | 1,668 / 0 | 542 (541 at 0.0) | 14,968 of 31,902 | CheydinhalWorld 0x00005DD3 kept at 7,000 |

Skyrim per world (hidden whole, part, kept): WindhelmWorld (23, 0, 3), RiftenWorld (11, 0, 0), MarkarthWorld (4, 4,
0), WhiterunWorld (48, 5, 0), SolitudeWorld (30, 0, 0), WhiterunDragonsreachWorld (21, 0, 0), KatariahWorld (1, 0, 0),
WindhelmPitWorldspace (9, 0, 0), LabyrinthianMazeWorld (16, 0, 0), with 48 cells drawn as after a loading screen
(section 7; at the first attach WindhelmWorld (41, 0, 21), RiftenWorld (14, 0, 3; XCLW 10,624), SolitudeWorld (41, 0,
11), WhiterunDragonsreachWorld (22, 0, 1; XCLW -5,050), KatariahWorld (9, 0, 8), WindhelmPitWorldspace (16, 0,
7)). Oblivion's 30 WNAM children keep water in 542 of their 1,668 hidden cells, the 3 Kvatch cells at (-345, -3)
without a root LAND included (the -2048 grid under 0.0) and the 12 XCLC-less cells dry.

Over drawn cells the same rule removes water BMT drew under the land (Fallout 3 37,580, New Vegas 27,560, Skyrim
9,588, Oblivion 16,920 quads against the engine's LAND, 16,917 on the heights BMT holds), almost all invisible, and some visible: the quads over cells BMT holds no terrain in
(Fallout 3 840, New Vegas 243, Skyrim 434, Oblivion 10), among them Skyrim's Blackreach (94 cells at -988), New Vegas's
Freeside worlds (FreesideFortWorld 107, FreesideWorld 59, FreesideNorthWorld 22, GamorrahWorld 21) and Fallout 3's
DCStreet02 (349 at -5,000); six Skyrim cells whose XCLW the engine holds as -2^31 (LabyrinthianWorld03 0x0001CECC,
0x0001CECF, 0x0001CED1, 0x0001CED2; EastEmpireWarehouse 0x0004FC0D; BrinewaterGrottoWorld 0x0005D344). It adds
Tamriel's sea at -14,000 to 3 hidden and 55 drawn cells of Skyrim's city worlds (47 and 11 at the first attach).
Equality cells (land minimum exactly the water; dry): Skyrim 14 hidden and 12 drawn, Oblivion 2,260 drawn, New Vegas 4
drawn.

## 10. BMT's model, stated approximations and Open items

`WorldWaterCatalog` applies the rule to every exterior cell of the four games (`EngineCellWater`), on the heights BMT
holds (`CellRecord.Heightmap`, else a runtime mesh's grid; none: the world's default land height), with XCLW read from
`CellRecord.StoredWaterHeight` (the raw float). The 3D view draws one cell-sized quad a kept cell; the 2D masks fill a
kept cell's hidden quadrants with its water and leave a dropped cell's dry; `HeightmapRenderer.GetHiddenLandWaterCells`
admits a cell hidden whole whose water is kept to the 2D aggregate, the exports and `world preview` (with the water
on). Grass gates against the value after the recompute (`WorldWaterCatalog.ResolveGrassWaterHeight`).

| Id | What BMT does | Engine | Retail effect |
|---|---|---|---|
| SA-1 | Fallout 3 / New Vegas: the decision takes the engine's height (own DNAM water, else 0.0); a kept cell without an XCLW draws BMT's PNAM bit 3 route height, none without one (owner call O-1); its grass gates against the decision's height, not the route's (SA-9) | own DNAM water, else 0.0; bit 3 picks the type only | none on the masters (every kept cell draws the engine's height); the official DLC orders not censused |
| SA-2 | One cell-sized quad in 3D for Fallout 3 / New Vegas; the whole hidden quadrant in 2D | BGSAutoWater polygons over the land below the plane (side Inferred), relative heights without WRLD DATA 0x80 | no hidden cell keeps water in either master |
| SA-3 | Oblivion's water covers the cell | one grid-slot object at the center; mesh extent Inferred | 542 kept hidden cells |
| SA-4 | Skyrim's 48 kept cells hidden by the empty list alone draw their land as after a loading-screen arrival, XCLC bits only, whatever way the player arrives; a cell holding CreateLandscape's stand-in outside a complete load order (a plugin parsed alone, a dump, the Load Order view missing a master) keeps the first attach; a MergeWith fold carries no master list and is taken as a complete order, as for the planes, so a fold that lacks the source world's master draws such a stand-in cell flat when the stand-in lies below the water (owner call O-2, answered 2026-10-28) | on a loading-screen arrival the land's first Attach3D comes after the auto-water reference is listed, so it is drawn (Read and Emulated, TESV.exe 2013-07-17); a cell that streams in while walking stays hidden until the next loading-screen arrival (Read) | 48 cells drawn |
| SA-5 | Oblivion decides on the heights BMT holds | the root ancestor's LAND (the cull package's SA-8 and O-4) | 3 drawn cells keep water the game drops (0x00019A52, 0x00005E0F, 0x00053841); 0 hidden cells |
| SA-6 | A DNAM or XCLW water BMT's parse folds (outside +-100,000) reads as none, and a kept height outside (-1e6, 1e6) draws nothing | the engine uses the float | Skyrim MossMotherCavernWorld (9,999,999) keeps has-water in 15 drawn cells the engine keeps; its grass gate and DeepwoodRedoubtWorld's (-500,000) pass every grass in BMT (whether either holds grass-bearing land is not counted) |
| SA-7 | The rule is decided once, from the stored data | LoadGridCell recomputes on every grid load (monotone), runtime references, saves | none at a fresh load |
| SA-8 | A memory dump's cells take the rule over their captured terrain | the runtime has-water bit holds the engine's own decision (BMT does not trust it) | the dump gates already apply the same comparison |
| SA-9 | Grass gates against GetWaterHeight after the recompute: a kept cell's GetWaterHeight (Fallout 3 / New Vegas: own DNAM water, else 0.0, even where the drawn route height differs or fails), a dropped cell's -FLT_MAX (the binding verifier's lean); Oblivion's grass keeps BMT's own water route | which value the grass code reads is not established (R12); Oblivion's grass builder reads no water height | a dropped Fallout 3 / New Vegas / Skyrim cell no longer plants near-water grass types; Skyrim's child worlds gate against -14,000 |
| SA-10 | 2D water over hidden land draws at the masks' interior coverage (180) over the layer's no-terrain fill, only where the layer draws the water: water-free (the live layers, which draw water as a separate pass, and an export or preview with the water off) a cell hidden whole stays outside the layer's extent and gets no fill; a drawn neighbor's shoreline blur reads the hidden cell's heights, not that cover | the water surface over void | visual only |
| SA-11 | Cells beyond the plane bound keep their 3D quad where the engine keeps the plane's water and draw no 2D water | the plane and its water are drawn when loaded | Fallout 3 9, New Vegas 1, Skyrim 1, Oblivion 165 kept |
| SA-12 | XCLW at load: Skyrim's conversion as read (1.9.32); the raw float elsewhere | the Fallout 3, New Vegas and Oblivion PC XCLW load not read (the X360 stores the raw float) | 0 out-of-range XCLW in Fallout3.esm, FalloutNV.esm and Oblivion.esm |
| SA-13 | Skyrim's water type for the bit 0 children stays the own world's NAM2 | GetWaterType for Skyrim not read | 58 cells newly drawn at -14,000 take BMT's appearance fallback |
| SA-14 | A merge keeps the override's XCLW, else the base's, raw float alongside | whether an override without XCLW keeps the master's at CELL Load is not read | 0 measured |
| SA-15 | Skyrim 1.9.32's and Oblivion 1.2.0416's rules apply to every build of those games | the TESV.map build's XCLW load, Special Edition, the Xbox 360 2006-2-13 and the 2006 PC Oblivion executables not read | none measured |
| SA-16 | A non-finite land height counts as below every water (kept), as the 2D masks treat it | the engine's behavior with a NaN height is not read | none in retail; runtime dumps can |

Open: the Fallout 3 / New Vegas PC CELL Load (the forcing, Inferred); the auto-water polygon side and the effect of
WRLD DATA 0x80 clear on drawn cells; Oblivion's grid water mesh and creation site; in Skyrim, that the renderer skips an
AppCulled node, a quickload into a loaded grid and the shipped 1.9.32's arrival path (section 7), and in Fallout 3 and
New Vegas which transitions end in AttachAllLand3D; the grass timing; the PC XCLW load in Fallout 3, New Vegas and Oblivion; Skyrim 1.9.32's
GetMinMaxLandHeight block path (its cache and default paths emulated); whether anything draws at 9,999,999; the merged
official load orders (Broken Steel adds 3 MegatonWorld cells, Skyrim's DLCs 22 child cells: the rule runs over the
merged records, they were not censused); distant LOD water over a hidden cell; a cell-panel row stating the decision.
