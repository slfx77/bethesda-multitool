# Oblivion's cull of a remapped LAND (TESObjectLAND::Attach3D in the WNAM child worldspaces)

2026-10-27. Read in Oblivion 1.2.0416 (the 2022-6-18 Steam build's Oblivion.exe, SHA-256 a8f31384...) by two
investigators, one of whom also ran its code under unicorn, then checked claim by claim by an independent verifier that
emulated it again: the facts below are the verifier's CONFIRMED claims, and its PARTIAL ones are stated approximations
or Open items here (section 8). Counted in Oblivion.esm (277,504,985 B, SHA-256 a26e21ea...) and the ten official
plugins by three independent walkers. Receipts: `TestOutput/oblivion-remap-cull-20261026/`. Labels: Read (the exe's code
or data), Emulated (the exe's bytes run under unicorn), Measured (counted in the plugin bytes), Inferred, Assumed.

## 1. Summary

TES4 has no WRLD PNAM: every LAND of a worldspace whose WNAM resolves is remapped, its own record's included. At the end
of every TESObjectLAND::Attach3D the engine culls the Land node of all four quadrants of such a LAND when the cell's
object list is empty or its exterior CELL DATA has 0x08. The collision built before the cull stays, and the water and
the cell's other nodes are untouched. In Oblivion.esm that hides 1,668 of the 2,001 gridded cells of the 30 WNAM
children whole (1,654 for an empty list, 14 for DATA 0x08); 333 stay drawn, nothing is hidden in any other world, and
the ten official plugins change nothing. The Oblivion remap cull package added this cull to BMT, which holds it in
`CellRecord.HiddenLandQuadrants` (section 7).

Fallout 3, New Vegas and Skyrim run the same Attach3D cull behind WRLD PNAM bit 0, with XCLC hide bits beside it
(CLAUDE.md, "Child-worldspace terrain"). Oblivion differs in three ways: the WNAM alone remaps, DATA 0x08 takes the
place of the hide bits and hides all four quadrants, and the reference list keeps type 10 groups that come first.

## 2. Which LAND is remapped

- TESObjectLAND::SetCell (0x004BFDC0..0x004BFDF5) sets LAND flag 0x400 iff the cell's world holds a resolved WNAM at
  `[world+0x7C]`, with no condition on the LAND. TESWorldSpace::Load stores the WNAM (0x004F212C..0x004F213D); the init
  pass resolves it (0x004F2D67..0x004F2DED) or stores null and logs "Unable to find landscape world (%08X) on owner
  worldspace". A stored 0x400 in LAND DATA is dropped and the runtime bit restored (0x004C7205..0x004C7237). Read and
  Emulated (32 SetCell cases, 0 mismatches).
- The factory's LAND case (0x0044E237..0x0044E293) and TESObjectCELL::GetLand call SetCell before Load, and LoadCell
  sets the cell's world before any LAND of the cell is built (0x004F16FE..0x004F177E), so every LAND of a WNAM child is
  remapped, its own record's included. Read.
- A remapped LAND reads none of its own VNML, VHGT, BTXT or ATXT (0x004C7105..0x004C7127). LoadVertices (0x004C79A0)
  runs CreateLandscape, then LoadVerticesIntoArrays loads the ROOT ancestor's same-grid LAND: FindLandDataInFile
  (0x004F18B0) tail-calls itself on the WNAM (0x004F1961..0x004F196B) and searches the root's files from the last.
  Without one, CreateLandscape's flat grid at -2048 stays. Read and Emulated. The nearest ancestor with cells differs
  from the root only in a chain of depth 2 or more whose middle world has cells; every Oblivion.esm chain has depth 1
  (25 children under Tamriel, 5 under SEWorld).

## 3. The cull

- Attach3D (0x004C5640): once the LAND's quad array exists, 0x400 is set and the LAND has a cell with a 3D (else it
  returns early, 0x004C5646..0x004C5664), the block 0x004C5880..0x004C58C9 calls the cell's list empty iff next (+0x4C)
  and item (+0x48) are both 0, and otherwise asks 0x004C9890 (DATA bit 3, when DATA bit 0 is clear). If either holds, it
  ORs bit 0 (APP_CULLED) of +0x18 into all four Land nodes (0x004C58B0..0x004C58C3). Nothing ever clears it. Emulated
  over 32,784 re-attach rows and 48 build cases with 0 disagreements; the nearest wrong readings disagree on 3,584 rows
  (no 0x400 gate), 3,072 (AND), 1,536 each (item only, next only, DATA ignored, interior bit untested, list ignored),
  5,088 (per quadrant) and 9,600 (cleared when not met).
- The node hidden is each quadrant's Land child, QuadNodeChild(q, 0) (0x00441800). The Water, Static and Active
  children, the quadrant nodes and the cell root's Actor and Marker children never change. Their initial cull comes from
  iNodeCullFlags (bss, written only by the ToggleCellNode debug command and a reset). Read and Emulated; "the whole
  quadrant node is culled" disagrees on 15 of 48 cases.
- The four quadrants go together, and Oblivion has no per-quadrant hide data: XCLC is read as 8 bytes (0x004CD74C..
  0x004CD765), and 33,560 of the 33,560 XCLC subrecords in Oblivion.esm are 8 bytes. The SW/SE/NW/NE naming of quads 0
  to 3 was not re-derived; an all-four cull does not need it.
- CELL DATA is one byte kept at cell+0x24; an exterior cell also gets 0x02 forced on (0x004CD6AF..0x004CD6F7). For an
  exterior cell bit 3 is read only by 0x004C9890, whose one caller is the remap-gated cull (0x004C58A4), so it hides a
  remapped LAND only. Two interior readers, 0x004CA6F0 and 0x004CBE50, give the bit another meaning there. No exterior
  cell outside the WNAM children sets it.
- The collision is built first and stays: a bhkTriSampledHeightFieldBvTreeShape and a bhkRigidBody per strip
  (0x004C576A..0x004C5787); the cull writes only the four Land nodes' +0x18. The build path saves, sets and restores
  each Land node's bit 0 (0x004C56CB..0x004C56DF, 0x004C582C..0x004C583C), and the cull ORs onto the restored bit, so it
  runs at the end of every Attach3D: after that restore, or directly on a re-attach.

## 4. The object list at the cull

- The cell's own references. LoadTempDataFromFile (0x004D1340) hands a file's REFR, ACHR and ACRE children to the
  factory: from an ESM (TES4 flag 0x1) the type 9 group, a type 10 group only when it comes before the type 9 or stands
  alone, never a type 8. At startup an ESP is loaded whole, every group of it (the gates Read, 0x00448C6B..0x00448C88;
  the listing path Inferred). AddReference (0x004D35D0) lists a reference whose Load returned true: REFR::Load
  (0x004D9D00) needs NAME to dyncast to TESBoundObject, a fresh deleted record returns false, and initially disabled
  references are listed. Emulated over 20 synthetic streams with 0 mismatches.
- The world's persistent references keyed to the grid. AddPersistentRef (0x004F0120) files SOUN, ACTI, CONT, DOOR, STAT,
  TREE, FLOR, FURN, LVLC and SBSP by position key in +0x64 and every other type in +0x74, skipping form flag 0x4000;
  0x004F03F0, called only from LoadCell, lists the keyed references and every +0x74 reference whose position
  IsPointInCell. Only the cell's own world takes part.
- The key: GetKeyForWorldCoord (0x004EFE40) and IsPointInCell (0x004CC540) convert each coordinate with `fistp`, then
  `sar 12`. Under 0x027F, the one absolute control word the CRT loads (`fldcw [0x00AA5098]`), that is round half to
  even; the rounding mode in play is Inferred to be round to nearest. Over 205 edge points under the three
  round-to-nearest control words, round half to even matches 205, round half away from zero 152, truncation 108 and
  floor 99. x = -0.6 keys -1 (truncation 0); 4095.5 keys 1 (truncation 0); -4096.5 keys -1 (half away and floor -2).
  This is Fallout 3's key, not the truncation of New Vegas and Skyrim.
- Order: LoadCell runs before LoadVertices in both loaders (0x004441D5, 0x00444295), so the list is filled when Attach3D
  culls. A grid without a CELL record gets a created cell (DATA 2) with no list (0x004471D0), so it is culled.
- Not modeled, runtime only: a COC-style load (0x004D4310) marks a cell loaded without 0x004F03F0, so its list lacks the
  keyed persistent references; references that enter a cell at run time count; a re-attach culls a list that has since
  emptied; ToggleCellNode can clear the bit.

## 5. Water and grass

- The cull never touches the water. The grid loader decides has-water after LoadVertices (0x004442A9..0x004442DC): it
  keeps the flag iff the water height (XCLW, else 0.0; GetWaterHeight 0x004CACE0) lies above GetMinMaxLandHeight of the
  LAND the cell draws (0x004C46B0; -2048 when that LAND lacks DATA bit 0x1). Read and Emulated (11 cases; ">=" fails the
  two equal ones). Of the 1,668 hidden cells the game keeps water in 542 and drops it in 1,126; of the 333 drawn cells
  it keeps 112 and drops 221. Every one of the 2,001 cells stores DATA 0x02.
- Grass: the grass builder 0x004C0640, which Attach3D calls at 0x004C578E before the cull, fills per-quadrant grass
  lists in the LAND's loaded data and calls no QuadNodeChild (the design pass's Read, not checked by the verifier). The
  design review adds that none of QuadNodeChild's 20 call sites attaches geometry under a Land node, but the cull
  reaches the Land nodes through the LAND's quad array, a route that check does not cover. Whether the culled Land node
  carries the grass is Open.

## 6. Oblivion.esm census

The population is BMT's: the 2,001 gridded CELLs of the 30 WNAM children, 1,989 with XCLC and 12 block CELLs without
one, which the engine loads as its world's (0, 0) cell (the CELL Load re-creates the exterior data before XCLC, and the
OFST index points at each; Read and Measured) and BMT places there. All 12 are culled. The three cells at (-345, -3) in
KvatchPlaza, KvatchEntrance and E3Kvatch have no root LAND and are culled too.

| World | FormID | Cells | Hidden, empty list | Hidden, DATA 0x08 | Drawn | Hidden with water in game |
|---|---|---|---|---|---|---|
| EmptyWorld | 0000568F | 4 | 4 | 0 | 0 | 0 |
| SETheFringe | 00011F7B | 108 | 62 | 0 | 46 | 50 |
| SENSBliss | 00011F7D | 36 | 24 | 5 | 7 | 13 |
| SENSCrucible | 00011F7E | 44 | 30 | 3 | 11 | 18 |
| SENSPalace | 000122E5 | 47 | 25 | 0 | 22 | 8 |
| SEVitharnWorld | 00014D44 | 11 | 8 | 0 | 3 | 8 |
| BrumaWorld | 0001C318 | 56 | 45 | 0 | 11 | 0 |
| BravilWorld | 0001C319 | 80 | 66 | 1 | 13 | 39 |
| AnvilWorld | 0001C31A | 57 | 38 | 2 | 17 | 15 |
| LeyawiinWorld | 0001C31B | 67 | 48 | 2 | 17 | 23 |
| CheydinhalWorld | 0001C31C | 64 | 49 | 0 | 15 | 1 |
| SkingradWorld | 0001C31D | 56 | 41 | 0 | 15 | 0 |
| ICTheArcaneUniversity | 0002C107 | 60 | 54 | 0 | 6 | 31 |
| ICMarketDistrict | 0002C108 | 57 | 50 | 0 | 7 | 25 |
| ICArboretumDistrict | 0002C109 | 72 | 65 | 0 | 7 | 18 |
| ICTalosPlazaDistrict | 0002C10A | 100 | 92 | 0 | 8 | 35 |
| ICElvenGardensDistrict | 0002C10B | 68 | 61 | 0 | 7 | 27 |
| ICTempleDistrict | 0002C10C | 59 | 52 | 0 | 7 | 25 |
| ICArenaDistrict | 0002C10D | 52 | 45 | 0 | 7 | 14 |
| ICImperialPrisonDistrict | 0002C10E | 42 | 38 | 0 | 4 | 24 |
| ICImperialPalace | 0002C10F | 58 | 50 | 0 | 8 | 23 |
| KvatchPlaza | 00032AFE | 72 | 56 | 0 | 16 | 1 |
| ChorrolWorld | 0003633E | 57 | 40 | 1 | 16 | 0 |
| AnvilCastleCourtyardWorld | 00038D48 | 52 | 48 | 0 | 4 | 16 |
| ICImperialPalaceMQ16 | 0004A250 | 53 | 44 | 0 | 9 | 23 |
| ICTempleDistrictMQ16 | 0004A251 | 60 | 53 | 0 | 7 | 25 |
| KvatchEast | 0005CF61 | 59 | 44 | 0 | 15 | 0 |
| KvatchEntrance | 00071F7C | 65 | 52 | 0 | 13 | 1 |
| TGTempleOfTheEmperorZero | 00091268 | 300 | 299 | 0 | 1 | 76 |
| E3Kvatch | 00097CDA | 85 | 71 | 0 | 14 | 3 |
| Total | | 2,001 | 1,654 | 14 | 333 | 542 |

The readings the code rules out, scored over the same 2,001 cells (Measured by every walker):

| Reading | Hidden | Cells that change |
|---|---|---|
| The engine's (above) | 1,668 | |
| CELL DATA 0x08 ignored | 1,654 | 14 |
| Own children only, no persistent references | 1,669 | 1: ICTalosPlazaDistrict (6, 15), kept drawn by ACHR 000C4A3C |
| Type 10 never read (Fallout 3 to Skyrim) | 1,674 | 6: SENSPalace 4, SETheFringe 2 |
| Type 10 never read and no persistent references | 1,677 | 9 |
| No remap gate | 18,830 more in the other 54 worlds (of their 31,569 cells) | |
| Truncating or floor key, type 10 always read, own type 8, deleted, disabled not counted, ignored, NAME unchecked | 1,668 | 0 |

The ten official plugins change no hidden cell. Only Knights.esp holds a WNAM-child gridded cell (an AnvilWorld override
with one reference, drawn alone and merged); DLCFrostcrag, DLCVileLair and Knights key persistent references to drawn
grids only; no override changes DATA bit 3. The three master-owned references the plugins override in the children
(DLCFrostcrag 0002DB86 and 0002C3D0, DLCVileLair 000094B1) are persistent, none deleted, each at its master position
(the design review's count). The merged official order hides the same 1,668.

## 7. BMT's model

- `CellRecord.HiddenLandQuadrants` is `LandQuadrants.All` or 0 for every gridded cell of an Oblivion world
  (`CellLinkageHandler.ApplyOblivionRemapCull`, in the parse's TES4 branch, whatever the plane scope says). A world
  remaps when its WNAM resolves in the collection (`IsLandRemapped`; a WNAM cycle counts as remapped). The list is
  `ReferenceLists`: each cell's `PlacedObjects`, counted for the cell its `OriginCellFormId` names, and each reference
  of the world's persistent cell keyed by its position wherever BMT's redistribution put it, by round half to even
  (`PersistentGridOf`, Fallout 3's branch; BMT truncated before the Oblivion remap cull package). DATA bit 3 is read on
  gridded exterior cells only.
- The heights the TES4 rule gives a cell stay: the cull is a draw rule. The walk reads heights, not the mask, as the
  engine's collision stays.
- Merges. `RecordCollection.MergeWith` keeps the overriding cell's mask (MergeCellPair), and an Oblivion plugin parsed
  alone culls by its own references only. The Oblivion branch of `ApplyParentLandRulesToMergedRecords` (the World tab
  with a Load Order and both profilers) runs the cull again over the merged references and the overriding CELL record's
  DATA, after the plane step and for a dump preview too, and copies each cell whose mask changes, since the merge shares
  cells with the plugins' parses. That follows the engine's load: an ESP's records at startup, then LoadCell, which
  never reloads a loaded CELL record (the gates Read; the ESP startup listing and the override-DATA rule Inferred).
- Consumers, all game-agnostic and unchanged: the 3D terrain (no main draw, shadow or reflection of an all-hidden cell;
  its mesh is still built), picking, the 2D map's layers, detail tiles and water masks (kept water only: SA-9),
  framing, the World Map's grid-lookup tiebreak, the cell panel's "Hidden Land Quadrants" row, the Records tab's
  property tree (the overriding parse's mask for a merged cell: that tab runs no land rule), `world preview` and `render
  world-terrain` (a selection whose cells are all hidden refuses with "The selected region has no visible terrain.").
- Not changed: the TES4 terrain rule, grass, the dmp-to-esm planner (it writes XCLC byte 8 from
  `LandHideFlags`, which Oblivion never stores), and `LoadOrderSelectionView`, which no product path builds for
  Oblivion.

## 8. Stated approximations and Open items

| Id | What BMT does | Engine | Retail effect |
|---|---|---|---|
| SA-1 | Counts a cell's type 8 references and a type 10 group after its type 9 | an ESM: never type 8; type 10 only before type 9 or alone | 0: no exterior type 8 group, no "9, 10" order |
| SA-2 | Counts fresh deleted references, NAMEs naming no bound object, 0x4000 ones (and ignored ones if mapped) | none listed | 0 of 20,267 own and 1,486 persistent references |
| SA-3 | Keys every reference of the persistent cell, its type 9 group's included | an ESM never loads that group | 0 such references |
| SA-4 | Reads the stored data of a fresh load | run-time references, the COC path, a re-attach after the list empties (section 4) | ICTalosPlazaDistrict (6, 15) depends on its NPC's position at load |
| SA-5 | Compares whole grid integers | the 32-bit key keeps 16 bits a grid | none: only coordinates beyond 134,217,728 units differ |
| SA-6 | A plugin parsed alone culls by its own references; the merge culls again | the game loads the whole order | no official plugin's lone view differs from the merge; see below |
| SA-7 | Applies the 1.2.0416 rule to every Oblivion master | the Xbox 360 2006-2-13 and the 2006 PC executables were not read (Assumed the same) | the Xbox 360 master's exterior cells have no world yet |
| SA-8 | Holds the TES4 rule's terrain: own LANDs that are not relics, the nearest ancestor with cells, none where the root has no LAND | the root's LAND in every child cell, else the -2048 grid | 212 drawn cells show their own LAND (175 unlike the root's, up to 2,624 units); 161 hidden cells walk on their own heights; 3 lack the -2048 collision plane |
| SA-9 | The water follows the engine's has-water rule (exterior-cell-water-20261027.md): 542 of the 1,668 hidden cells keep water, drawn over the hidden land in 3D and 2D, and the other 1,126 show none | water kept iff XCLW-or-0.0 lies above the loaded LAND's minimum (section 5) | 3 drawn cells keep water on BMT's own LAND where the root's is dry (SA-8); 0 hidden cells |
| SA-10 | Places grass as before over a hidden cell | the builder runs before the cull; where its geometry hangs is unread | grass may float where the land is hidden, as in Fallout 3 to Skyrim |
| SA-11 | Draws nothing in a hidden cell | the distant LOD there is unread for Oblivion | holes around the city worlds |
| SA-12 | A WNAM cycle counts as remapped and is culled by its list | FindLandDataInFile would recurse forever | none |

SA-6 has two blind spots, as in Fallout 3 to Skyrim: a plugin parsed alone whose child world names a parent it lacks is
not remapped and culls nothing, where the game, with the master, culls it; and a merge whose parent world sits in a
missing master likewise culls nothing (the cull's twin of `landscape-default-plane-20261026.md` SA-16). No official
plugin lacks the parent of a child world it holds, so neither changes a retail cell.

SA-8 is the next Oblivion terrain package's to close (the root ancestor's LAND in every child cell, as the engine loads
it); SA-9 is closed by the water-over-hidden-land package (exterior-cell-water-20261027.md), posted with this one.

Open: the x87 rounding mode at the key's `fistp` in play (Inferred round to nearest); the ESP startup listing path
(Inferred); what a plugin's deleted or moved override of a master reference does to the list (0x0044E15D unread); grass
placement and distant LOD over a culled cell; the attach gate 0x0057BAC0 that defers Attach3D; the SW/SE/NW/NE naming of
quads (not needed); the interior meaning of DATA bit 3 (0x004CA6F0, 0x004CBE50; not needed); the Xbox 360 2006-2-13 and
2006 retail PC executables.
