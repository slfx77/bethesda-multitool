# Arena orientation, read from ACD.EXE and A.EXE (2026-10-07)

**Sources.**
- **Executables:** ACD.EXE v1.07 (the CD build; the Steam install's `ARENA\ACD.EXE`), A.EXE v1.06 (Steam's floppy build) and A.EXE v1.04 (the floppy release), each unpacked from PKLITE and rebuilt as a standard MZ by the foundation package `TestOutput/arena-exe-re-20261007/` (`out/v107/ACD.EXE` sha256 `c8c91c7e...2049`, `out/v106/A.EXE` `488baa3e...8c16`, `out/v104/A.EXE` `c2cec367...7a06`).
- **Investigator:** evidence under `TestOutput/arena-orientation-re-20261007/` (`REPORT.md`, `dumps/`, `receipts/`, `scripts/run_all.py`).
- **Independent verifier:** evidence under `TestOutput/arena-orientation-re-20261007-verify/` (its own MZ loader and unicorn harness, none of the investigator's or the foundation's scripts imported; `scripts/run_all.py` regenerates `out/*.json`, `out/listings_v107.txt` and `out/inputs.json` with every input's SHA-256).
- **Retail art:** `SLIDER.IMG` (2,023 bytes, headerless 289 x 7), `COMPASS.IMG` (a 38 x 17 frame at x 141) and `AUTOMAP.IMG` (320 x 200 with its palette), all from `GLOBAL.BSA`.
- **Method:** capstone 5.0.6 (16-bit) listings and unicorn 2.1.4 runs of the shipped instructions. Every routine is located by a byte signature that matches exactly once per build, and every data word is read off the located routine's own operands. Nothing was built and the game was not run.
- **Addresses** are image-relative `SSSS:OOOO` in v1.07 unless stated (Ghidra's MZ loader adds 0x1000 to the segment); DGROUP is 3BA0. Section 9 gives v1.06 and v1.04.

**Labels.** read-from-code (with an address), emulated (unicorn on the shipped bytes), measured (retail data), inferred.

## 1. Verdict (settled)

- **North is -z and east is -x** in the game's world. MIF row 0 is the north edge and column 0 the east edge: within a row, columns run EAST to WEST; rows run north to south.
- **The game's native frame is +x west, +y down, +z south**, and the 3D view shows it right-handed: facing north, east is drawn on the right.
- **BMT's mapping is right.** Voxel (c, r) spans X from W-1-c to W-c and Z from r to r+1, Y up; +X east, +Z south, north -Z. That frame is a proper rotation of the native one (X = W - x/128, Y = -y, Z = z/128; determinant +1), and the `XnGineGlbFrame.ArenaYFlip` export (F = diag(1, -1, 1); its winding is corrected in section 13) delivers exactly that frame from the assembler's Y-down build, so the GLB is a proper image of what the game shows, not a mirror. Building in the native frame and exporting through the XnGine half turn would also be proper and would only turn the level 180 degrees about Y.
- All three builds agree in every control (section 10). Only BMT's comments were wrong: "west-to-east" columns in `ArenaMifFile.cs`, and "which way is north is not measured" in `ArenaSceneAssembler.cs` and `XnGineGlbFrame.cs`.

## 2. Position words and MIF indexing

- Working camera words (DGROUP): C3D0 = x, C3D2 = positive eye height above the floor (60 standing), C3D4 = z, C3DA = heading [read-from-code]. The native vertex frame remains Y down: AC55 adds the positive eye height to vertex Y before projection. Increasing the height therefore raises the camera.
- The authoritative position is BA62/BA64/BA66. A3AA copies those three words into C3D0/C3D2/C3D4 before movement, and A3B6 copies them back afterward. Changing only C3D2 is overwritten on the next update. A controlled DOSBox 0.74 run of the original Steam ACD.EXE on 2026-10-27 confirmed that changing both height words and temporarily setting the falling step E8BE to zero holds an elevated view. This is an inspection technique, not evidence of a normally attainable player position. The original pose, falling step and experimental instruction bytes were restored; all 77 saved-game/configuration input hashes, including the owner's new `ChatGPT` save, remained unchanged. Compact observations and screenshots: `TestOutput/arena-exterior-sky-20261026/roof-runtime/`.
- `0000:F697`: the plane lookup index is (z >> 7) * 256 + (x >> 7) * 2 [emulated: 256/256; transposed 0/256].
- `2294:01D7`: the player's cell word is ((z >> 7) << 8) | (x >> 7) * 2 [emulated: 256/256; transposed 3/256]. v1.04 builds the same word in a different shape at `0000:C94D`.
- `0000:4964`: "Your position is %d, %d." prints (column, row) = (x >> 7, z >> 7) [emulated: 64/64; (row, column) 0/64].
- `0000:E8C9` reads the MHDR payload to DGROUP:C342; `0000:E90B` copies start x (MHDR+2) to C3D0 and start y (MHDR+10) to C3D4 [read-from-code]. So `ArenaMifStartPoint.X` is the game's x and `.Y` its z.
- `0000:EB53`, the plane copy, writes MHDR+23 rows of MHDR+21 words each into memory rows of pitch 0x100, in order [emulated on a 37 x 23 plane: 851/851; columns mirrored 23, rows mirrored 37, transposed 23]. MHDR+21 is the width (the column count) and MHDR+23 the depth (the row count), the offsets `ArenaMifFile` reads; the automap's cell reader `0000:303C` bounds its column and row arguments by the same two words.

## 3. Heading

- 512 steps per turn. The sine table DGROUP:B03C holds 32767 sin(2 pi i / 512) for 640 entries, so B13C is the cosine [read-from-code].
- **Movement** `0000:F8E1`: x += v sin h, z += v cos h [emulated over all 512 headings: 512/512; transposed, x reversed and z reversed 2/512 each; both reversed 0/512]. Its mouse-band callers (`2826:055A..069F`, zone table DGROUP:79D8) move forward at h, backward at h + 0x100, and strafe at h - 0x80 (bottom-left mouse band) and h + 0x80 (bottom-right band).
- **Compass** `0000:4D7C`: copies a 32 x 7 window of SLIDER.IMG, starting at column ((h + 0xE0) & 0x1FF) >> 1, to screen (144, 7); COMPASS.IMG's needle marks sit at x 160, window column 16. SLIDER.IMG's cardinal glyphs (palette index 158) are at columns 63-66 (E), 127-130 (S), 190-195 (W) and 254-259 (N, repeated at 0-3). Emulated over all 512 headings, the needle's bearing is 180 + h * 360 / 512 on 512/512 (north-first 0/512; counter-clockwise 4/512; 0 = E or 0 = W 0/512). So **heading 0 = S, 0x80 = W, 0x100 = N, 0x180 = E**, increasing clockwise.
- **Turning:** the right-middle mouse band (x 235..319, `2826:06FA`) adds to the heading and the left band (x 0..86, `2826:06A0`) subtracts [emulated from 0x100: 0x104 / 0x108 / 0x10C and 0xFC / 0xF8 / 0xF4]. Turning right is clockwise.
- Together: heading 0x100 (N) moves -z and heading 0x180 (E) moves -x, so north = -z = -row and east = -x = -column.

## 4. Automap

- Draw loop `0000:2F6D`: screen x = 25 + 3 (A + 59 - column) and screen y = 40 + 3 (row - B), A and B being the window origin words [emulated: 2,520/2,520 cells; columns running right 0; rows running up 0]. Columns run leftward and rows downward.
- AUTOMAP.IMG's compass rose shows N up, E right, S down and W left [measured: rendered with its own palette]. Row 0 (north) is at the top and column 0 (east) on the right, so the automap shows north up.
- Player arrow `23F1:0219`: glyph ((h + 0x20) & 0x1FF) >> 6 of eight 3 x 3 glyphs pointing down, down-left, left, up-left, up, up-right, right and down-right [emulated, glyph centroid: 8/8 under "0 = S, clockwise, N up, E right"; north-first 0/8; counter-clockwise 2/8].

## 5. Direction words

- `2DA2:0470` takes the angle from the player's cell to a target cell (`0000:1226` -> `0000:E06A` -> `0000:E084`) and picks string ((angle + 0x20) >> 6) mod 8 of "north, northeast, east, southeast, south, southwest, west, northwest" [emulated: a target toward -row is "north" and toward -column "east", 256/256; +row = north 0, +column = east 0, transposed 0]. A second, text-based label source, independent of the compass art, and it agrees.

## 6. 3D view chirality

- **Rotation** `0000:93BC` (di = heading): (a, c) -> (a cos h - c sin h, a sin h + c cos h), applied to (x - px, z - pz) at `0000:AC49..AC9A`. With f(h) = (sin h, cos h) the facing, lateral = dot(d, f(h + 0x80)) and depth = dot(d, f(h)) [read-from-code].
- **Projection** `0000:ADD4` -> `0000:E032`: sx = cx + 160 lateral / depth and sy = cy + 160 y / depth; cx = (0 + 319) / 2 from the viewport DGROUP:C39C (`0000:A5D1`), and the scale words CCF4/CCF6 hold 160 at load (no direct write found) [emulated: 242/242 random points on the clockwise side of the facing land right of center, mirrored 0/242; sx = 159 + 160 lateral / depth within 1 on 242/242].
- **Screen to world** `0000:DB43` (rotation by -h): a floor point right of center lands on the h + 0x80 side [emulated: 128/128; mirrored 0/128]. The routine at `29CF:00D2`, which fills a record with the player's position and a heading taken from the cursor, likewise uses heading + (mouse x - center) / 2.
- Facing north (h 0x100), a point 45 degrees clockwise (north-east: dx -566, dz -566) projects to sx 319 [emulated]. **Facing north, east is drawn on the right: the view is proper.**
- One inferred link: buffer x increases to the right on the display (mode 13h). The art supports it: SLIDER.IMG's E, S and N glyphs read correctly only with buffer x increasing rightward, and the 3D view is drawn into the same kind of 320-wide buffer.

## 7. Wall faces and edge walls

- The face table DGROUP:D74A holds 8 entries of (x0, x1, z0, z1) offsets within a voxel: 0 = the -z edge, 1 = +x, 2 = +z, 3 = -x, and 4..7 the same four edges for edge walls [read-from-code].
- `0000:D27A` draws face f from entry f; for an edge wall (`0000:CD4C` puts bits 6-7 of the voxel word's low byte into DGROUP:CCF8) it draws entry 4 + orientation [emulated: 64/64 faces and 256/256 edge walls on the predicted edge; the east-west mirrored reading matches only the north and south cases, 0 of the west and east ones].
- `0000:AE0D` culls face f unless the player is on its outward side [emulated: 400/400 with outward normals -z, +x, +z, -x for faces 0..3; east-west mirrored 187/400]. The dispatcher `0000:CB20` asks for face 2 (south) when the voxel's row is less than the player's and face 1 (west) when its column is less, with neighbor offsets +0x100 (row + 1) and +2 (column + 1) [read-from-code].
- So faces 0..3 and edge orientations 0x00 / 0x40 / 0x80 / 0xC0 are the voxel's N, W, S and E sides, and BMT's 0/4/8/C (= (map1 & 0xC0) >> 4) -> N/W/S/E table is the game's.

## 8. The sun rises in compass-west

- **Clock:** game minutes in DGROUP:05CC; `0000:16F7` sets the time-of-day word CCFE = (minutes mod 1440) * 1024 / 1440. The clock text `0000:1486` calls minute 0 "12:00 midnight", 360 "6:00 in the morning" and 720 "12:00 noon" [emulated], so CCFE 0x100 is 06:00 and 0x300 is 18:00.
- **Sky transform:** `0000:E41A` draws the sun only while 0x100 <= CCFE < 0x300, from the vector (0, 15000, 0) through `0000:E51B`: rotate (x, y) by t = (CCFE >> 1) & 0x1FF (`0000:93F0`: (x, y) -> (x cos t + y sin t, -x sin t + y cos t)), tilt (y, z) by -(CB66 + E052) (`0000:9388`), then the world's own heading rotation `0000:93BC` and projection `0000:E032`. The sky vector lives in the same world axes as the walls.
- **What it computes** [emulated in all three builds]: before the tilt the sun's direction is (x, y down, z) = (15000 sin t, 15000 cos t, 0). At 06:00 (t 0x80) it is on the horizon at +x, dead ahead at heading 0x80 (0x7F after rounding), where the compass reads W. At noon it stands 80.9 degrees up, leaning 9.1 degrees toward -z (compass north) with the tilt words at their load values (CB66 = 0, E052 = 13). At 18:00 it is on the horizon at -x, heading 0x180, compass E.
- **No other angle origin is available.** The time origin is pinned by the game's own clock text and by the visibility window (the sun appears and disappears exactly on the horizon), and +x is the axis the compass labels W. In Arena the sun rises in the west and sets in the east; a BMT sky that follows the code should do the same.
- Turning the labels 180 degrees (heading 0 = north) would make this an Earth-like northern-hemisphere sky (eastern sunrise, noon sun to the south), but the compass glyphs, the automap rose and arrows and the direction words all refute that labeling.

## 9. Versions

Every routine below has the same shape in all three builds apart from data offsets and call distances; v1.04's cell-word builder differs in shape and gives the same word.

| Routine | v1.07 ACD.EXE | v1.06 A.EXE | v1.04 A.EXE |
|---|---|---|---|
| Map lookup | 0000:F697 | 0000:F617 | 0000:F673 |
| Cell word | 2294:01D7 | 211A:01DD | 0000:C94D |
| Position print | 0000:4964 | 0000:4947 | 0000:4998 |
| MHDR read / start position | 0000:E8C9 / E90B | 0000:E849 / E88B | 0000:E8D5 / E917 |
| Plane copy | 0000:EB53 | 0000:EAD3 | 0000:EB5F |
| Movement | 0000:F8E1 | 0000:F861 | 0000:F893 |
| Compass | 0000:4D7C | 0000:4D5A | 0000:4DF9 |
| Turn bands (left / right) | 2826:06A0 / 06FA | 268A:069E / 06F8 | 261A:0679 / 06D3 |
| Rotation | 0000:93BC | 0000:937E | 0000:940A |
| Projection | 0000:ADD4 | 0000:AD54 | 0000:ADE0 |
| Screen to world | 0000:DB43 | 0000:DAC3 | 0000:DB4F |
| Automap loop / cell reader | 0000:2F6D / 303C | 0000:2F5D / 302C | 0000:2F1A / 2FE9 |
| Automap arrows | 23F1:0219 | 226B:01FC | 2268:01F6 |
| Direction words | 2DA2:0470 | 2C03:046C | 2B88:0468 |
| Face choice / geometry / cull | 0000:CB20 / D27A / AE0D | 0000:CAA0 / D1FA / AD8D | 0000:CB2C / D286 / AE19 |
| Clock / clock text | 0000:16F7 / 1486 | 0000:16CF / 145E | 0000:16E7 / 1465 |
| Sun / sky transform | 0000:E41A / E51B | 0000:E39A / E49B | 0000:E426 / E527 |
| Position x, z, heading (DGROUP) | C3D0, C3D4, C3DA | C242, C246, C24C | BD06, BD0A, BD10 |
| Face table (DGROUP) | D74A | D5BC | D080 |

## 10. Controls (identical in all three builds)

Investigator, evidence under `TestOutput/arena-orientation-re-20261007/receipts/`:

| Check | Reading under test | Near misses |
|---|---|---|
| Movement, all headings | 512/512 | at most 7/512 |
| Projection right / left / ahead / floor / turn | 128/128 each | mirrored view 0/128 |
| Screen to world | 128/128 | 0/128 |
| Compass needle | 512/512 | north-first 0; counter-clockwise 8 |
| Direction words | 112/112 | 0 to 30 |
| Automap arrows | 8/8 | 2/8 |
| Automap blit | 5/5 | 0/5 |
| Position print | (column, row) 3/3 | (row, column) 0/3 |
| 400 random points, compass-based | 400/400 | mirrored 0/400 |
| Save planes vs MIF (MAP1) | .00 2,419/2,500, .01 2,414/2,500, .02 625/625 | best 525/2,500, 267/625 |
| Wall face u direction | 4/4 | 0/4 |

Verifier, evidence under `TestOutput/arena-orientation-re-20261007-verify/out/`:

| Check | Reading under test | Near misses |
|---|---|---|
| Plane lookup index, 256 random (x, z) | 256/256 | transposed 0 |
| Cell word, 256 | 256/256 | transposed 3 |
| Position print, 64 | (column, row) 64/64 | (row, column) 0 |
| MIF plane copy, 37 x 23 | 851/851 | columns mirrored 23, rows mirrored 37, transposed 23 |
| MHDR offsets (start x, start y, width, depth) | +2, +10, +21, +23, as `ArenaMifFile` reads them | |
| Movement, 512 headings | 512/512 | transposed 2, x reversed 2, z reversed 2, both reversed 0 |
| Compass needle (emulated pixels matched against SLIDER.IMG) | 512/512 | north-first 0, counter-clockwise 4, 0 = E or W 0 |
| Turn bands | right adds, left subtracts (3 cursor positions each) | |
| 3D projection, 242 random points | 242/242 | mirrored 0 |
| Screen to world, 128 floor points | 128/128 | mirrored 0 |
| Automap cells | 2,520/2,520 | columns running right 0, rows running up 0 |
| Automap arrows | 8/8 | north-first 0, counter-clockwise 2 |
| Direction words, 256 targets | 256/256 | +row = north 0, +column = east 0, transposed 0 |
| Face edges, 64 | 64/64 | east-west mirrored 32 (north and south cases only) |
| Edge-wall edges, 256 | 256/256 | east-west mirrored 128 (north and south cases only) |
| Face culling, 400 | 400/400 | east-west mirrored 187 |
| Sun at 06:00 | on the horizon at +x, heading 0x7F..0x80, compass W | |

The investigator notes that "both axes reversed plus a mirrored view" also scores 400/400 on its point check; movement plus the compass, and the direction words, rule it out.

## 11. What stays open

- Mode 13h left-to-right screen x is inferred, as for the other XnGine work (supported by the slider glyphs reading correctly).
- Texture u: the investigator reports u running left to right on all four faces of a solid voxel seen from outside (`0000:AD40`, 4/4); the verifier did not re-derive it. Whether u = 0 is the image's column 0 is not traced.
- Door, diagonal, edge and MAP2 texture directions are not traced.
- The sun's tilt words are not interpreted: CB66 is loaded from DGROUP:0A4E at `0000:0F33` and E052 is 13 at load. The moons (`0000:E557`) and the relation between the world map and the wilderness are not read.

## 12. BMT changes (comments only, no behavior change)

- `Core/Formats/Arena/ArenaMifFile.cs`: the class summary and the `Width` / `Depth` docs say columns run east to west and rows north to south, with the addresses above.
- `Core/Formats/Arena/ArenaSceneAssembler.cs`: the frame paragraph, the edge-orientation comment and the neighbor comment cite the executable instead of "not measured".
- `Core/Formats/Xngine/Mesh/XnGineGlbFrame.cs`: `ArenaYFlip` states that Arena's display chirality is read and the export is proper.

## 13. BMT display paths (2026-10-07, behavior change)

Traced in BMT's code after the RE above (package `TestOutput/arena-legacy-display-fix-20261007/`). `ArenaSceneAssembler` builds every face in the compass frame p (+X east, +Y up, +Z south), counter-clockwise seen from the side it fronts, and stores F p with F = diag(1, -1, 1) and the corner order kept, so a stored face runs clockwise about its stored normal.

- **GLB (`classic level export`): positions right, winding wrong.** `ArenaYFlip` applied F again, which returns p (proper, as section 1 says), and then exchanged each triangle's second and third corner, the rule for a mesh stored in its own frame's orientation. On the Arena assembly that was a second reversal: every exported triangle fronted away from its own normal (walls into the solid, floors downward). Double-sided materials hid it in a glTF viewer, which then lit the visible back side with the flipped normal.
- **Explore Assets 3D pane: mirrored, and turned inside out.** `ClassicLevelPreviewSource` handed the Arena instances to `XnGineViewerSceneAdapter` with the XnGine rotation (x, y, z) -> (x, z, -y), which takes p to (X, Z, Y), a reflection. The pane's camera is right-handed and Z-up (`CreateLookAt` with up +Z, so screen right is forward x up), so facing north east was drawn on the LEFT. The rotation kept the stored, reflected corner order, so every face fronted the solid, and the pane culls back faces (single-sided reference pipelines, counter-clockwise front): floors and walls disappeared from the walkable side and showed from behind.
- **Now.** `ArenaYFlip` keeps the corner order in the exporter (every position and normal unchanged; only the index order, and so the vertex buffer's order, differs). For a `.MIF` the pane states `ArenaYFlip` too, and the adapter maps a stored point (x, y, z) to (x, -z, -y): +X east, +Y north, +Z up, proper, east on the right facing north. That is the GLB turned by the NIF export's own -90 degree turn about X undone, so the pane and the GLB are the same model, and it keeps the corner order, so every face fronts the walkable side and agrees with its normal.
- Synthetic controls (`ArenaDisplayFrameTests`, a 3 x 2 map with one wall at column 0, row 0): GLB 28/28 triangles facing their normals and the open side (before: 0/28); pane east right of center facing north (before: left), 20/20 fronting (before: 0/20), pane = GLB triangle for triangle, corners in the same cyclic order (before: mirrored). The arithmetic is in the package's `receipts/chain_check.txt`.
