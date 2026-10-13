# Daggerfall exterior (RMB) block names and city layout, read from FALL.EXE (RE-30, 2026-10-08)

Status: **read, emulated, measured, independently verified.** RE-30's investigator read the namer and the city loader
from FALL.EXE 1.07 and the 1.0 CD, emulated the shipped namer on every retail slot in both builds, and measured the
rule and the layout against MAPS.BSA and BLOCKS.BSA; an independent verifier rebuilt the loader, the readers, the rule and
the emulation harness on its own and confirmed every substantive claim. Where the two reports differ, the verifier's
correction is recorded here (section 5).

Receipts:

- Investigator: `TestOutput/fall-exe-rmb-names-re-20261008/REPORT.md` (scripts, receipts and listings beside it;
  `receipts/all_files.sha256`, inputs in `receipts/inputs.sha256`).
- Verifier: `TestOutput/fall-exe-rmb-names-re-20261008-verify/REPORT.md` (own loader `myle.py`, own readers `mydf.py`,
  own rule, own unicorn harness with a flat GDT; key receipts `v05_census.json`, `v07_emulate_*_all.json`,
  `v08_layout.json`, `v10_direction.json`).
- BMT wiring census (independent of both, no BMT code): `TestOutput/daggerfall-exterior-wiring-20261008/receipts/exterior_census.json`.

Inputs: FALL.EXE 1.07 `0c89487d...1bea`, 1.0 `ee37d9e5...2b53`; MAPS.BSA `32741901...5a86`; BLOCKS.BSA
`e6b81659...0557`. Addresses are 1.07 unless marked 1.0.

## 1. The naming rule

One function names every exterior block: `rmb_build_name` (1.07 0x1E614..0x1E7A7, 1.0 0x1E3D0..0x1E563). It patches four
characters of a 13-byte template `XXXX????.RMB` chosen by the block index from a 45-row table (1.07 0x18437F, 1.0
0x17425B, identical bytes).

Per slot `s` of a location's 416-byte exterior data `ext`: `BI = ext[49 + s]`, `BN = ext[113 + s]`, `BC = ext[177 + s]`,
and the location's letter `L = ext[46]` (in memory `dat_1968BA`, written only by the 412-byte exterior read).

```
name = PREFIX[BI] + c5 + c6 + c7 + c8 + ".RMB"
c5 = (BC & 0x10) ? L : 'A'                              0x1E633..0x1E65A
c6 = "ALMS"[(BC >> 5) & 3]   (bit 7 dropped)            0x1E65C..0x1E679, table 0x179E10
BI 13 or 14 (both TEMP): c7 = 'A' + (BC & 0xF), c8 = first digit of BN
otherwise: BN < 10 -> c7 = '0', c8 = the digit; else the first two digits of BN   (itoa, 0x1E67F..0x1E719)
```

| Index | Prefix | Index | Prefix | Index | Prefix |
|---|---|---|---|---|---|
| 0 | TVRN | 15 | PALA | 30 | KFLA |
| 1 | GENR | 16 | FARM | 31 | KHOR |
| 2 | RESI | 17 | DUNG | 32 | KROS |
| 3 | WEAP | 18 | CAST | 33 | KWHE |
| 4 | ARMR | 19 | MANR | 34 | KSCA |
| 5 | ALCH | 20 | SHRI | 35 | KHAW |
| 6 | BANK | 21 | RUIN | 36 | MAGE |
| 7 | BOOK | 22 | SHCK | 37 | THIE |
| 8 | CLOT | 23 | GRVE | 38 | DARK |
| 9 | FURN | 24 | FILL | 39 | FIGH |
| 10 | GEMS | 25 | KRAV | 40 | CUST |
| 11 | LIBR | 26 | KDRA | 41 | WALL |
| 12 | PAWN | 27 | KOWL | 42 | MARK |
| 13 | TEMP | 28 | KMOO | 43 | SHIP |
| 14 | TEMP | 29 | KCAN | 44 | WITC |

The game does not bound the index (retail uses 0..44). A number of 100 or more would keep its first two of three digits
(retail's largest is 56). No tavern, region or city special case exists; 13/14 is the only one.

**Lookup.** `bsa_find(BLOCKS, name, 8)` (0x1E774..0x1E799; strnicmp 0xA0E82): A to Z folded to lower case on both
sides, at most 8 characters, the FIRST match in directory order; a miss is fatal ("File %s not found in %s"). The only
8-character collisions in retail BLOCKS.BSA are its 187 RDB/RDI pairs, so on retail the 8-character and the full-name
lookups agree on every slot.

**The letter.** `ext[46]` holds A to J on retail. It is a stored climate letter, not a live lookup: it equals
`'A' + (CLIMATE.PAK - 223)` under the game's own climate lookup on 15,157 of 15,251 locations (verifier). The 5th
character takes it only on the 3,210 bit-4 slots, which occur only in locations whose letter is A, B or G.

## 2. Measured

- 45,425 of 45,425 retail slots resolve, in all 15,251 locations, 0 failures (both reports; BMT's census reproduces it).
- The emulated shipped namer writes the same name as the rule on 45,425 of 45,425 slots in 1.07 and in 1.0; name-list
  digest `cbe2bb81...a070` (SHA-256 of every slot's name plus a line feed, region, location, slot order), reproduced by
  the verifier and by BMT's census. The verifier ran through `sprintf` and the real `bsa_find` and got the same entry
  index on every slot.
- Bit-4 slots 3,210; temple slots 2,917; 657 of the 920 RMBs referenced.
- Near misses (all 45,425 slots): a fixed 5th letter 'A' resolves 45,312; byte +46 always 3,377 (0 hits where it
  differs); the climate letter at the pixel, bit-4 gated, 45,092 through the game's own lookup (0 hits on its 333
  disagreeing slots); a size index `(BC >> 4) & 3` 37,344; bit 7 kept 45,414; a one-TEMP table 28,519; no temple case
  45,395. Three readings tie on every retail slot and are settled only by the code: temple 7th 'A' + (BC & 7), temple 8th
  fixed '0', digits `BN % 100` as `%02d`.

## 3. Layout

Read from the city entry `sub_86b0b` and `load_city_blocks` (0x1EC32; 1.0 0x1E9BF), confirmed by the verifier with its
own direction controls.

- **Grid**: width = the record header's byte 103, height = byte 104 (copied into the location object at +0x20/+0x21;
  loops 0x1ECE1/0x1ED07), NOT the exterior data's +40/+41. They differ only on two taverns (36:61 The Unfortunate
  Porcupine Hostel, 37:270 The Feather and Barbarian Tavern): header width 0, so the game loads no block there although
  `ext[40]` says 1. Slot = row x width + column, rows the outer loop (0x1ED5C..0x1ED70).
- **Origin**: X = header int32 +7, Z = header int32 +15 (BMT's `WorldX`/`WorldY`), used as stored. Block (row, column)
  covers `[X + 4096 col, X + 4096 (col + 1)] x [Z + 4096 row, Z + 4096 (row + 1)]`; its placement origin is
  `(X0, Z0) = (X + 4096 col, Z + 4096 (row + 1))` (0x1ED26..0x1ED4F), the north-west corner; a sub-block sits at
  `(X0 + slot.x, Z0 - slot.z)` (sub_1E854, RE-26).
- **Direction**: +Z north, +X east (up and right on the game's own map images), so slot 0 is the south-west block. The
  verifier: `X >> 15` is the longitude pixel and `Z >> 15` the latitude pixel on 15,251 of 15,251 locations (both mirrors
  0); block-edge continuity of the ground tiles and automaps favors the read layout on both axes.
- **Automap**: block (row, column)'s 64 x 64 automap goes into composed cell row `h - 1 - row`
  (`sub_888c2(col, h-1-row)`), automap row 0 at the top (north) of its cell.
- **Ground**: the 16 x 16 tiles and scenery are stamped into the map-pixel terrain cell at column `(X0 & 0x7FFF) >> 8`,
  row `0x80 - ((Z0 & 0x7FFF) >> 8)` (`sub_88551`), ground row 0 at the far (+Z) edge.
- **Centring** (measured, not used by the game): `X = 32768 px + 2048 (8 - w)`, `Z = 32768 floor(lat / 128) +
  2048 (8 - h) + 1` on 15,224 of 15,251 locations; the 27 exceptions are 25 special 1 x 1 sites at local (18432, 14081)
  and the two width-0 taverns.
- **Header byte 105** sets `[0x196800]` (0 gives 0x42 for a 64-block grid, else 0x32; 1 gives 0x21; else 0); its use was
  not read.

## 4. In BMT

- `Core/Formats/Daggerfall/DaggerfallRmbBlockName` (the rule), `DaggerfallRmbBlockDirectory` (the 8-character first-match
  lookup over BLOCKS.BSA's directory), `DaggerfallExteriorLayout` (grid, origin, per-slot name and entry);
  `DaggerfallMapsFile` exposes `GridWidth`/`GridHeight` (header 103/104), `HeaderByte105` and `ExteriorLetter` (ext +46).
- The world viewer (Explore > Maps) lists every location's exterior as the location's first child (label "Exterior", its
  detail opening with the location's name, "Daggerfall: 8 x 8 RMB blocks, 45 distinct", so the Worlds search finds it by
  name) and opens it in 2D
  (the composed automap in diagnostic hues, the block grid, one marker per sub-block) and 3D (one instance per block of
  the RMB scene reader's block document, placed at `256 (4096 col, 0, -4096 row)`), the two sharing one frame:
  map (x, y) = (x, 4096 - z) of the engine point past the location's origin, document (256 x, 0, 256 y), north up and not
  mirrored. See `Core/Worlds/Daggerfall/DaggerfallExteriorFrame`.
- Measured by the BMT census: a sub-block's stored (x, z) falls on a non-zero automap pixel at automap (z / 64, x / 64)
  on 413,085 of 444,230 placed sub-blocks and on 204,106 with the automap's rows mirrored; Wayrest, the largest
  composition, places 1,778 models and flats (no location reaches the composer's 4,096).

## 5. The verifier's corrections

1. "Never asked for (123)" is mislabelled: 263 of the 920 RMBs are never referenced by any retail slot; 123 of them can
   never be produced by the rule; the other 140 are producible names no location requests (ALCHAS00, WEAPAL00,
   CUSTAA07, GRVEAL05/38, ...).
2. "w and h swapped: 11,780" was a script bug; the correct score is 13,373 of 15,251. Same verdict.
3. The climate near miss used the wrong pixel: the game's own lookup (`sub_2010f` -> `sub_201b8`) reads column
   `(X >> 15) + 1`; with it the letter agrees with the climate on 15,157 (not 14,968) locations and the climate rule gets
   0 hits on its 333 disagreeing slots (not 38 of 351).
4. The debug path's `blockStr` copy is an unbounded strcpy (`sub_a8cfd`), not "up to 0xA0 bytes" (moot for retail; the
   shipped Z.CFG sets neither `debug` nor `blockStr`).
5. Four functions reference the BLOCKS handle, not two; the other two only open and close it.
6. "All 69 namer instructions run" counts only [0x1E614, 0x1E71B); the function has 109 instructions.
7. "Every grid lies inside its pixel" holds only allowing the +1: the 47 h = 8 grids end one unit past the pixel's edge.

## 6. Not established

`sub_14b45b` (the terrain height under a block), the use of `[0x196800]` and header byte 105, `sub_1e928` (block-level
content), and how a sub-block pairs with a MAPS.BSA building record beyond the fatal check at 0x1EDF8..0x1EE36 (the
check compares a word of the in-memory sub-block object, whose source was not read, with the indexed record's dword at
+0x14; BMT's census refutes a sequential pairing: the RMB file's own entry dword +20 is 0 on all 6,526 entries of the
referenced blocks). RE-31 is reading the RMB reader's open items (misc-model rotation, sub-block flats, vertical
placement, ground).
