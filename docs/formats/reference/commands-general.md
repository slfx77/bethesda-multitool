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
```

## Notes that followed `esm reports` in the command list

```text
                                  #   (includes persistent_objects.csv, non_persistent_objects.csv
                                  #    with InstanceEditorID columns, plus per-type reports)
```

## Notes that followed `classic text` in the command list

```text
#   -s/--source template|inf|text|books|quests|all, -f/--filter <substr>, -l/--limit N
#   Arena: TEMPLATE.DAT strings + .INF on-screen text, riddles and door keys.
```

## Notes that followed `classic map` in the command list

```text
# stats/list/show also accept a classic INSTALL DIRECTORY (those games have no single plugin
#   file). Arena synthesizes ATPL (TEMPLATE.DAT strings), AINF (.INF level definitions),
#   ALOC (CITYDATA world-map locations) and APRV (provinces) — 1,186 records on a retail install.
```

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
