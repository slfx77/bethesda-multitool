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
  single-player levels (LEVELS.TXT l1 l3 l2 l4 l5 l6 l8): their feet drop 61, 55, 33, 108, 63 (L5 from 'user' 635), 42 and
  80; door sub-levels, STRU 0x7A removals and the cell grid change none of the seven.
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

Today the Battlespire world view (Explore > Maps, `render classic-world`) opens at the first 'start' marker with the eye AT
the marker's POSI (`BattlespireWorldSceneBuilder.StartPose`), leaves the motion options to the Shared defaults (the World
tab's 112-unit, 1.6 m eye at the reader's unit scale) and walks the shown geometry with the presenter's derived body. The
landing of sections 1 to 5 is planned as one package after Shared carries a document walk body
(`WorldSceneDocument.WalkBody`, claimed 2026-10-10):

- the start drop of section 1 over the placed OBJD triangles with (V1 - V0) x (V2 - V0) normals, the STRU 0x65 override, feet
  at the truncated topmost hit, eye 72 above;
- motion options in native units (x 256): eye 18,432, gravity 100,352/s^2 capped at 256,000/s, run 54,272/s at Speed 50 and
  walk half, jump 43,520/s, a 25-unit snap as the fall threshold, dt 0.142 s;
- a walk body standing the eye at 72 with a step under 30, a 16-unit radius and 90 of head clearance above the feet, a
  stated approximation of the three spheres (a vertical capsule of the largest sphere); the presenter's 60-degree ground
  limit stands in for the move-dependent slope rule.

Open: the start heading (yaw 0 inferred), the near plane (10, inferred), and how Battlespire's units map to meters (no scale
claim: at the Assumed 2^-14 m per native unit the eye is 1.125 m).
