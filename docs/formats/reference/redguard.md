# Redguard

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
A line starting with `#` was a comment in the command list there; each heading says where its
block sat. New notes for this area go here, not into CLAUDE.md.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## Notes that followed `sprite info` in the command list

```text
#   Redguard fxart\TEXBSI.###: the 3dfx texture sets (Disc 1 only — extract DATA1.CAB first).
#     Images run to a nine-NUL terminator; each is a 9-byte name + LE u32 body + BE-length
#     subrecords BSIF/BHDR/DATA/"END " (a still, DATA == width*height) or IFHD/BHDR/CMAP/DATA/"END "
#     (animated: DATA opens with height*frameCount LE u32 ROW offsets, so frames share rows).
#     415 files, 5,602 images, 55 animated; only those 56 carry a palette (6-bit VGA CMAP).
#   Redguard .GXA: menus/HUD/location art. IFF chunks (BE lengths) BMHD/BPAL/BBMP + "END "; BMHD
#     carries a LE u16 frame count, BPAL is a 6-bit VGA palette, BBMP is N frames of an 18-byte
#     header (form, width, height) + raw 8-bit pixels. 60 of 65 retail files decode (320 frames);
#     the other 5 use a compressed frame form flagged at header +10 and are reported, not guessed.
#     Two files (GXICONS, gui) write BBMP's length as the ABSOLUTE offset of "END " — accepted exactly.
```

## Notes that followed `classic text` in the command list

```text
#   Redguard (pass the install root or ENGLISH.RTX): every line of dialogue/examine/menu text keyed
#   by the 4-char tag the scripts use (4,866 records, 3,933 voiced); -f matches tag or text. An install root
#   prints the database its SYSTEM.INI's [system] rtx_filename names (ENGLISH.RTX when none): the 1998 demo's
#   ENGDEMO.RTX, 4,866 records, 172 voiced (see "The 1998 demo" below).
```

## Notes that followed `audio info` in the command list

```text
#   Redguard ENGLISH.RTX: -e is a 4-CHAR TAG (e.g. zbza), --all writes every voiced line as
#   rtx_NNNN_tag.wav (tag punctuation replaced). Same 27-byte PCM header as MAIN.SFX per line.
#   Since `48663d2fb` the GUI plays the same bytes from a voiced RTXT record in Explore > Data > Records, below its
#   fields under the heading Voice line, with the status "<database>, line <tag>: <rate> Hz, <bits>-bit mono, <seconds>
#   s" (a refusal is stated by name): RedguardVoiceSource reads the line from the database SYSTEM.INI names in the
#   source, through RedguardRtxFile.ReadLine, ONE record by its tag through the index (the trailer, the index, that
#   record's head and its samples, the head checked as Open checks every head), and wraps it as mono PCM WAV, the CLI's
#   bytes. Open reads the head of all 4,866 records over 184,687,877 bytes, too much for every selection, and still
#   proves the tiling for the records and the CLI. The index runs in REVERSE file order (zbza, the last record, is slot
#   0); a tag held twice resolves to the copy first in FILE order (ours; no shipped database repeats a tag, and how
#   RG.EXE resolves one is unread). Measured on the Steam ENGLISH.RTX: 3,933 voiced records and 933 text only; 3,896
#   8-bit 11,025 Hz, 5 8-bit 22,050 Hz and 32 16-bit 22,050 Hz (the format dword at +0 is 1 on exactly the 32 16-bit
#   lines); zbza 11,025 Hz 8-bit for 3.367 s, #bon 22,050 Hz 16-bit. The demo's ENGDEMO.RTX holds 172 voiced lines, all
#   8-bit 11,025 Hz, which play from their records since the demo is detected as an install. Before, MusicRecordControl
#   asked only AssetMusicSource.SongNameOf (a Daggerfall DMUS record alone) and hid itself on an RTXT record, so `audio
#   decode <ENGLISH.RTX> -e <tag>` was the only player. Tests: RedguardVoiceSourceTests (default suite) and the opt-in
#   RedguardVoiceSourceRetailTests (zbza and #bon by SHA-256, ReadLine against the tiling read on all 4,866 records, the
#   demo's 3a0h from ENGDEMO.RTX). Not yet looked at or heard in the app window.
#   Redguard sound/MAIN.SFX: -e is a 0-BASED INDEX (the bank stores no names), --all writes every
#   sound as sfx_NNN.wav. Same IFF house style as ROB/GXA (BE chunk lengths, "END " terminator):
#   FXHD = 32-char banner + LE u32 count (118), FXDT = records of a 27-byte header (rate at +8,
#   length at the UNALIGNED +22, depth flag at +4) + samples. Mono; depth is PER RECORD — 105 are
#   16-bit SIGNED (unlike every other DOS game here), 13 are 8-bit unsigned — at 11,025 or 22,050 Hz.
#   The bank also opens as an archive (RedguardSfxBackend: Explore > Assets, `archive list` and `extract`): its sounds
#   under those names, each handed over as a WAV of its own rate and depth. Steam, the 1998 disc and the demo ship the
#   same file.
#   Redguard's MUSIC is six Redbook tracks of the Play disc (Disc 2), 994 seconds. Steam ships that disc as
#   REDGUARD.bin beside the cue sheet REDGUARD.ins: one file whose seven tracks begin at the sheet's INDEX 01 times.
#   Opening either lists the 14 data files and audio/track02.wav to track07.wav (archives-and-disc-images.md). Compared
#   with the redump image: tracks 3 to 7 are equally long, the redump's track 2 is longer by its two-second pregap, and
#   Steam's samples lie 1,140 stereo samples away from the redump's.
```

## Notes that followed `classic mesh` in the command list

```text
#   Redguard .ROB: -e is a SEGMENT NAME (with or without the .3D the archive views append). A ROB
#   is one location's objects — 41 retail archives, 5,870 segments (1,203 empty placeholders),
#   4,667 uncompressed .3D meshes. Read with Redguard's 8-byte plane header.

#   Redguard .3DC (147 loose files): an ANIMATED mesh — same 64-byte header and plane list as a .3D,
#     but the geometry is a STACK OF POSES named by a frame table, so it is routed BEFORE the .3D
#     path. ⚠ A .3DC parses as a .3D with no error and returns the WRONG points: the header's
#     +48/+52/+24 offsets are frame 1's, not the mesh's. Header +20 gives the frame block (64 on
#     147/147) whose dword 0 is the table offset (88) and dword 2 the length of one unaccounted
#     region; the table holds nframes records of 3 dwords (110 files) or 4 (37) —
#     (vertexOffset, normalOffset, planeDataOffset[, unknown]). Frame 0 is an int32 KEYFRAME; later
#     frames are int32 poses (the same 37) or int16 deltas ADDED TO THE KEYFRAME (110, never
#     accumulated). Accepted on EXACT TILING, never on the header Radius — a 228-pose mesh matches
#     that by chance. Info prints the frame count and kind, the flags, key frame, shift, cell index and the UV recovery;
#     export writes frame 0 TEXTURED (since `f14e01917`: the width, key frame, shift, normals and UVs are RG.EXE's, see
#     "Redguard .3DC READ" under `classic map`; the "unaccounted region" is the face query's cell index and the fourth
#     record dword is stale).
```

## Notes that followed `classic map` in the command list

```text
#   Redguard maps\*.WLD (4 outdoor worlds, all exactly 263,432 B; RedguardWldFile, read off RG.EXE's scape
#   loader 2026-09-08): a 144-byte header (dword 7 = 263,416, the length before the trailer), the tile table,
#   a 1,024-byte level table, then FOUR tile records (22-byte header + four 16,384-byte quarters) assembled
#   into four 256 x 256 layers (0 height index + bit 7 split flag, 1 scatter, 2 surface record + quarter
#   turn, 3 unused) and the 16-byte "TULO" trailer. ⛔ The older "32-byte header + EIGHT 128 x 256 layers"
#   reading is SUPERSEDED (nine rows and 22 bytes off). Exported as <stem>_height.png, <stem>_surface.png
#   (<stem>_surface_index.png without the install) and, only when layer 1 holds anything (never on
#   retail), <stem>_scatter.png. ⚑ RG-F2 (2026-10-06, capstone + unicorn): every quad is drawn and walked
#   on its (cx, cz)-(cx+1, cz+1) diagonal (renderer FUN_003600E5, ground FUN_00351128: 28,680/28,680
#   emulated ISLAND samples); the loader ORs bit 7 into every nonplanar cell and never clears it
#   (0x34FD63), so the stored bit is NOT stale; each cell shows texels 1..63 of its 64 x 64 record; scatter
#   flats draw only when the tile header's u16 at +4 exceeds 1 (0 on all 16 retail tiles).
#   ⚑ Re-measured 2026-10-07 under this layout: the whole 144-byte header (the old note's 32 bytes plus 112
#   zeros), the level table, the four tile headers and the TULO trailer are byte-identical in all four files,
#   so the worlds differ only in their layers. ISLAND.WLD and EXTPALAC.WLD differ by exactly two bytes (four
#   files, three worlds), both in the SURFACE layer at diagonally adjacent cells (cellX 144, cellZ 135) and
#   (cellX 143, cellZ 136); ⛔ the old reading put them in "layer 7".
#   ⚑ Redguard scape SHADING READ from RG.EXE (B6, 2026-10-10, investigator + verifier): one SHADE row per polygon,
#   world_ambient + floor(-(sun . n) b / 2^31) when facing world_sun (n unnormalized, world units), raw texel at row >=
#   63; keyed by the WORLD.INI world, not the WLD; the 32-bit product wraps for 107 + 107 border polygons (ISLAND w1,
#   HIDEOUT w17), drawn unshaded; flats full-bright (600/600). World view only: each document its own model key. ⚑ Since
#   `c5ccfcdfc` (palette light Stage A) a source opened over a palette light registry (Explore > Maps' pane registry, a
#   capture's own: ClassicWorldSource.PaletteLights) draws the terrain by Shared palette light programs
#   (RedguardScenePaletteLight): one material per TEXTURE record over its raw frame 0, each triangle's row in an Int32
#   Face stream (bmt.redguard.scape-row, the closed form), RawFrom 63, SHADE.nnn as the row table, then the world's
#   HAZE.nnn (world_haze, absent 0) per pixel by view depth beyond 3,032 world units (pointer 0x3F00 - 21 (z - 3,032),
#   row 0 at 3,800; engine frame Q / 256), the world palette as stored; the environment is published before the model
#   returns. Approximate, stated: the pixel's own perspective-correct depth (RG.EXE: screen-linear within a span from a
#   first pixel forced to 3,032; 1,205 of 1,425 realistic spans exact), the HAZE table read row-aligned (Assumed, O-R1,
#   RE task RG-H1). Not hazed yet, a deviation from RG.EXE (whose post-pass hazes every span, Read): flats (their
#   Instance post needs the uncorrected camera of a billboard), statics and objects (approximation; their light is a
#   separate, untraced question, owner call O8). Not yet checked in the GUI. A reader with no publisher
#   (RedguardWorldSource.Open alone) keeps the unlit per-(record, row) variants and no haze. A conversion keeps raw
#   texels unless it asks for the export light: since `1ff9b2dd2` `scene convert` (default `--light game`) shades the
#   terrain by the per-(record, row) variants (no program, no haze, Nearest) under the map's plan world, the first
#   WORLD.INI world that registers it; a map no world registers (HIDEOUT), a WORLD.INI that does not read, a map that
#   places no terrain or a world whose light does not resolve stays raw with a not-applied row; `--light none` and
#   `classic level export` keep raw texels: docs/formats/classic-export-light-20261111.md. ⚠ SHADE.nnn lives in 3dart:
#   ClassicModelCompanions routes it R/3dart then R, and a miss falls back to raw texels SILENTLY (the first
#   verification build drew it unshaded that way; RedguardWorldTerrainLightTests catches it). HAZE.nnn takes the same
#   route since `c5ccfcdfc` (3dart first, then R; RedguardSceneCompanionResolutionTests).
#   docs/formats/redguard-rg-exe-scape-shading-20261010.md
#   ⚑ Redguard WORLD-VIEW WALK (B6 + B13, 2026-10-10; `RedguardWalkMotion`): the eye is the camera TARGET, 116.6875 above the feet (Cyrus's origin 62 + SYSTEM.INI target_offset_y -14000 native), NOT the origin; Cyrus's 24-unit radius from 50 to 128 above the feet, unit scale 256 (the lens near plane follows it); NO full collision. A map with a terrain declares RG.EXE's terrain as its GROUND collision (`WorldSceneDocument.GroundCollision` = `RedguardTerrainCollision` over `scene.terrain`): Shared's presenter leaves the covered terrain out of its geometry collision and walks statics and objects as walls, the floor the higher of the terrain (at ANY height: RG.EXE's terrain is never a wall and its floor search has no upper bound) and a mesh within the 50-unit step (ISLAND: 130,050 covered terrain triangles). ⚠ Slides (51.18 to 80.67 degrees) are not modeled: the walk stands on terrain RG.EXE slides Cyrus down. ⚠ Turning the terrain set off under Layers hides its drawing, not its floor.
#   ⚑ Redguard SKY READ from RG.EXE (2026-10-15, adaptive rule 2026-10-19; investigators + binding verifiers; docs/formats/redguard-rg-exe-sky-20261015.md; core group landed 2026-10-19 in cycle 23, `1575f7f9d`; drawn in the 3D view since cycle 25 through Shared's screen background pass, canonical `64ec2106`): every frame RG.EXE paints its sky into the 3D view before the scene, the band of world_sky's 512 x 512 frame through HAZE.nnn (row 63 at the top, 0 at the foot) over the top half and world_background below; no world_sky or sky_disable 1 = MainLoop's clear (background 0, black). Inputs only through RG.EXE's own readers: SYSTEM.INI via 0x5D9FB ([3dfx] resolution=7 never wins), resolution 2 = 320 x 400, 3 = 640 x 480, 4 DECLINED (mode 0xD has no size, so no larger screen exists); sky_move and sky_disable tested == 1; necrosky.gxa remapped by 0x4C09FA (luma tables linear, 19661/38666/7209). BMT evaluates the native band ADAPTIVELY at the viewport (fy = Vh/H with H the 3D view at screen_scale, fx = fy 4Hs/(3Ws), the verdict's 64-bit floor-division form; images up to 4,096 a side): at the pixel grid it is RG.EXE's frame bit for bit (RedguardSkyRetailTests: 16 emulated golden frames). Drawn in the 3D view by RedguardSkyBackground on WorldSceneDocument.ScreenBackground (Shared's pass also stretches a capped image over a larger viewport); the Inspection "Sky" line names its inputs. `render classic-world` captures draw it too (ClassicWorldNativeCapture applies the document's screen background at the source's first frame, the frame the FIRST sky world a presenter shows opens on (unless the pane showed a Brotherhood of Steel level before any Redguard world: its clear seeds the counter at 0, bos-level-worlds.md 17.4): every retail sky drifts (sky_move=1) and the presenter's counter is never reset, so a later world in the same Maps pane presents at the running count, which the receipt's appearance.screenBackground states with the sky's description; 2026-10-20; ⚠ until then the headless capture ignored it, so cycle 25's capture gate matched a sky-less Redguard START exactly: capture = live renderer needs the sky in both). ⚠ The drift's 12 frames a second are Assumed; camera glide is not modeled; [V2] item 9 (a) met: RG.EXE's own index digests of every synthetic state in all three modes and of 376 retail and golden states (Resources/Redguard/rg-sky-golden-v1.tsv), emulated in TestOutput/redguard-sky-digests-20261019.
#   ⚑⚑ Redguard .3DC READ from RG.EXE (2026-10-28, `f14e01917`; investigator + binding verifier + design review;
#     docs/formats/redguard-rg-exe-3dc-20261028.md): a .3DC is RG.EXE's own compiled multi-frame .3D (written under
#     option 0x10, read back verbatim through header +0x2C bit 0). Preamble word +0xC bit 0 = narrow (3-dword records),
#     else wide (4); a file whose record width contradicts it is refused (none in retail: 0x2011 on 110 narrow files,
#     0x4012 on 37 wide); narrow frame f = key (word +0xE) + (int16 << byte +0x17), never accumulated (0x365D35; K = S =
#     0 on all 110 narrow files); narrow normals 10-bit fields (x bits 20..29; NOT unit length: a still lights with them
#     rescaled to 256), plane data 6 int16 << 16. ⛔ A .3DC plane's corner-1 and corner-2 UV slots are NOT UVs: 0x348CB0
#     overwrites them with P0.N and a plane-data pointer; corner 0 is the stored dword << 4 (read back >> 4,
#     arithmetic). The UVs live in each frame's plane data: the u/v gradients 0x348363 builds from THAT frame's points
#     and ONE shared corner-1/2 word pair per plane, which BMT recovers by inverting the builder (Redguard3DcUvWords:
#     window 1 on six sampled frames, then window 8 on every frame, Python round(n / d) rounding, a 2^24-estimate
#     budget, cached per file content, 512 files; retail narrow 2,750,904 of 2,750,945 valid plane-frames exact, wide
#     1,014,381 of 1,014,381; combined word digest fb6edf1e...) and feeds the .3D UV rule, so every .3DC draws textured;
#     the keyframe reading (84,136 narrow / 18,314 wide plane-frames) and the stale slots are ⛔ near misses. The fourth
#     record dword is stale (never read); the former "unaccounted region" is the face query's cell index (header
#     +0x1C/+0x20; 146 files, 114,016 entries on plane starts). ⚑ Actors: no animated object's MPOB row names a mesh
#     (656 of 656), so before `f14e01917` no actor was drawn; an actor row (RedguardRgmAnimations; labels matched
#     ordinal and exact, BMT's rule) now draws a still of its rest frame = RAGR group 0 (the record whose id is 0) and
#     its first kind-0 entry, kind-3 entries consumed, through RAAN's flat frame table (0x9225D, 0x1A0D7, 0x1A434; 192
#     of 212 actors are not on (entry 0, frame 0); CYRUS cyrsa004 f1, GREMLIN grema001 f92), the mesh through the map's
#     ROB (placeholder -> loose .3DC, one parse per file per scene; an inline segment at frame 0 only), at the row's
#     transform; scripts not run (every row drawn; 30 CATACOMB rats have no group and are not drawn); ISLAND 2,950
#     placements, START 27. A table that does not read (or repeats a label) draws the map without actors
#     (bmt.redguard.rgm.animations-unread). Since `d3dcb424c` the world scene places one instance per drawable static,
#     object (actors included) and flat row, keyed <map model key>#part/<row>, one shared document per model
#     (RedguardWorldParts; the terrain is GeometryElement, and the bare map key still composes the whole map), so a 3D
#     click inspects that row as its 2D marker describes it (Object, Source "MPOB row n, type t", Rest frame "<stem>
#     frame f of N (RAGR group 0's first frame entry)"). The legacy level path's texture resolver reads TEXTURE.215,
#     .217 and .436 as Redguard's (DaggerfallTextureFile.Parse with BethesdaGame.Redguard: the by-name refusal is
#     Daggerfall's alone; RedguardTextureResolverTests). The walk eye stays SYSTEM.INI's target (set A; set B only for
#     player attribute 0x69 == 1, the attribute camera is the showObj*/lookObj script cameras'). A mesh outside any map
#     uses 3dart\REDGUARD.COL, RG.EXE's startup palette (= island.col; a stated choice on a Read fact), not world 0's
#     sunset.col. Assets and `classic mesh export` show frame 0 and `mesh convert` writes frame 0 with the later frames
#     as morph targets and a pose clip (owner call 7.3); actors do not animate in the world (a Shared world-scene clock
#     is requested). Stated: the actor origin is the MPOB position (some placed objects hang visibly above the ground in
#     the inspected START capture, so placement accuracy is not claimed); per-vertex UVs stand in for the unverified
#     rasterizer (C3c), an n-gon's corners 3 and up keep their frame-0 fit in the morphing document. Checked in the GUI
#     on START (opened, 3D/2D retention, a character's selection outline, and a click naming SBRENNAN, MPOB row 17, type
#     257, with its rest frame). Open: the full-map comparison against the independent collection, the original
#     rasterizer, world animation.

#   Redguard (pass the install root) synthesizes RWLD (29 WORLD.INI worlds), RMAP (27 maps\*.RGM
#   databases: placement/static/light/flat/marker/rope/nav-graph counts, bounds, entries+exits,
#   ROB resolution) and ROBJ (1,664 script objects: label, script alias, instances, script bytes,
#   animation meshes, first placement + mesh) and RTXT (4,866 ENGLISH.RTX lines: text, voiced,
#   rate/depth/duration, a voiced line playing below its fields since `48663d2fb` (`audio info` notes above); the
#   database is the one SYSTEM.INI's [system] rtx_filename names, ENGDEMO.RTX in the
#   demo, an install since it is detected (see "The 1998 demo" below); `classic text <dir>` reads the same one).
#   Map identity is a NAME HASH (`ClassicNameHash`) —
#   WORLD.INI registers ISLAND three times and HIDEOUT never, so the world index cannot key a map.
#   Format spec: docs/research/redguard_rgm_format.md (every chunk tiles 27/27).
```

## Scripts in RGM maps

Read from RG.EXE (Steam; the interpreter's command switch at 0x3462A5, jump table 0x3464C2) and checked on every script
of the shipped builds. `RedguardScriptReader` reads a script into instructions, `RedguardScriptListing` writes them as
text, `RedguardScriptNames` names their numbers. The ROBJ record shows the listing, and `export scripts <install>`
writes one `<map>_<object>.txt` each.

**Where.** An object's RAHD record gives its script's length (+77) and its offset in RASC (+81), and at +85 the start of
the main part. What lies before that start runs every frame, up to `endint`; the main part goes on each frame where its
last `end` or waiting call left it. Jump targets count from the start of the object's own script.

**Commands** (one byte, then the operands, unaligned and little-endian):

| Byte | What it does | Operands |
| --- | --- | --- |
| 0, 2 | call a function; 0 waits until the task has ended | call |
| 1 | start a task and go on (`@`) | call |
| 3 | `if`: to the next instruction when true | condition, u32 target when false |
| 4, 17, 18 | `goto`, `gosub`, `return` | u32 target (not for 18) |
| 5 | `end`: stop for this frame, go on there in the next | u32 |
| 6, 10, 20 | set a flag, a local variable, an object's value | u16, u8 or object and u16; expression |
| 11 to 16 | `++` and `--` of a flag, a local, an object's value | u16, u8, or object and u16 |
| 19 | `endint` | none |
| 23 | keeps a byte; what reads it is not known | u8 (one script: SCB_ARML in DRINT) |
| 25, 26 | a task (25) or a function (26) of another object | object, u8 (0 waits, 1 does not, 2 function), call |
| 27, 28, 29 | stop, pause, resume the task at that place | u32 |
| 30 | on that result of the last task | u8 result, u8 4 or 17, u32 target |

No shipped script has another byte (RG.EXE's table goes on to 30), and the reader refuses one.

- **Call:** u16 function number (from 1), u8 count, then five bytes an argument: a type and a value that may leave bytes
  unused. Types: 6 flag, 7 number, 10 local, 20 object and value, 21 string, 22 a flag itself (`&`).
- **Object:** a kind (0 itself, 1 the player, 2 the camera, 4 a name in the string list, 10 the object a local holds)
  and an index.
- **Expression:** operands joined by operators (1 to 9: `+ - * / << >> & | ^`) strictly from left to right, ended by 0.
  Operand types: 2 call, 6, 7, 10, 20 as above, 26 a call on an object. **Condition:** operand, comparison (0 to 5:
  `= <> < > <= >=`), operand, then 0 (end), 1 (`and`) or 2 (`or`).
- ⚠ The byte for `++` (10) or `--` (11) after a variable is ALWAYS there in a condition (0 for neither) and only there
  in an expression when it is one of the two. Reading it one way for both loses step without an error at that place.
- **Names** come from SOUP386.DEF: functions by place from 1, flags and references by place from 0, attributes,
  animation groups and results from the `auto` lists of `[equates]`. ⚠ In a list `name = other` repeats the earlier
  number and takes none of its own: `attr_panic_group` stands 46th and is number 44.
- A number whose four bytes are printable is a line of the text database; its text follows as a comment. Items are named
  where the game looks the number up in its item list (HaveItem, AddItem, DropItem, SelectItem, HandItem, ItemUsed,
  PopItem, DisplayHandItem, and a comparison with ActiveItem()).
- **Blocks are ours:** an `if` is stored as one jump, so the listing closes it at its target; the `goto` that ends its
  block and leads ahead within the block around it becomes the `else`, or `elseif` when that else holds one `if` and
  nothing more. Every other jump keeps a label.

**Counts.** Steam and Disc 1: 1,664 scripts in 27 maps, 58,933 instructions in 770,714 bytes with nothing left over, all
18,634 targets on an instruction; 167 scripts do nothing (`start:`, `end start`) and have no listing. The demo: 268 and
12. `RedguardScriptsRetailTests` (opt-in) compares every listing of the three builds with a second reader of ours in
Python, written from RG.EXE without the app's code.

## Conversation menus in RGM scripts

Redguard's conversations are part of its scripts: the script of an object decides when Cyrus may talk to it, which
options the menu offers, and who says what. The reader takes every object of the maps WORLD.INI registers, as decoded
above; SOUP386.DEF must give the nine conversation functions the numbers the game has them under (34 to 42:
lockoutPlayer, menuNew, menuProc, menuAddItem, menuSelection, RTX, rtxAnim, RTXpAnim, RTXp). A script that does not read
costs its own menus only.

**A menu** has one form in all shipped maps: `menuNew()`; for each item `menuAddItem('tag', localN, answer)`, alone or
in an `if` of its own; `menuProc()`; `localN = menuSelection()`; then for each answer `if localN = answer`,
`localM = 1` and a `goto`.

**An answer** is followed from its arm over every state it can be in: the place, the `gosub` returns still open, and
whether the player is free. It ends:

- at a `menuNew()`: the script opens that menu without another choice of the player;
- at an `end` once `lockoutPlayer(0)` has let the player go (`lockoutPlayer(1)` takes them back), or at a `return` or
  `endint` that nothing called: the talk is over;
- ⚠ at an `end` BEFORE that only when the script stands at its target from frame to frame (its code can lead back
  there without a `menuNew()`). Any other such `end` waits one frame and the answer goes on at the target (JOTO in
  JAILINT).

**A branch** is followed on both sides, each under its condition, up to the first place every way passes (the immediate
post-dominator in the graph of states, with one exit behind all ends). After it only the conditions from before the
branch count. Two rules make the conditions short and true:

- a comparison of a local variable with a number is decided by an earlier one on the way when neither the answer nor the
  part that runs every frame writes that variable (9 times in the retail maps). A flag is never decided: other scripts
  can set it;
- straight after `x <> 1`, `x = 2` takes the place of the chain of comparisons that led to it.

An answer with one end has no condition on it. With several, each place is listed once with the ways that lead there.

| | Menus | Options | Lines | With conditions | Voiced | Options with 2 / 4 ends |
| --- | --- | --- | --- | --- | --- | --- |
| Steam, Disc 1 (45 objects in the registered maps) | 150 | 915 | 4,885 | 2,559 | 4,884 | 18 / 3 |
| Demo (13 objects in ISLAND) | 46 | 334 | 2,550 | 1,845 | 3 | 2 / 0 |

Of the 915 options 797 lead to a menu and 118 only to the end of the talk; 53 have no line. 89 lines are spoken by
another object of the map, named by its label or its RANM alias (`"tough_one"` is THUGTV1): COYLE, PARROT, DREEKIUS,
VANDAR. ⚠ Two tags are not in the text database, the option `?kjr` and the line `d2dc`: they read as their tag.
`RedguardTalkRetailTests` (opt-in) compares all of it, line by line, with a second walk of ours in Python.

**In the Dialogue tab** the lines of an answer are rows with their conditions. The end stands on the last line when that
line is always spoken and there is one end; otherwise each end is a row of its own under its conditions. Each option and
line links its RTXT record, a voiced line plays from the RTX that SYSTEM.INI names, and the Script actor detail links
the ROBJ record. Lines a script speaks outside a menu (924 of the 3,322 text records scripts speak) are not
listed there; the object's script shows them.

## The 1998 demo

Detected as a Redguard install since RG-DEMO-DETECT (2026-11-30); before, its game folder was nobody's install and
Explore said only why its Actors tab was empty (RedguardDemoFolder). Measured on the staged build by
TestOutput/matrix-plan-20261116/RG-DEMO-DETECT/tools/measure_demo.py (raw bytes, no BMT code).

- **Markers.** The profile's second marker is `ENGLISH.RTX|ENGDEMO.RTX`: the text database SYSTEM.INI's `[system]
  rtx_filename` names, ENGLISH.RTX on Steam and Disc 1, ENGDEMO.RTX in the demo, which ships no ENGLISH.RTX.
  ⚠ The marker takes the two names only: another `*.RTX` beside WORLD.INI is still nobody's install.
- **Layout.** The staged build is the demo's cabinet extracted by file group: `Game\Common_Files` (WORLD.INI,
  SYSTEM.INI, ENGDEMO.RTX, REDGUARD.EXE the launcher, `maps`, `system`, `sound`, `fonts`, `soup386`; no `3dart`, no
  `fxart`) beside `Game\3DFX_Art` (`fxart`, 259 files: 192 TEXBSI sets, 57 v4.0 .3DC and 2 v5.0 .3D meshes,
  ISLAND.ROB, INVENTRY.ROB, MENU.ROB, ISLAND.COL, REDGUARD.COL, SKY888.COL and .BSI, FOG.INI; no TEXTURE, SHADE or
  HAZE file; and `rg3dfx.pif`).
  The game program Rgfx.exe sits at the build's root with the installer. The game folder is the install root; the
  build folder resolves to it through the layout row `Game\Common_Files\REDGUARD.EXE`, and Rgfx.exe as a renamed
  program through the folder rule on its own folder. An installed demo puts `fxart` beside `maps` (the 3DFX_Art
  group stores its files under `fxart\`; inferred from the cabinet's listing, no installer was run; setup.ins names
  RGFX.EXE beside RG.EXE and offers an "Xngine" and a "3DFX" version, not traced).
- **The 3dfx art folder** (RedguardFxArtDirectory): `fxart` in the data root (Disc 1's tree, the installed demo),
  else, for a data root named `Common_Files`, the sibling `3DFX_Art\fxart`; a root of any other name never looks
  beside itself. The level loader's material resolver takes it by default (it took only `fxart` under the data root).
  The classic world adapter checks the map's own software ROB first, then the recognized hardware bank.
  The legacy `classic level info|export` command and the Assets level pane still require `3dart\ISLAND.ROB`.
  The demo ships its island ROB in `fxart`. Explore > Maps 3D and `render classic-world` use that hardware ROB.
- **Records** (Explore > Data, `stats`): RWLD 2 (worlds 1 and 99; world 99 names `maps\brennans.rgm`, which the
  demo lacks, and every `3DART\` path is stated not shipped), RMAP 1 (ISLAND: 268 objects, 972 placements, as
  Steam's: the demo's ISLAND.RGM and ISLAND.WLD are byte for byte the Steam build's), ROBJ 268, RTXT 4,866 (172
  voiced). The RMAP carries no ROB fields (its ROB is not in `3dart`).
- **Maps.** The 2D island shows its placements, markers and a diagnostic surface because the demo lacks TEXTURE.302.
  The 3D view and `render classic-world` load the 3dfx ROB and named TEXBSI images from the same art bank.
  The original RGM supplies each segment name, position and orientation. RGFX reads the 3dfx segment in world units,
  while the world document uses 256 model units per world unit. Four palm meshes differ from their software namesakes
  and appear in 425 island placements. Zero-sized ROB entries refer to loose 3DC files in the chosen art bank.
  The ISLAND map has 576 MPSF billboards. RGFX resolves their 13 image names in TEXBSI.072,
  .350, .351, .352 and .354. Each quad is centered at its MPSF position, sized from the hardware image header
  and aligned with the camera. RGFX point-samples the sprite texels. The active palette's entry-zero RGB is the transparent color. The view uses
  frame zero for the 36 placements with animated images. The other 540 use still images.
  The preview draws all 576 sprites at full brightness. RGFX shades them with world ambient values, sunlight and point lights.
  Maps uses the selected world's palette. Assets uses a ROB's world palette when its registrations agree on
  one palette. Both decode the selected world palette with entry zero black and use the unmasked REDGUARD.COL
  startup palette as fallback. The 3D terrain takes its images from TEXBSI.302 (D02005 for surface 5) and
  uses the software terrain's texel span, rotation and diagonal. The hardware sky (world_skyfx), water wave,
  time-varying animation, lighting and fog remain outside this view. World 99 names a map missing from the demo.
  RedguardFxWorldTests cover software precedence and hardware art selection. The retail island tests use the
  split demo install and a hardware-only layout assembled from original Disc 1 files.
- **Actors** (Explore > Data > Actors, the Dialogue tab's portrait, `generate-actor-thumbnails`). The list always read:
  ISLAND places 44 actors, as on Steam. Their pictures did not, since the demo has no software ROB. An actor now takes
  its map's software ROB when the install has one, else the 3dfx one in `fxart` (the level scene's order): its rest
  frame (40 of the 44 rest on a frame other than 0), textures from the TEXBSI sets in the world's palette, and every
  group's playback. All 44 meshes are there: 43 actors name a compiled `.3DC`, one a ROB segment. The oracle
  (TestOutput/matrix-plan-20261116/RG-DEMO-ACTORS/oracle/actors.py) reads the actors, frames and corners without the
  app.
- Tests: RedguardFxActorMeshesTests (default suite), RedguardDemoActorsRetailTests (opt-in); and
  RedguardDemoInstallDetectionTests, RedguardFxArtDirectoryTests, RedguardDemoInstallTests,
  ClassicTextCommandRouteTests (default suite); RedguardDemoInstallRetailTests and two rows of
  GameSourceResolverRetailTests (opt-in). Not yet looked at in the app window.

## Redguard 3dfx meshes in Explore > Assets

Open the extracted demo or CD installation and select a `.3D` or `.3DC` under `fxart`. The gallery tile and the preview pane read the same first pose. An individual `.ROB` can also be opened to select a mesh inside it. For the split demo, opening `Game/Common_Files` exposes its sibling `Game/3DFX_Art/fxart`. A standalone capture uses `render classic-model <fxart-folder-or-ROB> --asset <mesh-name> -o <new.png>`.

The v4.0 and v5.0 headers store the frame-table offset at +20, reference points and normals at +48 and +52, the total corner count at +56 and the face-list offset at +60. A face has a 10-byte header followed by an 8-byte record per corner. Each record gives a 32-bit point index and two signed 16-bit UV increments. The increments accumulate from the first corner of each face in sixteenths of a texel. Signed XYZ values use 256 units per preview unit. Raw meshes store wide absolute points. Compiled meshes can store subsequent poses as deltas from pose zero. The preview triangulates each face as a fan and uses its authored face normal.

A textured face stores a six-character base-40 name at face +2. For example, `C64013` selects the image named `C64013` in `TEXBSI.264`. It is the thirteenth physical entry, at ordinal 12. The preview reads the first image frame. A registered ROB uses its world's palette from WORLD.INI. RGFX uploads its six-bit channels in the high bits of each byte and clears entry zero. Loose meshes have no world identity in the gallery and use the startup `fxart/REDGUARD.COL` as a fallback. Indexed flat faces use bits 8 to 15 of the face key in the same palette. All 12 faces of the shipped `BEAMA001.3DC` select entry 85 this way. Direct-color keys supply their own RGB. The gallery draws the base image opaquely. RGFX can change palette and chromakey state while playing. Non-power-of-two images use their logical dimensions, so edge sampling can differ from the game's padded texture. The scene notes identify missing companions.

Checks against the extracted media covered all 659 nonempty demo meshes and 4,114 CD meshes, including ROB members. The opt-in `Redguard3dfxPreviewRetailTests` select loose and archived assets through the browser and check triangle counts, X bounds, texture names, image dimensions and RGB samples. Level assembly and terrain use separate readers.

## Saves

Read in the 2026-8-31 Steam RG.EXE on December 14, 2026 (SaveGameINT at 0x992A0, the loader at 0x99AB7 to 0x99C25;
our own LE loader applies its 51,570 fixups, then capstone). `RedguardSaveGame` reads a save and
`ClassicRedguardSaveFields` turns it into fields for `save decode`, `save report` and Explore's Saved games.

- **Slots.** 0x9B7AE names a slot `SAVEGAME\SAVEGAME.nnn` (three digits; the slot is clamped to 0 to 999) and its
  file `SAVEGAME.SAV`. Steam's data root holds SAVEGAME.001 ("Redguard AutoSave") and SAVEGAME.002 ("INTRO"),
  442,695 bytes each; the CD ships none. The 1998 demo's Rgfx.exe carries the same savegame.c messages, section tags
  and version string "1.31", but its code and slot folder are unread and no demo save exists.
- **Layout.** A run of sections, each a four-character tag and a BIG-endian u32 payload length (0xB2B74 writes the
  length over a placeholder after the payload); the values inside are LITTLE-endian (0xB2EC4). A bare `END ` with no
  length closes the file. Order: SVGM, THMB (0xC000 bytes), SCRN (0x4B000, "voodoo screen data"), SVGF, then the
  objects and map (SMGR, SMOB, SMRP, SMCO, SMSH, SVCM, SMFM; 0x9C566), SVRG, SVGV, SVG2, SVIT (0x9ACAF), SVCB, SVMV,
  SVMD.
- **SVGM**, 272 bytes: +0 the EXE's four-byte version "1.31" (the loader refuses another), +4 and +8 the map
  version's major and minor ("Map V%d.%d" on a mismatch), +12 the 128-byte save name, +140 the world (WORLD.INI's
  `[n]`; the loader logs it "from savegame"), +144 128 bytes of `system\powerup.gxa`, not read back.
- **SVGF**: a u32 count n, n i32 values, then n type bytes (5n + 4 bytes). Flag i is the i-th line of
  `soup386\SOUP386.DEF`'s `[flags]` section (flags.c, 0x48B30): the first word sets the type (bool 0, flipflop 1,
  counter 2, number 3; any other word is fatal), the third the start value. Steam: 369 flags (282 bool, 52 flipflop,
  35 number); both saves' type bytes match their lines, and every value is still its start value.
- **SVIT**: 22 bytes an item (the hide byte at item +0x18, a byte at +0x89, then i32 total +0x19, player_max +0x1D,
  player_total +0x21, +0x36 and +0x8A), then the selected item's index or -1. The item count (0x5DD9A) is the HIGHEST
  `[n]` in ITEM.INI's `[items]` and the writer stores that many from index 0: ITEM.INI holds 0 to 86, so the save
  holds 86 records and item 86 is never written. An item's name is the text record whose tag is the first four
  characters of its `name[x]` value.
- **SVRG**: the map's RGM locals, four bytes each (382 in both Steam saves).
- **THMB and SCRN** (read December 17, 2026): two pictures, one palette index a pixel, row by row from the top. THMB
  is the 256 by 192 thumbnail (0xC000 bytes) the save and load menus show beside the slot (0x9B3A4 reads it with the
  save's name); SCRN the 640 by 480 screen (0x4B000) as it was, which the loader draws back (0x99BAB). The game takes
  both from the frame on screen (0x9BDF2 scales it to 640 by 480 when the game runs at another size, 0x9F0B8 to 256 by
  192), then 0x9BF41 replaces every index 0 to 15 by the nearest entry outside 0 to 15 in the live palette (weights
  3, 4 and 2 on the squared red, green and blue differences): no stored index is below 16. So they are drawn in the
  palette WORLD.INI names for the save's world (`world_palette[n]`), as the .COL stores it (the game loads it shifted
  right 2 into the DAC). `save report` writes them as screenshot.png and screen.png; without that palette a Reader row
  says so. Both Steam saves are world 0 (3DART\sunset.COL) and hold the same two pictures.
- **SMOB** (read December 17, 2026): the objects, written by 0x9D101 one record each: a LITTLE-endian u32 length of
  what follows (written as a placeholder at 0x9D121, patched at 0x9D5FE), the id (i32), an i32 (0x9510E), a byte, the
  0x2DE-byte object copied from offset 0 with its pointers turned into ids (0x9D1CF), then the parts it owns. The id is
  -2 for the player, whom OpenPlayer (0x87713) opens as CYRUS; -3 for the second object it opens, GREMLIN, hidden
  (+0x207); otherwise the map object's slot + 3 (0x82E53), which the loader looks up (0x9E145, "Can't find object with
  id %d"); 0 makes a new object. The object holds its position at +0x9A, +0x9E, +0xA2 in world units x 256 (OpenPlayer
  shifts the start left 8) and copies it to +0xBE as its start; its three angles at +0xEF, +0xF3, +0xF7, 2,048 a turn
  (0x82FC2 masks each to 0x7FF; the second is the heading), copied to +0x113 as its start angles. Both Steam saves hold
  the same 29 objects (records of 1,566, 1,057, 1,506 and 1,047 bytes); the player stands at (32705.98, -274, 33646.02)
  facing 1,024 (180 degrees). 26 of the 29 start where exactly one MPOB placement of MAPS\start.rgm stands, each with
  that placement's rotation masked to 0x7FF as its start angles (which shows MPOB's rotation is 2,048 a turn); the
  triples one word before and after the start match none. BMT names a saved object by that placement (its rule, not
  the game's: RG.EXE finds the object by its slot, which the MPOB row does not store); `save decode` shows the player
  as Location > Player and the others under Objects, each where it is and facing which way.
- **The map state** (read December 17, 2026, `RedguardSaveMap`; RG.EXE read with our own LE loader and capstone, then
  checked in REA 7.0.0's Ghidra 12.2 on a PE32 copy of the fixed-up image: TestOutput/rea-sessions/
  redguard-rgexe-20261217, wrap_le_pe.py), written by PutSaveMap (0x9C566) after the objects, values LITTLE-endian.
  SMGR (0x9E961, read back by 0x9EB9E): a u32 count n, n pairs (grid number, id of the grid's first saved object),
  then the "map system grids" cell map, 128 x 128 u16 grid numbers row by row; RemapObject (0x6C2A4) files an object
  by ((pos >> 8) & 0xFFFF) / 512 in x (the column) and z (the row), and an empty grid is zeroed (0x9EB01). SMRP
  (0x9E7A1, "rope chain"): no count, a u32 and the 0x8A-byte rope, 142 bytes a rope. SMCO (0x9E534, "code objects"):
  no count, the code object's u32 id (+8) and its 0xCC bytes. SMSH (0x9C95D, 0x9EC74, "shell heap"): a u32 count, then
  per shell its 0xBA-byte record, the shell script's name in the first 14 bytes (OpenShell, 0xA1C09, splits it from
  the path) and at +0x28 the count of u32 values that follow. SVCM (0x9A464, "camera data"): a u32 count (9), the
  0x70-byte cameras of the table at 0x3B62D4 with the followed object at +0x50 turned into an id (0x9E285: -1 none,
  -2 the player, -3 GREMLIN), then the current camera's index. The cameras are the views SYSTEM.INI's [camera]
  section sets up (0x1DD92): 0 the default (camera_distance, offset_pos_x and the other unprefixed keys; 0x20027
  starts there), 1 the copy of the current view the player turns while looking around (0x1F68A), 2 the one
  cameraEndscript selects (no keys of its own), 3 to 8 camera_combat_, camera_hang_, camera_rope_, camera_rope_above_,
  camera_rope_below_ and camera_debug_. A camera holds offset_pos at +0, offset_angle at +0xC, camera_left_pos at
  +0x24, camera_right_pos (negated) at +0x30, pointers to the target's position (+0x9A) and angles (+0xEF) at +0x3C
  and +0x4C, which the loader (0x9A598) rebuilds, target_offset at +0x54, camera_distance at +0x60,
  camera_min_distance at +0x64, flags at +0x68 and max_vel at +0x6C. SMFM (0x9EED9, "family data"): 256 families of
  28 bytes, each an object id (0x3C809C) and two 12-byte entries (0x3C689C, 0x3C749C), which MapFamily and
  MapSlaveMasters build. Both Steam saves hold the same map state: 19 grid heads, 37 cells in use (each grid 1 to 37
  once), no ropes, code objects 0 to 4, the shell COMMON with the values 2 and 0, nine cameras following the player
  and camera 3, combat, current, no family. Every head's first object stands, now
  or at its start, in a cell holding the head's grid when a cell spans 512 units (19 of 19); at 256 or 1,024 none
  does. `save decode` shows the camera view, its target, the shell scripts and the counts under Map state.
- **SVGV and SVG2** (measured December 17, 2026): raw engine globals, copied back to back from two static tables of
  (address, size) pairs that end at a zero address: SVGV ("Writing game variables", 0x996FF) from the table at
  0x3AA6DF, 164 globals of 1,542 bytes; SVG2 ("Writing real variables", 0x997B8) from 0x3AAC07, 16 globals of 1,666
  bytes, among them the player switch (0x3AA2F5, see SMOB) and a 1,600-byte block (0x3C56E8). Both Steam saves' sections
  are exactly these lengths. RG.EXE names none of them, so BMT does not show them.
- **Not read:** what each SVGV and SVG2 global means, SVCB, SVMV and SVMD, the parts an SMOB record holds after its
  object, and the bytes of a rope, a code object and a family past their ids.
- Tests: RedguardSaveGameTests and RedguardSavePicturesTests (default suite), RedguardSavePicturesRetailTests
  (opt-in: both Steam saves' pictures against an independent Python reader, which walks the sections and reads
  WORLD.INI and the .COL itself) and RedguardSaveGameRetailTests (opt-in: both Steam saves against an
  independent Python reader; the flag types against SOUP386.DEF, where one line off matches 311 of 369, and the item
  totals against ITEM.INI, where one item off matches 68 of 86). RedguardSaveMapTests (default suite) and
  RedguardSaveMapRetailTests (opt-in: both Steam saves' map state against an independent Python reader, with the
  cell-size control above). Not yet looked at in the app window.
