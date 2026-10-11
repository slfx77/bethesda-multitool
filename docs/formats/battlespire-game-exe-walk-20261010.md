# Battlespire walk metrics and the start drop, read from GAME.EXE (2026-10-10)

**Sources.** GAME.EXE V1.5 (Steam, sha256 `a0729904...0ee3e`), the 45 BS6 levels of BS6.BSA, 3D.BSA and the loose GAMEDATA
meshes. Two investigations did the work: the investigator (`TestOutput/game-exe-walk-re-20261010/`, scripts s01..s09,
e00..e04, m01, m02, a01; receipts e01..e04, m01, m02, a01; dumps d01..d35, `d34_key_listings.txt` holding every cited range)
and an independent verifier with its own LE loader, unicorn harness, BS6/.3D readers and a synthetic .3D writer, importing
none of the investigator's code (`TestOutput/game-exe-walk-re-20261010-verify/`, receipts v00..v11, inputs hashed in
`receipts/inputs.sha256`). Emulation runs the shipped code under unicorn with GAME.EXE's own x87 control word 0x0C7F
(round toward zero, installed by sub_88de8). Ghidra located functions only. Nothing was built and the game was not run.

**Units and frame.** World units = POSI = native / 256 (sub_8767c scales at 0xD96E5..0xD9715). The game frame has y DOWN, so
"above" is a smaller y.

**Precedence.** Where the two reports disagree, the verifier wins. It corrected four things, marked below: the start marker,
the slope limit, two measured figures, and the source of a mask bit.

## 1. The start drop (settled)

- **Marker** [read; CORRECTED by the verifier]. LoadMap sub_22ecc (0x2365C..0x23731) copies the position at [0x3C338C] into
  the player (+7 / +0xB / +0xF). That pointer is the first FLAD whose FILN matches `start` in five characters
  (0x256A5..0x256DD), AND it is written unconditionally by a STRU record of kind 0x65 whose RAWD value is 0 or 666
  (sub_2475b, 0x248FF..0x24911). The STRU write wins when it comes later: on L5 the 'user' FLAD 635 at (333, -23, 20828),
  loaded after 'start' 518, is where the game starts. Four retail records carry the override; on L8OLD (168), FIXIT (1165)
  and L6 (1007) they name the first 'start' anyway, so L5 is the only level where the reading matters. LoadMap writes no
  heading (yaw 0 inferred).
- **Drop** [read, emulated]. y = sub_2ba21(trunc x, y, z) (0x236E3): a vertical segment from 64 above the marker to 1024 below
  it (0x2BA4E sub 0x40, 0x2BA60 add 0x400); best = 10000 (0x2BA86); every object under the root [0x16BFCC] through sub_2cdf9,
  which tests type 6 only, skips objects with mask 0x02 at +0x14 (bit 1; the investigator wrote "bit 2"), keeps the
  SMALLEST hit y (the topmost surface), skips zero normals and truncates toward zero through sub_755a0 (frndint under the
  chop control word). The marker y is returned when nothing beats 10000. The plane test is a sign change (sub_792a0, 0x79346):
  two-sided. The feet stand at the result and the eye 72 above (section 2).
- **Population** [emulated; verifier figures]. Over the 707 start-like FLADs of the 45 levels (7,032 placements): 515 exact, 164
  off by one (float32 plus truncation), 27 no hit, 1 at the sentinel (INSHOP). BARCKIN's hit exactly at y - 64 is ignored by
  the game. 32 of the 34 single-player starts move, by 33 to 108 units (median 65.5). Only seven files are LoadMap
  single-player levels (LEVELS.TXT l1 l3 l2 l4 l5 l6 l8): their feet drop L1 61, L2 55, L3 33, L4 108, L5 63 (from 'user'
  635), L6 42 and L8 80 (v03 `game_sp`); door sub-levels, STRU 0x7A removals and the cell grid change none of the seven.
- **Controls** [verifier v04, float64 exact polygons, within +/-1 of the emulated feet]. The read rule 707/707; first surface
  at or below the marker 679; up-window 48 -> 679, 63 -> 707, 65 -> 705, 128 -> 650; nearest surface 704; no sentinel 706;
  feet at the marker 28; on the 51 non-integer hits truncation 51/51, rounding 28, floor 28. Any down-window of 512 or more
  scores 707, so only the read constant pins 1024. BMT's eye-at-marker start was off by -36..+39 (within 8 on 11 of 32).
- **Normals.** Use the triangle normal (V1 - V0) x (V2 - V0), not the .3D file's stored normal: the file normals put 9 of 707
  drops 1..2 units off (v04).
- **Door arrivals** [read, verifier] copy x/y/z straight from the destination marker with NO drop (sub_4d153); one branch adds
  y += 32 and yaw += 1024. A multiplayer spawn (sub_5dc9b) uses restart (or rstart/bstart on team levels), requires the drop
  to hit within 128 and places the feet AT the marker.

## 2. Eye and body (settled)

- **Eye** [read, emulated]. The camera is (x, y - [0xDA610], z) (0x3D0B8..0x3D0E4) with [0xDA610] = 72: 72 above the feet
  standing, 36 riding, 35 crouched (sub_413d2, by mouse gesture). There is no walking bob (swimming only). The player light
  sits at y - 60.
- **Body** [read, emulated]. Descriptor 0xED6EA holds three spheres (x, y, z, r) = (0, -34, 0, 7), (0, -41, 0, 11),
  (0, -65, 0, 16): centers 34, 41 and 65 above the feet, the body spanning 27 to 81, unrotated, no writer. The count word is
  at +0x18 and the entries at +0x1A. A plane hit is |d| <= r (sub_79710, fabs: two-sided) plus a point-in-polygon or edge
  test. Crouching does not shrink the body (a ceiling at 80 or less still blocks). A wall stops the feet 16.25..16.5 short on
  both faces (verifier v10; the investigator measured 17).
- **Head clearance** [read, emulated]. The ceiling probe spans 62..230 above the feet (0x40314..0x40369); the lowest surface
  there must be at least 90 above the feet (120 swimming at the surface, 45 crouched): a ceiling at 90 refuses, 91 passes.

## 3. Step, snap, slope (settled; the slope CORRECTED)

sub_2c299: (1) a horizontal segment 30 above the feet ([0xD5B90]) refuses a crossing; (2) the ceiling probe; (3) a floor probe
from 32 above to 200 below, topmost; (4) snap onto it when less than 25 below ([0xD5BB4]) or above, else fall; (5) the body
test, sliding on contact.

- **Step** [emulated]. Risers of 27 or less climb on every trial; 28 and 29 climb on some (12/20/22 and 6/16/19 of 30 at
  6/10/14-unit moves: sphere 0's bottom at 27 meets the riser edge first, phase dependent); 30 or more never.
- **Snap** [emulated]. 25 or less below snaps (to the truncated hit); 26 or more falls.
- **Slope** [emulated; CORRECTED by the verifier]. There is no slope constant in the code; the limit depends on the move per
  call: climbs up to 72, 70 and 60 degrees and blocks from 74, 72 and 65 degrees at 6, 10 and 14-unit calls. (The
  investigator's "70 walked, 75 refused" is the 10-unit case.)

## 4. Gravity, speed, jump (settled)

- **Gravity** [read, emulated]. sub_3fa97 adds 0x18800 per second in 1/256 units: 392 units/s^2, capped at 0x3E800 = 1000
  units/s; whole-unit truncated steps; slow-fall cap 60/s. A 400-unit fall takes 49 frames at 30 ms (1.47 s).
- **Speed** [read, emulated]. S = Speed x 435 / 256 (x 456 / 256 on D and C levels); forward S + 128, back (S + 200) / 2,
  strafe S + 100 per second; the walk bit (+0x226 0x40) halves, swimming and the balloon halve again. Speed 50: run 212,
  walk 106, back 142, strafe 184; a D level 277. Per-frame integer truncation makes 6 units per frame 200/s, not 212.
  Effect +0x199 multiplies speed by about 2.1; [0x16FFB0] halves it; [0x16FFD1] zeroes it in the air.
- **Clock** [read]. Miles 200 Hz, +5 ms per tick, dt capped at 142 ms, sub-steps keep each move under 15 units.
- **Jump** [read, emulated]. J = (Spd + Str) / 2 + 120 + Jumping x (J / 2) / 100, x1.5 with effect +0x199: 170 / 212 / 255
  units/s; peaks 36.9 / 57.3 / 83.0 ideal, 27 / 46 / 69 emulated at 30 ms frames. Fall damage above 440/s.

## 5. What collides (settled)

Only type-6 objects collide (sub_2cd20 0x2CD41, sub_2cdf9 0x2CE22, sub_2d109 0x2D12A), two-sided; the OBJD loader makes every
placement type 6 (0x23FE0..0x23FF1). FLATs (0x21, 0x22, 0x6F), lights (7), markers and hidden objects never collide; the only
other type-6 writer is a runtime indicator ([0x16C1F8], hidden). Meshes come from the loose GAMEDATA table first (sub_1409d),
else 3d.bsa; GAME.EXE never opens 3D.BS6 (no such string); loose and BSA copies of a shared name are byte-identical; 161
placements miss in both. Collision uses each .3D's node list (sphere plus plane list): 2,530 meshes, 137,528 planes, 36,135
nodes, 589,822 entries, all valid, u16 = 4 x index, every plane listed; planes outside their node spheres are 110 in 10 meshes
by corners, 184 in 49 by sampled points (the count depends on the test). Monsters use a separate 40-unit check (sub_2b502).
Only the 3 x 3 cells around the player are tested (sub_3de15); cell size is LEVELS.TXT column 10; a 64 x 64-cell bound exists
with no retail record outside it (v11).

## 6. What BMT does

Landed 2026-10-10 (package `TestOutput/classic-walk-metrics-20261010/`): the Battlespire world view (Explore > Maps,
`render classic-world`) opens where GAME.EXE's LoadMap starts the player and walks with GAME.EXE's metrics.

- **The marker** (`Bs6StartMarker`, `BattlespireWorldLevel.StartMarker`): the first 'start' FLAD (5 characters, stored only
  while the slot is empty), replaced by any FLAD whose STRU record of kind 0x65 holds 0 or 666 (stored unconditionally, so
  the last such record wins and a later 'start' never replaces it). L5 opens at its user marker IDNB 635; L6, L8OLD and FIXIT
  at their first start marker, which the record names too. The map labels that marker "(first)", or "(start, STRU 0x65)"
  when the record names another FLAD, and its Inspection panel says the 3D view opens there. Only FLADs are read for records
  (no retail OBJD carries kind 0x65). A level with no LoadMap marker opens at its first restart, rstart or bstart marker
  (a presentation order) with the feet AT the marker, as the multiplayer spawn stands them; one with none opens on an
  overview.
- **The drop** (`BattlespireStartDrop`): over the composed level the 3D view draws (the scene reader's composition read for
  inspection, the floor plan's read, cached with it; `BattlespireWorldSurfaces`), every render triangle of the placed OBJD
  meshes (billboards and hidden nodes left out; markers and lights are not geometry), from either side, its plane from its
  own corners (V1 - V0) x (V2 - V0), a triangle with no vertical normal component skipped, containment in plan with the
  edges inside; hits strictly between 64 above and 1,024 below the marker and above y 10,000; the smallest y; the feet at
  that height truncated toward zero, else at the marker; the eye 72 above the feet; yaw 0 (the map's top), as before.
  BMT truncates the EXACT height (a computed height within 1e-4 of a whole unit counts as it), where GAME.EXE truncates a
  float32 value its chop arithmetic can land just short of a whole-unit surface: measured with this package's
  `scripts/bs_drop_oracle.py` (exact rationals, the verifier's readers) over the 707 start-like FLADs of the 45 levels, the
  exact rule gives the game's feet on 452 and one unit toward zero from them on the other 255 (707 within one). The seven
  LoadMap levels drop 61, 56, 33, 108, 63, 42 and 79 (L1, L2, L3, L4, L5, L6, L8) against the game's 61, 55, 33, 108, 63,
  42 and 80: L2's floor is at 52 and L8's at -256, which the game's arithmetic truncates to 51 and -255. A stated
  approximation of at most one world unit; matching it exactly would need GAME.EXE's float32 chop pipeline (the instance
  matrix of sub_89004, the converted mesh of sub_8767c, the segment test of sub_785e0/sub_792a0/sub_794d0 and the node
  spheres), not modeled.
- **Motion** (`BattlespireWalkMotion.Options`, unit scale 256: every value below is world units x 256 in the document):

| Option | Value (world units) | GAME.EXE | Approximation |
|---|---|---|---|
| Eye height | 72 (18,432) | [0xDA610] = 72 | exact; no crouch (35) or riding (36) eye |
| Walk speed (default) | 212 a second | Speed 50: S = 84, forward S + 128 | the run; one speed in every direction (back (S + 200) / 2 = 142, strafe S + 100 = 184); continuous, not whole-unit steps (6 a frame is 200 a second) |
| Slow modifier | 0.5 | the walk bit (+0x226 0x40) halves | exact |
| Jump speed | 170 a second | (Spd + Str) / 2 + 120 at 50/50/0 | exact launch; the camera's integration, not GAME.EXE's frames |
| Gravity | 392 a second squared | 0x18800 / 256 per second (sub_3fa97) | the 1,000 a second cap (0x3E800) has no CameraMotionOptions value; a fall reaches it after 1,275.5 units (2.55 s) |
| Fall threshold | 25 | snap within 25 ([0xD5BB4]); 26 or more falls | exact |
| Ceiling headroom | 18 | the lowest surface 62..230 above the feet must be at least 90 (a ceiling at 90 refuses, 91 passes) | exact for the eye |
| Step smoothing | 1,000,000 a second | the floor probe sets the feet at once | instant within any sample |
| Max time step | 0.142 s | dt capped at 142 ms | exact |
| Other (fly speed, speed range, wheel) | Shared defaults, read as world units | none | viewer conveniences |

- **Body** (`BattlespireWalkMotion.Body`, `WorldSceneDocument.WalkBody`): eye 72; step 29 (the read limit is the 30-unit
  segment: risers of 30 never climb, 27 always, 28 and 29 on some moves, so 29 admits every whole-unit riser the game climbs
  and refuses none it always climbs; 27 would refuse the 28 and 29 risers it climbs on most 10 and 14-unit moves); radius 16,
  the largest of the three spheres, as one vertical cylinder from the step to 90 above the feet (a stated approximation: the
  game's spheres span 27 to 81 and are narrower below, radius 7 at 34 and 11 at 41); head clearance 18 (90 above the
  feet); contact offset 0.25 (a wall stops the game's feet 16.25 to 16.5 short). The presenter's ground query keeps its
  fixed 60-degree limit in place of the move-dependent slope rule of section 3.
- **Collision**: no document collision, so the presenter walks the shown geometry with that body: the placed OBJD meshes,
  GAME.EXE's type-6 objects. The drawn flats are billboards, which the presenter leaves out (GAME.EXE never collides with a
  flat); markers and lights are not geometry. What the shown geometry holds that the game would not collide with: the
  placements LoadMap removes in single player (STRU 0x7A) or hides (mask 0x02 at +0x14), and everything at once where the
  game tests the 3 x 3 cells around the player; what it lacks: the door sub-levels LoadMap loads with a level, and any
  plane the scene reader drops when it triangulates (collinear corners, zero-area triangles).

Open: the start heading (yaw 0 inferred), the near plane (10, inferred; the viewer's is 16 scaled units, 16 world units
here), the fall cap and the move-dependent slope limit in the Shared camera, the three spheres, door arrivals (no drop)
and multiplayer spawns (a drop that must hit within 128), and how Battlespire's units map to meters (no scale claim: at
the Assumed 2^-14 m per native unit the eye is 1.125 m).
