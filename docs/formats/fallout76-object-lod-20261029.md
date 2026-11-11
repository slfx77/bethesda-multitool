# Fallout 76 object LOD: the .lod grid, the .bto blocks and BSDistantObjectInstancedNode

2026-10-29. Measured over the Fallout 76 Steam install (build 26054086, Fallout76.exe 1.7.27.11, COFF 0x6AC6FFFF: its
code is encrypted, so no Fallout 76 address is used) by an investigator and checked claim by claim by an independent
verifier with its own BA2, NIF and ESM readers: 18 of 23 graded claims CONFIRMED (A1, A2, B1 to B4, C1 to C7, D1, D2, E2
to E4), E1 PARTIAL (its rule confirmed, its counts corrected), D3 Open, C3b, E3b and E4b UNVERIFIED; seven verifier
corrections (K1 to K7) are binding. The selection rule is Read and Emulated in the Fallout 4 1.10.155 symbol exe
(`Sample/DebugSymbols/Fallout 4 (PC)/Fallout4.exe`, COFF 0x5DAC778E, image base 0x140000000) and Inferred for Fallout 76.
Package and receipts: `TestOutput/re-wave-20261029-newgen/FO76-OBJLOD/` (`re/REPORT.txt`, `verify/VERDICT.md`,
`design/DESIGN.md` and its measurements, `review/design/`, `stage/`).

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
  0x5C), both factors unread (Assumed 1 for Fallout 76).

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
