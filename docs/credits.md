# Credits

Bethesda Multitool is licensed under Zero-Clause BSD ([LICENSE](../LICENSE)). The license texts of the components below are in [THIRD_PARTY_LICENSES](../THIRD_PARTY_LICENSES).

## Third-party components (included in the repository)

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
- SixLabors.ImageSharp 3.1.12 provides image processing under the [Six Labors Split License](../LICENSES/nuget/sixlabors.imagesharp/3.1.12/LICENSE).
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
[THIRD_PARTY_LICENSES](../THIRD_PARTY_LICENSES). Everything else is used strictly as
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
  and the DDF slot roles), the game wins. See [docs/formats/bos-level-worlds.md](formats/bos-level-worlds.md).

Fallout Tactics support is clean-roomed from prose format specifications: every
public Tactics tool is GPL-licensed and therefore incompatible with this project's
0BSD license, so no Tactics code is derived from them.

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
