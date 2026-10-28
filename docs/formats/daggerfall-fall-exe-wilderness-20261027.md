# Daggerfall wilderness terrain, read from FALL.EXE (2026-10-27)

Status: **read, emulated, measured, independently verified.** Two investigators read how FALL.EXE 1.07 (and the 1.0 CD)
builds the terrain around the player from WOODS.WLD, flattens a location's plateau, scatters the nature flats, stamps a
town's ground and answers the height of a point; an independent verifier rebuilt the loader, the module and the emulation
rig on its own: 38 claims CONFIRMED, 6 PARTIAL, 0 REFUTED, 6 added claims confirmed. Its model of the terrain equals
FALL.EXE byte for byte on 5 retail blocks, 18 walks, 5 flattens and 3 synthetic states. A design review added the facts
marked (review), each read or measured by the review alone and not independently verified; the facts marked (Measured,
package receipt p01) were measured by the package's own receipt and are not independently verified either. BMT implements
the rules in `Core/Formats/Daggerfall/DaggerfallTerrain*.cs` and shows the result as one wilderness per location in the
world viewer (section 14).

Inputs: FALL.EXE 1.07 and the 1.0 CD (the module's tables equal in both builds, section 13), the Steam install's
WOODS.WLD, MAPS.BSA, BLOCKS.BSA and REGFLAT.BIN (SHA-256
`181706bd510aee7b99494e8eda26fcaae74b45204e167f522ab9aeeccb4addaa`). The engine frame is FALL.EXE's own: +X east, +Y
down, +Z north, block units (256 a terrain tile, 32,768 a map pixel); Ztop = 500 << 15. Labels: Read (from the listing),
Emulated (FALL.EXE's code run), Measured (over the data), Inferred, Assumed.

Evidence: the investigators' reports `TestOutput/daggerfall-wilderness-20261026/re-heights/REPORT.txt` and
`re-surface/REPORT.txt`, the verifier's `verify/VERDICT.txt` (with `verify/out/`), the design and its receipts
(`DESIGN.md`, `design/out/`: d01 the map digests, d02 the MAPTABLE search, d05 the table digests, d06 Holham's arrival,
d07 the odd arrivals, d08 the synthetic oracle, and the golden table `df-wilderness-golden-v1.tsv`), the review
(`review/design/REVIEW.md`) and the package's receipts (`package-work/`).

## 1. What FALL.EXE reads from WOODS.WLD

The 0x90-byte header holds (retail) 2,000,000, 1,000, 500, 0, 2,000,144, 1, 22, 2,001,168 and 28 zero dwords: u32[0] the
offset table's bytes, u32[1] and u32[2] the 1,000 x 500 pixels, u32[4] the offset of a 0x400-byte block of 256 four-byte
threshold sets, u32[7] the 1,000 x 500 byte map. FALL.EXE reads the header (sub_C322D), windows of the offset table
(sub_C3301), the threshold block (sub_C31AE) and, per pixel, its 47-byte record. It never reads the byte map, which equals
each record's first grid byte on 499,999 of 500,000 pixels (the exception (470, 355): 255 against 110). [Read, Measured]

The threshold block is read where the offset table ends, u32[0] + 0x90 = 2,000,144: sub_C31AE asks DOS to seek to u32[4]
with AL holding the low byte of the file-name pointer (0x1C in 1.07, 0x58 in 1.0), an origin DOS refuses, so the read
starts where sub_C322D's seek left the file. [Read, Emulated; the refusal Inferred] Retail sets u32[4] to the same
2,000,144, so the two readings agree on every shipped file; BMT takes the refusal reading (review). Only sets 0 to 2 are
non-zero: (3, 15, 75, 110), (3, 20, 90, 110), (3, 10, 20, 60) (block SHA-256
`e0e8e88f469e23e5097bceae42cdf285b665b1f89276e8df7c610f778bc3e99f`, both builds).

A record: u32 +0 the seed (1 to 4,096); u16 +4 and u16 +6, overwritten every exterior frame before anything reads them;
byte +8 the threshold set (0: 348,615 pixels, 1: 120,534, 2: 30,851); byte +9, amplitude = byte >> 5 (1 to 6) and bias =
byte >> 6; 12 bytes read only by disabled passes; the 5 x 5 grid, row 0 north. A byte 9 with its low five bits set selects
a 64 KiB explicit-height path no retail record uses (BMT refuses it).

## 2. Resident maps and addressing

sub_C2D00 carves four consecutive 64 KiB maps: heights, scenery (+0x10000), tiles (+0x20000), wet (+0x30000); sub_C310F
fills the heights with 0xFF. Map pixel (column, row), row counted from the north (row = (Ztop - Z) >> 15), lives in slot
(column & 1) + 2 (row & 1): its 128 x 128 vertices start at map byte (128 (row & 1) << 8) + 128 (column & 1). Vertex (r, c)
is the north-west corner of tile (r, c), at X = 32,768 column + 256 c, Z = 32,768 (500 - row) - 256 r. Every pass
addresses origin + (r << 8 | c) in this flat memory, so a read or write past a quadrant's edge reaches the next quadrant,
row or map. [Read, Emulated] ⛔ A model with each map a 64 KiB torus differs from FALL.EXE on every block.

## 3. The generator

0x153990 (1.0 0x151E90): s = (s & 0xFFFF) x 797 mod 4,099, returning the new s. Each pixel's build reseeds it with the
record's seed; nothing reseeds it for the scenery pass. A draw is r = next & mask, halved while r exceeds the limit. Seed 1
draws 797, 3,963, 2,281, 2,100, 1,308, 1,330. [Read, Emulated] ⛔ Not the C runtime's rand (that draws 16,838 first).

## 4. One pixel's build (sub_C3301, sub_C343E, sub_C355D, sub_C3B87)

1. Work grid: 129 rows of 256 bytes, zero; (grid[5 j + i] + 0x80) & 0xFF at row 32 j, column 32 i.
2. Subdivision: steps 32, 16, 8, 4, 2, squares in row-major order; per square top (y0, xm), bottom (y1, xm), center (ym, xm)
   = (((NW + SE) >> 1) + ((NE + SW) >> 1)) >> 1, left (ym, x0), right (ym, x1), each a mean of its two
   neighbors; after each mean, when the amplitude is not 0, r = next & 7 halved while above the amplitude, v += r -
   bias, clamped to 0..255. A shared edge is computed again by the later square.
3. Copy-out: work rows and columns 0 to 127 only (row 128 is the south pixel's); v >= 0x80 gives height v - 0x80 and
   wet 0, else height 0 and wet v.
4. Base tiles, every vertex in raster order: h = height & 0x7F; b = the first of 0..2 with h <= t[b], else 3; when
   b > 0, x = draw(0x7F, t[b] - t[b - 1]) steps b down one when x <= t[b] - h. Tiles 0 to 3 are water, dirt or sand,
   grass, rock. ⛔ Water is not h <= 3 alone: band-1 vertices dither into it; band 3 is rock.
5. Water flatten and despeckle, every vertex in raster order: a class-0 (water) vertex first writes t0 at the quadrant's
   origin + 4 x the record's set (a stray write: the index register still holds the set times four), then t0 over its 3 x 3
   neighborhood (8-bit wrapped row and column); any vertex whose four neighbors hold one tile n becomes Despeckle[4 n +
   tile] (0, 4, 19, 29, 8, 1, 9, 28, 23, 13, 2, 14, 33, 28, 18, 3, read on into the class table past index 15).
6. Roads and rivers: none (both passes begin with `ret` in both builds).
7. Slope rock, every vertex: the raw height bytes of the vertex, its east and its south neighbor; al = (v0 - east) &
   0xFF and dl = (south - v0) & 0xFF, each negated in 8 bits when bit 7 is set; s = al when it reads 2 or more as a
   signed byte, else dl likewise, else no draw (a difference of exactly 0x80 reads -128 and draws nothing); x = next &
   0xF; a tile other than 0 and 0x2E becomes rock when x < 4 s.

## 5. The full reload, the autotiler and the planarity pass

sub_C2FF5 (called from the save load 0x7AC15, entering the exterior 0x86EA0 and the travel 0x877E4 and 0x878DD) builds the
aligned 2 x 2 block of the player's pixel P in this order: (s, P), (s ^ 1, P ^ 1), (s ^ 2, P - 1,000 when (s ^ 2) & 2 is 0,
else P + 1,000), (s ^ 3, that ^ 1); then the autotiler and the planarity pass once. The order matters: P1's block entered at
(127, 185) instead of (126, 184) keeps slot 0's heights but only 5,855 of its 16,384 tiles and 5,479 scenery bytes.
[Read, Emulated]

The autotiler (sub_C3EFE), rows and columns 0 to 254: scenery &= 0xFC; s, b, r, d = the classes of the vertex, the one
below, the one to the right and the diagonal; k = 64 d + 16 s + 4 b + r; AutotileRecord[k] (0x153A00) 0xFF leaves the vertex,
0xFE copies the right tile to the diagonal and retries, anything else becomes the tile (record & 0x3F, quarter turn
>> 6) with AutotileFlip[k] as the scenery byte. The planarity pass (sub_C3FCB) sets bit 7 of every height whose quad is
not planar; row 255 reads the scenery map's row 0 (junk flags, never drawn).

## 6. The location pass (sub_88732, sub_8649F, sub_88281)

For slots 0 to 3: a slot whose mark differs from its resident pixel is marked and looked up in the MAPTABLE in memory by a
binary search (key dword +0 & 0xFFFFF; lo = 0, hi = count; equal found; greater hi = mid - 1, else lo = mid + 1; then
entry lo compared once more with no bound check); when found, flattened and re-flagged; found or not, given its scenery pass.
All 62 retail tables are strictly ascending, so every location is found at its own pixel. 148 block-mate searches on 71
arrivals end one past the table and compare a heap dword (Measured, design review WR-02, not independently verified; BMT
takes it to hold no match, approximation A12). The
table is the travel target's region's: the travel code loads it before the pass (0x87750..0x87766, sub_1FF3F stores the
target region at 0x1FF52 and loads its table through 0x1FF84; the pass runs at 0x866D2, the POLITIC lookup only at 0x86715).
[Read by the design review, WR-01 and WR-12; not independently verified]

The flatten (sub_88281): X = dword +4 & 0x1FFFFFF, Z = dword +8 & 0xFFFFFF, n_w and n_h = byte 11's nibbles; v = 1
for a city (byte 7 & 0x3E = 0), else 2. A city starts at column ((X + 0x600) & 0x7FFF) >> 8 and row 128 -
((((n_h << 12) + Z - 0x601) & 0x7FFF) >> 8); any other location at ((X + 0xE00) & 0x7FFF) >> 8 and
128 - (((((n_h - 1) << 12) + Z + 0x1FF) & 0x7FFF) >> 8); width 16 (n_w - v) + 8 and height 16 (n_h - v) + 8,
each clamped to 0x80 - start - 4. Every height of the rectangle becomes floor(border sum / (2 width + 2 height - 4)) + 1 (at
most 127) and every scenery byte 0. Holham: column 14, row 30, 104 x 72, level 44 (680 units). [Read, Emulated]

Measured over the 15,251 locations: MAPTABLE X and Z equal the exterior header's for the 410 cities and are 4,096 less for
the others, whose nibbles are the grid + 2 (a city's: its grid). With the footprint's first row the tile boundary of its
north edge Z_n = Z + 4,096 h, (128 - ((Z_n & 0x7FFF) >> 8)) mod 128 (the header Z's low byte is 1, as in sub_88281's own
rows), a non-city's plateau runs from 2 tiles west and north to 6 east and south of its footprint (14,841, never clamped),
and a city's is inset 6 tiles west and north and 2 east and south (310), 4 on the east or south for the 100 cities 8 blocks
wide or deep (clamped: 53, 44 and 3); 672,708 of the 4,385,024 city footprint cells (15.3%) keep the generated heights.
No blend: the plateau meets the terrain at its edge (Holham: mean step 2.45, at most 8). [Measured]

The scenery pass (sub_C3A60), the slot's vertices in raster order: scenery &= 3; x = draw(0x7F, 100), the next vertex
unless x is below the density (table byte 0); y = draw(0x7F, 100); the next vertex when the height is at or below t0 or at
or above t3 of the threshold set of the LAST record read (on a full reload the fourth pixel built), not the slot's own; else
the first k of 1 to 32 whose table byte at (height & 0xE0) + k is not 0xFF and exceeds y gives scenery |= k << 2.
The pass has no rectangle test: the plateau gets new scenery, and the scenery outside it equals a location-free pass
(Holham 8,896 of 8,896).

## 7. Ground and nature sets, and REGFLAT.BIN (sub_88A68)

c = the climate index (climate - 224, the ocean 223 read as 228). Ground archive = 100 x digit[c] + 2, + 1 in winter, + 2
in rain. Nature archive = REGFLAT.BIN record c's i16 (503, 503, 510, 500, 502, 501, 504, 504, 508), + 1 in winter (rain
never moves it). The nature table is the record's bytes +2 to +130 with the density (+2: 5, 5, 99, 70, 70, 40, 50, 50, 40)
clamped to 50. Winter when the zone weather & 0x7F is 5, or in a winter month (months 0, 1 and 11) for climate classes 1,
3 and 5; else rain when the weather is 4. Both sets hold for the whole resident block: the player's pixel's. [Read,
Emulated: 720 of 720 states in both builds] At the owner's default moment (noon of day 363, clear weather: month 0) Holham
and Daggerfall city (231) draw 303 / 505, the mountain pick (226) 103 / 511, the coast pick (223 read as 228) 403 / 503.

## 8. The arrival of a fast travel, and the city stamp

The travel code sets the player's X and Z from the target's MAPTABLE entry (dword +4 & 0x1FFFFFF and dword +8 &
0xFFFFFF), runs the full reload, clears the marks, then sub_866B4: the location pass with the nature table last copied
(the departure's), then sub_88A68 (the arrival's sets), then the city load, each block through sub_88551; it copies the
final X and Z from another object and sets Y from the height query. [Read; the final point's content Open]

The stamp sub_88551 (RE-31): the slot whose resident pixel is the player's (none: nothing); when (Z0 & 0x7FFF) is 1,
Z0 -= 2 and 240 cells, else 256; row0 = 0x80 - ((Z0 & 0x7FFF) >> 8), col0 = (X0 & 0x7FFF) >> 8; cell i at
(row0 + i / 16, col0 + i % 16): the RMB tile written when it is not 0xFF and its record is below 0x38; the RMB scenery byte
written when it is not 0xFF and its value (s >> 2) is below 33, and the map's byte ANDed with 3 when it is 0xFF. The
autotiler does not run after it. The stamp does not add to the pass's sprites: Holham's 35 blocks write 4,359 tiles and 239
scenery bytes and clear 8,721 in slot 0, which then draws 3,114 sprites instead of 6,320 (Measured, package receipt p01;
not independently verified).

FALL.EXE places a block's own models and flats at the height query of their own position and a sub-block's content at the
height of the sub-block's slot, minus 6 (RE-31). Every such point of every retail location lies on a quad whose four corners
are vertices of the flattened rectangle: 576,711 misc flats, 251,759 misc models and 444,250 sub-block slots (534,043 models
and flats), none in the rectangle's last column or row and none outside it (Measured, package receipt p01; not
independently verified). The query there returns
the level exactly, so a whole block placed at the plateau's level stands where FALL.EXE puts each object.

## 9. Drawing

The ground is a 32 x 32 vertex window around the camera's vertex; a quad whose north-west vertex has bit 7 is two triangles
sharing its north-west and south-east corners, else one polygon. Its texture is the tile at its north-west vertex: record
& 0x3F of the ground archive, the U and V jump tables by tile >> 6 and scenery bits 0 and 1 (RE-31's corner
table). Water is ground record 0 at the water level; there is no other water surface. A vertex whose scenery byte has
1 <= s >> 2 <= 33 draws nature record (s >> 2) - 1, frame 0, bottom-anchored at the vertex; nothing when the nature archive
is 1 or less; at most 512 sprites a frame. [Read]

## 10. The height of a point (sub_14B45B, sub_14C021)

column = (X >> 8) & 0xFF, row = ((Ztop - Z) >> 8) & 0xFF, fx = X & 0xFF, fz = (Ztop - Z) & 0xFF;
y(r, c) = T[H[r, c] & 0x7F] << 8 (T: 128 dwords, 0 to 7,760). When fz - fx > 0 the triangle is (row, col),
(row + 1, col), (row + 1, col + 1), else (row, col), (row + 1, col + 1), (row, col + 1); a Cramer plane in 64-bit products
whose terms keep the low 32 bits of (a >> 8), a truncating division, and the height -((y + 0x80) >> 8), FALL.EXE's
Y (down). Corners are given here in the order (north-west, north-east, south-west, south-east): (0, 4, 4, 0) at (64, 192)
gives -40; (20, 30, 25, 40) at (100, 200) -436 and at (200, 100) -468. [Read, Emulated: 15,000 of 15,000 points]

## 11. What depends on history

The terrain FALL.EXE holds is the product of how the player arrived, so BMT names the arrival it shows (owner decision
O-W2): **S0**, a fresh process, a fast travel into the location's pixel from a pixel of the same climate, the state after
the travel's location pass and city stamp, before any streaming. [Emulated, verifier]

- The arrival pixel decides the build order (section 5): arriving from the west, north or east instead keeps the heights
  (16,384 of 16,384 on land) but changes the tiles (P1 5,030 / 7,693 / 5,870 equal) and nearly every sprite (P1 101 / 108 /
  174 of 6,320 on the same vertex); coastal blocks change heights too (P3 slot 1: 106 cells).
- A fresh load's first pixels read 0xFF or stale memory beside their last column and row and get rock there (P1 100% of the
  last column, 90.6% of the last row, 31.4% inside). The fill does not matter much: 0x00, 0xFF and 0x97 give the same P1
  and P2 picks and differ on 28 of P3's 16,384 tiles. BMT keeps this edge rock (owner call O-W9).
- A later stream clears the flip bits of every resident transition tile (P1 1,913 to 0); a corner streams in two steps.
- The water flatten's wrapped writes land in the neighboring slot or the scenery map and depend on residency and order
  (streaming 156073 sets 104 of P3's cells to 3).
- No stitching or averaging between pixels: each pixel's column 127 meets its neighbor's column 0 in one quad, with a
  systematic step from the data (seams +2.23 against -0.018 inside).
- The pass's nature table is the departure's (section 8): a travel from another climate scatters another table. S0 takes
  the arrival's own.

## 12. Near misses

Each rule above was told apart from its rivals on FALL.EXE's own output (the verifier's and the design's counts; cells or
states that differ from FALL.EXE, unless said otherwise):

| Rule | Near miss | Count |
| --- | --- | --- |
| Generator (3) | the C runtime's rand; seeding with the pixel index; symmetric noise rng % (2 amp + 1) - amp | 42,004..60,444; 41,940..60,592; 47,332..62,545 height cells of the 5 blocks |
| Work grid (4.1) | transposed; rows flipped | 22,315..48,446; 38,156..53,094 height cells |
| Subdivision (4.2) | center as one mean of four; edges computed once; no noise | 10,877..14,314; 41,750..60,639; 47,835..63,579 |
| Copy-out (4.3) | copying 129 rows and columns | 351..385 height cells |
| Base tiles (4.4) | no dither | 51,781..62,487 tiles |
| Water flatten (4.5) | no flatten; the stray write omitted; no despeckle | P3 6,221 heights; E1 22, E2 32 heights; 9,377..13,632 tiles |
| Slope rock (4.7) | no slope rock; 0x80 read as steep | 30,725..61,410 tiles; 11,064 on the 0x05 / 0x85 checkerboard |
| Reload order (5) | order-free | predicts the same block from every arrival pixel (16,384 of 16,384 cells equal); FALL.EXE gives that on no block |
| Autotiler (5) | below and right swapped; the index reversed | 28,884..39,521; 43,869..57,156 tiles |
| Flatten (6) | no + 1; the location's footprint; symmetric margins; the interior mean; the rounded mean | 6,000..15,808, 7,625..15,257 and 13,086..16,263 of 16,384 cells equal over five locations; the last two fail on some location |
| Footprint row (6) | (0x8000 - (Z_n & 0x7FFF)) >> 8, the +1 carried into the subtraction | non-cities (2, 1, 6, 7); 1,171,376 city cells (26.7%) |
| Scenery pass (6) | reseeded with the slot's seed; the band-0 row for every height; the window from the slot's own record | 3,492..40,136 scenery bytes; up to 25,120 (E1); 0 on every retail fresh load, 2,146 on the synthetic S-B |
| Sets (7) | winter for every class in a winter month; rain moving the nature set too; the density unclamped | 660, 618 and 432 states agree of 720 |
| Height query (10) | the other diagonal; bilinear; no rounding; Z counted northward; bit 7 kept | 6,465, 7,061, 9,956, 593 and 2,256 points agree of 15,000 |

A model with these rules equals FALL.EXE on every retail and synthetic state run (section 14's tests pin the states).

## 13. Cross-build and the tables

The 1.0 CD behaves as 1.07 (claim surface-21, CONFIRMED): the module's tables equal 1.07's byte for byte, with no
relocation fixup inside any range (design receipt d05), at the 1.0 addresses given where they moved. BMT restates each
table (`DaggerfallTerrainTables`) and pins it by its SHA-256:

| Table | 1.07 address (1.0 where it moved) | Size | SHA-256 |
| --- | --- | --- | --- |
| T, height units | 0xC29B8 | 128 dwords | `a40ab0c2e1563dbf5a8fbf60f410fa036a05a934f44fafedd942b5f0c5ee8ab7` |
| Base class | 0xC2362 | 64 bytes | `ed84496a4197bf1007cefd3bb45744259e392afcab019cc5a57abbf025f9c521` |
| Despeckle | 0xC2352 | 16 bytes | `72beea9b1e28364a828b0a949641d7d568e19b5722bacb922996f99f869a06e8` |
| Autotile record | 0x153A00 (0x151F00) | 256 bytes | `c43254a2ec79fc8023fe7c118f9f4cea159315e7617b9f67513d539604f88b05` |
| Autotile flip | 0x153B00 (0x152000) | 256 bytes | `af103543c1482030a4cc5d0c3a925c2cb796fd1b3cbe8f136f3d1350c855952f` |
| Month to season | 0x17A288 (0x16A15C) | 12 bytes | `a63875fa657fdbe3c8ac42f938a0d917f3cacf74fa6ff2a295619e123b4ea066` |
| Ground digit | 0x17CA0A | 9 bytes | `2db544deca7136e8856ca74acef14629db9a77518cc4960b56929d3f23666003` |
| Climate class, 223 to 232 | 0x179E53 | 10 bytes | `81ba83e0f7ea10c84ee4c581ef274a6d5a0854651e27ea9731fb4b858ab38107` |
| Control offsets | 0xC2918 and 0xC2968 | 5 dwords each | 0, 32, 64, 96, 128 |

The digit and class tables are `DaggerfallTextureVariants`' (the RMB package's restatement); the threshold block is
WOODS.WLD's (section 1). The streaming bounds sub_C2E05 tests (17 and 111, 0xC28AB and 0xC28AF) are recorded and unused.

## 14. In BMT

- Readers and rules (`Core/Formats/Daggerfall`): `DaggerfallWoodsFile.ReadRecord`, `.ThresholdSet` (at u32[0] + 0x90),
  `DaggerfallRegFlatFile`, `DaggerfallTerrainTables` (section 13), `DaggerfallTerrainRandom`, `DaggerfallTerrainMaps` (the
  flat memory), `DaggerfallTerrainBuilder` (sections 4 and 5), `DaggerfallTerrainLocations` (section 6 and the stamp),
  `DaggerfallTerrainArrival` (the arrival state S0, section 11) and `DaggerfallTerrainQuery` (section 10).
- Documents (`Core/Modeling/Scene/Daggerfall`): `DaggerfallWildernessGround`, the 255 x 255 quads of map rows and columns 0
  to 254, each from the tile at its north-west vertex with RE-31's corner UVs, split on the north-west / south-east diagonal,
  in `scene.terrain`; `DaggerfallWildernessScenery`, 16 chunk documents of 64 x 64 vertices whose flats are built straight
  into the chunk (one node a sprite, frame 0, bottom-anchored), so the world composition charges a flat one row, not four;
  an RMB block read objects only (no ground, no scenery: the terrain carries both, stamped by sub_88551).
- The world viewer (`Core/Worlds/Daggerfall`) lists one entry per location (owner decision O-W3 S1),
  `daggerfall/location/R/I/wilderness`, after its exterior and dungeon, its detail naming the location and the resident
  block: the arrival state S0 of the location's block with the target region's table, at the default moment (noon of day
  363, clear weather; the moment's sets, winter for classes 1, 3 and 5: owner decisions O1 and O-W4 M1). The 3D scene places
  the ground, the 16 chunks and the town's resolved blocks objects only at the plateau's level (owner decision O-W5),
  declares FALL.EXE's sky as an exterior of the same climate does, opens at the exterior's start (else the arrival pixel's
  center) with the feet on the height query and the eye 64 block units above, and walks on the height query
  (`DaggerfallTerrainCollision` over `scene.terrain`, the town's models walked by the presenter's own collision). The 2D map
  is the top view of the 3D scene (64 pixels a tile) plus the diagnostic heights (hidden), the four pixels, the plateaus and
  the locations in the block. The exterior entries stay as they were (owner decision O-W6), their block keys now carrying
  the moment's variant (`-winter` for classes 1, 3 and 5).
- Keys: the ground `daggerfall/wilderness/R/I/<column>,<row>/<climate>-<variant>/ground`, the chunks `.../scenery/0` to
  `.../scenery/15`, a block read objects only `daggerfall/rmb/<climate>-<variant>/objects/<NAME>.RMB`; a source that has
  evicted the level rebuilds it from the key.
- Stated approximations: A1 the scenario S0 (fresh memory Assumed); A2 everything resident drawn (FALL.EXE draws a window and
  512 sprites); A3 no streaming; A4 the blocks at the plateau's level (exact on retail, section 8); A5 the ground lit with flat
  normals; A6 textures through ART_PAL.COL; A7 row and column 255's quads not drawn; A8 the top view at 64 pixels a tile; A9 a
  despeckle index of 80 or more left as it is; A10 the arrival pixel alone, not the sub-pixel point; A11 a rectangle with no
  positive side not flattened; A12 a search past the table taken as no match; A13 without a plateau (no retail location)
  each block at the terrain's height under its center.
- Tests: the synthetic fixture `synthetic-v1` (its WOODS.WLD, REGFLAT.BIN and MAPTABLE written by the test, their SHA-256
  checked) against FALL.EXE's own values for two arrivals; the Bucket-B pins of the golden table's 16 retail map rows and 36
  height queries, the MAPTABLE search, the files, the footprints (section 6), the quad census (section 8), Holham's stamped
  arrival and the composition of Daggerfall city and Holham under the composer's row budget.

## 15. Not established

The final arrival point after a travel and whether the next frame streams a neighbor; sub_86560, the "inside the location"
test before the city load; the save-load and dungeon-exit paths' first scenery pass; a new game's first table; the
renderer's lighting of the ground; any runtime observation of a wilderness (a DOSBox-X capture of the four maps after a fast
travel to Holham would observe the arrival state); the junk planarity flags, the cross-slot water writes and the unflattened
border locations, never observed in play; the static walk's only path from sub_4A6B5 (location types 4, 7, 10 and 12) to the
generator needs environment 3, which an arrival does not set (Inferred: not taken); the two blocks that hold two locations
(the block mate's city is flattened but neither stamped nor loaded on arrival at the other, as read; never observed); the
location-free land (81,380 aligned blocks hold a land control point, 66,134 of them no location; not listed).
