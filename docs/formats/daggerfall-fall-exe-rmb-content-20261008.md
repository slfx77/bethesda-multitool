# Daggerfall exterior (RMB) block content, read from FALL.EXE (RE-31, 2026-10-08)

Status: **read, emulated, measured, independently verified.** RE-31's investigator read how FALL.EXE 1.07 (and the 1.0
CD) places an RMB block's own (misc) models and flats, a sub-block's flats, the heights of all of them and the ground
grid; an independent verifier rebuilt the loader, the data readers and the emulation harnesses on its own and confirmed
every substantive claim. Where the two reports differ, the verifier's correction is recorded here (section 9).

Receipts:

- Investigator: `TestOutput/fall-exe-rmb-content-re-20261008/REPORT.md` (scripts, receipts and listings `a01`-`a21`,
  `b01`-`b02` beside it; `receipts/all_files.sha256` over 107 files, inputs in `receipts/inputs.sha256`).
- Verifier: `TestOutput/fall-exe-rmb-content-re-20261008-verify/REPORT.md` (own loader `myle.py`, own readers `vdf.py`,
  own harnesses `v04`, `v17`; key receipts `v05_misc_axis_control*.json`, `v09_vertical_subflats.json`,
  `v10_ground_orientation_*.json`, `v15_scenery_automap_values.json`).
- BMT staging census (independent of both, no BMT code): `TestOutput/daggerfall-rmb-re31-20261008/receipts/re31_census.json`.
- North-row stamp (section 5.1, added 2026-10-09): the runtime capture of Daggerfall city,
  `TestOutput/dosbox-pilot-20261008/analysis-city/REPORT.md` Q4 (DOSBox-X save states, investigator report, not
  independently verified), and the north-row package's own census and capture vector,
  `TestOutput/daggerfall-rmb-northrow-20261008/measure/` (`northrow_vector.py`, `northrow_rows.py`,
  `northrow_content.py` and their JSON receipts; read-only, no BMT code).

Inputs: FALL.EXE 1.07 `0c89487d...1bea`, 1.0 `ee37d9e5...2b53`; BLOCKS.BSA `e6b81659...0557`, ARCH3D.BSA
`a51a9e14...6a85`, MAPS.BSA `32741901...5a86`, REGFLAT.BIN `181706bd...ddaa`. Addresses are 1.07 unless marked 1.0. The
engine frame is FALL.EXE's native one: +X east, +Y down, +Z north, block units; (X0, Z0) is a block's placement origin,
its north-west corner (RE-30).

## 1. Block-level (misc) models and flats

`sub_1e928` (1.0 `sub_1e6b5`, identical) builds one kind-0x38 object per block holding copies of the block's 66-byte
model records and 17-byte flat records (pointers stored by `sub_1e7a8` at block +0x6C3 / +0x6C7; 0x1E939..0x1EA19):

```
model m: m+4 = 0; m+0x24 += X0; m+0x2C += Z0; m+0x28 += H(m+0x24, m+0x2C)          0x1EA48..0x1EA80
flat f:  f+0 += X0; f+8 += Z0; f+4 += H(f+0, f+8)                                   0x1EAB2..0x1EADE
   if word f+0xE != 0: object via sub_845f1 at f XYZ (texture and word passed); f+0xC = 0
   elif archive in 502..504 or 510: f+0xC = ([0x1A94D0] << 7) + (f+0xC & 0x3F)
   elif archive == 210: f+0x10 = min(header(210, f+0xC & 0x31)[+6], 255)
```

Nothing is turned or mirrored by the block. Drawing (kind 0x38, 0x83D3F..0x83EC1): a model's ARCH3D id is
`u16(+0) * 100 + u8(+2)`; each record goes through `sub_1401d4`, the draw list and `setup_model_instance`. A flat is
skipped when its texture word is 0 or 0xFFFF, drawn for TEXTURE.199 only when the `marker` option `[0x1A5C25]` is set,
otherwise drawn as a mode-4 billboard with the scale base 0x100 (the RE-26 billboard rules); TEXTURE.210 adds a light
at `Y - 3 x (+0x10)` whose brightness is 0 by day.

Retail (the BMT census reproduces both reports): 75 flats carry a word at +0xE (person objects; what `sub_845f1` creates
was not read), 10 flats are remapped (all TEXTURE.504), 2,138 of the 2,145 TEXTURE.210 flats change record under the
0x31 mask (the night light's height only), 116 flats are TEXTURE.199 markers.

## 2. Model rotation (every RMB model)

`sub_830c7` kind 0x38 (0x83CA3..0x83D36) passes `&rec[4]` to `sub_1401d4`; `draw_model_list` (0x12A7FD) hands it to
`setup_model_instance`, which reads struct +0x2C/+0x30/+0x34 = record **+0x30/+0x34/+0x38** into
`build_rotation_3x3(A, B, C)` (0x14029D..0x1402AB):

```
R = Rz(C) Rx(A) Ry(-B),  each angle & 0x7FF, 2,048 units per turn; the vertex transform is R v (not R^T v)
```

The builder was emulated on 2,000 of 2,000 random triples in both builds (verifier; 1.0 at 0x135500). Sub-block models
(kind 0x2B, 0x839B0..0x83A3C) take the same path after `sub_84a7c` adds the sub-block's yaw to +0x34 (0x84CB3), so their
rotation is `Rz(C) Rx(A) Ry(-(B + theta))`. Retail: A = 0 on all 9,153 misc models and all 9,982 sub-block exterior
models; C is 0 on all of them but WITCAA05.RMB misc model 7 (ARCH3D 41710, C = 8); B's low 11 bits are non-zero on 4,283
misc models (3,274 not a multiple of 512).

Sign control (verifier, contact of an elongated misc model's end with another footprint): Ry(-B) against Ry(+B) per
model 54:3 on quarter turns and 123:17 oblique at a contact distance of 8 (50:5 / 107:18 at 4, 68:5 / 127:20 at 16); per
model id 41206 / 41208 / 41207 / 43506 / 43000 59:0 / 46:0 / 22:0 / 12:0 / 8:0. Three other designs could not
discriminate and are not evidence: automap footprints (40:48), chain direction, chain bisector.

## 3. Sub-block flats

`sub_84a7c` (1.0 `sub_827e5`, identical; 0x84CEF..0x84D23) turns a sub-block flat's (x, z) through `sub_8302d` with the
sub-block's yaw (the model-offset turn, x' = c x - s z, z' = s x + c z), then adds `[0x1967F8]` (X0 + slot.x),
`[0x1967F0]` (Z0 - slot.z) and `[0x1967F4]` (H(slot) - 6; 1.0 - 4). TEXTURE.199 goes to `sub_849e4`, which creates an
object at the composed point only for (record & 0x1F) in {10, 11, 15, 16, 18, 19} (the verifier: masked with 0x1F, not
0x7F); other archives pass the property-table gate `sub_504d8` (it zeroes the texture when the archive's property byte 6
has bit 1 and the run-time word `[0x195BF8]` has bit 2). Drawing (kind 0x2B, 0x83A45..0x83B39): texture words 0 and
0xFFFF skipped, TEXTURE.199 only with `marker`, TEXTURE.210 at full brightness 0x3F with a light at (X, Y - 16, Z) of
radius `+0xE & 0xFF`, mode 4 at the composed point, no lift.

Measured: the 158 retail sub-block flats (156 TEXTURE.199 #8, one 199 #10 in SHIPAA00, one 210 #0 in SENT7) store their
**block-absolute** position in the sub-block's frame. Own-building oracle (verifier): Ry(-yaw) applied to the stored value
alone lands within 64 units of the flat's own building on 158 of 158; Ry(+yaw) alone 86; no turn 54; the engine's
composition (slot + Ry(-yaw) f) 0, with 44 of 158 inside the block, so the engine puts 114 of the 158 outside their
block. The affected flats are harmless in game: the 156 #8 markers create no object and are not drawn by default, the
SHIPAA00 #10 marker becomes a start-marker object, and SENT7 is a block the city namer never produces.

## 4. Vertical placement

| Object | Y (down) | Where |
|---|---|---|
| Misc model | H(X, Z) + y | 0x1EA76 |
| Misc flat | H(X, Z) + y | 0x1EAD4 |
| Sub-block model and flat | H(slot) - 6 + y (1.0: - 4) | sub_1e854 0x1E8D6 (1.0 0x1E68F), 0x84CA7, 0x84D1A |
| Block object (kind 0x26) | H(X0, Z0) - 8 | 0x1E5BF |

`H = sub_14b45b(X, Z) = -((plane + 0x80) >> 8)`: cell row `((Ztop - Z) >> 8) & 0xFF`, column `(X >> 8) & 0xFF`,
corners `table[byte & 0x7F] << 8` (128 static values 0..7,760 at 0xC29B8, the same address in 1.0), each quad split on
its north-west / south-east diagonal; integer code, no x87. The transcription matches the shipped routine on 4,000 of
4,000 random points per build (both reports). Near misses (verifier, 1.07): the other diagonal 56, Z measured northward
2, no +0x80 rounding 2,016, bit 7 kept 499. On flat ground H = -table[h] exactly (2,560 of 2,560).

`sub_88281` (from `sub_88732` when a resident terrain cell holding a location loads) flattens a rectangle to
`1 + mean(border heights)` (at most 127) and zeroes the scenery map inside it (read, both reports). The investigator
measured that the rectangle covers every city object (0 of 158,921 sub-blocks, 72,153 misc models and 124,362 misc
flats outside it); **the verifier did not check that coverage** (V14). Inside a location H is therefore one value; its
absolute height depends on the generated terrain.

1.07 also lifts a sub-block model with y > 0 and ObjectId1 > 10 to `-y - (maxY >> 8)` before adding H - 6
(0x84C38..0x84CA4; `sub_ce808`, claimed to return the mesh's maximum Y, was not checked by the verifier); no retail
exterior model meets the condition. The 9,001 sub-block models with y = 0 have their lowest point at their origin, so they
stand 6 units above H (4 in 1.0); no data can discriminate that constant.

y-sign control (both reports): the lowest point of a misc model lies within 4 units of H for 9,025 of 9,153 with +y, 455
with -y (8,698 sunk), 661 with y ignored; the 979 raised type-67 SUB-BLOCK models (the verifier's label correction) stand
at or above the base 979 of 979 with +y, 0 with -y.

## 5. Ground

**Stamp** (`sub_88551`, 0x886A1..0x88700, at city entry): the tile map `[0xC28C4]` takes the RMB tile byte t when
t != 0xFF and (t & 0x3F) < 0x38; the scenery map `[0xC28C0]` takes the scenery byte s when s != 0xFF and (s >> 2) < 0x21;
when s == 0xFF the existing scenery byte is ANDed with 3 (a non-0xFF byte with s >> 2 >= 0x21 leaves the map untouched;
no retail byte does that, verifier). Ground row 0 is the north edge; the block's tile rows land on the terrain rows
`0x80 - ((Z0 & 0x7FFF) >> 8)` onward, which with the location's Z one unit past a multiple of 256 puts the ground's
north edge at Z0 - 1. When `(Z0 & 0x7FFF) == 1` (the northmost block row of the 47 locations with 8 block rows) the stamp
lowers Z0 by 2 and writes 15 rows (section 5.1: read, measured on retail data and observed in a runtime capture).
Retail: 235,520 tiles, 5,383 0xFF (the generated terrain's own tile stays), none with record >= 56; 15,040 drawable
scenery bytes, (s >> 2) - 1 at most 28.

### 5.1 The north-row stamp

**Read** (`sub_88551`, 1.07; the 1.0 CD's `sub_8624C` is identical once fixups are masked, verifier section 5).
`load_city_blocks` calls it once per block with eax = X0 `[0x196AA4]` and edx = Z0 `[0x196AA8]` (0x1ED95..0x1EDA0):

```
if ((Z0 & 0x7FFF) == 1) { Z0 -= 2; count = 0xF0 } else count = 0x100          0x885E2..0x885FA
row0 = 0x80 - ((Z0 & 0x7FFF) >> 8); col0 = (X0 & 0x7FFF) >> 8                 0x88603..0x88650
tiles + scenery: i = 0 .. count-1, 16 per map row (dest += 0xF0 after each 16)  0x88674..0x88724
```

Without the branch a far edge one unit past a terrain-cell boundary gives row0 = 128, the next cell; with it row0 = 1.
So the block's RMB ground rows 0 to 14 land on its map rows 1 to 15 (one tile, 256 units, south), RMB row 15 is never
written, and map row 0 keeps the generated terrain's tile and scenery byte. The tile and scenery destinations take the
same offsets and advance together, so every scenery byte moves with its tile (and with it the b0/b1 bits that orient the
tile). The stamp works on its own copy of Z0: the block's models and flats (`sub_1e928`, `sub_1e854`) and the height map
are untouched. In the block's frame "north" is engine +Z (ground row 0 at Z0 - 1); in BMT's block document it is document
-Z, so the shift moves each quad 65,536 document units toward +Z.

**Measured** (package census, the inputs above): every retail location's Z is `2048 (8 - h) + 1` above a multiple of
32,768 (14,337 on 12,075 one-row grids, 1 on all 47 eight-row grids), except 25 one-block sites at 14,081, so
`(Z0 & 0x7FFF) == 1` with Z0 = Z + 4,096 (row + 1) needs h = 8 and row = 7: the test holds on 288 of the 45,425 slots, in
exactly the 47 eight-row locations, with no disagreement either way against "row 7 of an 8-row grid". All 288 are city
wall blocks: WALLAA04 147, WALLAA00 47, WALLAA01 47, WALLAA08 47. Over them the shift moves 3,145 drawable tiles and
drops 3,292 (RMB row 15 holds more than half of these blocks' drawable ground); no scenery byte is stamped (the scenery
half of the branch is read, never exercised on retail).

**Observed** (runtime capture of Daggerfall city, 17:1231, 8 x 8, origin Z 9,371,649; north row WALLAA00, WALLAA04,
WALLAA08, WALLAA04 x 4, WALLAA01, every far edge 9,404,417 with `& 0x7FFF` = 1, rows 0 to 6 at 4,097 ... 28,673): the
stamp's prediction holds on 9,889 of 9,889 resident tiles and 456 of 456 scenery bytes. In the north row the shifted
reading draws 95 tiles, 95 equal to the resident tile map; near misses: unshifted 195 drawn, 103 equal (the capture
report's "114 moved, 22 still match"); shifted one row north 195 drawn, 36 equal. All 95 lie on map row 15 (the walls'
RMB row 14, record 1). The BMT Bucket-B test pins the resident bytes of map rows 13 to 15 under each north-row block
(48 bytes per block; every tile any of the three readings draws lies there).

**Tile texture** (`project_ground_vertices` 0x13EAA3..0x13EABC, the U and V jump tables at 0x138538 / 0x138558; 1.0
0x136A38 / 0x136A58, every target 0x1B00 lower): the tile byte at map vertex (r, c) textures the quad (r, c)-(r+1, c+1)
with record `t & 0x3F`; k = t >> 6, b0 and b1 are bits 0 and 1 of the scenery byte at the same vertex. Axis A is the view
image of world +X (east), axis B of world -Z (south) (`sub_137657`, `sub_13e744`). A "+" axis runs texels 1 to 63 across
the tile from its north-west corner (texture origins step by 0x3E00 per column and row; derived, not emulated) and a "-"
axis 63 to 1 (`neg` and `+0x4000`, 0x13F51C..0x13F550).

| k | U (b0 = 0) | U (b0 = 1) | V (b1 = 0) | V (b1 = 1) | On a north-up map (b0 = b1 = 0) |
|---|---|---|---|---|---|
| 0 | +X (east) | -X | +S (south) | -S | as stored: texture column 0 west, row 0 north |
| 1 (0x40) | -S | +S | +X | -X | 90 deg counter-clockwise |
| 2 (0x80) | -X | -X | -S | +S | 180 deg |
| 3 (0xC0) | +S | +S | -X | +X | 90 deg clockwise |

b0 has no effect for k = 2 and 3 (the table repeats those entries). Every streamed terrain cell then runs the autotiler
`sub_c3efe` (clears scenery bits 0-1 at every vertex and re-tiles mixed base-class 2 x 2 patches; class sets at 0xC2362);
the RMB stamp runs only at city entry.

**Texture sets** (`sub_88a68` 0x88AD0..0x88B87; tables identical in 1.0): the climate is read from CLIMATE.PAK at
row `499 - (Z >> 15)` (clamped to 1..499), 0-based column `(X >> 15) + 1` (RE-30's verifier: this lookup agrees with the
location's stored letter on 15,157 of 15,251 locations); climate index = value - 224, the ocean value 223 read as 228
(0x2017A).

| CLIMATE.PAK value | 224 | 225 | 226 | 227 | 228 (and 223) | 229 | 230 | 231 | 232 |
|---|---|---|---|---|---|---|---|---|---|
| Ground archive, 100 x byte[0x17CA0A + i] + 2 | 2 | 2 | 102 | 402 | 402 | 2 | 302 | 302 | 302 |
| Nature archive, REGFLAT.BIN record i, i16 at +0 | 503 | 503 | 510 | 500 | 502 | 501 | 504 | 504 | 508 |
| Climate class | 0 | 0 | 1 | 2 | 3 | 4 | 5 | 5 | 5 |

Winter (ground + 1, nature + 1) when the weather byte `0x195E2A[class] & 0x7F` is 5, or in a winter month for classes 1, 3
and 5; otherwise weather 4 is rain (ground + 2). Month to season 0,0,1,1,1,2,2,2,3,3,3,0, month = (time mod 518,400) /
43,200. The twelve ground sets hold 56 records of 64 x 64, one frame each.

**Scenery** (`sub_13e69c` 0x13E6DB..0x13E72B, `sub_154da5`): a vertex whose scenery byte has 1 <= s >> 2 <= 33 draws
nature record (s >> 2) - 1, frame 0, mode 4, scale base 0x100, standing on the terrain at the tile's **north-west
vertex**; nothing is drawn when the nature archive `[0xC287D]` <= 1. Control (verifier): the automap value 251 sits at
the north-west vertex pixel for 14,650 of 15,040 drawable scenery tiles (97.4%); north-east 1,947, south-west 2,006,
south-east 158, centre 206.

**Orientation control** (verifier, 149,903 edges between tiles of different records, mean |dRGB| of the touching texel
lines, lower is better; TEXTURE.302 / .002 / .402): the read rule 20.758 / 24.019 / 23.530; b ignored 20.659 / 23.974 /
23.428 and b swapped 20.707 / 23.939 / 23.524 (the scenery bits do not help the seam control, but the engine applies them
at stamp time); texture transposed 24.485; k ignored 27.873; no orientation 27.911; V reversed 28.203; U reversed 28.288;
rotation sense flipped 28.685; rotated 180 deg 35.734. The k rule beats every k, axis-sign and dihedral alternative on all
three sets. A luminance-correlation metric prefers "k ignored" because unrotated neighbors share the base texture's noise:
confounded, not evidence.

## 6. Retail figures (BMT census, the default climate set 231 dry)

9,982 sub-block exterior models (lift condition 0, A and C 0 on all), 9,153 misc models, 11,732 misc flats (11,541
drawn, 10 of them remapped, 116 markers, 75 person flats), 158 sub-block flats (157 markers, one an object marker; one
TEXTURE.210 drawn, outside its block), 230,137 drawn ground tiles in 913 blocks, 15,040 scenery flats; TEXTURE.504 holds
32 records. Daggerfall city's pixel (column 208, row 213) reads 231.

## 7. Cross-build

1.0 equals 1.07 everywhere above once fixup fields are masked, except `sub_1e854` (1.0 `sub_1e610`: one argument,
`sub eax, 4` at 0x1E68F, no KRAVE01.HS2 fix-up). Tables identical (height table and class table at the same addresses;
0x153A00/0x153B00 to 0x151F00/0x152000; climate table 0x17CA0A to 0x16C8DE; jump tables to 0x136A38).

## 8. Near misses rejected

Rotation: Ry(+B), no turn, the mesh z mirrored (section 2). Vertical: -y and y ignored (section 4). Height function:
the other diagonal, Z northward, no rounding, bit 7 kept (section 4). Sub-block flats: slot + Ry(+yaw), slot + f, the
unturned stored value (section 3). Ground: every dihedral of the texture before and after the rule, k ignored, the
rotation sense flipped, U or V reversed (section 5). Scenery: the north-east, south-west, south-east vertices and the tile
centre (section 5). North row: unshifted (103 of 195 tiles equal) and shifted north (36 of 195) against the capture
(section 5.1).

## 9. The verifier's corrections

1. The "two RNG call targets" the investigator listed as a 1.0 difference in `sub_84f8f` are not one: `srand` (1.07
   0x9DC49, 1.0 0x9B1A5) and `rand` correspond; the receipt paired `srand` with the wrong 1.0 address.
2. The 979 "type-67" models of the vertical control are sub-block exterior models (type byte +3 = 67); every misc model
   has type 0. The numbers stand.
3. An unreported 1.0 difference: `sub_830c7` calls `sub_5c6a2` at 0x83813 on an object path (+0x1D == 0x8000), whose 1.0
   counterpart has an extra `shl eax, 2`. Outside the RMB content paths.
4. The stamp ANDs the existing scenery byte with 3 only when the RMB byte is 0xFF.
5. For a scenery byte of 0xFF the stamp keeps the terrain's existing low bits (which the autotiler zeroes except where it
   re-tiles), so "b0 = b1 = 0 when 0xFF" is the steady state, not a reading of the stamp.
6. `sub_849e4` masks the record with 0x1F, not 0x7F.
7. "Never read" (the record's first triple, V24), "marker option" and "by day" (V8) rest on one path each.
8. Near-miss counts differ slightly between the reports (different random populations); every ranking agrees.

## 10. In BMT

- `Core/Formats/Daggerfall/DaggerfallRmbBlock`: `DaggerfallRmbModel.XRotation` (+0x30) and `ZRotation` (+0x38).
- `Core/Modeling/Scene/Daggerfall/DaggerfallRmbSceneUnits`: every model by `Q Rz(C) Rx(A) Ry(-B) Q`
  (`bmt.daggerfall.rmb.misc-rotation/2`, `bmt.daggerfall.rmb.placement/2`); heights by `bmt.daggerfall.rmb.vertical/1`
  over the ground plane H = 0 (1.07's 6; the 1.0 value 4 recorded); sub-block flats composed by
  `bmt.daggerfall.rmb.subblock-flat/1`.
- `DaggerfallRmbSceneFlatPlan` (`bmt.daggerfall.rmb.flat-roles/1`): what the engine draws in its default state (marker
  option off, by day): TEXTURE.199 markers kept in the `bmt.daggerfall.rmb.markers` row (never billboards), person flats
  and skipped words kept native, archives 502 to 504 and 510 drawn from the climate's nature archive
  (`DaggerfallRmbClimate`, `bmt.daggerfall.rmb.climate/1`; a block read alone takes the presentation default 231 dry),
  sub-block flats drawn by their own style (TEXTURE.210 full bright).
- `DaggerfallRmbSceneGround` (`bmt.daggerfall.rmb.ground/1`, `bmt.daggerfall.rmb.scenery/1`): one ground document per
  scene, per placed block a node of its stamped tiles (flat at H = 0, one unit south of Z0, the north-west / south-east
  diagonal, textured from the climate's ground set through the XnGine texture resolution, oriented by the two jump
  tables with b0/b1 from the scenery byte: the stamp's state at city entry, no autotiler); scenery flats of the climate's
  nature set at their tiles' north-west vertices, drawn by the RMB block flat style; both in the default-off
  `scene.terrain` layer set (the world viewer draws every node). Tiles left to the generated terrain are not drawn.
- The north-row stamp (`bmt.daggerfall.rmb.ground-north-row/1`, section 5.1): `DaggerfallRmbSceneGround.ShiftsGround`
  is the read test `(Z0 & 0x7FFF) == 1`; a placed block carries `GroundShifted`, and a shifted block's ground mesh, tile
  counts, scenery flats (placed at `StampedVertex`, identities still `scenery:<RMB cell>`) and pre-pass counts follow the
  stamped window (`StampedVertex` / `StampedCell`: RMB rows 0 to 14 on map rows 1 to 15, RMB row 15 dropped, map row 0
  left to the terrain). One block placed both ways in a location is drawn by two ground meshes. The ground row states
  `groundShifted` per block with the rule and its evidence; the scenery row states it and the tile each flat stands on;
  the location row states it per cell; the ground diagnostic counts the shifted blocks.
- The reader's inputs: an internal constructor `DaggerfallRmbSceneModelReader(DaggerfallRmbClimate, bool groundShifted)`
  for a block read alone (the presentation default climate, unshifted, otherwise; `bmt.daggerfall.rmb.presentation`
  row); a location's cells carry their own shift (`DaggerfallRmbSceneCell.GroundShifted`, the caller's to decide like the
  row order; the layout hash appends `,ground-shifted` to a shifted cell's line). The world viewer's exteriors read
  CLIMATE.PAK at the location's origin (`DaggerfallRmbClimate.PakCell`), dry, decide the shift per slot from the slot's
  far edge (`DaggerfallExteriorSceneBuilder.GroundShifted`), and key each block document
  `daggerfall/rmb/<climate>-<variant>/<NAME>.RMB`, or `daggerfall/rmb/<climate>-<variant>/ground-shifted/<NAME>.RMB` for a
  shifted slot, so two climates, or a block shifted and not, never share a block document.

## 11. Not established

The location's absolute terrain height (the flattened `avg` depends on WOODS.WLD and the per-cell midpoint displacement
`sub_c355d`); the tiles under 0xFF ground bytes; what `sub_845f1` creates from the 75 person flats; the full night-light
formula (`sub_136ad8`, `sub_c5280`); climate and weather texture variants of models (`sub_85407`, the key's high bits, not
read); the autotiler's timing during a walk; the 62-texel span per tile (derived from the 0x3E00 step, not emulated);
the flatten rectangle's coverage of every city object (investigator only); whether interior object sets go through
`sub_84a7c`; the north-row branch's scenery half on data (no retail north-row block stamps a scenery byte). Of the running
game, this document cites only the ground stamp as the Daggerfall city capture observed it (section 5.1; an investigator
report, not independently verified).
