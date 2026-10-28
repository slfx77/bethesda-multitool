# Daggerfall exterior sky, read and emulated from FALL.EXE 1.07 (2026-10-26)

**Sources.** FALL.EXE 1.07, the Steam `DF\DAGGER` build (1,864,183 bytes, sha256 `0c89487d...1bea`), the DOS/4GW LE
executable, read with two independent loaders that map its three objects and apply all of its fixups (37,553 of types
7, 8 and 2), listed with capstone and emulated with unicorn; the 1.0 CD build (1,837,675 bytes, sha256 `ee37d9e5...2b53`)
compared instruction by instruction. One round, an investigator and a binding verifier that shared no code with it, then
a design and its review:

- `TestOutput/daggerfall-exterior-sky-20261026/re/REPORT-from-journal.md` (the investigator, claims S1 to S29);
- `TestOutput/daggerfall-exterior-sky-20261026/verify/REPORT-from-journal.md` (binding: 28 of 29 claims CONFIRMED, S27b
  REFUTED, corrections C1 to C5, additions V1 to V8; its own model equals FALL.EXE's view bytes, DAC writes and anchor on
  3,000 of 3,000 random states over two seeds, each of 18 near misses failing on both);
- `TestOutput/daggerfall-exterior-sky-20261026/DESIGN.md` (checks D1 to D8 in `design/`) and its review (`review/`,
  findings F01 to F11).

TestOutput is not durable (it was wiped once, 2026-10-15), so this file and the test sources carry what the code depends
on. FALL.EXE's frame is +X east, +Y down, +Z north; A is the pitch word, B the yaw word, 2,048 units a turn.

**Labels.** [Read] code at an address; [Emulated] FALL.EXE's own bytes run under unicorn; [Measured] counted over game
data; [Inferred]; [Assumed] a stated choice; [Open].

## 1. The sky is the exterior's frame clear

- [Read, S1] The main loop calls the sky pass sub_3478D at 0x10345, before the scene render sub_10B11 at 0x10354; both
  are gated by [0x187CA8]. Env [0x1789FA] 3 (dungeon) returns at 0x34877 after the water and light update, env 2
  (building) after 0x348D9..0x3496B; only env 1 (exterior) reaches the sky (C4: any env other than 2 and 3 would, but
  only 1, 2 and 3 are ever stored).
- [Read+Emulated, S2] In an exterior the pass writes exactly the first R x 320 bytes of the view [0x143550], R = 199 in
  the full view and 154 in the reduced; the night 0xDF fill writes all 64,000 bytes. It composes in the back buffer
  [0x147954] (0x19000 bytes from sub_149E00) and copies R rows (0x3598A..0x359A8 by day, 0x35CB9..0x35CD7 by night); fog,
  steep and 0xDF are memsets. 300 of 300 states under two sentinel patterns.
- [Read, S22] The scene then renders with gap-fill mode 2 (0x10E1C..0x10E21), which fills nothing, so [0x196283]'s
  exterior values never show and the sky is the frame clear (classic-frame-clears-20261022.md section 2).

## 2. What FALL.EXE draws

With t = clock mod 1,440 and day = clock / 1,440, both unsigned:

- **Day flag** [Read+Emulated, S3]: [0x199808] = 360 < t < 1,080 (0x34892..0x348CA); 359, 360, 361, 1,079, 1,080, 1,081
  are night, night, day, day, night, night (inclusive bounds 4 of 6).
- **Zone** [Read, S13]: 0x179D74[climate byte] (sub_1FFF1), 0, 0, 1, 2, 3, 4, 5, 5, 5 for 224 to 232. The climate byte
  [0x19627B] has exactly two writers, both in sub_2010F (CLIMATE.PAK at the 1-based column (X >> 15) + 2, the 0-based
  (X >> 15) + 1, and row 499 - (Z >> 15) clamped 1..499), which store 228 for the ocean 223, so the ocean is zone 3. ⛔ 0x179D74[223] read raw
  is 0, the desert. BMT: `DaggerfallTextureVariants.ClassOf`, the one place it keeps the table.
- **Weather** [Read+Measured, S14, S16, S20]: w = the zone's weather byte, 0 clear, 1 cloudy, 2 overcast, 3 fog, 4 rain,
  5 snow and 6 thunder (the names of 5 and 6 Inferred: 5 occurs only in winter rows, 6 in summer rows too); fog is
  (w & 0x7F) == 3 or bit 7 set (the generator sets bit 7 on rain and snow). weather' = override - 1 (8-bit) when the
  region override byte 0x18F08C + 0x50 x region is nonzero, else w; weather' is read only by the night 0xDF test (and
  the rain and snow overlays); the day loader and drawer read w.
- **Set** [Read+Emulated, S12]: by day in a weather other than fog, file = T[W[w] x 3 + C[zone] x 15 + v], v =
  rand_range(0, 2) right after srand(day) with Watcom's LCG (state x 0x41C64E6D + 0x3039, result (state >> 16) &
  0x7FFF; rand 0x9DC25, state 0x1889F0, srand 0x9DC49, rand_range 0x7D6AE = lo + rand() % (hi - lo + 1)). 1,000 of 1,000
  days (day mod 3: 333). Tables [Read]: T at 0x17A39C (60 bytes) `0 1 2 3 3 3 4 5 4 6 6 6 7 7 7 8 9 10 11 11 11 12 13 12 14
  14 14 15 15 15 16 17 18 19 19 19 20 21 20 22 22 22 23 23 23 24 25 26 27 27 27 28 29 28 30 30 30 31 31 31`; W at 0x17A3D8
  `0 1 1 1 2 3 4`; C at 0x17A3DF `1 0 3 3 3 2` (desert SKY08..15, mountain SKY00..07, zones 2 to 4 SKY24..31, woods
  SKY16..23); N at 0x17A3E5 `1 3 0 0 2 2` (night images); S at 0x17A3EB `137 135 112 110 109 108 107 103 101 96 110 109
  108 107 103 101` (star colors). Fog loads nothing.
- **Time step** f [Read+Emulated, S11]: 0 when t < 360 or t > 1,080; 31 when 488 <= t <= 952; (t - 360) >> 2 below
  700, else (1,080 - t) >> 2. 2,880 of 2,880 minutes, every seek asserted; a rounded linear ramp 2,756. C2: f 31 shows
  from 08:04 (t 484) to 15:56 (t 956), not "8:08 to 15:52" (the explicit branch alone). The loader takes its minute with a
  SIGNED divide (V3, 0x35492..0x35495): a clock of 2^31 or more loads step 0 at any hour.
- **Load** [Read+Emulated, S17, S24]: only when the key file << 5 | f changes ([0x195D48], 10,000 at start-up): DAC 1 to 31
  = palette record f's entries 1 to 31 (93 bytes at 0xB + 0x308 f), each byte shifted right 2 by sub_CD33A; the 16 KB haze
  table at 0x6100 + 0x4000 f into [0x195CF4]; image A at 0x86100 + 0x1B800 f; image B at 0x3F6100 + 0x1B800 f. ⛔ The
  524,288 bytes Daggerfall Unity calls padding are these 32 haze tables (V4: each a 64-row fog ramp, row 63 identity on
  94.3% of entries, row 0 full haze).
- **Entry 255** [Read+Emulated, S18]: every exterior frame sub_359B4 sets DAC 255 from the 33-row table at 0x17A294
  (rows 0 to 31 multiplied by 4 once at start-up, 0x4F1A6, and shifted right 2 on upload, so the DAC gets the stored
  6-bit value; row 32 is the weather table's first bytes, (75, 15, 0) >> 2 = (18, 3, 0)). Its full-day window is strict
  (488 < t < 952), so t 488 and 952 read row 32. Rows: (63,45,14) (62,45,15) (61,44,16) (60,44,17) (58,44,18) (57,44,19)
  (56,44,20) (45,44,21) (53,43,22) (52,43,23) (50,43,24) (49,43,25) (47,42,26) (46,42,27) (45,42,28) (43,42,29)
  (42,42,30) (41,42,31) (40,41,31) (38,41,32) (32,41,33) (35,40,34) (34,40,35) (33,40,36) (31,40,37) (30,40,38)
  (29,39,39) (27,39,40) (26,39,41) (25,39,42) (23,39,43) (22,38,44) (75,15,0). No sky image uses index 255 or 0 (S17,
  measured over all 2,048 images).
- **Anchor** h [Read+Emulated, S6]: FALL.EXE rotates (0, Y, 3,000) about X by the pitch (the vector at 0x346B8, Y 450 in
  the full view and 140 in the reduced, from bit 0 of [[0x195BF8]], 0x34970..0x3498F) and projects it with the CONSTANT
  depth 3,000 and Fy = 180 (set_focal(200, 180) at 0x4FE5C and 0x43949), no center row added: h = trunc(180 (hi(16 Y
  C(p)) + hi(48,000 (-S(p)))) / 3,000), hi the high dword of the 64-bit product, S and C the 2^28 sine table at 0x150200
  (S(512) = 2^28 exactly), p = pitch & 2,047, A > 0 looking down. 513 of 513 look pitches per view. h at level: 27 (full),
  8 (reduced); over the game's look clamp +-256 (S5) it runs -108..146 (full) and -121..133 (reduced); safe to +-512 (V7:
  within -180..181).
- **Day band** [Read+Emulated, S7]: n = h + 75 rows from screen row 0; screen row s < n shows image row max(0, 139 - h) +
  s; rows n to R - 1 show image A's byte at row 213, column 2 (offset 0x1AA02). h > 139 only in the full view looking up
  238..256 (image row 0 pinned to the top). Near misses: the fill from column 0, image row 140 - h, n = h + 74.
- **Columns** [Read+Emulated, S9, S10]: y' = (yaw + look_yaw - 705) & 2,047, q = y' >> 9, u0 = y' & 511, c1 = 511 - u0;
  c1 >= 320: all 320 columns from image(q) at u0; else c1 from image(q) then 320 - c1 from image(q + 1) at column 0.
  image(k) is image B when k equals the sun's quarter (0 when t < 720, unsigned; 2 from 12:00) and image A otherwise.
  q + 1 is NEVER wrapped and column 511 is never shown. 2,048 of 2,048 yaws at 10:00 and at 13:20. The sun disk sits at
  column 255.5 of image B (34 frames 4..20 measured), its rows climbing from about 186 (f 4) to about 44 (f 20). Past
  f 20 the track is the investigator's reading (the disk at row 4 by f 24, gone by f 28), which the verifier did not
  reproduce (from f 22 its method finds no index exclusive to image B); the design's emulated noon frame facing the sun
  (f 31) shows clouds and no disk by eye [Inferred].
- **Steep** [Read+Emulated, S8, V5]: by day h <= -75 (tested before fog) skips the loader and the drawer and fills R rows
  with the haze buffer's byte 0, whatever loaded last (after a SKY16 f31 load, index 18; with nothing loaded since
  arrival, HAZE.000's 107). Thresholds: a look-down of 155 units (27.2 degrees, reduced) and 187 (32.9 degrees, full).
- **Fog** [Read+Emulated, S20]: by day, R rows of 0x77 (PAL.RAW (29, 29, 29)).
- **Night** [Read+Emulated, S19]: the day drawer clears [0x19629B] and the night drawer reloads while it is 0:
  NIGHTSKY.COL's entries 1 to 31 >> 2 into the DAC; NITE[N[zone]] (`NITE%02dI0.IMG`, 512 x 219, 112,128 bytes, no header)
  into image A's buffer; 300 star tries, x = rand_range(0, 511), then y = rand_range(0, 199) << 9, and a byte >= 16 there
  becomes S[rand() & 15] (the stars follow the running RNG). The band from that one image (same rows and columns), 0x0F
  below it. Then, when clamp(h + 75, 0, 199) != 0 (that is, n > 0) and weather' > 1, all 64,000 bytes become 0xDF; a
  steep night view (n <= 0) stays 0x0F even in rain. Moons: positions only (S21, Open).

## 3. The moment BMT shows

| Input | BMT | Label |
|---|---|---|
| Clock | 523,440: 12:00, 4 Morning Star 3E405, day 363 (the new-game clock 523,530 is 13:30 of the same day, 0x4F1B5, S29); variant 0, the first picture; f 31; the sun's quarter 2 | owner decision O1, 2026-10-26 |
| Zone weather | 0, clear, in the location's zone. On day 363 (month 0, Morning Star, season S0) clear is the likeliest weather only in the desert (75%); it ties snow in the woods (25 and 25) and trails snow in the mountains (18 against 35), overcast and fog in the swamp (15 against 25) and rain in the rainforest (15 against 25) and the subtropics (20 against 25): the weather is the owner's choice, not the likeliest roll | owner decision O1, 2026-10-26 |
| Override | none (0) | Assumed |
| Climate | the exterior level's own (`DaggerfallExteriorLevel.Climate`: CLIMATE.PAK as FALL.EXE reads it, else the presentation default 231) | Read (S13) |
| Season | none: the sky reads no season (only the weather roll does, S15) | Read |
| View | full (R 199, Y 450, H 200, center row 100): HUD-less like BMT's viewport, its 58.11 degree vertical field closest to BMT's 60 (D7) | Assumed, owner call O2 |
| Stars | RNG state 1, the C runtime's initial state (S28) | Assumed, O5 |
| Fog history | HAZE.000 in the haze buffer (nothing loaded since arrival, V5) | Assumed, O6 |
| Clock domain | below 2^31; larger clocks are refused (V3) | Read, O10 |
| Dawn quirk | not reproduced: the steady state (V1: a morning repeating the evening's last key keeps the night picture until 06:04) | Assumed, O7 |
| Time passing | none, a still picture (V2: one game minute per 90 BIOS ticks, 4.94 s; the weather re-rolls at midnight) | Assumed, O11 |

The default from Daggerfall city's start pose (facing north, A 0, B 0; climate 231, class 5): SKY16.DAT time step 31; h
27, so the band covers native rows 0 to 101 (viewport rows 0 to 550 of 1,080, 11 rows under BMT's horizon at 540); at
1920 x 1080 native columns -54 to 373, viewport columns 0 to 1,103 image B (quarter 2) and 1,104 to 1,919 image A
(quarter 3); below the band index 6, shown (235, 239, 231); looking down past 32.9 degrees index 18, (166, 186, 255).
O8 (resolved 2026-10-27, owner decision O-W4 M1): day 363 is a winter month, and FALL.EXE's sub_88A68 draws the winter
ground and nature sets there for climate classes 1, 3 and 5; BMT's exteriors and wildernesses now draw the sets of that
rule at this moment (`DaggerfallRmbClimate.AtMoment`; Daggerfall city and Holham 303 / 505), where the exteriors kept
their dry summer set before; a block read alone keeps the presentation default 231 dry. The sky is the same on any day of
variant 0 (12:00, 2 Midyear 3E405, day 511, draws the identical sky; the wilderness:
[daggerfall-fall-exe-wilderness-20261027.md](daggerfall-fall-exe-wilderness-20261027.md) section 7).

## 4. The BMT rule (`DaggerfallSkyRenderer`)

**Native frame**, any integer column X and rows 0 to H - 1 (H 200 full, 154 reduced): h, n = h + 75, rowoff = max(0,
139 - h), y' = (B - 705) & 2,047, q = y' >> 9, u0 = y' & 511.

- Day, not fog: n <= 0: the haze table's byte 0. Y >= n: image A's byte (213, 2). Otherwise s = u0 + X, j = floor(s /
  511), u = s - 511 j, k = q + j; image B when k equals the sun's quarter, else image A; the byte at row rowoff + Y,
  column u.
- Day, fog: n <= 0: HAZE.000's byte 0; otherwise 0x77.
- Night: n > 0 and weather' > 1: 0xDF. n <= 0 or Y >= n: 0x0F. Otherwise the night image (stars placed) at row rowoff + Y,
  column u (the same column rule, one image).

For X 0 to 319 and Y 0 to R - 1 this is FALL.EXE's frame (D3: 14 retail day states; the tests: 35 synthetic and 48
retail golden states, index and colors). [Assumed, D8] beyond the game's frame: k = q + j is compared with the sun's
quarter without wrapping, as FALL.EXE compares q + 1 (a wrapped reading differs only where k = 4 in the morning); the
full view's row 199, which FALL.EXE's sky leaves untouched but for the 0xDF fill, continues the rule; pitch beyond +-256
is extrapolated (O3). Uniform pictures (steep, fog, the night 0xDF, a steep night) are one texel.

**Viewport map** (the Redguard ruling, owner 2026-10-16, applied; O4: screen-anchored as FALL.EXE draws it): the image is
the viewport's own size, capped at 4,096 a side (longer side 4,096, proportion kept, rounded down; `ScreenBackgroundImageSize`),
sampled at each image pixel's center with fy = Hi / H and fx = 5 fy / 6 (mode 13h's 320 x 200 at 4:3, a pixel 5 wide by
6 tall), native column 160 at the image center:

    X(x) = floor(((2x + 1 - W) 6H + 1,600 Hi) / (10 Hi))
    Y(y) = floor((2y + 1) H / (2 Hi))

⛔ X(x)'s numerator is negative for every image column left of native column 0, so it is a FLOOR division (a helper,
never C#'s truncating `/`); Y's is never negative. All products stay below 2^31 for W, Hi <= 4,096. At fy = 6m and fx =
5m the image is the native frame in 5m x 6m blocks (D4: at 1920 x 1200 the central 1,600 x 1,194 pixels; fx = fy agrees
on 953,658 of 1,910,400). The near misses, measured by the review's independent transcription: C#'s truncation remaps
213 columns at 1920 x 1080 (44,675 retail and 116,871 synthetic pixels of the default), edge sampling 214 columns
(79,807 and 187,172); at 1920 x 1200 edge sampling maps every column and row as the center does and truncation changes
only columns outside the central region (97,530 synthetic pixels), so only the non-integer pins see both. A wider
viewport widens the band beyond the game's 320 columns, as Redguard's does.

**Camera** (S4): FALL.EXE's forward is (sin B cos A, sin A, cos B cos A), A > 0 looking down, B clockwise from north (28
of 28 cases emulated), RG.EXE's convention. The exterior document is native under Q = diag(1, -1, -1) plus a translation
(`DaggerfallExteriorFrame`), so a document forward f gives d = (f.x, -f.y, -f.z), A = asin(d.y), B = atan2(d.x, d.z) in
2,048 units a turn, rounded half away from zero and masked to 11 bits (`XnGineViewAngles`, shared with
`RedguardSkyCamera`). The sky reads no position and no roll.

**Against BMT's world view** [Inferred, S26]: FALL.EXE's band is not locked to its world (56.25 degrees of yaw per
screen width against the world's 77.32; at level the band ends 1 row below the horizon in the full view). Under BMT's 60
degree lens the full view's mapping keeps the game's relation within about 4% on both axes; the reduced view would be
35% off.

**Key**: a 16-bit FNV-1a identity of everything but the camera (state, colors, images, fills) in bits 48 to 63; a band
adds its flag (bit 47), y' (36 to 46), h + 256 (27 to 35), the image height (13 to 25) and width (0 to 12); a uniform
picture its index (26 to 33) and the size 1 x 1. No clock: 0 frames a second, first frame 1 (the solid clears' and the
Redguard sky's).

## 5. Colors (the DAC state of the steady state)

- Entries 1 to 31: by day (not fog) the loaded palette record's stored bytes >> 2 (S17); by night NIGHTSKY.COL's >> 2
  (S19); in fog PAL.RAW's own (nothing loads). ⛔ "frame f is lit by palette f" (Daggerfall Unity's reading, and BMT's
  sprite route, which keeps it) is not what FALL.EXE shows: only entries 1 to 31, each shifted right 2, and every other
  index through PAL.RAW (a whole-palette load agrees with FALL.EXE on only 965 and 937 of 1,500 states).
- Entry 255: the time table's row of the minute, 6-bit as stored (rows 0 to 31), row 32 >> 2.
- Every other entry: PAL.RAW (6-bit, loaded at 0x4FEC7).
- Each 6-bit value promoted (v << 2) | (v >> 4) [Assumed, BMT's convention, `Palette.PromoteVga6Bit`]. Example (V5):
  SKY17 f31 entry 18 stored (153, 184, 255), DAC (38, 46, 63), shown (154, 186, 255); ⛔ through PAL.RAW it would be
  (207, 158, 73), the investigator's refuted golden palette (S27b).
- Without a readable PAL.RAW the sky is declined (the viewer's clear, with the reason): 3.77% of the band's pixels, the
  0x77, 0xDF and star colors come from it; the night fill 0x0F shows NIGHTSKY.COL's entry 15 (raw (20, 20, 20), DAC (5,
  5, 5); review F04).
- [Read, V6] DAC entries 1 to 31 and 255 are global: whatever an exterior scene draws with those indices shows the sky's
  palette and the time table (entry 255 is (63, 45, 14) at night and (22, 38, 44) in full day, which suggests a window
  color, Inferred). Known, not implemented: BMT draws exterior textures through ART_PAL.COL, which differs there (its
  entry 255 is (0, 0, 0) where the noon DAC shows (89, 154, 178); its entries 1 to 31 are warm base colors, entry 1
  (255, 229, 129), where the default holds SKY16 f31's). Which exterior textures use those indices is Open (a census of
  TEXTURE.nnn would size it; windows are the likely case).
- The 2D maps have no background, so the sky draws in none; but FALL.EXE's town automap draws code 117 through palette
  index 3, the CURRENT sky entry (arena-daggerfall-automap-colors-20261014.md, its open item O6: 12 pixels, WEAPBS00.RMB in
  4 villages), and BMT's exterior map keeps PAL.RAW's entry 3 there.

## 6. Golden states (the tests' evidence)

- `tests/BethesdaMultitool.Tests/Resources/Daggerfall/df-sky-golden-v1.tsv`: 83 states, each FALL.EXE's own frame under
  the verifier's unicorn rig (verify/scripts/v_rig.py over vle.py), protocol: a fresh exterior arrival (key 10000, night
  flag 0, HAZE.000, RNG state 1), frame 1 level (it loads), frame 2 at the state's pitch, every zone the state's weather;
  index = SHA-256 of the R x 320 view bytes; rgb = SHA-256 of those indices through PAL.RAW with both frames' DAC writes
  applied, promoted, R x 320 x 3 bytes. 31 retail goldens (the investigator's states, re-run: 31 of 31 index digests
  equal) and 35 synthetic states, emitted by design/scripts/d_goldens.py; 17 retail design states from
  design/scripts/d_emulate.py's d_golden.tsv, the design's merge recorded and redone by the package's
  `staging/scripts/s_resource_merge.py`, which excludes d_golden.tsv's noon_ocean_223 (the rig writes the climate byte
  raw, a state play never reaches: FALL.EXE stores 228 for 223). The resource's header names each generator's SHA-256.
- The default: index `693594566299e98fcb9818c96101235ae648314fd4137ca592564b7e70e42b2d`, colors
  `574c29f79ee7d8621320746931ee52786af352eecc5bcb66604a1f1cc5ff20af` (equal to the new-game 13:30, D2).
- The synthetic ARENA2 (`DaggerfallSkyTestData`): xorshift32 (x ^= x << 13; x ^= x >> 17; x ^= x << 5 on 32 bits; each
  byte the new state's low 8 bits), one stream per file: PAL.RAW seed 1001 (768 bytes & 0x3F) `2d794c92...b264`;
  HAZE.000 1002 (16,384) `33b613e7...c0af`; NIGHTSKY.COL 1003 (header u32 776, u16 0xB123, u16 0, then 768)
  `156ae099...c907`; NITE02I0.IMG 1004 (112,128) `93671f76...b903`; SKY16.DAT 1016 (32 x (header + 768), then 524,288,
  then 7,208,960) `7019e8d5...4cd7`. Each of the verifier's 18 near misses fails at least one synthetic state (D5).
- The anchor (D1): SHA-256 of h(p), p 0 to 2,047, int16 LE: full `6fa846e7...5f83`, reduced `331292cb...8c85`. BMT
  computes the sine table as round(2^28 sin(2 pi a / 2,048)); it differs from FALL.EXE's at entry 1,718 by 1, which no
  anchor sees.
- The viewport (review F01, its independent transcription): synthetic noon at 1920 x 1080 `1b061c8a...fa0b`, dawn yaw 457
  `f94c5c92...4df9`, noon 2560 x 1080 `f9d3751b...387d`, the whole 1920 x 1200 image `a5cc877a...ec08`; retail default
  1920 x 1080 `1d24e506...4197`, dawn yaw 457 `353ab815...21c4`.

## 7. Cross-build (S23)

The 1.0 CD's sky.c (0x33A5E..0x35226) matches 1.07's (0x345A5..0x35D6D): 1,341 identical instructions, 295
relocation-only and 54 differing only in an intra-object rel32, 0 different; the nine tables and the strings are
identical, as are all 30 external callees and the second-level helpers (the rand state 0x178864, initial 1; focal 200 /
180); the 41 sky inputs in the CD's DAGGER\ARENA2 are byte-identical to the Steam install's. The 1.0 CD was not emulated.

## 8. Open

- Moons: which pass draws MOON00I0.CFA and MOON01I0.CFA and with which frame (S21: positions only, sub_34F3F from the
  clock code 0x4AEF2; phases day & 31 and (day + 4) & 31 with no fixup-referenced reader); the consumer of the post-moon
  matrix (0x34DEF..0x34E92).
- Rain and snow overlays (sub_3533F: weather' 5 calls 0xC9A89, 4 calls 0xC9CB9, 6 neither; V8), and the names of weathers
  5 and 6 (Inferred).
- The scene's textures with indices 1 to 31 and 255 through the sky's DAC state (V6, above): known, not implemented; which
  textures use them is Open.
- The town automap's code 117 through the current sky entry 3 (above): BMT keeps PAL.RAW's entry 3.
- The full view's row 199 outside the 0xDF fill.
- The sun disk's track in image B past time step 20 (section 2, Columns): the investigator's "gone by frame 28" was not
  reproduced by the verifier.
- Scene haze toward the sky's fog colors, and the world light vector 0x1985C8's direction ((-8158, 753, 0) at 06:00,
  (25, -8191, 0) at 12:00, (8150, 828, 0) at 18:00; toward or along the light is Open).
- The raw 8-bit sky bytes FALL.EXE copies into its 6-bit palette buffer [0x12B500]: their effect on fades is not
  emulated.
- The QBN action behind the region override writer 0x2AA61..0x2AA93.
- Follow-ups outside this sky (O12): the sprite route's w/e labels (relabel A/B), and showing SKYnn.DAT palettes in the
  sprite route and the Assets pane as the DAC shows them (>> 2, as FMAP_PAL.COL).
