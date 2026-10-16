# The games' own automap colors: Arena (ACD.EXE) and Daggerfall's town automap (FALL.EXE), read 2026-10-14

**Sources.**
- **Investigator:** `TestOutput/automap-colors-re-20261014/REPORT.md`, recovered from the agent's transcript on
  2026-10-15 after the TestOutput wipe (its output receipts were not recovered; `scripts/run_all.py` regenerates them).
- **Binding verifier:** `TestOutput/automap-colors-re-20261014-verify/REPORT.md`, recovered the same way
  (`scripts/v_run_all.py` regenerates its receipts). Verdict CONFIRMED WITH CORRECTIONS: every color rule reproduces
  with the verifier's own loaders, decoders and 16-bit and 32-bit unicorn rigs, nothing imported from the investigator;
  its corrections C1 to C12 override the investigator, and its `bmt_changes` items 1 to 12 are the rules below.
- **Implementation:** `3ad7b93d`, package `TestOutput/automap-colors-layer-20261015/` (NOTES section 3: the deviations
  D1 to D11; section 9: the review fixes R1 to R3).
- **Labels** (the reports'): [READ] code at the stated address; [EMULATED] the executable's own bytes run in unicorn;
  [MEASURED] counted over retail data; [INFERRED] reasoning beyond those.
- Arena addresses are image-relative `SSSS:OOOO` in ACD.EXE v1.07 (Ghidra's dump adds 0x1000 to the segment:
  `0000:303C` is `FUN_1000_303c`), DGROUP 3BA0. Daggerfall addresses are linear VAs in FALL.EXE 1.07 unless 1.0 is named.

**Verdict.** Arena: a voxel's automap color is a pure function of the world kind, the MAP1 word, the FLOR word, the
level's .INF ids and one per-cell seen byte, decided by two cell readers (`0000:303C` for interiors and cities,
`0000:3161` for the wilderness) as indices into AUTOMAP.IMG's own palette. Daggerfall: the town automap draws each RMB
automap code through a 26-byte table as a PAL.RAW index, with no fog of war. The Daggerfall dungeon and interior
automap has no color table: it is the 3D renderer seen from above (section 11). BMT draws both games' rules as an extra
2D map layer (section 12).

## 1. Arena: the automap screen [READ, EMULATED]

- `0000:2CFE` opens the screen: it copies the .INF's LEVELUP id (DGROUP:C932) to A866 and its LEVELDOWN id (C933) to
  A865, loads `automap.img` (DGROUP:6646) and fades to AUTOMAP.IMG's embedded palette, at image + 12 + the header's data
  length (`2D9D..2DB4`).
- `0000:2F6D` draws 42 rows by 60 columns, each cell 3 x 3 pixels, column 0 (east) on the right and row 0 (north) at
  the top. Pass 1 fills each cell; pass 2 (the smoother `23F1:02D1`, skipped in the wilderness) blends gray wall pixels
  of different intensities. Over 45 whole emulated windows pass 1 equals the model picture with 0 pixels differing;
  at a uniform seen value of 0x15 pass 2 changes 0 pixels, and with random seen values 27,026 (the control; verifier
  A9).
- The seen map (128 x 128 bytes) holds 0, 7, 0x0E or 0x15. A level load fills it with 0x15 for the wilderness and,
  after loading the level's AUTOMAP.NN record, for a city too; an interior keeps its record (`0000:3503`; world class:
  interior 2, city 1, wilderness 0; verifier A10). So a city always shows at full intensity, and so does a fully
  explored interior.

## 2. Arena: the interior and city reader `0000:303C` [READ, EMULATED]

s is the cell's seen byte, w its MAP1 word (type `w >> 12`), and the FLOR word is compared as stored (section 4). In
order (verifier item 1):

| Test | Color (palette index) |
|---|---|
| column or row outside the MHDR width and depth, or negative | none |
| s = 0 | none |
| w > 0 with high byte != low byte (a raised platform) | band(0xF4) |
| type 9 (transparent wall) | none with bit 0x100 (walk-through), else gray |
| type 0xA (edge), either value of bit 0x100 | gray |
| type 0xB (door) | 0x4A |
| types 0xC, 0xD (diagonals), 0xE, 0xF | none |
| otherwise (w = 0, a type 8 flat, or a solid wall, high byte = low byte), FLOR below 0x0C00 | the wall color for a solid wall, else none |
| FLOR = 0x0C00 (dry chasm) | band(0xF4) under a solid wall, else band(0xD4) |
| FLOR = 0x0D00 (wet chasm) | band(0xB4) |
| any other chasm word (lava 0x0E00 and the rest) | band(0x94) |

- gray = 0x3F - (s >> 1); band(b) = b - (0x15 - s), drawn when the signed result is at least the signed (b & 0xC0)
  (`0000:30E8..3150`). Not "while it stays inside its 64-color block": the two readings agree for s from 0 to 0x20 and
  differ on 4,516,968 of 16,777,216 cells above it (verifier C3); the game only produces 0, 7, 0x0E and 0x15.
- The wall color (`0000:3825`): id = w & 0x3F; equal to LEVELDOWN gives 0x97, else to LEVELUP 0x95, else one of the 16
  MENU ids 0x4A, else gray.
- The player's own cell draws the arrow glyph 0x96. MAP2 is never read.
- Emulated against the model: every MAP1 word x 23 stored FLOR words x seen {0, 7, 0x0E, 0x15} x 3 EMS frames,
  18,087,936 cells, 0 mismatches; every seen byte, 16,777,216 cells, 0; the id precedence, 393,216 cells, 0 (verifier
  A2).

## 3. Arena: the .INF ids [READ, MEASURED]

- An id is the value of the .INF loader's texture counter DGROUP:A86A when the keyword is parsed. The counter starts at
  1 (`0000:ECE2`), so an id is BMT's 0-based texture slot plus 1, the number a solid wall's low byte holds. `*LEVELUP`
  goes to C932, `*LEVELDOWN` to C933 and `*MENU n` to C917[n], all reset to 0xFF first (`0000:EC64..ECA2`); the keyword
  table DGROUP:E35B is matched by prefix (verifier A5).
- The parser has no section gate (`0000:ECD8..ECF8`, `EEF7`): DAGOTH1.INF and DAGOTH2.INF load 11 images before any `@`
  header, so their ids are LEVELUP 28 and LEVELDOWN 27, not 17 and 16. The control: 42026882.MIF levels 0 and 1 each
  hold exactly one wall byte 27 (stairdwn.img) and one 28 (stairup.img) and no 16 or 17. The investigator's interior
  census was 4 cells off for this reason (verifier C1).
- The 11 city .INFs share one MENU table and declare no LEVELUP or LEVELDOWN; the 8 wilderness .INFs share the MENU ids
  8, 9, 10, 11, 12, 14, 46, 47, 51 and 52 and ITEM 15 = flat 37 (verifier A7). So the automap does not depend on which
  climate or weather .INF a city or a wilderness uses.

## 4. Arena: the chasm compare [READ, EMULATED]

The loader adds the EMS frame F (`[9030]`) to every FLOR word in memory (`0000:A653`; the save writer subtracts it,
`A665..A68C`), and the readers compare against CCCE = 0x0C00 + F (`A49C`), unsigned. So a FLOR word is a chasm exactly
when 0x0C00 <= stored < 0x10000 - F; the frame-aware model matches 18,087,936 of 18,087,936 cells at frames E000, D000
and C000 with words up to 0xFFFF (verifier C4). Retail cannot see the difference: the largest stored FLOR word is 0x0E00
in interiors and 0x0D00 in cities and the wilderness, so on every retail word the test equals stored >= 0x0C00.

## 5. Arena: the wilderness reader `0000:3161` [READ, EMULATED]

Used when `[C398] & 4` and `[C39A] & 0x200` are both set, which only the wild.mif loader does (`0DAE -> 090A`; the city
loader `0A83` sets `[C398] & 4` only; verifier A4). The seen byte is never read: there is no fog. In order:

| Test | Color |
|---|---|
| outside the level | none |
| w > 0 (any wall or platform) | 0x94 when w & 0x3F is MENU 1, 5, 8 or 9, else 0x30 |
| a type 8 flat whose w & 0x3F is ITEM 15 (flat 37, the dungeon entrance) | 0x94 |
| otherwise, FLOR = 0x0100 exactly (the road) | 0x30 |
| a chasm word (section 4: water) | 0xB4 |
| anything else | none |

In the wilderness .INFs MENU 1, 5, 8 and 9 are the crypt door, the tower door and the two dungeon doors (`tzdcrypt`,
`tzdtower`, `wdungdr1`, `wdungdr2`); taverns, temples, farms, barns and the city gates are plain 0x30. Emulated on
4,521,984 cells with random seen values, 0 mismatches (verifier A3).

## 6. Arena: AUTOMAP.IMG's palette and the colors [MEASURED]

AUTOMAP.IMG (64,780 bytes, sha256 `9871b3d7...3b41`; the Steam install has it only inside GLOBAL.BSA) is a 320 x 200
uncompressed image whose 768-byte 6-bit VGA palette follows its data (image + 12 + data length). Never PAL.COL: it
differs at all 22 drawn indices (0x94 would be (78,61,48) instead of red; verifier item 2). At s = 0x15, promoted
`(v << 2) | (v >> 4)`:

| Meaning | Index | RGB |
|---|---|---|
| wall gray (solid, transparent without bit 0x100, edge) | 0x35 | 130,89,48 |
| raised platform; solid wall over a dry chasm | 0xF4 | 97,85,60 |
| dry chasm | 0xD4 | 20,40,40 |
| wet chasm, with or without a wall | 0xB4 | 109,138,174 |
| any other chasm word (lava), with or without a wall | 0x94 | 255,0,0 |
| door, MENU wall | 0x4A | 146,0,0 |
| LEVELUP wall | 0x95 | 0,105,0 |
| LEVELDOWN wall | 0x97 | 0,0,255 |
| the player arrow | 0x96 | 247,255,0 |
| wilderness: buildings, platforms, roads | 0x30 | 109,69,32 |
| wilderness: crypt, tower and dungeon doors, the ITEM 15 flat | 0x94 | 255,0,0 |
| wilderness: water | 0xB4 | 109,138,174 |

Under the map window the game shows the parchment: AUTOMAP.IMG index 5 (170,130,81) on 13,318 of its 22,680 pixels.

## 7. Arena: the retail census at s = 0x15 [EMULATED, MEASURED]

Every cell through the shipped readers, the model against the emulation 0 cells apart (verifier A12; corrected
interior figures C1):

| World | Levels | Cells | 0x35 | 0xF4 | 0xB4 | 0xD4 | 0x94 | 0x4A | 0x95 | 0x97 | 0x30 | none |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| interiors | 271 | 520,721 | 253,094 | 35,172 | 15,822 | 5,999 | 5,602 | 2,318 | 129 | 86 | | 202,499 |
| city-kind (every .MIF level without INFO) | 455 | 517,389 | 89,991 | 10,384 | 15,888 | | | 5,698 | | | | 395,428 |
| wilderness, loose files first (the verifier's population) | 70 RMD | 286,720 | | | 29,764 | | 24 | | | | 34,210 | 222,722 |
| wilderness, the 70 shipped chunks (BMT's pin, D1) | 70 RMD | 286,720 | | | 31,972 | | 24 | | | | 34,768 | 219,956 |

- The city-kind bucket is every .MIF level without INFO: 455 levels, 428 of them 20 x 20 building-block templates
  (BSBD, MGBD, TVBD and the like), plus WILD.MIF (16,384 cells, all undrawn), which the game loads with the wilderness
  flags (verifier C12).
- START.MIF level 0: 0x35 1,494, 0xB4 264, 0xF4 41, 0x4A 14, 0x95 1, none 686. 42026882.MIF levels 0 and 1 each hold
  one 0x95 and one 0x97.
- Rival readings scored against the emulated game on the same cells (cells differing; verifier item 6): solid walls
  always wall-colored 6,422 (the walls over chasms); type 0xD drawn as walls 1,684 (0xC and 0xD, 1,969); a raised
  platform over a chasm taking the chasm color 717; edges drawn only with bit 0x100 708; walk-through transparent walls
  drawn 449; transitions and menus by the high byte & 0x7F 18; the interior reader in the wilderness 38,808; every
  wilderness MENU wall red 196.
- Retail cannot separate (0 cells each), so these rest on the reads and the synthetic emulation: exact chasm words
  against chasm ids (the 12 chasm words with a low byte, 0x0D02, all lie under platforms), "only FLOR ids 0x0C to 0x0E
  are chasms" (no retail FLOR id is above 0x0E), and the wilderness road by the FLOR high byte (every wilderness FLOR
  word with high byte 1 is exactly 0x0100, 26,643 of them) (verifier A13).

## 8. Arena: transitions and menu walls (the markers) [READ, MEASURED]

The automap's wall id rule (`0000:3825`) agrees with BMT's own modulo-64 texture lookup, so `ArenaLevelMarkers` now
matches transitions and menu walls on w & 0x3F against the 1-based ids, LEVELDOWN first. That changes exactly 18 walls,
all on BLANK.MIF level 0, whose 66 walls are the only retail walls with a low byte of 0x40 or more (verifier item 5;
their ids 0x5F, 0x64, 0x73 and 0x74, the investigator's 2.8). Over the 726 levels: LEVELUP 129 and LEVELDOWN 86,
exactly on the 0x95 and 0x97 cells; menu walls 5,522; doors 2,494; the former high-byte rule finds 5,504 menu walls. How
the game ACTS on a menu wall whose low byte is 0x40 or more was not read (open item O3).

## 9. Arena: the other executables [READ, EMULATED]

The automap routines are instruction-identical in A.EXE v1.06 and v1.04 (24 routines, one structure-signature hit each
but the 4-instruction A49C), while their DGROUP variables move (C357 -> C1C9 in v1.06 and BC8D in v1.04; D806 -> D678 /
D13C; 9030 -> 8E9A / 8964; A865 and A866 -> A6CF, A6D0 / A193, A194; C917 -> C789 / C24D), as do the call
displacements. With each build's own variable map both readers match v1.07 on 1,572,864 of 1,572,864 cells each
(verifier C2).

## 10. Daggerfall: the town automap [READ, EMULATED, MEASURED]

- **Where.** `sub_26904` opens the town automap `sub_27A10` in an exterior, which refuses with "Automap not available
  here." when `[[195BDC] + 0x22]` is 4, 7, or 9 and above. `[195BDC]` = `[195AC4] + 0x47` (0x8D977), so the byte is the
  location record header's byte 105; it equals the MAPTABLE location type on 15,251 of 15,251 locations (near misses:
  byte 104 1,539, exterior +49 751). 9,373 locations have a town automap (byte 105 of 0, 1, 2, 3, 5, 6 or 8) and 5,878
  do not (verifier B4).
- **What.** `sub_27E4F` draws an 80-row by 150-column window of the composed automap (each block's 64 x 64 codes, block
  (row, col) at composed row h - 1 - row, as RE-30 reads it), 2 x 2 screen pixels per automap pixel. A code of 0, 250 or
  251 draws nothing; any other code v draws the palette index at byte `0x17A103 + v` (1.0 `0x169FD7`; one reference
  each, 0x28054 and 1.0 0x27C71). The 26-byte table is byte-identical in both builds (verifier B1):
  `00 f0 4d f0 f0 f0 f0 f0 f0 f0 f0 f0 65 f0 f0 65 c7 4d 4d 4d 4d 4d 4d 4d 4d 4d`.
- **Code 117** reads past the table (byte 0x17A178): index 3, which lies in the sky range the game rewrites in play
  (entries 1 to 31 at 0x3562D, 0x35AAF from NIGHTSKY.COL and 0x869E9; 255 at 0x35A55 and 0x86A62), so it shows the
  CURRENT sky entry 3, and PAL.RAW's entry 3 is only its first value (12 pixels, WEAPBS00.RMB in 4 villages of region
  0; verifier C7). Codes from 26 up other than 117, 250 and 251 never occur; they would read past the table too
  (0x17A11D, code 26's byte, is the dungeon automap's first-open flag; verifier C8).
- **Palette.** PAL.RAW (768 bytes, 6-bit VGA), loaded at 0x4FEC7 and set through 0x4FF2E -> 0x12D851. No DAC writer is
  reachable from the automap on any non-fatal path (verifier C6, B6); 27 indirect calls stay unresolved, so the DAC
  state at entry is INFERRED. ART_PAL.COL is close but not equal: 1 to 3 a channel apart at the drawn indices.
- **No fog.** `sub_888C2` copies the RMB's automap (block + 0x8CB) byte for byte, and nothing else writes the buffer
  (verifier B3).
- Emulated: `sub_27E4F` in a flat 32-bit rig on 81 cases (72 synthetic ones covering every code, 9 retail town
  windows), 0 pixels differ; drawing 250 and 251 differs by 12,744 pixels (verifier B2). The player marker 0x91 blinks
  on the BIOS tick's bit 3; the notes use 0x92 and 0xF4.

| Meaning | Codes | Index | PAL.RAW (6-bit) | RGB |
|---|---|---|---|---|
| shops and services | 1, 3, 4, 6 to 11, 13, 14 | 0xF0 | 47,21,6 | 190,85,24 |
| guilds and temples | 12, 15 | 0x65 | 17,31,48 | 69,125,195 |
| taverns | 16 | 0xC7 | 21,29,12 | 85,117,48 |
| houses and the palace | 2, 17 to 25 | 0x4D | 17,15,10 | 69,60,40 |
| code 117 (the sky entry 3, by day) | 117 | 0x03 | 63,51,24 | 255,207,97 |

A code is the sub-block's building type plus one at the sub-block's origin pixel on 7,169 of 7,630 over all 920 RMBs
(slot-weighted 407,490 of 413,085); the flipped-row reading gives 2,434 of 4,077, so the control discriminates
(verifier C10).

Census over the 15,249 composed locations (the two width-0 taverns load nothing), 45,425 slots and 657 RMBs (verifier
B5 and item 11):

| Population | 0x4D | 0xC7 | 0xF0 | 0x65 | 0x03 | undrawn |
|---|---|---|---|---|---|---|
| every composed location | 31,085,728 | 3,025,701 | 1,590,406 | 655,610 | 12 | 149,703,343 |
| the 9,371 the game opens a town automap in | 30,465,472 | 3,025,701 | 1,584,422 | 655,610 | 12 | 126,253,295 |

Codes present: 0 to 4, 6 to 24, 117, 250 and 251 (code 5 never occurs).

## 11. Daggerfall: the dungeon and interior automap [READ]

There is no color table: in dungeons and building interiors `sub_26904` renders the scene with the main 3D renderer
(`sub_27035` calls 0x12A870 with eax = 2, `render_frame(2)`, the main view's call) from a camera above the player
(`sub_27781`: offset (0, -0x600 in dungeons and -0x400 elsewhere, 0), pitch 0x200, yaw step 0x10), filtering objects
in `sub_83EDF` (it tests 0x200, 0x400 and 0x80, then 0x2BC and 0x800: the investigator reads the last two as 700 units
vertically and 2,048 horizontally; the verifier confirmed the constants, not those semantics; verifier B7). Colors are
the textures as the renderer draws them, so the engine-faithful 2D counterpart is the textured top view (design slice
D2).

## 12. What BMT does (`3ad7b93d`)

Arena:
- `ArenaAutomapIds` and `ArenaAutomapColors` (`Core/Formats/Arena/ArenaAutomapColors.cs`): the ids of a level's .INF
  (`FromInf`: slot + 1, ITEM 15) and the two readers as pure functions (`InteriorColor`, `WildernessColor`, `WallColor`,
  `Gray`, `Band` with the signed compare, `ColorAt` with the bounds rule, the chasm compare with the EMS frame as a
  parameter), `IndexPlane` and `Census`.
- `ArenaAutomapPalette`: AUTOMAP.IMG's palette, loose first, then GLOBAL.BSA, 6-bit, promoted; it refuses a component
  above 63 (D8), and an I/O error, denied access or a malformed file becomes a reason, never an exception (review fix
  R3).
- `ArenaAutomapRaster` (`Core/Rendering/Level2D`): the one RGBA expansion the world layer (1 pixel a voxel) and the CLI
  (3) share; undrawn cells are transparent.
- Explore > Maps (`ArenaWorldMapBuilder`, `ArenaWorldSource`): the layer `arena.automap`, "Automap (game colors)", on
  every map level, generated city, wilderness window, chunk and random dungeon level. One raster at 1 pixel a voxel,
  column 0 (east) on the right as the plane rasters draw it, HIDDEN by default (the plane rasters stay the default
  picture), in no exclusive group, above the three plane layers and below the markers; every cell at s = 0x15; the
  wilderness through the wilderness reader. It is built only with the palette and the level's .INF, since the game
  never draws a level without its .INF (D9).
- CLI: `classic map export --colors automap` writes `<stem>[_Lnn]_automap.png` at the game's 3 pixels a voxel
  (`--scale` overrides), the game's pass 1 without the parchment, the arrow and the notes, with a report line (scale,
  reader, .INF, palette residency, cells per color, undrawn); with `--location` it writes a generated city's; a level
  whose .INF does not read is reported "not written", and no AUTOMAP.IMG fails the command
  (`ArenaMapRenderer.RenderMifAutomap`, `RenderRmdAutomap`, `RenderGeneratedAutomap`).
- `ArenaLevelMarkers` matches walls by the automap's ids (section 8), and the scene readers' markers row
  (`ArenaSceneMarkers`) states that rule in its `transitionRule` (review fix R2).

Daggerfall:
- `DaggerfallPalRaw`: PAL.RAW, 768 bytes, 6-bit, promoted; another length or a component above 63 is refused.
- `DaggerfallExteriorAutomap`: `GamePaletteIndex` (the table; 117 gives 3; 0, 250, 251 and every other code past the
  table draw nothing, D5), `IsShownInGame` (header byte 105 in {0, 1, 2, 3, 5, 6, 8}: the byte FALL.EXE reads rather
  than the MAPTABLE type, which retail cannot tell apart, D2), `GameColorKey` (the five rows above), `CodePlane`,
  `GameIndexPlane`, `GameColorRaster` (transparent where nothing is drawn) and `DescribeGameColors`.
- Explore > Maps (`DaggerfallExteriorMapBuilder`, `DaggerfallWorldSource`): the layer
  `daggerfall.exterior.automap-game`, "Automap (game colors)", between the diagnostic automap and the blocks, only with
  a readable PAL.RAW and a location type the game shows. Where it exists it is VISIBLE by default and supersedes the
  diagnostic layer `daggerfall.exterior.automap` ("Automap (diagnostic hues per code)"), which is then a hidden
  checkbox (`MapLayer.SupersedesLayerIds`: neither drawn nor hit-tested while the game layer shows); both are plain
  checkboxes, so the automap can be hidden altogether. Elsewhere (types 4, 7 and 9 to 14, or no readable PAL.RAW) the
  diagnostic layer stays the only automap, visible. This follows the owner's standing rule of 2026-10-13 (the engine's
  behavior is the default where it is known) and the verifier's item 8 (the game colors replace the hues, the hues
  behind an option): D3, review fix R1. A block's Inspection lists "Automap (game colors)": what the game draws of the
  block per color of the key (D4).
- CLI: `classic block export` draws its RMB automap PNG in the same colors by default (`--colors automap|diagnostic`),
  with the PAL.RAW of the directory BLOCKS.BSA sits in and no location gate, since a lone block has no location;
  undrawn codes are transparent, and the hues come back with a printed reason when PAL.RAW is missing or unreadable
  (`DaggerfallBlockRenderer.RenderGameAutoMap`). Its ground grid and RDB plan PNGs keep their hues.

## 13. Assumed, deviations and open

- D1: the verifier's wilderness census is the loose-first population of a played install (WILD001..004.RMD lie loose,
  written by the game on leaving a city); BMT pins the 70 shipped chunks from GLOBAL.BSA (section 7).
- D6: no AUTOMAP.NN reader. The saved automap is 16 slots of 0x2004 bytes (a u32 level key, 64 notes of 64 bytes and
  4,096 bytes of 2-bit seen codes); the game packs four cells a byte with the first cell in the HIGH bits
  (`23F1:034E`) and unpacks the first from the LOW bits (`23F1:037A`, table DGROUP:4730 = 0, 7, 0x0E, 0x15), so every
  save and load reverses each group of four cells (327,680 of 327,680; verifier A11 and item 7). BMT draws s = 0x15
  everywhere, a fully explored map rather than a game state (the investigator's owner decision 2).
- D7: the EMS frame is a parameter, default 0xE000 (DOSBox's and the verifier's census frame); it changes nothing on
  retail. D10: LEVELDOWN before LEVELUP; no retail wall is both. D11: BMT reads WILD.MIF as a city-kind map (no INFO)
  through the interior and city reader, where the game loads it with the wilderness flags (C12); its FLOR and MAP1 are
  all zero, so both readers draw nothing.
- `ArenaInfFile` keeps one `*MENU` per texture line where the game sets every one it reads: NEWTAV.INF's `*MENU 0` and
  `*MENU 5` both name slot 22 and BMT holds only MENU 5. The automap tests membership only, so no color changes (92 of
  the 93 retail .INF files give identical ids).
- Open: O3, how the game acts on a menu wall whose low byte is 0x40 or more; what `[05E4]` bit 0 (the 0xC0000000
  AUTOMAP.NN key) and `[05E6]` = 4 (no reveal stamp, class 0) are; the parchment background as an option (transparent
  today); a raster legend in Shared (its MapLegend holds marker toggles only, so the Daggerfall key is a block's
  Inspection); the Daggerfall dungeon automap's fog and its AMF file; the names of building types 1 and 4 (FALL.EXE's
  list at 0x184180 says Livestock and BlackMarket, with no code reference found); code 117's color by time of day (O6);
  the 27 unresolved indirect calls (O2); FLOR ids as 0-based slots against 1-based walls (O4: "FLOR id 1 = TZNROAD"
  rests on BMT's EmitFloor rule, not re-read); the h - 1 - row composition, taken from RE-30, not re-derived (O5).

## 14. Tests

Synthetic (default suite): `ArenaAutomapColorsTests` (29 interior and 17 wilderness rows, each with its near miss
asserted NOT drawn; the signed band compare against the 64-color-block near miss; the EMS-frame wrap; LEVELDOWN before
LEVELUP; slot + 1 ids from a parsed .INF), `ArenaAutomapPaletteTests` (near miss: the palette after width x height),
`ArenaLevelMarkersTests` (0x4343 is a LEVELUP wall, which the high-byte near miss misses), `ArenaWorldAutomapLayerTests`,
`ArenaSceneMarkersTests`, `DaggerfallPalRawTests` (near miss: an 8-bit copy; 767 and 776 bytes refused),
`DaggerfallExteriorAutomapTests`, `ClassicMapExportCommandTests` and `ClassicBlockExportCommandTests`. Bucket B:
`ArenaAutomapColorsRetailTests` and `DaggerfallExteriorAutomapRetailTests` pin the census of sections 7 and 10 and raw
index-plane hashes (0xFF undrawn, row 0 north), never PNG hashes. They passed in the cycle 19 chain
(`TestOutput/bmt-cycle19-20261016/`: Arena formats 919, Arena worlds 164 with 2 skipped, Daggerfall worlds 101, CLI
1,000 with 3 skipped; 0 failed).
