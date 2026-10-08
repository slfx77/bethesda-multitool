# XnGine display chirality, read from FALL.EXE, GAME.EXE and RG.EXE (RE-26, RE-27, RG-C1, 2026-10-06)

**Sources.**
- **Daggerfall:** FALL.EXE 1.07 (Steam 1.07.213, sha256 `0c89487d...1bea`) and the 1.0 CD (Build #165, sha256 `ee37d9e5...2b53`); RE-26, `TestOutput/fall-exe-chirality-re-20261006/`.
- **Battlespire:** GAME.EXE V1.5 (1,228,254 bytes, sha256 `a0729904...0ee3e`); RE-27, `TestOutput/game-exe-chirality-re-20261006/`.
- **Redguard:** RG.EXE (4,241,144 bytes, sha256 `43450fb0...5097`); RG-C1, `TestOutput/rg-exe-chirality-re-20261006/`. Steam runs it under DOSBox; no Glide renderer ships, so the software path read here is the shipped game.
- Each investigation has an independent verification (`...-verify/`) that re-derived every claim with its own loader, emulator harness and retail readers. The synthesis is `TestOutput/xngine-chirality-re-20261006/` (expected values in `TestOutput/chirality-synthesis-20261006/receipts/`).
- **Method:** read-only LE loaders that apply every internal fixup, capstone 5.0.6 listings and unicorn 2.1.4 runs of the shipped instructions. The Ghidra dumps were used only to locate functions. Nothing was built and no game was run.
- **Companion notes:** `docs/formats/daggerfall-fall-exe-scene-placement-20261006.md` (Daggerfall placement and flats) and `docs/formats/redguard-rg-exe-flats-and-scape-20261006.md` (Redguard flats and terrain).

**Labels.** read-from-code (with an address), emulated (unicorn on the shipped bytes), measured (retail data), inferred.

## 1. Verdict (settled)

- **All three executables display their native frame right-handed.** The native frame is +X right, +Y DOWN and +Z into the screen at zero camera angles, and the composite map from a native point to the screen has a positive determinant in every emulated case.
- **One inferred link, the same in all three:** the DOS display shows buffer offset 0 at the top-left with rows going down (BIOS mode 13h, VBE). No executable can state it. The game's own upright art, drawn through the same buffer and row tables, supports it in FALL.EXE and RG.EXE; no Battlespire art check was made. If it were wrong, all three games would flip together and one rule would still serve them.
- **So one reader rule serves every XnGine game**, and a per-game basis would be wrong. Arena ships no XnGine `.3D` meshes and is out of scope.

## 2. Evidence per engine

| Step | FALL.EXE (RE-26) | GAME.EXE (RE-27) | RG.EXE (RG-C1) |
|---|---|---|---|
| Rotation builder | `build_rotation_3x3` 0x137000 = Rz(C) Rx(A) Ry(-B), 2,048 units per turn [emulated: 207 triples within 6.6e-9; Ry(+B), reversed order and transpose each about 2.0 off] | `sub_89004` 0x89004..0x89126, the float port of the same builder [emulated: 208 triples within 7.8e-7] | 0x34E200, entry for entry the same builder [emulated: 306 triples] |
| View and projector scales | view = S build(pitch, yaw, roll) with S positive (scale_view_matrix 0x137725; `sub_12A3AC` divides unsigned); all 14 callers of set_projection (0x12A2D0) pass positive Kx and Ky | V = S C with S = diag(Fx/Kx, Fy/Ky, 1); the main view emulates to Kx 320, Ky 240, cx 320, cy 240, Fx = Fy = 480; every setter passes positive values | (Persp << 14) div Clip, unsigned (0x3539F0); every set_clip and set_persp caller passes positive values |
| Projector | sx = cx + x Kx / z, sy = cy + y Ky / z, z > 0 in front (0x14059E..0x1405D8) | sx = cx + Kx x / z, sy = cy + Ky y / z (0xAF8A1..0xAF8F5) | bit-exact on 2,569 of 2,569 emulated vertices (0x348A79..0x348AFB) |
| Raster and present | rows copied to 0xA0000 in order (0x14398A..0x1439A3; banked path 0x15FEAE) after BIOS mode 13h (0x14389D) | rowtab[y] = y x 0x500; `sub_69cbd` sends row r to video row r in LFB and banked modes; no 4F07 display-start call | spans at sx >> 5 into per-row lists; process_scene and present keep row order (0x3644A0, 0x353ED0, 0x3523F8) |
| Composite determinant | positive in 80 of 80 random camera and model trials [emulated] | positive in 80 of 80 [investigator], then 120 of 120 random trials and 6,041 of 6,041 retail placements [verifier] | positive in 159 of 159 [investigator] and 233 of 233 [verifier] |
| Extra control | upright UI text and images through the same buffer and row table (`sub_CD126`, `sub_144D00`) | the real rasterizer puts span ends inside the projected polygons 3,818 of 4,552 times, against 333 with rows flipped and 361 with columns flipped [verifier] | the engine's own face path draws 60 of 60 front faces through the true projector and 0 of 60 through an x- or y-mirrored one [verifier]; MAPMAP.GXA and rgmap.gxa decode upright through the same row table |
| Mesh points | used as stored: view (M n + rel) (setup_model_instance 0x140284, transform_project_vertices 0x1404FA) | int x 1/256 in stored order, no permutation or sign (`sub_8767c`) | used as stored (0x3488E1..0x3488F6) |
| Plane normals | the cull was not read | recomputed at load from the first three distinct corners (`sub_87184` -> `sub_88118` -> `sub_88700` at 0x8727B) and culled by that normal | recomputed at load as normalize((P1 - P0) x (P2 - P1)) (0x348D3C, 0x348D65) and culled by that normal |

With an identity camera each engine projects native +X to the right, +Y down and +Z deeper (FALL.EXE and GAME.EXE emulated; RG.EXE emulated to sx 160.5 -> 212.6, sy 100 -> 147, z 76,800 -> 96,800).

## 3. What BMT had wrong before 2026-10-06

- **The reader wrote mirror images.** The cut-1c XnGine reader (`XnGineModelGeometry`, `XnGineModelBasis`) wrote a native point as (X, -Y, Z) = F n with F = diag(1, -1, 1), reversed every face's corner order and declared the document right-handed with up +Y. F has determinant -1, so every standalone Daggerfall, Battlespire and Redguard `.3D` and `.3DC` document was the MIRROR IMAGE of the model as its game shows it. Reversing the corners fixed the winding, not the shape.
- **Two premises in its documentation were wrong.** The basis evidence's "the legacy reflection assumes a left-handed native frame" is refuted: the engines display the native frame right-handed. And the reason the basis summary gave for not declaring the raw basis, "declaring the raw Y-down basis instead would make Blender degrade it (it degrades any left-handed basis)", rested on the same error: the raw basis (up -Y, forward +Z) is RIGHT-handed. It is not declared for other reasons (section 4).
- **The legacy exporter mirrored too.** `XnGineMeshGlbExporter` negated Y per vertex, swapped the second and third corner of every triangle and conjugated placements as F M F. So `classic mesh export` wrote mirror images in all three games, and `classic level export` and the legacy Redguard scenes were mirror images of their levels (F w).
- **The legacy Daggerfall assemblers composed a z -> c - z mirror natively** ("Daggerfall authors block coordinates in a left-handed frame" was the stated reason; refuted). With the exporter's F their frame conversion was proper (F Mz = Q), so their GLB scenes had the game's chirality, though not its yaw sign or, for RMB blocks, its composition. The GUI viewer, whose (x, z, -y) map is proper, showed those scenes mirrored and the standalone meshes with the game's chirality: the opposite of the GLB path (inferred: it assumes the viewer frame is right-handed).
- **The scene readers disagreed with each other.**
  - Committed S1 (Battlespire, `baf8dd45`) applied Ry(+Y): wrong on the 1,718 of 7,426 placements with Y % 1024 != 0, so 38 of 45 levels had no rigid map to the engine's level. With Y negated it is an exact mirror image (F w) on all 45.
  - Staged S2 (Redguard) equaled F w on all 27 maps (determinant -1; float32 within 0.54 native units); its rotations and translations were otherwise exact.
  - Staged S3 (Daggerfall) applied Ry(+Y) (no rigid map); its frame F Mz was proper, and one reflection per placement compensated the mirrored meshes.

## 4. The rule (owner ruling 2026-10-06, option B)

Let **Q = diag(1, -1, -1)**, the half turn about X (Q = F Mz with Mz = diag(1, 1, -1)).

- **Reader, every XnGine game, no per-game branch:**
  - position (X, -Y, -Z) as float32: exact, since every coordinate is an integer below 2^24 and negation is exact; zero Y and zero Z become -0.0;
  - normal (Nx, -Ny, -Nz) / 256;
  - every face in its STORED corner order (c0, c1, ..., c(n-1)), and each reference triangle written (A, B, C), with no corner swap.
- **`.3DC`:** the keyframe, the wide absolute poses and the narrow int16 deltas all take the same Q (the deltas are linear). Normals stay Flat (plan decision D4), so no normal sign is involved. RG.EXE runs keyframes through the same vertex path (0x34888A sets [model+0x30] per frame); the delta expansion was not read, and a per-frame point list fed through the same transform cannot change chirality.
- **Why stored order:** GAME.EXE and RG.EXE recompute each plane normal from its first corners at load and cull by it, so corner order defines the front. On Battlespire retail the stored order runs counter-clockwise about the stored normal on 265,535 of 265,548 non-degenerate planes (13 clockwise, 386 degenerate), and the engine's first-three-corner normal agrees in sign with the stored one on all 265,548 [measured]. Daggerfall and Redguard stored normals were not measured this way, and FALL.EXE's cull was not read; keeping stored order there is the same assumption the reader already made.
- **Basis:** up +Y, forward +Z, right +X, right-handed, normalized by the reader, provenance ReverseEngineered, with the inferred raster link named in the evidence.
  - Forward stays +Z. Under Q, document +Z is native -Z: the side an unrotated model shows the engine's zero-angle camera, and the front (+Z, up +Y) every scene's flat billboard declares. Shared's `SceneNodePresentation.TryDeriveBillboard` also requires a right-handed basis with up +Y, forward +Z and right null or +X, although since 2026-10-07 no XnGine flat carries a legacy presentation: the S1, S2 and S3 flats all declare the typed camera-plane billboard alone (section 5, "Flat sprites"). Which way authored characters face is not established.
  - Up, forward and handedness are unchanged from the old declaration, so only the new winding rule id and the evidence tell an old mirrored document or package from a new one.
- **Writers:** no Shared change. The GLB writer keeps its identity basis row (Exact) and Blender keeps its +90 degree turn about X.
- **Why Q.** It is the only proper map that leaves the Daggerfall scene's world frame (translations, grid signs, flats, lights) as it was, and it needs no Shared change. The other representations were rejected:
  - **A (keep the reader, one reflection in every placement):** every standalone export stays a mirror image, which is neither exact nor visually lossless, and every animated placement sits under a negative scale.
  - **C (the native frame declared up -Y):** S1's and S2's scene basis check requires up +Y, and `TryDeriveBillboard` throws for such a basis (S1's flats still derived their billboards through it when this was decided).
  - **D (the reader's numbers declared left-handed):** the same billboard throw; Blender leaves a left-handed basis Degraded and unreflected; and the root reflection would mirror every sprite.

## 5. Scenes and placements

Every scene maps the engine world w to the document by Q (plus a constant translation), so a model placement is **Q R Q**, determinant +1, and a placed vertex lands at Q R n plus its translation. Flats only move with the frame; their billboards are unchanged by it. (The flats of all three scenes also take their engines' anchor, texture direction and camera-plane facing, and Daggerfall's and Redguard's their size, under separate rulings and RE-28: see "Flat sprites" below and the companion notes.)

| Game, layer | Engine placement (read) | Document rotation | Document translation |
|---|---|---|---|
| Daggerfall RDB (S3) | Rz(Z) Rx(X) Ry(-Y) (`build_rotation_3x3` 0x137000), position unnegated (`rdb_parse_objects` 0x366B1..0x3670D); 22,961 of 22,961 emulated | Q R Q | 256 (Px + 2048 gx, -Py, 2048 - Pz - 2048 gz) for grid cell (gx, gz) |
| Battlespire BS6 (S1) | Rz(ANGS2) Rx(ANGS0) Ry(-ANGS1): `sub_3d724` sign-extends the ANGS words obj+1/+3/+5 into `sub_89004` (0x3D8B0..0x3D8F7); 7,426 of 7,426 emulated | Q R Q = Rz(-Z) Rx(X) Ry(Y) | 256 (Px, -Py, -Pz) |
| Redguard MPOB (S2) | Ry(-b) Rx(-a) Rz(-c) with 11-bit angles (`FUN_00082FC2` 0x82FD5..0x83094; 3,147 of 3,147 emulated), placed at 256 (pos >> 8) | Q M Q | (X, -Y, -Z) of 256 (pos >> 8) native units |
| Redguard MPSO (S2) | M_S n + 256 P, row-major, untransposed (memcpy 0x92CDA..0x92CEE) | Q M_S Q | 256 (X, -Y, -Z) |
| Redguard MPSF flats (S2) | position only | billboard | 256 (X, -Y, -Z) |
| Redguard terrain (S2) | vertex (cx, cz) at x = 256 cx, z = 65,536 - 256 cz, y = -T[h] (`FUN_0035F9D6`) | identity | (256 x, -256 y, -256 z) in the builder's corner order, which since 2026-10-07 faces up (native -Y) as RG.EXE draws it; before that the builder's order faced native +Y (down), faced up only under F, and S2 reversed it |

- **The yaw sign was wrong in S1 and in staged S3, the same way.** Ry(+Y) agrees with the engine exactly on the placements with Y % 1024 == 0 and fails the rest: 11,374 of 22,961 Daggerfall RDB placements and 1,718 of 7,426 Battlespire placements.
- **The 2Y trap.** Fitted one object at a time, every wrongly signed placement is a rigid map, only turned by an extra 2Y (180 degrees for Y = 512 or 1536). Only one map across objects with mixed yaws separates the sign.
- **RG.EXE's MPOB translation** truncates to whole world units; 0 of the 3,147 retail MPOB rows has a non-zero low byte in any position component, so it changes no retail output [measured].
- **Rule ids, oracles and their controls.** Each scene's placement rule id and its independent oracle's version are bumped where a rule changed (once per scene for the Y fix and the frame together), so a receipt made before the fix fails on its id rather than on thousands of matrices.
  - S1: a yRotationUnnegated control moves exactly the 1,704 resolved placements with Y % 1024 != 0 (34 on L8). The existing controls (negated 4,296, turn360 4,646, orderXY 1,432; L8 142, 151, 16) are frame-invariant and keep their counts. The frame controls of oracle `bs6_scene_oracle/2`: frameF, the former frame's mirror image [F R F | 256 F P], moves 7,255 of the 7,265 resolved placements (248 of 248 on L8; the other 10 have F R F = Q R Q and POSI z = 0); placementMirror, the rejected option A [Q R F | 256 Q P] with determinant -1, moves all 7,265; and a flat's frameF moves 2,270 of the 2,272 flats (the other 2 have z = 0).
  - S3: the same control moves exactly the RDB placements with Y % 1024 != 0: 11,374 of all 22,961. The scene draws only the 22,883 models the engine loads (section 3 of `docs/formats/daggerfall-fall-exe-scene-placement-20261006.md`), and over that population the regenerated oracle (`daggerfall_scene_oracle/3`, which walks the same four object lists) measures 11,338; its placementMirrored control, option A's per-placement reflection, moves all 22,883.
  - S2: the static transpose control keeps its whole population (2,142 statics) under Q M Q. Under the rejected option A (Q M F), transposing the document matrix would have reached only 665.

### Flat sprites (RE-28, 2026-10-07; every claim verified independently)

`TestOutput/flat-u-direction-re-20261006/` (investigation) and `TestOutput/flat-u-direction-re-20261006-verify/` (verification, its own LE loader, emulator harnesses and retail parsers).

- **One texture direction in all three engines.** u runs from the flat's (-h, top) corner along column 0 of the flat matrix, which is the camera's horizontal right, and v runs down from the top edge: texel column 0 is the sprite's left edge on screen and row 0 its top.
  - FALL.EXE [read-from-code, emulated end to end on 1.07, verified; the 1.0 routines on that path are byte-identical but for relocation, save the flat-matrix builder, which lacks 1.07's debug flatAxis branch]: setup_flat stores corner 0 as the texture origin (0x154E91..0x154EB6), sub_155415 patches U = column 0 and V = column 1 of the pitch-only flat matrix into the gradient setup (0x1554A7..0x155501), and the span rasterizers fetch texel [(v << 8) + u] and write left to right (0x157685..0x15768E). The verifier's harness drove all four rasterizers: u increases left to right on 975 of 975 mode-4 rows, 853 of 853 mode-1 rows and 585 of 585 mode-0 rows, and an asymmetric "F" reads upright in 37 of 37 configurations.
  - GAME.EXE [read-from-code, emulated, verified]: the origin is the (-h, top) corner (0x8B7DC..0x8B803), U and V are columns 0 and 1 of the flat matrix sub_89E18 builds from the camera pitch alone (0x89F6C..0x8A084), `sub_8BB14` forms the gradients and the rasterizers write left to right: u increases on 1,117 of 1,117, 863 of 863 and 591 of 591 rows.
  - RG.EXE: u along the camera's right is read (RG-F1, 0x34D891..0x34D8B6); its v row order is inferred (the other two engines, which share the design, were emulated drawing v down).
- **No static flat is mirrored** [read-from-code; the mirror itself emulated]. Each engine has one horizontal mirror, and only run-time actors set it:
  - FALL.EXE: draw-entry bit 0x20 (0x1551CB..0x1551E6), set only for kind 0x12 (spawned monsters) and kind 0x35 (wandering exterior NPCs, facing sectors 5..7 of 8); every other submit passes a constant mode (4 at 0x83566, 0x836E5, 0x8379A, 0x83B16, 0x83E6F, 0x840FD and, for terrain scenery, 0x154DCE; 1 at 0x8341F, 0x8386F, 0x838B9, 0x862C3).
  - GAME.EXE: flag bit 0x20 (0x8BC22..0x8BC51), set only for object types 3, 0x12 and 0x43; a BS6 FLAT is type 0x21 (created at 0x2535F) and is submitted with the constant flags 1 (0x3DBC0).
  - RG.EXE: render-type bit 0x20 (0x34DBCB), which MPSF (type 1) never sets.
  - The verifier's limit: that the mode is written only at the submit was shown for the submit routines and the flat sort list, not by an exhaustive pointer dataflow.
- **So the UV layout every scene stages is engine-exact under Q:** vertex 0 the (-X, top) corner with UV (0, 0), u along +X, v down, both triangles counter-clockwise seen from +Z. The S1, S2 and S3 tests pin it per corner with an in-test mirrored control (`Bs6SceneTestSupport.FlatQuadLayout`); a symmetric texture or a size tally cannot see it.
- **Battlespire's anchor is the CENTER** (B1) [read-from-code, emulated, verified; measured]. The flags 1 select the centered corner handler `sub_8B840` (jump table 0xF50DC, entries 0 and 1): corners pos + M(+-W s / 2, +-H s / 2). The loader adds nothing after POSI (0x253F2..0x25407; `sub_25B21` only buckets the object). Retail control (`TestOutput/xngine-chirality-v2-20261006/_work/receipts/bs6_flat_anchor_control.json`, a vertical ray from each POSI through the level's placed meshes in GAME.EXE's frame): the fire sprites flmw00, flmw01 and flam00 stand on the fire pits, torches and fireplaces below them for 55 of 62 placements centered at one world unit per texel, and for 0 of 62 standing on their base; the 2,182 placeholder sprites of 64 x 64 (monster1, stuff, restart and the like) decide nothing (3 of 2,103 base-anchored, 96 centered). S1 and the legacy `Bs6FlatBillboard` were base-anchored, H/2 off; both are centered since 2026-10-07, and S1's billboard is now the typed camera-plane declaration where it declared an Assumed position-aimed AxialY one.
- **Battlespire's size is traced** (2026-10-07) [read-from-code, emulated, verified independently; `TestOutput/battlespire-flat-size-re-20261007/REPORT.md` and `TestOutput/battlespire-flat-size-re-20261007-verify/REPORT.md`]. GAME.EXE draws a texel s16[record +0x16] / 256 world units across on both axes (0x8B747..0x8B76A) and adds a constant 0 for a FLAT (0x3DBBE), so SCAL never enters; record +0x16 is the bound image's BHDR +22, copied verbatim by the BSI chunk walker (`sub_741C8`, 0x7436F; the last BHDR in the file binds, shown with a synthetic two-BHDR file), and `sub_89C60` multiplies by the 1/256 double at 0xD9734 (0x89DCA; 0xF5968 also holds 1/256 and was cited by mistake). The quad is W x s by H x s: 256 on the three fire sprites, 66 to 125 on the 15 character sprites (62 of 62 emulated runs read BHDR +22; only that word moved the read under mutation). Type 9 objects add 0.5 to the scale (0x3DB7A); no flat is one. Both BMT readers size by it since 2026-10-07 (`Bs6FlatRules`), where they assumed one world unit per texel.
- **Most BS6 FLADs are markers, never drawn** [read-from-code, emulated, verified]. After creating every FLAD as type 0x21 (0x2535F) the loader tests its FILN with `sub_870A9` (at most n characters, ASCII A-Z folded) against start (5), rstart (6), bstart (6), restart (6), trigger (7), stuff (5), monster1 (8), monster2 (8) and user (4) (0x256A0..0x2596F); a match stores type 0x22, which the submit dispatcher skips (types 0x22..0x29: 0x3D780 -> 0x3D79F -> 0x3DDAE). Retail: 2,182 of the 2,272 FLADs (monster1 1,115, stuff 362, restart 260, bstart 144, rstart 144, user 84, start 63, monster2 9, trigger 1); 90 are drawn (28 character flats, 62 fires). Both readers keep the markers with their kind (S1 native row `bmt.battlespire.bs6.markers`) and draw none, the 2026-10-06 ruling for Daggerfall's never-loaded models. The FILN key (`sub_75154`, six characters) loads the FIRST BSI.BSA entry matching `key*.BSI`, so monster1 loads MONSTER2.BSI; only markers collide, and every drawn FILN loads its own entry. In other game states jaciel, faydra and deyanira ([0x16FFCE] set) and vatasha ([0xDA43A] 7 or 8 as well) load CHILDJAC, CHILDFAY, CHILDDEY and VATCHILD.BSI, and josian may be hidden; BMT draws the default state and records these.
- **Quirks with no export effect:** FALL.EXE never draws a flat's first span (its top screen row; the first span callback only selects the rasterizer), where GAME.EXE draws every row; on mirrored spans both engines' negative u step carries into v (actors only).

## 6. Legacy outputs (owner ruling 2026-10-06: fixed, a documented change of their outputs)

- `classic mesh export` writes Q n in stored corner order with no corner swap.
- Placed scenes (`classic level export`, the legacy Redguard and Battlespire scenes) conjugate each placement by Q (Q M Q instead of the old F M F), and Battlespire's legacy assembler negates the Y angle.
- The legacy Daggerfall assemblers (`classic block export`, `classic dungeon export`) place in the engine's native frame with FALL.EXE's signs (Ry(-Y); for RMB blocks the sub-block position reflected about the block's FAR edge, Z = Z0 - slot.z, and every yaw Ry(-yaw)) and leave the frame conversion to the exporter's Q instead of composing their own z -> c - z mirror.
- The GUI viewer's (x, z, -y) map is proper, so it shows standalone meshes and every scene with the game's chirality (inferred: it assumes the viewer frame is right-handed).
- Since 2026-10-07 Battlespire's legacy flats are W x H texels at BHDR +22 / 256 world units, and only the 90 FLADs GAME.EXE draws get a billboard; the 2,182 markers are reported, not drawn (section 5).
- Battlespire's legacy flats (`Bs6FlatBillboard`) are centered on POSI as GAME.EXE draws them (section 5, "Flat sprites"), and the legacy Redguard flats place no quad for a 16-bit factor of 0, which RG.EXE draws as nothing (they emitted a zero-size quad); a wrapped key is still reported.
- Gate 1c's former byte-identity criterion for `classic mesh export` cannot hold across this deliberate change. It is replaced by `tools/scripts/gate1c/legacy_glb_halfturn_check.py`: for each cover file, the export by the exe built before the chirality landing (OLD) and after it (NEW) must be exactly the half turn, every position and normal with z negated, each triangle's corners 1 and 2 exchanged back, and UVs, materials, images and nodes unchanged. Its self-test rejects NEW equal to OLD (the mirror kept), a z mirror with the old corner order, the order fixed without the z negation and a one-ulp change.

## 7. Controls

**Blind to chirality; never use one as acceptance:**
- the gate-1c basis hop as first written: its pyramid (apex native (512, -2048, 0) over a base symmetric in z) is invariant under z -> -z, so the mirrored and the proper reader both pass;
- the reader's outward-winding test, which checks consistency between triangles and normals only;
- Battlespire's L8 7volc ring: all 14 panels carry ANGS (512, 0, 0), so it cannot see the Y sign, and inward facing is a dot product that any proper or improper isometry of the whole scene preserves (it fixes the X sign only);
- the L8 extents (18,432 x 5,410.2 x 16,898), identical under both Y signs;
- per-object fits (the 2Y trap), and coplanar meshes (89 Redguard placements on all maps fit both determinant signs: flags, banners, carpets, floor tiles, signs);
- counts, tiling, the share of yaws that are multiples of 512, and Daggerfall's RMB automap (both signs score 32 of 32), all sign-symmetric.

**Discriminating:**
- **one global fit across placements with mixed yaws:** the Y-corrected Daggerfall scene fits the emulated engine world of four dungeons (Privateer's Hold, Scourg Barrow, Wayrest, The House of Moringyth) with L = Q, determinant +1, rms 0; before the fix, S1 with Y negated (all 45 levels) and staged S2 (all 27 maps) fit only as F, determinant -1, and the committed S1 had no rigid map on 38 of 45 levels;
- **the engine's display chain**, through the Jacobian determinant of section 2;
- **a chiral synthetic through the writers:** a pyramid apex at native (512, -2048, 256) must reach GLB world (+512, 2048, -256), that is x > 0, highest, z < 0, in the GLB and in the dump and package positions. Equivalently, the reader-plus-writer map G must give det[G(e_x), G(-e_y), G(e_z)] = -1; a mirror gives +1. Its control, a copy of the GLB with the z of every position and normal negated and every triangle's index order reversed, must FAIL the chirality check while still passing the winding check: that copy is exactly the pre-fix reader's output relative to the fixed one;
- **an asymmetric flat texture** (a u ramp, the letter "F") emulated with the engines' mirror bit off and on (RE-28): u increases left to right on every unflipped row and decreases on every flipped one, where a symmetric texture or a size tally scores the same both ways;
- **owner-run Hop F** with legible text, one mesh per game: predicted to fail on the pre-fix reader for every game and to pass after the fix.

## 8. Rejected readings, with the population that rejects them

| Reading | Rejected by |
|---|---|
| Ry(+Y) in the builder | the emulated builder (about 2.0 off on 207, 208 and 306 random triples); 11,374 Daggerfall and 1,718 Battlespire retail placements |
| The native frame displayed left-handed | the composite determinant: positive in 80/80 (FALL.EXE), 120/120 plus 6,041/6,041 (GAME.EXE), 233/233 (RG.EXE) |
| A flipped raster or present | rows presented in order in all three; GAME.EXE's rasterizer 3,818 against 333 and 361; RG.EXE's face path 60 of 60 against 0 of 60 |
| S2 as a proper image | all 27 maps fit only diag(1, -1, 1) (best proper fit 17,577 to 480,763 native units off) |
| The in-game map mirrored | RG.EXE's map screen (`FUN_000690C6`) draws +X right and +Z up: the ISLAND land correlates 0.554 with the drawn island unfitted, best proper 0.639, best mirrored 0.423 and 0.435 |

## 9. Open (inferred or not read, said plainly)

1. The DOS raster's top-left origin, the one link all three verdicts share (section 1).
2. Settled since (RE-28, 2026-10-07, verified): the flat sprite's u and v in FALL.EXE and GAME.EXE, that no static flat is mirrored in any of the three engines, and GAME.EXE's centered FLAT anchor (section 5, "Flat sprites"). Settled 2026-10-07 (verified): the BSI field that feeds GAME.EXE's per-texel size is BHDR +22 (section 5), and 2,182 of the 2,272 FLADs are type-0x22 markers the game never draws. Still open there: RG.EXE's v row order (inferred), and the creators of GAME.EXE's actor types 3, 0x12 and 0x43, none of them a static level flat.
3. Daggerfall and Redguard stored normals against corner order, and FALL.EXE's cull (section 4).
4. The Redguard `.3DC` int16 delta expansion (it cannot change chirality).
5. RG.EXE: the per-frame MPOB Y alternative at 0xB006C; draw modes 0, 4 and 8 of [0x126AA8] (no writer other than the two that store 12; static analysis cannot exclude a register-relative write); SYSTEM.INI's screen_scale is re-read without the >= 0x80 clamp (0x6500D, 0x748A0), so only a hand-edited negative value could flip ClipX (the shipped value is 256).
6. GAME.EXE: the H writer in `sub_1d6c4` was not traced (every immediate and every other setter is positive). The incremental draw entries 0xAF1CF and 0xAF201 compose M Ry(+dB) Rx(dA) Rz(dC), a different convention, but are never used ([0xF4F50] = 3 is the only value stored, 0x10EB4); do not read a convention from them.
7. Daggerfall link and action objects' extras and animation (`sub_36A41`, `sub_36AA7`, the door path through 0xC7F14) and Redguard's MPOB deltas (`FUN_000912C4`) are covered only statically; under Q they stay proper, where the rejected option A would have put each under a negative scale.
