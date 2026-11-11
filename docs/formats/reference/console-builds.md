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
#     bookart\ and .tga/.bmp as .dds; tier 2 = x/.kf/.1st and icons\s\b_ twins plus the 2002 .xbe's constants
#     (CAUST%02d, the moon phases; the circle phases beyond the full one Inferred) and levelup\<class>; optional tier 3
#     (API only) = a PC archive's stored names. 2002 10,066/10,954 and GOTY 12,376/13,553 named (the package's Python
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
