# Bethesda Multitool

Bethesda Multitool explores, renders and converts the game data of The Elder Scrolls and Fallout, from Arena (1994) to Starfield, on PC and on consoles. It reads the games' plugins, archives, models, textures, audio, video and saves, and draws their worlds in a real-time 3D view. It runs as a Windows app and as a command line for Windows and Linux.

Its deepest support is for Fallout: New Vegas on Xbox 360: converting retail and prototype console builds to PC, and rebuilding loadable plugins from console crash dumps.

![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4)
![Platform](https://img.shields.io/badge/Platform-Windows%20%7C%20Linux-blue)
![License](https://img.shields.io/badge/License-0BSD-green)

## Features

- **Explore** a game folder, plugin, archive, save or Xbox 360 memory dump: records, dialogue, actors and reports; 2D maps and a real-time Direct3D 12 world view; previews of models, textures, audio and video.
- **Convert Xbox 360 data to PC**: plugins (ESM/ESP), NIF models, DDX textures, BSA archives, and a whole Fallout: New Vegas Xbox 360 install into a playable PC install.
- **Recover data from crash dumps**: carve files out of Xbox 360 memory dumps and rebuild a loadable plugin from a dump.
- **Export** models, actors and creatures to GLB, maps to PNG, and scripts to readable source (ObScript and Papyrus).
- **Classic games**: maps, models, sprites, audio, video and text of Arena, Daggerfall, Battlespire, Redguard, Fallout 1 and 2, Fallout Tactics, Fallout: Brotherhood of Steel, Van Buren and the mobile Elder Scrolls games.
- **Audio Transcriber**: a companion app that transcribes Fallout: New Vegas voice files with Whisper, on your own computer. See [Audio Transcriber](docs/audio-transcriber.md).

## Game support

<!-- compat-matrix:begin (generated from the matrix data; edit the data and re-render, not this table) -->

Verified as of 2026-12-15. **✓** works · **◐** partly works (the game's page lists what is missing) · **✗** not available · **CLI** command line only · **?** not rated yet · **n/a** the game has no such content.

| Game                                                                                                                  | Platform | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| --------------------------------------------------------------------------------------------------------------------- | -------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| [The Elder Scrolls: Arena](docs/compatibility/the-elder-scrolls-arena.md)                                             | PC       | ◐       | ◐        | ◐     | ◐     | n/a  | ✓     | ◐                | ◐     |
| [The Elder Scrolls II: Daggerfall](docs/compatibility/the-elder-scrolls-ii-daggerfall.md)                             | PC       | ✓       | ◐        | ◐     | ◐     | ✓    | ◐     | ◐                | ◐     |
| [An Elder Scrolls Legend: Battlespire](docs/compatibility/an-elder-scrolls-legend-battlespire.md)                     | PC       | ✓       | ✓        | ◐     | ◐     | ✓    | ✓     | ◐                | ◐     |
| [The Elder Scrolls Adventures: Redguard](docs/compatibility/the-elder-scrolls-adventures-redguard.md)                 | PC       | ◐       | ◐        | ◐     | ◐     | ◐    | ✓     | ◐                | ◐     |
| [The Elder Scrolls III: Morrowind](docs/compatibility/the-elder-scrolls-iii-morrowind.md)                             | PC       | ✓       | ✓        | ◐     | ◐     | ✓    | ◐     | ◐                | ◐     |
|                                                                                                                       | Xbox     | ✓       | ✓        | ◐     | ◐     | ◐    | ◐     | ◐                | ?     |
| [The Elder Scrolls IV: Oblivion](docs/compatibility/the-elder-scrolls-iv-oblivion.md)                                 | PC       | ✓       | ◐        | ◐     | ◐     | ✓    | ✓     | ◐                | ?     |
|                                                                                                                       | Xbox 360 | ◐       | ◐        | ◐     | ◐     | ◐    | ✓     | ◐                | ✗     |
|                                                                                                                       | J2ME     | ◐       | ◐        | ◐     | n/a   | n/a  | ✓     | ◐                | ◐     |
|                                                                                                                       | PSP      | ◐       | ◐        | ◐     | ◐     | ◐    | ✓     | ✗                | CLI   |
| [The Elder Scrolls IV: Oblivion Remastered](docs/compatibility/the-elder-scrolls-iv-oblivion-remastered.md)           | PC       | ✓       | ✓        | ◐     | ◐     | ✓    | ✓     | ✓                | ◐     |
| [The Elder Scrolls V: Skyrim (Legendary Edition)](docs/compatibility/the-elder-scrolls-v-skyrim-legendary-edition.md) | PC       | ✓       | ◐        | ◐     | ◐     | ◐    | ◐     | ◐                | ◐     |
|                                                                                                                       | Xbox 360 | ✓       | ◐        | ◐     | ◐     | ◐    | ◐     | ◐                | ✗     |
| [The Elder Scrolls V: Skyrim Special Edition](docs/compatibility/the-elder-scrolls-v-skyrim-special-edition.md)       | PC       | ◐       | ◐        | ◐     | ◐     | ◐    | ◐     | ◐                | ◐     |
| [The Elder Scrolls Travels: Stormhold](docs/compatibility/the-elder-scrolls-travels-stormhold.md)                     | J2ME     | ◐       | ◐        | n/a   | n/a   | ◐    | ◐     | ◐                | ◐     |
| [The Elder Scrolls Travels: Dawnstar](docs/compatibility/the-elder-scrolls-travels-dawnstar.md)                       | J2ME     | ◐       | ◐        | n/a   | n/a   | ◐    | ◐     | ◐                | ◐     |
| [The Elder Scrolls Travels: Shadowkey](docs/compatibility/the-elder-scrolls-travels-shadowkey.md)                     | N-Gage   | ◐       | ◐        | ◐     | n/a   | ◐    | ◐     | ◐                | ◐     |
| [Fallout and Fallout 2](docs/compatibility/fallout-and-fallout-2.md)                                                  | PC       | ◐       | ◐        | ◐     | ◐     | n/a  | ✓     | ◐                | ◐     |
| [Fallout Tactics: Brotherhood of Steel](docs/compatibility/fallout-tactics-brotherhood-of-steel.md)                   | PC       | ✓       | ◐        | ◐     | ◐     | n/a  | ✓     | ◐                | ◐     |
| [Fallout: Brotherhood of Steel](docs/compatibility/fallout-brotherhood-of-steel.md)                                   | PS2      | ◐       | ◐        | ◐     | ◐     | ◐    | ◐     | ◐                | ✗     |
|                                                                                                                       | Xbox     | ◐       | ◐        | ◐     | ◐     | ◐    | ◐     | ◐                | ✗     |
| [Van Buren](docs/compatibility/van-buren.md)                                                                          | PC       | ◐       | ◐        | ◐     | ◐     | ◐    | ◐     | ◐                | ◐     |
| [Fallout 3](docs/compatibility/fallout-3.md)                                                                          | PC       | ✓       | ✓        | ◐     | ◐     | ✓    | ◐     | ◐                | ?     |
|                                                                                                                       | Xbox 360 | ✓       | ✓        | ◐     | ◐     | ✓    | ◐     | ◐                | ?     |
| [Fallout: New Vegas](docs/compatibility/fallout-new-vegas.md)                                                         | PC       | ✓       | ◐        | ◐     | ◐     | ✓    | ✓     | ◐                | ◐     |
|                                                                                                                       | Xbox 360 | ✓       | ✓        | ◐     | ◐     | ✓    | ✓     | ◐                | ◐     |
|                                                                                                                       | PS3      | ✓       | ✓        | ◐     | ◐     | ◐    | ◐     | ◐                | ?     |
| [Fallout 4](docs/compatibility/fallout-4.md)                                                                          | PC       | ✓       | ◐        | ◐     | ◐     | ◐    | ◐     | ◐                | ◐     |
| [Fallout 76](docs/compatibility/fallout-76.md)                                                                        | PC       | ◐       | ◐        | ◐     | ◐     | ◐    | ◐     | ◐                | n/a   |
| [Starfield](docs/compatibility/starfield.md)                                                                          | PC       | ◐       | ◐        | ◐     | ◐     | ◐    | ◐     | ✗                | CLI   |

A row covers every version of the game on that platform (demos, prototypes, disc and regional releases) and shows the best result among them. Each game links to its page, which rates every version on its own row and says what each cell covers and what is missing. 23 further releases (mostly current console editions) are out of scope and listed on their game's page. The summary, how to open each game and the biggest gaps are in [game support in detail](docs/compatibility/README.md).

<!-- compat-matrix:end -->

## Download

Get the latest build from [Releases](https://github.com/slfx77/bethesda-multitool/releases). One ZIP holds every program:

| Folder | Program |
| --- | --- |
| `BethesdaMultitool-GUI/win-x64` | The Windows app (Windows 10 version 1809 or later, x64) |
| `BethesdaMultitool-CLI/win-x64` | The command line for Windows |
| `BethesdaMultitool-CLI/linux-x64` | The command line for Linux (extract with `unzip` to keep the executable bit) |
| `BethesdaAudioTranscriber/win-x64` | The Audio Transcriber |

Each program is a single executable that carries its own .NET runtime. No game files are included: point the app at your own copy of a game.

Optional: [FFmpeg](https://www.ffmpeg.org/download.html) on `PATH` (or `ffmpeg.exe` in `C:\ffmpeg\bin\`) plays the PC Ogg voices of Fallout 3 and New Vegas, decodes Xbox 360 XMA audio and is needed by the Game Repacker.

The 3D model viewers in Actors and Model Tools use the Microsoft Edge WebView2 Runtime, which Windows 11 and current Windows 10 already include.

## Usage

Start `BethesdaMultitool.exe` and open a game's `Data` folder (Morrowind: `Data Files`), a plugin, an archive, a save or a memory dump in **Explore**. [Opening a game](docs/compatibility/README.md#opening-a-game) says which folder to open for the classic, disc and console releases.

The command line works on any of those sources:

```bash
BethesdaMultitool stats FalloutNV.esm                     # record counts by type
BethesdaMultitool show FalloutNV.esm CraigBoone           # one record in detail
BethesdaMultitool esm convert FalloutNV.esm -o FalloutNV.pc.esm   # Xbox 360 plugin to PC
BethesdaMultitool archive extract "Fallout - Meshes.bsa" -o meshes
BethesdaMultitool dmp to-esm dump.dmp --pc-esm FalloutNV.esm -o Recovered.esm   # rebuild a plugin from a crash dump
```

Run them with the command-line build in `BethesdaMultitool-CLI`. Every command and subcommand is listed in the [command-line reference](docs/cli-reference.md).

## Documentation

- [Game support in detail](docs/compatibility/README.md): every game's page, how to open each release, and the biggest gaps
- [Command-line reference](docs/cli-reference.md)
- [Building from source](docs/building-from-source.md), including the developer tools and the project layout
- [Audio Transcriber](docs/audio-transcriber.md)
- Formats: [Xbox 360 ESM](docs/Xbox_360_ESM_Format.md), [DDX textures](docs/Xbox_360_DDX_Format.md), [PDB runtime structures](docs/PDB_Runtime_Structures.md), [script bytecode](docs/PDB_Script_Bytecode_Format.md), and the per-format notes in [docs/formats](docs/formats)
- [Acronyms](ACRONYMS.md) and the [changelog](CHANGELOG.md)

## License

Zero-Clause BSD (0BSD); see [LICENSE](LICENSE). Code ported from other projects keeps its own license, named in each ported file and reproduced in [THIRD_PARTY_LICENSES](THIRD_PARTY_LICENSES). [Credits](docs/credits.md) lists every library, ported project and format reference.
