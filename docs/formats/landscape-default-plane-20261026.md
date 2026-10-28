# The flat default landscape plane (TESObjectLAND::CreateLandscape): Fallout 3, New Vegas, Skyrim, Oblivion

2026-10-26. Read and emulated in five executables by three investigators, then checked claim by claim by an independent
verifier: 80 of 86 claims CONFIRMED, none REFUTED, 6 UNVERIFIED (FO3NV-A14 and FO3NV-B6 Inferred, SK-B4-lod not read,
OB-A6 partly read, OB-C1 and OB-C2 on binaries not reachable). Package and receipts:
`TestOutput/flat-default-land-20261026/` (RE reports `re-fo3fnv/`, `re-skyrim/`, `re-oblivion/`, verifier `verify/`,
design `DESIGN.md`, measurements `design/scripts`, `staging/p01_package_pins.py`, review measurements `review/`).
Claim ids below are the RE reports' (FO3NV-*, SK-*, OB-*), each with its label there.

Builds read: New Vegas X360 2010-8-22 MemDebug (PDB names), New Vegas PC 1.4 (runtime rebuild), Fallout 3 PC 2021,
Skyrim LE TESV.exe 1.9.32 (.map names; SE agrees, SK-C-se), Oblivion PC 1.2.0416.

## 1. Which cells draw it

In a worldspace that does not remap its LAND, every gridded exterior CELL the engine loads draws a LAND:

- A CELL without a LAND record: TESObjectCELL::GetLand creates a LAND, and LoadVertices runs CreateLandscape, then
  Attach3D (FO3NV-B1, SK-B1, OB-B1; Read, Skyrim also emulated).
- A LAND without VHGT: LoadVertices lays the same grid down and the LAND's own VNML, VCLR, BTXT, ATXT and VTXT load
  over it as their DATA bits gate them (SK-B2, OB-B2 Read; Fallout 3 and New Vegas Inferred, FO3NV-B6, UNVERIFIED).
- A grid with no CELL record near the player: NewCell makes an exterior cell (has-water set, XCLW unset) and GetLand a
  LAND for it (FO3NV-B8, SK-B3-no-cell-record; Oblivion's creators Open). BMT does not draw these (section 8, SA-12).

A world remaps its LAND (TESObjectLAND::SetCell sets 0x400) when Fallout 3, New Vegas or Skyrim WRLD PNAM bit 0 is set
and its WNAM parent resolves, and in Oblivion when its WNAM resolves (OB-B0). A remapped cell loads its source's LAND
over the same grid; the flat grid stays where the source has none (CLAUDE.md, "Child-worldspace terrain").

## 2. Geometry, height, normals, colors

- Four quads of 17 x 17 vertices at 128 units, one per quadrant (FO3NV-A1, SK-A2-geometry, OB-A1).
- Height: the cell's own world's DNAM default land height, no parent recursion, in Fallout 3 and New Vegas (FO3NV-A2:
  own 1000 under a parent of 500 gives 1000) and in a Skyrim world that does not remap (SK-A3-height); else
  TESWorldSpace::InitializeData's -2048.0. A remapped Skyrim cell reads its source's (GetDefaultLandHeight recurses
  through GetParentWorld(PU_LAND)). Oblivion has no DNAM and draws -2048.0 always (OB-A0, OB-A1).
- Normals (0, 0, 1) (FO3NV-A3, SK-A4-normals, OB-A2).
- Vertex colors (1, 1, 1, 0) (FO3NV-A4, SK-A4-colors, OB-A3). InitLandscape writes the same value over every color of a
  LAND without the VCLR bit; a VCLR color loads as (r, g, b) / 255 with alpha 1.0 (Skyrim 0x00508644, Oblivion
  0x004C7385), so alpha tells the two apart. What the land shader does with that alpha is unread.
- Triangulation: Fallout 3, New Vegas, Skyrim and Oblivion all draw the alternating checkerboard. Skyrim: its triangle
  list (SK-A2-triangles). Oblivion: OB-A9 finds its checkerboard triangle list unused for drawing; the strip
  MakeLandTriStrips copies instead decodes to the same checkerboard on 256 of 256 squares (review/engine r02,
  Measured). Fallout 3 and New Vegas: as BMT already draws them (TerrainSurfaceTopology). A flat grid is coplanar, so
  the diagonal changes no height, but a LAND without VHGT keeps its own colors and layer weights, whose interpolation
  inside a square does depend on it. BMT's 3D view draws all four with it since 2026-10-27
  (landscape-triangulation-20261027.md); the 2D map still interpolates bilinearly inside a square, in every game.

## 3. The default land texture

Each engine builds its default land texture in code, never as a form, and binds it as the base of every quadrant
without BTXT, for every ATXT with FormID 0, and on the plane (FO3NV-A5 to A8, SK-A5-*, OB-A4):

| Game | Diffuse | Normal | Source |
|---|---|---|---|
| Fallout 3, New Vegas | `textures\landscape\DirtWasteland01.dds` | `DirtWasteland01_N.dds` | `Landscape\` + INI sDefaultLandDiffuseTexture (code default; every shipped Fallout_default.ini repeats it) |
| Skyrim | `textures\landscape\Dirt02.dds` | `Dirt02_N.dds` | `Landscape\` + sDefaultLandDiffuseTexture:Landscape, code default, set by no shipped INI (SK-A5-ini-defaults) |
| Oblivion | `textures\landscape\Default.dds` | `Default_n.dds` | the code literal `Default.DDS`; the land shader derives `<name>_n` (OB-A4; OB-A6 partly read) |

BMT bound Skyrim's Dirt01 and Oblivion's TerrainHDDirt01 until 2026-10-26. Both pairs ship in the games' texture
archives, so file presence cannot tell them apart; the code read and its emulation do.

The engine binds a quad's own textures only: a plane's quads have zero layer slots and zero per-vertex layer weights
(FO3NV-A8, SK-A5-binding, OB-A4), so no neighbor's layer reaches a plane's edge.

Tiling: the engines' land UV block is 16 (Fallout 3, New Vegas, Oblivion) or 24 (Skyrim) per cell; how the land
shaders use it is Open. BMT tiles every terrain cell 8 times (SA-1, owner call O-6).

## 4. Hiding

TESObjectLAND::Attach3D culls quad q of a LAND that is not remapped only by TESObjectCELL::GetHideLand: XCLC byte 8
bit q, and in Skyrim the cell's own world's WRLD DATA 0x10. The empty-reference cull tests the remap bit first, so it
never hides a plane of a world that does not remap (FO3NV-B2, SK-B4-cull). Oblivion culls no plane (OB-B1). Collision is
built before the cull, so a hidden plane still collides.

The Oblivion remap cull package (oblivion-remap-cull-20261027.md) added Oblivion's own cull of a remapped (WNAM child)
LAND to BMT: all four quads of the LAND of a world whose WNAM resolves, when the cell's object list (+0x48/+0x4C) is
empty or CELL DATA has 0x08. Oblivion.esm: 1,668 of the 2,001 gridded cells of its 30 WNAM children. The list's
composition is Read: the cell's own references and the world's persistent references keyed to its grid. A plane lies
only in a world that does not remap, so the cull never hides one.

## 5. Water, grass, LOD

- Water: on a cell's first load the loader sets has-water to (lowest land vertex < GetWaterHeight()), which is -FLT_MAX
  without the flag; for the plane the lowest vertex is the plane's height (FO3NV-B9, SK-B4-water, OB-B4 (2)). The plane
  keeps its water exactly when it lies below the water; the stored has-water bit decides nothing for an exterior (CELL
  Load forces it on: exterior-cell-water-20261027.md). Measured with BMT's former every-cell water: The Pitt 10 and
  Skyrim LabyrinthianMazeWorld 16 hidden planes showed water the game drops.
- Grass: none on the default plane: Skyrim (SK-A6-grass) and Oblivion (OB-A8) Read; Fallout 3 and New Vegas Inferred
  (FO3NV-A14, UNVERIFIED). New Vegas WastelandNV's two LANDs without VHGT hold DATA and VCLR only, so no grass layer
  either way.
- Distant LOD under or beyond a plane: Open (SK-B4-lod not read).
- Skyrim: CreateLandscape takes its LoadedLandData from Request, which reuses a released one first, and only the
  constructor (0) and the two VHGT branches write its base height at +0x918C. So a LAND drawn without VHGT on a
  recycled LoadedLandData (a GetLand-created one and a PNAM bit 0 child's over a source grid without LAND included)
  sits at the default height plus the base that object's last LAND left; a fresh object adds 0 (SK-B5: mechanism Read
  and Emulated; in play Inferred, frequency Open).

## 6. Retail census (each base master parsed alone, as BMT parses it)

From the plugin bytes by `staging/p01_package_pins.py`, a model of BMT's rule (section 7) written apart from the C#:
planes under a LAND without VHGT / without a LAND record (with a reference, near authored content) / islands without one.

| Master | Planes | Under a LAND | Without a LAND | of which referenced / near | Islands | Hidden whole |
|---|---|---|---|---|---|---|
| Fallout3.esm | 918 | 172 | 746 | 197 / 549 | 849 | 0 |
| FalloutNV.esm | 896 | 407 | 489 | 112 / 377 | 244 | 0 |
| Skyrim.esm | 780 | 154 | 626 | 36 / 590 | 444 | 16 (LabyrinthianMazeWorld, DATA 0x10) |
| Oblivion.esm | 1,557 | 1,028 | 529 | 103 / 426 | 175 | 0 |

New Vegas: every child of WastelandNV stores PNAM 0x0004, so its 736 cells without LAND heights over WastelandNV tiles
with heights draw no WastelandNV terrain: 525 hold the plane at the child's DNAM 1000.0 and 211 are islands. Oblivion:
30 CELLs without XCLC sit at grid (0, 0) of their block (BMT's ApplyStructuralCellClassification), and the 579
pre-release relic LANDs (uncompressed, no layers) all sit in WNAM children. LANDs with DATA alone: Fallout3.esm 10,
FalloutNV.esm 6, Skyrim.esm 8, Oblivion.esm 318 (all compressed; review M1).

## 7. BMT's model

- `LandHeightmap.Origin` names a heightmap no record stores: `EngineDefaultNoLand` (a CELL without a LAND record),
  `EngineDefaultNoHeights` (a LAND without VHGT, its own visual data kept beside it) and `EngineDefaultRemapped` (a PNAM
  bit 0 child over a source grid without LAND). `IsEngineDefault` is true for all three; the grid is the 1,089-vertex
  heightmap at offset height / 8 with zero deltas and no provenance stamp.
- `CellRecord.HasLandRecord`: a LAND record belongs to the cell, VHGT or not. The parse takes it from every LAND header
  the group structure parents (`EsmRecordScanResult.LandToCellMap`) and every extracted LAND, Oblivion's relics
  excepted; the Load Order view from each winning LAND identity.
- `CellLinkageHandler.ApplyEngineDefaultPlanes` lays the plane in each gridded cell of a world that does not remap: under
  a LAND record without heights always, without one when the cell holds a reference (its own children, or a world
  persistent reference keyed to its grid) or authored content lies within Chebyshev distance 2
  (`LandlessCellPlaneRadius`, owner call O-2: a display bound, the engine draws the plane wherever it loads the cell).
  Authored content is a grid with LAND heights, a LAND record or a reference; a plane is never authored.
- `EngineDefaultLandScope` says what a collection can know about its LAND: `None` for a memory dump (no plane; the
  PNAM source LAND and the cull still run), `Plugin(masterCount)` for a plugin parsed alone (a plane without a LAND
  record only under the CELLs it owns, owner call O-3; none in a world whose parent it lacks), `LoadOrder` for the
  Load Order view and merges. The view (a Fallout 3, New Vegas or Skyrim plugin's World Map) lays none under a cell
  with two surviving LAND identities or owned by a missing master, and none in a world whose parent a missing master
  may hold (SA-10); a merge carries no master list and is taken as complete (SA-16).
- Merges: MergeCellPair lets the base LAND through an override's plane without a LAND record; the merged helper drops
  every plane a plugin's parse laid and lays them again over the merged worlds (Oblivion included); a dump preview lays
  none.
- Consumers: the 3D view (its terrain mesh, so its walk too) and the 2D map (heightmap and textured layers, picking) draw
  the plane; a plane without layers of its own takes the default texture alone, no neighbor's layer at its edge; water
  follows section 5. The 2D textured layer draws a cell only when it has terrain, in every game and in a dump, as the
  3D view does: a gridded CELL without terrain no longer gets a default-texture tile.
  Framing, capture subjects, the record reports and exports (owner call O-5: planes excluded and labeled) and the
  dmp-to-esm planner ignore it. The World Map's cell panel shows a "Terrain Source" row with what draws and the stated
  approximations.

## 8. Stated approximations and open questions

| Id | What BMT does | Engine |
|---|---|---|
| SA-1 | Tiles every terrain cell 8 times, the plane included (O-6) | UV block 16 or 24 Read; shader use Open |
| SA-2 | A neighbor LAND still blends toward a plane on its own side | Read: the plane side takes no neighbor layer (BMT matches) |
| SA-4 | The has-water recompute applies to every exterior cell of the four games over the heights BMT holds (exterior-cell-water-20261027.md); closed | Read |
| SA-5 | No distant LOD under or beyond a plane | Open |
| SA-6 | LAND DATA gates are not modeled | Read; 0 cells in the four official orders |
| SA-7 | Skyrim's stale LoadedLandData base is not modeled: every Skyrim plane, the PNAM remapped default included, is drawn at the default height | A recycled LoadedLandData adds its last LAND's base (SK-B5: mechanism Read and Emulated; in play Inferred, frequency Open); Skyrim.esm 780 planes, the merged official order 2,978, no remapped default in either |
| SA-8 | A non-finite DNAM height draws at -2048.0 | Read (NaN overwrites); 0 worlds |
| SA-9 | Visual data merges per component | Read (whole LAND); 0 official overrides |
| SA-10 | The Load Order view (a Fallout 3, New Vegas or Skyrim plugin's World Map) missing a master draws no plane where that master may hold the LAND or the world's parent | the engine refuses such orders |
| SA-11 | Islands beyond the bound draw nothing (O-2) | drawn when loaded; FO3 849, NV 244, Skyrim 444, Oblivion 175 |
| SA-12 | Grids without a CELL record draw nothing, no water either (O-4) | NewCell near the player (FO3/NV/Skyrim Read, Oblivion Open); water-covered apron grids Skyrim 3,990, FO3 at least 1,659, NV at least 2,097 |
| SA-13 | A LAND with DATA alone is a LAND record (the NoHeights plane) | Read |
| SA-16 | A merge (RecordCollection.MergeWith, then ApplyParentLandRulesToMergedRecords: an Oblivion plugin's World Map with a Load Order, and both profilers) carries no master list and is taken as complete: with a master missing, a CELL that master owns may draw a plane over that master's LAND, and a world whose parent only that master holds draws planes where it would remap | the engine refuses such orders |

The bound is a display compromise, not a player's view: a player loads a plane on every LAND-less grid within two cells,
CELL record or not, and BMT draws only the CELL-record share of that ring. The review measured the NoLand planes against
the grids without a CELL record within two cells of authored content: Fallout 3 746 against 4,503 (17%), New Vegas 489
against 4,195 (12%), Skyrim 626 against 3,670 (17%), Oblivion 527 against 7,833 (7%, before the two XCLC-less cells).
In a world hidden whole, where a plane only collides, the bound removes an invisible floor (Apocrypha's 9,689 islands).
Vertex alpha: BMT carries (1, 1, 1, 0) exactly; its terrain shaders read RGB only.
