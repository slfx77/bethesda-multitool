# Battlespire BSI palettes and lighting, read from GAME.EXE (2026-10-08)

**Sources.** GAME.EXE (Steam, sha256 `a07299044a65d3294450ada6312908c90d26a6b265d13806010dd16527e0ee3e`), BSI.BSA (sha256 `fedd605a9a8adbd6f31f60df95c530cde49d257d55bbf66c3a81a10129098121`) and LEVELS.TXT (sha256 `8c237b7b...e930`) from the Steam install. Two investigations did the work: the investigator (`TestOutput/battlespire-light-tables-re-20261008/`, receipts `r06`..`r23`, disassembly dumps `d01`..`d37`) and an independent verifier with its own LE loader, BSA/LZSS/BSI reader, capstone listings and unicorn rig, importing none of the investigator's code (`TestOutput/battlespire-light-tables-re-20261008-verify/`, receipts `v01`..`v09`). The CMAP against HICL measurement in section 12 is this package's own (`TestOutput/battlespire-htbl-correction-20261008/`, receipts `m01`..`m06`). Nothing was built and the game was not run.

**Labels.** read (disassembly at the addresses), emulated (the shipped instructions under unicorn on retail bytes, only I/O and heap stubbed), measured (a census of retail data), inferred.

**Precedence.** Where the two reports disagree, the verifier wins. They disagree on one rule: the investigator's emulation ran under unicorn's reset x87 control word (round to nearest), while GAME.EXE installs ROUND TOWARD ZERO before anything is drawn (section 3). Every "round" in the investigator's light and fog formulas is truncation in retail, the level ambient included. The verifier also corrected one transcription slip (the BSI.BSA hash ends `...098121`, not `...9121`).

**Ruling.** Owner ruling D-11 (2026-10-08): palette identity stays CMAP plus HICL and HTBL; reverse engineer the lighting to be faithful. Which palette BMT's exports draw through: the HICL, as both of GAME.EXE's draw paths show it (sections 12, 14 and 15).

## 1. Palette chunks: where CMAP, HICL and HTBL go (settled)

- **The 3D texture loader keeps only HTBL** [read, emulated]. The chunk walker sub_741c8 dispatches on the tag (0x74287..0x742CF). HTBL (0x742A9) goes to 0x74385, which in video mode 0x10 takes a fresh 0x2000-byte slot from the HTBL pool (0x7439C..0x74404; a null slot when the pool is full), stores it to dat_421fb8 (0x7440A, that global's only writer) and copies the chunk into it. CMAP (tag dword 0x50414D43) and HICL (0x4C434948) fall into the skip-by-length branch at 0x74CD6.
- **The slot pointer reaches every polygon** [read]. sub_73c6c copies dat_421fb8 to texture descriptor +0x10 after the walk (0x73EB7..0x73EE2). The mesh setups sub_8cba0, sub_8ccb0 and sub_8cde0 (0x8CBBB) and the FLAT setup sub_8b6f0 (0x8B727) copy descriptor +0x10 to [poly+0x4C].
- **Every slot is 256-aligned** [read]. sub_734a0 allocates n x 0x2000 + 0x100 bytes and rounds the base up to 256 (0x73524..0x73546). The rasterizers rely on it (section 5).
- **CMAP and HICL reach only the 2D UI loaders** [read]. The two tag constants occur nowhere else in the image but the UI picture loaders: sub_15607 (0x15679..0x1569B; CMAP 0x300 bytes at +0x2A, HICL 0x100 bytes in a 256-aligned buffer at +0) and sub_15891 (0x15A25..0x15A8C; HICL). Neither path is lit or 3D. The 2D blitter draws through the HICL and no call passes the CMAP (section 14).
- **Emulated loader** (v03, all 2,599 BSI.BSA entries, mode 0x10): the pointer equals the entry's LAST HTBL on 2,487 of 2,487 and its first on 2,483 (the 4 entries with two different HTBLs: last 4 of 4, first 0 of 4); 256-aligned 2,487 of 2,487; the 101 entries without an HTBL leave dat_421fb8 unchanged, so they INHERIT the previous texture's ramp (101 of 101); no non-degenerate CMAP or HICL byte in any memory the walk wrote (the 2 CMAP and 3 HICL hits are all-zero payloads; HTBL positive control 2,487 of 2,487). 11 entries fault: the 7 non-BSI strays and TEST0, TEST1, PANEL1 and PANEL2 (640-wide UI images, not textures). The investigator's run over 229 entries (r15) agrees: last HTBL 211 of 211, aligned 211 of 211, no CMAP or HICL bytes 229 of 229.

## 2. Video mode (settled)

- **Retail runs only mode 0x10, 16-bit x555** [read]. dat_5e7ddc has exactly two writers: 0x6EA50 in sub_6e900 (writes 0) and 0x6EB68 in sub_6eb54 (writes its argument). Each has one direct caller, 0x10EC6 and 0x10ED0, consecutive in sub_10e86 with eax = 0x10, and no pointer to either exists in the image.
- Mode 0x10 also sets the light cap dat_529668 = 0x3F00 (0x72BDB).
- **The 8-bit path is dead** [emulated]. In mode 0 the walker skips HTBL and reads the never-set dat_421fb8: 30 of 30 entries fault on the null pointer (29 at 0x74CA4 and 1 at 0x74785 in v03; the investigator saw 0x74CA4 and 0x747F5, the same loops). So in retail HTBL is both the palette and the light ramp, and CMAP and HICL are never used for 3D.

## 3. The x87 control word: every rounding truncates (settled by the verifier)

- **Read.** sub_6e900, the video init that sub_10e86 calls, begins with an unconditional `call sub_88de8` (0x6E90E). sub_88de8 runs `fninit`, then sets CW = (CW & ~0x300) | 0xC00 (0x88DF6..0x88E16): **CW 0x0C7F, 24-bit precision, round toward zero**.
- Startup order: the CRT init table at 0xFB0C8 (FPU init 0xA105C) runs before main and installs the CRT default 0x127F stored at 0xF7FC4; main then calls sub_69311 (LEVELS.TXT, 0x105F1) and sub_10e86 (0x105FB). No later `fldcw` changes the rounding permanently: `__CHP` (0x755A0), 0xAF9C0, the math library and the IRQ path save and restore it, and 0xB72C4 / 0xB731E change only the exception mask.
- **Emulated** (v05): CW after sub_88de8's prologue = 0x0C7F; unicorn's reset CW is 0x0000 and it honors both the precision and rounding fields. Under each CW, with an oracle that rounds every x87 step to single precision (v06):

  | Routine | CW 0x0C7F (retail): trunc / round | CW 0x0000: trunc / round | Cases where they differ |
  |---|---|---|---|
  | sub_afa80 light samples, 1..5 lights | 2,000 / 1,073 (round 0 of 927) | 1,073 / 2,000 | 927 |
  | sub_8bc56 FLAT light | 1,500 / 488 (round 0 of 1,012) | 488 / 1,500 | 1,012 |
  | sub_8bc56 FLAT fog value | 1,500 / 743 (round 0 of 757) | 743 / 1,500 | 757 |

- The level ambient is truncated by `__CHP` whatever the CW (emulated: 1234.75 to 1234, 99.5 to 99). The texture-coordinate `fistp`s in the span rasterizers also truncate; the colour rule is unaffected because the emulation captured the texel each pixel fetched.
- DOSBox's FPU core computes in double precision, so the 24-bit precision is a real-hardware detail. **For a port the rounding field is what matters: truncate toward zero.**

## 4. HTBL layout and the ramp (settled)

**Layout.** 32 rows of 128 little-endian x555 words (red bits 10-14, green 5-9, blue 0-4), 8,192 bytes, row-major. HICL is 128 words of x555 shifted left one bit; **H = HICL >> 1**.

**Measured** (v01 over all 2,599 entries, 2,621 images, 2,517 with their own HTBL, every HTBL 8,192 bytes; the investigator's r06 and r18 agree):

| Test (2,517 images) | Score |
|---|---|
| row 31 == HICL >> 1 | **2,517** |
| near miss: row 30 == HICL >> 1 | 3 |
| near miss: row 31 == HICL unshifted / HICL & 0x7FFF / row 0 == HICL >> 1 | 3 / 3 / 3 |
| near miss: "16 x 256" table 15 == CMAP (x555) | 2 |
| near miss: row 31 == CMAP even entries | 2 |

The 3 and 2 hits are the all-zero palettes (KEPENT, KEPENT2, BLACK).

**Ramp rule.** Row r, channel c = **floor(H_c x (r + 1) / 32)**. Over 30,928,896 channel samples in 2,238 distinct HTBLs:

| Rule | Samples | Whole images |
|---|---|---|
| floor(c (r + 1) / 32) | 100.00% | 2,517 |
| floor(c r / 31) | 82.92% | 6 |
| round(c r / 31) | 73.37% | 6 |
| floor(c r / 32) | 65.00% | 3 |
| round(c (r + 1) / 32) | 53.24% | 3 |

(The investigator's r18 scored 82.9 / 72.9 / 65.1%, a different granularity; same conclusion.)

**The near miss BMT recorded.** The 2026-09-06 reading, "16 tables of 256 15-bit colours, step i at i/15 of full brightness, 1,937 of 1,937 monotonic", reads the same 8,192 bytes: each of its "tables" is rows 2T and 2T + 1 side by side (2,517 of 2,517), and that pairing is monotonic in luminance as well (2,517 of 2,517). Monotonicity therefore never discriminated. Only the HICL identity above and the renderer's own indexing (section 5) do.

**Texel parity** [measured]. 0 odd pixel values in 130,605,835 pixels over all 2,621 images (v01; the investigator's 123,739,130 is exactly the pixel count of the 2,517 images with an HTBL). So texel t reads word t / 2 of a row, and HICL's 128 words cover every texel. 2,543 of the 2,621 images use a texel above 127 (m01); each reads a word below 128. The old BMT remark that HICL "cannot render indices above 127" took the slot for the texel.

## 5. The drawn colour (settled)

```
colour = u16 at HTBL + 256 * (L >> 9) + t        t = texel (always even), so word t/2 of row L >> 9
L in 1/512-row units, clamped to 0..0x3F00      row = clamp(L, 0, 0x3F00) >> 9, rows 0..31
```

No Gouraud shading and no dithering; fog never changes the row. The rasterizer replaces the low byte of the row pointer with the texel, which is why the slot must be 256-aligned.

Emulated on retail texels and HTBLs (v02, 48 images, 1,056 spans each; r16 agrees):

| Rasterizer | True rule | HTBL read address | Near misses: 16 x 256 / texel as word / row + 1 / round / L >> 8 / HICL / CMAP |
|---|---|---|---|
| sub_925b0 mesh opaque | 14,209 / 14,209 | 14,209 / 14,209 | 5,778 / 7,452 / 9,703 / 12,442 / 8,894 / 5,396 / 1,900 |
| sub_978c0 mesh colour key | 9,241 / 9,241 (+3,652 texel-0 untouched) | 9,241 / 9,241 | 3,730 / 3,407 / 6,902 / 8,164 / 6,172 / 3,538 / 686 |
| sub_a00d0 FLAT | 8,548 / 8,548 (+3,140 texel-0 untouched) | 8,548 / 8,548 | 2,826 / 2,574 / 6,206 / 7,598 / 5,351 / 3,465 / 545 |

- Odd texels fetched: 0. Nothing is written past a span.
- **Texel 0 is transparent** on the colour-keyed mesh path (BHDR+8 bit 0) and on every FLAT. The FLAT span routines write count - 1 pixels (1,056 of 1,056).
- sub_978c0 omits the `and ecx, 0xFFFFFF00` the other two have; it relies on the 256-aligned slot.

## 6. Ambient (settled; truncated)

- **Source** [read]. The LEVELS.TXT parser sub_69311 stores the 7th token's atoi as a dword at record +0x23 (0x69408; 200-byte records at 0x168C5C; the 3rd token goes to +0x40, the 6th to word +0x21, the 9th to 11th to +0x34 / +0x38 / +0x3C). sub_1109a loads `fild [rec+0x23]` into the ambient float (0x11292..0x1129A, also 0x26321).
- **Rule** [emulated, clamp code 0x6F20D..0x6F247 in sub_6ee1c]: **A = trunc(clamp(ambient, 0, 16128))**. Underwater sets 6,144; a zone record sets (zone+0x12) << 8.
- **Per level** (r23, v04):

  | Level | File | Ambient | A | Row |
  |---|---|---|---|---|
  | Lv1 The Weir Gate | l1.bs6 | 1,024 | 1,024 | 2 |
  | Lv2 Caitiff / Lv3 The Soul Cairn | l3.bs6 / l2.bs6 | 4,000 | 4,000 | 7 |
  | Lv4 Shade Perilous / Lv6 Havok Wellhead | l4.bs6 / l6.bs6 | 3,500 | 3,500 | 6 |
  | Lv5 The Chimera of Desolation / Lv7 Mehrunes Dagon | l5.bs6 / l8.bs6 | 31,000 | 16,128 | 31 |
  | Deathmatch 1-3 | l9 / l10 / l11.bs6 | 2,048 | 2,048 | 4 |
  | underwater | | 6,144 | 6,144 | 12 |

  With A = 0x3F00, every face of l5 and l8 takes variant 0 (full bright; point lights are never registered).

## 7. Mesh face light (settled)

- **Base** [read, emulated: sub_8d000, v04 B 600 of 600]. **L_face = min(((plane header byte +1) << 8) + A, 0x3F00)**. That byte is 0..63 over all 265,934 retail planes (v09: 3D.BSA 134,754, 3D.BS6 123,235, 245 loose .3D 7,945; values 0 x162,492, 6 x39,016, 15 x54,964 and 16 others), so 63 << 8 = 0x3F00 is full bright. Near misses: byte << 9 196 of 600, no ambient 61, clamp at 0x3E00 410.
- **Variants** [read, emulated, v04 registration 400 of 400]. L_face >= 0x3F00: L = 0x3F00 and point lights are skipped (variant 0). Otherwise a point light is registered for the face, up to 5, when its sphere reaches the plane (sub_89354) and it lies in front of the face. No registered light: constant L (variant 4). One or more: variant 8. Near misses: no front test 269, no plane test 395, no 5-light cap 256.
- **Variant 8** [read, emulated]. sub_afa80 samples L every 8 pixels along the span: **L = clamp(L_face + trunc(sum over lights with d^2 <= r^2 of (I' - slope x d^2)), 0, 0x3F00)**, the sum in single-precision floats (v06: 2,000 of 2,000 for 1..5 lights). The row pointer HTBL + (L >> 1) is interpolated per pixel as p_k + j x ((p_{k+1} - p_k) >> 3), and its low byte is replaced by the texel (sub_94530, v08: 6,296 of 6,296 read addresses and colours; one sample per 8 pixels plus one, 300 of 300; near misses: block constant 5,716, L lerped then >> 9 6,270, face L only 34).
- **The 5-light quirk** [read, emulated]. The 5-light routine sub_afe67 omits the `fxch st(1)` that the 3- and 4-light routines have (0xAFF01..0xAFF09; the 3-light routine has it at 0xAFC8D, inside 0xAFC8B..0xAFC9A), so lights 2 and 3 exchange their d^2. Swapped 400 of 400 under CW 0x0C7F (unswapped 17 of 400); 106 of 106 discriminating cases under CW 0 (unswapped 0). The investigator's r17 C: no swap 2,769 of 3,000 (with 5 lights 336 of 567).

## 8. Point lights (structure settled; two inputs unverified)

- **Records** [read, emulated: sub_72c1c, 49-byte stride (read 0x72E2F); v04 A 50 of 50, r17 A 6 of 6]. I' = f32(I x 512) with I clamped to 1,024 and I <= 0 rejected; r clamped to 16..1,024; slope = I' / r^2.
- **Types** [read]. Handler table 0xF7F10: types 0, 1 and 3 go to 0x8D071; type 2 to 0x8D152 (a directional handler that is dead in retail); 4 and 5 to 0xB0040, which calls the CRT fatal "Floating-point support not loaded". All three creators push type 0, point lights only (0x3D2E3, 0x3DADD, 0x3DCB6).
- **The three creators** [read]:
  - Player light: I 40, r 384, at y - 60, when [[0x16bf90] + 0x227] & 4 and not underwater.
  - Object-carried light: I 100, r 256, also at y - 60.
  - BS6 LITD light: I = obj+0x15, r = (obj+0x21 x (256 - (noise >> 4))) >> 8 in integers, a time-varying flicker of 241..256 / 256 (sub_55858).
- **Not verified** by the verifier: that obj+0x15 / +0x21 hold LITD's BRIT / RADI, and the 241..256 flicker range (the noise tables at 0xEFEB0 / 0xF0AB4 are zero in the file and filled at run time). Light position and radius units are inherited from RE-27 (BS6 units).
- **Retail LITD census** (r23): BRIT 11..1,023 (49 is the commonest value, 91 lights), RADI from 39; LITD lights per BS6 file run from 0 (L5, L8) to 152 (L4_OLD).
- **The registration path in full** [read 2026-10-10 for plan slice B10, `TestOutput/battlespire-lit-world-20261010/dumps/b10_d01`..`b10_d07`; not emulated beyond v04's registration test]:
  - **The light list.** `sub_72c1c` appends each light it accepts to the global list in creation order (49-byte records). `sub_3d054` creates the player light before the per-frame object walk; `sub_3d724` creates a LITD's light when the walk reaches its object (object type 7: position obj+7 / +0xB / +0xF as floats, I = obj+0x15 loaded zero-extended, 0x3DAE8..0x3DB13) and an object-carried light at 0x3DCB6. The creator drops a light when |p_cam|^2 - r^2 - 4 x far^2 >= 0 (dat_d7c30 = 4.0; far dat_f4e98, 4,000 in the file) and caps the list at dat_419e54 (0 in the file, set at run time).
  - **Per placed mesh**, `sub_af582` lists every global light of a type other than 2, in list order, for which |P - O|^2 - (r + R)^2 is not above zero (O the instance position at +0x24, R the runtime mesh radius at +0xC, the header radius x 1/256, dat_d96e5), and stores it in the mesh's frame, R^T (P - O), R the placement rotation `sub_af1a0` builds with `sub_89004` at dat_f7e50 (`sub_89210` only reads it there).
  - **The face sphere.** The v2.7-to-v2.8 converter `sub_8767c` scales points and normals by 1/256 into float32 (dat_d96ed, dat_d96f5); `sub_8826c` then gives every plane a 16-byte sphere at the runtime mesh +0x38: the centre is the float32 sum of the plane's corners divided by the corner count, the radius the largest corner distance (CRT square root `sub_8be5c`).
  - **The tests** of `sub_8d071` (the handler of types 0, 1 and 3), in this order: ((r + rp)^2 - dx^2) - dy^2 - dz^2 >= 0 with d = l - C; `sub_89354` returns r - |(dy ny + dx nx) + dz nz| and the light needs it above zero, so the plane is the one through the sphere's centre; the front test normalizes d (`sub_88d80` with the table inverse square root `sub_89454`) and needs d . n above zero. The normal is the stored one x 1/256, not renormalized.

## 9. FLAT lighting (settled)

- [read, emulated: sub_8bc56, v06 1,500 of 1,500 under CW 0x0C7F, r17 D 2,000 of 2,000]. **L = ((instance+0x48) << 8) + A**, plus, for every global light, **trunc(I' - d^2 x slope)** when d^2 < r^2 (strict), at the sprite's world position: no facing test and no 5-light cap. L saturates at 0x3F00. One L per sprite, the same HTBL and row rule as meshes. Near misses: full bright 552 of 2,000, ambient only 1,170.
- The FLAT submit passes 0 for that byte (0x3DBBC). That the zero is the byte reaching +0x48 was not independently traced.
- **Tint**: FLATs with BHDR+0x12 != 0 take the unlit tint blend sub_a0bc0 instead [read]. Every drawn retail FLAT sprite has an HTBL and BHDR+0x12 = 0 (the fires FLMW00 / FLAM00 / FLMW01 and the character sprites; only never-drawn marker sprites lack an HTBL).

## 10. Haze (settled; truncated)

- **Tables** [emulated: sub_6b5a0, v07 1,024 of 1,024 per table, 3 tables, 3 files]. HAZE.nnn bytes 0x0000, 0x1000 and 0x2000 are copied to 0x416014, 0x418014 and 0x417014, each dword replicated d << 16 | d. They are indexed by c >> 10, c >> 5 and c & 31 (0xA0695..0xA06A7, 0x6D8AF..0x6D8BF), so they are R, G and B, and the level offset is fog & 0xF80. Measured: levels 30 and 31 are the identity in all three files; level 0 is near black (HAZE.555), grey 15..17 (HAZE.444) or blue (4..6, 4..6, 24..26; HAZE.666).

  ```
  colour' = T_R[f][c >> 10 & 31] | T_G[f][c >> 5 & 31] | T_B[f][c & 31],  f = (fog & 0xF80) >> 7
  fog = trunc(-(k / w - c0)) + 0xF80,  k = 3840 / (far - start),  c0 = k * start
  ```

  fog is 0 when z >= far; there is no haze when z <= start; start = -1 or start >= far installs no haze.
- **Setup** [read]: sub_6b778 sets k (0xD7550), [0x41901C] = 1 / start and c0; sub_6ee1c sets [0x419050] = 1 / far. sub_1109a: far = LEVELS.TXT column 3 (record +0x40); start = 8 when the flags' third letter (record +0x13) is 'C', else trunc(far - 512); the haze file is sprintf("haze.%03d", record +0x21). Underwater: far 1,024, start 8, haze.666, ambient 6,144. Zone: far 1,500, haze.444 or haze.555 by zone+0x1A, ambient (zone+0x12) << 8.
- **Per level** (r23): Lv1, Lv3, Lv4, Lv6 far 1,336, start 824, HAZE.555; Lv2 far 1,024, start 512, HAZE.555; Lv5 far 2,000, Lv7 (l8) far 3,500, both start 8, HAZE.444.
- **Meshes** are hazed by a per-span post-pass, sub_6b400 to sub_6bad0 to sub_6dc90, whose quirk gives each PIXEL PAIR the hazed colour of its first pixel (sub_6d890 reads a dword and uses the low word). Emulated (v07): pair model 13,230 / 13,777 / 13,629 of the same (555 / 444 / 666); per-pixel haze 7,251 / 7,879 / 7,419; unhazed 2,525 / 641 / 269; R and B swapped 3,954 / 4,710 / 3,367; nothing written past a span 1,200 of 1,200. The investigator's r19: 70,026 of 70,026.
- **FLATs** are hazed per pixel in sub_a0530 (v07 3,548 of 3,548; unhazed 113; texel 0 untouched 1,054 of 1,054). r19: 4,500 of 4,500.

## 11. Open items

- **Solid-colour planes** (keys 0xFFFFxxxx, 1,639 planes, v09). sub_8c094's index arithmetic seems to overrun its table for large L. Not traced.
- **The mesh tint path.** How the mesh dispatcher sub_af38c reaches the tint class (descriptor state 3) is not traced. WATER.BSI and WATER2.BSI carry BHDR+0x12 = 1 (216 planes), ENERGY.BSI carries 2 (98 planes). Read in the investigator's dump d02 and discussed in neither report: the tail of the mode setup loads water.001 as tint 1 and tint.002 as tint 2 through sub_72a6c (0x10FC9..0x10FE2), which matches those two values.
- **HTBL-less textures inherit the previous pointer** (emulated 18 of 18 in r15, 101 of 101 entries in v03). Seven mesh textures carry no HTBL, on 375 planes: METL01 112, LANWOD 102, STON05 90, TUBE 46, STON04 18, STON03 6, WATF2B 1 (v09). Their lighting therefore depends on load order; a renderer needs a stated policy.
- **The 40 ghost and wraith images with BHDR+0x12 = 2**: GHTA/GHTD/GHTS/GHTW00..04 and WTHA/WTHD/WTHS/WTHW00..04 (v09; histogram 0 x2,578, 2 x41, 1 x2). If they go through the FLAT path they take the unlit tint blend. Not traced.
- **FEMA/FEMS/FEMW00..04 and the male and female weapon sets** (MAXE01, MCLB01, MDAG01, FNHR*, MDHR*, ...) carry no HTBL (104 images without their own HTBL in all). How they are drawn is not traced.
- Sloped-span haze and the screen and scanline tables (dat_4357c8, dat_5e7df4, dat_f4ec8): read, not emulated.
- The LITD field mapping and flicker range (section 8), and the FLAT submit zero reaching +0x48 (section 9).
- **Mesh texture names.** With exact stem lookup 688 planes do not resolve (strut0 508, presto 28, keyhol 4, wwheel 4, hand00..09 144); a 6-character prefix lookup, the one GAME.EXE uses for FLAT FILN names, resolves the first four to STRUT01, PRESTO2, KEYHOLE3 and WWHEEL2 (v09). Whether the mesh loader looks names up that way is not traced; BMT's BattlespireTextureResolver assumes it does not.

## 12. CMAP against HICL (measured 2026-10-08; decided: the HICL, sections 14 and 15)

CMAP is a 768-byte 6-bit VGA palette; HICL is 128 x555 colours. GAME.EXE's 3D renderer draws texel t from HTBL word t / 2, whose row 31 is HICL >> 1, and never reads CMAP. BMT's exports have drawn through CMAP. Measured over the 2,620 images that carry both (`m01`, `m02`, `m05`, `m06`):

- **Same colours, another order.** All 128 HICL colours occur somewhere in the CMAP (as CMAP >> 1) on 2,618 images (335,139 of 335,360 slots); the exceptions are the two 640-pixel UI panels PANEL1 (17 of 128) and PANEL2 (18). But HICL slot k holds CMAP entry 2k's colour on only 12,000 of the 335,360 slots (3.6%), and on 3,310 of the 256,158 slots the texels use (1.3%; within one 5-bit step on 11,659). Only 5 images have every used slot equal. It is not an off-by-one: the per-channel step differences run the whole range, and the two orders are a permutation of one colour set. (Round(v x 31 / 63) and v >> 1 are the same function on 0..63, so the 6-to-5-bit conversion itself is not discriminated.)
- **Which order the texels follow.** Rendered through each, the HICL order is the more coherent image (adjacent-pixel difference over far-pair difference, texel 0 excluded) on 2,448 images and the CMAP order on 74; 93 are undecidable and 5 tie. The ghost and wraith images: HICL 40, undecidable 3. A raw adjacent-difference score (m03, 2,409 against 195) is biased toward CMAP where the CMAP render collapses toward one flat colour (CONTROLS.BSI renders near black through CMAP); the normalized score removes most of that, and side-by-side renders (`receipts/renders/`) show the HICL order as the coherent picture on every image examined, CONTROLS, DLDD00, JACIEL, WALL35, L6SKY, MRDA03 and GHTW02 among them.
- **What would change.** Texel 0 changes by at most 4 / 255 on all 1,620 images that use it. Over the other 66,904,362 pixels the per-channel maximum change is 0 on 0.8%, 1..4 on 0.6%, 5..32 on 13.8%, 33..64 on 14.6% and above 64 on 70.2%. By image (largest change over the non-zero texels): 0 on 5, 33..64 on 6, above 64 on 2,609.

The measurement is in `TestOutput/battlespire-htbl-correction-20261008/README.md`; the 2D blitter (section 14) settles the question the metric could not, and BMT draws the HICL (section 15).

## 13. What a faithful BMT renderer needs

1. **Palette for 3D** = the image's HTBL rows (row 31 = HICL >> 1; a row is floor(H_c (r + 1) / 32)), texel t reading word t / 2. The 3D renderer never uses CMAP. BMT reads the rows through `BsiLightRamp` (`BsiImage.ReadLightRamp`).
2. **Per image**: the entry's last HTBL, BHDR+8 bit 0 (colour key; texel 0 transparent), BHDR+0x12 (tint index), and a stated policy for the 7 HTBL-less mesh textures (inheriting depends on load order).
3. **Per plane**: header byte +1 (0..63) as byte << 8.
4. **Per level**: the ambient (clamped to 16,128, truncated), fog far and start, the HAZE tables, and the underwater and zone overrides.
5. **Lights**: LITD BRIT / RADI / POSI as type-0 point lights with falloff I'(1 - d^2 / r^2); a static render needs chosen values for the flicker and the player light.
6. **Compute** row = L >> 9 with every float-to-integer step TRUNCATED; meshes take one L per face unless point lights reach the face (then per pixel from 8-pixel samples, with the 5-light d^2 swap); FLATs take one L per sprite; then haze (meshes in pixel pairs, FLATs per pixel).

## 14. The 2D picture blitter draws the HICL (read 2026-10-08)

Package `TestOutput/battlespire-hicl-palette-20261008/`, receipts `h01` to `h05` (capstone listings over the verifier's LE loader; GAME.EXE sha256 `a0729904...e0ee3e`).

- **The blitter** [read]. sub_14E1C takes the image header in eax (a BHDR copy: x at +0, y at +2, width at +4, height at +6, flags at +8, data offset at +0xA) and the palette pointer in edx, stored at 0xEC08E. sub_151A6 picks one of 16 span routines from the table at 0xEC02C: +8 when BHDR+8 bit 0 is set (texel 0 transparent), +1 when the display setting at 0xDA5AE is not 1, +4 when no remap table is passed, +2 when the image is not scaled.
- **The span routines put the texel in the palette pointer's low byte and read a word** [read]. With no remap table and 0xDA5AE != 1 (0x14F49, 0x14F99, 0x15048, 0x150BB): `mov dl, texel; mov ax, [edx]; shr ax, 1; mov [edi], ax`, so texel t draws the word at byte offset t of the 256-aligned table, shifted right one bit: HICL word t / 2 as x555, the 3D renderer's row 31. With 0xDA5AE == 1 the same routines store the word unshifted (0x14F67, 0x14FB9, 0x1506A, 0x150DF), and with a remap table they read through it.
- **The display setting** [read]. 0xDA5AE is the SPIRE.CFG key `mode` (compared against the string at 0xD4F06, converted at 0x14B7C, stored at 0x14B81); its initial value is 3. When bit 1 (value 2) is clear, sub_14E1C halves x and divides y by 2.4 (16.16 constant 0x26666), which maps 640 x 480 coordinates to 320 x 200 [inferred]. The retail SPIRE.CFG has no `mode` line, so retail draws with 3: x555 output at 640 x 480.
- **Every call passes a picture's HICL** [read; h03, h03b]. sub_14E1C has 101 call sites. On 99 the palette is a picture object's field and the header is that field + 8, the layout sub_15607 builds (256-aligned HICL pointer at +0, raw allocation at +4, the 26-byte BHDR at +8, data and frame pointers at +0x22 and +0x26, the CMAP at +0x2A, 0x32A bytes in all; three sites index arrays of 0x32A-byte objects): 79 global objects, 17 object fields, 3 arrays. The other 2 are sub_15891's own aligned HICL buffer, whose chunk walk handles BHDR, HICL and DATA only (SPMENU.BSI and PANEL.BSI, drawn into a 640 x 480 16-bit buffer). No call passes the CMAP copy at +0x2A. Whether anything else reads that copy was not traced.
- **What the UI loads** [read; h05]. The 98 calls of the two UI loaders name 65 BSI files statically (BACKSCRN, CURSOR, PANEL, SPMENU, BLUETEAM, HYES00, HNO000, LINE00, BRDR00..02, ...); 27 take a name built at run time. GAME.EXE also holds the strings controls.bsi, help%02d, cast%02d, dlvr%02d, elmt%02d, symb%02d, char%02d and direc%d (how they reach a loader was not traced). PANEL1, PANEL2, TEST0 and TEST1 are named nowhere in GAME.EXE.

So both of GAME.EXE's draw paths show texel t as HICL word t / 2 after one right shift: the 3D renderer through HTBL row 31 (section 5) and the 2D blitter through the HICL itself. Neither reads the CMAP.

## 15. What BMT draws (staged 2026-10-08)

One decision point, `Core/Formats/Battlespire/BsiDisplayPalette`, serves `sprite render` and the asset browser, the legacy flat billboards and mesh textures (GLB export, level and mesh viewers), and the typed palette and indexed PNG of the model and scene documents (the lit world view below takes its rows from the same class):

- **Source.** The image's 256-byte HICL when one is in force (2,620 of 2,621 retail images), else its 768-byte CMAP (WHITE.BSI alone, all white either way), else none. Measured over all 2,621 images (`h04`): frame 0 changes on 2,615; the largest per-channel change is 0 on 6, 33..64 on 6, above 64 on 2,609.
- **Expansion.** Palette slot t = HICL word t >> 1 (little-endian), shifted right one bit, read x555 (red bits 10-14, green 5-9, blue 0-4); each 5-bit channel widened by bit replication (v << 3) | (v >> 2), 0 to 0 and 31 to 255. The widening is Assumed (the game writes 5-bit channels to a 15-bit VESA mode and holds no 8-bit value), the counterpart of the CMAP's 6-bit rule. Slot 2k + 1 repeats slot 2k, so the PNG PLTE stays a valid 256-entry palette; no retail texel is odd. Bit 0 of the HICL words is clear on 335,360 of 335,360, so the stored form is x555 shifted left one bit.
- **ModelDocument.** The palette is `X555` with the HICL bytes as its original and rule `bmt.xngine.palette.hicl-x555-bit-replication/1`; the CMAP (`bmt.bsi.cmap/256xrgb6`, rule `bmt.bsi.cmap-unread/1`) and the HTBL are retained as tables. An image without an HICL keeps the `Vga6` CMAP palette.
- **The 74 images the m05 metric scored "CMAP order more coherent"** are metric artifacts, not a class. They span every kind of art: 7 are UI pictures by GAME.EXE's loader names and UI strings (BLUETEAM, BRDR02, CONTROLS, DIREC1, HNO000, HYES00, LINE00) and 67 are creature and character sprites, wall, floor and terrain textures and skies; the other 158 of the 165 UI pictures are not among them (`h04`). Side by side (`renders/contact_74_cmap-coherent_plus_PANEL1_PANEL2.png`, `renders/ambiguous_8_before-cmap_after-staged.png`), the CMAP render is bleached or a dark silhouette on the sprites (SKLA03, VERW02, DRES03, SKEL00W0), noise, flat colour or the wrong hue on the textures (WALL12 bright green, TERR03 and TERR08 near black, BOOT05 flat, SEWR04 speckled), and illegible on the UI (HYES00 and HNO000 read YES and NO only through the HICL; CONTROLS is a black screen; LINE00 is a red and white target through the HICL). The metric favours a render that collapses toward flat colour. A few are ambiguous either way and none favours the CMAP: BLUETEAM (near black in both), GRS (grass noise in both), BRDR02 and BRDR03 (a clean frame in both, cyan through the CMAP and red with gold text through the HICL).
- **PANEL1 and PANEL2**, the two images whose HICL lacks most CMAP colours, are named nowhere in GAME.EXE; the panel the game loads is PANEL.BSI, through the HICL (sub_15891). The rule draws them through their HICL like every other image.
- **BLACK.BSI** has an all-zero HICL and a non-zero CMAP: black through the HICL, as its name says.

### Lit world view (plan slice B10, staged 2026-10-10)

Explore > Maps and `render classic-world` draw a Battlespire level lit, the first cut of section 13 (owner decision OD-6, taken 2026-10-10 on its recommendation: bake the read model into the scene document now, move it into a per-game shader when the merged renderer reaches R7; the level's LITD point lights were added the same day, because without them L1 drew mostly at row 2 and misrepresented the game). Package `TestOutput/battlespire-lit-world-20261010/`. Everything else, the Assets pane, `sprite render`, the GLB, `scene`, `mesh convert`, the legacy level preview and the world view's 2D floor plan, still draws the HICL palette above: the lit read is a world-view-only reader option (`Bs6SceneModelReader` created with a `BattlespireLevelLight`, which only `BattlespireWorldSource` passes), and the registered reader has none.

- **Ambient.** A comes from the level's LEVELS.TXT line (`BattlespireLevelLight.FromLevelsTxt`: the 7th token by atoi, then trunc(clamp(A, 0, 16128)), section 6). A mesh face of plane header byte b starts from L_face = min((b << 8) + A, 0x3F00) (section 7: the "+1" of "(plane header byte +1)" is the byte's offset, b << 8 is the term), a drawn flat from A (section 9). A level LEVELS.TXT names on two lines draws each line's ambient in that line's own catalog entry (model key `battlespire/level/DMKK#levels-txt/13`) and its first line's in the level's entry. A level no line names has no ambient in the game and is drawn as before, unlit by the bake and shaded by the viewer's light.
- **Point lights** (`BattlespirePointLight`, `BattlespirePointLighting`; the registration path is read in section 8). Every LITD of the level's first LITS group is a type-0 point light at its POSI in BS6 units (RE-27): I' = f32(min(BRIT, 1,024) x 512), BRIT <= 0 rejected; r = clamp(RADI, 16, 1,024); slope = I' / r^2 truncated toward zero. **Assumed**: that the creator's obj+0x15 / obj+0x21 are BRIT / RADI (section 8), no flicker (the 256/256 end of 241..256/256), and every LITD lit at once, in LITD record order (GAME.EXE builds its list each frame from the lights its walk reaches, drops lights beyond its view distance and caps the count at a value set at run time; the walk's order over a whole level is not traced). A placement lists a light when |P - O|^2 <= (r + R)^2 (R the mesh header radius / 256), in its own frame R^T (P - O). A face whose L_face is below 0x3F00 registers, in list order and up to five, each listed light whose sphere reaches the face's bounding sphere, whose distance from the face's plane is below r and that lies in front; L = clamp(L_face + trunc(sum of I' - slope x d^2 over registered lights with d^2 <= r^2), 0, 0x3F00) in float32, the second and third d^2 exchanged when five are registered. **The stated approximation: L is evaluated once per face, at its centroid** (the mean of its corners in BS6 units, which is also the centre of the face's registration sphere), where GAME.EXE samples L every 8 pixels along each span and interpolates the row pointer per pixel; a face that registers no light, and every face at 0x3F00, is exact. A drawn flat adds trunc(I' - slope x d^2) for every light with d^2 < r^2 at its position, saturating at 0x3F00: exact, one L per sprite in the game too. The row is L >> 9.
- **Not lit**: the player light (I 40, r 384, 60 above the player while its light is on: a static view has no player) and object-carried lights (I 100, r 256); both would brighten faces and flats within their radii.
- **Variants.** Texel t at row r is word t / 2 of HTBL row r, read x555 and widened by bit replication (`BsiDisplayPalette.FromLightRampRow`, rule `bmt.xngine.palette.htbl-row-x555-bit-replication/1`): the image's own indexed PNG with that row as its PLTE (`IndexedPngPalette`), every index unchanged. One variant per (texture, ramp, row) actually used, a derived image (recipe `bmt.battlespire.light-row/1`, its input the read image, no typed palette of its own: the PLTE is the row) bound by an unlit material. A primitive whose planes take several rows is split into one primitive per row, keeping every vertex, triangle, face, attribute tuple and point index. Row 31 equals the HICL on every image that carries an HTBL (section 4), so a face at full light draws the read image byte for byte.
- **Placements.** Point lights give a mesh's placements different rows, so each placement is lit on its own and placements that draw the same rows share one document; the composed scene then binds every lit material to the first image row of its variant (`Bs6SceneLightBindings`), because the composer copies images per document and the native view decodes every image a material binds (retail L6 would otherwise bind 6,960 rows for 1,374 variants). Variants carry no typed palette for the same reason: the scene's 4,096-palette bound would not hold one per variant and document.
- **HTBL-less textures** (section 11) draw through the ramp of the last texture with an HTBL loaded before them, as `dat_421fb8` is left unchanged. The load order is the scene's first use (placements in OBJD order, each mesh's textures in plane order, then the drawn flats in FLAD order); GAME.EXE loads a texture on its first draw, so its own order depends on what the camera draws first. The scene's notes name each texture and the one it inherits from, and one with nothing loaded before it is drawn as read.
- **Kept as read**: solid colour planes and stems no BSI.BSA entry matches (fill 0xFFFE), because 0x8C094's per-row behaviour is not settled (section 11; per the 2026-10-09 verification it looks the channels up in the level's haze tables at channel + (L >> 2) on a polygon's first span, past the tables once L reaches 0x1000, and stores twice that pixel on the later spans); texel 0, opaque as before (GAME.EXE keys it out on colour-keyed meshes and every flat); frame 0 of animated textures.
- **Not applied**: the LITD flicker, the player and object-carried lights (above), haze (section 10), the underwater and zone ambients (section 6) and the tint path of WATER, WATER2 and ENERGY (section 11).
- **Where it is recorded**: the composed document's `bmt.battlespire.bs6.lighting` row (A and its line, the rules, the point lights with their rule, assumptions, centroid note and faces by registered lights, planes and flats per row with the lights and without them, the variants and the image rows they bind, the inherited ramps, what is kept and what is omitted) and its diagnostics `bmt.battlespire.bs6.lighting`, `bmt.battlespire.bs6.light-point-lights`, `bmt.battlespire.bs6.light-inherited-ramps` and `bmt.battlespire.bs6.light-unlit-documents`; the Inspection panel's "Light" property.
- **Retail L1** (measured 2026-10-10 by an independent Python walk, `scripts/bslight_measure.py`, `b10_l1_pairs.py` and `b10_lights_measure.py` in the package, which samples at the centroid as BMT does): A 1,024 (LEVELS.TXT line 1); 103 LITD lights, all used; 14,760 drawn planes over 458 placements, 444 of which list a light. Without the lights (the near miss): rows 2 (9,960), 5 (1,254), 9 (2,193), 12 (41), 17 (88), 22 (744), 24 (34), 27 (19), 29 (419) and 31 (8). With them: 7,092 faces register none, 6,581 one, 861 two, 176 three, 25 four and 17 five (the 8 faces of byte 60 and 61 are already at 0x3F00); 6,669 planes draw a brighter row; row 2 keeps 5,240 (35%) and row 31 holds 2,451, the rest spread over rows 3 to 30. The 6 drawn flats move from row 2 to rows 28 (1) and 30 (5). 1,469 variants (219 without the lights) decode to 77.6 MiB; 438 lit mesh documents for 319 meshes. METL01 (56 planes) inherits TUREYE's ramp. The other lit levels (`receipts/lights_census.json`): the A 16,128 levels (L5, L8, DMNN, DMKK foggy) are unchanged, every face already at 0x3F00; the largest is L6 (1,374 variants, 43.5 MiB, 663 documents, at most 2,201 read palettes).
