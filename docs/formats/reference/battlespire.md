# Battlespire

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
A line starting with `#` was a comment in the command list there; each heading says where its
block sat. New notes for this area go here, not into CLAUDE.md.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## Notes that followed `sprite info` in the command list

```text
#   Battlespire .BSI: chunked images (BIG-endian chunk lengths) that carry their OWN palettes. Every
#     path (sprite render, browser, flats, mesh textures, model and scene documents) draws through the
#     HICL, decided in ONE place (Core/Formats/Battlespire/BsiDisplayPalette): texel t = HICL word
#     t>>1, shifted right one, x555, each channel bit-replicated (v<<3)|(v>>2) (Assumed: the game has no
#     8-bit value); the CMAP only for an image with no HICL (WHITE.BSI alone). Multi-image files are
#     labelled iNN_fMM.
#     PLAYBACK (since `fd09d435e`): Explore > Assets plays an animated image at its BHDR +0x10 (BsiImage.FramePeriod) in
#     milliseconds a frame. READ since SPRITE-RATES B1 (2026-11-16, checked by an independent reader): a timer callback
#     adds 5 to the clock 200 times a second (0x1C770; PIT mode 2, divisor 5,966), and every texture draw that asks the
#     cache for the running frame (edx -1: sky, water, polygon paths and the type 9 and 0x21 flats) gets ((clock mod
#     100,000) / u16 [hdr+0x10]) mod u16 [hdr+0x0E] (0x8A0E3..0x8A106), hdr a verbatim copy of the image's BHDR
#     (0x742AF, 0x7436F, 0x73E6F). Since `9126463ba` the status line says
#     "P ms a frame, the image's stored frame period (BHDR +0x10), on the game's clock". Object type 0x2A steps a
#     constant 100 ms from its own start and ends at its last frame, types 3 and the actors draw a frame their object
#     holds (not applied: which files those are is not mapped). The game's clock cannot time a period of 0 (GAME.EXE
#     divides by it at 0x8A0F2 with no guard; no retail multi-frame image stores 0): it plays our 10 frames per second
#     and says so. Read in GAME.EXE (the Steam install's, 1,228,254 bytes, SHA-256
#     a07299044a65d3294450ada6312908c90d26a6b265d13806010dd16527e0ee3e); other releases' executables are not read. NOT
#     REPRODUCED by the preview: the game takes its clock modulo 100,000 ms for a draw (0x3D3A6..0x3D3BC, the clock
#     restored after it), so its frame jumps every 100 s. All 283 multi-frame images of BSI.BSA store a period, 42 to
#     257 (measured by the package's review); FIRE10.BSI (12 frames, 71 ms) is pinned (SpriteAnimationRetailTests).
#     ⚑⚑ EVERY TEXEL IS EVEN (0 odd values in 130,605,835 pixels, all 2,621 images): texel t reads
#     HICL word t/2, so HICL's 128 even slots cover every texel. ⛔ "HICL cannot render indices above
#     127" was wrong: slot k IS texel 2k.
#     ⚑⚑ HTBL = 32 ROWS x 128 x555 u16 (8,192 B; GAME.EXE RE + verifier, 2026-10-08): row 31 ==
#     HICL >> 1 on 2,517/2,517 (row 30: 3, the all-zero palettes); row r channel c = floor(H_c *
#     (r+1) / 32), H = HICL >> 1, on every sample (floor(c*r/31): 6 images). ⛔ The 2026-09-06 "16
#     tables x 256" reading is the NEAR MISS over the same bytes: each "table" is rows 2T and 2T+1 side
#     by side, and it is monotonic in luminance too, so monotonicity never discriminated.
#     GAME.EXE's 3D renderer (mode 0x10, x555, the only retail mode) draws u16 at HTBL + 256*(L>>9) + t,
#     L clamped 0..0x3F00, from the entry's LAST HTBL. ⚑ The 2D picture blitter sub_14E1C draws the
#     HICL too: all 101 call sites pass the picture's 256-aligned HICL, texel t reads the word at byte
#     t, shifted right one in the default `mode` (3). The CMAP the UI loader copies to +0x2A is never
#     drawn (read 2026-10-08).
#     ⚠⚠ CMAP IS HICL's COLOUR SET IN ANOTHER ORDER: all 128 HICL colours occur in CMAP (>> 1) on
#     2,618/2,620 images, at entry 2k on only 12,000/335,360 slots, so a CMAP render is a PERMUTED
#     picture. ⛔ The 74 images a coherence metric scored "CMAP more coherent" are metric artifacts
#     (their CMAP renders are washed out, flat or scrambled: WALL12, CONTROLS, L6SKY, HYES00); no class
#     of image (UI or other) uses the CMAP.
#     Lighting, haze, x87 truncation: docs/formats/battlespire-bsi-lighting-20261008.md.
#     ⚑ EXCEPT the world view (Explore > Maps, `render classic-world`; B10 2026-10-10): each mesh face draws HTBL row
#     L >> 9, L = min((b << 8) + A, 0x3F00) (b the plane byte at +1, A = trunc(clamp(LEVELS.TXT 7th token, 0, 16128))) plus
#     the level's LITD point lights registered as GAME.EXE does (list |P-O|^2 <= (r+R)^2; per face up to 5 whose sphere
#     reaches it, |n.(l-C)| < r, in front; float32 sum of I' - slope d^2, trunc, 5-light d^2 swap), each drawn flat A +
#     every light with d^2 < r^2; HTBL-less textures inherit the previous ramp in first-use load order. ⚑ Since
#     `c5ccfcdfc` (palette light Stage A) a source opened over a palette light registry (Explore > Maps, the capture)
#     draws it by Shared palette light programs (`Bs6ScenePaletteLight`): per PIXEL, one document per mesh (b an Int32
#     Face stream, the mesh-frame corner / 256 a Float32 Vertex stream, no vertex added: a plane owns its vertices) and
#     per sprite, each OBJD's placement node named `WorldScenePlacementName` (OBJD element id, top byte 11, ordinal 0)
#     and keyed to its record (its listed lights R^T (P - O), per triangle up to five registered ordinals; the record
#     registers every face where GAME.EXE registers each frame only below 0x3F00, which draws the same: the program adds
#     nothing at 0x3F00); the texture's own HTBL as the row table (32 x 128 x555, column t >> 1); the line's HAZE.nnn by
#     view depth (fog = trunc(k (start - z)) + 0xF80, level (fog & 0xF80) >> 7, from
#     `BattlespireEnvironmentSettings.Haze`); x555 bit-replicated; texel 0 keyed on color-keyed textures (BHDR +8 bit 0
#     of the entry's image 0, Assumed: the span routines' BHDR on a several-image entry is not traced) and every flat
#     (owner call O4); under water (the uncorrected eye's BS6 y strictly below the line's water level, 10,000 without
#     water) A 6,144, HAZE.666, far 1,024, start 8; player light off (O3). Solid color planes and stems no BSI.BSA entry
#     matches are not programmed: they keep their read color, unhazed, in both states (GAME.EXE's fill writer reads the
#     haze tables). The lighting row's `centroidCheck` reads the drawn document (`Bs6SceneLighting.CheckPlane`: each
#     triangle's Face stream, its record ordinals and its interpolated Vertex stream, the point inside the plane's face
#     sphere) and requires the baked rule's L at every programmed triangle's centroid (L1 14,641 plane placements, 0
#     differ). ⚠ Approximate: lit faces per pixel where GAME.EXE samples every 8 pixels, and their rows and the flats'
#     use float32 round-to-nearest where GAME.EXE runs 24-bit toward zero (BattlespirePaletteLightRetailTests prints the
#     measured difference, its oracle's light positions BMT's round-to-nearest ones; no variant-8 or flat row is called
#     exact until it is reviewed); mesh haze per pixel at the true depth, exact at constant depth up to the rounding
#     measurement (Shared's trunc(k (start - z)) rounded to nearest against GAME.EXE's trunc(-(k / w - c0)) toward zero,
#     the same test prints the level differences; GAME.EXE: per pixel pair on sloped spans); a flat hazed once at its
#     depth. A line whose HAZE.nnn does not read, a mesh the route cannot sample, or a read that does not check keeps
#     the unlit per-(texture, row) variants (`BsiDisplayPalette.FromLightRampRow`; row 31 IS the HICL image byte for
#     byte; one document per (mesh, rows)) and its notes say why; a source opened alone (no registry) keeps them too. ⚠
#     Assumed: LITD BRIT/RADI at obj+0x15/+0x21, no flicker, all LITD lit in record order; solid planes per row are NOT
#     applied; a level with no LEVELS.TXT line (L4_OLD) stays unlit. Since `1ff9b2dd2` `scene convert` (default
#     `--light game`) reads a level lit by its own LEVELS.TXT line through the world view's variants (texel 0
#     transparent on color-keyed textures and flats, Nearest; no haze, under-water state or player light); a level no
#     line names (L4_OLD), or one with no single readable LEVELS.TXT beside it, exports unlit with a not-applied row
#     (docs/formats/classic-export-light-20261111.md). `--light none`, `classic level export`, the Assets pane and the
#     floor plan never read lit. Not yet checked in the GUI; against a v1 capture receipt the gate entry battlespire-l1
#     refuses with category `lighting` until a new baseline is accepted.
```

## Sounds and music

SPIRE.SND is an XnGine BSA of 370 numbered sounds, each a whole RIFF WAVE: 8-bit mono PCM at 8,114, 11,025 or
32,000 Hz (517.5 seconds in all; Steam and the 1997 CD ship the same file). Explore > Assets opens the bank as an
archive and plays each sound; selected inside an install it opens by itself, not the whole install
(`ExploreSourcePlanner`). The music is the CD's audio tracks 2 to 8. Steam holds them as `MUSIC\Track02.ogg` to
`Track08.ogg` beside `GAMEDATA`, which the install's tree lists, and names them as sound files in `Battlespire.ins`, the
sheet of its image `Battlespire.bin`; that image therefore opens with its 121 data files alone.
`ClassicSoundsRetailTests` (opt-in) compares the sounds with a Python reader.

## Notes that followed `classic mesh` in the command list

```text
#   Battlespire 3D.BSA / 3D.BS6 / loose .3D: -e is an ENTRY NAME (omit for a loose file). Those
#   meshes use a 10-BYTE plane header though they also say "v2.7": the layout follows the game,
#   not the tag. Textured through BSI.BSA since 2026-09-08 (a plane's dword at +2 is a base-40 BSI stem); the
#   stem takes GAME.EXE's first-match entry, see the mesh-texture lines under `classic level` below.
#   ⚑ OUTSIDE A RECOGNIZED INSTALL (`71ddc0a66`): Explore opened on a folder above the install, on a folder holding a
#     lone .3D or on a 3D.BSA or 3D.BS6 copied out, and `classic mesh info` and `classic mesh export` on a loose .3D.
#     Until then the preview pane and the gallery tile (ClassicMeshPreviewSource) chose the game from the session's
#     source alone and the CLI asked only the install around the file, so such a mesh was parsed with Daggerfall's
#     8-byte plane headers and the parse threw at plane 0 (the pane empty, the tile the failure marker, the CLI exit 1);
#     the model shell (`mesh info`, `mesh convert`, Model Tools) was already right through XnGineGameIdentity. Now a
#     record that is no numbered-archive record is measured first (XnGineContentFacts.Measure): one that does not walk
#     with 10-byte plane headers keeps the no-install route unchanged, with no container read and no install probe; one
#     that does asks XnGineGameIdentity with the node's container facts, the install ClassicModelInstall.Detect finds
#     around the node's own file and its content facts, and Battlespire is drawn by LoadBattlespire, textured from the
#     BSI.BSA of the install found around the file, else the one beside it, else the session's archive directory. The
#     CLI's ResolveLooseMeshLayout takes the same order. A record that walks both ways is decided by the install or the
#     container. Measured by an independent reader: 245 of 245 loose GAMEDATA meshes, 2,115 of 2,115 3D.BS6 entries and
#     2,395 of 2,400 3D.BSA entries walk only with 10-byte headers (5 walk neither way); ARCH3D 10,231 only with 8, 20
#     both, none only with 10; Redguard's 52 loose meshes only with 8. ⚠ A Battlespire mesh outside an install with no
#     BSI.BSA found is drawn with untextured named planes and no note says so. Tests:
#     ClassicMeshPreviewSourceOutsideInstallTests, ClassicMeshLooseLayoutCommandTests (default suite),
#     ClassicMeshPreviewSourceOutsideInstallRetailTests (opt-in: 245 of 245 retail loose meshes Battlespire by their
#     bytes alone, ANVIL.3D outside the install drawn with the positions the GAMEDATA session draws). Not yet looked at
#     in the app window.
```

## Notes that followed `classic level` in the command list

```text
classic level info <BS6.BSA|.BS6|dir> [-e NAME]  # Battlespire level census, or one level: its MESH
#   LIST (LFIL) plus the placements that index it (OBJD.IDFI + POSI/ANGS), lights, flats, bounds and
#   the authoring directory. Retail: 47 entries = 45 levels, 3,500 listed meshes, 7,428 placements
#   (7,426 resolving), 1,499 lights, 2,272 flats; ADR.TXT and the entry "C" are not levels.
classic level export <BS6.BSA|.BS6|dir> -e NAME -o <dir>  # Assemble one level into a single GLB,
#   each listed mesh placed at its POSI/ANGS (meshes resolve through 3D.BSA, 3D.BS6, then loose .3D).
#   POSI is in WORLD units (mesh native / 256), SECOND component vertical. ANGS is 2048-per-turn,
#   components = X/Y/Z, applied Y then X then Z, and GAME.EXE builds Rz(Z) Rx(X) Ry(-Y): Y NEGATED, X
#   and Z not (RE-27, 2026-10-06: sub_89004 0x89004; the ANGS words obj+1/+3/+5 sign-extended into it at
#   0x3D8B0..0x3D8F7; 7,426/7,426 placements emulated). ⛔ Recorded UNNEGATED until then: Ry(+Y) fails
#   exactly the 1,718 placements with Y % 1024 != 0, leaving 38 of 45 levels with no rigid map. Component
#   0 is the pitch that stands flat-authored geometry up (51% of flat-in-Y placements carry +/-90 deg,
#   72% of already-tall ones carry none); component 1 is the yaw (dominant on upright meshes 1,286 vs
#   657); component 2 the rare roll. ⛔ L8's 7volc ring fixes only the X SIGN (raw = 14/14 panels face
#   inward, negated = 8/14): all 14 panels carry ANGS (512, 0, 0), so it cannot see the Y sign, and
#   inward facing survives every isometry of the whole scene, so it cannot see chirality; the L8 extents
#   (18,432 x 5,410 x 16,898) are identical under both Y signs. The level exports as a proper image (the
#   half turn of `classic mesh export`); before 2026-10-06 it was the game's mirror image.
#   ⚑ FLATS ARE PLACED AND TEXTURED (2026-09-06): a drawn flat resolves its FILN sprite name through
#   BSI.BSA, which decodes. ⛔ They were recorded as blocked on the mesh-texture item; that was ASSUMED and
#   is refuted — a mesh carries an unnamed u16, a flat NAMES its sprite.
#   ⚠⚠ A raw regex scan for FILN over the file is WRONG (FILN occurs outside FLAT chunks too) and
#   reported a false 27/28 with a bogus `structs` miss; go through the PARSER.
#   ⚑⚑ MOST FLADS ARE MARKERS (GAME.EXE's BS6 loader, read + emulated + verified 2026-10-07; `Bs6FlatRules`):
#   FILN tests at 0x256A0..0x2596F (sub_870A9 = strnicmp, ASCII-folded, n chars: start 5, rstart 6, bstart 6,
#   restart 6, trigger 7, stuff 5, monster1 8, monster2 8, user 4, so `restarX` matches and `monster` does not)
#   make object type 0x22, which the dispatcher skips (0x3D780 -> 0x3D79F): 2,182 of the 2,272 retail FLADs.
#   Only 90 are drawn (the 15 character sprites' 28 + the 62 fires flmw00/flam00/flmw01; L8 17 of 112). Both
#   readers keep markers with their kind and never billboard them (`Bs6FlatAssembly.Markers`; S1 native row
#   `bmt.battlespire.bs6.markers`, for a viewer's map markers). ⛔ Until then all 2,272 drew.
#   ⚑ SIZE TRACED: a texel is s16 BHDR +22 / 256 world units on both axes (fild word at 0x8B747 off a verbatim
#   BHDR copy, the LAST BHDR binds, times the 1/256 double at 0xD9734 at 0x89DCA; ⛔ not 0xF5968): W*s by H*s.
#   256 on the fires, 66..125 on the characters. ⛔ The former STATED-ASSUMPTION 1 world unit per pixel drew the
#   characters 2 to 4 times too big. ⚠ SCAL is NOT the size: 0 on 2,262 of 2,272, and a FLAT adds a constant 0
#   (0x3DBBE; an object of type 9 adds 0.5, 0x3DB7A, no flat is one).
#   ⚠ GAME.EXE keys a FILN by its first 6 characters and loads the FIRST BSI.BSA match of `key*.BSI`, so monster1
#   loads MONSTER2.BSI (index 79, not 1,733): moot, both are markers, and every drawn FILN hits its own entry, so
#   the readers ask for FILN.BSI. BMT draws the default game state: with [0x16FFCE] set jaciel/faydra/deyanira
#   (and vatasha, in [0xDA43A] states 7/8) swap to CHILDJAC/CHILDFAY/CHILDDEY/VATCHILD.BSI and josian may hide;
#   recorded (S1 `stateNote`), not applied.
#   ⚑ CENTERED on POSI (RE-28 B1, 2026-10-07, read + emulated + verified: a FLAT is submitted with flags 1
#   at 0x3DBC0, which select the centered handler sub_8B840; retail: the fire sprites stand on the fire
#   pits, torches and fireplaces below them for 55 of 62 placements centered, 0 of 62 on their base).
#   ⛔ Built Y-DOWN on its BASE (y in [-h, 0]) until then. Double-sided; u runs along the camera's right,
#   v down, and no FLAT is ever mirrored (RE-28). The cut-2 `scene` reader declares the engine's
#   camera-plane billboard locked about +Y (all flats parallel, never aimed at the camera position).
#   ⚑ WORLD-VIEW WALK (B7a, 2026-10-10; docs/formats/battlespire-game-exe-walk-20261010.md section 6): the 3D view opens at
#   LoadMap's marker (the first 'start' FLAD unless a STRU record of kind 0x65 holding 0 or 666 names another, L5 -> its user
#   marker IDNB 635; `Bs6StartMarker`), the feet dropped onto the TOPMOST placed triangle from 64 above to 1,024 below it
#   (two-sided, above y 10,000, truncated toward zero; `BattlespireStartDrop`, over the floor plan's inspection read), the eye
#   72 above; `BattlespireWalkMotion` = GAME.EXE's motion and a WalkBody (eye 72, step 29, radius 16, 90 above the feet) at
#   unit scale 256, no document collision. ⚠ BMT truncates the EXACT height; GAME.EXE's float32 chop lands one unit toward zero
#   on 255 of 707 start-like FLADs (L2 56 vs the game's 55, L8 79 vs 80): pin BMT's own figures, the game's within one.
#   ⚑ FRAME CLEAR, SKY SHEET AND WATER READ (docs/formats/classic-frame-clears-20261022.md section 1;
#   docs/formats/battlespire-game-exe-sky-water-20261027.md): GAME.EXE fills every span no polygon covers with an x555
#   word (sub_6ee1c, sub_6f8a4): 0x3DEF (123, 123, 123) when the LEVELS.TXT line's haze is 444 (0x26385), else 0x0421
#   (8, 8, 8); under water 0x109A (33, 33, 214) with HAZE.666, far 1024, start 8 (sub_1109a: water level < eye y,
#   strictly); bit replication Assumed (<< 3 gives 120). The sky sheet (column 5 not 'x': lines 2, 3, 5, 6, 7) is a
#   world plane 400 (line 2) or 600 above the FEET (328 / 528 above the eye), drawn first in full rows over its clipped
#   quad (+-50 x far about the world origin), its texture anchored to the EYE: u = 0.25 (Qx + Qz) + o, v = 0.25 (Qz -
#   Qx) + o, o = the low 16 bits of bits(float32(-S/2 + s)) / 256, s = ((clock mod 100000) / d) mod trunc S, d = 150
#   after a load and 100 after the interface closes; HTBL row 31; hazed one level a row. The water (column 4 'Y', not
#   lines 1, 2, 7) lies at the main BS6's WATR (303 / 0 / 91 / 354 on lines 3 to 6), WATER2 frame (clock / 142) mod 8,
#   tints what lies FARTHER than the surface through WATER.001 (level texel / 2; R and G nearly cleared), then hazes it
#   at its own depth. ⛔ A zone is a DOOR STATE ([0x16C1AC], sub_4d153), not the inside of a zone object. BMT: lines 2
#   to 7 declare BattlespireEnvironmentBackground (per pixel at the view's resolution; the 20 Hz clock and the
#   interface-closed sky state Assumed; an element whose file is missing or malformed is declined with its reason, the
#   Inspection names it); every other line keeps BattlespireWorldSceneBuilder.FrameClear of the light's line (DMKK's
#   entry 444, its night line 555: owner to confirm; a level no line names 0x0421). The Inspection lists a level's door
#   zone records (Bs6ZoneRecord) and, for a sub-level, the reached levels' records that name it (INTOMB: L5's, not the
#   sub-level CATCOM's). Since `c5ccfcdfc` the world view hazes the geometry and lights it under water (the world-view
#   light paragraph under `sprite render`); not drawn: the water's tint of the geometry behind it, the zone state. ⚠ At
#   yaw 0 the center ray has u = v, so only a yawed pin sees a mirrored map
#   (BattlespireEnvironmentRetailTests).
#   ⚑⚑ MESH TEXTURES (GAME.EXE read + emulated + independently verified 2026-10-09; `BattlespireBsiLookup`,
#   `BattlespireTextureResolver`; TestOutput/game-exe-mesh-textures-re-20261009 and its -verify sibling): a plane's
#   DWORD at +2 (not a u16) is a base-40 BSI stem (`BattlespireTextureName`), and the stem takes the FIRST BSI.BSA
#   entry in DIRECTORY order whose upper-cased name starts with it and has ".BSI" after it (sub_73FC8 appends "*.BSI"
#   at 0x740A3; sub_2E199 walks the 18-byte records in order; sub_2E30C matches without backtracking).
#   ⛔ NOT STEM.BSI: the exact rule agrees with the game on 694 of 701 retail name keys. strut0 -> STRUT01, presto ->
#   PRESTO2, keyhol -> KEYHOLE3 and wwheel -> WWHEEL2 found nothing; an earlier longer name shadows gold -> GOLD00,
#   kepent -> KEPENT2 and post -> POST00. 693 keys resolve (686 exact, 7 prefix) to 691 entries; the 8 hand keys of
#   EPUNCH.3D match nothing (HAND.BSI is shorter) and draw SOLID 0xFFFE (0x73E0A), white. Solid keys (high word
#   0xFFFF, and 0xFFF0 in the hi-color mode retail runs) draw x555(low >> 1) with red high: the live fill writer
#   0x8C094, verified, so BMT's >> 1 and channel order were right. The model and scene documents ask their companion
#   source for the pattern itself (`ClassicModelCompanions` answers it); a prefix match and an unresolved stem raise
#   diagnostics and a `bsiLookup` material row. UVs (u0 absolute, deltas, /16), image and frame needed no change.
#   Battlespire SAVEn (install root, beside GAMEDATA): SAVETREE.DAT + SAVEVARS.DAT + SAVENAME.DAT +
#     IMAGE.RAW, ALL LITTLE-ENDIAN, read by `Core/Formats/Battlespire/BattlespireSave*`. SAVETREE is a
#     u32 0x00000100 then records back to back — u32 length (excluding itself), u8 type, a 65-byte
#     common header (u16 pitch/yaw/roll, f32 X/Y-up/Z, u16 flags, u32 FileID, u32 RecordID, u32
#     ParentID at +61), then a fixed body. 373,887 B = 557 records ending at 373,700 + a 187-byte
#     trailer. ⚠⚠ WALK BY THE LENGTH WORD, NEVER BY THE TYPE: the last record has type byte 0 and is
#     a 184-byte spell tombstone, so a type-sized walk desyncs there; the walk ends at the first ZERO
#     length word and the trailer (zeros but for 0x02 at rel 10/27/97/104/160) is UNDECODED.
#     ⚑ Positions are RAW BS6 units, NOT the /256 world units Bs6File callers use (-1122.0 vs POSI
#     -1122, 125/130). Object RecordID == OBJD.IDNB (130/131) and FileID == IDFI (130/130).
#   ⚠⚠ Header offsets are counted from the LENGTH WORD, not the type byte — measuring +37/+45 from
#     the type byte yields a different, meaningless population (300+ non-zero, max 0xFFFFFFFF).
#     Correctly read, +37 is non-zero on 8 of 557 (max 2,000,001,074) and +45 on 3 (max 8,707,024),
#     both overshooting the 1,169,900 clock, so NEITHER is a clock value. ⛔ 8,707,024 is +45's
#     maximum ALONE; it was quoted as the pair's for two rounds.
#   ⚠⚠ A Player body and a Monster body are NOT interchangeable at the tail: `+803` (SAVEVARID =
#     StaticEnemy ordinal + 1, 0 = none) is a MONSTER field — 97/97 monsters hold 0..56, the player
#     holds 0xED07ED00. `BattlespireSaveCharacter` takes a `BattlespireSaveCharacterKind`.
#   ⚠ ParentID does NOT all resolve, and "resolves to a record" is a WEAK test (Objects with IDNB 0
#     and 1 exist, so the sentinels resolve by accident). Taxonomy over 557: 1 = on the map 262,
#     another record 258, player 0xC350 9, 0 on THREE (Player, Options AND one Item), DANGLING 25 —
#     20 Monsters at 0x12715 (a DYNAMIC id no record carries) and 5 Items at BS6 ids. 532/557.
#   ⚠ Item names take THREE forms against UESP's ItemList, 275 + 31 + 17 = 323: equal outright,
#     the SINGULAR of a plural entry (Greave/Greaves, Gauntlet/Gauntlets, Pauldron/Pauldrons,
#     Boot/Boots — 31 records), or id 19 Clothes named by BSI sub-type. ⚑ ITEM ids resolve through
#     that list; `BattlespireItemTable` is the ENCHANTMENT oracle (TXT.BSA, 105/105 by id AND name).
#   ⚠⚠ SAVEVARS' 534-word region at 2,355 is NOT 534 log timestamps — the non-zero words are exactly
#     indices 0-4 (1,166,615 / 1,146,280 / 1,146,280 / 1,117,955 / 1,120,830) and a quartet at 16-19
#     (1,169,900 / 127 / 127 / 0x271000; 2,560,000 is PAST the clock). ⛔ The five are UNORDERED
#     (index 3 < index 4) — "descending, newest first" is refuted by its own numbers. The reader
#     takes the leading non-zero run BOUNDED AT 16 SLOTS: unbounded, the run reaches the quartet on
#     any save whose slots 5..15 are written, and this fixture's zeros there are the ONLY thing that
#     stops it — a guarantee that holds by data is not a guarantee. ⚠ The bound is a CHOICE, the
#     boundary is OPEN, and `LogTimestampWords` hands back all 534 raw.
#     ⚑ What discriminates the SAVEVARS block layout is NOT the tiling (fixed sizes tile for any
#     partition summing to 34,805) but each count word equalling its block's populated slots —
#     21/56/7/0/3/26, 6/6 — plus the ids resolving in the tree and the level BS6.
#   ⛔⚠⚠ SAVEVARS opens with the player body and bytes 0..790 match byte for byte, but that does NOT
#     settle UESP's 787 against 791: body bytes 743..790 are ZERO and SAVEVARS 791..1050 is a zero
#     gap, so any copy length in 743..1,051 is identical here. OPEN, not refuted.
#   ⚑ IMAGE.RAW is 80x50 LE u16 x555 (R bits 10-14) — the VESA 15-bit mode PATCH.TXT names. ⛔ Do NOT
#     reuse BsiFile's HICL expansion (>>11, >>6, >>1): pixel 0x10A4 reads (4,5,4) under x555 and
#     (2,2,18) under HICL; bit 0 is set on 1,804/4,000 pixels and bit 15 on none. RGB565 is refuted
#     by channel correlation (0.06/0.25 vs 0.88/0.89). ⚠⚠ Correlation is SYMMETRIC and cannot
#     separate RGB from BGR, and ⛔ the HUD strip CANNOT either — counted, rows 44..49 are B>R on
#     52/37/41/39/51/53 vs R>B on 6/23/22/27/16/12, and a BGR render makes the HUD BEZELS brass, so
#     "the HUD is brass" selects BGR. What settles it is the SCENE: ΣR 21,750 vs ΣB 14,522, R>B on
#     2,913 pixels vs 273, floor row 35 R>B 76/80 and B>R 0, and the brightest pixel (75,3) =
#     (31,31,14), a warm lamp BGR turns cyan over a floor it turns blue.
#   `save report` writes IMAGE.RAW as screenshot.png, each 5-bit part shown as (c << 3) | (c >> 2) (2026-12-17).
#   ⛔ Daggerfall Unity's SaveTree framing is REFUTED for Battlespire: this file's version word is
#     0x100 where DFU demands 0x126, and read DFU's way the first "record" at 0x13 has length 0, so
#     a length-driven walk dies on its own first record. Only the record ENVELOPE and most type
#     codes are shared XnGine lineage. ⚠ "and the next a length of 655,556,608" was an invented
#     illustration — that dword lives at offset 35 and follows from no step the framing takes.
```

## Notes that followed `classic map` in the command list

```text
#   Battlespire (pass the install root or GAMEDATA) synthesizes BMSH (2,640 meshes: 3D.BSA minus
#   its 5 non-mesh strays, plus 245 loose .3D), BTXT (254 TXT.BSA entries) and BLVL (45 BS6 levels:
#   mesh list/placement/light/flat counts, bounds, most-placed meshes) — 2,939 records.
#   Since BS-RECORD-VIEWS also BIMG, one per BSI.BSA entry that holds an image (2,591 of the 2,599
#   entries, 2,621 images): 5,530 records on Steam, 5,285 on the 1997 CD (2,395 BMSH: the CD ships no
#   loose .3D); a level stores its whole mesh list, not the ten most placed.
```

## Record views and links (BS-RECORD-VIEWS, 2026-11-30)

Explore > Data > Records shows a Battlespire record through BattlespireRecordViews (Core/Formats/Classic), reached
through ClassicRecordViews like Arena's and Daggerfall's views (commands-general.md, the record panel paragraph):
labeled rows, every record it names linked, the form ID, editor ID and signature in Advanced, and no stored field left
under "Fields". The words are ours (ClassicRecord_* resources); a talk or item table's own header words are shown as
stored.

- Categories (BS-RECORDS-POLISH, BattlespireRecordCategories, look 114 ticket B1): the record tree and `stats` place
  BTXT under Quests & Dialogue ("Texts"), BLVL and BMSH under World Objects ("Levels", "Meshes"; `stats`: World) and
  BIMG under Graphics ("Images"; `stats`: Graphics & Audio), as Daggerfall's table places its text and meshes; before,
  all four stood under "Other Records" by signature. A text record's name (BattlespireRecordSource.NameOf, tickets B3
  and N5): a talk table's is the title GAME.EXE draws, its Title row's text (72 of 76: SR3T "Seducer Oathkin"); the 4
  that draw none (GH2T, GH3T, TA1T, TF1T) and every other text take their first line's cells joined by "; " ("Random
  Talk Tables; file SM1M.xls"), an item table's two first cells as a key and its value ("Name: " and the first item's
  name), never a stored tab. 167 of 254 names change from 33682e8a3's: the 76 talk tables, 81 talkcheck files, the 4
  item tables, MAGIC, STUFF, SIGILS and 3 developer logs (the package's measure/m4_titles.py and m6_fixpass.py); the
  game draws no title for any but the talk tables.
- Links are form IDs the source stores (BattlespireRecordSource.LinkTargets: every `...Image` and `...Record` field
  holding a uint), never names the view looks up; a target the load lacks stays text. ClassicRecordLinks.UsersOf lists
  each target's users (an image's meshes and levels, a mesh's levels).
- BIMG, domain 0x23, one per BSI.BSA entry that reads as at least one image (BsiFile.ReadHeaders; nothing decoded),
  numbered by its position: 2,599 entries, 2,591 records, 2,621 images; ADR.TXT, TMP.LST, CEL, SMP_BAK.BAT, CW.ERR,
  ARCH3.EXE, CHECK.TXT and BIP.BSI (8 bytes, no DATA) are none. The view: the file size, said to be the whole .BSI file
  as BSI.BSA unpacks it, headers and palettes included (577 entries are LZSS, so not the stored size; FIRE10's 22,054
  bytes hold IFHD, BHDR, HICL 256, HTBL 8,192, CMAP 768 and a 12,712-byte DATA for 12 frames of 32 x 64 at compression
  word 6: no count of pixels), image size, frames, the frame period (BHDR +0x10) only when the image has more than one
  frame, the draw scale (BHDR +22, Advanced), several images as a list under the same period rule (SPMENU 11, SPMENU00
  10, RACEPICK 7, PANEL 6, all 34 stills; the package's tools/bs_fixpass.py), and its users. Reading BSI.BSA extracts
  every entry once per records load, 103,691,614 bytes once decoded (the largest, RACEPICK.BSI, is 463,184); each entry
  is bounded at 16 MiB. The load time was not measured.
- BMSH textures: each plane key in first-use order with its plane count. A named key's stem takes the BSI.BSA entry
  GAME.EXE's findfirst takes (BattlespireBsiLookup, the mesh-texture paragraph above): retail Steam 8,573 texture rows
  over 2,640 meshes, 8,445 exact, 16 by a longer name (gold, kepent, keyhol, post, presto, strut0, wwheel), 8 matched by
  no entry (EPUNCH's hand keys, shown "so it draws white"), 104 solid planes (shown as the x555 channels of
  low >> 1, each 0 to 31: the game's values, not BMT's bit-replicated 8-bit widening); the CD 7,990 rows: 7,875, 15,
  8, 92. 693 distinct stems over BMSH, 685 resolving to 684 entries (post and post00 both take POST00.BSI, by the
  package review's recount).
- BLVL mesh list: each LFIL name with its placements, resolved as the level readers draw it (3D.BSA, then 3D.BS6, then a
  loose .3D; BattlespireLevelContext). Retail: all 3,456 resolving names are 3D.BSA entries that parse, so every placed
  retail mesh links its BMSH (ANVIL.3D in 3D.BSA, never the loose copy); 44 names (161 placements) resolve nowhere on
  Steam, 46 (163) on the CD. Steam's DMSC and BACKUP drop scgrate from their lists while an OBJD still indexes it, the 2
  placements outside a list; the CD lists it (in no source).
- BLVL LEVELS.TXT: each line naming the level (DMKK lines 12 and 13), its code, name, far, flags, the sky sheet linked
  to its BIMG by the six-character key (sky1, l2sky, l5sky, l6sky), haze, ambient, the water plane and the line as
  stored. Columns 8 to 11 are items too (BS-RECORDS-POLISH, ticket B6): column 10 as "Collision cell size" (the walk
  doc's section 5: sub_3de15's cells), 8, 9 and 11 by number ("Column 8" nodes.l1, a GAMEDATA file); sub_69311 stores 9
  to 11 at record +0x34/+0x38/+0x3C; what reads 8, 9 and 11 is not traced. The water is on, at the level's WATR, when
  BattlespireWaterPlane.IsOn holds for the line and the WATR is not 10,000 (BattlespireWaterPlane.Level's rule): on
  retail, lines 3 to 6 (l2 at 303, l4 at 0, l5 at 91, l6 at 354); every other line is off, and no retail level holds
  10,000 (the package's tools/bs_fixpass.py). The CD's LEVELS.TXT is Steam's lines 1 to 14, the same text; Steam adds 15
  to 17 for the loose DMOG, DMKA and DMZR, which are no BLVL. 32 of 45 levels have no line.
- BLVL start (Bs6StartMarker): 34 levels have one. L5's is the user marker IDNB 635, chosen by a STRU record of kind
  0x65 holding 0; L8OLD, FIXIT and L6 hold such a record too, naming their first start marker, which the view then names
  as the record's choice; the other 30 take their first start marker. 11 have none: DMNN, DMKK, DMSC, L9, L10, L11,
  BACKUP, JULIAN, INSHIP, L4NEW and L12. Since BS-RECORDS-POLISH a flat is named by its IDNB as "flat 561" in the start
  marker, the drawn flats, the markers and the talkers, and an OBJD as "object 450" in the talk flags (ticket B5: no
  "IDNB", FLAD or OBJD in a value). The Flats section's note says what a marker is and what start, restart, rstart and
  bstart do (the walk doc's section 1: multiplayer spawns at restart, rstart/bstart on team levels); the other kinds'
  effects are not read.
- BLVL flats by Bs6FlatRules: 90 drawn, each linked to the BIMG of its FILN's six-character key, first match (all 90 are
  their own FILN.BSI on retail, the name the drawing readers ask for); 2,182 markers by kind.
- BLVL radius and bounds (BS-RECORDS-POLISH m1_bounds.py and m6_fixpass.py, ticket B7): GNRL's RADI is one little-endian
  i32, the half-diagonal of GNRL's BBOX (two corners of three i32) within 1 on all 43 levels that store the three, and
  CENT the box's midpoint, truncated; JULIAN and 1ROOM store none. L1's 393233 (11 00 06 00) is not two 16-bit numbers.
  The box is the level's as stored (who computed it is not read) and bounds the placements neither way: on all 43 levels
  one face lies more than 10,000 units past every OBJD, LITD and FLAD position (L1's y to -784814 around placements
  within y -1549 to 2772; DMNN's x from -395,460 to 304,706 around placements within -3,290 to 3,196), and on 15 some
  OBJDs lie outside it (L1's 24 by up to 1,314, L4NEW's by 3,426, L8's by 3,415); no FLAD or LITD lies outside any box,
  and many faces equal a FLAD or LITD extreme, none an OBJD's. The view shows both as stored and says the radius is half
  the box's diagonal only where the level's own numbers hold that. Whether GAME.EXE reads RADI, BBOX or CENT is not
  read.
- BTXT talk tables, read as GAME.EXE reads them since BS-TALK-VIEW (docs/formats/battlespire-game-exe-talk-20261201.md,
  two reads of GAME.EXE and a third model): a talk table (`XXnT.TXT`, 76) by the game's fixed column numbers (1 Saycode
  to 10 SET1; the header, column 0, SET2 and SET3 are never read, so GH2T's and TF1T's Saycodes in column 0 read as NPC
  text), 1,500 rows from 1,520 lines (20 lines continue a cell holding a line break, folded into their row: WR1T 5, KA1T
  5, VM1T 3, SK2T 3, SK3T 3, ZN1T 1), each row with what a click reads where it differs from its own cells (10 rows run
  another line's action, 4 set another line's first word: DN1T's ten-tab rows; ZZ1T's ZZ1B1A, whose SET1 lies past the
  end of the file, says the game reads it and its action from past the loaded buffer), said since BS-RECORDS-POLISH as
  what a click runs or sets ("a click sets a flag named DN1A9B, read from line 22 past this row's empty SET1 cell";
  tickets N1, N2; since BS-RECORDS-PLAIN a click whose action no verb takes, WR1A2D's "TRUE" from line 17 and 4 more,
  says only "a click runs no action"), a row over several lines its "Lines" in place of "Line" (WR1A2D's "11 to 16"),
  SET1's further names never set, and the levels and talkcheck files that open it. Since BS-RECORDS-PLAIN (look 129
  triage D3) a row record is named by the code and line under its header's own words, case ignored (Saycode else
  Replycode, NPC SAY else PC REPLY; the game's number where the header lacks the word, as SA1T's column 3): 73 headers
  name them at the game's numbers, GH2T and TF1T one column left, so GH2T's GH1A11 is no longer named "Death is the
  Mother of Beauty." with its replies "TRUE" (22 editor IDs change; 17 placeholder IDs become 4); a line in double
  brackets is named by the status message the game shows (124 rows, the game's rule giving the same text for each; 123
  names held "[[" before), one opening with one bracket as stored, a line break as " / " (3 names). A talkcheck file
  (`XXnB/M/F.TXT`, 84) shows its starts in the game's order with their outcomes (conversation, a status message quoted
  as the game shows it with "(no conversation)", missing code), a talkcheck line no flag can make true said to never
  pass ("Condition never passes"; the talk doc's 7.2: 8 lines, all bare names the game skips, SK1M's SKNoTalk first;
  ticket N3; the skipped word is not named, as the start already shows it), and a range row that shares a number with
  an earlier row saying where it goes (SK1M's and SK1F's 63-76: "63 goes to 51-63", the first row that holds it; ticket
  N7), linked to its table, ZN1M and ZN1F never read (ZN1B is later in the directory). A BLVL
  lists its talkers (478 STRU 0x6C records over the levels, 471 linked to a table) and the objects that set talk flags
  (7 STRU 0x77). The model (BattlespireTalkText, ...Check, ...Action, ...Step, ...Conversation, ...Install) carries
  every defect the reads found as data: the reply group by code characters 3 and 4 (counted from 0: the fourth and
  fifth, A1 for SK1A11), the walk cut by a line break, five steps whose drawing never ends (one, MA6B61, reachable in
  play), the action read from the SET1 cell's line, a verb swallowed after a one-word argument
  (`Teleport_0 AND Summon VM_2`), VM3B's 11-20 dead end, bare-word CHECKs, SkelServe 0. Item tables: each item its
  stored keys (ID#, Item, Spell, App, Adv, Uses, Level). Text is read as Windows-1252 since BS-RECORD-VIEWS
  (EsmStringUtils.DecodeGameText; Latin-1 before): the only bytes from 0x80 in the 34 .TXT entries that hold any are its
  punctuation and one letter (0x85 110 times, 0x92 28, 0x93 62, 0x94 62, 0x96 18, 0xE9 4), which Latin-1 showed as C1
  control characters; a talk table shows 0x92 as the quote GAME.EXE's loader makes of it. The archive also holds
  TALKCHK.EXE (43,906 bytes), by its name a talk-table checker, not opened.
- Form IDs across builds (the package's tools/bs_dirs.py): 3D.BSA, 3D.BS6, BSI.BSA and TXT.BSA are byte-identical on
  Steam and the CD, and BS6.BSA lists the same 47 names at the same positions (DMSC and BACKUP differ in content), so
  every BMSH of 3D.BSA, every BTXT, BLVL and BIMG keeps its form ID across the two; only Steam's 245 loose meshes
  (0x20000960 on) are Steam's alone. The CD's GameData is spelled so, with a lower-case bsi.bsa: the source finds every
  file through HostPath, so a case-sensitive host reads it too.
- Explore > Data > Dialogue (BS-TALK-VIEW-2, BattlespireDialogueView over BattlespireTalkInstall): one quest node per
  conversation (75 on Steam: one per prefix with files, two where a prefix's M and F talkcheck files differ), named by
  its table's title and prefix, with the player's sex where the M and F files differ ("Scamp Oathkin (SK1, male
  player)" and "... (SK1, female player)"; a prefix whose B file serves both sexes, such as ZN1, takes the prefix
  alone), browse word "Talker". Its topics: the start list first (every
  start in the game's order, each row the line it opens, its condition in short words, a status message or a code no
  line holds as a note: VM3B's 11-20 row), then each step in walk order, its NPC line its one row. One reply topic per
  reply line, the button of every step offering it: its GoTo's step (that step's own rows), an end row ("Conversation
  is done", the game's words), or one row per random entry. Up front only what changes play: a reply the game always
  offers draws no words; "When: Mad is set", "Never shown (the game reads no flag in "PCFemale")", "ends the
  conversation". A flag nothing writes (the 11 of the talk read's 7.3) reads 0, as SkelServe does: a condition that
  needs one is never true ("Never shown (nothing sets Journal)" on CV1A2C and CV1A2D), and one it cannot decide drops
  out of the short words. Details hold the rest: each CHECK as stored and read, each flag's writers and the local rule,
  SET1 as a click reads it, the action verb by verb with its effect and the rest of a cell whose chain stopped ("Never
  run": SUMMON in `Teleport_0 AND Summon VM_2`), the GoTo, SET2 and SET3 never read, a step's voice and the replies the
  table's rows hold that the game never offers there (SK2A11 loses SK2A1E to SK2A1J; a reply row with no Replycode,
  as after SK1A2D), the table and talkcheck file linked to their BTXT records. A step whose drawing never ends (MA6B61)
  says so in its note. The panes read it through the classic seam they share with Fallout and Fallout 2
  (ClassicDialogueLine, ClassicDialogueTopic, IClassicDialogueView), no Battlespire arm of their own. `dialogue tree`
  and `dialogue stats` read a Battlespire install or its GAMEDATA folder in the same words (`-q SK1` one talker); a
  cell's stored line end is kept, as classic text keeps one, its text after it on the next line two spaces further in.
- The talker in the speaker box (BS-DIALOGUE-SPRITE, BattlespireDialogueSpeaker): GAME.EXE's talk screen draws no
  BSI, face or model, but one whole 640 x 480 frame of an FLC.BSA clip every pass (sub_117d1), `XXTALK0n.FLC` and
  `XXWAIT0n.FLC` by a two-letter code: a monster's kind (a `monster1` or `monster2` FLAD's first STRU 0x6A dword minus
  1, 0 SK to 15 DL), any other talker's prefix letters (`ch1` finds CHTALK00.FLC). A selected row loads its step's
  voice, `<code>.WAV` of WAVES.BSA (the CD's `batspire\WAVES.BSA`, else `BATSPIRE\WAVES.BSA` inside Steam's
  `Battlespire.bin`, whose raw sectors make it extracted whole: about 104 MB held while the view is open), and the
  conversation's clips cut to the talker (x 0..319, y 96..383, the owner's crop) in the game's colors (each channel
  shifted right 3, then widened, ours) and frame delays. The schedule is the game's no-sound rule (the owner's choice;
  with a sound card the game picks wait clips while the voice plays): talk 00 first, its frame 1 one delay late (BMT
  shows it in that delay too), each clip N + 1 images (the loop-back image is frame 1), then at each clip's end a talk
  clip while under 4,000 ms from the voice's start, else a wait clip, by a draw seeded with the step code (ours: the
  game's rand() is one stream the whole game shares). A conversation plays the code most of its placed talkers use
  (ours); its rows' Details list every code ("Talk animation"). A row with no voice (narration, jm1a11, VM3A22's
  missing line, an end) shows frame 1 and names its voice "none" (with the reason for narration and jm1a11, bare for
  VM3A22 and an end); a talker with no complete clip set shows no picture, its voice still given. Tests:
  BattlespireTalkAnimationTests, BattlespireTalkClipTests, BattlespireTalkScheduleTests, BattlespireVoiceArchiveTests,
  BattlespireDialogueSpeakerTests (default suite), BattlespireTalkScreenRetailTests (opt-in, both builds). Not yet
  looked at in the app window.
- Not done: a BTXT record's "Open in the Dialogue tab" link and the levels' BLVL links from a talker's node, links from
  a record to Explore > Assets or Maps, 3D.BS6's 2,115 meshes as records (no retail level resolves a name there), the
  loose levels DMKA, DMOG and DMZR as records. Tests: BattlespireRecordViewsTests,
  BattlespireTalkTableTests, BattlespireTalkReaderTests, BattlespireTalkConversationTests, BattlespireDialogueViewTests
  and BattlespireDialogueRouteTests (default suite), BattlespireRecordViewsRetailTests, BattlespireTalkRetailTests and
  BattlespireDialogueViewRetailTests (opt-in). Not yet looked at in the app window.
- Talk (who talks, which files, starts, steps, CHECK, SET, actions, GoTo, flags, voice, animation), read in GAME.EXE:
  docs/formats/battlespire-game-exe-talk-20261201.md.
