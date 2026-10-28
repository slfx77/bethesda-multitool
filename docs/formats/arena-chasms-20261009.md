# Arena chasms, read from ACD.EXE (2026-10-09)

**Sources.**
- **Executables:** ACD.EXE v1.07, A.EXE v1.06 and v1.04, as rebuilt MZ files by `TestOutput/arena-exe-re-20261007/` (sha256 v1.07 `c8c91c7e...2049`, v1.06 `488baa3e...8c16`, v1.04 `c2cec367...7a06`). The 22 routines below are instruction-identical in all three builds; every differing immediate is a remapped address.
- **Investigator:** `TestOutput/arena-chasm-re-20261009/` (`REPORT.md`, `receipts/`, `out/`).
- **Independent verifier:** `TestOutput/arena-chasm-re-20261009-verify/` (`VERDICT.md`; its own MZ loader, unicorn harness with INT 21h and LIM EMS, GLOBAL.BSA reader and .INF decryptor; none of the investigator's scripts imported). Every claim below is CONFIRMED there; its corrections are folded in.
- **Retail data:** the Steam `ARENA\` folder. GLOBAL.BSA `345385c1...042d`; WATERANI.RCI `0a2552ad...` and LAVAANI.RCI `38a73f35...`, both **loose** (GLOBAL.BSA holds no .RCI).
- **Method:** capstone 5.0.6 listings and unicorn 2.1.4 runs of the shipped instructions. Nothing was built and the game was not run.
- **Addresses** are image-relative `SEG:OFF` in v1.07; DGROUP is 3BA0.

**Labels.** [READ] from the code, [EMULATED] the game's instructions run in unicorn, [MEASURED] retail data, [INFERRED] reasoning.

## 1. What the game draws

- **No water or lava surface exists.** Every frame, before any geometry, 0000:DEA8 copies one 320 x 100 frame of WATERANI.RCI or LAVAANI.RCI to the screen from the horizon row (73) down, one frame row per screen row, unscaled and unlit. Only rows 0 to 72 of a frame are ever shown (the copy is `A91A - C3D8` = 73 rows). The frame counter advances `D813 = (D813 + 1) mod 5` once per rendered frame [READ, EMULATED: 14/14 exact screens, 339,840/339,840 pixels; near misses "row 0 at screen row 0" 0/14, "viewport centre" 0/12, "stretched" 0/14, "previous frame" 0/14].
- **The floor caster leaves chasm cells untouched** (0000:D78C, both span paths), so the background shows through the holes [READ, EMULATED: 8/8 rows; near misses "drawn with its own texture" 0/8, "only 0x0C skipped" 0/6].
- **Which file:** 0000:A483 picks the water in every exterior (C398 mask 0x0004), otherwise the water when CB5B = 1, otherwise the lava. The cell walk sets CB5B for each chasm it visits (0000:CAB6..CADF): 0 for id 0x0C, 1 for 0x0D (in exteriors any id from 0x0D), 2 for 0x0E. The walk runs far to near, so CB5B ends each frame as the nearest chasm's type [READ, EMULATED: 32/32 file choices, 8,820/8,820 cell visits].
- **A dry pit** shows a flat fill instead: DEA8 branches to 0000:DF10, which fills the view below the horizon with C3C6, palette index 0x70 in interiors (0x64 when overcast outdoors) [READ, EMULATED: 4/4 exact screens].
- **The .INF's `*DRYCHASM`, `*WETCHASM` and `*LAVACHASM` texture only the pit walls**, the file on the line after the directive: the directive stores the 1-based index of the next texture line and the face builder subtracts 1 [READ, MEASURED: 208/208 retail directives].
- **Pit walls (0000:D0A1):** the faces of the non-chasm cells that border a chasm, facing into it; never between two chasm cells; built by the same face builder (0000:D27A) and face numbering as MAP1 walls; from 2 above the floor to 98 below it whatever the world or `*CEILING`; texture row 0 at the top [READ, EMULATED: 8,820/8,820; near misses "walls on the chasm cells' own faces" 0/7,125, "height = *CEILING" 0/3,366].
- **Transparency:** DGROUP:BA7F is set before a pit wall is drawn in interiors and the wilderness and left clear in cities; when set, the column renderer skips a raw texel 0 before shading, so the background shows through [READ, EMULATED: interior 1,417/1,417, wilderness 1,567/1,567, city 0/1,360].
- **Eye heights, not surfaces:** the values at 0000:FA06..FA5F are the eye's target over a chasm cell: -25 in an interior, -50 in a city and -10 in the wilderness while swimming, -80 in a dry pit (standing: +60). No surface height constant exists; OpenTESArena's -83 ("guess-and-checked") is not in the executable [READ, EMULATED: 48 cases; the -83 immediates all decode inside other instructions].

## 2. Retail wall art [MEASURED]

Water line = 100 x R0 / 64 - 2 units below the floor, R0 being the first texel row holding any index 0.

| Family (byte-identical first chunk) | Directives | R0, depth | First all-0 row, depth |
|---|---|---|---|
| WCAS, WATER, SWATER, DNG2WATR, IWATER, MWATER | 65 wet | 19, 27.6875 | 21, 30.8 |
| LAVA, SLAVA, MLAVA, DNG2LAVA | 40 lava | 22, 32.375 | 25, 37.1 |
| CASLAVA | 19 lava | 22, 32.375 | 26, 38.6 |
| RIVER, TZRIVER, DZRIVER | 8 wet (wilderness) | 7, 8.9375 | 9, 12.1 |
| SEAWALL, SEAWALLD, T_SEAWAL | 11 wet (cities) | none, 98 | none, 98 |
| PIT, CASPIT, IPIT, DNG2PIT | 65 dry | none, 98 | none, 98 |

Census over the 550 retail maps: 39,993 chasm borders, 44% of them under a solid MAP1 block (the game draws the pit wall there too, since D0A1 ignores MAP1); no two chasm cells of different types ever share a border; every dry-chasm level declares a `*CEILING` of 110 to 225, so the game's 98 is never the ceiling.

## 3. BMT's presentation (`ArenaChasmSurfaces`, a stated approximation)

A static scene cannot copy a screen-space background, so BMT draws the composition the game's frames show:

- **Walls** as the game builds them, opaque, from the floor down to the water line (`SurfaceDepth`): the first row with index 0 marks where the background starts showing through, and every texel above it is opaque, so nothing behind a wall can show. A dry pit's walls, and every chasm's walls in a city (index 0 drawn there), run the full 98. Texture v starts 2 units above the floor, as the game's face does: 0.02 at the floor, R0 / 64 at the water line.
- **Surfaces:** one horizontal, unlit quad per wet or lava cell at its water line, textured with rows 36 to 72 of frame 0 (the least foreshortened of the rows the game shows) in world space, one texel per native unit from the document origin, mirrored repeat in both axes (the frames do not tile). Water in every exterior, lava only in interiors (`SurfaceRecord`).
- **Dry pits** close with one unlit quad of PAL.COL entry 0x70 at 98 below the floor.
- **Not reproduced** on these surfaces: the five-frame animation, the screen-space anchoring, the exterior night darkening (baked into the RCI pages at load time, 0000:02F2), and the game's one-surface-type-per-frame rule (the nearest chasm decides the background for the whole view). In an exterior the background now draws the game's screen-space water frame below the horizon (`ArenaSkyBackground`, arena-acd-exe-exterior-sky-20261026.md: frame 0, remapped through the light row at dawn, dusk and night), and these world-space surfaces stay drawn over it. The exact alternative for an interactive viewer is a screen-space shader: `rci_x = 160 + 160 (px - cx) / f`, `rci_y = 160 (py - y_h) / f` clamped to 0..99, f the focal length in pixels and y_h the horizon row; at the game's 90-degree field of view and zero pitch it equals DEA8.
- **Walk collision** uses the game's eye targets, except that a swimming eye stays 2 units above the drawn surface (`ArenaVoxelCollision.SwimClearance`): a wilderness river's 8.9375 lies above the game's -10 eye, which the game, drawing no surface, never shows.
- **The 2D map** (the CLI top view since A1, Explore > Maps' streamed top view since A3) paints the same kept rows as the chasm's top-view surface, one texel a native unit at 128 px a voxel and averaged below it; the color-average rule (`ArenaMapTextureColors`) is gone with A3 (`574d24793`).
- **Legacy paths** (the 3D pane and `classic level export`) draw the same geometry; their samplers only repeat, so `ArenaLevelLibrary.ResolveChasmSurface` hands them the kept rows tiled two by two with their mirror images (640 x 74), which plain repeat draws exactly as the mirrored sampler draws the 320 x 37 rows.
