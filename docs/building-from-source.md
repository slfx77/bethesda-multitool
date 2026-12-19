# Building from source

## Requirements

- The [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) that `global.json` selects (10.0.401 or a later 10.0.4xx patch)
- PowerShell 7 (`pwsh`) for the build script
- Windows for the GUI and the companion apps; Linux or macOS build the command line only
- Visual Studio C++ build tools, only for the native runtime bridge fixtures

## Clone

The repository uses two public submodules: [Multitool.Shared](https://github.com/slfx77/Multitool.Shared), the framework shared by the Multitool apps, and [DDXConv](https://github.com/slfx77/DDXConv). Keep both at the commits this repository records.

```bash
git clone --recursive https://github.com/slfx77/bethesda-multitool.git
cd bethesda-multitool
# An existing clone: git submodule update --init --recursive
```

## Build on Windows

```powershell
# Everything: GUI, command line, companion apps and tests, with the full analysis CI runs
pwsh -NoProfile -File tools/scripts/build.ps1 -Full -AnalyzerProfile Full
dotnet test --project tests/BethesdaMultitool.Tests/BethesdaMultitool.Tests.csproj -c Release -p:AnalyzerProfile=Full -p:Platform=x64 --no-build

# Run the GUI or the command line
dotnet run --project src/BethesdaMultitool -f net10.0-windows10.0.19041.0
dotnet run --project src/BethesdaMultitool -f net10.0 -- --help
```

For everyday work, `pwsh -NoProfile -File tools/scripts/build.ps1` builds the command line and tests with the `Development` analyzer profile; `-AnalyzerProfile Fast` skips the analyzers. Each profile has its own output folder, so use the same profile for restore, build and `--no-build` test commands. See [analyzer profiles](../shared/Multitool.Shared/docs/analyzer-profiles.md).

The native runtime bridge fixtures run separately with `pwsh -NoProfile -File tools/scripts/test-runtime-bridges.ps1` (pass `-PlatformToolset v143` for Visual Studio 2022).

## Build on Linux or macOS

The solution holds WinUI 3 projects that cannot be evaluated off Windows, so build the command-line project with `BuildTestsOnly`, which limits the targets to `net10.0`:

```bash
dotnet build src/BethesdaMultitool/BethesdaMultitool.csproj -c Release -p:BuildTestsOnly=true -p:AnalyzerProfile=Full -f net10.0
dotnet run --project src/BethesdaMultitool -c Release -p:BuildTestsOnly=true -f net10.0 -- --help
```

## Tests

The default test suite uses synthetic data only and needs no game files. Tests that read real game data are opt-in (`RUN_BUCKET_B=1`), as are those that create Direct3D devices (`RUN_GPU_TESTS=1`) or run the shader compiler (`RUN_SHADER_COMPILE_TESTS=1`).

## Continuous integration

Every push to `main` builds the Windows GUI, the command line, the companion apps and the tests, runs the tests, builds the Linux command line and checks the publish layouts. Releases are assembled from those builds.

## Developer tools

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

## Project layout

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
