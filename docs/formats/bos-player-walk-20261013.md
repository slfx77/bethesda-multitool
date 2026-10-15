# Brotherhood of Steel: how the player walks a level, read from SLUS_205.39 (2026-10-13)

**Sources.**
- **Investigator (V-WALK):** `TestOutput/bos-walk-re-20261013/` (`REPORT.md`; `scripts\emu_ground.py` runs 0x001A92A8, 0x001A98A0, 0x001A9C20 and 0x001A9F38 in the R5900 interpreter over a relocated retail world, `groundmirror.py` the checked mirrors, `census_starts.py`, `control_radius.py`, `synth_sweep.py`, `bar_vtwr.py`, `census_walls.py`, `census_rises.py`, `camera_fields.py`, `camera_start.py`; `out\starts_table.txt`, `out\starts_ps2.json`, `out\control_radius.txt` and the cited decompile and disassembly extracts).
- **Independent verifier:** `TestOutput/bos-walk-re-verify-20261013/` (`REPORT.md`; its own cross-references `x.py`, world loader and mirrors `bw.py` (`World.floor`, the point query), `sweepmirror.py`, synthetic worlds `synth.py`, and `walk.py`, which runs the SHIPPED movement chain frame by frame: the velocity clamp 0x00149B58, then the physics step 0x00181958 with the player vtable 0x001FD3C8, stubbing only the water test 0x001AED10 and the object test 0x00182988; `out\starts.json`, `out\early_out.txt`, `out\walk_steps.txt`, `out\walk_retail.txt` and the censuses).
- The verifier is binding where the two differ; its corrections are marked [corr]. Clean room: neither opened bgda-explorer, any `bos-spec-*` file or section 19 of `docs/formats/bos-level-worlds.md`; the executables were behavior oracles only and nothing was transliterated. Python under `-I`, one process at a time, under 1 GB; nothing built or launched.
- **Landing package:** `TestOutput/bos-world-adapter-20261013/` (`NOTES.txt`; `scratch/bos-world/walk_mirror.py`, a Python mirror of its C# checked against the verifier's mirrors), section 9.
- **Labels.** [C] read in `SLUS_205.39` (Xbox: [C Xbox] in `default.xbe`); [E] the shipped code executed in the interpreter; [M] measured on retail data; [I] inferred. Spec: `docs/formats/bos-level-worlds.md` 12 (the ground tables and the point query), 12.1 (this document in brief), 14.4 (the start placement).

**Verdict.** The player is a vertical cylinder of world radius 22.68 for every playable character. It stands on the RADIUS FLOOR SEARCH 0x001A98A0 (the highest walkable sample corner within 22.68 of its column, whatever the feet's height), never on the point query 0x001A92A8. Only ground samples stop it: a swept circle 0x001A9F38 blocks on every obstruction sample (bit 0) and on any sample 12 or more above the floor under the feet, and the floor snap stops a move onto a floor more than 12 above the feet. No drawn geometry, no ceiling and no slope test take part, every drop is a fall, and bit-1 samples are holes. The fallback player is Nadia: eye 49.5, 180 units a second at full stick, gravity 771.6528, jump 300.

## 1. The body [C, M]

### 1.1 Radius

- **Spawn:** 0x00143ED4..0x00143EFC multiplies record `+0x18` by the scale `+0x88` (record `+0x24`, 0 read as 1, plus the jitter `+0x28`, 0 for every playable character), passes DAT_0020AE7C and the actor's `+0xE0`, calls the floor search 0x001A98A0 at 0x00143EE4 and stores the result to the feet z `+0xE8`.
- **Wall sweep:** the player's vtable slot `+0x64` = 0x00182840 forms the same product (0x001828A0..0x001828B0) and calls 0x001A9F38 at 0x001828AC with mask 1 and steps -1 (4-unit samples); the move it tests is the new position minus `+0xE0`.
- **Floor snap** after each physics substep: 0x00181FA4, the same radius.
- **Census** (ALL.DDF; the 324 level-DDF copies of the six agree on every movement field, the only difference in their first 0x200 bytes being Cain's `+0x38` on all 54 levels). Six class-0 records with flag bit 0 have a player clump [corr: six playable characters, not five]:

| Character | `+0x18` | Scale | World radius | Height | Eye (0.75 x height) | Run `+0x13C` | Turn `+0xDC` |
|---|---|---|---|---|---|---|---|
| Cyrus | 25.2 | 0.9 | 22.68 | 75.6 | 56.7 | 170 | 15 |
| Cain | 22.68 | 1 | 22.68 | 66 | 49.5 | 170 | 20 |
| Nadia | 22.68 | 1 | 22.68 | 66 | 49.5 | 180 | 20 |
| Patty | 25.2 | 0.9 | 22.68 | 63 | 47.25 | 180 | 20 |
| Rhombus | 28.35 | 0.8 | 22.68 | 75.2 | 56.4 | 170 | 15 |
| Vault Dweller ("Vaultdweller", 0xB6F85910, VAULTD.CLP) | 28.35 | 0.8 | 22.68 | 80 | 60 | 170 | 15 |

- **Control:** record `+0x18` alone takes 3 values among the six and `+0x14` x scale (the actor and object cylinder radius) 4; only the product the code forms is constant, the same float 0x41B570A4 on all six. The other six player-flag class-0 records have unnamed hashes, no player clump and radius 24.
- **Synthetic contact** [E]: a band rising at x = 40 stops the body at exactly 40 - r: 24, 17.32 and 16 for r = 16, 22.68 and 24.

### 1.2 The fallback character

DAT_0020A48C is a static word, 0xAD84A160 = name_hash("Nadia"); 0x0012D670 assigns it to slot 0 when session `+0x44` is 0 (no character chosen) and the spawn 0x001485E8 falls back to the same word [C].

### 1.3 Height and eye

Height = record `+0x1C` x scale; it bounds only actor stacking (0x00182988). The engine's only eye is the feet + 0.75 x height: the sight-line routine 0x0013E870 casts from there and the expression occurs at 22 sites. The 95-function physics closure has no ceiling or head-clearance test, and 0x001A98A0 reads only the position's x and y, so the feet's height never enters the floor search. The camera modes (`+0xB8`) are 1 follow (the game's camera), 2 scripted and 4 a debug dolly on controller port 2: there is no first-person view.

## 2. Ground: the radius floor search 0x001A98A0 [C, E, M]

### 2.1 Where it is used

At spawn (0x00143EE4) and after every physics substep (0x00181FA4), always at the player's radius 22.68. The point query 0x001A92A8 (spec 12) is never an actor's ground: its four jal sites (0x00123988, 0x00123F8C, 0x0019C008, 0x001B0538) are two AMX natives, a spawner (0x0019BBE0) and the sight-line routine 0x001B0440, and the physics closure (0x00181958, the player vtable slots it calls, and 0x00149B58) contains 0x001A98A0 and not the point query.

### 2.2 The search

1. Gather (0x001A9608) the ground records whose rectangle meets x +/- r, y +/- r: cells row by row, records in list order, each record once (a query stamp), records with flag bit 1 skipped, at most 63 records (the cap 0x40 minus one).
2. Start from best = -1,000,000 and process a record only if best < its patch's `+0x12` + base.
3. Map (x, y) into the record's frame (spec 12) and scan sample columns floor(u / 4) - k .. floor(u / 4) + k + 1 with k = ceil(r / 4), and rows likewise (ceilf 0x001C1890, floorf 0x001C1A50).
4. A sample counts when its bits 0 and 1 are clear, its height is STRICTLY higher than best, and its CORNER lies strictly within r / 4 of (u / 4, v / 4) in sample units.
5. Leave the record at the first sample that reaches its `+0x12` + base.
6. Return best as a float: -1,000,000 when nothing qualified.

Walkable ground overhead therefore becomes the floor when it is within 12 of the feet, else a wall (section 3).

### 2.3 Controls

- **Mirror against the interpreter** (verifier, `bw.py World.floor`): 2,160 of 2,160 random points, 216 of 216 start values (54 starts x radii 24, 22.68 and 5, plus the point query), and the point-query mirror 2,160 of 2,160. The investigator's own mirror: 648 of 648 and 2,160 of 2,160.
- **Near misses** on the verifier's 2,160 points:

| Variant | Agrees |
|---|---|
| The read rule | 2,160 |
| Measure to the sample centre | 2,020 |
| Skip bit 0 only | 2,158 |
| Skip nothing | 1,721 |
| <= instead of < | 2,160 (the data cannot discriminate) |
| No 63-record cap | 2,160 (the data cannot discriminate) |

- **The early-out matters** [corr: the investigator saw no effect at random points and left it open]: 266 patches store a `+0x12` below their true highest sample (never above), and 4,315 records point at them. At targeted points the early-out changes the result 266 times; the interpreter follows it on 266 of 266 and a full scan on 0 of 266 (for example CRB_1A record 169: -2,000 against -1,880). A port must keep it.
- **Floor search against the point query:** different heights at 1,038 of the verifier's 2,160 points (48%), by -2,155 to +2,176; the 24-unit radius differs from 22.68 at 110 points. The investigator's sample gave 1,033, -2,155 to +2,299 and 131. The point query counts obstruction and skip samples and reads one sample; the floor search skips both kinds and takes the disc's highest.
- **Rounding:** float32 to nearest and toward zero (the EE FPU) agree on all 162 floor-search start values [investigator].

## 3. Walls, the step and drops [C, E, M]

### 3.1 The swept circle 0x001A9F38

Called from the physics step 0x00181958 (direct calls at 0x00181E3C and 0x00181EEC) through the vtable slot `+0x64`, radius 22.68, mask 1, 4-unit samples. A sample corner blocks when all of these hold: its height h (32,000 when the sample's bit 0 is set, else (raw >> 4) + base) satisfies h >= floor(min(z, z + dz)) + 12 (0x001AA370); it lies within r / 4 + 0.01 of the path (|perp|, in sample units) and not behind the start (along >= 0); and z + along x dz / L + 12 <= h (0x001AA438). The contact is t = along - sqrt((r / 4)^2 - perp^2), the first one winning; the routine returns the allowed fraction and a wall normal (its formula is not read out in either report). Xbox: the sweep FUN_00086070 (32000, `+0xC`, `+ 12.0`) [C Xbox].

**Response:** the velocity loses (1 + restitution)(v.n) n (0x00182380; restitution = record `+0x80`, 0.1 for Nadia) and the position is pushed back along n by |v.n| x dt (0x00184C58); contacts are retried a bounded number of times per substep; a second wall contact in the same substep restores x and y (a corner stop). Emulated: a 45-degree walk into a bit-0 wall slides 18.0 units every 10 frames along it (108 units a second against a 127 units a second tangential component), x held at 15.8 to 16.9.

### 3.2 The floor snap and the floor-rise stop (0x00181FAC..0x00181FF0)

With g the floor search at the substep's end: if z < g, then z < g - 12, or a non-falling velocity (vz >= 0), makes it a wall whose normal is minus the horizontal velocity, so the move stops dead (no slide); otherwise the body lands on g. So while rising any higher floor is a wall, and a body lands only within 12 above its feet. Xbox: the floor step FUN_00052430 (`- 12.0`) [C Xbox].

### 3.3 The step: 11 passes, 12 blocks [corr]

- **In motion** (verifier `walk_steps`, `walk_offsets`, the full shipped chain): over 2 s at 60, 50 and 30 Hz Nadia and Cyrus climb rises of 9, 10 and 11 and stop at 12 (x = 16.2 to 17.2); from 6 start offsets x 2 headings at 60 Hz a rise of 11 is climbed 12 of 12 times for each character and 12 stops them 12 of 12.
- **Why** [corr]: the investigator's justification, "heights are integers, so any threshold in [11, 12) reproduces the engine", holds only for a horizontal sweep. Every walking frame carries a gravity drop, dz = -771.6528 x dt^2 = -0.214 at 60 Hz, and a single shipped sweep from feet exactly on an integer floor with that dz blocks a rise of 11 (blocked start positions 14.4 to 17.9 at 60 Hz, 12.0 to 17.9 at 30 Hz; a rise of 10 never blocks). The game still climbs 11 because its walking body never sits on the floor: the landing response 0x00184C58 pushes the position up by |v.n| x dt and the restitution of 0.1 bounces it, so on flat ground the feet alternate between 0.214 and 0.392 above the floor. A walk that stands exactly on the floor must therefore block at h - floor(the floor under the feet) >= 12 with NO dz term (a maximum step of 11.5).
- **Retail controls:** the verifier's sweep mirror matches the interpreter on 350 of 350 random moves (82 blocked); measuring to the sample centre matches 264 of 350. Only 6 of 6,144 candidate moves near retail rises of 11 and 12 can tell the two thresholds apart, and the interpreter agrees with 12 on 6 of 6 and with 11 on 0.
- **Synthetic table** (investigator, one record with a floor at 0 and a band from x = 40, the body swept +60 from the origin, r 16 / 22.68 / 24): rise 11 moves 60; rises 12 and 13, bit 0 at height 0 and bits 0 + 1 stop at 24 / 17.32 / 16; bit 1 at height 0 and a drop of 20 move 60; the same with floor and band raised 50.

### 3.4 Flags, slopes and drops

- **Bit 0** is a wall at any height (treated as 32,000).
- **Bit 1 alone is a HOLE** [verifier's addition]: neither wall nor floor. Once the body is past the last walkable corner the floor search answers -1,000,000 and the body falls (z = -728 after 2 s); a bit-1 band at rise 11 behaves the same way, at rise 12 it is a wall by height.
- **Slopes:** nothing compares neighboring samples. Ramps rising 4 or 8 units per 4-unit sample (45 and 63 degrees) are climbed, one of 11 per sample partway (to z = 209), one of 12 per sample not at all.
- **No snap down:** walking off a 20-unit ledge the body stays up while the floor disc still touches the top (to x = 60.8), then falls quadratically; every drop is a fall.
- **The fall height:** below the level record's `+0xF8` (-200 on 37 levels, -100 on 12, -50 on 4, +60 on 1) 0x00180C70 calls the player's death method, vtable `+0x84` = 0x00149D28, which raises "allPlayersDead" when no player is left [verifier; the investigator left what follows the stop open].
- **Rise census** [M, both]: rises between neighboring walkable samples over every distinct PS2 patch: 630,092 of 1 to 11, 31,488 of 12 to 23 (blocked by the engine, passed by a 24-unit step) and 218,434 of 24 or more.

### 3.5 What else blocks, and what does not

- **Actors and objects** block as cylinders of radius record `+0x14` x scale up to z + height x scale (0x00182988); class-1 objects with record `+0x70` > 0 test their skeleton points instead (0x001748B0).
- **No drawn geometry:** only two routines in the executable read the element kd tree's root: 0x001AEB28, which keeps elements whose `+0x3C` has bit 0x80 and is called only by the water routines 0x001AED10 and 0x001AEDC0, and the renderer's culling 0x001AF0C8. The physics' only element query is the water test (at 0x00181C14).
- **0x001A9C20 is not a movement test:** its live caller is the item scatter 0x00168CC8 (radius 12, within 48 of a player, 50 tries, keeping the last accepted point; callers 0x00168F48 and 0x00169288); the sight-line routine 0x001B0440 calls it only when its fifth argument is non-zero, and all 9 sight-line call sites pass 0. (The spec's earlier "0x001A9C20 returns blocked when a bit-0 sample lies within the radius" was a decompile-only reading of its body, not of its use.)
- **Flag census** [M, the verifier's figures exact]: 3,909,080 distinct-patch samples: 2,972,517 walkable, 900,677 bit 0, 35,445 bit 1, 441 both. 77,990 bit-0 samples border walkable ground; 20,077 of them stand 12 or more above a walkable neighbor, so 57,913 block through the flag alone (the investigator's 56,204, the bit-0 samples within 12 of their walkable neighbor, is a narrower definition of the same group). 188,503 walkable samples stand 12 or more above a walkable neighbor. Whether a drawn wall stands at each flag-only sample is not measured.

## 4. Speed and input [C, E]

- **Pad** (0x0017A678): each axis (byte - 128) / 128, a radial dead zone of 0.32, the magnitude rescaled (m - 0.32) / 0.68, so a full diagonal reaches 1.59.
- **Throttle and heading** (0x0010EDF8, run by the locomotion states 0x0010F328, 0x00115C38, 0x00112878, 0x001139B8 and 0x00110A20, then 0x00112010): throttle = cap x |stick|, times cos(desired - facing) in the default mode, a negative result 0, then clamped to the cap [verifier's addition], so a full diagonal never exceeds full speed; the cap is 1.0 normally, 0.5 in some modes (flags `+0x108` & 0xC000000000, state 1, actor status 0x400000; which modes is open) and 0 in others. Desired heading = the camera yaw + atan2(-x, -y) of the stick (camera-relative: pushing up moves away from the camera), not updated when both axes are within 0.1. The facing turns at most 20,000 x record `+0xDC` x dt binary-angle units (0x0010F124; Nadia 400,000 a second, about 2,197 degrees; a quarter of that in two modes); Xbox `+0xDC x 20000.0` in FUN_00012220 and 8 more.
- **Velocity** (0x00112010): desired = facing x record `+0x13C` x throttle, read once at 0x001121F8 with no scale: Nadia 180, Cyrus 170 units a second at full stick. There is no separate walk speed: record `+0xD8` (85 / 50 / 60 / 60 / 85) is the AI's, read only by 0x0013C6B0 and the AI routines 0x00104E48, 0x00105DD8, 0x001187F8, 0x00119C58 and 0x0011B588, none of them in the player controller table 0x002099E0..0x00209AF4.
- **The 45 clamp** (0x00149B58, vtable `+0x21C`): the full 3-D velocity difference is normalized and limited to 45 per update, but only x and y are applied (0x00149C88..0x00149CAC), so z is kept. Emulated acceleration: 0.75, 1.33, 2.08, 2.66, then 3.0 units a frame at 60 Hz.
- **Friction:** g x 600.0 x dt (float 0x44160000 at 0x0018233C; 7 times that under actor flag 0x10000) after the substeps, for an actor that touched the floor, refilled by the clamp on the next update, so walking stays at 180 [corr: 600.288 in the investigator's report]. Xbox: 600.0 at two sites.
- **Stamina** is stubbed: 0x00145C48 returns 1.0 (Xbox FUN_00030A10), so the run never tires and never blocks the jump.
- **Skips and substeps:** 0x00180C70 skips the physics step when the actor is grounded and its speed is 10 or less [verifier's addition]; a step runs int(speed / 300) + 1 substeps (0x00181B10).

## 5. Gravity, jump and the clock [C, E]

- **Gravity** 771.6528 (float 0x4440E9C7 at 0x0018229C), applied per substep and scaled into it, g = record `+0x78` (1 for the playable characters); Xbox the same constant (FUN_00058950). Arithmetic only: 771.6528 = 32.1522 x 24 exactly (9.8 m/s^2 written as 32.1522 ft/s^2; 9.8 x 78.74 is 13 ulp low); 2 g at the inch, 1 g at the half inch; the world unit is an Assumed inch (bmt.bos.level's unit evidence, `9acda8df`).
- **Jump:** the trigger 0x00112E10 (on the ground, `+0xF5`, the action at config slot `+4` of 0x002E9CB8); 0x001130C8 builds the target velocity (0, 0, 300); 0x001499C0 keeps 0.25 of the horizontal velocity, sets z to 300, starts animation 0x18 (flags 0x44) and enters state 3; landing returns to state 2 and plays fs_jump.vag. Xbox FUN_000227E0 the same. The game integrates semi-implicitly per frame: the emulated jump peaks at 55.89 and lands after 45 frames (0.75 s) at 60 Hz; 58.3 and 0.78 s are the continuous limits [corr].
- **Clock** (0x001A2518, mode 1, ticked by the main loop 0x0012D750): reads and zeroes T1_COUNT (RCNT1 in mode 0x82, the bus clock / 256, set at 0x001A26C0) and adds count / 585,937.5 (the immediate 0x490F0D18 at 0x001A25C4 and 0x001A2628: a 150 MHz bus / 256), scaled by the clock's `+0x38`; a negative step becomes 1/60; mode 2 steps 1/15 and mode 3 1/60 (cutscene seeking). Frames flip at the next vertical blank (AddIntcHandler(2, 0x0018AD80) at 0x0018B648; the frame loop 0x0018A7B0 waits on its semaphore), so the rate is variable with 60 as the design rate. Only the 45 clamp and the right-stick camera yaw are per update; speeds and gravity are per second.
- [I] The PS2 bus runs at 147.456 MHz (a public hardware value; no 147,456,000, 576,000, 150,000,000 or 585,937 appears in the executable as an aligned u32, f32 or f64), so the PS2 game clock would run at 0.98304 of real time (180 units a game second = 176.9 a real second). T1_COUNT is a 16-bit counter, so a frame longer than about 0.114 s of real time wraps. The Xbox clock (FUN_0005AB10) uses QueryPerformanceCounter with the same modes and runs true.

## 6. The start [C, E, M]

- **Which placement** (spec 14.4): the Player1 entry whose `from` property names the previous level's long name, else one with a `default` property. On each of the 54 PS2 levels exactly one Player1 has a property whose key is `default` (always `default=1`), among 1 to 6 Player1 placements [M, the landing package].
- **Order** [corr]: the level start 0x001719A8 runs 0x001517B8 (the start point 0x002E2440 from the Player1 placement), then 0x0018F298 (called at 0x00171AE4: the spawn 0x001485E8, the class dispatch and the player constructor 0x00143C18, whose re-snap at 0x00143EE4 sets the feet with the 22.68 search), and only then the 24-unit search at 0x00171B1C, which writes DAT_002E2448 (the start point's z) alone; that value never reaches player 1 on this path. The investigator had the 24-unit search first and overwritten by the re-snap; the outcome (the feet come from the 22.68 search) stands. The Xbox does the same (radius 24 in FUN_00075A80, the re-snap in FUN_00037CA0). On a revisit with carried player state 0x0018F298 places the player at 0x002E2440 through vtable `+0xD4`, a plain store, so the stored z is used without a re-snap.
- **The 54 PS2 default starts** [E, both; the verifier's `out/starts.json`]: the 22.68 floor search finds ground at all 54. It is higher than the point query on 21 starts and never lower: +1 on 14, +2 on CRB_3, CRB_4 and CRTR_B, +4 on DCKS_1 and RINS_B, +7 on RINS_1 (25 against 18), +13 on RESD_B (13 against 0). The 24- and 22.68-unit searches differ only on CRB_5 (2 against 1) and RESD_2 (1 against -1).

| Rule at the default Player1's (x, y) | Within 0.5 of the stored z | Stored z above the ground | Ground above the stored z |
|---|---|---|---|
| Point query (0.0 on no match, as the engine returns) | 27 | 25 | 2 |
| 24-unit search (0x00171B1C) | 27 | 16 | 11 |
| The player's floor search, r 22.68 (0x00143EE4) | 26 | 17 | 11 |
| 5-unit search (a control) | 28 | 24 | 2 |

- The stored z is authored and cannot discriminate between the rules (26 to 28 within 0.5 for every rule); the call graph does.
- **Spot checks:** BAR and VTWR_1: the point query matches no record at the start (it sits in a crack between record rectangles, though 20 and 18 of 25 points of a 4-unit lattice around it match) and the floor search stands on 0 from a walkable corner 0.69 (BAR, record 214) and 0.835 (VTWR_1, record 251) away; no obstruction sample lies within 22.68 of either. RESD_B: the feet stand at 13 from a sample 14.85 away while the feet's own column is 0. DCKS_1: 11, from a corner 22.21 away. Pins: BAR 0, VTWR_1 0, RINS_1 25, RESD_B 13, DCKS_1 11, CRB_5 1, RESD_2 -1, T_GAZ 0, WARE_1 0.

## 7. The game's camera [C, M]

The follow camera is reset at level start (0x0012BA80) and updated each frame (0x0012C5D0) from level record fields: the look-at is the player's feet plus `+0x118` ahead (20 on 42 levels), its z updated only while the player is grounded; the distance `+0x114` behind (100 on 43); the height absolute, set at reset to the second-lowest of five radius-5 floor searches (the feet and the four corners at +/-22) plus `+0x11C` (350 on 42), and movable by scripts; follow rates `+0x10C` and `+0x110` = 4 (exponential); when the point-query sight line from the camera to the player is blocked, distance and look-ahead shrink at `+0x128` = 100 a second down to 0.1, then grow back; yaw = right stick x `+0x12C` = 400 per update, reset to Player1's heading. At the 54 starts the camera stands 350 above the feet on 24 levels and 349 on 14 (range 287 to 420), about 71.1 degrees down on the standard levels. The camera's own `+0x114` (second-lowest floor + record `+0x120` = 430) is a two-player height. Script cameras (for example 0x00136C38's dialogue cameras at actor z + 0.75 x height + an offset) are not modeled.

## 8. Corrections (the verifier against the investigator)

1. Six playable characters, not five: the Vault Dweller also has radius 22.68.
2. The step test: keep "11 passes, 12 blocks", but measured from the floor under the feet with no dz term (3.3).
3. The provider for a Shared world view is `WorldSceneDocument.Collision`, not `GroundCollision`: a `GroundCollision` source is composed with drawn-geometry walls and never asked for walls, and the two properties are exclusive.
4. The floor search's patch-maximum early-out changes the result at 266 targeted points; a port keeps it.
5. Bit-1 samples are holes the player falls through.
6. Friction is 600.0, not 600.288; the jump apex is 55.9 at 60 Hz (45 frames), not 58.3; the 24-unit start search runs after the re-snap.
7. Counting conventions: the floor search against the point query differs at 1,038 (verifier) and 1,033 (investigator) points, the sample-centre near miss agrees 2,020 and 1,999, the radius-24 difference 110 and 131: different random point sets. The flag-only obstruction count is 77,990 - 20,077 (verifier) against 56,204 (investigator), two definitions of one group.

## 9. What BMT does (the world adapter, landed `2e4c5836`)

Package `TestOutput/bos-world-adapter-20261013/`; every level of either disc opens in Explore > Maps and `render classic-world`.

- **Sources and catalog:** the PS2 build folder, the Xbox extracted folder, the PS2 `.iso`/`.chd` or the Xbox image (`AssetBrowseSession.TryOpenGameArchive` now gives a disc image that `ClassicSourceProbe.TryDetectDiscImage` recognizes its game profile, so Explore hosts the adapter for it; the CLI capture auto-detects the two folders and takes a disc image with `--profile FalloutBrotherhoodOfSteel`). One entry per level directory (54 per disc: Chapter 1 (C1) 21, Chapter 2 (C2) 10, Chapter 3 (C3) 22, T 1), labeled by the long name the level's own `<code>.SDB` names (54 of 54 on both discs, equal to S1's two-hash long name wherever that resolves; the control, known asset names plus the code by the name hash alone, labels 45 of 54 PS2 levels) and its code. Xbox LAB_2b is listed: on a loose tree with its reason up front (the level clump's header and table, the Assets preview's gate), on a disc image refused when it opens with the S1 loader's reason.
- **Scene:** the S4 reader's `bmt.bos.level` document (one decode path) placed once at identity; the S1 loader over a two-file tree (the level file and its clump) gives the world and the placement list. Start: the first Player1 with a `default` property (spec 14.4; a viewer has no previous level), else the first Player1 (Assumed; never on retail), else the center of the element boxes on the floor search there (Assumed), else an overview. The feet are the floor search at 22.68 at the start's (x, y), the stored z only where it finds nothing (Assumed; never on the 54 default starts); the eye 49.5 above, facing (cos a, sin a, 0) with a = angle x 2 pi / 65,536.
- **Collision:** `WorldSceneDocument.Collision` = `BosLevelWorldCollision`, a full provider, so the Shared world view walks with it alone (no drawn geometry, no `SceneWalkBody`, no ceiling: `CanSampleCeiling` false). `SampleGround` is `BosGroundFloorSearch.Floor` at 22.68 (2.2, the early-out kept, null for -1,000,000), in IEEE float32 to nearest (the interpreter's mode; the two roundings agree on the start values). `ResolveHorizontal`: feet = eye z - 49.5; the move swept by `BosGroundSweep` (3.1, mask bit 0) from (x, y, floor(feet)) with no vertical term (3.3); at a contact the move is clipped and set back 0.1 along the contact's normal (Assumed: `ContactOffset`, more than the sweep's 0.04-unit path slack; the engine pushes back by |v.n| x dt from a velocity the provider never sees), the normal being the circle's centre at the contact minus the corner, mapped back from the record frame (Assumed; (-1, 0) on the synthetic bands, as the shipped code's); the remainder slides once (its part into the wall removed), swept again and clipped with no further slide; then the floor-rise stop refuses the whole move when the floor search at its end is more than 12 above the feet (3.2). The answer is horizontal, finite and never longer than the request.
- **Walk** (`BosLevelWorldWalkMotion`, Nadia): unit scale 1, eye 49.5, walk speed 180, boost 1, slow 0.5, gravity 771.6528, jump 300, ceiling headroom 16.5 (66 - 49.5, unused), and two stated Shared knobs: a fall threshold of 0.01 (every drop a fall) and a step smoothing rate of 1,000,000 (an instant step). The PS2 clock's 0.98304 factor (section 5) is not applied.
- **Not reproduced** (the Shared walk cannot express them; listed in `BosLevelWorldWalkMotion.NotReproduced` and the Inspection panel's "Walk not reproduced" line): the 45-per-update clamp (acceleration, weak air control, a jump keeping 0.25 of the horizontal speed); camera-relative, turn-rate-limited movement and its cos throttle; the follow camera; while rising any higher floor is a wall; landing only within 12 above the feet; falling through bit-1 holes to the fall height and dying (the Shared walk keeps its height over ground the search does not find and recovers a fall to the last safe pose); restitution and the 0.2 to 0.4 hover, the 0.5 push-off, the second-contact corner stop, friction, the physics skip at speed 10 or less, substeps, water and the actor and object cylinders. The walk therefore passes THROUGH drawn walls that stand on walkable ground, as the engine does.
- **Hidden layer sets:** `ClassicWorldAdapter.HiddenLayerSets` (optional, validated) names layer sets an adapter's scenes open with turned off: BoS `scene.collision` (the S7 terraces would z-fight every floor), every other adapter none. The Maps pane creates its presenter with them or turns them off on an existing one; `render classic-world` hides them beside the request's `--hide-layer` sets and records the list in the receipt's `composition.hiddenLayerSets` (for every other game the request's own list, unchanged, so accepted capture sets do not move). The Layers settings can turn the terraces on.
- **No 2D map:** the PS2 automap is not decoded (spec 13.4); the scene still declares the mapped frame (map (x, y) = document (x, -y, 0), north up).
- **Controls of the port** (the package's mirror against the verifier's mirrors on the retail PS2 worlds): the floor search 1,242 of 1,242 (54 starts x 3 radii and 1,080 random points), the sweep 1,062 of 1,062 random moves (273 blocked), and the 54 x 4 start table equal to the verifier's `out/starts.json` (216 of 216), which `BosLevelWorldRetailTests` pins whole. The verifier's 30-frame regression walks (`out/walk_retail.txt`: 84.8 units in 30 frames under the 45 clamp, end z 0.21 with the hover) are NOT reproduced by construction: the Shared walk reaches full speed at once (90) and stands exactly on the floor.

## 10. Open

- The sweep's contact normal formula (0x001A9F38 returns one; neither report reads it out) and BMT's 0.1 contact offset, both Assumed; a diagonal contact was not compared.
- Whether drawn walls stand at the 57,913 flag-only obstruction samples (if a level shows walls the player walks through, this census settles whether the data or the port is at fault).
- The jump's default button (the config at 0x002E9CB8 is filled at run time), which modes take the 0.5 throttle cap, script-driven camera heights, the Xbox analog dead zone and controller states, the PS2 bus clock behind the 0.98304 factor.
- Character choice: Nadia is the fallback; the other five share the radius but not the eye or the speed. Holes: the Shared walk cannot fall through them. Actor and object cylinders are not modeled.
- The world adapter's own open items (a 2D map, LAB_2b on a disc image, the capture command's help text, a per-source reset of hidden sets) are on `docs/backlog/game-brotherhood-of-steel.md`.
