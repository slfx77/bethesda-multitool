# Fallout: Brotherhood of Steel: level worlds, level textures and placements (PS2 and Xbox)

Merged format specification, 2026-10-07. Prose and tables only. It merges three dirty-room specifications (PS2 world, PS2 mesh, Xbox) and their three independent verifications.

## Attribution

Leads for this specification came from bgda-explorer by Ian Brown (https://github.com/bigianb/bgda-explorer), including its Brotherhood of Steel support (commit abb93ea, "Add Support For Fallout: Brotherhood of Steel (#33)"). The repository has no top-level license: `bgtools/COPYING` is GPL-3.0, several WorldExplorer files carry GPL-3.0-or-later headers (Copyright (C) 2012-2018 Ian Brown), and the newer Brotherhood of Steel files carry no license header, so they are all rights reserved. bgda-explorer was read only by a separate dirty-room team, only to learn facts, and no code, structure or identifiers were copied, ported or transliterated. Every fact this document states as settled was re-derived from the game's own data and executables (`SLUS_205.39`, `default.xbe`) by verifiers who never opened bgda-explorer. Facts that could not be verified are marked. Where bgda-explorer and the game disagree, the game wins (section 19).

## Status tags

| Tag | Meaning |
|---|---|
| [C addr] | confirmed by a verifier reading the executable at that address (PS2 `SLUS_205.39` unless marked Xbox `default.xbe`) |
| [M] | confirmed by a verifier's own scan of the retail data |
| [corr] | a verifier corrected the dirty-room claim; the corrected statement is what is written here |
| [S] | derived during synthesis from verified values plus public PS2 GS or Xbox NV2A register layouts; NOT independently verified |
| [U] | unverified or not established; do not build behavior on it without a verification pass |

Builds: `Sample/Builds/Fallout - Brotherhood of Steel (2003-10-1, PS2 - Final)/` (tree under `DATA/`, uppercase) and `Sample/Builds/Fallout - Brotherhood of Steel (2003-10-4, Xbox - Final)/extracted/` (tree under `resx/`, lowercase files, mixed-case level directories).

Solved containers this builds on (BMT `Core/Formats/BrotherhoodOfSteel/`): BosClumpFile (`.CLP`), BosAssetHash (asset hash, Latin-1, backslash read as slash), BosNameHash (name hash over UTF-16 code units), BosDataFile (`.DDF`), BosStringDatabase (`.SDB`), BosTexture (PS2 type-2 `.tex`), BosGsLayout, BosXboxTexture (Xbox type-2 P8), BosXboxMesh (Xbox type-1, corrected in 15.3), BosVoiceBank, BosSoundBank. "Name hash" and "asset hash" below mean those two functions. All multi-byte fields are little-endian on both consoles.

## 1. The files of a level

1.1 Level table. Both executables carry a table of 76 rows of 33 bytes: an 8-byte NUL-padded chapter directory (`c1`, `c2`, `c3`, `misc`, `t`), a 7-byte directory code (`BAR`, `CRTR_1`) and an 18-byte long name (`BAR`, `CRATER_1`); the walk ends at a row whose long name is empty. PS2 VA `0x1DD1E8` [C 0x0014F9B8][M]; Xbox VA `0x000F9988` [C Xbox 0x00072510][M].

1.2 Shipped levels. 54 rows have a directory on the PS2 disc (C1 21, C2 10, C3 22, T 1 = `T_GAZ`); the other 22 are the seven `TWN_*` rows, the six `misc` rows and nine of the ten `t_*` rows [M]. The Xbox has the same 54 directories [M], but Xbox `LAB_2b` ships no world, no placement list and no script, and its `_T` clump holds only `lab_2b.hsh` [M]. An explorer must decline Xbox LAB_2b with that reason.

1.3 Per-level files: `<code>.CLP` (resident, 256-byte pages), `<code>_S.CLP` (sound bank), `<code>_T.CLP` (streamed, 4096-byte pages), `<code>.DDF`, `<code>.SDB`; the Xbox adds an `.nfo` for every level [M].

1.4 Load order (PS2) [C 0x0014F9B8, 0x00130160, 0x0019EDD8]: `global.clp`, `inventry.clp` and `<code>.clp` resident; the player clumps; `<code>_S.clp` and `global_s.clp` resident; `<code>_T.clp` opened for streaming; the level `.ddf`; then the string databases `gtext`, `global` and `<chapter>\<code>\<code>` (each `%s.sdb`). Xbox [C Xbox 0x00072510][corr]: global (slot 1), inventry (2), the level clump (0), `<chap>\<dir>\<dir>_S.clp` (0x10), global_s (0x11), `_T` as a stream, `global_x.clp` (0x18), then the level `.ddf`, then `inv_swap.clp` (3), then the string databases. No Xbox slot resolves outside the level clump [M 2026-10-12, S5].

1.5 Level record lookup: the engine name-hashes the long name (widened to UTF-16) and looks it up among the loaded level DDF records [C 0x0012FD20; C Xbox 0x00014BE0]; found on 54/54 levels on both discs [M]. The control "asset hash of the long name" finds 0/54 [M].

1.6 Finding a level without the executable [M, verifier observations]: every level `.DDF` holds exactly one class-8 record (54/54); `ALL.DDF` holds 85 class-8 records (76 keyed by all level-table long names) and is not a level. The long name is needed for the texture pack name (7.1); the name hash of the correct long name equals the class-8 record's key, and the asset hash of the lower-cased long name plus `.tex` names a section of `<code>_T.CLP` on 54/54 (controls: upper-case name 0/54, directory code 0/54). These two independent hashes over the same string are the acceptance test for a candidate long name.

## 2. The level record (DDF class 8)

2.1 Size 480 + 4N bytes, with N at `+0x138` and N trailing name hashes of class-2 or class-3 records of the same DDF (54/54) [C 0x00130160][M]. N = 0 on 18 levels. Purpose of the tail not established [U]; it is not sorted by `+0x68` (1 of 35 levels with N >= 2) [M].

2.2 Ten asset slots at `+0x30..+0x54` with class-8 type table `5, 6, 2, 7, -1, 9, 9, 2, 2, 2` (PS2 VA `0x201308` [C 0x0012FC10]; Xbox VA `0x000E5BB4` [C Xbox 0x0006B4A0]). Type 9 slots are never looked up and keep the raw stored value [corr]. Types 6 and -1 are looked up but get no fix-up. Fix-ups by type: 1 mesh, 2 texture, 3 sound, 4 animation, 5 world, 7 script, 8 font (PS2 dispatch 0x00140548 and 0x00140670 [C]; Xbox 0x000399A0 [C]). A slot tag is an asset hash searched across the resident clumps.

| slot | offset | type | content | presence |
|---|---|---|---|---|
| 0 | +0x30 | 5 | the world section (section 3), in `<code>.CLP` | 54/54 PS2, absent from `_S` and `_T` [M]; 53 Xbox |
| 1 | +0x34 | 6 | placement list (section 14) | 54/54; byte-identical PS2 vs Xbox on 53/53 [M] |
| 2, 6, 8, 9 | | 2, 9, 2, 2 | | zero on all [M] |
| 3 | +0x3C | 7 | level script: an AMX image starting at section `+0x60` (magic 0xF1E0 at +0x64, defsize 0x18) [C 0x00120188][M 54/54] | 54/54 |
| 4 | +0x40 | -1 | voice directory: 68-byte records (64-byte NUL-padded name of a `.vag` or `.anm` asset, u32 offset) [M 52/52] | 52/54 |
| 5 | +0x44 | 9 | raw value; a `va1.clp` tag on 18 levels (Xbox verifier) | non-zero on 18 |
| 7 | +0x4C | 2 | water texture, 64 x 64: PS2 BosTexture shape (5,456 B), Xbox P8 (5,176 B, flags 0xC044 for E897E1CA or 0x4044 for 30FCAC28, data offset 0x38; the indices sample alpha 240 or 254) [M] | all levels; tag E897E1CA on 49 and 30FCAC28 on 5 of the 54 level records, on both consoles [M; corr S5 2026-10-12: an Xbox verifier note had E897E1CA on every Xbox level]. Resolve the tag, never hard-code it |

2.3 Other fields: `+0xBC` water-simulation buffer count (0x12B0 bytes each) [C 0x001ABD08][M: 0 on 26 levels without water; 3 waterless levels also non-zero, corr]; `+0xC0..+0xC2` color bytes for a `charDirectional_LightD` placement [C 0x00150FF0], the world vertex color's ambient term A (17.3): (20, 20, 10) on CRB_1a, 0 on the other 53 levels [C 0x001511B0..0x00151238, emulated; V-LIGHT 2026-10-12]; `+0xC4..+0xF4` water parameters [C 0x001AC5C0]; within that range, `+0xD0..+0xD3` is the level's static ambient R, G, B, A (0x80 = 1.0), copied into the level object's `+0x134` at level start (0x00171B6C) and sent to VU1 as the vertex color base every frame (0x0016ED00); its A byte is the world texture's vertex alpha Af (17.2) and its RGB the vertex color base B (17.3), unless the start script overrides them [C, emulated; V-ALPHA and V-LIGHT 2026-10-12]; the stored values are identical on both consoles: RGB (128, 128, 128) on 16 PS2 levels, darker than 0x80 on every channel on 36, above it on a channel on BRDG_1 and PIT; A 0x80 on 33 levels, 0x6E on 13, 0x64 on 6, 0x78 on RESD_2, 0x46 on RINS_3 [M S10]; on Xbox the water tint is `+0xC8` / `+0xE8`, with `+0xCC` / `+0xEC` under element flag 0x1000, top byte alpha (Xbox verifier note) [U for PS2]; `+0xF8` fall height (an actor below it is treated as fallen) [C 0x0013C308]; `+0x190..+0x1D0` sound tags [C]. ALL.DDF copies equal the level copies except bytes `+0x13C..+0x13F` on the 36 tailed records (a runtime pointer slot) [corr]; the engine reads the level's own DDF.

## 3. The world section (type 5)

3.1 Shared by both consoles. On 53 levels every non-offset header field equals across the discs except the element count (43/53) and `+0x60` (50/53) [M]. Offsets are relative to the section start; the loader adds the section base to header `+0x04, +0x18, +0x20, +0x24, +0x38, +0x4C, +0x54, +0x64`, to `+0x6C` when non-zero, to each cell-table entry, to each ground record's `+0x0C`, to every element's `+0x00`, and to element `+0x04` when non-zero (then fixes it up as a texture) [C 0x001A8E88; C Xbox 0x000886A0]. An offline reader resolves offsets directly. Header length: PS2 0xB8 (0x70..0xB4 zero), Xbox 0x80 with 0x80..0xB7 zero; every field below is at the same offset on both.

| off | field | status |
|---|---|---|
| 0x00 | element count N | [C][M] |
| 0x04 | kd-tree root (section 11) | [C 0x001AF0C8, 0x001AEB28] |
| 0x08, 0x0C | ground-grid origin in 160-unit cells | [C 0x001A92A8] |
| 0x10, 0x14 | ground-grid columns, rows | [C] |
| 0x18 | ground cell table: columns x rows offsets, each to an s16 record-index list ended by -1 | [C] |
| 0x1C, 0x20 | ground record count, records of 28 bytes (section 12) | [C] |
| 0x24 | element array, N x 80 bytes | [C] |
| 0x28, 0x2C | origin of the 24-unit region at 0xB8 (measured relation only) | [U] |
| 0x30, 0x34, 0x38 | width, height, offset of a u16 neighbour-mask grid; dims 0 and offset 0xB8 on every world of both discs, so no code walks it | [C 0x001B0218][M] |
| 0x3C..0x4C | shadow mask (13.1) | [C 0x001AFE20] |
| 0x50, 0x54 | element-group count (0 on all) and 24-byte group records (13.2) | [C 0x001B0218][M] |
| 0x58, 0x5C | lowest, highest texture cell number | [C 0x001A1780] |
| 0x60 | streamed-texture buffers to allocate, 128 KiB each | [C][M] |
| 0x64 | texture cell table (section 9.2) | [C] |
| 0x68 | texture cell size, f32; 720.0 on all levels; the engine substitutes 960.0 for 0.0 | [C][M] |
| 0x6C | automap texture, or 0 (13.4) | [C] |
| 0x70, 0x74 | runtime buffer pointers, zero on disk | [C] |

3.2 Region order and tiling [M]. PS2 (54/54): header, the 0xB8 region, shadow mask, minimap, ground patches, ground records, cell lists, cell table, kd-tree, element array, (empty) groups, VIF packets with the 144-byte water records interleaved, texture cell table ending exactly at the section end; gaps are zero padding. Xbox (53/53): header, 0xB8 region, shadow mask, ground patches, collision records, cell lists, cell table, kd-tree, elements, groups, 128-byte-aligned mesh records with water records among them, texture cell table, automap, index and vertex buffers ending exactly at the section end. Tiling is a consistency check only; the discriminating evidence for each structure is cited where it is defined.

## 4. World elements (80 bytes, header +0x24)

| off | type | meaning |
|---|---|---|
| 0x00 | offset | PS2: the element's VIF packet. Xbox: a 16-byte mesh record. Flag 0x80: a 144-byte water record on both [C][M] |
| 0x04 | offset | embedded texture, 0 = none; zero on every element of both discs [M] |
| 0x08 | u32 | PS2: packet length in 16-byte qwords (the DMA REF size). Xbox: 1, or 0 on water (two-way on 78,167) [C][M] |
| 0x0C, 0x1C, 0x2C, 0x42..0x4F | | zero on all [M] |
| 0x10 / 0x20 | f32 x3 each | bounding-box minimum / maximum, world units [C][M] |
| 0x30 | u32 | byte offset of the element's texture descriptor in its cell chunk (9.3) [C][M] |
| 0x34 | s16 | texture cell number, 0 = none [C][M] |
| 0x36, 0x38, 0x3A | s16 x3 | element position (px, py, pz) in quarter world units [C][M] |
| 0x3C | u16 | flags (4.1) |
| 0x3E | s16 or u16 | flag 0x0001 clear: cosine x 32767. Set: bits 0..2 are the rotation code; bits 3..15 are leftover data not read by the draw [C][M] |
| 0x40 | s16 | sine x 32767 (leftover on flag-0x0001 elements, not read) [C][M] |

Counts [M]. PS2: 81,291 elements (81,106 in C levels plus 185 in T_GAZ); 80,213 drawable; 1,078 water (flags exactly 0x0081); 79,449 textured; 764 untextured drawable (cell 0, `+0x30` 0). Xbox: 78,167 elements over 53 levels; 77,106 non-water; 1,061 water; 76,342 textured; 764 untextured (751 in RINS_1/2/3/B, 10 in RESD_B; 762 have all-zero UVs). On the 43 levels with equal counts (64,406 elements), cell, position, flags, rotation and tail are byte-identical across consoles, bounds on 64,396, and the descriptor index ((`+0x30` minus 0x40) divided by the platform stride) on 62,589/62,589 [M].

4.1 Flags. Occurring on disk: 0x0001, 0x0002, 0x0010, 0x0080, 0x0400, in the combinations 0x1, 0x2, 0x11, 0x12, 0x81, 0x401, 0x402; exactly one of 0x0001 and 0x0002 is set on every element of both discs [M]. Draw meanings [C 0x001AD800; C Xbox 0x0008BB80]: 0x0001 axis-aligned rotation code; 0x0002 marks the cosine/sine form (not tested by the draw); 0x0010 second, environment-mapped pass with `envtex.tex` (PS2 global clumps; Xbox `sfx.clp`); 0x0040 mirror variant of the free rotation (unused); 0x0080 water; 0x0100 one-shot runtime flag; 0x0200 alternative mode (unused); 0x0400 alpha-tested cutout (section 17); 0x0800 drawn as a named model (unused in retail); 0x1000 second water colour set (unused); 0x2000 hidden.

4.2 Sharing [M]. PS2: 6,505 distinct VIF packets serve 80,213 drawable elements; every texture descriptor is referenced by exactly one element (79,449/79,449); elements sharing a packet always bind textures of identical size (4,661 shared packets). Xbox: 6,392 distinct mesh records serve 77,106 elements; each descriptor referenced once (76,342). Geometry is shared; texture, rotation and position belong to the element.

## 5. Element placement (both consoles)

5.1 World position of a vertex with stored local value v = (vx, vy, vz) and element position p = (px, py, pz), both integers in quarter units: first add, q = v + p; then rotate q in the XY plane with R; then divide all three components by 4. z is never rotated. [C 0x001AD800 with 0x00147418 (the world view matrix is the object matrix with its 3x3 scaled by 4.0) and the VU1 ITOF4 conversion; C Xbox 0x0008BB80 and 0x0008CC90 (view pre-scaled by 0.25)]

5.2 R, flag 0x0001 clear: c = s16(`+0x3E`) / 32767, s = s16(`+0x40`) / 32767; x' = c x minus s y, y' = s x + c y. With flag 0x0040 (unused) the engine maps (x, y) to (c x + s y, s x minus c y), the rotation applied to (x, minus y) [C].

5.3 R, flag 0x0001 set: r = bits 0..2 of `+0x3E`; s0 = minus 1 when bit 0 is set, else 1; s1 = minus 1 when bit 1 is set, else 1. Bit 2 clear: (x', y') = (s0 x, s1 y). Bit 2 set: (x', y') = (s1 y, s0 x) [C]. Codes 1, 2, 4 and 7 have determinant minus 1 (mirrors). They are applied as stored by the game and BMT; VTWR_1 element 861 (code 1) is a floor stencil whose text reads correctly only that way [M, V-HAND verifier].

5.4 Evidence (discriminating) [M]. Vertices inside the element's own stored box: PS2 C levels 80,027/80,028 within about 1 unit (78,204 at a strict 0.25, 362 elements sit at 0.926) [corr], T_GAZ 185/185; Xbox 77,105/77,106 within 1 unit (75,313 within 0.25, inclusive, strict or over indexed vertices only alike; corr S5 2026-10-12: the 73,682 first written did not reproduce). Rival rules: rotate then add (R v + p)/4 fits 19,804 Xbox elements, the 19,716 identity elements plus 88 rotated ones it moves by 2 units or less, and 0 of the 57,301 it moves further (PS2 fails on every rotated class); no rotation 19,785 (Xbox); /16 scale 144 PS2 elements at 0.25, and 111 Xbox elements, 0 of the 57,279 whose box leaves the origin out; v/4 alone 0. The single misfit on each disc is BAR's element with cosine/sine (20298, minus 28988), a non-unit vector (length 1.08): PS2 index 22, Xbox index 23. The engine applies the stored numbers; reproduce them as stored.

5.5 Normals rotate with R and are not translated.

## 6. PS2 element geometry: the VIF packet

6.1 Transport [C 0x001AD800, disassembly 0x001AE8DC..0x001AE944]: the draw sends render state, the element matrix, MSCAL 22, lighting, MSCAL 52, then STROW with the element position as raw sign-extended 32-bit integers (the decompile's float casts are a typing artefact), then a DMA REF of `+0x08` qwords at `+0x00`. The packet is a standard VIF1 command stream.

6.2 Packet prologue [M 80,213/80,213]: three NOPs and a DIRECT with one A+D GIF tag setting ALPHA_1, TEST and, on flag-0x0010 elements, ALPHA_2; values follow the flags exactly (17.1). 156 flag-0x0010 packets (flags 0x11 x152, 0x12 x4) also contain a mid-stream FLUSH, two NOPs and a second DIRECT resetting the non-0x10 state, followed by 1,707 program-70 batches [corr]. NOPs also pad between batches. Every packet walks exactly to its qword length [M].

6.3 Batch grammar, exact on all 64,919 distinct batches (456,879 counting every element reference) [M]. Every UNPACK uses the FLG bit (addresses relative to TOPS).

| step | command | VU address | content |
|---|---|---|---|
| a | ITOP n | | n pool vertices (maximum 41) |
| b | STMOD 1, UNPACK V3-16 signed, n | 0 | positions; offset mode adds the STROW row (element position) |
| c | STMOD 0, UNPACK V3-8 signed, n | n | normals |
| d | UNPACK V3-16 unsigned, n + 2 | 2n | strip triples (6.4) |
| e | UNPACK V4-16 unsigned, 1 + k | 3n + 2 | first qword's x = k, then k extra-copy qwords |
| f | UNPACK V4-32 unsigned, 1 or 2 | 3n + 3 + k | GIF tag(s) |
| g | MSCAL 70 (one tag) or MSCAL 72 (two tags) | | |
| h | STCYCL CL = NREG, WL = 1; UNPACK V2-16 unsigned, NLOOP | 129 | this batch's UVs, one per OUTPUT SLOT |
| i | STCYCL 1, 1 (or FLUSH plus DIRECT, 42 batches) | | |

The UV unpack after the MSCAL belongs to the batch whose program just started: the program writes its output to the other half of the VU double buffer at base + 0x81 (input buffers at VU 0x100 and 0x27B, set by VIF BASE 0x100 and OFFSET 0x17B in the `.vutext` DMA chain), where TOPS points after MSCAL [C VU1 1384..1389; EE 0x001DBF08..0x001DBF13][M UV count equals NLOOP on every batch]. Input never exceeds 128 qwords [corr].

Programs [M][C VU1]: MSCAL 70: one tag, NREG 3, registers UV, RGBAQ, XYZF2, PRIM 0x15C (triangle strip, Gouraud, textured, alpha blend enabled, UV addressing) on 404,556 batches and 0x11C (no blend) on 1,198. MSCAL 72 (only inside flag-0x0010 elements, 51,125 batches): two tags, NREG 4: (UV, NOP, RGBAQ, XYZF2) PRIM 0x15C and (NOP, UV, RGBAQ, XYZF2) PRIM 0x35C (GS context 2). The stored UVs land in the first register position and feed the base pass; the program computes the second pass's environment UV itself.

6.4 Strip assembly [C VU1 1411..1434 (program 70), 1672..1704 (program 72), 1435..1461 (extra copies)][M]:
- Output slots 0 .. NLOOP minus 1 (NLOOP from the first GIF tag). A control value names slot (value AND 0x1FF) divided by NREG; values are NREG times slot on NREG 3 and NREG times slot plus 1 on NREG 4; bit 15 is the slot's no-kick (GS ADC) flag. Bits 9..14 are zero on all 53,139,597 values [M].
- The triple loop is software-pipelined two iterations deep: triple j (j >= 2) carries pool vertex j minus 2. Triples 0 and 1 are fill entries, (3,0,3) on every program-70 batch and (5,0,5) on every program-72 batch [M], and carry no vertex.
- For each triple (a, b, c), in this order: first copy slot b into slot c (the slot's position and colour, which identify the source pool vertex), with c's bit 15 as slot c's flag; then place the triple's pool vertex into slot a with a's bit 15 as its flag. When b equals c (8,964,408 triples, mostly (a, 0, 0)) the copy changes nothing but slot c's flag [M].
- Then each extra-copy qword (x, y, z, w) copies slot x into slot y and slot z into slot w, both sources read before either destination is written, each destination taking its own bit 15.
- UVs do not move with copies: slot i's UV is the i-th UV of step h.
- Triangle i (i >= 2) is slots (i minus 2, i minus 1, i) and is drawn when slot i's final flag (bit 15 of the last value written to it) is clear.
- Controls [M]: this replay leaves every slot defined and never copies from an undefined slot on 64,919/64,919 distinct batches; reading triple j as pool vertex j fills 0/64,919; dropping every copy fills 5,591 of 64,919, and so does reversing the copy (measured 2026-10-11; the 3,132/27,347 first written here did not reproduce). 18,771,862 drawn C-level triangles, 3,046,280 repeating a pool index (drop those).
- At run time the VU clip path can set extra flags; a static replay ignores clipping [C VU1 1531..1563].

6.5 Values [C VU1][M]: positions V3-16 signed (world rule 5.1). Normals V3-8 signed, divide by 127; lengths cluster at 127 to 129; 36,175 world normals are zero-length and about 40 are short [corr]. UVs V2-16 unsigned are GS texel coordinates with 4 fractional bits: u = U / (16 x width), v = V / (16 x height), width and height from the bound descriptor, v grows downward. All 24,897,444 world UVs of all 54 levels lie inside [0, 16w] x [0, 16h] (maximum ratio 0.99990); read as whole texels, 0 of 79,449 elements fit [corr]. No vertex colours are stored: the VU computes RGBA from normals and per-element lights (up to four, chosen by 0x00170290), or writes one constant in its unlit path [C].

## 7. Xbox element geometry

7.1 Mesh record (16 bytes, at element `+0x00`): i32 vertex-block offset, i32 vertex count, i32 index-buffer offset, i32 index count. The loader negates the vertex count once loaded (positive on disk) [C Xbox 0x000886A0]. Records sit on absolute 128-byte boundaries (6,392/6,392) [M]. Controls [M S5]: rival strides 12, 20, 24 and 32 tile 0 records, the `+4`/`+12` fields swapped 1, the loader's negated count read as stored 0 (the count is positive on all 6,392).

7.2 Vertex block: u32 byte length (= 16 x vertex count on 6,392/6,392), then 16-byte vertices: SHORT3 position (quarter units, rule 5.1), NORMSHORT3 normal (divide by 32767; unit within 1% on 2,324,080 of 2,329,616, zero on 5,463 and 73 others of raw length 118 to 27,940, 55 of them below 16,384 [corr S5 2026-10-12: zero on 5,468 was first written]), NORMSHORT2 UV (0..32767) [C Xbox 0x0008F9D8 vertex declaration][M]. Index buffer: index-count u16 values; maximum index = vertex count minus 1 on all [M].

7.3 Draw: stream stride 16, primitive 6 (NV2A triangle strip) over the whole index count [C Xbox 0x0008BB80]. Triangle i (i >= 2) is indices (i minus 2, i minus 1, i); a triangle repeating an index is a stitch. 2,217,920 real triangles [M]. The index count is a multiple of 3 on only 2,387 of 6,392 records (not a list); no record keeps no triangle; no 0xFFFF restart index [M S5].

7.4 Xbox world UVs address the power-of-two texture the engine creates: texel x = u / 32767 x pow2(width), texel y = v / 32767 x pow2(height), origin top-left. On non-power-of-two widths, u never exceeds width / pow2(width) by more than one texel (75,961/75,961) and the maximum reaches it within 2 texels on 69,993 (v: 76,340 of 76,342); control: within 2 texels of the padded width on only 9,562 [M] (re-measured 2026-10-11; the first figures, 70,367 and 9,936, are both 374 higher and no reading reproduced them; the conclusion stands).

## 8. Winding carries no facing (both consoles)

Triangle order inside a strip is self-consistent, but its facing against the stored normals splits about 50/50 between strips and is not predicted by parity, by parity reset at stitches, or by strip start [corr: PS2 49.7% per triangle, 46.8% per strip; Xbox 130,396 agree vs 134,306 oppose of 266,374 sub-strips; models 48.8% / 46.6%]. On flat triangles the face normal is parallel to the stored normal (|cos| above 0.95 on 98.8%) but the sign splits evenly [M]. The PS2 microcode has no backface test [C VU1]. The Xbox cull state was not traced [U]. Orient each triangle from its vertex normals, and draw double-sided.

## 9. Level textures: the streamed pack

9.1 Location: the section of `<code>_T.CLP` whose tag is the asset hash of the long name lower-cased plus `.tex` (`bar.tex`, `crater_1.tex`) [C 0x001A1780 with strlwr 0x001C8428; C Xbox 0x000851E0][M 54/54 PS2, 53/53 Xbox]. The `_T` clump otherwise holds `<long>.hsh` and on some levels the `.vat` voice bank, which is larger than the pack on one PS2 level [M].

9.2 Cells: a world point (x, y) lies in column floor(x / size) + 50 and row floor(y / size) + 50 (floor, not truncation; size = header `+0x68`); cell number = row x 100 + column [C]. The cell table (header `+0x64`) has one 8-byte entry (u32 offset into the pack, u32 size; size 0 = none) per cell number from `+0x58` to `+0x5C`, indexed by cell minus `+0x58` [C]. Entries outside the level's column window are (0, 0) [M]. The pack opens with 2,048 zero bytes; chunks start on 2,048-byte boundaries, follow in cell order, and the last ends exactly at the section end [M both]. PS2 2,816 chunks (632 empty), Xbox 2,696 (606 empty); empty means a chunk holding no descriptor (K = 0) [M]. An element's cell contains its box centre on 78,857 of 79,449 PS2 elements (Xbox 75,765 of 76,342; control with the translation 20,482) [M]; the others name a neighbour, so always use the element's own `+0x34`. The engine streams the 3 x 3 cells around the camera into 128 KiB segments; an offline reader reads each chunk whole.

9.3 Chunk and descriptor [C 0x0019F1D8, 0x001A0CC0; C Xbox 0x000838B0][M]: chunk `+0x00` u32 descriptor count K, `+0x04..+0x3F` zero, descriptors from `+0x40`. The element's `+0x30` is the descriptor's byte offset in the chunk.

| | PS2 descriptor (stride 0x40) | Xbox descriptor (stride 0x38) |
|---|---|---|
| width, height | u16 +0x00, u16 +0x02 | u16 +0x00, u16 +0x02 |
| flags | u32 +0x08 = 0x10C on all | u32 +0x04 = 0x10C on all |
| data offset (relative to the descriptor) | u32 +0x10 | u32 +0x08 |
| other | +0x04 u16 unknown [U]; +0x06 zero on disk; +0x0C TEX0 low word (PSM 0x13 PSMT8, TW = TH = 10); rest zero | +0x0C..+0x37 zero |

9.4 Compressed data (same on both consoles) [C 0x001A0CC0; C Xbox 0x00084710][M]: at the data offset, a u32 palette-block offset (relative to the descriptor), then block groups: four signed bytes x0, y0, x1, y1 (an inclusive rectangle of 16 x 16-texel blocks) followed by one u32 block offset (relative to the descriptor) per block, rows y0..y1 outer and columns inner; a group whose first byte is 0xFF ends the list (it may be the chunk's last byte). Blocks stay inside the ceil(w/16) x ceil(h/16) grid; many textures omit blocks (PS2 41,698 of 79,449 textures are partial), and omitted blocks are never sampled (Xbox UV-centroid test, 14,957,599/14,957,599). Palette blocks are shared within a chunk.

9.5 Palette block: 256 entries of 4 bytes (R, G, B, A); at `+0x400` a 2,048-byte context table (8 bytes per previous index value); at `+0xC00` a u32 symbol count S, then S 16-bit symbols, then 18 i32 first-index entries and 17 i32 largest-code entries indexed by code length (lengths 1..16 occur), so a block is 0xC04 + 2 S + 140 bytes [M: the next structure begins exactly there on 44,126/44,126 PS2 and 43,195/43,195 Xbox palette blocks, and the 17 + 18 split decodes no descriptor; corrected 2026-10-11 from "18 and 18", whose eighteenth largest-code entry is the first word of what follows].

9.6 Block decoding (256 texels, one per position of the 16 x 16 block in row-major order) [C 0x001A0CC0, disassembly 0x001A14A4..0x001A14E0; C Xbox 0x00084710]:
- Bits are read most-significant first from consecutive little-endian 16-bit words starting at the block offset.
- A code has the smallest length L whose next L bits, as an unsigned number a, do not exceed the largest code for L; the symbol is entry a + first-index[L].
- Symbol below 0x100: the texel is that palette index.
- Symbols 0x100..0x104: copy the texel 1, 16, 17, 15 or 2 positions earlier in this block (signed byte table at PS2 VA 0x20ADA0 and Xbox VA 0x000FA6C4: minus 1, minus 16, minus 17, minus 15, minus 2).
- Symbol 0x105 or above: the texel is context-table byte (symbol minus 0x105) + 8 x previous, where previous is the last texel decoded in this block (0 at the block start).
- Placement: block (bx, by) texel i goes to (16 bx + i mod 16, 16 by + i div 16) [C: the PS2 upload table maps each PSMCT32 byte to row-major PSMT8 index; M: seam ratio 1.02 row-major vs 3.54 transposed; Xbox and PS2 index images are byte-identical on 2,623 of 2,675 paired textures].
- [M] PS2 3,177 sampled textures (196,199 blocks) and Xbox 3,146 descriptors decode with 0 errors; every Xbox cell's furthest consumed byte is exactly the cell end (78/78). The behavior of a back-copy reaching before the block start is not established [U]; treat it as malformed.

9.7 Palette order and alpha:
- PS2 stores the palette in GS CSM1 order: logical index i is at stored position i with bits 3 and 4 swapped (BosGsLayout.Csm1ClutIndex) [C 0x001A0CC0 uploads it as a 16 x 16 PSMCT32 image].
- Xbox stores it linearly and reads it linearly [C Xbox 0x00084710]. Cross-check [M]: Xbox entry i equals PS2 entry at swap34(i) on 2,643 of 2,675 paired palettes (identity order 50); decoded colours agree 99.03% with the CSM1 lookup against 52.95% linear [corr: the dirty-room 99.18% / 60.8% did not reproduce].
- PS2 palette alpha lies in 0..0x80 on every decoded palette [M]. Xbox alpha = 0 when the PS2 alpha is 0, else 2a minus 1, on 676,608/676,608 entries [M]. What alpha means depends on the draw path and is settled in section 17 (V-ALPHA and OBJ-ALPHA, 2026-10-12).
- Xbox only: the upload boosts saturation, each of R, G, B becoming (c minus mean) x 1.3 + mean + 0.5, truncated and clamped, mean = (R + G + B) x 0.33333334, alpha untouched [C Xbox 0x00084710]. The disc bytes are the unboosted colours.

## 10. Water elements (flag 0x0080)

PS2 1,078 and Xbox 1,061 elements, flags exactly 0x0081, no geometry [M]. Element `+0x00` points to a 144-byte record: four s16 neighbour element indices (slot 0 = minus y, 1 = plus y, 2 = minus x, 3 = plus x, minus 1 = none, all links reciprocal on PS2 3,070/3,070), a runtime pointer at +0x08 (zero on disk), 4 zero bytes, and 128 bytes at +0x10 that a debug mode fills with 0xFF (meaning not established) [C 0x001AC308, 0x001AC5C0][M]. The engine draws a 31 x 31-vertex grid (961 vertices, 2,038 strip indices) over a square with corner (round(minX), round(minY)), side round(maxX minus minX) (the X extent for both axes), at height pz / 4, alpha blended (Xbox SRCALPHA, INVSRCALPHA, no depth write), textured with level slot 7 and tinted from the level record (2.3), with a run-time ripple simulation [C 0x001AC6B8; C Xbox 0x0008B4A0]. Only 711 PS2 tiles are exactly 120 x 120 [corr]. A static rest state is a flat translucent quad over that square. How the texture repeats over the grid is not established [U].

## 11. kd-tree (header +0x04)

A node opens with a u16 tag. Bit 15 clear: a leaf, the tag is a count k followed by k u16 element indices. Bit 15 set: a 12-byte split; bits 0..11 the axis (0 x, 1 y, 2 z); s16 `+2` the first child's upper bound, `+4` the second child's lower bound, `+6`, `+8` the subtree's z range, all in units of 4; the first child follows at `+12`, the second at node `+10` + 2 x s16(node `+10`). Bit 14 marks a subtree holding a water element [C 0x001AF0C8, 0x001AEB28; C Xbox 0x0008C6E0, 0x00087970][M: every element in exactly one leaf on all levels of both discs; bounds and the bit-14 rule hold on every split, PS2 20,173 and Xbox 19,264]. A renderer that does not cull can ignore the tree.

## 12. Ground (walkable height) patches

Point query [C 0x001A92A8; the Xbox query's address is not established: 0x00085EA0, cited here before, reads as the rectangle gather, the twin of the PS2 0x001A9608 (S7, 2026-10-12)]: ground cell column floor(x / 160) minus origin X, row likewise; the cell's list gives 28-byte records:

| off | field |
|---|---|
| 0x00..0x06 | s16 x0, y0, x1, y1: the record's world rectangle (encloses the rotated footprint, typically with a 4 to 8 unit margin; not universal) [corr] |
| 0x08 | runtime query stamp, zero on disk |
| 0x0C | offset of the patch |
| 0x10 | u16 flags: bit 0 mirrored local frame; bit 1 disabled (none on disk); bit 2 not established (20,986 records) [U] |
| 0x12, 0x14 | s16 patch origin (ox, oy) |
| 0x16 | s16 base height |
| 0x18, 0x1A | s16 cosine, sine x 32767 |

Local frame: dx = x minus ox, dy = y minus oy; u = dx cos + dy sin; v = minus dx sin + dy cos (bit 0 clear) or dx sin minus dy cos (bit 0 set). Sample column floor(u / 4) minus X0, row floor(v / 4) minus Y0. Patch: s32 X0, Y0, width, height (samples), s16 `+0x10` (meaning not established), s16 `+0x12` (the highest sample height on 4,023 of 4,289 non-empty patches), then width x height s16 samples row-major. Height = (sample arithmetically shifted right by 4) + base; sample bit 0 marks an obstruction; samples with bit 0 or 1 set are skipped by the radius floor search 0x001A98A0. The point query returns the highest matching height. 69,938 PS2 records share 4,359 patches [M].

The query as read [C 0x001A92A8, S7 2026-10-12: capstone and the decompile; `TestOutput/bos-s7-collision-20261012/scratch/out/disasm_001A92A8.txt`]: the cell is floor(x x 0.00625f) minus `+0x08` (float 0x3BCCCCCD, floorf 0x001C1A50, cvt.w.s), likewise y and `+0x0C`, no ground outside the grid; the cell index is row x columns + column; the cell's s16 list is walked in order; a record with flag bit 1 is skipped; the rectangle test is INCLUSIVE (x0 <= x <= x1, y0 <= y <= y1); c = cos x K and s = sin x K with K = float 0x38000100 (2^-15 (1 + 2^-15), 1/32767 to float precision), every product a separate mul.s and every sum a separate add.s or sub.s (no madd); u x 0.25 and v x 0.25 are floored and the sample must lie in the patch; the height is (u16 sample << 16) >> 20 + base, the low four bits NOT tested, so an obstruction sample answers like any other; best = h when h > best (strictly greater) from -1,000,000, returned when best >= -100,000, else 0.0. So a sample holds over its whole cell [4i, 4i + 4) for the query, and the terraced field (one flat square per sample) is the surface that reproduces it. [S] The EE FPU rounds toward zero, so a point exactly on a positive sample or cell edge of an axis-aligned record reads the lower sample (32767 x K is 0.99999994 toward zero, 1.0 to nearest) [M: the two roundings split on 148 placements, and the stored z side with toward zero 104 to 5, 80 to 1 on the 99 positions]. 0x001A9C20 returns blocked (1.0) when a bit-0 sample lies within the radius (the obstruction meaning; decompile only). Ground tables [M S7]: PS2 69,938 records over 4,359 patches (70 empty, 135 records on them), Xbox 67,088 over 4,268; flag bit 0 (mirrored) on 7,789 / 7,102, bit 1 on 0, bit 2 on 20,986 / 20,138; 3,909,080 distinct-patch samples, 901,118 with bit 0, 35,886 with bit 1 (441 both); 472 patches flat; 20 records' (cos, sin) are off unit by more than 2/32767. Interpolated height fields fit the placements worse than the terraced one (17,355 to 17,372 within 0.5 with vertices at 4i + 2) and prefer the wrong center.

## 13. Other world tables

13.1 Shadow mask [C 0x001AFE20, Xbox 0x00087F80/0x00087FC0]: one bit per 12-unit cell; cell column floor(x / 12) minus 1 minus origin; stored in 16 x 16-cell tiles of 32 bytes, tile index (row div 16) x (width div 16) + (column div 16), bit index (row mod 16) x 16 + (column mod 16). The engine's 3 x 3 weighted sum (clamped to at least 1, times 0.25, 1.0 outside) scales character directional light. Not drawn geometry.

13.2 Element groups (24 bytes: u32 first element, s16 count, u16 flags, s16 x, y, z, s16 cos, sin, s16 ground record, 4 bytes) move runs of elements at level start [C 0x001B0218]; count 0 on every retail world [M].

13.3 The region at 0xB8 (PS2 and Xbox) holds u32 cells with only the low byte non-zero and an origin related to header `+0x28/+0x2C`; no code reader was found, and the neighbour-mask reading is not established [corr][U]. Keep raw.

13.4 Automap (header `+0x6C`, present on every level). Xbox: an ordinary P8 texture (BosXboxTexture) [M 53/53]. PS2: a 4-bit texture (flags 0x2450, PSM 0x14), GIF offset 0x80 or 0x40, a 16-entry CLUT as an 8 x 2 PSMCT32 image, then texels either as one direct PSMT4 transfer (10 levels) or as PSMCT32 transfers in GS block layout (44 levels, layout not decoded) [M][U]. Mapping [C 0x001B2910, 0x001B07B8, 0x001B05C0]: column = (x minus cx) x 0.12 + trunc(w / 2); the stored picture's row increases with plus y. cx, cy are the centre of the union of all element boxes and the world origin (the min/max accumulators start at 0) [corr]. 0.12 texels per world unit. The map turns with the camera: map up = the camera forward, map right = the 3D view's right, so it is a view from +z (16) [C 0x001B07B8, emulated 40/40]; only while the camera faces +y is +y drawn up with +x to the right.

## 14. Object placements (record slot 1)

14.1 Layout [C 0x001517B8, 0x00150E40, 0x00150D68][M 54/54, 33,645 entries]: s16 entry count E, u16 flags (bit 1 set by the engine after fix-up, zero on disk), u32 string-pool offset; from `+0x08` E entries of: s32 name offset into the pool (negative = none), s16 entry size, s16 angle, f32 x, y, z, then s32 property offsets ended by a zero dword. Entry size = 20 + 4 x (properties + 1) on all; the walk ends exactly at the pool; every offset lands on a pool string start; the pool ends at the section end. Properties are NUL-terminated `key=value` strings; 659 are a bare `}` and 11 more write `-` where `=` belongs (`attackDelay-40` once in CRB_3, `ai-DuckAndCover` ten times in DCKS_2) [M; corrected 2026-10-12: the earlier 670 counted every property without `=`]. Positions are f32 WORLD units (not quarter units); 33,619 lie inside the level's element extent in x and y, 33,526 in x, y and z [M; the z count added 2026-10-12, V-OBJ investigator and verifier].

14.2 Angle: a 16-bit binary angle, 65,536 per turn; the engine uses cos and sin of angle x 2 pi / 65536 [C 0x0013A2A8, 0x0013A360, 0x0013A380] and stores it at object `+0xF0` [C 0x0017FBD8]. A placed object is drawn as world = p + s Rz(phi) (v / 16) with
phi = 2 pi (a + 0x4000) / 65536: one rotation about +z (turning +x toward +y, the sense of world elements, 5.2), a quarter turn
added to the stored angle, the angle not negated; matrix rows (the images of model x, y, z and the origin) s(cos phi, sin phi, 0),
s(-sin phi, cos phi, 0), (0, 0, s), and the stored position exactly, no centre or pivot subtracted [C 0x00182420, 0x00139710
axis 2, 0x00139F38, 0x00177200 (C = M x object view); Xbox FUN_0004DD80, FUN_0006FE70; investigator and independent verifier,
2026-10-12, TestOutput/bos-vobj-20261012 and bos-vobj-verify-20261012]. Object `+0xF2` (a second angle) and the build's
forward-offset term are dead for placements. The engine's heading (cos a, sin a) is model -y (0x0013CD90, and the build's own
forward offset); actor bind poses face it (toes to -y on 39 of 45 upright meshes) [M]. Every class 0 and class 1 constructor
calls 0x0017FBD8 first and shares draw slot 0x00182420 (20 of 20 vtables). Controls [M]: object vertices within 0.25 of a world
vertex, code 50,248 against the sign flip 35,023 (201 to 7 on the 1,767 placements the flip turns) and no quarter turn 974
(2,291 to 16); an independent free per-placement angle fit agrees (255 to 0 where the flip turns the object); 322 of 565 doors
meet their frame's walls under the code and 0 under any quarter-turn rival. The containment count (placed boxes inside the
element extent) is BLIND to rotation (6,892 to 6,895 for every rival), and the door test to the sign and half turns (546 of 568
doors lie within one angle unit of a quarter turn, all within four). Data anomalies drawn by the rule, not fitted: Tarp_4016
(all 8 placements fit "no offset"), CYCLE_40_VOff_* and WIN_VaultLab_Wall on quarter turns (fit the half turn).
Classes 2, 3 and 13 spawn through the class jump table at 0x00202F20 (class 2 -> 0x001A64E8; 3 -> 0x00187F28 when `+0xC0` is 0,
else 0x0012B020; 13 -> 0x0016DBF0), each forwarding the position and angle unchanged into 0x0017FBD8 and storing no position,
angle or scale after it; class 12 (0x0019E6D8) passes angle 0 to the base and stores the placement angle at `+0xF0` itself
(0x0019E738); classes 7, 8 and 9 spawn nothing [C 2026-10-12, S9]. Class 0 spawns through 0x0013BBD8, or 0x00187240 (record
flag 0x400, 204 placements), each calling the previous constructor first with the position and angle unchanged and storing
no position, angle, scale, mesh or texture after it; both actor vtables (0x001FD160, 0x001FE9E8) hold 0x00182420 at `+0x12C`,
the render 0x0013D400 at `+0x1C` and 0x0013EA08 -> 0x00184690 (visible mask = the complement of mesh `+0x08`) at `+0x3C`
[C S9b]. Placement controls [M S9, S9b]: drawn vertices inside the element extent widened by 0.5: 7,755 of 7,799 PS2 objects
(Xbox 7,657 of 7,701) and 2,531 of 2,568 actors (Xbox 2,467 of 2,501), against 3,298 and 956 for the unit / 4 rival, which
still scores 7,617 and 2,543 in x and y alone (only z discriminates the unit); object vertices coincident within 0.25 with a
world vertex: the code 53,153, the sign flip 36,340, over 922,362; actors facing open space (five rays from mid height along
model -y): the code beats the sign flip 1,217 to 680, no quarter turn 1,701 to 772, a half turn 1,660 to 818. ⚠ The soles'
floor contact cannot see the yaw (229 against 191, ties 1,548).

14.3 Names: widened to UTF-16, name-hashed, looked up in the LEVEL `.DDF` only [C 0x00150FF0, 0x0012FD20]. Handled before the class dispatch: `Player1`, `charAmbient_Light`, `charDirectional_Light`, `charDirectional_LightD` (for the three light names x, y, z are a colour or direction, not a position), `waypoint`, `routepoint`, `Trigger`, `poketrigger` [C]. `landmine` is NOT special: it is a class-13 record spawned through the class switch [corr]. Census [M, corrected]: 20,443 special, 12,874 resolved to level DDF records (class 1 world object 7,231, class 0 actor 2,568, class 6 effect 2,096, class 3 item 612, class 13 trap 197, class 2 weapon 149, then 11, 5, 10, 12), 328 unresolved and silently ignored by the engine (`Ambient_Light`, `Directional_Light`, `Directional_LightD` and their `2` variants once per level, plus 4 `creature_mutant_blob_boss_mouth`). 97 class-2 placements also name records whose `+0x30` is 0 (both discs) [M S9]. The 2,568 class-0 placements name 160 records (816 to 1,288 bytes; flags 0x200 on all, 0x400 on 204, 0x1 on none); every actor mesh and texture lies in the level clump [M S9b].

14.4 z is authored: within 0.5 of the ground query on 17,774, within 8 on 8,198, farther on 6,974, no ground on 699 [corr], in IEEE arithmetic; in the EE's toward-zero arithmetic 17,873 / 8,202 / 6,930 / 640 [M S7]. Rival sample centers: 4i 17,737 and 4i + 4 17,439 within 0.5 (pairwise against the read cell, 4i loses 1,187 to 1,323 of 5,427 decisive placements, about 2.7 sigma, and 4i + 4 747 to 1,181). Where two or more heights match (7,656 placements) z sits at the highest on 2,783 and at a lower match only on 1,018, but the last-listed rule scores 3,072, so z does not settle the highest-match rule; the code does (slt + movn). The player start's z is re-snapped by a 24-unit radius floor search [C 0x001719A8]; whether other constructors snap is not audited [U]. Player start: the `Player1` entry whose `from` property equals the previous level's long name, else one with `default` [C].

14.5 The placement list is byte-identical across consoles on 53/53 levels [M].

## 15. Object meshes (type 1)

15.1 Which mesh and texture a record uses [C 0x0012F6D0..0x0012FC10 tables at PS2 VA 0x201258..0x201330]: class 0 actor `1,2,2,1,2`; class 1 world object `1,2,2,1,2,2,2,2,2,3` plus a mesh at `+0xB8` and texture at `+0xBC`; class 2 `1,2,2,3,3,3`; class 3 `1,2,2,3` (only when `+0xC0` is 0); classes 4 and 13 `1,2,2,0,1,2,2,1,2,0` (retail fills only slots 0 and 1); class 6 `3,3,2`; class 12 `1,2,2,1,1,1,2,2,2`. A mesh's texture is the first type-2 slot after its type-1 slot [C actor setup; M 2026-10-12, S9 and S9b: PS2 UVs fit inside 16 x (w, h) on 1,058 of 1,175 placed object pairs and 189 of 300 actor pairs; the first count, 407 of 506 against 252 for random textures, was a smaller sample]. The rest exceed it, some by large power-of-two factors; 114 PS2 actor triangle spans hold UV words of 0x8000 or more (small negative values written as u16), which the Xbox twins clamp into the texture (no Xbox actor mesh stores a negative UV). The PS2 wrap mode (the object draw's CLAMP_1) is not established [U]. Xbox object UVs address the power-of-two texture as world UVs do (7.4): the largest u is within one texel of w / pow2(w) on 313 of 313 placed object pairs and 133 of 133 actor pairs with a non-power-of-two width [M S9, S9b]. `+0xC0` is 0 on all 612 placed class-3 records; class 0 slots 2..4 (`+0x38..+0x40`) are 0 on every placed record [M]. The class-3 slot fix-up (0x0012F808) skips a record whose `+0xC0` is not 0 (`bnel` at 0x0012F820): over the 55 DDFs 738 distinct (mesh, texture) pairs, 524 resolving and decoding, against 830 / 616 counted with the skipped records [C, M; OBJ-ALPHA verifier 2026-10-12].

15.1b PS2 type-2 sections [C, M 2026-10-12, texture-pad package]: 107 of the 2,983 texture-shaped sections are 1,616 bytes with a 64-, 96- or 224-byte zero pad after the payload their header declares (`+6` qwords from `+0x10`): the unused rows of one 8 x 8 PSMCT32 block (the fly-swarm textures #CCA91BA3 and #E8C8EA5F, 10 x 10; #1BCBB26E and #E2662366, 8 x 8; #B5A4C73F and #FBBE7388, 1 x 1). The game sends exactly `+6` qwords and never reads the section size (D2_QWC at 0x00138F38 in the upload loop 0x00138F34..0x00138F4C; the send wrapper 0x001B6D98 from 0x0012E058, 0x0012ED9C and 0x001A9104); the 6 tags decode to their Xbox twins' RGB byte for byte. Not textures: the two SFX.CLP placeholders #2B6F780D and #65389D9E (one empty A+D packet, then 1,472 zero bytes; named by no DDF) and the 0 x 0 GLOBAL.CLP #B3D41265. No Xbox type-2 section is longer than it declares (3,686 of 3,686).

15.2 PS2 type-1 sections [C 0x001740F8, 0x001741E8, 0x00174D38, 0x00174138, 0x00177200; M]: s8 `+0x12` submesh count; (count + 1) u32 offsets at `+0x28`, submesh k spanning offsets k..k+1, the last equal to the section size; u64 `+0x08` default hidden-submesh mask (visible = its complement); u16 `+0x10` flags (0x02 variant table, 0x10 second pass with program 68, 0x20 shell normals, 0x40 extra table at `+0x23` x 16); u64 `+0x18` ALPHA_1; u8 `+0x20` ALPHA_2 FIX; u8 `+0x21` variant table qword index (32 entries of u64 show, u64 hide: visible = (visible OR show) AND NOT hide per set variant bit); `+0x13` an attachment hardpoint index into the wearer's 52-byte table at `+0x22` x 16; `+0x00` a mask of the wearer's submeshes this mesh hides. Consecutive visible submeshes draw as one DMA REF. Batch grammar as 6.3 but: no STMOD (positions are absolute model-space values), V4-8 weights at 3n + 2 (m entries), extras at 3n + 2 + m, tags at 3n + 3 + m + k, then, iff flag 0x20, a V3-8 shell-normal set whose VU address is triple 0's y; programs 66 (one tag) and 68 (two tags, flag-0x10 meshes). Strip rules as 6.4. Positions: stored / 16 in model space; skinned meshes are stored in bind pose. Weights: (bone A VU address, weight A, bone B or 0xFF, weight B or run length); palette slot = byte / 4; a single-bone run covers run-length vertices; two-bone weights sum to 255; a sum below 255 continues into a second entry (bones C, D); scale 1/255 stored at VU 1023.y by MSCAL 0; the walk covers n + 2 vertices (exact on all batches) and only vertices 0..n minus 1 are real.

Population and walk [M 2026-10-12, S8]: 2,356 sections in the 227 clumps have this shape (648 distinct tags, 615 distinct contents) and all parse (control: the offset table read at `+0x24` or `+0x2C` shapes 0; the 554 / 535 / 614 first written do not reproduce); of the 823 distinct type-1 slot tags the 55 DDFs name, 646 resolve to such a section and 177 to none. 10,209 batches (7,311 program 66, 2,898 program 68) fill every slot (triple j = pool vertex j fills 0). The weight walk's last entry is always an OPEN run (x, 255, 0xFF, 255) that the n + 2 bound cuts, so the data separates n + 2 from n (25 batches) but not from n + 1 or n + 3; every other run weighs 255 (14,050, runs of 1 to 39), every bone byte is a multiple of 4, a continuation with D = 0xFF stores 255 in W (119), and the 3,606 multi-bone real vertices sum to 255 (3,480 two-bone, 119 three-bone, 7 four-bone). Program 68 runs only in flag-0x10 meshes, which also run program 66 on 100 batches. Shell normals iff flag 0x20, both ways (202 meshes, 5,183 batches; none on the 413 others). `+0x08` hides some of the mesh's own submeshes on only 3 contents (19 occurrences; CRTR_1 `#51D7E92F` hides 5..8 of 11); the PS2 sets every bit from the count up on 53 more (a no-op) and the Xbox leaves them 0. Flag 0x02 on 55 contents (163 live variant entries); flag 0x40, `+0x23` and `+0x14` are 0 on all 615.

Bind pose [C, M 2026-10-12, S9b]: skinned meshes are stored in bind pose in ONE model frame, and the engine draws exactly that when an actor has no active animation channel. 0x0012A6E8 uploads the evaluated pose (0x00129BE8) or, with none, the block 0x0012A7E8 builds at 0x002A3140: 64 bones of three V4-16 rows, diagonal 0x1000, translation 0 (VIF 0x6DC18000); VU1 program 58 converts the rows with itof12 (rotation 4.12) and itof4 x 0.25 (translation / 64) into 4-qword palette slots (slot = bone byte / 4); program 12 composes each with the object rows; program 30 copies the object rows into 63 slots for a draw without a skeleton. 0x00129BE8 leaves no pose when no channel has a weight above 0: the skeleton lives in the .anm, not the mesh. Measured: humanoids are stored in a T-pose (arms along x, feet at z 0; the bottom within 4 of z = 0 on 268 of 300 sections); 11 of 3,247 per-bone centroids lie within a tenth of the mesh height of the origin (a bone-local store would bunch them there); 2,260 real vertices blend 2 to 4 bones from one stored position.

15.3 Xbox type-1 correction [C Xbox 0x00077EA0][M 2,358/2,358]: byte `+0x12` is N, the number of separately hideable index segments per batch; the dwords from `+0xAC` are 2N + 2 cumulative index offsets T0..T(2N+1), T0 = 0, non-decreasing, T(2N+1) = total index count. Batch 1 draws T0..TN, batch 2 draws T(N+1)..T(2N+1), adjacent visible segments merged into one strip draw; the indices between TN and T(N+1) are not drawn; batch 2 is drawn only when it holds more than 2 indices, after rebinding bones whose `+0x64` entry differs from `+0x24` (89 meshes, exactly those whose second table differs). BosXboxMesh's "LOD row at +0xB0 + 8N" reads T(2N+1), so its tiling gate stands, but treating the whole index buffer as one strip draws undrawn indices and stitches across the batch boundary. 2,358 Xbox model sections: 1,885 stride 32, 473 stride 38 (flag 0x20 equals stride 38 on all). [M 2026-10-12, S8] On retail the batch reading changes no triangle: the gap T(N)..T(N+1) is empty on 2,358 of 2,358, the 4,794 seam triangles of merged draws are all degenerate, and the old one-strip reading keeps the identical triangle set on every section; only synthetic meshes separate them. The "89 meshes" are 89 sections (35 contents), and "whose second table differs" means a live (non-0xFF) entry differing: an unused table is all 0xFF, so "differs in any byte" holds on all 2,358. The table ends before the index buffer on all 2,358 (past 0xF0 on the 78 with N of 8 or more) and before the shadow header on 534 of 534; the same rules at `+0xB0` or `+0xA8` hold on 0, with N from `+0x13` on 96. [M 2026-10-12, OBJ-ALPHA] The Xbox `+0x10` byte equals the PS2 twin's `+0x10` low byte on 648 of 648 mesh tags; `+0x10` & 0x18 gives the PS2 ALPHA_1 class (17.2) on 636 of them (BMT lists the 12 others in `BosObjectAlphaTable`), and 0x88 selects the Xbox's additive draw.

15.4 Object scale and orientation relative to the world: object view matrix is unscaled (world elements use it times 4) [C 0x00147418], so stored / 16 model units equal world units (VU1 program 66 converts object positions with ITOF4 at VU 0x1A28; the world
view is the same camera with its 3x3 times 4.0, 0x001AF5D0) [C]. The object matrix scale s = record `+0x24` (0.0 means 1.0) plus
a uniform jitter in [-j, +j), j = record `+0x28`, from the LCG at 0x0020A268 [C 0x0017FC84..0x0017FD18]; j is 0 on all 7,231 world
objects (scale deterministic) and non-zero on 1,665 of 2,568 actors (scale depends on spawn order) [M]. Only the constructor and
the AMX native `setScale` (0x001249A0 -> 0x00184E60, percent / 100) write it [C, all 21 writers of `+0x88` audited]. ⚠ Near
miss: the 22 SpecimenTank_7700/7701 placements at 0.95 fit their rooms better unscaled (11 at 0.25, 22 at 1.0, none favor the
scale) though no script can reach them (no callName, no initScript); the code applies 0.95, so a faithful viewer does. Record
`+0x30` = 0 (no mesh) draws nothing (0x001813E4): 293 retail class-1 placements on 7 invisible records (invisible_monster 202,
COL_* 91) [C][M]. Cyrus' raw mesh at / 16 is about 84 units tall (z 0.2..84.1) [corr]; BAR walls reach z 134.75 [M]. The Xbox stores its PS2 twin's integer positions (305,257 of 305,257 vertices over 615 pairs; scaled rivals x4 1, / 4 6, x16 1, / 16 11), so the Xbox model unit is stored / 16 too; the Xbox 38-byte halo stride is exactly the PS2 shell-normal flag 0x20, N equals the PS2 submesh count, and `+0x00`, `+0x10`, `+0x11`, `+0x13` and the low N bits of `+0x08` equal the twin's on 2,356 of 2,356 [M S8]. 861 placements per disc take their mesh from GLOBAL.CLP; on the Xbox 51 placements' textures are only in GLOBAL_X.CLP; the jitter is 0 on every placed object of classes 1, 2, 3 and 13 [M S9].

## 16. Frame and units

z is up [C ground query 0x001A92A8; fall height; rotations about z only][M]. The game DISPLAYS the stored frame RIGHT-HANDED, x East and y North by its own compass, z up [C 0x001AF5D0 (up' = (0, 0, -1), r = up' x d, u2 = d x r, rows (r, u2, d), read from the VOPMULA/VOPMSUB encodings), 0x00139BA8 (P[0] +1024, P[5] +477.87, w = camera z), VU1 program 70 (x/w + 2048 via 526336, nothing negated), the automap 0x001B07B8 (rows drawn bottom-up, map right = 3D right, compass N at +y and E at +x); emulated: view det +1 on 150/150 random cameras, the world -> (GS X, GS Y, w) Jacobian positive at 750/750 points per view-projection; M: 9 wall signs (BAR, CRB_1a, VTWR_1; codes 0/3/5/6; four facings) and a floor stencil on a det -1 element read correctly from their open side and mirrored under the mirror reading; investigator TestOutput/bos-vhand-20261012, independent verifier TestOutput/bos-vhand-verify-20261012, 2026-10-12]. So the stored automap is a right-handed frame stored bottom-row-first. One link is inferred: that the GS/PCRTC raster shows frame-buffer column 0 at the left, rows down (hardware convention; reversed, the 3D view, automap, compass, HUD text and signs would all flip together). Keep x, y, z as stored; declare the frame right-handed, never left-handed (BMT's S4 output, the stored frame through Shared's proper (x, y, z) -> (x, z, -y), is the game's picture: BMT GLB signs read correctly as glTF defines). World unit: element bounds, placements, ground heights and cell sizes share one unit; element and vertex halfwords are quarter units; kd bounds are 4-unit integers; cells 720, ground cells 160, shadow cells 12, 0.12 automap texels per unit. A metric scale is not established [U].

## 17. Render state and alpha

17.1 Verified register values [C 0x001AD800; M per element]: no 0x10 or 0x400: ALPHA_1 = 2, TEST = 0x587F4; flag 0x10: ALPHA_2 = 0x2A, ALPHA_1 = 9, TEST = 0x587F4; flag 0x400: ALPHA_1 = 1, TEST = 0x582F5. The 156 flag-0x10 packets with a mid-packet FLUSH (152 x 0x11, 4 x 0x12) set ALPHA_1 = 2 and TEST = 0x587F4 in their second DIRECT, for the 1,707 program-70 batches after it. Cutout batches use PRIM 0x11C (blending off, 1,198 batches), plain ones 0x15C. Objects: TEST 0x507F5 unconditionally, ALPHA_1 from the mesh's `+0x18` [C 0x00174E88, 0x00174EF4]: alpha test on, LESS, AREF 0x7F; the low byte over the 648 PS2 mesh tags is 0x01 x455, 0x09 x110, 0x29 x56, 0x48 x27; every object batch is PRIM 0x15C but the 63 batches of three meshes (hardwood E17D69FC, apple 90B64264, the Chain-Link Gate BF8FDF63), which are 0x11C, blending off [M OBJ-ALPHA]. Xbox flag 0x400: ALPHA_TEST_ENABLE 1, ALPHA_REF 0x40, ALPHA_FUNC 0x201 [C Xbox 0x0008C5C9].

17.2 Meaning [C, M, emulated; V-ALPHA and OBJ-ALPHA, each an investigator and an independent verifier, 2026-10-12: TestOutput/bos-valpha-20261012[-verify], TestOutput/bos-objalpha-20261012[-verify]; the full rules, controls and corrections are in `docs/formats/bos-texture-alpha-20261012.md`]. The decode of 0x582F5 is CONFIRMED from the binaries' own use: alpha test ON, compare LESS, AREF 0x2F, AFAIL KEEP; the Xbox ALPHA_FUNC 0x201 is GL_LESS (every NV2A enum the engine pushes is an OpenGL value); both dirty-room GEQUAL readings are wrong. World texture alpha: As = (At x Af) >> 7 (TEX0 TCC 1, TFX MODULATE), where Af is the VU-written vertex alpha: the level object's `+0x134` A byte (the record's `+0xD3` at level start, set to 0x80 by `setGlobalAmbient` in the start scripts of DCKS_1, DCKS_2, DCKS_3 and MILL_2, and of CRTR_2 only when `quest_crater_mayor` == 3; the whole first-visit start state, color included, is in 17.3) plus each point light's alpha x attenuation, clamped at 255. Flag 0x400: a texel is kept iff (At x Af) >> 7 < 0x2F, so LOW alpha is SOLID and 0x80 a hole, blending off. Plain: alpha test off, the color darkened, Cs + floor(-Cs x As / 128), clamped at 0 (COLCLAMP). Flag 0x10: the environment pass is drawn first, then the base as Cs + Cd x As / 128, so alpha weights an additive envtex reflection. Xbox: normal.xpu, world.xpu and refworld.xpu implement the same three meanings with palette alpha 2a - 1 (the keep test's rounding inferred; about 1% of cutout texels disagree, all at At 33..58). Objects and actors: TFX 3 (HIGHLIGHT2, As = At) under TEST 0x507F5 (LESS 0x7F): alpha is transparency (1 opaque, 0x7F and up a hole), the class chosen by the binding mesh's ALPHA_1, and lighting never changes it (under HIGHLIGHT2 Af only adds to RGB): 0x01 Cs + (Cd - Cs) At/128, 0x09 Cs + Cd At/128 over the environment pass, 0x29 Cs + Cd FIX/128 (the alpha unused), 0x48 Cs At/128 + Cd (normal polarity), every class discarding At >= 0x7F; record `+0x08` bit 4 sets ZMSK (no depth write). The Xbox stores those palettes as a' = (256 - 2a) & 0xFF (a' = 2a on the 9 textures bound only to 0x48 meshes), blends only meshes with `+0x10` & 0x88 (SRC_ALPHA / ONE, no depth write) and draws the rest alpha-tested at ALPHA_REF 0x40 GREATER. Water: a constant FIX opacity, no depth write.

17.3 Vertex color Cf [C, emulated, M; V-LIGHT 2026-10-12, investigator TestOutput/bos-vlight-20261012 and independent verifier TestOutput/bos-vlight-verify-20261012, the verifier binding (start table, LAB_4's hides, DCKS_1's start light, the gate); details in `docs/formats/bos-vertex-lighting-20261013.md`]. The GS multiplies every world texel by the vertex color (TFX MODULATE, Cs = min(255, (Ct x Cf) >> 7), 0x80 = 1.0) that VU1 programs 70 and 72 store per pool vertex from a light packet the EE builder 0x00170290 writes once per element: Cf_c = min(255, B_c + A_c + floor(sum_k C_k,c x att_k)), Af = min(255, B_a + floor(sum_k C_k,a x att_k)), att_k = clamp(1 - d^2 / r_k^2, 0, 1) over the true 3-D distance; no normal term on retail (every light's `+0xDC` is 1.0). B = the level object's `+0x134` (2.3), which the start scripts write on a first visit on MILL_2, MILL_B, BRDG_2, DCKS_1/2/3/B, RINS_2, VTWR_B and RESD_3 (CRB_5 ramps it; CRTR_1, CRTR_2 and VTWR_1 only under conditions a first visit does not meet; CRB_1a's and CRB_6's `preStart` writes are dead); A = record `+0xC0..+0xC2` through the `charDirectional_LightD` placement (0x001511B0..0x00151238), alpha 0; C_k and r_k = the light's state-A color and radius. Light records (class 10, 0xE0 bytes) [C 0x001708E0, the think 0x00170AF8..0x00170D20]: `+0xB8` / `+0xBC` color A / B, `+0xC0` group byte, `+0xC8` / `+0xCC` radius A / B, `+0xD0` / `+0xD4` dwell maximum / minimum, `+0xD8` lifetime (below 0 persistent), `+0xDC` the N.L clamp. Static set: the placement walk (0x001517B8 -> 0x00150FF0) makes a class-10 record a light at the placement and a class-6 effect spawn its children (s32 count `+0x100`, name hashes from `+0x104`) at the EFFECT's position, recursively: 985 lights (6 direct, 979 from effects; 982 persistent, 3 expiring), 2 outside the grid; LAB_4's `callStart` hides 4 (a hidden effect unregisters its child lights) and DCKS_1's `initLights` adds one [M]. Grid [C 0x0016EFF8, 0x0016E500]: 60 x 60 cells of 128 units from -3840, each light at the HEAD of its cell's list; per element the query walks cells (int(min) + 0xDD4) >> 7 to (int(max) + 0x102C) >> 7 clamped to 0..59, rows (y) outer, and lists a light whose radius is not 0, whose group byte equals the level global (0) and whose sphere overlaps the UNPADDED box on every axis, stopping before 31. Selection: the builder means the four nearest but loads its sort key once before its loop (`lwc1` at 0x00170340), so slots 3, 2, 1 take the FIRST THREE listed [C, emulated; 3 retail elements list four, and the nearest three would change none of their vertices]; a leftover key in (2^21, 2^24) takes no light at all, which retail never reaches. Bit-exact recipe, in the element frame: P = (v + p) / 16, L' = R^-1(L) x 0.25, R'^2 = r^2 x 0.0625, k = -(1 / r^2) x 16, every float32 operation rounded toward zero, slot 0 (A, att 1) then slots 1..3, then + 2^23 + B, min 2^23 + 255, the low byte [emulated 89,438 of 89,438 output slots]. Xbox [C Xbox 0x00074DE0, 0x00073640, world.xvu]: the same grid and falloff, but the four NEAREST lights by box-center distance, no A slot, colors / 255, every light x max(0, N.L), output x 2. Measured (PS2, first visit): Cf differs from B + A on 1,398,719 of 16,799,441 pool vertices (8.33%, 48 levels); 18.24% exceed 0x80 on a channel; 88.5% of the 80,213 drawn elements have one constant color.

## 18. PS2 and Xbox at a glance

| item | PS2 | Xbox |
|---|---|---|
| data root | `DATA/`, uppercase | `resx/`, lowercase |
| world header, elements, kd, ground, shadow, cells | reference | identical except offsets, element `+0x00` and `+0x08` |
| element geometry | VIF packet (6) | mesh record + 16-byte vertices (7) |
| descriptor | 0x40 stride, data offset +0x10 | 0x38 stride, data offset +0x08 |
| texture codec | 16 x 16 Huffman blocks | identical |
| palette | CSM1 order, alpha 0..0x80 | linear; world alpha 2a minus 1, object alpha (256 - 2a) & 0xFF (2a on the 9 additive-only textures) |
| world UV | 12.4 texels of the real size | NORMSHORT2 of the power-of-two size |
| automap | PSMT4 (10 direct, 44 swizzled) | P8 |
| model mesh, texture | VIF type 1, BosTexture | BosXboxMesh (15.3), BosXboxTexture |
| placements | reference | byte-identical (53/53) |
| world vertex color | B + A + the first three listed point lights, no N.L (17.3) | B + the four nearest point lights x max(0, N.L), no A, x 2 (17.3) |
| levels with a world | 54 | 53 (no LAB_2b) |

## 19. bgda-explorer against the game

Confirmed by the game: element field offsets; class-8 slot table; the texture pack name; descriptor layout and the Huffman/back-copy/context codec; the add-then-rotate placement order and the rotation-code cases; UVs as 12.4 texels (PS2); strip copy semantics and no-kick flags; Xbox mesh record and 16-byte vertex; Xbox model `+0x12` as a segment count. Refuted or corrected by the game:
1. Scale: it divides world positions and vertices by 16; the game divides by 4 (5.4).
2. DDF types 6 and 7 are the placement list and the level script, not unknown data.
3. Xbox descriptors have one form (0x38 stride); no "compact" variant exists.
4. Xbox palettes are already linear; un-permuting them is wrong (9.7).
5. Alpha 0x80 as a transparent sentinel versus opaque: on world cutouts 0x80 IS a hole (low alpha is solid) and on objects 0x7F and up; plain world alpha darkens (17.2).
6. The codec is not a DCT.
7. Strip parity, global or reset at bridges, does not give facing (8).
8. Flag 0x40 mirrors the input y, not the output y (unused).
9. Xbox texture gate 4..4096 rejects 37 real textures.
10. The second V3-8 normal set is read (the shell pass), contrary to the reference's comment.
11. The pack is not always the largest `_T` section (53/54); find it by its asset hash.

## 20. Not established

Metric scale; the Xbox cull state; the PS2 water FIX source; TEX1 filtering (whether the alpha test sees filtered alpha) and the environment pass's context-2 test and texture state (lead: 0x00175530); the Xbox combiner rounding of the cutout test; whether whole-body object translucency (roaches, holograms) is what the game shows; how the water texture maps over its grid and the exact water tint fields on PS2; whether constructors of classes other than 0 and 1 snap z (of those, only the player's re-snaps, 0x00143EE4); the root bone transform of shipped actor animations, the .anm (type 4) layout and which table entry the AI plays as idle (the 62 callers of 0x001803C8); the hardpoints held weapons attach to; the render paths of classes 6 and 12 and of class 3's object type 0x00187F28; the PS2 object CLAMP state for UV words past the texture; the 0xB8 region and header `+0x28/+0x2C`; element `+0x3E` bits 3..15 and `+0x40` on axis-aligned elements; PS2 descriptor `+0x04`; ground flag bit 2 and patch `+0x10`; the Xbox point query's address and x87 precision; water record bytes 0..7 meaning beyond the neighbour links and the 128-byte block; the class-8 tail list; the 44 swizzled PS2 automaps; back-copies reaching before a block start; the wrap mode of 69 object mesh/texture pairs; 177 DDF-referenced mesh tags absent from every PS2 clump; the Xbox `CRB_1a_a.clp`, `TOWN_*.dat` and the bytes between an Xbox model's offset table and its index buffer; the world section's own name; the 764 untextured elements' appearance; the runtime writers of the world ambient A (0x0016EB80's callers) and the stale sort key on the first element of each frame (17.3); why 17 to 32% of the stored normals on BAR, LAB_3a and CRB_3 are horizontal and point down; the object vertex alpha at run time (`setCharDirectional`, 0 by default).
