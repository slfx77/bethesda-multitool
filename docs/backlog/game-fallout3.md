# Backlog: Fallout 3 (2008)

Created 2026-10-14 on the owner's OD-12 ruling (review page item `od-defaults`: "Accept; OD-4 at BelowNormal; OD-12
yes."; plan `docs/design/actor-thumbnails-and-classic-3d-plan-20261009.md` section 6, item 11). Until then a Fallout 3
row could only land on `game-falloutnv.md`, whose title read "Fallout New Vegas (+ FO3)". Seeded from every open
Fallout 3 item found on 2026-10-14 in `docs/`, the boards, their `notes/` and the session notes; each row names its
source. The cancelled Black Isle "Fallout 3" has its own board, `game-vanburen.md`.

**Status legend:** 🔴 Open · 🔶 Partial · 🟡 Verify (code present, confirm in GUI; ⚠ = uncommitted) · ✅ Done · ⚪ By design

> No resolved rows yet. When a row closes, move it verbatim to `archive/game-fallout3-resolved.md` (boards hold only
> remaining work).

**Depends on shared streams:** `shared-sky-lighting` (HDR-02/05/09, SKY-08), `shared-water` (WATER-06/08 and the FO3
identity check), `shared-effects-foliage` (SPT-06), `shared-2d-viewer` (map markers). Sibling board: `game-falloutnv.md`,
which owns the primary repros of the classic rendering rows; Fallout 3 shares its 16 shader packages with New Vegas byte
for byte, so an FO3 difference is engine-side state, never shader bytecode.

> **Settled analysis to cite, not re-derive:**
> [`notes/2026-08-10-fo3-parity-audit.md`](notes/2026-08-10-fo3-parity-audit.md) (all 16 `shaderpackage0*.sdp`
> byte-identical between FO3 and FNV; six `Fallout3.exe` spot-checks match the FNV contracts; the retracted "FO3 IMGS
> decode gap" and why it was wrong). Memory: `fo3_parity_audit_2026_08_10`, `fo3_worldspace_synthetic_cells` (8-byte
> XCLC, resolved).

## Fixtures

- Steam GOTY install `E:\SteamLibrary\SteamApps\common\Fallout 3 goty\Data` (`RealAssetPaths.Masters.Fallout3()`;
  master 288,771,262 B, SHA-256 `d9fb0a33...`, pinned by `Fallout3NpcCompositionRetailTests`) and its corpus twin
  `Sample/Builds/Fallout 3 (2026-2-15, Steam - Final)` (depot buildid 14365463; `Fallout3.exe` stamps 2021-05-21, the
  2021 repack).
- `Sample/Builds/Fallout 3 (2008-9-26, PC - Final)`: the original USA DVD, restored 2026-10-14. The InstallShield
  payload is extracted to `Game/` (`Fallout3.exe` 1.0.0.12; the catalog's measured executable time is 2008-09-17;
  `Game/Data/Fallout3.esm` 288,769,595 B).
- `Sample/Builds/Fallout 3 (2008-8-22, X360 - Final)`: the retail Xbox 360 disc, new 2026-10-14 (`default.xex`,
  `Data/Fallout3.esm` 291,648,826 B, six BSAs, `final_master_xml.dat`).
- Renderer RE binary: `Sample/ReverseEngineering/Fallout 3 (PC)/Fallout3_PC.exe` (Ghidra project
  `tools/GhidraProject/Fallout3PC_proj`; the copy's name avoids the parentheses that break analyzeHeadless).

---

## Remaining: needs work (🔴 / 🔶)

### 🔴 The two builds staged on 2026-10-14 have never been read by BMT
- Source: CorpusTool intake receipt `C:/dev/Multitool/CorpusTool/local/reports/BETHESDA_INTAKE_2026-10-14.txt` ("No
  installer or game executable was run"); catalog entries `Sample/Catalog/builds/Fallout 3 (2008-8-22, X360 - Final).json`
  and `Fallout 3 (2008-9-26, PC - Final).json`. The sizes above come from a directory listing; BMT has measured
  nothing in either build. A Python survey of the same day (G7: "No build, test, dotnet, BMT CLI, game or emulator was
  run") measured both. Its summaries survive in `TestOutput/g7-new-builds-20261014/pc-discs/pc-discs-notes.txt:35-53`
  and `x360-gamebryo/NOTES-x360-gamebryo-survey.txt:12-27`; its evidence files (`esm-fieldcmp-fo3.txt`,
  `esm-census-*.json`, `bsa-census-*.txt`, `esm-toplevel-*.txt`) were lost when TestOutput was emptied on 2026-10-15.
  The G7 figures below are controls for BMT to reproduce, not BMT results.
- Xbox 360 (XDVDFS descriptor 2008-08-22 20:06:34 UTC at the XGD2 base `0x0FD90000`). G7 measured a big-endian master
  with 24-byte record headers in New Vegas's Xbox streaming layout (a top-level TOFT and INFO run, zero-size TOFT
  markers, one large TOFT whose payload is INFO only): 751,697 records, which drop to the DVD master's 718,951 once the
  22,762 TOFT and 9,984 duplicate INFO are removed (INFO 32,311 = 22,327 unique, as on the DVD, + 9,984). Every BSA
  record uses the Xbox hash form (low dword LE, high dword BE); the 1,801 3XDR textures fit `0x44 + c1 == length` (none
  of the 13,890 version-4 DDX fits Skyrim's two-chunk version-5 rule, a control); the 2,687 XMA files are laid out
  data/XMA2/seek with no fmt chunk (58 more loose, and the voices).
- Owed on the Xbox 360 build: `stats` and `list` on `Data/Fallout3.esm` against those counts; `archive info` and
  `archive list` on the six BSAs; `esm convert`, then `esm semdiff` against the 2008 DVD master, the nearest PC build in
  date. The converter's `SubrecordSchemaRegistry` was measured on New Vegas, so count the FO3 subrecords it refuses or
  swaps wrongly rather than assume FNV's hybrid-endian layout holds. G7's raw X360-against-DVD subrecord comparison
  (`esm-fieldcmp-fo3.txt`) measured the input side, not the converter, and is lost. Then DDX textures and big-endian
  NIFs through the existing Xbox 360 readers.
- 2008 DVD (1.0.0.12). G7 (Python, not BMT): the master holds 718,951 records and 89,748 GRUPs (41,903 compressed) over
  91 types. Against the Steam 1.7 master, Steam adds GMST `0x0007EA19` `sDownloadsNotAvail` and 56 records differ (INFO
  22, NPC_ 12, SCPT 6, REFR 5, CREA 3, WRLD 2, one each of ACRE, MISC, NAVI, NAVM, QUST and TES4). Files against the
  Steam build: 115 identical (the six BSAs among them), 5 differ (`Fallout3.esm`, `Fallout3.exe`, `Fallout_default.ini`
  and two BIK movies), 3 disc-only (`F3icon.ico`, `Fallout3.exe.cat` and `.cfg`). Owed: reproduce the census with BMT
  (`stats`, `diff`), then `esm semdiff` on the 56.
- The DVD's installer (G7): UDF only, no CD001; InstallShield cabinets of version `0x01009500` (unshield major 9) in two
  volumes, data offsets up to 5,471,952,885 (past 2^32). BMT's `InstallShieldCabinet` takes the InstallShield 5 layout
  in one volume and rejects IS6+ descriptors and multi-volume spans (`InstallShieldCabinet.cs:35-38`; `DataOffset` a
  u32, `:728`), so it should refuse these cabinets (inferred, not run). `TestOutput/g7-reader-fixes-20261014` stages
  the same survey's reader fixes: for Fallout 3 its `XdvdfsVolume` and `XdvdfsBackend` changes only record that this
  disc mounts at the XGD2 base the reader already probes (103 files), and its `InstallShieldCabinet.cs` change skips
  invalid placeholders (Redguard's `_USER1.CAB`), not the major-9, two-volume or 64-bit-offset support these cabinets
  would need. That folder has no NOTES.txt, so it is incomplete after the 2026-10-15 restore.
- Test reach: no `RealAssetPaths` entry names either build, and no test or helper names a 2008 build. Tests reach
  Fallout 3 only through the Steam install (`RealAssetPaths.Masters.Fallout3()`, `SteamGameFile("Fallout 3 goty", ...)`)
  and the Steam build `Fallout 3 (2026-2-15, Steam - Final)`, through its BSAs: `Fallout - Meshes.bsa` above all
  (`SampleBsaLocator.ResolveFo3MeshesBsa()`, `NifGlbParityCorpus` stratum S5 through `RealAssetPaths.SampleFile`, and
  the FO3/PC sources of the cut-1a and cut-1b cover manifests, read by `Cut1aFixtureResolver` and
  `Cut1bFixtureResolver`), and in the cut-1b manifest also the five DLC `* - Main.bsa` archives. The build's
  `Fallout3.esm` is named only by `SampleFileFixture.Fallout3PcFinalEsm`, which nothing uses, and by a path-rewrite test
  (`SampleCorpusTests`) that never opens it.

### 🔶 The script command table is still New Vegas's
- Source: `docs/research/condition-and-command-tables.md:109-111` ("This condition-only extraction does not claim a
  complete FO3 script-command table"); `feature-command-tables.md:47-52` and `:79-82`; `feature-scripting.md:20-21`.
- Conditions are exact: `tools/extract_fo3_condition_functions.py` reads 237 callbacks out of the hash-pinned retail
  `Fallout3.exe` 1.7.0.4. The SCDA decompiler's opcode lookup for Fallout 3, though, is the FNV table generated from the
  August 2010 build, so FO3 bytecode decompiles with FNV names wherever the two command arrays disagree (inferred; the
  disagreement has not been counted).
- Work: count first (FO3's single 568-command array, which the condition extractor already walks, against FNV's table by
  opcode); if they disagree, generate FO3's own table from the same executable and route
  `ScriptFunctionTables.For(Fallout3)` script lookups through it. Control: an FO3 SCPT that ships its SCTX source
  (`export scripts` writes both) must decompile to the source's command names, and an opcode the two games number
  differently must resolve differently.

### 🔶 BSPSysMultiTargetEmitterCtlr never reads its EmitterActive interpolator on the direct path
- Source: `notes/2026-08-10-fo3-parity-audit.md:145-146` ("fix + synthetic test pending presentation"). Still in the
  code on 2026-10-14: `NifParticleSystemParser.cs:401-411` reads the visibility interpolator at header + 8 only for
  `NiPSysEmitterCtlr`, because "the multi-target variant lays extra fields there instead".
- nif.xml says otherwise: `BSPSysMultiTargetEmitterCtlr` inherits `NiPSysEmitterCtlr` (`nif.xml:16178`), whose
  `Visibility Interpolator` (`:9617`) therefore precedes the subclass's own `Max Emitters` and `Master Particle System`.
- Work: census first (how many FO3 and FNV systems sit under a multi-target controller with a direct, not
  sequence-bound, EmitterActive; the 2026-08-10 FO3 census, 361 systems and 202 bool-bound, did not split by controller
  type), then read by the inheritance and pin it with a synthetic block on which the two readings differ. Shared with
  New Vegas; listed here because the FO3 audit found it.

### 🔶 Rendering-port parity fixtures: the FO3 rows (canonical audit cross-reference)
- Source: `notes/2026-07-15-rendering-retail-capture-matrix.md` (the FO3 row "Clear/overcast four-time sweep; classic
  HDR/bloom; water; cloud-speed telemetry"; the FO3 HDR checkpoint, which "does not close the FO3 weather/time, bloom,
  history, or visual-parity matrix"); `game-falloutnv.md:207` ("FO3 runs the corresponding record census and
  representative shader/asset smoke tests").
- Exists: the strict current-binary noon smoke (`AD1A2F90...`; WRLD `0x0000003C`, WTHR `0x00064609`, IMGS `0x00064608`,
  IMAD `0x00064605`; `shared-sky-lighting.md:406-410`).
- Owed: `WastelandClear` and `gWastelandCloudy` (`0x0005C8BD`) at the matrix's FO3 hours 02:00/07:00/12:00/18:00 from
  the Rivet City pose (77583, -75000, 12800, pitch 5); classic HDR/bloom on and off at noon; Rivet City water top-down and
  grazing; cloud-speed telemetry. The recipes are in the matrix note.
- Renderer merge: the C0.1 set carries 11 FO3 scenarios. Seven repeat across the two passes of 2026-10-12 and gate the
  renderer cuts; four do not (`capture-exterior-noon`, `capture-settlement-dusk`, `capture-settlement-night`,
  `motion-orbit-settlement`), and why is not known. The four names were read on 2026-10-14 from the comparison the plan
  cites (`actor-thumbnails-and-classic-3d-plan-20261009.md` section 7: 48 scenarios repeat, 36 do not), whose receipt
  `TestOutput/r1-vk-compare/c0-20261012-pass1-vs-pass2.json` was lost when TestOutput was emptied on 2026-10-15.

### 🔶 Sky: FO3 controls for the 2026-09-03 sun pass-order fix, sunrise and sunset
- Source: `game-falloutnv.md:525` and `:615` ("FO3 controls ... remain open"); `shared-sky-lighting.md:89-98`;
  `CURRENT_GOAL.md` row 5.
- The recovered order (atmosphere and stars, sun base SRC_ALPHA/INV_SRC_ALPHA, clouds, glare SRC_ALPHA/ONE) covers
  Fallout 3 in code (`SkyRenderPassPolicy12.UsesFallout3NewVegasSunOrder`) but was captured on New Vegas only. Owed: the
  same hours on Fallout 3, and its sunrise and sunset bands (main-world clear timing 05:00/09:00/16:00/20:00, which the
  audit found resolving correctly).

### 🔶 HDR and imagespace: the FO3 halves of shared rows
- HDR-02 adaptation (`notes/2026-07-14-rendering-port-adversarial-audit.md:189`): during the FO3 audit of 2026-08-10
  the owner reported that HDR brightness snapped when the camera turned, with no easing
  (`notes/2026-08-10-fo3-parity-audit.md:133-135`). The ADAPT pass now eases with
  `k = EyeAdaptSpeed^clamp(15 dt, 0, 1)` (`GpuTonemapSettings.cs:186-188`); no FO3 re-check is recorded.
- HDR-05 bloom topology: "FNV (FO3 identity to verify)" (audit `:192`).
- HDR-09: the standalone cinematic grade with HDR off is proven on unwrapped FO3 PC x86
  (`ImageSpaceEffectCinematic::IsActive` 0x00C2F3D0) and implemented for FO3 and FNV; the live FO3 GUI A/B
  (Automatic/Explicit/None, exterior/interior, live/capture/export) is owed (`shared-sky-lighting.md:424` and
  `:463-464`).

### 🔶 Water: Fallout 3 identity of the legacy water path
- Source: `shared-water.md:321` ("verify FO3 identity at the complete input/prepass level"); audit rows WATER-06 "FNV (FO3
  verify)" and WATER-08 "FNV (FO3 identity verify)" (`:247`, `:249`); the parity audit kept the reconstructed WATER001
  refraction New Vegas only (`notes/2026-08-10-fo3-parity-audit.md:75`).
- In hand: WATER000 to WATER037 are byte-identical in both games' packages, and 107 FO3 exterior cells author XCWT, every
  one different from WRLD NAM2 (98 PotomacNRShallow shoreline cells; `:37`). What is open is engine-side state: the
  inputs, the noise prepass and the targets, read from `Fallout3.exe` before WATER001 is admitted for Fallout 3.

### 🔶 SpeedTree wind: the 512-entry table built at run time (SPT-06)
- Source: audit `:260`; `shared-effects-foliage.md:38-39` and `:119-120`.
- Fallout 3 and New Vegas fill a 512-entry trigonometric table at run time; the executable's static image holds zeros,
  so only a runtime image can supply it. Lead, not checked: a runtime image (the module's whole SizeOfImage read at the
  main menu) holds the table if the game builds it at start-up. New Vegas's image of 2026-09-27
  (`TestOutput/fnv-runtime-dump-20260927/FalloutNV_runtime_image.bin`) was lost when TestOutput was emptied on
  2026-10-15, so both games now need a dump; the recipe is memory `fnv_runtime_image_dump_2026_09_27`. Taking one means
  launching the game, which needs the owner's word (given for New Vegas while away).

### 🔶 Engine rules read on New Vegas and inferred for Fallout 3
- `docs/formats/nif-animation-engine-behavior-20260925.md`: FO3's `GenInterp` and `StoreSingleValue` were not located
  (`:169`); its rotation-key fills, `Log`, `Exp` and `Intermediate` were not located or emulated (`:1034`, `:1126`);
  the clock and corpus checks rest on FO3 sharing the 20.2.0.7 layout (`:269`, `:556`, `:678`, `:833`).
- `docs/formats/lip-fo3-fnv.md:106-108`: the LIP names and timebase are verified against New Vegas symbols only.
- A second Fallout 3 binary arrived on 2026-10-14: the DVD's `Game/Fallout3.exe` 1.0.0.12, which its catalog entry
  describes as free of the SecuROM markers its launcher carries. Not opened yet.
- ⚠ Fallout 3's `TESWeather` keeps its cloud-speed count and bytes at +0x2F0 and +0x5C (FNV +0x378 and +0x74): a
  Fallout 3 runtime reader must use them (parity audit V2, item 3). No Fallout 3 memory dump exists in the corpus.

### 🔶 Parity-audit leftovers (2026-08-10)
- Source: `notes/2026-08-10-fo3-parity-audit.md:137-148`.
- A white untextured quad near the Oasis approach (the audit's `baseline/fo3-speedtree-noon.png`, under
  `TestOutput/fo3-parity-2026-08/`, which no longer exists on 2026-10-15; pose -10868, 112800, 20200, pitch -22 per
  memory `fo3_parity_audit_2026_08_10`, so a new capture can look again). No later mention.
- `Fallout3SchemaParseIntegrationTests` (with an XSRF zero pin across the six FO3 masters) is still owed: no such test
  exists (git ls-files, 2026-10-14). The FO3 real-data tests found are `Fallout3NpcCompositionRetailTests`,
  `Fo3EmitterActiveCensusTests` and the FO3 facts inside `EgtCorpusTests`, `EgtSiteReachRetailTests` and
  `NpcBrowserCliSpriteParityRetailTests`.
- The audit's interior pose and HDR legs were not captured then. The renderer merge has since added
  `fo3/capture-interior-{noon,dusk,night}`, all three repeating, so what remains is the audit's HDR on/off legs.

### 🔴 A dead fixture path: `SampleFileFixture.Fallout3Esm`
- `tests/BethesdaMultitool.Tests/SampleFileFixture.cs:34` points at `Sample\ESM\fallout_3\Fallout3.esm`, an extracted
  tree that is gone, and nothing calls it (git grep, 2026-10-14). Owner 2026-10-14 (review item `sample-fixture-trees`):
  "These should never have pointed at extracted files. The tests can either be updated to point at the BSAs or
  discarded." Remove it with the other fixture-tree properties; `Fallout3PcFinalEsm` beside it already names a build.

## Remaining: verify in GUI (🟡)

- 🟡 Actors tab (A6): the measured half is done. The second open of a plugin serves Fallout 3's tiles from disk (48
  hits, no verification miss) and a selected actor loads no slower with tiles queued (plan section 7, cycle 3; the
  receipts under `TestOutput/actors-gallery-landing-20261010/` were lost when TestOutput was emptied on 2026-10-15). The
  visual acceptance for Fallout 3, Oblivion and New Vegas is owed (plan section 3, slice A6; review page item
  `classic-walks-a6`).
- 🟡 World map markers at their intended size: the ink-bbox trim for FNV and FO3 archive icons landed 2026-08-07; the GUI
  verdict is owed (`shared-2d-viewer.md:136`).
- 🟡 EmitterActive eyeball set: `fxambdust01`, `fxbubblestall01`, `fxfallingrocks01/02` (`effects\ambient`) and
  `megatongatehouse01` rest silent under the EmitterActive gate but may be meant to pulse ambiently
  (`notes/2026-08-10-fo3-parity-audit.md:50-55`). If one looks wrong in the world, re-sample its whole loop window before
  blaming the gate.
- 🟡 Grass, terrain checkerboard, per-cell water and cloud speeds were widened to Fallout 3 on 2026-08-10 (parity audit,
  "Changes landed" 2 to 5) from decompile and census evidence; no Fallout 3 GUI verdict is recorded for any of them.
