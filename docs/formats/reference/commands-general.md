# Command notes: search, stats (classic installs too), world, ESM, DMP, classic text, reports, saves, version tracking

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
A line starting with `#` was a comment in the command list there; each heading says where its
block sat. New notes for this area go here, not into CLAUDE.md.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## Notes that followed `world preview` in the command list

```text
world preview <plugin> -w <world> --x X --y Y -o <new.png>  # Windowless CPU 2D terrain PNG (`6389af243`):
                                       #   --size 1..32 cells a side (default 8) from cell (X, Y), 33 px a cell, north
                                       #   up, cropped to the visible terrain (with the water on, also to the hidden
                                       #   cells whose water the engine keeps); engine-default planes drawn and counted,
                                       #   absent cells transparent, hidden quadrants transparent but for the water the
                                       #   engine keeps over them, the world's water unless --no-water; --colorful,
                                       #   --load-order. -w is an EXACT EditorID or hex FormID
                                       #   (plugin:FormID with --load-order), never a substring or a default world; a
                                       #   new .png only, never overwritten. Exit 0, 1, 130 canceled.
```

Since `1bf0d2526` a TES3 plugin loads as Morrowind (records-actors-dialogue.md, "Which game a load carries"):
`esm packages` on Morrowind.esm (0 packages: Morrowind keeps its AI packages in NPC_ and CREA) no longer prints "the
game was not detected; condition functions are named from the FalloutNewVegas table (assumed)", and its JSON says
`"game": "Morrowind"`, `conditionContext.game "Morrowind"`, `gameAssumed false` (before: Unknown, FalloutNewVegas,
true); `world preview` prints "game: Morrowind" (before: Unknown) and writes the same PNG byte for byte (the same
palette either way); `export scripts` names Morrowind by its own TES3 route since `d42285042`, whatever the load's
label. Printed with build 39's program on the installed Morrowind.esm
(TestOutput/matrix-plan-20261116/MW-GAME-IDENTITY/measure/out-b39, beside out-b32 of build 32).

## Notes that followed `world lod` in the command list

```text
                                       #   from mesh archives only, no plugin: .lod grid, blocks per archive and level,
                                       #   refused names, orphans, instanced blocks decoded; --x/--y: the selection at
                                       #   that cell's center (Fallout 4 float32 rule, m = 1). -w exact EditorID; -o new
                                       #   file only. Exit 0, 1 (bad argument, no .lod, a block not read), 130 canceled.
                                       #   --terrain (needs --x and --y; the five grids since `1582ee471`): also
                                       #   Fallout 76's five terrain grids (the game's clipmap: fallout4-fallout76.md,
                                       #   Fallout 76 terrain LOD) from the loose Terrain\<world>.btd beside the
                                       #   archive that holds the .lod, for a camera at that cell's center: per grid
                                       #   its center, window, sample rect, texel origin, drawn edges, patches drawn,
                                       #   wholly past and partly past the file, reach past each file edge, and the
                                       #   blocks a full fill reads (height, color, ground cover) beside the height
                                       #   blocks read. No camera is applied, so the view cut is not printed.
                                       #   JSON schema bmt.world-lod/3 (/1 without --terrain; /2 held the November
                                       #   11 terrain ring, which is gone with --radius-cells). Exit 1 also: no
                                       #   .btd, a Starfield-style .btd, a .lod fifth field that is not a power of
                                       #   two up to 512, a terrain block that fails to decode (nothing is printed
                                       #   then).
```

## `world markers` and the World inspection panel: marker types (2026-12-09, MW-MAP-LABELS)

Both name a marker's type from its own game's table (`MapMarkerCatalog`), as the 2D map's hover does: the same
stored number names different types per game. Both had used the Fallout 3 / New Vegas names for every game, so an
Oblivion cave (2) read "Settlement". Morrowind's places, which no cell holds, are listed under its one exterior
world (morrowind-engine.md, "Morrowind places on the 2D map").

## `esm dump` exact selectors (`00ffd40a4`)

`esm dump <file> <type>` finds records by a signature scan of the whole file, not a GRUP walk
(EsmRecordParser.ScanForRecordType), and stops at 100,000 results. Since `00ffd40a4` the scan itself applies `--formid`
and `--offset` (both hexadecimal, `0x` optional): only a matching record enters the result list, so the cap counts
selected records only and an exact lookup reaches the end of the file (Read: EsmDumpCommand.Dump passes both to
ScanForRecordType). Before, the scan kept the first 100,000 records of the type and the command filtered those, so a
record past the 100,000th of its type was reported as not found (exit 1) and `--output` refused it
(EsmDumpSelectionTests puts 100,001 unrelated records ahead of the target). Both selectors are exact: `--formid` is the
record header's FormID (no load-order resolution, no EditorID), `--offset` the file offset of the record's signature,
never an offset inside a record; given together, both must match. Every match is kept: `--output` refuses a FormID found
more than once ("Payload export requires one occurrence; matched N"), and `-l` is never applied on that path, so it
cannot hide a duplicate from the check; add `--offset` to choose one. In a listing, `-l` cuts the list before the
`Found N` line, which then prints the cut count, not the number of matches (Read: EsmDumpCommand.Dump). Without a
selector the cap still applies: a type with more than 100,000 records lists the first 100,000, and nothing says the list
was cut. ⚠ `--offset 1000` means 0x1000: there is no decimal form. ⚠ A record whose data size is 0 is never listed or
selected, and a type that is not four characters finds nothing (exit 1). The scan reads through the data of other record
types, so the type's four bytes inside one are taken as a record when they parse as a plausible header, and the scan
then skips that false record's declared size, so a real record starting inside it is never found, by a selector either
(Read: ScanForRecordType; the record calls this "heuristic signature scanning").

Measured (`00ffd40a4`, docs/complexity/esm-dump-exact-selection-callable-cost-20261113.json): on a portable build,
`esm dump` of the original installed Fallout 76 SeventySix.esm with `REFR --formid 00791944` found one record at
0x2EEC1A58 (data size 64) in 3.506 s; 19 focused synthetic cases passed (14 new, 5 existing payload cases; the proposed
EsmDiffRecordsCommandTests was not run, and no peak memory was recorded). Its limits: that one late record only, no
whole-file census; the 100,000-result cap on a broad query, the synchronous scan without cancellation and the whole-file
load stay as they were; the record holds no Windows run.

## `esm records`: the Records tree and record panels (2026-12-14, RECORDS-TREE-JSON)

`esm records <file> --json` prints Explore > Data > Records as the app builds it for a single file: the tree builder
(`EsmBrowserTreeBuilder`), its node and the property panel builders moved from `App/` to `Core/EsmView/` unchanged, so
the command runs the app's own code. The tree is built, given its Placed References (the file's own scan) and a dump's
Recoverable Gaps, then every category and type is realized and sorted by name, as SingleFileTab.Analysis does. Each
node carries its label, the Details text, Count, CountText, CountWords and type tooltip the row shows, and its
accessible name; a category its icon (the RecordTreeGlyphs key and the glyph's code point); a record row its FormID and
editor ID. `--record` (repeatable; a 0x FormID or an editor ID, else bare hex digits) adds the record's header (title,
kind line), its rows after PanelRowRules.MoveHeaderFacts in PropertySectionLayout's sections (each row with its columns,
link targets, code, swatch and sub-rows) and its buttons: View Worldspace, View in World (the placement index), View
NPC and the Quest or Fields mode exactly as the app decides them. Not stated: View in Layouts (`"not computed"`: its
rule reads the Layouts tab's state) and Go to Offset. ⚠ One file only: no load order is merged, and the Saves category
(the app's, from My Games) is not read (`"saves": "not read"`). The words are the UI culture's (the app's come from its
language setting through `EsmBrowserTreeBuilder.DisplayCatalog`, which the CLI leaves unset). `--rows N` keeps at most N
record rows under each type and counts the rest (`rowsOmitted`); `-o` writes a new file only.

## Notes that followed `esm reports` in the command list

```text
                                  #   (includes persistent_objects.csv, non_persistent_objects.csv
                                  #    with InstanceEditorID columns, plus per-type reports)
```

## Notes that followed `classic text` in the command list

```text
#   -s/--source template|inf|text|books|quests|all, -f/--filter <substr>, -l/--limit N
#   Arena: TEMPLATE.DAT strings + .INF on-screen text, riddles and door keys.
#   A single file is read BY NAME (`a3b6e358e`): TEMPLATE.DAT or CITYTXT (Arena's city greetings, same grammar),
#     *.INF, TEXT.RSC, BOKnnnnn.TXT, *.QRC or *.QBN in any case, and an Oblivion PSP GR.ARC, *.sdb or String.db
#     (below); a Redguard RTX is found by its RNAV trailer under
#     ANY name (ENGDEMO.RTX). Any other name exits 1 with that list and is never read as a TEMPLATE.DAT (before, a
#     .jar printed its compressed bytes under that heading, exit 0); a renamed TEMPLATE.DAT is refused too. A file
#     that IS an install (a J2ME JAR, ClassicGameLocator.DetectFromArchive) takes its unpacked directory's route:
#     "does not read <Game> yet", exit 1, for Stormhold, Dawnstar and Oblivion mobile; an archive of Arena,
#     Daggerfall, Redguard, Fallout or Fallout 2 is told to pass the directory. An Oblivion PSP UMD image
#     (.iso, .chd) is read as its install (below); no other disc image has a route. A Redguard install directory reads
#     its ENGLISH.RTX again (`a3b6e358e`): since bd387aa39 the empty loose root was joined as "\ENGLISH.RTX", which
#     Windows takes as the drive root, so the directory printed 0 entries with exit 0 (Read: the old exe was not
#     run on a Redguard directory). It reads the database its SYSTEM.INI names (ENGLISH.RTX when none), as the
#     records do: the 1998 demo's game folder, an install since it is detected, prints its ENGDEMO.RTX (redguard.md).
#   Oblivion PSP (`a46740f7d`; oblivion-psp.md, the string databases): an install tree, its UMD image (.iso, .chd),
#     its GR.ARC, a loose .sdb or a loose String.db. A header (the member read, its keys and heap strings, the keys
#     named, and the names' scope: "names from the pack and EBOOT.BIN" for an install, "names from the pack only:
#     this input has no boot file" for a GR.ARC by itself), one line per other string member with its status, then
#     one line per key in table order, "KEY name: text" or "KEY: text", the text escaped to one line. A loose .sdb or
#     String.db prints no names. -s all or text prints the strings of a tree or an image, any other source nothing
#     and "0 entries shown."; -f matches the key's hex digits, the name or the stored text. A pack with no string
#     member says so (exit 0); a pack none of whose string members reads prints their statuses and exits 1. A file
#     of another game under those names keeps the refusal by name: a GR.ARC that is no pack, and a .sdb or String.db
#     that does not open with the version word 2 (Fallout: Brotherhood of Steel's .SDB files open with 1499). A run
#     on a tree or an image reads the whole pack and the boot file once for the names, a run on a GR.ARC the whole
#     pack (13 to 216 MB a pack); a loose .sdb or String.db reads only itself.
#   Fallout 1 and 2 (F12-TEXT; fallout-classic.md, "Notes on Fallout 1 and 2 text"): an install directory or its
#     DATA folder prints every message file of a folder under TEXT\ENGLISH, the winning copy through the install's
#     mount, in path order: the file's path, "entries: N; from <layer>", then each entry's label (its number, a
#     repeated number's later copies "113 (2nd)", a speech field beside it: "101, speech tw_101") and its text.
#     -s all or text prints them, any other source nothing; -f matches a file's path (then every entry of it
#     prints) or an entry's label, speech field or text; -l counts entries. A single .MSG is not read by name.
#     Before, the default arm refused both games ("does not read Fallout2 yet", exit 1).
```

## Notes that followed `classic map` in the command list

```text
# stats/list/show also accept a classic INSTALL DIRECTORY (those games have no single plugin
#   file). Arena synthesizes ATPL (TEMPLATE.DAT strings), AINF (.INF level definitions),
#   ALOC (CITYDATA world-map locations) and APRV (provinces) — 1,186 records on a retail install.
```

The record panel shows a classic install's synthesized records through views of ours (CLASSIC-RECORD-VIEWS:
ClassicRecordViews, reached through RecordDetailPresenter.TryBuildForRecord, the GUI's record panel only; `show`, `list`
and `stats` are unchanged). Arena, Daggerfall, (since BS-RECORD-VIEWS) Battlespire and Fallout Tactics records take
labeled rows per type (Daggerfall's rules: daggerfall.md; Battlespire's views and links: battlespire.md, "Record views
and links"; Tactics' missions, triggers and templates, with their links: fallout-tactics.md, "Records: templates,
property types and triggers"; a Tactics type its views do not know takes the fields list). Redguard, Fallout 1 and 2,
Brotherhood of Steel and Van Buren take the fields list, for any record
no view the presenter asks earlier builds: each stored field a row under its name in spaced words ("SecondDescriptionId"
is "Second Description Id"), a uint written as a form ID ("0x00000960"), and a NUMBERED RUN, two or more fields whose
names differ only in one run of digits (Line000 to Line4673, or Item000Id and Item001Id), one list in number order where
its first field stands, which the panel draws collapsed and caps at 1,000 items with a footer; a number alone (Unknown1)
stays a row. Measured 2026-11-30 on Steam's and the 1997 CD's TXT.BSA (the same counts; the package's
measure_battlespire_text_rows.py): a row per field would draw MEMLOG.TXT 4,676 rows, MG2_SPC.TXT 2,323 and MG0_GEN.TXT
2,123 (10 entries over 100); folded, no text record draws more than 6. Every view keeps the form ID, editor ID and
signature once each for the Advanced area, never an offset or byte order (a synthesized record has neither). The Travels
games and every plugin game keep the reflection route.

Arena's views (ArenaRecordViews): a province (APRV) lists its named locations as links to their ALOC records, found by
form ID (an ALOC's index is province << 8 | slot, its province's APRV id Compose(0x04, province + 1)), never by name; a
location links its province the same way and names it without a link when the load holds no APRV. Kinds show as the
record's stored enum name in words ("City State"); ACD.EXE's own words for them were not read. A.EXE's item and creature
tables are not records (owner question Q13). TEMPLATE.DAT's % codes, measured 2026-11-30 on the CD's and Steam's
TEMPLATE.DAT (byte-identical: 395,981 bytes, 811 key lines; the package's measure_template_codes.py): 3,475 '%' signs,
every one followed by an ASCII letter, every letter run ending at a character that is no letter (a space, ',', '.', an
apostrophe, a line end, '?', '&', '!', ':' or a digit); a digit follows on three codes only, %cn2, %g2 and %g3. So the
ATPL view lists a code as '%', its letters, then its digits (ArenaRecordViews.TemplateCodes), each once in first-use
order, and a '%' with no letter after it is no code. The view reads the values ArenaTemplateDat.ParseText keeps, which
drop the text after an entry's last '&': there 512 entries carry a code (73 distinct; %cn2 66 times, %g2 32, %g3 20),
while the raw text has 515 (#1359, #1386 and #1387 hold codes only in the dropped text) and %g3 21 times. Each code is
listed with what it stands for, matched as ACD.EXE v1.07's expander matches it (ArenaTemplateCodes; arena.md,
"TEMPLATE.DAT % codes"). The v1.04 floppy's TEMPLATE.DAT equals the CD's (ArenaInstallerRetailTests).

`stats`, `list` and `show` resolve their input once, through CliHelpers.ResolveAnalysisInput(path, out analysisPath,
cancellationToken), and analyze analysisPath; the heading names the selected input by its last path component
(CliHelpers.InputLabel; Read: StatsCommand.RunStatsAsync, ListCommand.RunListAsync, ShowCommand.RunShowAsync). A
file, or a folder a game profile claims exactly (FileTypeDetector.Detect), is read as given. Since `7da61ac2a` any
other existing folder is planned by ExploreSourcePlanner.Create, Explore's planner, and only a ClassicGameData plan
replaces the input: the Steam Arena folder's immediate ARENA child (arena.md, the Steam install folder entry). A
folder with plugins at it or in its Data folder (one or several), or any other unsupported existing folder, is
refused with exit 1 and the localized error "Error: Unsupported analysis directory: <path>"
(Cli_Common_UnsupportedAnalysisDirectory; English text shown). A missing path retains exit 1 and
"Error: File not found: <path>" (Cli_Common_FileNotFound). Neither refusal creates output
(CliHelpersAnalysisInputTests). The resolution now runs inside each command's error boundary, and the token
reaches the planner (checked at entry and while it lists the folder's files): a cancel there exits 1 in `stats` and
`list` and 130 in `show`, their existing policies (CanceledWrapperDiscoveryUsesTheCommandsExistingExitPolicy); the
file and exact-root checks take no token. Measured by the integrator on the Steam install
(docs/complexity/arena-cli-root-parity-review-20261113.json): the outer folder and ARENA both give 1,186 records, one
START from `list -t AINF -f START -l 1` and `show START` AINF 0x01C6D725, the output identical but for the heading;
exit 0, empty stderr.

Since `28c207c3d` `diff` resolves each of its two sides on its own through the same
CliHelpers.ResolveAnalysisInput (DiffCommand.RunDiffAsync), so a side may be a plugin, a dump, a game's program, an
install folder or a disc image, and a folder may face a file; each heading names its side by CliHelpers.InputLabel, and
two equal labels (two builds' GR.ARC) each gain the name of the nearest folder above them where the two paths differ. A
side the resolver refuses prints its sentence ("File not found", "Unsupported analysis directory") and `diff` exits 1
before anything is analyzed; a malformed `--formid` is parsed after both sides and prints "Error: <message>" with exit
1. Before, `diff` refused every folder with "File not found". What is compared is unchanged (records by FormID;
EditorID, FULL name and type). Some classic record sources number a type by its POSITION (an archive listing or a file
order), not by an identity the game keeps: Daggerfall's DVID, DMUS, DBLK and DMSH, Battlespire's BLVL, BMSH, BTXT and
BIMG, and Brotherhood of Steel's BOSD (each source's PositionNumberedTypes, read by game through ClassicPositionalIds).
Across two builds those pair by position: one entry added moves every later id, and the later records read Changed.
`diff` then prints one line before the summary,
"<types> records are numbered by their position in the archive: across builds they pair by position, not by identity."
(Cli_DiffCommand_PositionalIds, the union of both sides' types), unless both sides are the same loaded source (the same
FilePath); the exit code is unchanged and the records are not re-paired. Every other classic type (Arena, Redguard,
Fallout 1 and 2, Tactics, the Travels titles, Shadowkey, Oblivion mobile, Oblivion PSP) is keyed by a number, name or
key the game keeps, except an OPCV or OPQU record of a name stored with several contents, which pairs by its position
in the pack (oblivion-psp.md). Measured before this change by the Mobile session on the two GR.ARC files of the Oblivion PSP
prototypes 2007-2-1 and 2007-4-27 with `-t OPST` (`290982c06`'s message): 1,250 identical, 10 only in the first, 408
only in the second, 236 changed. Tests: DiffCommandFolderTests (default suite) and DiffCommandOblivionPspRetailTests
(RUN_BUCKET_B). No run of the folder pair is recorded here.

Since `7abd1b072` `stats`, `list` and `show` also take a game's program (FalloutNV.exe, default.xex,
Morrowind.xbe, EBOOT.BIN, FALL.EXE, A.EXE ...) or its install folder. The program is recognized by its first bytes (MZ,
XBEH, XEX2, SCE\0, \x7FELF, the Symbian UID 79 00 00 10), never by its name; the game is then confirmed by its master
(the plugin header) or its classic install markers. The table of program and data paths is `GameLayouts`
(Core/Games/Sources): 58 rows (25 plugin games, 33 classic), each naming the build or install it was read from; Fallout
76's and Starfield's rows are inferred (neither game is installed). A folder is looked at only at itself, its Data and
the table's declared paths (`Data Files`, `DF\DAGGER`, `PS3_GAME\USRDIR\DATA`,
`OblivionRemastered\Content\Dev\ObvData\Data`, the classic wrappers); nothing below is searched. For a game's program,
or a plugin game's install folder, the first output line names what was found
("Fallout: New Vegas (PC), install at <folder>"); a classic install folder or wrapper is read with no such line. The
platform is named only when the game's program sits beside its data. A program its data does not confirm is an error,
exit 1: "Error: No game data was found beside notes.exe." for a program the table does not know (measured on the
Bethesda session's build 17 with notes.exe, FalloutTacticsLauncher.exe, Rgfx.exe and F3.exe; since then F3.exe has its
own row, and Rgfx.exe, the 1998 Redguard demo's program at its build's root, resolves as a renamed program through
its build folder, which the row `Game\Common_Files\REDGUARD.EXE` places: redguard.md), and the same sentence with
what was looked for, "(looked for Data\FalloutNV.esm)", for one it knows (the package's resource text, not run).
Measured there too: FalloutNV.exe, default.xex, the Morrowind Xbox build folder and FALL.EXE each print the found line
first ("Fallout: New Vegas (PC), install at <folder>") and exit 0, and FALL.EXE lists 29,199 records
(TestOutput/evidence-20261116/17-open-resolver-cli/check-after.txt; the opt-in resolver class passed 49 of 49). A folder
holding one game's master and its DLCs loads that master (the refusal of a folder with plugins above no longer applies
to it); plugins without a master, and two games' masters, stay an error. Explore uses the same resolver: a game's
program opens as its game (the data folder with the game's master selected, or the classic install); a program its data
does not confirm opens nothing (since `005a27486` the source that was open stays and Explore shows the resolution's
sentence, below; before, its archive open failed with "Invalid BSA magic ..."; since `7873c3e87` an archive
open of such a program, as `archive list` makes one, says
"'<program>' does not open as any archive or disc image this app reads.": archives-and-disc-images.md). A disc image of
a plugin game opens as an archive (its readers need an installed folder); a classic game's image its readers refuse is
an archive with no record source; an Explore opening mounts a disc image four times, one more than before (read from the
code; the time on a large image is not measured). Nobody has looked at it in the app.

Since `7873c3e87` `assets list`, `assets export`, `dialogue audio` and `dialogue audio-catalog` say the same
as `stats` for a program no game data confirms: "Error: No game data was found beside <program> (looked for <path>)." on
stdout, where `stats` prints it, by the same helper, and exit 1 as `stats` does (before, each opened the program as an
archive and printed the BSA reader's refusal on stderr, and `dialogue audio-catalog` let it escape to the runtime's
handler). A program placed at its install opens as before; their other failures stay on stderr. Tested by
ProgramWithoutGameCommandTests (default suite). Measured without a window
(TestOutput/evidence-20261116/21-open-words-cli, out-before23 on build 23 against out-b26) with a
program named FalloutNV.exe alone in a folder: before, `assets list` and `dialogue audio` printed the BSA reader's
"Invalid BSA magic" line (got 'MZ' and two more bytes) on stderr and `dialogue audio-catalog`
"Unhandled exception: System.IO.InvalidDataException: Invalid BSA magic ..." with its stack, each exit 1; after, each
printed "Error: No game data was found beside FalloutNV.exe (looked for Data\FalloutNV.esm)." on stdout and nothing on
stderr, exit 1. `assets list` on the installed New Vegas's FalloutNV.exe printed the same listing of its Data folder in
both, exit 0. `assets export` was not run (read from the code and its test). Built and tested in the Bethesda session's
commit build 26 with the package: 0 errors and no diagnostic on a touched line of the package, the
opt-in open-ima and open-resolver groups with 0 failed, and
the default suite with 0 failed
(build-26.log, touched-26.txt, tests-26-summary.txt). Nobody has looked
at it in the app window.

Since `6f5e16dca` a .ima floppy image is such a disc image: Disk 1 of the Arena v1.04 floppies resolves as Arena
on the PC, whose records are read from an installed folder, and opens as the installer's archive
(archives-and-disc-images.md); `stats` on an image is unchanged (exit 1). Nobody has looked at it in the app.

Explore opens through the same planner as the command line (`005a27486`): Open file, Open folder, a file or
folder dropped on Explore, `--file` and `--asset-source`, Open archive, a double-click on a container in the asset tree,
Back and Reload all go through ExploreSourcePlanner.Create. What the opening found shows above the source path, in the
record summary line: the found line ("{0} ({1}), install at {2}", for example
"Fallout: New Vegas (PC), install at <folder>") where the planner placed a game, else the primary's file name as before.
An opening that places no game shows the resolution's one sentence in the status bar instead, for example
"No game data was found beside {0}.",
"This disc image holds {0}, whose records are read from an installed folder; its files are shown in Assets.",
"This folder holds {0}. Open one game's folder to load its records." or
"No game was found here; its files are shown in Assets."; a placed source shows no status. A program whose game the data
does not confirm opens nothing: the source that was open stays, and the sentence says what was looked for. A drop takes
the first item only and is refused while an opening or a record load runs, as the Open button is; an item with no path
on disk (a file inside a zip folder, a library item) says "Only a file or folder on disk can be opened by dropping it."
Windows refuses a drop from Explorer into a window that runs elevated (Windows' rule, not tried here). Containers in a
folder's tree and Back: archives-and-disc-images.md. Built and tested in the Bethesda session's commit build
23 with the package: 0 errors and no diagnostic on a touched line, the opt-in AssetBrowse namespace with 0
failed, and the default suite with three failures in timing tests outside this package that pass when run alone; the
trial build's suite had none (build-23.log, touched-23.txt,
tests-23-summary.txt). Nobody has looked at it in the app window; a person has done neither a double-click
on a container nor a drop (UI Automation cannot do either).

`stats` on a Morrowind plugin (`b2ae0291c`, corrected by `7f30537b1`): Tes3RecordCategories (our
grouping; Morrowind.exe has no record categories) places the generic SSCR records under "Quests & Dialogue" and PGRD
under "World", each right after the last line of its heading, and skips a table type that a typed line already printed
(DIAL, INFO); CELL and LAND never reach the generic records of a TES3 load. The table is chosen from the loaded
collection (ClassicRecordCategories.RowsFor(RecordCollection), the one place the record tree reads too): a TES3-framed
load (IsTes3) takes it whatever its game says. `b2ae0291c` chose it by game, and a real Morrowind plugin then loaded
with an Unknown game (the file analyzer set the game from a TES4 header only; since `1bf0d2526` it loads as Morrowind),
so on Morrowind.esm build 28's program printed
DIAL 2,358 and INFO 23,693 under "Quests & Dialogue" and again under "Other", PGRD 1,194 under "Other" and no SSCR line
(TestOutput/matrix-plan-20261116/BROWSER-TREES-MW/measure/stats-morrowind-b28.txt). Since `7f30537b1`,
measured on the committed build:
`stats` on Morrowind.esm with that build's program prints DIAL 2,358 and INFO 23,693 once each, under
"Quests & Dialogue", and PGRD 1,194 under "World"
(TestOutput/matrix-plan-20261116/BROWSER-TREES-MW/measure/stats-morrowind-b32.txt).
Morrowind.esm holds no SSCR; Tribunal.esm holds 3 (TribunalMain, MarkTRStartScript, TribFabAttackCheck;
TestOutput/matrix-plan-20261116/BROWSER-TREES-MW/measure/list-sscr-Tribunal.txt). "World" still opens twice on a load
with map markers (the Markers line prints after "Graphics & Audio", for every game). Tested through the real loader:
StatsCommandMorrowindTests (a TES3 plugin the test writes, default suite) and Tes3RecordCategoriesRetailTests
(Morrowind.esm, RUN_BUCKET_B: DIAL 2,358, INFO 23,693, PGRD 1,194); Daggerfall's output is pinned unchanged by
StatsCommandClassicCategoryTests. The record tree's side: records-actors-dialogue.md.

## `stats --json` and `dmp coverage -f json`: the Overview and Coverage tables (2026-12-14, CARVER-CLI-2)

`stats <file> --json [-o <new>]` writes the Overview's record breakdown as the app shows it, for a plugin, a dump or
a classic install: `overview.totals` (the line above the cards: parsed, reconstructed or synthesized),
`overview.cards` (each card with its rows that count more than 0, as the Overview draws them) and `overview.unparsed`
(the card of unparsed types and its title, or null), then the text table's rows (`stats`) and the totals. Both read
`Core/EsmView/RecordBreakdown.cs`, which the app's `ResultsFormatter` and `PipelinePhaseHelper` now call. `-o` needs
`--json` and names a new file.

`dmp coverage <dump> -f json [-o <file>] [--pdb <globals>]` writes the Coverage tab's tables from
`Core/Coverage/CoverageTables.cs` (the app's `ResultsFormatter` calls the same): `summary` and `classification` as
`columns` plus `rows`, then every gap with its `index`, `fileOffset`, `fileOffsetText`, `size`, `classification` (the
tab's name), `recoverable` and `evidence` (the dump analyzed as the app analyzes it: candidates discovered, never
promoted) and its `context` where it has one; `pdbGlobals` counts with `--pdb`. `-o` replaces a file, as the text
report does. DmpCoverageJsonTests and StatsJsonCommandTests (default suite).

## Notes that followed `dmp to-esm` in the command list

```text
dmp to-esm <file> -o <out>      # Rebuild a loadable ESM plugin from a dump. Output is ESM-FLAGGED
                                #   (TES4 flags 0x00000001) — name it .esm, never .esp. The old
                                #   'to-esp' alias was removed 2026-08-30: it created an ESM anyway.
                                #   Planner-only since 2026-08-11: the legacy emission path and its
                                #   --planner-types opt-in are gone. Every decision is settled by
                                #   EsmPlanner before PlanWriter/PlanCellSectionBuilder emit a byte.
```

## Notes that followed `version-track inventory` in the command list

```text
                                                          #   (defaults: Sample/Full_360_Builds, Sample/MemoryDumps)
```

Target: docs/formats/reference/commands-general.md
Apply after qualification. Append this section; no CLAUDE.md or stable README change.

## Repacker exit codes

`repack <source> <output>` returns `0` for successful conversion and `1` when source validation rejects the input or a conversion phase fails. `--help` returns `0`. Paths containing square brackets are displayed literally, including in failure messages. Disabling all six selectable phases still runs the normal INI conversion; service cancellation and partial-output handling are unchanged; an unsuccessful service result now returns `1`.

## Fallout 3 and New Vegas saves: the load order (2026-12-16)

The plugin block behind the picture is a form version byte, a uint32 size, a count byte and the names, so it can reach
about 66,000 bytes. `SaveFileParser` accepts that much; it once stopped at 1,000 bytes, about 38 plugins, and called
such a save corrupted (19 of the 25 PC New Vegas saves on this machine: 38 to 85 plugins, 1,058 to 2,230 bytes).

## New Vegas saves: form lists, leveled lists and challenges (2026-12-16)

A changed form list (type 37) is a uint32 count and the record IDs the game added, a changed challenge (type 50) the
uint32 amount counted so far and a uint32 state: 1 unlocked, 2 completed, 4 a recurring one completed before. From
`BGSListForm::SaveGame`, `TESChallenge::SaveGame` and `TESChallengeManager::UpdateChallenge` of the MemDebug program;
551 lists and 1,452 challenges in 25 PC saves use exactly these bytes. A changed leveled list (types 38 to 40) is a
variable-size count and, for each record the game added, its ID, uint16 level, uint16 count and a float with the
item's health as a share of the whole (`TESLeveledList::SaveGame`; 39 lists in the same saves).

## Skyrim and Fallout 4 save headers: `save decode`, `save report` and Explore's Saves group (2026-12-09, PLUGIN-SAVES)

`PluginSaveHeaderFields` reads the header and plugin lists of a `TESV_SAVEGAME` save (original Skyrim writes version
9, Special Edition version 12) and an `FO4_SAVEGAME` save (version 15); `ClassicSaveDetails.TryRead` routes both by
signature, so `save decode`, `save report` and the Records tree's Saves group show them with the classic saves' fields.
Little-endian; a string is a uint16 length and Windows-1252 bytes. Measured on 218 saves on this machine (15 original,
146 in Special Edition's folder: 112 version 12, 34 version 9 carried over; 57 Fallout 4): every header ends at its
declared size, every LZ4 body ends at the file's last byte and decodes to exactly its declared length, and every
plugin block ends at its declared size.

- Header: version, save number, name, level, location, played time (text), race EditorID, uint16 sex, two floats of
  experience, a FILETIME, screenshot width and height; Skyrim version 12 adds a uint16 compression type (only 2, LZ4,
  was seen: another type is named "(not read)" and the plugin lists are not read).
- The screenshot follows the header: RGB on version 9, RGBA on version 12 and on Fallout 4.
- Then the form version (74 on version 9, 78 on version 12, 68 on Fallout 4, which adds its game version string), a
  uint32 plugin-info size, a uint8 count of plugins and, when the size leaves room, a uint16 count of light plugins
  (shown as FE 000 onward). On version 12 these sit inside the body: uint32 uncompressed and compressed lengths and
  one raw LZ4 BLOCK, not a frame (`Lz4BlockDecoder.DecodeBlock`).
- The played-time text matches the hours and minutes in the game's own file names (`008.12.35` beside `_000812_`).
  Fallout 4 stores it in a doubled form, `0d.6h.24m.0 days.6 hours.24 minutes`, on all 57 saves; it is shown as stored.
- The FILETIME is UTC: on all 218 saves it lies within 52 seconds of the file's modification time taken as UTC (it
  also equals the clock time in the file name). It is shown as stored, labeled "UTC", not converted.
- The Saves group lists the plugin game's saves only in Explore, from `My Games\<folder>\Saves`, the folder that the
  opened master's install names: SkyrimSE.exe "Skyrim Special Edition", TESV.exe "Skyrim", Fallout4.exe "Fallout4"
  (Steam names; other stores' folders were not measured). Co-saves (.skse, .f4se) are not listed.
  Oblivion's saves are read by the two commands (section "Oblivion and Oblivion Remastered saves"), not listed here.

## Oblivion and Oblivion Remastered saves: `save decode` and `save report` (2026-12-16)

`OblivionSaveFile` and `OblivionSaveContents` (Core/Formats/SaveGame/Oblivion) read the original game's `.ess` and the
remaster's `.sav`. `save report` writes save_fields.csv, save_summary.txt, character.csv (race, birthsign, class, hair,
eyes, the 130 face coefficients), actor_values.csv, skills.csv, attribute_uses.csv, inventory.csv (one row a stack),
active_effects.csv, known_effects.csv, spells.csv, factions.csv, topics.csv, quests.csv, quest_log.csv (each journal
entry with its date), gameplay_stats.csv, made_items.csv, deaths.csv, global_variables.csv, visited_worldspaces.csv,
changed_forms.csv and screenshot.png; from the remaster also look.csv (face sliders by name, head parts, hair colors).
`--esm <Oblivion.esm>` names the records and adds journal.txt.

Measured on the 61 remaster saves of this machine: every player and picture is read whole. Of 5,455,202 changed
records, all 127,987 quests, people and creatures and all 4,770,654 placed references (REFR, ACHR, ACRE) end on their
last byte. changed_forms.csv says in Flight whether a placed object is an arrow in flight, an arrow that has hit or a
spell, and in ShotOrCastBy who sent it; the spells of these saves hold their place only, what a cast spell adds follows
the remaster's program and invented test saves. FEFFFFFF is no person: it holds two states of the player. The data of
other record types (cells, topics, items) is not read, only listed with type and flags. NO SAVE OF THE ORIGINAL GAME
was on hand: its picture and its older version follow the remaster's program and invented test saves.

- The remaster's file is an Unreal GVAS file. Property `AltarSaveData` holds compressed chunks (tag 9E2A83C1, 131,072
  bytes each, method 2) of Oodle Kraken, unpacked by `KrakenDecoder` (Core/Formats/Oodle), which was written from the
  game's own program. Inside is a second GVAS file: `OblivionData` is the original format (version 0.127, no
  picture), `SaveGameDetails` holds a JPEG picture, `SerializedAltarSaveDataArray` the remaster's own parts.
- Words the player typed (the name, the class, names of potions) are keys in the remaster's records; part
  `UserInputTextSaveData` has the words. Keys that begin with LOC_ belong to the game's own texts.
- `TES4SAVEGAME`, version, header, plugin names, then the offset of the ID list at the end of the file. A record ID in
  the save is a place in that list, or itself when it begins with FF (made in play). The place behind flag bit 23 is
  the exception: with flag bit 11 set it is the record's ID. The same bit announces a physics block
  that the game skips.
- Nothing marks the fields of a record: one unknown kind of extra data or level of the AI process hides all behind it.
- A creature's record names its rider only when its base record is a horse, which the save does not say: the reader
  tries the second reading when the first does not end on the last byte.
- The damage to health, magicka and fatigue stands behind the table of 72 values; the table's own three are unused.
- Quest flag 1 is running, 2 completed. The number of a journal entry counts through the whole quest, not within its
  stage as in Skyrim; its date is the day of the year (from 1) and the year.
- Both clocks in the save are the PC's local time, unlike the UTC time of the later games.

## Skyrim and Fallout 4 save contents: `save decode` and `save report` (2026-12-15)

`PluginSaveContents` (Core/Formats/SaveGame/Plugin) reads what follows the plugin lists. `save report <file> -o
<folder>` writes character.csv (name, race, skills, the whole face), actor_values.csv (health, resistances and the
others: base, permanent and temporary change, damage), skills.csv (level and experience; Skyrim only), perks.csv,
inventory.csv (one row for each stack, with its given name, health, charge, enchantment, owner, mods and what a potion
or enchantment made in play does), made_items.csv, favorites.csv, quests.csv, quest_aliases.csv, gameplay_stats.csv,
global_variables.csv, visited_worldspaces.csv, changed_forms.csv and screenshot.png beside the two header files;
`--esm <plugin>` names the records of that one plugin, the others keep their IDs, and adds journal.txt: that plugin's
quests with their journal text and shown objectives, names and numbers filled in. `save decode` adds the player's place
and the number of changed records of each type. Explore shows the header fields only.

The layouts come from the games' own writers (Skyrim's symbol build TESV.exe with TESV.map, Fallout 4's
Fallout4Beta.exe with its .pdb) and were checked on saves.

- Table after the plugin lists: 25 uint32. Offsets of the record ID array, of a closing table, of global blocks one
  and two, of the changed records and of global blocks three; the counts of the three groups and of the changed
  records; fifteen zeros. Offsets count from the start of the file; in a version 12 save they count as if the LZ4 body
  stood there decompressed, without its two length words. Skyrim's third group holds one block more than its count.
- Changed record: a 3-byte record ID (high byte first; the top two bits say array index, plugin 0 or created), uint32
  flags, a type byte (low six bits the type of `cSaveGameFormTypes`, top two the size of the lengths: 1, 2 or 4
  bytes), a version byte, the stored and the uncompressed length (0: stored plain, otherwise zlib).
- Variable-size count: the low two bits of the first byte choose 1, 2 or 4 bytes; the value is the rest, shifted.
- Global block 0 is the statistics, 1 the player's place, 3 the global variables.
- The player is NPC_ 7 and the reference 14 (hex). Fallout 4 writes one version byte before the physics state and one
  before the animation state, which Skyrim does not.
- Skyrim's item count is a change against what the plugins give the owner, so it can be negative. Fallout 4 lists the
  stacks themselves; an item is worn when its flags hold any of the low three bits.
- Skyrim's skills in the NPC_ record are the starting values, not the levels reached in play: labeled "Base skills".
- The player's values stand in the reference 14 behind parts that are not read, each found by its own mark
  (`PluginPlayerValues`). Actor values: four groups of a uint32 3 and three floats (the changes of the values 24, 25, 26
  and 37: health, magicka or action points, stamina, voice points or rads; permanent, temporary, damage), then a list of
  values with their bases and a list of values with their three changes. Skyrim names a value by a number (uint32,
  above 127 stored negative), Fallout 4 by a record ID, which is 2BC plus the number for the game's own. Skyrim's
  skills: the header's two experience numbers, a uint32 18, then for each skill the level its progress was last counted
  at, the experience, what the next level takes, and how often it was made legendary; the level the game shows is the
  actor value. Perks: a list of record IDs with a rank byte, directly followed by a list that repeats some of them.
- Quest (type 8, the same in both games, from `TESQuest::SaveGame`), in this order: flag 1 the form's flags (6 bytes),
  2 the quest's flags (uint16), 4 the script delay (float), 80000000 the stages (uint16 index, done byte), 20000000 the
  objectives (uint32 index, uint32 state), 10000000 the aliases (a byte; uint32 count of references: ID, temporary
  byte, record ID, and four more record IDs when temporary and filled; uint32 count of locations: ID, record ID; then
  the story event that started the quest, if any), 8000000 the runs (the current one's number; each with the names and
  global variables its texts show, its journal stage and entry), 4000000 one byte. Stages, objectives and runs stand
  behind a variable-size count. A quest is running when its flag 1 is set and 80 is not; 2 is completed, 40 failed.
- The journal entry counts from 0 among the stage's log entries. `<Alias=Name>` in a text is the run's name for that
  alias, `<Global=Name>` its value; tags with a part behind a dot follow other rules and are left as they stand.
- Skyrim's global block 4 lists what was made in play: weapon enchantments, armor enchantments, potions, poisons, each
  a record ID, a uint32 use count and its effects (record ID, float magnitude, uint32 duration, uint32 area, float
  cost). Block 109 is the favorite magic, then 37 slots, or none while no magic is a favorite. Fallout 4's block 4 holds
  four empty lists.

Measured on the 218 saves of this machine: the records, faces, items, values, skills, perks, quests and picture sizes
equal those of a separate Python reading in all of them; in one save the player's items are not reached. Not read: the
active effects and packages after the items, the script data, and what follows an extra whose layout is unknown (Skyrim 1A, 6C, AE; Fallout 4 16, 1A, 6C, AE, BF): the reader stops there; `changed_forms.csv` names the extra
in UnreadExtra, and `save_fields.csv` says when the player's items were not reached.

## Morrowind saves: `save decode` and `save report` (2026-12-15)

`MorrowindSave` reads a TES3 file whose HEDR type is 32. A plugin stays a plugin. `save decode` lists the person (name,
race, sex, class, level, head and hair), health, fatigue, magicka, the attributes and the skills as "now / base", the
place, the carried items (count, health, charge, worn or not), the global variables and the plugins; `save report` adds
screenshot.png (128 by 128) and map.png, the world map as far as the player explored it (512 by 512). The records
themselves still open with the plugin commands and in Explore.

- TES3: GMDT six floats (health, its maximum, hour, day, month from 0, year), the cell in 64 bytes, the days passed, the
  name in 32 bytes; SCRS the picture, blue, green, red, unused.
- NPC_ `player` holds the look and the starting values. The reference `PlayerSaveGame` holds the place (DATA) and the
  values in play: ACDT pairs of now and base from byte 40 (health, fatigue, magicka) and from byte 80 (the eight
  attributes), CHRD the 27 skills the same way, in skill index order (24 Mercantile, 25 Speechcraft; `1d32445a1`).
  Measured on two saves: each base equals the NPC_ NPDT skill at its position, and the class and race give the
  starting values in that order, while the swapped order puts skill 24 below its start.
- NPCC `player...` holds the items: NPCO (count, ID), then XHLT and XCHG for it; each WIDX at the end gives the index of
  a worn one. PCDT ENAM is the grid. GLOB FLTV is a float for every type; a whole-number global that no script has set
  holds old memory there, as it does in the masters, and reads "not set" when no such number can be in it. FMAP is the map: MAPH its side, MAPD red, green, blue.

- DIAL XIDX is the stage of a journal dialogue, 0 for a topic; the INFO records behind it are its entries met so far. QUES
  lists all quest titles of the game; a started one names its journal entries in DATA, which ties it to its stage.
- PCDT DNAM are the known topics, FNAM the factions: rank from 0, reputation, flags (2 is expelled, after OpenMW's importer,
  not met here), ID. KLST: KNAM and CNAM, the kills by ID. JOUR: the journal, written by `save report` as journal.txt.

Measured on the two saves of this machine.

## Classic save pictures: `save report` (2026-12-17)

`save report` writes screenshot.png for every classic save that holds a picture, drawn as its game draws it: Arena's
SAVEGAME.nn screen (320 by 200, the save menu over the view, through the palette stored beside it), Daggerfall's and
Battlespire's IMAGE.RAW (80 by 50), Redguard's THMB thumbnail (256 by 192; the save's 640 by 480 SCRN screen is
written beside it as screen.png), and the Fallout 1 and 2 SAVE.DAT thumbnail (224 by 133; 223 by 132 in Fallout 2,
the part fallout2.exe draws). Daggerfall, Redguard and Fallout take the palette from the install the save sits in
(Redguard: the one WORLD.INI names for the save's world): without one, the save's fields gain a Reader row "Picture"
that says so, and no picture is written. The program reads behind each rule are in arena.md, daggerfall.md,
battlespire.md, redguard.md and fallout-classic.md. Checked against a separate Python reading of every such save on
this machine (ClassicSavePicturesRetailTests and RedguardSavePicturesRetailTests, opt-in) and by
FalloutScreenPaletteTests.

## New Vegas saves: the player's reference (2026-12-16)

`save report` writes actor_values.csv, inventory.csv, perks.csv, active_effects.csv, notes.csv, quest_log.csv and
objectives.csv for a New Vegas save beside the older files. `SavedPlayer` reads them from the changed record of
reference 14 (hex). The layout comes from the game's own writer (`PlayerCharacter::SaveGame` of the August 22, 2010
MemDebug executable and its .pdb). On 25 PC saves it ends on the record's last byte. Fallout 3's player has another
number of values and has not been measured: its record is left whole as `PLAYER_DATA`.

Of all 282,784 actor records in those saves, 282,742 are read to the last byte, and 13,490 of 13,500 in ten Xbox 360
saves. The others hold a package made during play (`PROCESS_STATE_TAIL`: 42 and 7 records). Three of the Xbox 360 saves
lost their list of record IDs with their damaged blocks: the player's record is not recognized there and ends early.
`HIGH_TAIL_BLOCK` is a block of known length, the state of the movement controller, which is not read further.

- Every value is followed by one pipe byte (7C). A count has the variable size of the other lists.
- After the initial data come 3 x 77 floats, in the order of `FormFieldWriter.ActorValueName`: the temporary, the
  permanent and the damage changes. One more float is the damage of the health, which the game keeps apart (number 16
  of the third table stays 0). The current value is the player's own plus all of them. Experience is permanent number
  24. These are the only fields in front of the part that every actor has.
- Behind that part: 2 bytes of `Character`, the animation when flag 10000000 is set, about 80 single values, then the
  lists. `PlayerMover` adds three floats, two uint32 and a float behind its actor's movement state.
- Lists, in this order: topics, notes, launcher ammunition (as an inventory), perceived actors, perks (record, rank),
  actions, casinos (ID, winnings, uint16 state), caravan cards, caravan deck, five caravan numbers, quest log (quest,
  stage number, place of the log entry in the stage), objectives (quest, objective number), active effects, then three
  fight values, companion perks, three bytes (Hardcore, always Hardcore, can wait), eight hotkey ammunition IDs and
  four lists of references that wait for the next frame: to enable, to disable, to delete, to fade out.
- An inventory count is a change against what the plugins give the player, so it can be negative.

The same work corrected what other actors share, each of which left the rest of their record unread or misread:

- The current package holds its own definition only when the game made it during play (record ID FF......), behind a
  type byte. All others have one byte for the kind of progress: 2 escort, 12 sandbox, 13 patrol, 14 guard, 16 use
  weapon (nothing follows), FF none. `ActorPackageDecoder` reads them; the reader used to expect both bytes and so
  stopped at every package. A package made during play still ends the reading (`PROCESS_STATE_TAIL`).
- The lists of changed values (permanent, override, temporary, damage) have a count of variable size, not a byte.
- Flag 00080000 is the list of changed dispositions (the other actor, the change), not packages.
- A detection entry and a detection event hold ONE float of time (`CombatTimeStamp`), not the two of `CombatTimer`.
- The middle-high process holds a counted list of active effects (an entry states its own length) where one record was
  read, and a counted list of queued items (record, two uint32, six bytes) where a byte length was read.
- A conversation's answers are counted, not measured in bytes: two strings, two uint32, a byte and three records.
- The byte behind the movement state says which parts of the path follow: 1 the request, 2 the path that was found, 4
  or 8 how it is followed (`ActorPathDecoder`). The request's type adds its own fields; type 1 (cover) adds none.

Flags 04000000, 08000000, 20000000, 40000000 and 80000000 of an actor add nothing at the end of the record. They used
to take all bytes that were left, which made a misread record look complete.

## New Vegas saves: projectiles, explored cells and extra data (2026-12-16)

Read from the same writer functions. Of all other changed records, 478,034 of 478,040 in the 25 PC saves and all 16,135
in the ten Xbox 360 saves end on their last byte.

- Types 3 to 6 and 44 are what flies or lies armed when the game saves: PMIS, PGRE (a placed mine too), PBEA, PFLA and
  PCBE. `Projectile::SaveGame` writes its fields behind those of everything that moves, the AI process level included.
  The rotation it follows with is written as the platform keeps it in memory: a quaternion of 16 bytes on PC, 48 bytes
  on Xbox 360.
- CELL flag 80000000 is the explored part of the local map, in front of the cell's name: 32 bytes, one bit for each of
  256 squares. An exterior cell has one such block, an interior a counted list, each behind two signed bytes that place
  it. An exterior that was never unloaded states no coordinates and is told apart by the length alone.
- Flag 1 of every record is its own flags (uint32), in front of all other data. The reader used to take it as a mark
  without data, which moved the rest of the record by five bytes.
- A faction writes its relations before its flags.
- A script variable is a number and a double, or a record when the number's highest bit is set.
- Extra data of another class holds that class's fields: 1A a trespass package, 2B a teleport, 2E an actor from a
  leveled list (the changed parts of its own base record follow), 33 a magic target with its effects, 45 the times of
  friendly hits, 70 the progress of a package, 8B the trail of a swimming follower.
