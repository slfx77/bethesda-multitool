# Bethesda Multitool

A .NET 10.0 toolkit for exploring, rendering, and converting Bethesda game data. It reads the plugin, archive, mesh, texture, and audio formats used across The Elder Scrolls and Fallout — Morrowind through Starfield, on PC and Xbox 360 — through a **WinUI 3 GUI** with a real-time Direct3D 12 worldspace viewer, a **cross-platform CLI** for batch work, and a standalone **Audio Transcriber** for voice files.

Its deepest support is for Fallout: New Vegas on Xbox 360: converting retail and prototype console builds to PC format, and reconstructing loadable plugins out of console crash dumps.

![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4)
![Platform](https://img.shields.io/badge/Platform-Windows%20%7C%20Linux-blue)
![License](https://img.shields.io/badge/License-0BSD-green)

## Features

### GUI (Windows)

A navigation sidebar with these destinations:

- **Data Explorer**: Open a plugin, memory dump, or save game and inspect it across eight views —
  - _Records_: browse records with search, property display, and GECK-style flag decoding
  - _Dialogue_: NPC dialogue trees by speaker, quest, and topic
  - _World_: switch between a 2D map and a real-time **3D View** (below)
  - _Actors_: searchable NPC/creature list with a live 3D model viewer and Full Body / Armor / Weapon / Idle Pose toggles
  - _Reports_: GECK-style reports with search and export
  - _Raw View_: virtual-scrolling hex editor supporting 200MB+ files with minimap overview
  - _Overview_ and _Coverage Gaps_: file/record-type summary, and a table of bytes the parser could not account for
- **3D Worldspace Viewer** (the Data Explorer's World → 3D View): real-time Direct3D 12 renderer for any worldspace or interior — streamed terrain, sky/cloud/weather layers, cascaded sun shadows, per-game water, grass and SpeedTree wind, particles, placed lights with day/night gating, HDR tonemapping and bloom, Havok-collision walk mode, nav-mesh / collision / FormID-heatmap overlays, and orthographic/isometric tiled PNG export
- **Archive Browser**: Browse and extract BSA and BA2 archives, with Xbox 360 to PC conversion for BSA
- **Model Tools**: Batch Convert (Xbox 360 → PC NIF mesh conversion with geometry expansion + endian conversion) + Viewer (browse a folder / archive, inspect blocks, render PNG, export GLB)
- **Texture Tools**: Batch DDX to DDS texture conversion
- **Game Repacker**: Convert a whole Xbox 360 Fallout: New Vegas _installation_ into a playable PC install — BIK video, XMA → MP3 music, BSA extract/convert/repack, menu unpacking, ESM/ESP endian conversion, and a hybrid INI
- **DMP to ESM Converter**: Rebuild a loadable ESM/ESP plugin from an Xbox 360 crash dump, optionally packing missing assets into a BSA
- **Batch Dump Analysis**: Carve files from memory dumps in bulk — signature detection, extraction, and DDX/XMA conversion
- **Diagnostics**: Live cache, queue, and memory statistics

Record browsing, the world map, and the 3D viewer are game-detected and work across the supported titles; the Game Repacker is Fallout: New Vegas only.

### CLI (Cross-platform)

| Command                                       | Description                                                                                                                                 |
| --------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------- |
| _(default)_                                   | Carve files from a memory dump or DDX by type (`-t dds ddx xma nif`), with optional conversion                                              |
| `analyze`                                     | Analyze a memory dump's structure; optionally extract ESM records and GECK-style reports                                                    |
| `esm`                                         | Analyze plugins and convert Xbox 360 → PC (GECK compatible)                                                                                 |
| `dmp`                                         | Memory dump analysis (modules, regions, coverage, cross-build compare, …) plus `dmp to-esm` — rebuild a loadable ESM/ESP plugin from a dump |
| `repack`                                      | Convert a whole Xbox 360 Fallout: New Vegas installation to a PC install (video, music, BSAs, menus, ESM/ESP)                               |
| `archive`                                     | Inspect, extract, and convert BSA / BA2 archives (`bsa` and `ba2` are deprecated aliases)                                                   |
| `convert-nif`                                 | Convert Xbox 360 NIF meshes to PC format                                                                                                    |
| `convert-ddx`                                 | Convert DDX textures to DDS                                                                                                                 |
| `render` / `export`                           | Render NIF/NPC models to PNG, or export NIFs, NPCs and creatures to GLB                                                                     |
| `world`                                       | Explore worldspace data, heightmaps, map markers, and placed objects                                                                        |
| `btd`                                         | Inspect and render Bethesda Terrain Data (`.btd`) heightmaps (Fallout 76 / Starfield)                                                       |
| `dialogue`                                    | Browse and export NPC dialogue trees                                                                                                        |
| `papyrus`                                     | Inspect, disassemble, decompile, and extract Papyrus (`.pex`) compiled scripts                                                              |
| `save`                                        | Inspect save games (Morrowind, Skyrim, Fallout 3/NV/4): header, player, items, stats, changed forms, STFS                                   |
| `rtti`                                        | Resolve C++ class names from vtable addresses via MSVC RTTI (also available as `dmp rtti`)                                                  |
| `search` / `stats` / `list` / `show` / `diff` | Format-agnostic inspection of any ESM/ESP/DMP file                                                                                          |
| `report`                                      | Validate generated report fields and cross-check report consistency across builds                                                           |
| `version-track`                               | Track game data changes across development builds                                                                                           |

### Audio Transcriber (Windows)

A standalone companion app for transcribing Fallout: New Vegas voice files using [Whisper](https://github.com/openai/whisper) speech-to-text. See the [Audio Transcriber](#audio-transcriber) section below for details.

### Format Support

| Category    | Formats                                                                                                                                                                                                                                                                     |
| ----------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Game Data   | ESM/ESP — schema-driven read for Morrowind (TES3), Oblivion, Fallout 3, New Vegas, Skyrim, Fallout 4, and Fallout 76; Xbox 360 → PC conversion for Fallout 3 / New Vegas. Starfield is supported for terrain, meshes, materials, and archives, but has no record schema yet |
| Save games  | FOS / FXS (Fallout 3 / New Vegas), including STFS containers                                                                                                                                                                                                                |
| Models      | NIF (Xbox 360 to PC conversion with geometry expansion), Starfield `.mesh` + `.cdb` materials; GLB/glTF export                                                                                                                                                              |
| Terrain     | BTD (Bethesda Terrain Data — Fallout 76 / Starfield)                                                                                                                                                                                                                        |
| Archives    | BSA (Bethesda Softworks Archive) — read all eras, write v104 (Fallout 3 / New Vegas); BA2 (Fallout 4 / 76 / Starfield) — read                                                                                                                                               |
| Textures    | DDX (3XDO/3XDR), DDS, PNG                                                                                                                                                                                                                                                   |
| Audio       | XMA (Xbox Media Audio), WAV, MP3, OGG, LIP (lip sync)                                                                                                                                                                                                                       |
| Video       | BIK (Bink)                                                                                                                                                                                                                                                                  |
| Scripts     | ObScript bytecode + Papyrus (`.pex`) — decompilation + comparison                                                                                                                                                                                                           |
| UI          | XDBF (Xbox Dashboard), XUI/XUR, `final_master_xml.dat` menu archives                                                                                                                                                                                                        |
| Text        | Subtitle indexes                                                                                                                                                                                                                                                            |
| Crash dumps | Xbox 360 minidumps with PDB-aware struct reading                                                                                                                                                                                                                            |

## Game compatibility

<!-- compat-matrix:begin (generated from the matrix data; edit the data and re-render, not this table) -->

Verified as of 2026-12-15 (the main branch, including the original-release Skyrim actor, voice and Havok work and two Special Edition actor stills).

The releases below that are not marked Unsupported can be browsed in the app, but no build has every feature yet. Fallout: New Vegas on PC and Xbox 360 comes closest: it draws the full world with placed actors, plays model animations in Model Tools, assembles actors with FaceGen heads and worn gear, steps through dialogue with Back and Forward, with voice on PC (the Xbox 360 voices are XMA, which the Dialogue tab does not play), and shows curated record views with script source. Fallout 3 and Oblivion on PC follow, with the gaps listed under their tables. The classic games are strongest on maps: Arena, Battlespire, Redguard, every Oblivion PSP prototype and (2D by design) the Steam releases of Fallout, Fallout 2 and Fallout Tactics and the original Fallout and Fallout 2 CDs are Yes. The original Fallout Tactics CDs open in place through Disc 1. Records, Dialogue and the mission01 2D map are Partial.

The biggest gaps are ranked below the tables. In brief: Explore > Assets previews NIF models, draws their thumbnails and plays their animations since October 27; fourteen Mesh cells are Yes: seven accepted on November 23 (Morrowind, Oblivion, Fallout 3 and New Vegas on PC, Fallout 3 and New Vegas on Xbox 360, and the Daggerfall 1.0 CD), three on November 24 (the original data of Oblivion Remastered, the 1996 Daggerfall demos and Battlespire), one on November 29 (the 1995 Daggerfall demos) and three on December 1 (Daggerfall on Steam, the Morrowind install CDs and the Morrowind Construction Set discs), each from a few models checked in the app, and the other builds are not accepted yet; among the plugin games, actors assemble only for Morrowind, Oblivion, Fallout 3, New Vegas and Skyrim (Special Edition checked on two actors only) and, since November 23, for Fallout 4 and Fallout 76 in their stored bind pose, while Fallout 3 and New Vegas draw placed NPCs on the map, as does, since November 23, the Maps 3D view of a Fallout 4 or Fallout 76 master opened alone (neither yet looked at in the app for Fallout 4 or Fallout 76); and fourteen Records cells are Yes: seven since November 23 (Morrowind, Oblivion and the original data of Oblivion Remastered, Fallout 3 on PC, and New Vegas on PC, Xbox 360 and PS3), three since November 24 (Morrowind on Xbox, Fallout 3 on Xbox 360 and the New Vegas memory dumps), one since December 1 (Fallout Tactics on Steam) and three since December 2 (Daggerfall on Steam and the original release of Skyrim on PC and Xbox 360): their records can be browsed, with the quest stage result scripts of Oblivion, Fallout 3 and New Vegas shown since November 16 (not in the memory dumps), and their presentation still needs polish.

Most console releases of the plugin games that the app covers are only partly tested in the app: beside New Vegas on Xbox 360, Fallout 3 on Xbox 360 has its Records, Dialogue and Mesh cells accepted, New Vegas on PS3 its Records and Dialogue, the two Morrowind Xbox releases their Records and Dialogue, Skyrim on Xbox 360 its Records and Oblivion on Xbox 360 its World cell. Ten PC installer discs keep their data in installer cabinets; since November 16 the app reads the cabinets of nine of them (the Knights of the Nine disc's self-extracting installers are not read). Since December 3 the Morrowind CDs and the 2006 Oblivion DVD are also read in place as game sources: records and dialogue were seen in the app, and their maps and actors are tested (December 14) but not yet opened in the app.

Of 352 cells over 44 rows: 54 Yes, 243 Partial, 1 CLI only, 13 No, 35 N/A, 6 Unknown. A further 23 releases are marked Unsupported. Where a cell's text in the list under its table starts with "Untested", it gives the expected result for a feature not yet tried on that build in the app, not a tested result; the cell's symbol is a rating when the build's data or a tested sibling release is enough evidence for one, and **?** (Unknown) otherwise.

Each game or edition has a table with a row per platform. Symbols: **✓** (Yes) works in the app; **◐** (Partial) works, with the gaps listed under the table; **✗** (No) not available; **CLI** the command line has it and the GUI does not yet; **?** (Unknown) not enough evidence yet to rate it, usually because it has not been tried on that build; **n/a** (N/A) the build has no such content; **⊘** (Unsupported) a release that is out of scope: no support is planned.

Columns: **Records**: record views, formatting and scripts; **Dialogue**: conversation trees, stepping and speakers; **Audio**: sound effects, voices and music; **Video**: movies; **Mesh**: model previews, thumbnails and animation; **World**: 2D and 3D maps; **NPC construction**: everything that decides how an NPC or creature looks: race, FaceGen, head parts, hair, body, equipment and tints; sprites in the classic games; **Saves**: saved games.

**Opening a game**

- Plugin games (Morrowind through Starfield): in Explore, open the game's `Data` folder or its master file. When the folder holds several plugins, pick one in Load Order. For Morrowind, open the `Data Files` folder itself; for New Vegas on PS3, open `PS3_GAME\USRDIR\DATA`.
- Classic games: open the exact folder that holds the game, such as `DF\DAGGER` (Daggerfall), `GAMEDATA` (Battlespire), `Redguard` (Redguard) or `system\apps\6r51` (Shadowkey), or any file inside it. Arena's Steam install folder, which holds the `ARENA` folder, opens too: the command line's `stats`, `list`, `show` and `render classic-world` read it, and Explore routes it to `ARENA` (not yet checked in the GUI). Disc images open directly for Fallout: Brotherhood of Steel, the Oblivion PSP UMDs, the Arena v1.07 CD and, since November 23, the Arena v1.04 floppy images (Disk 1, with the other seven beside it); the J2ME games open from their JAR files or the folders they were unpacked to.
- Maps are in Explore > Maps (the World tab for plugin games and memory dumps, the world viewer for classic games). NIF models open in Explore > Assets (select a .nif; Browse beside the animation selector lists its model folder's KF animations) and in Model Tools > Viewer.
- Explore > Data holds Actors (with a thumbnail toggle), Dialogue (pick by Quest or NPC; Alt+Left and Alt+Right step back and forward), Dialogue Views (Creation Kit diagram sidecars), Records, and Reports (quest log text, terminal scripts).
- On the combined Explore build `268f3509`, Fallout 3 and New Vegas terminal pages appear in Layouts and can open linked records and notes.

### The Elder Scrolls: Arena

| Platform                  | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| ------------------------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC (CD v1.07; also Steam) | ◐       | ◐        | ◐     | ◐     | n/a  | ✓     | ◐                | ◐     |
| PC (floppy v1.04)         | ◐       | ◐        | ◐     | ◐     | n/a  | ◐     | ◐                | ✗     |

- **PC (CD v1.07; also Steam):** CD v1.07, 1994-10-18 (also the Steam release).
  - Records (◐): About 1,186 records, labeled with links; no scripts
  - Dialogue (◐): Town talk, shop and informant tables (tests)
  - Audio (◐): Effects, speech and music play (tests), not yet heard
  - Video (◐): FLC movies play in Assets; seen, not yet accepted
  - Mesh (n/a): No 3D models; sprites get thumbnails
  - World (✓): Textured 2D and 3D, cities, sky, light
  - NPC construction (◐): Creature sprites in Assets (tests); no actor list
  - Saves (◐): Arena's four played Steam slots read: level, map, engine state, screen (tests)
- **PC (floppy v1.04):** Floppy v1.04, 1994-3-9.
  - Records (◐): Installer read as an install: records (tests)
  - Dialogue (◐): Town, shop and informant talk from Disk 1 (tests)
  - Audio (◐): Effects and music play in Assets (tests), not yet heard
  - Video (◐): 14 movies play with Arena's fill (tests); unseen
  - Mesh (n/a): No 3D models
  - World (◐): Installer opens as an install: world (tests)
  - NPC construction (◐): Creature sprites in Assets (tests); no actor list
  - Saves (✗): No v1.04 save to read; the save view reads v1.07
- Note: The CD generates cities, wilderness and random dungeons. The v1.04 floppy release is an installer; since November 23 it also opens as an install without extracting, from ARENA.H1 or from Disk 1's image with the other seven images beside it, its records and maps read through the installer (in code and tests; not yet opened in the app). `archive extract ARENA.H1 -o <folder>` still writes the installed files.

### The Elder Scrolls II: Daggerfall

| Platform        | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| --------------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC              | ✓       | ◐        | ◐     | ◐     | ✓    | ◐     | ◐                | ◐     |
| PC (CD 1.0)     | ◐       | ◐        | ◐     | ◐     | ✓    | ◐     | ◐                | ◐     |
| PC demos (1996) | ◐       | ◐        | ◐     | ◐     | ✓    | ◐     | ◐                | ◐     |
| PC demos (1995) | ◐       | ◐        | ◐     | ◐     | ✓    | ◐     | ◐                | n/a   |

- **PC:** Steam (2026-8-31 update, open `DF\DAGGER`); CD re-press 1997-6-26.
  - Records (✓): 29,241 records; quest page, labeled views
  - Dialogue (◐): Quest pages with faces and sounds; talk menu is procedural
  - Audio (◐): Sounds and songs play; not yet listened to
  - Video (◐): VID and FLC movies play in Assets; seen, not yet accepted; the AVI trailers play (tests)
  - Mesh (✓): Textured mesh preview; thumbnails seen in app
  - World (◐): Towns, wilderness and dungeons with sky; textured 2D
  - NPC construction (◐): 42 creatures play the game's own animations; all billboards draw (tests)
  - Saves (◐): Saves show place, stats, spells, items, equipment, picture (tests)
- **PC (CD 1.0):** CD 1.0, 1996-9-6 (Build #165).
  - Records (◐): 29,230 records; quest page, labeled views; seen
  - Dialogue (◐): Quest pages with faces and sounds; faces not yet seen
  - Audio (◐): SOUND19 played from PACKED.DAT; songs render as Steam's (tests)
  - Video (◐): Same 36 movies as Steam and the AVI trailer play from the CD (tests)
  - Mesh (✓): Models from PACKED.DAT; animated textures play
  - World (◐): CD's own maps open (tests); unseen
  - NPC construction (◐): 42 creatures play the game's own animations; all billboards draw (tests)
  - Saves (◐): Saves show stats, spells, inventory (one save tested)
- **PC demos (1996):** Demos 1996-10-21 (Betony) and 1996-11-27 (DAGLITE).
  - Records (◐): 12,713 and 2,285 records; quest page, labeled views; seen
  - Dialogue (◐): Betony quest pages; faces untried; DAGLITE text only
  - Audio (◐): DAGGER.SND plays in Assets (tests); none heard in app
  - Video (◐): Steam's movies, byte identical; they play from both demos (tests)
  - Mesh (✓): Both demos: textured models, thumbnails, animated texture
  - World (◐): 28 x 25 world, places; wilderness refused
  - NPC construction (◐): 42 and 6 creatures play the game's own animations; all billboards draw (tests)
  - Saves (◐): October: six saves show stats, items (tests); November ships none
- **PC demos (1995):** Demos 1995-10 and 1995-11-9.
  - Records (◐): 2,121 and 2,204 records; labeled views
  - Dialogue (◐): Dialogue tab: October question, guild topics; QBN programs decoded
  - Audio (◐): Sounds and XMI songs play (tests), not yet heard
  - Video (◐): 13 movies decode as FFmpeg does (tests); unseen
  - Mesh (✓): Both demos: models textured through PAL.RAW
  - World (◐): Overlays; region 58; Jagadha in 2D and 3D
  - NPC construction (◐): Creatures drawn through PAL.RAW; spectral table measured
  - Saves (n/a): Demos cannot save; no slots ship
- Note: The 1997 CD re-press is untested; its core data files are identical to the Steam release. Since November 16 the 1.0 CD opens as an install directly (its packed ARCH3D.BSA and DAGGER.SND are read in memory); it was opened in the app on November 16 and one of its records previewed, and its Mesh cell is Yes since November 23 (models read out of PACKED.DAT, their thumbnails, and an animated texture playing). The 1996 demos' Mesh cell is Yes since November 24 (each demo opened as an install in Explore > Assets: textured model previews and thumbnails, and an animated texture playing), and their record lists, with Betony's quest pages, were opened in the app too. The 1995 demos' Mesh cell is Yes since November 29 (both demos' models previewed and tiled in the app on November 25, textured through the PAL.RAW their FALL.EXE loads); they open as installs (detected by TEXT.RSC beside FALL.EXE, as they ship no MAPS.BSA; not yet opened as installs in the app). Their region 58 tables are read as FALL.EXE reads them (its own layout, not MAPS.BSA's): their six places are records and catalog entries, and the dungeon Jagadha opens in 2D and 3D from the five loose RDB blocks (in code and tests; not yet opened in the app); the places stay off the world map, whose PAKs do not match the 10 x 10 world the tables were authored on. The other demo cells are expectations.

### An Elder Scrolls Legend: Battlespire

| Platform | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| -------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC       | ✓       | ✓        | ◐     | ◐     | ✓    | ✓     | ◐                | ◐     |

- **PC:** Steam (2026-8-31 update); CD 1997-11-13 (open `batspire`).
  - Records (✓): Labeled views with links; talk rows as the game reads them
  - Dialogue (✓): Dialogue tab steps talk tables as GAME.EXE does
  - Audio (◐): Talk voices, effects and music play; not yet heard
  - Video (◐): Two CD-root Smacker movies seen in Explore
  - Mesh (✓): Textured previews; thumbnails in view all drawn
  - World (✓): 48 lit, hazed levels, sky and water
  - NPC construction (◐): BSI art in Assets (tests); no actor list
  - Saves (◐): Saves read in CLI and Explore: player, level, variables, picture (tests)
- Note: The CD release is untested (the Mesh cell is Yes since November 24, from checks in the app on the Steam release); it ships the same model and texture archives as the Steam release, an unpatched level archive and no loose deathmatch levels.

### The Elder Scrolls Adventures: Redguard

| Platform | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| -------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC       | ◐       | ◐        | ◐     | ◐     | ◐    | ✓     | ◐                | ◐     |
| PC demo  | ◐       | ◐        | ◐     | n/a   | ◐    | ◐     | ◐                | ✗     |

- **PC:** Steam (2026-8-31 update, open `Redguard`); CD 1998-7-24 (extract DATA1.CAB from Disc 1 first).
  - Records (◐): Summary fields; every script as text (tests), not yet seen
  - Dialogue (◐): All 150 conversation menus, each answer to its end (tests), not yet seen
  - Audio (◐): Voice lines, effects and music play; not yet heard
  - Video (◐): Smacker cutscenes play, interlaced; seen, not yet accepted
  - Mesh (◐): Textured meshes and .3DC stacks
  - World (✓): 27 maps: shaded terrain, sky, textured actors
  - NPC construction (◐): Placed actors textured at their rest frame
  - Saves (◐): Saves read in CLI, Explore: items, flags, player, objects, map state; pictures in CLI (tests)
- **PC demo:** Demo 1998-11-25.
  - Records (◐): Records as on Steam, every script as text (tests)
  - Dialogue (◐): All 46 conversation menus, each answer to its end; 172 voiced records (tests)
  - Audio (◐): 172 voice lines and 118 effects play (tests)
  - Video (n/a): Demo ships no movies
  - Mesh (◐): 3dfx meshes preview textured (tests)
  - World (◐): ISLAND in 2D (diagnostic hues) and in 3D with its 3dfx art (tests)
  - NPC construction (◐): Placed actors textured at their rest frame; not yet seen
  - Saves (✗): Demo ships no save to read
- Note: Placed actors are drawn textured as a still of the frame the game first shows them in; they do not animate. The CD release is untested (904 of its 909 shared files match the Steam release). The demo is detected as an install: its records, voiced lines and ISLAND's 2D map read as on Steam (in code and tests; not yet opened in the app), but its 3dfx-only art is not read, so the map's surface shows diagnostic hues.

### The Elder Scrolls III: Morrowind

| Platform                        | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| ------------------------------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC                              | ✓       | ✓        | ◐     | ◐     | ✓    | ◐     | ◐                | ◐     |
| PC (install CDs)                | ◐       | ◐        | ◐     | ◐     | ✓    | ◐     | ◐                | ◐     |
| PC (Tribunal and Bloodmoon CDs) | ◐       | ◐        | ◐     | ◐     | ◐    | ◐     | ◐                | ◐     |
| Xbox                            | ✓       | ✓        | ◐     | ◐     | ◐    | ◐     | ◐                | ?     |
| Construction Set (PC)           | n/a     | n/a      | n/a   | n/a   | ✓    | n/a   | n/a              | n/a   |

- **PC:** Steam (2026-6-15 update) with Tribunal and Bloodmoon (open `Data Files`).
  - Records (✓): Labeled fields, links, scripts; expansions load
  - Dialogue (✓): Topic tree, choices walked, expansions merged
  - Audio (◐): Voices, effects, music reach player; not yet played
  - Video (◐): 17 Bink movies decode, 14 with sound (tests)
  - Mesh (✓): Previews, thumbnails, built-in idles
  - World (◐): Terrain, objects, weather; creatures in 3D; no people drawn
  - NPC construction (◐): Built from body parts; seen, not yet accepted
  - Saves (◐): CLI shows person, skills, items, place, picture and map; Explore lists the records
- **PC (install CDs):** PC CDs 2002-4-26, 2003-9-10, 2004-8-11.
  - Records (◐): Disc master read in place; records seen
  - Dialogue (◐): Disc master read in place; dialogue seen
  - Audio (◐): Every sound reaches the player (tests); unheard
  - Video (◐): Loose Bink movies decode, with sound (tests)
  - Mesh (✓): Installer models previewed and tiled (seen)
  - World (◐): Disc read in place: land and preview (tests)
  - NPC construction (◐): Actors built from the disc in place (tests)
  - Saves (◐): As Steam: CLI save view; Explore lists the records
- **PC (Tribunal and Bloodmoon CDs):** Tribunal CDs 2002-10-30, 2003-9-12; Bloodmoon CD 2003-5-1.
  - Records (◐): Expansion masters read in place (tests)
  - Dialogue (◐): Expansion topics and lines read in place (tests)
  - Audio (◐): Every sound reaches the player (tests); unheard
  - Video (◐): Bloodmoon's 10 cabinet movies decode, with sound (tests)
  - Mesh (◐): Installer models textured (seen); idles faint
  - World (◐): Bloodmoon's Solstheim land read in place (tests)
  - NPC construction (◐): Built over the disc's Morrowind.esm (tests)
  - Saves (◐): As Morrowind: CLI save view; Explore lists the records
- **Xbox:** Xbox 2002-5-18; Game of the Year Edition Xbox 2003-10-21 (open `Data Files`).
  - Records (✓): Labeled values, links, scripts as on Steam
  - Dialogue (✓): Topic tree, choices walked, voice lines load
  - Audio (◐): Voices decode and load; not yet played
  - Video (◐): 8 and 18 Bink movies decode, with sound (tests)
  - Mesh (◐): Tiles, previews, dynamo clip seen
  - World (◐): Seen in the app; creatures in 3D; no people drawn
  - NPC construction (◐): NPCs and creatures built from the disc; not yet seen
  - Saves (?): No Xbox save available to test
- **Construction Set (PC):** Discs 2002-4-18 and 2002-9-9.
  - Records (n/a): No master
  - Dialogue (n/a): No master
  - Audio (n/a): Editor discs hold no sound files
  - Video (n/a): Editor discs ship no movies
  - Mesh (✓): Textured, clips play; Guar tan (seen)
  - World (n/a): Editor disc; no master
  - NPC construction (n/a): No master, so no actors
  - Saves (n/a): Editor discs; no game, no saves
- Note: Placed NPCs and creatures are not drawn on the map (among the plugin games, Fallout 3 and New Vegas draw them, and since November 23 the Maps 3D view of a Fallout 4 or Fallout 76 master opened alone draws its placed NPCs, not yet looked at in the app). On the Xbox releases, the Dialogue and Records cells are Yes since November 24, checked in the app on both Xbox masters; the World cell is Partial since November 30, when both Xbox masters were opened in Explore > Maps (no NPCs drawn).

### The Elder Scrolls IV: Oblivion

| Platform                 | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| ------------------------ | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC                       | ✓       | ◐        | ◐     | ◐     | ✓    | ✓     | ◐                | ?     |
| PC (install discs)       | ◐       | ◐        | ◐     | ◐     | ◐    | ◐     | ◐                | ?     |
| Xbox 360                 | ◐       | ◐        | ◐     | ◐     | ◐    | ✓     | ◐                | ✗     |
| PS3                      | ⊘       | ⊘        | ⊘     | ⊘     | ⊘    | ⊘     | ⊘                | ⊘     |
| J2ME (Travels)           | ◐       | ◐        | n/a   | n/a   | n/a  | ✓     | ◐                | ◐     |
| J2ME (Travels, China)    | ◐       | ◐        | ◐     | n/a   | n/a  | ✓     | ◐                | ◐     |
| PSP (Travels prototypes) | ◐       | ◐        | ◐     | ◐     | ◐    | ✓     | ✗                | ✗     |

- **PC:** Steam Game of the Year Edition with Knights of the Nine and Shivering Isles (2022-6-18 update).
  - Records (✓): 13 Oblivion views; other kinds as field lists
  - Dialogue (◐): Choices step; INFO result scripts read (code)
  - Audio (◐): Voice lines played; effects and music reach the player (tests)
  - Video (◐): 9 Bink movies decode, 4 with sound (tests)
  - Mesh (✓): Previews, thumbnails, moving flame, KF animation
  - World (✓): Full world; no NPCs, fire particles, LOD trees
  - NPC construction (◐): FaceGen, gear, thumbnails; wrist seam, colors unverified
  - Saves (?): Untested: CLI reader built on the remaster's saves
- **PC (install discs):** PC DVD 2006-5-4; Game of the Year Edition 2007-8-21; Shivering Isles 2007-3-5; Knights of the Nine 2006-9-26.
  - Records (◐): Four discs' masters read in place (tests); the DVD's records seen
  - Dialogue (◐): Four discs' masters read in place (tests); the DVD's dialogue seen
  - Audio (◐): Disc sounds reach the player (tests); unheard
  - Video (◐): 18 cabinet Bink movies decode, with sound (tests)
  - Mesh (◐): Models previewed from four discs' cabinets (tests)
  - World (◐): Four discs' land read in place (tests)
  - NPC construction (◐): Four discs' actors built in place (tests)
  - Saves (?): Untested: CLI reader built on the remaster's saves
- **Xbox 360:** Xbox 360 2006-2-13.
  - Records (◐): As Steam; exterior cells in their worlds (code)
  - Dialogue (◐): Split responses and scripts merged (tests); not yet seen
  - Audio (◐): XMA effects and music play in Assets (tests); not looked at
  - Video (◐): 10 Bink movies decode, 5 with sound (tests)
  - Mesh (◐): Static models seen textured; skinned ones read (tests), not yet seen
  - World (✓): Worlds, terrain, land textures and static models drawn
  - NPC construction (◐): Textured static Baurus GLB seen; skinned bodies read since (tests)
  - Saves (✗): No Oblivion save reader (Fallout saves only)
- **PS3:** No build available to test. Unsupported.
- **J2ME (Travels):** 2006-7-14 (the JAR or its unpacked folder).
  - Records (◐): 1,261 records; scripts listed, every definition block named
  - Dialogue (◐): One record per conversation; speakers named
  - Audio (n/a): Ships no sounds and no audio code
  - Video (n/a): Ships no movie files
  - Mesh (n/a): 2D game; no 3D models
  - World (✓): 16 of 17 levels drawn (2D game)
  - NPC construction (◐): Templates drawn through their atlases; start actors on maps
  - Saves (◐): save decode and save report read the phone store; a played save decodes
- **J2ME (Travels, China):** 2007-9-10; 2007-9-20 (the JAR or its unpacked folder).
  - Records (◐): 1,261 and 1,307 records; every definition block named
  - Dialogue (◐): One record per conversation; speakers named
  - Audio (◐): WAV effects play; MIDI renders via audio decode
  - Video (n/a): Ships no movie files
  - Mesh (n/a): 2D game; no 3D models
  - World (✓): 16 of 17 and all 18 levels drawn
  - NPC construction (◐): Templates drawn through their atlases; start actors on maps
  - Saves (◐): save decode and save report read the phone store; a played 2007-9-10 save decodes
- **PSP (Travels prototypes):** 2007-1-31, 2007-2-1, 2007-1-11, 2006-11-21, 2006-6-9, 2007-4-27 (folder or UMD image).
  - Records (◐): Pack entries, strings, actors, items, conversations and quests
  - Dialogue (◐): Post-alpha viewer follows stored choices
  - Audio (◐): Music plays; effects and movie sound via audio decode
  - Video (◐): Four April 2007 Bink movies decode, 3 with sound (tests)
  - Mesh (◐): 56 to 510 models a build preview, textured (tests); zones export
  - World (✓): Every zone, 2D and 3D, objects pickable
  - NPC construction (✗): No actor table; NPCs not spawned
  - Saves (✗): Memory Stick saves; no sample, no reader
- Note: The J2ME and PSP rows are The Elder Scrolls Travels: Oblivion, handheld games of their own that share the name (the PSP game was canceled; its prototypes are what exists), not ports of The Elder Scrolls IV.
- Note on The Elder Scrolls Travels: Oblivion (PSP prototypes): The post-alpha `9fa71aee` Windows native offscreen replay used the same original January 31 disc and lens. Median error on shared landmarks fell from 25.34 to 2.13 pixels in Rhalta Zone 1 and from 17.84 to 3.12 in Zone 2. The original February 1 disc reproduced both January 31 candidate camera receipts and PNGs. On the exact combined `578db7fb` Windows package with Shared `d197d57a`, the January 31 and February 1 scene and thumbnail cameras matched the corrected Rhalta placement. June 9 kept its earlier prison and crypt camera positions. The packaged Dialogue Core matched all six original discs, including every DyingMan choice and response on the five populated discs and zero conversations on the June disc. Interactive camera alignment, lighting and the Zone 2 entry transition remain open.
- Note: Dialogue steps through choices; since November 16 the Quest picker lists a shared topic under each of its quests (not yet looked at in the app). On Xbox 360 the World cell is Yes since December 2, when its 3D view drew a city's static models in the app; the other Xbox 360 cells are not yet checked in the app. The PC discs' cabinets are read since November 16 (the Knights of the Nine disc's self-extracting installers are not); extracting them is expected to give the Steam tree, not yet tried.
- Note on The Elder Scrolls Travels: Oblivion (PSP prototypes): Records lists pack entries and text strings in all six prototypes. Five also contain conversations and quests. In the January 31 and April 27, 2007 builds, Records and the command line show conversation lines, choices and stored actions. In April, DyingMan has four states and four choices. A Hero's Delivery shows the quest start message, both tasks and their goals. The app also lists actors and their templates, items, rules, icons and the April journal. The Dialogue viewer displays stored actions as text. Speaker identity and task-text timing remain open.
- Note on The Elder Scrolls Travels: Oblivion (J2ME, China): The 2007-9-10 build recolors some sheets through palette pairs in its atlases; the app applies them to the level art (wall tiles on five levels) and to the frames each atlas cuts, so the ten recolored actor sets show the game's colors as sprite sets in Assets and in sprite render; a sheet PNG on its own still shows its stored colors. Explore > Maps showed l01_1 in both builds on December 4, 2026. The September 10 walls were green and the September 20 walls blue-gray. The other levels and the actor sprite palettes still await a GUI look.
- Note: Bethesda `b170b00c8` on Shared `654c9446` exported 86 Oblivion Mobile wall maps from five original JARs with pixel matches, including 40 maps that use half-cell blockers. In the June 9 PSP prototype, `sprite info` and `sprite render` accepted each of the five loose texture dictionaries and the corresponding members in `GR.ARC`. All 648 exported PNGs matched the original pixels.
- Note: The delivered Windows and Ubuntu alpha CLIs on Bethesda `b2dde067` and Shared `654c9446` matched the independent references for 86 Oblivion Mobile wall maps and 648 Oblivion PSP texture exports. All 321 map PNGs and 648 texture PNGs matched across platforms byte for byte. The earlier `eb8610494` portable Windows run also matched the reference pixels. The combined Windows package `92036b4a` on Shared `009448eb` matched all 86 maps and 648 original texture exports, including byte equality with all 969 Windows alpha PNGs. [Combined original-data replay](TestOutput/mobile-20261111/row12-s2-retail-20261210/combined-920-mobile-original/RESULT.md). The Ubuntu alpha also produced identical Rhalta Zone 1 and 2 GLBs from the original UMD image and expanded build. Zone 2 matched the earlier Windows GLB byte for byte. The delivered Ubuntu CLI also returned the same four DyingMan conversation states and authored choice targets from the January 31 and April 27 UMDs and their expanded builds.
- Note: The Windows alpha `b170b00c8` rendered both Rhalta starts from the original January 31 PSP disc with the original lens and a five-degree downward pitch. The original Zone 2 camera briefly tilts farther downward on entry. The offscreen comparison above measures the successor against both original scenes.
- Note: In the same build, Oblivion’s Dialogue Lines view showed both original result-script statements beneath Camilla Lollia’s response in A Plot Revealed and identified the source as INFO `0008587C`, response 1.
- Note on The Elder Scrolls Travels: Oblivion (PSP prototypes): Bethesda `f01d5c5b` on Shared `010a88c0` played the torch texture automatically in the original January Rhalta Zone 2 in Explore → Maps. Fixed-camera Direct3D captures also verified the independent additive water-drip pass. The original January 31 and February 1 archives carry matching keyframes and references for 18 MatFX animations and 21 translation tracks, scoped to their own resource dictionaries. Both zones still exported first-frame GLBs that matched byte for byte across the two discs. [Original data and Windows replay](TestOutput/mobile-20261111/row12-s2-retail-20261210/psp-rhalta-uv/RESULT.md)
- Note: The combined Windows package `268f3509` on Shared `3a54ec79` passed the same original-data map and texture checks. Its 321 map PNGs and 648 texture PNGs matched the Windows alpha files byte for byte.
- Note on The Elder Scrolls Travels: Oblivion (PSP prototypes): The Windows-built Dialogue donor `c47d6014` on Shared `010a88c0` followed DyingMan’s authored choices on all five original UMDs that contain conversations. The June 2006 UMD returned no conversation states. These checks exercised the Dialogue data source without opening the viewer.
- Note on The Elder Scrolls Travels: Oblivion (PSP prototypes): Bethesda `f01d5c5b` on Shared `010a88c0` opened all six original PSP discs directly in Windows. The five discs with dialogue passed all four DyingMan choices and both history directions. The June 9 prototype reported that it has no conversation states. The later combined Windows package `92036b4a` on Shared `009448eb` reproduced all six original dialogue projections in its Core library, including each DyingMan response and choice ID. The combined package also passed all four choices and both history directions in native Dialogue on the original November 21 disc. [November native replay](TestOutput/viewer-revision2-20261210/shared-explore-adoption/combined-92036b4a/psp-native/RESULT.md). [Combined package six-disc receipt](TestOutput/viewer-revision2-20261210/shared-explore-adoption/combined-92036b4a/psp-original-dialogue-result.json).

### The Elder Scrolls IV: Oblivion Remastered

| Platform          | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| ----------------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC                | ✓       | ✓        | ◐     | ◐     | ✓    | ✓     | ✓                | CLI   |
| Xbox Series X\|S  | ⊘       | ⊘        | ⊘     | ⊘     | ⊘    | ⊘     | ⊘                | ⊘     |
| PS5               | ⊘       | ⊘        | ⊘     | ⊘     | ⊘    | ⊘     | ⊘                | ⊘     |
| Nintendo Switch 2 | ⊘       | ⊘        | ⊘     | ⊘     | ⊘    | ⊘     | ⊘                | ⊘     |

- **PC:** Steam install (open `Content\Dev\ObvData\Data`, pick Oblivion.esm).
  - Records (✓): Original Oblivion.esm; remaster plugins not applied
  - Dialogue (✓): Original dialogue; remaster plugins not applied
  - Audio (◐): Data sounds reach the player (tests); Unreal unread
  - Video (◐): 25 movies play: 24 Bink 2 and one MP4 (tests)
  - Mesh (✓): Original models; Unreal Engine assets unread
  - World (✓): Original world data; Unreal Engine content unread
  - NPC construction (✓): Original data: actors drawn; Unreal Engine characters unread
  - Saves (CLI): save decode and save report read the .sav; Explore does not
- **Xbox Series X|S:** Released 2025-4-22. Unsupported.
- **PS5:** Released 2025-4-22. Unsupported.
- **Nintendo Switch 2:** Released 2026-8-11. Unsupported.
- Note: Oblivion Remastered was never released on Xbox One, PS4 or the original Nintendo Switch (as of December 3, 2026).
- Note: The PC row covers only the original Oblivion data inside the remaster (`ObvData\Data`), which matches the Steam release apart from its larger, re-encoded voice archives: its Records and World cells are Yes for that data since November 23, and its Mesh, NPC construction and Dialogue cells since November 24. The remaster's own Unreal Engine 5 models, textures and characters are not read, and its added plugins are not applied when Oblivion.esm is opened alone.

### The Elder Scrolls V: Skyrim (Legendary Edition)

| Platform | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| -------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC       | ✓       | ◐        | ◐     | ◐     | ◐    | ◐     | ◐                | ◐     |
| Xbox 360 | ✓       | ◐        | ◐     | ◐     | ◐    | ◐     | ◐                | ✗     |
| PS3      | ⊘       | ⊘        | ⊘     | ⊘     | ⊘    | ⊘     | ⊘                | ⊘     |

- **PC:** Original release on Steam (2026-6-16 update) with Dawnguard, Hearthfire and Dragonborn; Steam retail disc 2011-10-6.
  - Records (✓): Skyrim's own views, log text and Papyrus
  - Dialogue (◐): Story order seen; voice playback not yet seen
  - Audio (◐): Voices, effects and music play in Assets (tests)
  - Video (◐): Logo Bink decodes, with sound (tests)
  - Mesh (◐): Models preview textured in Assets; seen, not yet accepted
  - World (◐): Full world; no NPCs drawn
  - NPC construction (◐): Actors posed and dressed; checked in the app
  - Saves (◐): Explore: header, character, plugins; CLI also face, items, values, perks, quests
- **Xbox 360:** Xbox 360 2011-9-27 (open the extracted `Data` folder).
  - Records (✓): Split INFO merged; Skyrim's views, log text seen
  - Dialogue (◐): Split responses merged (code); speaker lines not yet seen
  - Audio (◐): Music and voice seen in Assets; effects tested
  - Video (◐): Logo Bink decodes, with sound (tests)
  - Mesh (◐): Packed models and DDX textures convert; seen in Assets
  - World (◐): Tamriel seen in 2D and 3D, land textured; objects not seen close
  - NPC construction (◐): People composed and posed as on PC; not seen in the app
  - Saves (✗): No Skyrim save reader
- **PS3:** No build available to test. Unsupported.
- Note: This table covers the original release: the PC row's Steam build holds its three add-ons, Dawnguard, Hearthfire and Dragonborn, while the Steam retail disc and the Xbox 360 release hold Skyrim.esm alone.
- Note: Since October 27 the Quest picker shows each topic's responses under its quest. Papyrus scripts can be read in the Archive Browser (View Papyrus on a .pex file) and, since November 29, from the Records panel, whose script and fragment rows open the decompiled script (seen in the app on Skyrim on November 30).

### The Elder Scrolls V: Skyrim Special Edition

| Platform                                | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| --------------------------------------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC                                      | ◐       | ◐        | ◐     | ◐     | ◐    | ◐     | ◐                | ◐     |
| Xbox One                                | ⊘       | ⊘        | ⊘     | ⊘     | ⊘    | ⊘     | ⊘                | ⊘     |
| PS4                                     | ⊘       | ⊘        | ⊘     | ⊘     | ⊘    | ⊘     | ⊘                | ⊘     |
| Nintendo Switch                         | ⊘       | ⊘        | ⊘     | ⊘     | ⊘    | ⊘     | ⊘                | ⊘     |
| Xbox Series X\|S (Anniversary Edition)  | ⊘       | ⊘        | ⊘     | ⊘     | ⊘    | ⊘     | ⊘                | ⊘     |
| PS5 (Anniversary Edition)               | ⊘       | ⊘        | ⊘     | ⊘     | ⊘    | ⊘     | ⊘                | ⊘     |
| Nintendo Switch 2 (Anniversary Edition) | ⊘       | ⊘        | ⊘     | ⊘     | ⊘    | ⊘     | ⊘                | ⊘     |

- **PC:** Steam (2026-8-31 update).
  - Records (◐): Special Edition seen in the app; not yet accepted
  - Dialogue (◐): Stored line order seen; lip sync in tests
  - Audio (◐): Voices, effects and music play in Assets (tests); not yet heard
  - Video (◐): 1080p logo Bink decodes, with sound (tests)
  - Mesh (◐): Model Tools; Assets preview tested; no hkx in Assets
  - World (◐): Tamriel seen in 2D and 3D after the armor model-path fix
  - NPC construction (◐): People and creatures from their records; not yet seen in the app
  - Saves (◐): Explore: header, character, plugins; CLI also face, items, values, perks, quests
- **Xbox One:** Released 2016-10-28; Anniversary Edition 2021-11-11. Unsupported.
- **PS4:** Released 2016-10-28; Skyrim VR (PS VR) 2017-11-17; Anniversary Edition 2021-11-11. Unsupported.
- **Nintendo Switch:** Released 2017-11-17; Anniversary Edition 2022-9-29. Unsupported.
- **Xbox Series X|S (Anniversary Edition):** Anniversary Edition and the free next-generation update, released 2021-11-11. Unsupported.
- **PS5 (Anniversary Edition):** Anniversary Edition and the free next-generation update, released 2021-11-11. Unsupported.
- **Nintendo Switch 2 (Anniversary Edition):** Anniversary Edition, released 2025-12-9. Unsupported.
- Note: The Anniversary Edition releases are listed here, under the Special Edition they extend. On PC the Anniversary Edition is a paid upgrade (released 2021-11-11) that no build here holds: the PC row is the Special Edition with only the four Creation Club files that the 2021 update gave all Special Edition players, so the upgrade's added content is untested. The PS4 row also covers Skyrim VR, its PS VR release.
- Note: Records use the same reader as the original release; one Special Edition quest, DA15Return, was seen in the app on November 20, read as on the original. Papyrus scripts can be read in the Archive Browser (View Papyrus on a .pex file) and, since November 29, from the Records panel, whose script and fragment rows open the decompiled script (seen in the app on Skyrim on November 30).
- Note: PC quest-log check: Bethesda `268f3509` on Shared `3a54ec79` and Bethesda `c47d6014` on Shared `010a88c0` both showed the original English log text for all three entries of **Unbound** through the CLI. The native `268f3509` Records replay found FormID `0003372B` and showed all three original entries at stages 150, 180 and 900. The installed-profile replay showed the correct PC badge and the generic Skyrim title. The edition-label source correction still needs a native rerun. [Native evidence](TestOutput/viewer-revision2-20261210/skyrim-se-original-quest-log/native-268f3509/RESULT.md).

### The Elder Scrolls Travels: Stormhold

| Platform | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| -------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| J2ME     | ◐       | ◐        | n/a   | n/a   | ◐    | ◐     | ◐                | ◐     |

- **J2ME:** Final J2ME release (the JAR or its unpacked folder).
  - Records (◐): 440 records; columns named from the game's code
  - Dialogue (◐): NPC strings as flat groups
  - Audio (n/a): Ships no sounds and no audio code
  - Video (n/a): Ships no movie files
  - Mesh (◐): GLB and Blender export from Explore > Maps
  - World (◐): Floor plans, 3D, Game lens, fog, objects, and keyboard crossing in Original Art
  - NPC construction (◐): 41 monsters, 6 camp people; the game's figures
  - Saves (◐): FreeJ2ME-Plus saves open in Explore's file picker and the CLI

### The Elder Scrolls Travels: Dawnstar

| Platform | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| -------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| J2ME     | ◐       | ◐        | n/a   | n/a   | ◐    | ◐     | ◐                | ◐     |

- **J2ME:** Final J2ME release (the JAR or its unpacked folder).
  - Records (◐): 482 records; columns named from the game's code
  - Dialogue (◐): NPC strings as flat groups
  - Audio (n/a): Ships no sounds and no audio code
  - Video (n/a): Ships no movie files
  - Mesh (◐): GLB and Blender export from Explore > Maps
  - World (◐): Floor plans, 3D maps, Original Art, Game lens, fog, objects
  - NPC construction (◐): 42 monsters, 5 people, 4 champions; game's figures
  - Saves (◐): FreeJ2ME-Plus saves open in Explore's file picker and the CLI
- Note: The delivered Windows and Ubuntu alpha CLIs on Bethesda `b2dde067` and Shared `654c9446` decoded the original Stormhold and Dawnstar saves. The complete 364-line Stormhold and 838-line Dawnstar transcripts matched across both platforms and matched the earlier `eb8610494` portable Windows run. The Windows donor `c47d6014` on Shared `010a88c0` also reproduced both complete alpha outputs after CRLF-to-LF normalization. The combined Windows package `92036b4a` on Shared `009448eb` also matched every decoded line from the original saves and preserved both original JAR and save hashes. [Exact source and transcript digests](TestOutput/viewer-revision2-20261210/shared-explore-adoption/combined-92036b4a/travels-saves/identity.json).

### The Elder Scrolls Travels: Shadowkey

| Platform | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| -------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| N-Gage   | ◐       | ◐        | ◐     | n/a   | ◐    | ◐     | ◐                | ✗     |

- **N-Gage:** N-Gage 2004-10-27 (open `system\apps\6r51`).
  - Records (◐): 16,562 records: scripts, strings, menus, entities, products, sounds
  - Dialogue (◐): Menu scripts as conversations; no speakers (tests)
  - Audio (◐): Effects and Ogg music in Assets; audio decode writes WAV
  - Video (n/a): Ships no movie files
  - Mesh (◐): Models preview; animation frames stepped by hand
  - World (◐): 21 zones; Azra seen in the 2D map and interactive 3D viewer
  - NPC construction (◐): Creature models show one frame at a time; no list or thumbnails
  - Saves (✗): Saves stay on the phone; no reader
- Note: The final Ubuntu alpha archive on Bethesda `b2dde067` and Shared `654c9446` exported textured floor plans for all 21 original zones. All 21 PNGs matched the earlier Ubuntu build byte for byte. Azra's 1141 × 1141 image also matched the earlier Windows export. For whole-zone GLB, Azra exported with `--light none`. Default Azra and both tested Crypt 1 lighting modes reached the four-MiB metadata reservation before writing a GLB. A live N-Gage comparison still requires the matching device ROM and Z-drive dump. Candidate fb0cac82 on Shared f9fdf4b6 exported Azra and Crypt 1 with default lighting and unlit on Windows and Ubuntu. Every file stayed within the 4 MiB metadata limit. All 21 floor plans matched the released RGBA pixels on both platforms. The exact Windows package `92036b4a` on Shared `009448eb` reproduced all four prior Windows GLBs and all 21 released floor-plan PNGs byte for byte. [Exact combined export replay](TestOutput/mobile-20261111/row12-s2-retail-20261210/shadowkey-release-linux-alpha/combined-92036b4a/RESULT.md).
- Note: Post-alpha Dialogue follows local callbacks and shows guarded pages and stored actions. The original Almathea reward and assignment branches passed in the portable suite and Windows viewer. Cross-script transitions remain source statements. The owner rating is pending.

### Fallout and Fallout 2

| Platform          | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| ----------------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC                | ◐       | ◐        | ◐     | ◐     | n/a  | ✓     | ◐                | ◐     |
| PC (original CDs) | ◐       | ◐        | ◐     | ◐     | n/a  | ✓     | ◐                | ✗     |

- **PC:** Steam (2023-6-13 and 2022-7-1 updates).
  - Records (◐): Prototypes with their statistics, scripts and message files as records (tests)
  - Dialogue (◐): Script conversations, checked by tests; not yet seen
  - Audio (◐): Assets plays ACM sounds; not yet listened to
  - Video (◐): MVE movies play in Assets; seen, not yet accepted
  - Mesh (n/a): 2D games; FRM sprites get thumbnails
  - World (✓): 2D by design: game art, objects
  - NPC construction (◐): Every critter listed; portraits draw (tests)
  - Saves (◐): SAVE.DAT read in CLI and Explore: player, map, date, picture (tests)
- **PC (original CDs):** Original CDs 1997-9-30 and 1998-10-22.
  - Records (◐): Prototypes with their statistics, scripts and message files as records (tests)
  - Dialogue (◐): Dialogue view steps script conversations; seen, and tested
  - Audio (◐): Assets played ACM speech; not yet listened to
  - Video (◐): MVE movies identical to Steam's; tested
  - Mesh (n/a): 2D games
  - World (✓): 2D maps from each CD's own art
  - NPC construction (◐): Every critter listed; all portraits draw (tests)
  - Saves (✗): As Steam: discs hold no save to read
- Note: Since November 16 the original CDs are detected as installs by the executables they store uninstalled; on November 16 each was opened in the app, its records listed and its first map drawn. Their World cells are Yes since November 23: maps of both CDs were opened and draw in 2D from the game's own art.

### Fallout Tactics: Brotherhood of Steel

| Platform         | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| ---------------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC               | ✓       | ◐        | ◐     | ◐     | n/a  | ✓     | ◐                | ◐     |
| PC (install CDs) | ◐       | ◐        | ◐     | ◐     | n/a  | ◐     | ◐                | ✗     |

- **PC:** Steam (2023-6-13 update).
  - Records (✓): 116 missions, 1,331 triggers, 1,537 templates
  - Dialogue (◐): Mission speech in the Dialogue tab as BOS.exe plays it
  - Audio (◐): Speaker box plays voices; not yet listened to
  - Video (◐): Bink movies play; their sound since the look (tests)
  - Mesh (n/a): 2D game; sprites decode
  - World (✓): 128 missions in 2D, by design
  - NPC construction (◐): All 918 sprites offered, samples draw (tests)
  - Saves (◐): Saves read in CLI and Explore: mission, roster, date (tests)
- **PC (install CDs):** CD 2001-3-7 (three installer discs).
  - Records (◐): CD missions and triggers, broader browsing open
  - Dialogue (◐): CD dialogue loads, native voice transport open
  - Audio (◐): All 2,805 sounds offered as stored (tests)
  - Video (◐): One Disc 2 Bink plays in Assets
  - Mesh (n/a): 2D game
  - World (◐): CD mission01 2D map opens, comparison pending
  - NPC construction (◐): All 918 sprites offered, samples draw (tests)
  - Saves (✗): As Steam: discs hold no save to read

### Fallout: Brotherhood of Steel

| Platform | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| -------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PS2      | ◐       | ◐        | ◐     | ◐     | ◐    | ◐     | ◐                | ✗     |
| Xbox     | ◐       | ◐        | ◐     | ◐     | ◐    | ◐     | ◐                | ✗     |

- **PS2:** PS2 2003-10-1 (game folder or disc image).
  - Records (◐): Raw definition records; no scripts
  - Dialogue (◐): 3,933 strings; no speakers or flow
  - Audio (◐): Effects, music and speech play in Assets (tests)
  - Video (◐): 59 MPEG-2 movies play, 32 with sound (tests)
  - Mesh (◐): Clump models and textures open (tests); not inside a disc image
  - World (◐): 52 of 54 in 3D; textured 2D layers
  - NPC construction (◐): Posed in levels; no list or thumbnails
  - Saves (✗): Memory card saves; no reader
- **Xbox:** Xbox 2003-10-4 (extracted folder or disc image).
  - Records (◐): Raw definition records; no scripts
  - Dialogue (◐): 3,857 strings; no speakers or flow
  - Audio (◐): Effects, music and speech play in Assets (tests)
  - Video (◐): 39 Bink movies play, 21 with sound (tests)
  - Mesh (◐): Clump models and textures open (tests); not inside a disc image
  - World (◐): 52 of 54 levels in 3D; gamma in 2D only
  - NPC construction (◐): Posed in levels; no list or thumbnails
  - Saves (✗): Xbox hard disk saves; no reader
- Note: LAB_1 (both consoles) and LAB_2B on PS2 do not open in 3D yet: they exceed the 3D viewer's memory budgets. The Xbox release ships no LAB_2b world.

### Van Buren

| Platform       | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| -------------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC (prototype) | ◐       | ◐        | ◐     | ◐     | ◐    | ◐     | ◐                | ◐     |

- **PC (prototype):** PC prototype 2003-12-9.
  - Records (◐): 285 templates, 119 scripts; creatures' numbers shown
  - Dialogue (◐): 36 conversations stepped from their compiled scripts
  - Audio (◐): Sounds.grp's 113 sounds play in Assets (tests)
  - Video (◐): Two Bink logos play, with sound (tests)
  - Mesh (◐): Textured B3D models in Assets; Granny to GLB only
  - World (◐): Levels in 2D and 3D with baked and placed lights, objects and dressed people; nothing moves
  - NPC construction (◐): Creature models in Assets at rest; dressed, armed and posed in the 3D levels; clips to GLB only
  - Saves (◐): Demo keeps characters, not saves; they are read (tests)
- Note: Models and creatures export from the command line (`classic mesh export <grp> -e <entry>`); the GUI lists .grp entries as raw files.

### Fallout 3

| Platform | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| -------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC       | ✓       | ✓        | ◐     | ◐     | ✓    | ◐     | ◐                | ?     |
| Xbox 360 | ✓       | ✓        | ◐     | ◐     | ✓    | ◐     | ◐                | ?     |
| PS3      | ⊘       | ⊘        | ⊘     | ⊘     | ⊘    | ⊘     | ⊘                | ⊘     |

- **PC:** Steam (2026-2-15 update; the Game of the Year Edition too); PC DVD 2008-9-26 (open `Game\Data`).
  - Records (✓): Browsable: quests, scripts, links; presentation needs polish
  - Dialogue (✓): Full tree, voice
  - Audio (◐): Original PC Ogg voice plays with FFmpeg
  - Video (◐): 35 and 32 Bink movies decode, with sound (tests)
  - Mesh (✓): Previews, thumbnails, KF animation
  - World (◐): Full world with actors; sky open
  - NPC construction (◐): FaceGen, gear, alternate textures, thumbnails
  - Saves (?): Untested; reader built on New Vegas saves
- **Xbox 360:** Xbox 360 2008-8-22.
  - Records (✓): Browsable like PC: quests, scripts, links
  - Dialogue (✓): Every INFO one record, lines seen
  - Audio (◐): XMA sounds play in Assets; voices decode, box waits
  - Video (◐): 32 Bink movies decode, with sound (tests)
  - Mesh (✓): Previews, thumbnails, animation; two models seen
  - World (◐): Wasteland seen, drawn and lit as PC; sky open
  - NPC construction (◐): Textured Lucas Simms GLB from the original Xbox 360 build
  - Saves (?): STFS saves read; Fallout 3 never tried
- **PS3:** No build available to test. Unsupported.
- Note: Records are Yes on PC since November 23 and on Xbox 360 since November 24: quests with their stage result scripts, conditions and objective targets, script records and links can be browsed, and the presentation still needs polish (terminal menu items show raw program text, and some record kinds fall back to a plain field list); terminal result scripts are in Explore > Data > Reports. On PC the NPC construction cell is Partial until it is accepted in the app; since November 16 the actor preview plays the idle its standing pose comes from, the root held, and armor alternate textures apply (neither yet looked at in the app). The PC DVD had one record opened in the app and is otherwise untested; it uses the same formats as the Steam release. The Xbox 360 release was opened in Explore > Assets and, on December 1, in Explore > Maps, whose Wasteland drew and was lit as on PC (its World cell is Partial, with the PC's gaps); its NPC construction and Saves cells are not rated yet.
- Note: PC terminal workflow: Bethesda `268f3509` on Shared `3a54ec79` opened the original Citadel Information Terminal by editor ID and followed **Enclave Tactical Assessment** to the `CitadelTerminal1` note. Back restored the selected terminal page, and Forward reopened the same note.

### Fallout: New Vegas

| Platform                     | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| ---------------------------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC                           | ✓       | ◐        | ◐     | ◐     | ✓    | ✓     | ◐                | ◐     |
| Xbox 360                     | ✓       | ✓        | ◐     | ◐     | ✓    | ✓     | ◐                | ◐     |
| PS3                          | ✓       | ✓        | ◐     | ◐     | ◐    | ◐     | ◐                | ?     |
| Xbox 360 (leaked prototypes) | n/a     | n/a      | ◐     | n/a   | n/a  | n/a   | n/a              | n/a   |
| Xbox 360 (memory dumps)      | ✓       | ✓        | ◐     | n/a   | ◐    | ◐     | ◐                | n/a   |

- **PC:** Steam (2022-5-24 update); Steam retail DVD 2010-9-16.
  - Records (✓): Browsable: quests, scripts, links; presentation needs polish
  - Dialogue (◐): Full tree, voice
  - Audio (◐): Original retail Ogg voice plays with FFmpeg
  - Video (◐): One Bink intro decodes, with sound (tests)
  - Mesh (✓): Previews, thumbnails, KF animation
  - World (✓): Full world with actors, water, sky, walk
  - NPC construction (◐): FaceGen, gear, alternate textures, thumbnails
  - Saves (◐): Played .fos opens in Explore with a Fallout save Overview
- **Xbox 360:** Xbox 360 final 2010-8-22; prototypes 2010-7-21, 2010-8-22, 2011-2-15.
  - Records (✓): Browsable like PC; three prototypes opened
  - Dialogue (✓): Split lines merged, seen; XMA silent
  - Audio (◐): XMA plays in Assets; voices via the Transcriber
  - Video (◐): Final and prototype Bink movies decode, with sound (tests)
  - Mesh (✓): Preview, thumbnail, animation; one model seen
  - World (✓): As PC; small DDX texture losses
  - NPC construction (◐): As PC; final build not tested in GUI
  - Saves (◐): Eight prototype saves read whole (tests); one opened in Explore
- **PS3:** PS3 2010-9-5 (open `PS3_GAME\USRDIR\DATA`).
  - Records (✓): Browsable like PC: quests, conditions, links
  - Dialogue (✓): Xbox 360 layout; lines seen
  - Audio (◐): All sounds reach the player (tests); unheard
  - Video (◐): Bink intro decodes, with sound (tests)
  - Mesh (◐): Models, KF seen; PS3 textures not yet judged
  - World (◐): Mojave opens in 2D by default and carries into 3D
  - NPC construction (◐): Textured Boone GLB with the original PS3 FaceGen archive
  - Saves (?): PS3 save folders not read; none to test
- **Xbox 360 (leaked prototypes):** Xbox 360 prototype 2010-4-17; undated textures-only prototype.
  - Records (n/a): No plugin
  - Dialogue (n/a): No plugin
  - Audio (◐): All 19,795 XMA offered, samples decode (tests)
  - Video (n/a): Data-only leaks; no movie files
  - Mesh (n/a): No meshes; DDX texture thumbnails only
  - World (n/a): No master or meshes
  - NPC construction (n/a): No master or meshes
  - Saves (n/a): No executable, so no saves
- **Xbox 360 (memory dumps):** Xbox 360 memory dumps (not a game build).
  - Records (✓): Labeled records, links, rebuilt scripts; one dump seen
  - Dialogue (✓): Resident forms only; provenance view not yet seen
  - Audio (◐): Assets plays 1,844 of 3,437 XMA (tests)
  - Video (n/a): Memory images; movies stream, not resident
  - Mesh (◐): Explore previews carved NIFs and reconstructed runtime meshes. A NIF can use textures supplied by the Load Order. Runtime meshes without material paths display as geometry.
  - World (◐): Captured cells over master terrain (cells tested); no actors
  - NPC construction (◐): Runtime NPCs; worn gear CLI only
  - Saves (n/a): Dumps hold the exe's save tag only
- Note: Xbox 360 memory dumps. Explore → Assets opens on **Recovered**. With **Include subfolders** on, the gallery and its search cover the entire capture. Select **Load Order** to browse the supplementary builds. Their textures are available to recovered models in either view. Partial files are labeled. For a recovered asset with a known byte offset, View Offset in File opens the original memory dump in Hex at that byte. Hex’s Go to offset moves within the file already open there. The owner’s hands-on Xbox 360-to-PC asset conversion check covers Fallout: New Vegas.
- Note: Records are Yes on PC, Xbox 360 and PS3 since November 23: quests with their stage result scripts, conditions and objective targets, script records and links can be browsed, and the presentation still needs polish (terminal menu items show raw program text, and some record kinds fall back to a plain field list); terminal result scripts are in Explore > Data > Reports. The memory dumps' records are Yes since November 24: what a dump shows depends on what it captured, its scripts are the app's rebuild from compiled code, and its quest stages show no text or result script. The NPC construction cells of PC, Xbox 360 and the memory dumps are Partial until they are accepted in the app; since November 16 the actor preview plays the idle its standing pose comes from, the root held, and armor alternate textures apply (neither yet looked at in the app). The Steam retail DVD had one record opened in the app and is otherwise untested; it uses the same formats as the Steam release. The PS3 release was opened in Records; its World, NPC construction and Saves cells are not rated yet.
- Note: PC Assets on exact Bethesda `92036b4a` and Shared `009448eb` kept folders as navigation chips and listed only files in Gallery and Details. Include subfolders added the original loose DDS and all five original Mercenary Pack BSA files in their respective scopes. One click opened each tested folder or archive chip, and Up restored Pack. Tab and Space checked the original DDS without selecting a Preview. The check remained visible away from focus and stayed selected in Gallery and Details. [Exact keyboard replay](TestOutput/viewer-revision2-20261210/shared-explore-adoption/combined-92036b4a/gallery-space-native/RESULT.md). Toggling recursion in Pack Details left both Type values 74 px left of their header at 1450 px. The offset persisted at 1280 px and cleared at 960 px without leaving Pack. [Settled alignment replay](TestOutput/viewer-revision2-20261210/shared-explore-adoption/combined-92036b4a/details-settle-native/RESULT.md). [Exact file-only Assets workflow](TestOutput/viewer-revision2-20261210/shared-explore-adoption/combined-92036b4a/file-only-native/RESULT.md).
- Note: PC terminal workflow: Bethesda `268f3509` on Shared `3a54ec79` found `HVTurretTargetingAllowedTerminal` in Layouts. The Hidden Valley menu displayed both authored choices. View in Records opened the terminal, and expanding Menu Items exposed the first choice’s stored `SetEnemy` result script. On `268f3509`, raw CLR collection names appeared beside the script and original `HonestHearts.esm` remained after Apply and reopening. On exact Bethesda `92036b4a` and Shared `009448eb`, Records displayed result text, script provenance and authored code in separate rows. Load Order retained original `HonestHearts.esm` after removing and re-adding it in English and Pseudo. [Exact terminal and Load Order replay](TestOutput/adoption-bmt-load-order-captions-20261211/RESULT.md).

### Fallout 4

| Platform                                | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| --------------------------------------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC                                      | ✓       | ◐        | ◐     | ◐     | ◐    | ◐     | ◐                | ◐     |
| Xbox One                                | ⊘       | ⊘        | ⊘     | ⊘     | ⊘    | ⊘     | ⊘                | ⊘     |
| PS4                                     | ⊘       | ⊘        | ⊘     | ⊘     | ⊘    | ⊘     | ⊘                | ⊘     |
| Xbox Series X\|S                        | ⊘       | ⊘        | ⊘     | ⊘     | ⊘    | ⊘     | ⊘                | ⊘     |
| PS5                                     | ⊘       | ⊘        | ⊘     | ⊘     | ⊘    | ⊘     | ⊘                | ⊘     |
| Nintendo Switch 2 (Anniversary Edition) | ⊘       | ⊘        | ⊘     | ⊘     | ⊘    | ⊘     | ⊘                | ⊘     |

- **PC:** Steam install.
  - Records (✓): Views, log text, Papyrus and own names seen
  - Dialogue (◐): Topics and responses by quest; no choice tree
  - Audio (◐): All sounds offered; sample decodes (tests)
  - Video (◐): 14 Bink 2 movies play, 13 with sound (tests)
  - Mesh (◐): Models preview textured in Assets (BA2); no Havok
  - World (◐): World draws; gaps in materials, collision, speed
  - NPC construction (◐): Original Piper placement and native bind pose. Candidate auto-discovers BA2s.
  - Saves (◐): Explore: header, character, plugins; CLI also face, items, values, perks, quests
- **Xbox One:** Released 2015-11-10; Anniversary Edition 2025-11-10. Unsupported.
- **PS4:** Released 2015-11-10; Anniversary Edition 2025-11-10. Unsupported.
- **Xbox Series X|S:** Next-generation update, released 2024-4-25; Anniversary Edition 2025-11-10. Unsupported.
- **PS5:** Next-generation update, released 2024-4-25; Anniversary Edition 2025-11-10. Unsupported.
- **Nintendo Switch 2 (Anniversary Edition):** Anniversary Edition, released 2026-2-24. Unsupported.
- Note: Fallout 4 was never released on the original Nintendo Switch (as of December 3, 2026).
- Note: Since November 16 responses take their topic's quest, so the Quest picker is expected to show each topic's lines (not yet looked at in the app). Papyrus scripts can be read in the Archive Browser (View Papyrus on a .pex file) and, since November 29, from the Records panel, whose script and fragment rows open the decompiled script (seen in the app on Skyrim on November 30 and on Fallout 4 on December 2).
- Note: PCM WAV effects played. Bethesda `268f3509` on Shared `3a54ec79` decoded and exported an original XWM effect and original FUZ voices from the base game and Automatron. The base voice exported its original LIP bytes. In native Assets, the XWM effect played, paused and sought to 0:18, and the Automatron voice played to its end. On the same pin, the original `MUS_Discover_City_01.xwm` and `MUS_Combat_01.xwm` decoded and exported through Assets and the CLI. All PCM matched direct FFmpeg decoding. Bethesda `92036b4a` on Shared `009448eb` verified Play, Pause, Seek and Resume in native Assets for both original cues. The same exact build decoded and exported both archive members with matching PCM. Listening quality awaits owner review. [Native music and PCM receipts](TestOutput/viewer-revision2-20261210/shared-explore-adoption/combined-92036b4a/fallout4-music/RESULT.md).

### Fallout 76

| Platform         | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| ---------------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC               | ◐       | ◐        | ◐     | ◐     | ◐    | ◐     | ◐                | n/a   |
| Xbox One         | ⊘       | ⊘        | ⊘     | ⊘     | ⊘    | ⊘     | ⊘                | ⊘     |
| PS4              | ⊘       | ⊘        | ⊘     | ⊘     | ⊘    | ⊘     | ⊘                | ⊘     |
| Xbox Series X\|S | ⊘       | ⊘        | ⊘     | ⊘     | ⊘    | ⊘     | ⊘                | ⊘     |
| PS5              | ⊘       | ⊘        | ⊘     | ⊘     | ⊘    | ⊘     | ⊘                | ⊘     |

- **PC:** Steam install.
  - Records (◐): Quest log text works. Isolated CLI candidate restores objectives. Loading needs about 9 GB.
  - Dialogue (◐): Prompts, shared lines and voices read (tests); as Fallout 4's view; not looked at
  - Audio (◐): All sounds offered; sample decodes (tests); unheard
  - Video (◐): Four Bink 2 movies play, two with sound (tests)
  - Mesh (◐): Model Tools; Assets preview tested; no Havok
  - World (◐): World draws; fidelity gaps; master needs 9 GB
  - NPC construction (◐): Original Duchess placement and native bind pose. Candidate auto-discovers BA2s.
  - Saves (n/a): Online game; characters live on servers
- **Xbox One:** Released 2018-11-14. Unsupported.
- **PS4:** Released 2018-11-14. Unsupported.
- **Xbox Series X|S:** Native version, released 2026-9-15. Unsupported.
- **PS5:** Native version, released 2026-9-15. Unsupported.
- Note: Fallout 76 was never released on Nintendo Switch or Nintendo Switch 2 (as of December 3, 2026).
- Note: Since November 16 responses take their topic's quest, so the Quest picker is expected to show each topic's lines (not yet looked at in the app). Papyrus scripts can be read in the Archive Browser (View Papyrus on a .pex file) and, since November 29, from the Records panel, whose script and fragment rows open the decompiled script (seen in the app on Skyrim on November 30). The master needs about 9 GB of memory to load.

### Starfield

| Platform         | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| ---------------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC               | ◐       | ◐        | ◐     | ◐     | ◐    | ◐     | ✗                | ✗     |
| Xbox Series X\|S | ⊘       | ⊘        | ⊘     | ⊘     | ⊘    | ⊘     | ⊘                | ⊘     |
| PS5              | ⊘       | ⊘        | ⊘     | ⊘     | ⊘    | ⊘     | ⊘                | ⊘     |

- **PC:** Steam install.
  - Records (◐): Starfield layouts decode 121 types; others names only
  - Dialogue (◐): Quest and topic trees, localized lines; voices by command line
  - Audio (◐): Sounds play with FFmpeg; not yet from Dialogue
  - Video (◐): 36 Bink 2 movies play, two with sound (tests)
  - Mesh (◐): Standalone .mesh previews and thumbnails, no .af
  - World (◐): Terrain and meshes; atmosphere, materials unfinished
  - NPC construction (✗): Lists NPCs; no 3D actor assembly
  - Saves (✗): Starfield .sfs saves unread; no reader
- **Xbox Series X|S:** Released 2023-9-6. Unsupported.
- **PS5:** Released 2026-4-7. Unsupported.
- Note: Starfield was never released on Xbox One, PS4, Nintendo Switch or Nintendo Switch 2 (as of December 3, 2026).

### Biggest gaps

Ranked by how much of the list they block.

1. **Explore > Assets selection, navigation and thumbnails across window sizes.** Blocks: Native qualification is open for the December 10 Assets concepts. Keep Assets, Data and Maps under Explore. Records, Layouts, Dialogue and Actors stay in Data. In Gallery, hide unchecked export boxes at rest, reveal them on hover or keyboard focus, and keep checked boxes visible. In Details, keep a separate checkbox column. In both views, export checks are independent of Preview. Check three assets, preview a fourth unchecked asset, then switch views and confirm the same three assets remain checked and appear in the export summary. Open a folder chip and a nested archive chip with one click each. Run Select folder and all contents on a folder with descendants, a nested archive and a filtered-out file. Confirm the export summary includes all three and that opening a chip alone leaves export checks alone. A file-backed character model can use a diagonal portrait thumbnail. Open the file in its regular mesh viewer and verify Play, scrubbing and the Loop checkbox for a supported clip. In New Vegas, confirm Boone appears under Data → Actors and that Records opens NPC_ 00092BD2 there. Boone has no file, Gallery tile, checkbox, archive entry or extraction entry in Assets. Expand and collapse the outer Shared application rail with its hamburger, then use the separate file-tree toggle. Each control must leave the other pane, current preview and checked set intact. Takes: Capture the native build at 2560 × 1440 full-width and 1280 × 1440 snapped, each at 100% and 150% Windows scale. At 150% these are approximately 1707 × 960 and 853 × 960 DIPs before window chrome. Record the actual window bounds, scale, exact Bethesda revision, Shared pin and fixture occurrences. Verify fitted art with separate source dimensions and frame count, a video poster with known duration and tracks, a labeled Xbox 360 DDX approximation on repeated reads without a persistent cache hit, a verified texture whose cached rendition keeps its source metadata, and a Bink 2 glyph with its unavailable decoder reason. The concept captures are design references. Under the existing Bethesda Assets workflow, verify View Offset in File on a dump-backed asset with a known byte offset against the original dump. Check that the command is hidden on a dump-backed asset without a known offset and on an ordinary asset. Verify separate file-relative Hex operations in the approved two-column layout. Page backward and forward, go to an offset in the open file, and search for a known byte sequence. Record the separate existing Search and Go to offset behavior as the baseline. Bethesda 2d8aee6bc wired archive open to double-tap and provided an animation Loop toggle button; single-click chips, folder selection across unopened nested containers, the Loop checkbox and the two-column Hex controls still need native qualification. On Bethesda 53f21de91 with Shared 010a88c0, 69 portable checks passed across Gallery projection and recursion, folder checks, extraction, archive opening and dump-backed assets. They cover the existing separation of preview focus and export checks. Bethesda Raw View candidate 05821632b uses the Shared file-offset parser and aligns paging, file offset and byte search in two columns. Static source checks and the combined source replay passed. The evidence is in TestOutput/viewer-revision2-20261210/github-source-reconciliation.json.

   Native Bethesda `00b8c9ea` on Shared `654c9446` opened the original New Vegas Xbox 360 minidump from the recovered texture’s **View Offset in File** command. Raw View displayed the row containing `0x010BA1B6`, paged in both directions, went to `0x20` and found the known 24-byte sequence there exactly once. The app exited normally. A recovered asset without a known offset still needs a native command-visibility check.

   Native Bethesda `b170b00c8` on Shared `654c9446` opened an ordinary DDS from the original New Vegas PC Mercenary Pack at 853 and 1280 DIPs, both at 96 DPI. The source-offset command was hidden. Three export checks survived the Gallery and Details switch while the unchecked fourth file stayed in Preview. Each exported file matched its original archive bytes. The app rail and file-tree toggles worked independently, and opening the textures folder took one click. Selecting all contents included both textures hidden by the search. That build left true 150% scaling, the full-width case and keyboard reveal open.

   Native Bethesda `eb8610494` on Shared `654c9446` restored parent and child checks on return through a ZIP containing the original New Vegas Mercenary Pack BSA. Seven extracted payloads matched the originals, including the direct whole BSA, and Reload cleared the checks. The Retail chip needed window activation and a retry. The remaining one-click and display qualification cases stay open.

   The exact alpha producers from Bethesda `b2dde067` on Shared `654c9446` preserved original image and movie metadata on warm cache hits for a New Vegas Mercenary Pack DDS and Fallout 3's Bink 1 movie `1 year later.bik`. The Xbox 360 recovery of `explosionsmoke02.ddx` returned labeled approximation on both reads without a persistent hit. Fallout 4's `GameIntro_V3_B.bk2` returned decoder unavailable. Two exact Windows native launches confirmed that all four assets kept the same Gallery metadata after reopening at 1434 client DIPs and 96 DPI. Unchecked tiles kept their artwork clear at rest. Three export checks survived Gallery, Details and the file-tree toggle while the unchecked fourth asset stayed in Preview. A separate native replay at 853 and 1280 client DIPs on the same alpha at 96 DPI verified that Right revealed an unchecked Gallery box and Tab focused it with the pointer outside the tile. The four full-width and snapped DPI cases and Space activation remain open. [Keyboard reveal receipt](TestOutput/viewer-revision2-20261210/asset-gallery-keyboard-b2dde067/RESULT.md). [Native Gallery and original-data receipt](TestOutput/viewer-revision2-20261210/asset-artwork-native-b2dde067/RESULT.md).

   The separate Bethesda candidate `914a2ea95` on Shared `654c9446` uses a native Loop checkbox in the Assets mesh viewer. A source check verified its default, animation callback, Play button and scrub slider. Windows compilation and original file-backed playback still need verification. The source evidence is in TestOutput/viewer-revision2-20261210/assets-loop-checkbox/RESULT.md.
2. **Data > Actors animation export.** Blocks: The approved export starts with all applicable clips selected and allows a model-only export. The existing New Vegas actor GLB route preserves meshes and skin bindings, and its static scene adapter has no clip representation. The exact Boone export from Bethesda d1b7ecb87 on Shared 010a88c0 passed the glTF validator and contained 75 nodes, 14 meshes, five skins and zero animations. Play and scrub in the viewer are separate capabilities. Takes: Build the assembled character’s Shared model document with clips verified against its skeleton, then write GLB and Blender files from that document. With Boone 00092BD2 from the installed New Vegas master, compare clip identities and playback in both formats and repeat with animations unchecked. Verify that a Records link opens the same NPC in Data → Actors and that the export belongs to that actor. Keep current full-body, armor, weapon, idle pose, native PNG capture, software perspectives, elevation, resolution and batch controls in scope. The exact Windows run demonstrated the elevation and resolution changes.

   Native Bethesda `1776844f` on Shared `bcda887e` verified Records → Data → Actors for the original Boone record `00092BD2`. The 18-part preview stayed on Boone while Boomer was checked for batch work, and the check survived switching between Details and Thumbnails. Verify animation export and batch execution separately.

   Bethesda `b2dde067b` on Shared `654c9446` passed three original-data playback tests for Boone and Lucas Simms. Boone's skeleton bound 2,102 sequences, including clips that share a display name. The alpha shared-model adapter rejected the rifle scope's environment material. The isolated model-only candidate `55d6f880` on Shared `654c9446` exported Boone's equipped assembly through the shared document. All 18 mesh occurrences, 44 embedded images, 44,007 indexed triangle corners and five joint palettes matched the existing GLB writer. Khronos Validator reported zero errors or warnings. The portable PBR conversion approximates the original reflection cube. The full app build, native Actors export, clip transfer and Blender remain open. [Alpha playback evidence](TestOutput/viewer-revision2-20261210/boone-export-qualification-b2dde067/RESULT.md) and [model-only candidate comparison](TestOutput/viewer-revision2-20261210/boone-export-qualification-b2dde067/skin-root-candidate/RESULT.md).
3. **NIF model previews and thumbnails in Explore > Assets are accepted on nine plugin-game rows only, each from a few models.** Blocks: Since November 23 the Mesh cells of Morrowind, Oblivion, Fallout 3 and New Vegas on PC and of Fallout 3 and New Vegas on Xbox 360 are Yes, since November 24 that of the original data of Oblivion Remastered, and since December 1 those of the Morrowind install CDs and Construction Set discs, each accepted from a few models checked in the app; on eight more plugin-game rows and on the New Vegas Xbox 360 memory-dump row the Mesh rating is Partial. Since October 27 Explore > Assets previews a selected NIF in the native viewer, draws its gallery thumbnail and plays the KF animations of its model folder. Since November 16 a model whose parts blend other than by ordinary alpha (additive or multiplying, as some Fallout 3 refuse piles are) gets a thumbnail over a stated gray backdrop, the thumbnails of models with built-in animation are saved, and raw models take a brighter preview light; the gray backdrop thumbnails were seen in the app on November 23, the saved thumbnails of models with built-in animation on Morrowind and Oblivion only, and the preview light has not been judged. Takes: Acceptance on the other games and their console releases, more models on the accepted builds, and checking the new preview light in the app.
4. **Among the plugin games, actors assemble only for Morrowind, Oblivion, Fallout 3, New Vegas and Skyrim (Special Edition checked on two actors only) and, since November 23, for Fallout 4 and Fallout 76 in their stored bind pose, while Fallout 3 and New Vegas draw placed NPCs on the map, as does, since November 23, the Maps 3D view of a Fallout 4 or Fallout 76 master opened alone (neither yet looked at in the app for Fallout 4 or Fallout 76).** Blocks: Skyrim Xbox 360's and Starfield's NPC construction cells are No for lack of actor assembly. Fallout 4 and Fallout 76 are Partial. The exact Windows alpha captured original Piper and Duchess with their baked FaceGen heads, skin and outfits in bind pose. It also verified their original interior placements through the Maps actor scene service. Interactive appearance and animation still need acceptance. Morrowind's actors are drawn from their body parts since November 17 (Partial on PC, seen in scripted runs of the app; on Xbox drawn as on PC but not yet looked at in the app, and still No). Skyrim Special Edition's actors are checked on two actors only, each as a still thumbnail from the command line. The maps of Morrowind, Oblivion, Skyrim, Starfield and the memory dumps show no NPCs; since November 23 the Maps 3D view of a Fallout 4 or Fallout 76 master opened alone draws placed NPCs (in code and an opt-in test, not yet looked at in the app). Takes: Skyrim Special Edition parity for the original-release actor path; Morrowind's weapons at rest, carried lights and animation; and Fallout 4's face customization. Oblivion's placed actors already assemble, so its map could draw them first.
5. **Quest scripts and quest browsing.** Blocks: Fourteen Records cells are Yes: seven since November 23 (Morrowind, Oblivion and the original data of Oblivion Remastered, Fallout 3 on PC, and New Vegas on PC, Xbox 360 and PS3), three since November 24 (Morrowind on Xbox, Fallout 3 on Xbox 360 and the New Vegas memory dumps), one since December 1 (Fallout Tactics on Steam) and three since December 2 (Daggerfall on Steam and the original release of Skyrim on PC and Xbox 360). Quest stage result scripts were shown in the GUI for no game until November 16, when the Records view began to show them beside the log text for Oblivion, Fallout 3 and New Vegas (723 of New Vegas's 1,028 quest stages have one, 789 of Fallout 3's 832); that view was looked at in the app and accepted on November 23. Skyrim, Fallout 4 and Fallout 76 keep theirs in Papyrus fragments named in VMAD, which the Records view decodes and shows since November 17 (seen in the app on Skyrim and, on December 2, Fallout 4); since November 29 a fragment row there opens its decompiled script (seen on Skyrim on November 30). Until the same day the Quest picker listed a topic under one quest only, hiding 19% (New Vegas), 29% (Fallout 3) and 41% (Oblivion) of lines, and showed no lines for Fallout 4 and Fallout 76; it now lists a shared topic under each of its quests and gives those games' responses their topic's quest, as Skyrim's take theirs since October 27 (not yet looked at in the app). Takes: Checking the Quest picker in the app, and the quest log text of Skyrim Special Edition and Fallout 76.
6. **Record views for Skyrim, Fallout 4 and Fallout 76.** Blocks: Since November 30 Skyrim's weapons, armor, AI packages and topics read Skyrim's own fields instead of New Vegas's views and its NPC\_ view its level rows and hair color, and since November 21 its quests their own priority, flags, type, stages and objective text (Skyrim has no CREA record); these views were accepted in the app on December 2 for the original release on PC and Xbox 360, and Special Edition has them in tests only. Oblivion's NPC\_, CREA, WEAP, ARMO, QUST, PACK and DIAL views read Oblivion's own fields since November 20, and Morrowind's characters, creatures, weapons, armor and topics their own since November 16, both accepted in the app on November 23; Fallout 4 and Fallout 76 read their own QUST, WEAP, ARMO and NPC\_ fields since November 11 and their own PACK and DIAL fields since November 20 (neither game has a CREA record). Since November 30 the decoder walks the arrays nested in a record, so the quest log entries (QUST CNAM) of Skyrim, Fallout 4 and Fallout 76 show their text: seen in the app on December 2 on the original Skyrim (PC and Xbox 360) and on Fallout 4, and on December 11 for Skyrim Special Edition Unbound and Fallout 76 Early Warnings. VMAD script data shows since November 17, and since November 29 its script and fragment rows open the decompiled script. Starfield decodes 121 record types (115 until December 17, when NPC_, INFO and four more joined); its views are not written. Takes: The original Skyrim Special Edition Unbound quest log passed in Records at Bethesda `268f3509` on Shared `3a54ec79`. Check the other Skyrim Special Edition record views, the corrected edition label and Fallout 4 weapon and armor names. The exact Bethesda `92036b4a` package on Shared `009448eb` matched all 15 original Fallout 76 Early Warnings objectives and all 13 stage log entries in native Records and the CLI. [Fallout 76 native Records receipt](TestOutput/viewer-revision2-20261210/shared-explore-adoption/combined-92036b4a/fallout76-native/RESULT.md).
7. **Console builds beyond New Vegas on Xbox 360.** Blocks: Fallout 3 Xbox 360 and New Vegas PS3 account for two of the Unknown cells. Both still need original saves. Textured actor GLB exports passed for the tested Oblivion and Fallout 3 Xbox 360 actors and New Vegas PS3 actor. Oblivion Xbox 360 produced a static export with zero skin bindings. The original Steam PC control exported the same actor with eight skin bindings. Adding the original New Vegas PS3 FaceGen archive supplied all ten EGM companions requested by Boone's assembly. All three builds still need native Actors checks. The Morrowind Xbox models stored only as X files draw since c2df08e6e but stand still (their KF is not bound); the baked maps are read since 670a9bfa1 but not yet shown in the app. Takes: For Xbox 360: a reader for the packed skin streams of Oblivion's skinned models, and Skyrim's objects checked up close (since November 29 Skyrim's and Oblivion's split dialogue records merge and Oblivion's exterior cells sit in their worlds; since December 1 Oblivion's XDDO/XDDC textures are rebuilt into PC DDS and since December 2 its static packed models are read, both seen in the app on December 2 and 3; since December 3 and 4 Skyrim's version five DDX textures and packed geometry are read, and on December 9 its land was seen textured in the 3D view); for Morrowind on Xbox, the X files' motion and the baked maps shown in the app; for New Vegas on PS3, checking its models and its 3D world in the app (its 2D map was seen on December 3) (its 3PZO textures are rebuilt since November 20, and since November 29 its vertex colors are read in the PS3 order).
8. **World fidelity.** Blocks: Keeps the Skyrim, Fallout 3, Fallout 4, Daggerfall and Fallout: Brotherhood of Steel World cells at Partial (Oblivion's are Yes where its data is read, though its fire particles are not drawn yet). Takes: The flat plane beyond the display bound and on CELL-less grids, Daggerfall's wilderness away from locations, memory budgets for two Brotherhood of Steel levels, Oblivion's fire particles, and Fallout 4 materials and collision.
9. **Several classic games still have gaps in dialogue navigation.** Blocks: Redguard shows every menu of the game (150, and 46 in the demo) with each answer followed to its end under its conditions, not yet looked at in the app; lines its scripts speak outside a menu are only in the scripts. Brotherhood of Steel shows flat lines. In Shadowkey, Dialogue follows exact callbacks inside a menu script and shows page variants, conditions and stored actions. Cross-script transitions remain source statements. Oblivion PSP's Dialogue tab can follow stored choices in the post-alpha source. Fallout Tactics shows mission speech in order. Fallout and Fallout 2 link script records, their authored MSG files and scripted conversations. Battlespire can step through its talk tables. Takes: Look at the Redguard conversations in the app and replay the PSP choices on the combined Shared Explore pin. Qualify Shadowkey on the combined pin after its adapter lands there.
10. **Animation formats and playback.** Blocks: Original-release Skyrim .hkx plays only on actors in the actor viewer; Special Edition .hkx plays only from two qualified actor starts, with the actor's inputs frozen (one ten-second sequence captured from the command line, not compared with the game); Fallout 4 and Fallout 76 .hkx and Starfield .af are not read; Oblivion, Fallout 3 and New Vegas actors play their base idle in Data > Actors with the root held, since November 16 (seen in the app on the original data of Oblivion Remastered, whose NPC construction cell is Yes since November 24), since November 23 Redguard's Actors tab plays a chosen authored animation group (in code; its playback has not been checked in the app), and other games' actor previews hold one static pose; classic sprite animations play since November 16, Fallout FRMs and Battlespire BSI images at the rate their files store, since November 17 Daggerfall's animated textures and riding pictures at the rates FALL.EXE gives them, and the others at our rate, because those games' timers are not read (seen in the app for Battlespire's BSI images on November 17 and Daggerfall's TEXTURE.176 on November 23 and 24, each accepted with its Mesh cell; the others not yet looked at in the app). Takes: Full playback for Special Edition .hkx, readers for Fallout 4 and Fallout 76 .hkx and for Starfield .af, Havok playback in Model Tools, animated actor previews for the other games, and checking classic sprite playback in the app.
11. **Installer disc coverage.** Blocks: The original Fallout Tactics CD set mounts in place through Disc 1. Records, Dialogue and the mission01 2D map opened in the exact Windows build. For the ten other PC installer discs, the app reads nine sets of cabinets. The Knights of the Nine disc uses self-extracting installers the app cannot read. The Redguard demo and Arena floppy install paths have code and test coverage. Takes: Open the remaining original builds in Explore and verify their available workflows. For the cabinet-based discs, compare the extracted installs with their retail counterparts. Add a reader for the Knights of the Nine installers.

<!-- compat-matrix:end -->

## Installation

### Pre-built Releases

Download from [Releases](https://github.com/slfx77/bethesda-multitool/releases):

| Platform          | Download                                   |
| ----------------- | ------------------------------------------ |
| Windows GUI       | `BethesdaMultitool-Windows-GUI-x64.zip`    |
| Windows CLI       | `BethesdaMultitool-Windows-CLI-x64.zip`    |
| Linux CLI         | `BethesdaMultitool-Linux-CLI-x64.tar.gz`   |
| Audio Transcriber | `BethesdaAudioTranscriber-Windows-x64.zip` |

### Build from Source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) selected by
`global.json` (10.0.401 or a later patch in the 10.0.4xx feature band), and PowerShell 7
for the coordinated build wrapper.

The current development branch references **Multitool.Shared (Foundation) as a pinned private
Git submodule** under `shared/Multitool.Shared`. It is not yet distributed as a NuGet package.
Building this branch requires access to `slfx77/Multitool.Shared`; a public clone alone is not
sufficient. DDXConv remains a separate public submodule. Keep both at the commits recorded by
this repository. The intended public dependency is the future Foundation NuGet package.

```bash
# Authenticate with an account that can read Multitool.Shared, then clone both pinned dependencies.
git clone --recursive https://github.com/slfx77/bethesda-multitool.git
cd bethesda-multitool
# Existing clones: git submodule update --init --recursive
```

On **Windows**, build everything in `BethesdaMultitool.slnx` — GUI, CLI, companion apps, and tests:

```powershell
# Full selects all GUI targets; AnalyzerProfile Full runs the CI analysis gate.
pwsh -NoProfile -File tools/scripts/build.ps1 -Full -AnalyzerProfile Full
dotnet test --project tests/BethesdaMultitool.Tests/BethesdaMultitool.Tests.csproj -c Release -p:AnalyzerProfile=Full -p:Platform=x64 --no-build

# Run the GUI
dotnet run --project src/BethesdaMultitool -f net10.0-windows10.0.19041.0

# Run the CLI
dotnet run --project src/BethesdaMultitool -f net10.0 -- --help
```

On **Linux / macOS**, build the CLI only. The solution contains WinUI 3 projects whose
`net10.0-windows…` target MSBuild cannot evaluate off Windows (`NETSDK1100`), and `-f net10.0` alone
does not stop it trying — so scope to the project and pass `-p:BuildTestsOnly=true`, which collapses
the target frameworks to `net10.0`:

```bash
dotnet build src/BethesdaMultitool/BethesdaMultitool.csproj -c Release -p:BuildTestsOnly=true -p:AnalyzerProfile=Full -f net10.0
dotnet run --project src/BethesdaMultitool -c Release -p:BuildTestsOnly=true -f net10.0 -- --help
```

For normal local iteration, `pwsh -NoProfile -File tools/scripts/build.ps1` uses the
`Development` analyzer profile and omits the GUI. `-AnalyzerProfile Fast` explicitly skips
build analysis. Keep the same profile, configuration, and platform for restore, build, and
`--no-build` test commands; each analyzer profile has its own output tree. CI and publishing
require `Full`. See [analyzer profiles](shared/Multitool.Shared/docs/analyzer-profiles.md).

The native runtime bridge fixtures run separately with
`pwsh -NoProfile -File tools/scripts/test-runtime-bridges.ps1`. They require Visual Studio C++
build tools and use synthetic inputs only. Pass `-PlatformToolset v143` for Visual Studio 2022;
the projects otherwise use v145. CI runs these five fixtures alongside the managed tests.

CI currently runs only for trusted `main`/`develop` pushes or manual runs on those branches.
Before a hosted run, publish the exact recorded DDXConv and Foundation commits to their
respective repositories, then configure this repository's Actions secret
`MULTITOOL_SHARED_SSH_KEY` with the private half of a **read-only SSH deploy key registered
on `slfx77/Multitool.Shared`**. The ordinary Actions `GITHUB_TOKEN` cannot read a different
private repository. The checkout action uses the deploy key only for Foundation and does
not persist it in Git configuration. Missing
credentials or unpublished pins fail the build; they do not turn the quality gate into a skip.

Pull requests do not receive private Foundation source or run these workflows. After a
maintainer reviews and integrates a change into a trusted branch, CI builds the Windows GUI,
CLI, companion apps and tests, and checks the Linux CLI. The publish-layout workflow also
validates packaging, but does not upload application binaries or create releases. Tagged
releases and binary distribution remain disabled until the Foundation package is available
and a release is deliberately prepared.

## Usage

### GUI Mode (Windows)

Launch without arguments for the GUI, or auto-load a file:

```bash
BethesdaMultitool.exe
BethesdaMultitool.exe path/to/dump.dmp
```

**Explore** shares one source across Data, Maps, and Assets. The sidebar also retains Archive Browser and Model Tools, independent Recovery tools (File Carver, Game Repacker, DDX conversion, and DMP to ESM), and Batch Dump Analysis. Diagnostics and Settings are in the footer. See [shared Explore adoption and acceptance](docs/shared-explore-adoption.md) for source-selection behavior, verification commands, and current limits.

### CLI Mode

```bash
# Carve files from a memory dump (the default command — no subcommand)
BethesdaMultitool dump.dmp -o output -t ddx xma nif

# Analyze a memory dump's structure (-s also writes a GECK-style semantic report)
BethesdaMultitool analyze dump.dmp -o report.txt -s geck-report.txt

# Convert Xbox 360 ESM to PC format
BethesdaMultitool esm convert Sample/ESM/360_final/FalloutNV.esm -o FalloutNV.pc.esm

# Rebuild a loadable plugin from an Xbox 360 crash dump (overlays a PC master)
BethesdaMultitool dmp to-esm dump.dmp --pc-esm FalloutNV.esm -o Recovered.esp

# Convert Xbox 360 NIF to PC format
BethesdaMultitool convert-nif mesh.nif -o output/

# Browse dialogue by NPC
BethesdaMultitool dialogue npc dump.dmp CraigBoone

# Render a worldspace heightmap
BethesdaMultitool world heightmap FalloutNV.esm -o map.png -w WastelandNV

# Inspect a save game
BethesdaMultitool save info savegame.fos

# Force CLI mode on Windows (otherwise defaults to GUI)
BethesdaMultitool --no-gui dump.dmp -o output
```

## Audio Transcriber

The **Bethesda Audio Transcriber** is a standalone WinUI 3 application for browsing and transcribing Fallout: New Vegas voice files. It is provided as a precompiled download in [Releases](https://github.com/slfx77/bethesda-multitool/releases).

### What it does

- Loads WAV, Ogg Vorbis and XMA voice files from Bethesda BSA and BA2 archives
- Plays back voice lines with an integrated audio player
- Transcribes speech to text using [Whisper.net](https://github.com/sandrohanea/whisper.net) (OpenAI Whisper, runs locally), one line at a time or as a multi-threaded batch run with live progress
- Cross-references voice files against the ESM to display speaker names, quest context, and existing subtitle text
- Offers a review pass over Whisper output — Approve, Reject (revert to the ESM subtitle), or Dismiss each line, with suspected-typo flags loaded from a `.fnvreview.json` sidecar
- Exports finished transcriptions to CSV or to a plain-text report grouped by quest and speaker
- Saves transcription projects for incremental work across sessions

### Getting started

1. Download and extract `BethesdaAudioTranscriber-Windows-x64.zip` from [Releases](https://github.com/slfx77/bethesda-multitool/releases)
2. Launch `BethesdaAudioTranscriber.exe`
3. Point it at a Fallout: New Vegas `Data` directory containing voice BSA files (e.g., `Fallout - Voices1.bsa`)
4. The app parses all voice archives, cross-references with `FalloutNV.esm` if present, and presents a browsable playlist

### Transcription

- The app never downloads anything. By default it loads whisper.cpp's `ggml-base.en.bin` (147,964,211 bytes, from the Hugging Face repository `ggerganov/whisper.cpp`) from `%LocalAppData%\BethesdaAudioTranscriber\models\`; put the file there, or use **Choose model file** in the Voice Files view to load another GGML model file. The choice is kept across runs
- A file named `ggml-base.en.bin` must be the published file: one whose size or SHA-256 (`a03779c86df3323075f5e796cb2ce5029f00ec8869eee3fdfb897afe36c6d002`) differs is refused, and nothing is loaded in its place. A model file with another name is identified by its own SHA-256
- Each Whisper transcription records the model's file name, SHA-256 and size, never its location on disk; transcripts and CSV/text exports carry no local model path
- Audio is resampled to 16kHz mono before transcription
- Transcriptions persist across sessions as `.fnvtranscript.json`, saved outside the game: nothing is ever written into the Data directory. By default they go under `%LOCALAPPDATA%\BethesdaAudioTranscriber\Transcripts\`, mirroring the Data directory's full path (drive letter first). A file that an earlier version left in a Data directory is still read, and is never changed or deleted — move it to the new location to keep using it
- Voice files with existing ESM subtitles (NAM1) are shown alongside Whisper transcriptions for comparison

### Requirements

- Windows 10 (build 17763+) or later
- The self-contained build includes .NET and Whisper. Whisper requires the Microsoft Visual C++ v14 Redistributable for x64. [Microsoft downloads](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist/)
- FFmpeg decodes Xbox 360 `.xma` and PC Ogg Vorbis voices before playback or transcription. Put `ffmpeg.exe` on PATH or in `C:\ffmpeg\bin\`. WAV playback works without FFmpeg. [External dependencies](#ffmpeg-compressed-audio)
- A Whisper GGML model file on this computer: `ggml-base.en.bin` in `%LocalAppData%\BethesdaAudioTranscriber\models\`, or another model file chosen in the app

## ESM Conversion

The ESM converter handles Xbox 360 to PC format conversion for Fallout 3 / New Vegas plugins:

- **Endian conversion**: Record/subrecord headers and data fields (hybrid big/little-endian)
- **Split INFO merging**: Xbox 360's split dialogue records merged to match PC format
- **Schema-driven**: Field types defined in `SubrecordSchemaRegistry` for correct byte-swapping
- **GECK compatible**: Output loads in the Garden of Eden Creation Kit

Conversion is built on the 24-byte TES4-era record/GRUP framing, so it covers the Fallout 3 / New Vegas generation. Reading — as opposed to converting — is much broader; see [Format Support](#format-support).

## DMP → ESM Reconstruction

`dmp to-esm` rebuilds a loadable ESM/ESP plugin out of an Xbox 360 crash dump, recovering game data from a build that may never have shipped a plugin you can read directly. A two-pass planner settles every decision before a byte is written: per-record dispositions and cell-child verdicts, actor merge/move policy, duplicate-actor merging, override-door cloning, persistent-cell reparenting, dialogue exit-topic relinking, navmesh NVCI/NVEX reconstruction, and leveled-spawn recovery. `report validate` and `report consistency` sanity-check the result field by field and across builds.

## Script Decompiler

Decompiles game script bytecode back to readable source across engines:

- **ObScript** (SCDA subrecords): full New Vegas opcode coverage, reused for Fallout 3 (which adds its own retail-derived condition map), plus Oblivion
- **Papyrus** (`.pex`): Skyrim, Fallout 4, and Fallout 76 compiled-script decompilation and disassembly
- Cross-script variable resolution via SCRO/SCRV reference chains
- FormID to EditorID resolution for human-readable output
- Semantic comparison between original SCTX source and decompiled output

## Developer Tools

Standalone CLI tools for format analysis and debugging. These are not included in precompiled releases — build from source with `dotnet run --project tools/<name>`.

| Tool                     | Description                                                                                                                       |
| ------------------------ | --------------------------------------------------------------------------------------------------------------------------------- |
| `tools/EsmAnalyzer`      | Niche ESM/DMP debugging: GRUP structure, WRLD OFST streaming, land/heightmap export, worldmap visualization, dump script analysis |
| `tools/NifAnalyzer`      | NIF mesh structure inspection, vertex/geometry comparison, skin partition and Havok physics debugging                             |
| `tools/TextureAnalyzer`  | DDX/DDS texture analysis, decompression, block map visualization, format conversion                                               |
| `tools/EgtAnalyzer`      | FaceGen EGT texture analysis                                                                                                      |
| `tools/PdbAnalyzer`      | PDB symbol analysis, struct layout generation, function extraction                                                                |
| `tools/RttiScanner`      | RTTI and operator-new extraction from raw binaries                                                                                |
| `tools/TerrainAnalyzer`  | Terrain and heightmap analysis and visualization                                                                                  |
| `tools/SignatureScanner` | File signature scanning utilities                                                                                                 |
| `tools/EsmSchemaGen`     | Generates per-game C# record schemas from xEdit `wbDefinitions*.pas` (feeds the multi-game reader)                                |
| `tools/ShaderProbe`      | Extracts and probes the FNV `shaderpackage.sdp` for renderer-parity analysis                                                      |

```bash
# ESM structure and comparison (main app)
dotnet run --project src/BethesdaMultitool -f net10.0 -- esm stats FalloutNV.esm
dotnet run --project src/BethesdaMultitool -f net10.0 -- esm semdiff converted.esm pc_reference.esm -t NPC_
dotnet run --project src/BethesdaMultitool -f net10.0 -- archive find archive.bsa "*.nif"

# Niche ESM/DMP debugging
dotnet run --project tools/EsmAnalyzer -c Release -- grups FalloutNV.esm
dotnet run --project tools/EsmAnalyzer -c Release -- dmp scripts list dump.dmp

# NIF structure analysis
dotnet run --project tools/NifAnalyzer -f net10.0 -- info mesh.nif

# Texture analysis
dotnet run --project tools/TextureAnalyzer -- info texture.ddx
```

## Project Structure

Abridged — only the larger subsystems are shown.

```
src/BethesdaMultitool/
├── App/                     # WinUI 3 GUI (Windows only)
│   ├── Controls/            #   WorldView3D (Direct3D 12 viewer), WorldMap, markers, cell lists
│   ├── Dialogs/             #   Shared dialogs (shortcuts, dependencies, load order)
│   ├── HexViewer/           #   Virtual-scrolling hex editor + minimap
│   ├── Helpers/             #   Tree builders, display helpers
│   ├── Models/              #   Session state, view models
│   └── Tabs/                #   SingleFile (Data Explorer), BsaExtractor, NifConverter,
│                            #   DdxConverter, Repacker, DmpToEsmConverter, BatchMode, Diagnostics
├── CLI/                     # Cross-platform CLI commands, render/export pipelines
├── Core/                    # Format and analysis libraries
│   ├── Carving/             #   File signature detection and extraction
│   ├── Formats/
│   │   ├── Bsa/             #   BSA + BA2 archive parsing and extraction
│   │   ├── Ddx/ Dds/ Png/   #   Texture parsing and conversion
│   │   ├── Esm/             #   Plugin parsing, conversion, planning/writing, runtime readers
│   │   ├── Nif/             #   Mesh parsing, conversion, and the Direct3D 12 render stack
│   │   ├── Papyrus/         #   PEX parsing, disassembly, decompilation
│   │   ├── SaveGame/        #   Fallout 3/NV save game (FOS/FXS/STFS) parsing
│   │   ├── SpeedTree/       #   SpeedTree (.spt) geometry and wind
│   │   ├── Tes3/            #   Morrowind's flat record stream
│   │   ├── Xma/ Lip/ Bik/   #   Audio, lip sync, and video
│   │   └── Menus/ Xui/ Xdbf/ Subtitles/
│   ├── Games/               #   Per-game profiles and detection
│   ├── Minidump/            #   Xbox 360 minidump parsing and RTTI
│   ├── Pdb/                 #   PDB symbol resolution
│   ├── Repack/              #   Xbox 360 install → PC install repacking
│   ├── RuntimeBuffer/       #   Runtime string/pointer analysis
│   ├── Semantic/            #   Format-agnostic ESM/DMP/ESP loading
│   ├── VersionTracking/     #   Cross-build change tracking
│   ├── Vfs/                 #   Layered loose-file + archive virtual filesystem
│   ├── WorldData/           #   Worldspace, terrain, and map data
│   └── Utils/               #   Binary utilities

src/BethesdaAudioTranscriber/  # Whisper-based voice file transcriber (WinUI 3)
src/BethesdaRendererProfiler/  # 3D renderer profiling harness (WinUI 3)
src/BethesdaMap2DProfiler/     # 2D map profiling harness (WinUI 3)
src/DDXConv/                   # DDX conversion library (submodule)

tools/
├── EsmAnalyzer/             # Niche ESM/DMP debugging
├── NifAnalyzer/             # NIF structure inspection and comparison
├── TextureAnalyzer/         # DDX/DDS texture analysis
├── EgtAnalyzer/             # FaceGen EGT texture analysis
├── PdbAnalyzer/             # PDB symbol analysis and struct layout generation
├── RttiScanner/             # RTTI / operator-new extraction
├── TerrainAnalyzer/         # Terrain/heightmap analysis
├── SignatureScanner/        # File signature scanning
├── EsmSchemaGen/            # Per-game record schema generation from xEdit definitions
├── ShaderProbe/             # FNV shaderpackage.sdp extraction and probing
└── Shared/                  # Shared CLI strings library
```

## External Dependencies

Some features require external tools. The GUI shows a notification on startup if any are missing.

### FFmpeg (compressed audio)

[FFmpeg](https://www.ffmpeg.org/download.html) decodes the Ogg Vorbis dialogue voices in the PC releases of Fallout 3 and Fallout: New Vegas, including playback in Explore > Data > Dialogue. Install `ffmpeg` on PATH, or put `ffmpeg.exe` in `C:\ffmpeg\bin\` on Windows, then restart the app. Dialogue still resolves matching voice files and can export their original bytes when FFmpeg is unavailable.

FFmpeg also decodes Xbox 360 XMA to WAV. The Game Repacker uses FFmpeg for MP3 and Ogg encoding and requires a build with `libmp3lame` and `libvorbis`.

For original Fallout 3 and New Vegas Ogg voices in Dialogue, put both `ffmpeg.exe` and `ffprobe.exe` on PATH. Restart Bethesda Multitool after changing PATH.

### WebView2 Runtime (3D model viewer)

The Actors and Model Tools 3D model viewers host [@google/model-viewer](https://github.com/google/model-viewer) in a WebView2 control, which needs the machine-wide Microsoft Edge WebView2 Runtime. It ships with Windows 11 and current Windows 10, so this is normally already present.

## Documentation

- [Xbox 360 ESM Format](docs/Xbox_360_ESM_Format.md) - ESM binary format and hybrid endianness
- [DDX Format](docs/Xbox_360_DDX_Format.md) - DDX texture format documentation
- [PDB Runtime Structures](docs/PDB_Runtime_Structures.md) - Gamebryo runtime struct layouts
- [Script Bytecode Format](docs/PDB_Script_Bytecode_Format.md) - ObScript SCDA bytecode format
- [Acronyms](ACRONYMS.md) - Glossary of the four-character record types and abbreviations used throughout
- [Changelog](CHANGELOG.md)

## License

Zero-Clause BSD (0BSD) - See [LICENSE](LICENSE) for details.

### Third-Party Components (included in repository)

| Component                                                                                                                                  | License                                                                       | Usage                                                                  |
| ------------------------------------------------------------------------------------------------------------------------------------------ | ----------------------------------------------------------------------------- | ---------------------------------------------------------------------- |
| [DDXConv](https://github.com/GamesPastOrg/DDXConv)                                                                                         | [MIT](https://github.com/GamesPastOrg/DDXConv/blob/master/LICENSE)            | DDX to DDS texture conversion (forked, built-in)                       |
| [NifSkope nif.xml](https://github.com/fo76utils/nifskope)                                                                                  | [BSD-3-Clause](https://github.com/fo76utils/nifskope/blob/develop/LICENSE.md) | NIF format schema (embedded)                                           |
| [Xenia](https://github.com/xenia-project/xenia)                                                                                            | [BSD-3-Clause](https://github.com/xenia-project/xenia/blob/master/LICENSE)    | Xbox 360 texture tiling code (in DDXConv)                              |
| [fo76utils](https://github.com/fo76utils/fo76utils)                                                                                        | [MIT](https://github.com/fo76utils/fo76utils/blob/master/LICENSE)             | BA2 archive parser + BTD terrain reader (re-implemented)               |
| [@google/model-viewer](https://github.com/google/model-viewer)                                                                             | [BSD-3-Clause](https://github.com/google/model-viewer/blob/master/LICENSE)    | 3D NPC model viewer (bundled in GUI)                                   |
| [OpenTESArena](https://github.com/afritz1/OpenTESArena)                                                                                    | [MIT](https://github.com/afritz1/OpenTESArena/blob/master/LICENSE.txt)        | Arena codecs, image/animation/map decoders and FLIC (ported)           |
| [daggerfall-unity](https://github.com/Interkarma/daggerfall-unity)                                                                         | [MIT](https://github.com/Interkarma/daggerfall-unity/blob/master/LICENSE)     | Daggerfall format decoders via DaggerfallConnect (ported)              |
| [falltergeist/dat-unpacker](https://github.com/falltergeist/dat-unpacker)                                                                  | MIT                                                                           | Fallout DAT1 LZSS decompression (ported)                               |
| [RGUnity/redguard-file-exporter](https://github.com/RGUnity/redguard-file-exporter)                                                        | [MIT](https://github.com/RGUnity/redguard-file-exporter/blob/master/LICENSE)  | Redguard ROB archive structure (ported)                                |
| [twogood/unshield](https://github.com/twogood/unshield)                                                                                    | [MIT](https://github.com/twogood/unshield/blob/master/LICENSE)                | InstallShield 5 cabinet reading (ported)                               |
| [libacm](https://github.com/markokr/libacm)                                                                                                | ISC                                                                           | Interplay ACM audio decoder for Fallout 1/2 (ported)                   |
| [zlib contrib/blast.c](https://github.com/madler/zlib/blob/develop/contrib/blast/blast.c)                                                  | [zlib](https://github.com/madler/zlib/blob/develop/LICENSE)                   | PKWARE DCL "implode" decoder for Daggerfall's CD `PACKED.DAT` (ported) |
| [Rasetsuu/blendergranny](https://github.com/Rasetsuu/blendergranny), [Stitchuuuu/granny-ro-js](https://github.com/Stitchuuuu/granny-ro-js) | MIT                                                                           | Granny 2 Oodle0 decompression (via AweMultitool)                       |
| [carbonenginejs/format-gr2](https://github.com/carbonenginejs/format-gr2)                                                                  | MIT                                                                           | Granny 2 Oodle1 decompression (via AweMultitool)                       |
| [Arbos/nwn2mdk](https://github.com/Arbos/nwn2mdk)                                                                                          | Boost 1.0                                                                     | The Oodle1 algorithm format-gr2 ports (`gr2_decompress.cpp`)           |

## Acknowledgments

### Tools & Libraries

- [Vortice.Windows](https://github.com/amerkoleci/Vortice.Windows) - Direct3D 12 + DXGI bindings for GPU rendering (MIT)
- [SharpGLTF](https://github.com/vpenades/SharpGLTF) - glTF/GLB model export (MIT)
- [Spectre.Console](https://github.com/spectreconsole/spectre.console) - CLI output formatting (MIT)
- [System.CommandLine](https://github.com/dotnet/command-line-api) - CLI argument parsing (MIT)
- [Magick.NET](https://github.com/dlemstra/Magick.NET) - Image processing (Apache-2.0)
- SixLabors.ImageSharp 3.1.12 provides image processing under the [Six Labors Split License](LICENSES/nuget/sixlabors.imagesharp/3.1.12/LICENSE).
- [BCnEncoder.Net](https://github.com/Nominom/BCnEncoder.NET) - Block compression encoding (MIT)
- [Whisper.net](https://github.com/sandrohanea/whisper.net) - Speech-to-text transcription (MIT)
- [NAudio](https://github.com/naudio/NAudio) - Audio playback and resampling (MIT)
- [xunit](https://github.com/xunit/xunit) - Unit testing (Apache-2.0)
- [microsoft/microsoft-pdb](https://github.com/microsoft/microsoft-pdb) - PDB format and cvdump tool (MIT)
- [wbenny/pdbex](https://github.com/wbenny/pdbex) - PDB struct layout extraction (MIT)
- [0dinD/ghidra](https://github.com/0dinD/ghidra) - VMX128 PowerPC SLEIGH definitions for Ghidra

### Format References

- [xEdit / TES5Edit](https://github.com/TES5Edit) - ESM format documentation
- [fo76utils/NifSkope](https://github.com/fo76utils/nifskope) - NIF format documentation (BSD-3-Clause)
- [GamesPastOrg/DDXConv](https://github.com/GamesPastOrg/DDXConv) - DDX texture conversion (MIT, Copyright 2026 Kran)

### Classic-format references

Support for the pre-Morrowind and spin-off catalog (Arena, Daggerfall, Battlespire,
Redguard, Fallout, Fallout 2, Fallout Tactics, the cancelled Van Buren, and Fallout:
Brotherhood of Steel) builds on the following community work. Code is
ported only from permissively-licensed projects, with the upstream source named in a
header comment on every ported file and the license text in
[THIRD_PARTY_LICENSES](THIRD_PARTY_LICENSES). Everything else is used strictly as
written documentation — no code from those projects is present here.

The Asset Browser also borrows two UI-framework-independent helpers from this project's
sister app [JimmyPCTool / AweMultitool](https://github.com/slfx77/JimmyPCTool):
its latest-only job guard and its gallery thumbnail scaler. The map pane's 2D-level
seam, the CD-image reader (`archive` on .iso / .cue+.bin, with Redbook tracks as WAV) and the
XDVDFS reader (the original Xbox and Xbox 360 disc filesystem, which mounts Fallout: Brotherhood of
Steel's Xbox release and a full Xbox 360 redump) come from the other sister app,
[NeversoftMultitool](https://github.com/slfx77/NeversoftMultitool). The Granny 2 reader that
decodes Van Buren's character meshes is ported from AweMultitool too, with its own upstream chain
(blendergranny + granny-ro-js for Oodle0, CarbonEngineJS format-gr2 and nwn2mdk for Oodle1 — MIT and
Boost 1.0, every notice reproduced in the ported files).

**Ported (permissive):**

- [OpenTESArena](https://github.com/afritz1/OpenTESArena) - Arena compression codecs and image decoders (MIT)
- [daggerfall-unity](https://github.com/Interkarma/daggerfall-unity) - Daggerfall decoders via its DaggerfallConnect API layer (MIT)
- [falltergeist/dat-unpacker](https://github.com/falltergeist/dat-unpacker) - Fallout DAT1 LZSS (MIT)
- [RGUnity/redguard-file-exporter](https://github.com/RGUnity/redguard-file-exporter) - Redguard ROB archives and TEXBSI textures (MIT)
- [twogood/unshield](https://github.com/twogood/unshield) - InstallShield 5 cabinet reading (MIT)
- [kaitai_struct_formats](https://github.com/kaitai-io/kaitai_struct_formats) - `game/fallout_dat.ksy` structure cross-check (CC0-1.0)
- [libacm](https://github.com/markokr/libacm) - Interplay ACM audio (Fallout 1/2 speech, effects and music) (ISC)
- [zlib contrib/blast.c](https://github.com/madler/zlib/blob/develop/contrib/blast/blast.c) - PKWARE DCL "implode", the codec of Daggerfall's CD `PACKED.DAT` (zlib)
- [JimmyPCTool / AweMultitool](https://github.com/slfx77/JimmyPCTool) - Granny 2 (.gr2) container, type tree and model reader (MIT), with
  [Rasetsuu/blendergranny](https://github.com/Rasetsuu/blendergranny) + [Stitchuuuu/granny-ro-js](https://github.com/Stitchuuuu/granny-ro-js) (Oodle0, MIT)
  and [carbonenginejs/format-gr2](https://github.com/carbonenginejs/format-gr2) (MIT) / [Arbos/nwn2mdk](https://github.com/Arbos/nwn2mdk) (Boost 1.0) (Oodle1)

**Documentation only (not ported):**

- [ariscop/battlespire-tools](https://github.com/ariscop/battlespire-tools) - XnGine BSA and Battlespire format notes
- [fodev.net](https://fodev.net) - Fallout FRM, PRO, MAP and palette documentation
- [UESP](https://en.uesp.net) - Daggerfall, Battlespire and Redguard format articles
- Creative Voice File (`.VOC`) specification - the published block-type table and time-constant
  formula; the decoder here is clean-roomed from it
- [bigianb/bgda-explorer](https://github.com/bigianb/bgda-explorer) by Ian Brown, including its Fallout:
  Brotherhood of Steel support (commit abb93ea) - read as a format reference for Brotherhood of Steel level
  worlds, world textures, VIF meshes and the Xbox world layout. It has no top-level license: `bgtools/COPYING`
  is GPL-3.0, several WorldExplorer files are GPL-3.0-or-later (Copyright (C) 2012-2018 Ian Brown), and its
  newer Brotherhood of Steel files carry no license, so no code from it is present here. A separate dirty-room
  team read it only to write prose specifications; every fact BMT's level readers rely on was then
  independently re-derived and verified against the game's own data and executables (`SLUS_205.39`,
  `default.xbe`) by people who never opened it, and the readers are written from those verified
  specifications alone. Where it and the game disagree (for example the world scale, the Xbox palette order
  and the DDF slot roles), the game wins. See [docs/formats/bos-level-worlds.md](docs/formats/bos-level-worlds.md).

Fallout Tactics support is clean-roomed from prose format specifications: every
public Tactics tool is GPL-licensed and therefore incompatible with this project's
MIT license, so no Tactics code is derived from them.

**Original reverse engineering (no reference used):**

Three of these titles have no permissively-licensed reference at all, so their formats
were measured directly from the shipped data and every reader here is original work:

- **Fallout Tactics** - the `.mis` mission container, the self-describing `.ent`/`.chr`
  property bags, the `.zar` / `.til` / `.spr` art and the `.sav` save archive. The art and save
  layouts are read off our own decompilation of the game's `BOS.exe`; `kran27/FalloutTacticsTools`
  and the other public tools are GPL and were not consulted for code.
- **Van Buren** (cancelled Fallout 3, Dec 2003 prototype) - the `.grp` archive, `EEN2` entity
  records, `.stf` string tables and `B3D` mesh identification. `kran27/VanBurenTools` is GPL
  and was used as a behaviour reference only, never transliterated.
- **Fallout: Brotherhood of Steel** (2004, PS2 and Xbox) - the `.SDB` string database, the `.DDF`
  record store, the `.CLP` clump container, the VAG sound banks and the PS2 GS texture layout,
  decoded from the retail discs and our own decompilation of the game's executables
  (`SLUS_205.39`, `default.xbe`) with no reference of any kind. The sibling Snowblind engine
  tools do not describe this container family. The level worlds, world textures and meshes are the
  exception: their specification used bgda-explorer as a documentation reference (see above).
- **Bink video** (`.bik`, RAD Game Tools; Fallout Tactics and the Xbox Brotherhood of Steel disc) - an original clean-room
  decoder written from our own disassembly of the shipped `binkw32.dll` and verified byte-exact
  against ffmpeg's output frames; no FFmpeg code was read or ported.
