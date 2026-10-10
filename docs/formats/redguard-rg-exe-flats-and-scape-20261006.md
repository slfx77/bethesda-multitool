# Redguard flats and scape terrain, read from RG.EXE (RG-F1 to RG-F3, 2026-10-06)

**Sources.** RG.EXE (4,241,144 bytes, sha256 `43450fb0...097`), a DOS/4GW LE executable, read with a read-only loader that maps its four objects at their relocation bases and applies all 51,570 internal fixups. Listings come from capstone and emulation from unicorn. The existing Ghidra dump was used only to locate functions, because it mis-renders this code (for example, the self-modifying placeholder 0x186A0 in the 32 x 32 vertex loop). Retail controls used all 27 maps' MPSF flats, the four WLD worlds, the WDNM nav nodes and each map's own ROB meshes. The investigation is `TestOutput/rg-exe-flats-terrain-re-20261006/`, and an independent verification (`...-verify/`) re-derived every claim; corrections from the verification are applied below.

**Labels.** read-from-code (with an address), emulated, measured, inferred.

**Scope and companions.** This note was merged from that report (`TestOutput/re-docs-merge-20261006/`, `TestOutput/classic-placement-re-20261006/`) and updated for the owner's 2026-10-06 rulings on chirality, flats and terrain UVs, and for the 2026-10-07 ruling that moved the terrain's winding and texel span into the shared builder. RG.EXE's display chirality and its MPOB and MPSO placement (RG-C1) are in `docs/formats/xngine-display-chirality-20261006.md`.

## 1. MPSF flats (settled)

- **Path** [read-from-code].
  - At map load, FUN_0008FD4E reads the flat chunk ("Loading flat data") into RAI +0x50 (count) and +0x54 (records).
  - FUN_00092B1F links each 24-byte record, unchanged, into its 512-unit object-grid cell (call at 0x92DA3 to FUN_00093371). The links go through record +0 and +4, which is why those words are stale pointers in the file.
  - Each frame, FUN_0006C55A gathers the visible cells' flats into the list at 0x3A875A.
  - Two submitters walk that list with identical arguments: FUN_000B14C3 (0xB16CD..0xB16F1) and FUN_000AFA37, "RenderMapList" (0xAFF10..0xAFF48). Each passes x [+8], y [+0xC] and z [+0x10] in world units (Y down), the u16 texture word [+0x14], frame -1, type 1 and a per-flat base of 0x100.
  - MPSF +0x16 is never read. The FLAT chunk is loaded but never consulted: its only lookup, FUN_00010AC8, has no call, jump or pointer reference.
- **Size** [read-from-code, emulated].
  - u = (0x100 + i16 TEXTURE record header +0x18) & 0xFFFF native units (1/256 world unit) per texel, on BOTH axes (0x34D846..0x34D87E; add bp,[rec+0x18] at 0x34D84F; record lookup 0x35D100).
  - +0x1A is never read on the flat path or anywhere in the XnGine code region.
  - Emulated with real record headers: the quad matches on 400 of 400 trials.
- **Census** [measured]. The 956 flats use 15 keys. 386 flats use a non-zero +0x18 word:
  - 352#0 (364 flats, 41 x 89) and 352#1 (11 flats, 9 x 26) at -128, which is half size;
  - 351#7, #8 and #9 (5 + 3 + 3 flats) at -93, which is 163/256.
  - +0x1A equals +0x18 on 15 of 15 keys.
- **Anchor: centered** [read-from-code, emulated]. The type-1 handler (0x34D8DC, from the table at 0x126D00) halves both extents with a logical shift (0x34D8E1, 0x34D8E4) and centers the quad on the position: half extents (w u) >> 1 and (h u) >> 1 (400 of 400). Type 4 (0x34D9D8, the WLD scatter flats) is base-anchored instead.
- **Facing: camera-plane aim locked about the vertical** [read-from-code, emulated].
  - Each frame, 0x353E74 rebuilds the flat matrix (call at 0x353E80). It is Rx(World_XAngle) alone, built by 0x34E200 (Rz(c) Rx(a) Ry(-b)) with zero yaw and roll and scaled like the camera (0x34DE15..0x34DE3C, 0x34E925).
  - Corners are X = h M00 + v M01, Y = h M10 + v M11 and Z = v M21, about the flat's view position (0x34DDD8).
  - So all flats are parallel and upright, facing along the camera's horizontal forward, and never toward the camera position.
  - Emulated over 400 random cameras and off-axis flats: the camera-plane upright model matches 400 of 400 (within 0.0175 units). Position aim matches 1 of 400 (max 40.8), screen-aligned 3 of 400 and base-anchored 0 of 400.
  - The camera's lean (clamped to +-64 units, about 11 degrees) and shake are added after World_XAngle is stored (0xAF91C..0xAF9C8). Under roll the engine therefore keeps a flat's right on the rolled view x and its up on the pitch-only vertical (emulated 400 of 400).
  - The debug byte flatAxis (0x127D60) would make flats screen-aligned at the value 100; it is 0 in the image.
- **Texture origin** [read-from-code].
  - Corner 0, the top-left, is the texture origin, with u along the camera's right (0x34D891..0x34D8B6, 0x34DEA7..0x34DF01).
  - A horizontal mirror applies only for render-type bit 0x20 (0x34DBCB), which MPSF (type 1) never sets.
  - [inferred] v indexes rows top-down; FALL.EXE and GAME.EXE, which share the design, were emulated drawing v down (RE-28, 2026-10-07, verified).
- **Animation** [read-from-code]. Frame = q when frameCount > (q & 0xFFFF), else q mod frameCount, with q = timer[0x32CBC0] / u16 record +0x16 (0x35D16F..0x35D19C). The 16-bit compare differs from a true mod only once q reaches 65,536. Retail periods are 71 and 114. The timer's wall-clock rate is not established.
- **Retail controls** [measured].
  - The 540 plant flats (scale word 0) on ISLAND and EXTPALAC sit 3 to 4 units above the engine ground when centered: 513 to 516 of 540 within 4, independent of texture height. Base-anchored, 0 of 540 are within 8.
  - The 364 352#0 fires rest on the meshes below them at the engine size, centered: 280 of 364 within 4 units, median 0.75. At one world unit per texel: 0 of 364, median -21.5. Base-anchored: 0 of 364, median +23. 352#1: 10 of 11, 1 of 11 and 0 of 11.
  - Only the 386 scaled flats can discriminate the size reading.

## 2. Scape terrain (settled)

- **Vertex window** [read-from-code]. FUN_0035F9D6 places vertex (cx, cz) at x = 256 cx, z = 65,536 - 256 cz and y = -T[h & 0x7F], indexing the 256 x 256 layers as bh:bl = (cellZ, cellX). This confirms RedguardWldFile's reading of the layout.
- **Triangulation** [read-from-code]. In FUN_003600E5 (0x36013A..0x3604C7):
  - a quad whose flag bit 7 is set is two triangles, (i, i+0x180, i+0x18C) and (i, i+0x18C, i+0xC), always sharing the **(cx, cz)-(cx+1, cz+1)** diagonal;
  - an unflagged quad is one planar polygon;
  - no height test picks the diagonal.
- **Winding** [read-from-code, re-checked 2026-10-07, `TestOutput/redguard-terrain-builder-20261007/RE-CHECK.md`].
  - In the window, 0xC is one column and 0x180 one row. FUN_0035F9D6 steps `add edi,0xC; inc bl` (cx + 1, at 0x35FBEE..0x35FBF1) and `inc bh; sub bl,0x20` (cz + 1, at 0x35FC1D..0x35FC1F). The renderer adds 0xC per quad and 0xC more per row (0x36049E, 0x3604B9).
  - So, with a = (cx, cz), b = (cx+1, cz), c = (cx+1, cz+1) and d = (cx, cz+1), the triangles are (a, d, c) and (a, c, b), and the planar quad is (a, d, c, b).
  - FUN_0035FC2F and FUN_0035FD30 draw a triangle when its right-hand normal (P1 - P0) x (P2 - P1) faces the camera.
  - In the native Y-down frame the y component of both normals is -65,536 whatever the heights, so both face up. This holds on 65,025 of 65,025 quads in each of the four WLDs [measured].
- **The flag** [read-from-code, measured].
  - After every tile load, FUN_0034FCD7 ORs bit 7 into each cell whose diagonals disagree in table height (or byte [esi],0x80 at 0x34FD63), and never clears it. The runtime flag is therefore the stored bit OR nonplanar.
  - ISLAND: 7,195 cells computed, 10,201 stored and 3,006 stored but planar. Cells computed but not stored: 0 on all four maps.
  - So the drawn surface is always the fixed-diagonal triangulation, and the stored bit is not "stale editor state".
- **Ground height** [read-from-code, emulated]. FUN_00351128 (20 call sites) always takes the plane of (00, 01, 11) when frac(65536 - z) > frac(x), else (00, 11, 10), flagged or not, and returns -((h + 0x80) >> 8). Emulated on real height layers, nonplanar samples within 0.5:

  | Map | Engine diagonal | Other diagonal | Bilinear |
  |---|---|---|---|
  | ISLAND | 28,680 of 28,680 | 756 | 2,416 (max 344 units off) |
  | NECRISLE | 4,376 | 133 | 392 |
  | HIDEOUT | 116 | 1 | 2 |

- **UVs** [read-from-code].
  - The per-cell tables 0x334E38 and 0x334E58 (routines 0x3605DC..0x36074B) turn the texture by the cell's quarter turn:

    | Rotation | u increases along | v increases along |
    |---|---|---|
    | 0 | +cx | +cz |
    | 1 | -cz | +cx |
    | 2 | -cx | -cz |
    | 3 | +cz | -cx |

    That is exactly RedguardTerrainMeshBuilder's uv[(rotation + k) & 3]. Flip bit 0 is ignored for rotations 2 and 3.
  - **Span correction.** Each cell starts one texel in and steps 62 texels (start +0x100 at 0x360532 and 0x360564, step 0x3E00 at 0x3604A1 and 0x3604BC; a reversed axis starts at 0x4000 minus the origin). So a cell shows texels 1..63 of its 64 x 64 record (UV 1/64..63/64), never the outer ring.
  - 8 of the 64 TEXTURE.302 records have 8 frames and animate under the flat rule (frame selector -1 at 0x3601B4, 0x36022D, 0x3602CC).
- **Scatter flats** [read-from-code, measured].
  - FUN_0035F7AA draws the type-4 scatter flats from the texture set named by the tile header's u16 at +4 (read at 0x34F0B3 into 0x12856D). It returns at once when that word is <= 1 (0x35F7AA..0x35F7B2).
  - That word is 0 on all 16 retail tile headers, and layer 1 is zero in all four files.
  - The surface set 302 is the word at +6, read only by FUN_003600E5.
- **Nav-node control** [measured]. The 2-unit node offset was measured on planar quads. On the 491 WDNM nodes in nonplanar quads, the engine diagonal is closest for 350 (other diagonal 68, bilinear 69), and the medians are 2.06, 7.34 and 3.87. The documented within-64 oracle cannot discriminate (ISLAND 1,339, 1,332 and 1,337 of 1,424).

## 3. BMT's S2 scene against RG.EXE

- **Agrees with RG.EXE:** the cell-to-world mapping, the row direction, the height table and the UV rotation (section 2), and the MPOB rotation Ry(-b) Rx(-a) Rz(-c) and the MPSO matrix, world = M n + 256 P (RG-C1).
- **Fixed by the owner's 2026-10-06 rulings:**
  - **Frame.** S2 mapped the world to the document by F = diag(1, -1, 1) alone, the MPSF translation being (x*256, -y*256, z*256), so every S2 scene was the game's mirror image on all 27 maps (RG-C1). It now maps by Q = diag(1, -1, -1), as the reader does: model placements Q M Q; the MPSO, MPSF and MPOB translations (X, -Y, -Z); the terrain (256 x, -256 y, -256 z) with every triangle facing up. At first S2 reversed each triangle's index order, because the builder's native order faced native +Y (down) and faced up only under F. Since the owner's 2026-10-07 ruling the builder winds each triangle as RG.EXE draws it (section 2), and S2 keeps that order; its output is unchanged.
  - **MPOB translation.** RG.EXE places an MPOB at 256 (pos >> 8), at load (0x91F2E..0x91F5F) and every frame (0xAFFD2..0xB0064); S2 now does the same. Retail output is unchanged: 0 of the 3,147 MPOB rows has a non-zero low byte in any position component [measured].
  - **Flats** were wrong on size, anchor and facing. They now take section 1's size, centered anchor and camera-plane facing, declared as the exact typed SceneBillboard (camera-plane aim locked about +Y, up held fixed) with no legacy presentation. A record whose 256 + s is not positive reproduces the engine's (256 + s) & 0xFFFF with a diagnostic; no retail record has one.
  - **Legacy flats** (`RedguardSceneAssembler.AssembleFlats`, used by `classic level export` and the GUI pane) take the same size and centered anchor; since 2026-10-07 a key whose 16-bit factor is 0 places no quad, as RG.EXE draws nothing (they emitted a zero-size, degenerate quad), and every wrapped key is still reported.
  - **Terrain UVs** are exact: each cell samples texels 1..63 of its 64 x 64 record (UV 1/64..63/64), turned by the cell's quarter turn (section 2). The old 0..1 span showed all 64 texels where the engine shows the inner 62: the same center, but drawn at 62/64 of the engine's texel size (about 3% smaller) and one texel off at each edge. Since the owner's 2026-10-07 ruling `RedguardTerrainMeshBuilder` applies the span itself, so `classic level export` and the GUI pane draw the same UVs; S2's output is unchanged.

## 4. Inferred or open (said plainly)

Items 1, 2, 3, 4 and 6 were settled by B6 (2026-10-10, investigator and independent verifier): `docs/formats/redguard-rg-exe-scape-shading-20261010.md`.

1. Settled (B6): the flat texture's v runs down the rows and u left to right (texel `[(v << 8) + u]` at 0x366F85, emulated 240 of 240 and 266 of 266 by the investigator); the dispatcher 0x34E010 never draws the first visible run, and V is column 1 of the pitch-only flat matrix (read by the verifier).
2. Settled (B6): the timer gains about 800 units per second (783.8 to 826.0 at 6 to 70 fps), so period 71 is 0.086 to 0.091 s per frame and 114 is 0.138 to 0.145 s.
3. Settled (B6): no retail flat is tinted (only the debug console writes the slots at 0x32B051), and every retail flat is full-bright, a sun light re-adding itself until the row saturates (0x34E054..0x34E0E9; 600 of 600 emulated). S2 draws its flats unlit since 2026-10-10.
4. Settled (B6): one SHADE row per polygon from the WORLD.INI world's ambient and sun, the normal unnormalized; the world view draws it since 2026-10-10, and a conversion keeps the raw texels with Flat normals.
5. 351#7 to #9 (11 flats) have no supporting surface within reach, so their 163/256 size rests on the code alone. The 375 flats at -128 settle the formula.
6. Settled (B6): the tile header is copied into one buffer (0x128569, 0x34F0B2), so the +4 word is the last loaded tile's; all 16 retail tiles carry 0 and 302.
7. Settled since (RG-C1, 2026-10-06): RG.EXE's projection and raster were read. It displays its native frame right-handed, as FALL.EXE does, so S2's F was the game's mirror image; section 3's Q fixes it (`docs/formats/xngine-display-chirality-20261006.md`).
8. Shared has no legacy presentation mode for camera-plane aim locked about +Y. The exact typed declaration needs none, and S2 declares only that.
9. Without a legacy presentation, Shared's typed evaluation is degenerate for a camera looking exactly along +Y or -Y (a top-down viewer preset): it throws ("locked aim projection") where the legacy axial form degrades gracefully. Check the viewer's top-down camera over Redguard, Daggerfall and Battlespire flats.
10. Settled by the owner's 2026-10-07 ruling. The legacy terrain (`RedguardTerrainMeshBuilder`, which `classic level export` and the GUI pane use) spanned texels 0..64 of each cell and wound each triangle facing native +Y (down) under its upward normals, while S2 corrected both on top of it.
    - The builder now applies the 1..63 span and RG.EXE's winding (section 2) for every consumer, and S2's copies were dropped in the same change.
    - S2's terrain geometry is byte-identical: every UV bit and every index matches (16 of 16 rotation and corner cases, `TestOutput/redguard-terrain-builder-20261007/RE-CHECK.md`).
    - The legacy GLB, whose materials are double-sided, gains the inset and the upward winding.
    - The two back-face-culled viewers now show the terrain from above: the GUI pane and the `--png` software preview. Before the change they culled the terrain's upper side, so it showed only from below.

## 5. Controls

| Control | Result | Rejects | Why weaker checks fail |
|---|---|---|---|
| Emulated ground, 28,680 ISLAND samples | engine diagonal 28,680 of 28,680 | other diagonal, bilinear | planar quads agree for all three readings (4,000 of 4,000) |
| Nav nodes in nonplanar quads, 491 | engine diagonal closest on 350 | other diagonal (68), bilinear (69) | the within-64 count cannot (1,339, 1,332, 1,337) |
| Flag reconcile | runtime = stored on all four maps | "the loader overwrites the stored bit" | a consistency check, not a diagonal discriminator |
| Emulated flat facing, 400 trials | camera-plane upright 400 of 400 | position aim (1), screen-aligned (3), base anchor (0) | on-axis flats agree for every model |
| Plants on terrain, 540 | centered: 513 to 516 within 4 | base anchor (0 within 8) | every flat resolves under both readings |
| Fires on meshes, 364 | engine size 280 within 4 | 1 unit per texel (0), base anchor (0) | scale-0 keys cannot separate the size readings |
