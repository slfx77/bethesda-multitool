# Bink 2 movies (KB2g, KB2j, KB2n)

Written December 16, 2026, in our own words from our own reading of the decoder library the games ship
(`bink2w64.dll` of Fallout 76, SHA-256 `fea5c006...`) and from measurements on the movies. Every rule below was run in a
prototype and compared with the pictures the library itself produces, plane by plane and byte by byte. No FFmpeg,
libav or other third-party Bink code was consulted. `src/BethesdaMultitool/Core/Formats/Bink2` was written from this
text alone, by an author who did not see the library's code; its 90,552 pictures of 78 movies equal the library's.

Games and movies: `docs/formats/reference/media-video.md`. The number tables this text names (`dcScale`, `scan`, the
three matrices, the run and vector codes) are in `Bink2Tables.cs`.

Conventions: all integers are little-endian. `>>` on a signed value is an arithmetic shift (floor). `clamp(v, a, b)`
limits v to a..b. `med(a, b, c)` is the middle value of three. A block is 8 x 8 samples, a square 16 x 16 luma samples,
a macroblock (MB) 32 x 32 luma samples and 16 x 16 samples of each chroma plane. Positions are written (row, column).

## 1. Container

| Offset | Type | Meaning |
| --- | --- | --- |
| 0 | 4 bytes | `KB2g`, `KB2j` or `KB2n` (the only versions measured; refuse others by name) |
| 4 | u32 | file length - 8 |
| 8 | u32 | frame count n |
| 12 | u32 | size in bytes of the largest frame, its sound packets included |
| 16 | u32 | frame count again |
| 20, 24 | u32 | width, height in pixels |
| 28, 32 | u32 | frames per second: dividend, divisor |
| 36 | u32 | header flags |
| 40 | u32 | number of sound tracks t |
| 44 | u32 | `KB2j` and `KB2n` ONLY: one more word, meaning unknown, not needed |

Then, at offset 44 (`KB2g`) or 48 (`KB2j`, `KB2n`), three arrays of t words each, as in Bink 1: the largest decoded
size of each track, its descriptor (bits 0 to 15 sample rate, bit 29 set = stereo, bit 28 set = the transform coding),
its id. Then n + 1 frame offsets: bit 0 of an entry marks a key frame, the rest (`entry & ~1`) is the frame's offset
from the start of the file. Entry 0 points to the byte right after the table, entries rise strictly, and entry n is the
file length. Frame 0 is always a key frame. All of this holds on 78 of 78 movies and makes a strict probe.

A frame is, for each sound track in order, `u32 size` and `size` bytes of sound, and then the picture, up to the next
frame's offset.

Header flags: bits 0 and 1 choose the slice count (section 3); `0x10` = full-range color (section 14); `0x20000` =
grayscale (the library's plane loop leaves out both chroma planes); `0x40000` = the sound tracks use another coding (all
24 `KB2n` movies set it, no other movie does; it changes nothing in the pictures); `0x100000` = an alpha plane. No
measured movie is grayscale or has an alpha plane: refuse both flags by name, do not guess. The header words seen:
`KB2g` 10; `KB2j` 10 and 12; `KB2n` 40012 (hexadecimal). The library keeps only bits 0, 1, 4, 17, 18 and 20 of the word
(and bit 2, not seen); other bits are without effect.

## 2. Planes

Three planes: Y at full size, then Cr, then Cb at half size in both directions (in THIS order in the stream).

- `W` = width rounded up to a multiple of 32, `H` = height rounded up to a multiple of 32: the decoded area, W/32 by
  H/32 macroblocks.
- `LH` = height rounded up to a multiple of 16. When `LH < H` the last MB row is a **half row**: only its upper 16 luma
  lines (8 chroma lines) belong to the picture. Its lower half is still decoded, because later blocks are predicted
  from it, but nothing there is shown, smoothed, or used by the next picture.

A picture is predicted from the previous picture AFTER smoothing (section 13). Within a picture, all predictions use
the picture being decoded BEFORE smoothing. Smoothing runs over the whole picture once all slices are decoded.

## 3. Picture header and slices

Word 0 is the picture flags:

| Bits | Meaning |
| --- | --- |
| 0 to 7 | threshold: T = value x 8 (section 13.1) |
| `0x2000` | always set in the measured movies; refuse a picture without it |
| `0x4000` | no smoothing of vertical edges |
| `0x8000` | no smoothing of horizontal edges |
| `0x10000` | skip masks are present (section 13.4) |
| `0x20000` | second form of the vector limit (section 10) |
| `0x40000` | residue: wide DC range and no smoothing inside the residue; patterns: one bit less when zero (section 7) |
| `0x80000` | constant alpha: refuse |

Flag words seen: `KB2g` 2018, 20ff, e000, e018; `KB2j` 6e000, 6e018, 72018, 720ff, 76018, 7a018; `KB2n` those and
6e0ff, 7a0ff (hexadecimal).

The picture is cut in horizontal slices, each with its own bit stream and no prediction across a slice border:

- `KB2g`: one slice when H < 128, else two; the first ends at line `(H / 2) & ~31`, the second at H.
- `KB2j`, `KB2n`: one slice when H < 128, else N = 2, 3, 4 or 8 for header flag bits 0 and 1 = 0, 1, 2, 3. Ends:
  `cur = 0; for k = N down to 2: cur += ((k * 32 - 1 + H - cur) / k) & ~31; end = cur`; the last slice ends at H.

Words 1 to N-1 hold the byte offsets (from the start of the picture) of slices 1 to N-1. Slice 0 starts at byte 8 when
N < 3, else at byte `4 * N`. The slices are independent until smoothing, so they can be decoded in parallel. A slice's
bit stream, rounded up to a multiple of 4 bytes, ends exactly where the next slice (or the picture) ends: a strong
check that the decoder is still in step.

## 4. Bits

Each slice is a stream of bits, least significant bit of each byte first (equal to reading little-endian words from
bit 0 up). `bits(k)` reads k bits, first bit read = lowest bit. Codes written as strings ("01") are in reading order.
`ones(m)`: count 1 bits until a 0 bit, at most m; the 0 bit after fewer than m ones is consumed. **After m ones
(m is 11 everywhere) one more bit is also consumed**: the code length is always count + 1.

## 5. Slice, row and macroblock

If the picture flags have `0x10000`, slice 0 begins with the skip masks (section 13.4). Then the slice's MB rows from
top to bottom, each from left to right.

State that starts new at every MB row: the six patterns of section 7 (all 0) and the kind list `[2, 3, 1, 0]`.

Each MB keeps two quantizers, qI (intra) and qR (residue). Both start from a prediction, per quantizer:
first MB of a slice: 16; else in the slice's first row: the left MB's value; else in column 0: the MB above; else
`med(left, above, above-left)`. An MB that does not read a quantizer keeps the predicted value and passes it on.

In a key frame every MB has kind 0. In other frames the kind is read first: "1" = list entry 0, "01" = entry 1,
"000" = entry 2, "001" = entry 3. After use, an entry i > 0 is exchanged with entry i - 1.

| Kind | Contents, in stream order |
| --- | --- |
| 0 intra | qI difference; luma (section 9); Cr; Cb |
| 1 copy | nothing: the MB of the previous picture at the same place |
| 2 motion | vectors (section 10); the predicted samples are the result |
| 3 motion and residue | vectors; qR difference; luma pattern, luma residue; one bit: if 1, Cr pattern and residue, then Cb pattern and residue; if 0, both chroma residue patterns become 0 |

Vectors of an MB without vectors: kind 1 stores zero vectors (all four). Kind 0 in a non-key frame stores the
PREDICTED vectors: the four-vector rule of section 10 with all differences 0, nothing read. In key frames they are 0.

Copy in a half row (section 2): the lower half of the MB is not copied. It is filled with the upper half again (luma
lines 16 to 31 = lines 0 to 15; chroma lines 8 to 15 = lines 0 to 7). This matters: the next MB's predictions read it.

## 6. Quantizer difference

Count zero bits z, stopping at the first 1 bit, at most 4:

- z = 0, 1, 2: magnitude z (z + 1 bits with the 1);
- z = 3: the 1 bit, then magnitude = 3 + bits(1);
- z = 4 (no 1 bit is consumed): magnitude = 5 + bits(5).

If the magnitude is not 0, one sign bit: 1 = negative. New value = (prediction + difference) & 255. Valid quantizers are
0 to 36; fail on others.

## 7. Patterns

A pattern says which blocks have coefficients beyond the DC: 16 bits for luma, 4 bits for a chroma plane. Each of six
uses (intra Y, Cr, Cb; residue Y, Cr, Cb) remembers its last pattern in the row as prediction. A pattern has a second
part, the flag "second table" (section 8.2).

**Luma.** c = number of set bits of the previous 16-bit pattern. base = 0 when c < 8, else 0xFFFF; m = c when c < 8,
else 16 - c. Read one bit: 1 = difference 0. Else, when m < 4: four times (for bits 0-3, 4-7, 8-11, 12-15) one bit: 1 =
four zero bits, 0 = bits(4); when m >= 4: bits(16). Pattern = base xor difference. Then the flag: when the picture
flags have `0x40000` and the pattern is 0, the flag is 0 without reading; else one bit. BUT the flag counts as set only
when the pattern is not 0 (a zero pattern with the bit 1 behaves as flag 0).

**Chroma.** Read one bit. 1: pattern = 15 when the previous pattern has at least two set bits, else 0, and the flag
stays the previous one. 0: pattern = bits(4), then one bit: the flag, again counted only when the pattern is not 0. The
previous pattern and flag here are the stored ones (for a pattern 0 the stored flag is 0).

Stored for the next MB: pattern and flag as above.

## 8. Coefficients

### 8.1 DC differences

For the n blocks of a plane (16 luma, 4 chroma) in block order: one bit; 0 = all n differences are 0. Else for each
block: k = ones(11). v = k for k <= 3; for k > 3, `v = (1 << (k - 3)) + 2 + bits(k - 3)`. If v is not 0, a sign bit
(1 = negative) follows. The magnitude is `(v * D[max(8, q)] + 512) >> 10` with D = `dcScale` and q
the MB's quantizer.

### 8.2 AC coefficients

Blocks come in groups of four; block i of the plane uses pattern bit i. A block with its bit clear reads nothing. For a
block with its bit set: position p = 1, then repeat:

1. Read a run code (first table, or second table when the pattern's flag is set).
   - codes 0 to 10: skip that many positions (p += code);
   - code 11: p += bits(6);
   - code 12: end of block;
   - code 13: skip nothing, and the next SEVEN coefficients follow each other with no run code between them.
   If p > 63 the block ends.
2. Read a coefficient: k = ones(11); magnitude = k + 1 for k <= 2; for k > 2, `(1 << (k - 2)) + 2 + bits(k - 2)`; then a
   sign bit (1 = negative).
3. Store it at index z = scan[p]; p += 1; if p is 64 the block ends at once. After code 13 repeat step 2 until seven
   coefficients are read.

Value stored: `(((level * matrix[q & 3][z]) << (q >> 2)) + 64) >> 7`. The matrix is `matrixIntraLuma` for intra luma,
`matrixIntraChroma` for intra chroma, `matrixResidue` for all residue. Run codes of both tables: see `runCodes1`,
`runCodes2` (bits in reading order).

### 8.3 Index and DC

Index z holds horizontal frequency `z >> 3` and vertical frequency `z & 7`. Index 0 is `(dc + 4) * 8` with dc the
block's predicted-and-corrected average (sections 9 and 11). All values are 16-bit signed with wraparound.

### 8.4 State word

Every block leaves a state: its dc, an intra mark, and its class by the number of coefficients READ in step 2:
0 coefficients = class 3, 1 to 3 = class 2, 4 to 7 = class 1, 8 or more = class 0. Blocks of kinds 1, 2 and 3 leave
"not intra, class 0" in the picture's state (the residue's own classes are used only inside section 12).

### 8.5 Block order

Luma blocks in an MB, as (row, column): (0,0) (0,1) (1,0) (1,1), (0,2) (0,3) (1,2) (1,3), (2,0) (2,1) (3,0) (3,1),
(2,2) (2,3) (3,2) (3,3). Chroma: (0,0) (0,1) (1,0) (1,1).

## 9. Intra blocks

Per plane, in this order: pattern (section 7), DC differences (8.1), then the DC prediction and AC coefficients (8.2),
then the transform (section 11.2). Result = clamp(transform output, 0, 255).

### 9.1 DC prediction (also used by residue)

g(row, column) is the dc of a block, limited to lo..hi after adding the difference: intra lo = 0, hi = 2047.
Blocks are predicted in block order from neighbors a (above), l (left), c (above-left). A neighbor inside the MB is the
g
just decoded. Outside it: the left MB is missing in column 0, the MB above in the slice's first row, the MB above-left
when either is. (The above-left neighbor of a block in column 0 and block row 1 or more is in the LEFT MB; that of a
block in block row 0 and column 1 or more is in the MB ABOVE.) When l and a both exist, c exists.

- l and a exist: `p = clamp(l + a - c, min(l, a, c), max(l, a, c))`.
- only l exists (the MB's top block row in the slice's first row): odd columns: p = l. Even columns: p = between(f, g2)
  where f is the block to the left and g2 the block below that one (column 0: the left MB's right column, rows 0 and 1).
- only a exists (column 0 of the picture): block row 0: p = between(f, g2) with f = the block above and g2 the block to
  the right of that one (the above MB's bottom row, columns 0 and 1). Block rows 1 and up: the same with
  f = g(row - 1, 0), g2 = g(row - 1, 1).
- neither: intra p = 1024, residue p = 0.

`between(f, g2) = clamp(2 f - g2, min(f, g2), max(f, g2))`.

### 9.2 Values of neighbors in other MBs

- An intra neighbor block: its dc.
- Any other neighbor block (copy, motion, with or without residue): its average from the samples of the current picture
  before smoothing: take its 8 x 8 samples, halve the rows three times, each time `(upper + lower + 1) >> 1` of adjacent
  rows (8 rows to 4 to 2 to 1), then ADD the 8 remaining values (so the average times 8).

Rows below the picture in a half row take part like others, with the contents section 5 gives them.

## 10. Vectors

One bit: 1 = one vector for the whole MB, 0 = four, for the squares (0,0) (0,1) (1,0) (1,1). First all x differences
(one or four), then all y differences. A difference, by its leading zero bits t:

- t = 0 to 3: the code of `vectorCodes` (values -7 to 7);
- t = 4 to 15: the t zero bits and a 1 bit, then u = bits(t) + (1 << t) - 1; value = (u >> 1) xor -(u & 1);
- 16 zero bits (no 1 bit follows): u = bits(16) + 65535, the same mapping.

Prediction, for x and y apart. L0..L3 = the left MB's four vectors, A0..A3 = the MB above, C3 = the last vector of the
MB above-left; left is missing in column 0, above in the slice's first row. d0..d3 = the differences (one vector: d0).

- v0: both: med(A2, L1, C3) + d0; only above: med(A0, A2, A3) + d0; only left: med(L0, L1, L3) + d0; none: d0.
- One vector: v0 = v1 = v2 = v3. Four:
  - above exists: v1 = med(A2, v0, A3) + d1; v2 = (left exists ? med(L1, v0, L3) : med(v0, v1, A2)) + d2;
  - only left: FIRST v2 = med(L1, v0, L3) + d2, then v1 = med(v0, v2, L1) + d1;
  - none: v1 = v0 + d1, v2 = v0 + d2;
  - v3 = med(v0, v1, v2) + d3.

The stored vectors are these values, not the limited positions below.

### 10.1 Motion compensation

Units: half luma samples; the same number is in quarter chroma samples. For square (r, c) of the MB at (y, x):
`px = vx + 2 * (32 x + 16 c)`, `py = vy + 2 * (32 y + 16 r)`. Limit each, with size = 2 W for px and 2 LH for py, and
h = the position's lowest bit; far = size - (h ? 42 : 32):

- picture flag `0x20000` set: lo = h ? 5 : 0. If lo <= p <= lo + far: unchanged. Else p = lo when p < lo, else
  lo + far. (Compare as signed numbers.)
- not set: lo = h ? 4 : 0. If lo <= p <= lo + far: unchanged. Else p = lo when 0 <= p < lo, else far. **A negative
  position goes to far** (the library compares unsigned).

Both forms are applied as written, even where they look odd; the half bit can change with the limit.

Luma, 16 x 16 samples at (py >> 1, px >> 1) of the previous picture. With samples a..f at offsets -2..+3 around the
position: `six(a..f) = (((19 (c + d)) >> 1) + ((a + f) >> 1) - 2 (b + e) + 8) >> 4`. Half x: filter horizontally. Half
y:
vertically. Both: horizontally first, over 5 more lines, keeping the unlimited results, then vertically. Then
clamp(0, 255).

Chroma, 8 x 8 samples at (py >> 2, px >> 2) with fx = px & 3, fy = py & 3:
`((4 - fx)(4 - fy) s00 + fx (4 - fy) s01 + (4 - fx) fy s10 + fx fy s11 + 8) >> 4`.

## 11. Transform

### 11.1 One pass over eight values r0..r7 (16-bit signed, wraparound)

    s = r3 + r5;  d = r3 - r5;  A = r7 + d;  B = d - r7;  C = s + r1;  D = r1 - s
    e0 = r0 + r4;  e1 = r0 - r4;  f0 = r2 + (r2 >> 2) + (r6 >> 1);  f1 = (r2 >> 1) - (r6 + (r6 >> 2))
    g0 = e0 + f0;  g3 = e0 - f0;  g1 = e1 + f1;  g2 = e1 - f1
    h0 = C + (C >> 2) - (C >> 4) + (A >> 2)
    h3 = (C >> 2) - (A + (A >> 2) - (A >> 4))
    h1 = B - (B >> 2) - (B >> 4) + D
    h2 = D - (D >> 2) - (D >> 4) - B
    output 0..7 = g0+h0, g1+h1, g2+h2, g3+h3, g3-h3, g2-h2, g1-h1, g0-h0

### 11.2 A block

First pass over the horizontal frequencies, for each vertical frequency v: input r_k = coefficient (8 k + v), output =
columns 0 to 7. Second pass over the vertical frequencies, for each column: output = rows 0 to 7. Each result `>> 6`.

## 12. Residue

A residue plane is n x n blocks (n = 4 luma, 2 chroma) with quantizer qR:

1. DC differences (8.1) and prediction (9.1) WITHOUT any neighbor outside the MB (first block p = 0), lo = -hi, hi =
2047
   when the picture flags have `0x40000`, else 1023. Then the AC coefficients (8.2) and the transform (section 11).
   The results are signed and not limited.
2. When `0x40000` is clear, the residue smooths its own inner edges, in the n x n blocks only: first the vertical edges
   (unless `0x4000`), then, on that result, the horizontal edges (unless `0x8000`). For neighbors with classes a (left
   or
   upper) and b, and dc values da, db: skip the edge when both classes are 0, and when both are 3 and |da - db| <= 32.
   Else, with p1 p0 | q0 q1 the samples across the edge, d = q0 - p0, D3 = (d + 4) >> 3, D2 = (d + 2) >> 2:
   p1 += D3 when a >= 2; p0 += D2 when a >= 1; q0 -= D2 when b >= 1; q1 -= D3 when b >= 2. (16-bit, not limited.)
3. Sample = clamp(prediction + residue, 0, 255).

A pattern of 0 with no DC differences gives dc 0 everywhere; note `(0 + 4) * 8` still passes the transform and gives 0.

## 13. Smoothing

Over the whole decoded picture, plane by plane, in this order: redraw, vertical edges, horizontal edges. Only lines
above
LH (chroma LH / 2) are changed. The result is the picture shown and the reference of the next one. The redraw uses only
states, so its blocks do not depend on each other; each edge pass reads the result of the pass before it, and the edges
of one pass do not touch each other's samples.

### 13.1 Redraw of flat intra blocks

For every intra block of class 3 (no AC coefficient). T = (picture flags & 255) * 8, o = its own dc. A neighbor block n
COUNTS when it is itself an intra block of class 3 and |dc(n) - o| < T. Blocks outside the picture at the left and right
do not count. Above the first block row stands a copy of the first row, and below the LAST DECODED block row (of H, not
LH) a copy of that one: a state below the visible picture in a half row does count.

left, right, above, below = the neighbor's dc if it counts, else o. Corners: above-left and below-left = the corner's dc
if it counts, else `left`; above-right and below-right likewise, else `right`.

`spread(P, Q)` gives eight values from two differences: with w = 0x6800, 0x4800, 0x3000, 0x1C00 and s = none, 7, 5, 4,
value i (i = 0..3) = `((P * w_i) >> 16) + (Q >> s_i)` (no second term for i = 0), and value 7 - i is the same with P and
Q
exchanged.

    line(m, L, R)[x] = m + 4 + spread(L - m, R - m)[x]          x = 0..7
    up = line(above, above-left, above-right);  mid = line(o, left, right);  down = line(below, below-left, below-right)
    sample(y, x) = clamp((mid[x] + spread(up[x] - mid[x], down[x] - mid[x])[y]) >> 3, 0, 255)

### 13.2 Edges between blocks

Unless `0x4000` (vertical edges) or `0x8000` (horizontal edges), for every edge between two adjacent 8 x 8 blocks of a
plane, with a = the left or upper block and b = the other:

- At least one of both is intra: use both classes (a block that is not intra has class 0). Skip when both are 0 or both
  are 3.
- Neither is intra: only edges on the 16-sample luma grid (every edge of a chroma plane), and only when the vectors of
  the
  two squares differ by more than 1 in x or in y. Then both count as class 2. (Squares inside one MB are compared too.)
- The skip mask, when present, can switch the edge off (13.4).

Filter, for each of the 8 sample rows across the edge, the same as in section 12 step 2 but limited to 0..255:
d = q0 - p0, D3 = (d + 4) >> 3, D2 = (d + 2) >> 2; p1 += D3 if a >= 2; p0 += D2 if a >= 1; q0 -= D2 if b >= 1;
q1 -= D3 if b >= 2.

### 13.3 In a half row

Edges at line LH and below (chroma LH / 2) are not smoothed.

### 13.4 Skip masks

With picture flag `0x10000`, slice 0 starts with up to two masks: first the ROW mask, LH / 8 - 1 bits, unless `0x8000`;
then the COLUMN mask, W / 8 - 1 bits, unless `0x4000`. Bit j (counted from 1) belongs to the luma edge at sample 8 j; a
chroma edge at chroma sample 8 j uses bit 2 j. A set bit means: do not smooth this edge, over the whole width or height
of the picture.

Reading `count` bits: one bit first. 0: the bits follow plainly. 1: runs, with `left` = bits still to come, `cur` = 0
and
`after` = none, until left is 0:

- bit 0, plain group: cur = (after == flipped) ? not cur : bits(1); then n = min(left - 1, 4) plain bits; the group is
  cur and those n bits. after = plain.
- bit 1, run: k = 2 when left < 4, 4 when left < 16, else 5. If after == flipped: cur = not cur, length = k + 1; else
  cur = bits(1), length = k + 2. length = min(length, left). If bits remain after that length: e = bits(k), length += e,
  left shrinks by the whole length, and after = (e == (1 << k) - 1) ? none : flipped. The run is `length` times cur.
  When
  nothing remains the mask ends. An e larger than the bits that remain is an error.

`flipped` means the next group starts with the opposite bit without reading it. A plain group sets after = plain, which
behaves as none.

## 14. Color

Oblivion Remastered's program picks one of two matrices for a Bink 2 movie by HEADER flag `0x10`; all 78 movies set it.

- set: full range. R = Y + 1.402 (Cr - 128); G = Y - 0.71414 (Cr - 128) - 0.34414 (Cb - 128); B = Y + 1.772 (Cb - 128).
- clear: limited range BT.601 (1.164124 (Y - 16), 1.595795, -0.813477, -0.391449, 2.017822). No movie to test it with.

The library's own copy to BGRA uses the same full-range matrix and repeats each chroma sample over 2 x 2 pixels
(measured
by a least-squares fit on flat chroma: 1.0000, 1.4035, -0.7152, -0.3459, 1.7672, largest error 1.2). Measured luma runs
over 0 to 255, with 0 the commonest value in dark movies, so limited-range expansion would be wrong. Alpha is 255.

## 15. Not measured

No measured movie holds these, so a reader should refuse them by name: an alpha plane, constant alpha, grayscale, a
picture without `0x2000`, and other version letters.

Measured: 78 movies (15 `KB2g`, 39 `KB2j`, 24 `KB2n`), 1280 x 720 to 3840 x 2160.
