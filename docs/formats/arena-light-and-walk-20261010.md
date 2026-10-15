# Arena light, walk and *CEILING, read from ACD.EXE (2026-10-10)

**Sources.**
- **Executables:** ACD.EXE v1.07, A.EXE v1.06 and v1.04, rebuilt as MZ by `TestOutput/arena-exe-re-20261007/` (sha256 v1.07 `c8c91c7e...2049`). 42 routines were found exactly once in v1.06 and v1.04 by a masked 24-instruction signature (the verifier re-checked 29 of them); differences are addresses and branch targets only.
- **Investigator (slice B7b):** `TestOutput/arena-light-walk-re-20261010/` (`scripts/lw_*`, `receipts/`, `out/`; `python scripts/run_all.py` regenerates everything in one process).
- **Independent verifier:** `TestOutput/arena-light-walk-re-20261010-verify/` (its own MZ loader, unicorn harness and data readers, `scripts/bv7_*`; `receipts/v_*.json`). Binding where the two disagree; its corrections are folded in below and marked.
- **Landing package:** `TestOutput/arena-walk-ceiling-20261010/` (`scripts/`, `receipts/`): the *CEILING handler and the step test run again through the verifier's harness on synthetic vectors, and read-only Python passes over the retail files.
- **Walk masks (2026-10-13):** investigator `TestOutput/arena-walk-masks-re-20261013/`, independent verifier `TestOutput/arena-walk-masks-re-verify-20261013/` (binding, corrections C1..C12), package `TestOutput/arena-walk-collision-20261013/`: sections 3.2, 3.4, 3.6 and 5 here, in full in `docs/formats/arena-walk-masks-20261013.md`.
- **Walker state (plan F1, owner ruling "always engine-faithful"):** design `TestOutput/arena-walker-state-design-20261013/DESIGN.txt` on the walk-masks receipts, Shared's `ICameraWalkerCollisionProvider` (`5ccfb852`), package `TestOutput/arena-walker-state-20261014/` (`b3336942`): sections 3.6 and 5 here.
- **Retail data:** the Steam `ARENA\` folder (GLOBAL.BSA and the loose files, a loose file shadowing the archived one).
- **Addresses** are image-relative `SEG:OFF` in v1.07; DGROUP is 3BA0. Native frame: x WEST, y DOWN, z SOUTH, 128 units per voxel. "Eye" is DGROUP:C3D2, the eye's height above the base floor, positive up.

**Labels.** [READ] from the code, [EMULATED] the game's instructions run in unicorn, [MEASURED] retail data, [INFERRED] reasoning.

## 1. Lighting (not drawn by BMT; section 5)

### 1.1 Tables [READ, MEASURED]

- `NORMAL.LGT` and `FOG.LGT`, 3,328 bytes each = 13 rows x 256; row r maps a palette index to the index drawn. They load into 3AAC:0240 (0000:0B89, 0D44, 100E..101D; 2294:0BB4, 0C11, 0C76). BMT reads them already (`ArenaLightTable`) and applies them nowhere.
- NORMAL row 0 is the identity; the mean luminance ratio of entries 16..255 over rows 0..12 is 1.000, .944, .897, .846, .800, .747, .695, .646, .590, .540, .489, .436, .387. FOG row 0 is already hazy (149 identity entries) and brightens toward grey: 1.035 at row 1 to 1.695 at row 12, where 214 of 240 entries map to 0x64.
- 43 indices are never remapped: 0..15, 26..31, 62, 63, 94..99, 113..115, 158, 159, 222, 223, 251..255, plus 0x70 in NORMAL and 0x64 in FOG. They stay full bright in rows 0..12 (flames, lamp glass, the window color 0x71).
- Rows 13 and up are the solid fog color DGROUP:C3C6: palette 0x70 = (15, 15, 27) normally, 0x64 = (139, 139, 150) in fog (0000:0FC4, 1004; 2294:0B9C, 0C07). 0000:AAA2 copies the 13 rows to DGROUP:CCC2 for the flats and appends rows 13 and 14 (16 zeros, then 240 x C3C6; a normal/fog switch fills all 512 bytes with C3C6); 0000:B174, run by the .INF loader, writes rows 0..12 at offset 0xF000 of every texture page set and rows 13..15 as 256 x C3C6.

### 1.2 Lights [READ, EMULATED]

- The frame's list is DGROUP:C3DE + 6k (count C3DC). Entry 0 is the player's light at the eye, rebuilt each frame (0000:A2EC..A2F5), radius C3E2: 0x140 = 320; 0x200 + 256 m with a Light effect (DGROUP:05BE bit 0x100, m the word at +0x22 of the effect at far 1020; 768 and 1,536 for m = 1 and 4); 0x280 = 640 in fog mode (2294:0B52). Set each loop pass by 0000:48E1.
- Level lights (DGROUP:BC90, count BC8E) join the list when 0000:E12E rebuilds it, which it does when (x >> 9) + (z >> 9) changes: every light within an octagonal distance of 0x800 = 2,048 of the eye, stored with radius r - (r >> 2) - (r >> 3), five eighths. They are the `S:` flats (radius 256 S at the voxel center, 160 S after the shrink; 0000:081A) and, in cities at night, every lamp (0x380, 560 after the shrink; 2294:028C). A MIF `LITE` chunk path exists (0000:2B6A..2BA2); no retail level carries one. Controls: verifier E12E 300 of 300 (no shrink 13, half 13, Euclidean range 183, range 1,024 18, range at most 2,048 299).
- Projectiles add up to 32 moving lights (DGROUP:BBCC + 6k, count BC8C; compacted by 0000:E106, added by 0000:A93E through FDEA, radius from 29CF:0285..04D6, 500 for one kind; other radii not measured).
- Lights combine by MINIMUM row, never by sum. Nothing else lights a level: every caller of the two functions below is accounted for (0000:B68E, B69A, C417, C69B, C868 and DCFB, DD47).

### 1.3 Distance and the two functions [READ, EMULATED]

- Distance d = max(|dx|, |dz|) + floor(min(|dx|, |dz|) / 4), in native units, height ignored (0000:B724, DDAD, E160): 0.884 to 1.031 times the Euclidean distance. h = floor(r / 2).
- **Walls and flats** (0000:B6EB -> B720 -> B777): a light out of range (d > r) gives nothing; d < h gives row 0; otherwise 1 + floor((d - h) / max(1, floor(h / 13))), nothing when that reaches C8E7. A light on the face's INNER side adds DGROUP:BB02 (8 indoors, 2 outdoors; C8E9 if it reaches C8E7). The row is the minimum over the lights; a minimum at or past C8E7 becomes C8E9.
- **Floors and ceilings** (0000:DD85 -> DDAA): d < h gives row 0 and ends the search; h <= d < r gives floor(13 (d - h) / h); d >= r gives nothing; the minimum starts at 13 (CCEC) and is capped at C8E7.
- C8E7, C8E9, C8EB = 14, 13, 14 in interiors, at night and in fog (0000:048B, 0440; 2294:0B27, 0B8A, 0BEF, 0C56).
- Consequence for the default player light (r 320): walls full bright within 160, fog color from 304; floors full bright within 160, darkening to row 13 at 320. A wall reads about one row darker than the floor at the same distance.
- Controls (verifier, 3,000 random cases each): walls 3,000 of 3,000 (Euclidean distance 2,714, no "+1" 2,412, no full-light core 2,635, the floors' formula 2,384, no back-face penalty 2,697); floors 3,000 of 3,000 (Euclidean 2,586, the walls' formula 2,239, no C8E7 cap 2,141).

### 1.4 Walls [READ, EMULATED]

- 0000:AC13 sets BB02. Unless unshaded, 0000:B649 takes the face's two end points (voxel corners for a wall) and flags each light on the face's inner side, judged from the face's midpoint (0000:B6AB -> B7A9: face 0 z >= mid, 1 x < mid, 2 z < mid, 3 x >= mid); edge plates and diagonals never flag. L0 and L1 are the wall function at the two end points.
- **Far walk** (0000:AE59, step set at 0000:AFD6): step = trunc(256 (L1 - L0) / N), N the larger screen extent of the top edge; a 16-bit accumulator starts at 256 L0 and takes the step before each column k = 0..N; the column's row is the accumulator >> 8. Row 13 fills the column with C3C6 (0000:B7DC); a transparent face draws table row 13 instead; row 14 and up skips the column. Verifier: 29,081 of 29,081 columns (exact rounded per-column light 15,494; step added after the column 27,750; one row per face 9,037). Edge-on faces: when consecutive steps land on the same screen x the step is not added (0000:AEBD; verifier, 50 of 50).
- **Near walk** (0000:BBB6) when the end point with the SMALLER screen x lies within 500 of the eye, less 30 (0000:AD49..AD75; verifier correction 6: not necessarily end 0): rows BAE6 = acc >> 8 and BAE8 = (acc + 0x140) >> 8, both clamped to 13, the pixel taking BAE8 when (x + y) is odd: a checkerboard between a row and 1.25 rows darker (0000:B86C..B930). Its step is trunc(256 dL / (W + 2)), added after each column, and a wrapped negative becomes row 13 instead of skipping the column (verifier). L0 is applied at the left end even when end 0 projects right, so the gradient can come out mirrored (verifier, READ).

### 1.5 Floors and ceilings [READ, EMULATED]

- The casters (0000:DA8E, DB78; depth = eye x 160 / (i + 2)) give each screen row's world end points; 0000:DC67 evaluates the floor function at nine knots P_k = eye + left + floor(k (right - left) / 8), k = 0..8, and each of the eight segments steps trunc(delta / 19) per pixel pair (0000:D8A2 floor, D9B4 ceiling). Verifier: 1,200 of 1,200 knots and steps (rounded 403, divided by 20 228). Per pixel the result is exact on 92.4% of floor pairs and within one row on 99.8%.
- A ceiling segment whose two knots are both 13 fills with 0x70, not C3C6 (0000:D9C9..D9DA; no retail case).
- In shaded interiors 0000:D5BB fills 16 rows from the horizon C3D8 - 8 with C3C6 and starts both casters 8 rows away: a fog-colored band at the horizon. None outdoors or unshaded.

### 1.6 Flats, caps and backgrounds [READ, EMULATED]

- A flat takes ONE row, the wall function at its anchor (the voxel center; 0000:C832..C870, C3EA, C655), drawn through CCC2 at row x 256; rows 13 and 14 make a C3C6 silhouette. Unshaded flats skip it; in the C655 path DGROUP:CD97 bit 0x20 draws through the fixed row 1, bypassing the function (verifier, READ). Projectile lights' inner-side flags are not cleared on this path, so a stale + BB02 is possible.
- Never shaded: platform tops, block caps and MAP2 caps (0000:B2E5/B3C1 -> FF26 -> 7C51 -> the span filler 8AF2, which remaps only when DGROUP:AFEE is not 0; nothing writes it). Their sides are shaded.
- The water and lava backgrounds are raw; outdoors 0000:02F2 darkens the RCI pages through row DGROUP:3C87 >> 8 (row 10 at night); interiors never.

### 1.7 Where each table applies [READ, EMULATED; one verifier correction]

| State | Table, fog color | Shaded | C8E7/C8E9 | Player light | Other lights |
|---|---|---|---|---|---|
| Interior | NORMAL, 0x70 | yes | 14 / 13 | 320 (Light: 512 + 256 m) | S: flats, projectiles |
| Fog interior (*CEILING third number: ELDEN1.INF, MURK1.INF) | FOG, 0x64 | yes, no ceiling pass, sky band filled | 14 / 13 | walls and platforms 640; floors, ceilings and pit walls 320 (or the Light radius) | none (C3DC = 1) |
| Exterior, clear day (06:22..17:38) | none | no | | none | none |
| Dawn 06:00..06:22, dusk 17:38..18:00 | NORMAL, 0x70 | yes, a 16-step ramp | from the ramp | 320 | lit lamps, S: flats |
| Night | NORMAL, 0x70 | yes; sky and RCI water darkened through row 10 | 14 / 13 | 320 | lamps (560), S: flats |
| Fog weather by day | FOG, 0x64 | yes, sky filled with C3C7 | 14 / 13 | 640 | none |

- **Verifier correction 1 (fog interiors; READ from the call order, not emulated end to end):** each frame runs the floor pass (0000:D4B4 at A325) BEFORE the sky hook CD1A at A33E, the only caller of 2294:0B01, which sets fog mode and C3E2 = 640; the C3A8 hook at A3E8 (0:481E -> 48E1) then rewrites C3E2 to 320 or the Light radius, and nothing else writes it. So every floor knot and pit wall in Elden Grove and Murkwood is lit with 320, the player's light only (except on frames where E12E rebuilds the list); 640 applies only to the A385 pass (solid walls and platforms). The investigator's frames called 0B01 before the floor pass, an order the loop never runs. Fog exteriors are unaffected (their hook runs at 0000:D510).
- **Fog weather:** the flag DGROUP:0F81 is set by the weather roll (0000:0F05), on exterior entry (0000:0D7B, 0D99) and on each new wilderness chunk (217B:017E): weather codes 1, 4, 5 and 6 always, 2 and 3 when CCA8 & 3 == 0, 7 at random below 0x3E80, 0 never. The per-frame switch 2294:0B01 sets fog mode by day and clears it at night or indoors (2294:0B8A): fog never survives nightfall. Thick fog (CCA8 & 8) also sets 0F81 bit 1, running a FOG.TXT screen pass (0000:5104 -> 2B39:0004/17B8; read in part).
- **The clock** CCFE = minutes x 1024 / 1440 (0000:16F7); a fog interior pretends noon. The schedule 0000:0390 runs every loop pass (0000:4B84) and on exterior entry. By day (0x110..0x2F0) the lamps take the unlit flat (0x801D -> 0x801E) and the light list empties (0000:033D); in clear weather nothing is shaded and the window color 0x71 is black; fog stays shaded, the window (0x22, 0x22, 0x25). At night the thresholds are 14 / 13 / 14, 2294:028C reloads NORMAL.LGT once (clearing fog), lights the city lamps (0x801E -> 0x801D) with a 0x380 light at each lamp's voxel center, sets 3C87 = 0xA00 (sky objects and RCI water darkened through row 10; 0000:027A, 02F2) and the window (63, 41, 0) in 6-bit VGA, (252, 164, 0).
- **Dawn and dusk** (0x100..0x10F, 0x2F1..0x300): n = 10, 9, 8, 7, 6, 5, 4, 4, 3, 3, 2, 2, 1, 1, 0, 0 (DGROUP:3D46); C8E7 = n + max(n / 2 - 1, 0), C8E9 = max(C8E7 - 1, 0), C8EB = C8E9 + 2; unlit walls show C8E9 and unlit floors C8E7; 3C87 = n << 8; the window steps from (63, 41, 0) to (3, 3, 0). The sky takes palette entries 1..8 from DAYTIME.COL (clear) or DREARY.COL (any weather) at offset 3 ((CCFE - 0x100) >> 1) (2294:0341, 0428). Controls: investigator C5 (unshaded flag 200 of 200, thresholds 132 of 132, 3C87 132 of 132, lamp words 200 of 200, lamp lights 68 of 68, interiors 5 of 5) and C6 (fog flag 256 of 256, nightfall 6 of 6); verifier ramp thresholds 16 of 16.

### 1.8 The rule for a renderer

d(P, L) = max(|dx|, |dz|) + floor(min(|dx|, |dz|) / 4); h = floor(r / 2);
wall(P) = min over L of {none if d > r; 0 if d < h; 1 + floor((d - h) / max(1, floor(h / 13))), none if at least C8E7} (+ BB02 for a light on the face's inner side), C8E9 if the minimum reaches C8E7;
floor(P) = min(13, min over L of {0 if d < h; floor(13 (d - h) / h) if d < r}), at most C8E7;
color = PAL[LGT[row][index]] for rows 0..12, PAL[C3C6] for 13 and up. Walls per end point, interpolated across the screen, near faces with the 1.25-row checkerboard; floors and ceilings per pixel (within one row on 99.8%); flats at the anchor; caps never.

## 2. *CEILING [READ; EMULATED by the verifier on all 93 retail .INF files, and by the package on 19 vectors]

The .INF loader hands every `*CEILING` line, in file order, to the handler 0000:EF7A, which on each line:

1. stores the texture loaded next as the ceiling texture (DGROUP:CB64 = (A868 >> 4) + [9030], 0000:EF85..EF8F);
2. reads a number (below) and sets the wall height DGROUP:D80C to it when it is above 32, else to 100 (0000:EF97..EFA5; D80A = -D80C);
3. reads a second number and, when it is 32 or more, makes each of the 56 raised-platform words at DGROUP:CB94 (w x n) >> 8, truncated (0000:EFAE..EFC9). The words were reloaded from CC04 at level entry (0000:EC16) and, in the wilderness, already scaled by 192 (EC22..EC3D); nothing undoes a scale;
4. clears the fog-interior flag DGROUP:CB5C and, unless the second number ended at a line feed, reads a third number and sets CB5C when it is not 0 (0000:EFCE..EFE0).

**The number reader** (0000:F06B) passes over every character that is not a digit, giving 0 and leaving the position when it meets `#` or a carriage return first; otherwise the token from that digit runs to the first character at or below a space, the C runtime's `atoi` reads its leading digits as a 16-bit value, and the next search starts one past the token. A number that ends its line therefore sends the next search to the line feed, and that search runs on into the following line: a one-number `*CEILING` takes its second number from the next line. In retail that is 0 or 1 (EQUIP, MAGE, TEMPLE and TOWER3 read the 1 of `ifloor1.img`), too small to scale anything; a synthetic `*CEILING 200` followed by `*BOXCAP 64` is scaled by 64 (package vector `cross-line-scale`).

**So the last line decides the height and the fog flag, and every line's scale stays.** RD1.INF and RD2.INF each follow a numeric line with a bare one:

| File | Lines | Final D80C | Words | Ceiling texture | BMT before |
|---|---|---|---|---|---|
| RD1.INF | `*CEILING 110 282`, `*CEILING` (both before rfloora.set) | 100 | x 282 / 256 | slot 0, rfloora.set | 100 (the bare line overwrote the first in the parser), unscaled, slot 0 |
| RD2.INF | `*CEILING 120 308` (before r2floora.set), `*CEILING` (before r2floord.set) | 100 | x 308 / 256 | slot 9, r2floord.set | 120, x 308 / 256, slot 0 |

- **Retail census** [MEASURED]: 77 of the 93 .INF files declare `*CEILING` (75 once, RD1 and RD2 twice), 16 none (MCN/TCN/DCN and their weather variants, START, GEMIN1/2, SD1/2). Final heights: 110..225 in 62 files, 100 in 31 (15 ending on a bare line). The third number appears only in ELDEN1.INF and MURK1.INF (`*CEILING 150 384 1`; 40852494.MIF and 40516921.MIF level 0). No retail first number is 32 or less and no file scales twice.
- **What changes in BMT:** only RD1.INF and RD2.INF read differently from BMT's former rule (the first @FLOORS entry's directive, a blank line dropping a pending one). RANDOM1.MIF names RD1.INF on all 32 levels; levels 0, 8, 16, 26 and 29 carry 132 raised platforms, every one of which moves (level 0's block of six at columns 1..3, rows 13..14 rises from 0..25 to 0..27 and, in the middle of row 13, from 0..38 to 0..41); the other 27 levels are unchanged, and no wall height changes. No retail map level names RD2.INF (the game reaches it only through its dungeon generation, which BMT does not run), so its change (wall 120 -> 100, ceiling texture slot 0 -> 9) shows in no catalog level.
- **Controls:** the package's rule reproduces the verifier's emulated final state (D80C, all 56 words, CB5C) on 93 of 93 retail files; the first line alone and the last line alone each 91 (both wrong on RD1 and RD2). On 19 synthetic CRLF vectors run through the game's own handler in the verifier's harness, the rule agrees 19 of 19 (`receipts/handler_vectors.json`): bare lines, the 32 thresholds, the fog flag cleared by a later line, the 16-bit wrap (70000 reads 4464), letters and signs skipped, `#` stopping the search, two scales applied in turn (87 -> 95 -> 111, where one product gives 112).

## 3. Walk [READ, EMULATED, MEASURED]

### 3.1 Eye and walls

- C3D2 is the eye's height above the base floor (0000:AC55 adds it to a vertex y). Level entry stores 60 (0000:A24A, A287). Walls are D80C tall (100 at level entry, 0000:A23E, A27B, then the .INF's *CEILING); voxels are 128 wide; MAP2 storeys 99 tall.

### 3.2 Body [EMULATED by both]

0000:F697 -> FB3A builds a 16 x 16 grid of 8-unit cells over the voxel holding the tested point; each blocking voxel among the nine around it stamps its mask shifted by 11 cells (the table at DGROUP:E7B8; a wall full, an @FLATS F bit 0 flat a diamond, a diagonal a band). The player keeps 40 units from a blocking face on a voxel's low side and 41 on its high side: free offsets 40..127 and 0..87 within a 128-unit voxel, a corner blocked over 40 x 40, a corridor between two walls 40..87; a square body. Entities flagged by DGROUP:E3A1 (creatures, INFERRED) use a shift of 13 (E7EE): 24 and 25. A refused move slides along x, then z (0000:F478).

That square holds only for full masks (walk masks, 2026-10-13, EMULATED 3,000 of 3,000 by the verifier): E3A2 full, E4A2 the diamond |2cx - 15| + |2cz - 15| <= 8 (40 cells), E5A2 |cx - cz| <= 3 and E6A2 |cx + cz - 15| <= 3 (100 cells each), cells counted in the native frame; a neighbor's shape blocks the cells (cx - 11 dx, cz - 11 dz). A ring of eight collider flats blocks 8 cells (a square body would block 48); a diagonal at (-1, 0) blocks 29 cells (rows 8..15, columns max(0, row - 14)..min(4, row - 8)). Which kind stamps which mask: 3.6.

### 3.3 Step [READ, EMULATED by both]

0000:FB81 decides a raised platform under the body (bottom CB94[h], top = bottom + thickness, 0000:FCB9):

- walked under when its bottom is ABOVE the eye (0000:FBBA, `jg`);
- outside the wilderness: blocked when top + 60 reaches D80C (0000:FBCB, `jae`), else when top + 60 - eye exceeds DGROUP:E8C0 = 48 (only ever read; 0000:FBD1): a step of 48 above the feet;
- in the wilderness (DGROUP:C39A bit 0x200, set by the routine that loads `wild.mif`, 0000:0920) both the ceiling test and the + 60 are skipped: blocked when top - eye exceeds 48, a step of 108 above the feet;
- otherwise stepped onto at once (0000:FADA writes the new eye in the same frame).

Controls: the verifier's grid of 7,680 cases (every platform word, three worlds, eyes 60, 72, 96, 108 and 140, ceilings 100, 128, 150 and 225): the rule 7,680; near misses BMT's former rule 5,809, step 32 7,258, walking under a bottom at the eye 7,624, no ceiling test 7,097, the wilderness walked like an interior 6,324, no + 60 5,931, top at or below the eye 6,013. The package's run of the same grid reproduces each figure and adds the ceiling test read as `ja`, 7,671: the grid tells `jae` from `ja` though no retail platform does.

**Census** (verifier C8, a walker on the floor, eye 60, each .INF's final state): interiors (the 271 map levels with an INFO chunk) 32,400 platforms: 29,553 blocked by both the game and BMT's former rule, 1,803 stepped onto by both, 945 stepped onto in the game but blocked by the former step of 32, 99 walked under; the wilderness (70 chunks) 1,073: 440 stepped onto by both, 389 game-only, 244 walked under; no retail city level carries a platform. 95 of the 440 wilderness platforms have their bottom exactly at 60: the game steps onto them, the former `bottom >= eye` walked under. The investigator's 948 is 945: RD1's final ceiling of 100 blocks three platforms with a top of 41.

### 3.4 Ground [READ: the floor and platform targets by the verifier (0000:F9FF, F755), the rest by the package]

Each frame 0000:F9C4 picks the eye's target E8BC from the voxel under the eye: below the base eye of 60, or where MAP1 is 0, the FLOR plane (60 on a floor; the chasm targets of docs/formats/arena-chasms-20261009.md); on any non-zero word with equal bytes, 60 (F9E6..F9FF: `cmp ah, al` at F9F0 comes before F73B's own bit-15 test at F746, so a bit-15 word such as the passable edge 0xA0A0 gives 60 too; re-read from v1.07 for the walker-state review, 2026-10-15); on a raised platform 0000:F73B gives top + 60 when the eye is at least 60, the bottom is at or below the eye and, outside the wilderness, top + 60 does not pass D80C (`ja`); otherwise, and on any other word with bit 15 set, the previous target stays. A target above the eye is taken at once (0000:FADA); one below starts the fall.

Stale crossings (walk masks, the verifier's 44 emulated walks): from the floor, the eye holds 60 over water under a non-collider or entity flat, a collider flat crossed through its free part, an edge, 0x9105, an open door, 0xC005, a walked-under platform and a diagonal's free half; from a platform the walker floats at the platform's eye. F73B's ceiling branch is unreachable by walking (FB81 blocks first).

### 3.5 Fall, jump, speed and frame rate

- **Fall** (0000:F9C4, EMULATED by both): 4 units a frame, the step doubling after every odd frame (CCBC & 1): from 128 to 60, 124, 116, 108, 92, 76, 60 or 124, 120, 112, 104, 88, 72, 60 by the starting parity.
- **Jump** (2826:01DB, READ): ten frames of +10, +8, +6, +4, +2, -2, -4, -6, -8, -10 (DGROUP:7A58), an apex of 30. Forward move per frame ((CCBA & 0xFF) x Strength >> 7) x 7A46 / 256, 7A46 frozen during the jump and set to 0xC0 when the jump raises the speed to 30; the eye is capped at D80C (verifier correction 4). The step and walk-under tests use the current eye, so mid-jump the walker can reach tops up to 78 in an interior [INFERRED]. Levitation bobs the eye 2 a frame (7A6E).
- **Speed** (2294:1125, EMULATED: verifier 400 of 400, ignoring burden 23): top speed C390 = CCBE = 20 + ((s x (256 - burden)) >> 8) units a frame, s = (Speed x 20) >> 8; 20..27 for Speed 0..100 (27 at Speed 100; the byte allows up to 39). Speed is the fifth attribute byte [01D1] and burden [05BD] (INFERRED from the name table's order). Turning s / 2 + 13. Acceleration 7A46 rises 0x20 a step and falls 0x40 (2826:0D20): 5..40 over 8 steps. Mouse bands scale by the cursor position; walking backward half, swimming a quarter.
- **Frame rate** (READ, verifier correction 3): the loop waits for the tick counter [0151] to change (0000:A428), and for a second tick when C39A bit 0x400 is clear: at most one frame per tick. The INT 08 handler 018B is the counter's only writer and chains; ACD.EXE never programs the timer chip (no `out 43h`). So 18.2 frames per second, the PC timer's default, is a CAP [INFERRED], and every per-second figure an upper bound: 364..491 units a second for Speed 0..100.

### 3.6 Masks, swimmer and climb [READ, EMULATED by the walk-masks investigator and verifier, 2026-10-13]

The B7b landing package read these in the verifier's listings; an investigator (`TestOutput/arena-walk-masks-re-20261013/`) and an independent verifier (`TestOutput/arena-walk-masks-re-verify-20261013/`, binding, corrections C1..C12) then emulated them. Detail, controls and the retail census: `docs/formats/arena-walk-masks-20261013.md`.

- **Per-kind masks** (0000:FBE0..FC57, stamped by FC5B): a wall and a blocking platform full (E3A2); a transparent wall (0x9) full only while bit 0x100 is clear; an edge plate (0xA) full (the whole voxel) only while it is set; a door (0xB) full while (w & 0xF00) is 0, and the player opens one only by clicking it from within one voxel (2826:09DE..0A42); a diagonal (0xD) the band E5A2 with bit 0x100 clear, E6A2 with it set; a MAP1 flat (0x8, no bit 0x200, not an *ITEM 32..81 entity) the diamond E4A2 when its @FLATS entry's F bit 0 is set; 0xC, 0xE and 0xF never; FLOR flats never (FB81 reads MAP1 only). A blocking voxel whose stamp value is 0 clears earlier stamps (FBD9, the zero-stamp quirk; no retail word reaches it).
- **Swimming** (0000:F6AF..F6BD, FB88..FB97): below the base eye the body is tested against FLOR, every voxel that is not a chasm (ids 0x0C..0x1F at EMS frame 0xE000) full and MAP1 ignored, so a swimmer stays in its pool and swims under walls whose FLOR is a chasm (6,422 interior cells in 55 levels); below 60 only the climb test and the jump check read MAP1 [C6].
- **Climb** (0000:F955..F9C3): a refused move climbs when the heading lies in [axis - 0x10, axis + 0x0F] of 512 around the refused test's dominant axis (ties pick x, a zero delta counts as positive, F649's `jns`; each of F478's three tests uses its own delta, and F478 makes all three, a zero test included: F483..F49A fill the slots at DGROUP:E8A6 and F49D, F4AF and F4C1 test each, so in the clamp frame of a pure z climb the X-only test is the current point, which passes and ends F478 without a move: the investigator's -z run left the voxel in frame 18, the +x run in 17) and the tested point is clear by MAP1 at eye 60; +6 a frame (+24 with C398 bit 0), E39F = 6 holding the eye after the clamp (the clamp frame and 5 more, C1); none in the boat (C39A bit 0x4000). 15 / 24 / 19 / 12 frames out of interior wet / dry / city wet / wilderness wet pits.
- **Centre pull** (FB21): a fall frame that ends below 60 and does not land moves the position 16 toward the voxel's centre (an offset below 50 +16, above 78 -16, else 64); landing frames skip it [C2].
- **Hover and jump** [READ; the hover EMULATED by the verifier, C1]: E39F = 6 at the clamp (F9B6), counted down first in every frame (F57C), so no fall starts in the clamp frame and 5 more (FA79); 2826:01DB refuses a jump while one runs ([05E3]), while E39F is set (01E2), below eye 60 (01F1) and, over MAP1 0, over a chasm (0200..0211), and in the boat the jump leaves the boat (01E9 -> 023A); the jump call (2826:017F) comes after the frame's move inside 2826:0002 (00B2 call 0473 -> 055A/05A9/05FE/0651 -> 0D20 -> 0D59 lcall F8DD, and the [7A54] mouse handlers at 00E1..0156), so its eye and hover tests see the moved eye, but its MAP1 and FLOR words are read at [CB90], the voxel the frame STARTED in: only 0000:C923 writes [CB90] (C960, C976), the frame loop calls it at 0000:A385 before F57C at A3B3, and 2294:01E8 writes it once at mode entry (read for the walker-state review, 2026-10-15); 2826:009A..00A9 take no input while falling or jumping, the walker carried along C3DA at its speed (read by the walker-state design, not emulated).
- **Stale targets** (F9DF..F9F9 -> F73B): FLOR is never read under a non-zero MAP1 word while the eye is at least 60 (3.4); retail has 51 interior and 451 wilderness flats and 717 interior and 409 wilderness platforms over chasm floors.

## 4. Controls

| Claim | Investigator | Verifier | Score (near misses) |
|---|---|---|---|
| Octagonal distance, the two functions | EMULATED | CONFIRMED | walls 3,000/3,000, floors 3,000/3,000 (section 1.3) |
| Light list (E12E) | EMULATED | CONFIRMED | 300/300 (no shrink 13, half 13, Euclidean range 183, range 1,024 18) |
| LGT tables | MEASURED | CONFIRMED | |
| Far walk | EMULATED | CONFIRMED WITH PRECISION | 29,081/29,081 columns (exact rounded 15,494; step after 27,750; one row per face 9,037) |
| Floor knots | EMULATED | CONFIRMED | 1,200/1,200 (rounded 403; divided by 20 228) |
| Where each table applies | READ, EMULATED | CONFIRMED except fog interiors | ramp thresholds 16/16; fog interiors corrected (section 1.7) |
| Eye 60 | READ | CONFIRMED | |
| Wall height D80C | READ, MEASURED | CONFIRMED WITH CORRECTION | handler emulated on all 93 .INF; package 93/93 (first or last line alone 91) |
| Body 40/41, square | EMULATED | CONFIRMED | free 40..127, 0..87, 40..87; corner 40 x 40; E3A1 24..103 |
| Step (FB81) | EMULATED | CONFIRMED | 7,680/7,680 (section 3.3) |
| Platform census | MEASURED | CONFIRMED WITH CORRECTION | 945, not 948 |
| Fall | EMULATED | CONFIRMED | both parities |
| Jump | READ | CONFIRMED WITH CORRECTION | |
| Speed and ramp | EMULATED | CONFIRMED | 400/400 (ignoring burden 23) |
| Per-kind masks (F697 -> FC5B) | EMULATED | CONFIRMED | 3,000/3,000 neighborhoods, every cell and stamp (BMT's former kinds 472, a 40-unit square body 974) |
| Swimmer (FLOR below 60) | EMULATED | CONFIRMED | 1,500 + 1,500 neighborhoods (BMT's IsChasm 1,070, MAP1 also tested 903) |
| Climb window | EMULATED | CONFIRMED | 2,048/2,048 ([axis - 0x10, axis + 0x0F]; symmetric +/-0x10 2,044) |
| Stale targets | EMULATED | CONFIRMED | 44 walks |

## 5. BMT

### 5.1 What BMT does

- **\*CEILING** (`ArenaInfFile.Ceilings`, `ArenaVoxelCeiling.Resolve`): every line kept in file order, its numbers read as F06B reads them over the file's CRLF text, the state resolved as EF7A leaves it: the last line's height (100 for 32 or less) and fog flag, every scale of 32 or more in turn (`ArenaRaisedPlatformTable` applies them one after the other, truncating each), the ceiling texture the slot loaded after the last line. Every consumer reads that state through `ArenaInfVoxelTextures.Ceiling`: the voxel mesher (wall height, platform heights, the interior ceiling and its texture, and no ceiling in a fog interior), the flats (a ceiling-hung flat, a flat on a block), the walk collision (D80C, platform heights), the scene readers' native rows (level row payload version 2: `ceiling.boxScales`, `ceiling.fogInterior`; the .INF row lists every directive), the record browser (`CeilingHeight`, `CeilingBoxScale`, `FogInterior`, `CeilingDirectives`) and `classic level` (the wall scale). The 2D maps use no heights. The third number, called `OutdoorDungeon` until B7b, is `FogInterior`.
- **Walk collision** (`ArenaVoxelCollision`): the body is ACD.EXE's (walk masks, 2026-10-13, `c090808f`): each voxel's kind stamps its mask (3.6, `ArenaWalkShape`) shifted 11 cells in the native frame at every height, the move tested full, then x only, then z only; a raised platform passes by FB81 exactly (`ClassifyPlatform`, a blocked one stamping full); below an eye of 60 FLOR decides, so a swimmer stays in its pool, swims under walls and climbs out facing an edge (the camera's facing as the view heading C3DA, rising 6 a frame with the walker held, then the hover); the ground is F73B's (a platform stood on when its bottom is at or below an eye of at least 60 and, outside the wilderness, its top + 60 within D80C), the base floor 0 under any non-zero word with equal bytes (F9F0, bit 15 or not), the walker's previous target under any other non-zero MAP1 word (E8BC, held per walker, even over water: a walker coming off a platform floats at its eye), the base floor 0 shown on a chasm voxel's rim at an eye of 60 whatever its MAP1 word (the game's lower target kept in the walker's state, never the 0), and a swimmer over a non-chasm voxel stands on its floor (it used to get no ground and walk out under the floor); the ceiling is the interior's D80C and, for an eye of 60 or more, a platform's bottom above the eye (below 60 neither the climb nor a FLOR target rise tests a platform). The wilderness rule applies to a level of kind `Wilderness`: the catalog's `.RMD` chunks and a generated city's wilderness window; map levels with an INFO are interiors and the rest cities. A start pose stands on the ground an eye of 60 finds, as the game enters a level.
- **Walker state** (plan F1, `b3336942`): what the game keeps between frames travels with the Shared camera, per walker, as `ArenaWalkerState` (the eye target E8BC, the hover E39F, this sample's climb), through Shared's `ICameraWalkerCollisionProvider` (`5ccfb852`), whose walker queries also receive the camera's ground-plane facing after the sample's look and the sample's time; the state is published with the camera or not at all, and starts fresh (the base floor's target) on every new walk, mode change or view. A jump is refused below an eye of 60, over a chasm under MAP1 0 in the voxel the sample's move started from ([CB90]) and in the hover. One sample a frame at the 18.2 Hz cap walks frame for frame with the game: 14 rising frames held at offset 84 out of an interior pool, eye 60 and the move in frame 15 (the investigator's emulated frames). The stateless members answer for callers that hold no walker (the start pose, `IsOpen`): a fresh walker's ground, and a climb keyed to the requested displacement that moves at once.
- **Motion** (`ArenaWalkMotion`, the Shared `CameraMotionOptions`):

| Option | Value | The game | Approximation |
|---|---|---|---|
| Eye height | 60 | C3D2 = 60 (0000:A24A) | exact |
| Walk speed | 364 units/s | 20..27 units a frame by Speed, at most one frame per 18.2 Hz tick | the base 20 at the cap; no 8-frame ramp, no mouse bands, no back or swim speeds |
| Gravity | 1,300 units/s squared | 4 a frame, doubling after odd frames | fitted to the fall's duration over drops of 4..256 at 18.2 Hz (log time ratio rms 0.097, about 1% slow); deep falls land late (400: 0.78 s against 0.60..0.66 s) |
| Jump speed | sqrt(2 x 1,300 x 30) = 279.3 units/s | ten frames, apex 30 | the apex exact in the limit; 0.43 s in the air against 0.55 s; the Shared camera's integration lands about 28 at 60 frames a second |
| Ceiling headroom | 0 | the eye capped at D80C; a platform walked under while its bottom is above the eye | exact for the cap; a jump that reaches a platform's bottom stands on it, as the game's |
| Step smoothing | 1,000,000 a second | the step is instant (0000:FADA) | instant within any sample |
| Fall threshold | 1 unit | any lower target starts the fall | drops of a unit or less settle at once |
| Climb rise | 109.24 units/s (6 a frame at the cap) | 6 a frame (0000:F98B), the walker held | exact at one sample a frame at the cap; continuous at a faster rate, reaching 60 within the game's last rise frame (15 / 24 / 19 / 12 frames) |
| Hover | 0.3296 s (6 frames at the cap) | E39F = 6 (0000:F9B6), counted down first in every frame | exact at one sample a frame at the cap; continuous at a faster rate |

### 5.2 What BMT does not draw

- **Lighting.** None of section 1 is drawn. It is view dependent (the player's light moves with the eye, rows come from the eye's distance to each face end point and floor knot, the near walk dithers in screen space), so it belongs in a per-game shader of the merged renderer (R7): shade through the LGT as a 256 x 16 lookup (rows 13..15 = C3C6), not an RGB factor; walls per vertex at the face end points with the + BB02 back-face penalty; floors and ceilings per pixel; flats at the anchor; caps never. The world viewer draws Arena with its generic scene lighting, as before.
- **Walk:** the acceleration ramp, levitation, mouse speed bands, creatures' 24-unit bodies, the fall's center pull (FB21), the walker carried along C3DA while it falls or jumps (2826:009A..00A9), the fast climber, water walking and the boat; doors are passable (5.3).

### 5.3 Stated choices

- A walker placed above a wall or a MAP2 storey (by flight) stands on its top; walls still block at every height, so it can only step off.
- MAP2 never blocks and is never a ceiling (the game's walk never reads it), but a walker above a storey stands on it.
- A fresh walker (level entry, a teleport, a new view) holds the base floor's target; the game never initializes E8BC (only F766 and FA62 write it), so its walker keeps the target it had before.
- Doors stay passable: BMT has no click verb; the game blocks a closed door until clicked within one voxel (2826:09DE..0A42), and its 345 LOCK-listed doors need a key or a pick roll.
- The rim of a chasm voxel at an eye of 60 is ground 0 whatever its MAP1 word, a lower target shown there and never stored: the game starts the fall at once and pulls the walker 16 a frame toward the center (FB21), which needs a displacement from the collision that the Shared camera does not take.
- The climb's rise and the hover are continuous at the 18.2 Hz cap (exact at one sample a frame; at 60 Hz the climb reaches 60 within the game's last rise frame); the game's acceptance of the refused test itself when a rise lands exactly on 60 is not modeled (no resting swim eye reaches it); no fast climber, no boat.
- Swimming under walls is allowed (the game's behavior). Off-level voxels are full; the zero-stamp quirk is not modeled (no retail word reaches it).
- `IsOpen` (the start pose) keeps its rule that a voxel whose floor is a chasm below 0 is not open; read literally, !Blocked(center, floor + 60) would open a pool voxel. Owner ruling 2026-10-14: never open in water; a start point whose voxel is a chasm opens at the open voxel nearest it (no retail start does: 119 of 119 map starts, 257 of 257 emulated city starts and the RANDOM1 arrival cell are floors; `91fba648`).
- A swimming walker's eye stays 2 above the drawn surface (`SwimClearance`, docs/formats/arena-chasms-20261009.md).

## 6. Open

The frame rate in play (so every per-second figure); keyboard speed; the thick-fog FOG.TXT pass; the near walk's own interpolation; which attribute bytes are Strength and Speed; which entities use the 24-unit body; the light-cache key (a sum of x >> 9 and z >> 9); stale flat flags with projectile lights; projectile radii other than 500; the night sky beyond the palette ramp; the meaning of C398 bit 0, C39A bit 2 and [05CA] bit 0, and the callers of 0000:1FEF (docs/formats/arena-walk-masks-20261013.md); 2826:009A..00A9 (no input while falling or jumping, read, not emulated).
