# Command-line reference

Generated from the help of BethesdaMultitool 4.0.0-alpha.2. Every command takes `--help` for its options.

On Windows the program opens its window unless it is given a command, or `--no-gui` for the default file carver. On Linux it is command line only.

```
BethesdaMultitool [<input>] [command] [options]
```

Without a command, the program carves files out of a memory dump (`.dmp`) or a DDX file or folder:

```
BethesdaMultitool dump.dmp -o output -t ddx xma nif
```

## Commands

| Command | Arguments | Description |
| --- | --- | --- |
| [`search`](#search) |  | Search any file for text or hex patterns |
| `stats` | `<file>` | Show record type statistics for any supported file |
| `list` | `<file>` | Browse parsed records from any supported file |
| `show` | `<file> <id>` | Inspect a specific record from any supported file |
| `refs` | `<input> <target>` | Find typed incoming/outgoing plugin references with field offsets and coverage limits |
| `diff` | `<fileA> <fileB>` | Compare records between two plugins, dumps, game programs, install folders or disc images |
| `convert-nif` | `<input>` | Convert NIF models from big-endian (console) to little-endian (PC), unpacking geometry |
| `convert-ddx` | `<input>` | Convert Xbox 360 DDX texture files to DDS format |
| [`esm`](#esm) | `<input>` | Analyze ESM/ESP plugin files |
| [`archive`](#archive) |  | Archive operations (BSA / BA2) — accepts .bsa or .ba2 |
| `bsa` |  | BSA archive operations (deprecated alias of 'archive') |
| `ba2` |  | BA2 archive operations (deprecated alias of 'archive') |
| [`btd`](#btd) |  | Bethesda Terrain Data (.btd) operations (Fallout 76 / Starfield) |
| [`dialogue`](#dialogue) |  | Dialogue parsing and diagnostics |
| [`assets`](#assets) |  | Browse and export folder or archive assets |
| [`papyrus (pex)`](#papyrus) |  | Inspect and extract Papyrus PEX scripts |
| [`world`](#world) |  | World map diagnostics |
| `repack` | `<source> <output>` | Convert an Xbox 360 Fallout: New Vegas installation to PC format. Every category runs unless one is named: naming categories (--bsa, --esm true, --bsa-files) runs only those, and naming one false (--music false) skips it. |
| `rtti` | `<input> <addresses>` | Resolve C++ class names from vtable addresses via MSVC RTTI |
| [`runtime`](#runtime) |  | Capture actual game behavior through a local runtime bridge |
| [`save`](#save) |  | Inspect classic and Travels game saves and Oblivion, Oblivion Remastered, Fallout 3, New Vegas, Skyrim, Fallout 4 and Starfield saves |
| [`dmp`](#dmp) |  | Minidump analysis, diagnostics, and memory inspection |
| [`render`](#render) | `<path>` | Render NIF models to PNG sprites |
| `generate-actor-thumbnails` | `<game-install>` | Generate actor thumbnails from a game installation. Redguard uses authored actor rest meshes. Daggerfall, Fallout and Fallout 2 use original creature sprites. |
| `capture-shadowkey-native` | `<pack>` | Capture one real Shadowkey pack slot as a new 512x512 native PNG and provenance receipt (Windows GUI build only). |
| [`sprite`](#sprite) |  | Render or inspect classic-game 2D sprites/images (PNG output) |
| [`classic`](#classic) |  | Read classic (pre-Morrowind) game data |
| [`audio`](#audio) |  | Decode classic-game audio to standard formats |
| [`lip`](#lip) |  | Inspect supported Fallout 3/New Vegas and original Skyrim facial samples |
| [`tri`](#tri) |  | Inspect documented FaceGen FRTRI003 geometry and both morph families |
| [`egm`](#egm) |  | Inspect original FaceGen FREGM002 basis data |
| [`video`](#video) |  | Decode classic-game animations (FLIC, Daggerfall VID, Bink, Smacker, Interplay MVE, MPEG-2, AVI) and Bink 2 and MP4 movies |
| [`export`](#export) |  | Export NIF models, NPCs, and creatures to GLB/glTF, and scripts to files |
| [`mesh`](#mesh) |  | Inspect and convert models through the shared model workflow |
| [`scene`](#scene) |  | Inspect and convert 3D scenes (placed meshes) through the shared model workflow |
| `analyze` | `<input>` | Analyze memory dump structure and extract metadata |
| [`report`](#report) |  | Validate report value sanity and check cross-build consistency |
| [`version-track`](#version-track) |  | Track game data changes across development builds |

## search

Search any file for text or hex patterns

| Command | Arguments | Description |
| --- | --- | --- |
| `search text` | `<target> <pattern>` | Search for ASCII text in any file or directory |
| `search hex` | `<target> <pattern>` | Search for hex byte pattern in any file or directory |

## esm

Analyze ESM/ESP plugin files

| Command | Arguments | Description |
| --- | --- | --- |
| `esm packages` | `<input>` | Report AI packages (PACK records) with decoded types, schedules, and flags |
| `esm npcs` | `<input>` | List unique NPC FormIDs present in an ESM/ESP |
| `esm actor-details` | `<actor-source> <form-id>` | Inspect authored and template-resolved static actor data as JSON |
| `esm records` | `<file>` | Print the Records tree of one file as the app builds it (categories, types and rows in its order, with the words each row shows), and the panel of each record asked for; one file, no load order, saves not read |
| `esm terminal-graph` | `<terminal-source> <root>` | Traverse structural terminal menu links with full conditions and actions |
| `esm reports` | `<esm-input>` | Generate GECK-style reports from a plugin or explicit load order |
| `esm stats` | `<file>` | Display record type statistics for an ESM file |
| `esm coverage` | `<esm-input>` | Report how completely the parser models each record/subrecord type (CSV + Markdown) |
| `esm coverage compare` | `<baseline-dir> <candidate-dir>` | Compare two ESM coverage report directories (baseline vs candidate) |
| `esm diagnose-scripts` | `<esm-input>` | Generate targeted dialogue/package script diagnostics |
| `esm audit-gameplay` | `<generated-esm>` | Audit a generated ESM against its source DMP and master ESM (cell merges, terrain, map markers, NPC appearance) |
| `esm dump` | `<file> <type>` | Dump records of a specific type |
| `esm trace` | `<file>` | Trace record/GRUP structure at a specific offset |
| `esm convert` | `<input>` | Convert Xbox 360 ESM file to PC format |
| `esm semdiff` | `<fileA> <fileB>` | Semantic diff - shows human-readable field differences (like TES5Edit) |
| `esm diff` |  | Compare ESM files (2-way or 3-way based on provided options) |
| `esm cell` |  | Cell inspection commands |
| `esm cell objects` | `<file> <cell>` | List placed objects in a cell (enriched with names, categories, persistent overlay) |
| `esm cell npc-trace` | `<file> <formid>` | Trace an NPC from base FormID through ACHR placement to cell, position, and visual cell |

## archive

Archive operations (BSA / BA2) — accepts .bsa or .ba2

| Command | Arguments | Description |
| --- | --- | --- |
| `archive list` | `<input>` | List files in an archive (BSA or BA2) |
| `archive extract` | `<input>` | Extract files from an archive (BSA or BA2) |
| `archive convert` | `<input>` | Convert Xbox 360 BSA to PC format (extract, convert contents, repack) |
| `archive info` | `<input>` | Display archive information (BSA or BA2) |
| `archive validate` | `<input>` | Validate BSA round-trip (extract -> repack -> compare) |
| `archive compare` | `<file1> <file2>` | Compare two BSA archives in detail (header, hashes, structure) |
| `archive find` | `<input> <pattern>` | Search for files matching a pattern in an archive (BSA or BA2) |
| `archive inspect` | `<input> <filename>` | Inspect a file's metadata and leading bytes in an archive |
| `archive rawdump` | `<input> <offset> <length>` | Dump raw bytes at a specific offset in an archive file |
| `archive file-compare` | `<input> <filename> <extracted>` | Compare a file in an archive against an extracted copy |

## btd

Bethesda Terrain Data (.btd) operations (Fallout 76 / Starfield)

| Command | Arguments | Description |
| --- | --- | --- |
| `btd info` | `<input>` | Display BTD header info and verify height decoding |
| `btd heightmap` | `<input>` | Render the worldspace heightmap to a grayscale PNG |

## dialogue

Dialogue parsing and diagnostics

| Command | Arguments | Description |
| --- | --- | --- |
| `dialogue stats` | `<input>` | Show dialogue parse statistics and what the GUI's Quest picker reaches (quests, shared topics and lines under a quest node) |
| `dialogue tree` | `<input>` | Show dialogue tree hierarchy |
| `dialogue topic` | `<input> <formid>` | Show details for a specific dialogue topic and its INFO lines |
| `dialogue npc` | `<input> <npc>` | Browse dialogue by NPC |
| `dialogue player-lines` | `<input> <npc>` | List the lines the player can say to an NPC (topic prompts + INFO overrides) |
| `dialogue provenance` | `<input> <formid>` | Trace where a dialogue INFO/DIAL record came from in a memory dump (runtime struct, original ESM bytes, recovered result scripts) |
| `dialogue views` | `<input>` | Inspect Creation Kit DialogueViews XML sidecars |
| `dialogue audio` | `<source>` | Resolve voice audio by original plugin/INFO/response identity, or by media number for Starfield |
| `dialogue audio-catalog` | `<source>` | Catalog voice assets, original INFO matches, and orphan audio |
| `dialogue speak` | `<lip>` | Sample a LIP's facial channel weights on the documented speech clock and, with face parts, render each sample |
| `dialogue scene` | `<input> <scene>` | Print a Fallout 4, Fallout 76 or Starfield scene with its phases, actors, actions and dialogue choices |

## assets

Browse and export folder or archive assets

| Command | Arguments | Description |
| --- | --- | --- |
| `assets list` | `<source>` | List source-relative asset paths |
| `assets export` | `<source>` | Extract selected assets or convert selected DDX textures |

## papyrus

Inspect and extract Papyrus PEX scripts

| Command | Arguments | Description |
| --- | --- | --- |
| `papyrus list` | `<input>` | List PEX scripts in a BSA or BA2 archive |
| `papyrus inspect` | `<input>` | Parse a loose PEX or one script inside a BSA/BA2 archive |
| `papyrus decompile` | `<input>` | Reconstruct Papyrus source from a loose or archived PEX |
| `papyrus disassemble` | `<input>` | Write a label-based Papyrus VM instruction listing |
| `papyrus extract` | `<input>` | Extract PEX scripts from a BSA or BA2 archive |
| `papyrus validate` | `<input>` | Parse every selected PEX in a BSA/BA2 archive |
| `papyrus script` | `<plugin> <script>` | Find a script a record names in the plugin's Data folder and decompile it, or one function of it |

## world

World map diagnostics

| Command | Arguments | Description |
| --- | --- | --- |
| `world markers` | `<input>` | List map markers and their worldspace assignments |
| `world cell` | `<input> <formid>` | Show cell data including placed objects |
| `world persistent` | `<input>` | List persistent references (NPCs, doors, quest objects) |
| `world heightmap` | `<input>` | Render a worldspace terrain heightmap to a grayscale PNG from parsed cell heights (includes Fallout 76 BTD-injected terrain) |
| `world preview` | `<input>` | Render a bounded 2D terrain PNG without a window or GPU, including engine-default planes; transparent gaps, no objects or 3D material capture |
| `world lod` | `<input>` | Census one world's object LOD from its mesh archives alone, without loading a plugin: the .lod grid, the .bto blocks by archive and level, every instanced block decoded once, and with --x and --y the blocks a camera at that cell's center selects, and with --terrain the five terrain grids Fallout 76 draws there, without a camera |

## runtime

Capture actual game behavior through a local runtime bridge

| Command | Arguments | Description |
| --- | --- | --- |
| `runtime connect` |  | Identify a running runtime bridge and its available capabilities |
| `runtime capabilities` |  | Identify a running runtime bridge and its available capabilities |
| `runtime capture` |  | Capture runtime messages and engine snapshots |
| `runtime run` |  | Run a scenario in a verified isolated engine session |
| `runtime live` |  | Maintain one PC engine connection for console, scripts, input and reset |
| `runtime live-launch` |  | Launch an existing live profile with its reusable installation |
| `runtime send` |  | Send JSON to a running live session |
| `runtime import` | `<trace>` | Validate a runtime trace without changing its observations |
| `runtime prepare` |  | Copy configs and saves into a new isolated-run profile |
| `runtime guest-prepare` |  | Pin emulator, guest and candidate plugin files |
| `runtime guest-prepare-isolated` |  | Copy Xbox configs and saves into a new pinned run profile |
| `runtime guest-launch` |  | Launch a pinned isolated Xbox session with a bounded lifetime |
| `runtime prepare-isolated` |  | Prepare private configs/saves with a copied or explicitly reused PC installation |
| `runtime verify-isolation` |  | Verify actual session path redirection without launching the game |
| `runtime launch` |  | Launch the staged game and maintain its isolation controller until exit |
| `runtime release-installation` |  | Release an unlaunched prepared working-installation reservation |

## save

Inspect classic and Travels game saves and Oblivion, Oblivion Remastered, Fallout 3, New Vegas, Skyrim, Fallout 4 and Starfield saves

| Command | Arguments | Description |
| --- | --- | --- |
| `save info` | `<input>` | Show save file header, statistics, and metadata |
| `save changes` | `<input>` | Show changed form summary |
| `save player` | `<input>` | Show player position and state |
| `save batch` | `<input>` | Parse all save files in a directory |
| `save hexdump` | `<input>` | Hex-dump global data or changed form raw bytes |
| `save stats` | `<input>` | Show gameplay statistics from Misc Stats (Global Data Type 0) |
| `save decode` | `<input>` | Show the fields of classic, Travels, Oblivion, Oblivion Remastered, Skyrim and Fallout 4 saves, the header and plugins of Starfield saves, or report Fallout 3/New Vegas changed-form decode coverage |
| `save stfs-info` | `<input>` | Show STFS container structure and extraction diagnostics |
| `save report (reports)` | `<input>` | Generate save file reports (CSV + TXT) for reconciliation |

## dmp

Minidump analysis, diagnostics, and memory inspection

| Command | Arguments | Description |
| --- | --- | --- |
| `dmp modules` | `<dump>` | List loaded modules in the minidump |
| `dmp npcs` | `<dump>` | List unique NPC FormIDs found in the runtime objects of a memory dump (DMP) |
| `dmp regions` | `<dump>` | List memory regions in the minidump |
| `dmp va2offset` | `<dump> <va>` | Convert a virtual address to file offset |
| `dmp hexdump` | `<dump> <address>` | Hex dump memory at an address |
| `dmp analyze` | `<path>` | Analyze DMP files via the unified semantic pipeline (cells, persistent refs, map markers, worldspaces) |
| `dmp cell-reports` | `<path>` | Generate per-worldspace cell reports for DMP files (each worldspace -> its own file) |
| `dmp cell-inventory` | `<path>` | Per-DMP markdown inventory of placements grouped by worldspace/cell, filtered to scenery base types (STAT/MSTT/SCOL by default) |
| `dmp build-cell-authority` |  | Survey ESMs and DMPs to produce authoritative CELL metadata JSON |
| `dmp formtype-census` | `<input>` | Audit FormType byte distributions across all DMP files to detect enum drift |
| `dmp game-time` | `<input>` | List the in-game date/time captured in each dump's game-clock globals, ordered by build date |
| `dmp leveled-spawn-census` | `<dump>` | Read-only feasibility census: how many dropped 0xFF leveled-spawn ACHR/ACRE carry a recoverable ExtraLeveledCreature base pointer (go/no-go for --recover-leveled-spawns). |
| `dmp actor-ledger` | `<dump>` | Read-only DMP vs converted-plugin placed-actor ledger (ACHR/ACRE by base editor ID): which actor bases lost placements in conversion, and where they were captured. |
| `dmp gap-inventory` | `<path>` | Report validated recoverable data in uncovered DMP regions |
| `dmp recovery-probe` | `<path>` | Probe uncovered DMP gap regions for walkable BSA tables and trial-inflatable zlib streams |
| `dmp dialogue-recovery` | `<path>` | Check selected INFO recovery across captures |
| `dmp xclc-audit` | `<path>` | Audit the DMP ±200B XCLC-to-CELL grid attachment rule for contested/stolen grids |
| `dmp buffers` | `<input>` | Explore runtime buffers: walk PDB globals, extract strings, scan for signatures |
| `dmp coverage` | `<input>` | Analyze memory dump coverage: recognized data vs unknown gaps |
| `dmp probe-shifts` | `<path>` | Sweep DMP files and capture runtime probe-discovered layout shifts (research command) |
| `dmp compare` | `<inputs>` | Cross-build comparison: generates per-record-type HTML pages showing changes across builds |
| `dmp rtti` | `<input> <addresses>` | Resolve C++ class names from vtable addresses via MSVC RTTI |
| `dmp animations` | `<input>` | Discover loaded TESAnimGroup animations in a memory dump |
| `dmp weapon-sound-layout` | `<dump>` | Diagnostic: dump the weapon sound block region for a weapon, resolving each pointer to its EditorID |
| `dmp struct-layout` | `<dump>` | Diagnostic: dump a runtime struct's slots for one form, resolving each pointer to its FormType + EditorID |
| `dmp to-esm` | `<dmp>` | Convert a DMP to a PC plugin ESM overlay against a master ESM |
| `dmp candidate-overlay` | `<csv>` | Build a VIEW-ONLY overlay ESP that places reviewed dangling-ref candidates into synthetic interior cells (with their dump base/position) so you can inspect the clusters WITH MODELS in the 3D viewer. Load FalloutNV.esm + this ESP via the GUI Load Order. |

## render

Render NIF models to PNG sprites

| Command | Arguments | Description |
| --- | --- | --- |
| `render npc` | `<meshes-archive>` | Render NPC sprites from BSA + ESM data |
| `render model` | `<source>` | Capture a NIF model or standalone Starfield geometry as an isometric PNG using the native Windows Assets viewer. The background is transparent except when the model's blend mode requires a gray backdrop. |
| `render classic-model` | `<source>` | Capture a Daggerfall, Battlespire or Redguard mesh as its Explore > Assets gallery tile draws it, as a new PNG (Windows GUI build only) |
| `render classic-world` | `<data-root>` | Capture a classic world's 3D scene (any game --profile names) as a new native PNG and provenance receipt, composed and framed as Explore > Maps shows it (Windows GUI build only). |
| `render world-terrain` | `<input>` | Capture a bounded native 3D terrain/material PNG on Windows under neutral lighting, or with --hour under the 3D view's Fallout 3 / New Vegas / Fallout 4 atmosphere; no window, weather geometry, placed objects or runtime state |
| `render world` | `<input>` | Capture a bounded native world PNG with terrain, placed objects and supported actors on Windows. For PC Oblivion, Fallout 4 or Fallout 76, use a standalone master without dependencies and omit --load-order. Supported Fallout human actors use authored appearance in a stored pose; animation and runtime state are not simulated. |
| `render classic-world-compare` | `<accepted> <candidate>` | Compare a classic world capture (PNG + .capture.json receipt from 'render classic-world') with an accepted one: exit 0 pass (exact or within the stated luma tolerance), 4 fail, 2 refused (different entry, inputs, budgets, display settings, request or adapter; a file that does not match its receipt; or a mirrored control that stays within the tolerance), 1 error, 3 canceled. |

## sprite

Render or inspect classic-game 2D sprites/images (PNG output)

| Command | Arguments | Description |
| --- | --- | --- |
| `sprite render` | `<input>` | Decode a sprite/image (loose file or archive entry) to PNG frames |
| `sprite info` | `<input>` | Show frame/palette metadata for a sprite/image without writing PNGs |

## classic

Read classic (pre-Morrowind) game data

| Command | Arguments | Description |
| --- | --- | --- |
| `classic text` | `<input>` | Dump a classic game's authored text (Arena: TEMPLATE.DAT strings + .INF on-screen text; Daggerfall: TEXT.RSC strings + BOOKS + quests; Shadowkey: the localized string tables by entry ID; Oblivion mobile: the base and chapter tables by Records key; Oblivion PSP: the string database, one line per key; Fallout and Fallout 2: every message file's entries; a single .QBN prints its decoded quest program) |
| `classic map` |  | Inspect or export classic voxel maps (Arena .MIF / .RMD) |
| `classic map info` | `<input>` | Show a map's dimensions, levels and chunk inventory; for an Oblivion mobile JAR or the folder it was unpacked into, the level catalog (with -e, one level's detail) |
| `classic map export` | `<input>` | Render a map to PNG: an Arena map's textured top view or the game's own automap (one image per level); a Brotherhood of Steel level's top view, vertex lighting, height or automap; the voxel layers (one image per layer); or with --world-entry a Daggerfall exterior's, wilderness's or dungeon's textured top view (a dungeon also one image per storey); or an Oblivion PSP zone's textured top view or stored-color map; or an Oblivion mobile level's tile art (floor, overlay, and the two composed into one picture) and passability; or a Van Buren level's top views (roofs off and on), heights, area map and walk grid |
| `classic mesh` |  | Inspect or export classic 3D meshes (Daggerfall ARCH3D.BSA, Battlespire 3D.BSA/3D.BS6/.3D, Van Buren .grp B3D and Granny 2 payloads) |
| `classic mesh info` | `<input>` | Summarize a mesh archive, or one mesh with --entry |
| `classic mesh export` | `<input>` | Export one mesh to GLB (textured when TEXTURE.nnn + ART_PAL.COL sit beside the archive, BSI.BSA beside a Battlespire mesh, or WORLD.INI above a Redguard .ROB) |
| `classic block` |  | Inspect or render classic world blocks (Daggerfall BLOCKS.BSA RMB/RDB) |
| `classic block info` | `<input>` | Summarize the block archive, or one block with --entry |
| `classic block export` | `<input>` | Render one block's images to PNG (RMB: the automap, in the game's own colors by default, and the ground grid; RDB: the object plan) |
| `classic dungeon` |  | Inspect or assemble a whole Daggerfall dungeon (many RDB blocks on one grid) |
| `classic dungeon info` | `<input>` | List the dungeons in MAPS.BSA, or one dungeon's block grid with --entry |
| `classic dungeon export` | `<input>` | Assemble a whole dungeon into one textured GLB |
| `classic level` |  | Inspect or assemble classic level files (Battlespire BS6.BSA, Redguard maps\*.RGM) |
| `classic level info` | `<input>` | Summarize the level archive, or one level with --entry |
| `classic level export` | `<input>` | Assemble one level's placed meshes into a single GLB |
| `classic exe` | `<input>` | Unpack a compressed classic game executable (Arena A.EXE) |
| `classic screen` |  | Draw the first-person view of Stormhold or Dawnstar (the game's screen) |
| `classic screen export` | `<input>` | Write the view area of the Stormhold or Dawnstar screen (176 x 156 pixels: the background, the walls, in Dawnstar the gates, and the monsters, chests and people in view where the game puts them at the start) for one map, cell and facing, pixel for pixel from the game's own pictures, and a report beside it naming every object drawn and what the game also draws there and this picture leaves out (status bars, the in-game map, the facing letter, overlays). The wall and gate rules equal frames captured from the running games at 41 positions (the town or camp, and map 2) outside the game's overlays; of the objects only the places of one captured Dawnstar monster's figure were compared, and other maps were not compared. Never overwrites a file |
| `classic actors` |  | Export classic actor details and available sprite images from the Actors tab |
| `classic actors export` | `<input>` | Write each actor's pictures as PNG files and its caption and stats as text. Daggerfall shows record 0, frame 0 from each creature's sprite archive. Fallout and Fallout 2 show the first frame of the critter's prototype art. Stormhold and Dawnstar show the near figure on a transparent background and the whole middle and far pictures. Oblivion mobile shows a template's four standing facings. An Oblivion PSP character is listed with the models its body and head come from, without a picture. actors.txt lists each actor's picture status. Existing files are kept. |

## audio

Decode classic-game audio to standard formats

| Command | Arguments | Description |
| --- | --- | --- |
| `audio decode` | `<input>` | Decode an audio file (or a whole archive) to WAV or MIDI |
| `audio info` | `<input>` | Show sample rate, depth and duration without writing files |

## lip

Inspect supported Fallout 3/New Vegas and original Skyrim facial samples

| Command | Arguments | Description |
| --- | --- | --- |
| `lip inspect` | `<input>` | Decode a revision-one compressed little-endian LIP file |

## tri

Inspect documented FaceGen FRTRI003 geometry and both morph families

| Command | Arguments | Description |
| --- | --- | --- |
| `tri inspect` | `<input>` | Read a complete little-endian TRI file |

## egm

Inspect original FaceGen FREGM002 basis data

| Command | Arguments | Description |
| --- | --- | --- |
| `egm inspect` | `<input>` | Read one complete EGM file, little- or big-endian |

## video

Decode classic-game animations (FLIC, Daggerfall VID, Bink, Smacker, Interplay MVE, MPEG-2, AVI) and Bink 2 and MP4 movies

| Command | Arguments | Description |
| --- | --- | --- |
| `video info` | `<input>` | Show an animation's geometry, frame count and duration |
| `video export` | `<input>` | Render an animation's frames to PNG |

## export

Export NIF models, NPCs, and creatures to GLB/glTF, and scripts to files

| Command | Arguments | Description |
| --- | --- | --- |
| `export nif` | `<path>` | Export a NIF model to GLB |
| `export npc` | `<meshes-archive>` | Export NPC GLBs from BSA + ESM data |
| `export creature` | `<meshes-archive>` | Export creature GLBs from BSA + ESM data |
| `export scripts` | `<input>` | Export scripts as individual files: plugin SCTX verbatim as <EditorID>.gek, SCDA reconstructions as <EditorID>.decompiled.gek, provenance in scripts.manifest.json; from an Oblivion mobile JAR or its folder, each script's listing as <EditorID>.txt, with no manifest; from a Fallout or Fallout 2 install, each compiled script's listing as <name>.txt, new files only; from a Redguard install, each object's script as <map>_<object>.txt. A Shadowkey install exports its original Simkin source files in their install-relative paths. |

## mesh

Inspect and convert models through the shared model workflow

| Command | Arguments | Description |
| --- | --- | --- |
| `mesh info` | `<input>` | Inspect a model: structure, units, textures and each writer's fidelity plan |
| `mesh convert` | `<input> <output_path>` | Convert models through the shared GLB or Blender writer |
| `mesh validate` | `<input>` | Read a model and validate its normalized structure without decoding pixels or planning a writer |
| `mesh fidelity` | `<input>` | Resolve one writer's complete fidelity through its own preparation, without writing a model or starting a tool |
| `mesh formats` |  | List the registered model readers and writers, their variants, unit policies and admission rules |
| `mesh dump` | `<input>` | Write the exact source document as shared JSON; inspection is pixel-free, conversion may decode images; no writers run |
| `mesh package` | `<input> <output_zip>` | Prepare the Blender import package (manifest, streams, images) without requiring or launching Blender |
| `mesh census` | `<input>` | Census every model of the inputs through every registered reader: keys, block types, tags and a cover |

## scene

Inspect and convert 3D scenes (placed meshes) through the shared model workflow

| Command | Arguments | Description |
| --- | --- | --- |
| `scene info` | `<input>` | Inspect a scene: dimension, structure, units, textures and each writer's fidelity plan |
| `scene convert` | `<input> <output_path>` | Convert scenes through the shared GLB or Blender writer |

## report

Validate report value sanity and check cross-build consistency

| Command | Arguments | Description |
| --- | --- | --- |
| `report validate` | `<input>` | Check that every reported field value sits inside its declared domain |
| `report consistency` | `<inputs>` | Compare reports across builds; flag fields that disagree (minus known drift) |
| `report parity` |  | Compare an ESM and DMP from the same build; report per-field gaps in each format. |

## version-track

Track game data changes across development builds

| Command | Arguments | Description |
| --- | --- | --- |
| `version-track inventory` |  | Discover all builds and show timeline |
| `version-track extract` | `<file>` | Extract snapshot from a single ESM or DMP file |
| `version-track report` |  | Run full pipeline: discover → extract → coalesce → diff → report |
