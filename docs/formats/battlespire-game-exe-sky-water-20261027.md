# Battlespire GAME.EXE beyond the level geometry: sky sheet, water plane, haze, under water and zones, read 2026-10-27

**Sources.**
- **Investigation and binding verification:** `TestOutput/battlespire-sky-water-20261026/re/REPORT.txt` (the
  investigators: disassembly `re/out/d01..d18`, emulation and census `re/out/r01..r16`) and `verify/VERDICT.txt` (the
  binding verifier: claims re-1 to re-23 and its own findings V-1 to V-10, with its own LE loader, BSA, LZSS, BSI and BS6
  readers in `verify/scripts/vassets.py`). Only CONFIRMED claims are facts here; a PARTIAL claim keeps its confirmed
  part and its refuted part is listed in section 9.
- **Design and review:** `DESIGN.md` beside them, its receipts `design/out/d01..d04` (Python over the retail files
  through the verifier's readers: asset pins, haze vectors, center pixels, under-water pixels) and the design review
  `review/design/REVIEW.txt` with `findings.json` (R-1 to R-19) and its own reader's receipts `review/design/out/rv01..rv04`.
- **Implementation:** the package `TestOutput/battlespire-sky-water-20261026/package/` (PACKAGE.md; the staging
  receipt `stage/receipts/p01_csharp_pin_mimic.json` follows the C# float path for every retail pixel pin, and
  `stage/receipts/p03_synthetic_mirror.json` restates the renderer over the synthetic coded fixtures, 64 of 64 of the
  default suite's numeric relations holding).
- GAME.EXE is the Steam build, sha256 `a07299044a65d3294450ada6312908c90d26a6b265d13806010dd16527e0ee3e`. Addresses are
  its flat addresses. No game file was copied.
- **Labels:** [Read] code at the stated address; [Emulated] the shipped bytes run in a rig; [Measured] counted over
  retail files; [Inferred] reasoning beyond those; [Assumed] a stated choice; [Open] not settled.
- Related: the frame clear is `classic-frame-clears-20261022.md` section 1; the level lighting and the HTBL rows are
  `battlespire-bsi-lighting-20261008.md`; the start drop and the eye 72 above the feet are
  `battlespire-game-exe-walk-20261010.md`.

**Frame and units.** The game's world frame is y DOWN (above = smaller y), in world units (POSI units). A BMT scene
document is native units under the XnGine half turn: document = (256 x, -256 y, -256 z). The game clock `[0x421FBC]` is
milliseconds (+5 per 200 Hz tick).

**Verdict.** Beyond the frame clear, GAME.EXE draws two world planes behind or under the level and switches two states:

| Element | Retail use | What it is |
| --- | --- | --- |
| Frame clear | every level | an x555 word per line, zone and under-water state |
| Sky sheet | lines 2, 3, 5, 6, 7 (Lv2, Lv3, Lv5, Lv6, Lv7), main areas only | a world plane 400 (line 2) or 600 above the feet, drawn first behind all geometry in full screen rows, its texture anchored to the eye (one texel each 2.83 world units along the world diagonals, 0.25 texel a world unit of x + z), drifting toward +z, full bright (HTBL row 31), hazed one value a row |
| Water plane | lines 3, 4, 5, 6 at y 303, 0, 91, 354 | a world plane at the main level's WATR height, WATER2.BSI (8 frames, 142 ms), a per-channel tint (WATER.001) of whatever lies behind it, drawn only where that lies farther than the surface, then hazed at the surface's depth |
| Haze | every span | a per-channel table lookup (HAZE.nnn) by a level from the view depth, toward each table's level 0 (equal to the clear on the 555 sky lines, within 2 five-bit steps on 444) |
| Under water | the eye below the water level | clear 0x109A (33, 33, 214), HAZE.666, far 1024, start 8, ambient 6144, no player light |
| Zones | after a door into a sub-level | far 1500, start 988, HAZE.555 and clear 0x0421 (every retail record), ambient (+0x12) << 8, water at +0x16, no sky |

**Clock and order.**
- C-1 [re-7, Read]: during the render the clock is taken mod 100,000 (0x3D3A6..0x3D3BC, restored after), so every
  clock-driven choice inside the render (the sky step, a texture's frame) sees `clock mod 100000`.
- C-2 [re-4, Read; Emulated]: the renderer `sub_898d0` builds the water quad (0x898F0), runs the span builder (0x898F5),
  builds the sky quad (0x898FA), fills the background (0x898FF), then walks the sort list from its end
  (0x8991C..0x89A1B): the background clear first, the sky over it, every geometry polygon over the sky.
- C-3 [V-7, Read]: `sub_71370` (water set-up) zeroes the water height `[0x4195C0]` (0x7139F) and the frame updates it
  only after the render (0x3D47F..0x3D48B), so a state change draws one frame with the water at y 0.

## 1. Sky sheet (S-1 to S-12)

- S-1 Enable [re-1, Read; Measured]: `sub_26238` tests LEVELS.TXT column 5 (record +0x14, 0x262DC): a name not starting
  with 'x' is copied (0x262F0) and `sub_71c00` runs (0x262FA), setting both enables (0x71C11, 0x71C1B); 'x' runs
  `sub_721fc` (0x26308). Per frame `[0xF4E04] = 1` only when `[0x3C36EB] != 0` and `[0x16C1AC] == 0` (no sub-level), set
  at the end of a frame for the next one (0x131DD..0x13209 in `FUN_0001310c`, called at 0x12DA8 after the render). The
  only writers of 0xF4E04 are 0x13202, 0x13209, 0x3D419 (the inset pass), 0x51112, 0x71C11 and 0x7220A. Retail: lines
  2, 3, 5, 6 and 7.
- S-2 Image [re-2, Read; Emulated; Measured]: the key is the base-40 encoding of the first six characters before '.',
  case folded (`sub_75154`, called at 0x71CB4; alphabet at 0xF4E18), looked up at draw time through the texture cache
  (`sub_8a090` at 0x6A4F0 and 0x6A7CF), whose miss decodes the key and takes GAME.EXE's first-prefix BSI.BSA entry (the
  findfirst `STEM*.BSI`, `BattlespireBsiLookup`, verified 2026-10-09 for mesh textures; that the sky's key takes the same
  miss path is [Inferred] from the shared key cache, `sub_8a139`). Emulated keys: sky1 0xAE14807F, l2sky 0x80967A77,
  l5sky 0x810BAA77, l6sky 0x8132BA77, water2 0xC4F34DBA; 'abcdefgh.bsi' gives 'abcdef'. Retail: SKY1.BSI #895,
  L2SKY.BSI #27, L5SKY.BSI #1875, L6SKY.BSI #177 (BSI.BSA directory order, 2,599 entries), each 256 x 256, one frame,
  compression 0, flags 2, period 71, tint 0, every texel even, its own 8,192-byte HTBL whose row 31 equals HICL >> 1. The
  prefix rule is not discriminated by these names (each prefix is also the exact entry). L8SKY.BSI (512 x 512, no HTBL)
  is named by no line.
- S-3 Height [re-3, Read]: `[0x16C228]` = -10000 (0x2628D), then by the level number through the jump table 0x263A8:
  level 2 -400 (0x263E4); levels 3, 5, 6, 7 and 8 -600; levels 1, 4 and every multiplayer load (local level 9, skipped
  by the ja at 0x263D3) keep -10000. Each frame `[0x419644] = float(feet y + [0x16C228])` unless -10000
  (0x3D359..0x3D379, `sub_721c4`). The eye is feet y - 72 (0x3D0D9..0x3D0E4), so the plane lies 328 (level 2) or 528
  above a standing eye. Level L reads line L, level 8 line 7 (0x22F44..0x22F8C). With -10000 the plane keeps
  `sub_71c00`'s height 0 (`mov dword ptr [0x419644], 0` at 0x71C25) [Read; no retail line reaches it].
- S-4 Geometry and order [re-4, Read; Emulated]: `sub_71c00` sets S = 50 x far (0x71C2F..0x71C3B; 50.0 at 0xD7BF8),
  trunc(S) and -S/2. `sub_6a1c0` builds the quad (+-S, H, +-S) in WORLD coordinates about the world origin
  (0x6A1FC..0x6A497), the far plane set to 10 S meanwhile (0x6A1E0..0x6A1F6, restored 0x6A557), clips it and gives it
  one span per row from the clipped quad's top row to its bottom row, each the FULL view width (0x6A74D..0x6A7B4); its
  record is appended last (0x6A51A..0x6A54D) and drawn first. Emulated: the covered rows equal the clip of the quad with
  S = 50 far (frustum |X| <= Z, |Y| <= Z, 10 <= Z <= 10 S, rows trunc(sy) min to max) on 10 of 10 near-horizon poses
  (S = 25 far 0 of 10, 100 far 3 of 10); every covered row 640 of 640; a polygon drawn after the span builder keeps
  20,000 of 20,000 of its pixels over the sheet. Rows below the clipped quad's lowest point keep the clear. The
  centering on the world origin is Read; the emulated poses displaced the feet by at most 2,900 units against
  S >= 51,200, which barely discriminates it.
- S-5 Texture [re-5, Read; Emulated]: u = 0.25 (Qx + Qz) + o, v = 0.25 (Qz - Qx) + o texels, texel (floor(u) mod 256,
  floor(v) mod 256) at row v, column u of the 256-byte-pitch image (`(v & 0xFF00) | (u >> 8)`, 0x9368A..0x93691), with
  Q = P - eye the plane hit relative to the EYE in world units: one texel each 2 sqrt(2) = 2.83 world units along the
  world diagonals, one 256-texel tile 724 world units. In integers: the rasterizer's 8.8 value is trunc(64 (Qx + Qz))
  (x87 truncation) plus the low 16 bits of the origin's float bits (S-7). Exact at 32-pixel block starts and linear
  inside (0x935E0..0x93666). Emulated: the closed form within 1 texel on 306,560 of 307,200 pixels (the 640 misses are
  row 0, V-1) and 307,200 of 307,200; world-anchored 0 at displaced poses, twice the scale 0 to 35, the stale weights 24
  to 59.
- S-6 View weights [re-6 PARTIAL, V-6, V-10; Read; Emulated; Measured]: isotropic only in view size 7 at full resolution
  (the Steam install's SCREEN.DAT: 07 00 00 00 | 00 00 00 00 | 00, read at 0x1050F..0x1056A). In every other view the
  camera x and y components are weighted (fx / 480, fy / 480) against z in every frame (`sub_3ee80` then `sub_3ec12(k)`;
  the weighted model fits 100% in all 15 configurations). Without SCREEN.DAT the game starts at view 7 with half
  resolution ON (0x10576..0x10585): anisotropic. The CD build (1997-11-13) ships no SCREEN.DAT.
- S-7 Scroll [re-7 PARTIAL, V-2; Read; Emulated]: s = floor((clock mod 100000) / d) (0x3D3A6..0x3D3BC,
  0x6A89F..0x6A8CF), then taken modulo trunc(S) (0x6A8AE; s < 1000 <= trunc S on every reachable far); the origin is the
  float -S/2 + s (0x6A8D6..0x6A903) whose RAW BITS the rasterizer adds as an integer to the 8.8 coordinates
  (0x93543..0x9354F, 0x93669, 0x93672), so o = (bits(float32(-S/2 + s)) & 0xFFFF) / 256 texels for u and v (v may be
  1/256 texel lower); the first-corner correction is multiplied by `[0xF4B10]` = 1.36e-36 (no writer) and vanishes. The
  x87 rounds toward zero at 24-bit precision; -S/2 + s is an integer below 2^24 on every reachable far (far is an int32,
  0x11178), so the float is exact. A step moves u and v by -2^(15 - E) texels with E = floor(log2(S/2)), until s carries
  the magnitude across a power of two (the bits rule handles that exactly). The divisor d is 150 after every LoadMap or
  saved-game load (`sub_72198` at 0x266FF, eax = edx = 0x96; 0x305FF) and 100 after `sub_71c00` re-runs when the
  full-screen interface closes (`sub_4e676` -> `sub_26440`, 0x2645C) [V-2]. Emulated: the divisor in effect exact on about
  305,050 of 306,560 pixels, the other divisor 0; rates 80 / 40 / 20 world units a second (Lv2; Lv3, Lv5, Lv6; Lv7) at
  d 100, 53.3 / 26.7 / 13.3 at d 150.
- S-8 S at set-up [re-8, Read; Emulated]: at a level load `sub_71c00` runs (0x262FA) before `sub_1109a(1)` applies the
  line's far (0x26431; far written at 0x1117B), so S = 50 x the far in effect before the load (1536 at start-up, 0x10F9C;
  the previous level's, a zone's 1500, or the under-water 1024); the interface-close re-run uses the current far. The far
  writers are exactly 0x10F9C, 0x11117, 0x1117B, 0x1118E plus the restored temporaries inside the quads.
- S-9 Light [re-9, Read; Emulated]: L = `[0x4195E0]` = 0x3F00 (0x71CA2, 0x6A814..0x6A81A) selects HTBL row 31 (row
  pointer 0x93555..0x93561): full bright, no ambient, no point light. GAME.EXE reads the u16 at byte t of the row, so
  texel t draws word t / 2 only for an even t: every retail sky texel is even.
- S-10 Haze [re-10, re-11; Read; Emulated; Measured]: the sheet's polygon has slope 0 (+0x64 = 0, 0x6A4BB), so each row
  takes one fog value from its 1/z; `sub_6dc90` / `sub_6d890` write each pixel pair with the hazed color of its first
  pixel (0x6D890..0x6D8C8). Emulated with the real texels, HTBLs and HAZE files: 307,200 of 307,200 in four frames
  (per-pixel 269,435..299,448; rounded fog 306,674..307,126; linear ramp 258,786..288,504; blend toward the clear
  77,442..258,098; no haze 5,037..115,179). Level 0 equals the clear on 555 lines (SKY1, L2SKY, L6SKY: 0 steps) and lies
  within 2 steps on 444 (SKY1 1, L5SKY 2).
- S-11 Row depth and row 0 [V-1, V-5; Read; Emulated]: the sheet's row 1/z is accumulated in float32 truncating adds
  from the top vertex (0x6A79C..0x6A7AE; up to 0.33% off the plane near the horizon). When the clipped quad reaches
  sy = 480.0 the 481st span (row 480) lands on row 0, because every writer of the row table fills exactly 480 entries
  and entry 480 (0x415B8C) is 0.
- S-12 Roll [re-12 PARTIAL, V-9; Read; Emulated]: one 1/z per row, so a rolled camera does not draw a plane (fits
  57,784 and 107,699 of 306,560 at +-10 degrees). The roll bob applies under `[0x16FFAF]` (swim), `[0x16C064]` or
  `[0x16FFB3]`; what sets the last two in play is [Open].

## 2. Water plane (W-1 to W-6) and the texture cache fields

- **Texture cache fields**, each a little-endian u16 (BMT: `BsiImage.Flags`, `FramePeriod`, `TintIndex`): BHDR +8 is
  the image's flags (2 on the four skies and WATER2 [Measured]; bit 0 the color key [Read], the lighting doc sections 5
  and 14); +0x10 holds 71 on the skies and 142 on WATER2 [Measured], and that it is the frame period `sub_8a090`
  divides the clock by is [Inferred] from the matching value (W-3, O-W2); +0x12 is the tint slot (0 on the skies, 1 on
  WATER2 [Measured]; read at 0x6B236..0x6B26E [Read], W-5).
- W-1 Enable and height [re-13, V-8; Read; Measured]: `sub_26238` turns the plane on when LEVELS.TXT column 4's second
  letter is 'Y' (0x262AC; a case-sensitive `cmp byte ptr [eax + 0x12], 0x59` at 0x266A0), else off at level 10000;
  LoadMap's GNRL loop reads WATR into `[0x16C1B8]` and copies it to `[0x16C23C]`; the sub-level loader never reads a
  sub-level's own WATR. LoadMap's tail `sub_26481` then forces the level to 10000 for levels 1 and 2
  (0x2648F..0x264AB, 0x26581..0x265A7) and turns the plane off with the level at 10000 for levels 7 and 8
  (0x26670..0x26696), before its own 'Y' test (0x266A0: 'Y' runs `sub_71370`, else off and 10000, 0x266B2..0x266C6),
  and `sub_1109a` turns the plane off whenever the level is 10000. So the water is on exactly when the second letter is
  'Y', the level is not 1, 2, 7 or 8, and the main BS6 holds a WATR other than 10000. `sub_26481` tests the global level
  number `[0xDA43A]`; BMT tests the LEVELS.TXT line, the same on every single-player line (level L reads line L, level 8
  line 7) and [Assumed] on lines 8 to 17, whose level number GAME.EXE holds is not established (only `sub_26238` sets a
  local 9 for multiplayer); every multiplayer line is 'N' and names 'xxxx', so no retail case differs. Retail heights
  303 / 0 / 91 / 354. Per frame `[0x4195C0] = float([0x16C23C])` unless 10000 (0x3D473..0x3D48B). A 'Y' level holding
  no WATR keeps 10000 (the investigators' read at 0x22F80; not verified; no retail case) [Read; Open]; of two WATR chunks
  the loop keeps the last [Assumed; no retail GNRL holds two, JULIAN and 1ROOM hold none].
- W-2 Quad [re-19, Read; Emulated; `verify/out/v_d28` 0x6AA0B..0x6AA26]: `sub_6a9f0` (0x898F0) builds
  (+-S_w, water, +-S_w) about the world origin, S_w = 50 x the far in effect when `sub_71370` last ran, the far plane set
  to 10 S_w meanwhile (fld S_w, fmul 10.0 at 0xF4B38, fstp far, 0x6AA10..0x6AA26) [Read]; the winding choice by float
  bits is harmless (307,200 of 307,200 covered in four cases). Its record is not in the sort list: the water is drawn only
  by the span post-pass. `sub_71370` runs at load after the line's far is applied (0x266A6 after 0x26431), in
  `sub_1109a` before an under-water far change (0x110F4 before 0x11117) and after a restore (0x112C2 after 0x1117B), and
  when the full-screen interface closes (`sub_26440` at 0x26472, after `sub_71c00` at 0x2645C, when `[0x16C23C]` is not
  10000), so S_w is 50 x the line's far in the main area above and below water [Read: call order; not emulated as a
  sequence].
- W-3 Frames [re-14, Read; Emulated; Measured]: WATER2.BSI #788 is 128 x 128, 8 frames, compression 6, period 142, tint
  slot 1, texels 2..24 even; `sub_8a090` picks frame (clock / 142) mod 8 (0x8A0E3..0x8A106) and `sub_8a190` decodes it
  to a 256-byte pitch. Emulated 15 of 15 clocks, byte-identical to the verifier's decoder (near misses: clock / 100 5 of
  15; a clamp at 7 10 of 15). That the period is the image's BHDR +0x10 (the texture cache serves the sky too, whose
  period is 71 and frame count 1) is [Inferred] from the matching value. The frame sees the render's clock mod 100,000
  (C-1) [Inferred: `sub_8a090` runs inside the render; no emulation crossed 100,000].
- W-4 Mapping [re-15 PARTIAL, V-4; Read; Emulated]: the sky's statement with the water plane, the same axes
  (0.5, 0, 0.5) / (-0.5, 0, 0.5) (`sub_71370` 0x7150D..0x715E4), texel mod 128 (masks 0x7FFF7FFF), ONE texel per pixel
  pair (0xC0880 steps (u1 - u0) >> 4 per pair), no scroll, origin bits(float32(-S_w / 2)) (0x6B2F7..0x6B314). The row
  depth is w_top + dw (row - trunc(sy_top)) from the clipped quad's vertices (0x6B1A9..0x6B1F4, 0x6B461..0x6B478) and
  serves the texture, the depth test and the haze: within 1 texel on 100% near the horizon, the exact plane 64.8% to
  75.3%.
- W-5 Tint [re-16, re-17; Read; Emulated; Measured]: per pixel pair, texel t, level m = t / 2 (shl 6 at 0xC0A41: the
  tint row at byte t << 6, m times 128 bytes for an even t), out = R[m][r] | G[m][g] | B[m][b] of the pair's FIRST
  pixel, written to both (0xC0A38..0xC0A92); no HTBL row, no light. The table is tint slot BHDR +0x12
  (`[0x419648 + 8 n]`, 0x6B236..0x6B26E); slot 1 is WATER.001, loaded at start-up by `sub_72a6c` (0x10FC9..0x10FD3).
  WATER.001 (R +0, G +0x1000, B +0x2000, 32 levels of 32 dwords): R and G 0 or 1; B level 0 = 5 + 0.3 b, level 11 the
  identity, levels 12..27 zero, 28..31 stray G bits. WATER2's texel 22 is 65.89% of its texels, 24 7.71%. Emulated
  307,200 / 307,200 / 243,840 of the same; level t 23,512..25,826; the second pixel 20,432..21,708. An odd texel or one
  above 63 would read another or a later row: none ships.
- W-6 Depth test [re-18, Read; Emulated]: the post-pass 0x6B400 runs after each span (and for background spans in
  `sub_6f8a4`, 0x6F9CC..0x6F9FE): the span's own haze unless it is a background span (`[0x419054]`), then, in the
  water's rows, it draws the water only over the part of the span FARTHER than the surface (crossing k =
  trunc((w_water - w_start) x slope)), then hazes that part at the water's row depth (slope 0). Emulated 3,599 of 3,600
  (the inverse rule 1 of 3,600). Background spans in water rows are tinted (the clear lies behind every surface).

## 3. Haze (H-1 to H-3)

- H-1 [re-20 PARTIAL, V-3; Read; Emulated]: install `sub_6b778(start)`: no haze when start is -1 or start >= far
  (0x6B8D8); else k = 3840 / (far - start) (0xD7550), c0 = k start, `[0x419050]` = 1 / far each frame
  (0x6EE2A..0x6EE34). For a slope-0 span: none when w >= 1 / start (z <= start); level 0 when w <= 1 / far (z >= far);
  else fog = trunc(k (start - z)) + 0xF80; level = (fog & 0xF80) >> 7 (31 at start, 1 just inside far). Emulated on
  1,995 spans 1,995 of 1,995 (a linear ramp 1,039; a rounded fog 1,991). A sloped span (meshes) is clipped at start and
  advances its per-pixel step once per pixel PAIR: fog(p) = fog0 + floor(p / 2) step, step = trunc(-(k / w1 - k / w0) /
  n), so the fog reaches only about the midpoint at the span's end (735 of 735; "linear between the ends" 134 of 735).
  Design vectors (`design/out/d02_vectors.json`): far 1024 and start 512 give no haze at z 512, level 25 at 600 and at
  614.48 (a rounded or floored fog gives 24), 1 at 1023.9, 0 at 1024; (2000, 8) level 17 at 914; (1024, 8) 15 at 528;
  (1500, 988) 18 at 1200.
- H-2 Inputs [re-20, re-21, re-22; Read; Emulated]: the table 'haze.%03d' of column 6 (0x1101C, 0x11274), far = column 3
  (0x1117B), start 8 when column 4's third letter is 'C' (0x1122A..0x11252) else trunc(far - 512) (0x11254..0x11265);
  under water haze.666, far 1024, start 8; in a zone haze.555 (haze.444 when +0x1A != 0), far 1500, start 988.
- H-3 Tables [Measured; the lighting doc section 10]: each HAZE file is 12,288 bytes, entry (level, input) = the dword at
  channel base + 128 level + 4 input, R +0, G +0x1000, B +0x2000, values already shifted into their x555 field, high
  words 0; levels 30 and 31 the identity in all three, level 0 not. sha256: HAZE.444 `0d6816469e1ed2e0257a81201ea3723c
  f5df0538cc8ed175600fc83355ef3a70`, HAZE.555 `81e1c080167f6db98aa7c925b09703fe63554b9c140eaf42880eb92c92a0986b`,
  HAZE.666 `aad4e6ef5a4c0caf4f08c7d1fda2f3582a897173d3760ec982bdc6030be98b65`, WATER.001
  `8077b253c2bb0bef4483c68d269f4f9f509e386cf5e058fe2acf2961aa688e36` (equal in the Steam and CD builds). Level 0: HAZE.555
  R 0 then 1; HAZE.444 R 15, 16 at input 16, then 17; HAZE.666 R 4 to input 4, 5, then 6 and B 24 to input 24, 25, then
  26. `sub_6b5a0` copies the three 0x1000-byte blocks and replicates each dword d << 16 | d (pairs), which a 16-bit lookup
  does not need.

## 4. Under water (U-1) and what it draws

- U-1 [re-21, Read; Emulated]: `sub_1109a` runs every frame (eax 0, 0x12D79) and forced at loads and doors. Under water
  when float(water level) < eye y strictly (fild [0x16C23C]; fcomp [0xF4ED4]; jae at 0x110B8..0x110C7; the eye at
  exactly the level counts as above; 300.001 under 300). It keeps the plane on (or off for 10000), sets the clear 0x109A
  (0x110F9; (33, 33, 214) by bit replication), loads haze.666 (0x11103), sets the flag (0x1110D), far 1024 (0x11117),
  start 8 and ambient 6144 (0x11135); no player light (0x3D2CA..0x3D2E1). Back when water >= eye: the saved clear, the
  line's far, start, table and ambient. On a no-water level (10000) an eye below y 10000 also enters, with the plane off;
  no retail geometry reaches y 10000 (the deepest BBOX bottom is L5's, 3963).
- **What draws under water** [Inferred: the composition of S-1, S-10, W-6 and U-1, each confirmed; no emulation ran the
  sky under water]: the same passes with the under-water inputs: the background clear 0x109A, the sky (still enabled:
  S-1 does not test the flag) hazed with HAZE.666, far 1024, start 8, and the water plane, now above the eye, drawn over
  whatever lies beyond it (W-6): the clear above the surface, and the sky when it lies beyond the surface (the sheet is
  528 above the eye, so it lies beyond a surface less than 528 above the eye and in front of a deeper one).

## 5. Zones (Z-1, Z-2)

- Z-1 [re-22, Read; Emulated; Measured]: a zone record is a STRU kind-100 RAWD (`sub_2475b` 0x24817..0x248DB), kept as
  38 bytes: +0 the sub-level name, +0x12 ambient code, +0x16 water level, +0x1A haze flag, +0x1E the owner object, +0x22
  a link; the RAWD is 30 bytes on all 56 retail records, all under GNRL/OBJS/OBJD/STRU. The player's sub-level
  `[0x16C1AC]` is set by the door function `sub_4d153` (0x4D2F2, 0x4D331, 0x4D3D1, 0x4D54B), at load from the start
  marker's parent when it is a type-6 object (0x23722), by a saved game (0x3067F), temporarily inside the sub-level load
  (0x238B4, cleared 0x235E7) and by resets (0x22EE1, 0x5DC13); `sub_2672d` takes the LAST record whose owner equals it.
  **It is a state set by passing a door, not a containment test.** In a zone `sub_1109a` applies far 1500 (0x1118E),
  start 988, haze.555 and clear 0x0421 (haze.444 and 0x3DEF when +0x1A != 0), ambient (+0x12) << 8, water at +0x16; the
  sky is off (S-1). Retail +0x1A = 0 on all 56.
- Z-2 Census [Measured, the investigators' `re/out/r09_census.json` and the verifier's v14]: 56 records in 28 GNRL
  entries of BS6.BSA (27 levels and the truncated entry C). L5 holds 20 (water 5000 for 13 records, one with an empty
  name; none for 5, BARNIN, BLKSMIN, CATCOM, INSHIP and INSHOP; -1100 INLUST; 443 INMNTN; ambient codes 4, 6 for INTOMB,
  5 for INMNTN), L6 1 (INKEEP, water 235), L8 1 (INDAGON, no water); every sub-level file holds records back to its
  parent (for example 'l5', code 4, water 10000).

## 6. Census by line

Per LEVELS.TXT line (re-23 CONFIRMED [Measured]; LEVELS.TXT sha256 `8c237b7bbfeba4f7b6afc30d2b010e0d8620d722637c18f5cd53b95f7bebe930`):

| Line | File | Code | Sky (BSI.BSA entry) | Plane above the eye | Water | Clear | Haze far / start |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | l1.bs6 | Lv1 | none | | none | 0x0421 | 555 1336 / 824 |
| 2 | l3.bs6 | Lv2 | SKY1.BSI (#895) | 328 | none | 0x0421 | 555 1024 / 512 |
| 3 | l2.bs6 | Lv3 | L2SKY.BSI (#27) | 528 | y 303 | 0x0421 | 555 1336 / 824 |
| 4 | l4.bs6 | Lv4 | none | | y 0 | 0x0421 | 555 1336 / 824 |
| 5 | l5.bs6 | Lv5 | L5SKY.BSI (#1875) | 528 | y 91 | 0x3DEF | 444 2000 / 8 |
| 6 | l6.bs6 | Lv6 | L6SKY.BSI (#177) | 528 | y 354 | 0x0421 | 555 1336 / 824 |
| 7 | l8.bs6 | Lv7 | SKY1.BSI (#895) | 528 | none | 0x3DEF | 444 3500 / 8 |
| 8 to 17 | multiplayer | Dm1..Dm7, Cf1, Cf2 | none | | none | per haze | per line |

None of the four water levels' single-player starts is under its water (eye y -21 / -232 / -32 / -107 against
303 / 0 / 91 / 354; re-23 [Measured]; BMT's start drop puts each within one unit of these).

### 6.1 Stated approximations (what BMT's environment does not reproduce)

- A1 Per-pixel evaluation: no pixel pairs (S-10, W-4, W-5), no 32-pixel block interpolation (S-5), the exact plane depth
  instead of the float32 accumulated sky row depth (V-5) and the water's top-vertex row depth (V-4), no row 480 over
  row 0 (V-1). At the native grid the sky's closed form is within 1 texel of the game on 96 to 100% of the pixels (re-5,
  V-5). The water's row depth is a native-raster shift of frac(sy_top) rows that BMT's adaptive grid does not have: the
  exact plane is within 1 texel of V-4's on 64.8 to 75.3% of the pixels near the horizon, and thousands of the misses
  lie inside the far distance, where the haze is above level 0 (the verifier's `v11c_water_map_rows.json`), so the
  difference is a visible texture-phase shift near the horizon, not one the haze hides (design review R-6).
- A2 BMT's lens, aspect and resolution: the game's rules evaluated in BMT's perspective (GAME.EXE: 640 x 480, focal 480,
  RE-27).
- A3 The eye is the camera's position, with the plane 328 or 528 above it (a standing eye). Under `[0x16C064]` (an
  object pointer set at 0x313BF; the walk doc's riding eye, 36 lower, is the likely state [Inferred]) the eye drops 36
  while the plane stays feet-relative (0x3D0EA..0x3D111): not modeled. Fly and orbit cameras keep the standing relation.
- A4 No camera roll: BMT's cameras keep their right vector level (Shared's orbit yaws about world up and pitches with
  the world-up hint), and the game's bob rolls (V-9) are not drawn. A rolled camera (none in BMT) gets the exact plane,
  not GAME.EXE's one-depth-per-row picture (S-12).
- A5 The main area's state at all times: no door zones (Z-1), no transitions and their one-frame effects (C-3, S-1's
  frame lag), no inset pass.
- A6 The clock: 20 frames a second, frame 1 = 50 ms, mod 100,000 (each sampled clock is exact; the sampling rate and
  the origin are Assumed, owner call O-3 (a)).
- A7 The geometry is not hazed, not tinted behind the water surface and not re-lit under water (ambient 6144); the
  player light (absent under water) is not drawn: Shared (section 8).
- A8 Arithmetic: double precision with truncation at the game's integer conversions, where GAME.EXE runs the x87 at
  24-bit precision toward zero; a boundary case may differ by one fog level or one texel (the verifier's single miss in
  3,600 was such a case).
- A9 The v origin's possible 1/256-texel offset (S-7) is not reproduced.
- A10 Pixel centers (x + 0.5) where the game evaluates integer pixel coordinates.
- A11 The view weights of view 7 at full resolution (S-6), whatever SCREEN.DAT holds (owner call O-4 (a)).
- A12 Even texels: GAME.EXE reads the HTBL word at byte t and the tint row at byte t << 6, which BMT's t / 2 forms match
  only for an even t; BMT declines a sky or water image holding an odd texel (and a water texel above 63) [Assumed rule;
  every retail texel is even].

### 6.2 Open

- O-Z1 Whether any retail start marker's parent is a type-6 zone owner, which would start that level in a zone
  (0x23722; not traced).
- O-Z2 The +0x22 link records and nested sub-levels (INSPIRE inside INMNTN): not emulated.
- O-Z3 How the sub-level loader `sub_2387b` places a sub-level (its own coordinates or offset by the owner), which a
  sub-level entry's zone water needs before owner call O-6 can be implemented.
- O-Z4 `sub_26790`, a second zone selector at 0x2677E (owner plus name match): not traced to its callers.
- O-R1 What sets `[0x16C064]` and `[0x16FFB3]` in play (V-9).
- O-R2 The inset second render pass (`[0x3F81C4]`) and `sub_51030`'s view.
- O-S1 The first-prefix BSI rule is not discriminated by the sky names (each prefix is also the exact entry).
- O-S2 The sky quad's centering on the world origin is Read but barely discriminated by emulation (S-4).
- O-S3 A sky named on lines 1 or 4 or a multiplayer line would sit at world y 0 (0x71C25): Read, no retail case.
- O-W1 A 'Y' level without WATR keeps 10000 (the investigators' read at 0x22F80, not verified).
- O-W2 The water frame's period taken from BHDR +0x10 and the mod-100,000 clock for the frame choice: Inferred.
- O-W3 GAME.EXE's behavior when an element's input is missing or malformed (BMT declines the element).
- O-W4 The level number `sub_26481` tests on multiplayer lines (W-1; BMT tests the line).
- O-C1 The CD build (1997-11-13): its GAME.EXE was not read; the rules are Assumed to hold; its LEVELS.TXT equals the
  Steam file's first 14 lines and its tables are byte-identical, but its BS6.BSA (unpatched) WATR values were not
  measured.
- O-T1 `GAMEDATA\WATER.TBL` (256 bytes, both builds): no claim here reads it; whether GAME.EXE does was not traced.

## 7. What BMT draws

A LEVELS.TXT line that turns on a sky sheet or a water plane (retail lines 2 to 7) gives its scene
`BattlespireEnvironmentBackground` as the screen background (`Core/Worlds/Battlespire/`): the line's frame clear, the
sky sheet, the water plane where no geometry covers the view and the under-water state, drawn by the default view
behind all geometry. A line with neither element (line 1, the multiplayer lines) keeps its solid clear
(`ClassicSolidScreenBackground`, owner call O-5 (a); the capture gate's battlespire-l1 is unchanged), so GAME.EXE's
under-water clear below y 10,000 is not modeled there (no retail walk reaches it).

### 7.1 Inputs, names and declines

- **Per line** (`BattlespireEnvironmentSettings.From`): the clear (0x3DEF on haze 444, else 0x0421), the haze inputs
  (column 6, far = column 3, start 8 on 'C' else far - 512), the sky (column 5 not 'x', its stem by GAME.EXE's base-40
  key, an illegal name refused with GAME.EXE's "TEXTURE FILE ERROR"; the plane offset by the line, S = 50 x the line's
  far, the divisor 100), the water (`BattlespireWaterPlane.IsOn`: 'Y' case-sensitive, not lines 1, 2 or 7; the main BS6's
  last WATR, `Bs6File.WaterLevel`; S_w = 50 x far) and the level the under-water test compares the eye with (the water's,
  else 10,000). When a line reaches one of W-1's Assumed WATR cases (a 'Y' line over a level holding no WATR, or two),
  the summary says so.
- **Files** (`BattlespireWorldEnvironment`, through the world source's `ClassicModelCompanions`): the sky's findfirst
  `STEM*.BSI` and `WATER2*.BSI` by BSI.BSA's first match in directory order (the one decision point every Battlespire
  texture lookup shares), the line's `HAZE.nnn`, `HAZE.666` and `WATER.001` loose in GAMEDATA without regard to case (the
  CD ships `water.001`). Each is read and parsed once per source.
- **Declines**: an element is drawn only when every input GAME.EXE reads for it reads: the sky its image (the entry's
  LAST image, 256 x 256, an 8,192-byte HTBL, a period above 0 when it has more than one frame, every texel even) and the
  line's haze table; the water WATER2 (128 x 128, a period above 0, tint slot 1, even texels up to 63), WATER.001 and the
  line's haze table; the under-water state HAZE.666. A missing file, one that does not read (I/O, access, a malformed
  BSI) or one of the wrong shape (a table of any length but 12,288 bytes) declines that element only, and the summary
  names it; with neither element left the scene keeps its solid clear and the Inspection's Background line gives the
  reason. Declining is not a guess at what GAME.EXE draws: those are installs the game was not shipped as (O-W3).

### 7.2 Per pixel

Inputs: the line's settings, the images and tables, and per frame the `ScreenBackgroundRequest` (image size, the
`CameraFrame` with the eye P and the basis F, R, U, the projection's M11 and M22, and the frame counter n).

1. Render clock c = (n mod 2000) x 50 ms (`BattlespireEnvironmentClock`; C-1's mod 100,000 is the period).
2. State: under water when `waterLevel < eyeY` with eyeY = -P.Y / 256 (game y) (U-1). Clear word and haze inputs
   (table, far, start): the line's above water, 0x109A and (666, 1024, 8) under water.
3. Covered rows: clip each enabled quad (the sky at H_sky, the water at H_w, both +-S about the world origin) in camera
   space against near 10, far 10 S (10 S_w), and the image frustum (|x M11| <= z, |y M22| <= z); the rows from
   floor(min sy) to floor(max sy) of the clipped polygon, clamped to the image (S-4, W-2). H_sky = eye y + offset + 72
   (the plane 328 or 528 above the eye; y 0 when the line has no offset, S-3); H_w = waterLevel.
4. For each image pixel at its center (px + 0.5, py + 0.5): x' = (2 (px + 0.5) / W - 1) / M11,
   y' = (1 - 2 (py + 0.5) / H) / M22; d = F + x' R + y' U (document), d_g = (d.X, -d.Y, -d.Z) (game frame); its forward
   component is 1, so a hit at t has view depth z = t world units.
5. color = the clear word.
6. Sky (the row is covered): t = (H_sky - eyeY) / d_g.y (only when t > 0); Q = t d_g; u, v = S-5 with o from S-7
   (d = 100, S = 50 x the line's far); texel = frame (c / period) mod frames of the sky image at (v, u); color = HTBL row
   31 word (texel / 2); color = haze(color, z = t) with the state's inputs (H-1, H-3).
7. Water (the row is covered): t_w = (H_w - eyeY) / d_g.y (t_w > 0); applies over the background always and over the
   sky only when t > t_w (W-6); u_w, v_w = S-5 with the origin bits(float32(-S_w / 2)), each & 0x7F (W-4); w = the
   WATER2 frame (c / 142) mod 8 texel at (v_w, u_w); color = tint(color, w / 2) (W-5); color = haze(color, z = t_w).
8. Output = `BsiDisplayPalette.ExpandX555(color)` (bit replication, Assumed as for every Battlespire x555 color).

The center pixel of a 641 x 481 view (its ray is F) is pinned against a Python reference of exactly this rule
(`design/out/d03_center_pixels.json`, `d04_underwater_pixels.json`; the yawed controls `review/design/out/rv01`,
`rv04`): at pitch +80, yaw 0, frame 1 line 2 draws 0x1905, line 3 0x10C8, line 5 0x6316 (HAZE.444 level 23; unhazed
0x6B58), line 6 0x4674, line 7 0x14E5 (level 26; unhazed 0x10C4); at pitch -80 from the start heights the water draws
0x0001 on lines 3 and 6 and 0x042E on line 5; at yaw 30 line 3 0x0885 (the mirrored map 0x192B), line 7 0x1505
(0x1D26), line 5's water 0x042F (0x042C); under water line 4 at eye y 50 0x001A, line 3 at eye y 400 0x0002 (the sky
beyond the surface, tinted) and at eye y 900 0x10D0 (the sky nearer than the surface). At yaw 0 the center ray has
u = v, so a mirrored map draws the same pixel there; only the yawed pins see chirality (design review R-2).

### 7.3 Rows, paths and the content key

- **Rows** (`BattlespireEnvironmentRenderer.Describe`): the clip runs in double precision and allocates nothing (S up to
  175,000 world units is 44.8 million document units, past float32's exact range); every pixel of a covered row draws
  the plane, as GAME.EXE's full-width spans do; rows below the clipped quad keep the clear.
- **Paths**: a camera whose right vector is level (every Shared walk, fly and orbit camera) has one depth and one haze
  level a row, so the row path hoists them, with the same arithmetic in the same order as the pixel path (the tests
  compare the two); a rolled camera takes the pixel path (A4).
- **Key**: a 64-bit FNV-1a of the renderer's identity (settings, textures, tables) and what the pixels read: the image and
  viewport sizes, the eye's y (Q is eye-relative, so the eye's x and z change the image only through the covered rows,
  which the key holds), the camera's forward, right and up, M11 and M22, both row spans, the state, and the sky step and
  frame and the water frame of a plane some row shows (design review R-4). A still camera refills only when a shown sky
  steps (10 times a second at the divisor 100) or a shown water's frame turns (7 times a second), 13 a second at most
  over a sky and water line; a walk refills when the eye's height, the covered rows or the orientation change.

### 7.4 Clock, state and view

- **Clock** (owner call O-3 (a)): `FramesPerSecond` 20 while the line draws a sky or water, else 0; the first frame is 1
  (`ClassicSolidScreenBackground.FirstFrameNumber`, where a Redguard sky starts). A pane's background counter is never
  reset, so a Battlespire environment shown first, or after a Redguard sky, runs it on; the capture receipt states the
  frame drawn.
- **State** (owner call O-2 (a)): the main area after the full-screen interface last closed above water: the sky steps
  each 100 ms over S = 50 x the line's far and the water's S_w is 50 x the line's far (W-2's interface-close run). After
  a load GAME.EXE steps the sky each 150 ms from the far in effect before the load; the summary names those rates.
- **View** (owner call O-4 (a)): the weights of view size 7 at full resolution, isotropic, whatever SCREEN.DAT holds.

### 7.5 Inspection and capture receipt

The geometry's Inspection panel shows the renderer's summary as its Background line (the clear and the line, the sky's
BSI.BSA entry and findfirst pattern, its height, quad, anchoring, drift and haze, the water's entry, frames, level and
tint, the under-water state, what is not shown, and every declined input); a line whose files do not read shows "the
frame clear alone (reason): " and the clear's summary. A level holding door zone records adds a Zones line naming each
record (sub-level, OBJD and IDNB, ambient, water) and that the view shows the main area's state. A level no line reaches
whose name a reached level's record names (a sub-level) adds a "Named by zone records" line listing those records, with
the line that reaches their level: INTOMB names L5's (line 5, ambient 1536, water 5000) and not CATCOM's, because CATCOM
is itself a sub-level; the world source builds that index once from the catalog's summaries
(`BattlespireWorldLevelSummary.Zones`). The sub-level's scene stays the level as loaded alone, on its own frame clear
(owner call O-6). `render classic-world`'s receipt writes `isAnimated` and the summary as the screen background's
description.

### 7.6 Owner calls (recorded 2026-10-27)

- O-1 (a): the water plane's background part only, exact where no geometry covers the view; the geometry behind the
  surface is left untinted until Shared's destination-reading material (8.3).
- O-2 (a): the sky's interface-closed state (7.4).
- O-3 (a): 20 frames a second, the clock = 50 x the frame in milliseconds, frame 1 first.
- O-4 (a): view 7 at full resolution (7.4).
- O-5 (a): lines with neither element keep the solid clear.
- O-6: sub-level entries keep their clear; their zone state is a follow-up after O-Z3 (the Inspection lists the records
  that would select it, 7.5). The geometry's haze belongs to the Shared palette light program (8.1).
- O-7 (a) and O-8 (ship), per the design's recommendations: per-pixel evaluation at the view's resolution (6.1 A1), and
  the zone records in the Inspection (`Bs6ZoneRecord`, the Zones and "Named by zone records" lines).

## 8. Not drawn, and what Shared needs

- 8.0 The sky sheet, the clear and the water's background part need nothing from Shared: they use
  `WorldSceneDocument.ScreenBackground`.
- 8.1 **Haze on the geometry (meshes and flats).** Covered by the palette light program design
  (`TestOutput/shared-classic-lighting-20261027/DESIGN.md` section 2.6). This lane settles two of its points: its fog
  input is w = 1 / z with z the view depth in world units along the camera's forward axis (GAME.EXE's view matrix scales
  only x and y, RE-27; emulated here through the sky's spans built in world units, re-10); and a sloped span advances
  its fog once per pixel PAIR (V-3), so per-pixel haze at the true depth over-hazes the far half of each sloped span
  against the game.
- 8.2 **An eye-state selector in that environment.** Under water (U-1) the geometry's haze switches to HAZE.666, far
  1024, start 8 and the ambient to 6144 (and the player light is not created); in a zone to far 1500, start 988 and the
  zone's ambient. Wanted: the palette light environment's state chosen per frame from the camera's eye height against a
  world height, and the ambient an environment scalar rather than baked into the face stream.
- 8.3 **A destination-reading water material.** A world plane drawn after the opaque scene, depth tested without depth
  writes, over the screen background too, whose output per pixel is a per-channel lookup of the color BEHIND it:
  out = T_R[m][r] | T_G[m][g] | T_B[m][b] (x555 codes, 32 levels of 32 inputs per channel), m = texel >> 1 of its own
  indexed texture sampled with eye-relative planar coordinates (W-4), the frame from the presenter's clock (142 ms),
  then the haze at its own depth. When it lands BMT places the plane as scene geometry and the background stops tinting
  (else the background would be tinted twice).
- 8.4 **One clock.** Such a material must read the same counter as the screen background, so the sky's drift and the
  water's frames share GAME.EXE's one clock.

## 9. Discriminating controls and dropped readings

- **Controls**: each rule was scored against its nearest wrong reading: S-4 (S = 25 far, 100 far), S-5 (world anchored,
  twice the scale, stale weights), S-7 (the other divisor, "s texels a step"), S-10 (per pixel, rounded fog, linear ramp,
  blend toward the clear, no haze), W-3 (clock / 100, a clamp at 7), W-4 (the exact plane depth), W-5 (level t, the
  second pixel), W-6 (the inverse rule), H-1 (a rounded or linear fog; "between the ends"), U-1 (300 against 300.001).
  BMT's synthetic tests reject these readings beside the retail pins of 7.2: S-4 through the covered rows
  (S = 50 x far and the quad's edge row), S-5 world-anchored and twice the scale (and, at yaw 30, the mirrored x axis
  and swapped u and v of the sky and the water), S-7 the step (the divisor 100 of the state BMT draws, O-2 (a), its
  modulo by trunc S and "s texels a step"), S-10 no haze (the hazed sky pixels) and a rounded fog (the level function
  H-1's tests pin), W-3 clock / 100 and a clamp at 7, W-5 level t, W-6 the inverted test, H-1 a rounded or floored
  fog, U-1 the strict compare. Others rest on GAME.EXE facts BMT does not reproduce, so no BMT test can reject them:
  the pixel pairs of S-10 and W-5 (their per-pixel and second-pixel readings) and W-4's row depth, since BMT evaluates
  every pixel at the exact plane depth (A1: the per-pixel reading and the exact plane depth are what it draws); S-5's
  stale weights, since BMT draws the view weights of view 7 at full resolution (A11); and H-1's "between the ends", a
  rule of the sloped mesh spans, whose haze BMT does not draw (A7). The linear ramp of S-10 and H-1 and S-10's blend
  toward the clear are named in no BMT test.
- **Dropped** (refuted parts of PARTIAL claims): re-6's "equal weights for every view size and both resolution modes"
  (V-6); re-7's "divisor 100" as a constant (V-2: 150 after a load); re-12's "roll only through the swim and float bob"
  (V-9); re-15's "row depth of the plane" (V-4: from the clipped quad's top vertex row); re-20's "sloped spans
  interpolated between their ends" (V-3: once per pair); the investigators' "row 0 takes another 1/z" (V-1: the 481st
  span) and "L5SKY 34 colors" (30 distinct row-31 colors over its 34 distinct texels).
- **Superseded**: BMT's reading that a zone applies "inside a zone object" (`classic-frame-clears-20261022.md` section 1,
  2026-10-22): a zone is a door state (Z-1). The 2026-10-22 bounding-sphere and box measurement stays a fact about the
  geometry but no longer decides the clear.
