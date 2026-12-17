# Archives and disc images

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
A line starting with `#` was a comment in the command list there; each heading says where its
block sat. New notes for this area go here, not into CLAUDE.md.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## Morrowind and Oblivion PC installer plugins

The disc's main InstallShield set holds the plugins and their companion BSAs. On the 2002 Morrowind CD, both Morrowind.esm and Morrowind.bsa start in data2.cab. On the 2006 Oblivion DVD, Oblivion.esm starts in data7.cab, while the mesh BSA spans data2.cab and data3.cab. The retail cathedral cloister mesh crosses that volume boundary. The Morrowind Construction Set's CSInstall directory is a separate cabinet family.

In Explore, open the mounted disc folder, its data1.hdr, or a numbered data cabinet. An expansion with Tribunal.esm or Bloodmoon.esm leads with that plugin. Load Order lists the other plugins in the same set by name. On Oblivion GOTY, select Disc 1 or Disc 2 to choose the source of Oblivion.esm. Disc 2 also supplies Knights.esp and the 85-byte Shivering Isles marker. The standalone Knights of the Nine executables use another installer layout.

## The order a Data folder's archives are searched in

`GameFileSystem.OpenDataFolder` searches a folder's archives by file name and the first match answers, with two changes
among one plugin's archives (`ArchiveNameOrder`, the part before ` - ` being the plugin):

- An archive whose contents end in `Patch`, with or without a number, comes first. The games load it last, so it wins:
  `Starfield.ini` lists each patch after the archives it patches, and Skyrim Special Edition's list ends in
  `Skyrim - Patch.bsa`. ⚠ By name alone `Meshes01` comes before `MeshesPatch` and the replaced file is read, with no
  error. Measured 2026-12-15 on the Steam Starfield: 391,913 files answer from another archive, 2,898 of them textures.
- The English archive comes first of several languages' (`SFBGS003 - Voices_de.ba2`, `_en`, `_es`), which hold the same
  paths.

Two plugins' archives keep the name order between them, whatever the load order says. ⚠ The 3D viewer's own listings
(`BsaDiscovery`, `DataFolderIndex`) still go by plain name.

## Notes that opened the group "Archive commands"

```text
# Archive commands (format-agnostic: Gamebryo .bsa, .ba2, and classic families, detected by
#   an ordered exact-arithmetic probe chain — several classic formats have weak or NO magic.
#   Redguard .ROB joins the chain: chunked "OARC"/"OARD" + an "END " terminator, segments tiling
#   the OARD body exactly; entries surface as NAME.3D and nothing in one is compressed.)

#   ⚠ `archive find` defaults to -l 50 and used to print the TRUNCATED count as the total ("Found
#     50" for 1,950 matches). Fixed to report the true count and warn; still never use it for a
#     census without -l.

#   Exit codes (`a3b6e358e`): every archive subcommand exits 1 when it prints an `Error` line (input not found, a
#     list/info/extract/compare/convert/validate input that does not open, member not found, rawdump offset past
#     the end), and `archive extract` also when a member fails; all of these exited 0 before. find, inspect and
#     file-compare have no catch: an input that does not open ends in the runtime's unhandled-exception print on
#     stderr, exit not 0 (pinned by a test; the code 1 is Inferred). Still 0: the BA2 notes of
#     convert/validate/compare, "No files match the filter criteria", validate's FAILED/PARTIAL and file-compare's
#     MISMATCH, and convert/validate when members fail to extract (they print "Failed: N files" and go on; extract
#     exits 1 for that). CorpusTool's repoCli extractor runs `archive extract` and accepts exit 0 only unless its
#     profile says otherwise (sample-corpus.md). A 0-byte file says "'<name>' is empty (0 bytes): there is no
#     archive to read." (ArchiveProbe, still an EndOfStreamException).
#   `archive inspect` and `file-compare` take the member whose WHOLE path equals the name (case-insensitive, either
#     slash) and only then the first path CONTAINING it: before, `itemsin.dat` in Dawnstar's datfiles.lmp answered
#     `droppeditemsin.dat` (29 of 270 lump members surveyed 2026-11-11 could not be addressed).
#   In-memory archives (ArchiveProbe.TryOpenInMemory: a container held in memory, read out of another archive or a disc
#     image): since `4571c74d0` an XnGine BSA opens too, tried before the Arena BSA as in the path chain (the Daggerfall
#     1.0 CD's ARCH3D.BSA and DAGGER.SND out of PACKED.DAT: daggerfall.md; XnGineBsaInMemoryTests).

#   Steam retail disc .sim + .sid (`Core/Formats/Steam/`) — pass the **.sim**, never a .sid: only the
#     manifest says which file owns which bytes. Magic 0x3FD04C1F; the record table is 32 B x N
#     ENDING EXACTLY AT EOF and N is DERIVED (`(len - (stringTableSize + 24)) / 32`), never stored.
#     ⚠⚠ String offsets are relative to **+16**, not the file start — an absolute read yields
#     plausible but WRONG names. Payload = AES-256: key is `<16-byte LEGACY depot key> || A8194D02
#     193CD03792937D27590AECBD`, the IV is the block's first 16 bytes **ECB-decrypted** with that
#     key, body is CBC. ⚠⚠ The 16-byte LEGACY key, NOT config.vdf's 32-byte Steam3 key (different
#     generations; 0 of 43 shared depots matched). Block = u24 size (INCLUDES the 16-B IV), u8
#     padSize (17..32 = IV + 1..16 pad), u24 chunkSize, u8 **flags** (bit0 encrypted, bit1
#     compressed — NOT a "method" enum). ⚠⚠ A compressed block is a PK local file header + **RAW
#     DEFLATE**, so a zlib-magic check scores 0 on a CORRECT decrypt; expect `50 4B 03 04`.
#     Listing needs NO key; extraction reads `depot_keys.txt` beside the .sim (never checked in).
#     New Vegas retail DVD: 431/431 files exact.
#   InstallShield 5 .CAB ("ISc(") — Redguard Disc 1's DATA1.CAB is the whole install (1,664 files,
#   481 MB) including the fxart/TEXBSI 3dfx art the Steam release omits.
#   FAT12 floppy images (.ima, `6f5e16dca`): read by Shared's Slfx77.Multitool.Media.Discs.Fat12Image (Shared at
#     f3514155; BMT writes no FAT reader). BMT's gate is exact (FloppyImage): the extension .ima ONLY (never .img: that
#     is Arena's and Daggerfall's picture format) and a standard floppy length (368,640, 737,280, 1,228,800, 1,474,560
#     or 2,949,120 bytes); then the reader decides, and only its InvalidDataException means "not a floppy" and lets the
#     probe chain go on (probe step 3b-ter, after the CD images). Entries are the DOS short names (CP437, the reader's
#     default; long names are ignored), folders joined with '/', files only; the format reads "FAT12 floppy image", the
#     platform "DOS". The backend owns the image (one read handle) and closes it on Dispose.
#   ⚠ Disk 1 of the Arena v1.04 floppies opens as the INSTALLER its eight images hold (106 files under ARENA/, the
#     release's 11,093,746 bytes), the same parse as ARENA.H1 (ArenaInstallerArchive.TryReadVolumes): volume n is the
#     first image of the folder whose root holds ARENA.Hn (data: ARENA.n), Disk 1 first and then the other .ima files in
#     name order, at most 26 images tried. Any other floppy, and a Disk 1 whose set does not open, lists its own files.
#     A .ima the reader refuses is no disc image for the resolver either (it gets what an unknown file gets). For a Disk
#     1 whose set does not open, the resolver's result names what no image holds only when that is established (no
#     header volume; no ARENA.TDS: then ARENA.TDS alone; or the volumes found sum short of ARENA.TDS: the first volume
#     no image holds; and no image beside it failed to open), in OpenSource_FloppySetIncomplete; every other failure (a
#     set that does not parse, a volume or an image beside it that could not be read) gets
#     OpenSource_FloppySetUnreadable, which names no volume, and the cause goes to the log at Debug
#     ("Archive probe: <anchor>: the Arena floppy set did not open as its installer: <cause>"). Since `005a27486`
#     Explore shows these sentences in its status bar (commands-general.md).
#   The eight retail images (the design's read of them): BPB 512/1/1/2/224/2880/0xF0/9, signature 55AA, no subdirectory,
#     no long name, 43 files in all (9 + 6 x 2 + 22), each byte-identical to the extracted disks;
#     ArenaFloppySetRetailTests asserts the 43 files and Disk 1's 106 files and 11,093,746 bytes. `archive list`, `info`
#     and `extract` print the input's name (and extract its -o path) escaped since `6f5e16dca`: before, a retail
#     name's "[!]" was read as Spectre markup and each command ended in an Error line and exit 1. Measured on the
#     Bethesda session's build 21 (TestOutput/evidence-20261116/20-open-ima-cli/out-b21; the
#     opt-in open-ima group, ArenaFloppySetRetailTests among it, passed: tests-21-summary.txt):
#     `archive info` on Disk 1 reports "Install Utility (Arena)", 106 files and 11,093,746 bytes; `archive list` on Disk
#     1 lists the installer's 106 files and on Disk 2 "FAT12 floppy image" with ARENA.H2 and ARENA.2; `archive find` on
#     Disk 8 finds A.EXE; `archive extract` on Disk 2 writes its 2 files; each with the "[!]" name printed and exit 0.
#     `stats` on an image is unchanged (exit 1, the semantic loader's refusal). Nobody has looked at a floppy image in
#     the app.
#   Arena installer Assets (ArenaInstallerFileSystem, GameFileSystem.OpenArchive): an Arena installer (Disk 1's image
#     or ARENA.H1) whose ARENA directory record holds GLOBAL.BSA mounts as the directory it installs: the installer's
#     files at the root (the first of a repeated name, read from that record, as ArenaLevelLibrary reads it), then
#     GLOBAL.BSA's entries, the archive read whole within ImageDataRoot's 64 MiB and opened in memory on first touch. A
#     loose file shadows an archived one of its name, the order the game opens them in (RANDOM1.MIF, arena.md) and
#     the Steam install's. Explore, and every command that opens the file through AssetBrowseSession (`assets`,
#     `mesh --entry`, `render classic-model --asset`), see root names (PAL.COL, GOBLIN1.CFA); the `archive` commands
#     keep the installer's paths, so ARENA/START.MIF names the file there and START.MIF in the others. Sprites decode
#     with the installed PAL.COL and sounds play as from the Steam install. Root FLICs take Arena's fill (the v1.04
#     A.EXE has v1.06's fill bytes, media-video.md); `video info/export -e ARENA/<name>.FLC` on the installer still
#     takes the format's, since that path is not at the root. An installer without GLOBAL.BSA keeps the raw view.
#     Qualified by ArenaInstallerFileSystemTests and the opt-in ArenaFloppyAssetsRetailTests (Disk 1 against the Steam
#     install); no GUI run is implied.
#   InstallShield 6 and 9 SETS (since `071c1038c`; InstallShieldSet, InstallShieldSetBackend): a data1.hdr header plus
#     data1.cab..dataN.cab volumes, opened from the header or any volume as one archive ("InstallShield 6 CAB" or
#     "InstallShield 9 CAB"). The "ISc(" probe step sends a major 6 or 9 version dword to this reader; every other
#     version keeps the InstallShield 5 reader, whose decline now names the sets (majors 7, 8 and 10+ were never read).
#     Major 6: the Morrowind, Tribunal, Bloodmoon and both Construction Set CDs; major 9: the Oblivion, Game of the Year
#     (each disc its own set), Shivering Isles and Fallout 3 DVDs: the corpus's 13 sets. Fallout Tactics Disc 1's header
#     set is InstallShield 5 (0x01005201) and keeps that reader. One layout for both majors (measured identical in every
#     field read): 0x57-byte file descriptors (from the cabinet descriptor's +0x2C) with u64 expanded size, compressed
#     size and data offset and the stored MD5 of the expanded file (Fallout 3's data2.cab is 5,631,728,176 B and stores
#     files past 2^32); a 64-byte volume header at 0x14 whose first- and last-file slices carry a split file across
#     volumes, the "last" slice tried first (Oblivion's data4.cab holds only the middle of the textures BSA); every
#     chunk but the last inflates to 32,768 bytes, and a chunk can straddle a volume end. Paths are INSTALL paths: the
#     file group's target (+0x3A of the group descriptor, read from the cabinets; the design reports that unshield does
#     not read it) with <TARGETDIR> removed, then the cabinet directory, so `archive extract` writes the tree laid out
#     as the Steam install; files of any other target list under _InstallShield\<TOKEN>. A shared install path extracts
#     the entry LAST in descriptor order (our rule; the installer's own rule is not read): the earlier entry stays
#     listed, and `archive extract` counts it neither extracted nor failed, with no message. Extract and extraction to
#     disk check each file against its MD5; a seekable read (OpenRead) checks each chunk's size only. Stated declines,
#     each with its value: a missing volume (as a set spanning discs would meet), an obfuscated or stored split entry,
#     unknown flag bits, a disagreeing link, a file in two groups. Opt-in InstallShieldSetRetailTests, 19 of 19: all 13
#     sets list their install trees; Morrowind 2002's header and master sizes are pinned, and its Bonelord splash and
#     Oblivion 2006's split CreditsMenu.bik match the Steam copies' hashes; a seek across three of Oblivion's eight
#     volumes; Fallout 3's shaderpackage002.sdp, stored at 4,525,258,815, equals its copy under the build's Game folder.
#     Nothing is extracted to disk there. The commit was built and tested by the Bethesda session in its own build clone
#     (at `95be4c767` with the Shared pin `b9bdb6c4` and the InstallShield reader and sprite playback applied together;
#     build.ps1 -Full -AnalyzerProfile Development, both targets, 0 errors, 0 warnings on changed lines; the default
#     suite 42,377 tests, 32,643 passed, 0 failed, 9,734 skipped), not by the integrator; the Full analyzer profile was
#     not run. No `archive` command has been run on a set with the committed build (extraction to disk and the
#     shared-path rule on a real set: Read; not run), extraction time and memory are not measured, and no set has been
#     opened in Explore. The Knights of the Nine disc holds eight self-extracting installers, each embedding "ISc(" at
#     0x1C229, and the v1.1 patch (measured by the package's review); none of them is read.
#   CONTAINERS IN A FOLDER'S TREE (`005a27486`): a container in an opened folder opens from Explore's asset
#     tree, selected and Open archive or a double-click on its row. Containers are decided by NAME, no file is read:
#     BSA, BA2, the classic archives, the sound banks DAGGER.SND, SPIRE.SND and MAIN.SFX, .cab, JAR, disc images
#     (.iso, .chd, .cue, .xiso, REDGUARD.ins, Battlespire.ins), floppy images (.ima), an
#     InstallShield set's header (<stem>1.hdr, such as data1.hdr) and the Arena floppy installer's ARENA.H1
#     (AssetTreeBuilder). A Wwise sound bank (.bnk) alone is decided by its first 80 bytes too: a container when its
#     second chunk is its media index (starfield.md). An InstallShield set opens from its header or from any of its
#     .cab volumes, each the whole
#     set: the volumes are containers as before, the header one more (the probe finds the header from a volume). A CUE's
#     .bin tracks, the Arena installer's other volumes (ARENA.H2 to ARENA.H8, ARENA.1 to ARENA.8) and ARENA.TDS, and any
#     other .hdr are plain files. The container then IS the source (search, the type filter, previews, thumbnails and
#     export as in any archive). The way back is Up one level (`3b034c85a`; the Back button "Back to {0}" before it,
#     whose folder name did not fit a 180 DIP tree): the asset tree pane's button under Open archive, and Alt+Up. It
#     goes up from the folder the gallery shows (a plugin listing its actors is its own level; the tree's selection
#     decides only before the gallery shows a folder, so with Include subfolders on a tile from a subfolder does not
#     move it): to the parent folder in the tree; at the root of a container opened from a folder's tree, to that
#     folder, reopened with the container selected (never that folder's parent); at the root of what the person opened
#     it is disabled ("Already at the top of what was opened", read by UI Automation only: a disabled WinUI button shows
#     no tooltip). The app opens no folder above what was opened (with Include subfolders on a parent lists everything
#     under it, and above a game's folder the resolver places the same Data folder again). It stays shown while a way
#     back exists even when the container's tree is not shown. Its tooltip names where it goes ("Up to Data (Alt+Up)").
#     The decisions are ExploreLevels.Offer (ExploreLevelsTests, default suite; the button, Alt+Up and its row in the F1
#     list are pinned by ArchiveReturnSourceContractTests). The label fits the tree's 180 DIP minimum up to 150 % text
#     size and ends in an ellipsis beyond (TextTrimming on its TextBlock, as Open archive's). Looked at in the app
#     window on November 20, 2026 by a UI Automation look on a program's Data folder: the button's name, its disabled
#     state with "Already at the top of what was opened" at the root, "Up to Data (Alt+Up)" and "Up to meshes (Alt+Up)"
#     below it, the selection after each step and no at-the-top text while a container opens, all as stated; after
#     leaving an archive no row was selected (the container's row was not found selected), and the installer case was
#     not reached, so both stay open. An archive that plans the same tree again (a classic game's declared archive such
#     as Daggerfall's MAPS.BSA) adds no way back. Only an opening that replaces the
#     source drops the way back; one that fails, or a program that opens nothing, keeps it. A container inside an opened
#     archive or disc image does not open (it is no loose file). A container that does not open leaves the folder open
#     and shows the opening's error (the FAILING CONTAINER block). Tested by ExploreArchiveTrailTests,
#     AssetTreeBuilderContainerTests and ExploreSourceNoticeTests (default suite); built and tested in the Bethesda
#     session's commit build 23 with the package: 0 errors and no diagnostic on a touched line, the opt-in
#     AssetBrowse namespace with 0 failed, and the default suite with three failures in timing tests outside this
#     package that pass when run alone; the trial build's suite had none (build-23.log,
#     touched-23.txt, tests-23-summary.txt). Nobody has looked at it in the app window; a
#     person has done neither a double-click on a container nor a drop (UI Automation cannot do either).
#   FAILING CONTAINER (since `7873c3e87`; the same words wherever an opening goes through the probe chain:
#     Explore's openings, `archive list`, `info` and `extract`, the BSA Extractor tab): a file no probe step claims gets
#     the chain's own last word, naming it: "'<name>' does not open as any archive or disc image this app reads."
#     (InvalidDataException; EndOfStreamException for a file of one to three bytes, the types callers caught before).
#     Before, the last step was the Gamebryo BSA reader, and every such file of four bytes or more got
#     "Invalid BSA magic: expected 'BSA\0', got '<the first four bytes>'" (bytes over 0x7F shown as ?). Per input,
#     before and after (read from the code): a .cue whose track file is missing (before "got 'FILE'" for a sheet that
#     starts with its FILE line) names it: "'<name>.cue' names '<file>', which is not beside it." (the first missing
#     file, as the sheet writes it, a subfolder or a rooted path included; an unquoted name with spaces as its first
#     word, as the sheet reader takes it); a sheet over 1 MiB, a sheet whose missing name decodes with U+FFFD (a
#     Windows-1252 accent read as UTF-8) and a sheet whose files all exist but that holds no data track get the general
#     sentence. The general sentence also answers a text file, a .ima that is no FAT12 volume (before "got '?<?M'" for a
#     FAT boot sector, EB 3C 90 4D), a .chd whose header fails the sniff (before "got 'MCom'"), a dropped .lnk (before
#     "got 'L'" and three NUL characters) and a program opened as an archive (before "got 'MZ'" and two more bytes;
#     Explore opens nothing for a program its data does not confirm: commands-general.md). Unchanged: a .chd whose
#     header passes reports the CHD reader's own error; an empty file keeps
#     "'<name>' is empty (0 bytes): there is no archive to read."; a missing or locked file reports its I/O error. The
#     BSA reader's words stay in two places: a file WITH the BSA head ("BSA\0" or the Morrowind dword 0x100) and a
#     broken header, which probe step 2 hands to that reader ("Invalid BSA version: 200 (expected 103-105)" in
#     ArchiveProbeLastWordTests), and `archive compare`, `validate` and `convert`, which read with the BSA reader
#     itself, never the chain ("Invalid BSA magic", ArchiveCommandFailureTests). Open points: a DAMAGED file of a kind
#     read here gets the general sentence, because its probe returns false on damage and drops its reader's reason (a
#     truncated ZIP or JAR whose directory does not read, a .chd the sniff cannot open, a Dawnstar .lmp, an Arena or
#     XnGine BSA, DAT1 or DAT2, GR.ARC, a Van Buren .grp, a ROB or a BoS clump whose arithmetic or CRC fails); a sheet
#     missing several files names the first only.
#     Tested by ArchiveProbeLastWordTests, FatImageBackendTests and ArchiveCommandFailureTests (default suite). Measured
#     without a window (TestOutput/evidence-20261116/21-open-words-cli, out-before23 on build 23 against
#     out-b26): `archive list` on a game.cue whose game.bin is missing said
#     "Error: Invalid BSA magic: expected 'BSA\0', got 'FILE'" before and
#     "Error: 'game.cue' names 'game.bin', which is not beside it." after, and on a text file, notes.txt,
#     "Error: Invalid BSA magic: expected 'BSA\0', got 'Thes'" before and
#     "Error: 'notes.txt' does not open as any archive or disc image this app reads." after, each exit 1. Built and
#     tested in the Bethesda session's commit build 26 with the package: 0 errors and no diagnostic on a
#     touched line of the package, the opt-in open-ima and open-resolver groups with 0 failed, and
#     the default suite with 0 failed
#     (build-26.log, touched-26.txt, tests-26-summary.txt). Nobody has
#     looked at it in the app window.
#   The _InstallShield FOLDER of a set's listing holds the installer's own files, not the game's: a file whose file
#     group targets anything but <TARGETDIR> (<SUPPORTDIR>\{guid}, <COMMONFILES>\InstallShield\..., <WINSYSDIR>,
#     <DISK1TARGET>, <ENGINEDIR>, <ENGINECOMMONDIR>) lists under _InstallShield\<TOKEN>\..., a file in no group under
#     _InstallShield\Ungrouped (InstallShieldSet.SetupFolderName, UngroupedFolderName). On Morrowind's set the game is
#     the 5,918 files under <TARGETDIR>, the rest setup support files, scripts and DLLs, and no file is in no group (the
#     InstallShield lane's design, 3.9).
#   Morrowind installer Assets: opening a set containing Data Files/Morrowind.esm with TES3 magic and
#     Data Files/Morrowind.bsa exposes Data-relative loose assets followed by its top-level named PC BSAs,
#     in the same alphabetical precedence as an ordinary Data folder. This also serves Tribunal/Bloodmoon
#     sets that actually carry those base files; a partial or unrelated installer keeps its raw archive view.
#     Nested BSAs are parsed through seekable cabinet streams, with one immutable chunk-position index per
#     opened BSA and independent decode buffers per read. No installation or master is extracted to disk.
#     The normal Assets source resolves mesh/texture companions; archive list/extract still uses the original
#     install paths and setup entries. Random access checks chunk sizes and BSA bounds, not whole-file MD5.
#     Records and Maps still require an installed or explicitly extracted master. Qualification is tracked by
#     MorrowindInstallerFileSystemTests and the opt-in MorrowindInstallerRetailTests; no GUI run is implied.
#   CD images too: .iso (ISO9660), .cue + .bin (redump raw 2352). Data files list under their
#   ISO9660 paths; Redbook tracks list as audio/trackNN.wav and extract as 44.1 kHz stereo WAV.
#   ⚠ Tracks that SHARE one .bin are divided at their INDEX 01 times: a pregap (INDEX 00) stays with the track before
#     it. Steam names a sheet .ins (Redguard's REDGUARD.ins, Battlespire's Battlespire.ins); an InstallShield script
#     has that extension too, so the content decides, and only those two names are containers in a folder's tree. A
#     .bin opened by itself uses the .cue or .ins of its own name when that sheet starts in it, else it is one data
#     track. A track whose FILE is a sound file (MP3, WAVE, AIFF, FLAC, OGG) holds no sectors and is not listed. A
#     sheet is at most 1 MiB, and one whose times its file cannot hold is refused.
#   ⚠ ISO 9660 extents are checked against the image (the sector source's SectorCount; an extent ending ON the last
#     sector is inside, as on the six Oblivion PSP UMDs): a file past it stays listed but carries
#     DiscFileEntry.ExtentPastImage, and Extract, OpenRead and ExtractToDiskAsync refuse it unread (flagged, not
#     refused at open: the shared media's Spider-Man PSX prototype SCED_02636.chd lists a BLANK.RAW past its image and
#     still opens); a directory past it, or over 16 MiB (Iso9660FileSystem.MaxDirectoryBytes; the largest of 104
#     volumes measured is 329,728 B), refuses the open before its buffer is allocated. Extract sizes its stream to the
#     entry and hands the buffer back uncopied (the unsized stream took the PS2 BoS MOVIES.CLP, 1,101,510,656 B, to a
#     peak near 3.0 GiB; DiscImageExtentTests.AnExtractionAllocatesTheFileOnce pins one allocation); it and
#     XdvdfsBackend.Extract refuse a size above Array.MaxLength with IOException. Census 2026-10-22: 0 of 35,371 files
#     flagged over the 41 ISO 9660 volumes of the corpus's CHDs, the DOSBox raw BINs clean
#     (TestOutput/bos-disc-extract-memory-20261022). ⚠ The bound is the whole image, not the data track: a CD file
#     running into its audio tracks reads them as data (one on the shared media's Apocalypse PSX disc, none in the
#     corpus). A BoS test reads a clump with BosClumpFile.TryOpen over IArchiveBackend.OpenRead and ReadSection, never
#     whole.
#   ⚑⚑ .chd — MAME's container, which is how EVERY optical original in the corpus is stored — is
#     read NATIVELY since 2026-09-09 (`Core/Formats/DiscImage/Chd/`), no chdman at run time. v5
#     only: 124-byte header, the Huffman+delta coded hunk map, and the codecs the corpus uses —
#     zlib (RAW deflate, no zlib wrapper), lzma (RAW stream, lc3/lp0/pb2, no props header), huff,
#     flac, and the CD-framed cdzl/cdlz/cdfl. Every hunk is checked against the map's CRC-16 and
#     the whole image against the header's raw SHA-1. A CD-shaped CHD carries a CHT2 metadata
#     record per track, so its Redbook tracks survive; a DVD-shaped one is a plain 2048-byte
#     image and also serves XDVDFS (the NV X360 and BOS Xbox discs mount straight out of it). XDVDFS bases,
#     each exercised by a corpus disc: 0 (BoS Xbox), XGD2 0x0FD90000 (New Vegas, Oblivion, Fallout 3 X360), XGD3
#     0x02080000 (Skyrim X360: 48 files; without the XGD3 probe only its ISO9660 README partition lists), XGD1
#     0x18300000 (both Morrowind Xbox discs); 0x1FB20000 and 0x2EE80000 unexercised.
#     ⚠⚠ A cdzl/cdlz hunk is [ecc bitmap][u16 sector length][sector data][subcode]: 2352-byte
#     sectors and 96-byte subcode are compressed SEPARATELY and interleaved back into 2448-byte
#     frames, and a SET bit means chdman STRIPPED that sector's sync header and ECC because they
#     were reconstructible — the reader regenerates them (`CdSectorEcc`, ECMA-130 Annex A over
#     GF(2^8)/0x11D).
#     ⛔⛔ cdfl SHARES NONE OF THAT and reading it the same way is silent corruption: its FLAC
#     stream starts at byte 0 (NO ecc bitmap, NO length field), the subcode begins wherever the
#     FLAC decoder stopped, and it NEVER strips ECC, so regenerating any overwrites good sectors.
#     Proved on the fixtures 2026-09-09: cdzl/cdlz hunk 0 opens `ff 00 93 …` (bitmap + length)
#     while cdfl opens `ff f8 79 18 00 09 2f 76`, a FLAC frame header whose CRC-8 over the first
#     seven bytes IS the eighth. libchdr agrees — cdzl/cdlz delegate to `cd_codec_decompress`,
#     cdfl does not. Battlespire's disc is 12,195 cdfl hunks of 38,645, so this is not an edge.
#     ⛔⛔ CD AUDIO IS STORED BYTE-SWAPPED. A CHD holds CD-DA as BIG-endian 16-bit samples, a
#     .bin as little-endian, so `ChdSectorSource` swaps AUDIO frames only (never data tracks).
#     Measured against chdman 0.289: a synthetic audio disc matches `extractraw` verbatim 0/400
#     and swapped 400/400; on Battlespire, data frames match verbatim 4/4 and audio frames only
#     swapped 7/7. Unswapped, every extracted music track is noise — and a pregap sector carries
#     the sync pattern ITSELF swapped (`ff 00 ff ff …`), so "it looks like a sync" does not catch it.
#     ⚑ PROVEN, not assumed: `ChdFileTests` decodes one fixture per codec and pins each against the
#     SHA-1 of the file it was made from; `ChdCorpusRetailTests` decodes real corpus images and
#     reproduces the image SHA-1 chdman recorded in the header (which the reader cannot see while
#     decoding), and compares one byte-for-byte against `chdman extractcd`/`extractdvd` output.
#   Redguard Disc 1 = the install tree incl. the 3dfx fxart the Steam build omits; Disc 2 = the
#   .SMK movies + 7 audio tracks; the Battlespire disc = data + 8 audio tracks. Staged under
#   the Redguard and Battlespire disc builds under Sample/Builds/ (Redguard's two discs share
#   one build, as `Disc 1 (Install)` and `Disc 2 (Play)`).
#   Plain PKZIP closes the chain (strong PK\x03\x04 magic + exact directory arithmetic): the TES
#   Travels J2ME JARs — a JAR *is* the install for those games — and Fallout Tactics .bos.

#   `archive` is canonical; `bsa` and `ba2` are deprecated aliases of the same group.
```

## Notes that followed `classic map` in the command list

```text
# ⚑ A CONSOLE DISC IS AN INSTALL too: `stats <FALLOUTBOS.iso>` works on Fallout: Brotherhood of
#   Steel (2004, PS2). `ClassicSourceProbe.TryDetectDiscImage` mounts the ISO through the archive
#   probe chain and matches the profile markers (SYSTEM.CNF + DATA\ALL.DDF) against its ENTRY
#   NAMES, exactly as a J2ME JAR is claimed. Gated on three cheap signatures (the ISO9660 `CD001`
#   descriptor at 0x8001, the XDVDFS descriptor, the CHD magic) so an ordinary file never pays for a
#   mount; ⚠ a raw 2352-byte .bin or a .cue passes none. ONE rule decides which disc images ARE
#   installs (`ClassicSourceProbe.TryDetectDiscInstall`, 2026-10-15): Brotherhood of Steel's discs,
#   the Oblivion PSP UMDs and the Arena v1.07 CD; an image of any other game is refused with the
#   rule's reason by `stats`, Explore and `render classic-world` alike.
```
