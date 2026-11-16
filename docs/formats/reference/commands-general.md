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
#     *.INF, TEXT.RSC, BOKnnnnn.TXT, *.QRC or *.QBN in any case; a Redguard RTX is found by its RNAV trailer under
#     ANY name (ENGDEMO.RTX). Any other name exits 1 with that list and is never read as a TEMPLATE.DAT (before, a
#     .jar printed its compressed bytes under that heading, exit 0); a renamed TEMPLATE.DAT is refused too. A file
#     that IS an install (a J2ME JAR, ClassicGameLocator.DetectFromArchive) takes its unpacked directory's route:
#     "does not read <Game> yet", exit 1, for Stormhold, Dawnstar and Oblivion mobile; an archive of Arena,
#     Daggerfall or Redguard is told to pass the directory. No disc image route. A Redguard install directory reads
#     its ENGLISH.RTX again (`a3b6e358e`): since bd387aa39 the empty loose root was joined as "\ENGLISH.RTX", which
#     Windows takes as the drive root, so the directory printed 0 entries with exit 0 (Read: the old exe was not
#     run on a Redguard directory).
```

## Notes that followed `classic map` in the command list

```text
# stats/list/show also accept a classic INSTALL DIRECTORY (those games have no single plugin
#   file). Arena synthesizes ATPL (TEMPLATE.DAT strings), AINF (.INF level definitions),
#   ALOC (CITYDATA world-map locations) and APRV (provinces) — 1,186 records on a retail install.
```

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
