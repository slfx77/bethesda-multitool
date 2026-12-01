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
| `save`                                        | Inspect Fallout 3/NV save games — header, changed forms, player state, stats, STFS containers                                               |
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

Verified as of 2026-11-25 (the main branch, including the original-release Skyrim actor, voice and Havok work and two Special Edition actor stills).

Every game below can be browsed in the app, but no build has every feature yet. Fallout: New Vegas on PC and Xbox 360 comes closest: it draws the full world with placed actors, plays model animations in Model Tools, assembles actors with FaceGen heads and worn gear, steps through dialogue with Back and Forward on PC, with voice (on Xbox 360 the Dialogue tab showed no line from November 23 to build 70; a fix is committed, not yet seen in the app), and shows curated record views with script source. Fallout 3 and Oblivion on PC follow, with the gaps named in their cells. The classic games are strongest on maps: Arena, Battlespire, Redguard, every Oblivion PSP prototype and (2D by design) the Steam releases of Fallout, Fallout 2 and Fallout Tactics and the original Fallout and Fallout 2 CDs are Yes.

The biggest gaps are ranked below the table. In brief: Explore > Assets previews NIF models, draws their thumbnails and plays their animations since October 27; eleven 3D assets cells are Yes: seven accepted on November 23 (Morrowind, Oblivion, Fallout 3 and New Vegas on PC, Fallout 3 and New Vegas on Xbox 360, and the Daggerfall 1.0 CD), three on November 24 (the original data of Oblivion Remastered, the 1996 Daggerfall demos and Battlespire) and one on November 29 (the 1995 Daggerfall demos), each from a look at a few models, and the other builds are not accepted yet; among the plugin games, actors assemble only for Morrowind, Oblivion, Fallout 3, New Vegas and Skyrim (Special Edition checked on two actors only) and, since November 23, for Fallout 4 and Fallout 76 in their stored bind pose, while Fallout 3 and New Vegas draw placed NPCs on the map, as does, since November 23, the Maps 3D view of a Fallout 4 or Fallout 76 master opened alone (neither yet looked at in the app for Fallout 4 or Fallout 76); and ten Records cells are Yes: seven since November 23 (Morrowind, Oblivion and the original data of Oblivion Remastered, Fallout 3 on PC, and New Vegas on PC, Xbox 360 and PS3) and three since November 24 (Morrowind on Xbox, Fallout 3 on Xbox 360 and the New Vegas memory dumps): their records can be browsed, with the quest stage result scripts shown since November 16 (not in the memory dumps), and their presentation still needs polish.

Most console releases of the plugin games are only partly tested in the app: beside New Vegas on Xbox 360, Fallout 3 on Xbox 360 has its 3D assets and records accepted, New Vegas on PS3 its records, and the two Morrowind Xbox releases their records and dialogue. Ten PC installer discs keep their data in installer cabinets; since November 16 the app reads the cabinets of nine of them (the Knights of the Nine disc's self-extracting installers are not read). Extracting them with `archive extract`, or installing the game, and opening the folder is expected to work like the Steam release, but is untested.

Of 215 cells over 43 rows: 39 Yes, 110 Partial, 7 CLI only, 33 No, 17 N/A, 9 Unknown. Yes means the feature works in the GUI; Partial means it works with the gaps the cell names; No means it is not available; N/A means the build has no such data; Unknown means there is not yet enough evidence to rate the cell, usually because that feature has not been tried on that build. A cell that starts with "Untested" gives the expected result for a feature not yet tried on that build in the app, not a tested result. Such a cell carries a rating when the build's data or a tested sibling release is enough evidence for one, and Unknown otherwise.

Status words: **Yes**, **Partial**, **CLI only**, **No**, **N/A**, **Unknown**. "CLI only" means the command line has it and the GUI does not yet.

**Opening a game**

- Plugin games (Morrowind through Starfield): in Explore, open the game's `Data` folder or its master file. When the folder holds several plugins, pick one in Load Order. For Morrowind, open the `Data Files` folder itself; for New Vegas on PS3, open `PS3_GAME\USRDIR\DATA`.
- Classic games: open the exact folder that holds the game, such as `DF\DAGGER` (Daggerfall), `GAMEDATA` (Battlespire), `Redguard` (Redguard) or `system\apps\6r51` (Shadowkey), or any file inside it. Arena's Steam install folder, which holds the `ARENA` folder, opens too: the command line's `stats`, `list`, `show` and `render classic-world` read it, and Explore routes it to `ARENA` (not yet checked in the GUI). Disc images open directly for Fallout: Brotherhood of Steel, the Oblivion PSP UMDs, the Arena v1.07 CD and, since November 23, the Arena v1.04 floppy images (Disk 1, with the other seven beside it); the J2ME games open from their JAR files or the folders they were unpacked to.
- Maps are in Explore > Maps (the World tab for plugin games and memory dumps, the world viewer for classic games). NIF models open in Explore > Assets (select a .nif; Browse beside the animation selector lists its model folder's KF animations) and in Model Tools > Viewer.
- Explore > Data holds Actors (with a thumbnail toggle), Dialogue (pick by Quest or NPC; Alt+Left and Alt+Right step back and forward), Dialogue Views (Creation Kit diagram sidecars), Records, and Reports (quest log text, terminal scripts).

| Game                                                 | Build                                                                                                                  | Maps (2D/3D)                                                                    | 3D assets (thumbnails, animation)                                   | Actors (equipment, face)                                                 | Dialogue (tree stepping)                                                           | Records (formatting, scripts)                                                                         |
| ---------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------- | ------------------------------------------------------------------- | ------------------------------------------------------------------------ | ---------------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------- |
| The Elder Scrolls: Arena                             | CD v1.07, 1994-10-18 (also the Steam release)                                                                          | **Yes**: Textured 2D and 3D, cities, sky, light                                 | **N/A**: No 3D models; sprites get thumbnails                       | **Partial**: Creature sprites in Assets; no actor list                   | **Partial**: Template strings as flat records; no tree                             | **Partial**: About 1,186 records, labeled with links; no scripts                                      |
| The Elder Scrolls: Arena                             | Floppy v1.04, 1994-3-9                                                                                                 | **Partial**: Loose levels untextured; no world viewer                           | **N/A**: No 3D models                                               | **No**: Sprites sealed in GLOBAL.BSA; extract first                      | **CLI only**: Extract installer, then the classic text command                     | **No**: Installer opens as an install; records not yet seen                                           |
| The Elder Scrolls II: Daggerfall                     | Steam (2026-8-31 update, open `DF\DAGGER`); CD re-press 1997-6-26                                                      | **Partial**: Towns, wilderness and dungeons with sky; textured 2D               | **Partial**: Textured mesh preview; thumbnails seen in app          | **Partial**: Billboards in Assets; no actor list                         | **Partial**: Quest pages with faces and sounds; talk menu is procedural            | **Partial**: 29,241 records; quest page, labeled views                                                |
| The Elder Scrolls II: Daggerfall                     | CD 1.0, 1996-9-6 (Build #165)                                                                                          | **Partial**: As Steam; Maps view not yet opened                                 | **Yes**: Models from PACKED.DAT; animated textures play             | **Partial**: Loose billboards in Assets; no actor list                   | **Partial**: Quest pages with faces and sounds; faces not yet seen                 | **Partial**: 29,230 records; quest page, labeled views                                                |
| The Elder Scrolls II: Daggerfall                     | Demos 1996-10-21 (Betony) and 1996-11-27 (DAGLITE)                                                                     | **Partial**: Untested; 28 x 25 world, places; wilderness refused                | **Yes**: Both demos: textured models, thumbnails, animated texture  | **Partial**: Untested; billboards expected in Assets                     | **Partial**: Betony quest pages, faces unseen; DAGLITE text only                   | **Partial**: 12,713 and 2,285 records; quest page, labeled views                                      |
| The Elder Scrolls II: Daggerfall                     | Demos 1995-10 and 1995-11-9                                                                                            | **Partial**: Untested; PAK overlays only, no places (no MAPS.BSA)               | **Yes**: Both demos: models textured through PAL.RAW                | **Unknown**: Untested; no palette ships, sprite colors uncertain         | **Partial**: Untested; quest pages with QRC text; QBN refusals stated              | **Partial**: Untested; 2,114 and 2,197 records; labeled views                                         |
| An Elder Scrolls Legend: Battlespire                 | Steam (2026-8-31 update); CD 1997-11-13 (open `batspire`)                                                              | **Yes**: 48 lit, hazed levels, sky and water                                    | **Yes**: Textured previews; thumbnails in view all drawn            | **Partial**: BSI art in Assets; no actor list                            | **Partial**: Talk tables in the Dialogue tab as GAME.EXE reads them                | **Partial**: Labeled views with links; talk rows as the game reads them                               |
| The Elder Scrolls Adventures: Redguard               | Steam (2026-8-31 update, open `Redguard`); CD 1998-7-24 (extract DATA1.CAB from Disc 1 first)                          | **Yes**: 27 maps: shaded terrain, sky, textured actors                          | **Partial**: Textured meshes and .3DC stacks                        | **Partial**: Placed actors textured at their rest frame                  | **Partial**: 4,866 lines as records; no tree                                       | **Partial**: Summary fields; scripts not decoded                                                      |
| The Elder Scrolls Adventures: Redguard               | Demo 1998-11-25                                                                                                        | **No**: Detected; ISLAND in 2D, 3dfx art not read                               | **No**: 3dfx meshes refused                                         | **No**: 3dfx meshes refused                                              | **CLI only**: 172 voiced lines as RTXT records; no tree                            | **No**: Detected; RWLD 2, RMAP 1, ROBJ 268, RTXT 4,866                                                |
| The Elder Scrolls III: Morrowind                     | Steam (2026-6-15 update) with Tribunal and Bloodmoon (open `Data Files`)                                               | **Partial**: Terrain, objects, weather; no NPCs drawn                           | **Yes**: Previews, thumbnails, built-in idles                       | **Partial**: Built from body parts; seen in scripted looks               | **Yes**: Topic tree, choices walked, expansions merged                             | **Yes**: Labeled fields, links, scripts; expansions load                                              |
| The Elder Scrolls III: Morrowind                     | Xbox 2002-5-18; Game of the Year Edition Xbox 2003-10-21 (open `Data Files`)                                           | **Partial**: Seen by scripted looks; no NPCs drawn                              | **Partial**: Tiles, previews, dynamo clip seen                      | **No**: No Morrowind actor assembly                                      | **Yes**: Topic tree, choices walked, voice lines load                              | **Yes**: Labeled values, links, scripts as on Steam                                                   |
| The Elder Scrolls III: Morrowind                     | PC CDs 2002-4-26, 2003-9-10, 2004-8-11                                                                                 | **No**: Cabinets read; extract, then as Steam (untried)                         | **No**: Installer models previewed and tiled (seen)                 | **No**: Cabinets read; extract, then as Steam (untried)                  | **No**: Cabinets read; extract, then as Steam (untried)                            | **No**: Cabinets read; extract, then as Steam (untried)                                               |
| The Elder Scrolls III: Tribunal and Bloodmoon        | Tribunal CDs 2002-10-30, 2003-9-12; Bloodmoon CD 2003-5-1                                                              | **No**: Cabinets read; extract, then as Steam (untried)                         | **Partial**: Installer models textured (seen); idles faint          | **No**: Cabinets read; extract, then as Steam (untried)                  | **No**: Cabinets read; extract, then as Steam (untried)                            | **No**: Cabinets read; extract, then as Steam (untried)                                               |
| The Elder Scrolls Construction Set                   | Discs 2002-4-18 and 2002-9-9                                                                                           | **N/A**: Editor disc; no master                                                 | **Partial**: Textured, clips play; Guar tan (seen)                  | **N/A**: No master, so no actors                                         | **N/A**: No master                                                                 | **N/A**: No master                                                                                    |
| The Elder Scrolls IV: Oblivion                       | Steam Game of the Year Edition with Knights of the Nine and Shivering Isles (2022-6-18 update)                         | **Partial**: Full world; no NPCs, fire particles, LOD trees                     | **Yes**: Previews, thumbnails, moving flame, KF animation           | **Partial**: FaceGen, gear, thumbnails; wrist seam, colors unverified    | **Partial**: Choices step; INFO result scripts read (code)                         | **Yes**: 13 Oblivion views; other kinds as field lists                                                |
| The Elder Scrolls IV: Oblivion Remastered            | Steam install (open `Content\Dev\ObvData\Data`, pick Oblivion.esm)                                                     | **Yes**: Original world data; Unreal Engine content unread                      | **Yes**: Original models; Unreal Engine assets unread               | **Yes**: Original data: actors drawn; Unreal Engine characters unread    | **Yes**: Original dialogue; remaster plugins not applied                           | **Yes**: Original Oblivion.esm; remaster plugins not applied                                          |
| The Elder Scrolls IV: Oblivion                       | PC DVD 2006-5-4; Game of the Year Edition 2007-8-21; Shivering Isles 2007-3-5; Knights of the Nine 2006-9-26           | **No**: Cabinets read; extract, then as Steam (untried)                         | **No**: Cabinets read; extract, then as Steam (untried)             | **No**: Cabinets read; extract, then as Steam (untried)                  | **No**: Cabinets read; extract, then as Steam (untried)                            | **No**: Cabinets read; extract, then as Steam (untried)                                               |
| The Elder Scrolls IV: Oblivion                       | Xbox 360 2006-2-13                                                                                                     | **Partial**: Worlds and terrain as Steam (code); textures, most models not read | **Unknown**: Untested; expected mostly No, textures not decoded     | **Unknown**: Untested; at best untextured                                | **Partial**: Split responses and scripts merged (code); not yet seen               | **Partial**: As Steam; exterior cells in their worlds (code)                                          |
| The Elder Scrolls V: Skyrim                          | Original release on Steam (2026-6-16 update); Special Edition on Steam (2026-8-31 update); Steam retail disc 2011-10-6 | **Partial**: Full world; no NPCs drawn                                          | **Partial**: Model Tools; Assets previews untested; Havok on actors | **Partial**: Original release actors posed; Special Edition: two stills  | **Partial**: Both pickers, voice, lip sync; Papyrus fragments listed               | **Partial**: Skyrim's own views and quest log text (code); Papyrus shown                              |
| The Elder Scrolls V: Skyrim                          | Xbox 360 2011-9-27 (open the extracted `Data` folder)                                                                  | **Unknown**: Untested; at best Partial expected                                 | **Unknown**: Untested; expected mostly No, DDX v5 fails             | **No**: PC gaps plus console formats                                     | **Partial**: Split responses merged (code); speaker lines not yet seen             | **Partial**: Loads; split INFO merged; Skyrim's own views and quest log text in its byte order (code) |
| The Elder Scrolls Travels: Oblivion (PSP prototypes) | 2007-1-31, 2007-2-1, 2007-1-11, 2006-11-21, 2006-6-9, 2007-4-27 (folder or UMD image)                                  | **Yes**: Every zone, 2D and 3D, objects pickable                                | **CLI only**: Zones export to GLB and Blender (scene convert)       | **No**: No actor table; NPCs not spawned                                 | **No**: Conversation resources not decoded; their lines readable as strings        | **Partial**: Pack file table and the game's text strings                                              |
| The Elder Scrolls Travels: Oblivion (J2ME)           | 2006-7-14 (the JAR or its unpacked folder)                                                                             | **Yes**: 16 of 17 levels drawn (2D game)                                        | **N/A**: 2D game; no 3D models                                      | **Partial**: Templates drawn through their atlases; start actors on maps | **Partial**: One record per conversation; speakers named                           | **Partial**: 1,261 records; scripts listed, every definition block named                              |
| The Elder Scrolls Travels: Oblivion (J2ME, China)    | 2007-9-10; 2007-9-20 (the JAR or its unpacked folder)                                                                  | **Yes**: 16 of 17 and all 18 levels drawn                                       | **N/A**: 2D game; no 3D models                                      | **Partial**: Templates drawn through their atlases; start actors on maps | **Partial**: One record per conversation; speakers named                           | **Partial**: 1,261 and 1,307 records; every definition block named                                    |
| The Elder Scrolls Travels: Stormhold                 | Final J2ME release (the JAR or its unpacked folder)                                                                    | **Partial**: Floor plans, 3D maps, Game lens, fog, objects                      | **Partial**: GLB and Blender export from Explore > Maps             | **Partial**: 41 monsters, 6 camp people; the game's figures              | **Partial**: NPC strings as flat groups                                            | **Partial**: 440 records; columns named from the game's code                                          |
| The Elder Scrolls Travels: Dawnstar                  | Final J2ME release (the JAR or its unpacked folder)                                                                    | **Partial**: Floor plans, 3D maps, Game lens, fog, objects                      | **Partial**: GLB and Blender export from Explore > Maps             | **Partial**: 42 monsters, 5 people, 4 champions; game's figures          | **Partial**: NPC strings as flat groups                                            | **Partial**: 482 records; columns named from the game's code                                          |
| The Elder Scrolls Travels: Shadowkey                 | N-Gage 2004-10-27 (open `system\apps\6r51`)                                                                            | **Partial**: 21 zones lit, fogged; scripted looks, start, arrivals              | **Partial**: Models preview; animation frames stepped by hand       | **Partial**: Actor meshes previewable; no list or thumbnails             | **No**: Menu scripts as records; no flow view                                      | **Partial**: 15,499 records with scripts, strings and menus                                           |
| Fallout and Fallout 2                                | Steam (2023-6-13 and 2022-7-1 updates)                                                                                 | **Yes**: 2D by design: game art, objects                                        | **N/A**: 2D games; FRM sprites get thumbnails                       | **Partial**: Critter list and sprite portraits                           | **Partial**: Script conversations in the Dialogue view; not yet seen               | **Partial**: Prototypes, scripts and message files as records (code); stats missing                   |
| Fallout and Fallout 2                                | Original CDs 1997-9-30 and 1998-10-22                                                                                  | **Yes**: 2D maps from each CD's own art                                         | **N/A**: 2D games                                                   | **Partial**: Critter list; one portrait verified per CD                  | **Partial**: Script conversations in the Dialogue view; seen by scripted looks     | **Partial**: Prototypes, scripts and message files as records (code); stats missing                   |
| Fallout Tactics: Brotherhood of Steel                | Steam (2023-6-13 update)                                                                                               | **Yes**: 128 missions in 2D, by design                                          | **N/A**: 2D game; sprites decode                                    | **Partial**: Character sprites in Assets; no list                        | **No**: Speech text has no viewer                                                  | **Partial**: 116 missions, 1,331 triggers, 1,537 templates                                            |
| Fallout Tactics: Brotherhood of Steel                | CD 2001-3-7 (three installer discs)                                                                                    | **No**: Installer discs; not detected                                           | **N/A**: 2D game                                                    | **Partial**: Sprites via the loose .bos archives                         | **No**: Not detected; no viewer                                                    | **No**: Installer discs; not detected                                                                 |
| Fallout: Brotherhood of Steel                        | PS2 2003-10-1 (game folder or disc image)                                                                              | **Partial**: 52 of 54 in 3D; textured 2D layers                                 | **CLI only**: Meshes and textures via CLI                           | **Partial**: Posed in levels; no list or thumbnails                      | **Partial**: 3,933 strings; no speakers or flow                                    | **Partial**: Raw definition records; no scripts                                                       |
| Fallout: Brotherhood of Steel                        | Xbox 2003-10-4 (extracted folder or disc image)                                                                        | **Partial**: 52 of 54 levels in 3D; gamma in 2D only                            | **CLI only**: Meshes and textures via CLI                           | **Partial**: Posed in levels; no list or thumbnails                      | **Partial**: 3,857 strings; no speakers or flow                                    | **Partial**: Raw definition records; no scripts                                                       |
| Van Buren                                            | PC prototype 2003-12-9                                                                                                 | **Partial**: Level layouts in 2D, placeholder colors; no 3D                     | **CLI only**: B3D and Granny export to GLB                          | **CLI only**: Creature mesh, skeleton, clips to GLB                      | **Partial**: 3,246 strings; no speakers or flow                                    | **Partial**: 285 template records; fields raw                                                         |
| Fallout 3                                            | Steam (2026-2-15 update; the Game of the Year Edition too); PC DVD 2008-9-26 (open `Game\Data`)                        | **Partial**: Full world with actors; sky open                                   | **Yes**: Previews, thumbnails, KF animation                         | **Partial**: FaceGen, gear, alternate textures, thumbnails               | **Yes**: Full tree, voice                                                          | **Yes**: Browsable: quests, scripts, links; presentation needs polish                                 |
| Fallout 3                                            | Xbox 360 2008-8-22                                                                                                     | **Partial**: Wasteland seen, drawn and lit as PC; sky open                      | **Yes**: Previews, thumbnails, animation; two models seen           | **Unknown**: Untested; expected as New Vegas Xbox 360                    | **Partial**: Every INFO one record, lines seen                                     | **Yes**: Browsable like PC: quests, scripts, links                                                    |
| Fallout: New Vegas                                   | Steam (2022-5-24 update); Steam retail DVD 2010-9-16                                                                   | **Yes**: Full world with actors, water, sky, walk                               | **Yes**: Previews, thumbnails, KF animation                         | **Partial**: FaceGen, gear, alternate textures, thumbnails               | **Yes**: Full tree, voice                                                          | **Yes**: Browsable: quests, scripts, links; presentation needs polish                                 |
| Fallout: New Vegas                                   | Xbox 360 final 2010-8-22; prototypes 2010-7-21, 2010-8-22, 2011-2-15                                                   | **Yes**: As PC; small DDX texture losses                                        | **Yes**: Preview, thumbnail, animation; one model seen              | **Partial**: As PC; final build not tested in GUI                        | **Partial**: Split lines merged, seen; XMA silent                                  | **Yes**: Browsable like PC; three prototypes opened                                                   |
| Fallout: New Vegas                                   | PS3 2010-9-5 (open `PS3_GAME\USRDIR\DATA`)                                                                             | **Unknown**: Untested; Partial expected, PS3 textures not decoded               | **Partial**: Models and KF seen; PS3 textures unseen                | **Unknown**: Untested; PS3 color order unresolved                        | **Partial**: Xbox 360 layout; lines seen                                           | **Yes**: Browsable like PC: quests, conditions, links                                                 |
| Fallout: New Vegas                                   | Xbox 360 prototype 2010-4-17; undated textures-only prototype                                                          | **N/A**: No master or meshes                                                    | **N/A**: No meshes; DDX texture thumbnails only                     | **N/A**: No master or meshes                                             | **N/A**: No plugin                                                                 | **N/A**: No plugin                                                                                    |
| Fallout: New Vegas                                   | Xbox 360 memory dumps (not a game build)                                                                               | **Partial**: Captured cells over master terrain; no actors                      | **No**: Carved files list and extract only                          | **Partial**: Runtime NPCs; worn gear CLI only                            | **Partial**: Only forms resident in the dump; provenance in the GUI (not yet seen) | **Yes**: Labeled records, links, rebuilt scripts; one dump seen                                       |
| Fallout 4                                            | Steam install                                                                                                          | **Partial**: World draws; gaps in materials, collision, speed                   | **Partial**: Model Tools (BA2); Assets previews untested; no Havok  | **No**: Lists NPCs; no 3D actor assembly                                 | **Partial**: Topics and responses by quest; no choice tree                         | **Partial**: Papyrus script data and quest log text shown; not looked at                              |
| Fallout 76                                           | Steam install                                                                                                          | **Partial**: World draws; fidelity gaps; master needs 9 GB                      | **Partial**: Model Tools; Assets previews untested; no Havok        | **No**: Lists NPCs; no 3D actor assembly                                 | **Partial**: As Fallout 4; latest check out of memory                              | **Partial**: As Fallout 4, quest log text included; loading needs about 9 GB                          |
| Starfield                                            | Steam install                                                                                                          | **Partial**: Terrain and meshes; atmosphere, materials unfinished               | **Partial**: Standalone .mesh previews and thumbnails, no .af       | **No**: Lists NPCs; no 3D actor assembly                                 | **Unknown**: Untested; reader built for New Vegas layouts                          | **Partial**: Starfield layouts decode 115 types; others names only                                    |

**Notes**

- **The Elder Scrolls: Arena:** The CD generates cities, wilderness and random dungeons. The v1.04 floppy release is an installer; since November 23 it also opens as an install without extracting, from ARENA.H1 or from Disk 1's image with the other seven images beside it, its records and maps read through the installer (in code and tests; not yet opened in the app). `archive extract ARENA.H1 -o <folder>` still writes the installed files.
- **The Elder Scrolls II: Daggerfall:** The 1997 CD re-press is untested; its core data files are identical to the Steam release. Since November 16 the 1.0 CD opens as an install directly (its packed ARCH3D.BSA and DAGGER.SND are read in memory); a look in the app on November 16 opened it and previewed one of its records, and its 3D assets cell is Yes since November 23 (models read out of PACKED.DAT, their thumbnails, and an animated texture playing). The 1996 demos' 3D assets cell is Yes since November 24 (each demo opened as an install in Explore > Assets: textured model previews and thumbnails, and an animated texture playing), and their record lists, with Betony's quest pages, were opened in the app too. The 1995 demos' 3D assets cell is Yes since November 29 (both demos' models previewed and tiled in the app on November 25, textured through the PAL.RAW their FALL.EXE loads); they open as installs (detected by TEXT.RSC beside FALL.EXE, as they ship no MAPS.BSA; not yet opened as installs in the app). The other demo cells are expectations.
- **An Elder Scrolls Legend: Battlespire:** The CD release is untested (the 3D assets cell is Yes since November 24, from looks on the Steam release); it ships the same model and texture archives as the Steam release, an unpatched level archive and no loose deathmatch levels.
- **The Elder Scrolls Adventures: Redguard:** Placed actors are drawn textured as a still of the frame the game first shows them in; they do not animate. The CD release is untested (904 of its 909 shared files match the Steam release). The demo is detected as an install: its records, voiced lines and ISLAND's 2D map read as on Steam (in code and tests; not yet opened in the app), but its 3dfx-only art is not read, so the map's surface shows diagnostic hues.
- **The Elder Scrolls III: Morrowind:** Placed NPCs and creatures are not drawn on the map (among the plugin games, Fallout 3 and New Vegas draw them, and since November 23 the Maps 3D view of a Fallout 4 or Fallout 76 master opened alone draws its placed NPCs, not yet looked at in the app). On the Xbox releases, the dialogue and records cells are Yes since November 24, from looks on both Xbox masters; the maps cell is an untested expectation.
- **The Elder Scrolls IV: Oblivion:** Dialogue steps through choices; since November 16 the Quest picker lists a shared topic under each of its quests (not yet looked at in the app). Oblivion Remastered's row covers the original Oblivion data inside it (`ObvData\Data`), which is identical to the Steam release: its Maps and Records cells are Yes for that data since November 23, and its 3D assets, Actors and Dialogue cells since November 24. The remaster's own Unreal Engine 5 models, textures and characters are not compatible with the app and are not read, and the remaster's added plugins are not applied when Oblivion.esm is opened alone. The Xbox 360 cells are untested expectations. The PC discs' cabinets are read since November 16 (the Knights of the Nine disc's self-extracting installers are not); extracting them is expected to give the Steam tree, not yet tried.
- **The Elder Scrolls V: Skyrim, Fallout 4, Fallout 76:** Since November 16 Fallout 4 and Fallout 76 responses take their topic's quest, so their Quest picker is expected to show each topic's lines (not yet looked at in the app); since October 27 Skyrim's Quest picker shows each topic's responses under its quest. Papyrus scripts can be read in the Archive Browser (View Papyrus on a .pex file) and, since November 29, from the Records panel, whose script and fragment rows open the decompiled script (seen in the app on Skyrim on November 30). Fallout 76's master needs about 9 GB of memory to load. Skyrim Special Edition's records use the same reader as the original release; one Special Edition quest, DA15Return, was seen in the app on November 20, read as on the original.
- **The Elder Scrolls Travels: Oblivion (PSP prototypes):** Records are Partial: beside the pack's file table the app lists the game's text strings as records with their id names in all six builds, and since November 29 also the game's actors (template members and placed spawners), items, rules, icons, conversations and quests, and the 2007-4-27 build's journal (nobody has looked at them in the app yet).
- **The Elder Scrolls Travels: Oblivion (J2ME, China):** The 2007-9-10 build recolors some sheets through palette pairs in its atlases; the app applies them to the level art (wall tiles on five levels) and to the frames each atlas cuts, so the ten recolored actor sets show the game's colors as sprite sets in Assets and in sprite render; a sheet PNG on its own still shows its stored colors. Neither build has been looked at in the GUI yet.
- **Fallout and Fallout 2:** Since November 16 the original CDs are detected as installs by the executables they store uninstalled; a look in the app on November 16 opened each, listed its records and drew its first map. Their maps are Yes since November 23: maps of both CDs were opened and draw in 2D from the game's own art.
- **Fallout: Brotherhood of Steel:** LAB_1 (both consoles) and LAB_2B on PS2 do not open in 3D yet: they exceed the 3D viewer's memory budgets. The Xbox release ships no LAB_2b world.
- **Van Buren:** Models and creatures export from the command line (`classic mesh export <grp> -e <entry>`); the GUI lists .grp entries as raw files.
- **Fallout 3, Fallout: New Vegas:** Records are Yes on Fallout 3 on PC and on New Vegas on PC, Xbox 360 and PS3 since November 23, and on Fallout 3 on Xbox 360 since November 24: quests with their stage result scripts, conditions and objective targets, script records and links can be browsed, and the presentation still needs polish (terminal menu items show raw program text, and some record kinds fall back to a plain field list); terminal result scripts are in Explore > Data > Reports. The New Vegas memory dumps' records are Yes since November 24: what a dump shows depends on what it captured, its scripts are the app's rebuild from compiled code, and its quest stages show no text or result script. Actors are Partial while their acceptance is owed; since November 16 the actor preview plays the idle its standing pose comes from, the root held, and armor alternate textures apply (neither yet looked at in the app). The New Vegas Steam retail DVD and the Fallout 3 PC DVD each had one record opened in the app and are otherwise untested; they use the same formats as the Steam releases. Fallout 3 on Xbox 360 was opened in Explore > Assets and, on December 1, in Explore > Maps, whose Wasteland drew and was lit as on PC (its maps cell is Partial, with the PC's gaps); New Vegas on PS3 was opened in Records; their actors cells and New Vegas on PS3's maps cell are not rated yet.

**Biggest gaps** (ranked by how much of the list they block)

1. **NIF model previews and thumbnails in Explore > Assets are accepted on seven plugin-game builds only, each from a few models.** Blocks: Since November 23 the 3D assets cells of Morrowind, Oblivion, Fallout 3 and New Vegas on PC and of Fallout 3 and New Vegas on Xbox 360 are Yes, and since November 24 that of the original data of Oblivion Remastered, each accepted from a look at a few models; on eight more rows from Morrowind through Starfield the column tops out at Partial. Since October 27 Explore > Assets previews a selected NIF in the native viewer, draws its gallery thumbnail and plays the KF animations of its model folder. Since November 16 a model whose parts blend other than by ordinary alpha (additive or multiplying, as some Fallout 3 refuse piles are) gets a thumbnail over a stated gray backdrop, the thumbnails of models with built-in animation are saved, and raw models take a brighter preview light; the gray backdrop thumbnails were seen in the app on November 23, the saved thumbnails of models with built-in animation on Morrowind and Oblivion only, and the preview light has not been judged. Takes: Acceptance on the other games and their console releases, more models on the accepted builds, and a look in the app at the new preview light.
2. **Among the plugin games, actors assemble only for Morrowind, Oblivion, Fallout 3, New Vegas and Skyrim (Special Edition checked on two actors only) and, since November 23, for Fallout 4 and Fallout 76 in their stored bind pose, while Fallout 3 and New Vegas draw placed NPCs on the map, as does, since November 23, the Maps 3D view of a Fallout 4 or Fallout 76 master opened alone (neither yet looked at in the app for Fallout 4 or Fallout 76).** Blocks: Skyrim Xbox 360's and Starfield's actor cells are No for lack of actor assembly. Fallout 4's and Fallout 76's are No too, but since November 23 their actors are composed from the race skeleton, the NPC's baked FaceGen head, its skin and its default outfit, in their stored bind pose (in code and an opt-in test, not yet looked at in the app). Morrowind's actors are drawn from their body parts since November 17 (Partial on PC, seen in scripted looks; on Xbox drawn as on PC but not yet looked at in the app, and still No). Skyrim Special Edition's actors are checked on two actors only, each as a still thumbnail from the command line. The maps of Morrowind, Oblivion, Skyrim, Starfield and the memory dumps show no NPCs; since November 23 the Maps 3D view of a Fallout 4 or Fallout 76 master opened alone draws placed NPCs (in code and an opt-in test, not yet looked at in the app). Takes: Skyrim Special Edition parity for the original-release actor path; Morrowind's weapons at rest, carried lights and animation; and Fallout 4's face customization. Oblivion's placed actors already assemble, so its map could draw them first.
3. **Quest scripts and quest browsing.** Blocks: Ten Records cells are Yes: seven since November 23 (Morrowind, Oblivion and the original data of Oblivion Remastered, Fallout 3 on PC, and New Vegas on PC, Xbox 360 and PS3) and three since November 24 (Morrowind on Xbox, Fallout 3 on Xbox 360 and the New Vegas memory dumps). Quest stage result scripts were shown in the GUI for no game until November 16, when the Records view began to show them beside the log text for Oblivion, Fallout 3 and New Vegas (723 of New Vegas's 1,028 quest stages have one, 789 of Fallout 3's 832); that view was looked at in the app and accepted on November 23. Skyrim, Fallout 4 and Fallout 76 keep theirs in Papyrus fragments named in VMAD, which the Records view decodes and shows since November 17 (seen in the app on Skyrim only); since November 29 a fragment row there opens its decompiled script (seen on Skyrim on November 30). Until the same day the Quest picker listed a topic under one quest only, hiding 19% (New Vegas), 29% (Fallout 3) and 41% (Oblivion) of lines, and showed no lines for Fallout 4 and Fallout 76; it now lists a shared topic under each of its quests and gives those games' responses their topic's quest, as Skyrim's take theirs since October 27 (not yet looked at in the app). Takes: A look in the app at the Quest picker; the nested quest log text of Skyrim, Fallout 4 and Fallout 76.
4. **Record views for Skyrim, Fallout 4 and Fallout 76.** Blocks: Skyrim's weapons, armor, AI packages and topics read Skyrim's own fields instead of New Vegas's views (in code, not yet looked at in the app), its NPC\_ view its level rows and hair color, and its quests their own priority, flags, type, stages and objective text since November 21 (Skyrim has no CREA record). Oblivion's NPC\_, CREA, WEAP, ARMO, QUST, PACK and DIAL views read Oblivion's own fields since November 20, and Morrowind's characters, creatures, weapons, armor and topics their own since November 16, both accepted in the app on November 23; Fallout 4 and Fallout 76 read their own QUST, WEAP, ARMO and NPC\_ fields since November 11 and their own PACK and DIAL fields since November 20 (neither game has a CREA record). The quest log entries (QUST CNAM) of Skyrim, Fallout 4 and Fallout 76 stay raw. VMAD script data shows since November 17, and since November 29 its script and fragment rows open the decompiled script. Starfield decodes 115 record types; its views are not written. Takes: A look in the app at Skyrim's own views, and the decoder walking nested arrays (quest log entries).
5. **Console builds beyond New Vegas on Xbox 360.** Blocks: Oblivion, Skyrim and Fallout 3 on Xbox 360 and New Vegas on PS3 hold 7 of the 9 Unknown cells, all of them maps, 3D assets or actors cells that have not been tried in the app on those builds yet. The Xbox-only models and baked maps of the Morrowind Xbox releases are not read yet. Takes: For Xbox 360: decoders for Skyrim's DDX v5 textures and Oblivion's XDDO/XDDC textures, and readers for the packed NIF geometry of Oblivion and Skyrim (since November 29 Skyrim's and Oblivion's split dialogue records merge and Oblivion's exterior cells sit in their worlds, in code and tests, not yet looked at in the app); for Morrowind on Xbox, its Xbox-only models and baked maps; for New Vegas on PS3, a look in the app at its models (its 3PZO textures are rebuilt since November 20, and since November 29 its vertex colors are read in the PS3 order).
6. **World fidelity.** Blocks: Keeps the Oblivion, Skyrim, Fallout 3, Fallout 4, Daggerfall and Fallout: Brotherhood of Steel maps at Partial. Takes: The flat plane beyond the display bound and on CELL-less grids, Daggerfall's wilderness away from locations, memory budgets for two Brotherhood of Steel levels, Oblivion's fire particles, and Fallout 4 materials and collision.
7. **Classic conversations cannot be stepped through outside Fallout, Fallout 2 and Battlespire.** Blocks: Fallout Tactics, Shadowkey and the PSP prototypes are No; Redguard and Brotherhood of Steel show flat lines although their conversations branch. Since November 29 the Dialogue view steps through the conversations of Fallout's and Fallout 2's scripts (Partial: the reading is static, by rules of ours), and since December 1 through Battlespire's talk tables as GAME.EXE runs them (Partial: seen in the app, its stepping not yet). Takes: Deciding how Fallout's MSG dialogue text may be shown, then connecting the existing reader to records; a decoder for Redguard's RGM scripts; a flow view of Shadowkey's menu scripts, which are records since November 29 with their pages, items and targets; and bringing into the Dialogue view the PSP prototypes' conversations, records since the same day with their lines, choices and targets.
8. **Animation formats and playback.** Blocks: Original-release Skyrim .hkx plays only on actors in the actor viewer; Special Edition .hkx plays only from two qualified actor starts, with the actor's inputs frozen (one ten-second sequence captured from the command line, not compared with the game); Fallout 4 and Fallout 76 .hkx and Starfield .af are not read; Oblivion, Fallout 3 and New Vegas actors play their base idle in Data > Actors with the root held, since November 16 (seen in the app on the original data of Oblivion Remastered, whose Actors cell is Yes since November 24), since November 23 Redguard's Actors tab plays a chosen authored animation group (in code; no look at its playback is recorded), and other games' actor previews hold one static pose; classic sprite animations play since November 16, Fallout FRMs and Battlespire BSI images at the rate their files store, since November 17 Daggerfall's animated textures and riding pictures at the rates FALL.EXE gives them, and the others at our rate, because those games' timers are not read (seen in the app for Battlespire's BSI images on November 17 and Daggerfall's TEXTURE.176 on November 23 and 24, each accepted with its 3D assets cell; the others not yet looked at in the app). Takes: Full playback for Special Edition .hkx, readers for Fallout 4 and Fallout 76 .hkx and for Starfield .af, Havok playback in Model Tools, animated actor previews for the other games, and a look in the app at classic sprite playback.
9. **Builds that open nothing or are not detected.** Blocks: Ten PC installer discs (InstallShield 6 and 9), plus the Fallout Tactics CD. Since November 16 the app's archive reader opens the cabinets of nine of the ten, and extracting them is expected to give an installed tree (not yet tried); the Knights of the Nine disc holds self-extracting installers, which are not read. Little is lost: each has a working sibling release. The Redguard demo is detected as an install, and since November 23 the Arena floppy release opens as one through its installer (in code and tests); neither has been opened in the app yet. Takes: Extracting the cabinets (or installing the game) and opening the result in the app; a reader for the Knights of the Nine installers.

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

- Loads voice audio files (XMA, WAV) from Bethesda BSA and BA2 archives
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

- On first use, the Whisper model (`ggml-base.en`, ~148 MB) is automatically downloaded to `%LocalAppData%\BethesdaAudioTranscriber\models\`
- Audio is resampled to 16kHz mono before transcription
- Transcriptions persist across sessions as `.fnvtranscript.json`, saved outside the game: nothing is ever written into the Data directory. By default they go under `%LOCALAPPDATA%\BethesdaAudioTranscriber\Transcripts\`, mirroring the Data directory's full path (drive letter first); set `BETHESDA_TRANSCRIPT_STORE` to use another root. A file that an earlier version left in a Data directory is still read, and is never changed or deleted — move it to the new location to keep using it
- Voice files with existing ESM subtitles (NAM1) are shown alongside Whisper transcriptions for comparison

### Requirements

- Windows 10 (build 17763+) or later
- No .NET runtime needed — self-contained build with the Whisper runtime included
- **FFmpeg is required for Xbox 360 `.xma` voice files**, which need decoding before playback or transcription. Install it on PATH or at `C:\ffmpeg\bin\` (see [External Dependencies](#ffmpeg-xma-audio-conversion)); the app warns on load if a build contains XMA and FFmpeg is missing. PC builds ship WAV and do not need it.
- An internet connection on first run, to download the Whisper model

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

### FFmpeg (XMA audio conversion)

XMA to WAV conversion requires [FFmpeg](https://www.ffmpeg.org/download.html) on PATH or at `C:\ffmpeg\bin\`. Without it, XMA files are extracted but not converted to WAV. The Game Repacker also drives FFmpeg for MP3 and OGG encoding, so use a build with `libmp3lame` and `libvorbis`.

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
- [SixLabors.ImageSharp](https://github.com/SixLabors/ImageSharp) - Image processing (Apache-2.0)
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
