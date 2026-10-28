# Arena exterior sky and water, read from ACD.EXE (2026-10-27)

**Sources.**
- **Executables:** ACD.EXE v1.07 (the CD's and the Steam install's are byte-identical, packed SHA-256 `40dfed48a661...`),
  A.EXE v1.06 and v1.04, each unpacked by running its own PKLITE stub. The routines below are read in v1.07.
- **Investigation:** `TestOutput/arena-exterior-sky-20261026/re/` (`REPORT.txt`, claims arena-sky-re-1 to re-29, cited
  as re-N).
- **Binding verification:** `TestOutput/arena-exterior-sky-20261026/verify/` (`VERDICT.txt`: its own unpacker, unicorn
  machine and EMS; 25 claims CONFIRMED, re-9, re-18, re-24 and re-27 PARTIAL, none refuted; its added claims
  arena-sky-V-1 to V-12, cited as V-N). Only the CONFIRMED claims and the confirmed parts of the PARTIAL ones are stated
  here as facts; V-9 is unverified.
- **Design and its checks:** `TestOutput/arena-exterior-sky-20261026/DESIGN.md` and `design/` (checks D1 to D10). D3 ran
  ACD.EXE v1.07's own exterior pass under the verifier's rig and compared the rule of section 2 with it: 57 of 57
  states, every pixel of rows 0 to 145, and each of 21 near-miss readings fails at least one state.
- **Design review:** `TestOutput/arena-exterior-sky-20261026/review/design/` (findings R-1 to R-27, its measurements
  `out/r1_tables.json` to `r6_fog_water_remap.json`). **Package:** `TestOutput/arena-exterior-sky-20261026/package/`.
- **Retail data:** the Steam `ARENA` folder, each file read as the game opens it (loose first, then GLOBAL.BSA).
- TestOutput is not durable: this document and the test sources (`ArenaSkyTestData`, the golden resource
  `tests/BethesdaMultitool.Tests/Resources/Arena/arena-sky-golden-v1.tsv`) carry what the code depends on.
- **Addresses** are image-relative `SEG:OFF` in v1.07; DGROUP is 3BA0.

**Labels.** [Read] code at the stated address; [Emulated] the executable's own bytes run under unicorn; [Measured]
counted over retail data; [Inferred] reasoning; [Assumed] a stated choice; [Open] not settled.

**Verdict.** Every exterior frame, before the floor and the scene, 0000:D4B4 paints a water frame below the horizon and
the sky above it, so the sky and water are the exterior's frame clear. BMT draws that background exactly at the game's
pixel grid (`ArenaSkyRenderer.NativeFrame`) and screen-anchored at the viewport (`ArenaSkyBackground`, Shared's screen
background pass) for generated cities and their wilderness windows, at the new game's noon in clear weather (owner
decision O1, 2026-10-27). The scene's lighting stays out.

## 1. The background is the exterior's frame clear

[Read, Emulated; re-1] Each exterior frame draws, in this order (the order inside D4B4 emulated on 12 states where the
sun overlaps a horizon image, 12 of 12; the near miss "sky objects after the hook" 0 of 12):

1. **Below the horizon, the water frame** (0000:DEA8 from D4F7): one frame of `WATERANI.RCI` copied unscaled to rows 73
   to 145.
2. **The sky fill** (0000:DF2F from D50A): rows 0 to 72, an 8-wide dither table whose palette indices 1 to 8 are a
   sliding window into a 256-entry time-of-day strip (`DAYTIME.COL` in clear weather, `DREARY.COL` otherwise).
3. **Stars, sun and moon 1** (0000:E41A from D50D), clear weather only.
4. **The hook** [CD1A] = 2294:0A5D (D510 to D513): in fog by day one index over the whole sky band and nothing else;
   otherwise the volcano (Morrowind), up to 7 clouds (clear weather) and 2 to 5 horizon images placed from the
   location's seed; lightning in night thunderstorms.
5. Then the floor caster and the scene. Rain and snow are drawn over the finished view (0000:A8FB from A3A2); the
   thick-fog pass after the frame (0000:5104 from 4932) remaps every view pixel, the water rows included, and leaves
   the fog band's 0x64 as it is (re-26).

Steps 2 and 3 are skipped while C39A bit 0x20 is set (fog found by the hook in the previous frame). Exteriors never run
the ceiling pass (A34B).

## 2. What ACD.EXE draws

### 2.1 The view and the frame

- **Play view** [Read, Emulated; re-6]: columns 0 to 319 (A914 0, A918 319), rows 0 to 146 (A916 0, A91A 146), set every
  frame by 0000:A5D1 from DGROUP:883E; horizon row C3D8 = 73, centre column C3D6 = 159. The game has no pitch: the only
  other writers of C3D8 are the swim bob 0000:FB1C and the walk bob 0000:FD67 (re-6, re-28). Focal length 160 on both
  axes ([CCF4] = [CCF6] = 160, no writer; re-7, re-28).
- **Water rows** [Read; D6]: 0000:DEA8 copies `CX = A91A - C3D8` = 73 rows from row C3D8, so rows 73 to 145 show frame
  rows 0 to 72. The frame counter `D813 = (D813 + 1) mod 5` advances once per call; frame f lies in EMS page
  C8F2 + (f >> 1), at offset 0x7D00 when f is odd (DEC9 to DEE0). `CB5B = 0` sends DEA8 to the dry fill 0000:DF10, but
  the exterior start 0000:A4B4 to A4E9 sets CB5B = 1 (A4BA) and loads `waterani.rci` (A4BF, DGROUP:BA17) before the sky
  objects loader (A4E9); the cell walk writes 0 only for a dry chasm, id 0x0C (0000:CAB6 to CADF). No exterior .INF
  names dry chasm art [Inferred: exteriors always show water].
- **Row 146** [Read]: nothing in steps 1 to 4 writes it; the game's floor covers it.

### 2.2 Clock, location and weather

- **Clock** [Read, Emulated; re-3, re-9, re-22]: the game clock is the minute count [05CC]. CCFE = ((minutes mod 1440)
  << 10) / 1440 (0000:16F7); the date byte CCA8 = (minutes / 1440) & 31 (0000:1714). A new game sets minute 346,320
  (0000:13FC, from the one-time set-up 21EE:016C): 12:00, CCFE 0x200, CCA8 16, which the game prints as "Tirdas, 1st of
  Hearthfire in the year 3E 389" (re-22; the same start in all three builds, re-29).
- **Location** [Read, Emulated; re-8, re-15, re-21]: the record at DGROUP:A22 (`ArenaLocationRecord`): the latitude word
  CB66 = [A4E] = record +0x2C = (612 - gy) & 0x1FF (copied only by the weather roll, 0000:0F33 to 0F36), the climate [A50]
  = +0x2E, the province [A46] = +0x24, the province-local x and y [A48] / [A4A] = +0x26 / +0x28, and the seed [A56] = the
  +0x34 dword. A wilderness window keeps its city's record [Inferred: the wilderness generator reads the record at
  DGROUP:A22, 217B:00AC].
- **Weather** [Read, Emulated; re-17]: the weather byte BB09 (0 clear, 1 overcast, 2 snowy overcast, 0x81 rain, 0x82
  snow) and the fog flag F81 bit 0, rolled by 0000:0F05 at city entry (0D7B) and wilderness entry (0DAB, 217B:017E) from
  the zone's daily code (re-25). The roll sets the fog flag only with BB09 1, 2, 0x81 or 0x82. The background reads only
  whether BB09 is 0, and F81.

### 2.3 The window of sky colors

[Read, Emulated; re-3, re-4, re-5] k = (CCFE - 0x100) >> 1 when 0x100 < CCFE < 0x300, else 0 (one step every 2.8125
game minutes, 0 to 255 from 06:00 to 17:59). DAC entries 1 to 8 hold strip entries k to k + 7. The strip is
`DAYTIME.COL` when BB09 = 0, else `DREARY.COL` (2294:0428), read through 0000:7530 (the 8-byte header skipped unread,
every byte shifted right 2) into a 0x318-byte buffer whose first 24 bytes are copied to +0x300, so entries 256 to 263
are entries 0 to 7. The dither table is `DITHER.IMG` when CCFE < 0x200, else `DITHER2.IMG` (8 x 100 raw bytes); DITHER
runs index 1 (top) to 8, DITHER2 8 to 1, and the view shows table rows 27 to 99 (re-5). At noon all eight window entries
are the day blue, stored (110, 194, 212) (D2).

### 2.4 The sky fill

[Read, Emulated; re-2, V-1] Rows y = 0 to 72: pixel (x, y) = table[(27 + y) x 8 + (x & 7)] in the play view, so table
row 99 is the row just above the horizon. 40 groups of 8 cover the 320 columns exactly (a view width that is not a
multiple of 8 would be filled a group short or long, V-1; the play view is exact).

### 2.5 Fixed point

[Read, Emulated; re-7, V-2, V-3] The sine table T at DGROUP:B03C holds 640 int16 (S(a) = T[a], C(a) = T[a + 128] for a in
0 to 511). w16 wraps to signed 16 bits; hi(a, b) = w16(floor(a b / 65536)); neg(s) = 32,767 when s = -32,768, else -s.

- 0000:93F0 turns (x, y) by a: with x2 = w16(2x), y2 = w16(2y): (w16(hi(x2, C) + hi(y2, S)), w16(hi(x2, neg(S)) + hi(y2,
  C))).
- 0000:9388 turns (y, z) by a the same way and leaves AX = w16(z2 C(a)), the low word of its last product (V-3).
- 0000:93BC turns (x, z) by a: (w16(hi(x2, C) + hi(z2, neg(S))), w16(hi(x2, S) + hi(z2, C))).
- **Sky point** 0000:E51B (x, y, z, E052): the clock turns (x, y) by t = (CCFE >> 1) & 0x1FF; the latitude tilts (y, z)
  by d = -(CB66 + E052) & 0x1FF; the heading C3DA (512 steps a turn: 0 south, 0x80 west, 0x100 north, 0x180 east,
  clockwise) turns (x, z). The point is hidden when the depth z is 1,000 or less; else sx = trunc(160 x / z), sy =
  trunc(160 y / z) (0000:E032, a truncating idiv).
- **Ring object** (horizon images, clouds, the volcano): at angle a the object is (w16(2 hi(10000, S(a))), w16(2 hi(10000,
  C(a)))), turned by the heading through 93BC, visible when the depth exceeds 100 (292B:057F), x = 159 + trunc(160 x' /
  z').
- The table and the integer forms are load-bearing: exact float trigonometry with truncation differs from the game on
  4,267 of 32,768 sky states (V-2). No closed form reproduces the table (round(32768 sin) clamped, the closest, matches
  463 of 640 entries; round(32767 sin) 184), and entries 512 to 639 differ from 0 to 127 at 20 places (D1, review R-14),
  so BMT reads it from the executable.

### 2.6 Stars

[Read, Emulated; re-12, re-13, re-14, V-8]

- **Table** (0000:E77A, at the end of the sky objects loader 0000:E5C9): the generator 0000:6E10 (state x 0x006D002D,
  returning the new high word; `ArenaRandom`) seeded with [CB6E] (0x12345679 in retail, no writer). 40 entries. Each r
  below is a fresh draw, in this order (review R-23): x, y and z, each a = (r & 0xFFF) + 0x800, negated when a & 2; then
  the kind, an image when r & 3 = 0; for an image, its number STARn.IMG with n = (r & 7) + 1, redrawn until it fits (n of
  6 to 8 at most once each); for a cluster, the count (r & 3) + 2, then per pixel dx = w16(r) >> 9, dy = w16(r) >> 9
  (arithmetic shifts) and color 0x40 + r % 10. Retail: 9 images (STAR6, STAR7 and STAR8 once each), 31 clusters, 112
  pixels; the unsigned shift matches 36 of the 112.
- **Placement** (0000:E6E9): each entry through E51B with E052 13; the hidden flag is ignored (E703 call, E706 add, no
  test), so a star at a depth of 1,000 or less sits at its rotated, unprojected (x, y); then (+159, +73). The near miss
  "carry respected" changes 52 of 32,768 states.
- **Drawn** where 0 < x < 319 and 0 < y < 73 (a cluster pixel at its own position, an image at its anchor), and only where
  the dark test passes on the index p on screen there: strip entry k + p has all three 6-bit channels below 16. A sky
  pixel p = 1 to 8 tests the entry one past its own DAC color; a later star over an earlier star's pixel tests k + that
  color (V-8). An entry past 263 reads heap memory past the 0x318-byte strip [Open]. An image star blits with its
  top-left at the anchor, index 0 transparent, clipped at row 73; a cluster pixel is one write.
- Consequence [Measured through the rule, re-14]: stars cover the night sky, leave from the horizon up between 06:15 and
  06:31 and return from the top between 17:27 and 17:44.

### 2.7 Sun and moons

- **Sun** [Read, Emulated; re-7]: only when BB09 = 0 and 0x100 <= CCFE < 0x300; (0, 15000, 0) through E51B with E052 13;
  not drawn when hidden; SUN.IMG (29 x 25) top-left at (159 + sx, 73 + sy) when its rectangle meets the view above the
  horizon (0000:E4D2: x < 319, x + w > 0, y + h > 0, y < 73), drawn by 0000:5A6A (index 0 transparent, no light row),
  clipped at rows 0 to 73. The sun rises in compass west at 06:00 and sets in the east. Its noon elevation, with
  s = (CB66 + 13) & 0x1FF read as a signed 9-bit value (s - 512 when s >= 256; review R-17): 90 - |s| x 360 / 512
  degrees, north when s > 0, south when s < 0 (CB66 0: 80.9 north; 76, Solitude: 27.4 north; 438, Senchal: 47.1 south).
- **Moons** [Read, Emulated; re-9 as corrected by V-3, re-10]: moon 1 = (0, -8000, 0), moon 2 = (0, -12000, 3000), each
  turned in (y, z) by (CCA8 & 31) << 4 through 9388, then E51B with E052 30 (moon 1) or 45 (moon 2), moon 2's x being
  9388's leftover AX (at most 49.1 degrees off its plane, V-3). Drawn at any hour in clear weather, top-left at the point,
  only when the point's x is not negative (E4A4 / E4BD `js`) and through E4D2's rectangle test. Moon 1's frame: MOON01.DFA
  frame CCA8 & 31 (36 x 28), reloaded when the date byte changes (re-10).
- ⛔ **Moon 2 draws nothing** [Read, Emulated; re-11, all three builds]: 0000:E6CB decodes MOON02.DFA frame (CCA8 + 14) &
  31 to the caller's DI, and moon 2's caller passes the address of its pointer (E499 `mov di, 0xCCAE`), so the frame lands
  at [9030]:CCAE to D09D while the blit reads the buffer the pointer names, [9030]:86D1 to 8AC0, which nothing writes. On
  a fresh page (zero) nothing is drawn; a sentinel page showed 1,008 of 1,008 sentinel pixels.
- The moons' dark parts are index 4, a window entry (35,899 of 54,536 opaque frame pixels), so they show the current sky
  color (V-6).

### 2.8 Horizon images and clouds

- **Loader** 2294:08B9 [Read, Emulated; re-15: 1,386 of 1,386 runs]: at exterior entry and at every light-row change. The
  generator's state = [A56] (the game's own state saved and restored around it); the shared page [C8F8] is the only free
  page (0xFFFF bytes); the volcano first (2.9); the family by climate [A50]: 1 or 4 MOUNT0nn.IMG, n 1 to 11; 3 or 5
  DESERTn.IMG, 1 to 4; else TEMPnn.IMG, 1 to 10. count = (r & 3) + 2 horizon attempts; each: n = r % N (0 means N), the
  whole file bump-allocated in the page or the attempt skipped, with no further draw, when it does not fit; then angle
  a = r & 0x1FF and the ring direction. Then only when BB09 = 0: state += CCA8 (32-bit) and 7 cloud attempts of
  CLOUDnn.IMG, n 1 to 17, each drawing its header row y = r & 63 before its angle. Near misses: clouds without the date
  924 runs differ, no page limit 827, no draw for the cloud row 462.
- **Draw** (the hook, any light row, not fog) [Read, Emulated; re-16: 960 of 960 hook frames]: the clouds in list order,
  then the horizon images; each turned by the heading and drawn when z' > 100; x = 159 + trunc(160 x' / z') - (w >> 1);
  y = the cloud's row, or 73 - h + 1 for a horizon image (its bottom row on the horizon, which the clip removes); bottom
  clip row 72 (A91A = C3D8 - 1 during the lists, 2294:0A9D); blitted by 0000:5828 with flags |= 0x800 (index 0
  transparent). No player position enters: no parallax.
- **Seed 0** [Emulated, Inferred; V-7]: every High Rock (province 0) location has seed 0 by the record formula, so the
  generator returns 0 until the date is added: two copies of the family's last image at angle 0 (due south) on every
  date; on date 0, CLOUD17 at row 0, angle 0.

### 2.9 The volcano (Morrowind)

[Read, Emulated; re-21, V-11; D7] When [A46] = 3: d = max(|132 - x|, |52 - y|) + min(|132 - x|, |52 - y|) / 4 (integer)
over the province-local point; d < 150 loads VOLCANO2.DFA (122 x 100, 6 frames), else VOLCANO3.IMG (179 x 70);
VOLCANO1.DFA is never chosen. Direction: 0000:E06A's octant arctangent from the point toward (132, 52) (c = |x - 132|,
e = |52 - y|; a = 64 c / e when c <= e, a divisor of 0 taken as 1, else 127 - 64 e / c; 255 - a when y > 52; then 511 -
that when x < 132), the object at the ring direction of a. Allocated first in the page and drawn first in the hook, with
the full view clip (rows 0 to 146, before 0A9D narrows it, V-11), projected like a ring object:

- VOLCANO2: frame [CCBC] mod 6 ([CCBC] counts frames), top-left (sx - (w >> 1), 73 - h + 1), only when x < 319 and x + w
  > 0, through 0000:5A66 (index 0 transparent).
- VOLCANO3: top-left (sx - (w >> 1), 73 - h + 2) through 0000:5828 ⛔ **with its header's flags as stored** (292B:0278 to
  028E calls 5828 without the OR 0x800 the hook applies to the lists): the retail file sets 0x800, so it draws index 0
  transparent; a header without it draws index 0 opaque (D7).
- Never darkened at night (re-15, re-21).

### 2.10 Weather and fog

- **Clear (BB09 = 0)** draws the stars, sun, moon 1 and the clouds and takes DAYTIME.COL; **any other weather byte**
  takes DREARY.COL and draws none of them, while the horizon images and the volcano still draw [Read, Emulated; re-4,
  re-7, re-15]. Rain with the fog flag clear takes DREARY.COL too: the strip follows BB09, not the fog flag (re-4).
- **Fog by day** [Read, Emulated; the confirmed part of re-18]: with F81 set and 0x100 <= CCFE <= 0x300, the hook
  (2294:0B01) fills rows 0 to 72 with C3C7 (0x64, as the roll sets it with fog) and returns before the volcano, clouds,
  horizon images and lightning, and sets C39A bit 0x20, so from the next frame the fill, stars, sun and moons are skipped:
  the steady state is rows 0 to 72 all 0x64 with the water below. The thick-fog pass maps 0x64 to 0x64 in all 13 FOG.LGT
  rows (re-26). At night 2294:0B78 / 0B8A clear the fog for good. The F82 "later day" path is [Open] (re-18 PARTIAL).

### 2.11 Light rows at dawn, dusk and night

[Read 0000:039F to 04ED; the row choice and the window colors Read, the remaps Emulated (D3 through 0000:027A and 02F2);
review R-15] The schedule 0000:0390 (every main-loop pass) picks the light row: night (CCFE < 0x100 or > 0x300) row 10;
dawn (0x100 to 0x10F) row T[CCFE - 0x100]; dusk (0x2F1 to 0x300) row T[0x300 - CCFE]; full day (0x110 to 0x2F0) none.
T = the 16 words at DGROUP:3D46 >> 8 = 10, 9, 8, 7, 6, 5, 4, 4, 3, 3, 2, 2, 1, 1, 0, 0. With a row n:

- 0000:027A re-runs the loader and remaps every horizon and cloud image through row n (9 of 9 images, re-15).
- 0000:02F2 reloads the water frames (0000:DFDB with [CD00] = 0xFFFF) and remaps pages C8F2 to C8F2 + 2 through row n:
  the water is darkened from the file's bytes, not cumulatively.
- Both remap through the light table the game holds at the time, [CCC2] (2294:032E loads FS = [CCC2]; review R-3):
  NORMAL.LGT's rows, but FOG.LGT's while fog holds (F81 set, 0x100 <= CCFE <= 0x300), so in fog at dawn or dusk the
  water takes FOG.LGT's row n (FOG.LGT and NORMAL.LGT row n differ on 23,313 to 23,360 of the 23,360 pixels of water
  frame 0's rows 0 to 72). [Inferred, not emulated]: the night path 2294:0B8A reloads NORMAL.LGT but does not re-run
  02F2, and dusk's row 10 equals night's, so water remapped in fog can keep FOG.LGT's row 10 all night.
- The volcano, sun, moons, stars and the fill are never remapped; NORMAL.LGT and FOG.LGT keep indices 1 to 8 in all 13
  rows (V-6).

### 2.12 Colors (the DAC behind the indices)

[Read; re-3, re-4, re-17; D8] After the weather roll the whole PAL.COL is in the DAC (0000:101E to 102A); the sky reset
(0000:068A) and the window (2294:0341) rewrite entries 1 to 8; the schedule writes entry 0x71, the window color: clear
full day (0, 0, 0), fog by day (0x22, 0x22, 0x25), night (63, 41, 0), dawn and dusk the 16 colors at DGROUP:3D66 + 3i
(from (63, 41, 0) down to (3, 3, 0)), all 6-bit. Among the sky's images only STAR7's single pixel uses 0x71; the clouds
use the window entries 1 to 8 on 594 of 48,113 opaque pixels and the moons index 4; the sun, the other stars, the
horizon images, the volcano and the water use neither (V-6, D2).

### 2.13 What the game draws that is not a background

- Rain (60 streaks of 0x67) and snow (100 flakes of 0x10) over the finished view, scene included (re-20, V-4); BB09 2
  draws neither.
- Lightning: only at night with BB09 & 0x7F = 1 and the thunder bit, a random start each frame, three frames of flash
  fills (16, 35, 119) and a bolt (re-19).
- The thick-fog FOG.TXT pass remaps every view pixel of rows 0 to 146 through FOG.LGT (2B39:0004, re-26): the scene and
  the water below the horizon change; the 0x64 band does not.

## 3. The moment BMT shows

`ArenaSkyState.Recommended(record)`, owner decision O1 (2026-10-27): 12:00 on the new game's first day, Tirdas, 1st of
Hearthfire 3E 389 (minute 346,320, CCFE 0x200, date 16), clear weather, no fog, at the location's own latitude word,
climate, province, point and seed. A still picture: water frame 0 and VOLCANO2 frame 0 (owner call O5).

What it shows (the census, over the 256 cities of provinces 0 to 7 with a known position; the review's check R3 recomputed
it and finding R-9 defined its criterion): an object is in view when, at any of the 512 headings, its rectangle passes 0000:E4D2's test in
the play view (x < 319, x + w > 0, y + h > 0, y < 73; moon 1 also needs its top-left x >= 0), and for the volcano when
its horizontal extent overlaps columns 0 to 318 in front of the viewer. At noon all eight window entries are one day
blue, so the band is uniform; the noon sun is in view in 5 cities (0:6, 0:7, 2:0, 2:1, 2:2, the far north); moon 1
(frame 16) in 39; VOLCANO2 is placed in 30 Morrowind cities and VOLCANO3 in 2, all 32 in view at some heading; 32 seeds
are 0 (High Rock: two copies of one horizon image due south). The Imperial City (8:0) is a generated city and draws the
sky from BMT's record, but its checked-in generation vector carries no global position, so no golden state or census
figure pins its inputs (review R-27).

## 4. BMT's rule

`ArenaSkyRenderer` (`Core/Worlds/Arena`), built only from bytes already read (`ArenaSkyAssets`, `ArenaWorldSky`); the
rules and tables in `Core/Formats/Arena` (`ArenaSkyTables`, `ArenaSkyTrig`, `ArenaSkyRules`, `ArenaSkyStars`,
`ArenaSkyLoader`); rule id `bmt.arena.sky/1`.

### 4.1 The native frame and beyond it

- `NativeFrame(heading)`: 320 x 147 indices; rows 0 to 145 are section 2's frame (D3: ACD.EXE's own frame on 57 of 57
  states); row 146 continues the water with frame row 73.
- Beyond the play view [Assumed, stated]: the frame is evaluated over the image's native window with the play view's
  rectangle widened to it (left = min(X0, 0), right = max(X1, 319), top = min(Y0, 0)), the centre column 159 and the
  horizon row 73 unchanged. The fill's table row is max(0, 27 + Y), so above native row -27 row 0 repeats; its column is
  X & 7 for any X. The water continues with its frame rows 73 to 99 and mirrors past them and past columns 0 to 319
  (period 200 rows and 640 columns). The stars' strict bounds, E4D2's test and the clips use the widened rectangle; the
  moon's x >= 0 test stays absolute.
- A star whose dark test reads past entry 263 counts as not dark (not drawn): BMT's stated rule where the game reads heap
  bytes (review R-5). Pinned by a synthetic dusk state (17:55, CCFE 0x2FC, k 254, heading 0x58), where star 4 at (129,
  22) tests entry 254 + 0x40 = 318.

### 4.2 Camera inputs (`ArenaSkyCamera`)

- **Heading** [Assumed: BMT's rounding of an integer game word]: from the document forward f (+X east, +Y up, +Z south),
  h = round half away from zero (atan2(-f.X, f.Z) x 256 / pi) & 511, the inverse of `ArenaWorldFrame.HeadingForward` on
  its 512 headings; a vertical forward gives 0. The sky moves in the game's 1/512-turn steps (12 image pixels at 1080)
  while BMT's world turns continuously (owner call O8).
- **Shift** S in image rows (owner call O2, HorizonLocked): S = round half away from zero (M22 tan(p) Hi / 2), p =
  atan2(f.Y, sqrt(f.X^2 + f.Z^2)) positive up, M22 the request camera's vertical projection scale, Hi the image height,
  clamped to -2,048 to 2,047; 0 for an orthographic lens. The band's horizon stays on the lens's horizon line: the game's
  own degree of freedom (everything in its background is placed from C3D8, which the bobs move) applied to BMT's pitch.
  Roll is ignored. At a 60 degree lens and 1,080 rows, 15 degrees up gives S = 251. The game-centred alternative (S = 0)
  is no shipped mode; the tests use it as a near miss.

### 4.3 The viewport map

The image is the viewport's own size, capped at 4,096 a side (`ScreenBackgroundImageSize.Of`), evaluated at each image
pixel's centre with fy = Hi / 147 (Hi the image height; review R-22) and fx = 5 fy / 6 (mode 13h's 320 x 200 shown at
4:3), native column 160.0 and row 73.5 (the horizon pixel's centre) at the image centre:

    X(x) = floor(((2x + 1 - W) 882 + 1,600 Hi) / (10 Hi))
    Y(y) = floor(((2 (y - S) + 1) 147) / (2 Hi))

⛔ Both numerators can be negative (X left of native column 0; Y above the view when S > 0): floor divisions, never C#'s
truncating `/`. At 1,600 x 882 the image is the native frame in 5 x 6 blocks (D4); at 1,920 x 1,080 it shows native
columns 3 to 316 and rows 0 to 146. The game projects straight ahead onto column 159 (pixel centre 159.5), so a sky
object straight ahead lands half a native column left of BMT's lens axis (review R-16, stated). Against BMT's 60 degree
lens the sky spans 1.047 times BMT's world per degree horizontally and 1.257 times vertically: screen-anchored, the trade
the owner accepted for Redguard and Daggerfall.

### 4.4 Content key

64 bits: bits 48 to 63 a 16-bit FNV-1a fold of everything but the camera (the state, the tables' results, the colors,
every decoded image, the remapped water), bits 39 to 47 the heading (0 in fog by day, whose picture does not depend on
it), bits 27 to 38 S + 2,048, bits 14 to 26 the image height, bits 0 to 13 its width. No frame counter (no clock).

### 4.5 Which documents draw it

- A generated city (`arena/location/p:l`) and its wilderness (the default window `arena/location/p:l/wilderness` and
  every listed window under it) draw the sky from the city's own record (a wilderness window keeps its city's, 2.2).
- A map level or chunk opened by file (a city-kind MIF such as IMPERIAL.MIF, which holds one level and no INFO chunk, or
  a WILDnnn.RMD) carries no location record and gets no sky; the Inspection panel's Background line says why (owner call
  O3).
- Interiors, random dungeons and wilderness dungeons get no sky: ACD.EXE runs no sky pass there, and their own frame clear
  was not examined.
- The clock: no frames a second and first frame 1 (`ClassicSolidScreenBackground.FirstFrameNumber`), so a Maps pane that
  shows an Arena exterior first seeds its counter where a Redguard sky starts.
- `render classic-world` draws it (the receipt's `appearance.screenBackground.description` is the renderer's summary);
  the 2D maps, the Assets pane and `sprite render` are unchanged.

### 4.6 Declines

The world sky (`ArenaWorldSky.Load`) declines with the reason, and the viewer keeps its clear color: no sky tables (the
generator's reason); a missing file; a file that does not decode as the game reads it (a water file shorter than one
frame, an IMG or DFA the decoders refuse); a COL whose header is not 776 bytes with magic 0xB123 (BMT's check: 0000:7530
skips the 8-byte header unread; no retail file is affected; review R-26). `ArenaSkyState` refuses a weather byte the
roll never writes, the fog flag with clear weather (review R-26), and fog outside full day (CCFE 0x110 to 0x2F0), where
the remaps would read FOG.LGT's rows (2.11), which no golden state reached (review R-3).

### 4.7 Implementation costs and ownership

The following is a source review of the existing loading and rendering paths, not a timing or allocation benchmark.
`W` and `H` are the output image dimensions (at most 4,096 each); `C` and `R` are the distinct sampled native columns
and rows, with `C <= W` and `R <= H`. The callable dispositions keep the source order, clipping and integer rules above.

- **`ArenaSkyAssets.Read`:** loading work follows the bytes returned by the caller's reader and all decoded pixels.
  The page-budget check asks the reader for file lengths, and accepted occurrences can read the same filename again;
  this layer promises no read deduplication. The DFA decoder materializes every moon or volcano frame before the
  selected frame is retained, so peak temporary storage includes the full decoded animation. Returned assets retain
  the selected indexed images, palettes, 800 dither indices, 32,000 water indices and optional light table, with no
  file handle. Reader caching belongs to the caller. Keep the current refusal and read ordering; changing decoding
  or adding a cache requires a separately demonstrated loading bottleneck.
- **`ArenaSkyTables.Read`:** after existing executable-build identification, table extraction and validation visit
  640 sine words, the star seed and two 16-entry ramps. Only these fixed-size arrays are allocated; the constructor
  wraps its owned arrays in read-only views without copying the executable image. Keep the measured offsets and
  validation together, since accepting the wrong table is a fidelity failure.
- **`ArenaSkyRenderer` construction:** prepares 256 colors, the 264-entry RGB strip, copied dither and water buffers,
  the clear-weather 40-star field, and placement arrays. A light row also allocates remapped cloud and horizon
  images; otherwise those decoded images, like sun, moon and stars, are retained by reference. Construction then
  scans the retained data once for `Identity`. Its pixel work is linear in those buffers, in addition to the star
  generator's existing random draws and retries. Keep this preparation outside the per-frame path; it performs no I/O.
- **`ArenaSkyRenderer.Identity`:** one pass over the retained indexed bytes, colors, star data and placements,
  without payload copies. It runs during construction, not on camera motion. The 16-bit fold is a compact redraw
  discriminator, not cryptographic source provenance or a collision-free identity. Keep its input ordering and the
  separate camera fields; the explicit unsigned casts in `Describe` preserve the same valid bit patterns.
- **`ArenaSkyRenderer.Fill`:** constructs the two axis maps, composes `C * R` byte indices, then writes all `W * H`
  output pixels. Repeated native rows copy the preceding packed row. Work is `O(W + H + W * H)` plus composition;
  temporary axis/grid storage is `O(W + H + C * R)`, plus the star-write dictionary below. The grid alone is at most
  16 MiB; that is not a bound on the caller's output, retained assets or total process memory. Keep the existing
  distinct-coordinate and repeated-row reuse; no additional image cache is introduced.
- **`ArenaSkyRenderer.Compose`:** initializes every sampled grid cell, then visits layers in engine order. Fog
  returns after the base fill. Clear weather additionally records star writes in a temporary dictionary, including
  unsampled coordinates needed by later stars' dark tests. Cost is `O(C * R)` plus sprite traversal and lookup work.
  Keep the ordered passes and those unsampled writes; dropping them changes overlap results.
- **`Canvas.Blit`:** visits source rows, rejects clipped rows, and skips unsampled rows when no star-write sink is
  required. Remaining rows visit source pixels and look up sampled columns after clipping/transparency checks.
  For a source of `Ws * Hs`, an upper bound is `O(Hs * (lookup(R) + Ws * lookup(C)))`, plus sink dictionary operations.
  It allocates no intermediate image; only a supplied sink can grow. Keep the shared clipping and transparency path,
  since the star sink intentionally records writes even when the final image does not sample their coordinates.
- **`SampleAxis.IndexOf`:** contiguous coordinates use an `O(1)` offset/range check; sparse coordinates use
  `O(log N)` binary search over the increasing distinct-coordinate array. Neither branch allocates. `Value` and
  `Slot` are direct array reads. Keep this existing specialization rather than adding another lookup structure.

The four data records (`ArenaSkyObject`, `ArenaSkyStar`, `ArenaSkyPlacedImage`, `ArenaSkyImage`) have their own source
files without changing their declarations or ownership. Renderer-only `Placed`, `SampleAxis` and `Canvas` remain
nested implementation details. These source dispositions do not establish new runtime measurements or expand the
qualified weather, clock, source-build or viewport behavior.

## 5. Colors

256 packed colors (`ScreenBackgroundPixels.Pack`): PAL.COL as stored (BMT draws every Arena .COL as stored); entries 1 to
8 the strip file's stored entries (k + i - 1) & 255; entry 0x71 the schedule's 6-bit window color promoted by bit
replication (`Palette.PromoteVga6Bit`, (v << 2) | (v >> 4): night (63, 41, 0) is (255, 166, 0); a plain shift gives (252,
164, 0); review R-24); the dark test reads the strip's stored bytes shifted right 2, as the game's buffer holds them. The
noon window is eight times stored (110, 194, 212) (DAC (27, 48, 53)).

## 6. Golden states and pins

- **The resource** `Resources/Arena/arena-sky-golden-v1.tsv` (the design's `design/out/arena-sky-golden-v1.tsv`): 57
  states, each ACD.EXE v1.07's own frame under the verifier's unicorn rig (one fresh machine per state; the location
  written into the record fields; the loader 2294:08B9; the water frames 0000:DFDB; the light row's remaps 0000:027A and
  02F2 as the schedule picks them; D813 = 4 (frame 0), CB5B = 1, CCBC = 0; 0000:D4B4 run twice with only the scene
  routines 0000:C923, B358 and B4E8 stubbed, the second pass kept). Columns: set, name, minute, BB09, fog, heading,
  latitude word, climate, province, x, y, seed (hex), CCFE, date, light row (- by full day), index = SHA-256 of rows 0 to
  145 (46,720 bytes), rgb = SHA-256 of those indices through section 5's colors, three bytes a pixel. 27 retail states
  (Solitude 2:0, Senchal 6:2, North Point 0:0, Stormhold 7:0, Markgran Forest 3:18 with VOLCANO2, Tear 3:6 with
  VOLCANO3, Gilane 1:2, Hegathe 1:1 at the default moment, plus night, dawn, dusk, morning, overcast, rain, fog and date-0
  states) and 30 synthetic.
- **The synthetic install** (`ArenaSkyTestData`, restating the design's generator `a_synth.py`): one xorshift32 stream
  per file (x ^= x << 13; x ^= x >> 17; x ^= x << 5 on 32 bits; each draw the new state, a byte its low 8 bits); each
  file's seed and layout is in the test data's remarks, and the tests pin every file's SHA-256 first (PAL.COL
  `55506a0d...1915`, DAYTIME.COL `8de42e9d...25f0`, MOON01.DFA `a8e3f3e0...a604`, WATERANI.RCI `8c2f478e...336d`).
  `ArenaSyntheticExecutable.PlantSkyTables` plants a synthetic sine table (round(32767 sin) perturbed by +-1 on 61
  entries from seed 2800, the anchors re-imposed; SHA-256 `0189202d...788a`), the star seed 0x2468ACE1, and the retail
  light ramp and window ramp (the rig ran over ACD.EXE's own image, whose ramps those are; review R-4).
- **Tables** (D1): the retail sine table's SHA-256 (its 1,280 little-endian bytes)
  `61bba89ebcf7de1f1fa59f708e6ee7b8cea41e9e6513b25237045047aa645d8f`; the light ramp words 0x0A00, 0x0900, 0x0800,
  0x0700, 0x0600, 0x0500, 0x0400, 0x0400, 0x0300, 0x0300, 0x0200, 0x0200, 0x0100, 0x0100, 0x0000, 0x0000; the window ramp
  (63, 41, 0) to (3, 3, 0). `ArenaSkyTables` refuses a table without the sine anchors and shape, a ramp that does not
  start at 0x0A00 and end at 0, or a window ramp that does not start at (63, 41, 0).
- **Star table text** (review R-9): per entry "x,y,z,n" with n the image's 0-based number, or "x,y,z,c" followed by the
  pixels "dx:dy:color" joined by '/'; entries joined by ';'; ASCII; SHA-256. Retail (seed 0x12345679)
  `9cb35776a7252a049cc0f15af6289222ee908b38d5f0d2f5609ab13f2e12578b` (the investigator's table, equal to the game's
  emulated one, re-12), first entry (3256, -4290, -5927) image 2; synthetic (seed 0x2468ACE1)
  `71d96bee8f22661b5ed241b7087e7cdb2e28ed635178e9d205944f8dcccee8ec`, first entry (-2611, 3601, 4520).
- **DFA frames** (D5, review R-9): BMT's `ArenaDfaDecoder` equals the game's 0000:5656 on every frame (the verifier's
  decoder, experiment v11; the review's `r2_dfa.json` restates it). Pin: the SHA-256 of every frame's palette indices
  concatenated in frame order: retail MOON01.DFA `036f3ebfd5592ea671cb797f24da1750db50eccd486d1f2ad3eee2bbcb3593eb`,
  MOON02.DFA `2d125661be9a07129045dbceefe72102d8e6cfc37aaa1a4b2bd5aec4f1d221dc`, VOLCANO2.DFA
  `1f4eca866225904f8a879e78700ee5e803b433a266cf45577c64a6ea45503448`.
- **Adaptive** (D4, over the synthetic noon, latitude word 87, heading 0x100): 1,920 x 1,080 `b8e646f8...4e71`; 2,560 x
  1,080 `08daa024...53fa`; 1,920 x 1,080 pitched 15 degrees up (S 251) `9dc35fa2...baec`; the full digests are in
  `ArenaSkyRendererTests`.

## 7. Cross-build

- re-24 (PARTIAL): the 32 sky routines of the first version occur in A.EXE v1.06 and v1.04 with the same moon-2 defect,
  star seed and flash colors (content search confirmed); the per-routine signature counts were not re-derived. re-29
  (CONFIRMED): the same start clock in all three builds.
- D1 [Measured; review R-14 confirmed each, with no relocation inside any table]: the four tables are byte-identical in
  the three builds, each found exactly once:

  | Table | v1.07 DGROUP | v1.06 | v1.04 |
  |---|---|---|---|
  | Sine (640 int16) | B03C | AEA6 | A96A |
  | Star seed (u32) | CB6E | C9E0 | C4A4 |
  | Light ramp (16 u16) | 3D46 | 3C0A | 3AA2 |
  | Window ramp (16 x 3 bytes) | 3D66 | 3C2A | 3AC2 |

- BMT reads the tables at each build's offsets (`ArenaGenerationBuild.SkySineTable`, `SkyStarSeed`, `SkyLightRamp`) and
  applies the v1.07 rule to whichever measured executable `ArenaWorldGenerator` opens (ACD.EXE first, which every install
  BMT opens carries). For A.EXE v1.06 and v1.04 the rule rests on re-24's signatures [Inferred, not emulated], and the
  renderer's summary says so (review R-25).

## 8. Stated approximations and Open

**Stated approximations** (each in the renderer's remarks, and where it shows, in its summary):
- A still picture: water frame 0 and VOLCANO2 frame 0; the game advances both once per rendered frame (D813, CCBC).
- Moon 2 draws nothing: its blit source is memory nothing writes, zero on a fresh page [Assumed].
- Beyond the play view (4.1): the fill's top row repeats above native row -27; the water continues and mirrors; the view
  rectangle widens; the moon's x >= 0 test stays.
- Pitch (4.2): the horizon-locked shift is BMT's (the game has no pitch); S clamped; roll ignored.
- The heading moves in the game's 512 steps while BMT's world turns continuously.
- The half native column between the game's projection centre (159.5) and BMT's image centre (160.0) (review R-16).
- Colors: .COL entries as stored; 0x71 promoted by bit replication; the 6-bit DAC's display expansion is not modeled.
- The lower background is always water (CB5B = 1 at entry, Read; no exterior ships dry chasm art, Inferred).
- The steady state only: the entry frames (the roll's PAL.COL in DAC 1 to 8 until the reset, V-9; a stale C39A bit 0x20
  costing one frame, V-10; fog's first frame) are not drawn. By day the next window step corrects the entry state within
  2.8 game minutes; at night a wilderness window's band may hold PAL.COL's 1 to 8 until dawn if the reset is skipped
  there (review R-12; Open, O-2).
- A wilderness window takes its city's record (Inferred, 2.2).
- Screen-anchored: the band does not stay locked to distant geometry except at the horizon line.
- The background shows wherever BMT's geometry ends: past a city map's edge and past the 2 x 2 chunk wilderness window,
  where the game, which keeps its window centred on the player, shows more wilderness; the game's view distance and
  out-of-map floor were not examined (review R-10).
- A star whose dark test passes entry 263 is not drawn (4.1; review R-5).
- Not drawn: rain and snow (overlays after the scene), lightning, the thick-fog pass (it remaps the scene and the water
  below the horizon; the 0x64 band is unchanged), the scene's lighting, and the scene textures' DAC entries 1 to 8 and
  0x71 (BMT draws them through PAL.COL, whose 0x71 is white where the game shows black by a clear day).
- A.EXE v1.06 and v1.04: the tables at their measured offsets and the v1.07 rule (re-24's signatures, not emulated).

**Open:**
- O-1 What a running game holds at page 6 0x86D1 to 0x8AC0, so moon 2's real appearance.
- O-2 The wilderness-entry state of [05C8] bit 0x800 and so whether the sky reset follows the roll there (V-9,
  unverified): by day the entry frames only; at night possibly the whole night (A-list above).
- O-3 The F82 "later day" fog path (re-18, PARTIAL).
- O-4 The real-time minute rate (re-27, PARTIAL; no PIT write at all, V-5). Moot for a still picture.
- O-5 Which scene textures use indices 1 to 8 and 0x71.
- O-6 Arena interiors' frame clear (the ceiling pass, the fog interiors' 0x64 band through CB5C, DEA8's water, lava or dry
  fill indoors): not examined; interiors keep the viewer's clear.
- O-7 The 6-bit display expansion.
- O-8 Whether New Game can run twice in one session (v1.07 would then start at minute 0).
- O-9 Fog at dawn, dusk and night: the remaps read FOG.LGT's rows (2.11), not emulated; BMT refuses such a state.
- O-10 The heap bytes a star's dark test reads past entry 263 (V-8; BMT: not dark).
- O-11 What ACD.EXE's floor caster draws beyond its range and past a city map's edge (review R-10).
- The scene's lighting needs Shared's palette light programs (`TestOutput/shared-classic-lighting-20261027/DESIGN.md`);
  at the default clear noon the game shades nothing, so the default picture needs none of it.
