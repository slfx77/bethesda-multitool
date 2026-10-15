# Arena walk masks, the swimmer, the climb and the stale eye target, read from ACD.EXE (2026-10-13)

**Sources.**
- **Executables:** ACD.EXE v1.07, A.EXE v1.06 and v1.04 as rebuilt MZ images by `TestOutput/arena-exe-re-20261007/` (v1.07 `c8c91c7e...`, v1.06 `488baa3e...`, v1.04 `c2cec367...`).
- **Investigator:** `TestOutput/arena-walk-masks-re-20261013/` (`REPORT.md`; the B7b verifier's MZ loader, unicorn harness and data readers copied as `scripts/wm_mz.py`, `wm_emu.py`, `wm_data.py`, plus `wm_rig.py` and the checks `wm_c1_masks.py`, `wm_c2_swim.py`, `wm_c3_frames.py`, `wm_c3b_underwall.py`, `wm_census.py`, `wm_c7_extra.py`, `wm_xversion.py`, `wm_c9_zero.py`; `wm_run_all.py` regenerates everything in one process; `out/wm_tables.json`, `wm_masks.txt`, `wm_listings_v107.txt` and the receipts).
- **Independent verifier:** `TestOutput/arena-walk-masks-re-verify-20261013/` (`REPORT.md`; its own listing, its own Python model of the body test `scripts/vw_model.py` written from FB3A..FCF6, its own synthetic-level rig and census code; `vw_run_all.py` regenerates everything in 75 s; `out/vw_*.json`, `vw_list_F400_FD00.txt`, `vw_inputs.json`). Binding where the two differ; its twelve corrections C1..C12 are marked.
- **Landing package:** `TestOutput/arena-walk-collision-20261013/` (`NOTES.txt`, `receipts/`: `oracle.py` drives the verifier's model for the synthetic expectations, `mirror.py` mirrors the staged C# as a self-check), section 10.
- **Retail data:** GLOBAL.BSA (`345385c1...`) plus the loose files; the final *CEILING state of every .INF from the B7b verifier's `v_ceiling_emulated.json`, read only. Python under `-I`, one process at a time, under 1 GB; nothing built or launched.
- **Addresses** are image-relative `SEG:OFF` in v1.07, DGROUP 3BA0. Native frame: x WEST, y DOWN, z SOUTH, 128 units a voxel. "Eye" is DGROUP:C3D2, the eye's height above the base floor. This document extends `docs/formats/arena-light-and-walk-20261010.md` (sections 3.2, 3.4 and 3.6 there summarize it).
- **Labels.** [READ] from the code, [EMULATED] the game's instructions run in unicorn, [MEASURED] retail data, [INFERRED] reasoning.

**Rig** (both): a synthetic level puts a 128 x 128 MAP1 plane at segment 6000 (D806) and a FLOR plane at 7000 (CCD0). In memory FLOR holds the stored word plus the EMS frame [9030] (0000:A653..A68C adds it on load and removes it around a save; [9030] from INT 67h AH=41h at 0000:5D17), and CCCE = 0x0C00 + the frame; frame 0xE000 unless stated. The A8EF hooks are null as in the static image; 0000:DA8E (the view-table update) is stubbed to RET (it touches no walk variable). One frame, as read [C1]: F57C runs the E39F countdown first, then lcall [C3B4] = 2826:0002, whose movement path reaches F8DD at 2826:0D59 and then the move test F478, then F9C4, then CCBC + 1. (The investigator's frames ran the move, then the countdown: correct for everything but the hover count.)

## 1. The body test: per-kind masks [READ, EMULATED]

0000:F697 -> FB3A builds a 16 x 16 grid of 8-unit cells (DGROUP:929E) over the voxel holding the tested point, the point's cell being ((x & 0x7F) >> 3, (z & 0x7F) >> 3) (F6C6); for each of the nine voxels around it FB81 / FBE0 decide a kind and FC5B stamps that kind's mask, a neighbor's shifted 11 cells away from it (the player's table at DGROUP:E7B8: +/-11; entities flagged by E3A1 use E7EE: +/-13). The point is blocked when its cell is stamped (a negative stamp, al < 0). The result is constant over each 8 x 8 cell (16,384 points x 2 cases, 0 differ).

**The masks** (DGROUP, 256 bytes each, dumped by both): E3A2 full; E4A2 the diamond |2cx - 15| + |2cz - 15| <= 8 (40 cells, 32 units from the centre to each tip); E5A2 the band |cx - cz| <= 3 and E6A2 the band |cx + cz - 15| <= 3 (100 cells each). Cells (cx, cz) are counted in the NATIVE frame, so computing the bands in BMT's document frame would swap them.

**The kinds** (MAP1 word w; FB81 reads MAP1 only, so FLOR flats never collide):

| Voxel | Mask | Address |
|---|---|---|
| wall (w < 0x8000, both bytes equal) | full | |
| raised platform | full when FB81 blocks it (`docs/formats/arena-light-and-walk-20261010.md` 3.3) | FB81 |
| 0x9 transparent wall | full only while bit 0x100 is CLEAR | FC33..FC42 |
| 0xA edge plate | full (the whole voxel, not just the plate) only while bit 0x100 is SET | FC22..FC31 |
| 0xB door | full while (w & 0xF00) == 0, stamp 0xB0 | FC44..FC55 |
| 0xD diagonal | E5A2 with bit 0x100 clear (the band from (column-min, row-min) to (column-max, row-max), along the diagonal BMT draws for that bit), E6A2 with it set | FC0E..FC20 |
| 0x8 flat in MAP1 | E4A2 when bit 0x200 is clear and the @FLATS entry's F bit 0 is set (the F byte at record + 3, read at F2CC..F2D3); bit 0x200 (set at load, 25CA:0200..022C, on a low byte found in the 50-byte ITEM[32..81] table at C954, which starts all 0xFF, so unset slots match 0xFF) makes it an entity and free | FBE0..FC0D |
| 0xC, 0xE, 0xF | none | FC44 -> FC57 |

So a Full mask stamped from a neighbor is exactly the 40/41-unit square of the B7b doc (free offsets 40..127 and 0..87, a 40 x 40 corner), but nothing else is square: a collider flat blocks the walker's centre inside its diamond in its own voxel plus an 8 x 16-unit sliver at the midpoint of each shared edge of the 4 edge neighbors, and nothing from the diagonal neighbors; a ring of 8 collider flats blocks exactly the cells (0,7) (0,8) (15,7) (15,8) (7,0) (8,0) (7,15) (8,15) (a true square body would block 48, 40 of them different); an edge plate with bit 0x100 at (-1, 0) blocks columns 0..4 (80 cells); a 0xD005 diagonal at (-1, 0) blocks 29 cells, rows 8..15 with columns max(0, row - 14)..min(4, row - 8), row 15 being columns 1..4 [C3: the investigator's description gives 30], and at (+1, +1) 23.

**The zero-stamp quirk** (FBD9 `mov cl, al`, FC5B) [READ, EMULATED]: the stamp value is the word's low byte (0x9, 0xA), (0x80 | index) + 1 for a flat, or the low byte of the last compared value for a platform; a blocking voxel whose stamp value is 0 blocks nothing and CLEARS earlier stamps (a 0x9000 centre with a wall at (-1, 0) leaves 0 cells blocked; adding a wall at (+1, 0) gives 80, later table entries re-stamping; 0xA100 at (-1, 0) erases the (-1, -1) wall). A collider flat index of 0x7F or 0xFF also stamps 0 ((0x80 | i) + 1 wraps). No retail word reaches it (0 of 686 platform pairs at any eye from 60 up; no transparent, edge or flat zero stamp). A model without the quirk agrees on 1,725 of 3,000 random neighborhoods.

**Controls** [EMULATED]: the verifier's 3,000 random 3 x 3 neighborhoods (player and entity bodies, eyes -25..120, C398, C39A and D80C varied, a 40-word vocabulary): the emulated 256-byte grid equals the model in every cell and every stamp value, 3,000 of 3,000, and al = grid[cell] 3,000 of 3,000. Whole-pattern near misses: BMT's former kinds 472, a true 40-unit square body 974, a point body 654, the player with the entity shift 1,257; the inverted transparent bit 1,903, the inverted edge bit 1,754, doors never blocking 2,235, swapped bands 1,823, a diagonal as the whole voxel 1,851, a collider flat as the whole voxel 1,694, the entity bit ignored 2,790. The investigator's 301 emulated cases agree in every cell and stamp (BMT's former kinds 216 of 301, a square body 267, a point body 208).

## 2. Swimming [READ, EMULATED]

Below the base eye the body test reads FLOR, not MAP1: F6AF..F6BD set ES = CCD0 when E3A1 = 0 (the player) and C3D2 < 60, and FB88..FB97 stamp the full mask on every voxel whose in-memory FLOR word is below CCCE, that is every voxel that is NOT a chasm (chasm ids 0x0C..0x1F at frame 0xE000, 0x0C..0x2F at frame 0xD000: the upper bound depends on the EMS frame; ids from 0x20 wrap below CCCE at 0xE000). MAP1 is never read by the body test while swimming, so a swimmer stays in its pool and passes under walls whose FLOR is a chasm; the climb test and the jump check do read MAP1 below 60 [C6]. Swim stamps carry the loop counter 9..1.

- **Controls:** the verifier's 1,500 + 1,500 random FLOR neighborhoods with junk MAP1 at frames 0xE000 and 0xD000: the exact grid 1,500 of 1,500 each time; near misses at 0xE000: BMT's `IsChasm` (ids 0x0C..0x0E) 1,070, MAP1 also tested 903, the FLOR rule at eye 60 too 168, no swim test 118. The investigator's 38 cases agree (BMT's `IsChasm` fails only on synthetic ids 0x0F..0x1F).
- **Under a wall** (emulated end to end): a corridor of chasm voxels (10..12, 10) with a wall 0x0101 over (11, 10): moving +x from (10, 10)'s centre the swimmer passes through (11, 10) into voxel 12 at eye -25. Control (the verifier's): with (11, 10) a floor and air, and the heading outside the climb window, it stops at offset 84.
- **A pool's free square:** a chasm at (10, 10) surrounded by floor leaves exactly cells 5..10 x 5..10 free at eye -25 (220 blocked); a MAP1 wall over the chasm changes nothing; a chasm at (11, 10) too gives 190 blocked, free to cx 15 on rows 5..10; at eye 60 nothing is blocked.

## 3. The climb [READ, EMULATED]

A move refused below eye 60 can climb out (F955..F9C3, entered from each of F478's three tests: the full move, then x only, then z only):

- The refused test's own delta picks the axis (|dx| >= |dz| picks x, so a tie picks x), and the heading C3DA must lie in [axis - 0x10, axis + 0x0F] of 512 per turn (0 = +z south, 0x80 = +x west, 0x100 = -z, 0x180 = -x): +x 0x70..0x8F, -x 0x170..0x18F, +z 0x1F0..0x0F, -z 0xF0..0x10F; 32 of 512 headings, continuously [-11.25, +11.25) degrees. One heading serves all three tests.
- The tested point must be clear under the MAP1 rules at eye 60 (F96E..F981): a wall beyond the edge refuses the climb, a wall at the diagonal neighbor does not.
- C39A bit 0x4000 must be clear: the player is in the boat (2294:0DF2 sets it when the boat flat, *ITEM 14 of MWN.INF, boatqurt / boatside, is taken off MAP1; a jump clears it at 2826:0244 and puts the boat back).
- The eye rises +6 a frame, +24 with C398 bit 0 (set at 0000:4632..4645 when the player byte [01A8] = 6 or [01A9] = 0xC9; their meaning INFERRED); at 60 it is clamped and E39F = 6 holds it: no fall for the clamp frame and 5 more [C1: 6 frames counting the clamp frame], so the walker can step out.
- **Frames to 60** (all four pits emulated by the verifier): interior wet (eye -25) 15, dry pit (-80) 24, city wet (-50) 19, wilderness wet (-10) 12; fast 4 / 6 / 5 / 3 (0.82, 1.32, 1.04 and 0.66 s at the 18.2 Hz cap).
- **Controls:** every heading x 4 directions, 2,048 of 2,048; near misses: a symmetric inclusive +/-0x10 2,044, [-0x0F, +0x10] 2,040, +/-0x20 1,916 [C7: not 1,924], the x axis without the 0x80 turn 1,920, any heading 128. Ties and per-test deltas: 797 of 797 random oblique moves. The discriminating tie control (`vw_c3c_tie`): a move (8, 8) from (87, 64) with a heading in the +z window does not climb and the z-only test moves; a ties-to-z reading would climb.

## 4. Falling and the centre pull [READ, EMULATED]

A fall frame that ends below 60 and does NOT land moves the position 16 toward the voxel's centre (FAB1..FAD2 -> FB21): an offset below 50 gets +16, above 78 -16, otherwise it snaps to 64 (128 of 128 offsets; a <= 50 / >= 78 reading 126). A landing frame goes FA69 / FA9A -> FADA and sets the target without pulling [C2: emulated: eye -22 at speed 4 lands at -25 with x unchanged]. Falls from a floor reach the centre before landing at every entry offset.

## 5. The stale eye target [READ, EMULATED]

F9DF..F9F9 -> F73B: while the eye is at least 60, FLOR is never read under a non-zero MAP1 word, so the previous target E8BC stays, except under a word whose two bytes are equal, which F9F0 (`cmp ah, al`, before F73B's own bit-15 test) gives 60, bit 15 or not (re-read from v1.07 for the walker-state review, 2026-10-15). Emulated (the verifier's 44 walks; the investigator's 37): from the floor the walker crosses water at eye 60 under a non-collider flat, an entity flat, a collider flat through its free part, an edge, 0x9105, an open door, 0xC005, a walked-under platform and a diagonal's free half; a collider flat on the center line blocks. From a platform (eye 73) the walker FLOATS at 73 over the same voxels, water or floor. Controls: air over water falls (minimum 40, landing -25); air from the platform falls to 60. F73B's ceiling branch (top + 60 > D80C, `ja`) cannot be reached by walking, because FB81 blocks first (`jae`).

## 6. Doors [READ]

- **The player** never opens a door by walking (F6E4 skips the player: al = 0xB0 and the word unchanged). It opens one by clicking it from within one voxel on both axes (2826:09DE..0A42: |dcol| < 2 and |drow| < 2); the click is refused in cities (C398 bit 2 -> 2826:0A4C) and while any of 0xE00 is set (2826:09F2). A LOCK-listed door (the MIF LOCK chunk, 2826:0AAB) needs a key; when [05CA] bit 0 is set, 2826:0AE6..0B14 makes one pick roll per door (the tried list at DS:0F88) and success clears the lock [C5].
- **The animation** (0000:CD60..CE31): stage = nibble >> 1 (0..7), bit 0 = closing, held at stage 7 while the player is within 2 voxels on both axes, then closing; a closing door re-opens when the player comes back within 2 voxels [C5]; it advances only while drawn.
- **Creatures** open doors by walking into them (F6DC..F738: E3A1 != 0 and C39A mask 2 OR 0x200 into a door), but E8C2 is written at FC48 for every door EXAMINED, before the state test, so a creature opens the last door examined [C4: not the last stamped]; emulated: a closed door at (-1, 0) and an open door at (+1, 0) let the creature through, set 0x200 on the open door and leave the closed one shut. Creature-only quirk: a stamp of 0xB0 from a diagonal with low byte 0x30 or 0xB0 (retail 39300577.mif L00 (8, 3) 0xD030; 12 retail diagonals) or a collider flat at index 0x2F (116 retail flats) reads as a door at F6E0.
- **0000:1FEF** is a far routine on an entity struct (x at +0, z at +4) that ORs 0x200 into the doors of its 3 x 3 neighborhood (callers not traced).

## 7. Retail census [MEASURED; the verifier's figures]

Populations: I = the 271 MIF levels with an INFO chunk (each through its own .INF); K = the 455 MIF levels without INFO minus BLANK.MIF (a 128 x 128 test map with 251 doors and 237 diagonals) = 454 city blocks, through a city .INF (the verifier MCN.INF; the collider counts are the same through TCN.INF and DCN.INF, measured by the landing package); W = the 70 WILD###.RMD chunks (MWN.INF; the collider index sets are identical in MWN, DWN, TWN, MWS and MWR). G (the 256 generated cities) is the investigator's alone and NOT verified.

| Kind | I | K | W | The game | BMT before 2026-10-13 |
|---|---|---|---|---|---|
| transparent, 0x100 clear | 2,939 | 4,867 | 1,211 | blocks | blocks |
| transparent, 0x100 set | 140 | 306 | 0 | passes | blocked |
| edge, 0x100 set | 0 | 46 | 0 | blocks the voxel | passed |
| edge, 0x100 clear | 20 | 686 | 4,059 | passes | passes |
| door (all stored closed) | 2,243 | 0 | 0 | blocks until clicked | passes (still: a stated choice) |
| diagonal, band E5A2 / E6A2 | 650 / 797 | 0 | 0 | a 100-cell band | the whole voxel (156 cells differ) |
| MAP1 flat with F bit 0 (collider) | 2,225 | 5,196 | 18,701 | a 40-cell diamond | passed |
| flat entity / no F bit 0 | 4,129 / 6,764 | 0 / 2,985 | 0 / 2,219 | passes | passes |
| FLOR flat with F bit 0 | 8 | 0 | 0 | never collides | never collides |

- No-F-bit flats in K: 2,985 (the investigator's 2,982). City lamps (flats 29 and 30) are F:1 in MCN, DCN and TCN: they collide by day and by night.
- **Chasms:** I 30,915 cells (ids 0x0C 9,097, 0x0D 16,075, 0x0E 5,743; no dry pit with a low byte; 12 wet cells carry one and stay wet); W 30,173. The game's compare and BMT's `IsChasm` disagree on 0 retail words. Chasm borders I 33,986 (excluding 102 off-level neighbors).
- **Swimming under walls:** 6,422 interior chasm cells lie under MAP1 walls (ids 0x0C 2,772, 0x0D 3,266, 0x0E 384) in 55 levels; they form 191 swim components (4-connected chasm cells holding an under-wall cell), 171 of which join two or more open-water regions (41418704.mif L01 joins 93). 983 and 897 are the per-level under-wall counts of 39950681.mif L01 (BGATE2.INF) and 40852494.mif L01 (ELDEN2.INF), not component sizes; START.MIF L00 has 136 (for example (9, 1): MAP1 0x1919 over FLOR 0x0D00).
- **Trapped components:** exactly two have no climbable border, both unreachable: 40852494.mif L01 at (0, 64), 36 dry cells under platform word 0x703D, and RANDOM1.MIF L03 (11, 11), one cell under 0x1B1B. WILD056.RMD is all water (4,096 cells) with no border inside its own chunk. No reachable retail pit traps a swimmer.
- **Over chasms** (the stale target): I flats 35 + 16 (crossed directly + collider flats crossed through their free part), platforms walked under 19 / stood on 275 / blocked 423, diagonals 3; W flats 435 + 16, platforms walked under 111 / stood on 298. Examples: 42026882.mif L01 (10, 44) 0x8012 over lava 0x0E00; wild030.rmd (54, 3) 0x8031 over 0x0D00; 41649375.mif L01 (52, 12) 0x1C10 (bottom 65) over 0x0C00; palace3.mif L00 (18, 28) 0xD021.
- **LOCK:** 512 interior records: 345 on doors, 120 on walls, 5 on platforms, 2 on diagonals, 40 off the level.
- **Not reproduced** by the verifier: the investigator's climbable borders 17,089 (the report never defines how far the tested point is pushed: 17,422 with the point one cell past the free square, 17,081 at the far cell; the conclusion, no reachable retail pit traps a swimmer, holds) and the floating count I 651 (542 with 4-adjacency, 678 with 8-adjacency; W 17 and the 6 walked-under platforms reproduce).

## 8. Cross-version [READ]

The routines F478, F57C, F60A, F697, F73B, F913, F9C4, FB21, FB3A, FC5B, CD60 and 1FEF (the verifier's 12; the investigator's 22 share 11 of them, all but F913, and add F649, F6C6, F955, FA06, FA62, FAB1, FB81, FBE0, FC22, 2826:09DE and 2826:0AAB) occur exactly once in v1.06 and v1.04 with the DGROUP fields and the DGROUP segment constant wildcarded; 2826:0AAB and 1FEF differ only in DGROUP addresses. The four masks (1,024 bytes) and both neighbor tables are byte-identical (v1.06 DGROUP:E214 / E62A / E660, v1.04 DCD6 / E0EC / E122).

## 9. Corrections (the verifier against the investigator)

- C1: the frame runs the countdown first, then the move, then F9C4; the 6-frame hover counts the clamp frame.
- C2: the centre pull skips landing frames.
- C3: 0xD005 at (-1, 0) blocks 29 cells, rows 8..15 with columns max(0, row - 14)..min(4, row - 8) (row 15 is 1..4); the investigator's description gives 30.
- C4: creatures open the last EXAMINED door, not the last stamped one.
- C5: a locked door gets one pick roll when [05CA] bit 0 is set; the click is refused in cities; a closing door re-opens when the player comes near.
- C6: MAP1 is read below eye 60 by the climb test and the jump check; only the body test and the eye target ignore it.
- C7: the +/-0x20 near miss scores 1,916, not 1,924.
- C8: BMT's `ArenaFlatRules` applies NO snow deletion (it is not a rule); use the declarations as they are.
- C9: the diamond and both bands contain the centre cell (8, 8), so every non-None shape closes a voxel's centre, not only Full.
- C10: with BMT's displacement standing in for the heading, a +x move toward a clear floor edge always climbs, so the under-wall control needs a destination blocked at eye 60 or a direction more than 11.25 degrees off the axis.
- C11: the climb's heading stand-in is the requested displacement's direction, held fixed for all three tests, while each test takes its axis from its own delta.
- C12: the BMT defect's "85 units under the floor" is the feet; the eye was 25 under.
- The investigator's recommended door wording ("the walker opens each door it reaches, as the game's creatures do (F6DC)") is rejected: F6DC is not player behavior.

## 10. What BMT does (landed `c090808f`)

Package `TestOutput/arena-walk-collision-20261013/`; the verifier's section 4 is its brief. `ArenaVoxelCollision` (the world viewer's walk collision for every Arena level):

- **Shapes** (`ArenaWalkShape`: None, Full, Diamond, BandMain, BandAnti) in NATIVE cells, cx = floor((x_n mod 128) / 8), cz = floor((z mod 128) / 8), x_n = 128 W - x_doc; per voxel at an eye of 60 or more (`ShapeAt`): a wall Full; a raised platform Full when `ClassifyPlatform` (FB81) blocks it at that eye; 0x9 Full without bit 0x100; 0xA Full with it; 0xD BandMain (bit clear) or BandAnti (set); 0x8 the Diamond when the declaration is a MAP1 flat (no 0x200, not an `IsEntityByte`; `ArenaFlatRules.Declarations`, the lamp swap included) whose @FLATS entry has F bit 0, else None; 0xB None (doors passable, a stated choice); 0xC, 0xE, 0xF and air None; off the level Full. The collider flats need the level's .INF (the constructor's optional `inf` and `map2Chunk`, passed by `ArenaWorldSceneBuilder.Collision`); without one every flat passes, as before.
- **Blocked(point, eye)** (`IsBlocked`): the point's own voxel off the level, or some (dx, dz) in {-1, 0, 1}^2 whose shape holds (cx - 11 dx, cz - 11 dz). Swimming = an eye below 60 - 1e-3 (`SwimTolerance`): every voxel that is not `IsChasm` (off-level included) Full and every chasm None, MAP1 ignored. `ResolveHorizontal` keeps the full, x-only, z-only order; for Full shapes this is exactly the former 40/41 corner rule.
- **The climb**, inside `ResolveHorizontal` and only while swimming: h = the native heading of the requested displacement (512 a turn), held for all three tests [C11]; each refused test takes its axis from its own native delta (ties x); admitted when ((floor(h + 1e-4) - axis) mod 512) is in [-16, +15] (`ClimbAdmits`) and the destination is not Blocked at 60 by the MAP1 shapes. The rise is instant.
- **Ground:** at an eye of 60 or more, a raised platform is stood on at its top when its bottom is at or below the eye and (wilderness, or top + 60 <= D80C), else 0, and any other non-zero MAP1 word gives 0 even over a chasm (the stale target, stateless); FLOR is read where MAP1 is 0 at 60, or at any eye below 60: a non-chasm voxel its floor (the confirmed defect fixed: `Ground` used to return null there and the Shared camera kept the eye 25 under the floor), a chasm 0 on its rim (Blocked at a swimming eye) and its depth elsewhere; `Ground` returns null only off the level.
- **IsOpen** = !Blocked(the voxel center, floor + 60) [C9], keeping the former clause that a start voxel's floor is not a chasm below 0 (read literally, the rule would call a pool voxel open; kept by owner ruling 2026-10-14, never open in water, and a start point in a chasm opens at the open voxel nearest it, `91fba648`).
- **Stated choices** (the type's remarks): doors passable ("BMT has no click verb; the game blocks a closed door until clicked within one voxel (2826:09DE..0A42), and its 345 LOCK-listed doors need a key or a pick roll"); the stale target stateless, the base floor 0 (exact floating needs per-walker E8BC state in the Shared provider contract; this also replaces F73B's ceiling branch, which the former code gave the voxel's floor); swimming under walls allowed; the climb's displacement standing in for the view heading (exact walking forward, not strafing or backpedaling), instant, with no hover, fast climber or boat; the rim at 60 standing on 0 where the game starts the fall at once and pulls the walker to the centre; off-level voxels Full; the zero-stamp quirk not modeled; FLOR ids 0x0F..0x1F floors (no retail word carries one).
- **Not modeled:** the jump's refusal below eye 60 or over an air chasm (2826:01F1..0211; only Shared could refuse it), water walking, levitation, creatures' 24-unit bodies and their door opening.
- **Tests:** `ArenaWalkMasksTests` (synthetic; each expectation from the verifier's model through `receipts/oracle.py`): every kind's cells and their near misses, the 11-cell shift (80, 29, 23, the ring of 8), the bands in the document frame, the swimmer's 220 / 190 cells and the 1e-3 tolerance, the under-wall run (13 steps of 20 west, ending at native 1,604) and its C10 control, the climb (heading 0x80 climbs, 0x60 stays; exactly 32 headings per axis; the tie and C11 controls), the rim and stale grounds, a climb through the Shared camera at pin 206d7629, `IsOpen`. `ArenaWalkMasksRetailTests` (Bucket B) pins the census of section 7 through `ShapeAt` (K through TCN.INF, W through TWN.INF). No existing walk or collision test changes its expectation.
- **Superseded for the walker** by `TestOutput/arena-walker-state-20261014/` (`b3336942`; Shared `5ccfb852`): the eye target E8BC held per walker, the climb tested against the view heading C3DA and rising 6 a frame in place, the six-frame hover E39F, and the jump refused in the hover, below eye 60 and over an air chasm (2826:01DB..0211). The stateless members described above still answer callers that hold no walker (the start pose, `IsOpen`).

## 11. Open

- The meaning of C398 bit 0 (the fast climber), C39A bit 2 (the creature door gate) and [05CA] bit 0 (the pick-roll gate); the CD6A player hook; the callers of 0000:1FEF.
- Water walking (C39A bit 0 from the effect bit [05BE] & 0x80; eye target 60 over water while the eye is at most 62, FA13) and the boat: not modeled.
- G (the generated cities' census) is unverified; the definitions behind 17,089 and 651.
- Start headings of levels other than START.MIF may change where a heading run meets a passable 0x9105, a blocking 0xA105 or a collider flat (re-check any accepted Arena capture other than arena-start).
- Ground truth from a DOSBox capture of a climb and a stale crossing (owner-run, not attempted).
