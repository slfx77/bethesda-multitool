# Fallout 1 and 2

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
A line starting with `#` was a comment in the command list there; each heading says where its
block sat. New notes for this area go here, not into CLAUDE.md.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## Notes that opened the group "Archive commands"

```text
#   Fallout DAT1 (FO1 MASTER/CRITTER.DAT: BE, directory-first, 0x20 stored / 0x40 LZSS) and DAT2
#   ⚠⚠ DAT1 LZSS: a RAW block's length is the LOW 15 BITS of the header word, NOT the negated word.
#     Fixed 2026-09-06. The negated reading (which the ported falltergeist reference's prose and our
#     own synthetic tests both asserted) turns an 11-byte tail into a 32,757-byte block. Proven by a
#     full-archive A/B with the shipped extractor: negated = 19,578 extracted + 206 FAILED;
#     low-15-bit = 19,784 extracted, 0 failed. ⚠ 14,271 of 14,997 compressed entries contain no raw
#     block at all, so the bad path was almost never exercised — and a control drawn from arbitrary
#     entries scores 400/400 for BOTH readings. Only the 726 entries that DO contain a raw block
#     discriminate (726/726 vs 520/726).

#   (FO2 *.dat: LE, 8-byte tail footer where dataSize == file length, zlib entries) — neither has a
#   magic, so both probes are pure arithmetic and are extension-gated to .dat.
```

## Notes that followed `sprite info` in the command list

```text
#   Fallout .FRM (and the .FR0-.FR5 direction siblings): BIG-endian; the header is 0x3E bytes,
#     NOT the 0x3A its last field starts at - u32 version, u16 fps, u16 actionFrame, u16 framesPerDir,
#     i16 xShift[6]@0x0A, i16 yShift[6]@0x16, u32 dirOffset[6]@0x22, u32 frameAreaSize@0x3A, frames
#     from 0x3E. Frame = u16 w, u16 h, u32 size (== w*h), i16 xOff, i16 yOff, then the indices.
#     Directions sharing artwork share an offset, so only distinct runs render (labelled dN_fMM).
#     Version is 4 on all 4,928 retail sprites but ART\INVEN\OKNIFE.FRM, which says 3 and is laid
#     out identically - do NOT dispatch on the version word.
#     PLAYBACK: fps 0 is the game's 10, READ in both programs (fallout2.exe 0x41976F, FALLOUTW.EXE 0x418F43:
#     `mov eax, 0xa`), and the game waits 1000 / fps WHOLE milliseconds a frame (0x418825 / 0x41815D:
#     `mov eax, 0x3e8; div esi`), so 15 plays 66 ms frames (15.15 a second) and 12 plays 83 ms. Read in the installs'
#     FALLOUTW.EXE (1,243,136 bytes, SHA-256 444257e5fe91e6c333261aecadacb1f46dbba0319fa0b187de89f36914f32272) and
#     fallout2.exe (1,189,888 bytes, SHA-256 581c09c20fee70edc09ec412ee034e62e89cdefa13092e534ddd17d23f8163cb), both
#     installs modded (a runtime patch is not read); other releases' executables are not read. A stored fps above 1,000
#     gives a 0 ms delay whose handling is not read: such a file plays ours, saying the game's is not read (no retail
#     FRM is known to store one; not counted). The combat_speed preference the game adds to animation 1 (bit 0 of a
#     global flag) is not applied. 1,698 of the 6,232 multi-frame FRMs in Fallout 2's critter.dat store 0 and 3,802
#     store 10 (measured by the playback design's script, not pinned). Since `fd09d435e` Explore > Assets plays each
#     direction run, since `9126463ba` waiting the game's delay
#     ("N frames per second, the file's own rate, played as the game's M ms a frame";
#     "10 frames per second, the game's default for a stored 0 (100 ms a frame)"); its frames are bottom-centered on the
#     direction's canvas, their stored offsets not applied
#     (ours; Fallout's use of them is not read). HANPWRAB.FRM (fps 10, runs of 8) and HANPWRBD.FRM (fps 0, runs of 22)
#     are pinned against their header bytes (SpriteAnimationRetailTests). A run whose frames the game picks one at a
#     time (the talking heads' mouth shapes, the world map dial: per the format's community documentation, not read from
#     the game) still plays in stored order (sprites-and-palettes.md).
#   ⚠⚠ Fallout's FULL-SCREEN SLIDES SHIP THEIR OWN PALETTE, named by stem beside the art:
#     DEATH.FRM takes DEATH.PAL, the ending takes SEQ*.PAL. 17 of MASTER.DAT's 18 per-image PALs
#     pair with a same-stem FRM in the same directory (the 18th, ART\CUTS\SUBTITLE.PAL, overlays
#     cutscene video). COLOR.PAL is only the DEFAULT, for the 4,911 FRMs that ship no palette.
#     Rendering a slide through COLOR.PAL does not just shift hues, it SPECKLES: DEATH.FRM's sky
#     dithers between indices 104/118/201/239/244, which DEATH.PAL maps to five near-identical
#     pale blues but COLOR.PAL maps to two blues and three cycling whites. Mean difference between
#     adjacent pixels: 12.6 correct vs 99.0 through COLOR.PAL. A palette file is recognised by its
#     SHAPE (33,536 B = 768 + a 32x32x32 lookup cube), not by the name COLOR.PAL.
#   Fallout palettes are 6-BIT: the 255s are SENTINELS, so a range sniff calls them 8-bit and
#     renders everything 4x too dark. COLOR.PAL has 28 (index 0 = transparent, 229-255 = runtime
#     colour-cycling); a slide palette has just ONE, index 0. Cycled entries stay sentinel white:
#     0.21% of pixel bytes across the FRMs that actually use COLOR.PAL, 61 of them (1.2%) visibly.
#     ⚠ Do NOT count indices >=229 in the slides toward that - there they are real colours.
#   Palette resolution for archive sources: the image's own <STEM>.PAL, then the format default,
#     each looked up inside the source archive, then beside it on disk, then in the install's
#     SIBLING archives - Fallout ships one COLOR.PAL, in MASTER.DAT, so a CRITTER.DAT sprite can
#     only ever resolve it from a sibling.
```

## Notes that followed `audio info` in the command list

```text
#   Fallout 1/2 .ACM (Interplay ACM — `Core/Formats/Interplay/InterplayAcmFile`, ported from libacm
#     1.5, ISC; -e takes the DAT entry path, e.g. SOUND/MUSIC/01HUB.ACM, --all sweeps an archive).
#     EVERY ACM decodes to EXACTLY the header's value total: 2,511 in FO1 MASTER.DAT, 2,473 in FO2
#     master.dat, plus the 40 loose 22,050 Hz music files. The header's u32 total counts VALUES over
#     all channels; a block carries rows * (1 << level) values and the last block only the remainder.
#   ⚠⚠ THE HEADER'S CHANNEL FIELD IS WRONG on every speech and effect file that says 2 — 1,647 of
#     FO1's and 1,551 of FO2's declare stereo and NONE is. Two oracles outside the file: every speech
#     line ships a same-stem .TXT transcript, and words per second is conversational only read as
#     MONO (2.65 median vs 5.3 as stereo, over 1,538 + 970 lines); and 1,301 + 752 "stereo" files
#     carry an ODD value total, which no interleaved stereo stream can. The music really is stereo
#     (3-4 minutes a track; 7-8 read as mono). So the reader exposes DeclaredChannels AND an inferred
#     count (`InterplayAcmChannelProbe`: odd total -> mono; lag-1/lag-2 step ratio >= 2 -> stereo;
#     L≈R pairing <= 0.5 -> stereo, which is what catches MAYBE.ACM; otherwise mono) and
#     `AsInferred()` is what a player uses. ⚠ The two WIND loops read as mono on the probe alone —
#     nothing outside the file settles them. ⚠ A test that pinned the header's own count would pass
#     a decoder that plays speech at double speed.
```

## Notes that followed `classic map` in the command list

```text
#   Fallout .MAP (72 in FO1's MASTER.DAT at version 19, 155 in FO2's at version 20 — the layout is
#     otherwise IDENTICAL between the games; BIG-endian): `classic map info` prints the header
#     and a per-elevation tile census; `classic map export` writes <stem>_elevN_{floor,roof}.png.
#     ⚠ The CLI export's colours are DIAGNOSTIC (hue per tile id, ids 0-1 = empty = black), NOT the
#     game's art; a floor authored as two alternating variants reads as a checkerboard there. ⚑ The GUI
#     (FalloutMapLevel2DSource, the Fallout world adapter in Explore > Maps) draws the GAME'S OWN ART on
#     the lattice read off FALLOUTW.EXE (square_coord FUN_0049e8b4: floor tile x increases to the LEFT,
#     y right and down; tile_coord/obj_bound for hexes and sprites); the retail control (walls and
#     scenery over empty floor: FO1 127 of 77,195 under this frame vs 962/569/1,548/1,199 mirrored or
#     transposed) fixes the hex-to-square relation, NOT the handedness of the whole picture.
#     Layout (FalloutMapFile's own doc is authoritative; read off map_load_file FUN_0047471c, verified by
#     EXACT TILING on 72/72 and 155/155): a 236-byte header (60 named + 44 UNUSED DWORDS), then the
#     GLOBAL and LOCAL int32 variables, so the first grid starts at 236 + 4 * (globals + locals); ⛔ NOT
#     at 236 (the old reader was off by whole cells on every map with variables). ⚠⚠ Those unused
#     dwords are ZEROS and zero passes a "valid tile id" range test, so scanning for the first
#     plausible grid is wrong. Then 100x100 cells per present elevation, two u16 each (roof, floor),
#     40,000 B apiece. ⚑ Elevation flags @+40: a SET bit means the elevation is
#     ABSENT, and the CLEAR bits say WHICH elevations the consecutive grids are — FO2 ships 2 maps
#     with flags 0x2, where elevation 0 is missing and the first stored grid is elevation 1, so
#     numbering grids by position mislabels them (FO1 uses only 0x0=3, 0x8=2, 0xC=1, which all
#     start at elevation 0, so the bug is invisible there). The header name
#     @+4 equals the file name on 72/72 — read it to its NUL TERMINATOR, not by trimming trailing
#     NULs: CAVES.MAP has authoring leftovers after the terminator and a trim yields "CAVES.MAP AP".
#     ⚠⚠ A fixed-width string field is NUL-PADDED or NUL-TERMINATED and you must measure WHICH —
#     the two want opposite code and both fail invisibly on a console. Redguard's MAIN.SFX banner is
#     the padded case (TrimEnd() does NOT strip NULs, so it needs TrimEnd('\0')); this is the
#     terminated case, where TrimEnd('\0') is exactly wrong. Both bugs were found on 2026-09-06.
#     ⚑ A tile word's LOW 12 BITS index ART\TILES\TILES.LST 0-BASED (the renderer builds the art id
#     from tile & 0xFFF, never through a prototype; ⛔ NOT PROTO\TILES\TILES.LST 1-based, which draws a
#     third of the floors with the wrong tile); bit 12 is a flag (cleared on roofs by the loader, a
#     floor cell carrying it is skipped). ⛔ The old "LAGUNRUN has 257 stray roof words" was that flag:
#     2,120,150 of 2,120,150 non-empty words resolve to a shipped FRM. The five script lists and the
#     OBJECT section (three per-elevation counts, present or not; FalloutMapObject) ARE decoded.
#     ⚑⚑ A CRITTER's art file is <base><first><second>, the WEAPON (or series) letter FIRST (FalloutArtId; read in
#     the CD executables, the same code in both games: letters FALLOUTW.EXE 0x418a78 / FALLOUT2.EXE 0x419314,
#     art_get_name 0x418b8c / 0x419428, the alias 0x4190c4 / 0x4199d4, art_id 0x419258 / 0x419c88; the letters and
#     art_get_name are 0x70 higher in the installs' FALLOUTW.EXE, 0x418ae8 and 0x418bfc, the second inferred). Weapon
#     letter 'c' + code (1 = d) on animations 0 and 1, 0x0D (e; an unarmed) and the armed series 0x26-0x2F ('c' +
#     code - 0x26; none unarmed); 0x12 dm / gm / as; the b series 0x14-0x23 b + 'a'..'p'; 0x24 ch, 0x25 cj, 0x40 na;
#     the r series 0x30+ r + 'a'..; every other code a + 'a' + code; a weapon code above 10 names no file. Animations
#     0x1B 0x1D 0x1E 0x21 0x37 0x39 0x3A 0x40 take the ALIAS line (the number after the .LST line's comma). The
#     rotation field (bits 28-30) is the direction PLUS ONE and names .fr<field - 1>; art_id sets it only for
#     0x14-0x23 but 0x21 (the caller read, FUN_0041299c, passes rotation + 1), trying that file, then .fr0, then
#     .frm. ⛔ NOT animation letter first: that names an unarmed animation for an armed critter (ab, animation 1, for
#     weapon 1) and only <base>aa above 0x12. Measured over the CDs' maps: the game's name exists for 1,095 of 1,095
#     and 2,451 of 2,451 placed critters; the old rule drew 275 and 377 of them from another file (177 and 368 fell
#     back to <base>aa, 39 and 75 of those in the r series; 98 and 9 drew an unarmed animation counted as found).
#     CRITTER.DAT splits ONLY the b series (495 stems on each CD); no retail file is named *AA.FR?. Every critter
#     prototype (312, 483) stands unarmed, so portraits do not change. An entry without a comma aliases to a default
#     critter's line (hmjmps, hmwarr), which FalloutArtId does not apply: only line 0 reserv lacks one. ⚠ Not read:
#     what the map loader does with a stored split-series id (no retail map stores one) and what the game draws when
#     the named file is absent (FalloutArtId names no stand-in).
#     ⚠ Fallout 1 Steam (2023-6-13): its 25 placed children (line 27 nachld, PIDs 0x0100002A and 0x010000C7, 8
#     maps) name nachldaa.frm, which its DATs lack (NACHLD art only BN, NA, RH, RJ, RK; the CD has 106 with AA):
#     nothing is drawn, as at the base, and their dots stay in the always-visible layer. The game names no other file.

#   Fallout 1 AND 2 (pass the INSTALL root — assets are in the DATs, not loose) synthesize FPRO, one
#   per prototype: FO1 4,306 (242 items / 312 critters / 908 scenery / 1,176 walls / 1,622 tiles /
#   46 misc), FO2 7,650 (531/483/1,851/1,633/3,102/50). Each carries its name and description
#   resolved from the family's PRO_*.MSG, plus art
#   FID, light, flags, script, subtype and material, and an item's or critter's statistics (below). FormIDs need no
#   hashing: domain 0x50 + the family byte, index = the PID's own 24-bit index, unique by construction.
#   ⚠ The critter record is 412 B in FO1 and 416 (0x1A0) in FO2 — but TWO of FO2's own critters
#   are still 412, so the size is a SET, never a per-game constant. Every other size matches.
#   ⚠⚠ A prototype is addressed through its family's .LST, NEVER by file name: the PID's low 24 bits
#   are a 1-BASED LINE NUMBER there and that line names the file. `<pid>.PRO` is wrong for 1,151 of
#   the 4,306 (886 scenery alone). Resolution goes through the layered mount, so loose DATA\ shadows
#   CRITTER.DAT shadows MASTER.DAT exactly as the game resolves it.
#   ⚠ .MSG ids are NOT unique — 14 are duplicated with different text across the 27 game files, and
#   the LAST occurrence wins (PRO_SCEN 85400 "Sign" + 85401 twice settles it: only the second 85401
#   reads as Sign's description). Prototype name is text id N, description N+1.
#   ⚑ The original CDs (1997-9-30, 1998-10-22) are installs since `4571c74d0`: their root holds the DATs, and each CD
#   stores its executable uninstalled as PROGRAM\WIN\FALLOUTW.___ or FALLOUT2.___ (and PROGRAM\DOS\FALLOUT.___), plain
#   PE and MZ images that the install markers name and nothing reads (GameProfiles). Explore's own path opens either CD
#   as its game, its world adapter lists the census of 72 and 155 maps, and its records hold FPRO prototypes (opt-in
#   FalloutWorldRetailTests.Cd_ThroughExplore_IsDetectedAndListsTheCensus, in the detection group's 26 of 26; the CDs'
#   FPRO counts are printed, not pinned, and not recorded here). The commit was built and tested by the Bethesda session
#   in its own build clone (at `15f240509` with the Shared pin `883b8248` and its eight packages applied together;
#   build.ps1 -Full -AnalyzerProfile Development, both targets, 0 errors; the default suite 42,316 tests, 32,588 passed,
#   0 failed, 9,728 skipped), not by the integrator; the Full analyzer profile was not run. A CHD image of either CD is
#   refused as an install, because the world adapter and record synthesizers read a directory, and Explore opens it as a
#   plain archive (Read; not run). Nobody has opened either CD in the app.
# Fallout 1/2 SAVE.DAT (Core/Formats/Fallout/FalloutSaveFile + FalloutSaveBody)
#   One BIG-endian header serves both games; +0x18 is 0x00010001 (FO1) or 0x00010002 (FO2).
#   ⚑ TWO oracles outside the file: the real-world date at +0x5B == the file's own mtime, and the
#     IN-GAME date at +0x65 == the game's published campaign start (FO1 5 Dec 2161, FO2 25 Jul 2241).
#   ⚠⚠ The in-game date is MONTH-then-DAY, the REVERSE of the real-world date. Only the FO2 save
#     settles it (its pair is 7 and 25; 25 cannot be a month) — FO1's 12/5 works either way round.
#   The in-game clock at +0x6B is 264,861 (FO1) and 315,657 (FO2). ⚠ Both were once published 512
#     low (0x0A9D transcribed as 0x089D) and the wrong value reached a test vector. The UNIT is not
#     established; the tail records step by 10 from 6 above it.
#   ⚠⚠ THE THREE FIXED-WIDTH NAME FIELDS (player +0x1D/32, save +0x3D/30, map +0x73/16) ARE READ TO
#     THE FIRST NUL, and whether the engine PADS or TERMINATES is NOT established — the retail bytes
#     cannot say, because every byte after the terminator is zero in all three fields of BOTH saves
#     (they end at 3/4/10 and 9/9/12). First-NUL is the CONSERVATIVE choice, not a measurement: it
#     agrees with the padded reading whenever the padding is NUL and never emits junk. ⛔ Do not
#     record it as measured (the doc did, while the code did the opposite thing) — a fixture whose
#     field carries junk after its NUL is what would settle it, and a test in each game watches for
#     exactly that. Contrast FalloutMapFile's name field, which CAVES.MAP's leftovers DO settle.
#   Preview thumbnail: 224 x 133 8-bit COLOR.PAL indices at +0x83, ending 0x74E3 in both games —
#     fixed by the file, not by arithmetic: exactly 131 NULs follow, ending one byte before the
#     globals array. ⚠ FO1's last 224-byte row is not picture (its last byte is 0); FO2's is.
#     ⚑ Read in the programs (2026-12-17, CLASSIC-SAVE-PICTURES): both read and write it as ONE 29,792-byte block
#     (0x7460). FALLOUTW.EXE's load and save screens draw all 224 x 133, so FO1's odd last row shows as a band;
#     fallout2.exe's draw the top-left 223 x 132 at a pitch of 224; the high-resolution patch builds the same. The
#     palette is COLOR.PAL as the loader (0x4c046c) leaves it: an entry with any part over 63 is 0, 0, 0 (index 0 and
#     229..255 in retail), NOT the sprite rule's transparent 0 and white sentinels. The cycle then fills 229..253 from
#     its tables (8-bit at FALLOUTW.EXE 0x504e40 and fallout2.exe 0x518440, kept >> 2, every phase starting at 0) and
#     254 with red 4 of 63; a still shows that first step (FalloutScreenPalette). `save report` writes it as
#     screenshot.png (ClassicSavePicturesRetailTests, FalloutScreenPaletteTests).
#   ⚑⚑ Globals at 0x7567: N big-endian int32 in VAULT13.GAM declaration order, N = the .GAM's own
#     count (618 in FO1, from MASTER.DAT — not stated in the save). 618/618 equal its initials.
#   ⚠⚠ EXACTNESS is what pins that, NOT a score: 586 of the 618 initials are ZERO and zero is
#     endian-symmetric, so BE one byte off scores 566-586/618 (measured 571/566/586/572 at
#     0x7563/0x7566/0x7568/0x756B) and a LITTLE-ENDIAN read at the right offset scores 586/618. The
#     exact 2,472-byte BE pattern occurs at 0x7567 and 0x7F23 and nowhere else; the LE pattern
#     nowhere. ⛔ Do not say "a wrong reading scores near zero" — it survived a round in the test
#     file after being banned in the production doc, which is exactly how a weaker test gets in.
#   ⚠⚠ The array is stored TWICE and a START-OF-GAME SAVE CANNOT PROVE THAT — the control is the
#     MID-GAME FO2 save, where exactly 5 of 696 globals differ from patch000's VAULT13.GAM initials
#     (GVAR_PLAYER_REPUTATION 15, GVAR_TOWN_REP_ARROYO 65, …) and the block still appears twice.
#     Between the copies: the visited-map list (a count byte then that many NUL-terminated .SAV
#     names, which ARE the sidecars on disk; exactly one hit per file). ⚠ The count's FIELD WIDTH is
#     not settled, so the reader locates the list by its names.
#   ⚑⚑ Then a u32 = the UNCOMPRESSED AUTOMAP.SAV length: FO1 2,218 (plain file), FO2 10,449 (a
#     4,160-byte gzip that inflates to 10,449). ⚠⚠ Once recorded as REFUTED because FO2's automap
#     was measured on disk WITHOUT inflating it. INFLATE BEFORE YOU MEASURE.
#   ⚑ Player stats: 35 int32 at 0x8BF8 LOCATED BY CONTENT — eleven published derivations (HP
#     15+ST+2*EN, AP 5+AG/2, AC=AG, melee ST-5, carry 25*ST+25, sequence 2*PE, healing EN/3,
#     crit=LK, DR_EMP 100, rad 2*EN, poison 5*EN). ⚠ 38,200 candidate offsets (38,339 B, a 140-byte
#     window, bound at <= len-140), of which the primaries-in-1..10 pre-filter alone leaves TWO, so
#     the eleven separate 1 from 2 on FO1; on FO2 25 pass the pre-filter and ⛔ ZERO pass the eleven
#     — FO1-only until an FO2 fixture explains it.
#   ⚠⚠ .SAV SIDECARS: FO2 GZIPS THEM, FO1 DOES NOT. Route on the 1F 8B magic
#     (FalloutSaveFile.TryReadSidecarMap), never on the game or the extension. They are ordinary
#     Fallout MAPs (version 19 / 20) whose +4 name field equals their own file name. AUTOMAP.SAV is
#     not a map in either game and is refused on its leading dword — but it follows the same
#     compression rule as the maps beside it.
#   ⚠ +0x6F (35 / 4) is UNDECODED. FO2's DATA/MAPS.TXT gives [Map 004] map_name=arvillag against
#     that save's 4 and its ARVILLAG.sav — one agreeing point, so nothing is exposed. FO1 has no
#     oracle: no MAPS.TXT in MASTER.DAT, and FALLOUTW.EXE's only table naming V13ENT is the
#     city-entrance table, whose index 35 is HOTEL.MAP.
#   ⛔ Everything else is handed back as .Body: the byte at 0x7566, +0x61, the 35 zero int32 after
#     the stat block, skills/perks/inventory/party, and 19 twenty-byte tail records from 0x8ECC
#     (time, 3, small, PID family byte 4, 0) after which the STRIDE BREAKS. ⚠ "~89 records to EOF"
#     is refuted — 62 of those 89 have a zero first word and 3 bytes are left over.
```

## Notes that followed `export scripts` in the command list

```text
#   Fallout 1 AND 2 compiled scripts (.INT; Core/Formats/Fallout/Scripts; `b9f6c7cae`, package F12-SCRIPT-READ): `export
#   scripts "<install or its DATA folder>" -o <dir>` writes one STATEMENT listing per script, <stem>.txt, new files only
#   (952 Fallout, 1,443 Fallout 2): its first line names the file, the game and the opcode table; then its SCRIPTS.LST
#   line, its message list, every condition found, the init code and each procedure, one line per statement as an
#   expression with each constant named (giq_option(4, 221, 103, Node002, 50); a procedure, an identifier, a string, a
#   jump target, a message text, an option's target and Intelligence), ifs, whiles, jumps and returns as lines, the raw
#   word only for the four opcodes whose effect is not settled; a value the stack does not hold shows "?", only at the
#   broken scripts below. `--overwrite`, `--build-label`, a `--decompiled` other than missing and a FormID `--id` are
#   refused for it (FalloutScriptExport); `--id <stem>`, `-f` and `--ext` work. 65,774 statements in the bodies of the
#   1997 CD (2,960 in the init code), 273,936 on the 1998 CD (3,608), 65,800 and 272,937 in the Steam installs. The
#   format and both opcode tables were read in FALLOUTW (the 1997 CD) and FALLOUT2 (the 1998 CD) and checked by a second
#   reader on 2026-11-20 (TestOutput/matrix-plan-20261116/F12-INT, REPORT.md and VERIFY.md); no implementation of the
#   format was opened. A count of 273,738 published with the format reading is not reproduced by that reading's own
#   reader (198 apart, cause not found). Nothing in the GUI changed with it; Explore > Assets lists a script since
#   F12-TEXT (the last section, "Notes on Fallout 1 and 2 text").
#   ⛔⛔ THE GAME DECIDES THE OPCODE TABLE AND THE FILE DOES NOT SAY WHICH GAME IT IS: no magic, no version. 7 of the 340
#     values (80B2, 80CF, 80E1, 80E2, 80E5, 80E6, 8109) name another function in each game, and the Fallout 2 table over
#     Fallout scripts is SILENT: 18 call sites change names (barter_offer becomes wm_area_set_pos, barter_asking
#     set_exit_grids) and only two short calls appear, the kind a broken script shows anyway. So the game comes from the
#     INSTALL (ClassicGameLocator), every reader takes it as an argument, a lone .INT is refused, and a header line
#     lists the game-bound values a script uses. The reverse error is loud (731 short calls over Fallout 2's CD).
#   Layout, BIG-endian: a 42-byte bootstrap identical in every script but its init operand at 0x0C; u32 N at 0x2A; N
#     procedure entries of 24 bytes at 0x2E (name offset, flags, time, condition offset, body offset, argument count);
#     at T = 0x2E + 24N the identifier table (u32 size, entries of u16 length + NUL-padded text, all lengths even, then
#     FFFFFFFF); S = T + 4 + size is that terminator; at S + 4 the string table in the same shape OR the single word
#     FFFFFFFF (830 of 952 and 451 of 1,443 scripts have no strings); then the init code (it starts at the bootstrap's
#     operand in every script), then the bodies to the end of the file. A body ends at the next DISTINCT body. ⚠ A name
#     offset is relative to T and a 9001 operand to S + 4, both pointing at the TEXT, not its length word (S + 8 misses
#     13,296 of Fallout 2's 25,639 string operands; names taken 4 bytes late miss 17,320 of 17,320 and 34,045 of
#     34,049).
#   ⚠ Procedure 0 is fourteen dots and shares PROCEDURE 1's body, not "start"'s: procedure 1 is named start in only 923
#     Fallout and 196 Fallout 2 scripts. No build sets a flag, a time or a condition offset (0x01 timed, 0x04 imported,
#     0x10 critical are read in the handlers 8005 and 8006 only).
#   Encoding: u16 words with bit 15 set, dispatched on word & 0x3FF (a clear bit 15 is "Bad opcode", an empty slot
#     "Undefined opcode"); ONLY the push family (index 1: C001 int, A001 float, 9001 static string) carries inline data,
#     a BIG-endian u32. Each executable registers 340 values, 0x8000 to 0x8155 without 807D and 807E; no value above
#     0x8155 and no sfall value occurs in the six builds (the modded Fallout 2 install's scripts use none).
#   ⚠ if (802F) pops the condition, THEN the target, and jumps when the condition is 0; while (8030) pops the condition
#     and only when it is 0 pops the target: the target is pushed ONCE, before the loop's head, and stays on the stack
#     while true. A call: push the return address, 800D, the arguments, push the count, push the index, 8005 (which pops
#     only the index; the callee's push_base takes the count), then 801A drops the result.
#   The two tables are GENERATED DATA (tools/scripts/gen_fallout_opcodes.py from
#     tools/scripts/fallout_opcode_table.json, the table derived from the two executables by our own readers), each row
#     with the evidence of its name and its effect: read in both executables, in one, from a documentation page, or ours
#     (42 Fallout and 43 Fallout 2 names are ours, 141 come from documentation pages). 802E, 807F, 808C and 8091 carry
#     NO effect (the two readers differ; no build uses them); 8086 is 5,0 and Fallout 2's 80CF 5,1 from the executable.
#     Every value but the 7 is the same function in both games: the interpreter's own moves, the comparisons and
#     arithmetic, the dialogue and message calls. Four names stand on two values each (8005 and 8006 "call", 8008 and
#     800A "spawn", 80CC and 80CD "animate_stand_obj", 80D0 and 80DD "attack"): a listing writes them with their value,
#     call_8006, spawn_800A. The handler names are data too: 24 in Fallout's table, 28 in Fallout 2's, each read from
#     its own executable; description_p_proc, which 90 Fallout scripts define, is NOT in Fallout's table.
#   ⚑ Broken scripts are read, listed and reported, never refused (Conditions on FalloutScriptFile): GATEDEMO and SAMMY
#     call start_gdialog with 4 values, GLOW4W~1 (twice) and PRISON critter_damage with 2, MITOILET (CD only)
#     set_local_var with 1; SCCOP 0x1672 passes 0 arguments to a procedure that takes 1; SURF has 68 bodiless procedures
#     and, with MIJERKY and MIJOSHLF, jumps into the bootstrap's exit_prog at 0x12; results nothing pops are counted,
#     not flagged (545 and 287 merges on the CDs). The stack walk is bounded at 400,000 states a script
#     (FalloutScriptStackWalk; the costliest, BHRNDDST, takes 153,462 in the model reader; 118,896 instructions, 485,492
#     bytes).
#   THE LIST RULE: a script's message list n is SCRIPTS.LST line n - 1 (0-based), whose stem names
#     TEXT\ENGLISH\DIALOG\<stem>.MSG (FALLOUTW 0x494934, FALLOUT2 0x4a60b4). Killian is line 46, list 47. The named text
#     exists under line n - 1 for 98.9% of listed scripts; line n scores 42.6% / 30.1% and line n - 2 42.4% / 43.0%. 3
#     Fallout lines name .SSL files (matched by stem); 68 and 195 .INT files no line names; 14 and 15 names stand on two
#     lines. local_vars= is on 959 of 960 Fallout lines once two lines' "local_ vars=" count.
#   ⛔ AN UNLISTED SCRIPT NEVER SHOWS A MESSAGE TEXT: its list numbers name OTHER characters' files (Fallout 2: 941 of
#     4,591 constant pairs of its 86 unlisted speaking scripts would get a text, every one wrong; BARRACUS list 397 is
#     GCFOLK.MSG). A listed script's text is quoted only when the list names a line and its file holds the number;
#     another listed script's list shows that script's name (list 634 #106 of ModReact).
#   ⚠⚠ THREE SCRIPT NUMBERS, THREE BASES. A MAP HEADER's word at +36 is 1-BASED with 0 for none (the loader skips a word
#     of 0 or below and takes word - 1: FALLOUTW 0x474908, FALLOUT2 0x4825b6; 6 of 72 and 6 of 155 maps hold 0, none -1;
#     word - 1 names the map's own script on 29 and 100 maps, the raw word on none). Until `b9f6c7cae` FalloutMapFile
#     read it as "-1 = none" and `classic map info` printed the raw word ("script 659", "script 0"); it is now
#     ScriptWord (raw), ScriptLine and ListNumber, and the line reads "script BroDead (list 659)" or "script none". A
#     PROTOTYPE's word (+0x1C) is 0-BASED with -1 for none, its low 24 bits the line, its high byte a type (FALLOUTW
#     0x489c04, FALLOUT2 0x499f74): Killian Darkwater's 0x0400002E is line 46, Killian.int, where the 1-based reading
#     names Jain; ScriptType and ScriptLine on FalloutProFile (the stored word unchanged). A MESSAGE LIST number is
#     line + 1.
#   Census (2026-11-20; the CDs and the Steam installs, the model reader equal to both reports): scripts 952 / 952 /
#     1,443 / 1,443 (Fallout CD, Steam; Fallout 2 CD, Steam), procedures 17,320 / 17,321 / 34,049 / 34,123, instructions
#     740,568 / 740,979 / 3,558,631 / 3,550,881, 0 undefined words. Every `if` condition (24,104 and 170,975 on the CDs)
#     and every reply, message and option call (15,386 and 37,586) builds as an expression by counting stack effects
#     backward inside a straight run (FalloutScriptExpressionReader); nothing is evaluated. Pinned by the opt-in
#     FalloutScriptRetailTests (11 of 11 passed when `b9f6c7cae` was built); default-suite tests on synthetic scripts
#     (the layout, both tables, the stack walk, conditions, statements, the listing, the export route with a lone .INT
#     refused, and the map word).
#   NOT KNOWN: what the procedure flags, time and condition offset do (never set); the 42 and 43 opcode names that are
#     ours (their effects are read); the effects of 802E, 807F, 808C and 8091; what reaction and mood values mean; other
#     languages' TEXT folders and loose gl*.int global scripts (not read: none in the installs here). The C# reader's
#     cost is not measured; the Python model read and walked all of Fallout 2's CD in about 5 seconds.
```

## Notes that followed `dialogue tree` in the command list

```text
#   Fallout 1 AND 2 conversations from their compiled scripts (Core/Formats/Fallout/Dialogue; `5c8e32894`, package
#   F12-DIALOGUE-MODEL): `dialogue tree "<install or its DATA folder>" [-q <script>] [-l N] [-o <new file>]` writes each
#   script that reaches a conversation: its steps (Start, Node, Choice), rows numbered by moment (1, 2, or 1a, 1b), each
#   row's short condition in the game's own names and the procedure it stands in, each option with its target and
#   Intelligence gate; the scripts SCRIPTS.LST does not name come last, with list and message numbers only. `-q KILLIAN`
#   writes one script with each row's whole condition chain; `dialogue stats "<install>"` prints the counts below.
#   `dialogue topic`, `npc`, `player-lines` and the other loaders say that a Fallout install is read by `tree` and
#   `stats`; every other input keeps its route, and with a Fallout folder `--load-order` keeps the plugin route
#   (FalloutDialogueRoute.TakesTree). Explore > Data > Dialogue draws the same reading (the next section); no GECK-style
#   report arm exists (a Fallout record collection has no dialogue tree). The reading is STATIC and its rules are OURS,
#   over the statements and guards of the script reader (FalloutConversationReader): nothing is evaluated, and the
#   executables were not read for these rules.
#   REACH. The roots are the procedures named in the game's own handler table (start among them; compared ignoring case,
#     none_x_bad aside). Reached: the roots, every procedure a reached one calls statically, every reached option's
#     target, and, where a reached procedure calls lookup_string_proc(fetch_global(k)), the procedures the script stores
#     BY NAME into variable k (store_global with a string). No script runs another's code. A script has a conversation
#     only when a reply or option call is reached.
#   STEPS. The Start of each reached procedure that calls start_gdialog, then every reached procedure with a line or
#     option of its own (Node); the other option targets and run-time candidates are Choice steps. A step is the
#     procedure's statements in code order with every static call entered (depth 6; a procedure already on the path is
#     not entered again; at most 600 events).
#   ⚠ MOMENTS. Lines, floats and run-time calls in walk order. Two rows are alternatives when ONE `if` on one call path
#     holds them on opposite sides (an `if` without else never makes two lines alternatives). A row's moment is 1 + the
#     highest moment of the EARLIER rows that are not its alternatives (1 when every earlier row is one); its letter is
#     its place within that moment. The first rule written for it ("join the current moment, else start the next")
#     numbered BOSLORI.boslori18's else line 2b, after a line only the then path says (184 rows in 65 steps on the 1997
#     CD, 116 in 37 on the 1998 CD); now 1a, 2, 1b. Labels: 1, 2, or 1a, 1b.
#   OPTIONS go under the last moment's lines that can be on their path; with none, under one "No new line" row. A step
#     with nothing is one "No reply follows." row. giq_option takes FIVE values (iq, list, msg, target, reaction); the
#     target is the fourth.
#   TEXTS. A string literal is its own text; a constant (list, n) takes TEXT\ENGLISH\DIALOG\<line n - 1>.MSG's text for
#     a LISTED script only; a script SCRIPTS.LST does not name shows "list L, message N" and never a text (THE LIST RULE
#     above). random(a, b), a script variable (the constants stored on the path, else anywhere), "n + (condition)" (n or
#     n + 1) and message_str parts joined with + are shown as what they are. "On this path" names only the stores that
#     can precede the row: no `if` holds them on the side opposite to the row, and a store under a guard the row lacks
#     is named with that condition ("#102 when local 1 is 1").
#   FLOATS are said by their first argument's object: self_obj the speaker, dude_obj the player, anything else another
#     object. display_msg is said by no one and is never a row.
#   NAMES come from the game's files: stat n is STAT.MSG 100 + n, skill n SKILL.MSG 100 + n, Gender 0 and 1 EDITOR.MSG
#     645 and 646 (the order is ours), game globals VAULT13.GAM by declaration order, a map variable the .GAM name only
#     when every map whose script section holds a record of the script declares that index with one name.
#   CARRIERS (FalloutCarrierIndex, built on first use, never at load): prototypes whose script word's low 24 bits are
#     the 0-based line, then placed objects through their map's script record (an object's +64 word names the record;
#     the record's program word, +12 after the type's extra words, is the 0-based line; without a record the object's
#     +68 word). The speaker's label is the first carrier's name, else the script's name.
#   Counts with a Python model of this C# on the 1997 and 1998 CDs, equal to the counts of the format reading and of a
#     second, independent port, and pinned by the opt-in FalloutDialogueRetailTests (27 of 27 passed when `5c8e32894`
#     was built): scripts with a reached conversation 283 / 468 (listed 273 / 381, unlisted 10 / 87; none reached 0 /
#     133); procedures with a line not reached 637 of 5,811 / 584 of 9,544; steps with a line 6,209 / 11,067 (one line
#     4,988 / 8,593, alternatives of one moment 926 / 2,300, a sequence 295 / 174); reached options 8,617 / 24,271 (no
#     new line 22 / 13, a run-time call 0 / 76 in 11 scripts, a float only 6 / 60, no reply 1,622 / 7,435); float_msg
#     1,118 / 3,774, display_msg 2,774 / 17,015; the list rule's text under line n - 1 for 13,948 of 14,057 / 28,047 of
#     28,098 constant pairs of listed scripts (line n 5,772 / 9,728, n - 2 5,901 / 9,731); critter map records naming a
#     script with talk_p_proc or critter_p_proc 807 of 1,033 / 2,296 of 2,324 read 0-based, 535 / 1,628 read 1-based.
#     Eleven steps (Killian01, Amber6, Barracus03 among them) and BOSLORI.boslori18 were checked by hand against their
#     statements and are pinned as text. Default-suite tests: the moment rule on BOSLORI's shape (near miss 1, 2a, 2b),
#     a store on each side of one if, the route with and without a load order, and the reader on synthetic scripts.
#   NOT KNOWN: what gsay_reply does when called twice on one path (moment 2 says only that the script runs it later;
#     FALLOUTW 0x4504d8, FALLOUT2 0x459e40 would settle it); what follows a choice whose step has no line; that a
#     comparison gives 0 or 1; which word the engine takes where a placed object's +68 word and its record differ. The
#     CLI's output is text only; the Dialogue tab draws the same reading (the next section).
```

## Notes on Explore > Data > Dialogue for a Fallout install

```text
#   Fallout 1 AND 2 conversations in the Dialogue tab (package F12-DIALOGUE-GUI): the model of the section above, read
#   on the tab's FIRST open (FalloutDialogueView: the scripts read, decoded and read for their conversations by up to
#   four threads, the carrier index on its own thread meanwhile, at most 128 scripts decoded before it is built held
#   until it is; projected in script order, so every id is the serial reading's; never when the install loads), drawn
#   by the tab's own tree with no parallel UI. The browse mode's first word reads "Script" for the two games.
#   A SCRIPT with a reached conversation is shown under its speaker's prototype name (see SPEAKERS); its listed
#     stem is the editor ID. A script absent from SCRIPTS.LST is "STEM (not in SCRIPTS.LST)" and shows list and number
#     only, never a text.
#   Its picker topics are its STEPS: each Start, then the nodes in procedure order (DialogueQuestTopicIndex orders by
#     the step's place before the name), each titled by its first row, its detail "Start" or its procedure's name.
#   A step's ROWS are its responses, numbered by moment ("1b"; the number column fits "1.27"): the speaker (the
#     script's; "The player" or "Another object" for a float over them), the constant text or the reader's words in
#     its place, and the guards as When lines with no state (a computed condition is never named in the short line).
#     The count line says "4 alternatives of one line", "2 lines, one after the other" or "5 lines in 3 moments"; its
#     Info note says the reading is static and what the numbers mean. A row without a choice ends with "Line 2
#     follows." or "No choice is offered after this line."; the footer offers the link back, never a loop-back list.
#   CHOICES. One option topic per option call (procedure, offset), shared by every row that offers it and holding its
#     target step's own row list (the same object): never keyed by its target (985 / 7,818 buttons of the CDs would
#     merge) and never excluded as a self link (164 / 303 options are offered again by the step they open). Its
#     button shows its Intelligence gate and its own short condition; every choice can be taken whatever they say. A
#     run-time call's candidates are buttons marked "candidate". Choice steps, options and candidates are in no list,
#     only in the tab's index (Back and Forward restore them), as Morrowind's Choice steps are.
#   SPEAKERS. One per listed script in NPC mode. A named critter uses its PRO text ID in PRO_CRIT.MSG. If no
#     critter has a name, use another named carrier, then the script name. The script ID distinguishes speakers
#     sharing a name, such as ACNagor and ACJordan ("Villager"). The original SCRIPTS.LST comment is in Details.
#     EVERY row of a listed script carries the speaker, so the speaker filter keeps the floats over the player and the
#     "No reply follows." rows. A script SCRIPTS.LST does not name has no carrier and no speaker row.
#   PROCEDURES WITH A LINE THAT NOTHING REACHES (637 / 584 on the CDs; the model counts 596 on Fallout 2 Steam) are
#     counted and named in a step's Details ("Not reached"), never shown as steps (decided for F12-DIALOGUE-GUI).
#   IDS are view ids, 0xFF000000 + n in build order (FalloutDialogueIds): no record is made and no record id is taken;
#     the rows live only in the tab's tree (never in Dialogues, GenericRecords, stats, list, show or diff), and the
#     words are built in the catalog of the first open (a language change shows once the install is opened again).
#   The C# FalloutDialogueViewRetailTests confirmed the design model's counts on the Fallout CD and Steam builds
#     and the Fallout 2 CD and Steam builds. In that order, the view contains 283 / 283 / 468 / 468 scripts (listed 273 / 273 / 381 / 381); picker steps 5,518 / 5,519 / 9,445 / 9,434;
#     choice steps 1,232 / 1,232 / 2,711 / 2,724; option topics 8,617 / 8,618 / 24,271 / 24,274; rows 9,573 / 9,577 /
#     18,812 / 18,888; speakers 273 / 273 / 381 / 381.
#   NOT KNOWN, and said so in the tab: what a second line on one path does (a higher number says only that the script
#     runs it later); what follows a step with no line ("No reply follows.", never "ends the conversation").
```

## Notes on Fallout 1 and 2 records: scripts, message files, prototypes

```text
#   Fallout 1 AND 2 scripts and message files as records (Core/Formats/Classic; package F12-SCRIPT-RECORDS): the
#   install loads its prototypes (FalloutRecordSource, unchanged), then through ONE FalloutScriptInstall its scripts and
#   message files (FalloutInstallRecords). Records > Quests & Dialogue > Scripts and Message Files, World Objects >
#   Prototypes (FalloutRecordCategories; before, every Fallout record sat under "Other Records"); `stats`, `list -t
#   FSCR`, `show Killian`, `diff` read them.
#   FSCR, one per compiled script the install resolves (SCRIPTS\*.INT, winning copy) AND one per name SCRIPTS.LST gives
#     that no layer ships, so every line of the list stands on a record and every script word names one: 952 + 62 =
#     1,014 on both Fallout builds, 1,443 + 40 = 1,483 on both Fallout 2 builds (tools/m1_census.py of the package, the
#     four builds of Sample/Builds). Domain 0x56: a listed script takes its FIRST line's list number (Killian line 46
#     is 0x5600002F); an unlisted one (68 / 195) 0x800000 + the 23-bit hash of its stem; a hash another stem took steps
#     to the next free index, in stem order, and the record names the stem it met (none in the four builds; this is
#     the one ClassicNameHash user that renumbers instead of failing, and says so in the record). The record keeps its
#     lines as stored ("46: Killian.int ; ..."), its layer's name (master.dat, patch000.dat, the loose DATA) and its
#     BYTES (3,492,074 / 3,493,766 / 15,453,054 / 15,447,038; bound 32 MiB an install, 1 MiB a script).
#   ⚠ COST: EVERY .INT AND .MSG IS READ AT EVERY OPEN (inflated from its DAT: 3.5 / 15.5 MB of scripts, 2.0 / 4.2 MB of
#     message files, through a second mount after the prototypes'), and the bytes and entries stay for the session; only
#     the DECODING waits for the view. Two warmed Build 89 measurements on the original Fallout 2 CD built 9,966
#     records. The full load took 699 and 1,118 ms against 391 and 626 ms for prototypes alone, allocating 160 MiB
#     on the measuring thread in both runs. The first run used a single-processor runtime and a 768 MiB managed heap
#     limit. Its 1,483 script detail models took 16.838 s. The slowest was dcAtkSlv at 565.7 ms. With ordinary GC
#     settings, the models took 11.060 s and BHRNDDST (485,492 bytes) was slowest at 454.8 ms. These timings cover
#     building Records data. Window drawing occurs afterward. TheLoadCostOfTheScriptAndMessageRecords and
#     TheViewCostOfTheScripts repeat the measurements on the local installation.
#   The view decodes the one script shown: its Conversation (the conversation reader's reading of that script: steps,
#     procedures with a line and how many are reached, those nothing reaches, floats outside steps, message-window
#     lines), its Procedures, the Messages its reply, option, float and message-window calls name (each list and number
#     once, its text by the list rule), the statement listing export scripts writes (cut at 2,000 lines), its message
#     files and the prototypes that carry it as links.
#   ⚠ THE VIEW HAS NO MOUNT: SCRIPTS.LST is read back from the script records' lines (FalloutScriptList.FromLines) and
#     the message files from their records (FalloutMessageFile.FromEntries). A list rebuilt from the SHIPPED scripts
#     alone misses 62 / 40 lines (Fallout's 1dedgul1, JunkDemo; Fallout 2's Test2, ChopShop), and a call naming one
#     would read "no SCRIPTS.LST line" where the file says the .MSG is not shipped: that is why unshipped names are
#     records. The opt-in FalloutInstallRecordsRetailTests parses each record's own bytes and compares every script's
#     listing both ways. Edge: an install with NO SCRIPTS.LST writes a different listing header from the records (an
#     empty list there, none in the install's context); every build here ships one.
#   "Open in the Dialogue tab" only where the Dialogue tab shows the script (a reply or option REACHED: 283 / 468 on
#     the CDs), never on the view's cost rule (any reply or option instruction), which would give a dead link to the
#     scripts whose replies nothing reaches (0 / 133). The link is no record: 0xFE000000 + the record's index
#     (FalloutScriptRecordIds), which the Dialogue view registers for the script's first step when it is built (a
#     Fallout install's records are 0x50 to 0x57, the view's ids 0xFF). The Dialogue tab's Details link each row's
#     Script back to the record.
#   FMSG, one per .MSG file of a folder under TEXT\ENGLISH (the owner's answer of November 23, 2026: per file): 648 /
#     649 / 833 / 834 (DIALOG 621 / 621 / 802 / 802, GAME 27 / 28 / 31 / 32). Domain 0x57, the 24-bit hash of
#     FOLDER/STEM (ignoring case). EditorID FOLDER_STEM with the folder UPPER-CASED and the stem as stored, since one
#     install may spell a folder two ways (tools/m5_folder_case.py): Fallout's DAT1 stores upper case
#     (TEXT\ENGLISH\DIALOG\KILLIAN.MSG, DIALOG_KILLIAN); Fallout 2's master.dat stores text\english\dialog\ACBrahmn.msg
#     (DIALOG_ACBrahmn) and the Steam patch000.dat Text\English\Dialog\dcMom.msg (DIALOG_dcMom; 14 Dialog and 3 Game
#     files win from it there). Every entry is a field in file order, a repeated number's later copies "113 (2nd)" (39
#     entries in 12 files / 39 / 734 in 22 / 729), and the speech field apart as "113 speech", shown BESIDE THE NUMBER
#     ("101, speech tw_101"), never in the text: 142 / 331 texts themselves begin with a bracket. Entries 36,190 /
#     36,407 / 69,119 / 69,214; the largest DIALOG files OBJ_DUDE (869) and NCPROSTI (1,273), the largest file COMBATAI
#     (4,587 / 3,537): every entry is kept and `show` prints them all; the Records panel draws a list 100 rows a
#     page, with Previous, Next and a filter over the whole list (4 Fallout and 9 Fallout 2 files pass 1,000).
#   A PROTOTYPE's Script row is a link: its word's low 24 bits are a 0-based SCRIPTS.LST line (31 / 31 / 86 / 87
#     prototypes carry a word, every one naming a record); the stored word stays beside it with its type byte.
#   An item's and a critter's STATISTICS are read (F12-PRO-STATS), as FALLOUTW.EXE and fallout2.exe read them (one
#     layout, big-endian). An item stores size, weight, cost and its inventory FID (-1 or type 7) at +40 to +55, then
#     ONE BYTE of sound code at +56 (an ASCII digit or letter), so its kind's numbers start at +57, off the four-byte
#     grid: armor (AC, the 7 resistances, THEN the 7 thresholds, perk, male and female FID), container (capacity, open
#     flags: bit 0 picks the opener's animation 10, else 11), drug (3 statistics; amounts at once; a delay and
#     amounts; a delay and amounts; addiction chance, perk and delay; times in game minutes), weapon (animation,
#     damage range and type, two ranges, projectile PID, ST, two AP costs, critical failure table, perk, burst rounds,
#     caliber, ammo PID, magazine, then a sound byte of its own), ammo (caliber, rounds, AC and DR modifiers, damage
#     multiplier and divisor), misc (ammo PID, caliber, charges), key (code). A critter stores from +32 its head FID,
#     AI packet, team, critter flags, 35 base statistics, 35 bonus, 18 skill points, body type, experience, kill type
#     and, in a 416-byte record only, a damage type. Items 242 / 531 (by kind 9/77/14/43/16/77/6 and
#     16/115/28/110/25/229/8), critters 312 / 483; opt-in FalloutProStatsRetailTests pins every number of the four
#     builds against an independent Python reader (TestOutput/matrix-plan-20261116/F12-PRO-STATS/oracle).
#   ⚠ A drug whose first statistic is -2 changes ONE statistic, its second, by a random amount between its amounts 0
#     and 1 (the stimpak's 10 to 20 Current Hit Points); its third uses amount 2.
#   ⚠ A weapon's attack modes are the extended flags' low two NIBBLES (1 punch, 2 kick, 3 swing, 4 thrust, 5 throw,
#     6 single, 7 burst, 8 continuous); 0x100 is a big gun, 0x200 two-handed. The skill of an attack (FALLOUTW.EXE
#     0x46ab30, fallout2.exe 0x478280): Unarmed, Melee or Throwing by mode; a shot Energy Weapons for laser, plasma or
#     electrical damage, else Big Guns or Small Guns by the flag (a flamer's fire is no energy).
#   ⚠ A critter's statistics are shown as the game uses them: base plus bonus held within the game's limits
#     (FALLOUTW.EXE 0x49c4c8 with its table at 0x507ed4, fallout2.exe 0x4aef48 and 0x51d548, 24 bytes a statistic).
#     285 / 461 critters store an EMP resistance of 500, which counts as 100. The limits differ: Fallout 2 caps Hit
#     Points 999 where Fallout sets none, lets Better Criticals reach -60 and stops the radiation and poison
#     resistances at 95. A skill of a critter that is not the player (FALLOUTW.EXE 0x498388, fallout2.exe 0x4aa558,
#     tables 0x507aa4 and 0x51d118, 44 bytes a skill) is its start, its statistics times its factor, and its points;
#     Fallout HALVES the product of two statistics and Fallout 2 does not; the most is 200 and 300.
#   Critter flags as fallout2.exe tests them: 0x2 no barter (both games: PROTO.MSG 903), 0x20 no steal, 0x40 no
#     drop, 0x100 no decay, 0x200 no healing, 0x400 cannot be hurt, 0x800 body not flattened, 0x1000 fixed death
#     animation, 0x2000 reach of two hexes, 0x4000 no knockback; Fallout's critters hold no bit but 0x2.
#   Names come from the install's own files: PROTO.MSG (materials 100 + n, item kinds 150 + n, scenery kinds 200 + n,
#     calibers 300 + n, body types 400 + n, kill types 450 + n in Fallout and 1450 + n in Fallout 2), STAT.MSG and
#     SKILL.MSG (100 + n), PERK.MSG (101 + n), EDITOR.MSG 645 and 646 (gender) and DATA\AI.TXT, whose sections name
#     the packets by packet_num (95 / 187; every critter of both CDs names one). PROTO.MSG 250 + n holds identifiers
#     (normal_dam), so the damage types and attack modes are our words.
#   NOT DONE: a scenery prototype's numbers after its kind; placed objects as a script's carriers (the Dialogue tab
#     names them; the maps are read there, not at load);
#     the map inspector's Script row by name; which copy of a repeated message number the game takes (BMT takes the
#     last; the view lists every copy).
```

## Notes on Fallout 1 and 2 text: `classic text` and the Assets previews

```text
#   Fallout 1 AND 2 text (package F12-TEXT): `classic text "<install or its DATA folder>"` prints every message file of
#   a folder under TEXT\ENGLISH (DIALOG and GAME in the shipped builds; FalloutTextDump, the message-file records' rule:
#   a path of exactly four parts ending in .MSG, so DIALOG\SUB\x.MSG and DIALOG\x.TXT are not message files), the
#   winning copy through the install's mount (the loose DATA / data folder first, then the DATs in the profile's order:
#   Fallout's CRITTER.DAT, MASTER.DAT; Fallout 2's f2_res.dat, patch*.dat, critter.dat, master.dat), in path order
#   ignoring case. Each file: its path, "entries: N; from <layer>", then one line per entry in file order, its label
#   (the number; a repeated number's later copies "113 (2nd)", the records' keys; a speech field beside the number,
#   "101, speech tw_101", never in the text) and its text, a text's further stored lines indented beneath it.
#   -f prints every entry of a file whose path holds the filter, else the entries whose label, speech field or text
#   holds it, ignoring case (a file with none prints nothing); -l counts entries; -s text or all prints them, any other
#   source nothing ("0 entries shown."). Before, the game switch's default arm refused both games ("does not read
#   Fallout2 yet", exit 1); an archive of a Fallout install (a PKZIP holding its markers) is told to pass the
#   directory. A single .MSG is NOT read by name (refused with the list of what is read): pass the install. The
#   command's help texts still name only the other games (changing an existing resource value was not staged).
#   Explore > Assets routes a .MSG and a .INT, by name and the source's profile with no byte read, from a Fallout or
#   Fallout 2 install AND from any source opened without a classic profile: a plain folder, an archive opened by itself
#   and a modern game's Data folder all open with none (AssetBrowseSession.OpenFolder and OpenArchive,
#   BethesdaBrowseSource's Data folders), and so does a Fallout install's loose DATA folder, which Explore's planner
#   opens as a plain folder.
#   (A DAT that lies inside its install is opened by the planner as that whole install: ClassicSourceProbe places it.)
#   Whether such a source belongs to a Fallout install is a disk question, so the surface answers it after its read,
#   off the window's thread:
#     A .MSG is a TABLE (AssetPreviewSurface.Messages, FalloutMessagePreviewSource): Number, Speech file and Text
#     columns, every entry in file order with every copy of a repeated number, a "Filter lines" box (label, speech field
#     or text, ignoring case, trimmed) and the count beside it, "Lines: 243" or "Lines: 23 of 243"; the box is emptied
#     for each file. In a source without a profile a file of which no entry reads (an Outlook .msg) shows the
#     no-preview line as before.
#     A .INT is its STATEMENT LISTING (AssetPreviewSurface.ScriptListing, FalloutScriptPreviewSource), export scripts'
#     listing written with an INSTALL's game: the source's profile (the source's mount gives SCRIPTS.LST and the message
#     files), else the Fallout install found around the source's path (FalloutScriptInstall.TryLocate: a loose DATA
#     folder, a file inside the install; that install's own mount, opened for the one listing, gives the context), with
#     message texts by the list rule, cut at 2,000 lines with a last line counting the rest, as the record view cuts it.
#     With no install around it a Fallout script (its tables locate and its 42-byte bootstrap is the standard one, both
#     game-free) is NOT listed: the pane says "This file does not say its game. Open it inside its install." (the game
#     decides the opcode table, above); any other file under the name shows the no-preview line as before.
#     Another game's install keeps its routes for both extensions. A .MSG and a script are read within 1 MiB (the
#     largest shipped: COMBATAI.MSG 172,423 bytes, BHRNDDST.INT 485,492).
#   Census (TestOutput/matrix-plan-20261116/F12-TEXT/measure/m1_msg_census.py, a read-only Python reading with its own
#     DAT readers, 2026-12-01), Fallout CD / Steam, Fallout 2 CD / Steam: DIALOG 621 / 621 / 802 / 802 files and 23,126
#     / 23,126 / 49,883 / 49,886 entries (DESIGN-F12's R9 on the CDs reproduced); GAME 27 / 28 / 31 / 32 files and
#     13,064 / 13,281 / 19,236 / 19,328 entries; the installed Steam games (modded) count as the corpus's Steam builds.
#     KILLIAN.MSG (from MASTER.DAT on every Fallout build): 243 entries, 23 holding "Gizmo" (106 to 1123); `classic text
#     -f Gizmo` prints 261 entries in 33 files on each Fallout build and 6 in 5 on each Fallout 2 build. Pinned by the
#     opt-in ClassicTextFalloutRetailTests; default-suite tests on synthetic installs (FalloutMessageLineTests,
#     FalloutTextDumpTests, FalloutTextPreviewSourceTests, ClassicTextFalloutTests, the routing in
#     AssetPreviewRoutingTests). Not yet looked at in the app window.
#   NOT KNOWN: which copy of a repeated number the game takes (every copy is shown, as in the records); whether the game
#     reflows a text's stored line ends (they are shown as stored).
#   Other languages: classic text and the records read only folders under TEXT\ENGLISH, but Explore > Assets shows ANY
#     .MSG of the install as its table, so also the Fallout Steam build's TEXT\FRENCH and TEXT\SPANISH (649 and 653 .MSG
#     files) and the one SCRNSET.MSG that Fallout 2 Steam's f2_res.dat holds under each of TEXT\CHT, FRENCH, GERMAN,
#     ITALIAN and SPANISH (F12-TEXT-GLYPHS measure/g10). Since F12-TEXT-GLYPHS these read through FalloutText as well:
#     French 0x9C (50 times) is œ (U+0153) where it was U+009C; the one French 0x80 (SCRIPT.MSG 22, "C'est bon. \x80a
#     marche!") reads \x80, FONT1 having no glyph there; 4 French and 4 Spanish texts get back the ellipsis the trim
#     cut; and TEXT\CHT's SCRNSET.MSG, another encoding and not FONT1 text, shows FONT1's characters with \xAD and \xB8
#     among them (measure/g12).
```

## Notes on Fallout 1 and 2 text: the font's glyphs

```text
#   ⚠⚠ Fallout 1 AND 2 text is NOT a code page (package F12-TEXT-GLYPHS, FalloutText): the games draw it with their own
#   fonts at the DAT root, named by the executables' "font%d.aaf" and "font%d.fon". FONT0-4.AAF: "AAFF", four BIG-endian
#   u16 (the first is the cell height), 256 descriptors (u16 width, u16 height, u32 offset), then one byte per pixel (0
#   to 8), each glyph BOTTOM-aligned in its cell. FONT0-3.FON and FONT5.FON: little-endian, 128 slots, so NOTHING above
#   0x7F, 1 bit per pixel. Both layouts tile every file exactly (measure/g2; read from the bytes, no other reader).
#   All six installs (both CDs, both corpus Steam builds, both installed Steam games) ship ONE FONT1.AAF (12,844 bytes,
#   SHA-256 fc731999d879d1cba4e33d70afc7771a5acd571687d7d8e0ec5a99b26aecba54), the 9-row font that draws above 0x7E
#   (FONT0.AAF, also 9 rows, draws nothing there); FONT2-4.AAF (16 to 24 rows; the Fallout Steam build's FONT3 and FONT4
#   differ from the CDs') draw only letters and a few marks there.
#   FONT1.AAF's slots follow PRE-1998 Windows-1252: its empty slots (width 0) are exactly 1252's unassigned 81 8D 8F 90
#   9D, plus 80 8E 9E (the euro sign and the z-carons, added to 1252 later), A0 and FF; every other slot from 0x82 but
#   8A, AD and B8 (below) draws its 1252 character (sheet: measure/g3b_glyph_sheet.out.txt). ⚠ 0x85 is the ELLIPSIS,
#   three of the font's own '.' a pixel apart. Read as Latin-1 it was U+0085 NEXT LINE: a line break in mid-sentence
#   (look b74, NCPROSTI.MSG 150 "You see a" / "lady of the evening") and .NET white space, so the trim cut it off 42
#   Fallout and 916 Fallout 2 text ends (four Fallout 2 texts, the ellipsis alone, read as empty). Code page 437, which
#   the readers' old comments named, would make it an accented a. The English .MSG texts hold only 85 (106 in 86 Fallout
#   texts, 3,003 in 2,350 Fallout 2 texts), 91, 92, 95 to 97, BD, E7, E9 and EF; B0 and B1 sit in comment banners only;
#   93 and 94 occur in no file (measure/g4, g5, g8).
#   NOT SETTLED, written "\xNN" (two upper-case hex digits; ShadowkeySimkinLines' form for a control character): bytes
#   below 0x20 but TAB, CR and LF (kept as stored: CR and LF the stored line breaks, TAB as the Latin-1 read kept it; no
#   field of any shipped .MSG, in any language, holds an inner TAB or other control byte, measure/g12); 7F; the ten
#   empty slots; and three slots drawn as ANOTHER character: 8A (bit for bit 9A's lowercase s with caron), AD (bit for
#   bit 96's dash, where 1252's soft hyphen draws nothing) and B8 (bit for bit the comma). Shared drawings that fit
#   their character keep it (82 is the comma's drawing for the low quote; CC to CE are EC to EE's; D8 is the slashed
#   zero; 'I' is 'l'). The C0 slots 13 to 15 draw a box and 18, 19 arrows, written \xNN all the same. No English text of
#   the six installs holds an unsettled byte.
#   ONE DECODER: FalloutMessageFile.ReadEntries (every .MSG reader: the records, prototype names and descriptions, the
#   Dialogue view, script listings, classic text, the Assets table, MAP.MSG), which reads the grammar on the bytes with
#   ASCII white space only; FalloutScriptTable (identifiers and strings: no byte from 0x80 in any script, 156 line feeds
#   in Fallout 2 strings); SCRIPTS.LST comments; a save's player and save names. Three of these are keys as well: a .MSG
#   speech field (a speech file's name), the .INT identifiers (procedure and variable names, which string literals are
#   matched against) and Fallout's MAP.MSG map file names. They are decoded with the rest of their tables, and every
#   shipped byte there is printable ASCII, where the decoder is the identity, so nothing changes (measure/g5, g7). Not
#   decoded, kept byte for byte: the .LST file names, the DAT entry names, map and .SAV names, the GAM variables,
#   MAPS.TXT and CITY.TXT (none holds a byte from 0x80; measure/g7). No Fallout reader reads the CUTS .SVE subtitles,
#   CREDITS.TXT or the speech .TXT transcripts (unchanged here).
#   NOT KNOWN: which font the dialogue window selects (not read in the executables; FONT1.AAF is the only one that draws
#   the message files' bytes, and the Steam Fallout's French and Spanish texts need its accented letters); what advance
#   the game gives a width-0 glyph.
```
