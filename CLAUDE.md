# Bethesda Multitool - AI Assistant Instructions

## Project Overview

.NET 10.0 application for analyzing and converting Bethesda game data across The Elder Scrolls and Fallout titles (Morrowind through Starfield), on PC and console. Covers Xbox 360 memory dump analysis, file carving, and format conversion. Features WinUI 3 GUI (Windows), cross-platform CLI, and companion apps (BethesdaAudioTranscriber). Includes 8+ standalone tool projects (EsmAnalyzer, NifAnalyzer, PdbAnalyzer, RttiScanner, etc.).

## Critical Rules

### Tool Usage - NEVER use PowerShell for binary operations

- **NIF files**: Use `dotnet run --project tools/NifAnalyzer -f net10.0 -- <command> <file>`
- **ESM files**: Use main app CLI or EsmAnalyzer (see command reference below)
- **Never use** `2>&1` in PowerShell - breaks Spectre.Console ANSI output

### Rules that apply in every area

- **A build directory under `Sample/Builds` holds the unpacked game tree and nothing else.** Only CorpusTool deletes
  there (`--repopulate`); write outputs elsewhere. Transcripts live under `Sample/Transcripts/<build>/` and are
  irreplaceable work.
- **A repo-wide path sweep must exclude** `../CorpusTool/profiles/BethesdaMultitool.json` and
  `tests/BethesdaMultitool.Tests/Helpers/SampleCorpus.cs`: they define the build names.
- **The Windows `BethesdaMultitool.exe` is a GUI-subsystem app**: `& exe ... 2>&1` neither waits nor captures. Use
  `Start-Process -Wait -RedirectStandardOutput`.
- **Never extract an Xbox disc image (XDVDFS/XGD) with 7z** (wrong partition, exit 0). Open a `.chd` natively, not
  through `chdman extractcd` (one .bin for the whole disc: a redump's Redbook tracks vanish; `ChdFixture` is the
  test-only exception). Depot keys are never committed.
- **Never add notes, measurements or format detail to this file.** A new finding goes into the reference file for its
  area (create one, and add ONE index row, if none fits); a new settled topic goes into its file and adds only its
  name to the settled list. A command stays one line with a one-phrase comment. A "Do not get wrong" cell holds at
  most four short sentences, each a trap that silently produces wrong results.

## Reference notes (read before working in an area)

The notes that used to sit in this file live in the files below, moved word for word. Each holds the rules, layouts,
counts and traps for its area. Open the file for the area you are about to touch BEFORE changing code or relying on a
format detail.

Look in the game's file first: most of a game's own formats (archives, sprites, audio, maps, saves) are filed under
the game, whatever command reads them. The files named after commands hold what several games share (containers and
disc images, palettes, the model keys) and the movie formats: FLIC, VID, Smacker and Bink are all in `media-video.md`.
A pointer in the Area column names text that sits where a reader would not look.

| Area | File | Do not get wrong |
| --- | --- | --- |
| Command notes: search, stats (classic installs too), world, ESM, DMP, classic text, reports, saves, version tracking | `docs/formats/reference/commands-general.md` | `world preview` takes an EXACT -w (EditorID or hex FormID), never a substring or a default world; `world lod` an exact EditorID. Both write new files only. `dmp to-esm` output is ESM-flagged: name it .esm, never .esp. |
| Records, actor details, dialogue, speech and LIP | `docs/formats/reference/records-actors-dialogue.md` | Skyrim NPC_ never goes through Fallout template rules. A FUZ's embedded LIP owns its line, never a same-stem .lip. CPU `dialogue speak` times every LIP on the FO3/FNV clock (no TESV timing). Speech head motion is FO3/FNV PC only and targets the HIGHEST qualifying BPTD slot. |
| Xbox 360 ESM: field endianness measured per game | `docs/formats/reference/esm-xbox360.md` | The fixed little-endian overlay is GAME-SCOPED: Skyrim reads only SkyrimFixedLeFields, never New Vegas's offsets. In alternate-texture lists only the COUNT follows the record; every entry field stays little-endian. |
| Archives and disc images | `docs/formats/reference/archives-and-disc-images.md` | Several formats have no magic: the probe chain is exact arithmetic. Steam .sim string offsets are relative to +16; extraction needs the 16-byte LEGACY depot key. CHD cdfl hunks have no ECC bitmap and never strip ECC; CD audio is stored byte-swapped. Never take a census from `archive find` without -l (it defaults to 50). |
| Console builds: Oblivion X360, Morrowind Xbox | `docs/formats/reference/console-builds.md` | Oblivion X360 archives sit one folder down, found through Oblivion.ini. The Morrowind Xbox BSA is nameless and resolves BY HASH (snow.nif and xvaw.nif collide). Morrowind Xbox effects and voices are Xbox IMA ADPCM .wav, decoded by Shared, never by BMT (music is WMA; one .wav is AIFF). |
| Sprite commands and palette resolution | `docs/formats/reference/sprites-and-palettes.md` | Arena and Daggerfall share .IMG/.CIF/.RCI with different codecs (-g). A raw 768-byte .PAL is range-sniffed (all components <= 63 = 6-bit). |
| Video: FLIC, VID, Smacker, Bink and the Assets player | `docs/formats/reference/media-video.md` | A FLIC draws as its game's own player draws it (root entries only). Daggerfall VID delays are 185-sample units, NOT milliseconds. Smacker header flag 0x2 is Y-interlaced and 0x4 Y-doubled; its game comes from its location, never its name. A decline is stated, never played another way. |
| Audio commands (general), RIFF/WAVE | `docs/formats/reference/media-audio.md` | A single-file `audio decode` whose WAV would land on its own input is refused before anything is written. A WAV's duration is its DATA chunk's, not the file length less 44. |
| Explore > Assets: thumbnails, NIF model previews, tiles, the thumbnail cache (actor tiles: render-and-capture.md) | `docs/formats/reference/assets-gallery.md` | A model tile REFUSES a draw it cannot show truthfully (sky, water) and is stored only from a complete preparation. An adding or multiplying part is drawn over the stated gray backdrop, never as alpha. Any FALLOUT_VIEWER_* variable turns tile storage off. |
| Render and capture commands | `docs/formats/reference/render-and-capture.md` | `render npc --gpu` (original Skyrim, Oblivion, FO3, NV) is native capture and REFUSES sprite-only options. The Windows exe is GUI-subsystem: `& exe ... 2>&1` neither waits nor captures; use Start-Process -Wait -RedirectStandardOutput. The capture gate's control: the accepted image against its own mirror must fail. `generate-actor-thumbnails` skips an existing PNG before drawing: pass --force after a code or source change. |
| Model export: export nif, mesh info and mesh convert | `docs/formats/reference/model-export.md` | Cut-2 NIF keys are EXACT (version, user, BS, endian). BS 131+ store a uint where Process Script was; a BS 155 shader holds its data only when its Name is empty (else the .bgsm/.bgem). 4.0.0.2 and 10.x have no Block Size array; below 10.2.0.0 a 4-byte word precedes every block. Shared's writers silently write a palette light program in its default palette: a classic export is lit in its reader. |
| XnGine shared rules (Daggerfall, Battlespire, Redguard) | `docs/formats/reference/xngine.md` | All three engines display their native frame RIGHT-HANDED: readers and writers use the half turn (X, -Y, -Z) with faces in STORED corner order. The old Y flip wrote every mesh mirrored. Symmetric fixtures cannot see chirality. |
| The Elder Scrolls: Arena (TEMPLATE.DAT text and the synthesized records: commands-general.md) | `docs/formats/reference/arena.md` | Columns run EAST to WEST, rows NORTH to SOUTH. Every .INF chunk is stored transposed. *CEILING runs on every line: the LAST sets the wall height, but EVERY second number >= 32 rescales the platforms. RANDOM1.MIF is read loose first (the GLOBAL.BSA copy differs). |
| The Elder Scrolls II: Daggerfall | `docs/formats/reference/daggerfall.md` | Rotations are 2,048 units a turn and FALL.EXE NEGATES Y. A block's Z grid index is negated in a BMT document. A PAK's stored column c is map column c - 1. ART_PAL.COL is full-range 8-bit: never promote it as 6-bit; FMAP_PAL.COL alone goes through the 6-bit DAC (>> 2, then promoted: stored 220 shows 223). |
| Daggerfall music: HMI, General MIDI and FM renders | `docs/formats/reference/daggerfall-music.md` | HMI converts ENGINE-FAITHFULLY: output channels are claimed in play order, and CC 7 scales drum velocities. Renders are never normalized. FM needs the install's own HMIMDRV.386 and banks and REFUSES overrun songs. The GeneralUser GS bank is committed and never downloaded. |
| Battlespire (SPIRE.SND and loose WAV audio: media-audio.md) | `docs/formats/reference/battlespire.md` | Every BSI texel is even and reads HICL word t / 2; the CMAP only when there is no HICL (WHITE.BSI). ANGS: Y is negated. A mesh texture stem takes the FIRST BSI.BSA prefix match, not STEM.BSI. Save positions are raw BS6 units; walk records by the length word. |
| Redguard (.ROB container and DATA1.CAB: archives-and-disc-images.md) | `docs/formats/reference/redguard.md` | A .3DC parses as a .3D with NO error and returns WRONG points: route it first; its corner-1/2 UV slots are not UVs. SHADE.nnn lives in 3dart: a miss silently draws raw texels. Key maps by name hash, never the WORLD.INI index. A WLD is four 256 x 256 layers. |
| Fallout 1 and 2 | `docs/formats/reference/fallout-classic.md` | DAT1 LZSS: a raw block's length is the LOW 15 BITS of the header word. Palettes are 6-bit with sentinel 255s, and slides ship their own .PAL. A prototype resolves through its family .LST, never by file name. An ACM header that declares 2 channels is wrong for speech and effects (they are mono). |
| Fallout Tactics | `docs/formats/reference/fallout-tactics.md` | The .til flag word is version-shaped (v8 is a throwaway byte plus a u8). .spr v1 and v2 iterate in different orders. A save is an ARCHIVE; strings come in two encodings split by bit 31. A zlib stream's end is checked by its Adler-32, not by inflating. |
| TES Travels mobile games: Stormhold, Dawnstar, Oblivion mobile | `docs/formats/reference/travels-mobile.md` | A J2ME title IS its JAR: a JAR and its unpacked directory behave identically. A .cus transparent slot is the FIRST palette entry equal to the key color, not always slot 0. Stormhold and Dawnstar interiors are GENERATED: no file holds a cell. |
| Shadowkey (Explore > Maps filter default: daggerfall.md) | `docs/formats/reference/shadowkey.md` | A mesh skin is drawn ONE WORD LATER than stored: never fix the shift back. The reader mirrors record x (faces T0, T2, T1). Walls take the NEIGHBOR cell's band slot. .zon rows are stored flipped (H - y). |
| Oblivion PSP | `docs/formats/reference/oblivion-psp.md` | TEXTURENATIVE pixels are SWIZZLED. Draw the frame as stored: never mirror. A placed clump's stored root matrix is discarded; a stream-read clump walks in reverse, the clone restores order. A name no live dictionary holds draws untextured, as in the game. |
| Fallout: Brotherhood of Steel | `docs/formats/reference/brotherhood-of-steel.md` | CLEAN ROOM: never open bgda-explorer. A .CLP's page unit is the loader's (the slot-table CRC-32 decides). Texture alpha follows the TFX and the binding mesh. A VAG's rate is in its own header; stop at the SPU2 end marker. |
| Van Buren, the cancelled Fallout 3 prototype (the .grp probe: archives-and-disc-images.md) | `docs/formats/reference/van-buren.md` | EEN2 holds THREE strings before its five bytes; a chunk's length counts its 12-byte header. GENT string ids are ONE-BASED (zero-based names the 9mm ammunition with its own description). Identity is resource.rht's NAME.EXT, never the model string or the entry position. English.stf is Windows-1252: ASCII turns its 52 en dashes into '?'. |
| Sample corpus, CorpusTool and classic install fixtures | `docs/formats/reference/sample-corpus.md` | Exclude corpus.json and SampleCorpus.cs from every repo-wide path sweep. Media is DECLARED per file, never detected by extension. 7z reads an XGD image as Udf and returns the WRONG partition while succeeding. `Steam` and `PC` are different platforms. |

## DO NOT RE-INVESTIGATE

These have been thoroughly investigated. Do not spend time re-researching them:

- **Split INFO records**: Xbox has MORE INFO records than PC (37,525 vs 23,247). Expected — the converter merges them.
- **Use MemDebug XEX, not ReleaseBeta PE.** The ReleaseBeta PE (`PowerPC:BE:32:default`, 85K functions) produces `halt_baddata()` stubs due to VMX instructions lacking pcode semantics, overlapping functions, wrong SLEIGH spec.
- **The MemDebug project has NO PDB symbols loaded** (all functions are `Function_XXXXXXXX`). Name-based lookup won't work. Use address-based lookup with cvdump-extracted addresses.
- **PPC thunk detection**: `mfspr r12, LR` (`mflr r12`) = bytes `7D 88 02 A6`, never `7D 80 42 A6` or `7C 6C 02 A6`.
  Use Ghidra instruction API (`mfspr` + `bl` mnemonic check).
- **globals.txt module offsets** (`S_PROCREF: module, offset`) do NOT linearly map to VAs. Use `cvdump -s` output (`S_GPROC32: [section:offset]`) instead.

The longer settled topics moved, word for word, to the files below. They are just as settled: read the
file before touching its subject, and do not re-derive what it records.

- `docs/formats/reference/fallout3-newvegas-engine.md`: Fallout 3 / New Vegas skinned draw; Fallout 3 / New Vegas moon
  and fog by blend class; New Vegas daylight; Fallout 3 identity sweep; Fallout 3 / New Vegas screen effects: None,
  Bloom and HDR, and which games lack Bloom; Fallout 3 / New Vegas actor pose rotations are normalized; New Vegas
  placed-object idle. Do not
  get wrong: FO3/FNV skinned draws blend LINEARLY; raw-NIF scenes
  (Model Tools, Assets, `render model`) still blend them as DQ wherever every joint matrix is rigid, a known gap. In
  both games the sun LIGHT is not the disc: normalize(-x, fSunYExtreme, fSunZExtreme), color unscaled. The moon halo
  alpha is linear, no exponent. FO3's script command table is not New Vegas's.
- `docs/formats/reference/terrain-and-water.md`: Child-worldspace terrain, Fallout 3 / New Vegas / Skyrim; Oblivion
  remap cull; Flat default plane, Fallout 3 / New Vegas / Skyrim / Oblivion; Land triangulation, Fallout 3 / New Vegas /
  Skyrim / Oblivion; Exterior cell water, Fallout 3 / New Vegas / Skyrim / Oblivion; Skyrim land after a loading screen.
  Do not get wrong: After RecordCollection.MergeWith call ApplyParentLandRulesToMergedRecords. XCLC hide bits come from
  the winning record only. A square splits SW-NE when c + r is even. Cell water stays iff the LAND minimum is strictly
  below it.
- `docs/formats/reference/oblivion-engine.md`: Oblivion grass (CreateGrass); Oblivion fire cards: lighting mode 0,
  legacy stencils, billboard frames; Oblivion flames: FlameNode attachment and the flipbook; Oblivion shields hang from
  their Prn parent; Oblivion actors stand with the weapon sheathed; Oblivion sky: cloud layers, color windows, stars,
  moons and HDR eye adaptation; Oblivion screen effects: None, Bloom and HDR. Do not get wrong: Shields and weapons hang
  from their Prn node (case-sensitive), never Fallout 3's left-wrist rule or the hand. CloudDome:0 is DNAM, not CNAM.
  HDR adaptation weights the HISTORY, the reverse of FO3/FNV. A GRAS of density 30 or less never grows.
- `docs/formats/reference/skyrim-original.md`: Original Skyrim speech; Original Skyrim actors; Original Skyrim actor
  pose; Skyrim on Xbox 360: Havok files, shader flags and actors. Do not get wrong: An actor has ONE NIF profile, its
  skeleton's (BS 83, or Special Edition's BS 100): a mixed actor is refused. HKX binds bones by name; never apply the
  HKX scale. Never dedupe shared partition-map vertices: the original release blends them again, Special Edition keeps
  the last pair's blend. An Xbox 360 model stores Shader Flags 2 before Shader Flags 1.
- `docs/formats/reference/morrowind-engine.md`: Morrowind fixed-function rules; Morrowind actors drawn from their body
  parts; Morrowind text is Windows-1252; Morrowind cells merge by grid and name; Morrowind land texture blending;
  Morrowind exterior sea; Morrowind places on the 2D map. Do not get wrong: Specular is never on for a Morrowind NIF.
  ResolveFile swaps only .tga/.bmp to .dds, tried first. No shape under a RootCollisionNode is drawn. Text-key frames
  are ROUND(float32(t x 15)), half to even.
- `docs/formats/reference/fallout4-fallout76.md`: Localized strings in record views, Fallout 4 / Fallout 76 / Skyrim;
  Fallout 4 / Fallout 76 record profiles; Fallout 76 object LOD; Fallout 4 BSLightingShader materials; Fallout 4 HDR
  image space; Fallout 4 precombined geometry; Fallout 4 mesh detail steps; Fallout 76 terrain LOD; Fallout 76 terrain
  file origin; Fallout 76 material swaps; Fallout 4 directional ambient; Fallout 76 exterior ambient; Fallout 76 sky
  light; Fallout 4 scenes as data; Fallout 76 dialogue; Fallout 76 scenes as data. Do not get wrong: Lstrings read their
  table by LOADER CLASS, not signature, from the plugin's OWN tables. FO76 takes FO4's layout only where measured
  unchanged; its LOD Matrix44 floats are in FILE order,
  and a LOD copy is never paired with a REFR by position. A resolved Fallout 4 .bgsm REPLACES the block's whole texture
  set: no per-slot block fallback. A BSMeshLODTriShape's sizes are cumulative: level 3 is everything and the NEAREST.
- `docs/formats/reference/starfield.md`: Starfield CE2 layered materials; Starfield record layouts. Do not get wrong:
  Mask bits 31 and 32 of a Starfield.exe technique id before matching; CreationKit's ids differ. A layer's BlendMode
  ordinal is not a StarfieldMaterialAlphaBlenderMode: never cast. Never emit-all: it rewrites the seven committed
  schemas. Only the gated types decode; the Fallout 76 layouts fail on 106 keys.

## Main App CLI Commands (btool)

```bash
# Notes on each command and format live under docs/formats/reference/ (the "Reference notes" table above).
# This block lists the commands only; `<command> --help` prints the options.
# Run main app
dotnet run --project src/BethesdaMultitool -f net10.0 -- <command> <args>

# Format-agnostic commands (auto-detect file type: ESM, DMP, ESP)
search text <file-or-dir> <pattern>    # Text search in any binary file
search hex <file-or-dir> <hex-pattern> # Hex byte search (e.g., "6B F8 11 00")
stats <file> [--json [-o <new>]]       # Record type statistics (categorized table); --json: the Overview's cards
list <file> [-t TYPE] [-f FILTER]      # Browse reconstructed records
show <file> <formid-or-editorid>       # Inspect record detail (NPC, quest, etc.)
diff <fileA> <fileB> [-t TYPE] [-f ID] # Compare records between any two files, folders or disc images
analyze <file>                         # Analyze memory dump structure
world <markers|cell|persistent|heightmap|preview|lod> <file>  # World/terrain analysis (subcommands only)
world preview <plugin> -w <world> --x X --y Y -o <new.png>  # Windowless CPU 2D terrain PNG
world lod <data-folder-or-file> -w <world> [--x X --y Y [--terrain]] [--json] [-o <new.json>]  # Object LOD census (`88f7cefb9`), Fallout 76 terrain grids

# ESM commands
esm <file>                      # Default ESM analysis
esm stats <file>                # Record type statistics
esm dump <file> <type>          # Dump records of type
esm trace <file> -o <offset>    # Trace structure at offset
esm convert <file>              # Convert Xbox 360 ESM to PC format
esm reports <input> -o <dir>    # Emit GECK-style CSV/TXT per record type
esm semdiff <f1> <f2>           # Semantic field-by-field diff
esm diff --xbox <f> --converted <f> --pc <f>  # Unified 2/3-way diff
esm cell objects <file> <cell>  # List placed objects in a cell
esm cell npc-trace <file> <id>  # Trace NPC from FormID to cell
esm actor-details <source> <form-id> [--level N [--seed S]] [--output <new.json>] [--load-order <plugins...>]  # The Actor details of the GUI as JSON, from a plugin or a dump (Morrowind: its body-part plan)
esm records <file> [--json] [-o <new>] [--record <formid-or-editorid>]... [--rows N]  # The Records tree and record panels as the app builds them

# Archive commands
archive list <file>                 # List files in an archive
archive extract <file> -o <dir>     # Extract archive contents (-c/--convert: BSA Xbox->PC only)
archive info <file>                 # Archive statistics (BSA flags or BA2 header, format-aware)
archive find <file> <pattern>       # Find files matching pattern
archive inspect <file> <name>       # Inspect one file's metadata + leading bytes
archive rawdump <file> <off> <len>  # Raw hex dump at offset
archive file-compare <a> <f> <e>    # Compare an archived file vs an extracted copy
# BSA/Xbox-360-only (emit a graceful note when handed a BA2 — BA2 is PC-only, no writer):
archive convert <file>              # Convert Xbox 360 BSA -> PC BSA (extract, convert, repack)
archive validate <file>             # Validate BSA round-trip (extract -> repack -> compare)
archive compare <fileA> <fileB>     # Compare two BSA headers/folder hashes

# Sprite commands (classic-game 2D art -> PNG; the `render` sibling for palettized formats)
sprite render <file> -o <dir>              # Decode a loose image to PNG frames
sprite render <archive> -e <entry> -o <d>  # ...or an entry inside an archive
sprite info <file> [-e <entry>]            # Frame count/sizes/offsets without writing PNGs

# Classic (pre-Morrowind) commands
classic text <install-dir>                 # Dump authored text from a classic install
classic text <TEMPLATE.DAT|file.INF>       # ...or from one file (also TEXT.RSC / BOKnnnnn.TXT)
video info <file> [-e <entry>]             # Geometry, frame count, fps, palette switches/blocks
video export <file> -o <dir> [--every N]   # Render frames to PNG (VID also writes its audio WAV)
audio decode <file> -o <dir>               # Decode classic audio to WAV
audio decode <archive> --all -o <dir>      #   ...or every supported file in an archive (-e for one)
audio info <file> [-e <entry>]             # Sample rate, depth, duration, loop/text metadata
classic exe <A.EXE> [-o <out>] [--info]    # Unpack the PKLITE-compressed Arena executable
classic mesh info <archive|.3D|dir> [-e X]  # Mesh archive summary, or one mesh's census
classic mesh export <archive|.3D|dir> -e X -o <dir>  # One mesh -> GLB
classic block info <BLOCKS.BSA|dir> [-e NAME]  # Daggerfall block archive census, or one block
classic block export <BLOCKS.BSA|dir> -e NAME -o <dir> [--scale N]  # A textured GLB of the whole block, plus PNGs
classic dungeon info <ARENA2|dir> [-e NAME] [-l N]  # List MAPS.BSA dungeons, or one dungeon's block grid
classic dungeon export <ARENA2|dir> -e NAME -o <dir>  # Assemble a whole dungeon into one textured GLB
classic level info <BS6.BSA|.BS6|dir> [-e NAME]  # Battlespire level census, or one level
classic level export <BS6.BSA|.BS6|dir> -e NAME -o <dir>  # Assemble one level into a single GLB
classic map info <file> [-e <entry>]       # Map dimensions, levels, .INF refs, locks/triggers
classic map export <file> -o <dir>  # Arena: textured top view PNG; other formats: layers (--scale px/voxel)
classic map export <DF root> --world-entry <id> -o <dir>  # Daggerfall: an exterior's, wilderness's or dungeon's textured top view
classic map export <PSP tree|ISO|CHD> --world-entry oblivion-psp/zone/<key> -o <dir>  # Oblivion PSP: a zone's top view (--colors stored: the stored-color picture)
classic map export <BoS install|disc image|level .DDF/.CLP> [-e <level>] -o <dir>  # Brotherhood of Steel: a level's top view, lighting, height and automap PNGs
classic map export <Van Buren install> --world-entry van-buren/level/<name> -o <dir>  # Van Buren: a level's lit top view with its roofs off and on, heights, area map and walk grid PNGs
classic map export <J2ME JAR|its folder> --world-entry oblivion-mobile/level/<stem> [--colors annotated [--script NAME]] -o <dir>  # Oblivion mobile: floor, overlay, passability and composed PNGs, or the annotated map
classic map export <Shadowkey application folder> --world-entry shadowkey/zone/<name> -o <dir>  # Shadowkey: a zone's lit floor plan (--colors diagnostic: three diagnostic PNGs)
classic map export <Stormhold or Dawnstar JAR|its folder> --world-entry travels/dungeons -o <dir>  # Stormhold, Dawnstar: the area layout with generated floor plans (travels/dungeon/<n>: one area)
classic screen export <Stormhold or Dawnstar JAR|its folder> --world-entry travels/dungeon/<n> --cell x,y --facing n|e|s|w [--no-objects] -o <dir>  # Stormhold, Dawnstar: the view area of the game's screen (176 x 156) with its objects, and its report
classic actors export <Stormhold, Dawnstar or Oblivion mobile JAR|its folder> -o <dir> [-e <EditorID>]  # Each actor's pictures as PNG files, its text and an index (new files only)

# Render commands (output: PNG sprites)
render <path> -o <dir>                     # Render single NIF to PNG
render <dir> -o <dir>                      # Batch render all NIFs in directory
render <prefix> --bsa <bsa> -o <dir>       # Batch render NIFs from BSA by prefix
render npc <meshes-bsa> --esm <e> -o <dir>  # Actor sprites; --gpu is native capture on original Skyrim, Oblivion, FO3, NV and Morrowind
generate-actor-thumbnails <install-or-data-folder> -o <dir> [--filter F] [--limit N] [--size N] [--force]  # Daggerfall/Fallout 1–2 creature sprites on Windows and Linux; equipped 3D portraits on Windows
render model <folder-or-archive> --asset <path.nif> -o <new.png>  # One NIF as its Explore > Assets tile draws it
render classic-model <archive-or-folder> --asset <id-or-name> -o <new.png>  # A classic mesh as its Assets tile
render classic-world <data-root> --list [-e <filter>]   # A classic install's world catalog (id, views, kind)
render classic-world <data-root> -e <id> -o <new.png>  # Headless capture of one classic world's 3D view (Windows build only)
render classic-world-compare <accepted.png> <candidate.png> [--report <new.json>]  # The classic capture parity gate's comparer
render world-terrain <plugin> -w <world> --x X --y Y -o <new.png>  # Windowless native D3D12 terrain + materials PNG
render world-terrain <plugin> -w <world> --x X --y Y --view perspective -o <new.png>  # Fallout 76: one perspective frame of the ground grids
render world <plugin> -w <world> --x X --y Y -o <new.png>  # The world-terrain capture plus placed objects and supported actors

# Export commands (output: GLB/glTF models)
export nif <path> -o <dir>  # Export a NIF model to GLB
export npc <meshes-bsa> --esm <e> -o <dir>  # Export NPC with FaceGen morphs + equipment
export scripts <esm|dmp|Oblivion mobile JAR|its folder> -o <dir>  # One file per script: SCPT source verbatim (.gek for FO3/FNV, else .txt), else its decompiled reconstruction; Oblivion mobile: its listing
export scripts <Fallout 1 or 2 install|its DATA folder> -o <dir>  # A listing per .INT, the install naming the game
export scripts <Redguard install> -o <dir>  # A listing per object script, with the game's own names and spoken lines
mesh info <model> | mesh convert <model> <out>  # The shared model workflow (ModelDocument -> GLB or Blender package)

# DMP commands
dmp to-esm <file> -o <out>  # Rebuild a loadable ESM-flagged plugin from a dump (name it .esm)
dmp modules <file>              # List loaded modules
dmp regions <file>              # List memory regions
dmp va2offset <file> <address>  # Convert VA to file offset
dmp hexdump <file> <address>    # Hex dump at address
dmp analyze <directory>          # Unified DMP analysis (persistent refs, map markers, runtime structs)
dmp buffers <file>              # Memory buffer analysis
dmp coverage <file> [-f json]   # Runtime structure coverage analysis; json: the Coverage tab's tables and gaps
dmp compare <f1> <f2>           # Cross-build HTML/JSON/CSV diff (weapons, NPCs, map markers, …)
dmp formtype-census <file>      # FormType distribution analysis
dmp game-time <file-or-dir>     # In-game date/time (game-clock GLOBs) per dump, sorted by build date
dmp rtti <file>                 # RTTI structure scanning

# Report validation commands (sanity-check generated reports)
report validate <input>                    # Check every field value against declared domains
report consistency <inputs...>             # Pairwise cross-build diff (loads ESM/DMP directly)
report consistency --from-html <compare>   #   …or reuse an existing dmp-compare HTML directory

# Dialogue commands (⚠ verify, debug and unattributed have classes but are NOT registered: DialogueCommand.Create)
dialogue stats <file>           # Dialogue parse statistics
dialogue tree <file> [-q 0xQUEST] [-l N] [-o <out>]  # Dialogue tree hierarchy
dialogue tree <Fallout 1 or 2 install> [-q <script>] [-l N] [-o <new>]  # Its .INT scripts' conversations
dialogue topic <file> <formid>  # One topic and its INFO lines
dialogue npc <file> [<npc>] [--list]  # Browse dialogue by NPC
dialogue player-lines <file> <npc> [-o <out>] [--include-promptless]  # Lines the player can say to an NPC
dialogue provenance <dmp> <formid> [--hex]  # Where a dump's INFO/DIAL came from (runtime struct, ESM bytes, scripts)
dialogue views <xml|DialogueViews dir|Scripts.zip> [--json]  # Creation Kit DialogueViews sidecars, never records
dialogue audio <source> --plugin P (--info 0xID --response N | --media 0xID) [--voice V] [--json] [-o <dir> [--force]]  # One voice file by original plugin, INFO and response; Starfield by its WEM File ID
dialogue audio-catalog <source> [--plugin-file P...] [--format json|csv] [-o <new>]  # Voice files x INFO, orphans
dialogue speak <lip> (--speech-delay S | --master P...) [--time T,...] [--interval S] [-o <dir>]  # Headless speech probe
dialogue scene <plugin> <scene>  # One Fallout 4, Fallout 76 or Starfield scene: its phases, lines, choices and links

# LIP commands (facial animation samples; docs/formats/lip-fo3-fnv.md)
lip inspect <file.lip> [--json] [--samples]  # One bare LIP's stored weights (read-only)

# Save game commands
save decode <file>              # Decode Xbox 360 save game file
save report <file>              # Generate save game analysis report

# Version tracking commands
version-track inventory [--builds <dir>] [--dumps <dir>]  # Build timeline w/ PE-timestamp dates
version-track extract <file>    # Full snapshot of one ESM/DMP (slow: scans textures/geometry/runtime)
version-track report            # Cross-build comparison report
```

### EsmAnalyzer Commands (niche debugging)

```bash
# Run EsmAnalyzer (fast build, niche commands)
dotnet run --project tools/EsmAnalyzer -c Release -- <command> <args>

# Structure analysis
grups <file>                    # GRUP structure, nesting, duplicates
toft <file>                     # Xbox 360 TOFT streaming cache

# Land/export
land-summary <file>             # LAND subrecord summary
export-land <file>              # Export LAND as images/JSON
worldmap <file>                 # Generate worldspace heightmap

# Comparison
compare land <f1> <f2>          # Compare land records
compare cells <f1> <f2>         # Compare cell records
compare heightmaps <f1> <f2>    # Compare heightmap data

# Search/validate
search text <file> <pattern>    # ASCII text search
search hex <file> <offset>      # Hex dump at offset
search locate <file> <offset>   # Locate record at offset
validate structure <file>       # Validate record structure
validate deep <file>            # Deep record validation

# DMP (niche — scripts, rendering, module extraction)
dmp scripts list <file>         # List scripts in DMP
dmp scripts show <file> <id>    # Show script details
dmp scripts compare <file>      # Compare SCTX vs SCDA
dmp scripts crossrefs <file>    # Cross-reference chain diagnostics
dmp render-map <directory>      # Render map marker overlay PNGs
dmp extract-module <file>       # Extract game exe for Ghidra

# Other niche
gen-facegen <ctl-file>          # Generate C# code from si.ctl
worldmap-diag <file>            # World map category diagnostics
category-audit <file>           # Map category audit
orphan-refs <file>              # Find orphaned FormID references
```

### Semantic Diff (semdiff) - Primary debugging tool

```bash
# Compare specific FormID between converted and PC reference
dotnet run --project src/BethesdaMultitool -f net10.0 -- esm semdiff <converted.esm> <pc_reference.esm> -f 0x0017B37C

# Compare all records of a type
dotnet run --project src/BethesdaMultitool -f net10.0 -- esm semdiff <converted.esm> <pc_reference.esm> -t PROJ --limit 50

# Show all fields, not just differences
dotnet run --project src/BethesdaMultitool -f net10.0 -- esm semdiff <file1> <file2> -f 0x12345678 --all
```

## Tool Projects

| Tool                                      | Purpose                                                                                                                                                                          | Run command                                                                                      |
| ----------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------ |
| EsmAnalyzer                               | Niche ESM/DMP debugging (~60 commands)                                                                                                                                           | `dotnet run --project tools/EsmAnalyzer -c Release -- <cmd>`                                     |
| NifAnalyzer                               | NIF structure analysis (blocks, geometry, skin, havok)                                                                                                                           | `dotnet run --project tools/NifAnalyzer -f net10.0 -- <cmd>`                                     |
| PdbAnalyzer                               | PDB symbol extraction, struct layout generation                                                                                                                                  | `dotnet run --project tools/PdbAnalyzer -- <cmd>`                                                |
| RttiScanner                               | RTTI + operator new extraction from raw binaries                                                                                                                                 | `dotnet run --project tools/RttiScanner -- <cmd>`                                                |
| EgtAnalyzer                               | FaceGen EGT texture analysis                                                                                                                                                     | `dotnet run --project tools/EgtAnalyzer -- <cmd>`                                                |
| TextureAnalyzer                           | DDX/DDS texture analysis and conversion                                                                                                                                          | `dotnet run --project tools/TextureAnalyzer -- <cmd>`                                            |
| SignatureScanner                          | File signature matching in memory dumps                                                                                                                                          | `dotnet run --project tools/SignatureScanner -- <cmd>`                                           |
| TerrainAnalyzer                           | Heightmap/terrain analysis                                                                                                                                                       | `dotnet run --project tools/TerrainAnalyzer -- <cmd>`                                            |
| EsmSchemaGen                              | Generate per-game C# record schemas from xEdit wbDefinitions                                                                                                                     | `dotnet run --project tools/EsmSchemaGen -- <cmd>`                                               |
| CorpusTool (sibling repo `..\CorpusTool`) | Build `Sample/Builds` + `../Media` from `../CorpusTool/profiles/BethesdaMultitool.json`; one exe shared with NeversoftMultitool and AweMultitool (see "Regenerating the corpus") | `../CorpusTool/bin/CorpusTool.exe verify --config ../CorpusTool/profiles/BethesdaMultitool.json` |
| ShaderProbe                               | Extract/probe FNV shaderpackage.sdp for renderer parity                                                                                                                          | `dotnet run --project tools/ShaderProbe -- <cmd>`                                                |

## Key Source Directories

```
src/BethesdaMultitool/
├── CLI/
│   ├── Commands/
│   │   ├── Analysis/       # search, stats, list, show, diff, compare, world, analyze
│   │   ├── Esm/            # esm convert/stats/dump/diff(5 variants)/semdiff/cell
│   │   ├── Bsa/            # bsa list/extract/convert/find/validate/debug
│   │   ├── Dmp/            # dmp modules/regions/buffers/coverage/compare/rtti/formtype-census
│   │   ├── Dialogue/       # dialogue stats/tree/topic/npc/player-lines/provenance/views/audio/audio-catalog/speak
│   │   ├── Export/         # export nif/npc (GLB model export)
│   │   ├── Save/           # save decode/report
│   │   └── Version/        # version extract/inventory/report/track
│   ├── Rendering/          # Pipeline implementations for render/export commands
│   │   ├── Nif/            # NifExportPipeline.cs (NIF→PNG/GLB)
│   │   ├── Npc/            # NpcRenderPipeline.cs + NpcExportPipeline.cs (head+body+equipment), NpcNativeCapture12.cs (--gpu), ActorThumbnailBatch.cs (generate-actor-thumbnails)
│   │   └── Gltf/           # GLB validation
│   ├── Formatters/         # Semdiff formatting, diff resolution
│   ├── Show/               # Record display renderers (Actor, Item, Quest, Misc, Generic, Magic, WorldObject)
│   └── Shared/             # CLI helpers, progress bars, table builders
├── Core/
│   ├── Semantic/           # SemanticFileLoader (format-agnostic ESM/DMP/ESP loading)
│   ├── Formats/
│   │   ├── Esm/            # ESM parsing, conversion, runtime reading, export
│   │   │   ├── Conversion/ # Xbox→PC converter engine (see ESM Conversion section)
│   │   │   ├── Runtime/    # PDB-based DMP struct readers (Readers/Generic/ + 24 specialized)
│   │   │   ├── Export/     # CSV, GECK reports, cross-dump comparison
│   │   │   ├── Parsing/    # ESM record/subrecord parsing
│   │   │   ├── Analysis/   # Semantic analysis
│   │   │   ├── FaceGen/    # FaceGen coefficient handling
│   │   │   ├── Script/     # Script bytecode parsing
│   │   │   ├── Records/    # Per-record-type models (split from Models/)
│   │   │   ├── Subrecords/ # Per-subrecord parsers
│   │   │   ├── Presentation/ # Display/formatting helpers
│   │   │   ├── Enums/      # ESM enum definitions
│   │   │   └── Models/     # Shared record data models
│   │   ├── Nif/            # NIF mesh format
│   │   │   ├── Rendering/  # Rasterizer, FaceGen morpher, GPU sprites, NPC assembly
│   │   │   │   └── Npc/Composition/  # NPC + Creature render/export composition planners
│   │   │   ├── Skinning/   # Skin data/partition parsing + LBS/DQS
│   │   │   ├── GeometryAnalysis/ # Packed geometry, topology
│   │   │   ├── Conversion/ # NIF endian conversion
│   │   │   └── Schema/     # NIF format schema (nif.xml)
│   │   ├── Fallout4/       # Fallout 4 precombined geometry readers (Precombined/)
│   │   ├── Havok/          # HKX: Havok 2010.2 packfiles, 32-bit (PC, X360), 64-bit (poses: old Skyrim; 2 SE starts)
│   │   ├── SaveGame/       # Changed form decoder (ACHR, ACRE, REFR, QUEST, etc.)
│   │   ├── Travels/        # TES Travels mobile: Stormhold/, Dawnstar/, OblivionMobile/,
│   │   │                   #   Shadowkey/, OblivionPsp/, Generation/, View/ (J2ME is BIG-endian, Shadowkey LITTLE)
│   │   ├── Zip/            # PkZipParser — plain PKZIP for the J2ME JARs and Tactics .bos
│   │   ├── Bsa/            # BSA archive parsing + extraction
│   │   └── ...             # Dds, Ddx, Bik, Lip, Xma, Xdbf, Png, Subtitles
│   ├── Minidump/           # DMP parser, RTTI reader, FormType census, module extraction
│   ├── RuntimeBuffer/      # Runtime string extraction, pointer analysis, ownership
│   ├── Pdb/                # PDB global resolver
│   ├── Carving/            # Memory carver (file signature extraction)
│   ├── Coverage/           # DMP structure coverage analysis
│   ├── Repack/             # Xbox 360 New Vegas install to PC repacker (`repack <source> <output>`, Repacker tab)
│   └── Utils/              # General utilities
└── App/                    # WinUI 3 GUI (net10.0-windows TFM only)
    ├── Controls/           # XAML user controls (WorldMapControl, etc.)
    ├── Tabs/               # GUI tabs (SingleFileTab, BatchModeTab)
    ├── Helpers/            # Property panel rendering, save tree, dialogs (the Records tree builder: Core/EsmView)
    └── HexViewer/          # Virtual-scrolling hex editor

src/BethesdaMultitool/Core/Formats/Esm/Conversion/
├── EsmConverter.cs                     # Main conversion orchestrator
├── EsmConverterConstants.cs            # Conversion constants
├── EsmEndianHelpers.cs                 # Endian swap utilities
├── EsmHelpers.cs                       # Compression, general utilities
├── Indexing/
│   ├── EsmConversionIndexBuilder.cs    # Pre-scan index for merging
│   └── EsmConversionStats.cs           # Conversion statistics
├── Processing/
│   ├── EsmGrupWriter.cs               # GRUP record writing
│   ├── EsmInfoMerger.cs               # Split INFO record merging
│   ├── EsmRecordWriter.cs             # Record writing
│   └── EsmSubrecordConverter.cs        # Subrecord byte-swapping
└── Schema/
    ├── SubrecordSchemaRegistry.cs      # Field type definitions (+ partial files)
    ├── SubrecordSchema.cs              # Schema structures
    ├── SubrecordSchemaProcessor.cs     # Schema application logic
    └── SubrecordFieldType.cs           # Field type enum

tools/EsmAnalyzer/                      # Niche debugging commands (fast build)
├── Commands/                           # ~56 command files
└── GlobalUsings.cs                     # References main project namespaces
```

## Xbox 360 ESM Conversion

### Hybrid Endianness

Xbox 360 ESM uses mixed endianness:

- Record/subrecord headers: Big-endian
- Most data: Big-endian (FormIDs, floats, integers)
- Some fields: Already little-endian (e.g., INDX quest stage indices)

The `SubrecordSchemaRegistry` defines field types:

- `UInt16` / `UInt32` / `Float` - Big-endian, byte-swapped
- `UInt16LittleEndian` / `FormIdLittleEndian` - Preserved as-is

The game-scoped little-endian overlay and the alternate-texture layout, as measured on the Xbox 360 masters:
`docs/formats/reference/esm-xbox360.md`.

### Platform-Specific Subrecords

- **PNAM** in INFO records: Present on Xbox, stripped during conversion

### Known Content Differences (NOT conversion bugs)

Many records differ between Xbox and PC due to genuine content differences, not conversion issues:

- **LSCR LNAM order**: the console masters list a load screen's LNAM (location) subrecords in the reverse of the PC order on every load screen with two or more (New Vegas Xbox 360 and PS3 6 of 6, Fallout 3 Xbox 360 22 of 22; measured 2026-11-16, where 2026-09-02 had counted 2 records): an unordered list, genuine content, not a converter bug. Not every other LSCR converts byte-identical: 3 New Vegas console records convert with Grid Y and Grid X transposed (the grid pair is one big-endian dword there), an open defect
- **LVLO padding bytes**: Xbox has `FA 06`, PC has `15 06` - both are valid, semantically equivalent
- **AIDT unused bytes**: Xbox has zeros, PC has non-zero values - likely PC-only data
- **Various counts**: Xbox has more/fewer records in some categories (REFR +2369, etc.)

When debugging, focus on fields showing **DIFF** in semantic comparison, not just byte differences in padding.

## Standard File Paths

### Sample Directory Layout

⚠⚠ **RESTRUCTURED 2026-09-07.** `Sample/Full_Builds/` is GONE — every build moved into
`Sample/Builds/` under a computed name, and the non-build fixtures were regrouped. Notes written
before that date use the old paths.

⚑⚑ **GENERATOR RELOCATED 2026-09-09.** The corpus is defined by `../CorpusTool/profiles/BethesdaMultitool.json` (private, git-ignored)
and built by **CorpusTool**, a sibling repo at `..\CorpusTool` shared with NeversoftMultitool and
AweMultitool. The in-repo `tools/corpus/SampleGenerator` was deleted that day (`git log --
tools/corpus/SampleGenerator` has its history). See "Regenerating the corpus" below.

Original media lives in the shared sibling `../Media/<build>/` (since 2026-09-13);
extracted builds stay in `Sample/Builds/`. `mediaPeers` identifies the other projects
sharing Media. `claimed` reserves `Media/New` for intake, `Media/Reference` for supporting
material, and `Media/Preservation` for packages outside the active build corpus.

```
Sample/
├── Builds/                 # THE CORPUS: game files only. 55 builds / 137.5 GB, nothing else
│   └── Game Name (yyyy-M-d, Platform - Kind)/
├── ReverseEngineering/     # binaries staged for Ghidra: X360 + Fallout 3 exes copied from their builds,
│                           #   Geck.exe a fixture from ../Media/Reference (the LAA exe and the DRM-free
│                           #   runtime dump were removed 2026-09-25; NvseFaceGenProbe re-dumps the latter)
├── Catalog/                # CorpusTool output, kept OUT of Builds/ (+ steam_depot_keys.txt, never checked in)
│   ├── catalog.json/.md    # census + the deliberate-exclusion list
│   └── builds/<name>.json  # per build: sources, date provenance, notes, each media item's CHD SHA1
├── MemoryDumps/            # Xbox 360 crash dumps          (was MemoryDump/) — a CorpusTool `fixtures` tree:
│                           #   regenerated as-is from its retained archive under ../Media/Reference
├── DebugSymbols/           # symbol file + the executable it maps onto; every folder is recreated by CorpusTool
│   ├── <build name>/                                       per-build copy rule (not the three X360 prototypes)
│   ├── Fallout - New Vegas (X360)/<date> <config>/         11 sets from the X360 prototypes (was PDB/)
│   ├── Fallout 4 (PC)/                                     fixture from ../Media/Reference (was Sample/Fallout 4/)
│   ├── The Elder Scrolls IV - Oblivion Remastered (PC)/    fixture (was Sample/Oblivion Remastered/)
│   └── The Elder Scrolls V - Skyrim (PC)/                  fixture (was Sample/Skyrim/)
├── Textures/               # an extracted copy no test reads since 2026-10-14 (deleting it is the owner's call)
├── Reference_Code/         # Source code from useful projects
├── Saves/                  # Save game files from 360 prototypes (for save decode testing)
├── TCRF/                   # Reference documentation for article writing
└── Unpacked_Builds/        # extracted July 2010 and PC trees; no test reads them since 2026-10-14
    ├── 360_July_Unpacked/
    └── PC_Final_Unpacked/
```

"Regenerating the corpus", how the corpus is defined and dated, and what each build holds:
`docs/formats/reference/sample-corpus.md`.

⛔ **Tests read the BUILDS, never extracted trees** (owner ruling 2026-10-14). `Sample/ESM` and `Sample/Meshes` are
gone; their masters were byte-identical to the build masters (360_final = the X360 Final and August prototype
`Data/FalloutNV.esm`, md5 2e80a50a...; pc_final = the 2022 Steam build's, md5 fd13cc17...; 360_proto was, by
inference, the July 2010 prototype's).

### Full Game Builds (for rendering — needs BSAs + textures)

- **Xbox 360 final**: `Sample/Builds/Fallout - New Vegas (2010-8-22, X360 - Final)/Data/`
  (the build is the game partition's tree — `default.xex`, `Data/`, `nxeart`, `AvatarAssetPack`; the XGD2
  image is `../Media/<build>/Fallout - New Vegas (USA, Europe).chd`, declared `keepPacked`)
- **Xbox 360 Aug 2010**: `Sample/Builds/Fallout - New Vegas (2010-8-22, X360 - Prototype)/Diskuild_1.0.0.252/Data/`
- **Xbox 360 July 2010**: `Sample/Builds/Fallout - New Vegas (2010-7-21, X360 - Prototype)/FalloutNV/Data/`
- **PC final**: `Sample/Builds/Fallout - New Vegas (2022-5-24, Steam - Final)/Data/` (patch 1.4)
- **PC retail DVD**: `Sample/Builds/Fallout - New Vegas (2010-9-16, Steam Disc - Final)/` — the unpacked disc
  plus `FalloutNV/` (the 431 files decrypted from the `.sid`s); the image is the CHD under `../Media/<build>/`
- **PC install**: `E:\SteamLibrary\SteamApps\common\Fallout New Vegas\Data\`

### Classic Game Installs (pre-Morrowind catalog)

All under `E:\SteamLibrary\SteamApps\common\`. Data root is what `ClassicGameLocator`
detects; pass it (Arena: the install root too) to `stats`, and a file under it to `archive`/`sprite`.

| Game            | Install subdir                          | Data root          | Notes                                                                                                                                                                                                                                     |
| --------------- | --------------------------------------- | ------------------ | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Arena           | `The Elder Scrolls Arena`               | `ARENA`            | `GLOBAL.BSA` has NO magic — probed by exact directory tiling                                                                                                                                                                              |
| Daggerfall      | `The Elder Scrolls Daggerfall`          | `DF\DAGGER\ARENA2` | ⚠ NOT `Daggerfall` — the Steam folder is the full title. `DFCD` beside it IS the retail 1.0 CD (Build #165, md5-identical to the redump minus 2 files), an install since `4571c74d0` (ARCH3D.BSA and DAGGER.SND read from PACKED.DAT)     |
| Battlespire     | `An Elder Scrolls Legend Battlespire`   | `GAMEDATA`         | ⚠ NOT `Battlespire` — the Steam folder is the full title. `3D.BS6` is a BSA despite the extension                                                                                                                                         |
| Redguard        | `The Elder Scrolls Adventures Redguard` | `Redguard`         | ⚠ NOT `Redguard` — the Steam folder is the full title (the DATA root inside it IS `Redguard`). Movies + music live only inside the CUE/BIN CD image                                                                                       |
| Fallout         | `Fallout`                               | install root       | Loose `DATA\` overrides the DATs; install is MODDED (Hi-Res patch)                                                                                                                                                                        |
| Fallout 2       | `Fallout 2`                             | install root       | Precedence: loose > `f2_res` > `patch*` > `critter` > `master`; MODDED (sfall + Killap UP)                                                                                                                                                |
| Fallout Tactics | `Fallout Tactics`                       | `core`             | 40 `.bos` archives, all plain PKZIP                                                                                                                                                                                                       |

The five TES Travels titles are NOT Steam installs — each is its own build directory under
`Sample/Builds/` and resolves in tests through `RealAssetPaths.Travels.*`:

| Game            | Build directory                                                              | Root               | Notes                                                                                                                                                                                                                                                                                                                                        |
| --------------- | ---------------------------------------------------------------------------- | ------------------ | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Stormhold       | `The Elder Scrolls Travels - Stormhold (J2ME - Final)`                       | the .jar itself    | BIG-endian; 9 loose `.dat` tables, 37 `.cus`, 16 standard PNG; `../Media/<same>/` holds the two v1.0.10 JARs (the old `test_stormhold_176x208_eng.jar` was byte-identical to the release JAR and is gone)                                                                                                                                    |
| Dawnstar        | `The Elder Scrolls Travels - Dawnstar (J2ME - Final)`                        | the .jar itself    | BIG-endian; tables in `datfiles.lmp`, 43 PNG in `imgfiles.lmp`; `../Media/<same>/` holds `Dawnstar.jar` + `test_dawnstar_176x208_eng.jar`                                                                                                                                                                                                    |
| Shadowkey       | Resolve `shadowkey-ngage` in `../CorpusTool/profiles/BethesdaMultitool.json` | `system\apps\6R51` | **LITTLE-endian**; 21 zones x 12 per-zone formats                                                                                                                                                                                                                                                                                            |
| Oblivion mobile | `The Elder Scrolls Travels - Oblivion (2006-7-14, J2ME - Final)`             | the .jar itself    | BIG-endian; `.jtm`/`.cml`/`.scr` + `lang_N.txt`; `../Media/<same>/` holds the unmodified `elder_scrolls_iv_oblivion.jar` (it replaced the modified `oblivion-repaired.jar` 2026-09-21; the manifest entry dates the build); the build folder holds the JAR's files under `Unpacked/`. Two China builds are staged the same way: `... Oblivion (China) (2007-9-10, J2ME - Final)` and `... Oblivion (China) (2007-9-20, J2ME - Final)`                                                                                                                   |
| Oblivion PSP    | `The Elder Scrolls Travels - Oblivion (yyyy-M-d, PSP - Prototype)` x6        | `PSP_GAME\USRDIR`  | cancelled; 6 dated UMD builds (a fan-mod repack was dropped 2026-09-08); one `GR.ARC` pack each; the UMD image itself (the `.chd` under `../Media/<build>/`) opens as the install too (2026-10-15). ⚠ Titled _Travels - Oblivion_ like the J2ME game though it is a different game; it is NOT _TES IV_, and was misnamed so until 2026-09-08 |

⚠⚠ The endianness split runs through the middle of this block: the three J2ME titles are BIG-endian
(Java `DataInputStream`) and Shadowkey, on N-Gage/Symbian ARM, is LITTLE-endian. Getting it
backwards costs days; state it in every reader's doc comment.
⚠ Every reference for these five is unlicensed — CLEAN ROOM only. Decompiled output (javap on the
JARs; the 21 decompiled `.java` files that the modified `oblivion-repaired.jar` carried left the
corpus with it on 2026-09-21, so regenerate them with a decompiler when needed) is a BEHAVIOUR ORACLE, read the way this
repo reads Ghidra output; never transliterated.

### ESM Conversion Testing

- **Xbox 360 source**: `Sample/Builds/Fallout - New Vegas (2010-8-22, X360 - Final)/Data/FalloutNV.esm`
- **Converted output**: `TestOutput/FalloutNV.pc.esm` (standard location, overwritten during testing)
- **PC reference**: `Sample/Builds/Fallout - New Vegas (2022-5-24, Steam - Final)/Data/FalloutNV.esm` (both
  byte-identical to the retired `Sample/ESM/360_final` and `pc_final` copies)

### Three-Way Diff (Primary Debugging Tool)

```bash
# Compare all three files for a record type (via main app)
dotnet run --project src/BethesdaMultitool -f net10.0 -- esm diff \
     --xbox "Sample/Builds/Fallout - New Vegas (2010-8-22, X360 - Final)/Data/FalloutNV.esm" \
     --converted "TestOutput/FalloutNV.pc.esm" \
     --pc "Sample/Builds/Fallout - New Vegas (2022-5-24, Steam - Final)/Data/FalloutNV.esm" \
     -t ALCH --semantic -l 5

# Compare specific FormID across all three
dotnet run --project src/BethesdaMultitool -f net10.0 -- esm diff \
     --xbox ... --converted ... --pc ... -f 0x0017B37C --semantic
```

### Reference Materials

- **PDB symbols**: `Sample/DebugSymbols/Fallout - New Vegas (X360)/<date> <config>/`, one folder per PDB
  with the PE it maps onto (CodeView GUID+age verified), `<date>` being the build: 2010-7-21 (`Fallout`,
  `Fallout_Release_Beta`, `Fallout_Release_MemDebug`), 2010-8-22 and 2011-2-15 (those three plus
  `Fallout_Debug`). Regenerate cvdump output beside its PDB as needed (`cvdump -t` types, `-g` globals,
  `-s` symbols); only `2010-8-22 Fallout_Release_MemDebug/globals.txt` is kept, for `tools/ShaderProbe`.
  ⚑ The pre-2026-09-07 `Sample/PDB/` trees named in older docs all came from the **2010-8-22** build:
  `Proto/Fallout_Release_MemDebug` and `Aug_22_MemDebug` → `2010-8-22 Fallout_Release_MemDebug`
  (function offsets match); `Final/Fallout_Debug_Final` → `2010-8-22 Fallout_Debug` (CHANGE_TYPE at
  lines 301695-301767); `Proto/Fallout_Debug` → presumably `2010-8-22 Fallout_Debug` too (inferred:
  the rest of `Proto/` is that build). Every PDB here declares TESForm as 40 bytes, so no source for
  the "Proto, TESForm = 24" claim exists.
- **MemDebug PDB**: `tools/GhidraProject/Fallout_Release_MemDebug.pdb` (100 MB, loaded into Ghidra)
- **Decompiled output**: `tools/GhidraProject/savegame_decompiled.txt` (save game functions)

## Ghidra Decompilation

### Setup

- **Ghidra**: `C:/Tools/ghidra_12.0.2_PUBLIC`
- **Project**: `tools/GhidraProject/XEX360Project/FalloutNV_MemDebug` (the MemDebug XEX)
- **Binary**: `Fallout_Release_MemDebug.xex`
- **Language**: `PowerPC:BE:64:Xenon` (VMX128 SLEIGH defs for Xbox 360 Xenon)
- **TEXT_BASE**: `0x82250000` (MemDebug .text section base)

### Running Decompilation

```bash
# Extract function addresses from MemDebug PDB
tools/microsoft-pdb/cvdump/cvdump.exe -s tools/GhidraProject/Fallout_Release_MemDebug.pdb | grep S_GPROC32

# Run Ghidra headless (from tools/GhidraProject/)
"C:/Tools/ghidra_12.0.2_PUBLIC/support/analyzeHeadless.bat" \
    XEX360Project FalloutNV_MemDebug \
    -process Fallout_Release_MemDebug.xex \
    -noanalysis \
    -postScript DecompileSaveTargets.java \
    -scriptPath .
```

### Adding New Decompilation Targets

1. Find the function in the PDB: `cvdump -s Fallout_Release_MemDebug.pdb | grep "FunctionName"`
2. Extract `[0004:XXXXXXXX], Cb: YYYYYYYY` → section 4 offset and size
3. Add to `TARGETS` array in the script: `{0xOFFSET, 0xSIZE, "Class::Method", tier}`
4. VA = `TEXT_BASE (0x82250000) + offset`
5. Exclude tiny stubs (Cb <= 0x10) — those are vtable redirectors

### Key Scripts

46 Java + ~190 Python scripts total. Most `run_decompile_*.py` are targeted single-function decompilations via PyGhidra.

| Script                            | Purpose                              | Status     |
| --------------------------------- | ------------------------------------ | ---------- |
| `DecompileSaveTargets.java`       | Save game functions                  | 58/58 GOOD |
| `DecompileSkeletonPipeline.java`  | NIF loading, transforms, scene graph | 36/37 GOOD |
| `DecompileSkinningMemDebug.java`  | Skinning/bone matrices               | 20/20 GOOD |
| `DecompileWeaponAttachment.java`  | BipedAnim weapon attachment          | 8/11 GOOD  |
| `DecompileAnimationPipeline.java` | Animation system                     |            |
| `DecompileHairTint.java`          | Hair tint rendering                  |            |
| `run_decompile_facegen.py`        | FaceGen morphing (PyGhidra)          | 28/28 GOOD |
| `ExtractRttiStructSizes.java`     | RTTI struct size extraction          |            |

## Build & CI

```bash
# Build EsmAnalyzer
dotnet build tools/EsmAnalyzer -c Release

# Run EsmAnalyzer
dotnet run --project tools/EsmAnalyzer -c Release -- <command> <args>

# Development build: CLI/tests, code analyzers enabled; packaging analysis deferred
pwsh -NoProfile -File tools/scripts/build.ps1 -AnalyzerProfile Development

# Full quality build, including both CLI + Windows GUI TFMs
pwsh -NoProfile -File tools/scripts/build.ps1 -Full -AnalyzerProfile Full

# Fast iteration: compiler checks remain, build analyzers are skipped
pwsh -NoProfile -File tools/scripts/build.ps1 -Action test -AnalyzerProfile Fast

# Run tests with code analysis; reuse the Development cache
pwsh -NoProfile -File tools/scripts/build.ps1 -Action test -AnalyzerProfile Development

# Run a subset (MTP runner args go after --; also works on the built exe directly)
dotnet test -c Release -p:BuildTestsOnly=true -p:AnalyzerProfile=Development -- --filter-class Full.Class.Name
tests/BethesdaMultitool.Tests/bin/development/Release/net10.0/BethesdaMultitool.Tests.exe --filter-class Full.Class.Name

# TRX report from an existing Full build (CI uses this profile)
dotnet test --project tests/BethesdaMultitool.Tests/BethesdaMultitool.Tests.csproj -c Release -p:AnalyzerProfile=Full --no-build --results-directory ./TestResults -- --report-xunit-trx --report-xunit-trx-filename test-results.trx
```

### Build Flags

- `BuildTestsOnly=true` — Skips `net10.0-windows` TFM (WinUI 3 GUI). Saves ~2 min. Safe for test runs since the test project only targets `net10.0`. Also skips the standalone WinUI app projects (`BethesdaAudioTranscriber`, `BethesdaRendererProfiler`, `BethesdaMap2DProfiler`) — they depend on the dropped GUI TFM, so each no-ops its `Build` under this flag via `eng/SkipBuildInTestsOnly.targets` (wired in through a `BuildTestsOnly`-gated `CustomAfterMicrosoftCommonTargets`). Build them with a normal (no-flag) build.
- `src/BethesdaMultitool.Core` compiles `Core/**` and `CLI/**` once, in place, for every target; the executable
  compiles `Program.cs`, plus `App/**` and the files `src/BethesdaMultitool/WindowsGuiSources.props` lists on
  Windows.
- `AnalyzerProfile=Development` is the local default. It runs the .NET SDK analyzers (latest-recommended), Roslynator 5.0.0 with Shared's `build/Multitool.Quality.globalconfig` baseline (projects named `BethesdaMultitool*`) and the test code analyzers while deferring trimming, single-file, and AOT analysis. ⚠ Sonar is gone since 2026-10-24 (`36244e964`; the installed SSAL license does not establish permission for agent-driven analysis): its former dispositions are source-review obligations listed in the shared analyzer documentation, not diagnostics to add back. `Full` is required for CI, pack, and publish. `Fast` skips build analyzers; the legacy `SkipAnalyzers=true` selects it. All profiles still enforce compiler errors.
- Development and Fast use `bin/development`, `obj/development`, `bin/fast`, and `obj/fast`. Full retains `bin` and `obj`. Match the profile on build, restore, test, and `--no-build` commands. Switching profiles preserves each cache.
- The wrapper's `-Full` includes GUI projects; `-AnalyzerProfile Full` selects complete analysis. They control different things. `-MaxNodes` limits projects; `-CompilerParallel $false` uses Roslyn's `/parallel-`. Analyzer exceptions (`AD0001`/`AD0002`) fail analyzed builds. See [shared analyzer documentation](shared/Multitool.Shared/docs/analyzer-profiles.md) for profiling and memory controls. Admission (`36244e964`): a build takes one of two machine-wide slots only while, on Windows, commit headroom (commit limit less committed bytes) is at least `-MinCommitHeadroomGB` (default 4) and available physical memory at least `-MinFreeGB` (default 0 on Windows; 4 elsewhere, where commit is not sampled); one `-TimeoutMinutes` (90) deadline covers the checkout lock, the slot and memory, and a slot or memory timeout names the last slot-held sample.

### A green build can still leave bin\ stale

⚠⚠ A GREEN build can still leave bin\ STALE. When a sibling agent's test or CLI process holds
bin\Release\net10.0\BethesdaMultitool.Tests.exe (or BethesdaMultitool.dll/.exe), MSBuild degrades
the copy to _warning_ MSB3026 ("The file is locked by: BethesdaMultitool.Tests (<pid>)") and can
still print "Build succeeded, 0 Errors" while the old binary stays in place — deliberately wrong
assertions then PASS. Checking the DLL's mtime is NOT enough: COUNT the MSB3026 lines in the
captured build output and compare obj\ against bin\ timestamps (and bin\BethesdaMultitool.dll and
bin\BethesdaMultitool.Core.dll against their src\...\bin copies) before believing a test run.
⚠ Capture build.ps1 to a FILE, not through a pipe. `build.ps1 ... | tail -n` buffers until the
process exits, so a build that is queued for admission (observed at ~50 minutes on 2026-09-07) looks
like a hung command with an empty log. ⚠ A queued build prints NOTHING until it is admitted, then
`Build slot N/2; <memory sample>.`, so an empty log file means it still waits for the checkout lock or a slot.
⚠ Run `tools/scripts/build.ps1` under `pwsh` (PowerShell 7), not `powershell`: the latter is Windows
PowerShell 5.1 here and the script fails on `[SHA256]::HashData` before it compiles anything.

### Test Discipline: Synthetic Data Only

Tests use synthetic byte fixtures by default. Tests that require real game data (retail masters, BSAs, dumps) are OPT-IN behind `RUN_BUCKET_B=1` via `BucketBTestGuard.SkipUnlessEnabled()` — never auto-enabled by detecting installed games. The default suite must stay fast (~1-2 min) everywhere. Two more opt-in gates follow the same pattern: `RUN_GPU_TESTS=1` (`GpuTestGuard`, tests that create D3D devices) and `RUN_SHADER_COMPILE_TESTS=1` (`ShaderCompileTestGuard`, tests that invoke the real D3D shader compiler). The default suite's one licensed third-party data fixture, `tests/BethesdaMultitool.Tests/Resources/DialogueViews/0200AE2C.xml` (an MIT mod-author Creation Kit DialogueViews sidecar, `23463af76`), ships with its verbatim `LICENSE.txt` and a `SOURCE.md` naming repository, commit, original path and SHA-256 (its test hashes the LF-normalized bytes, since a Windows checkout may convert line endings): follow that pattern for licensed non-game data.

Every real-asset test class additionally MUST carry `[Collection(SequentialIntegrationGroup.Name)]` and load masters via `RealAssetEsmCache.LoadAsync` (never dispose the returned result — the cache owns it). Without this, xUnit runs the multi-GB parses in parallel and the suite thrashes RAM until it never finishes. A full `RUN_BUCKET_B=1` sweep takes ~7 min and is for when the relevant code (semantic loader, schema decode, profiles) changes.

Classic pre-Morrowind installs resolve through `RealAssetPaths.Classics.*` (data _roots_, not
masters — those games have no plugin file). Resolve retail masters through `RealAssetPaths.Masters.*` — never a hand-rolled probe. `Masters.FalloutNv()` / `.Fallout3()` deliberately resolve the **installed** master and do NOT fall back to the build masters under `Sample/Builds/…`: the two are different files (measured 2026-08-21: 266,840,039 vs 245,650,747 bytes, different md5), so substituting one produces field-level "failures" that have nothing to do with the code under test. Fixtures inside a staged build are read with `BuildDataFixtures` (`tests/…/Helpers/BuildDataFixtures.cs`): a path inside `Sample/Builds/<build>/…/Data`, served by the build's production Data mount. Never name an extracted tree (`Sample/ESM`, `Sample/Meshes`, `Sample/Textures`, `Sample/Unpacked_Builds`, copies under `TestOutput`); the resolver throws on those spellings (owner ruling 2026-10-14).

**A test method taking an `internal` type must itself be `internal`** (CS0051 otherwise — "inconsistent accessibility"). This bites `[Theory]` methods whose parameter is one of the internal format enums Track B keeps adding (three separate occurrences on 2026-09-06 alone: `FalloutProType`, `GpuTexturePayloadFormat`, `RwPspPixelFormat`). Mark the method `internal` rather than widening a production API or passing ints and casting — **xUnit v3 discovers and runs non-public test methods** (measured on 3.2.2, internal `[Theory]` included). The test _class_ must still be public.

Each opt-in guard must be paired with its `[Trait("Category", TestCategories.X)]` — the guard does the skipping, the trait is what `--filter-trait` selects, and a class with the guard but no trait is silently omitted from targeted runs. `TestCategoryConsistencyTests` enforces the pairing; `TestCategories` also defines `Benchmark` (measurement, not a correctness gate) and `Tool` (generator that asserts nothing).

**A test must be able to fail.** Two patterns that look green but assert nothing, both previously present and now removed:

- Bailing out with `return;` when a fixture is missing. That is recorded as a **pass**. Use `Assert.SkipWhen` / `Assert.SkipUnless` so an unavailable fixture reports _skipped_.
- Asserting one production method equals another that delegates to it (e.g. `Assert.Equal(ReadUInt32BE(s), ReadUInt32(s, 0, true))` — the flag overload _calls_ `ReadUInt32BE`). Pin an independently-known expected value instead; only then is an agreement check meaningful.

**A control must be able to DISCRIMINATE** — two lessons from the Tactics work (2026-09-07): (a) "the walk
consumed the array exactly" on a variable-stride walk is nearly free — 14 of 16 candidate stride tables
passed it, the do-nothing table included — so it is a consistency check, never a falsifier, unless the
mis-stride would run past the end; (b) a wrong field SHAPE that spans the same number of bytes is invisible
to exact tiling — Tactics' v8 tile flags are throwaway+u8, where a u16 reader stays in step and merely reads
100 instead of 0. Quote "desynchronised" and "silently mis-valued" as SEPARATE numbers; folding them
overstates what a tiling test can see.

### Source-contract tests: last resort, not first

~76 test files assert on production **source text** (`Helpers/SourceContract.cs`) rather than behaviour. This
exists only because `App/**` is `Compile Remove`d from the `net10.0` TFM and the files listed in
`src/BethesdaMultitool/WindowsGuiSources.props` sit behind `#if WINDOWS_GUI`, leaving that code unreachable from
the test project. The cost is real: the 2026-08-20 ReSharper sweep produced 9 test failures, 8 of them source pins
broken by pure style churn with zero behaviour change.
The whole-file `#if WINDOWS_GUI` files under `Core/` and `CLI/` compile only in the executable's Windows target,
listed in `src/BethesdaMultitool/WindowsGuiSources.props`; `WindowsGuiSourcesRatchetTests` fails on one that is
unlisted or not gated whole.

Before adding one, apply the rule the csproj already states (line ~162): **if the logic is platform-neutral, move it to `Core/` and test it for real.** `Core/Formats/Nif/NifHeaderFormat.cs` and `Core/Formats/Ddx/DdxHeaderFormat.cs` are the worked example — the NIF/DDX header classifiers used to be private copies in `App/Tabs/`, which forced the test file to keep its own duplicate of the logic and assert against itself. A source-contract test is acceptable only when the behaviour genuinely cannot run headless (D3D12 call ordering, HLSL text, XAML markup, decompile-derived constants).

### Code Coverage

Opt-in only, via `tools/scripts/coverage.ps1` (coverlet static IL instrumentation, scoped to `[BethesdaMultitool]*`
and `[BethesdaMultitool.Core]*`; full default suite ≈ 2 min; baseline 2026-07-20: 64% line). Coverage never runs
in the default test path. Do NOT use the Microsoft dynamic-instrumentation engine: VS coverage, `dotnet-coverage`,
the MTP CodeCoverage extension, and VSTest `--collect:"XPlat Code Coverage"` all deadlock instrumenting
`BethesdaMultitool.dll` (collector burns 200-300s CPU to ~8 GB with the test host frozen; reproduced 2026-07-19 on
a single test class). The old `-p:CollectCoverage=false` flag is gone (it bound to nothing).

### CI/CD

CI: `.github/workflows/build-and-test.yml` — builds Release + runs tests (MTP runner args after `--`; TRX artifact, no coverage) on Windows, then cross-platform CLI build on Ubuntu.

## Accessibility

The WinUI 3 GUI in `src/BethesdaMultitool/App/` has a strict accessibility regression gate. `XamlAccessibilityRatchetTests` (under `tests/BethesdaMultitool.Tests/App/Accessibility/`) scans every `*.xaml` file and asserts every interactive control (Button, TextBox, ComboBox, ListView, TreeView, Slider, NumberBox, CheckBox, ToggleButton, DropDownButton, etc.) has an accessible name via one of:

- `AutomationProperties.Name` (literal or bound — `{x:Bind}` to a Name/Title/DisplayName/Label/Text-like property).
- `AutomationProperties.LabeledBy` (pointing to a sibling `TextBlock` with `x:Name`).
- `x:Uid` (localized Resources.resw entry).
- Content-bearing controls: literal `Content=` string, or a nested `<TextBlock Text="…" />` / `<TextBlock x:Uid="…" />`.

The test runs in strict mode — there is no baseline of known gaps. Any new control that lacks one of the above fails the test with the offending file + control type + `x:Name` + XAML line number.

When adding a new interactive control: either set `AutomationProperties.Name` inline, give the control an `x:Uid`, or link it to a visible label via `LabeledBy`. Icon-only buttons should have both a tooltip (visual) and `AutomationProperties.Name` (screen-reader). Headings (`<TextBlock Style="{StaticResource SubtitleTextBlockStyle}" />`) should also get `AutomationProperties.HeadingLevel="Level1"` (page) / `Level2` / `Level3`.

A list or tree row type overrides ToString through `RowAccessibleName` (Core/Ui) over the texts its template shows, since a panel-rooted item template names a row by its item's ToString; `RowAccessibleNameRatchetTests` fails for a list added without one.

Keyboard shortcuts are declared via XAML `<KeyboardAccelerator>` — WinUI auto-decorates tooltips with the shortcut hint. Add new shortcuts to `KeyboardShortcutRegistry.All` (`src/BethesdaMultitool/Core/Ui/KeyboardShortcutRegistry.cs` — deliberately in Core/ so it is unit-testable; consumed by `App/Dialogs/KeyboardShortcutsDialog`) so the F1 cheat-sheet lists them.

## Code Style

- File-scoped namespaces: `namespace Foo;`
- Private fields: `_camelCase`
- Nullable reference types: Enabled
- Prefer braces for control flow
- Async methods: suffix with `Async`
- CLI help is never a literal (since `b7382f646`): every command, option and argument `Description` is a `Cli_*` entry
  in `src/BethesdaMultitool/Strings/en-US/Resources.resw`, read through `CliText.Get` / `CliText.Format`.
  `CliHelpLocalizationTests` (default suite) builds the real command tree under a pseudo-localized catalog and fails an
  authored description that stays unchanged, or any change to command names, aliases, arity or the `mesh info --json`
  output. Help follows the GUI's language preference (`CliText.UsePreferences`, read once per invocation; English with a
  stderr warning when the preference file cannot be read).

## Key Dependencies

| Package                               | Purpose                                                             |
| ------------------------------------- | ------------------------------------------------------------------- |
| `Vortice.Direct3D12` / `Vortice.DXGI` | GPU rendering (Direct3D 12, headless sprite generation + 3D viewer) |
| `SharpGLTF.Toolkit`                   | GLB/glTF model export                                               |
| `Magick.NET-Q16-AnyCPU`               | Image processing (textures, sprites)                                |
| `System.CommandLine`                  | CLI argument parsing                                                |
| `Spectre.Console`                     | Rich terminal output (tables, progress bars)                        |
| `BCnEncoder.Net.ImageSharp`           | DDS/BC texture compression (DDXConv)                                |

Versions: the production packages shared with Multitool.Shared (Magick.NET-Q16-AnyCPU 15.0.0, SharpGLTF,
BCnEncoder.Net, SixLabors.ImageSharp, the Windows App SDK, Win2D, the CommunityToolkit controls) are pinned in
`shared/Multitool.Shared/build/Multitool.Dependencies.props`, which `Directory.Packages.props` imports: change them
there (Magick moved 2026-10-24, `4470ed54b`; Magick.NET 15 renamed `AlphaOption` to `AlphaAction`).
⚠ `Microsoft.Graphics.Win2D` is not nuget.org's 1.4.0 but Shared's x64 source build
`1.4.0-multitool.source.x64.20261024.2`, which `NuGet.Config`'s package source mapping restores ONLY from
`shared/Multitool.Shared/third_party/Win2D/packages` (`36244e964`): a restore needs the submodule.
⚠ Windows outputs carry Microsoft's package texts verbatim from `LICENSES/nuget/<package>/<version>/` (`f69138046`;
the net10.0-windows ItemGroup in BethesdaMultitool.csproj copies them beside the GUI exe and its publish, never into
the single file): the Windows App SDK 2.4.0, the Windows ML 2.1.74 it pulls in transitively (`onnxruntime.dll`; its
SOURCE.md is the Eigen source-access note) and WebView2 1.0.3967.48. Nothing compares those folders with the restored
versions, so a Shared pin bump or lock refresh that moves one must add the new version's texts by hand; the companion
WinUI apps (BethesdaAudioTranscriber and the two profilers) copy none of them.
