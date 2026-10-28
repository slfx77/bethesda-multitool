# Oblivion PSP: the deferred blend table and zone export (2026-10-28)

Lane psp-zone-export-20261027. Sources: the investigator's re-blend/REPORT.txt and export-integration/REPORT.txt, the
binding verifier's verify/VERDICT.txt (only its CONFIRMED claims are stated as facts here), and the design review. Labels:
Read (from the code), Emulated (run in the verifier's harness), Measured (counted over the corpus), Inferred, Assumed.
Addresses are the 2007-1-31 EBOOT's unless stated.

## 1. The game

Every zone draws its render world, then its placed objects, and, in some zones, a sky dome first. Atomics whose 0xA06
plugin defers them are pushed on a list (LIFO, push 0x1580C8 at the head 0x2E38D0) and drawn by the flush 0x158124,
which saves ZWRITE / SRC / DEST / CULL, sets ZWRITEENABLE 0 (0x1581A4), per atomic sets CULL (1 if a != 0, else 2), runs
the MatFX UV update 0x1561B8 and calls the table entry 0x2E38B0[b], then restores the state and forces SRC 5 / DEST 6
(0x158390..0x1583B4) (re-blend-11, Read).

⚠ The EBOOTs are PRX images: a driver-state address needs PSP type-A relocation against segment 1. The lui/addiu pair
reads 0x4C338 unrelocated and 0x34F670 relocated; the unrelocated value lies in .text (V-1, Read).

| Entry | Address | What it draws | Label |
|---|---|---|---|
| 0 | 0x1586AC | only draws (jal 0x157AC0): the previous flushed item's blend stands | Read, Emulated (re-blend-2) |
| 1 | 0x1586C8 | SRCBLEND 5, DESTBLEND 6: ALPHA(ADD, 2, 3), an alpha blend | Read, Emulated (re-blend-3) |
| 2 | 0x158724 | SRCBLEND 5, DESTBLEND 2, lowered by the GU emitter 0x22634C through the factor table 0x2EB000 (entry 2 = 0xA) and the fix table 0x2EB030 (entry 2 = 0xFFFFFFFF) to ALPHA(ADD, SRC_ALPHA, FIX) with DFIX 0xFFFFFF: out = src x As + dst; no alpha test, depth or fog state | Read, Emulated (re-blend-4) |
| 3 | 0x158780 | entry 2, then 0x227050(4, 0) after the draw (its one call site) | Read (re-blend-5) |
| 4 | 0x1587E8 | CULLBACK, ONE / ZERO: opaque | Read (re-blend-9) |
| 5 | 0x158858 | DFIX 0xFFFFFF and ALPHA(ADD, SRC_ALPHA, FIX), dirty 0x600 cleared for its draw | Emulated from the harness state (re-blend-9, PARTIAL) |
| 6 | 0x1588C0 | a two-pass fade (a x 0x010101, 255 - a, plugin +0x18 == 4); the fade branch was not reached | Open |

The table holds those 7 entries, then 0xFFFFFFFF; b outside 0..6 reads entry 0 (the clamp 0x15826C bltz, slti 7 at
0x158270) (re-blend-1). Control: an unclamped b = 7 would call 0xFFFFFFFF. ONE / ONE for entry 2 is refuted by the source
nibble 2, a plain alpha blend by DESTBLEND 2.

**The equation word.** 0x227050 option 4 stores the blend EQUATION word at driver +0x14C (0x34F7BC) with no dirty bit and
no GE word in 2006-11-21, 2007-1-11, 2007-1-31 and 2007-2-1 (re-blend-6, V-3); 2007-4-27's option 4 also sets dirty 0x200,
so its reset is emitted at the next draw (V-3). The render-state setters skip unchanged values, so a stored equation carries
until the next SRC / DEST change (re-blend-8, Emulated). A fx mode-2 (subtractive) particle stores REVERSE_SUBTRACT there
(0x166ED8 emits ALPHA(REVERSE_SUBTRACT, SRC_ALPHA, FIX) directly, 0x166F3C writes 2), and a following entry 2 or 3 draws
subtractive until the SRC / DEST change (V-4, Emulated). Whether a retail frame flushes such a particle before glows is
Open. A second reader of 0x34F7BC at 0x22792C (driver open / restore) re-emits ALPHA from the stored op (V-2).

**The sky.** The sky path 0x62474 draws the dome through the same flush with the zone fog on and before the world
(RS8 = 0 at 0x62500, fog on 0x62508, flush 0x6252C, fog off 0x62534, RS8 = 1 0x62548; re-blend-13, V-8). Placed glows draw
after the world with fog off (re-blend-12: the order Read, "fog off at the zone flush" Read plus Inferred).

**Census** (re-blend-14, Measured by the verifier's own readers, verify/out/v_census.txt): drawn atomics through entry 2
or 3, placed 117 / 1,804 / 2,899 / 2,931 / 2,931 / 265 in 2006-6-9 / 2006-11-21 / 2007-1-11 / 2007-1-31 / 2007-2-1 /
2007-4-27 (through 3: 0 / 14 / 7 / 8 / 8 / 0); in sky domes 0 / 12 / 32 / 35 / 35 / 0 (114 of 562 dome atomics). No hidden
placement holds one; retail uses entries 0 to 3 only. Near misses: b = 2 only gives 117 / 1,790 / 2,892 / 2,923 / 2,923 /
265 and 61 dome atomics; every b >= 1 gives 122 / 1,991 / 3,054 / 3,096 / 3,096 / 275.

**Other builds.** Entries 0 to 5 are masked-identical in 2006-11-21, 2007-1-11 and 2007-2-1; entry 6 differs in branch
targets (re-blend-15, Read). In 2007-4-27 entries 1, 2 and 3 set the same render states and entry 3 calls 0x2A731C(4, 0);
its entries 0, 4, 5 and 6 were not read and are Assumed standard (design review R-6). The push, the sky path, the zone
flush and the list helpers were not compared across builds (Assumed alike). 2006-6-9 is another compile: entry 0 sets
ALPHA(ADD, SRC_ALPHA, INV_SRC_ALPHA) itself (0x138270), entry 2 is ADD SRC_ALPHA / FIX (0x1383E0), entry 3 is
REVERSE_SUBTRACT, dst - src x As (0x138434), and it leaves 2 at +0x14C (re-blend-16, Read). 2006-6-9 has no option call.

## 2. What BMT draws

`OblivionPspBlendTableRules` (Core/Worlds/OblivionPsp) picks the column by the pack's persistent-stream row
(`OblivionPspPersistentStreamTable`, which recognizes a pack by its directory SHA-256): "2006-6-9" the June 2006 column,
every other row and an unrecognized pack the standard one (Assumed for an unrecognized pack).

| Entry | Standard | June 2006 | Shared mode |
|---|---|---|---|
| 0 | inherited (stated: drawn Blend over its own alpha) | alpha blend | Blend |
| 1 | alpha blend | alpha blend (not read separately) | Blend |
| 2 | additive | additive | Additive |
| 3 | additive (then the equation reset) | subtractive: no Shared mode, drawn Blend with a warning (0 retail atomics) | Additive / Blend |
| 4 | opaque | opaque (not read) | Opaque |
| 5 | additive (0 retail atomics) | alpha blend (not read) | Additive / Blend |
| 6 | the fade (Open) | alpha blend (not read) | Blend |

The rule applies to deferred atomics and to in-place-table atomics (b >= 0x10000, which call the same table from the
in-place callback 0x157F8C; 0 retail). An in-place-table atomic through entry 0 keeps the world pass's state, so it keeps
the world's alpha classes (design review R-7). Sky-dome atomics take the same rule. Shared's `SceneAlphaMode.Additive` is
SRCALPHA / ONE for color and ONE / ONE for alpha, depth writes off, depth test on except under a sky node
(ScenePipelineResources at pin 7cd2f98c). The June 2006 column changes no drawn material on retail (no table-3 atomic in
2006-6-9; its table-0 atomics lower to Blend in both columns): only diagnostics and native rows.

Stated approximations (each a native row of `bmt.oblivionpsp.objects`):
- `blend/additive-equation`: the equation the game uses is ADD unless a subtractive particle flushed before (V-4); particles
  are not drawn, so BMT draws the ADD. The source alpha after the texture function (TFX / TCC) is not traced (V-7): the
  same alpha the Blend draw used.
- `blend/additive-domain` (design review R-3): the GE adds the stored 8-bit values; BMT stores the baked vertex colors
  sRGB-decoded and Shared adds linear values into a B8G8R8A8_UNorm_SRgb target. Equal only where a term is 0; on three
  sample colors 191 against 181, 178 against 165 and 178 against 193 of 255.
- `blend/subtractive`: the June 2006 entry 3 drawn Blend (0 retail).
- `blend/table0-inherited`: table 0 drawn Blend over its own alpha (standard column only).
- `blend/deferred-order`: the game flushes LIFO, unsorted; Shared draws every Blend primitive before every Additive one
  (SceneDrawOrder, pass 2 then pass 3) and orders each pass its own way. Clamped additions commute, so only the order
  between an additive item and a blended one matters (V-6, Inferred).
- In-place-table Additive (0 retail) writes no depth in Shared where the game writes it (`depth/in-place-blend`).
- Fog: neither placed (fog off) nor dome (fog on) glows draw fog in BMT (Shared request S-3).

The PSP start-view thumbnail recipe moved to `bmt/oblivion-psp/map-start/dependencies/v2` so tiles stored under the old
Blend drawing are not served again (Shared's capture identity hashes the camera and the renderer, not the materials).

## 3. Zone export

`scene info|convert` reads a zone through `OblivionPspZoneSceneModelReader` (`bmt.oblivionpsp.world`), served by
`OblivionPspZoneSource` from a GR.ARC file (recognized by `OblivionPspArchive.TryProbe`, its content), the extracted
build folder (with `--entry` or `--all`) or the UMD image (`--entry` or `--all`). The source builds the pack's world
catalog once and returns the 3D view's document unchanged (`OblivionPspWorldSource.LoadGeometry`, then
`OblivionPspWorldModelBuilder.Build`), so textures bind through the whole pack: the zone's own dictionaries, the
persistent streams of a recognized pack, the loose NAME.txd, and the Elsewhere index that names the zones holding a name
the chain leaves unbound. A zone entry read alone (extracted, or inside another container source) is refused.

- Probe: exactly the catalog's rule (`OblivionPspWorldCatalogBuilder.DeclaresZone`): a first 0x071C class registry,
  read strictly, declaring CZone, of at most 65,524 bytes (what a 64 KiB probe prefix holds after the chunk header; one
  bound for both, design review R-8). Measured: 281 of the 690 retail entries, none missed, none false (ei-4); the near
  misses "first chunk 0x071C" and "any registry" claim 553. No loose file of the 68 corpus builds opens with
  `1C 07 00 00` (ei-6). The Shadowkey zone probe admits RhaltaOb_1's head (`1C 07 00 00 78 01`) and refuses it when the
  stream does not inflate (ei-5).
- Census: the entry's top-level 12-byte chunks; the registry, the drawn resources (world, own dictionaries, the models
  of drawn placements and domes) and the drawn placement and dome entities Typed; data-only holders and placements whose
  model does not read NativeOnly; the rest Dropped.
- The sky dome exports at the identity with Shared's sky presentation (node extras `multitoolNodePresentation` isSky;
  owner call O-1). A viewer that ignores it draws the dome as a small bowl at the origin.
- The GLB writer (`ModelGlbWriter`, `ModelGltfBlendPreparation`) lowers Additive to transmission and emission for an
  unlit primitive of uniform vertex color, else the brightness-alpha BLEND fallback, with Degraded
  `material.blend-rendering-unverified` and Converted `material.fields-lowered-for-blend` rows (ei-8). The BLEND plus
  `multitoolMaterialPresentation` form is the direct `SceneGltfBuilder.Build` path only (owner call O-6, Shared request
  S-4). A reopened GLB whose sky node holds a transmission primitive is refused natively (ei-11, Inferred; Shared S-1).
- Matrices: non-TRS Lc matrices exist (22 distinct, 1,336 node uses in 64 zones by the verifier's recompose model;
  census-5); whether the validator flags them NODE_MATRIX_NON_TRS is measured at integration (Shared request S-2).

## 4. Capture receipts from an image root

`ClassicCaptureMarkers` (Core/Worlds/Capture) hashes the install markers inside a disc image root as its members
(`PSP_GAME\PARAM.SFO`, `PSP_GAME\SYSDIR\EBOOT.BIN` or `BOOT.BIN`, `PSP_GAME\USRDIR\GR.ARC`), each recorded as the image's
path, a separator and the member's path, so the receipt's relative input paths and digests are the tree's (owner call
O-3). Before, an image root recorded every marker as absent under the root. The capture gate holds two Oblivion PSP
entries, Rhalta_2 of 2007-1-31 from the tree and from the UMD image `iND-TESTO310107.chd`, at the start pose (owner call
O-4): 144 table-2/3 atomics and no dome (census-12).

## 5. Open

- Entry 6's fade branch; the alpha test at the zone flush in play (re-blend-9, -10).
- The 2007-4-27 option function's extra store and the cross-build comparison of push, sky path and list helpers.
- Which retail emitters use fx mode 2, and the particle draw order in a frame (V-4).
- Validator cleanliness of the zone GLBs; the transmission / fallback split; carrier sizes; CLI peak memory; the time of
  hashing the 216 MB GR.ARC through a CHD (measured at integration).
- A mesh route for non-zone CLUMP / RWS entries (ei-15).
