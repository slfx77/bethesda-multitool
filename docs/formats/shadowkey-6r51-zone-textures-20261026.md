# Shadowkey zone textures: the face rule, generated texture coordinates and the light, read from 6R51.APP (2026-10-26)

**Sources.**
- **Executable:** `system/apps/6r51/6r51.app` (N-Gage, Symbian EKA1 E32 image, code base 0x10000000, text 0x100340). ARM, LITTLE-endian. Clean room: the executable is a behavior oracle only; nothing of it is transliterated.
- **Investigator:** `TestOutput/shadowkey-zone-textures-20261026/re/` (report `REPORT-from-journal.md`, claims C1 to C19).
- **Binding verifier:** `TestOutput/shadowkey-zone-textures-20261026/verify/` (own E32 reader, capstone helpers, a unicorn harness that runs the shipped cell loop 0x10016D50 with a crafted frame and hooks the quad drawer 0x1005D784, a quad-drawer rig that decodes the pixel buffer, own zone readers and an own model of the face rule; listings under `verify/dis/`). All 19 claims CONFIRMED (C18 and C19 as Inferred) with corrections, and 10 facts added (V1 to V10). Only the verifier's confirmed claims are used as Read or Emulated facts here.
- **Design and review:** `DESIGN.md` and `design/` (the designer's measurements), the design review `review/design/` (must-fix M1 to M5, should-fix S1 to S7, all applied here).
- **Package references:** `stage/sk_ref.py` (terrain and floor plan from the bytes, written from the design as amended), `stage/fp_scalar.py` (a scalar floor-plan transliteration) and the gate-2 oracle `tools/scripts/gate2/shadowkey_cover.py` (`terrain_faces`, `terrain_triangles`, `terrain_expectation`), which share no code with BMT's C#; gate 2's hop A (`shadowkey_hop_a.py`) compares `mesh dump`'s terrain with `terrain_triangles`.

**Labels.** Read (instructions read, with addresses), Emulated (the shipped code run under unicorn on stated inputs), Measured (the retail files), Inferred, Assumed, Open. "BMT choice (stated)" marks a decision of BMT's, not a claim about the game. Nothing was run on hardware or on an emulator of the platform.

**Coordinates.** The drawer works in the game frame (x, height, row), 8.8 fixed point, 256 units a tile. A grid corner (i, j) lies at x = 256 i, row = 256 j. The `.zcp` corner slots are slot 0 (x, y + 1), slot 1 (x + 1, y + 1), slot 2 (x + 1, y), slot 3 (x, y) of cell (x, y) (BMT's measurement of 2026-09-05, confirmed by every vertex word below). BMT's documents use (x, row, height), +Z up.

## 1. Which cells draw [READ]

The visibility caster 0x1000F694..0x1000FA78 (V9; 150 rays at zoom 0x100, half-tile steps, 25 steps, so 12.5 tiles; 412 listed cells, hard cap 512) never lists a border cell. So a border cell's floor, ceilings and walls are never drawn, while an interior cell's walls toward a border cell are, painted with the border cell's slots. Blocked cells are listed only within the first four ray steps or when they carry flag 0x08 (C14: `(flags & 0xA) == 2` ends the ray after step 4). The caster was read, not emulated.

## 2. The faces of a cell and their surfaces [READ, EMULATED]

For a listed cell C at (x, y) with prototype P, the cell loop 0x10016D50..0x10017B08 submits, in this order (C1, C2):

| Face | Condition (raw corner heights, no clamp) | `.sur` row | UV mode | k from |
|---|---|---|---|---|
| East riser, N = (x + 1, y) | N byte 22 != 0xFF and (f2 < Nf3 or f1 < Nf0) | N byte 26 | 1 (0 if `.sur[N22]` has flag 0x02) | N |
| East downstand | N byte 22 != 0xFF and (max(f2, Nc3) < c2 or max(f1, Nc0) < c1) | N byte 22 | same | N |
| West riser, N = (x - 1, y) | N byte 23 != 0xFF and (f0 < Nf1 or f3 < Nf2) | N byte 27 | 0 (1 if `.sur[N23]` has flag 0x02) | N |
| West downstand | N byte 23 != 0xFF and (max(f0, Nc1) < c0 or max(f3, Nc2) < c3) | N byte 23 | same | N |
| +row riser, N = (x, y + 1) | f1 < Nf2 or f0 < Nf3 (no skip) | N byte 28 | 2 | N |
| +row downstand | max(f1, Nc2) < c1 or max(f0, Nc3) < c0 | N byte 24 | 2 | N |
| -row riser, N = (x, y - 1) | f3 < Nf0 or f2 < Nf1 | N byte 29 | 3 | N |
| -row downstand | max(f3, Nc0) < c3 or max(f2, Nc1) < c2 | N byte 25 | 3 | N |
| Floor | C open; the eye above P's s16 +2, or flag 0x04 | P byte 32 | 5 | C |
| Ceiling underside | C open; the eye below the ceiling reference | P byte 30 | 4 | C |
| Ceiling top | C open or blocked; the eye at or above the ceiling reference | P byte 31 | 4 | C |

f and c are C's floor and ceiling corners by slot, Nf and Nc N's. The ceiling reference is P's s16 +4, or ceiling corner 3 when C carries flag 0x40 (0x10017898..0x10017908). A wall is submitted only from C's side of its edge unless C carries flag 0x08 (side tests 0x10016E58, 0x100170FC, 0x1001731C, 0x100174DC). The drawer returns at once when the surface is 0xFF (0x1005D798 `cmp r2, #0xff; beq`) and draws nothing for a `.sur` row with flag 0x20 (C12: 0 pixels against 2,340). The drawer is passed N's cell for a wall, so N's flags select the light-row offset k (C2, C8).

Vertex orders, game order v0..v3, with X0 = 256 x, X1 = X0 + 256, R0 = 256 y, R1 = R0 + 256 (C1, C2, C4; every vertex word equal on the retail calls):
- floor slots 0, 1, 2, 3; underside slots 3, 2, 1, 0; top slots 0, 1, 2, 3;
- east riser (X1, Nf3, R0) (X1, f2, R0) (X1, f1, R1) (X1, Nf0, R1); east downstand (X1, c2, R0) (X1, max(f2, Nc3), R0) (X1, max(f1, Nc0), R1) (X1, c1, R1);
- west riser (X0, Nf1, R1) (X0, f0, R1) (X0, f3, R0) (X0, Nf2, R0); west downstand (X0, c0, R1) (X0, max(f0, Nc1), R1) (X0, max(f3, Nc2), R0) (X0, c3, R0);
- +row riser (X1, Nf2, R1) (X1, f1, R1) (X0, f0, R1) (X0, Nf3, R1); +row downstand (X1, c1, R1) (X1, max(f1, Nc2), R1) (X0, max(f0, Nc3), R1) (X0, c0, R1);
- -row riser (X0, Nf0, R0) (X0, f3, R0) (X1, f2, R0) (X1, Nf1, R0); -row downstand (X0, c3, R0) (X0, max(f3, Nc0), R0) (X1, max(f2, Nc1), R0) (X1, c2, R0).

**Controls (verifier).** Synthetic unique-code grid: 15 of 15 cases as predicted (x-edge skip on N byte 22 = 0xFF drops both east faces; a +row byte 24 = 0xFF is still submitted; flag 0x02 on byte 22's row swaps the mode of both faces, on byte 26's row nothing; flag 0x08 with the camera on the far side draws all eight walls). Retail: every interior cell of crypt1, azra, snowline, broken2, ffarena, stouttp, ghstpass and erthcave under 4 cameras, 789,548 drawer calls, all equal to the verifier's model in surface, 12 vertex words, mode, cell and arguments. Rivals on the same calls: walls from C's own slots 18 of 1,748 (stouttp) to 10,840 of 13,308 (erthcave) wall calls (ffarena's uniform slots cannot discriminate it, 3,928 of 4,040); bands swapped 58 of 13,308 to 6,210 of 13,356; floor and ceiling from the band slots 0 of 88,860 (crypt1) to 53,297 of 120,014 (snowline). `.zcp` bytes 30, 31 and 32 are `.sur` rows: 0 values outside {0xFF} or the row count on 66,829 of 66,829 records (C3); byte 33 is not a surface (106 out of range in 10 zones).

## 3. Corners, nudges and the drawer's triangles [READ, EMULATED, MEASURED]

- **Nudges** (C13: 0x1005D8E8..0x1005D9A8, table 0x1005D8FC): every vertex at grid corner (i, j) moves by cell (i, j)'s prototype byte 35, half a tile: 1 (+128, +128), 2 (-128, +128), 3 (-128, -128), 4 (+128, -128), 5 (+128, 0), 6 (-128, 0), 7 (0, +128), 8 (0, -128) in (x, row); 0 and 9..255 move nothing. Position and texture coordinates follow, the light does not (control: the nudged vertex keeps its own cell's light 0x2F00, not the 0x700 of the cell it moved toward). Retail: 4,202 prototypes, 7,265 cells; 55,341 drawn faces have a nudged corner (Measured).
- **Triangles** (C4, V1: 0x1005DF54..0x1005DFD0): (v0, v1, v2) and (v0, v2, v3), so floors and tops split along slot 0 to slot 2 and undersides along slot 3 to slot 1 (control: with one bright corner, 0 lit pixels past the slot 0 to slot 2 diagonal; the other diagonal puts 906 and 996 there). 33,359 non-planar floors and 14,892 non-planar ceiling faces change shape with the diagonal (Measured).
- **Culling** (V1, C15): faces are single-sided; the rasterizers cull by screen winding. The zone camera 0x10073760 is a proper rotation of (x, height, row) (determinant +1; a mirrored camera draws 0 of the 2,340 pixels a proper one draws, from behind 0), so (x, row, height) read +Z-up right-handed shows the game unmirrored. The placements' mesh-to-zone x mirror is a different question and stays open.
- **Folded walls** (V3): raw corner heights fold some walls; the inverted triangle is culled from the side the game submits the face from.

## 4. Texture and texture coordinates [READ, EMULATED]

- **Texture** (C5, V5: 0x1005D48C, 0x1005D570..0x1005D57C; byte 7 `ldrsb` at 0x1005D7CC, clamp 0x1005DE30..0x1005DE3C): `.ztx + 1 + 16,384 t`, t = `.sur` byte 7 loaded SIGNED and clamped to [0, 255], so 0x80..0xFF draw texture 0 (retail maximum 21). Texel = stored row `(v >> 8) & m`, column `(u >> 8) & m`, 128-wide rows; on walls the stored row grows with height, so stored row 0 is the bottom of the picture.
- **Texture coordinates** (C5: switch 0x1005DE44..0x1005DF44, negation 0x1005DF20..0x1005DF44): with (X, H, R) the NUDGED vertex, (a, b) = (X, R) for modes 4 and 5, (R, H) mode 0, (-R, H) mode 1, (X, H) mode 2, (-X, H) mode 3; `u = (a + offU) << s0`, `v = (b + offV) << s1` in 32-bit registers (a register shift by the signed `.sur` byte, so amounts 32..255 give 0, Inferred from the ARM architecture; retail shifts 1..7); then u is negated under flag 0x02 and v under 0x01. The offsets are s16 in 1/256 tile, added BEFORE the shift. Controls: offset after the shift 0 of 2,340 pixels, transposed 2,120 of 131,040, reversed 26, shift + 1 2.
- **Half-texel step** (V4: 0x10059A3C..0x10059A6C): the rasterizers take `u >> 7` and `v >> 7` per vertex before the perspective divide (offU 100 at s = 4, 6.25 texels, shows as exactly 6 on 2,340 of 2,340 pixels).
- **Flags** (C12): 0x20 not drawn; 0x40 and 0x80 decrease offU and offV by 4 every rendered frame (a scroll; the frame rate is not established); the rasterizers ignore the flags. Retail: 0 x340, 0x20 x8, 0x80 x1 (azra surface 9), 0x01 x2 (fearfrst 12, 13). Flag 0x02 occurs on no retail surface (V6).
- **No key** (accepted, 2026-10-12): zone textures are not keyed; the magenta palette entry draws as the color 0x0F0F.

## 5. Light [READ, EMULATED, with one rule READ by the design review only]

- **Vertex light** (C8: 0x1005DAA8..0x1005DB9C, clamp 0x1005DC84..0x1005DCA0): `L = W+0x484 + light(cell under the UN-nudged vertex) - view depth / 2`, plus the player light (camera +0x228: +12, +8, +4 levels at Chebyshev distance 0, 1, 2 between the camera's cell and the passed cell), entity flicker, the full-bright state and the quarter-light state, clamped to [0x400, 0x3F00]. W+0x484 is 0 in a static view (C18, Inferred: one access, 0x1005DAF8, no writer; the zero-fill of EUSER#1505 Assumed).
- **Cell light** (C9, V10): the `.zmp` cell u16 at +2 is the 8.8 light calc_lights 0x1000F130 computes at load (zero all; from the center of every interior flag-0x01 cell 256 rays in half-tile steps adding 0x40 to the cell at the rounded position until a blocked cell; then the prototype's s8 byte 0 shifted left 8; clamp [0, 0x3F00]). Emulated on all 21 zones with the field poisoned first: 331,776 of 331,776 cells equal the stored value (controls: the ambient alone 91,120, zero 12,363). The vertex at grid corner (i, j) takes cell (i, j)'s light.
- **Row** (C8: k pointer 0x1005DF84..0x1005DF94; InitLevel 0x100261A4..0x100261BC): a pixel shows the `.zlu` u16 of its texel in row `(L >> 8) + k`, k = (flags >> 4) & 3 of the cell passed to the drawer. The four "bank" pointers are row offsets `.zlu + 0x200 k`, so rows run 4..66 and rows 64..66 are the dark start of the second bank (V7: erthcave cell (101, 121), light 0x3F00, k 2, draws row 65, black, while the view depth is under about 2 tiles). The game never opens a `.pal` (C10: 12 per-zone format strings, ".pal" nowhere).
- **Rows inside a triangle** (design review M1: READ by the reviewer in the verifier's listing `verify/dis/rasterizers.txt`, re-read by this package; NOT emulated, a verifier pass is requested): the four zone rasterizers draw a whole scanline span at ONE row when its two end lights differ by at most 0x800. In the near rasterizer 0x10059970 the span's light difference (from the edge-stepped end lights at [sp+0xd0] and [sp+0xa8]) is tested at 0x10059EF8..0x10059F04 (`add r2, sl, #0x800; cmp r2, #0x1000; bls 0x1005A460`), and 0x1005A460..0x1005A47C forms one row pointer, the row base plus `(La + Lb) & ~0x1FF`, i.e. row `(La + Lb) >> 9` + k, which the span loop 0x1005A710..0x1005A774 uses for every pixel. Only a steeper span steps a per-pixel accumulator (row `acc >> 8`), affinely in screen space. The same threshold and constant-row path sit in 0x1005B050/0x1005B600, 0x1005C014/0x1005C0C8 and 0x1005C6C0/0x1005C7A0. At zero view distance 1,344,625 of 1,583,628 drawable triangles (84.9%) have vertex lights within 8 rows, so the game draws every scanline of them at one row in any view; 1,033,425 of those span more than one row (the reviewer's census). C8's controls (uniform light; one quad with corner rows 7..46) could not see this branch. So the game's light is NOT per-pixel Gouraud on most spans: its rows depend on the view.

## 6. View terms [READ, EMULATED]

- **Depth falloff:** `- view depth / 2` in the vertex light: one row per two tiles of depth.
- **Fog** (C11, V8): W+0xBE0F, set to 1 by the constructor 0x10010168 and never cleared, selects the fog rasterizers, which OR `min(15, ((z x W+0x5C8) >> 8) >> 12)` into bits 12..15; the resolve 0x1005DFE0 maps each pixel through the `.zfg`. At zoom 0x100, W+0x5C8 = 0x10000 / 12: 4/3 of a level per tile, 15 from 11.25 tiles, at most 15/16 toward the fog color.
- **Texel mask** (C7): m = 0x7F, 0x7E, 0x7C, 0x78 for weighted depth below 4, 8, 12, from 12 tiles.
- **Far rasterizers** (C6): from a weighted depth of 5 tiles, affine spans, a 1-pixel column offset against the near path (geometry dependent).

## 7. Cell and prototype bytes

| Field | Meaning | Label |
|---|---|---|
| `.zmp` cell +0 flags | 0x01 light source, 0x02 blocked, 0x04 floor also drawn with the eye below +2, 0x08 camera-side tests skipped and rays pass a blocked cell, 0x10/0x20 the light-row offset k, 0x40 ceiling reference = ceiling corner 3; 0x80 not read by the draw path | Read, Emulated (C14) |
| `.zmp` cell +1 flags2 | not read by the zone draw path | Open |
| `.zmp` cell +2 u16 | the 8.8 corner light | Emulated (C9) |
| `.zcp` +0 s8 | ambient light, added shifted left 8 | Emulated (C9) |
| `.zcp` +2, +4 s16 | eye-height references of the floor and the ceiling | Read (C1) |
| `.zcp` +22..+25 | downstand surfaces of the -x, +x, -row, +row sides (shown when the neighbor on that side draws a wall toward the cell) | Read, Emulated (C2) |
| `.zcp` +26..+29 | riser surfaces of the same sides | Read, Emulated (C2) |
| `.zcp` +30, +31, +32 | ceiling underside, ceiling top, floor surfaces | Read, Emulated, Measured (C1, C3) |
| `.zcp` +33, +34 | not read by the zone draw path | Open |
| `.zcp` +35 | the corner nudge | Read, Emulated (C13) |
| `.sur` +0, +1 | u and v shifts (2^s texels a tile), loaded signed | Read (V5) |
| `.sur` +2, +4 s16 | u and v offsets in 1/256 tile, added before the shift | Read, Emulated (C5) |
| `.sur` +6 | flags (section 4) | Read, Emulated (C12) |
| `.sur` +7 | texture, loaded signed, clamped to 0 | Read, Emulated (V5) |

## 8. What BMT draws

**8.1 Faces: the static union (BMT choice, stated).** `ShadowkeyTileQuads` returns every face of section 2 for the interior cells (1..W-2 x 1..H-2) in the game's order: every floor, underside, top and wall, each single-sided, so the viewer's back-face culling makes the game's eye-height and camera-side choice for flat faces; it differs only where a sloped face straddles its reference. Every interior blocked cell's top and walls are drawn (the static stand-in for the caster's near-camera listing; owner call O4). A face with surface 0xFF or a hidden `.sur` row is not drawn. Owner decision O2 (2026-10-26): the tops of open cells are ON by default, in two nodes and layer sets: `shadowkey.zone.roofs` (148,910 tops over a drawn underside) and `shadowkey.zone.sky-lids` (81,062 tops over an undrawn underside: the outdoor zones' ground texture, V2). The game draws a top whenever the eye is at or above the cell's ceiling reference; the player's eye height (camera +0x224) is not read. Measured (review S1): 1,151 roofs and 1,083 sky lids sit less than BMT's walk eye (819 mesh units) above their own cell's highest floor corner, and 248 tops at or below their floor (erthcave 222 roofs; ghstpass 567 and drgnfld 336 lids below the eye), so BMT's walk view shows those as caps textured like the ground. The documents do not claim that this matches the game at the walk eye.

**8.2 Triangles (design review M2).** Each drawer triangle is written reversed for the document frame, (v2, v1, v0) and (v3, v2, v0). A triangle whose cross product is zero is dropped (zero area). One wound against its face's front (along the front axis) is dropped, because the game culls it from every side it submits the face from, except the walls of a flag-0x08 cell and the floor of a flag-0x04 cell, which the game also draws from that side: those are kept as stored. A real triangle whose normal is perpendicular to the front axis (a sliver nudges stand on end) is KEPT: single-sided, it shows from the side it faces, as the game's screen-winding cull shows it. Over the 21 zones: 1,575,616 triangles drawn, 304 inverted dropped, 28 inverted kept (floor 22, riser 4, downstand 2), 1,285 edge-on kept (azra 289, fearfrst 531, erthcave 173, lothcav 127, snowline 54, ffarena 43, ghstpass 31, drgnfld 24, glaciercrawl 8, dstar_w 4, stouttp 1), 7,708 zero-area dropped. ⛔ The design's pre-review axis test counted every triangle perpendicular to its front axis as degenerate and dropped 1,285 visible triangles (azra's vertical cliff slivers, fearfrst's 1.375-tile-square downstand turned to face -x).

**8.3 Texture coordinates in the document.** Exactly the game's per vertex, half-texel quantized: `U = (u >> 7) / 256`, `V = 1 - (v >> 7) / 256` in texture repeats (the PNG is top row first), each triangle shifted by whole repeats so its smallest U and V lie in [0, 1). One sampler, Repeat and Nearest on both axes. The scroll (flag 0x40/0x80) is drawn at frame 0. Not drawn (view dependent): the texel mask, the far spans.

**8.4 Light per triangle (owner decision O1, stated approximation).** Shared's portable unlit material is texture x vertex color with the color in [0, 1], and `.zlu` rows above 24 brighten (up to 2.6 times, per channel saturating; 35% of drawn corners), so no modulation can express the table. Each drawer triangle is drawn through ONE derived image: its texture's indexed PNG with `.zlu` row `(L0 + L1 + L2) / 768 + k` as its PLTE (each 4-bit channel times 17, Assumed), every other PNG byte kept (`IndexedPngPalette.Replace`, the Battlespire light-ramp precedent), L the clamped corner lights at zero view distance. One opaque, unlit, single-sided material per (texture, row) used: 154..896 a zone, 9,771 in all. Not drawn: the depth falloff, the fog, the player light, flicker, the full-bright and quarter-light states. The view therefore reads brighter than the game beyond about two tiles and is unfogged (the same class of statement as Battlespire's and Redguard's haze "not drawn").

Stand-ins measured by the designer against a PER-PIXEL GOURAUD MODEL (10 interior samples per triangle, every drawn triangle, display values 0..255). That model is NOT the game's rule (section 5: the game draws most spans at one view-dependent row), so these errors measure the distance to a smooth reference, not to the game:

| Stand-in | Geometry | mean error | more than one 4-bit step (17) |
|---|---|---|---|
| F1, per triangle at its centroid row (chosen) | 1.0x | 0.64 (stouttp) .. 3.21 (raiders) | 0.1% .. 2.6% |
| F1q, per quad at its centroid row | 1.0x | 3.87 .. 4.38 (4 zones) | 2.1% .. 3.1% |
| F1d, F1 plus a dimming vertex color | 1.0x | 4.33 .. 4.54 (2 zones) | 13.3% .. 13.5% |
| F2, per-face maximum row x a gamma vertex color | 1.0x | 1.00 .. 9.45 | 0.7% .. 16.5% |
| F3, one row-63 image per texture x vertex color | 1.0x | 7.57 .. 89.84 | 9.2% .. 96.3% |
| F4, one row-24 image per texture x vertex color | 1.0x | 1.37 .. 37.42 | 0.9% .. 73.1% |
| F1a, adaptive 4-way split while the spread is 2 rows or more, depth 2 | 8.3x .. 11.1x | 0.87 .. 1.24 (4 zones) | 0.00% .. 0.01% |
| split along integer-row iso-lines (the per-pixel Gouraud model itself) | 9.0x (14,209,570 triangles) | 0 against that model | 0 |

The iso-line split matches only the per-pixel Gouraud model, not the game, and needs about 2.6 M vertices for dstar_w at the D3D12 stride of 152 bytes, past the world presenter's 256 MiB geometry limit. An optional Shared material (an indexed light-table material: an 8-bit index texture, a 256-wide row table, a per-vertex row attribute) could vary the row inside a triangle; matching the game would also need the screen-space span rule above, so even that is not exact. It would swap only the materials and images of this package.

**8.5 2D map: the lit floor plan (owner call O3; design review M3 and S5).** `ShadowkeyZoneFloorPlan`: every interior open cell's floor (byte 32) and every interior blocked cell's top (byte 31), drawable ones only, nudged and split as the game splits them, seen from above; a floor plan, not the engine's view from above. Pixel (px, py) at S pixels a tile, grid row 0 at the top: the point at the pixel center, x = (px + 0.5) 256 / S, row = (py + 0.5) 256 / S; the first plan face in emission order with a triangle containing it (edges included); none: black. Row: the triangle's barycentric blend of its three corner lights, in EXACT INTEGERS (every coordinate scaled by 2S, so pixel centers and vertices are integers; row = floor((n0 La + n1 Lb + n2 Lc) / (256 det)) + k with the integer barycentric numerators). ⛔ A float64 blend drops a row on 757 pixels in 16 zones at S = 8 (crypt1 cell (33, 65): three lights 0x3F00 give 16,127.999...). Texels: along each axis `t(w) = (sign (w + offset) 2^s - d) / 256`, sign -1 under that axis's negate flag, `d = (sign offset 2^s) mod 128` (the half-texel step, constant on a plan face); the mean of the texels whose centers lie in the pixel's footprint, else the texel under the pixel center on that axis; each through the row, channel x 17, mean per channel rounded half up. Default S = 8 (`ShadowkeyWorldMapBuilder.RasterScale`). Structure: faces in emission order, each triangle's bounding box one pixel wider on every side, a claimed-pixel mask (the first face wins), a cancellation check per face. Cost estimate (not measured in C#): on a 128 x 128 zone of 7-shift surfaces (128 texels a tile) about 270 M texel reads whatever S (every texel center falls in one pixel) and 3.3 M point tests at S = 8; the Bucket-B test bounds it at 60 s a zone. Both 2D paths render it off the UI thread: the world map while it builds the map, the classic Assets pane ONCE when its preview job opens the zone (`ShadowkeyZoneLevel2DSource.ForZone`, under the job's token, at its default S = 4), so the pane's UI-thread layer selection only copies the picture (package review SF2); `ClassicLevel2DRetailTests` times every retail open. A `.zcp` surface byte past the `.sur` and a drawn surface naming a missing texture are refused in both 2D paths: the world map falls back to the height ramp naming the reason in the layer label, the classic pane falls back to the ramp and logs the reason.

**8.6 Readers, coverage and native rows.** `ShadowkeyMapCell.Light` and the flag properties, `ShadowkeyCellPrototype.AmbientLight`, `DownstandSurface`, `RiserSurface`, `UndersideSurface`, `TopSurface`, `FloorSurface`, `Byte33`, `Byte34`, `Nudge`, `ShadowkeySurface` flag properties and `DrawnTextureIndex`, `ShadowkeyLightTable.RowEntry` and `RowPaletteRgb`, `ShadowkeyCellPrototypes.ValidateSurfaces`. Coverage: `sur` Typed, `sur:scroll` NativeOnly where a surface scrolls (azra), `zcp:bytes-33-34` NativeOnly, `zfg` NativeOnly (view-dependent fog); a prototype is placed when a drawn face reads its heights (an interior cell's, or a border cell's beside one): retail leaves 6 prototypes in 3 zones unplaced (dstar_w 2, fearfrst 3, lakvan 1), each used only by grid corner cells. Native rows: the cells, prototypes and surfaces rows and the new `bmt.shadowkey.zone.terrain` row at payload version 2 (the mesh rows stay at 1; the prototypes row keeps the padding byte). Retired: the legacy `ShadowkeyZoneSceneBuilder.Build` path and its texturing seam (`ShadowkeyTileMaterial`, `IShadowkeyTileMaterialResolver`, `ShadowkeyDebugTileMaterials`, `ShadowkeyTileFace`; owner call O5), and the diagnostic `bmt.shadowkey.zone.tile-texturing-unresolved`.

## 9. Pins

`ShadowkeyZoneTexturesRetailTests` (Bucket B) pins per zone the drawn faces and triangles per node and kind, the folds, the variants and their rows, the terrain digest and the variant digest, and the floor plan's RGBA SHA-256 at S = 8 and S = 1. The terrain digest: one record per drawn triangle, 19 int32 (node 0 main, 1 roofs, 2 sky lids; kind 0 floor, 1 underside, 2 top, 3 riser, 4 downstand; texture; row; then per vertex in document order x, row, height, U x 256, V x 256), the records sorted lexicographically by their SIGNED int32 values (not by their bytes), written little-endian, SHA-256. The variant digest: the sorted distinct (texture, row) pairs, two little-endian int32 each, SHA-256. Both oracles reproduce the design's pre-review digests with the pre-review rules (21 of 21 zones) and give the pins with the review applied; the gate-2 oracle gives the terrain pins of its nine cover zones from the bytes alone. Gate 2's hop A checks a zone's `mesh dump` against the same triangles: per node the primitives by kind, texture and row with every vertex's position and texture coordinate, each light-row variant's material, sampler and derived image (the base texture's indices under the `.zlu` row as PLTE), and the payload-version-2 cell, prototype, surface and terrain rows (`selfcheck_shadowkey_gate2.py` exercises it on the synthetic golden zone).

## 10. Open

- The rows-inside-a-triangle span rule (section 5) is Read by the design review only: a verifier pass should emulate it (a quad whose corner lights differ by about 4 rows must show one row per scanline, floor((L_left + L_right) / 512) + k).
- The player's eye height (camera +0x224), so whether a walker ever stands above a roof or a sky lid.
- Flag 0x80 and flags2; `.zcp` bytes 33 and 34; the scroll rate; the zero-fill of W+0x484 (Assumed); RGB444 x17 (Assumed); the caster's near-camera set (V9, read, not emulated); whether the mesh rasterizers' light nibble is the fog nibble.
- Runtime light changes (`Level.LightRect` in crypt2's controller and the umbra_keth script) are outside the static state.
- Approximations stated: the light per triangle; zero view distance (no depth falloff, fog, player light, flicker, quarter light); the static union's sloped-face threshold; the axis-plane camera test on nudged walls (a few pixels at grazing angles); the scroll at frame 0; the floor plan's presentation choices.

### Integration input bound (October 27)

The 2D floor plan refuses visible surfaces with nonzero texture shifts 8..31. Its footprint model assumes no 32-bit UV wrap and at most 128 texels per tile (the retail shifts are 1..7). This bounds texel averaging before a face can delay cancellation; the existing height-ramp fallback reports the refusal. Shifts 32..255 retain the ARM zero result, and the 3D surface reader is unchanged.
