# Fallout 76 object LOD: the .lod grid, the .bto blocks and BSDistantObjectInstancedNode

2026-10-29. Measured over the Fallout 76 Steam install (build 26054086, Fallout76.exe 1.7.27.11, COFF 0x6AC6FFFF: its
code is encrypted, so sections 1 to 7 use no Fallout 76 address; section 8 reads the decrypted runtime image of
November 12) by an investigator and checked claim by claim by an independent verifier with its own BA2, NIF and ESM
readers: 18 of 23 graded claims CONFIRMED (A1, A2, B1 to B4, C1 to C7, D1, D2, E2 to E4), E1 PARTIAL (its rule
confirmed, its counts corrected), D3 Open, C3b, E3b and E4b UNVERIFIED; seven verifier corrections (K1 to K7) are
binding. The selection rule is Read and Emulated in the Fallout 4 1.10.155 symbol exe
(`Sample/DebugSymbols/Fallout 4 (PC)/Fallout4.exe`, COFF 0x5DAC778E, image base 0x140000000) and Inferred for Fallout 76
(section 8.1 reads its load gate and split in the runtime image). Package and receipts:
`TestOutput/re-wave-20261029-newgen/FO76-OBJLOD/` (`re/REPORT.txt`, `verify/VERDICT.md`, `design/DESIGN.md` and its
measurements, `review/design/`, `stage/`).

Labels: Read, Measured, Emulated, Inferred, Assumed, Open.

## 1. The grid: lodsettings\<world>.lod (A1, Read)

16 little-endian bytes: int16 SW cell X, int16 SW cell Y, int32 grid size in cells, int32 minimum level, int32 maximum
level. Appalachia's `42ff23ff 00020000 04000000 20000000` is (-190, -221, 512, 4, 32); dlc03farharbor (-73, -59, 256, 4,
32), dlc03vrworldspace (-5, -5, 32, 4, 32) and nukaworld (-32, -32, 64, 4, 32) ship in Fallout 76's archives, and
Fallout 4's Commonwealth.LOD (-96, -96, 256, 4, 32) and DiamondCity.LOD (-2, -2, 32, 4, 32) share the layout. Near
misses: four int32 give x = -14,418,110; big-endian gives (17151, 9215, 131072, ...).

A level is the block side in cells. Fallout 4's `BGSTerrainNode::SetLevel` (0x1407C8400) encodes 4, 8, 16, 32, 64, 128,
256 and 512 as one bit each (bits 23 to 30 of node +0x40) and `GetLevel` (0x1403AA7D0) reads them back, so BMT refuses a
level outside that set (Read in Fallout 4, applied to Fallout 76 by analogy). Node coordinates are int16 (node +0x48 and
+0x4A, read with movsx in GetRangeSq), so a grid whose last cell passes 32,767 is refused too.

## 2. The blocks (A2, B1, B2, Measured and Read)

`meshes\terrain\<world>\objects\<world>.<L>.<x>.<y>.bto`, named by the block's SW cell and aligned to the .lod origin:
3,056 of 3,056 Appalachia names, every one inside the 512-cell grid (aligned to cell 0: 0; Fallout 4's DiamondCity and
Far Harbor blocks discriminate the same way, K4). GeneratedMeshes01 holds 789 L4, 164 L16 and 48 L32 blocks,
GeneratedMeshes02 1,465 L4 and 590 L8. Two blocks have no parent one level up: L4 (-98, -89) (its L8 parent would be
(8, -102, -93)) and L16 (18, 131).

Every file is a 20.2.0.7 / 12 / 155 NIF whose footer ends at EOF, rooted at an identity BSMultiBoundNode
`DistantLOD_<x>_<y>_DIM_<L>`. An L4 block holds merged BSSubIndexTriShape geometry only (GlobalAtlasShape_*,
RemeshedShape_*, and unnamed shapes beside BSEffectShaderProperty). Each L8, L16 and L32 block holds exactly one
BSDistantObjectInstancedNode, "InstancedShapes", the root's child, with identity rotation, scale 1, cull mode 1, no
children and one BSDistantObjectExtraData, and its translation is the block CENTER, ((x + L/2) 4096, (y + L/2) 4096, 0),
on 802 of 802 (the SW corner: 0).

## 3. The instances (B3, B4, Measured)

nif.xml 18753-18783 on the BSMultiBoundNode base consumes the node's Block Size on 802 of 802: Num Instances, then per
instance a BSResourceID (uint File Hash, 4 Extension bytes, uint Directory Hash), Num Unknown Data and that many
(uint64, uint) rows, Num Transforms and that many Matrix44, then three BSShaderTextureArray. 15,655 instances hold
954,495 transforms (L8 458,282, L16 357,312, L32 138,901) of 203 meshes.

Read the 16 floats of a Matrix44 in FILE order. nif.xml names them column-major (file element 1 is "m21"), so a reader
that maps the names as row and column transposes every instance.

A resource ID names a GNRL record: 15,655 of 15,655 triples equal a record of the mesh archives (all in SeventySix -
Meshes.ba2, 5 also in 00UpdateMain), and the hashes swapped match 0. The directory and stem hashes are CRC-32 with the
reflected polynomial 0xEDB88320, initial value 0 and NO final complement, over the path with `/` read as `\` and the
ASCII letters lowercased: 65,478 of 65,478 Meshes.ba2 records (zlib's CRC-32: 0). `meshes\lod\landscape\trees\chargen`
hashes to 787,631,339 and `treemaplepw01or_lod_1` to 494,906,954 (zlib: 1,870,864,577 and 1,551,592,385).

## 4. Placement (C1 to C7, Measured and Emulated)

World translation = the node translation + m[12..14]. The 3x3 A[r][c] = m[4r + c] is the REFR's rotation Rz(z) Ry(y)
Rx(x), orthonormal to 4.3e-7 with m3 = m7 = m11 = 0, and m[15] is the REFR scale (XSCL), float32-exact. The mesh is the
base record's MNAM slot log2(L) - 2. Against the full REFRs (assigned one-to-one: co-located duplicate REFRs exist, so
never pair by nearest position alone, K7), 954,252 / 954,320 / 954,495 / 954,495 transforms lie within 1 / 16 / 64 /
256 units of a REFR whose slot names the mesh. Near misses at 1 / 16 / 64 / 256: the SW corner 1 / 2 / 32 / 712,
world-space m 0 / 0 / 2 / 128, transposed 0, m15 as a homogeneous w 26,937 / 26,947 / 27,210 / 51,248, a 0-aligned
center 0 / 10 / 79 / 1,531. As a System.Numerics row-vector matrix, CreateScale(m15) x M(M44 = 1) x
CreateTranslation(T) equals BMT's `PlacedReferenceTransform.ComposeWorldMatrix(REFR)` on 954,247 of 954,252 (the 5 fit
their duplicate twins), rotation error at most 3.0e-7 (near misses over the full set: transposed 2,918, m15 ignored
26,937, m15 as w 26,937).

243 L32 transforms miss at 1 unit (1.17 to 33 units off), every one with |local x or y| = 65,503 exactly; 248 L32
transforms sit at 65,503 and none above (L8 reaches 17,783 and L16 33,483). 65,503 is a float32 constant, not a
float16 value (K5); why the generator clamps is Open. A block holds the REFRs whose floor(position / 4096) lies in it
(954,248 of 954,252; the 4 overhang). 458,282 of the 458,294 live REFRs whose base names an instanced mesh are instanced
(the 12 are Fissure02Static); no record flag separates instanced bases (177 STAT) from merged ones (967).

## 5. Textures (D1, D2, Measured; D3 Open)

The three texture arrays are identical in all 802 files: NotAlphaTested 222 layers, AlphaTested 87, Translucent 69,
each 15 sub-arrays of which only 0 (_d), 1 (_n), 9 (_r) and 10 (_l) are filled (1,512 paths, all in the DX10 BA2s). An
Unknown Data uint is (layer << 16) | slot on 21,887 of 21,887 rows (slot in {0, 1, 2}, layer below that slot's width;
swapped halves: 0); the uint64's low 32 bits are 0 on all. That proves the packing, not that the layer is the right
picture (K6). The instanced LOD NIFs carry no BSShaderTextureSet, but each of their 278 shapes names a .bgsm that
SeventySix - Materials.ba2 holds (83 distinct BGSMs, each first .dds resolving in the DX10 archives, 326 of all 329;
the 3 misses are _s maps: Designer- and Reviewer-Measured, not verified). Which source the game samples for an instanced
copy, the BGSM or the array layer, is Open.

62 of the 203 LOD NIF roots are not the identity and 10 are rotated (9.01, 49.61, 90, 180 degrees; the 9.01-degree
tilt sits on the two most used meshes). Whether an instanced draw applies the root is Open.

## 6. Which blocks draw (E2, E3, Read and Emulated in Fallout 4; Inferred for Fallout 76)

Fallout 4 1.10.155's TerrainManager defaults, which Fallout76.exe's `.data` bytes also hold: fBlockLevel0Distance
14,336 (0x1437498B0), fBlockLevel1Distance 27,876 (0x1437498C8), fBlockLevel2Distance 83,232 (0x1437498E0),
fBlockMaximumDistance 161,232 (0x1437498F8), fTreeLoadDistance 25,000 (0x143749910), fSplitDistanceMult 0.75
(0x143749898). `BGSTerrainNode::RefreshSettings` (0x1407C7060) squares the four distances in float32 (mulss) into
0x145A54550..0x145A5455C and caches the multiplier unsquared at 0x145A54564 (K3). In float32 L1² is 777,071,360 and Max²
25,995,757,568, not the exact 777,071,376 and 25,995,757,824; L0² and L2² are exact.

All in float32, in this order:
- `GetRangeSq` (0x1407C8080): half = (float)L x cs x 0.5 (the 0.5 at .rdata 0x142C4B1A0, cs = BGSTerrainNode::fCellWidth);
  center = (float)x x cs + half; size = (float)(L << 12); min = center - size x 0.5; per axis min - p when p is not above
  min, p - (min + size) when p is above min + size, else 0; the result is dy² + dx².
- `ShouldLoadBlock` (0x1407C73E0): Max² > range (comiss, strict).
- `ShouldSplitObjects` (0x1407C72E0): false at the manager's minimum level; a locked LOD or node flag bit 14 overrides;
  else thr(L)² x m > range for L = 8, 16, 32 and false for any other level. m = (worldspace +0x220) x ([0x1458D3300] +
  0x5C), both factors unread (Assumed 1 for Fallout 76). In the Fallout 76 runtime image (8.1) the load gate and the
  L8 / L16 / L32 split are Read inline in UpdateBlocks 0x0CA7C40 in the same form, and m reads 0.0 at the title screen
  (its run-time value Open).

Emulated under unicorn on 6,000 states (near misses: L1 at level 8 scores 5,567, the multiplier ignored 5,623). The
float32 rule and a double model select the same blocks at the four cameras below (staging check).

The walk is Inferred: no traversal function was read (the reader of Max² in `BGSTerrainNode::UpdateBlocks`, 0x1407C569F,
is the unread candidate). The model: roots on the maximum-level grid; a node failing the load test is dropped with its
subtree; a node that splits visits its four children; otherwise a present block is selected. With m = 1 and the camera
at the cell center it selects:

| camera cell | L4 blocks | L8 blocks / transforms | L16 | L32 | transforms |
|---|---|---|---|---|---|
| (0, 0) | 16 | 12 / 9,810 | 12 / 29,501 | 8 / 39,781 | 79,092 |
| (-40, 20) | 16 | 12 / 6,290 | 18 / 40,753 | 3 / 19,662 | 66,705 |
| (30, -30) | 8 | 14 / 8,361 | 12 / 28,083 | 8 / 25,419 | 61,863 |
| (-100, 100) | 0 | 2 / 620 | 3 / 6,635 | 3 / 10,780 | 18,035 |

The verifier's independent model reproduces every figure; at (0, 0) the camera at the cell's SW corner selects 79,777.
Level membership nests (E1, corrected counts): every L16 REFR is also in L8 (357,312 of 357,312) and every L32 one in
both (138,658 of 138,658); a REFR leaves going up only when its base's next MNAM slot is empty. No fade between levels
was read (`BGSDistantObjectBlock::UpdateLODFade`, 0x1407A7F10, unread).

## 7. BMT

`Core/WorldData/ObjectLod/` (package OBJLOD-A): `ObjectLodSettings` (section 1), `ObjectLodBlockKey` (section 2),
`ObjectLodArchiveIndex` (the .lod and the blocks over the world's mesh archives, first occurrence winning in the
archive list's order, Assumed; refused names and orphans listed), `ObjectLodInstancedBlock` (section 3; every source
value kept), `ObjectLodResourceIndex` and `Ba2PathHash` (resolution by triple; the hash only re-checks),
`ObjectLodInstanceExpansion` (section 4, one RenderableReference per transform, no REFR identity, never an imposter),
`ObjectLodDistanceSettings` and `ObjectLodSelection` (section 6, float32), `ObjectLodFullReferenceFootprint` (the square
in which BMT draws full references, so a LOD copy draws where its full reference does not: the complement for the
copy's own cull center and radius, SA-12) and `ObjectLodBlockCache`. `world lod` prints the census and a camera's
selection without loading a plugin. The model-document continuation below is implemented; the native Assets/world
view (OBJLOD-C) remains unfinished.

Stated approximations: the selection rule is Fallout 4's (SA-1) with m = 1 (SA-2) at BMT's camera XY (SA-9) and no INI
read (SA-5), the walk Inferred (SA-11); the proposed native placed-reference lane discards LOD roots (SA-3); materials from the LOD NIFs'
BGSMs, the texture arrays kept as stored and not bound (SA-8); categories from the mesh path (SA-7); levels pop (SA-6);
the L4 merged geometry placed at the identity, which rests on the Designer-Measured X2 alone, not verified, so
package C draws an L4 block only wholly outside the full-reference square and skips its shapes whose translation
lies outside the block square, with a counted warning (SA-10); the full-reference square a LOD copy is suppressed in
takes the COPY's cull radius, since the full REFR's own is unknown without pairing (owner call 7.6), so in a band of
width |W_full - W_lod| at the square's edge both copies draw or neither does (SA-12).

Bucket B: `ObjectLodRetailTests` (grid and census, three pin blocks with world-matrix digests, the largest block of
each level, every instanced block, the four selections and the SW-corner near miss).

### Model-document continuation (November 11, 2026)

`NifDistantObjectInstances` expands a named `.bto` (or its authored `DistantLOD_x_y_DIM_L` root) through the existing
model-reader companion contract. `BethesdaTextureCompanions` indexes winning mesh paths without opening their
payloads; the measured BA2 hash locates candidates, and distinct colliding paths remain ambiguous. Resolution
returns the same retained occurrence as an ordinary path request. A truncated catalog is refused.

The model-document path composes each companion's whole document, including its root; SA-3 above describes
only the proposed native placed-reference lane. The stored matrices use section 4's placement rule. Every unique
resolved mesh is read once, and the existing
`ModelSceneComposer` shares its geometry between placements. Expansion admits the measured static root/node
convention; unsupported ancestry, transforms or presentation are refused before companion reads. Missing or
ambiguous resources produce explicitly partial output with placed/skipped transform counts. Malformed, recursive,
foreign-key or over-budget meshes refuse the read rather than substituting geometry.

The limits are 256 resource IDs, 4,095 instances, 262,144 catalog entries and the caller's existing aggregate companion
byte allowance (256 MiB by default). These are work limits, not support claims for every block: larger blocks remain
open work. Failed companion-stream retirement stays owned by the read cache for an explicit disposal retry.

GLB and Blender use their ordinary independent conversion paths. Referenced meshes retain their own materials;
the block's texture-array bindings and unknown instance fields remain native. Saved-file geometry evidence does
not establish original-game shading parity or full world LOD integration. Qualification results belong to the
current working record, with `NifDistantObjectInstancesRetailTests` targeting the original three-tree L8 block.

The November 11 original-archive check expands all three trees with resolved companions and verifies their
placement and retained document lifetime. Seven original grid/block/digest checks also pass. The final 23
expansion cases pass after correcting the test-only source-space vertex helper; unaffected focused coverage
is retained from the earlier run. These checks qualify document construction, not saved-file conversion.

At checkpoint 88f7cefb9, independent conversion attempts on this same block both fail. GLB refuses the three BC5_SNORM (legacy BC5S)
normal maps because its shared image preparation accepts only unsigned block data. Blender independently
receives the original signed DDS and fails image-dimension admission. Neither attempt produced a saved
GLB, blend file or render. Signed image decoding and explicit normal interpretation are the next export
work; dropping those maps or substituting unsigned samples would not qualify the original materials.

The affected locked Fast portable build passes with 29 warnings and 0 errors after the final test-helper correction;
Windows passes with 51 warnings and 0 errors in 10m13.92s. Across initial and affected reruns, 165 distinct focused cases
and 8 original cases are qualified, with no skips. Existing warning/advisory debt remains open.

### Signed-normal conversion (November 11, 2026)

Shared `7d023bdf` adds explicit BC5_SNORM decoding with a rational-palette-to-Float32 component bound of `2^-25`.
BMT's conversion-only texture adapter retains the original DDS and its mip declarations, and supplies a bounded
FLOAT EXR derivation for Blender. Shared compares that derivation's samples against the source before admission.
The Blender normal nodes reconstruct positive Z after sampling; native preview and inspection do not use this
conversion fallback. Decoder rounding does not establish source-game filtering or shading equivalence.

The original `appalachia.8.-102.19.bto` block now converts independently to a packed `.blend` of **4,748,537 bytes**.
Blender 5.3 reopens that saved file and renders its five mesh objects (322 evaluated vertices, representing the three
placements) at 1920x1080 without material overrides. The saved file's SHA256 is
`f5d4a76de841c367b1382c330e96a5b1882de8201561b6c0c946a94887adfcae`.
The rendered PNG's SHA256 is `cf351ae920d2856d9185e3e244afe4e4adaf62714717e5a2a19e8b61a9d66292`.
Both are in `TestOutput/resume-object-lod-20261111`; the `.blend` follows the CLI's archive-relative output layout.
This is static saved-file evidence, not original-game lighting, animation, or native world LOD acceptance.

At Shared `7d023bdf`, GLB independently prepared the signed normals as PNG16 with separate decode and measured
storage bounds, but this block still refused conversion: a normal texture and its scalar companion have different
dimensions, while that checkpoint's scalar-to-normal-alpha packing required equal dimensions. That attempt
produced no GLB file or Khronos validation result. Preserving independent scalar sampling was the remaining
writer work; resizing or dropping either map was not an accepted workaround.

The final affected portable/test build passes with 29 warnings and 0 errors. The corrected texture-domain suite passes 47/47;
together with the unaffected earlier cases, 380 distinct focused cases are qualified with no skips. The Windows
build passes with 52 warnings and 0 errors in 5m48.87s. This checkpoint uses exact Shared `7d023bdf`; existing diagnostics,
native world rendering and complete application acceptance remain open.

### Independent scalar sampling and saved GLB (November 11, 2026)

Shared `1733868e` preserves the scalar texture's own dimensions, channel precision, sampler and UV binding in a
separate alpha image. No map is resized or dropped to match the normal texture. The original three-tree block now
converts independently to a **1,405,624-byte GLB**, SHA256
`58211b9917de997f91c8454903047ad955a90b974c63732b4d77746d342fb420`. Khronos validation reports **0 errors, 5 warnings**
that emissive strength has no effect with zero emissive factors, and **1 empty-node information message**.

Blender 5.3 reopens that saved GLB and renders its five mesh objects (322 evaluated vertices) at 1920x1080 without
material overrides. The **808,988-byte PNG** has SHA256
`76496e5d76d651b475f46713c7b32cc5cda0ae85b2e4748d647cd01a68b55605`. The GLB, PNG, render record and Khronos report
are in `TestOutput/resume-object-lod-20261111`; the GLB follows the same archive-relative output layout as the
earlier Blender export. That independent `.blend` result is retained, not rerun; its existing PNG is **809,116 bytes**
with the hash recorded above.

The GLB's embedded fidelity report records 19 exact, 51 converted, 26 approximated, 26 degraded, 7 metadata and
3 dropped rows, with none pending. The three dropped rows describe opaque source/native metadata; the original
primary-color byte layout, declarations and unused tuples; and non-opacity vertex alpha on 49 of 67 vertices
(largest difference 1), written as one so glTF does not incorrectly change opacity. Rendered RGB is retained;
the omitted alpha's source meaning, possibly a wind weight, is not established.

The existing Blender report records 91 exact, 2 converted, 5 approximated, 11 degraded, 22 metadata and no dropped
or pending rows. Neither result establishes complete material parity: source Blinn-Phong lighting has no established
PBR equivalent, some texture transfer is unknown, per-material depth behavior is not reproduced by glTF, and lower
mip levels are regenerated without an established error bound. These remain static saved-file results, not
animation, original-game shading or native world LOD acceptance.

BMT's exact Shared `1733868e` adoption portable build passes **80 warnings / 0 errors**, and the texture-domain
suite passes **47/47**, with no skips. Its Windows build passes **52 warnings / 0 errors in 5m39.97s**. The earlier
Shared `7d023bdf` Windows result above remains dated to that checkpoint; existing diagnostics and full application
acceptance remain open.

## 8. The game's distant ground: the BGSLODTerrain clipmap (read November 12, 2026)

2026-11-12. Read in the Fallout 76 runtime image (Fallout76_runtime_image.bin, taken at the title screen; offset = RVA,
image base 0x7FF71A4B0000, RVA = pointer - 0x7FF71A4B0000; 16,075 of 16,275 executable pages plain, 434 functions not
fully readable, none known to be terrain code) by two reads, each an investigator followed by an independent verifier
with its own loader; the verifiers' labels and corrections are binding. FO76-RT-SCOUT found that the quadtree draws no
land; FO76-CLIPMAP read BGSLODTerrain, the real Appalachia.btd (by seeking) and the terrain programs of
shadersfx/shaders012.fxp, the only entry of SeventySix - Shaders.ba2 (disassembled with the system D3DDisassemble,
nothing compiled). Unlike sections 1 to 7, the addresses here are Fallout 76 RVAs in that image. Settled in part: what
stays open is 8.9. This section records, for land, that Fallout 76 does not draw its distant ground through Fallout 4's
quadtree, as BMT assumed in `76cdbf5a5` (docs/formats/reference/fallout4-fallout76.md). Receipts:
`TestOutput/re-wave-20261029-newgen/FO76-RT-SCOUT/` and `.../FO76-CLIPMAP/` (`re/REPORT-from-journal.md`,
`verify/VERDICT.md`, `verify/REPORT-from-journal.md`; the verifier's outputs `v_origin.txt`, `v_lod.txt`, `v_bytes.txt`,
`v_perm.txt`, `vbtd.txt`). "Row n" is a row of FO76-CLIPMAP's verdict, "scout row n" one of FO76-RT-SCOUT's. Shader
numbers are the verifier's index in its DXBC scan of the package (3,446 programs: 2,667 PS, 633 VS, 133 CS, 8 DS, 5 HS).
Labels as above, plus PARTIAL, REFUTED, NOT SETTLED and NOT CHECKED.

### 8.1 The quadtree draws no land (scout rows 3 to 8 and 11, Read)

The root wrapper 0x0CA5340 has six call sites (0x0CA220F, 0x0CA223D, 0x0CA230D, 0x0CA23E7, 0x0CA3F12, jmp 0x0CA3FA6) and
no stored pointer; their content masks are 0xE2, 2, 2, 0x22, 2 + (byte << 5) and 0xE2, and none has bit 0, the land bit.
UpdateTerrain 0x0CA7A80 is called only at 0x0CA77C9, under test r15b,1. Fallout 4 passes 0xE2, 0x87, 0xA7, 0x87 or 0xA7,
and 0xE2 at the matching sites: Fallout 76 removed bits 0, 2 and 7 (0x85), and its node Update has no UpdateTrees
branch. The split rule (0.75 x sqrt(L^2 x 2^23))^2 > range, strict, equals Fallout 4's (float32 radii 8,688.928 /
17,377.855 / 34,755.711 / 69,511.422 for L4 / L8 / L16 / L32) but runs only as the copy inside UpdateTerrain, which land
never reaches. Residual: an unknown caller among the 434 unreadable functions.

The quadtree serves object stand-ins. Inside UpdateBlocks 0x0CA7C40 a node loads while range^2 < fBlockMaximumDistance^2
(0x0CA7CC7) and splits at L8 / L16 / L32 while m x L0^2 / L1^2 / L2^2 > range^2; L4 never splits (PARTIAL: m =
[world+0x324] x [[0x5C8D670]+0x74] multiplies the squared distance and is 0.0 in this title-screen image; its run-time
value is Open). The setting objects hold vtable, live value, compiled value and name pointer. Live values (the Prefs
file the first run wrote, equal to Ultra.ini): fBlockLevel0Distance 60,000, fBlockLevel1Distance 90,000,
fBlockLevel2Distance 110,000, fBlockMaximumDistance 250,000; compiled 14,336 / 27,876 / 83,232 / 161,232,
fTreeLoadDistance 25,000, fSplitDistanceMult 0.75; Low / Medium / High / Ultra set fBlockMaximumDistance to 100,000 /
100,000 / 180,000 / 250,000. The only reader of the tree distance, 0x0CA7460 (ShouldLoadTrees), has no caller ("trees
load within fTreeLoadDistance": REFUTED; what replaced UpdateTrees is Open). Fallout 76 has no fMeshLODLevel settings (0
strings; Fallout4.exe has them; Measured). BGSLODTerrain reads none of fBlockLevel0/1/2Distance, fBlockMaximumDistance,
fTreeLoadDistance and fSplitDistanceMult (scout row 8: their readers are the initializers, RefreshSettings 0x0CA7110 and
the console command 0x0A6D010; fBlockMaximumDistance and fTreeLoadDistance are also looked up by name at 0x03A4025 and
copied at 0x03A47F0, role Open, Inferred a graphics-settings snapshot); the role of fDistantLODFadeRadiusInner and Outer
(100,000 / 142,000, read at 0x08F868E and 0x08F869A) is Open.

### 8.2 The file: Appalachia.btd v6 (rows 2, 3 and 5, Read + Measured)

0x07392B0 reads 'BTDB' and the version and dispatches through table 0x0739644 (v2 0x073A760, v3 0x073AB70, v4 0x073B0E0,
v5 0x073B6A0, v6 0x073BF70) (the dispatch is the investigator's; the verifier re-read the v6 reader only, and the scout
had taken those four for sample fills). The v6 reader copies the header to db+0/+4 (minH, maxH), +8/+0xC (res),
+0x18/+0x1C (res >> 6), +0x20/+0x24 (res >> 2) and +0x28..+0x34 (cell bounds), and the per-cell min/max to db+0x70
(0x073C1CB..0x073C210). It reads only the level-4 base arrays whole (height db+0x228, LTEX word +0x230, color +0x238).
Block table entries are 8 bytes (u32 offset from the data start, u32 packed size); the first entry of each level is L3
0, L2 2 n3, L1 2 n3 + 2 n2, L0 + n1, ground cover L0 + n0, so levels 3 and 2 hold two entries a block (height, color).
Measured (vbtd.txt): version 6, minH -700, maxH 38,209.996, res 25,728 x 25,728, cells -100 to 100 (201 x 201), 43 LTEX,
39 GCVR, the base 1,608 x 1,608, 201 / 101 / 51 / 26 blocks a side at levels 0 / 1 / 2 / 3, first entries L3 0, L2
1,352, L1 6,554, L0 16,755, ground cover 57,156, 97,557 entries, data start 19,203,688, and the last block ends exactly
at the file size 1,555,584,534. A height block decompresses to 49,152 bytes (0x6000 height, then 0x6000 LTEX words),
entry 1 (the first level-3 color block by that rule) to 32,768, a ground-cover block (57,156) to 16,384. Height = minH +
u16 x (maxH - minH) / 65,535.

In-block order (row 2, v_perm.txt): the table 0x5B72930 holds 12,288 entries >= 0, exactly 0 to 12,287, the samples a
128 x 128 block stores; its 4,096 negative entries are exactly the even-x, even-y positions, which the coarser level
supplies. The investigator found it equal to BMT's LoadBlockLines16 order in 16,384 of 16,384 entries (not compared by
the verifier). Block caches (0x0743A80, the investigator's): Btd 256 x 0xC000, Color 128 x 0x8000, Bgc 64 x 0x4000 bytes
(the block counts are the scout's uBtdDataBlockCache, uColorDataBlockCache and uBgcDataBlockCache). Bytes from the file
(v_bytes.txt; sample coordinates in level-0 samples of the game's mapping, 8.8):

| Cell | Sample (X, Y) | Stored at | Block, index | File offset | Bytes | Height |
|---|---|---|---|---|---|---|
| (0,0) | (12,865, 12,865) | level 0 | (100,100), 36,955 | 0x36C9E1C6 | e6 85 | 19,651.82 |
| (0,0) | (12,872, 12,872) | level 3 | (12,12), 648 | 0x1D8EA6E | c3 86 | 19,783.04 |
| (0,0) | (12,864, 12,864) | level-4 base | base array | 0x53DEC8 | d1 85 | 19,639.36 |
| (-30,20) | (9,025, 15,425) | level 0 | (70,120), 40,945 | 0x3D0A99FE | 91 47 | 10,177.70 |
| (-30,20) | (9,032, 15,432) | level 3 | (8,15), 796 | 0x204CD28 | 46 48 | 10,285.16 |
| (-30,20) | (9,024, 15,424) | level-4 base | base array | 0x5BB6E8 | 84 47 | 10,169.98 |

### 8.3 What a clipmap level holds (row 1, Read)

The request 0x073F760 takes a rect in level-0 samples (+0..+0xC), a level L < 5 (+0x10) and flags: height (+0x14), LTEX
(+0x15), ground cover (+0x16, refused unless L = 0, 0x073F7EA) and color (+0x17, refused unless L >= 2, 0x073F7F9). It
copies the level-4 base arrays to ((i << 4) - x0) >> L (0x073FF1B..0x074006F), then merges the stored levels s = 3 down
to L (0x073FAC5..0x073FAE5): from block (i >> 7, j >> 7) of level s (0x0740388..0x07403A5), each sample whose entry in
0x5B72930 is >= 0 goes to ((i << s) - x0) >> L, height at block +0 and LTEX at +0x6000 (0x0740680). Outside the world it
clamps and fills zero (u16 0, minH). So clipmap level L holds BTD level L. Near miss: "level L reads only stored level
L", refuted by the merge loop.

### 8.4 The textures and the snap (rows 6 to 9, Read + Emulated)

0x074EA90 creates five arrays (that they are arrays with one mip is Inferred from the call arguments; the programs
declare Texture2DArray at t0, t1, t25, t26 and t29):

| Array | Texels x slices | Format (DXGI) | Manager slot |
|---|---|---|---|
| height | 1024 x 1024 x 5 | R16_UNORM (0x38) | +0xA8 |
| normal | 1024 x 1024 x 5 | R8G8_SNORM (0x33) | +0xB0 |
| patch data | 64 x 64 x 5 | R16G16B16A16_FLOAT (0xA) | +0xB8 |
| LTEX word | 1024 x 1024 x 5 | R16_UNORM (0x38) | +0x1A8 |
| color | 1024 x 1024 x 3 | R8G8B8A8_UNORM (0x1C) | +0x1C0 |

Positions wrap with & 0x3FF (0x074F425, 0x074F42E): the offset moves by (delta x 16) >> L texels, and a move of
0x40 << L or more reloads the level (0x074F396). The steps (0x0749120) are 8 / 16 / 32 / 64 / max(128, 8 x the .lod's
fifth field) in units of 512; the .lod reader 0x0CABBA0 reads i16, i16, u32, u32, u32, and Appalachia.lod (SeventySix -
Meshes.ba2, entry 19,300 of 65,478, bytes 42 ff 23 ff 00 02 00 00 04 00 00 00 20 00 00 00) is (-190, -221, 512, 4, 32),
so the steps are 1 / 2 / 4 / 8 / 32 cells (16 for level 4 without the .lod). The origins, in units of 512, are the table
0x551B558 (x, y pairs 0, 0, 4, 4, 12, 12, 28, 28, 60, 60) + (.lod i16 rem 32) x 8 - the level-4 entry: x -300 / -296 /
-288 / -272 / -240 (-37.5 / -37 / -36 / -34 / -30 cells), y -292 / -288 / -280 / -264 / -232 (-36.5 / -36 / -35 / -33 /
-29 cells). Each level's center snaps to the NEAREST step: c = floor((cam / 512 - o) / step + 0.5) x step + o
(0x074F180..0x074F290; 1/512, 1.0 and 0.5 at 0x4156DDC, 0x4109DE0, 0x4109778). Level L's window is 1,024 texels of 32 x
2^L units, 8 x 2^L cells, and its sample rect is center x 16 + res/2 +- 512 x 2^L (0x074F350..0x074F385). Worked example
(v_lod.txt), camera (2,048, 2,048), the center of cell (0,0):

| Level | Center (world) | Window x, y (cells) | Sample rect x, y (level-0 samples) |
|---|---|---|---|
| L0 | (2,048, 2,048) | [-3.5, 4.5), [-3.5, 4.5) | [12,416, 13,439], [12,416, 13,439] |
| L1 | (4,096, 0) | [-7, 9), [-8, 8) | [11,968, 14,015], [11,840, 13,887] |
| L2 | (0, 4,096) | [-16, 16), [-15, 17) | [10,816, 14,911], [10,944, 15,039] |
| L3 | (-8,192, -4,096) | [-34, 30), [-33, 31) | [8,512, 16,703], [8,640, 16,831] |
| L4 | (8,192, 12,288) | [-62, 66), [-61, 67) | [4,928, 21,311], [5,056, 21,439] |

Going +x from that camera the level changes at 16,384 / 34,816 / 63,488 / 120,832 units and the clipmap ends at 268,288;
for the center of cell (-30,20), camera (-120,832, 83,968), at 16,384 / 34,816 / 71,680 / 145,408 and 260,096 (row 9,
Emulated). The edges move with the snap, so a test must pin the camera: along an axis they lie 3.5 to 4.5 / 7 to 9 / 14
to 18 / 28 to 36 cells from the camera and the end 48 to 80 cells (the investigator, from window width and snap step;
the two examples give 4 / 8.5 / 15.5 / 29.5 / 65.5 and 4 / 8.5 / 17.5 / 35.5 / 63.5). Level 4 reaches 262,144 units from
its center, at least 196,608 from the camera along an axis (scout row 9). Field of view and resolution do not move the
edges.

### 8.5 The rings and the shaders (rows 10 to 15, Read)

0x074D3D0 builds one patch list: three u16 control points per patch (patch x, patch y, level) from the coordinate table
0x5B82EB0 (int32 -32 to 31) and the index table 0x5B82E30 (0x074DB40..0x074DB5B); 64 x 64 patches per level of 16 x 16
texels (16 << L level-0 samples); a level L > 0 skips the 32 x 32 window level L - 1 covers (0x074DA2D..0x074DA49),
level 0 skips nothing; a cap check against 0xBE83 = 48,771 (0x074DA5A; what it counts, against the 49,152 control points
of 16,384 whole patches, is Open). Before the patch loop 0x0736F40 (called at 0x074D930) gives per-row x ranges, so a
row may be shortened (Inferred: view culling; not read, Open). The drawn level is ring membership: a hard switch, no
morph and no blend (the domain shader samples one slice once; the pixel shader takes round(v3.z)). Near miss: a
per-pixel choice against the threshold.

Seams (row 14, the verifier's correction): the domain shader samples level L + 1 at a vertex on the patch boundary
(domain 0 or 1) when abs(patch.x + 1) >= 31.5 or abs(patch.y + 1) >= 31.5 and L <= 4. With patch indices -32 to 31 that
is only the +x column and the +y row of patches (index 31), on all four of their edges; the -x and -y outer rows sample
level L, and their crack handling is left to the hull shader's neighbor logic (Open). At L = 4 the slice index 5 exceeds
the five slices (Inferred: clamped by the API). Near miss: a symmetric outer ring.

Hull shader (sh/hs_00998, row 11): pow2 partitioning, at most 16; each patch edge gets 16 / 2^n segments, n the number
of three projected vertical errors that fall under cb7[10].x pixels, measured as screen lengths at a fixed 960 x 540
(NDC x 960, 540); a coarser neighbor forces one error to cb7[10].x + 1; the program's max(.., 2) is redundant (n <= 3).
That cb7[10].x is fScrSpaceErrorThreshold (3.0) is NOT SETTLED (row 12): the material writer 0x074E3F1 (the body of
0x074E360) stores the global 0x551B538 (3.0 in the image; setter 0x074C310) at material +0x180 (0x074E65B), but the code
that packs the material into CB7 was not found, and a rival reading (another scalar, a scaled threshold) stands. The
writer also stores the texture arrays (mgr+0xA8/+0xB0/+0xB8 to +0xF8/+0x100/+0x108), the centers ((mgr+0x134 + 8l) << 4
to +0x128 + 8l), the wrap offsets ((mgr+0x15C + 8l) x 1/1024 to +0x150 + 8l), res >> 6 (+0x178/+0x17C), minH and maxH
(+0x184/+0x188) and the Diffuse, Normal and Lighting arrays from mgr+0x198 (+0x190/+0x198/+0x1A0); in the programs
cb7[l] = (center.xy, uv offset.xy).

Domain shader (sh/ds_01003 to 01006, row 13): p = cb7[L].xy + 16 x 2^L x (patch + domain); world xy = 32 p; z = minH + h
(maxH - minH), h sampled at (p - cb7[L].xy) / (1024 x 2^L) + 0.500488 + cb7[L].zw.

### 8.6 The look (rows 16 to 20, Read in outline)

From ps_00926, one of 10 terrain pixel programs by the verifier's filter (Texture2DArray at t26 to t29; the investigator
counted 13). Normals come from the R8G8_SNORM clipmap (t25), z = sqrt(1 - x^2 - y^2), then the layers' normal maps. The
land-texture layers are height-blended: the LTEX word gathered (t26) x 65535 OR 0x38000, the quadrant texture-set map
(t27) at floor(world / 2048) + 201, a 48-byte slot buffer (t28), the arrays t20 / t21 / t23, at most 24 iterations; the
6-layer limit and the blend formula were read by the investigator only (weight = saturate(((contrast + 1) a +
albedo.a - 1) / contrast)). The BTD color (L >= 2, slice max(L, 2) - 2) is an overlay tint (row 18, the verifier's
correction: log2, the DXBC log, not ln): c = max((rgb x 31.875 - 1) / 30, 0), t = saturate(0.071543 x log2(c / (1 -
c)) + 0.5); with a = albedo^(1/2.2), t < 0.5 gives 2 a t, else 1 - 2 (1 - t)(1 - a), and the result is raised to 2.2.
The G-buffer takes albedo x 0.96 and F0 0.04 (row 19). Whether fLODLandSpecPower and fLODLandSpecScale reach these
programs: NOT CHECKED (row 20, Open).

### 8.7 The loaded cells and water (rows 21 to 23)

Level 0 has no hole, so the clipmap draws the loaded cells' ground too (Read); that no other land renderer exists is
Open. The cell loader 0x04E6030 calls 0x0735AD0, 0x074A410 and 0x074B280; 0x0735AD0 requests a level-2 rect
[res/2 + 128c, + 128] with height and LTEX (0x0735C2D..0x0735C80) and builds a 33 x 33 float grid with per-vertex
material ids, spacing 128, cell 4,096, handed to 0x03E9240 (Inferred from its shape: a physics heightfield).
bEnableLoadedAreaCrossfading is read only at 0x0CA41A3 and bEnableCrossfading only at 0x0CA541C, 0x0CA54B5, 0x0CA5618
and 0x0CA5BBF (row 22; that these are quadtree code is the scout's attribution, Inferred). Water is not in this system:
the header, the request and the programs carry height, LTEX, ground cover and color only (Read); far water is Open, and
bUseWaterLOD has no code reader (scout row 14).

### 8.8 The sample origin (row 4, Read + Measured)

Level-0 sample s lies at world x = 32 (s - res/2), so cell c's first sample is res/2 + 128c: 12,864 + 128c in Appalachia
(res 25,728). Read at 0x073A245..0x073A25C (in 0x073A090: res/2 + (cell << 7)), 0x0735C2D..0x0735C64 (in 0x0735AD0) and
0x074F350..0x074F385 (in 0x074EEF0: center << 4 + res/2); no reader the investigator found indexes samples by the cell
bounds at db+0x28 (not re-checked by the verifier). The control (v_origin.txt) tests each cell's 9 x 9 level-4 base
samples, edges inclusive, against the file's own per-cell min/max:

| Shift of 128 (c - CellMin), level-0 samples | Cells outside their stored min/max |
|---|---|
| -64 | 36,802 of 40,401 |
| -48 | 36,614 of 40,401 |
| -32 | 36,369 of 40,401 |
| -16 | 36,051 of 40,401 |
| 0 (BMT at `0fb896964`) | 35,601 of 40,401 |
| +16 | 34,991 of 40,401 |
| +32 | 34,144 of 40,401 |
| +48 | 32,597 of 40,401 |
| +64 (the game: res/2 + 128c) | 0 of 40,401 |
| +80 | 32,651 of 40,401 |
| +96 | 34,113 of 40,401 |
| +112 | 34,989 of 40,401 |
| +128 | 35,199 of 40,000 |
| +64 on x only | 33,460 of 40,401 |
| +64 on y only | 33,853 of 40,401 |

For cell (0,0) the game's samples span exactly the stored 18,304.65 to 22,723.18 (BMT's at `0fb896964`: 17,714.49 to
22,099.17); for cell (-30,20) they span 10,169.98 to 12,047.94 inside the stored 10,167.61 to 12,047.94 (BMT's at
`0fb896964`: 9,263.36 to 11,089.07; v_bytes.txt). The investigator's 33,929 for BMT comes from another test; the
verifier's 35,601 stands. BMT's mapping at `0fb896964` was 64 samples (half a cell, 2,048 units) off on both axes, and
BtdFile's note above GetCellHeightRange (the stored aggregate "is NOT a tight bound") was that shift; `2feedf974`
(FO76-BTD-ORIGIN) corrects the mapping and removes the note.

### 8.9 Open

The verifier's list (FO76-CLIPMAP), copied:

- Whether cb7[10].x is fScrSpaceErrorThreshold: the CB7 packer was not found (REA window 1: references from the material
  vtable 0x4156B20 and readers of +0x180 in 0x3340000..0x3700000).
- Whether fLODLandSpecPower and fLODLandSpecScale reach the terrain programs.
- Crack handling on the -x and -y outer rows of each level (the domain shader samples level L there).
- What 0x0736F40 computes (per-row patch ranges; possibly view culling) and the meaning of the 0xBE83 cap.
- Whether any land renderer other than the clipmap exists.
- The contents of the 64 x 64 x 5 RGBA16F patch texture and the upload and normal-build jobs (0x0757C00..0x0759800).
- Far water (TESWaterObject and BSWaterShader not traced).
- The physics-heightfield identity of 0x03E9240 (Inferred from its shape).

Still open from FO76-RT-SCOUT: what replaced UpdateTrees (0x0CA6250, the 0x20 branch of 0x0CA7C40, [mgr+0x40]); the
object multiplier m at run time; the role of fDistantLODFadeRadiusInner and Outer and of the settings snapshot
0x03A47F0; what switches BSMeshLODTriShape levels.

### 8.10 What BMT does today against the game

At `0fb896964` both the selection and the origin were uncorrected. The origin is corrected in `2feedf974`
(FO76-BTD-ORIGIN: BtdFile.CellOriginSampleX/Y give res/2 + 128c; the reference note's TERRAIN FILE ORIGIN), the
selection in `1582ee471` (FO76-GROUND: the 3D view draws the five grids and the November 11 lane is removed; the
reference note's Fallout 76 terrain LOD topic holds the rest and BMT's deviations). BMT keeps what the verifier lists
as valid: the header layout, the block
table, the zlib decode, the in-block order (equal to BMT's LoadBlockLines16 by the investigator's comparison only), the
base arrays and SampleToHeight.

| | The game (Fallout 76) | BMT at `0fb896964` | BMT since `1582ee471` |
|---|---|---|---|
| Selection | clipmap rings around snapped centers (8.4, 8.5); the quadtree draws no land (8.1) | TerrainLodSelection.Select and ShouldSplitTerrain: Fallout 4's quadtree split at 0.75 x the node half-diagonal, loading within 161,232 (`76cdbf5a5`, drawn since `4fe01788f` by TerrainLodRenderer12) | the game's snap, windows, rings and level-4 clamp (TerrainClipmapLayout, TerrainClipmapFrame, TerrainClipmapRings) in every perspective frame of the 3D view; each pass cuts its own patch list by the game's outline rule with BMT's far plane and row rounding (TerrainClipmapViewCut) |
| Level per node | none: clipmap level L is BTD level L, drawn by ring membership | TerrainLodPatchKey.BtdLevelForNode: a node of L cells draws BTD level log2(L) - 1 (H2) | none: level L is BTD level L (BtdFile.ReadLevelWindow), drawn by ring membership |
| Origin | cell c begins at level-0 sample res/2 + 128c (12,864 + 128c) | 128 (c - CellMin) = 12,800 + 128c in BtdFile's per-cell accessors (GetCellHeightMap, GetCellHeightSample, GetCellLandTexture, GetCellGroundCover, GetCellTerrainColor, through LoadTile) and in TerrainLodPatchBuilder.Build: 64 samples (2,048 units) off on both axes, near and far ground | res/2 + 128c (since `2feedf974`) |
| Seam | none for the clipmap: level 0 is drawn whole under the camera (8.7; that no other land renderer exists is Open); between levels a hard switch, only the +x and +y outermost patches sampling L + 1 (8.5); all four outer sides limited to factor 8 or less (FO76-EDGE-READS row 7) | per-cell near terrain plus patches: the fold to MinHeight - 2,048, the near terrain's exit margin, TerrainLodDrawnSet | level 0 drawn whole and the near cell ground not drawn in those frames; a hard switch; patch 31 and every outer side's odd vertices take level L + 1, and patch 30's east and north edges too (Ours) |
| Look | height-blended land-texture arrays, the BTD color as a log2 overlay tint for L >= 2, normals from the R8G8 clipmap, albedo x 0.96, F0 0.04 (8.6, in outline) | the near land textures at the patch's level (provisional); vertex colors OPEN; normals computed on the CPU from the patch heights (TerrainLodPatchBuilder) | the stored land-texture word mixed per texel with the quadrant's texture set (BMT's mix; the game's height blend not read); normals by central differences into R8G8_SNORM; no tint; the near ground's lighting |
