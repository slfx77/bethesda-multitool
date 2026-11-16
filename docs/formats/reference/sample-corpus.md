# Sample corpus, CorpusTool and classic install fixtures

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
New notes for this area go here, not into CLAUDE.md.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## From Standard File Paths: Sample Directory Layout

⚠⚠ **A build directory holds the unpacked game tree and nothing else.** Disc images, floppy
images and release packages are expanded into the build and then moved to `../Media/<build>/`;
symbols and executables are COPIED (originals stay) to `Sample/DebugSymbols/<build>/`; the
CorpusTool's manifests live in `Sample/Catalog/`. BethesdaAudioTranscriber's `.fnvtranscript.json` /
`.fnvreview.json` for a Data directory inside a build live under `Sample/Transcripts/<build>/<same
relative path>/`, never beside the BSAs (`Core/Utils/TranscriptSidecarStore`; the same mapping is in
`tools/scripts/transcript_typo_check.py`). They are irreplaceable work, and a regenerated build
leaves them untouched there.

⚑⚑ **Regenerating the corpus — CorpusTool, since 2026-09-09.** One exe, one JSON per repo. The exe is
`dotnet publish -c Release --no-build -o bin` of the sibling `..\CorpusTool` repo (build it there with
`pwsh -NoProfile -File tools/scripts/build.ps1`, no build arguments); the config is this repo's
`../CorpusTool/profiles/BethesdaMultitool.json` (private, git-ignored). Run from the repo root:

```bash
../CorpusTool/bin/CorpusTool.exe verify       --config ../CorpusTool/profiles/BethesdaMultitool.json   # read-only: config, unclaimed dirs, pinned CHD SHA1s
../CorpusTool/bin/CorpusTool.exe plan         --config ../CorpusTool/profiles/BethesdaMultitool.json   # what generate would do (read-only)
../CorpusTool/bin/CorpusTool.exe generate     --config ../CorpusTool/profiles/BethesdaMultitool.json [--build <substr>] [--repopulate] [--catalog-only]
../CorpusTool/bin/CorpusTool.exe import       --config ../CorpusTool/profiles/BethesdaMultitool.json   # generate, absent builds only
../CorpusTool/bin/CorpusTool.exe measure      --config ../CorpusTool/profiles/BethesdaMultitool.json [--update-config]   # disc descriptor dates, UTC
../CorpusTool/bin/CorpusTool.exe media-verify --config ../CorpusTool/profiles/BethesdaMultitool.json [--deep]
```

- `corpus.json` is camelCase, comment-free and STRICT (an unknown member is a load error). Every
  build declares its `sources` (a Steam install, a staged tree, or a disc image found under
  `search.media`), its `media` (declared per file, never sniffed: `format`, `extract`, `store`,
  `expectedSha1`) and its `date` + `dateSource` + `dateEvidence`. `verify` must report 0 problems
  before `generate` runs (`--allow-unclaimed` overrides, logged); `verify`/`plan` write nothing.
- **Dates are the disc's own, in UTC** (user ruling 2026-09-09). `measure` reads the ISO 9660 PVD,
  UDF PVD or XDVDFS FILETIME straight out of the stored CHD (`chdman extractraw`); `--update-config`
  rewrites `date`/`dateEvidence` and records the old name under `previousNames`, and the next
  `generate` renames Builds/, Media/, the DebugSymbols side tree and the manifest. Refused as junk:
  year 0000, a date more than three years in the future (remaster), one stamp shared by two builds of
  a title (stale mastering stamp — date such a disc `directoryRecord` from its executable's record,
  which `measure` cannot read yet); years 1900-1920 are read +100.
- **Optical media is stored as CHD** (`chdman` as a separate process — MAME's licence never touches
  the code): `createcd` for CD formats, `createdvd` for DVD/BD/UMD/XGD. The original is deleted only
  after `chdman verify` passes and the SHA1 is in the manifest; an existing `.chd` is never
  overwritten; a stored CHD is materialised into the research cache
  (`%LOCALAPPDATA%\Temp\CorpusTool\BethesdaMultitool`) only when its build is (re)populated.
- Format-specific extraction is delegated through `extractors`: `sevenZip` (builtin) and `repoCli` =
  this repo's own `BethesdaMultitool.exe archive extract` (raw 2352 CDs, InstallShield 5 CAB and, since
  `071c1038c`, the InstallShield 6 and 9 sets (archives-and-disc-images.md), the Steam
  `.sim` — depot keys reach it through `BETHESDA_STEAM_DEPOT_KEYS` = `Sample/Catalog/steam_depot_keys.txt`,
  never checked in). ⚠ XDVDFS never goes through 7z (wrong partition, exit 0): the validator refuses it.
- `copyRules` COPY symbols/executables to `Sample/DebugSymbols/<build>/` (the three X360 prototypes
  instead into `DebugSymbols/Fallout - New Vegas (X360)/<date> <config>/`) and the X360 and Fallout 3
  RE binaries from their builds to `Sample/ReverseEngineering/`; `fixtures` extract the non-build
  trees (memory dumps, the PC symbol folders, the GECK) from compressed archives in `../Media/Reference`,
  so every file in a tool folder has a Media backup; `auditRules` mark a build `Modified` on a loader
  marker or root-only `ddraw.dll` that is not in its `shippedExtras`.
- Safety: nothing under `Sample/Builds` is deleted except `--repopulate` of a build whose sources all
  resolve; relocation into `../Media` refuses an existing destination; a same-name file already
  there is a duplicate only when size AND SHA-1 match.
- ⚠⚠ `corpus.json` and `tests/…/Helpers/SampleCorpus.cs` are the files that DEFINE the build names —
  exclude both from any repo-wide path sweep (the old C# catalog was corrupted three times that way).
- **Stored media is read NATIVELY**: `.chd` opens through `ArchiveReader` like any other image (see the `archive`
  section), so nothing needs chdman at run time. `RealAssetPaths.DiscMedia(build, image)` returns the raw image
  when one is still staged, else the `.chd` beside it. ⚠ Open the `.chd` DIRECTLY rather than materialising it:
  `chdman extractcd` writes ONE `.bin` for the whole disc and a single-file cue contributes one track region, so
  a redump's Redbook tracks vanish (measured 2026-09-09: 0 instead of 6 and 7). `ChdFixture`
  (`tests/…/Helpers/`) still exists to materialise a CHD with chdman for a test that genuinely needs a file on
  disk; it caches into the research directory CorpusTool uses, `%LOCALAPPDATA%\Temp\CorpusTool\BethesdaMultitool\media\<build>\`.
  The six PSP betas resolve one build each through `RealAssetPaths.Travels.OblivionPspBuild("2006-6-9")` /
  `OblivionPspBuilds()`; the old single root and the fan repack ("Modified …") are gone, and so are the two
  tests that existed only for the repack.

⚠⚠ **Media is DECLARED per file in `corpus.json`, never detected by extension.** An extension sweep
would gut three builds: the Battlespire and Redguard Steam installs each ship a raw-sector `.bin`
CD image that DOSBox mounts (484 MB / 709 MB, both passing a sync-pattern test), and Daggerfall's
hundreds of `.IMG` files are its TEXTURE format. The only genuine disk-image set is Arena's eight
`.ima` floppies.

⚑ **A container is unpacked; a game asset is not.** An installer `.CAB` holds the game's assets, so
it is expanded (Redguard's `DATA1.CAB` → `Disc 1 (Install)/extracted/`, cabinet left in place). A
`.BSA`/`.BA2`/`.DAT` IS a game asset the engine reads, so it stays packed — 72 GB across the corpus,
and `Sample/Unpacked_Builds/` already holds loose trees for the two builds that need them.

⚠⚠ **7z reads the Xbox 360 XGD image as `Udf` and returns the WRONG partition** — 13 files / 90 MB
instead of the game partition at `0xFD90000`. It succeeds while being wrong, so both XGD images are
declared `extract: keepPacked` in `corpus.json`, and the validator refuses XDVDFS through 7z. ⚠ 7z also exits 2 ("Headers Error") on the PS3 UDF Blu-ray while extracting every
file, so success there is judged by comparing the extracted count against the listing.

⚠⚠ **`Steam` and `PC` are DIFFERENT platforms here.** A Steam install is not a dated release — it
is whatever the depot last shipped, and it changes under you (Skyrim Special Edition was patched
2026-08-31; the four classic re-releases were repackaged the same day). So a Steam build is dated
from Steam's own `appmanifest_*.acf` `LastUpdated`, with `buildid` in its manifest, and the
CorpusTool re-reads both every run and reports drift. Retail media keeps `PC`.
⚠ An executable's COFF stamp is when it was COMPILED, not what shipped beside it — Oblivion stamps
2007-04-16 against a 2022-06-18 depot. ⚠ More than one appmanifest can name one install directory
(this machine has both `Fallout New Vegas` and `fallout new vegas`), so the LATEST wins.

⚑ **No build carries a user modification** (verified 2026-09-07 after fresh redownloads). Two
Steam releases BUNDLE extras and `Catalog/catalog.md` reports those separately: Fallout and
Fallout 2 ship a root `ddraw.dll` DirectDraw wrapper, Fallout 2 also `sfall-readme.txt`. ⚑ Proven
shipped, not user-added: a completely fresh redownload still carried them at identical buildids.
That is why the **original Interplay CDs are separate builds** — they are the only true vanilla
reference for the isometric Fallouts.

⛔ **Two mod markers that CANNOT discriminate, both learned the hard way:**

- The **LAA bit** — every 64-bit exe sets it and some 32-bit builds ship it (Fallout 3's 2021
  repack, Skyrim 1.9). Flagging it marked three vanilla builds. Recorded, never treated as a mod.
  It only settled New Vegas as a direct A/B against that title's own clean install (0x0122/0x0102).
- **`ddraw.dll` by name** — the 1997/1998 Interplay CDs ship the bundled DirectX 3/5 redistributable
  at `DIRECTX3\DIRECTX\DDRAW.DLL` (161,280 / 270,848 B), a different file from the Steam game-root
  wrapper (90,112 / 393,216 B). ⚑ The discriminator is LOCATION: root-only, not a tree search.

⚑ New Vegas was re-sourced from Steam 2026-09-07 after the staged copy was found carrying xNVSE and
an LAA-patched exe while its ESM and BSAs were already byte-identical to vanilla — the kind of
difference that invalidates a parity measurement while every data file checks out.

⚑⚑ **The New Vegas PC retail DVD is a STEAM retail disc, and its payload DECRYPTS** (solved
2026-09-08 — earlier notes calling it unopenable are superseded). It ships `SteamService.exe`,
`SteamInstall_English.msi` and a `.sis` naming appID 22380 + its depots; the five `.sid` files
(6.38 GB) are AES-256-CBC Steam depot data. All **431 files extract exactly**, giving the only
true October-2010 **1.0** tree in the corpus — `Data/FalloutNV.esm` at 245,491,701 B and a
`FalloutNV.exe` (16,397,640 B, COFF 2010-09-16) that exists on **no** Steam depot. Platform token
is `Steam Disc`, not `PC`. Reader: `Core/Formats/Steam/` (see the `archive` section above).
⚠⚠ **The build directory is the unpacked DISC plus the decrypted depot** (user ruling 2026-09-08): `Setup.exe`,
`resources/`, the `.sis`, the `.sim` and the five `.sid` at the build root, and `FalloutNV/` beside them holding
the 431 files decrypted out of the `.sid`s. `../Media/<build>/` holds the disc image alone (as CHD). No
duplication: nothing under `FalloutNV/` is repeated at the root.
⚠ Extraction needs the per-depot **legacy 16-byte** key, read from `depot_keys.txt` beside the
`.sim` and deliberately NOT compiled into this repo. Listing needs no key at all.

⚠ **Fallout Tactics Disc 3 is `MODE2/2352`** while discs 1 and 2 are `MODE1/2352` — its ISO 9660
descriptor is at sector offset **+24, not +16**, and a MODE1 reader reports "no CD001" as if the
disc were corrupt.

Build naming is `Game Name (yyyy-M-d, Platform - Kind)`, matching the sibling NeversoftMultitool
corpus; a build with no defensible date drops it (`Game Name (Platform - Kind)`). ⚠ **Dates are
MEASURED** — ISO 9660 volume descriptors, COFF header timestamps, or the leak's own label — and each
`build.json` says which. One measurement is JUNK and is not used: `Morrowind.exe` stamps
`2030-10-02`, so that entry falls back to the documented release date and says so. ⛔ The Brotherhood of
Steel Xbox disc's XDVDFS descriptor was recorded as reading `1601-01-03`; that was a read at the XGD1
base of an image that is a TRIMMED base-0 game partition, whose descriptor at `0x10000` reads
**2003-10-04 02:35 UTC** (measured 2026-09-08) — the build is now named from it. A self-test rejects any catalog date
outside 1993-2027.

⚑ **The three New Vegas retail discs are dated from their own descriptors** (measured 2026-09-08 off the CHDs
with `chdman extractraw -isb <offset> -ib 2048`): X360 XGD2 = XDVDFS FILETIME at `0x0FD90000 + 0x10000 + 0x1C`
→ **2010-08-22** (the video partition's PVD says 2009-10-29 and is Microsoft's, not the game's); PS3 = UDF PVD at
sector 32 and the ISO 9660 bridge PVD at 0x8000, both **2010-09-05**; the Steam Disc PVD = 2010-09-16, agreeing
with `FalloutNV.exe`'s COFF stamp. ⛔ The X360 and PS3 builds were named from the 2010-10-19 release date until
2026-09-08 because the old generator had no XDVDFS/UDF reader.

⚠ PC titles after Skyrim Special Edition are DELIBERATELY excluded (Fallout 4, Fallout 76,
Starfield, Oblivion Remastered — 403 GB). They stay installed and resolve through the test suite's
Steam probes. The exclusion is listed in `catalog.md`, not silently absent, and `catalog.json`
`Excluded[].InstallPath` records each live install (found through its Steam app id's appmanifest)
with its depot build, as it does for the Steam Arena install the Arena CD build stands for.

⚑ Tests still written against `Sample/Full_Builds/…` keep working: `SampleCorpus` (in
`tests/…/Helpers/`) reads the `LegacySources` recorded in `Catalog/catalog.json` and rewrites the
old path onto its new home, so the rename table is never duplicated. Prefer the new path in new
code. ⚠ The rewrite maps onto `Sample/Builds/` only — a legacy path naming original media (a JAR,
a disc image) now lives under `../Media/`, and `RealAssetPaths` names those directly.

## From Standard File Paths: Classic Game Installs

Because the two Fallout installs are modded, real-asset tests assert **structure only**,
never content counts. ⚑ SAVES EXIST for all five classic titles since 2026-09-07 (the user played
each): resolve them through `RealAssetPaths.Classics.{Fallout1,Fallout2,Daggerfall,Battlespire}SaveSlot()`
and `FalloutTacticsSave()`. ⚠ Daggerfall and Battlespire ship EVERY `SAVEn` directory and an unplayed
one holds only a Steam autocloud stub — probe for `SAVETREE.DAT`, never for the directory. ⚠
Battlespire's `SAVEn` sit under the INSTALL ROOT, not under `GAMEDATA`; Arena's saves are loose files
(`SAVEGAME.NN`, `SAVEENGN.NN`) in its data root.
⚠ The Fallout 1 and Fallout 2 SAVE slots resolve from the STAGED BUILDS, not only from Steam:
Sample/Builds/Fallout (2023-6-13, Steam - Final)/DATA/SAVEGAME/SLOT01 (SAVE.DAT 38,339 B) and
Sample/Builds/Fallout 2 (2022-7-1, Steam - Final)/data/SAVEGAME/SLOT01 (62,871 B).
RealAssetPaths.Classics.Fallout1SaveSlot()/Fallout2SaveSlot() probe the install first and the
staged build second. ⛔ Both live Steam DATA\SAVEGAME trees emptied themselves on 2026-09-07
(only SAVEGAME — art/maps/proto survived — which reads as a cloud sync); an empty install is
NOT a missing fixture, and 15 retail tests were left unverified for a day on that assumption.

Original media is now a first-class part of the corpus (measured 2026-09-07; details on the Arena
and Daggerfall boards under "Original media"): `The Elder Scrolls - Arena (1994-10-18, PC - Final)`
(the v1.07 CD — its Arena data is
BYTE-IDENTICAL to the current Steam root, which Steam's 2026-08-31 depot update populated from it;
the disc adds only two non-Arena demos — so there is no separate Steam entry),
`The Elder Scrolls - Arena (PC Floppy - v1.04)` (8 FAT12 images; the installer
container is solved — split 96-byte directory + one LZHUF block stream — and the v1.04 `A.EXE` is a
second exe build with identical string pools at shifted offsets) and
`The Elder Scrolls II - Daggerfall (1996-9-6, PC - Final)` (the 1.0 press,
Build #165: `ARCH3D.BSA` + `DAGGER.SND` exist only imploded inside `PACKED.DAT`, and `DF\DFCD` is
this disc minus two files; since `4571c74d0` both trees are installs,
the two files served from `PACKED.DAT` in memory).
