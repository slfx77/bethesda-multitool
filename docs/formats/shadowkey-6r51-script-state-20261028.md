# Shadowkey: placement scripts, the player start, arrivals and the `.zon` frame (6R51.APP)

Read from the retail N-Gage executable `6r51.app` (TES Travels: Shadowkey, 2004-10-27) and its Simkin scripts by two
investigators and an independent binding verifier, 2026-10-27/28. Labels: **Read** (disassembly), **Emulated** (unicorn
on the shipped code, bounded), **Measured** (the retail data files), **Inferred**, **Assumed**, **Open**. Only the
verifier's confirmed claims are stated as facts; the rest is marked. Addresses are 6r51.app's (base 0x10000000). All
data is little-endian (Symbian on ARM).

This page is the companion of `shadowkey-6r51-entity-composite-20261027.md` (how a placed mesh is drawn) and
`shadowkey-6r51-zone-textures-20261026.md` (the terrain). It states which state a placement is drawn in at zone load,
where the camera starts, how the scripts store arrivals, and the frame a `.zon` rectangle is tested in.

## 1. Zone load in order

1. InitLevel walks the `.ent` rows (72 bytes each). A row with entity id > 1 (read signed) creates an entity whose
   scale (+0x5E) is seeded from the row's u16 at +24 (`strh` 0x10025FCC) and whose model comes from the `entities.txt`
   slot. A row with id 1 creates no entity and places the camera instead (section 3). A row below 1 is skipped. (Read.)
2. A created row's script is loaded only when the 32-byte script field (cut at its first NUL) has `'.'` two characters
   before its end (`field[strlen - 2] == '.'`, 0x10026054..0x1002606C), from `"%s\%s"`: the application directory and
   the field (0x10026070). (Read; Measured: 8,216 created rows, 2,443 load a script from 508 files, 5,768 fail the rule,
   5 name the absent `teleporter.s`.) The field's case differs from the file's on 1,647 loaded rows, so the device's
   file server folds case and separator (Inferred).
3. After every entity exists and the saved state is restored, InitLevel calls each entity's Simkin `Init` once, in
   entity-list order (vtable +0xA8 under a trap, 0x10026B9C..0x10026C28), then the level script's (world+0x470,
   0x10026C64..0x10026CB4). So Init's literal calls are the state before the first tick. (Read.) Measured: no state
   call of an Init sits inside a conditional; every loaded script has an Init member. Open: the ten other Init call
   sites (runtime-created entities, save restores 0x100188DC, 0x100715A8, 0x100898D0).

## 2. What an Init's literals set

Simkin is a small object language; a script is `{ members }`, a member `NAME[ value ]` or `NAME[ (params) { body } ]`.
Comments `//` and `/* */` are dropped outside strings (simkin.dll's lexer 0x10010F74..0x100111FC); keeping them as code
would change SetSkin on 40 retail placements and SetModel on 52.

| Call | Entity case | Effect (Read) | Retail (Measured) |
|---|---|---|---|
| `SetSkin(n)` | 46, 0x1006374C | `strb` (byte)n to +0xCA, the drawer's 0-based skin (`ldrb` 0x10056F84, texel base = record + 4 + skin x w x h at 0x10056F8C), unchecked (emulated 300 -> 44, -1 -> 255) | 1,384 placements, 904 nonzero, all inside [0, skins); 1-based would admit 904 |
| `SetScale(n)` | 45, 0x100636E0 | `strh` n to +0x5E with no load of it first: REPLACES the row's scale; the drawer reads it s16, (v x s) >> 8 floored (0x10057284..0x1005731C) | 122 literal (96 differ from the `.ent`), 35 `SetScale(Random(206, 306))`; multiply would differ on 90 |
| `SetModel(n)` | 35 -> 0x100687E8 | +0x4A / +0x54 = world+0x6B38[(s16)n], the slot table InitLevel fills from `<zone>_models.txt` (0x10025068..0x10025094) | 2 calls (twilite rows 47, 279), both the slot the row already draws |
| `SetName(id)` | 20 -> 0x10068408 | (u16)id to +0xE0, a 0-based StringTable id; a string argument is refused, "You must pass in an ID# now" (0x100626C8..0x100626DC); default 14 at creation (0x1006116C), "Unnamed" | 1,849 placements, 172 ids, all in range; 594 loaded rows set none |
| `PlayAnimation(n)` | 47, 0x100637B8 | frame +0x70 (24.8; the drawer uses +0x70 >> 8, 0x10057050) = sequence n's start | 14 calls (10 sequence 0, 4 in delfhide sequence 8 = frame 116) |
| `PlayAnimationOffset(n)` | subclass 5, 0x10065E90 | stores +0x148 = rand() & 15, +0x149 = n only; the tick 0x1006598C plays on a decrement to 0, so delay 0 never plays | 1,516 placements; shows nothing before the first tick |
| `ShowEntity(b)` | 14, 0x1006220C | passes !b to vtable +0x58 = 0x100A2148, which sets bit 0 of +0x60 for a nonzero argument; the entity draw 0x10065008 returns when bit 0 is set (this skip read in the staging run, stage/d7, one reader, not independently verified: the verifier graded script-census-18 PARTIAL and did not read it) | lothcav rows 46 and 190 call `ShowEntity(false)` in Init |

Three placements (broken1 rows 27 to 29) call SetSkin twice with the same value; the store order makes the last call
win. Not applied (stated): `SetIdleAnimation` (+0x2C1, 0x10085A64; when it is first read is Open), `SetMob` (its case
body stores none of the look fields; its callees were not scanned), `SetAttachedWeapon`. Assumed: a placement whose Init
calls no SetSkin shows skin 0 and one with no PlayAnimation frame 0 (the creation values of +0xCA and +0x70 are not
read, Open).

## 3. The player start

InitLevel's id-1 branch (`cmp` at 0x10025C68) creates no entity; with no arrival pending it writes the camera
(world+0x618): +0x94 = rec+0, +0x9C = rec+4, +0xA4 = rec+8, +0x224 = rec+8 + world u16 +0x1A (650), +0xB2 = rec+0x0C
(roll), +0xA8 = rec+0x10 (pitch), +0xB6 = rec+0x14 (yaw) (0x10025D90..0x10025E84; emulated: azra row 216 gives eye
-3190 = -3840 + 650). The loop continues, so the LAST id-1 row wins. (Read, Emulated.) Measured: every zone has two id-1
rows, equal in 20 of 21 zones; ffarena's differ in pitch (-50, then 0). A new game (game case 42, 0x1007A628, through
0x1006A26C) loads azra with no arrival pending (no menu script calls SetCameraStart, and every InitLevel clears the flag),
so it opens at azra row 216: feet (30346, 11904, -3840), yaw 25600, eye -3190. Open: what gates the camera write
(InitLevel's [sp+0xCC]) and NewGame's world+0x5C0 test.

**Eye.** Each camera update (0x1001C9C0) copies vtable +0x238 (0x1001F6F0) into +0x224: feet + world+0x1A for postures
0, 1 and 4, + world+0x18 for 2, + world+0x1C for 3; the base constructor sets posture 1 (0x10000104) and G::Init writes
+0x18 = 450, +0x1A = 650, +0x1C = 128 (0x10068D7C..0x10068DCC). So the standing eye is 650 zone units above the feet.
(Read, Emulated; the class identity and the constancy of world+0x1A Inferred.) Measured control: feet + 650 lies between
the cell's highest floor corner and lowest ceiling corner for 42 of the 42 start rows and 47 of the 49 arrivals (the two
broken1 arrivals at z 512 under a 1,024 ceiling pass it); feet - 650 gives 2 and 1.

**Facing.** The yaw is the binary angle in +0xB6, 65,536 a turn (sine index (a >> 5) & 0x7FF). Forward in raw (x, y)
is (sin a, cos a): against the return exit placed as the engine tests it (section 5), the median angle over 46
arrivals is 10.3 degrees; (-sin, -cos) 169.7, (cos, sin) 91.5, (sin, -cos) 80.9 (Measured; its premise, that an arrival
faces away from the door it came through, is Assumed). With the map point (x, -y), the map heading is a - pi/2. Pitch
and roll are 0 on every winning start row and every arrival; their sense is Open.

## 4. Arrivals

`GetPlayer().SetCameraStart(x, y, z, pitch, yaw, roll)` (player case 57, 0x10040794) sets world+0x14A20 = 1 and stores
the six arguments; the next InitLevel's id-1 branch copies x -> +0x94, y -> +0x9C, (s16)z -> +0xA4, pitch -> +0xA8,
yaw -> +0xB6, roll -> +0xB2 and does NOT write +0x224, which the first camera update sets to z + 650 (0x10025C70..
0x10025D70; Read, Emulated). So z is the FEET: z - 650 lies on the floor on 0 of 49, z itself inside the cell's corner
range on 44. The flag is cleared by every InitLevel after it places the camera (0x100266D8, 0x100268C0), by
RestoreSaveLevel (0x1006E598) and by the world constructor (0x10010200); also set at 0x1003B0BC (a save path, Open).

Measured: 49 calls, each after a level load in the same innermost block (16 `Level.LoadLevel` / `Level.ForceLoadLevel`,
33 receiver-less `LoadLevel`); 24 loads set none. Methods: EnterZone 42, MenuQuit 3, Enter 4; all 21 zones receive at
least one, 43 distinct poses, 49 of 49 on an open cell. Two z arguments are the constant `0 + 512`. `Level.LoadLevel`
(Level case 23, 0x1006E5B8) stores the name and opens the LevelConfirm menu (0x100779B8), whose Go loads; ForceLoadLevel
(case 22) skips the menu. Which dispatcher a receiver-less `LoadLevel` in a level script reaches is not read (the game
object has its own LoadLevel, index 36, 0x1007A4FC): Inferred to load the same way.

## 5. The `.zon` frame and exits

InitLevel's `.zon` loader stores a row as (x0, H - y0, x1, H - y1), H the `.zmp` grid height (u16 at +0x82; `rsb`
0x100255EC, 0x10025670), and the per-frame test 0x1001B260 is x0 <= column < x1 and H - y1 <= row < H - y0 of the
player's cell (column = x >> 8, row = y >> 8). (Read.) So a rectangle covers columns [x0, x1) and rows [H - y1, H - y0).
Measured: none of the 256 retail rectangles is empty under the half-open test and none reaches outside its grid;
the confirmed control (verifier, script-census-15): over the 46 arrivals whose return exit it found, the arrival's cell
lies a median 2.1 tiles from that exit's nearest cell under this frame (32 within 3 tiles), 92.7 tiles (6 within 3)
when the stored rows are read inclusive and unflipped. The staging run's own measurement, which the Bucket-B test pins
(stage/exit_frame_pins.py), measures from the arrival's exact point (x / 256, y / 256) to the rectangle's area and pairs
47 arrivals with a return exit: a median 1.58 tiles (34 of 47 within 3) against 91.87 (6 within 3). The two differ
in their definition only (cell to cell against point to area, and the staging mirror's exit matching), not in what
they show.

On entering a rectangle the level script's `EnterZone` runs with the row's label. Measured: 42 EnterZone loads, each
under a test of the handler's parameter against a label (`if( s = "ghasts" )`), each setting an arrival; 41 name a `.zon`
row exactly; lothcav.s:133 tests "exit" while its row is "Exit" (lothcav.s:91 tests "Exit"): reached only if Simkin's
`=` compares strings without case, which is not read (Open). Three arrivals sit behind a second guard (crypt2.s:192
under `GetPlayer().saved_EndGame = 1`, dstar_w.s:93, fearfrst.s:98). The level script is the root `<zone>.s` (Inferred:
its file rule is not read; retail has one per zone).

## 6. What BMT does with it (2026-10-28)

- `ShadowkeySimkinScript` reads a script's members and calls literally (no interpreter); `ShadowkeyInitState` takes an
  Init's last unconditional literals; `ShadowkeyPlacementState` applies them to a row (SetModel only to a resident slot,
  SetSkin only inside the record's skins, PlayAnimation to its sequence's start); `ShadowkeyScriptFiles` holds the load
  rule and the one index (normalized path, ordinal-first) both the zone reader and the world source resolve through.
- The zone document (`mesh info|convert`, GLB, Blender) composes each row at its state's skin, scale and frame (one
  Placement-shape document per (slot, skin, frame); `models.huge#<slot>` for (0, 0)), puts Init-hidden rows in the
  off-by-default layer set `shadowkey.zone.hidden-at-load`, carries the state in `bmt.shadowkey.zone.placements`
  (payload version 2) and lists each loaded script in the coverage census.
- The world scene is the zone geometry (terrain and sky, first, `4000000000000000#0`) plus one instance per created row
  (its 2D marker's id, key `shadowkey/slot/<slot>/skin/<skin>[/frame/<f>]`, Disabled when hidden), opens at the last
  id-1 row with the 650 eye facing (sin a, cos a), and its 2D map shows the start, the arrivals and each trigger's
  destination, the rectangles in the game frame, names from `stringtable.eng`.
- Stated approximations: idle animations at their start frame (A1); `SetScale(Random(...))` keeps the `.ent` scale (A2);
  calls outside Init, conditional calls and non-literal arguments are not run (A3); SetMob and SetIdleAnimation change no
  look (A4); pitch and roll reported, not applied (A6); the creation skin and frame assumed 0 (A7); English string table
  (A8); only the eye of the walk is the game's (A9).

Evidence: `TestOutput/shadowkey-script-state-20261027/` (re/, re-methods/, script-census/, integration/, verify/,
design/, review/, stage/). Bucket B: `ShadowkeyScriptStateRetailTests`.
