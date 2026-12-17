# The Elder Scrolls II: Daggerfall

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
A line starting with `#` was a comment in the command list there; each heading says where its
block sat. New notes for this area go here, not into CLAUDE.md.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## Notes that opened the group "Archive commands"

```text
#   Daggerfall CD ARENA2\PACKED.DAT: ARCH3D.BSA + DAGGER.SND, PKWARE DCL ("implode") — decoder
#   Core/Compression/PkwareDclDecoder (ported from zlib contrib/blast.c, zlib licence). u32
#   entryTableOffset, u32 directoryNameOffset, blocks from +8; 25-byte entries (u32 size, u32 0,
#   13-byte NUL-PADDED name, u32 firstBlock) then a 60-byte NUL-padded destination dir ("ARENA2")
#   ending exactly at EOF (10,436,188). ⚠⚠ A block header is 36 BYTES (0x491038, 0x4D2038, usize,
#   csize, csize, usize, 0x80000, a per-block dword, 0x549754) and the DCL stream is the csize bytes
#   AFTER it. The earlier "28-byte header + payload + 8-byte trailer" reading TILES IDENTICALLY
#   (36+csize == 28+csize+8) — and taken literally it decodes NOTHING on 134/134, because the bytes
#   at +28 are that per-block dword (ARCH3D's first is 0x91596081, LE "81 60" — the very bytes once
#   recorded as "not a bare DCL header"); only "stream at +36, csize-8 bytes" starves late, 5 to
#   1,037 bytes short, median 23.5, 0 of 134 completing.
#   ⚠⚠ Each block ENDS ON THE CODEC'S OWN END-OF-STREAM CODE and consumes csize TO THE BYTE (134/134),
#   so csize is VERIFIED from the payload, not merely bounding it. TWO successive notes got the code's
#   POSITION wrong: it is not absent (the first error, "2 flush bytes left unread" — an artefact of
#   stopping the decode at the container's declared size) and it does not "consume the last two bytes
#   exactly" (the correction, true on 14 of 134). Its 16 bits (1 + seven 0 + eight 1 = length symbol
#   15 base 264, extra 255 -> 519) END on the last byte: byte-aligned on 14 blocks, spanning the last
#   THREE bytes on the other 120, 0..7 unused bits left over (0:14, 1:9, 2:18, 3:24, 4:22, 5:14, 6:15,
#   7:18). Retail tails are that code at all eight offsets and nothing else (01ff/807f/c03f/e01f/
#   f00f/f807/fc03/fe01). ⚑ 104 + 30 blocks reproduce 27,143,532 / 7,661,766 bytes, md5 26d3e935… /
#   37c10bc7… — byte-identical to the installed ARCH3D.BSA and DAGGER.SND. That md5 is what SETTLES
#   the codec: the container tiling was already exact while the payload was undecoded, so tiling could
#   not discriminate. ⛔ The per-block dword is NOT a checksum (unique on all 134; CRC32/Adler/sum/XOR
#   of both the compressed and the plain block all refuted).
#   ⚠ All 134 retail blocks open 00 06 (RAW literals), so the DCL decoder's 256-symbol CODED-literal
#   table is exercised by no shipped byte — it is pinned instead by a hand-packed vector that codes
#   all 256 symbols and must decode to the bytes 0..255.
#   ⚑ Since `4571c74d0` the 1.0 CD (and Steam's DF\DFCD\DAGGER, the same press) is an install: the Daggerfall marker
#   accepts ARENA2\PACKED.DAT in place of a loose ARCH3D.BSA (MAPS.BSA stays required), and ARCH3D.BSA and DAGGER.SND
#   are served out of it in memory (ClassicPackedArchive; GameProfile.ClassicPackedFiles) wherever the loose file is
#   absent: the classic mount (Explore's Assets), the scene companions (Maps, render classic-world, classic map export),
#   the records (29,188 on the CD), the quest reference index, classic mesh and classic block export. A loose file
#   always wins (the 1997 re-press ships both). Nothing is written to disk. ⚠ PACKED.DAT opened by itself stays the
#   archive it is (a packed container is no declared artifact). A PACKED.DAT that serves nothing leaves the install
#   detected; the records log one warning per cause, "<container> does not read: no archive reader opens it" or "... it
#   holds no ARCH3D.BSA" (or DAGGER.SND). Each Explore block preview and each block or dungeon export decodes ARCH3D.BSA
#   out of it again (Read; time and memory not measured). Opt-in DaggerfallCdInstallRetailTests pins the CD's 29,188
#   records (DMSH 10,251, DSND 459, DQST 233), Privateer's Hold's 365 placements and record 451 through Explore's mount
#   and the scene companions; with the other detection classes 26 of 26 passed. The commit was built and tested by the
#   Bethesda session in its own build clone (at `15f240509` with the Shared pin `883b8248` and its eight packages
#   applied together; build.ps1 -Full -AnalyzerProfile Development, both targets, 0 errors; the default suite 42,316
#   tests, 32,588 passed, 0 failed, 9,728 skipped), not by the integrator; the Full analyzer profile was not run. Nobody
#   has opened the CD in the app.
#   ⚑ THE 1995 DEMOS (1995-10 and 1995-11-9) ship ARCH3D.BSA in ARENA's container, not the XnGine one: a u16 count, the
#     payloads from +2, 18-byte NAMED records at the end (ArenaBsaParser), every record named five decimal digits, three
#     characters and ".3D" (55004DOR.3D), the five digits being the object id (DaggerfallArch3DFile.ObjectIdOf). 192 and
#     252 records, 192 and 251 distinct ids: the November demo stores 99800 twice (99800XXX.3D, then 99800ARW.3D,
#     byte-identical). Their five loose RDB blocks name models by the bare id: 241 and 320 numeric slots, 238 and 318 of
#     them matching a stem (the October demo's 41012, 41016 and 68001 and the November demo's 67023 and 72001 match
#     none), and in every one of those the slot's full eight characters (id + description) are the stored record name;
#     every one of the 580 and 711 model placements matches a stem. ⚠ The archive lists the stored names, so an exact
#     lookup answers no bare id (0 of 241 and 320): until `55ecd0d4d` a 1995 RDB scene (`scene info`, `scene convert`)
#     placed no model. Since then ClassicModelCompanions answers a bare decimal id at an ARCH3D.BSA location, when no
#     entry is named exactly the request, with the FIRST Arena-form record in file order whose stem spells it, before
#     the loose-record location (⚠ Assumed: the demo FALL.EXE's model load is unread; the stem and the slot's full name
#     pick the same record for every slot of both demos), and ClassicContainerFacts answers such an entry as
#     ClassicContainerKind.ArenaFormArch3D with its id, name, index and census (XnGineGameIdentity: Daggerfall; the
#     census tag arch3d-arena), so `mesh info` on a demo ARCH3D.BSA entry names Daggerfall per container and the id. The
#     placed meshes drew untextured until DF1995-TEXTURES (the next paragraph): neither demo ships ART_PAL.COL. The retail
#     ARCH3D.BSA, the 1.0 CD and the 1996 demos (numbered XnGine records, none in the 1995 shape) resolve exactly as
#     before; until DF-DEMO-DETECT nothing detected the demos (THE DEMOS DETECTED below). Measured 2026-11-20 by
#     TestOutput/matrix-plan-20261116/DF95-RDB-MODELS/tools/measure_rdb_ids.py (measure/rdb_ids.json). Tests:
#     DaggerfallDemoArch3DSceneTests (default suite: `scene info` on a demo-shaped ARENA2, near misses the exact lookup,
#     a name-order or last-wins pick, a leading-digit-run reading and the identity arm missing) and the opt-in
#     DaggerfallDemoArch3DSceneRetailTests (scene info on each demo's N0000001.RDB, 61 and 91 ids resolved, and the
#     retail ARCH3D.BSA's 10,251 numbered entries).
#   ⚑ THE 1995 DEMOS' TEXTURES (DF1995-TEXTURES, 2026-11-25): both demos ship their TEXTURE files (2,947 of 2,947 and
#     4,076 of 4,124 model planes resolve to a decodable record; the November demo's other 48 are 99700XXX.3D's, which
#     names TEXTURE.112 and TEXTURE.169, absent there) and a PAL.RAW their FALL.EXE loads into the VGA DAC (October
#     0x35FFF -> 0xC5619 -> 0x80551, November 0x35DF2 -> 0x135D2D -> 0x82551; the same search finds 1.07's documented load
#     at 0x4FEC7), but no ART_PAL.COL, and neither exe names a .col file, pal.pal or art_pal.col. A TEXTURE record is
#     drawn through ART_PAL.COL, else PAL.RAW (DaggerfallTexturePalette; DaggerfallPalRaw.Parse, each entry widened from 6
#     to 8 bits by bit replication), ⛔
#     never PAL.PAL (the demos' PAL.RAW is PAL.PAL >> 2 on only 765 of 768 components, entry 255 differing, and PAL.PAL
#     differs from retail's ART_PAL.COL in 44 entries: 1 to 31, 48 to 59, 255). Retail PAL.RAW is ART_PAL.COL >> 2 on 768
#     of 768, so the two name one palette there, and ART_PAL.COL stays first. Who takes it: the mesh pane, its gallery tile
#     and `render classic-model` (the scene's first note "palette PAL.RAW: no ART_PAL.COL beside the mesh archive in
#     <dir>, ..."; with neither file "untextured: neither ART_PAL.COL nor PAL.RAW ..."), the model reader (`mesh info`,
#     `mesh convert`, every scene's meshes: palette Vga6, container RAW, rule bmt.xngine.palette.pal-raw-vga6/1, and
#     bmt.xngine.palette-assumed; only when the companions answer no ART_PAL.COL at all), the scene flats (index 0
#     transparent), the level pane and `classic block|mesh export` (through DaggerfallMeshTextureSource, which prints no
#     palette line), and the TEXTURE sprite route (Explore and `sprite render|info`; TEXTURE.176 previews, its source
#     PAL.RAW; PAL.RAW is read by name through DaggerfallPalRaw.Parse, so a component above 63 is refused and a PAL.RAW
#     of another length is a miss in the candidate walk). The sprite route applies FALL.EXE's index-0 table only with
#     Daggerfall evidence (a Daggerfall profile, `-g daggerfall` or an ARENA2 that ClassicGameLocator's markers
#     recognize): until DF-DEMO-DETECT no demo gave it and their TEXTURE previews kept index 0 opaque; since the 1995
#     demos are detected their ARENA2 gives it, so those previews draw index 0 see-through as retail's do, as the scene
#     flats always did. Both demo flat loops skip index 0 (October VA 0x9A445, November 0x104F45). The mesh pane takes
#     an Arena-form ARCH3D.BSA record (ClassicContainerFacts, ArenaFormArch3D) to Daggerfall's load at the facts' object
#     id when no install is recognized. Inside a detected install (the 1995 demos since DF-DEMO-DETECT) it uses the
#     Daggerfall route with the same id, so FALL.EXE's plane rule applies. Previously the no-install route drew this
#     record untextured using the reference rule at id 0. A loose `.3D` and an Arena-form archive under any other name
#     keep the no-install route. Every other Daggerfall build in the corpus ships ART_PAL.COL beside its mesh archive.
#     The direct flat loops write nonzero source indices into the indexed framebuffer. Shaded flats remap them first.
#     The model draw still assumes the loaded DAC state. The base-palette preview omits time-of-day sky writes and
#     fades.
#     Model faces use index 255 in 47 October texels and 42 November texels and never use indices 1 to 31. Whether the
#     demos replace entry 255 during play is unresolved, so previews use the stored entry. A picture with neither
#     palette
#     still has no preview or reason. IMG, CIF and RCI pictures keep ART_PAL.COL. PAL.RAW resolves at a companion data
#     root itself (the "any other basename" rule).
#     The 1995 creature stills use PAL.RAW when ART_PAL.COL is absent. Both demos' unshaded Rat (TEXTURE.255, record 0,
#     frame 0) is 65 by 67. Its source index 189 at (26,0) gives RGB (56,36,16) after six-bit replication.
#     FALL.EXE sets the spectral flag for creature IDs 18 and 23 (archives 273 and 278). October archive 283 also has
#     the Wraith label, but its ID selects the ordinary flat path. Spectral texels 1 to 13 map the destination through
#     shade row 52 - 2s. Texels 14 and 15 write palette index 245, and 0 preserves the destination. Source 17 has no
#     initialized table row. The demo portraits use background index 189 for the shade lookup, retain zero as
#     transparent, and leave undefined source texels transparent. The in-game renderer uses the actual pixel behind
#     each creature. Actor lookup accepts the install or its ARENA2 by demo markers when MAPS.BSA is absent.
#     Measured by DF1995-TEXTURES (FINDINGS.md, tools, measure) and DF95-DEMO-PALETTES (NATIVE.md, check_native.py,
#     measure_demo_actors.py). The palette selection settles owner decision D4. Default tests include
#     ClassicMeshPreviewSourceArenaFormArch3DTests, DaggerfallTexturePaletteTests, XnGineDaggerfallPalRawTests,
#     DaggerfallTexturePalRawSpriteTests, DaggerfallCreatureActorsTests, DaggerfallCreatureSpriteSourceTests and
#     DaggerfallActorThumbnailsCommandTests. DaggerfallDemoTexturesRetailTests checks both demos' texture archives,
#     TEXTURE.176's 49 frames, partial texturing of 99700XXX.3D and the corpus census. The opt-in
#     DaggerfallCreatureActorsTests case Original1995RatOpensAsAStillAndAClipThroughItsInstalledPalette checks still
#     and clip pixels.
#   ⚑ THE DEMOS DETECTED (DF-DEMO-DETECT, 2026-11-29; TestOutput/matrix-plan-20261116/DF-DEMO-DETECT: DESIGN.md, tools,
#     measure). Markers [ARENA2\ARCH3D.BSA|ARENA2\PACKED.DAT, ARENA2\MAPS.BSA|ARENA2\TEXT.RSC,
#     ARENA2\MAPS.BSA|FALL.EXE]: the CNF of "ARCH3D.BSA or PACKED.DAT, and MAPS.BSA or TEXT.RSC beside FALL.EXE". Every
#     root with MAPS.BSA detects as before (it satisfies both new entries; a retail root needs neither TEXT.RSC nor
#     FALL.EXE), and the 1995 demos are installs: 1995-10 at its build folder's root, 1995-11-9 at Game\ beside its
#     installer's DAGGER\ (which holds no FALL.EXE), a new GameLayouts row Game\FALL.EXE. TEXT.RSC and FALL.EXE only
#     identify (GameProfile.ClassicMarkerOnlyFiles): opened by themselves they keep the route they had, in a retail
#     install too. ⚠ A capture receipt of a retail install now lists MAPS.BSA twice (one hashed record per marker
#     entry). The 1996 demos' world is its own 28 x 25 world (owner decision D1: the size their own WOODS.WLD and PAKs
#     declare; ⚠ Assumed: the demo FALL.EXE's WOODS.WLD and PAK loaders were NOT read), by five agreements: WOODS.WLD
#     tiles exactly at its declared 28 x 25 under the retail layout (u32 2,800, 28, 25, 0, 2,944, 1, 22, 3,968; 37,568 =
#     144 + 4wh + 0x400 + 48wh bytes; every offset the first record + 47 i; grid byte 0 the height map on 700 of 700);
#     both PAKs are 25 rows of 29 values (a 100-byte row table, the rows tiling); every MAPS.BSA pixel id is y x 28 + x
#     with y = 24 - latitude / 128 (27 of 27 and 1 of 1; 0 of 27 at 1,000 x 500); every exterior header's X >> 15 is x
#     and 24 - (Z >> 15) is y; POLITIC.PAK holds region 19 + 128 at stored column x + 1 on 27 of 27 (column x: 21),
#     retail's column shift. Not a crop of retail: 18 names recur in retail at 18 different offsets.
#     DaggerfallWorldDimensions.ForDataRoot reads WOODS.WLD's 144-byte header and its length only: a file that tiles
#     exactly at its declared size gives that size; no WOODS.WLD, a non-tiling one or retail's gives 1,000 x 500.
#     DaggerfallWoodsFile checks a 1,000 x 500 declaration exactly as before and admits another size only when it tiles
#     exactly, else refuses naming the size and the failed equation; DaggerfallPakFile walks a file whose first row
#     offset is 2,000 exactly as before (500 rows of 1,001 from each offset) and sizes any other by its own table (first
#     offset / 4 rows, one width for every row, the rows tiling to the end). MAPS.BSA is read in the install's world
#     (DaggerfallLocation.World, MapPixelY = H - 1 - latitude / 128): DLOC MapX and MapY and the world map's places in
#     28 x 25 (MapX 1 to 25, MapY 3 to 22), DLOC WorldSize "28 x 25, WOODS.WLD's declared size" (retail DLOC unchanged).
#     The world map draws the heightmap over (0, 0, 28, 25) and the overlays over (-1, 0, 29, 25); an overlay of another
#     size is not drawn, its label naming both sizes. CLIMATE.PAK is read at column (X >> 15) + 1 and row H - 1 - (Z >>
#     15) of its own H rows, the row clamped to 1..H - 1 (DaggerfallRmbClimate.PakCell; retail identical; the demo
#     exteriors read 231 there, 27 of 27). The wilderness is refused (owner decision D5): each is listed with no view
#     and "the wilderness is FALL.EXE 1.07's terrain build over the 1,000 x 500 WOODS.WLD; this install's WOODS.WLD
#     declares 28 x 25, which is not modeled" (the header read only), and DaggerfallWildernessLevel.Load refuses a
#     WOODS.WLD of another size. The 1995 demos (owner decision D2): the world map, their retail-shaped 1,001 x 500
#     CLIMATE.PAK and POLITIC.PAK over (-1, 0, 1,001, 500), no WOODS.WLD, no place: the locations layer reads
#     "Locations: none, the install holds no MAPS.BSA; the region 58 tables place their 6 locations on a 10 x 10
#     map-pixel world, not on this map" (since DF95-REGION-TABLES, THE 1995 REGION TABLES below; before it the loose
#     tables were named "a pre-release layout BMT does not read") (DaggerfallWorldInstall.TryLocateData takes a detected
#     root's ARENA2 without MAPS.BSA; Locate keeps refusing it for the CLI top views and the actor pictures, so a 1995
#     creature tile still gives the misleading reason "holds no ARENA2\MAPS.BSA", left for the actors cell). Loose
#     blocks (owner decision D3): without BLOCKS.BSA every loose *.RDB and *.RMB of ARENA2 is a DBLK, in name order,
#     Source "loose", one that does not parse keeping its size and DecodeError. Records (measure/demo_records.json and
#     readers.json, read-only Python; DMSH is the archive's record count, every 1995 record of which DF1995-TEXTURES
#     parsed): 1995-10 DTXT 1,756, DBOK 18, DQST 5, DSND 103, DBLK 5, DMSH 192, DCRT 35 (2,114); 1995-11-9 1,798, 23, 2,
#     103, 5, 252, 14 (2,197); since DF95-REGION-TABLES both also DREG 1 and DLOC 6 (2,121 and 2,204); DAGDEMO DREG 62,
#     DLOC 27, DTXT 1,404, DBOK 91, DQST 29, DSND 459, DBLK 213, DMSH 10,251, DCRT 42, DMUS 131, DVID 4 (12,713);
#     DAGLITE 62, 1, 1,411, 91, 0, 459, 21, 231, 6, 2, 1 (2,285). The 1995 QBN reader is described below. Remaining work includes the demo wilderness,
#     XMI songs as DMUS, FLC movies as DVID, the 1995 exteriors' views (no RMB ships), their world-map places (an open
#     question for the review page), the CLI top view of Jagadha (DaggerfallWorldInstall.Locate still refuses the
#     demos). A region table opens its region only as a MAPS.BSA entry (its layer the archive, or a MAPS.BSA segment in
#     its path; decided without a read): a loose MAPTABLE.058, MAPPITEM.058 or MAPDITEM.058 opens nothing
#     (DaggerfallWorldDocumentSource.EntryForLayeredAsset, DF-MAPTABLE-LOOSE; before it Assets offered
#     daggerfall/region/58, which the 1995 catalog then did not list; since DF95-REGION-TABLES the catalog lists it with
#     no view and the loose tables still open nothing, whether they should name it being an open question for the review
#     page; ClassicWorldAssetEntryRetailTests expects that miss). Capture
#     receipts hash each marker file once: on retail MAPS.BSA|TEXT.RSC and MAPS.BSA|FALL.EXE both resolve to MAPS.BSA,
#     still two records (ClassicCaptureMarkers). Tests: DaggerfallRegionTableAssetTests, ClassicGameLocatorTests,
#     ClassicSourceProbeTests, GameSourceResolverTests,
#     GameLayoutsTests, DaggerfallWoodsFileTests, DaggerfallPakFileTests, DaggerfallWorldDimensionsTests,
#     DaggerfallMapsFileTests, DaggerfallRmbClimatePakCellTests, DaggerfallDeclaredWorldTests,
#     DaggerfallDemoRecordSourceTests, ClassicMeshPreviewSourceArenaFormArch3DTests (default suite) and
#     DaggerfallDemoInstallRetailTests (opt-in). Not opened in the app.
#   ⚑ THE 1995 REGION TABLES (DF95-REGION-TABLES, 2026-12-02; TestOutput/format-census-20261202/reads/
#     df-1995-map-tables: READ.md and verify/VERIFY.md, VERIFIED WITH CORRECTIONS 26b, 59b, 67b, 98a; the package's
#     design TestOutput/matrix-plan-20261116/DF95-REGION-TABLES/design/DESIGN.md). Both demos ship MAPTABLE, MAPINDEX,
#     MAPPITEM and MAPDITEM .058 (md5-identical between them) and an empty MAPITEMS.058 no program opens.
#     Daggerfall1995RegionTables reads them as FALL.EXE 1995-10 and 1995-11-9 read them, separate from
#     DaggerfallMapsFile (the retail layout), opened from the loose ARENA2 only when there is no MAPS.BSA. Z.CFG beside
#     ARENA2 (DAGGER.BAT runs "fall.exe z.cfg"; parsed at 0x14D43) names the region (58: the %03d suffix) and startMap
#     (0); its mapfile d sets dungeon mode, in which FALL.EXE reads MAPDITEM only (MAPTABLE, MAPINDEX and MAPPITEM are
#     dead data under the shipped Z.CFG). All little-endian, no magic: MAPTABLE a u32 count and two u32 words an entry
#     (X bits 0..24, bit 25 set and unread, type bits 26..31 with no live reader; Z bits 0..23, W bits 24..27, H bits
#     28..31; a location is entered within X - 4,096 < x < X + (W + 1) x 4,096, the same on Z); MAPINDEX a u32 count and
#     VARIABLE records, an i32 key and u16 indices ended by 0xFFFF (6 + 2n bytes: the demos hold n = 1 everywhere, so a
#     fixed 8-byte stride also tiles them and only the code shows it); MAPPITEM count x u32 offsets from count x 4, a
#     record a u32 door count, 6 bytes a door, the 112-byte header (X +7, Z +15, table index +27, serial u32 +31 =
#     location id << 16 | serial, name +71 to its NUL, W +95, H +96, type +97, buildings i16 +102), 26 bytes a building,
#     a u16 name letter and three W x H arrays; MAPDITEM a u32 count, 8 bytes an entry (u32 offset from the table's end,
#     u16, u16 exterior location id), a record a door count, doors, the header (dungeon: u16 +39 = 1, u16 +41 = 1002), a
#     10-byte dungeon header (+3 the block count, 12) and 4-byte blocks (i8 x, i8 z, u16 word). Each file must tile in
#     order to its end, else it is refused naming the file and the failed equation; so is a MAPTABLE of more than 65,535
#     entries, more than u16 MAPINDEX indices below their 0xFFFF end can name. The MAPINDEX key is ((Ztop - Z) >> 15) x
#     Wpx + (X >> 15): the six keys solve uniquely to a 10 x 10 map-pixel world, not the shipped 1,001 x 500 PAKs, so no
#     place goes on the world map (an open question for the review page). Names: an RMB slot's template from a 40-row
#     table (row 37 THEF where retail's 45 rows say THIE; the TEMP variant branch is DEAD, so a TEMP block takes the
#     plain digits: Westtale's slot 13 is TEMPAA00.RMB where retail's rule writes TEMPAAP0); an RDB block's letter
#     "NWLAB"[(word >> 11) & 7]. ⚠ TRAP: an N block takes the counter byte startMap set and increments it
#     (0x64B52..0x64B57), every other letter takes 0, and the word's bits 0..9 are never read: retail's NWLSBM namer
#     over the same words asks N0000000.RDB four times. FALL.EXE names the dungeon Jagadha (0x580E9 copies it from
#     0xB8E31); the record stores no name. ⚠ The 1995 dungeon rows run -Z: FALL.EXE 1995 offsets a block by +2,048 x and
#     -2,048 z (its quarters at 0x64C92..0x64CF3, its object parser 0x64F8F; 1995-11-9 0x650C9 and 0x6555A the same;
#     read by this package's design as R1 to R5 and confirmed at the instruction level by the package review: 1995-10
#     0x64B52/0x64B57, 0x64CDB, 0x65331; 1995-11-9 0x650F4/0x650F9, 0x65287, 0x65934; the look's corridor check is the
#     visual confirmation) where retail adds +2,048 z, so a stored (x, z) is the retail cell (x, -z); adding it as
#     retail does lays Jagadha backwards (N0000000 and N0000001 swap places, and so do N0000002 and N0000003). Records:
#     one DREG (REGION058, no name: FALL.EXE's 74-byte region records are runtime data) and six DLOC (0x113A0000 to
#     0x113A0005; Westtale and Warborne named, four "Location" and their id; type numbers raw, the 1995 values unnamed),
#     location 1002 carrying Jagadha's twelve blocks, each linked to the loose DBLK record; labeled views through
#     DaggerfallRecordWords (a location whose header X or Z differs from its MAPTABLE entry's also shows MAPTABLE's
#     position; no demo location does). Maps: the catalog lists region 58 (no view), its six locations (no view: no RMB
#     block ships) and, under location 1002, Jagadha in 2D and 3D, built by the retail dungeon pipeline from
#     DaggerfallDungeonRecord.TryFromDemo1995 (a 10-byte dungeon header, the block count as the slot capacity, the
#     MAPDITEM offset 12, an A block refused) through the classic companions, which resolve each 1995 name to the loose
#     RDB file; its texture context is the one each loose RDB draws with alone (Assumed: the 1995 dungeon texture choice
#     was not read). Tests: Daggerfall1995RegionTablesTests, Daggerfall1995RegionRecordsTests,
#     DaggerfallDungeon1995RecordTests, Daggerfall1995WorldCatalogTests (default suite) and
#     Daggerfall1995RegionTablesRetailTests (opt-in). Not opened in the app.
```

## Notes that followed `sprite info` in the command list

```text
#     ⚑ FMAP_PAL.COL decodes as FALL.EXE's travel map shows it (2026-10-21, `DaggerfallTravelMapPalette`, routed BY NAME in
#     `SpriteRenderPipeline` like COLOR.PAL): sub_CD367 (called at 0x9ABB6) shifts every component right by 2 into the DAC,
#     so the FMAP*.IMG region pictures and the world map's location dots share one decode (stored (220, 177, 177) shows
#     (223, 178, 178)). It is the one 8-bit source sub_CD367 gets: its four other callers shift 6-bit sources (map.pal, the
#     palette after a 64,000-byte picture) left by 2 first, so those reach the DAC unchanged, as BMT promotes them. Every
#     other .COL is still drawn as stored.
#   TEXTURE.nnn descriptor +0x16 (+22) is the record's frame period (DaggerfallTextureRecordHeader.FramePeriod, the u16
#     of the field the reader keeps raw as Unknown): FALL.EXE picks a flat's frame q = timer[0x1343C0] / period, or q
#     mod the frame count once q reaches it (docs/formats/daggerfall-fall-exe-scene-placement-20261006.md:130, read from
#     code). The timer is READ in FALL.EXE version 1.07 (the Steam install's, 1,864,183 bytes, SHA-256
#     0c89487dc2e08f5a811c548d509d873fc7c868c6ab5b191cdca087ccff4c1bea; SPRITE-RATES A1, 2026-11-16, checked by an
#     independent reader) and applied to every Daggerfall install; the 1.0 CD's FALL.EXE (DFCD) is NOT read (its routine
#     at 0x7E097 and its 140 Hz registration would be the read). A sound-library service runs the PIT at its fastest
#     event; with the game's 140 Hz count the fastest (divisor 8,522) the count runs 140.0119 a second (140.0075 to
#     140.0642 with the 90, 60, 1,500 Hz or driver-set events live, which is not verified), and once a main-loop pass
#     FALL.EXE adds min(100, trunc(count x 0x724 / 256)) to [0x1343C0] (0x7E0A5..0x7E0D9, its only writer, kept modulo
#     2^19): 7 a call while no pass sees 8 calls (a pass shorter than 57 ms: a steady 25 frames a second or more),
#     45,937,500 / 46,871 = 980.0836 units a second (SpriteAnimation.DaggerfallTimerUnitsPerSecond; designed 999.6875
#     without the truncation); uneven passes averaging 20 to 30 a second run up to about 990, and slower steady rates up
#     to 997.6 (the independent check's table). Since `9126463ba` Explore > Assets plays an animated record
#     at P / 980.0836 s a frame, frame (timer / P) mod count, and says
#     "P units a frame of the game's clock, about F frames a second" (`sprite info` prints the same words; "about"
#     carries the variation, under 2 percent); a period of 0 keeps our 10 frames per second. Model faces take the same
#     timer and division (0x1404B6); object kind 0x2A steps at most a frame a draw and kind 0x35 records 5 and up toggle
#     two frames on the BIOS tick (not applied: a record alone does not say its kind). 1,113 of the 1,114 multi-frame
#     records in ARENA2 store a period, 71 to 4,081 (measured by the package's review). TEXTURE.176's seven periods stay
#     pinned (SpriteAnimationRetailTests), their rates P x 46,871 x 10^7 / 45,937,500 ticks. Weapon CIFs (WEAPONnn,
#     WEAPO1nn) play ours and say the game steps them with the swing (each picture 3 x (115 - player word +0x2C) timer
#     units, 0x731E3); MRED00I0.CFA and MRED01I0.CFA play two BIOS ticks a picture, (tick >> 1) & 3 (0x107CA), 1,098,895
#     ticks = 2 / 18.2001 s with the PIT at 140 Hz; MOON00I0/01I0.CFA, the spell CIFs and the RCI files play ours (not
#     read). NOT REPRODUCED by the preview: the timer is kept modulo 2^19 units (0x7E0DF), so the game's frame jumps at
#     its wrap every 534.94 s; the MRED pictures animate only while [0x19628E] is on (set at 0x820A3 from word
#     [0x178A01] > 2, a setting not read), otherwise the game shows picture 0. The bow script (0x1875B7, inferred) steps
#     one weapon picture a rendered frame; the melee swing's rule above is confirmed.
#     SEE-THROUGH (since `61d475bc3`): the draw decides, never the file. FALL.EXE 1.07's four flat
#     rasterizers skip texel 0 only (0x15768E, 0x157877, 0x157BA6, 0x157EA5); the face span rasterizers (table
#     0x12A009..0x12A029, the ground through [0x12A019], per render mode at 0x12A254) test nothing; the 2D blits skip 0
#     (inventory 0xCD1C5, dyed paper doll 0xCD291, scaled 0xC0700). Every flat is one submit, 0x154D00 (0x154DA5 for
#     scenery), with the object's texture word (archive = word >> 7, record = word & 0x7F): placed flats (BLOCKS.BSA, 40
#     sets), creatures 255 + id for ids 0..42 (0x78B16; 294 not installed), class enemies 432 + table[0x1878FC] + 0/1
#     (475..490), class 18 = 399, id 0x93 = 491..495, corpses (table 0x17A16E: 96 305 306 400 401 405 406; 380, or 434
#     with DAGGER.GRD) and blood (380/434), townsfolk (table 0x17B66D: 381..398, 451..456; guard 399 one in 32), nature
#     sets REGFLAT.BIN by climate + 1 in winter (500..505, 508..511, 0x13E72B), spell missiles (table 0x185C16:
#     375..379), the light 210 r3 (0x862C7), markers 199 r15/r16 (0x258E6). Pictures: item templates 0x17D22A (+0x2E,
#     else +0x2C): 234 235 239 245 254, with 200..218 and 380 also flats; race and armor variants (0x5E5D7 with table
#     0x186589, 0x5E13C..0x5E172): 236..238, 240..242, 246..252; clothing 0xD800/0xD880: 432, 433. Over the 472
#     installed sets: flat 148, picture only 20, face 251 (ARCH3D planes, the climate variants of sub_145CD, the ground
#     2..4, 102..104, 302..304, 402..404; archive 53 among them), no use read 53 (5 11 25 30 45 54 76 80 83 84 99 101
#     105 106 111 129 130 145 148 173 180 185 186 194 195 197 198 215 217 233 253 298 299 311 325 329 330 332 345 347
#     348 411 425 429 430 445 446 447 448 457 473 506 507). Archive 53 is both by RECORD: records 21 and 24 are flats in
#     16 RMB blocks and the faces of the sign models 37021 and 37024; its other 30 records are faces. Read by the lane's
#     design and checked by an independent verifier (TestOutput/matrix-plan-20261116/SPRITE-ALPHA: design/DESIGN.md,
#     verify/VERIFY.md; the per-set sources in design/texture_draw_table.tsv); it replaces the data census this
#     paragraph held (40 flat, 246 face, 185 unreferenced: BLOCKS.BSA and ARCH3D.BSA references only, which miss the
#     sets chosen by rule). The preview and `sprite render` follow it (DaggerfallTextureDraws, applied in
#     SpriteRenderPipeline.DecodeCore only to a source resolved as Daggerfall AND carrying the caller's own evidence: a
#     Daggerfall profile in Explore, `-g daggerfall`, or the file's folder being a Daggerfall install's ARENA2 by
#     ClassicGameLocator's markers under its parent): index 0 alpha 0 for a flat or picture frame, palette entry 0's RGB
#     kept in the decoded RGBA and in the PNG (the window's preview is premultiplied, so its "RGB (opaque)" view shows
#     black under alpha 0, never the entry's color); palette entry 0 for a face and for the 53 unread sets, which say
#     so; 53 r21/r24 see-through, their line saying the sign model draws them as a color. Redguard's 3dart TEXTURE.nnn
#     sets take the same reader and sit beside an art_pal.col, so the resolution alone names Daggerfall there; they keep
#     index 0 a color with no line unless `-g daggerfall` is given (the user's choice applies the table). Sources with
#     no evidence (Explore on a disc image, which opens as an archive with no profile; a copy outside an install without
#     `-g daggerfall`) stay as before. A line under the picture (the palette panel is collapsed for Daggerfall) and
#     `sprite info` say which (the words: sprites-and-palettes.md). The 3D flats (DaggerfallSceneFlats) and the model
#     textures (XnGineModelTextures) already drew it so and did not change. NOT APPLIED: the dyed blit's 0xFF as the
#     background buffer's pixel and the scaled blit's skip of 0xFF (0xFF stays a color, as the inventory blit draws it);
#     whether a shaded face maps texel 0 through a light table (so "palette entry 0", never "black"); the 1.0 CD's
#     FALL.EXE (not read; the 1.07 table applies to it, its ARENA2 passing the folder rule). OPEN, a lane of its own:
#     the CIF/RCI and CFA route decodes index 0 transparent on every frame, but the RLE blit 0xCB39A draws a literal-run
#     0 (0xCB3FD..0xCB406) as entry 0 of the table [0x195B80] (set by the weapon draw at 0x72F93 / 0x73064 / 0x7339E,
#     contents not read) and skips only repeat runs of 0. OPEN, older than this change: `sprite info`'s header names the
#     game of Redguard's 3dart TEXTURE.176 Daggerfall ("2 frame(s) (Daggerfall)", measured on build 27:
#     out-b27/info-3dart.out.txt), the auto resolution's ART_PAL.COL rule; the table does not apply there. Tested by
#     DaggerfallTextureDrawsTests, SpriteIndexZeroTests, SpriteIndexZeroFolderTests, SpriteIndexZeroTextTests and
#     SpriteInfoPlaybackTests (default suite) and DaggerfallTextureDrawRetailTests (opt-in).
#     `61d475bc3` was built and tested in the Bethesda session's commit build 27 at `3cd76b564` together with
#     BSA-DISCOVERY-VANISH (committed from the same build), ASSET-RECURSIVE and FO76-BATCH-REBUILD (not committed from
#     it) and the Foundation session's three test files (not committed): 0 errors; no diagnostic on a touched line of
#     this package (the eighteen diagnostics on touched lines are on AssetBrowserTab.Gallery.cs, AssetGalleryTable.cs,
#     AssetGalleryProjectionRecursionTests.cs, AssetGalleryRecursionRetailTests.cs and AssetGalleryRecursionTests.cs,
#     ASSET-RECURSIVE's lines); the opt-in sprite-alpha group (DaggerfallTextureDrawRetailTests) 10 of 10 and the
#     fifteen other opt-in groups 0 failed; the default suite 44,183 tests, 34,253 passed, 0 failed, 9,930 skipped
#     (build-27.log, touched-27.txt, tests-27-summary.txt). Without a window
#     (TestOutput/evidence-20261116/23-sprite-alpha-cli/out-b27, check.tsv): `sprite info` on the install's TEXTURE.176,
#     250, 302, 053 and 506 printed the flat, picture, face, face and both-ways, and no-draw-read lines for 49, 37, 56,
#     30 and 2, and 32 frames, on Redguard's 3dart TEXTURE.176 none; `sprite render` wrote alpha 0, RGB (0, 0, 0) under
#     it, on every frame of 176 (49 frames), 250 (37), 255 (80) and 504 (32) and on records 21 and 24 only of 053, on no
#     frame of 302 or of the 3dart set; every alpha-0 pixel is black in a render of the same file copied outside any
#     install, whose 286 PNGs are fully opaque.
#     Nobody has looked at it in the app window.
#   ⚑ MONSTER ANIMATION SCRIPTS (DF-MONSTERS, 2026-12-17; TestOutput/matrix-plan-20261116/DF-MONSTERS: NOTES.md,
#     read/, oracle/anc_walk.py). The Actors view plays a creature as FALL.EXE 1.07 does (DaggerfallMonsterScript,
#     DaggerfallCreatureSpriteSource). MONSTER.BSA (named BSA, 103 entries; the same 27,136 bytes in Steam's game and
#     CD copy, both CDs and both 1996 demos; the 1995 demos have none) holds ASCRnnnn.ANC, nnn the creature id (archive
#     TEXTURE.255 + nnn) or a class enemy's type + 0x55 (0x786CB: ASCR0128 to 0144). An ANC is u16 size, u16 start
#     (6 + 3 x table bytes), u16 table bytes (98; 120 in ASCR0029), three u16 tables (each state's program offset,
#     0x8000 none, where the runner plays state 0's; all zero; a record base per state) and the programs. The runner
#     (object 2, handlers at 0xC0000 + 4 op) takes one step a tick of the drawn record's stored frame period: a byte
#     0x80 or more draws frame 0xFF - b and ends the step; 0B b sets the record base; 02 w ORs flags (1 the melee
#     strike, read at 0x621E9; 2 the missile, 0x62EBE); 03 f n draws f and holds n more ticks, forever at n = 0 (every
#     retail n); 04 w goes to w; 07 p w goes to w when a random 0 to 100 is p or less. Ops 0, 1, 5, 6, 8, 9 and 10
#     occur in no script and are refused. ⛔ The draw is record = base + view: views 0 to 4 stored (facing the viewer,
#     then turned toward the viewer's left in 45-degree steps, measured on TEXTURE.255, 262 and 270), 5 to 7 drawn
#     from 3, 2 and 1 with u reversed (0x17B62F; the draw passes bit 0x20 to 0x154D00). Never infer views from record
#     counts where a script exists. States are named by who asks for them: 0 move, 8 melee attack, 16 hurt, 24 ranged
#     attack (class enemies only), 32 spell, 40 the pose after an attack (never asked for; 123 attack paths go on into
#     it), 48 idle; the Daedra Seducer (29) is asked 56 for 8 and 32, 59 for 0 and 48, 57 to transform, and once
#     transformed is drawn at view 0 only (0x62855). Every path is walked, random branches both ways: 379 paths over
#     60 scripts, 174 loop, 56 hold, 149 go on into another state's program, two draw nothing. ASCR0011 and ASCR0013
#     state 40 name records 15 to 19, which TEXTURE.266 and .268 lack: the view leaves that clip out and says so.
#     ASCR0029 state 57 runs records 23 then 22 (periods 71 and 100): two clips. A note names the records no state
#     names (the rat's 15 to 19, one frame each). Without MONSTER.BSA the view keeps the inferred runs of five
#     (DaggerfallCreatureRecordGroups) and says so. Tests: DaggerfallMonsterScriptTests and
#     DaggerfallCreatureSpriteSourceTests (default suite); DaggerfallMonsterScriptRetailTests (opt-in: the six
#     installs' walk against the independent reader's SHA-256, the rat's eight directions, the Slaughterfish and the
#     Seducer, the October 1995 demo). Not opened in the app.
```

## Notes that followed `classic text` in the command list

```text
#   Daggerfall (pass DF\DAGGER or ARENA2): TEXT.RSC (1,408 records; 0xFF-separated variants
#   printed as "#id N variant(s)") + BOOKS (91 books, page by page; DOS code page 437 text —
#   BOK10000 is German with ü/ä/ö/ß) + quests (.QRC message text, each header summarizing the decoded program).
#   Since the owner's answer of 2026-11-23 (ask-df-quest-display-20261123) each quest's text is followed by
#   "references (N)", one line per value its program points at, named from the install's files as below and led by
#   the record's display name, so a value reads against the macro the text writes ("L<n>:<macro> place <id> =
#   <location> (exterior or dungeon, <region> region)"; an action's value by the action: B0B71Y03's "#61 sound 19 =
#   DAGGER.SND entry 17, 6.89 s"); a quest none of whose messages is printed (no text, or --filter keeps none) prints
#   no references. The DQST record's References field keeps the bare location ("L0 place ...").
#   The October and November 1995 demos use a 56-byte QBN header and ten section strides supplied by FALL.EXE.
#   Both guild programs occur in both demos. With SAMPLE, GIVEQ and STARTUP, the seven files contain four distinct
#   programs. STARTUP counts 16 actions and leaves 532 trailing bytes. The reader keeps the tail out of the listing.
#   The five 48-byte slots in each 266-byte action retain their stored values. A slot's handler determines whether
#   it supplies a state, a record, an immediate or a text block. Op 11 removes a topic. Ops 16, 26, 27, 30 and 31
#   write their destination state directly. The answer-shaped op 16 records therefore supply no spoken answer.
#   GIVEQ's op 53 falls outside the 52-case switch. The quest listing resolves the nine distinct GIVEQ %z field
#   references to their item, place and NPC records by decimal key. Six QRC directories include a real message
#   in the final entry, including SAMPLE's only message. STARTUP uses a final 0xFFFF entry instead.
#   A single retail-layout .QBN prints its decoded program (docs/formats/daggerfall-qbn-20261013.md): records named from the
#   symbol table, else QRC macros by hash, else what the install's data names them (L1="Daggerfall" for a permanent
#   place, P0="Lord Kilbar" for a FACTION.TXT individual: '=' and quotes, never ':'; since the same answer a faction
#   person (kind -1, a member of a FACTION.TXT faction) takes its faction's name, A0C0XY04's P2="The Mages Guild", its
#   row still reading "faction 40 = ...", while a faction type (kind -2) stays unnamed), else I/P/L/C/F/S labels. The
#   values are named from the files beside it (`b3936f3f`, DaggerfallQuestReferenceIndex): MAPS.BSA places by the
#   exterior's or the dungeon's own id (an id two locations share is listed, never resolved), FACTION.TXT factions
#   and individuals with EVERY name an id declares, DAGGER.SND sounds BY ID (the first entry wins: id 220 is entries
#   300 and 376), anim%04d.vid movies and s%07d.qbn quests. Ops 60 "play sound" (BMT's name) and 63 "add foe face"
#   read 2026-10-14; op 84's chance is slot 3's +7 (op 9 alone keeps the +5 word). Steam names 10 of 10 op 50 movies
#   and 30 of 30 op 8 quests (the 1.0 CD 9 and 30); of its 2,478 states 76 take a symbol-table name, 185 a QRC macro
#   and 2,217 a synthetic label (89%); Npc 98 (50 individuals, 48 faction people) and Place 29 records take a
#   game-data name (the 1.0 CD: Npc 97, 48 + 49; DaggerfallQuestReferenceRetailTests). Since `4571c74d0` the 1.0 CD's
#   sounds are named from the DAGGER.SND served out of PACKED.DAT (DaggerfallQuestReferenceRetailTests). ⚠⚠ The operand
#   count is COUNT.DAT's (the loader overwrites the file's), and the QRC pairs by the
#   quest's OWN name only (P0B1XL08 has no text in game).
#   A local or remote place's i16 at +8 selects a MARKER, never a location flag (Foundation-aux's read of 2026-12-02,
#   record-labels/classic/DAGGERFALL.md: 1.07's dungeon loop at 0x32C00 and building gate at 0x33921; in the 1.0 CD
#   and the 1996-10-21 demo only the loop's head and its 0x4000 test were traced, 0x320D3/0x32122 and
#   0x32224/0x32273): 0 a quest marker (candidate flag 0x4000, TEXTURE.199 record 11 "MARKER / QUEST"), 1 a quest item
#   marker (0x1000, record 18), -1 any quest marker; all 258 retail dynamic places hold one of the three. Since
#   DF-PLACE-TYPE-WORDS the listing prints "marker selector 0 (Quest marker)" (was "filter 0") and the quest page's
#   place row ends with the marker's words ("remote dungeon, type 3, Quest marker"; DaggerfallQbnPlace.Marker);
#   another value shows as stored ("marker selector 7, not -1, 0 or 1").
#   Value names (DF-QUEST-VALUE-NAMES; docs/formats/daggerfall-qbn-20261013.md section 5a): foes, non-gold items,
#   people groups, kind -6, building places, faction types and NPC kinds -7, -5, -4, -3 are named too, from FALL.EXE's
#   own tables (DaggerfallQuestValueTables; the 1.0 CD's and the 1996-10-21 demo's FALL.EXE hold identical creature,
#   class, template and group tables, and the 1.0 CD's also the talk building types and knightly orders, not compared
#   in the demo), MAGIC.DEF (items of groups 4 and 5) and FACTION.TXT's type: lines and header comment (faction types).
#   ⚠⚠ The exe's spellings, never the CFG names: class 131 is "Sorceror" (CLASS03.CFG "Sorcerer"), creature 5
#   "Sabretooth tiger", 36 "Earth Atronach" (ENEMY036.CFG "Iron Atronach"). ⚠ Foe ids 98 and 99 read as 0, the Rat;
#   147 has a null name pointer (Missing) and loads ENEMY000.CFG, never CLASS16.CFG; 43..127 are no creature (the name
#   table runs on into ingredients). ⚠ An item of group 13 is always "Painting" whatever its subgroup, group 7 always
#   "Book" (the game shows the book's title), group 5 subgroup n the n-th MAGIC.DEF record whose +0x20 is not 0 (the
#   n-th artifact, not the n-th record). Building type 16 reads "a palace" and 17..20 "a home", both inferred from
#   MAPS.BSA (medium confidence), and the text says so. The 1.0 CD is named by 1.07's code rules: only its tables and
#   its qkey reads were compared. A foe and an item whose name the game prints for the record take it as the display
#   name (F0="Daedroth", I2="Ruby"); a letter, a book, a random pick and an enchanted item do not: what an artifact or
#   a group 4 item prints goes through sub_4A56A, not read (medium confidence), so its value is named as the MAGIC.DEF
#   record it selects and its record keeps its I# label. No people group, faction type or kind -7..-3 names its record
#   either (they name the value: "group 15 = Taverns"). Steam: 393 foes in 54 values and 343 non-gold items all named;
#   Foe 313 and Item 45 records gain a game-data name (the 1.0 CD 317 and 53; DaggerfallQuestValueNamesRetailTests,
#   DaggerfallQuestReferenceRetailTests). The Assets quest preview reads MAGIC.DEF beside the quest as well (a bounded
#   read, 64 KiB), so Explore > Assets and Explore > Data name group 4 and 5 items alike.
```

## Notes that followed `audio info` in the command list

```text
#   Daggerfall DAGGER.SND: -e takes a SOUND ID, --all writes every record (459 records, one
#   empty, id 220 used twice so those two files carry an index suffix). Headerless 11,025 Hz
#   8-bit unsigned mono; `audio info` with no -e prints the archive census.
#   Explore > Assets opens DAGGER.SND as an archive of its numbered sounds and plays each one; the archive's NAME says
#   what they are, since nothing in them does (AssetNode.IsDaggerfallSound). Selected inside an install the bank opens
#   by itself, not the whole install (ExploreSourcePlanner): in the install's merged tree 179 of its sounds stand
#   behind an ARCH3D.BSA mesh of the same number, and the other 279 play there. The 1995 demos' bank (Arena's
#   container, 103 sounds) and their loose .XMI songs play the same way (arena.md). ClassicSoundsRetailTests compares
#   every sound of the six banks with a Python reader.
```

## Notes that followed `classic block` in the command list

```text
classic block info <BLOCKS.BSA|dir> [-e NAME]   # Daggerfall block archive census, or one block:
#   RMB = sub-blocks (building type/quality/position/rotation, exterior+interior object sets),
#   RDB = object lists (models/flats/lights/actions) + model references.
classic block export <BLOCKS.BSA|dir> -e NAME -o <dir> [--scale N]  # A TEXTURED GLB of the whole
#   block (both RMB and RDB) plus PNGs: the RMB automap (64x64 building codes) in FALL.EXE's town automap colors
#   through the PAL.RAW beside BLOCKS.BSA by default (`3ad7b93d`; `--colors diagnostic` the hues), the diagnostic
#   ground grid (16x16 tile records; scenery dots); RDB top-down plan. The GLB needs ARCH3D.BSA beside
#   BLOCKS.BSA, i.e. a real ARENA2. ⚑ Unlike Battlespire's level export these are TEXTURED, because
#   TEXTURE.nnn is decoded and BSI.BSA is not (B0000002.RDB: 46/46 placements, 86 materials).
#   Retail: 920 RMB / 187 RDB / 187 RDI + "FOO" (a stray DOS dir listing). RDB width x height is
#   the number of object LISTS, not spatial cells — objects sit inside one 2,048-unit block, ⚠ with
#   7 STRAYS reaching 2,712 (measured X 0..2,064, Z 0..2,712 over all 187 retail RDB blocks; the
#   game-daggerfall board records the strays, this line used to drop them). ⚠ Y spans
#   -4,608..3,009 because dungeons DESCEND, so RMB's non-negative square does not transfer.
#   ⚑ All 22,961 modelled RDB objects resolve their ModelIndex to a numbered mesh id — used
#   DIRECTLY as a slot number into the block's 750-entry reference table, never scaled.
# ⚠⚠ ROTATIONS ARE 2,048 UNITS PER TURN (512 = 90 deg), so a stored value is DIVIDED by 5.68889.
#   DaggerfallBlockSceneAssembler MULTIPLIED until 2026-09-06 and skewed every rotated sub-block by
#   32.36x. Three retail populations settle it: the 9,005 RMB sub-block rotations take EXACTLY the
#   four values 0/512/1024/1536; 92.07% of the 236,250 per-model rotations lie in [0, 2048); 96.0%
#   of the 22,961 RDB Y rotations are multiples of 512 (X and Z zero on 97.9% — models stand up).
#   ⚑ Settled by each block's own 64x64 AUTOMAP, which is independent of the placement fields: on
#   the population rotation actually MOVES, 2,048/turn puts 32/32 models on a built cell while
#   63.28/turn manages 5/30 — WORSE than no rotation at all (17/32). ⚠ On the whole corpus the gap
#   collapses to 0.86 vs 0.80, so only the affected population discriminates. ⚠ That oracle cannot see
#   the SIGN (both score 32/32), and neither can a block-containment check of rotation alone (0.9997 for
#   both signs; "no rotation at all" 0.9971, the wrong scale 0.9946).
# ⚑⚑ SIGN AND FRAME ARE READ FROM FALL.EXE (RE-26, 2026-10-06; 1.07 + the 1.0 CD, capstone + unicorn;
#   docs/formats/daggerfall-fall-exe-scene-placement-20261006.md): build_rotation_3x3 (0x137000) builds
#   Rz(Z) Rx(X) Ry(-Y) on the native frame (+X right, +Y DOWN, +Z forward): Y NEGATED, X and Z not,
#   applied Y then X then Z. Emulated over all 22,961 retail RDB placements: Ry(-Y) 22,961, the unnegated
#   Y 11,587 (failing exactly the 11,374 with Y % 1024 != 0). ⛔ The sign used to "follow Battlespire's
#   measured raw-angle convention", which was wrong too (GAME.EXE negates Y the same way, RE-27).
#   ⛔ Per-object and symmetric-model checks are blind to it: fitted alone, each wrong placement is a
#   rigid map, only turned by 2Y. RDB positions are placed with nothing negated (0x366B1..0x3670D). RMB:
#   the sub-block POSITION is the engine's one reflection (Z = Z0 - slot.z about the block's FAR edge,
#   sub_1E854 0x1E88E..0x1E8C1); model offsets turn by Ry(-yaw) (sub_8302D) and are never reflected.
#   The engine shows its native frame right-handed (the mode 13h top-left raster is the one inferred
#   link), so BMT maps it by the half turn Q = diag(1, -1, -1): the reader writes (X, -Y, -Z) in stored
#   corner order and every scene places a model by Q R Q (det +1). ⛔ Until 2026-10-06 the reader's
#   (X, -Y, Z) made every standalone mesh the game's MIRROR IMAGE and the scene carried one reflection per
#   placement to compensate; both are retired. The legacy assemblers took FALL.EXE's rules the same day:
#   Ry(-Y), and the RMB composition above, which keeps 9,982/9,982 retail exterior sub-block models
#   inside their block square where the old "mirror once after composing" kept 9,954.
# ⚑ Both block families route into the GUI 3D level pane and both are probed by CONTENT, not name:
#   an RDB states its object-root offset as EXACTLY 9,532 at +12; an RMB's sub-block sizes must tile
#   inside the payload AND its own name must read as text. 920/920 and 187/187, with zero claims on
#   the 187 RDI or FOO. ⚠ The name check is what carries the 113 RMBs declaring ZERO sub-blocks
#   (witch covens, carnivals, ruins) — real city blocks made only of loose scenery.
# ⚑⚑ EXTERIOR (RMB) BLOCK NAMES AND CITY LAYOUT ARE READ FROM FALL.EXE (RE-30 + an independent verifier, 2026-10-08;
#   docs/formats/daggerfall-fall-exe-rmb-names-20261008.md; `DaggerfallRmbBlockName`, `DaggerfallExteriorLayout`):
#   name = PREFIX[BI] + c5 + c6 + c7 + c8 + ".RMB" with BI/BN/BC = exterior data +49/+113/+177 per slot and a 45-row
#   prefix table (TEMP twice, rows 13 and 14); c5 = (BC & 0x10) ? exterior byte +46 : 'A'; c6 = "ALMS"[(BC >> 5) & 3];
#   temples c7 = 'A' + (BC & 0xF), c8 = BN's first digit; else "0" + BN below 10, else BN's first two digits. Looked up
#   by the FIRST 8 CHARACTERS, case-insensitive, first match: 45,425/45,425 retail slots in 15,251/15,251 locations.
#   Grid = record HEADER bytes 103 x 104 (⚠ NOT exterior +40/+41: the two width-0 taverns 36:61 and 37:270 load
#   nothing); slot = row * w + col, row 0 SOUTH, col 0 west; block origin (X + 4096 col, Z + 4096 (row + 1)), its
#   north-west corner, X/Z = header int32 +7/+15 as stored; sub-blocks at (X0 + slot.x, Z0 - slot.z); block (row, col)'s
#   64x64 automap goes to composed cell row h-1-row, automap row 0 north. ⛔ Verifier corrections: 263 RMBs are never
#   referenced (123 unproducible + 140 producible but unasked, not "123 never asked for"); w/h swapped scores 13,373
#   (not 11,780); the climate near miss reads column (X >> 15) + 1, raising the ext +46 agreement to 15,157; the debug
#   blockStr copy is an unbounded strcpy; the 47 h = 8 grids end one unit past their pixel. Explore > Maps opens every
#   exterior (location > Exterior; its detail opens with the location's name, so the Worlds search finds it): 2D the textured top view of the 3D scene (TEXTURED TOP VIEWS below) + composed automap + blocks + buildings, 3D one RMB block document per slot; a sibling Wilderness entry (location > Wilderness) draws the location's resident terrain block (the WILDERNESS TERRAIN block below).
#   ⚑ That 2D map's "Automap (game colors)" layer (`3ad7b93d`; hidden under the top view since 2026-10-28, O-1;
#   docs/formats/arena-daggerfall-automap-colors-20261014.md): FALL.EXE's 26-byte town automap table (1.07 0x17A103,
#   1.0 0x169FD7) through PAL.RAW, not ART_PAL.COL; codes 0, 250 and 251 undrawn, 117 the sky entry 3; only where the
#   game opens a town automap (record header byte 105 in {0,1,2,3,5,6,8}: 9,373 locations). It supersedes the
#   diagnostic hues (then a hidden checkbox), which stay the only, visible automap elsewhere; a block's Inspection keys
#   the colors.
#   ⚑ Its BUILDING MARKERS take the town automap's four color classes (2026-10-21, `DaggerfallExteriorLegend`): a building's
#   class is the one the town automap DRAWS at its sub-block's origin, the pixel under its marker (`OriginCode`: automap row
#   z / 64, column x / 64), else, on an undrawn code or an origin outside the block (1,805 + 25 retail), the table's class
#   of code type + 1 (shops and services 0xF0, guilds and temples 0x65, taverns 0xC7, houses and the palace 0x4D; a type
#   with neither is "other", which no retail block holds). PAL.RAW's entries only where the game opens a town automap (BMT's
#   hues elsewhere and without PAL.RAW, and the Inspection says why). ⛔ Not the former five OKLCH groups (palace its own,
#   taverns with guildhalls). Measured over the 920 RMBs: the marker shows the automap pixel's color at 7,175 of the 7,175
#   drawn origins (type + 1 alone 7,172: GEMSAL03's gem store and HAL's and KRAVAL00's temples sit on house code 19; palace
#   its own 7,150; taverns with guilds 6,885; the pixel read transposed 6,757); Daggerfall's markers 603 of 603.
#   ⚑ TEXTURED TOP VIEWS (2026-10-28, `69a7c34a2`, investigators + binding verifier;
#   docs/formats/daggerfall-top-views-20261028.md): an exterior's and a dungeon's 2D map opens on "Top view
#   (textures)" (DaggerfallExteriorTopView, DaggerfallDungeonTopView), WorldTopDown over the 3D view's OWN scene document
#   (DaggerfallExteriorSceneBuilder.Build / DaggerfallDungeonSceneBuilder.Build), its models read by SceneModelAsync, the
#   same gate-free read LoadModelAsync serves the 3D view (review DR-S9), one TopDownTileSource per layer registered by
#   DaggerfallWorldSource.RegisterTiles (the wilderness's route; G2: LoadMapAsync reads no model). Exterior: block keys read
#   WHOLE (ground, season, the north-row stamp in the key), scene.editor hidden, fronts only, flats laid flat (below);
#   ladder = the default frame (grid padded 256), 64 px a ground tile down to 1. Pins (V-1/V-2): Daggerfall city 9,889 drawn
#   ground tiles and 6,495 holes (Wayrest, Sentinel the same), its north block row 95 (195 with the stamp ignored); holes
#   are transparent. The game automap and the hues stay layers, hidden (O-1). FALL.EXE's automap content sits 32 units
#   south-east of the geometry in three towns (not Sentinel): never move the overlay. Dungeon: ONE identity instance, fronts
#   only (with both sides a ceiling's back is the top on 97%+); 31% of the covered area hides a lower floor and floors sit on
#   a 256 lattice (94%), so the map offers "All" plus one slice per storey (TopDownSurfaceSet.Below: strictly below
#   256 (k + 1) - 0.5, straddlers clipped), one exclusive group, the start MARKER's storey visible (PH 6, TK 2, SB 7; no
#   marker: "All"); storeys from the drawn objects' heights (no mesh read); ladder padded 512. ⚠ A failed instance FAILS
#   the whole top-view layer (TopDownTileSource refuses the set; the CLI too). ⚠ The dungeon grid's orientation has NO
#   retail control (edge IoU 0.2473 rule vs 0.2458 z flipped): its test is synthetic. ⚠ Slices are a presentation choice:
#   FALL.EXE's dungeon automap (fog, AMF) is not read. CLI: classic map export <root> --world-entry <catalog id>
#   [--storey every|all|start|K] [--colors textures|automap|diagnostic] [--scale px a cell]: --scale a power of two
#   from 1 to 64 px a ground tile (128 for a dungeon), automatic the largest within 4,096 px; --colors automap or
#   diagnostic only for an exterior (automap only where the game opens one, and with PAL.RAW), written at their own
#   size (one pixel an automap pixel, 64 a block), so --scale and --storey refuse with them; --storey only for a
#   dungeon; --entry, --location, --weather or --thin-walls given with --world-entry refuse. The PNG is STAGED
#   (StagedStreamExport; Arena's top view through TopDownPngExport too): an existing file is replaced only by a
#   complete image, and a cancel or a failure leaves it (ClassicMapExportCommandTests:
#   TopView_CanceledBeforeRendering_PreservesDestination and
#   TopView_PublicationFailure_RemovesStageAndPreservesDestinationDirectory).
#   ⚠ G1 is OPEN: the four cases of DaggerfallWorldMapOpenBenchmarkTests.MapOpen_MeetsGateG1 (Daggerfall, Wayrest,
#   Arkbridge, Scourg Barrow) miss their latency or allocation bounds (`69a7c34a2`).
#   ⚑ LAID FLATS IN THE TOP VIEWS (2026-11-20, `efa8b3c6f`; DF-FLATS-TOP-VIEWS): until then no Daggerfall top view drew
#   a flat (TopDownSurfaceBuilder skips every billboard node, and every flat is one): a dungeon's flats were dots in its
#   Objects layer only, an exterior's had no marker at all, and the wilderness top view did not load its 16 scenery
#   chunks. Now the builder takes an adapter's rule that lays a billboard node's own mesh flat
#   (TopDownBuildOptions.LayBillboard, off by default, so every other game is unchanged), and the exterior, dungeon and
#   wilderness top views set it (DaggerfallTopViewFlats): every flat the 3D scene places (RMB block and sub-block flats,
#   persons, RDB flats, wilderness nature flats; never TEXTURE.199, which builds no sprite) is drawn as the 3D view's
#   own quad (frame 0 of an animated record), laid as FALL.EXE's pitch-only flat matrix lays it under a camera looking
#   straight down, north up: its bottom edge on its point (the anchor, a dungeon flat's lift applied), its width east to
#   west, its height toward the map's top, the picture upright and never mirrored, at the game's size ((256 + ScaleX) &
#   0xFFFF, unchanged). ⚠ FALL.EXE has no such view and its pitch is never read at a right angle: this is the engine's
#   construction taken to the top view's camera, not a measured picture. The height is a presentation choice: exteriors
#   and wildernesses (Lay) lay the quad at the height of the sprite's TOP (at its anchor it would tie with the ground,
#   and a slope rising north of it would cover it); dungeons (LayAtStoredPoint) at the flat's STORED POINT, the height
#   of the Objects layer's dot (which sits on the sprite's bottom edge) and of the start storey, so a flat shows in the
#   slice of its stored point's storey: over the 7,763 non-editor retail placements that slice differs from the storey
#   of the floor the flat stands on for 175 (2.25%), against 369 (4.75%) at the top
#   (TestOutput/matrix-plan-20261116/DF-FLATS-TOP-VIEWS/review/slice_options.py). Laid triangles are counted apart
#   (TopDownCensus.LaidBillboardNodes, LaidBillboardTrianglesOutsideLadder), so TrianglesOutsideLadder still pins the
#   models (0 on retail); a laid flat that reaches past the ladder (the retail sub-block flats stored block-absolute, a
#   wilderness flat on the block's north rows) is drawn where it lies inside. The wilderness top view walks its scenery
#   chunks through the level's cached chunks. `classic map export --world-entry` writes the same pictures; its census
#   line is unchanged. Measured on the Steam install's BLOCKS.BSA and TEXTURE files
#   (TestOutput/matrix-plan-20261116/DF-FLATS-TOP-VIEWS/measure): GRVEAL00.RMB holds 6 flats (TEXTURE.210 record 6
#   lamps, 16 x 94, scale 0), TVRNGS04.RMB 63 (TEXTURE.301 record 2, 21 x 68 at ScaleX 128, drawn 31.5 x 102 block
#   units), N0000000.RDB 134 (TEXTURE.210 record 19, 41 x 93, lift 46); their sizes, scale factors and lifts equal the
#   3D view's flat arithmetic. Not measured: the retail counts of laid flats. The 1.0 CD and the 1996 demos take the
#   same code, not looked at. Tests: DaggerfallTopViewFlatsTests (default suite: Test Hold's laid flat through the tile
#   sources' and the CLI's route, with an empty view, a centered, upside-down or mirrored sprite, the anchor's height
#   and no lift as near misses; the builder alone, every option set, Test City's wilderness chunks),
#   DaggerfallTopViewFlatsRetailTests (opt-in: Daggerfall city and Privateer's Hold, their images decoded; 2 of 2 passed
#   when `efa8b3c6f` was built). Open: whether FALL.EXE's camera pitch can reach a right angle (not read). Not yet
#   looked at in the app window.
# ⚑⚑ RMB CONTENT IS READ FROM FALL.EXE (RE-31 + an independent verifier, 2026-10-08; docs/formats/daggerfall-fall-exe-rmb-content-20261008.md):
#   every RMB model turns by Rz(C) Rx(A) Ry(-B) of its record's +0x30/+0x34/+0x38 (& 0x7FF), a sub-block's yaw added to B; heights over
#   one flat ground H = 0 (FALL.EXE flattens a city's terrain; a wilderness entry stands each block on its plateau's level): block-level content at y, a sub-block's at y - 6 (FALL.EXE 1.0: y - 4).
#   Default state (marker option off, by day, entered in play): TEXTURE.199 = editor markers (markers row, never billboards); a block
#   flat with +0xE != 0 is a kind-8 person (sub_845f1) drawn like a misc flat with its own texture (B5; persons row; FLATS.CFG '?' hides
#   it only under DAGGER.GRD or a save-load build); archives 502-504/510 draw the climate's nature set, record & 0x3F.
#   ⚑ Dungeon (RDB) TEXTURE.199 flats are kind-0x22 MARKERS too (role by record & 0x1F; #10 Start exists only in the grid slot whose
#   entry carries the 0x400 start flag; serials = root u32 +31 plus counter A from 2, or B from 0xFA00 for #11/#18), and every model
#   plane draws sub_145CD's texture SET for its context (`DaggerfallTextureVariants`; rmb-content doc section 12). B5 + B12, 2026-10-09.
#   ⚠ Retail sub-block flats store BLOCK-ABSOLUTE positions, so the engine's composition puts 114 of 158 outside their block: placed as the
#   engine does and reported, never "fixed". Ground: record t & 0x3F, U/V jump tables at 2k + b0/b1 (k = t >> 6), texels 1..63 from the NW
#   corner; ground set by climate (+1 winter, +2 rain); ⚠ block document keys carry the climate: daggerfall/rmb/<climate>-<variant>/NAME.RMB (an exterior's variant is sub_88A68's at the default moment since 2026-10-27, O-W4 M1: winter for classes 1, 3 and 5, so 231-winter, 223-winter, 224-dry; a wilderness's objects-only reads .../objects/NAME.RMB).
#   ⚠⚠ NORTH-ROW STAMP (sub_88551 0x885E2..0x885FA, read; measured; seen in the Daggerfall city capture): when the far edge has
#   (Z0 & 0x7FFF) == 1 the stamp writes the ground AND scenery ONE TILE ROW SOUTH: RMB rows 0..14 on map rows 1..15, RMB row 15 DROPPED,
#   map row 0 left to the terrain; models, flats and heights do not move. Fires on exactly row 7 of the 47 eight-row locations (288 of
#   45,425 slots, all WALLAA00/01/04/08). Capture: shifted 95/95 tiles equal, unshifted 103/195, shifted north 36/195. A block does not
#   know its row: the exterior decides per slot (DaggerfallExteriorSceneBuilder.GroundShifted) and keys the document
#   daggerfall/rmb/<climate>-<variant>/ground-shifted/NAME.RMB; a layout cell carries GroundShifted.
```

## Notes that followed `classic dungeon` in the command list

```text
classic dungeon info <ARENA2|dir> [-e NAME] [-l N]  # List MAPS.BSA dungeons, or one dungeon's
#   block grid (X, Z, resolved RDB name, start flag). -e is a SUBSTRING of the location name.
classic dungeon export <ARENA2|dir> -e NAME -o <dir>  # Assemble a WHOLE dungeon into one textured
#   GLB - every block of its grid, not one block at a time. Privateer's Hold: 5 blocks, 365/365
#   placements, 478 materials, extents 6,080 x 6,016 (a 3x3 block footprint).
# ⚑ BLOCK NAMES ARE MEASURED, NOT PORTED: a dungeon block's (BlockIndex, BlockNumber) resolves to
#   letter + 7 digits + ".RDB", letters "NWLSBM" indexed by BlockIndex. Derived by comparing the
#   number SET each index uses against the set each letter ships in BLOCKS.BSA over all 62 regions
#   - 4,232 dungeons, 40,263 references, ALL resolving, and all five sets IDENTICAL (not merely
#   same-sized). ⚑ The S family settles it: its three non-contiguous strays 204/205/999 appear on
#   both sides, which chance cannot reproduce. ⚠ Index 2 ('L') is UNUSED by retail and must stay in
#   the table - dropping it shifts S/B/M down one and mis-resolves three families at once.
# ⚠⚠ A block's Z GRID INDEX IS NEGATED in a BMT document, its X index is not. FALL.EXE ADDS both
#   natively (+2048 gx, +2048 gz; 0x366BF..0x3670B, RE-26) and BMT's frame conversion negates Z, so
#   compose the offset in the SAME frame as the block transform: added natively, negated after a
#   z-negating conversion. Mixing the two (adding +Z*2048 after the conversion) reflects the whole grid:
#   every block internally correct, the dungeon laid out backwards. (The legacy per-block transform
#   mirrored z to 2048-z itself until the 2026-10-06 chirality fix; it now places natively.)
#   ⚠ load_dungeon_block walks only object lists j*width + i for i, j in {0, 1} (0x35F4A..0x35FEE), so
#   the game never loads 78 of the 22,961 RDB models (lists 2, 6, 8 and 9 of 4x4 blocks); the cut-2
#   scene keeps them as native rows with a diagnostic and does not draw them by default (owner ruling
#   2026-10-06; possible cut content, listed on the game-daggerfall board); since 2026-10-14 (owner
#   ruling) they are also placed in the scenes' default-off scene.editor layer set as unloaded:k, which
#   the Daggerfall world adapter opens turned off (Layers shows them).
#   ⚑ rdb_parse_objects DELETES a model whose slot text's first 3 chars atoi to 703 or 704 when the block's
#   MAPS.BSA GRID entry is not (0, 0) (1.07 0x362EA..0x36338, 1.0 0x35781..0x357CF; sub_8DA4D; read + emulated
#   in both builds + verified, 2026-10-08, TestOutput/fall-exe-dungeon-70300-verify-20261008/REPORT.md). Only
#   "70300" qualifies: 144 records in 142 blocks, 7,214 placements deleted in 3,446 dungeons (loaded lists;
#   7,287 / 3,456 over every list). ⚠ The code reads the GRID bytes, not the start flag; retail cannot tell
#   them apart (every start block is at (0, 0)), so only the code and a synthetic test can. Same handling as
#   the 78: native row (`deleted` true) + `bmt.daggerfall.scene.grid-deleted-models`, not drawn by default
#   (deleted:k in scene.editor); a block read ALONE has no grid entry and draws it. Tower Kingsley is 13 blocks
#   (16 is its region): 3 deleted.
#   ⚑ DUNGEON FRAME CLEAR READ (classic-frame-clears-20261022.md section 2): FALL.EXE fills every pixel no span
#   covers with palette index 0xDF in buildings and dungeons (sub_50C23; sub_12A98B mode 0): PAL.RAW (3, 3, 3),
#   (12, 12, 12) promoted; ⛔ not ART_PAL.COL's (15, 15, 15). DaggerfallDungeonSceneBuilder.FrameClear reads the
#   install's PAL.RAW (retail's color without one). Exteriors: FALL.EXE's sky pass sub_3478D writes every byte of the
#   3D view before the scene (mode 2 fills nothing), so the sky IS the exterior clear: `DaggerfallSkyBackground` (the
#   next block).
#   ⚑⚑ EXTERIOR SKY READ + EMULATED (2026-10-26, investigator + binding verifier: a model equal to FALL.EXE on 3,000 of
#   3,000 states, 18 near misses each failing; docs/formats/daggerfall-fall-exe-exterior-sky-20261026.md): by day file
#   T[W[w] x 3 + C[class] x 15 + v], v = rand() % 3 after srand(day); time step f by minute (31 from 08:04 to 15:56);
#   h = trunc(180 (hi(16 Y C(p)) + hi(48000 (-S(p)))) / 3000) over the 2^28 sine table, Y 450 full / 140 reduced;
#   rows: image row max(0, 139 - h) + s for s < h + 75, else image A (213, 2); columns from (yaw - 705) & 2047, 511
#   shown per quarter, image B only in the sun's quarter (0 before noon, 2 from noon), q + 1 not wrapped; steep (h <=
#   -75) the haze byte 0; fog 0x77; night NITE + 300 stars, 0x0F below; 0xDF over the view when the band shows (h >
#   -75) and weather' > 1; a steep night view stays 0x0F. DAC 1..31 = the frame palette >> 2 (NIGHTSKY by night), 255
#   by time, the rest PAL.RAW, promoted. BMT (`DaggerfallSkyBackground` on every exterior and wilderness document): the steady state
#   at noon of day 363 (variant 0), clear weather (owner decision O1, 2026-10-26), the full view, screen-anchored at the
#   viewport (fx = 5 fy / 6, X(x) a FLOOR division, never C#'s `/`; the native frame at integer magnifications).
#   ⛔ Climate 223 indexed raw reads the desert's sky: FALL.EXE stores 228. Not drawn: moons, rain and snow overlays,
#   the dawn quirk. Known (V6, read), not implemented: DAC 1..31 and 255 are global, so FALL.EXE shows exterior
#   textures of those indices in the sky's colors (BMT draws them through ART_PAL.COL; which textures use them is
#   Open), and the town automap's code 117 in the sky's entry 3 (BMT keeps PAL.RAW's).
#   ⚑ Daggerfall TEXTURE SAMPLING: its XnGine models and its flats declare NEAREST samplers (`52285f1dc`;
#   XnGineModelTextures, where Battlespire's and Redguard's models keep automatic filtering, and DaggerfallSceneFlats),
#   and Explore > Maps opens a Daggerfall or Shadowkey source with the 3D view's distant filtering (display mipmaps)
#   OFF, every other classic world ON (`c990cb0a1`, Shadowkey since `d1500069b`: 6r51.app point-samples every surface,
#   0x1005116C / 0x10056288; ClassicWorldMapPane.PresenterOptions): the source's default applies when it opens or
#   reloads, before its first entry, and a manual choice holds across that source's entries (Daggerfall GUI-accepted
#   2026-10-27, TestOutput/daggerfall-filter-default-20261027/qualification.json; Shadowkey's GUI acceptance is open:
#   the commit leaves the interactive gates separate). ⚠ `render classic-world` does not read this pane option: it
#   point-samples only under --faithful.
#   ⚑ MODEL PLANE TEXTURE COORDINATES are FALL.EXE's (2026-11-16, `1369cde27`; DF-PLANE-UV: read from
#   FALL.EXE 1.07 and checked by an independent reader with its own loader, an emulation of 0x13FE15 over all 10,251
#   ARCH3D records and its own arithmetic). When a model loads (sub_85407 -> 0x13FE15 -> 0x13FF0E), each plane with
#   texture word 0x100 or more gets one texture gradient per coordinate from corners 0, 1 and 2 ONLY (0x13FF65): corner
#   1's stored u, v are differences from corner 0, corner 2's from corner 1; corners 3 and later are never read. The
#   intermediates are 64-bit, but the final multiply-and-add of each component is 32-bit (0x140131..0x1401C8): each
#   component is kept modulo 2^32, and that wrap is what the game draws. u(P) = u0 + Gu . (P - P0) / 2^33 in stored
#   units (16 per texel). NO OBJECT ID IS TESTED: the reference's packed-UV unfold below id 905 (Daggerfall Unity's
#   UVunpack, ported 2026-09-04) is not the game's and is gone for Daggerfall. Before, the app drew the plain
#   differences, and below id 905 that unfold. Counted separately (the lane's decoder and the verifier's walk; opt-in
#   pins as predictions): (a) 5,182 of the 191,323 gradient planes wrap, in 766 records (657 planes in 144 records below
#   id 905), among them the 18 roof-garden records 21x11 / 21x18: record 21818 draws one texel per world unit sheared 45
#   degrees (u = X + Z + 960, v = Z texels), not the 15-to-1 stretch the plain differences give; (b) below id 905, 411
#   planes in 110 records lose the unfold: 141 of them wrap (in (a)), 270 do not: 269 corner-0-only shifts of 512 texels
#   in 24 records, invisible on their power-of-two textures, and record 130 plane 24 (corner 1's v), visible; (c) 13
#   records change by (b) alone, so 779 records change an exported value and 767 a picture. Every other plane keeps its
#   values: the plain values at ids 905 and above, bit for bit. Routes that know a record is Daggerfall's draw the
#   game's rule: Explore > Assets inside an install and a numbered ARCH3D archive opened outside one (decided from the
#   archive's own directory, never a file name), `render classic-model`, `classic mesh export`, `mesh info|convert`, the
#   block and dungeon panes and exports, and the Daggerfall world and block scenes
#   (Core/Formats/Xngine/Mesh/DaggerfallPlaneTextureRule.cs; XnGineUvHandling.DaggerfallProgram; the ModelDocument
#   reader's diagnostic bmt.xngine.uv-gradient-wrapped). UNCHANGED where the game is not known: a loose mesh file with
#   no install around it keeps the reference rule at id 0 with the no-install note, and the ModelDocument reader whose
#   game identity answers Unknown keeps the plain rule without the wrap. Battlespire and Redguard keep the reference
#   rule, bit for bit, until GAME.EXE's and RG.EXE's plane gradient routines are read. NOT ESTABLISHED, kept as before
#   and counted: a non-power-of-two texture size takes mask 0xFF in the program (a 256-texel wrap that reads past the
#   picture; 1,409 gradient planes, 15 wrapping), and a texture holding a 0 texel skips the mask write at 0x135F71 (192
#   textures, 16,429 planes): the app repeats both at the picture's size. Not traced either: the units link through the
#   draw's run-time patched multipliers (0x15BBDB / 0x15BBE2). The authors' own spare corner values on most wrapping
#   planes record the UNWRAPPED mapping (1,407 of 3,663 agree with it alone, 266 with the wrapped alone): the shear is
#   very likely not what their tool showed them; the app draws what the game draws. Measured on the Bethesda session's
#   build 20: the opt-in plane class (DaggerfallPlaneTextureRuleRetailTests and its group) passed 61 of 61, asserting
#   191,323, 5,182 and 766 for (a) and 411 in 110 for (b), and `render classic-model` changed 21818 and 21811 and left
#   44005, 23001 and 58002 identical (TestOutput/evidence-20261116/18-df-plane-uv-cli/compare-20.txt). Evidence:
#   TestOutput/matrix-plan-20261116/DF-PLANE-UV/READ.md, verify/VERIFY.md.
#   ⚑ MODEL PLACEMENT COUNT (2026-11-19, `574b5fb8f`; DF-MODEL-PLACEMENTS, on the two readings of 2026-11-18,
#   TestOutput/matrix-plan-20261116/DF-MODEL-21818, where/ANSWER.md and where-verify/VERIFY.md): Explore > Assets'
#   preview of a Daggerfall model and `classic mesh info <ARENA2> -e <id>` say how often the game's BLOCKS.BSA places it
#   (the pane: assets-gallery.md, MODEL PLACEMENT LINE). The count (Core/Formats/Daggerfall/DaggerfallModelPlacements)
#   reads only the MODEL records, with BMT's own RMB and RDB readers: outside = an RMB's sub-block exterior models and
#   its block-level models (id ObjectId1 x 100 + ObjectId2), interiors = an RMB's sub-block interior models, dungeons =
#   an RDB's modeled objects in the lists FALL.EXE loads (load_dungeon_block walks only lists j x width + i for i, j in
#   {0, 1}; the id is the slot's text); the 78 RDB records in lists it never loads are counted apart, never as
#   placements. A value that merely equals an id (the ten u16 hits of 21818 in BLOCKS.BSA are file offsets) counts
#   nothing. Measured on the Steam BLOCKS.BSA (32,884,997 bytes) by a Python reader of the same rules, 2026-11-19: 9,982
#   sub-block exterior, 9,153 block-level, 226,268 interior and 22,961 dungeon models (78 never loaded), 2,474 ids; the
#   1.0 CD's loose BLOCKS.BSA is byte-identical (md5 55256fca9a3cd8e6bb3877c94c96658b). 7,764 of ARCH3D's 10,237 ids are
#   never placed (7,763 in no list, and 9004 only in lists the game never loads). ⚑ 21818 is NEVER placed by any block,
#   and neither is any of its kit's 576 records (21000 to 21863, a modular roof-garden kit on a 128-unit grid); the same
#   128 x 128 square IS placed under 1000, 1100, 1300, 1500, 1700 and 1800 as interior floors (862 + 197 + 45 + 6 +
#   137 + 1 = 1,248), where its 64 x 64 texture shows 2 x 2 upright at one texel per unit. The app keeps drawing 21818
#   by FALL.EXE's plane rule (MODEL PLANE TEXTURE COORDINATES above): the sheared picture is the record's own. 41710: 43
#   placements in 25 blocks (19 outside, 24 dungeons). PROGRAM LOADS: of the 12 callers of FALL.EXE 1.07's
#   load-by-number helper 0x8523E (id = eax x 100 + edx), two pass constants, eax = 0x19F with edx = 6 and 8: 41506 (in
#   no block) and 41508 (once, SHIPAA00.RMB, an interior); the code loads them, when is not read, and their detail alone
#   says "FALL.EXE's code also loads this model by number." (DaggerfallModelPlacementText.ProgramLoadedModels; no other
#   id is listed: no reading establishes another). NO CLAIM WITHOUT THE DATA: no BLOCKS.BSA, an unreadable one or a
#   block that fails to parse gives no line at all, never "never placed". DaggerfallModelPlacementIndex counts once per
#   BLOCKS.BSA for the process (keyed by path, length and write time, four kept; an unreadable archive is read again at
#   the next selection, an incomplete count is kept), never for a gallery tile; the Python pass takes 1.53 s, the C#
#   pass is not measured. Not searched: quest files, saved games, models the program loads by number other than the two,
#   and MAPS.BSA (a block many locations use counts once; the per-location deletion of slot class 703 and 704 models is
#   not applied). ⚠ Found, not fixed: DaggerfallRmbBlock.Parse reads sizes[i] for every sub-block the header's count
#   byte declares (up to 255) while the size table holds 32, so a block declaring 33 or more throws
#   IndexOutOfRangeException, not InvalidDataException (IsRmb refuses such a block first; Parse alone does not); the
#   count takes it as a failed block (DaggerfallModelPlacements.IsBlockParseFailure) and claims nothing. Tests:
#   DaggerfallModelPlacementsTests (default suite, synthetic blocks: each list under its kind, a never-placed model and
#   its near misses, a record offset equal to an id, the four corner lists, no answer for an incomplete archive, a 33
#   sub-block block as a failed block with no exception, the line, the detail and the program-loaded sentence),
#   DaggerfallModelPlacementsRetailTests (opt-in: the Steam and 1.0 CD counts and the two `classic mesh info` lines; 3
#   of 3 passed when `574b5fb8f` was built). Not yet looked at in the app window.
#   Daggerfall SAVEn slots (`Core/Formats/Daggerfall/DaggerfallSaveSlot`, Bucket-B only — Steam ships
#     SAVE0..SAVE5 as autocloud stubs, so a slot is recognised by SAVETREE.DAT, never by the directory).
#     `SAVETREE.DAT` tiles EXACTLY: 19-B header (i32 version, i32 X/Y/Z, u16 index of the current
#     place in its region's table, u8 environment 1 outside / 2 building / 3 dungeon), an
#     i32-prefixed building block of 26-B records, then {i32 len; len bytes} records (len 0 = separator)
#     of a 71-B root + data, and a TRAILER the DFU reference never sees: u32 count, count x 39-B entries
#     keyed by record id, u32 0. ⚠⚠ DFU's "type 7 Light records are 39 x length" is a MISREADING of that
#     trailer (its first byte is a record id's low byte) and its break-on-overrun silently discards it.
#     ⚑ Root byte 35 == 0xFF marks the records that own a trailer entry — 23/23, as a two-way set equality.
#     Retail SAVE0: 64,836 B = 19 + 4 + 158 records + 2 separators + 4 + 23x39 + 4.
#   ⚑ THE SAVE'S PLACE (DF-SAVE-PLACE, 2026-12-17; FALL.EXE 1.07 read with our own LE loader and capstone): the
#     header's u16 is the current place record's OWN index. Every MAPPITEM and MAPDITEM header holds its index at
#     +0x1B (19,483 of 19,483 retail, both 1996 demos too); loading a place copies the header's first 0x37 bytes
#     into the tree's location record (0x86B0B) and the writer (0x7A72E) saves its +0x1B. The loader (0x7A983)
#     takes the region from SAVEVARS 0x173A and calls 0x876AD: environment 3 reads MAPDITEM.nnn at the index
#     (0x1E0C6), 1 and 2 MAPTABLE.nnn (the index MAPNAMES and MAPPITEM share); 0xFFFF is no place. The name is the
#     record header's 32 bytes at +0x47. ⚠ Read as a MAPDITEM index everywhere, the word names the wrong place
#     outside: 179 is Privateer's Hold in MAPPITEM.017, The Sepulcher of Darkenezzar in MAPDITEM.017. The save
#     view shows Place (from the MAPS.BSA of the slot's parent) and Place index; DaggerfallSavePlaceRetailTests
#     checks the staged saves against `DF-SAVE-PLACE/oracle/place_oracle.py`.
#   ⛔ A record id is (LocationId << 16) | serial, but the EXTERIOR LocationId is NOT among them: the
#     census is 0xC382 x125 / 0x0001 x17 / 0x0064 x11 / 0x02BC x3 / 0x5439 x1 / 0x5513 x1 = 158, and
#     0xC3810001 (the exterior) appears only in SAVEVARS +0x17AC. ⚠ One id is DUPLICATED (0xC382FA01).
#   ⚠⚠ The Character body's tail fields are at +0x1F9 (u32 51,250), +0x1FD (u32 game-time stamp ==
#     SAVEVARS gameTime) and +0x20D (gameTime - 1) — NOT +0x1F8/+0x1FC/+0x209, which read 13,120,000 /
#     134,155,008 / 0. Its +0x230 CAREER is a CLASS??.CFG image, byte-identical to CLASS12.CFG on retail
#     (runner-up 47/74 over 19 files).
#   ⛔ A Spell record's Index byte is a SPELL ID, NOT its position in SPELLS.STD and not "position + 1":
#     the six retail pairs are 10/9, 44/41, 7/6, 44/41, 29/27, 10/9 — "+1" holds on 3 of 6 — and STD id
#     58 is carried by two records. Find a spell by SEARCHING for a byte-identical 89-B record, never by
#     indexing. ⚠ Do not let the fixture mislead you: "Free Action" happens to be id 10 at position 9.
#   `SAVEVARS.DAT`: 62 x 80-B region blocks at 0x3DA, so the table ENDS AT 0x173A. ⛔⛔ 0x1738 is NOT a
#     free scalar — it is region 61's PriceAdjustment (0x3DA + 61x80 + 78), and a reader that also
#     surfaces it as "Unknown1738" is reading the same two bytes twice; we shipped that and published
#     886 as an open question. ⚑ The base is MEASURED, against the NEAR MISS: at 0x3DA the 62 price
#     adjustments are 757..1246 with region 17 = 813; at 0x3D2 (the base implied by an "end at 0x1732"
#     typo) all 62 price adjustments, legal reputations and persecuted-temple ids are 0. The only
#     genuine unknowns left are 0x1748 (8 B) and 0x1796 (525,007).
#     The file STATES its faction count (u32 @0x17CC = 366) and the 92-B records run to EOF; the reader
#     refuses a file where the stated count misses EOF (DFU derives it from the length instead).
#     ⚑ 366/366 resolve against ARENA2\FACTION.TXT — but only if you keep EVERY name an id declares and
#     TrimEnd BOTH sides. ⚑ Why: the 366 records span only 365 DISTINCT ids, because id 77 is stored
#     TWICE (slots 129 and 135), once per name FACTION.TXT declares for it ("The Guildmaster" and "The
#     Master of Initiates"). Measured over all three readings — all-names + TrimEnd: 0 mismatches;
#     first-name-wins: 1 (id 77); no trim: 1 (id 420, "The Dust Witches ", with a space the game never
#     trimmed). ⛔ "365 of 366, and the data is just like that" was published once and is WRONG.
#     gameTime is MINUTES @0x3C9 over 30-day months / 12-month years, minute 0 = 00:00 1 Morning Star
#     3E404; 524,043 = 22:03, 4 Morning Star 3E405 (`DaggerfallGameTime`).
#   `RUMOR.DAT` is a pure walk of {34-B header, textLength bytes} — the NUL terminator is INSIDE the
#     length and 0xFD is the line break. `BIO.DAT` is NUL-separated lines terminated by an EMPTY line
#     (the file's last byte is a NUL, so a naive split leaves two empties). `IMAGE.RAW` is 4,000 B =
#     80x50 8-bit indices through ARENA2\ART_PAL.COL (776 B: 8-byte header + 768 palette bytes, max
#     component 255, so FULL-RANGE 8-bit — promoting it as 6-bit VGA makes it four times too dark).
#     ⚑ FALL.EXE 1.07 bears the palette out (2026-12-17): its load screen blits each IMAGE.RAW 80 x 50 onto
#     LOAD00I0.IMG (64,000 B, no palette) under the palette loaded at start, PAL.RAW, which equals ART_PAL.COL >> 2 on
#     all 256 entries in the Steam build and the October 1996 demo; FALL.EXE never names ART_PAL.COL. `save report`
#     writes the picture as screenshot.png; a slot with no ARENA2 beside it gets a Reader row instead.
#     ⛔⛔ A HEADERLESS image's STRIDE cannot be settled by "the HUD strip is brighter than the view":
#     measured 76 -> 2.042, 78 -> 2.187, 79 -> 2.201, 80 -> 2.199, so the NEAR MISS SCORES HIGHER than
#     the truth and every stride from 76 up passes a 1.8 gate (only 40/50/64/72 -> 0.87/0.92/1.24/1.78
#     fail). ⚑ VERTICAL COHERENCE settles it, as it did for Redguard's WLD rows: the mean absolute
#     difference between vertically adjacent pixels has a UNIQUE minimum at 80 (11.600) over 60..120,
#     runners-up 81 (12.674) and 79 (12.697). ⛔ A per-column HUD-boundary standard deviation was tried
#     and PREFERS THE WRONG ANSWER (79 -> 12.62 vs 80 -> 13.98) — do not re-try it.
#     `AT<LocationId>.AMF` = u32 game-time + 10,240 B, equal to the type-0x33 DungeonAutomap record's
#     first 10,240 bytes except root bytes 39-41 and 67-69, which it zeroes.
#   THREE SAVE VERSIONS (2026-12-15, DF-DEMO-SAVES; read in four FALL.EXE with our own LE loader and capstone): the
#     tree's version word is 0x125 for the 1.0 CD (it refuses any other), 0x126 for the patched release and Steam
#     (accepts 0x125 and 0x126), and 0x300 in the October 1996 demo's six prepared saves (both 1996 demos accept 0x125
#     to 0x300). SAVETREE.DAT has one layout in all three.
#     ⚠ SAVEVARS.DAT has no version word and moves its faction table: every release reads the same 57 fields up to
#     0x17C0, then the 1.0 CD the count (table at 0x17C4), the patched release three more u32 (skipped for a 0x125
#     save; table at 0x17D0) and the demos those three and 36 bytes (table at 0x17F4). The reader takes the one place
#     whose count reaches EOF.
#     The demo's SAVE3 holds a nested SAVE3\SAVE1, outside the six slots: a played save of the full game (0x125, region
#     Daggerfall, quest _BRISIEN), the corpus's only save of that version. The 1.0 CD itself ships no save.
#     ⚑ The 26-byte building block is MAPS.BSA's building table of the place the player is in: the demo's 166 records
#     equal location 50002's in order and in every field but the faction: the 138 the map leaves at 0 hold 520.
#     ⚑ Six of the seven characters' career blocks equal a CLASS??.CFG of the demo's own ARENA2 byte for byte; SAVE2's
#     Protector is a custom class. Tests: DaggerfallSaveTreeTests and DaggerfallSaveVarsTests (default suite),
#     DaggerfallSaveVersionsRetailTests (opt-in: the seven demo saves against a Python reader's values).
#   THE PLAYER'S SIDE OF A SAVE (2026-12-15, DF-SAVE-DETAILS; `Core/Formats/SaveGame/DaggerfallSaveCharacterFields`,
#     shown by Explore's Saved games, `save decode` and `save report`): statistics, skills, reputations, status
#     effects, guilds, equipment, spells, belongings by container and quests. Rules read in the Steam FALL.EXE (sha256
#     0c89487d...) with our own LE loader and capstone; the addresses below are linear.
#     ⚠⚠ Only records under the Character record are the player's: Container records (type 0x34, kind = root sprite
#     index) own the Item records, and the player's Spell records hang off the Spellbook item (group 27, index 0). The
#     corpus SAVE0 holds 15 items and 6 spells, of which 9 items and no spell are the player's: 3 items and 4 spells
#     belong to a corpse, 3 parchments to a quest that keeps them outside the inventory (parent 0x2BC), and 2 spells
#     to a parent the tree does not hold.
#     Container kinds: 0 weapons and armor, 1 magic items, 2 clothing and miscellaneous, 3 ingredients, 4 wagon, 5
#     house, 6 ship, 7 tavern rooms, 8 items left for repair.
#     Fatigue (+0x9B) counts 64ths of a point; the most is current strength + endurance.
#     ITEM TEXT: the chooser at 0x954E0 takes TEXT.RSC 1000 to 1015 by group. Armor and weapons state material,
#     condition and weight; arrows (3, 18) weight alone; books (7) and (27, 2) worth and weight; the rest condition,
#     worth and weight. Condition = current x 100 / max (0 when max is 0), the first limit not exceeded of 1, 5, 15,
#     40, 60, 75, 91, 101: Broken, Useless, Battered, Worn, Used, Slightly Used, Almost New, New. Weight is in QUARTER
#     kilograms; arrows multiply it by the count byte (+49). Material word (+54): weapons use the low byte (Iron,
#     Steel, Silver, Elven, Dwarven, Mithril, Adamantium, Ebony, Orcish, Daedric); armor's high byte is 0 Leather, 1
#     Chain, 2 plate (then the metal of the low byte), 3 Cloth, 4 Crystal, 5 Glass; helms (index 5) and shields (7 and
#     up) name none, nor does an item with flag 0x800.
#     STATUS EFFECTS: 32 bits at Character +0x89, set by the handler table at 0xCAF40. ⚠ The reference swaps Climbing
#     and Free Action: in the game bit 15 is Free Action and bit 17 Climbing. Types 32, 42, 45 and 46 have a bit and
#     no name in the game's table (0x182686), so they show as "effect N".
#     Condition records (type 0x0B, 47-byte body): +0 id (0 to 16 a disease, 128 + n a poison), +25 the most damage,
#     +27 days left (0xFF or 0xFFFF: it does not end). ⚠ Wizard Fever's template stores Chrondiasis's id 15; its most
#     damage is 4, not 10. Guild records (type 0x0A, 13-byte body): +0 rank, +2 type, +3 faction id, +5 time of the
#     last rank change; the name comes from the save's own faction table. A Quest record's name is at +6 of its body.
#     None of the corpus and installed saves holds a disease, a poison, a guild or an active effect: those rest on
#     FALL.EXE and on synthetic tests. Tests: DaggerfallSaveCharacterFieldsTests (default suite),
#     DaggerfallSaveCharacterFieldsRetailTests (opt-in: the corpus SAVE0 against a Python reader's values; every
#     installed save against a second tree walk).
```

## Notes that followed `classic map` in the command list

```text
classic map export <DF root> --world-entry <id> -o <dir>  # Daggerfall: an exterior's, wilderness's or dungeon's textured top view (TEXTURED TOP VIEWS above)

#   Daggerfall WOODS.WLD (1000x500 heightmap -> greyscale PNG; 5x5 sub-grid per pixel read on
#   demand) and CLIMATE/POLITIC.PAK (1001x500 RLE overlays -> hue-per-value PNG). Each is drawn at the file's own size:
#   the 1996 demos' 28 x 25 heightmap and 29 x 25 overlays too (THE DEMOS DETECTED above).
#   ⚠⚠ A PAK's stored column c is map pixel column c - 1: FALL.EXE's climate and region lookups (sub_2010f 0x20125,
#   sub_20089 0x2009F) both pass the 1-based column (X >> 15) + 2 to the run walk sub_201b8, so map column x reads the
#   0-based stored column x + 1 and stored column 0 is never read for a location; POLITIC.PAK holds a location's own region
#   at column mapX + 1 on 15,248 of 15,251 (14,960 at mapX). ⛔ The edge columns cannot say which column is the extra one
#   (columns 0 to 2 are sea on every row; column 1,000 is land differing from 999 on 3 / 1 rows, as land columns do), so
#   "the first (or last) column repeats its neighbor" is no evidence either way. Since 2026-10-21 the world map places both
#   overlays at (-1, 0, 1001, 500) (`DaggerfallWorldFrame.OverlayBounds`; before, the political and climate borders drew
#   one pixel east of the places); WOODS.WLD stays at (0, 0).
#   ⚑ The world map's places take the TRAVEL MAP's dot colors and filter groups (2026-10-21, `DaggerfallTravelMapColors`;
#   FALL.EXE 1.07 tables 0x188774, a dot's FMAP_PAL.COL entry per type, and 0x188782, its filter bit; 1.0 0x1785E8):
#   FMAP_PAL.COL through the DAC (`DaggerfallTravelMapPalette`, the sprite section's FMAP_PAL.COL line), the legend in the
#   filter buttons' order (dungeons, homes, temples, towns), a group shown when the filter mask holds its bit: all four in
#   the mask's initial value 0x0F (the byte at 0x1788E3; only the buttons' click handler sub_9D8BD toggles it, nothing
#   resets it on open), so homes show as the game starts. The ships are BMT's own and hidden: their filter byte 0x32 at
#   0x188790 selects bit 18, which the byte-wide mask never holds. ⛔ Daggerfall Unity's indices differ on 7 of 14. Without
#   FMAP_PAL.COL, BMT's hues.
#   ⚑⚑ WILDERNESS TERRAIN READ + EMULATED (2026-10-27, two investigators + binding verifier: 38 CONFIRMED, 6 PARTIAL, 0
#   REFUTED, 6 added claims confirmed; a model equal to FALL.EXE byte for byte on 5 retail blocks, 18 walks, 5 flattens, 3
#   synthetic states; docs/formats/daggerfall-fall-exe-wilderness-20261027.md). FALL.EXE never reads WOODS.WLD's 1,000 x
#   500 byte map (= g[0] on 499,999): per map pixel its 47-byte record (u32 +0 seed, byte 8 THRESHOLD SET of the 0x400
#   block read where the offset table ends, u32[0] + 0x90 = 2,000,144: sub_C31AE's seek to u32[4] is refused by DOS,
#   Inferred, and retail's u32[4] is the same 2,000,144; sets (3,15,75,110) (3,20,90,110) (3,10,20,60); byte 9 >> 5
#   amplitude, >> 6 bias; 5 x 5 grid). Four 64 KiB maps (heights, scenery, tiles, wet) hold a 2 x 2 block BY PARITY, slot
#   (col & 1) + 2 (row & 1), 128 x 128 vertices of 256 units a pixel, addressed FLAT (edges read and write the next
#   quadrant, row or map; ⛔ a wrapping 64 KiB torus is refuted). Generator 0x153990: s = (s & 0xFFFF) x 797 mod 4,099 (⛔
#   not the C rand), reseeded per pixel, NEVER for scenery; draws r = next & mask halved while > limit. Build: grid + 0x80
#   at every 32nd vertex of a 129 x 129 grid, five-level midpoints (top, bottom, center = mean of the two diagonal means,
#   left, right; noise r & 7 halved while > amp, minus bias; later writes win), rows/cols 0..127 copied; tile = height
#   band with ONE dithered step down (⛔ water is NOT h <= 3: band-1 vertices dither into it, V-2; band 3 is rock, V-3);
#   class-0 vertices set their 3 x 3 (8-bit wrapped) to 3 after a stray write at origin + 4 x set; 4-neighbor despeckle;
#   slope rock (signed |dh| >= 2 of raw bytes, 0x80 skipped); no roads, no rivers (both entries are ret). Full reload
#   sub_C2FF5: the player's pixel FIRST, then its x partner, row partner, diagonal (V-4: the arrival pixel changes tiles,
#   scenery and coastal heights); then the autotiler (64d + 16s + 4b + r, 0xFE retries) and bit 7 on non-planar quads
#   (row/col 255 junk). Location pass sub_88732: a newly resident pixel found by binary search in the TRAVEL TARGET's
#   region MAPTABLE (the travel code loads it first, 0x87750..0x87766 / 0x1FF84, before the pass at 0x866D2: read by the
#   design review, WR-01 and WR-12, not independently verified; all 62 ascending; 148 block-mate searches on 71 arrivals
#   read one entry past the table, measured by the design review (WR-02), taken as no match, A12) is flattened to
#   floor(border mean) + 1 over 16(n - v) + 8 tiles (MAPTABLE nibbles). With the footprint's first row the tile boundary
#   (128 - ((Z_n & 0x7FFF) >> 8)) mod 128 of its north edge Z_n = Z + 4096 h, non-cities reach (2, 2, 6, 6) tiles W/N/E/S
#   beyond the footprint (14,841), cities are inset (6, 6, 2, 2) (310; 4 E or S on the 100 clamped), so 672,708 of
#   4,385,024 city footprint cells (15.3%) keep their generated heights; ⛔ the row (0x8000 - (Z_n & 0x7FFF)) >> 8 carries
#   the record's +1 and gives (2, 1, 6, 7) and 26.7%. Then the scenery pass (REGFLAT density clamped to 50, height window
#   of the LAST record read; the plateau gets scenery too). One ground set (100 digit + 2, +1 winter, +2 rain) and one
#   nature set (REGFLAT, +1 winter: months 0, 1, 11 for classes 1, 3, 5, or weather 5) for the block. On a travel the pass
#   uses the DEPARTURE's nature table, then sub_88A68, then the city stamp (sub_88551, RE-31), which REPLACES scenery (an
#   RMB 0xFF clears a sprite: Holham's 35 blocks write 4,359 tiles and 239 scenery bytes and clear 8,721; slot 0's sprites
#   6,320 -> 3,114; measured, package receipt p01). Every point FALL.EXE queries for a location's content (misc model and
#   flat positions, sub-block slots) lies on a WHOLE plateau quad, 1,272,720 of 1,272,720 (measured, package receipt p01;
#   not independently verified), so a block at the plateau's level is exact (A4). Height: the NW/SE triangle, Cramer
#   plane, -((y + 0x80) >> 8). BMT (`Core/Formats/Daggerfall/DaggerfallTerrain*`; `DaggerfallWorldSource` lists
#   `daggerfall/location/R/I/wilderness` after each location's exterior and dungeon, owner decision O-W3 S1): the arrival
#   state S0 (fresh process, fast travel from the same climate, the target region's table, after the stamp, before any
#   streaming) of the location's block at O1's moment with sub_88A68's sets (winter for classes 1, 3, 5: O-W4 M1, which
#   also moved the exteriors' block keys from -dry to -winter): 255 x 255 ground quads, 16 scenery chunks built direct (a
#   flat is one composition row; flats composed one placement each would charge about four and exceed 65,536), the town's
#   blocks objects only (daggerfall/rmb/<climate>-<variant>/objects/NAME.RMB) on the plateau (no plateau, no retail case:
#   each block at the terrain under its center, A13), FALL.EXE's sky as its exterior's, `DaggerfallTerrainCollision` (the
#   engine height) over scene.terrain; 2D = the top view of the 3D scene, its 16 scenery chunks included since
#   `efa8b3c6f` (their nature flats laid flat: LAID FLATS IN THE TOP VIEWS above). Keys
#   daggerfall/wilderness/R/I/<col>,<row>/<climate>-<variant>/ground and .../scenery/k rebuild their level on a cache
#   miss. Bucket B: DaggerfallWildernessRetailTests (golden rows, footprints, quad census, Holham stamped, Daggerfall city
#   and Holham under the row budget), DaggerfallWildernessCaptureRetailTests (GPU). Not modeled: streaming while walking
#   (V-1), the 32 x 32 draw window and 512-sprite cap (everything resident drawn), ground shading (lit, flat normals),
#   land away from locations (O-W3).

#   Daggerfall SKYnn.DAT (32 sets; per time step f 0..31: palette f at 776 f, a 64 x 256 haze table at 0x6100 +
#   0x4000 f (⛔ NOT padding), image A at 0x86100 + 0x1B800 f, image B at 0x3F6100 + 0x1B800 f) render via
#   `sprite render`; ⛔ its w/e (west/east) labels are Daggerfall Unity's: FALL.EXE draws B in the sun's quarter and
#   A in the other three, and takes only entries 1 to 31 of palette f, each >> 2 (the sprite route still draws the
#   whole palette, O12). SKYPAL.DAT beside them is a palette pair, not a sky set.

#   Daggerfall (pass DF\DAGGER, the dir holding ARENA2) synthesizes DREG (62 regions), DLOC
#   (15,251 MAPS.BSA locations: type, map pixel, buildings, dungeon blocks), DTXT (1,408 TEXT.RSC
#   strings with their variants), DBOK (91 books with page text), DMSH (10,251 ARCH3D meshes:
#   version, points, planes, triangles, textures, size), DBLK (1,295 BLOCKS.BSA entries: RMB
#   building/object census, RDB object-list census), DQST (234 quests: .QRC messages plus the
#   decoded .QBN: record counts, opcode census, diagnostics, References (each value the install's data names, e.g.
#   B0B71Y03's "#61 sound 19 = DAGGER.SND entry 17, 6.89 s") and the listing), DSND (459 sounds), DMUS (131 HMI
#   songs: tracks, note-ons, length, loop seconds, source name) and DVID (17 movies)
#   — 29,199 records.
#   Since `171d3d053` the record tree (Explore > Data > Records) and `stats` place the ten types by
#   Daggerfall's own table (DaggerfallRecordCategories through ClassicRecordCategories; the grouping is OURS, FALL.EXE
#   has none): Quests & Dialogue (Quests DQST, Books DBOK, Text DTXT), World Objects (Locations DLOC, Blocks DBLK,
#   Meshes DMSH, Regions DREG), Graphics (Movies DVID), Audio (Sounds DSND, Music DMUS); `stats` prints them under
#   Quests & Dialogue, World and Graphics & Audio, counts unchanged. A type the table does not name stays under Other
#   Records. Every other classic game's types still sit under Other Records. Nobody has looked at it in the app.
#   The record panel's Daggerfall views (CLASSIC-RECORD-VIEWS, DaggerfallRecordViews; the presentation is OURS, no
#   game shows these records; the fields list and its numbered runs: commands-general.md): every type but DCRT shows
#   labeled rows, and a DCRT creature the fields list. A DREG lists its DLOC records and a DLOC links its DREG BY FORM
#   ID, never by name: a DLOC's index is region << 16 | table index (DaggerfallRecordSource.LocationIndex), its
#   region's DREG Compose(0x10, region + 1); a target the load does not hold is named without a link. Since
#   DF-PLACE-TYPE-WORDS a location type reads as its travel map filter group in the singular, then its own word: "Town
#   (City)", "Town (Tavern)", "Home (Farm)", "Dungeon (Graveyard)", "Temple (Cult)"; the word alone for the temple type
#   (5, "Temple"; decided by the type, never by comparing the two words) and where FALL.EXE's 14-entry tables leave the
#   type out (14, "Your ship"). The group is DaggerfallTravelMapColors.Group (FALL.EXE's table at 0x188782); its word is
#   the filter button's (Dungeons, Homes, Temples, Towns) made singular by us, and the type words are ours. A DREG lists
#   its types in the buttons' order (dungeons, homes, temples, towns, then the ships). Building type 23 (byte +0x18 of
#   the 26-byte building record = 0x17) is FALL.EXE's own "City Wall" (Foundation-aux's read of 2026-12-02: 1.07's namer
#   0x8BD50 sends exactly 0x17 to the literal at 0x176DE7; the 1.0 CD and the 1996-10-21 demo alike; 31,050 MAPS.BSA
#   buildings, DF-QUEST-VALUES census v15); the game names some particular buildings before that literal, and no view
#   shows a building's own name. A buildings list (DLOC, DBLK) keeps the stored order of the counts and reads equal
#   counts in the order of their shown words, so "City Wall" sorts by its words, not as "Town23". A DBOK's header word
#   +0xE4 (Unknown1) is its "Minimum random-book tier", one-based (1.07 loads it at 0x5F917 and subtracts one; a title
#   is eligible when that is at most the caller's limit; 1, 2, 3 and 4 on 54, 17, 7 and 13 of the 91 retail books);
#   +0xE6 and +0xE8 (1234 and 2345 on 90 books) stay unknown and are not shown. The 1995 demos' location and building
#   type numbers stay numbers ("Type 0"): their meanings were not read. Other type values are the stored enum names in
#   words (Town4 "Town 4", HumanStronghold "Human Stronghold"): FALL.EXE's own words for them were not read. Ids and
#   coordinates show without separators (Longitude 26504, Location ID
#   50026), counts with them (Samples 11,025). A DMUS is a "Song" on the kind line. A DQST's References are one item
#   per summary, split only where a summary's lead ("L0 place", "U10 quest", "#61 sound") follows a "; ": a summary's
#   own text holds "; " for an ambiguous place's candidates, a missing sound's reason and a repeated sound id (id 220).
#   Its Messages total is what it lists (a message with text; a repeated id once), and the QRC's record count is a
#   row of its own, "Message records", when the two differ. Measured 2026-11-30 (the package's
#   measure_region_lists.py, Steam and the 1.0 CD alike): 15,251 locations in 45 regions; Wrothgarian Mountains
#   (1,833) and Daggerfall (1,331) list over the panel's 1,000-item cap, the rest stated in a footer; 43 regions over
#   8 open collapsed; Betony 27. No record links Maps or Assets yet.
#   DSND records play in Explore > Data > Records, read from DAGGER.SND (loose or PACKED.DAT) by directory index,
#   11,025 Hz 8-bit mono as stored; the quest page's sound row opens them. ⚠ The 1995 demos' DAGGER.SND (both
#   demos byte-identical, sha256 6d3b19c8...) is ARENA'S container, not XnGine's: 103 uncompressed records named
#   by decimal id 1 to 103, stored out of id order (97 of 103 positions differ from id - 1; 019 is stored last).
#   DaggerfallSoundSource reads it by STORED index, the index its DSND records are built over, under
#   DaggerfallSoundFile.Open's rule (every entry flag 0 and a decimal id, else the whole archive is refused).
#   Quest faces (DF-QUEST-PORTRAITS): op 55 (add npc face) and op 63 (add foe face) draw from FACE00I0, FACE01I0,
#   FACE10I0 or FACE11I0 (set 2f + r) or KIDS00I0 (record f + 2r); daggerfall-qbn-20261013.md section 4a holds the
#   read. The quest page never claims one face: DaggerfallQuestFaces offers every candidate, narrowed by what the
#   program states: the NPC's sex flags, and a kind -1 NPC's faction (514 takes KIDS00I0 alone, any other FACE sheets
#   alone); every other NPC kind both; a foe FACE sheets only, either sex. Both narrowings are INFERRED from the record
#   fields, NOT traced in FALL.EXE (section 4a says only "f the sex" and "a non-Monster of faction 514"): that op 55's
#   face sex is the sex the 0x200/0x400 flags give the NPC's object, and that a kind -1 NPC's object faction is its
#   value word. Kind -2 (a faction type) is left unstated, so it is offered KIDS00I0 too, though FACTION.TXT's #514 is
#   type 2 and Steam's two kind -2 faces name types 9 and 6. The page draws them through ART_PAL.COL, index 0
#   transparent, stepped with < > (DaggerfallQuestFaceCursor), and each sheet is a link that opens it in Assets.
#   Measured (the package's tools/measure_faces.py): every FACE sheet of Steam, both CDs and all four demos holds ten
#   records (19 to 35 px wide on Steam, both CDs and the 1996 demos, up to 38 in the 1995 demos) and KIDS00I0 four
#   (absent from the 1995 demos); rendered from Steam's sheets and looked at, the first digit is the sex (FACE0x men,
#   FACE1x women) and KIDS00I0's records are boy, girl, boy, girl, so a 2f + r reading shows a girl for a boy. Steam:
#   23 face actions (21 op 55, 2 op 63) in 21 quests, 714 candidates; the 1.0 CD 22 in 20, 674; the 1997 CD 30 in 27,
#   982; Betony 5 in 5, 194; DAGLITE ships no quest. The read of the 1995 demos' 52 tick cases identified no quest-face action. Not read: which portrait the talk
#   window shows, so the page shows the HUD faces only.
```
