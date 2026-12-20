# Console builds: Oblivion X360, Morrowind Xbox

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
A line starting with `#` was a comment in the command list there; each heading says where its
block sat. New notes for this area go here, not into CLAUDE.md.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## Notes that opened the group "Archive commands"

```text
#   Oblivion X360 (2006-2-13): NO archive at the root, in data\ or in Data2\. The ten BSAs sit ONE FOLDER DOWN
#     (data\Meshes\Oblivion - Meshes.bsa .. Data2\Voices Dialogue\Oblivion - Voices Dialogue.bsa), and Oblivion.ini
#     beside data\ names six ([Archive] sArchiveList, line 540: absolute D:\ paths, D:\data2 for Data2; Inferred to be
#     the six the game mounts, the xex's reader is not read). Since 2026-10-22 (ConsoleArchiveList) a Data folder whose
#     top level mounts no archive reads that list (its own Oblivion.ini, else its parent's; D:\ = the ini's directory,
#     each segment matched ignoring case and kept as spelled on disk): GameFileSystem.OpenDataFolder (list order; skips
#     logged as warnings only for a list naming D:\ paths), BsaDiscovery (DataDirectory = data\, the loose root) and
#     DataFolderIndex. The four Data2 twins of data's archives (SHA-256 equal) stay unmounted. List order, first wins,
#     is Assumed; the six overlap only in 6,694 voice paths, byte-identical. bUseArchives (539) is not read (Assumed).
#     Data2's LOOSE files mount after data's (AlternateDataFolders, Inferred): the [General] cache lists pair Data\x
#     with Data2\x (lines 5-6), and [General] names two movies only Data2\Video holds (CreditsMenu.bik line 59,
#     OblivionIntro.bik line 62). Data first is Assumed; the 29 loose paths both hold are byte-identical, and Data2
#     alone adds four movies. No ini, or a top-level archive: as before.
#     An archive opened by itself (NifBrowserService's archive route: the Assets preview and tiles, render model,
#     Model Tools) whose own folder yields no texture archive, one folder below a Data folder whose Oblivion.ini
#     sits in the folder above and lists an archive present on disk, takes that Data folder's discovery in place
#     of its own, since December 2026 (OB-X360-ARCHIVE-TEXTURES; BsaDiscovery.DiscoverInDirectoryWithKnownArchive):
#     data\Meshes\Oblivion - Meshes.bsa gets data\Textures\Oblivion - Textures.bsa, and so does the Data2 twin the
#     list does not name. Before, the archive's own folder was all it searched, so it found no texture archive (read
#     from the code; look 122, build 80, saw the will-o'-the-wisp white). Unchanged: a folder that yields a texture
#     archive (every PC Data folder, an unlisted archive holding textures; no list is read), no ini, a list naming
#     no archive on disk (a PC ini's relative paths), and an archive directly in Data2 (its grandparent, the disc
#     root, holds the ini itself).
#   Map marker art on the Xbox 360 masters (December 2026, X360-MARKER-ART; ArchiveFirstMapMarkerIconProvider): the
#     consoles keep it in their texture archives as .ddx, never in the PC names. Oblivion (2006-2-13):
#     data\Textures\Oblivion - Textures.bsa (the PC's is Oblivion - Textures - Compressed.bsa), all 11 mapped types
#     as XDDO .ddx under textures\menus75\map\world (32 x 32) and textures\menus50\map\world (16 x 16); Data2 holds
#     the same 11. A menus75 tile fills only the TOP-LEFT 24 x 24 of its 32 x 32 texture (all 11 measured; the PC
#     menus tiles fill 32 x 32), so it is cropped before drawing (MapMarkerIconPixels.TrimsPadding), else it draws at
#     three quarters size, off center. Fallout 3 (2008-8-22): Data\Fallout - Textures.bsa (the PC's name too), the 14
#     mapped types as textures\interface\icons\world map\icon_map_*.ddx, 64 x 64. New Vegas (2010-8-22): the same 14
#     members in Data\Fallout - Textures.bsa; the PC keeps them in Fallout - Textures2.bsa, which the console lacks.
#     The console archive is a second candidate per source folder, the .ddx names follow each PC .dds name, and a
#     New Vegas type with no readable art gets a square vector pictogram tinted to the selected map preset.
#     Other games keep their type glyphs when art is missing.
#   Morrowind Xbox BSA (2002 and GOTY): NAMELESS. When hashOffset == 8 x fileCount (87,632 = 8 x 10,954; GOTY 108,424 =
#     8 x 13,553; a PC TES3 BSA has 12n + names there), the 8n hash table follows the records and data starts at 12 +
#     16n, a non-ascending table or a record past EOF refused. Record i owns hash i (10,925 / 10,937 hashes are in the
#     PC Morrowind.bsa, every .nif/.kf/.dds name agreeing with the payload's magic). Since 2026-10-22 a request
#     resolves BY HASH (Inferred to be the game's lookup: the archive stores nothing else) (Tes3BsaHash: fold / to \ and
#     ASCII case; the first dword XORs the first floor(n/2) characters into lane 8i mod 32, the second XORs the rest
#     from lane 0 again and rotates right by each shifted character's low 5 bits; 13,809/13,809 PC pairs; near misses
#     swapped 0, no rotation 0, rotate left 0, half rounded up 6,604 = the even lengths, offset carried 3,020; a byte
#     from 0x80 sign-extended, Assumed, no retail path has one): FindEntry, ReadFile, FindPhysicalEntries and the
#     texture index (Tes3HashLookupIndex) never build a listing, and the old unknown_<16 hex> identity still resolves.
#     BsaDiscovery classifies the archive by its payloads (.nif/.kf meshes, .dds textures), so the world view and NPC
#     browser mount it. ⚠ The hash is weak: meshes\snow.nif and meshes\xvaw.nif share 0x682F16085ED0B384, and a
#     request for either reaches GOTY's snow entry (Inferred: as in game). Entries LIST under the names
#     Tes3ArchiveNamer derives from the build around the archive (BsaBackend, on the first listing under its lazy lock,
#     cached per archive; CPython mirror 3.9 / 4.9 s, the .NET time not measured): tier 1 = printable path strings in
#     the master's subrecords, the archive's NIFs, the .xbe files and Morrowind.ini, under meshes\ textures\ icons\
#     bookart\ and .tga/.bmp as .dds; tier 2 = x/.kf/.1st and icons\s\b_ twins, the X<name>.nif and X<name>.kf of a
#     model whose plain file is not stored (most animated creatures: 190 and 300 names, all as the PC archives store
#     them; both files must be there, as the game asks: MW-XBOX-NAMES-X/oracle/xnames.py), plus the 2002 .xbe's
#     constants
#     (CAUST%02d, the moon phases; the circle phases beyond the full one Inferred) and levelup\<class>; optional tier 3
#     (API only) = a PC archive's stored names. 2002 10,256/10,954 and GOTY 12,676/13,553 named (the package's Python
#     mirror's counts, pinned by MorrowindXboxNamesRetailTests), 0 conflicts, 0 that disagree with the PC; a hash two
#     candidates reach stays unnamed and is reported. Every name keeps its origin (file, record, subrecord, offset or
#     rule). Unnamed entries list as unknown_<hash>.nif/.kf/.dds by payload magic (a NetImmerse file whose first block
#     is NiSequenceStreamHelper is a .kf), so EVERY entry lists with an extension (2002: 5,161 .dds, 5,696 .nif, 97 .kf,
#     pinned by ThumbnailCoverageRetailTests; GOTY 6,233, 7,158, 162, the mirror's): the Assets tree classifies it by
#     name and the content sniff reads none (Gallery coverage below). Records stay as stored; `archive extract` writes
#     the stored identity. ⚠ Open: the first listing (the naming pass) cannot be canceled: IArchiveBackend.ListFiles and
#     EnumerateFilePaths take no token, so an Explore opening superseded during it runs it to the end. A failure the
#     namer catches lists by hash until the archive is reopened; an OutOfMemoryException is cached by the backend's lazy
#     value and rethrown on every listing.
#     ⛔ Near miss: every .xbe identifier token as a candidate names GOTY's snow entry "xvaw.nif".
#     The X file rule, by record type (Read in PC Morrowind.exe 2026-12-15: the vtables whose load, slot +0x134, is
#     0x4F0400 and whose test, slot +0x148, is 0x4F0790): ACTI, CONT, DOOR, LEVC, NPC_ and CREA; LIGH through its own
#     load 0x4D2440, which calls 0x4F0400 when the record names a model. A static (load 0x4F1380) loads the plain file
#     alone. The world view asks for a placed object's plain file, and MeshArchiveSet answers with the X file when the
#     plain one is missing and both X files are there: 159 activators on the 2002 disc; 201 activators, two doors and a
#     light on GOTY (shop and tavern signs, banners, the nine silt striders, Sotha Sil's levers and doors). No placed
#     static is among them, and Steam has both files for each (MW-XBOX-NAMES-X/oracle/placed.py). ⚠ Known gap: an X
#     file holds no motion (its KF does) and the world view does not bind the KF, so these stand still.
```

## Notes that followed `audio info` in the command list

```text
#   Morrowind Xbox sounds (2002 and GOTY discs; effects and voices loose at the disc root, music in Data Files\Music;
#   Track I packages 9 and 10, 2026-10-22). None is in the nameless Morrowind.bsa (DDS and NetImmerse only).
#   ⚑ Effects and voices are .wav in XBOX IMA ADPCM (WAVE format 0x0069): 5,870 of the 2002 disc's 5,872 RIFF files and
#     7,151 of the GOTY's 7,153 (the other two, Media\choose.wav and move.wav, are PCM); mono but Dagoth\Hit_DU016/017
#     (stereo, dual mono). DECODED BY SHARED, never by BMT (Shared bab1bf0b): XboxAdpcmWave calls
#     WaveContainerReader.ReadXboxAdpcmAsync(allowShortDataChunk: true), then XboxImaAdpcmAudioSource's constructor,
#     which judges the block geometry and wants a whole block (its FrameCount, CompleteDataBytes and
#     DroppedPartialBlockBytes are the ones kept; its refusal comes back with the file named), then
#     XboxImaAdpcm.ValidateHeaders and DecodeBlocks. One path for `audio decode` (a 16-bit PCM .wav of the same stem),
#     `audio info` and the Assets pane (converted as a VOC is: Media Foundation opens the tag and has no decoder,
#     0xC00D5212). Layout: 36 bytes a channel a block (int16 sample, u8 step index <= 88, u8 0, then 32 bytes LOW nibble
#     first; stereo interleaves 4-byte words after both headers); 64 frames = the header sample + 63 nibbles; the 64th
#     nibble is 0 on all 5,216,342 / 6,323,594 channel blocks. ⚠ 46 / 57 files declare more data than they hold (whole
#     blocks): Shared's strict reader refuses exactly those, so the route opts in to the short-data compatibility.
#     Control, envrn\cave_wind.wav against its PC twin: 135,104 samples, best lag 0 of -4..4 at the start and the end (r
#     0.99997 / 0.99998 in 4,096-sample windows). ⛔ "r > 0.99 at lag 0" does NOT discriminate: 64 nibbles after an
#     unused header still score 0.996 there (best lag 1); the PC IMA reading (65 a block) drifts (r 0.21 / 0.05).
#     Shared's difference ((2n+1) x step) >> 3 equals ffmpeg's adpcm_ima_xbox sample for sample; shift-and-add tracks
#     the PC twin 0.02 dB better on cave_wind and is not taken (Open).
#   ⚑ VOICE LINES OF THE INFO RECORDS (`f1b734913`, measured November 20, 2026 by the package's own readers,
#     TestOutput/matrix-plan-20261116/MW-XBOX-VOICE/measure): an INFO names its file in SNAM, the PC's text on both Xbox
#     masters: 4,513 voiced INFOs in the 2002 master (as in the Steam Morrowind.esm), 6,075 in the GOTY master, every
#     one of DIAL type Voice, every path Vo\...\*.mp3. The discs hold the file in the folder ABOVE Data Files under the
#     stored path less its leading Vo\, as .wav (Vo\a\f\Hlo_AF000e.mp3 is a\f\Hlo_AF000e.wav): 4,494 of 4,513 and 6,053
#     of 6,075 found; the rest are absent at the stored path (11 of the 19 and 11 of the 22 have their stem on the disc
#     under another folder, so the rule is right not to find them). Nothing is in the nameless BSA: no stored hash
#     matches the path under sound\ or alone, as .mp3 or .wav (Tes3BsaHash's rule). Near misses, each finding nothing on
#     the 2002 disc: the PC rule, the .mp3 kept, the Vo\ kept. Inferred from the disc layout, not read in the Xbox
#     program: the disc root holds the PC's Sound\Cr, Sound\Fx and Sound\Vo with the first folder dropped. The PC rule
#     (Data Files\Sound\<SNAM>, 4,508 of 4,513 found on Steam) is measured on the layout, not read in Morrowind.exe. ⚠
#     The GOTY disc also has MP3 files at its root beside a .wav of the same stem (a\m\bIdl_AM001.mp3 and .wav, stored
#     by two INFOs): this route takes the .wav; which file the engine takes when both share a stem is unread. The
#     Dialogue tab plays these lines (MorrowindVoiceLine: the PC layout in Explore's mount first, then this one above a
#     mounted folder named Data Files; an Xbox IMA ADPCM wave, found by its bytes, decoded to 16-bit PCM by Shared
#     through XboxAdpcmWave, anything else played as it is). Pinned by the opt-in MorrowindVoiceLineRetailTests: INFO
#     646015902180220935 (Intruder, "Get out of here!", Argonian), 32,000 Hz mono, 779 whole blocks, 49,856 frames,
#     1.558 s, a 99,756-byte PCM RIFF whose SHA-256 (022053ff...) an independent Python decode gives; it and the census
#     of both discs passed when `f1b734913` was built. Default suite: MorrowindVoiceLineTests. Not yet heard in the app
#     window.

#   ⚑ FOOT\dirtFOOT\runl2.wav (both discs) is AIFF named .wav (AiffFile: COMM/SSND, 80-bit extended rate, big-endian
#     signed samples; 1 ch, 12,722 frames, 16-bit, 44,100 Hz). Its 22,050 Hz PC twin matches every second sample at lag
#     0 with r 0.99884; read little-endian, r is 0.041 at lag 0 (0.050 at its best lag, 16). Converted for decode, info
#     and the pane (Media Foundation opens no AIFF under any name, 0xC00D36C4); AIFF routes BEFORE the VOC reader.
#     AIFF-C is refused.
#   ⚑ The 18 music tracks are WMA version 2 in ASF (0x0161, stereo, 44,100 Hz, 96,000 / 128,000 / 160,000 bit/s on 6 /
#     11 / 1): AudioContainerFormat names ASF bytes .wma (under .wav Media Foundation refuses them, 0xC00D36C4), the
#     tree lists .wma as audio and the pane passes it through; `audio info` reports the stream (AsfAudioHeader: the
#     WAVEFORMATEX from the header, duration and length from Shared's AsfAudioContainerReader; Morrowind Title.wma
#     114.380 s, which Media Foundation decodes to 5,036,032 frames). `audio decode` refuses WMA by name (the
#     cross-platform CLI has no WMA decoder), and `--all` names a WMA entry and counts it as skipped.
```

## Skyrim on Xbox 360, version-five DDX textures

The September 27, 2011 final's Skyrim - Textures.bsa contains 18,503 DDX files and 43 ordinary DDS files. All 18,546
paths have PC Steam disc DDS counterparts. Each original DDX fetch describes a tiled 2D BC1, BC2 or BC3 surface.
The 38 cubemaps, one volume and four other native DDS files match their PC twins byte for byte.

The version is a big-endian u16 at +0x06. The primary fetch occupies +0x24 through +0x3B. The three big-endian
lengths at +0x40, +0x44 and +0x48 count stored XMem bytes. The first stream begins at +0x4C.

| Signature | Files | Stored layout |
| --- | ---: | --- |
| 3XDO | 33 | One stream supplies the complete tiled allocation, including the mip chain. |
| 3XDO | 17,751 | The first stream supplies the mips and the second the base. |
| 3XDO | 554 | A 52-byte descriptor after stream two introduces an additional top surface and its stream. |
| 3XDR | 165 | One short stream contains the compact rectangles for a 32- or 64-square texture and its packed tail. |

For expanded 3XDO, the extra descriptor has the same 28-byte prefix as the primary at +0x08 and ends with a second
24-byte fetch. Its single surface has twice the width and height of the primary. It is the logical DDS mip zero.
The +0x3C word counts the whole GPU allocation. In compact 3XDR the framed stream expands to fewer bytes than that
allocation. Its decoded rectangles must be scattered into the tiled slots before the levels are untiled and their BC
words byte-swapped. The special 0x4C directory applies to version five. The older Fallout DDX layout starts at 0x44.

When comparing Xbox to PC, join by source path, format and mip dimensions. PC art can have different dimensions
or different block encoding, especially at 2x2 and 1x1. The Xbox DDS retains the Xbox blocks at those levels.

## Fallout: New Vegas on PS3: the 3PZO texture container

```text
#   ⚑ 3PZO (2026-11-20, `fd7b08698`; PS3-3PZO, measured on November 19 and 20, 2026 by two independent readers over the
#   whole build, Fallout - New Vegas (2010-9-5, PS3 - Final), PS3_GAME\USRDIR\DATA; no implementation of the format was
#   opened, and the PS3 program, an encrypted SELF, was not read): every .ddx entry of FALLOUT - TEXTURES.BSA (11,466)
#   and FALLOUT - TEXTURES2.BSA (8,127) is a 3PZO container, 19,593 in all; no .dds and no entry of another archive is
#   one. ⚠ "Every texture is 3PZO" is wrong: the same two archives also hold 59 plain little-endian DDS (4 + 55; 5 cube
#   maps; of the 53 with a PC twin 27 are identical and 26 differ, such as pipboyarm01, interfaceshared0 and the button
#   art; 6 have no twin), plus TGA and font .tex files.
#   Layout: 0x00 '3PZO'; 0x04 to 0x06 three bytes equal to bytes 4 to 6 of the Xbox 360 DDX of the same path on all
#     19,586 with an Xbox copy (MEANING NOT KNOWN; the 8 values and their counts: 000000 7,099, 010000 5,530, 040000
#     2,500, 030000 2,306, ffff00 1,754, 060000 228, 020000 97, 050000 79); 0x07 = 4; 0x08 the DDS magic as a big-endian
#     word (bytes 20 53 44 44); 0x0C the 124-byte DDS header, EVERY word big-endian, the FourCC too; 0x88 a big-endian
#     split, stream 0's compressed length, or 0 for one stream; 0x8C the zlib streams (78 9C). Two streams exactly when
#     mips >= 7 (14,627; one stream 4,966): stream 0 = mips 1 and smaller, stream 1 = the top level. ⚠ Rebuild: 'DDS ' +
#     the header words byte-swapped + stream 1 + stream 0; the streams in stored order give the wrong picture (7 of 218
#     two-stream entries of a sample identical). The inflated data is the PC payload byte for byte: little-endian
#     blocks, no swizzle, no tiling, no BC5, no cube map. Formats: DXT1 13,264, DXT5 5,066, DXT3 1,250, RGB24 8,
#     ARGB32 5. Mips = 0 (no MIPMAPCOUNT flag, one level) on 1,842; some 4 x 4 DXT1 declare 3 levels (24 bytes: a level
#     below a block takes a whole block); 1,624 non-square, down to 1 x 1 RGB24 and 2 x 8; 30 have a zero pitch field,
#     copied from PC. Largest output 11,184,976 bytes (caravanmoney_d and _n: 4096 x 2048 DXT5 and DXT3, 13 levels),
#     exactly within DdsTextureDecoder's 4096 edge; largest inflate ratio 649.7. Near misses scored on a sample
#     (identical out of the sample): this reading 347 of 349 (the 2 below), R and B swapped 90 of 349, a 16-bit byte
#     swap 1 of 349, Morton order 41 of 328, the streams in stored order 7 of 218 two-stream entries.
#   Against the 2022 Steam build: 19,588 of the 19,590 containers with a PC twin rebuild to the PC file byte for byte,
#     header included. The 2 others are different pictures the PS3 shipped (the 2010 PC disc and 2022 files are
#     md5-equal): dlcanchchimera02_n (DXT5 1024: only top-level rows 768 to 1023, block rows 192 to 255) and
#     dlc05ufocrashb (DXT1 1024: rows 368 to 1019, block rows 92 to 254, the atlas laid out again); their headers and
#     mips 1 and smaller equal PC's. Whether they equal the Xbox 360 versions is not known (an LZX decode would say). 3
#     have no twin at their path: weapons\wmkweapons\modkits\runnerbox, _m and _n equal PC's weapons\modkits\ copies.
#   BMT (Core/Formats/Ddx/Ps3TextureContainer): recognized by its four-byte mark alone (archive flag 0x40 is set on both
#     the Xbox 360 and the PS3 texture BSAs, 0x143) and rebuilt where the Xbox 360 DDX check sits (NifTextureLoader,
#     AssetTextureDecoding, DdsThumbnailProducer, NifModelTextureSource, DdxConverter, DdxBatchHelper), so every
#     decoder, converter, exporter, thumbnail and cache key sees the PC DDS: the texture loader behind models, actors,
#     the world map and the GPU resolver; the Assets tiles and preview; the persistent tile producer; the model reader
#     behind Model Tools, `mesh info`, `mesh convert` and `export nif`; and the DDX converter behind `convert-ddx`,
#     `assets --convert`, `archive extract --convert`, `bsa convert`, the GUI extraction and the DDX converter tab (a
#     "3PZO" format, selected and converted; its status line counts 3PZO only when there is one). Guards, checked from
#     the header before anything is inflated, each a refusal in one sentence, never an exception: version byte 4, the
#     DDS magic and sizes, no cube map or volume, DXT1, DXT3, DXT5 or 24 or 32-bit RGB, edges up to 16,384, a
#     header-implied file within 64 MiB and at most 1,032 times the stream bytes plus 1,024; each stream must then
#     inflate to exactly its implied size with its Adler-32 trailer at the end of its window (the split agrees with the
#     stream boundary, nothing trails). A refused tile says "No preview: this PlayStation 3 texture was not read." with
#     its reason. A Python mirror of the guards refuses none of the 19,593. ⚠ The Xbox 360 _s specular fold never
#     applies to a rebuilt texture (4 _s.ddx ship; no PS3 texture is BC5). A 3PZO tile is keyed under its own recipe
#     (DdsThumbnailProducer.Ps3Recipe, ";ps3-3pzo(...)"), and the GPU decoded-texture store adds "|ddx-3pzo-v1" to the
#     key of every request that can resolve through a .ddx, so no stored PS3 failure is served; that decodes every Xbox
#     360 Fallout 3 or New Vegas .ddx request once more (its bytes unchanged) and no PC game's.
#   TWINS: two stems hold both a .ddx and a .dds, pipboyarm01 and pipboyarm01_n (TEXTURES2): the .ddx rebuilds to the PC
#     file and the .dds is a different, PS3-only DXT3 picture; the app's lookup takes the .dds as before (a direct hit),
#     and which one the game draws is not known. An extraction keeps both and prints "Kept <ddx> and <dds> as the
#     archive holds them: the PS3 .ddx is not converted, because the archive has its own .dds of that name." The rule
#     reads the .ddx's mark: an Xbox 360 .ddx with a twin converts as before, the converted .ddx replacing the .dds when
#     the mode overwrites (the April 2010 Xbox 360 prototype, Fallout - New Vegas (2010-4-17, X360 - Prototype), holds
#     eight: eldiablocar_n, spacesuit, spacesuit_n, outfit21f, outfit21f_n, outfit21m, outfit21m_n, infantry_neutral;
#     which of each pair that game draws is not read).
#   Tests: Ps3TextureContainerTests and Ps3TexturePathTests (default suite: synthetic containers through each guard with
#     its sentence, one and two streams, a preset-dictionary header, a tiny file declaring a large texture, the
#     converters and the batch, the twin rule for PS3 and Xbox 360, the GPU key changing only for a .ddx spelling, the
#     decoder's 4096 limit), DdxConverterTabPs3SourceContractTests (the converter tab), Ps3TextureRetailTests (opt-in:
#     the census, one texture per format byte-equal to PC, the two pictures, runnerbox; 13 of 13 passed when `fd7b08698`
#     was built). NOT KNOWN: what bytes 4 to 6 mean. Not yet looked at in the app window: the PS3 build has not been
#     opened in the app.
#   ⚑ NIF vertex colors (PS3-COLOR-ORDER): a packed D3DCOLOR is stored A,G,B,R on the PS3 and A,R,G,B on the Xbox 360
#     (measured 2026-09-24 on L1 and L4; bone indices and weights read the same), and no byte of a NIF says which
#     console wrote it. The legacy conversion (NifConverter) behind Explore > Assets (preview and tiles),
#     `render model`, Model Tools, the World viewer (objects and sky), every actor route and `render` takes the order
#     from the install that holds the serving archive (NifPackedPlatformSources): PS3 when that folder resolves to the
#     New Vegas PlayStation 3 install (its EBOOT.BIN a PS3 SELF), else X360, a PS3 archive outside its install
#     included. A loose file goes by the source its route names: Explore and Model Tools name the loose root (a loose
#     NIF under the PS3 DATA folder reads PS3), the World viewer, actors and `render` name the file (X360 unless it
#     sits in DATA itself); no retail file is loose there. Out of scope: `mesh info` and `mesh convert` keep
#     --platform (X360 assumed without it), the GUI has no override, and `export nif`, `convert-nif`, the converter
#     tab, archive extraction with conversion (`archive extract --convert`, the GUI's extraction: NifFormat's
#     converter), dump carving and the repacker read X360, so a converted PS3 extraction writes its vertex colors in
#     the wrong order. The decoded-mesh store adds "packedColorOrder=A,G,B,R" to the key of a PS3 archive's meshes
#     only.
#   Tests: NifPackedColorOrderTests (default suite: hand-laid L1 and L4 blocks under both orders, the bone indices, a
#     little-endian block), NifPackedPlatformSourcesTests (fake installs and their near misses),
#     ReferenceDecodedMeshDiskCache12Tests (the key line), NifConverterPs3ColorRetailTests (opt-in: potdockbg3way01 and
#     streettrog against PC, the real locator, the browser service). Not yet looked at in the app window.
```

## The Elder Scrolls IV: Oblivion on Xbox 360: exterior cells and their worlds

```text
#   ⚑ EXTERIOR CELLS AND THEIR WORLDS (OB-X360-TOFT, measured 2026-11-29 by read-only scripts over the 2006-2-13
#     master, data\Oblivion.esm, SHA-256 ecaa3ad3..., against the Steam master, a26e21ea...;
#     TestOutput/matrix-plan-20261116/OB-X360-TOFT/measure and tools): the console moved every exterior block (type 4)
#     out of its world's World Children group (type 1) to the TOP LEVEL, after the last type-0 group, and left an EMPTY
#     TOFT record where the content was, whose FormID word is the FILE OFFSET of the first top-level group moved. Of
#     16,027 TOFT records 2 are at the top level (6,005 INFO response halves in one, the other an empty end marker) and
#     16,025 inside a group, all empty: 14,397 in topic groups (each points at an INFO, never a group), 1,571 in an
#     interior cell's children, 52 in a world's persistent cell children and 5 in a world's children; those 1,628 each
#     point at a top-level GRUP. No CELL, LAND or REFR subrecord names the world and a block's label is a grid (19,642
#     of the cells share their grid with 2 to 55 Steam worlds), so only the pointer ties a block to its world.
#   The rule (OblivionConsoleWorldRegions, Oblivion only: the New Vegas, Fallout 3 and Skyrim consoles move whole type-1
#     groups, whose label names the world, for 14 of 14, 32 of 32 and 37 of 37 markers): a boundary is such a marker
#     pointing at a top-level GRUP; sorted by target, its region runs to the next boundary's target (the last to the end
#     of the last top-level group); a region whose marker sits in a type-1 group, its groups contiguous and of types 4,
#     6, 8, 9 or 10, is that world's children (EsmRecordScanResult.ConsoleWorldRegions, read by
#     EsmFileAnalyzer.BuildAllMaps and PlacementQuery's two world lookups; the source stays "CellGrup"). 57 regions, one
#     per console world; all 28,570 exterior CELL and 27,316 LAND take Steam's world for the same FormID (0 disagree)
#     and each world's CELL and LAND counts equal Steam's. Near misses: the previous or the next marker's world 0 of
#     28,570, Tamriel for every block 14,686, the grid alone 8,898 (19,672 undecided). ⚠ LAND 0x00006E8B (Tamriel 21,
#     -9) differs from Steam's in BTXT, ATXT and the three VHGT padding bytes only: its heights are Steam's. Tests:
#     OblivionConsoleWorldRegionsTests (default suite) and OblivionXbox360ExteriorWorldsRetailTests (opt-in). The land
#     textures are XDDO and XDDC, read since OB-X360-XDDO (the textures section below); the models' packed geometry is
#     read since OB-X360-PACKED-NIF and OB-X360-SKINS (the models section below), so the World viewer should show the
#     heights, the land textures and most objects; not yet looked at in the app window.
```

## The Elder Scrolls IV: Oblivion on Xbox 360: textures (XDDO, XDDC)

```text
#   ⚑ TEXTURES (OB-X360-XDDO, `25f9f18d4`; the format measured 2026-12-01 by two independent readers over every entry of
#     data\Textures\Oblivion - Textures.bsa, TestOutput/matrix-plan-20261116/OB-X360-MEASURE MEASURE.md and
#     verify/VERIFY.md; the later levels and the pinned pairs by OB-X360-XDDO measure/mips.py and pins.py): 12,341
#     .ddx and 3 .dds entries: 7,734 XDDO (one texture), 4,607 XDDC (a texture SET) and 3 plain DDS; 17,997
#     textures. OblivionXboxTextureContainer rebuilds one into a PC DDS where the Xbox 360 DDX check sits
#     (NifTextureLoader.ConvertDdxIfNeeded, AssetTextureDecoding, DdsThumbnailProducer), so every consumer reads a DDS.
#   Layout: XDDO = mark, big-endian path length, path (no extension), the fixed head 00 03 00 01 00 00 00 00 FF FF 00
#     00 FF FF 00 00, the 24-byte fetch constant (six big-endian words, read as DDXConv reads a DDX's), the payload to
#     the end. XDDC = mark, path length, path, n, k, n names (a length byte and a suffix: "" the base, else _Black.dds,
#     _Snow.dds, ...), k kind bytes, then n + k textures, each the head, the fetch constant, a big-endian size and the
#     payload. Kinds: 1 = k_DXN, the PC _n.dds's X and Y (3,373, plus 5 tiny k_8_8_8_8); 6 = k_DXT5A, the _n.dds's alpha
#     (1,748); 5 = k_8, the _g.dds (399); 8 and 9 (4 each, DXT1 and DXT5): a PC _hh.dds and _n.dds sit beside their
#     sets, not compared with them (Unknown).
#   Payload: raw Xenos memory. Level 0 is tiled by the Xenos 2D address (Shared's XenosTextureLayout, the rule DDXConv's
#     TiledOffset2DRow/Column state) over 32 x 32 elements (a 4 x 4 block, or a texel for k_8 and k_5_6_5), every
#     surface rounded up to 4 KB; levels 1 to T - 1 take a surface each, then one tail surface holds the rest, T =
#     max(0, ceil(log2(min edge)) - 4), level T + i at DDXConv's ComputeTailLevelOffset(i, w >> T, h >> T); with T = 0
#     level 0 itself sits 16 texels in (along y when the width is the wider edge). Stored size = that footprint on
#     17,997 of 17,997; mip address x 4,096 = the level-0 surface on 13,970 of 13,970 (0 on the 244 chains with T = 0).
#     Endian 1 swaps each 16-bit word (then the blocks are standard BC1 to BC5, a DXN's first 8 bytes X); k_8 is not
#     swapped; k_8_8_8_8 (50) is LINEAR: rows of 256 bytes, each 32-bit word reversed, then B, G, R, A.
#   ⚠ The later levels were measured for OB-X360-XDDO, not by OB-X360-MEASURE (measure/mips.txt): 19 tiled textures,
#     133 levels after the first, each against the Steam twin's level of its size. At most 2.70 on the 52 levels of 256
#     texels or more that are not DXN (a DXN normal keeps its level-0 distance from the PC's DXT, up to 9.53), up to
#     17.75 on the smallest (a 2 x 2); the same levels read where level 0 starts 2.78 to 152, a tail level of 256 texels
#     or more read at its surface's origin 25.7 to 186. A linear texture keeps level 0 alone: the 12 linear ones with a
#     chain are 4 x 4 or 2 x 2, and where their smaller levels sit was not measured.
#   Output: DXT1, DXT3, DXT5, ATI2 (k_DXN), ATI1 (k_DXT5A), L8 (k_8), R5G6B5, A8R8G8B8: a relayout, no pixel changed,
#     except one composite. A set's _n.dds: kind 1 alone is its DXN as stored (ATI2: X and Y, no alpha; the PC twin of
#     such a set is an alpha-less DXT1 on 7 of 7 sampled pairs); with kind 6 it is DECODED to A8R8G8B8, X red, Y green,
#     Z blue by DdsTextureDecoder's BC5 rule (Assumed), kind 6 in alpha (the PC twin is a DXT5 or DXT3 on 7 of 7).
#     ⚠ Kind 6 is half kind 1's size on 53 of the 1,748 (every one a character head): level L takes kind 6's level
#     L - 1 and level 0 its texel (x >> 1, y >> 1) (nearest; how the console filters the smaller map is not read;
#     headorcm10's alpha 0.45 from the PC's).
#     ⚠ Kind 1 without kind 6 (1,630 sets) stays BC5, which BMT's D3D12 classic-material shader reads as a zero
#     specular mask (NifTextureLoader's note), where the PC twin's alpha-less DXT1 samples alpha 1, full specular: such
#     a surface draws without the highlight the PC gives it. How the console engine treats the missing mask is not
#     read (a follow-up). The composite's size is bounded from kind 1's fetch constant before anything is decoded.
#   Names (OblivionXboxTextureNames; Inferred from the PC names the members stand for, the console's loader is not
#     read): x.dds reads x.ddx's base (an XDDO, or a set's "" name). A name no source holds under itself or its .ddx
#     spelling tries the set of its stem less _n (the normal map) or less _g (the glow map), then each underscore from
#     the last back as a set and a variant suffix (secunda_half_wan.dds: secunda_half.ddx, then secunda.ddx's
#     _Half_Wan.dds; refract_n_back.dds is refract.ddx's _n_Back.dds), at most 8; a candidate counts only when it is a
#     set holding the member. ⚠ 14 sets hold only variants (brumawoodpost: _Dark.dds and _Grey.dds; the PC has no
#     brumawoodpost.dds either), so their x.dds reads nothing. Wired after the .ddx spelling in NifTextureResolver,
#     NifGpuTextureResolver (the candidate read as raw bytes, so a container that is no set is a stated read, never an
#     unavailable one) and LandscapeTexturePalette. A candidate is read only when a probe (no receipt) or a source's
#     index finds it, so a game with no .ddx (every PC game) pays no read and no receipt for a name it does not hold;
#     the first candidate read that is another console's texture (3XDO, 3XDR, 3PZO) closes the lookup for that
#     resolver (OblivionXboxTextureSetLookup), so a Fallout console build pays that one read per resolver: one
#     resolver per GPU scene (BethesdaViewerRenderSession12.cs:969), so one read per Assets model tile with such a miss.
#     ⚠ Oblivion's own build pays for a miss: x_n.dds or x_g.dds where x.ddx is an XDDO or a set without that member
#     finds its candidate, so x.ddx is read whole on EVERY request under a selection (a null result is not cached:
#     NifTextureResolver.GetTexture and NifGpuTextureResolver.GetTexture evict it), about 3 receipts a request (the
#     name, its .ddx spelling, the container) where Oblivion PC records 2. BMT asks for _n names on Oblivion surfaces
#     (OblivionOrdinarySpecularPolicy, the NPC resolvers), so this presses on a capture's 4,096-receipt history
#     (render-and-capture.md); not measured: the Maps 3D look counts the receipts.
#   Assets: one tile per entry, the archive's own listing: an XDDO's texture, an XDDC's first stored texture (its base,
#     or a variant-only set's first variant); exact and unlabeled, stored under DdsThumbnailProducer.OblivionXboxRecipe
#     ("oblivion-xbox-xddo-xddc(bmt-xddo-xddc-rebuild/v1)"). A refusal is a failure with its sentence, not a
#     decline. The pane shows the same picture; the members show where a model or a world names them.
#   Not done (each a follow-up): the model reader behind mesh info, mesh convert and export nif
#     (BethesdaTextureCompanions finds x.ddx for x.dds, but NifModelTextureSource takes an XDDO by its name for a DDX
#     and reports a DDX header failure; members cannot be named there); the DDX converter, archive extract --convert
#     and the Assets export (DdxParser still refuses the mark); the pane listing a set's members; the specular of a set
#     with kind 1 and no kind 6 (above). Tests: OblivionXboxTextureContainerTests and OblivionXboxTexturePathTests
#     (default suite), OblivionXboxTextureRetailTests (opt-in). Not yet looked at in the app window.
```

## The Elder Scrolls IV: Oblivion on Xbox 360: models (packed geometry)

```text
#   ⚑ STATIC MODELS (OB-X360-PACKED-NIF, `160292c46`; measured 2026-12-01 by OB-X360-MEASURE, its verifier, the
#     design's read-only walk of BMT's own nif.xml and the package review over data\Meshes\Oblivion - Meshes.bsa
#     against the 2022-6-18 Steam twins, TestOutput/matrix-plan-20261116/OB-X360-MEASURE and OB-X360-PACKED-NIF): the
#     archive holds 8,032 NIFs, 8,025 of them 20.0.0.5, user 11, BS 11, LITTLE-endian (the Steam twins are 20.0.0.4);
#     the seven others are minotaurold 10.0.1.2, the will-o'-the-wisp skeleton 20.0.0.4 and five markers at 4.0.0.2
#     or 3.3.0.13. 34,711 BSPackedAdditionalGeometryData blocks in 7,671 files, each one of New Vegas's layouts (L1
#     29,182, L2 3,946, L3 1,440, L4 143); the 7,294 static files (no shape names a skin instance) hold L1 and L2 only.
#     Read little-endian, their positions, normals and UVs match the twins within half precision; the fourth half of
#     every half4 is 1.0 (0x3C00) on all 32,769 static blocks; colors are A, R, G, B in memory, the X360 order of the
#     big-endian files; the lower frame stream (+24 on L1, +20 on L2) is the twin's +U tangent-space array (201 of 201
#     compared blocks, mean at most 0.007 degrees, max 0.02; the other assignment is 80 to 104 degrees off), so New
#     Vegas's layout table carries over.
#   ⚠ The measure walk (NifParser; 20.0.0.x has no Block Size array) reads NiAGDDataBlock.Data as Block Size bytes, the
#     erratum the strict decoder already read (NifDecodeQuirks quirk 3): nif.xml's Num Data x Block Size tiles 0 of the
#     7,778 files holding a packed or an NiAdditionalGeometryData block, so before this no such file had a block list
#     on any route. The Block Size reading tiles 7,936 of the 8,025, and the 89 others since OB-X360-PLANTS.
#   ⚑ PLANTS (OB-X360-PLANTS, measured 2026-12-16): 89 grasses, ferns and flowers keep their triangles in an
#     NiTriShapeDynamicData (50) or an NiTriStripsDynamicData (39): the ordinary block's fields, then four bytes more
#     that hold Num Vertices again (89 of 89; without them no file tiles). Upstream's nif.xml lacks both types; BMT's
#     has them. Each file is one static L1 shape. Against the 60 Steam twins of 20.0.0.4: the same triangles on 60,
#     places within 0.0005 relative, normals within 0.0002, texture coordinates and colors within a half and a byte.
#     No other console mesh archive holds these types (Fallout 3, New Vegas on both consoles, Skyrim).
#   ⚠ NEVER CLAMP A COLOR TO MATCH THE PC: where a Steam Color4 component is above 1, the console stores the
#     exporter's wrapped byte, round(c x 255) mod 256 (21 of 21 components of anvildoormcanim01 block 79, for example
#     1.0927 stored 23; truncation mod 256 matches none). Both routes draw the stored byte, as the console does.
#   BMT: the 20.0.0.5 bound (NifModelLegacyGraphScope.Types2005User11) holds every block type of the 8,025 files.
#     The model reader (mesh info, mesh convert, Model Tools' normalized export) reads every half and float in the
#     byte order the header declares (NifPackedGeometryDecoder; the Fallout console files, big-endian, read as before)
#     and records it ("byteOrder"); a little-endian file's colors read in the measured X360 order whatever --platform
#     says, with no assumed-platform diagnostic (NifPackedGeometryReader.LittleEndianPlatform). The render route
#     (Explore > Assets previews and tiles, Model Tools, the World viewer, render model, render, export nif) fills an L1
#     or L2 shape from its packed block (NifLittleEndianPackedGeometry: the identity, the exact layout and the measured
#     data block gate it), every channel read at the layout's own offset, never named by a vector length (73 static
#     blocks, anvilupperclass01 blocks 43 and 109 among them, have first frame vectors too short for a length sample);
#     Tangents from the lower
#     stream as NifOblivionTangentExtraReader names a PC file's pair (the names cross); colors A, R, G, B. A packed
#     file's NiTriShapeData steps over Data Flags & 63 inline UV sets to the Additional Data ref (nif.xml below
#     20.2.0.7, the strip reader's rule); every other file keeps its reading.
#   ⚠ Inline floats: a static block keeps exact float vertices beside its packed block exactly when Num Vertices is
#     below 64 (33,038 of 33,039; the exception, anvildoormcanim01 data block 51 with 128 vertices, also keeps normals
#     and one UV set; no stored flag says so). Both routes draw the packed halves, one rule for every block (the model
#     reader's facts say inlineVerticesBesidePacked); which of the two the game draws is NOT KNOWN (default.xex was
#     not read). The kept floats equal the Steam floats bit for bit (28 of 28 in the review); the halves differ from
#     them within half rounding (10,724 of 10,754 blocks; the other 30 by at most 1.06e-4 on components below
#     2.5e-14).
#   ⚑ SKINNED MODELS (OB-X360-SKINS, measured 2026-12-16 over all 730 files whose header lists NiSkinInstance and the
#     packed type, against the Steam twins of the same paths, TestOutput/matrix-plan-20261116/OB-X360-SKINS/oracle):
#     1,595 skinned shapes, 1,583 of them packed (L3, or L4 with colors; 1,230,528 rows in 727 files) and 12 inline
#     with everything a PC file has. A packed one keeps no vertices, normals, colors or triangles in its
#     NiTriShapeData, no weights in NiSkinData (the per-bone counts stay) and no vertex map, weights or bone indices in
#     its partitions, only their bones and faces.
#     - THE ROWS ARE THE PARTITIONS' VERTICES, ONE PARTITION AFTER ANOTHER: as many as their Num Vertices add up to on
#       1,583 of 1,583 (NiTriShapeData's own Num Vertices is smaller on 51), and the faces count inside the partition.
#       With one partition that is the PC file's vertex order; two partitions repeat the vertices they share.
#     - Weight k (four halves at +8) belongs to byte 3 - k of the bone indices (+16), New Vegas's rule, and the index
#       counts in the partition's bones. A fourth weight of exactly 1 beside three that sum to 1 stands for none
#       (10,968 rows). Read so every row sums to 1 within 0.0004 and the weights equal the twin's partition weights
#       within 0.00025 on 1,572 of 1,573 pairs (the other shape differs). ⚠ Compare with NiSkinPartition, not
#       NiSkinData: the PC's own two disagree on some vertices.
#     - The upper frame stream (+40 on L3, +44 on L4) is the first array of the twin's "Tangent space" extra data and
#       the lower one (+32, +36) the second (207 of 207 sampled shapes).
#     - NiTriShapeData's Num Triangles is not the number of the partitions' faces (equal on 11 shapes): count those.
#   BMT: NifOblivionXboxSkinExpander gives such a file the PC's form before any route that draws it reads it (Explore >
#     Assets, Model Tools, the World viewer, export nif, render, and the actor routes' one loader, NpcMeshHelpers):
#     the rows as the shape's vertices, the partitions' faces as its triangles, weights in NiSkinData and
#     NiSkinPartition, and the packed block replaced by the "Tangent space" extra data. Block numbers stay. A skin of
#     another form is refused: "The skin of this Oblivion Xbox 360 model cannot be read: ..." (none on the disc). The
#     model reader (mesh info, mesh convert) reads the disc's form itself, each row a point of its own, the stored
#     weights kept (New Vegas's derived fourth weight was not read in Oblivion's program).
#   ⚠ 1,504 rows name one bone twice; both weights count.
#   ⚠ .egm morphs: the disc holds 143, and every skinned head or helmet beside one has its rows in the .egm's order
#     except headhuman_50 (774 rows, 760 vertices) and khajiit/male/headkhajiit (3,968 and 3,955).
#   Not done (each a follow-up): the two float3 streams of the NiAdditionalGeometryData shapes
#     (257 files), which neither route reads (if they are the tangent frame, those shapes draw without the PC's); the
#     TES4 material proof for the packed form
#     (NifOblivionOrdinarySourceReader proves the TES4 program from 20.0.0.4 PC data only, so these models draw through
#     the generic program, as PC 20.0.0.5 files do; NifOblivionBodySkinSourceReader likewise for bodies); the X360
#     collision layout. No stored result needs a key change: the on-disk decoded-mesh store is gone (f08c57162) and a
#     model tile's key carries the code identity. Tests: NifAgdPayloadMeasureTests,
#     NifModelLittleEndianPackedGeometryTests, NifSubmeshExtractorLittleEndianPackedTests, NifPackedColorOrderTests and
#     NifOblivionXboxSkinExpanderTests (default suite), OblivionXbox360PackedGeometryRetailTests and
#     OblivionXbox360SkinnedRetailTests (opt-in). Not yet looked at in the app window.
```

## The Elder Scrolls III: Morrowind on Xbox: nameless model nodes and their animation

```text
#   ⚑ NAMELESS NODES (MW-XBOX-NAMELESS-ANIM, measured 2026-11-30 by read-only scripts over both discs' Morrowind.bsa and
#     the 2026-6-15 Steam build's; TestOutput/matrix-plan-20261116/MW-XBOX-NAMELESS-ANIM/tools): most Xbox models store
#     every node name EMPTY. Of the 2002 disc's 5,793 NIFs, 4,815 name no node, 163 some and 302 every node (GOTY 7,320:
#     6,116, 193, 433; Steam's 5,895: 12, 15, 5,354; the rest hold no node block). A keyframe controller drives the node
#     that OWNS it, so a node's name is never needed: NifNodeKeyframeTrackCollector keys each track by its node block (a
#     nameless one is named #<block>, NifAnimationRigBuilder.BoneName) and every consumer binds by source block (the
#     viewer adapter, the skin exporter, the rigid baker). Until MW-XBOX-NAMELESS-ANIM it skipped a nameless node, so
#     the 2002 disc's 84 NIFs whose only moving tracks sit on nameless nodes (GOTY 109; spell effects under e\, among
#     them fire_shield, steam, pools, the dwemer dynamo and belt drive, the ex_v_ban banners) had no embedded clip in
#     the Assets preview and stood still in the world view (read from the code), and 11 (GOTY 15) lost tracks (8 of them
#     bows, whose window now spans their PC copies' 0 to 2.2 s, not 0 to 2.0 s); 40 (45) had a clip, 124 (154) have one.
#     Two of GOTY's 109, w\w_nord_leg and f\act_bm_pipe_parts00, move only their nameless file root: they play in the
#     preview and stand still when placed, as a named twin would (the rig builder drops a file root's track for a placed
#     model). Steam: 0 nameless moving tracks in Morrowind.bsa, Tribunal.bsa and Bloodmoon.bsa (221, 49 and 45 files
#     with a clip before and after), so no PC file changes. ⚠ meshes\bloodsplat3.nif and meshes\e\fire_shield.nif store
#     5 and 4 block headers AFTER their declared count (20 and 55 on Xbox, 25 and 68 on PC), on every disc and on Steam:
#     NifParser reads the declared count only, so a script that wants the header count to equal the headers it finds
#     drops both files (the census's first version did, and its clip counts were one file low per archive).
#   The dynamo (meshes\f\furn_dwrv_dynamo00.nif, look 111): 177,904 bytes, 100 blocks on both discs; NiBSAnimationNode
#     blocks 45 and 60 each own an active NiKeyframeController (frequency 1, 0 to 0.4667 s, target itself) with 5 TBC
#     rotation keys; text keys "Idle: Start" 0 and "Idle: Stop" 0.4667. Steam's copy (178,491 bytes, 102 blocks) holds
#     the same controllers on blocks 46 and 61, named wheel and magneto. ⚠ Block numbers differ between the twins: never
#     pair an Xbox node with a PC one by index. ⚠ Their PHASES differ too (Xbox 575.36 on 45 and 3118.0 on 60; Steam
#     9336.96 on the wheel and 7553.2 on the magneto), and a clip starts, tile included, at the earliest (start - phase)
#     / frequency of its tracks (BethesdaViewerAnimationClockPolicy): at display time zero the Xbox 60 sits at key 0 and
#     45 at 0.2267 s of its 0.4667 s loop, Steam's wheel at key 0 and its magneto at 0.307 s. The Xbox and Steam tiles
#     and first frames differ by the data, not by a defect. Tests: NifNodeKeyframeTrackCollectorTests (default suite: a
#     synthetic nameless wheel and its named twin, the viewer binding past a nameless decoy, the rigid bake) and the
#     opt-in MorrowindXboxNamelessAnimationRetailTests (the dynamo on both discs and on Steam). Decoded mesh cache v111.
```

## The Elder Scrolls III: Morrowind on Xbox: the baked maps (Morrowind.esm.map)

```text
#   ⚑ BAKED MAPS (MW-XBOX-MAPS, measured 2026-12-17 over both discs; oracle/mw_xbox_map_oracle.py and its output):
#     Data Files\Morrowind.esm.map, which no PC build ships, holds the world map and a picture of every cell of the
#     master beside it, little-endian TES3 records: TES3 (HEDR 300 bytes), then one CMAP per cell, exteriors first
#     (2002: 2,538 = 1,404 exteriors and 1,134 interiors, 2,629 pictures; GOTY: 2,887 = 1,559 and 1,328, 3,099), and
#     ONE XMAP among them: after the first interior's CMAP (Abaelun Mine) on both discs, NOT at the end. Every exterior
#     sits on a grid of Morrowind.esm and every interior carries the name of one of its cells.
#     A CMAP's first HEDR is 84 bytes: byte 0 the interior flag, 1..64 the name (zero padded, Windows-1252: the cell's
#     name, an unnamed exterior's region name), 65..67 zero, at 68 two int32 and two float32. Exterior (flag 0): grid X
#     and Y, its south-west corner = the grid times 8,192 (X exactly, Y up to 1/128 lower), then one DATA. Interior
#     (flag 1): two tile counts, NORTH then EAST (1 x 1 1,080 times on 2002, then 1 x 2, 2 x 2, 2 x 1, 3 x 3; GOTY adds
#     2 x 3 and 3 x 2) and two zero floats, then per tile a HEDR (flag 0, no name, the counts again, the tile's
#     south-west corner in world units) and a DATA. The cell's axes are turned by the z rotation n of its NorthMarker:
#     east = (cos -n, sin -n), north = (sin n, cos n), no turn when the cell has none (6 interiors on 2002, 32 on GOTY:
#     test cells, Mournhold's, Bamz-Amschend's, Norenen-dur's). On them tile k lies k / north tiles east and k mod
#     north tiles north of tile 0, 8,192 units a tile: 54 of 54 interiors of several tiles on 2002 and 100 of 100 on
#     GOTY; with the two counts' roles swapped, 0. What sets tile 0's corner is not read.
#     DATA: 32,768 bytes, one 256 x 256 DXT1 picture, its blocks in rows (NOT swizzled, unlike the console's
#     textures), of the 8,192 units east and north of the tile's corner on those axes, row 0 north, column 0 west.
#     Controls: placed objects fall on brighter pixels as stored than mirrored in x, in y or both: the houses of the
#     exteriors with ten or more (roofs) in 21 of 23 (2002) and 16 of 24 (GOTY); the objects of the one-tile interiors
#     with ten or more on the picture in 974 of 1,058 and 1,086 of 1,199, against 638 of 1,019 and 739 of 1,150 taking
#     the stored point as the tile's middle. No block uses DXT1's transparent index (3,820,125 three-color blocks of
#     10,768,384 on 2002, none reaching index 3).
#     XMAP: MAPH (512, 9) and MAPD, 512 x 512 RGB triples, row 0 north. A shoreline fit to the LAND grids of
#     both discs puts the world image at 9 pixels per cell, with grid origin near image coordinate (257, 265).
#     The best land masks reached a 0.97 Dice score on each disc. The Maps layer uses the image fit for registration.
#     Read by MorrowindXboxMapFile (Core/Formats/Tes3); `sprite info` and `sprite render` list and write the pictures
#     (MorrowindXboxMapSprites: world, ext_X_Y, int_NNNN[_tK], the names and a tile's place east and north in the
#     detail, decoded one at a time).
#     Tests: MorrowindXboxMapFileTests (default suite) and the opt-in MorrowindXboxMapRetailTests (both discs against
#     the oracle). Explore > Assets previews the world picture when the map file is selected. Opening its contents
#     exposes the world picture and all exterior and interior tiles as TGA images for preview and batch extraction.
#     The original Xbox discs yield 2,630 and 3,100 images respectively, including the overview. Explore > Maps
#     offers Baked map for this source. It draws the original picture under the grid and markers, or the cell
#     pictures under objects in the cell view. An independent check reproduced the rotated corner spacing of all
#     154 multi-tile interiors across both discs to within 0.023 world units.
```
