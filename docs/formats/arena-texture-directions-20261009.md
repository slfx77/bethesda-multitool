# Arena texture directions and platform geometry, read from ACD.EXE (2026-10-09)

**Sources.**
- **Executables:** ACD.EXE v1.07, A.EXE v1.06 and v1.04, rebuilt as MZ by `TestOutput/arena-exe-re-20261007/` (sha256 v1.07 `c8c91c7e...2049`). The 33 routines below are instruction-identical in all three builds apart from remapped addresses, and the tables D74A, E8EE, CC04, CC74, CC94 and CB94 are byte-identical.
- **Investigator:** `TestOutput/arena-texture-directions-re-20261009/` (scripts, receipts, renders).
- **Independent verifier:** `TestOutput/arena-texture-directions-re-20261009-verify/VERDICT.md` (its own harness; the investigator's scripts never opened). Every claim below is CONFIRMED there, one with a correction (the platform side window wraps, section 4).
- **Method:** frames drawn by ACD.EXE's own code in unicorn on synthetic levels, with coded textures (texel = column + 1 in one render, row + 1 in the other), so every screen pixel names the image texel the game drew; every reading scored against its near misses (mirrored, flipped, transposed, rotated) on the same pixels. Retail legible art: WALLD.SET chunk 1 ("R.I.P") and CASA.SET chunk 3 ("HONOR").
- **Addresses** are image-relative `SEG:OFF` in v1.07; DGROUP is 3BA0. Native frame: x WEST, y DOWN, z SOUTH, 128 units per cell. BMT frame: +X east, +Z south, Y up; u = image column, v = image row (row 0 at the image's top), in texels 0..64.

**Labels.** [READ] from the code, [EMULATED] the game's instructions run in unicorn, [MEASURED] retail data.

## 1. Texture storage and the u origin

- Every 4,096-byte chunk an `.INF` line names, floors and walls alike, is stored TRANSPOSED by 0000:B15B: byte 64c + r holds image row r, column c. The loader's straight-copy branch is dead (C8EF is only ever written with bit 7 alone). [READ, EMULATED]
- A wall face is the quad from point 0 to point 1 of an entry of the face table DGROUP:D74A; 0000:D27A copies the DISPATCHER's face into bp and exchanges x0/x1 when bp = 2 and z0/z1 when bp = 1. Image column 0 is drawn at point 0, whichever side is seen (0000:AD38..AD61, the near walk 0000:BBB6, the far walk 0000:AE59); row 0 at the face's top. [READ, EMULATED]

## 2. Face kinds

| Face kind | Game | Control (claim / best near miss) |
|---|---|---|
| Solid wall (and 0x9 transparent wall) | column 0 at the face's LEFT edge seen from outside, row 0 at the top (N face east end, W north end, S west end, E south end) | 66,560 of 67,088 px; mirrored 4,052 |
| Edge plate (0xA), plate on edge k = bits 6..7 | the swap keys on the dispatcher's row-pass face (2 when the plate's row is above the viewer's), so: N column 0 at the WEST end seen from outside (mirrored) and from inside in the plate's own row (reads right), at the EAST end from rows further south (mirrored); W SOUTH end from both sides; S west end outside, east end inside (reads right both sides); E NORTH end from both sides. Drawn once, never culled | 256,675 of 275,723 px; BMT before 27,563; "no swap" 237,472 (fails exactly the rows-south views) |
| Door (0xB), closed | the voxel's FOUR outer faces exactly like a solid wall (no plate, no orientation), culled and neighbor-skipped like a wall; texel 0 transparent | 50,412 of 50,412 px; BMT's mid-voxel plate 1,800 |
| Diagonal (0xD) | column 0 at the NE corner (bit 0x100 clear) or the NW corner (set), from both sides | 11,440 of 11,440 px |
| MAP2 storey | drawn only outdoors (C398 & 4); u as a wall; each storey 99 units tall from y = 99, showing rows 0..63 from its top; texture = low & 0x3F | 9,366 of 9,630 px outdoors; indoors nothing drawn |
| Floor and interior ceiling | the casters (0000:D78C) read texel 64 ((z/2) & 63) + ((x/2) & 63), so image ROW = (x mod 128)/2 running WEST and COLUMN = (z mod 128)/2 running SOUTH, texel (0, 0) at each cell's north-east corner; the ceiling uses the *CEILING slot (the texture loaded next) and the same mapping | 181,722 / 184,314 px; best other symmetry 10,534 / 10,204; BMT before 556 / 480 |
| Platform top (and solid-block / MAP2 caps) | corners SE, SW, NW, NE carry (s, t) from DGROUP:E8EE and the span filler fetches (t & 0xFFC0) + (s >> 8): rows run WEST (row 0 on the east edge), columns run NORTH (column 0 on the south edge), texel (0, 0) at the SE corner; the platform top uses the *BOXCAP slot | corner texels 14 of 14; best other 8 of 14 |
| Platform underside | drawn when the eye is below the platform, at its bottom + 2 units, with the SAME *BOXCAP slot and the floor's mapping (rows west, columns south, (0, 0) at the NE corner) | corner texels 17 of 19; best other 9 of 19 |
| Platform side | wall u; the texel window is AA9E = 4 (t + 1) rows from AAA0 = 64 - AA9E - offset, offset = 8h in interiors, 0, 16, 32, 48, 36, 8, 44, 16 (h = 0..7) in cities, (8h + 4) & 63 in the wilderness; never scaled by *CEILING | 53,500 of 53,500 px; BMT before 18,146 |
| Pit wall (chasm border) | wall rule seen from the pit (docs/formats/arena-chasms-20261009.md) | 237,727 of 242,651 px |

Texel 0 is skipped (the background shows through) whenever DGROUP:BA7F is non-zero (`test byte [BA7F], 0xFF` at 0000:B8BA, B909, B9ED, BA5E): set to 1 for a 0x9 transparent wall (0000:CD0B), a door (CD6B), a raised platform (CF09) and, through 3 and 2 (CD58, CF53, D28A), an edge plate; pit walls in interiors and the wilderness (D0E9, D14E); left at 0 for solid walls (0000:ADBE..ADCD reset it after every face). [READ; doors EMULATED: texel 0 drawn 0 px on a door, 68 on a solid wall]

## 3. Platform geometry

- The 56 words at CB94 are reloaded from CC04 for every level (0000:EC16); in the wilderness each becomes (w x 192) >> 8 (EC22..EC3D); a *CEILING second number n of 32 or more then makes each (w x n) >> 8, in every world (0000:EFAE..EFC9). Both are `mul` then `shrd ax, dx, 8`: truncated. [READ, EMULATED]
- Bottom D800 = word[h] (interior), word[8 + h] (city), word[16 + h] (wilderness); top D802 = D800 + word[24 + t] in interiors AND cities, word[40 + t] in the wilderness. [READ, EMULATED: 37 of 37 renders]
- So a city platform takes the interior thickness row, and in the wilderness heights and thicknesses are both scaled by 192/256.

## 4. The side window wraps

0000:B8A2 adds AAA0 to the column's offset with no clamp: when 4 (t + 1) + offset > 64, the top -AAA0 rows come from the PREVIOUS column's rows 64 + AAA0..63 (for column 0, the previous texture slot's last column). 12 of the verifier's 37 cases do so; about one retail platform in ten. [READ, EMULATED]

## 5. BMT (`ArenaSceneAssembler`, `ArenaRaisedPlatformTable`)

BMT follows sections 2 and 3 on every face, with three stated presentation choices:
- An N edge plate's inner side is view-dependent (reads right only from the plate's own row); BMT keeps it mirrored, exact for every viewer outside that one row (the verifier's recommendation, kept by owner ruling 2026-10-14).
- The wrapped side window keeps its rows and samples the face's own column through a repeating sampler: one column off from the game's (section 4).
- The game's cap texture CD06 (*TOP & 15) is 0 in 91 of 93 retail .INFs and "*TOP 0" in the other two. This does not establish a black or absent roof. CD06 is copied into D804 at CBEC/CBEF, then CC5F calls B2E5. B2EC decrements the selected texture ID before unsigned division by 15: zero wraps to FFFF, giving quotient 1111 and remainder zero. The page selector 5C8A rejects an out-of-range page at 5C91/5C95 without remapping it. Consequently a cap can read the previously mapped texture page. Following the owner's 2026-10-27 ruling, BMT keeps the existing MAP1 wall and terminal MAP2 cap geometry but substitutes opaque, unlit solid black for this undefined texture. This replaces the former own-wall texture; it is an explicit presentation choice, not qualified original roof appearance. Authored *BOXCAP platform tops and interior ceilings keep their own materials.

### Original-game elevated inspection, 2026-10-27

The original Steam ACD.EXE was run in the installed DOSBox 0.74 using the owner's outdoor `ChatGPT` save. Controlled camera heights of 450/600 exposed noisy top surfaces. A closer view at height 430 showed the Mages Guild walls still recognizable beneath roof fragments from unrelated textures. By that capture the game's clock had naturally cleared the fog; neither weather nor the clock was edited. The observed fragments are consistent with the invalid cap-page selection above, but this run did not trace each cap's actual EMS mapping and does not establish one deterministic replacement texture.

Blank grey ground in the earlier high views is not evidence that the mesh is absent: the native floor caster's distance grows with eye height, and fog can cover the entire visible ground at these elevations. The nearby roof comparison is the useful observation. A normal-height control, elevated views, runtime addresses, original executable hash and restoration result are retained under `TestOutput/arena-exterior-sky-20261026/roof-runtime/`. All 77 saved-game/configuration input hashes remained unchanged after the experiment. The owner then selected a clean substitute rather than reproducing undefined texture-page contents. BMT uses closed solid black caps. The scene's geometry diagnostic and roof material rule record that substitution; black is not claimed as a verified original-game surface.

Not reproduced (sub-texel or screen-space): the near and far walk quantization, the casters' one-step rotation and two-row horizon offset, the two-row raise of far z-facing pit walls, the affine filler's distortion, and the open-door animations (0000:D344 swings a type-0 leaf about its column-0 edge into the voxel; 0000:BAF3 slides types 1..3).
