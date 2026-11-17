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

#   Fallout 1 AND 2 (pass the INSTALL root — assets are in the DATs, not loose) synthesize FPRO, one
#   per prototype: FO1 4,306 (242 items / 312 critters / 908 scenery / 1,176 walls / 1,622 tiles /
#   46 misc), FO2 7,650 (531/483/1,851/1,633/3,102/50). Each carries its name and description
#   resolved from the family's PRO_*.MSG, plus art
#   FID, light, flags, script, subtype and material. FormIDs need no hashing — domain 0x50 + the
#   family byte, index = the PID's own 24-bit index, unique by construction.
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
