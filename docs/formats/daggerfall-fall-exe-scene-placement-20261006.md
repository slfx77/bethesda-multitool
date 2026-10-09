# Daggerfall block placement and flats, read from FALL.EXE (RE-26, 2026-10-06)

**Sources.** FALL.EXE 1.07 (Steam 1.07.213, sha256 `0c89487d...1bea`) and the 1.0 CD (Build #165, sha256 `ee37d9e5...2b53`), read with the toolkit `TestOutput/fall-exe-toolkit-20261006/`: an LE loader that applies every internal fixup, capstone 5.0.6 listings, and unicorn 2.1.4 runs of the shipped instructions. No Ghidra was used, nothing was built, and the game was not run. Retail data came from the Steam ARENA2. Two investigations did the work (`TestOutput/fall-exe-chirality-re-20261006/`, `TestOutput/fall-exe-flats-re-20261006/`), and two independent verifications re-derived every claim (`...-verify/`). Addresses are 1.07 link-time VAs unless marked 1.0. A masked byte search found every path in both builds; the RMB sub-block routine was rewritten in 1.0 but keeps the same subtraction.

**Labels.** read-from-code (with an address), emulated (unicorn on the shipped bytes), measured (retail data), inferred.

**Scope and companions.** This note was merged from those reports (`TestOutput/re-docs-merge-20261006/`, `TestOutput/classic-placement-re-20261006/`) and updated for the owner's 2026-10-06 chirality ruling (option B). The display chirality of all three XnGine games, and the reader rule that follows from it, are in `docs/formats/xngine-display-chirality-20261006.md`.

## 1. Frames, units and display chirality

- **Native frame.** Block units, +X right, +Y DOWN, +Z forward. One block unit is 256 native mesh units: the renderer computes rel = (P - camera) << 8 before the vertex transform (0x1401E8..0x140212) [read-from-code, emulated].
- **The engine displays its native frame right-handed.**
  - Read from code: the view matrix is S . build(pitch, yaw, roll) with positive row scales (scale_view_matrix 0x137725; sub_12A3AC 0x12A3AC..0x12A3EA, unsigned divisions). All 14 callers of set_projection (0x12A2D0) pass positive Kx and Ky. The projector maps sx = cx + x Kx / z and sy = cy + y Ky / z, with z > 0 in front (0x14059E..0x1405D8). The back buffer is copied to 0xA0000 row by row in order (0x14398A..0x1439A3; banked path 0x15FEAE) after BIOS mode 13h is set (0x14389D).
  - Inferred: mode 13h puts offset 0 at the top-left with rows going down. This is the one inferred link. It is supported by the code: the game's own upright UI text and images go through the same buffer and row table (sub_CD126, sub_144D00).
  - Emulated: with an identity camera, native +X projects right, +Y down and +Z deeper. The Jacobian of (sx, sy, depth) is positive in 80 of 80 random camera and model trials.

## 2. RDB model placement (settled)

- **Position** [read-from-code]. rdb_parse_objects (0x36233; 1.0 0x356CA) sets X = base[+7] + rec[+8] + (sx8 e[0] << 11), Y = base[+0xB] + rec[+0xC] and Z = base[+0xF] + rec[+0x10] + (sx8 e[1] << 11) (0x366B1..0x3670D; 1.0 0x35B48). Here base = [0x195AC4] and e = [0x199608], the MAPS.BSA slot that load_dungeon_block stores at 0x35D81. No component is negated.
- **Angles** [read-from-code, emulated].
  - The model resource's dwords +0, +4 and +8 are the X, Y and Z rotations. store_angles_u16 keeps them as words at obj+0x55, +0x57 and +0x59 (0x3634C..0x36364).
  - Static objects render through sub_C7F98, which passes the stored words through (0x83C27..0x83C34).
  - Objects named by a link or action record (byte obj[+0x23] == 0xFF, set at 0x642E0) go through sub_C7F14 instead, which computes build(stored) x build(extras). With zero extras that equals build(stored) on all 22,961 retail placements (550 distinct triples).
- **Rotation** [read-from-code, emulated]. build_rotation_3x3 (0x137000; 1.0 0x135500) masks each angle to 0x7FF and builds **M = Rz(Z) Rx(X) Ry(-Y)** from standard right-handed matrices in column form, 2,048 units per turn. Y is NEGATED; X and Z are not. The order is Y first, then X, then Z. Its sine table at 0x150200 holds 2^28 sin(2 pi k / 2048), 2,560 entries. For Y = 512 alone it gives [[0,0,-1],[0,1,0],[1,0,0]].
- **Vertices** [read-from-code, emulated]. setup_model_instance (0x140284) and transform_project_vertices (0x1404FA) compute view (M n + rel). Over 80 random trials the emulated chain lies within 8.6 units of that closed form, and at least 20,201 units from the form with rel negated.
- **Where a point lands.** The engine places native point n at w = Rz(Z) Rx(X) Ry(-Y) n + 256 (P + 2048 (gx, 0, gz)), plus the dungeon base.
- **Corpus check** [emulated, measured]. Run over all 22,961 retail RDB placements:

  | Reading | Placements matched |
  |---|---|
  | Ry(-Y), the engine's | 22,961 |
  | Ry(+Y) | 11,587 (fails exactly the 11,374 with Y % 1024 != 0) |
  | X negated | 22,548 |
  | Z negated | 22,476 |
  | Reversed order | 22,490 |

- **In BMT's document frame** (owner ruling 2026-10-06, option B). Let Q = diag(1, -1, -1), the half turn about X (Q = F Mz with F = diag(1, -1, 1) and Mz = diag(1, 1, -1)). The reader writes a native mesh point n as d = Q n, and the scene writes the engine world as s = Q w + 256 (0, 0, 2048) = (Q R Q) d + 256 (Px + 2048 gx, -Py, 2048 - Pz - 2048 gz).
  - Q is a rotation, so the scene is a proper image of the engine's world, and det(Q R Q) = +1 for every placement: every model placement is a proper rotation.
  - ⛔ Before the fix the reader wrote d = F n, so each placement needed one reflection, Q R F (det -1). That per-placement mirror was the right REPRESENTATION for F documents (the one the owner confirmed), but the standalone meshes it compensated for were the game's mirror images. Under Q it disappears, and every placed vertex lands where it did, since (Q R Q)(Q n) = (Q R F)(F n) = Q R n.
  - Measured on Privateer's Hold (365), Scourg Barrow (1,435), Wayrest (1,802) and The House of Moringyth (980): the Y-corrected scene fits the emulated engine world with L = diag(1, -1, -1), det +1 and rms 0. A scene that maps the world by F alone fits only with det -1, as the engine's mirror image. As staged before RE-26, with Y unnegated, no rigid map exists at all (affine rms 1,037 to 78,821, depending on the probe points).
- **The 180-degree trap** [measured]. Fitted one object at a time, each wrongly signed placement is proper and only turned by 2Y: 180 degrees for every Y = +-512. Only one map across objects with mixed yaws separates the sign. The 96% multiples-of-512 statistic and the RMB automap are both sign-symmetric.

## 3. Dungeon grid (settled)

- **Offset** [read-from-code]. The engine adds +2048 gx and +2048 gz natively (0x366BF..0x3670B; block cells 0x35EDB..0x35F13). Q turns that into **(2048 gx, 0, -2048 gz)**: Z is NEGATED, X is not. Measured fits: Z not negated gives rms 252,373 to 282,617, and X negated gives 252,438 to 283,431, against 0 for the correct signs.
- **Object lists the engine never loads** [read-from-code, measured]. load_dungeon_block parses only the lists j*width + i for i, j in {0, 1} (0x35F4A..0x35FEE; second pass 0x35FF5..0x360F2).
  - 78 of the 22,961 retail RDB models sit in lists 2, 6, 8 and 9 of 4x4 blocks (30 files). They are edge pieces, mostly models 55000..55004, and the engine never loads them; it loads 22,883.
  - Per dungeon: Privateer's Hold 365 of 365, Scourg Barrow 1,434 of 1,435, Wayrest 1,795 of 1,802, The House of Moringyth 969 of 980 (loaded; the grid deletion below removes a few more).
  - No flat lies outside the walked lists.
  - BMT's readers and the legacy assemblers walk every list.
  - Owner ruling (2026-10-06): the cut-2 scene keeps the 78 as native rows with a diagnostic and does not draw them, since the game never shows them; nothing is dropped. They may be cut content, and the Daggerfall board lists them per block.
- **Models the engine deletes off the grid origin** [read-from-code, emulated, measured; added 2026-10-09 from `TestOutput/fall-exe-dungeon-70300-verify-20261008/REPORT.md`, an independent verification of the DOSBox runtime-capture investigation].
  - Read from code, 1.07: rdb_parse_objects (0x36233, only caller 0x35FE9) creates each model object, then sub_369A0 copies the first three characters of its reference slot's text (RDB +0x14 + 8 x index, the index read as a signed word), ends them with a NUL and stores their C atoi at object +0x1D (0x369CA..0x369E0). With three characters, atoi gives 703 or 704 only for a text that starts with those digits.
  - At 0x362EA..0x3630E the value is compared with 0x2BF (703) and 0x2C0 (704); 0x36310..0x36323 then read byte 0 (grid x) and byte 1 (grid z) of the dungeon's MAPS.BSA grid entry (the pointer [0x199608] that load_dungeon_block stores at 0x35D81). When x != 0 or z != 0, 0x3632C calls sub_8DA4D, the object pointer is nulled (0x36331) and parsing jumps on (0x36338).
  - sub_8DA4D is a real delete: sub_8D9DB clears the partner link, sub_8E005 unlinks the object from its parent's child list and sub_8DC1D frees it through 0x6A0D4. The object has consumed an object id, but it is never positioned and never enters the record-to-object table (0x1985D4).
  - The test reads the grid bytes, never the start flag, the block index or the list index. The start flag is read elsewhere (0x3656C keeps the start marker flat only in the start block), so the code does distinguish the start block from the grid origin.
  - 1.0 CD: the same test and delete at 0x35781..0x357CF inside 0x356CA, identical apart from relocated addresses (a consistent one-to-one map of 26 addresses); its delete (0x8B6E6) inlines the partner-link clear and has no null check, but unlinks and frees the same way.
  - Emulated (unicorn, both builds, only allocate and free hooked, real W0000021.RDB with its 70300 record then a 55005 model as control): Tower Kingsley's real (0, 0) entry (start flag set) keeps both models; its real (1, -2) entry (flag clear) deletes and frees the 70300 and keeps the 55005; synthetic entries (1, 0), (0, 1), (0, -1) and (-1, 0) with the start flag SET still delete; (0, 0) with the flag cleared still keeps (receipt `emu.txt`).
  - Measured (4,232 dungeons, 40,263 block references): only the slot text 70300 qualifies (no text starts with 704): 144 records, N 94, W 30, S 20, in 142 RDB blocks; 143 sit in loaded lists (the other is W0000009 list 8). FALL.EXE deletes 7,214 placements in 3,446 dungeons within the loaded lists (7,287 in 3,456 counting every list). Every dungeon has exactly one start block, at (0, 0), so retail data cannot tell the start-block rule from the grid rule (both give 7,214 / 3,446); only the code can, and it reads the grid. The 1.0 CD's MAPS.BSA differs but gives the same 7,214 / 3,446.
  - Per dungeon: Privateer's Hold 0 (its one 70300 sits in its origin block and is kept), Scourg Barrow 3, Wayrest 6, Tower Kingsley 3 (W0000021 at (1, -2), W0000020 at (1, -1) and N0000056 at (1, 0); its origin block W0000021 keeps its 70300). With the loaded lists, the models drawn become Scourg Barrow 1,431 of 1,435, Wayrest 1,789 of 1,802, Tower Kingsley 835 of 851; the largest dungeon now places 2,497 models and flats (Wayrest, 2,503 before). Tower Kingsley has 13 blocks, not the 16 first reported (16 is its region number).
  - BMT (2026-10-09, mirroring the 2026-10-06 ruling on the 78): in a dungeon composition (the grid known) such a model is kept as a native row with its fields, `deleted` true and the reason, a diagnostic `bmt.daggerfall.scene.grid-deleted-models` and NativeOnly census entries, and is not drawn (rule `bmt.daggerfall.rdb.grid-deleted-models/1`; the test is the code's, atoi of the first three characters equal to 703 or 704, not a hard-coded 70300). A block read alone has no grid entry, so it draws the model and its rule text says the deletion needs the grid; its block row still lists the qualifying ordinals (`gridDeletable`). The world adapter's dungeon map puts such a model in its own category, off by default. The legacy assemblers (`classic dungeon export`) walk every list and apply neither rule.

## 4. RMB placement (settled; the only BMT consumer is the legacy assembler, which takes this composition since 2026-10-06)

- **Block origin** [read-from-code]. load_city_blocks (0x1EC32) sets X0 = base.x + (col << 12) (0x1ED26..0x1ED36) and Z0 = base.z + ((row + 1) << 12), the block's FAR edge (0x1ED3C..0x1ED4F).
- **Sub-block position** [read-from-code]. sub_1E854 (1.0 sub_1E610) sets X = X0 + slot.x and **Z = Z0 - slot.z** (0x1E88E..0x1E8C1). This is the only reflection on the RMB path.
- **Models** [read-from-code, emulated].
  - sub_84A7C turns a model's offset by Ry(-yaw) of its sub-block with sub_8302D: x' = c x - s z, z' = s x + c z. Emulated on 304 cases, Ry(-yaw) fits within 1.97 and Ry(+yaw) is 7,888 off.
  - The turned offset is added unreflected (0x84BFF..0x84C2B).
  - The model's yaw adds the sub-block's yaw (0x84CB3..0x84CBC), and the model renders through the same pipeline (0x83A2F..0x83A37). So the mesh turns by Ry(-(model yaw + sub-block yaw)).
- **Misc models** [read-from-code, measured]. Block-level models are added to (X0, Z0) with no turn and no mirror (0x1EA48..0x1EA67). All 9,153 retail misc models have z in [-4,054, -42].
- **Engine composition.** W = (X0 + slot.x, y, Z0 - slot.z) + Ry(-theta)(Pm + Ry(-psi) n). A faithful BMT scene emits Q W + const.
- **The legacy assembler was not an image of the engine's block** [measured]. The legacy DaggerfallBlockSceneAssembler as it stood before the 2026-10-06 fix (unnegated yaws, z -> 4096 - z applied after composing) has no rigid map to the engine's block on RESIAL07.RMB (affine rms 80,854). On ALCHBM00.RMB, where every model yaw is 0, the affine rms is still 971.
- **Containment discriminates the composition** [measured, `TestOutput/re-docs-merge-20261006/receipts/rmb_containment.json`]. Over the 9,982 exterior sub-block models of the 807 RMBs that have sub-blocks:
  - the engine composition keeps all 9,982 inside their 4,096 square (z 8 to 4,032);
  - the pre-fix legacy composition keeps 9,954, leaving 28 outside in 12 blocks (z -896 to 4,088);
  - the legacy test's loose bound (-4,096 to 8,192) passes both compositions.
- **Not modeled:** the vertical rule (0x84C38..0x84CB0; only 2 of 9,982 sub-block models have y > 0), terrain heights, interiors, flats, people, and the city layout (sub_888C2, sub_88551, row flip 0x1ED7A..0x1ED90).

## 5. Flats (settled)

- **One draw path for RDB and RMB flats** [read-from-code]. sub_154D00 -> sub_154D20 -> draw_flat_list (0x12A814) -> setup_flat (0x154E20) -> handler table (0x153C00; 1.0 0x152100) -> projection (0x158360) -> draw_flat (0x155610).
- **Size** [read-from-code, emulated].
  - setup_flat computes factor = (entry[+0x44] + i16 header[+0x18]) & 0xFFFF (0x154E49..0x154E7E; add bp,[hdr+0x18] at 0x154E4F). The record header here is BMT's 28-byte descriptor, and +0x18 is BMT's ScaleX.
  - The base entry[+0x44] is 0x100 for every RDB, RMB and terrain flat (0x83794, 0x83561, 0x83B10, 0x83E69; store 0x154DE5). It is ADDED to the scale word: base 0x190 plus s 64 gives 464, not the 500 that multiplying would give.
  - W = u16 header[+4] x factor and H = u16 header[+6] x factor, in 1/256 block unit. That is one native unit, the fixed point the view positions share (sub_154D20, sub_1553D8).
  - Only +0x18 is read, for BOTH axes. No decoded instruction reads +0x1A (ScaleY): there are 4 writes in ground-tile code and 0 reads. Undecoded object-2 bytes are not covered.
  - Retail cannot separate the two words: +0x18 == +0x1A on 6,462 of 6,462 readable records, 1,846 of them non-zero. Synthetic headers can: a 40 x 60 record with +0x18 128 and +0x1A 0 gets H = 23,040, and with 0 and 128 gets 15,360.
  - Emulated against retail: 74 of 74 placed and 1,846 of 1,846 scaled records match. The s/256 and unscaled readings score 0.
  - No clamp: s = -256 gives 0, and s = -300 wraps to 65,492. Retail placed scale words run -192 to 768.
- **Draw anchor** [read-from-code].
  - Mode 4 (sub_154FD8) halves only the width, with a logical shift (shr at 0x154FDD), and hangs the quad H up from the object position.
  - Modes 0 and 1 (sub_154EDC) are centered. Modes 2, 3 and 8..16 draw nothing.
  - RDB flats (kinds 0x21, 8 and 0x22), RMB flats (kinds 0x2B and 0x38) and terrain scenery all submit mode 4 with base 0x100.
  - The exact drawn width is 2 floor(w x factor / 2). Three placed records (334#0, 346#16 and 346#17, s = -75) are one native unit narrower than w x factor.
- **RDB lift** [read-from-code, emulated].
  - rdb_parse_objects adds L = floor(trunc((s + 256) h / 256) / 2) block units to the Y (down) of every created flat (0x3677F..0x367B9; 1.0 0x35C16..0x35C50). Emulated, this matches on 6,462 of 6,462 readable records on both builds.
  - About the stored position, the quad spans **x = +-((w x factor) >> 1)** and **y = -256 L .. H - 256 L** native units, with Y up.
  - So the stored point is the sprite's center to within one block unit. The residual is 0 on 8,970 of the 12,238 placed instances and -0.5 on 2,930; the worst is -0.961, at 334#9.
  - RMB flats are not lifted, so their stored Y is the base. Block-level RMB flats also get the terrain height (0x1EAB2..0x1EADE).
- **Facing** [read-from-code, emulated].
  - Once per frame, sub_155415 (0x15541B..0x15543C; 1.0 sub_153915) builds one flat matrix with build_rotation_3x3(camera pitch, 0, 0), scaled like the camera matrix. Every flat's corners are its view position plus that matrix times its corner offsets.
  - So all flats are parallel and upright: width along the camera's horizontal right, normal along the camera's horizontal forward. This is **camera-plane aim locked about the vertical**. Flats never turn toward the camera position.
  - Emulated on both builds: pitch 0, 128, 256 and 1792 give top-edge (y, z) = (-15,360, 0), (-14,191, -5,879), (-10,862, -10,862) and (-10,862, 10,861). Flats at view x = -5,000, 0 and +5,000 block units, and camera yaws 0 and 300, give identical offsets.
  - Camera roll is not applied to flats (0x155417), so under a rolled camera they stay screen-aligned.
  - A 1.07-only branch forces pitch 0 when byte [0x154C60] == 100. No writer was found, and the image value is 0.
- **Texture direction** [read-from-code, emulated, verified: RE-28, 2026-10-07].
  - setup_flat stores corner 0, the (-h, top) corner, as the texture origin (0x154E91..0x154EB6). sub_155415 patches U = column 0 of the flat matrix (the camera's horizontal right) and V = column 1 into the gradient setup sub_1550E0 (0x1554A7..0x155501). The span rasterizers fetch texel [(v << 8) + u] and write left to right (0x157685..0x15768E).
  - So u runs along the camera's right and v down: texel column 0 is the sprite's left edge on screen and row 0 its top. Emulated end to end on 1.07 (the 1.0 routines on that path are byte-identical but for relocation, save the flat-matrix builder, which lacks 1.07's debug flatAxis branch), with asymmetric textures, two pitches, three positions and both corner modes: u increases left to right on every row and the letter "F" reads upright.
  - The only mirror, draw-entry bit 0x20 (0x1551CB..0x1551E6), reverses u; it is set only for kinds 0x12 and 0x35 (run-time actors). The RDB, RMB and terrain flats submit constant mode 4 (0x8379A, 0x83566, 0x83B16, 0x83E6F, 0x154DCE), so no static flat is mirrored, and BMT's UVs ((0, 0) at the (-X, top) corner, u along +X) are exact.
  - A quirk with no export effect: the first span callback only selects the rasterizer, so FALL.EXE never draws a flat's top screen row.
- **Transparency** [read-from-code, measured].
  - All four flat span rasterizers skip texel 0 (0x157877, 0x15768E, 0x157BA6, 0x157EA5).
  - The blending rasterizer is unreachable for retail flats: directory word +0xA is 0 on all 6,720 retail entries, and table[0] at 0x136921 is never written.
  - So masking index 0 is exact.
- **Brightness** [read-from-code, measured].
  - RDB TEXTURE.210 flats (kinds 0x21, 0x22 and 0x2C) are submitted at light 0x3F, which always selects the unshaded rasterizer (0x83768..0x83799; sub_136B88 0x136BA8..0x136BB2).
  - All 4,957 retail RDB TEXTURE.210 placements are generic (kind 0x21).
  - RMB block-level flats (kind 0x38) are not full-bright: at night they add a light and get a brightness formula, and by day brightness 0 and no light (0x83DCA..0x83E5C).
- **Editor flats and lights** [read-from-code].
  - Archive-199 RDB records become kind-0x22 objects, drawn only when the args.c option `marker` sets [0x1A5C25] (gate 0x83716..0x8371D; option at 0x82BF7..0x82C10). RMB flat lists skip archive 199 under the same flag.
  - 199#10, the start marker, is created only in the dungeon's start block (0x3651F..0x3657E; 167 placed instances).
  - Light records (type 2) become kind-7 light sources only, never sprites.
- **Ignored by world flats:** header OffsetX and OffsetY (+0, +2), +0x1A, each frame's own size, and the flip flag 0x20 (set only for kinds 0x12 and 0x35; static flats are never mirrored).
- **Animation** [read-from-code]. Flats pass frame -1, and frame = q if (u16) q < FrameCount, else q mod FrameCount, with q = timer[0x1343C0] / u16 header[+0x16] (0x135D76..0x135D9C). Terrain scenery passes frame 0. Retail placements use 41 multi-frame records (4,163 instances), with periods 71 to 514.

## 6. Consequences for BMT (owner rulings 2026-10-06)

- **Standalone meshes.** Under a right-handed declaration the cut-1c XnGine reader's old (X, -Y, Z), with reversed corners, was improper: every standalone Daggerfall mesh document, and the legacy `classic mesh export` GLB, was the mirror image of how FALL.EXE shows that mesh [inferred from sections 1 and 2 and XnGineModelGeometry.cs]. The reader now writes (X, -Y, -Z), normals likewise, faces in stored corner order, one rule for every XnGine game, and the legacy exporter does the same, so both are proper images.
- **S3 (cut-2 Daggerfall scene).**
  - Keep the frame Q (with its 256 x 2048 z offset), the translation, the grid signs, the flats' positions and the lights.
  - Negate Y in the rotation (the placement rule id is bumped).
  - Each model placement becomes Q R Q (det +1). The per-placement mirror, its mirror rule and its mirrored-placements diagnostic are retired with the mirrored meshes they compensated.
  - The 78 models in object lists the engine never walks become native rows with a diagnostic and are not drawn (section 3).
  - Added 2026-10-09: so do the models the engine deletes off the grid origin (a 703 or 704 slot text; section 3), in a dungeon only, since a block read alone has no grid entry. The oracle is version 4 (`daggerfall_scene_oracle/4`), which restates the deletion from C atoi and adds each model row's `deleted` flag.
  - Flats: size, lift, facing and texture direction as section 5 states, declared as the exact typed SceneBillboard (camera-plane aim locked about +Y, up held fixed) with no legacy presentation. Index-0 masking is ReverseEngineered. TEXTURE.210 flats are unlit, which is exact: FALL.EXE draws them at light 0x3F through its unshaded rasterizer. A record whose 256 + s is not positive reproduces the engine's (256 + s) & 0xFFFF with a diagnostic (s = -256 gives factor 0, which the engine draws as nothing, so the flat stays a native row; s = -300 a 16-bit-wrapped giant); no retail record has one.
  - The oracle version is bumped with the placement rule, so a receipt made before the Y fix fails on its id instead of on 11,374 matrices (11,338 of them among the 22,883 models the scene draws, measured by `daggerfall_scene_oracle/3`).
- **Legacy assemblers** (owner ruling: fixed now). DaggerfallRdbSceneAssembler takes Ry(-Y). DaggerfallBlockSceneAssembler takes Ry(-yaw) for both the sub-block and the model, plus the sub-block position reflected about the far edge. Both place in the engine's native frame and leave the frame conversion to the exporter's Q, so their old z -> c - z mirror (a reflection, there only to compensate the mirrored export) goes.

## 7. Inferred or open (said plainly)

1. The display raster orientation, mode 13h with rows going down (inferred; see section 1).
2. Engine -Y is up (inferred, with code support: camera eye at player Y - 72 or - 35 at 0x10B59..0x10B85, terrain scenery drawn in mode 4 at ground vertices, Ky > 0).
3. Settled since (RE-28, 2026-10-07, verified independently): the texture's u and v directions along a flat quad (section 5, "Texture direction"); the only mirror, draw-entry bit 0x20, is set for kinds 0x12 and 0x35 alone. Not proven: that nothing else writes the mode word between submit and draw (no exhaustive pointer dataflow was run).
4. Link and action objects' initial extras and animation (sub_36A41, sub_36AA7, the action handlers). Only static placements are covered.
5. The dungeon origin [0x195AC4] is copied once per dungeon (sub_A1023 at 0x86862..0x8686D), but its callees were not checked exhaustively for writes.
6. Not read: sub_26904 (forces `marker` on), the property table at 0x1918D4 and bit 2 of [[0x195BF8]] (which clear kind-8 and RMB flat textures), which loader creates kind-2 objects, and when the alternate object pass sub_83EDF runs.
7. Static analysis cannot exclude register-relative writes to 0x154C60, to the 0x136921 blend table or to directory +0xA.
8. Settled since: Battlespire's GAME.EXE (RE-27) and Redguard's RG.EXE (RG-C1) were read the same way, and both display their native frames right-handed exactly as FALL.EXE does (`docs/formats/xngine-display-chirality-20261006.md`). One reader rule therefore serves all three games.
9. Without a legacy presentation, Shared's typed billboard evaluation is degenerate for a camera looking exactly along +Y or -Y (a top-down viewer preset): it throws ("locked aim projection") where the legacy axial form degrades gracefully. Check the viewer's top-down camera over Daggerfall, Redguard and Battlespire flats (all three scenes declare the typed billboard alone since 2026-10-07).

## 8. Controls (what each rejects, and why a count or tiling could not)

| Control | Result | Rejects | Why weaker checks fail |
|---|---|---|---|
| Emulated build_rotation_3x3, 207 random triples, both builds | Rz(Z) Rx(X) Ry(-Y) within 6.6e-9 | Ry(+Y), reversed order, transposed use, a -sin table, X or Z negated (each about 2 off) | a single-axis or quarter-turn test cannot see a transposed use or a flipped table |
| Corpus, 22,961 RDB placements, 550 triples | 22,961 of 22,961 | Y unnegated (11,587), X negated (22,548), Z negated (22,476), reversed order (22,490) | multiples of 512 and the automap are sign-symmetric |
| Global rigid fit, emulated engine world against the BMT scene, four dungeons | L = diag(1, -1, -1), det +1, rms 0 | staged Y sign (no rigid map), a scene mapped by F alone (det -1 only), grid Z not negated or X negated (rms 252,373 and up) | every candidate places every model; per-object fits are proper for every candidate |
| Emulated vertex chain, 80 random camera and model trials | within 8.6 units of view (M n + rel) | a negated camera-relative offset (20,201 or more off) | |
| RMB containment, 9,982 exterior sub-block models | engine composition: 9,982 inside the block square | the pre-fix legacy composition (9,954 inside) | the legacy test's -4,096 to 8,192 bound passes both |
| Flat size, 74 placed and 1,846 scaled records, both builds | (256 + s): 74 of 74 and 1,846 of 1,846 | s/256 (0), unscaled (0) | counts are identical under every size reading |
| Synthetic +0x18 != +0x1A | height follows +0x18 | the per-axis ScaleX/ScaleY reading | 0 of 6,462 retail records differ |
| Emulated lift, 6,462 records, both builds | L = floor(trunc(f h / 256) / 2) | base at the stored point, top at the stored point, centered (on odd heights) | even heights agree with centering |
| Pitch sweep, lateral flats, two yaws | offsets depend on pitch only | screen-aligned facing, camera-position aim, world-fixed facing | size and position tallies are blind to orientation |
| Translucency census | +0xA = 0 on 6,720 of 6,720 | translucent retail flats | |
| Grid deletion: emulated parse (both builds) and the retail census (2026-10-08 verifier; oracle version 4 agrees) | off-origin entries delete with the start flag set, (0, 0) keeps with it cleared; 7,214 placements in 3,446 dungeons | only at the origin (3,437 / 3,415), x alone (4,511 / 2,667), z alone (4,749 / 2,659), x and z (2,046 / 1,535) | the start-block rule also scores 7,214 / 3,446 (every retail start block is the origin), so only the code and the synthetic emulation separate it |
| Asymmetric flat textures (a u ramp, a v ramp, the letter "F"), mirror bit off and on, two pitches, three positions, modes 4, 1 and 0 (RE-28) | unflipped: u increases left to right on every row, v down; flipped: u decreases | a mirrored sprite, an image-space flip downstream of the gradient, a position-, pitch- or handler-dependent sign | a symmetric texture and size tallies score the same both ways |
