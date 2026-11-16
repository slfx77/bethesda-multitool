# Archives and disc images

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
A line starting with `#` was a comment in the command list there; each heading says where its
block sat. New notes for this area go here, not into CLAUDE.md.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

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
#   CD images too: .iso (ISO9660), .cue + .bin (redump raw 2352). Data files list under their
#   ISO9660 paths; Redbook tracks list as audio/trackNN.wav and extract as 44.1 kHz stereo WAV.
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
