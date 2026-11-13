# Fallout 4 precombined geometry: XCRI, the _OC.NIF files, Geometry.csg and the hide rule

## 1. Scope, builds and what was verified

2026-10-29 (investigation and verification); BMT's implementation designed 2026-11-11 (design revision 4a) and landed
with this document (`f97edbbcd`). Package and receipts: `TestOutput/re-wave-20261029-newgen/FO4-PRECOMBINE/`
(`re/REPORT.txt`, `verify/VERDICT.md` and its JSON files, `design/DESIGN.md` with one script and one JSON file per
measurement, `review/design/`, `review/design-r3/`, `review/design-r4/`, `package/`).

Builds:
- **A**: the 2019 symbol exe `Sample/DebugSymbols/Fallout 4 (PC)/Fallout4.exe`, 1.10.155.0, with its PDB; image base
  0x140000000. Every address below without a prefix is in A.
- **S**: the Steam exe, 1.11.240.0, no PDB, code not encrypted.
- **Data**: the Steam 1.11.240 install: Fallout4.esm (330,776,576 B), DLCCoast.esm (74,565,260 B), the six
  `* - Geometry.csg` and six `*.cdx` files, `Fallout4 - Meshes.ba2`, `Fallout4 - MeshesExtra.ba2` (1,377,740,102 B)
  and the DLC `* - Main.ba2`.

An investigator read A and S with capstone and measured the data; an independent verifier wrote its own capstone and
unicorn rigs and data readers and graded every claim. CONFIRMED: H1, H2, H5, H7, F1, F2, F3, F4, F5, E1 and B1, plus
three report items (H9, N1, C0). PARTIAL: H3, H8, A1, E2, E3 and E4, used only in the part the verdict confirms.
Eleven verifier corrections (K1 to K11) overrule the report. The designer's own counts (D1 to D30) are Measured by
standard-library scripts that read single archive entries or single records by offset; the design reviewers' reads and
sweep are marked Reviewer-Read and Reviewer-Measured. None of the designer's or reviewers' figures carries an engine rule
alone.

Labels: Read, Emulated, Measured, Inferred, Assumed, Open.

The verified cells: 0000E095 (Financial22Ext, Commonwealth (7, -4), the exterior with the most keys, 138, among 4,287
exterior and 313 interior XCRI cells: C0), 0000E059 (exterior), 0003B6ED and 00084A59 (interiors).

## 2. The hide rule (H1, H2, H5, Read)

A placed reference gets no 3D of its own exactly when its cell's ExtraCombinedRefs (built from the cell's XCRI) lists
its FormID, unless the reference is an actor or its base is an inventory item. There is no enable-parent, scale or XPRI
test.

- **IsCombinedObjectRef** (0x1403B34B0..0x1403B3575; S 0x1404C9520, shape ratio 0.952): returns 0 when the byte
  bUseCombinedObjects+8 (0x1436E9C00) is 0. Else it takes extra 0xC5 from cell+0x48, computes BSCRC32 of the FormID at
  ref+0x14, probes CombinedRefIDMap and returns 1 only on a key match.
- **CheckRefWants3D** (0x1403B5980..0x1403B5AE0; the cell in rcx, the reference in rdx; S 0x1404CBB20, shape ratio
  0.970): a null reference, flag 0x800 or flag 0x20 gives 0 (before the combined test). Form type 0x41 (ACHR) takes the
  actor path, which never calls IsCombinedObjectRef. Otherwise ContainerCanHoldForm(base at ref+0xE0): true (an item)
  skips the combined test; false in a non-null cell gives 0 when IsCombinedObjectRef is 1. Under pPlayer+0xE00 bit 4,
  items and references with instance data, a linked ref or a teleport get no 3D either (K10).
- **The item types.** ContainerCanHoldType (jump table 0x14014F1E0) is 1 only for form types 0x1A, 0x1D, 0x1E, 0x21,
  0x22, 0x23, 0x2B, 0x2C, 0x2F, 0x30, 0x32, 0x36, 0x38 and 0x8F. The PDB's ENUM_FORM_ID (Designer-Read) names them
  SCRL, ARMO, BOOK, INGR, LIGH, MISC, WEAP, AMMO, KEYM, ALCH, NOTE, SLGM, LVLI and COBJ (36 is STAT, 37 SCOL, 51 PROJ,
  65 ACHR). The Steam exe's copies are Inferred equal.
- **LIGH and PROJ (Reviewer-Read, not independently verified).** ContainerCanHoldForm (0x14014F290, S 0x14030E570):
  null gives 0; a non-null result of vfunc +0x190 recurses on that result's +0xE0; a LIGH gives bit 1 of the dword at
  +0x154; a PROJ gives bit 6 of the dword at +0xC0; every other type gives ContainerCanHoldType. The generated schema
  names those bits LIGH DATA "Can be Carried" and PROJ DNAM "Can Be Picked Up"; that the engine fields are those record
  flags is Inferred. 0 retail XCRI references have a LIGH or PROJ base.
- **The setting.** `.data` 0x1436E9BF8 = {vtable, 1, "bUseCombinedObjects:General"} and 0x1436E9C10 = {.., 1,
  "bAllowPluginPreCalcDataWipe:General"}, the same in S. bUseCombinedObjects has the compiled default 1 in both exes
  and 12 readers of +8 in A (K3). No shipped INI or My Games INI sets either setting (Measured).
- **Census (H2's control).** "Hide every XCRI reference" differs from the read test on 0 references: 1,875 in 0000E095,
  3,621 in 00084A59, 0 of 959,238 over Fallout4.esm.
- **Partial (H3).** Of the 14 CheckRefWants3D call sites, UpdateReference3D+0x107 skips the 3D load when the gate returns
  0 (Read); whether a run-time enable reaches it is Open.
- **The wipe (H8, partial).** ClearPreCalcedData re-adds the combined references only when bAllowPluginPreCalcDataWipe
  is set; a null record form also triggers it (K4); its final store `mov dword [cell+0xEC], 0` zeroes both VISI (+0xEC)
  and the PCMB date (+0xEE) (K11). The load pass that calls it is Open.

## 3. XCRI (H7, Read and Measured)

ExtraDataList::Load (0x14008302F..0x1400831FE; S 0x140276DBC `cmp si, 0x72`): u32 m, u32 n, then m u32 mesh keys, then
n DWORDS (not n pairs). r15 indexes the dwords from u32[2 + m] while r15 < n; each step reads a reference
(dw[r15++]) and then a mesh key (dw[r15++]) when the word at TESFile+0x2B0 is at least 0x72, else key 0. It is taken
when the wipe setting is set, else only from a master.

- **Layout (K1).** 4,600 of 4,600 retail XCRI subrecords tile as 8 + 4m + 4n; the pairs layout 8 + 4m + 8n fits 0.
- **The version word (Inferred).** Whether the word H7 tests is the current record's form version or the file's is not
  stated by the verdict. BMT takes the CELL record header's form version. Retail cannot discriminate: every XCRI record
  of Fallout4.esm and the DLC plugins is form version 131.
- **FormIDs.** The references are stored file-local, like the cell's own REFR FormIDs: DLCCoast.esm's 211,198 pairs
  carry file index 01 on 189,264 and 00 on 21,934 (Measured, D13). How the engine maps them into load-order space is not
  read (Inferred to be the cell's own mapping).
- **Mesh keys** carry flag bits 31 and 30 as stored; the NIF name keeps them (section 6).

Census of Fallout4.esm (D5, D24, Measured): 4,600 XCRI cells, 120,319 keys, 959,238 pairs; no cell has an empty key or
pair list; no reference repeats inside one cell's pairs and none is listed by two cells.
- 120,294 listed keys have their `_OC.NIF` in Fallout4 - MeshesExtra.ba2. The other 25 are exactly the 25 keys no pair
  names; one of them (cell 0000D886, key 32B39DA3) has a NIF in a DLC archive root.
- 294 pairs in 187 cells name a key their cell's list lacks: 221 distinct (cell, key), 41 pairs with key 0. No archive of
  the install holds a NIF of any of those names. Of the 292 references found, 245 have no instance of their cell's art
  at their position and 47 share their position with another listed reference (control: 63,596 of 65,411, 97.2%, of
  the same cells' references whose key IS listed have one; D25, a position test, no triangle compared).
- 177 listed references live in world persistent cells (167 in 00018AA2, 6 in 000ADF78, 4 in 00000FEF; K2); on all
  177 the listing cell's grid is floor(position / 4096) (D4). AssignPersistentRefsToCell (0x140495AF0, Designer-Read)
  adds a world persistent reference to its grid cell's list; which cell the callers then pass to CheckRefWants3D is not
  traced. One listed reference record is missing.
- The 93 `_OC.NIF` of MeshesExtra that no listed key names belong to no cell with XCRI.

The DLC plugins (D13, D26; each has the one master Fallout4.esm; DLCworkshop02 has no XCRI and no `_OC.NIF`):

| plugin | XCRI cells (own / override) | keys | pairs | key NIF in own archive / MeshesExtra only / nowhere | references naming a key without NIF | pairs with an unlisted key |
|---|---|---|---|---|---|---|
| DLCRobot.esm | 116 (4 / 112) | 5,756 | 65,761 | 2,554 / 3,202 / 0 | 0 | 11 |
| DLCworkshop01.esm | 3 (3 / 0) | 27 | 72 | 27 / 0 / 0 | 0 | 0 |
| DLCCoast.esm | 1,499 (1,219 / 280) | 32,162 | 211,198 | 28,983 / 3,171 / 8 | 2 | 115 |
| DLCworkshop03.esm | 73 (1 / 72) | 3,414 | 24,881 | 1,575 / 1,839 / 0 | 0 | 3 |
| DLCNukaWorld.esm | 1,172 (1,021 / 151) | 25,585 | 183,838 | 23,043 / 2,015 / 527 | 2,435 | 55 |

**Cells whose keys have no art in the game's own data.** The keys without a NIF anywhere sit in whole cells: 16 cells of
Fallout4.esm (38 references), 6 of DLCCoast.esm (13: the exterior cells 010201D9 and 010201DB, one key and one reference
each, and four master cells whose six keys no pair names) and 9 of DLCNukaWorld.esm (2,435: the interiors
DLC04WWMineCart01OLD 01052898 and DLC04WWMineCart01OLDDUPLICATE000 01052910, 260 keys and 1,214 references each, and
seven exterior cells of world 0100290F with one key and one reference each), each plugin read alone. In the official
Load Order with every archive (Measured) the set is 18 cells, 16 exterior and the two interiors, listing 2,452
references under 538 keys; none of the 18 has an `_OC.NIF` or a `_Physics.NIF` in any archive. 23 of the 2,452 exist
as records, and 22 of them sit in the cell that lists them, in 14 exterior cells. The 23rd, DLCNukaWorld.esm REFR
01007DCD (a DamConcrete01, base Fallout4.esm 0004AC77), is the only pair of cell 0100307C, grid (3, 18), but sits in
cell 0100303E, grid (4, 15), which lists it too and whose 18 merged models all exist in DLCNukaWorld - Main.ba2, so a
merged model draws it there and nothing of it is lost. The other 2,429 name no record: 2,428 in the two OLD mine-cart
interiors and one in 01002FB9. So 2,430 listed references have no placement in the cell that lists them. What the
engine does when a listed key's NIF is missing is read in section 11.4: no request handle, no marker and no log; a cell
with no handle at all is cancelled. H1 hides the references without looking at the art.

## 4. The precombined NIF (F1, F2, F3, N1, Read and Measured)

Every `_OC.NIF` is BS 130. Every shape is a BSTriShape or BSMeshLODTriShape with Data Size 0 that carries exactly one
BSPackedCombinedSharedGeomDataExtra in its extra data list; it sits at depth 2 under two identity NiNodes, with identity
rotation and scale 1 on 721,444 of 721,444 shapes (its translation is exactly zero on 3); no shape has the hidden flag,
a skin or a name (D1, D3). The five DLC archives: 56,182 `_OC.NIF`, 347,267 shapes, the same layout (RM1,
Reviewer-Measured).

**BSPackedCombinedSharedGeomDataExtra** (LoadBinary 0x142845AC0 = S 0x1421EB790, vtable slot 27), in this order:
1. NiExtraData.
2. u64 vertex desc, u32 total vertices, u32 total primitives.
3. From BS 0x80: two u32 (fExtraLeafAnimDatas by the PDB name; nif.xml's Unknown Flags 1 and 2; meaning Open).
4. u32 N, then N (u32 file hash, u32 offset): one per object.
5. Per object: u32 vertices, a u32 read and never used (nif.xml's LOD Levels), three (u32 primitives, u32 index
   offset), u32 M, then M instances of [BS >= 0x7B: f32 LookupScale] NiTransform [BS >= 0x7E: NiBound], then a u64
   vertex desc.

LOD offsets are in u16 index units. Each object's desc, vertex count and sum of primitives go to
BSStaticTriShapeDB::Demand. Every block is consumed to its exact size (1,029 of 1,029 in 0000E095 and 1,356 of 1,356 in
00084A59), and every object's desc, vertex count and 3 x the sum of its primitives equal its `.csg` record (2,034 of
2,034 and 3,100 of 3,100). Over all 120,387 base NIFs (D1, D10): 366,160 BSTriShape and 355,284 BSMeshLODTriShape; Num
Vertices = the extra's total = the sum of verts x M and Num Triangles = the sum of prims x M on all 721,444; the
largest total is 65,533 vertices; every shape's objects share one desc and the shape desc adds Full_Precision 0x400
(0x41B over 0x1B on 398,047 shapes, 0x43B over 0x3B on 323,397); a BSMeshLODTriShape's three stored LOD sizes equal
the instance-weighted sums on 355,284 of 355,284 (without M: 255,949, and 0 of the 99,335 shapes in which some object
has M > 1); no plain BSTriShape has an object with prims[0] = 0. 169,989 objects are LOD2-only. They are the finest
step: Fallout4.exe draws them only at level 3, the nearest (FO4-PRECOMBINE2, Read, section 11.2).

**Placement (F2).** NiMatrix3::LoadBinary (0x141B92AF0) stores file float f[r + 3c] at memory [r][c]. TransformPoint
(0x141B8F870) computes out_c = sum over r of m[r][c] p_r, multiplies by the scale and adds the translation, in float32
SSE. So an instance vertex is

    w = s (F p) + t,   F row c = f[3c .. 3c + 2]

with F the nine file floats. The vertex lambda (0x142846A50) rotates normal, tangent and bitangent by F with no scale.
**The matrix sentence:** F's nine file floats are column-vector rows (as a System.Numerics row-vector matrix,
M[r][c] = f[3c + r], as a NiAVObject rotation reads); Fallout 76's BSDistantObjectInstancedNode Matrix44 file order is
already row-vector rows (M[r][c] = m[4r + c]). The two file orders are transposes of each other as row-vector matrices:
never share the readers, and never "fix" one to match the other.

**The stored shape translation (F3).** BuildTriShapeData subtracts the merged local bound center from every float3
position (0x142843E30..0x142843E73) and writes the center into the shape's local translation (+0x60/+0x64/+0x68; the
radius to +0x12C). So the stored shape translation never places a vertex: adding it matches 0 vertices.

**Triangle order.** BuildTriShapeData (0x142843CF8..0x142843DF7, Reviewer-Read) wraps a walk of a hash map in a counter
k = 0..2, so the index segments are LOD-major; inside a segment the objects come in the map's slot order. The segment
boundaries are Measured (D1, D10).

**Instances store no reference ID** (E4, Read): an instance is LookupScale, NiTransform and NiBound only.

**The attach (A1, partial).** The parent selection and its fallbacks are Read: most interior keys name no form, and
AttachCombinedObjectArt then falls back to CombinedObjectNode, or to no parent and the always-render path (K5). The
art sits at world coordinates in four cells (Measured). What child 9 is, the clone node transforms and the bit-31
consumer are Open.

**The verifier's agreement, both directions (E2, the confirmed part).** Precombined LOD0 triangles matched by the listed
references' own placed meshes (an order-invariant key): 321,623 of 321,798 (0000E095; the residual 175 triangles of
one NIF all lie within 1e-2, float rounding at |coordinate| 33,178 to 33,570, K6), 326,902 of 326,902 (0000E059),
2,134,445 of 2,134,445 (0003B6ED) and 680,900 of 680,900 (00084A59). The other way, the listed references' LOD0
triangles covered are the same counts of 322,230 / 327,046 / 2,135,453 / 681,092: 607 / 144 / 1,008 / 192 LOD0
triangles of listed references (0.19% / 0.04% / 0.05% / 0.03%) have no precombined counterpart. That the game hides
them too is Inferred. The LOD0 counts of the first three cells are the game's level 1 (321,798 / 326,902 / 2,134,445,
section 11.3).

**What changes in a cell (E3, the confirmed part).** References with geometry fall from 1,777 to 57 (0000E095), 1,877
to 106 (0000E059), 3,663 to 538 (0003B6ED) and 3,460 to 298 (00084A59). Shape-count percentages depend on the counting
rule (K7). 0000E095 has 487 instances with prims[0] = 0 (K8).

## 5. Geometry.csg and the .cdx index (F4, F5, Read and Measured)

**`<name> - Geometry.csg`** (RegisterID 0x141C83960 accepts 'bpsg' with an 8-byte header or 'bcsg' with a 12-byte one;
none ships 'bpsg'):
- 'bcsg', u32 record count R, u32 page count P;
- a page table of P (u32 zlib size, u32 file offset);
- R raw 20-byte index entries: u32 logical offset, u64 vertex desc, u32 vertex count, u32 index count;
- then the zlib pages, each inflating to 65,536 bytes, the last to the remainder.

A record at its logical offset in the INFLATED stream is its vertices (stride (desc & 0xF) x 4) and then u16 indices.
Demand finds a record by an exact-offset binary search. An object's (file hash, offset) is (BSCRC32 of the lowercased
"<name> - geometry", the logical offset): Demand forms FileID(file = obj+4, ext = the global 0x145C0C3FC, dir =
obj+0); that the global holds ExtC is Inferred from F5's type table. Near misses: the raw file offset matches 0 objects
in all four cells; the zlib CRC-32 of "fallout4 - geometry" gives 0x07F95308, not the stored 0xDDF19A67.

The hash is BMT's committed `Ba2PathHash.Compute`: CRC-32 with the reflected polynomial 0xEDB88320, initial 0, no final
complement, over the ASCII-lowercased text. It gives the stored hash of all six stems (D12): Fallout4 0xDDF19A67,
DLCCoast 0x2088054D, DLCNukaWorld 0xE81B308E, DLCRobot 0x3A1B90B8, DLCworkshop01 0x8E566007, DLCworkshop03 0x626DFE98.

Fallout4 - Geometry.csg: 32,370 records; 6,841 pages tiling 702,140 to EOF (240,043,177 bytes); logical stream
448,313,134 bytes; the last page inflates to 46,894; every index count is a multiple of 3. All six files tile their
pages to EOF, list their records sorted and contiguous and end at the logical length (D2). The largest record is
1,430,156 bytes with 57,826 vertices. One Boston cell (0000E095) uses 1,061 records (7,867,552 B) on 435 distinct pages
(28,508,160 B inflated, 15,221,665 B compressed) spread over 3,987 pages: a cell's objects do not cluster in offset
order (D17).

**`<name>.cdx`** is the preload manifest, not the lookup: 'bcdx', u32 count n, then n sorted (u64 High, u64 Low) pairs,
8 + 16n = the file size. Fallout4.cdx has 1,460,027 entries: per type 633,536 / 177,502 / 1,758 / 329,067 / 193,193
(types 0 to 4), 120,387 (type 6), 4,519 (type 7) and 65 (type 8). TypeToExt (0x1403721B0): 0 ExtC, 1 BGSM, 2 BGEM, 3 and
4 textures, 5 NIF, 6 none, 7 VisID (the names are Read, K9).
- Exterior key: ((((world << 12) | (x & 0xFFF)) << 12) | (y & 0xFFF)) << 8 | type. Interior key: (cell << 32) | 0x80 |
  type. Low = (dir << 32) | file.
- Ten random entries each land on a valid `.csg` record. ExteriorKey(0x3C, 7, -4) = 0x0000003C007FFC00 holds 2,016
  entries with type-6 directory 0000E095; the swapped key ExteriorKey(0x3C, -4, 7) holds 283 entries with type-6
  directory 0000DF1E; InteriorKey(0x0000E095) holds 0 (D30).
- A cell's type-6 entries are its key list on the two cells checked.

## 6. Names and DLC folders (N1, R7, D14, D20, D26)

`"%s\%08X_%08X_OC.NIF"` sits at 0x142C826D8 and `"%s\%08X_Physics.NIF"` at 0x142C826F0 (Read). MeshesExtra holds
120,387 `_OC.NIF` and 4,484 `_Physics.NIF`.

The name of a key's NIF is `PreCombined\{id:X8}_{key:X8}_OC.NIF` when the cell's defining plugin is Fallout4.esm, else
`PreCombined\{plugin file name}\{id:X8}_{key:X8}_OC.NIF`, with id = the cell FormID & 0x00FFFFFF and the key with its
flag bits. The defining plugin is the plugin the cell FormID's file index names in the file that holds the CELL record:
`masters[h]` when h is below the master count, else that file itself. "The plugin folder only for a nonzero file index,
the FormID printed without it" is Inferred from the names, and Measured:
- DLCCoast - Main.ba2: the rule names 28,983 of its 28,983 `_oc.nif` (27,444 in the plugin folder, 1,539 in the root).
  Near misses: the plugin folder for every cell names 27,444; the root folder for every cell 1,539; the file index kept
  inside the plugin folder 0. 3,171 keys of master cells have their NIF only in the base archive, 6 nowhere (D14).
- Every DLC archive: the rule produces 56,182 of the 56,182 `_oc.nif` names from each plugin's own XCRI, the 2,996
  root-folder names among them (D26). So "the DLC's CELL override names the root file" is Measured for all five.
- Every sampled DLC object hash is the hash of that DLC's own "<plugin> - geometry" stem (D7).
- An ESL plugin's folder and FormID formatting are Open.

**Shared root names (D20).** The DLC archives ship 2,996 root-folder `_OC.NIF` names for 190 Fallout4.esm cells; 1,681
of them (92 cells: 43 DLCNukaWorld, 30 DLCCoast, 12 DLCRobot, 7 DLCworkshop03) are also in Fallout4 - MeshesExtra.ba2.
All 1,681 differ in bytes; 1,384 place the same objects; 297 do not (3,274 instances only in the DLC copy, 1,685 only in
the base copy). No name is in two DLC archives. Which archive the engine prefers for a shared root name is not read.

## 7. What BMT implements

**The rule (R1 to R10).** In the world view (Explore > Maps 3D and the renderer profiler, which host the same control;
the windowless `render world` capture bakes through the same cache since `f97edbbcd`, see the end of section 7),
a Fallout 4 cell with XCRI bakes as follows. Floats are float32 throughout with the per-component sum order ((F[c,0] p0
+ F[c,1] p1) + F[c,2] p2) and no fused multiply-add (the engine's SSE order is not traced). The executable is never
transliterated.

- **R5, the parse.** `CombinedReferenceIndex.TryParse` (length exactly 8 + 4m + 4n, little-endian only; from the CELL
  header's form version 0x72 n must be even and the dwords are pairs, below it n references with key 0). A refusal is
  logged once per file and leaves the cell without combined references. `CellRecord` gains `CombinedMeshKeys`,
  `CombinedReferenceFormIds`, `CombinedReferenceMeshKeys` and `CombinedObjectDefiningPlugin` (the R7 plugin, captured at
  parse, so a rebased or merged cell keeps it; set only when the XCRI parsed). **`CombinedReferenceFormIds` is the one
  FormID property** registered in `EsmFormIdPropertyRegistry`: a Load Order rebase maps each element as it maps the
  cell's REFR FormIDs; the two key arrays are never remapped. `RecordCollection.MergeCellPair` keeps the winning record's
  four values.
- **R6, the engine's test** (`Fallout4CombinedObjectPolicy.IsHiddenByCombinedArt`): the game is Fallout 4,
  `UseCombinedObjects` is true (default true, the engine's bUseCombinedObjects; Settings > Performance > Merged models
  since `25271ec10`, off under the Quality preset since `8ceb7e939`), the cell's `CombinedReferenceFormIds` holds the
  placement's FormID, the placement is not an actor, and its base is not in the item-base set: every base record of
  signature SCRL, ARMO, BOOK, INGR, MISC, WEAP, AMMO, KEYM, ALCH, NOTE, SLGM, LVLI or COBJ (read from `GenericRecords`:
  a Fallout 4 load keeps no typed item lists), plus a LIGH whose DATA flags carry bit 1 (Reviewer-Read). PROJ is not
  modeled. Flags 0x800 and 0x20 stay as BMT applies them; no XCRI reference carries either.
- **R6b, the art gate: the engine's rule with two BMT guards.** The engine's gate never looks at the art: a listed key
  whose `_OC.NIF` is absent gets no request and draws nothing, and the references its cell lists stay hidden (H1; X1 to
  X5 of section 11.4, Read in A, the requests, the gate and the attach also in S, by an investigator and an independent
  verifier; read from the program, not observed in the running game, O-20). BMT applies it since `69df4ce08`, the
  owner's choice of November 12 (until then a listed key that did not resolve kept its references drawing one by one,
  and so did every listed reference of a cell with no drawn key), and keeps a reference only where its art may be in a
  source BMT did not mount or could not read (`Fallout4CombinedObjectPolicy.BeginCell`, `CombinedCellBake.Hides`):
  1. Guard 1 (BMT). With no art source published to the bake, or no `* - Geometry.csg` beside the mounted mesh sources,
     no reference is hidden and nothing is added: the per-reference bake. Logged once per art source with the cause.
  2. A key of the cell's key list is DRAWN when its R7 path resolves to one entry of the mounted mesh sources
     (`CombinedArtSource.HasModel`, a `MeshArchiveSet.ContainsRecent` probe, the `Recent` freshness of one 250 ms epoch;
     no bytes are read). Each distinct key is probed once.
  3. Guard 2 (BMT). A key that is not drawn is asked `CombinedArtSource.IsInUnmountedSource`, which answers
     `MeshArchiveSet.IsUnselectableRecent` or `MeshArchiveSet.ExistsOutsideMounts` for the same path. It answers true,
     and the key is KEPT (not known to be absent), when:
     - the mounted sources select no single entry for the path: two entries of it in one mount (`Ambiguous`), or a
       mount whose check or read failed, so whether it holds the path is not known (`Unavailable`; such a set keeps
       every key that misses); the game's index lookup may find such an entry (X5);
     - an archive beside the mounts holds it. Once per archive set, at its first miss (`BuildUnmountedIndex`), every
       top-level `.ba2` and `.bsa` file of the mounts' directories (`MeshArchiveSet.MountDirectories`, the directories
       `CombinedArtSource.GeometryDirectories` searches for `.csg` files) that is not mounted is found by a direct
       enumeration as well as by `BsaDiscovery.DiscoverInDirectory`, whose own tolerance omits an archive with a
       corrupt header or an unreadable name table. A BA2's header and full name table are streamed (`ReadBa2MeshNames`;
       a texture archive, or one with no entry, holds no merged model), a BSA is opened through the shared archive
       registry, and an archive with `meshes\` names joins a names-only index (`DataFolderIndex.FromArchivePaths`);
     - that snapshot is incomplete: a directory that cannot be enumerated, an archive whose header, name table or
       metadata cannot be read, a general BA2 without a complete named record table or with an unnamed entry, a BSA
       file or folder without a name, or an indexable `meshes\` name read from an archive that the tolerant index then
       lacks (it can refuse an archive or a truncated entry). Then every key that misses is kept. A readable archive
       with no `meshes\` name (sounds, voices, interface) does not block absence;
     - a loose file holds it in a mount directory that no loose-directory mount covers, checked live on every call
       (`LooseFileExistsStrict`): on Windows by the file's attributes; elsewhere (the Linux CLI) by a walk of the
       path's segments compared case-insensitively, where two matches of one segment are case-ambiguous and count as
       present. A file or directory not found is absence; an access, I/O, security or invalid-path failure keeps the
       key.
     A key is KNOWN ABSENT only when every answer above is no. An archive outside the mounts' directories is never
     seen: a key whose model sits only there counts as absent. In a cell with a drawn key a reference whose pair names a
     kept key keeps its own 3D; a cell with no drawn key and a kept key bakes per reference entirely, its absent keys'
     references too. The first kept key of an art source is logged at Warn with its path. With every archive of the
     Data folder mounted (the default discovery) no key is in an unmounted source (0 in the official Load Order,
     Measured); that no mounted entry is ambiguous or unavailable there is Inferred (a BA2 name table holds each path
     once).
  4. Otherwise a reference that passes R6 is hidden, whether its pair's key is drawn, listed and known absent, or not in
     the list (H1; X2, X4). A cell with no drawn key and no kept key still returns a bake: its listed references hide
     and nothing is added. The first absent key of an art source in a cell that returns a bake is logged at Info with
     its path.
  5. One renderable per drawn key; an absent key draws nothing, and a cell with no drawn key adds none.
  With `UseCombinedObjects` false (Merged models off, or the Quality preset) no bake is begun and every listed reference
  draws from its own model, as before `69df4ce08`. Counters (per cell bake, `CombinedArtCounters`): cells without art
  source, cells without a drawn key (hidden), cells kept for unmounted art, keys without model, keys in an unmounted
  source, references kept per reference (a kept key in a cell that draws a key), references hidden without art (an
  unlisted or absent key). Default-suite cases include (`CombinedArtSourceTests`): a truncated sibling archive, a BSA
  without folder names, an unavailable mount directory, a readable sound-only sibling (absence holds), engine casing
  for loose paths, an ambiguous mounted entry and a failed mount check.
- **R7, the mesh path** (`PrecombinedMeshPath`), section 6, without the `meshes\` prefix (as a MODL names a model).
- **R8, the renderables and the mesh origin.** For each drawn key, in stored order, one `RenderableReference`: bounds the
  union box of the bound spheres of the hidden references whose pair names the key (a drawn key with no such reference
  takes the union over all the cell's hidden references; failing that, the no-bounds fallback sphere); origin the box
  center rounded per component to an integer; `BoundsRadius` half the box diagonal + 1; `WorldMatrix` the translation
  by the origin; `ModelPath` the R7 path; `MeshId` of path + "#combined-art"; `IsCombinedArt` true; FormId and
  BaseFormId 0; Category Static. The decode stores every vertex minus the origin, so the drawn vertex is the instance's
  world vertex: the engine's own split (F3) with BMT's center. Why: once a mesh is resident the renderer culls a
  reference about `WorldMatrix.Translation` with the radius of the mesh's farthest vertex from its local origin, so a
  mesh stored at world coordinates under an identity matrix would get a sphere about the world origin. The bake sphere
  contains every stored instance bound: 3,235 of 3,235 in 0000E095 and 7,226 of 7,226 in 00084A59 (D16).
- **R9, the shape decode** (`PrecombinedModelGeometry`, `PrecombinedShapeBuilder`, `PackedCombinedGeometryExtra`). A
  shape takes the precombined path when the NIF is BS 130, its Data Size is 0, its extra data list names a
  BSPackedCombinedSharedGeomDataExtra and the world view supplied a geometry object (`NifSceneGraphBlockReader
  .IsPackedCombinedShape`, the one predicate the extractor and the walker both ask). Then:
  - **The strict-decoder view.** The shape and its extra are decoded by BMT's strict nif.xml decoder
    (`NifBlockDecoder`, which the Fallout 76 instanced node also uses); both must consume exactly their block, the shape
    must list exactly one extra, and every Matrix33 is taken as its nine floats in FIELD order, never by nif.xml's
    element names. No byte-level parser.
  - A shape whose own rotation is not exactly identity or whose scale is not exactly 1 is refused and counted (0 of
    721,444 retail shapes). Its translation is ignored (F3).
  - The sums must agree (D1, D10): the sum of verts x M = total vertices = Num Vertices <= 65,535; the sum of prims x
    M = total primitives = Num Triangles; a BSMeshLODTriShape's stored LOD sizes = the instance-weighted sums; each
    record has the object's desc, vertex count and 3 x its primitives; every index offset range lies inside the
    record; the shape desc equals the object's once Full_Precision is ignored. Else the shape is refused and counted:
    no partial geometry.
  - Vertices: each record is decoded once with the RECORD's own desc by the vertex decoder the inline BSTriShape path
    uses (`BsVertexDataDecoder`, moved out of the inline path unchanged); then w = s (F p) + t per instance, normals,
    tangents and bitangents rotated by F without the scale, UVs and colors copied; then the parents' world (identity on
    every retail shape) and the origin subtraction.
  - Triangles LOD-major: for k in 0..2, for each object in stored order, for each instance (every instance and every
    segment since `753d372bd`). BMT concatenates the objects in stored order, not the engine's hash-map slot order; the
    drawn set is the same. The submesh takes its triangle count and segment sizes from the builder, never from the
    header or the block tail. Level L is the first 3 x (sizes[0] + ... + sizes[L - 1]) indices of this list
    (GetStartIndex, GetNumPrimitivesAtLodMode, Read, section 11.1). BMT draws level 3, all of it.
  - The walker (`NifSceneGraphWalker.ClassifyBlocks`) takes a precombined shape's shader and alpha refs from its header,
    so the walls carry their materials. The packed extra in the predicate keeps that read off the 335 other BS 130
    BSTriShape blocks that declare vertices with Data Size 0 (D29: none lists that extra).
- **R9b and the per-object copy rule: retired (FO4-PRECOMBINE2, `753d372bd`).** Both stood in for O-1. The read
  (section 11) shows the sizes are cumulative steps and the game draws every segment of every instance at level 3, so
  the far-only objects (93,024 / 153,691 / 1,414,560 / 397,820 triangles in 0000E095 / 0000E059 / 0003B6ED / 00084A59)
  are the nearest detail, and no copy rule exists. BMT draws 579,105 / 666,203 / 3,920,059 / 1,551,491 triangles in
  those cells, the stored totals (before: 498,884 / 535,666 / 2,724,721 / 1,291,752). The same change removed the
  per-reference box-copy rule (`NifSubmeshExtractor.SelectLodSegments`) and the sibling far rule (section 11.6), so a
  precombined submesh and a single model's shape alike draw every stored step; no far flag remains. The retired tables
  (D22, D27, D28) are in git history before `753d372bd`.
- **The geometry set** (`CombinedSharedGeometrySet`, `CombinedSharedGeometryFile`). The top-level `* - Geometry.csg`
  files of the directory of every archive mount and every loose-directory mount, in mount order
  (`CombinedArtSource.GeometryDirectories`), keyed by `Ba2PathHash` of the file stem; the same stem in a later directory
  is shadowed (the first wins, as the first mount wins a mesh path), and two different stems with one hash are both
  refused. Files open lazily; the index and page table are resident; pages inflate through ZLibStream to exactly 65,536
  bytes (the last to its measured length) with the Adler-32 trailer checked; 256 inflated pages are cached per file
  (one Boston cell needs 475 inflations with 256 pages, 830 with 64, D17). A missing file or record is a counted miss,
  never another file's record. Refusals name the file, the field and the offset.
- **The `.cdx` reader** (`CombinedCellGeometryIndex`) is on no draw path; it serves the consistency pins and a later
  previs lane.
- **The bake and its rebake** (`WorldRenderCache`). The art source is read once per bake. Hidden references are
  skipped after their bounds are taken for R8, and their bounds centers are kept with the cell's list so the interior
  camera framing (`CollectFramingCenters`) reads the same centers as the per-reference bake without counting or probing
  anything. The art source is published by the mesh cache (`ReferenceMeshCache12.CombinedArt`) before the first bake,
  by the 3D view and by the windowless capture alike;
  a change of it (an asset refresh, a disposal) removes the baked lists, hidden centers and spatial indexes of the cells
  with XCRI under a generation check, resets the counters, and those cells bake again on their next use. Cells without
  XCRI and every other game take today's path.
- **No disk persistence.** A precombined decode is never written to the decoded-mesh disk cache (its geometry is unique
  to one cell and key and its inputs are `.csg` pages), so the merged path never needs a decoder version bump of its
  own. It enters the
  in-memory decoded LRU like any mesh; one evicted from the GPU and that LRU inflates its pages again.
- **No visual collision soup.** `WalkCollisionFallbackPolicy` refuses the visual-mesh fallback for a path under
  `precombined\` (after an optional `meshes\`): an `_OC.NIF` carries only bhkNPCollisionObject collision, which BMT does
  not decode, and its soup (about 13 MB for one dense cell) would push the hidden references' own entries out of the
  128 MB collision LRU. The walk, the collision overlay and picking still use the hidden references' own records.
- **What the references keep.** The hidden references keep their records, so picking (by OBND), the Inspection and walk
  collision still see them.

Bucket B (`RUN_BUCKET_B=1`): `PrecombinedRetailTests` (the six `.csg` files, Fallout4.cdx, four cells decoded to their
stored totals with their level 1 and level 2 counts and the old rules as near misses, the MeshesExtra and DLC layout
censuses), `Fallout4CombinedObjectRetailTests` (Fallout4.esm's hide set pair by pair, the 177 persistent references,
the bake bounds; since `69df4ce08` also with Fallout4 - Meshes.ba2 as the only mesh archive),
`Fallout4CombinedObjectDlcRetailTests` (DLCCoast.esm's XCRI and names; since `69df4ce08` also DLCCoast - Main.ba2 alone
and DLCNukaWorld.esm's nine cells with no merged model), `BsVertexDataDecoderRetailTests`
(the moved vertex loop against a copy of HEAD's, on retail Fallout 4 and Skyrim SE meshes; since `753d372bd` it no
longer pins the copy rule: its oracle compares the whole stored list) and `MeshLodRetailTests` (six Fallout 4 models
drawn at level 3 with the old rules as near misses, and the census of Fallout4 - Meshes.ba2: 13,921,108 triangles in
12,587 BSMeshLODTriShape blocks of 6,189 models). Not yet checked in the GUI.

**The windowless capture.** `render world` admits an original PC Fallout 4 full master without dependencies; explicit Fallout 4 load orders remain unsupported. The capture shares combined geometry, item-base classification and source publication with the viewer. A null actor catalog omits unsupported Fallout 4 actors while retaining placed geometry. Selected physical cells retain XCRI ownership, including listed references positioned across a cell boundary; when the owner cell is outside the selected region, the individual reference remains visible without importing the owner's complete combined mesh. `WorldReferenceCombinedCaptureCellsTests` covers those distinctions.

The source is published before the first placement bake and detached before disposal. `--detail quality` turns combined geometry off (the Quality preset, `8ceb7e939`). Capacity starts at 2048 and the existing planner may resize it to the selected mesh-key count. DLC combined models resolve only when the selected mesh plan includes their archives; the default folder discovery can therefore exhibit SA-13, while an explicit base-only archive selection does not imply the same result.

The source-read list currently excludes paged CSG geometry; geometry discovery scans the directories of selected mounts, including sibling geometry files. This is an open receipt-coverage gap, also reported by the command. Draw counts count each combined model once, not each original reference. An existing model with no accepted submeshes is currently included in missing-model diagnostics. The capture remains orthographic and has no sky draw; this integration does not establish full GUI parity.

Concurrent source replacement rejects obsolete placement lists and spatial indexes. An already-running old bake can still increment the shared diagnostic counters after reset; generation-scoped counters/log flags remain open. Current source publication callers are on the UI thread.

## 8. Stated approximations and Open items

Stated approximations:
- **SA-1, retired (`753d372bd`).** BMT draws level 3 everywhere, the game's nearest step, in merged and single models.
  Outdoors on Ultra the game draws the same at any practical distance for every model it does not treat as a tree (no
  preset sets the tree pair, 2844 / 2048; which models are tree class is Open); elsewhere it steps down past d2 x s and
  d1 x s (L2, section 11.2). The game's steps are a Performance choice once built. Coplanar cases the game also draws
  at level 3 are not captured in the game: the exact-duplicate triangles the copy rules dropped (161 in 0000E095's
  merged models, all LOD2; 1,073 per reference in Fallout4 - Meshes.ba2), MetalIntCeilingA1x1Mid01's two panels and
  workshop_Res01ModernRubble02B's floor slab over its _Foundation. Whether the game's depth test shows them as a doubled
  or flickering surface is Open (a capture in 0000E095 is owed). Every far-only merged instance at its near twin's
  transform is drawn too (150,317 in MeshesExtra; 79,588 / 128,901 / 1,191,930 triangles in 0000E095 / 0000E059 /
  0003B6ED, of which the `mixed` class is 76,844 / 123,856 / 1,170,260): complementary detail of the same model, not a
  copy, drawn by the game at level 3 (Read).
- **SA-2, the attach.** Every `_OC.NIF` is drawn as world geometry: no room, portal or multibound parent, no child node
  9, no always-render distinction, no bit-31 occluder handling.
- **SA-3, the plugin wipe.** The winning CELL's XCRI is used as stored. A plugin that moves a listed reference shows the
  art at the old place and hides the moved reference.
- **SA-4, picking.** A precombined triangle is not pickable; a click finds the source reference by its OBND.
- **SA-5, collision.** Hidden references keep their own mesh collision for the walk. What the engine collides with in a
  precombined cell is not read: the `_OC.NIF` files carry bhkNPCollisionObject and bhkPhysicsSystem blocks (191 and 119
  in the 138 NIFs of 0000E095), and that the `_Physics.NIF` is the cell's collision is Inferred. BMT decodes neither.
- **SA-6, viewer toggles.** A per-reference enable override, a category toggle or the marker toggle does not split
  merged geometry; the renderables follow the Static category. A listed marker stays hidden with markers shown.
- **SA-7, not applied.** LookupScale, the two BS 0x80 values and previs (.uvd, XPRI).
- **SA-8, floats.** The per-component float32 order is BMT's; BMT's mesh origin is the baked box center, the engine's
  the merged bound center. Both store positions about a nearby point; the results differ by at most a rounding step.
- **SA-9, memory and streaming.** The geometry is unique per cell and key, as in the engine: cell (7, -4) is 37.1 MB; a
  3 x 3 block 241.5 to 256.0 MB; 5 x 5 574.6 to 596.7 MB; 9 x 9 1,497.3 to 1,601.9 MB (D18, at 60 bytes a vertex),
  against the cache's 4 GiB geometry budget. At the default 4 MiB-a-frame upload budget a dense cell needs at least nine
  frames. In 0000E095 the 1,875 listed references leave the candidate list and 138 renderables join it, but the 1,029
  precombined submeshes are each unique where today's 564 models are instanced. Whether the frame rate rises is not
  measured. The D18 memory figures were measured with R9b; the stored totals drawn since `753d372bd` hold 16% to 44%
  more triangles in the three measured cells (0000E095 +16.1%, 0000E059 +24.4%, 0003B6ED +43.9%); re-measure owed.
  First-bake work also probes each distinct combined path on loose mounts and discovers CSG files on the bake/render path. This can stall dense-cell streaming; no frame-time improvement is established. A cached inventory must preserve loose-file freshness and mount precedence before it replaces these probes.
- **SA-9a, mesh identity.** The existing renderer uses a 32-bit mesh hash for batch snapshots and bounds. Combined geometry increases the number of distinct keys; collisions remain an open correctness risk, not a uniqueness guarantee.
- **SA-10, LIGH and PROJ.** The carryable-LIGH exemption follows the reviewer's read with the bit mapped to the DATA flag
  the schema names (Inferred). PROJ "Can Be Picked Up" is not modeled (Fallout 4 stores it in DNAM; a Fallout 4 load
  keeps no typed projectile list). Both change 0 retail references. The vfunc +0x190 recursion is not followed.
- **SA-11, world-persistent references.** The 177 are hidden in the grid cell BMT's redistribution placed them in; that
  CheckRefWants3D receives that cell is Inferred.
- **SA-12, index order inside a segment.** Stored object order, not the engine's hash-map order; the same triangle set.
- **SA-13, archive activation.** BMT mounts every archive of the Data folder in name order and the first holder of a
  path wins, so a DLC archive's copy of a root-folder `_OC.NIF` wins over the base archive's. With the DLC plugins in
  the Load Order the DLC's CELL override names that same file (Measured); that the engine's DLC archive also wins is
  Assumed. With Fallout4.esm opened alone in a folder that holds the DLC archives, 1,681 names in 92 cells draw the
  DLC's copy under the base master's hide set (in 297 of them 1,685 base instances are missing and 3,274 DLC instances
  added), and the pair-less key 32B39DA3 of 0000D886 draws its DLC NIF with unmeasured bounds. A donor Data folder can
  pair a donor's NIF with the primary's `.csg`; the R9 checks refuse most such mismatches, not all. "The game never runs
  that state" is Assumed.
- **SA-14, a hidden light source.** A listed reference whose base is a fixed LIGH is hidden and its placed light still
  lights the scene. 0 retail XCRI references have a LIGH base.
- **SA-15, absent merged models.** Since `69df4ce08` BMT hides a listed reference whether or not its key's `_OC.NIF`
  exists, as the engine does (H1, X2 to X4), and draws nothing for an absent key; its guards (R6b 1 and 3) keep the
  per-reference bake where the art may be in a source BMT did not mount or could not read. The cells concerned are
  those of section 3 none of whose keys has a NIF: 38 references in 16 cells of Fallout4.esm, 13 in 6 cells of
  DLCCoast.esm and 2,435 in 9 cells of DLCNukaWorld.esm, each plugin read alone; in the official Load Order with every
  archive, 22 present references in 14 exterior cells (STAT 19, SCOL 3: rocks and cliffs, shrubs, dead tree clusters
  and a stump, highway pieces, a rail bridge end and a riverbed slope; none an actor or an item; section 3 gives the
  full count). For Fallout4.esm's 16 cells the game attaches no art (Read, section 11.4): with the base archives every
  request of those cells fails and their load is cancelled, so the cells are empty, with no marker and no log; with
  DLCCoast - Main.ba2 mounted 9 of them bind their first key to a collision-only `_Physics.NIF` (draws nothing,
  Inferred) and 7 have none; DLCCoast.esm replaces the list in 14 of the 17 cells with missing keys. In the official
  Load Order none of the 18 cells has an `_OC.NIF` or a `_Physics.NIF` in any archive, so the game gets no handle for
  any of them and cancels their load (Read, section 11.4; inputs Measured; O-20). Until `69df4ce08` BMT drew all
  2,486 references one by one (R6b): the owner's choice for the 38 (review update 44); asked again with the three counts
  (FO4-PRECOMBINE2 design, owner choice 1), the owner chose the game's rule on November 12. The windowless capture of
  Commonwealth cell (-5, 29) (`render world` of Fallout4.esm, one cell) drew 23 placed objects before `69df4ce08`, 21
  after it with Merged models on (Faithful) and 23 with the Quality preset, whose picture is byte-identical to the one
  before. A key
  whose NIF resolves but decodes to nothing (a refused shape, a missing record, an object naming a `.csg` the set
  lacks, a `.csg` refused when it opens) is a counted, logged hole; 0 retail shapes are refused. The counters count a
  cell once per bake.
- **SA-16, references hidden with no art of their own.** BMT hides what the engine hides: with every archive mounted all
  294 of Fallout4.esm's references paired with a key their cell's list lacks (the 38 in the cells of SA-15 among them
  since `69df4ce08`; with Fallout4 - MeshesExtra.ba2 as the only mesh archive guard 2 keeps the 2 of 0000D886, whose
  listed key is in DLCCoast - Main.ba2, R6b 3), and the DLC plugins add 11, 115, 3 and 55 such pairs; and the 607 /
  144 / 1,008 / 192 uncovered LOD0 triangles of section 4 go with their references. That the game hides the 294 pairs'
  references is Read (section 11.4: H1 hides them, their key is never requested or attached, so they get no art of
  their own; where they show, it is other listed art at their position, D25); for the uncovered LOD0 triangles it
  stays Inferred.

Open:
- **O-2.** The wipe's calling load pass (H8).
- **O-3.** The cell child node 9, the clone node transforms and the bit-31 consumer (A1).
- **O-4.** LookupScale and the two BS 0x80 values.
- **O-5.** The Steam transfer of AttachCombinedObjectArt, BuildTriShapeData and RegisterID (H9 confirms LoadBinary,
  IsCombinedObjectRef, CheckRefWants3D and the XCRI parse only).
- **O-6.** An ESL plugin's precombined folder and FormID formatting.
- **O-7.** H3's run-time enable path.
- **O-8.** Why the key list names 25 keys with neither art nor references (that they are the same 25 is Measured).
- **O-9.** ContainerCanHoldForm's vfunc +0x190 and the identities of its two flag fields.
- **O-10.** Which cell CheckRefWants3D's callers pass for a world persistent reference.
- **O-11.** How the engine maps a plugin's XCRI reference FormIDs.
- **O-12.** Which node transforms make some placed models' shapes differ in their NiTransform in the precombine tool's
  output (D28 measures that it happens).
- **O-15.** What the engine collides with in a precombined cell: the `_Physics.NIF`, the `_OC.NIF`'s own blocks, or both.
- **O-16.** Whether H7's version word is the record's form version or the file's.
- **O-18.** How a `uint[]` property prints in the GUI's record detail and in `show`, and the C# run time of the
  MeshesExtra census.
- **O-19 (what the second read leaves open, section 11.8).** That the distance point is the camera; that 0x146721B9C is
  the cross-fade's frame delta; which fade node a per-reference geometry's shader property +0x48 holds and whether the
  BSFadeNode wrap of a NiNode root keeps bit 12; which fade nodes take the tree distance pair (+0x11C == 4); that a
  merged shape's run-time bound radius equals its stored one; whether a BSMergeInstancedTriShape draws the same set per
  level; the shadow and reflection passes' level; whether the launcher copies the preset into Fallout4Prefs.ini; the
  Steam transfer of BSBatchRenderer::Draw, CreateData and DoOnCollectionFinished; the outcome with two or more missing
  keys in one cell (CreateData reads past the handles; reached by no cell of the official Load Order, where every cell
  that misses a key misses all of them and has no `_Physics.NIF`, O-17) and with Fallout4.esm opened alone beside the
  DLC archives, where 0000D886 misses only the second of its two keys (O-17).
- **O-20.** The cells of SA-15 in the running game: nobody has looked at them (for example Commonwealth (-5, 29) and
  (12, 29), Far Harbor (-17, 20), Nuka-World (3, 18)). The code is Read and the inputs Measured; the outcome is not
  seen.
- **O-21.** Which archives Fallout4.exe registers for a Load Order (sResourceArchiveList, a plugin's own
  `<plugin> - Main.ba2`, the Creation Club archives) is not read. Guard 2 (R6b 3) follows BMT's discovery instead; the
  read would say whether Fallout4.esm opened alone finds 0000D886's key in DLCCoast - Main.ba2 in the game. Whether
  the GUI's selected sources can be a subset of the folder's archives is not known (guard 2 answers either way);
  Creation Club plugins' XCRI is not counted.
- **O-22.** The time and memory of guard 2's snapshot on a retail Data folder (built once per archive set, names only,
  no model bytes read) are not measured.

Answered (FO4-PRECOMBINE2, November 11; section 11):
- **O-1.** The level rule and its thresholds: level L draws the cumulative prefix of its sizes, L = dist > d1 x s ? 1 :
  dist > d2 x s ? 2 : 3, d1 and d2 settings x fMeshLODFadeScalar, one level per merged shape (L1, L2, L4, L6). R9b,
  which stood in for it, is retired (SA-1, `753d372bd`).
- **O-13.** A missing `_OC.NIF` gets no request, no marker and no log; a cell with no handle is cancelled; otherwise
  CreateData pairs keys and handles by index (X1 to X3).
- **O-14.** The key list drives both the load and the attach; the references of SA-16 stay hidden and get no art of
  their own (X4).

Answered (November 13, the official Load Order recount):
- **O-17.** The counts for the official Load Order with every archive (Measured by a standard-library recount of the
  records and the archive names): 6,936 winning XCRI cells, 175,196 keys, 538 of them with no `_OC.NIF` in any archive
  (none of those names under another folder either), all in the 18 cells of section 3; no cell misses only some of its
  keys; the install holds no loose precombined file. Fallout4.esm opened alone with every archive: 0000D886 misses only
  the second of its two keys (57D4A6E5; the first, 32B39DA3, is in DLCCoast - Main.ba2).

## 9. Controls: each rule with its near miss

| rule | holds | near miss, same data |
|---|---|---|
| H1, H2 the hide test | 1,875 (0000E095), 3,621 (00084A59), 959,238 (census) references | "hide every XCRI reference" differs on 0 |
| H7 the XCRI layout | dword layout 4,600 of 4,600 | pairs layout 8 + 4m + 8n: 0 of 4,600 |
| E1 reference rotation Rx(-x)Ry(-y)Rz(-z) | 200 of 200 (Emulated, max error 2.5e-7) | 22 other order, sign and transpose candidates: 0 of 200 |
| F1 the extra's read order | every block consumed to its size, 1,029 / 1,356; records agree 2,034 / 3,100 | n/a: the exact block-size consumption is itself the control |
| F2 w = s (F p) + t, first 400 instances | 19,696 / 23,355 / 88,928 / 8,950 vertices | s (F p + t): 19,244 / 22,077 / 69,860 / 8,950; F transposed: 88 / 4,935 / 32,701 / 4,470 |
| F3 the stored shape translation | not added: as F2 | added: 0 of 19,696 / 23,355 / 88,928 / 8,950 |
| F4 the object address | (stem hash, logical offset) in all four cells | the raw file offset: 0 matches |
| R1 the hash | `Ba2PathHash`: 6 of 6 stems | zlib CRC-32: 0x07F95308 for Fallout4 |
| F5 the `.cdx` key | ExteriorKey(0x3C, 7, -4): 2,016 entries, type-6 directory 0000E095 | x and y swapped: 283 entries, directory 0000DF1E; the interior form of 0000E095: 0 |
| D10 the LOD tail | instance-weighted sums: 355,284 of 355,284 | sums without M: 255,949, and 0 of the 99,335 shapes with M > 1 |
| R7 the mesh name (DLCCoast) | 28,983 of 28,983; every DLC archive 56,182 of 56,182 | the plugin folder for every cell 27,444; the root for every cell 1,539; the file index kept 0 |
| R8 the bake sphere | 3,235 of 3,235 (0000E095), 7,226 of 7,226 (00084A59) instance bounds inside | reference positions only: 2,465 and 6,048; one sphere per cell: all inside, radius 10,531.4 and 7,334.9 against the rule's median 936.2 and 597.3 |
| R6b the art gate | Fallout4.esm with Fallout4 - MeshesExtra.ba2 mounted: 959,236 present references hidden, 958,944 under a drawn key and 292 with no art of their own (38 of them in the 16 cells with no merged model); 0000D886 kept, its key being in the unmounted DLCCoast - Main.ba2; with only Fallout4 - Meshes.ba2: 38 hidden, 4,584 cells kept for 120,295 keys in unmounted archives; DLCCoast.esm with only DLCCoast - Main.ba2: 148 cells kept for 3,171 keys, 115 hidden | R6b before `69df4ce08`: hides 959,198, drawing the references of the 17 cells with no drawn key; no unknown-source guard with only Fallout4 - Meshes.ba2: hides 959,237 and draws nothing in their place; hide only references whose own key is drawn: draws 294 that the game hides |
| level 3 = stored triangles | 579,105 / 666,203 / 3,920,059 | the old rules 498,884 / 535,666 / 2,724,721; level 1 as the finest 321,798 / 326,902 / 2,134,445; each level its own range 195,229 / 255,178 / 1,737,584 |
| R9 the walker and extractor gate | every precombined shape (721,444 + 347,267 carry the extra) | BS 130 and Data Size 0 alone: also 335 other BSTriShape blocks (D29) |

## 10. Where Fallout 76 differs

docs/formats/fallout76-object-lod-20261029.md implements several of the same pieces; Fallout 4 reuses some and must not
reuse others.

| topic | Fallout 76 object LOD | Fallout 4 precombined |
|---|---|---|
| resource hash | `Ba2PathHash.Compute` | the same function, reused (6 of 6 stems) |
| matrix order | a Matrix44's 16 file floats are already row-vector rows: M[r][c] = m[4r + c] | a Matrix33's 9 file floats are column-vector rows: M[r][c] = f[3c + r]. The two readers are never shared and neither is "fixed" to match the other |
| matrix fields | read in file order | read in the decoded block's field order, never by nif.xml's element names |
| instance placement | one draw item per stored transform of a shared model | the instances are merged into one vertex buffer per shape, as the engine does |
| bounds | per instance, from its translation | one sphere per mesh key from the listed references' OBND spheres, and a mesh origin |
| a draw item that is no REFR | FormId 0, BaseFormId 0 | the same values; the drawn precedent is grass |
| what a resource ID addresses | an archive entry (directory hash, file hash, extension) | a `.csg` record: (hash of the file stem, logical offset) |
| block decode | a typed view over `NifBlockDecoder` (BSDistantObjectInstancedNode) | the same decoder on BSPackedCombinedSharedGeomDataExtra; no hand parser |

## 11. The second read: mesh detail steps, absent merged models and the error marker

2026-11-11 (investigation and verification, settled in part). Package and receipts:
`TestOutput/re-wave-20261029-newgen/FO4-PRECOMBINE2/` (`re/REPORT-from-journal.md` with the investigator's scripts and
`asm/` listings; `verify/REPORT-from-journal.md`, `verify/VERDICT.txt` and the verifier's own scripts). Builds A and S
as in section 1; every address without a prefix is in A.

An investigator read A and S and measured the data with its own scripts (lodcells.py, meshlod_census.py,
xcri_missing.py, physnif.py, marker_nif.py); an independent verifier wrote its own PE loader, archive, NIF and ESM
readers (vt.py, arch.py, lodcount.py, xcri_scan.py, dlc_override.py, settings.py, marker_fo4.py, marker_others.py) and
graded every row. Where the two differ the verifier's correction is written, not the report's. "Two programs" below
marks a count both reproduced independently and exactly; "one program" marks a count only one of them made. New claims
are numbered L1 to L6 (the level), X1 to X5 (an absent merged model) and M1 to M4 (a missing model file).

**BMT is NOT changed by this section.** Every sentence about BMT says what it does at `0c1ad9c3e` (the reports read the
same, unmodified source files at `1782961b7`; unchanged in behavior at `fbdc9b496`): it applies R9b and the
per-reference sibling far rule and so leaves out triangles the game draws up close, it draws the 38 references of SA-15
one by one, and it draws nothing for a missing or unreadable model. Since `753d372bd` (FO4-MESHLOD-1) BMT draws level
3, every segment of every instance, per reference and in merged models: R9b, the sibling far rule and both copy rules
are gone (SA-1, section 7). Since `69df4ce08` BMT hides the references of an absent merged model as the game does, with
guards for sources it did not mount or could not read (R6b, SA-15); the missing model is unchanged.

**11.1 What a level draws (L1, Read in A and S, CONFIRMED).**

- BSMeshLODTriShape::LoadBinary (0x1428BCF50) reads the three stored LOD sizes (12 bytes) into +0x170 in file order:
  prims[0], prims[1], prims[2].
- GetNumPrimitivesAtLodMode (0x1428BD260; S 0x142243780) and GetStartIndex (0x1428BD150; S 0x142243680) take a mode
  byte. A plain mode L starts at index 0 and counts the CUMULATIVE prefix prims[0] + ... + prims[L-1] (the summing loop
  at 0x1428BD2C0): level L draws triangles [0, 3 x (prims[0] + ... + prims[L-1])). A mode 0x80|L draws prims[L] alone,
  starting after the earlier segments.
- BSBatchRenderer::Draw (0x14287F164..0x14287F197) (A only) passes the pass's mode byte (+0x4E) to both and calls
  DrawTriShape(start, count). BSLightingShaderProperty::GetRenderPasses (0x1427CD780) sets the mode to 3 by default
  (+0x1F5) and to the BSFadeNode's level byte (+0x11E) when the shape's flag bit 12 is set (+0x246); only the
  BSMeshLODTriShape class (0x1467331C0) is asked (+0xA45). The BSTriShape branch (0x14287F26D) draws +0x160, every
  triangle: a BSTriShape or BSSubIndexTriShape has no LOD.
- A BSMergeInstancedTriShape (verifier addition, Read) has the same two functions over its own sizes at +0x1A0
  (0x141CD8030, 0x141CD7FA0); Draw calls them at 0x14287F14E.
- Level 3 is every segment, which equals Num Triangles (Measured, one program: the LOD sizes sum to Num Triangles on
  every shape of the three cells of 11.3, 0 mismatches).
- Near misses: "level 1 is the finest" (as nif.xml's names suggest) is refuted three ways: the default mode is 3, mesh
  LOD off forces 3 (L2), and dist > d1 gives 1. "Each level draws only its own range" holds only for the 0x80 fade pass;
  the main pass's start index is 0.

**11.2 How the level is chosen (L2 to L5, Read in A and S; the thresholds CORRECTED by the verifier).**

- **L2, the formula.** DetermineMeshLODLevel (0x1427D1650; S 0x14217DA80, which inlines the distance lookup): L = dist >
  d1 x s ? 1 : dist > d2 x s ? 2 : 3 (comiss at 0x1427D171B / 0x1427D1727). L is 3 whenever the mesh-LOD-enabled byte
  0x1438C4E46 (S 0x142F97306, static value 1) is 0; its only writer, BSFadeNode::SetMeshLODEnabled (0x140BB82E0), is
  called by the scope menu code.
- **L3, the distance.** ComputeFadeAmount (0x1427D2700; S 0x14217EC00) measures, in game units, from the fade node's
  world bound center (+0xB0) to the point OnVisible or UpdateFadeAmount passes in; it runs only when the fade node's
  flag bit 12 is set (UpdateFadeAmount 0x1427D139B). That the point is the camera is Inferred.
- **L4, the thresholds and the bound scale.** GetMeshLODFadeDistances (0x1427D1860) picks a table by BSShaderManager's
  interior byte (0x146721BC4); SetupSettings (0x1427D2230) fills the tables as setting x fMeshLODFadeScalar: exterior
  fMeshLODLevel1/2FadeDist, trees (the +0x11C == 4 RTTI case) fMeshLODLevel1/2FadeTreeDistance, interiors
  fInteriorMeshLODLevel1/2FadeDist for every type. s = powf(fMeshLODFadePercentDefault, logf(r /
  fMeshLODFadeBoundDefault) / logf(2)), which is 1.2^log2(r / 256) with the defaults, r the fade node's world bound
  radius; logf and powf are MSVCR110 imports (Read through the import table), 1 / logf(2.0) comes from the initializer
  0x142B4A750. It applies under fade-node flag bit 32, and BSFadeNode::Init (0x1427D0AA0) ORs 0x100004000
  unconditionally, so it is always on.
- bMeshLODRenderAllLevels (0x1438C4FC0) has one reader, Init (0x1427D0AE4): it only sets the starting level (3 when it
  is set or fading is off, byte 0x1438C4E44 == 0; else 1). DetermineMeshLODLevel never reads it. Near miss: "a
  persistent override to the finest level" is refuted. "Always the finest level" is L = 3 on every shape, which the
  engine forces only with mesh LOD off (the Ultra preset reaches it outdoors at any practical distance).

The compiled defaults (Read in the `.data` of A and S, identical; SetupSettings reads the distance, scalar, bound and
percent settings):

| setting | default |
|---|---|
| fMeshLODLevel1FadeDist:Display (exterior d1) | 3500 |
| fMeshLODLevel2FadeDist:Display (exterior d2) | 2000 |
| fInteriorMeshLODLevel1FadeDist:Display | 2600 |
| fInteriorMeshLODLevel2FadeDist:Display | 1950 |
| fMeshLODLevel1FadeTreeDistance:Display | 2844 |
| fMeshLODLevel2FadeTreeDistance:Display | 2048 |
| fMeshLODFadeScalar:Display | 1 |
| fMeshLODFadeBoundDefault:Display | 256 |
| fMeshLODFadePercentDefault:Display | 1.2 |
| fMeshLODFadeTime:Display | 1 s |
| bMeshLODRenderAllLevels:LOD | 0 |
| iFadeNodeMinNearDistance:LOD | 500 |

The shipped quality presets set the exterior pair in [Display] (verifier, Read in the INI files; the investigator gave
3500 / 2000 as the distances, which are only the compiled defaults). The interior values are not in the presets:

| INI | fMeshLODLevel1FadeDist | fMeshLODLevel2FadeDist |
|---|---|---|
| Low | 4000 | 1600 |
| Medium | 6000 | 3000 |
| High | 8000 | 4000 |
| Ultra | 9999999 | 9999999 |
| Fallout4_Default.ini | 3500 | 2000 |

So on Ultra every exterior mesh-LOD shape draws level 3 at any practical distance; interiors keep 2600 / 1950 x s. That
the launcher copies the chosen preset into Fallout4Prefs.ini is Inferred (no My Games\Fallout4 folder on the machine),
so the effective thresholds of a given install are Open.

- **L5, the cross-fade (Read, PARTIAL).** When the level changes and the node was visible within the last 20 frames
  (0x1427D166A: frame counter - 0x14 against +0x1B0), DetermineMeshLODLevel's state (+0x11D, +0x13C) cross-fades over
  fMeshLODFadeTime (0x1438C4E58); otherwise the level switches at once. During the fade GetRenderPasses
  (0x1427CE3FB..0x1427CE405, +0xC85; S 0x14217AD8B) adds one pass with mode 0x80|level that draws the changing segment
  alone. That the global 0x146721B9C is the frame delta that drives it is Inferred.
- **L6, merged models: one level per merged shape (Read in A, key instructions in S, CONFIRMED with an addition).**
  ProcessTriShape (0x14036CC40; S 0x14048F3D0: allocations 0x1E0 / 0x1C0, the 0x1000 OR) creates one BSFadeNode per
  `_OC.NIF` shape (a BSLeafAnimNode when the source's +0x138 flag bit 61 is set), copies the built shape's bit 12 onto
  it (0x14036CE92..0x14036CEB2) and calls SetLODMultType(6) above radius 2048. So one level, from the shape's own bound
  center and radius, holds for all its packed objects and instances; the index buffer is LOD-major (section 4), so level
  L draws segments 0 to L-1 of every object. Under bAllowMergeInstancing:Display (default 1), when
  ShouldUseMergeInstancing (0x142845510) is true or bMergeInstancingOnAllCombinedMeshes (default 0) is set, the shape is
  a BSMergeInstancedTriShape with the same rule (L1); that it draws the same triangle set per level as the plain path is
  Inferred. Near miss: "per packed object" is refuted: there is no object-level node or bound at run time.
- **The consequence for R9b (Read).** An object with prims[0] = prims[1] = 0 (R9b's "far-only", the 169,989 LOD2-only
  objects of section 4) is drawn only at level 3, the NEAREST band: within d2 x s (2000 x s outdoors and 1950 x s
  indoors with the compiled defaults, or the preset's d2 outdoors). It is near-only detail of the same placed model,
  drawn together with the rest at level 3, never a distant stand-in. Near miss: R9b's premise that far-only pieces stand
  in for near twins is refuted.
- **Per-reference models.** The BSMeshLODTriShape constructor sets bit 12 (0x1428BD11F), and all 6,189 mesh-LOD models
  store root flag 0x1000 (Measured, two programs). Their roots are NiNode (6,030) or BSLeafAnimNode (159), never a
  BSFadeNode; DBTraits::Create (0x141C8D8F2) wraps a non-fade root in a BSFadeNode under request flag 0x10 (Read). That
  the wrap keeps bit 12, and which fade node a geometry's shader property +0x48 holds (Inferred: the reference's root),
  are Open.

**11.3 The three cells and the census (Measured).** Triangles drawn per level against what BMT draws at `0c1ad9c3e` (at
every distance):

| cell | keys | level 1 (far) | level 2 | level 3 (distance 0) | BMT at `0c1ad9c3e` |
|---|---|---|---|---|---|
| 0000E095 | 138 | 321,798 | 383,876 | 579,105 | 498,884 |
| 0000E059 | 135 | 326,902 | 411,025 | 666,203 | 535,666 |
| 0003B6ED | 440 | 2,134,445 | 2,182,475 | 3,920,059 | 2,724,721 |

- The game's three level columns: two programs (lodcells.py; lodcount.py over key lists from the verifier's own ESM
  walk), exact agreement. Level 1 equals E2's precombined LOD0 count of section 4 in each cell. 0000E095 holds 672
  BSTriShape and 357 BSMeshLODTriShape.
- The BMT column (one program, the investigator's): level 3 minus R9b's left-out triangles minus the per-object
  exact-copy drops of D27 (633 / 1,636 / 3,408). The verifier checked that level 3 minus R9b's left-out triangles gives
  D27's totals before the exact-copy rule (499,517 / 537,302 / 2,728,129).
- At distance 0 the game draws every R9b piece, kept (13,436 / 24,790 / 222,630) and left out (79,588 / 128,901 /
  1,191,930: D28's mixed 76,844 / 123,856 / 1,170,260, several 1,352 / 5,045 / 3,510, none 1,392 / 0 / 18,160). At level
  1 it draws none of the far-only pieces. The kept and left-out split is the document's and the investigator's (one
  program, not re-counted by the verifier); that the game draws all of it at distance 0 follows from the Read cumulative
  rule (L1).
- The median per-shape d2 x s with the compiled defaults is 2,176 / 2,009 / 1,887 units (one program, the
  investigator's; not checked by the verifier). That a merged shape's run-time bound radius equals its stored radius is
  Open; it moves only these medians.
- **The per-reference census (two programs: meshlod_census.py and lodcount.py).** 34,995 NIFs in Fallout4 - Meshes.ba2
  (0 parse failures); 6,189 hold a BSMeshLODTriShape, all with root flag 0x1000. BMT's sibling far rule drops 3,151,539
  triangles in 2,995 models that the game draws within d2 x s (the first example is Sedan03_Postwar.nif); 475 models
  hold only (0, 0, n) shapes and BMT keeps them. Near miss: "coplanar far copies" is contradicted by the data: the
  segments are complementary parts (BMT's own comment records WoodCrate03 and the rubble).

**11.4 An absent merged model (X1 to X5, Read in A; DoRequestHandles, the gate and AttachCombinedObjectArt also in S;
settles O-13 and O-14).**

- **X1, the requests.** The LoadTask constructor (0x14036414F) copies the cell's key list (extra +0x48) into task
  +0x100. DoRequestHandles (0x14036A210; S 0x14048BEA0) requests one `"%s\%08X_%08X_OC.NIF"` per key in list order
  (count +0x110), then the cell's `"%s\%08X_Physics.NIF"`, then sets task +0x138 = handle count (+0xC0) - 1.
- **X2, no handle, no marker, no log.** AddRequest (0x14035C530): SDirectory2::Exists false at 0x14035C74B means no
  Acquire and status 1; a handle is added only at 0x14035C920 / 0x14035C9F3, never on the exit 0x14035CB0D.
  RegisterErrorStream (0x141C8EB50) is `xor al, al; ret` and OnErrorImpl a bare `ret`: no retry, no log, and no marker
  is requested. In S the same gate sits in the helper 0x14048C7D0 (Exists 0x14169ED00) before the Acquire. With zero
  handles DoOnCollectionFinished (0x14036A1A0) cancels the cell's data and nothing is attached.
- **X3, pairing by index.** Otherwise CreateData (0x140369240..0x14036926B) pairs key i with handle i by one index and
  takes the physics handle at +0x138: one missing key shifts every later key's art by one and the last key gets the
  `_Physics.NIF`. Two or more missing keys read past the handle list; that outcome is Open. With the base archives
  Fallout4.esm never reaches the shift: none of its 17 cells with missing keys misses only some of them (Measured, one
  program, xcri_scan.py). With DLCCoast - Main.ba2 mounted, 0000D886 holds one of its two keys (32B39DA3; the
  investigator's xcri_missing.py lists it as its one partial cell); neither report traces that case. The DLC plugins'
  cells are not checked.
- **X4, the key list drives load and attach (O-14).** AttachCombinedObjectArt (0x1403B3C10; S 0x1404C9C70: extra 0xC5,
  +0x48 / +0x58) returns until UpdateRequest (0x14035D670) has finished, loops over the key list (count +0x58), looks
  each key's CRC up in the data's map and skips a key without art (0x1403B3D9B..0x1403B3DF5). Neither it nor
  DoRequestHandles reads the pairs' keys (extra +0x20). H1 never looks at the art, and the callers of
  ReAddCombinedObjectRefs never test it: the references STAY HIDDEN. Near misses: "the engine shows Marker_Error for a
  missing `_OC.NIF`" (the Exists gate precedes the create that would load it), "the references are shown again" and "the
  pairs' keys drive the attach" are refuted.
- **X5, what "missing" means (verifier correction).** SDirectory2::Exists is a pure index lookup (0x141B71FF0 is
  BPTree<Archive2::Index>::CursorGoto); names enter the index only through SDirectory2::Register, from archive
  registration and traversals of names found (RegisterPrefix Traverser::ProcessName 0x141B7E004,
  RegisterFoundStreamTraverser, GetOrCreateStream, ReplicateAt), so an absent path is always false. The index is
  narrower than every loose folder: Main_RegisterResourceArchives (0x140D3F411) registers loose files under the
  sResourcePrefixList prefixes (TEXTURES\, MESHES\, ...) only when bInvalidateOlderFiles:Archive is set (default 0),
  else under sResourceDataDirsFinal (default STRINGS\, the same in Fallout4_Default.ini), and Main::StartUp
  (0x140D3680A) registers MESHES\DEBRIS\. So with default INIs a loose-only mesh outside those prefixes is missing to
  the engine too.
- **The cells of SA-15 (the 24 keys and the 17, 16 and 38 Measured by two programs, xcri_missing.py and xcri_scan.py;
  the 25 and the 40 by the verifier alone; the physics and override facts by one, the verifier's, which corrects the
  report).** 25 listed keys lack a MeshesExtra NIF and 24 lack one anywhere; they sit in 17 cells (40 references), 16 of
  them (38 references) with no art anywhere (the 17th, 0000D886, has key 32B39DA3 in DLCCoast - Main.ba2), and every
  pair there carries key 0. The 16 cells' `_Physics.NIF` is in DLCCoast - Main.ba2 for 9 (83DC, 83DE, D84E, D86D, D887,
  D88D, D88F, D890, D891) and in no archive for 7 (8393, 83B1, D892, D893, DC49, DC4A, DC4B). With the base archives
  every request of the 16 cells fails, the load is cancelled and the 38 references stay hidden: the cells are empty,
  with no marker and no log. With DLCCoast - Main.ba2 mounted the 9 cells get one handle, the load is not cancelled and
  CreateData binds the first listed key to the `_Physics.NIF`, which holds only NiNode, BSXFlags, bhkNPCollisionObject
  and bhkPhysicsSystem (Measured on 000083DC and 0000D886); that it draws nothing is Inferred. DLCCoast.esm replaces the
  XCRI of 14 of the 17 cells with its own (all but DC49, DC4A and DC4B; Measured, dlc_override.py). In every case the 38
  base-master references stay hidden. BMT at `0c1ad9c3e` draws them one by one (R6b); since `69df4ce08` it hides them.
- **The references of SA-16 (Read, CONFIRMED).** A reference paired with a key its list lacks is hidden by H1, and its
  key is never requested or attached: it gets no art of its own. Where it shows, it is other listed art at its position
  (D25: 47 share a position with another listed reference, 245 do not).

**11.5 A missing model file (M1 to M4, Read in A, in part in S).**

- **M1, the marker's trigger.** TESModelDB::InitSDM (0x14013761F; S 0x1402FC120) sets BSModelDB::ErrorObjectName
  unconditionally to `Meshes\Marker_Error.NIF`. BSModelDB::DBTraits::Create (0x141C8D6F0; S 0x1417B39B0; the fallback
  0x141C8D7E2..0x141C8D862, S 0x1417B3AA2..0x1417B3B05) loads it in place of a model only when the model's stream yields
  0 top-level objects and ErrorObjectName is not empty: no setting, no extra scale, the reference's own transform.
- **M2, the existence gate.** Every model path read checks Exists first: EntryDBBase<BSModelDB>::Demand (0x140196B42),
  its Request (0x140198348), GetEntry (0x1401970BE) and BSModelDB::QueuedHandles::AddRequest (0x141C8E6F1, the queued
  path cell loading uses; no error-stream call; the verifier's addition). BSModelDB::Demand (0x141C8DF50) passes a
  "create even if absent" byte (0x145E4FCB0; S 0x14356F048) that lies in `.bss` with readers only (A: Request+0x63,
  Demand+0x8B; S: 0x1417B4163, 0x1417B42CB, 0x1417B4459) and is never written. bForbidNifErrorMarkers (0x14384D118,
  default 0) has no reader. The Steam bodies of Demand and of the queued AddRequest are NOT CHECKED.
- **M3, the rule.** Shipped Fallout 4 draws NOTHING for a missing model file. Marker_Error.NIF appears only for a file
  the index holds that loads 0 top-level objects (corrupt, wrong version, empty, or an index entry whose file vanished).
  Near misses: "a missing model shows the marker" and "bForbidNifErrorMarkers = 0 turns the markers on" are refuted. BMT
  at `0c1ad9c3e` draws nothing for a missing or unreadable model and counts the path; it also counts a zero-length file
  as missing (`ReferenceMeshDecoder12.cs` 204), which the engine would replace with the marker.
- **A missing texture.** BSTextureDB::Demand (Exists at 0x141C96974, +0x224), its Request (+0xBB) and
  QueuedHandles::AddRequest call Exists: no texture object is created (Read). What the shader samples instead is Open
  (BSGraphics::State::CreateDefaultTextures is the Inferred source); missing_image.dds is an interface image
  (sMissingImage), not a 3D fallback (Inferred from its path).
- **M4, the marker per game (Measured by both readers; the Oblivion 24-vertex shape by the verifier only).** Not a
  tombstone in any game: no block or string names one, and the outline is round with no base.

| game (Steam) | archive | blocks | vertices | extent (game units) |
|---|---|---|---|---|
| Fallout 4 | Fallout4 - Meshes.ba2 | NiNode "Marker_error", BSTriShape, BSEffectShaderProperty, NiAlphaProperty | 84 (64 triangles) | X and Z +-117.4, Y -28.2 to 28.7: an upright disc 235 x 57, centered, with an inner glyph |
| Fallout 3, New Vegas | Fallout - Meshes.bsa (the same 6,946 bytes) | BSFadeNode, NiTriStrips, BSShaderNoLightingProperty, NiMaterialProperty, NiAlphaProperty | 84 | the same |
| Skyrim | Skyrim - Meshes.bsa | BSFadeNode, NiTriShape, BSEffectShaderProperty | 84 | the same |
| Oblivion | Oblivion - Meshes.bsa (NIF 10.2.0.0) | two NiTriShape | 74 and 24 | (-25.6, -49, -94.2) to (34.2, 49, 110); +-181 x -29.7 to 30.5 x +-181 |

The other games' code (addresses in each Steam exe unless named):

- Fallout 3: the model constructor 0x63B9C0 pushes the marker at 0x63BA3B when a load yields 0 objects ([ebx+0x228] ==
  0; callers 0x635753, 0x6428E6) (Read). That its caller 0x642800 builds the model after a failed load only under
  request flag 0x10 is the investigator's read, NOT CHECKED by the verifier; who sets the flag is Open.
- New Vegas: the strings are present, the `.text` is encrypted (entropy 8.00, a `.bind` section): Inferred to match
  Fallout 3.
- Skyrim: the 1.9.32 symbol exe with its TESV.map has Fallout 4's design: BSModelDB::bCreateIfNotExist (0x174469C,
  `.bss`, readers only: Request+0x4F, Demand), and a miss prints "Could not find model %s" (Request+0xFC, Demand+0x139)
  (Read). The Steam TESV.exe is encrypted: Inferred to match.
- Oblivion: the constructor 0x436880 logs "Model Load Error: %s in %s. Will use the default object Marker_Error.NIF."
  (0x436920) when [edi+0x210] == 0 and loads the marker at 0x43693B (Read). Whether a missing file reaches the
  constructor is Open.
- Fallout 3 (0x99B042) and Oblivion (0x69F158) also name a lowercase "marker_error.nif" node created at run time and
  kept in a global (Fallout 3 0x123BD9C, built by 0x99AF10; Oblivion 0xB3C0CC, built by 0x69F100). It is not a file
  load; what it serves is Open.

**11.6 What BMT does at `0c1ad9c3e` (Read by both at `1782961b7`, the same source; unchanged in behavior at `fbdc9b496`,
whose Starfield edits move some of these lines; the first two bullets are retired at `753d372bd`, which draws level 3
per reference and in merged models, and the third at `69df4ce08`; the last is unchanged).**

- Per-reference models: `NifSubmeshExtractor.cs` keeps every segment and flags a (0, 0, n) shape as a far fallback
  (1115-1147, the flag at 1147) and drops exact-copy segments (`SelectLodSegments`, 1398-1426);
  `NifGeometryExtractor.cs` 1315-1327 drops a flagged shape beside near ones. No distance is evaluated.
- Merged models: R9b (`PrecombinedShapeBuilder.cs` 336, `PrecombinedModelGeometry.cs` 233 the near set,
  `PackedCombinedGeometryExtra.cs` 238 IsFarOnly) and the per-object exact-copy rule (`PrecombinedShapeBuilder.cs` 348,
  its definition at 441), at every distance.
- An absent merged model: R6b (`Fallout4CombinedObjectPolicy.cs` 177 BeginCell, 215 the art probe, 229 the cell with no
  drawn key): the key is counted and logged and its references draw one by one. Retired at `69df4ce08`: they are hidden
  (SA-15) unless the key is not known to be absent (R6b 3).
- A missing or unreadable model: `ReferenceMeshDecoder12.cs` 204-207 counts the path and returns nothing; 306, 327 and
  338 count parse failures (the cases the engine replaces with the marker); `ReferenceRenderer12.cs` 3463-3469
  (MainMissing) handles the null mesh and 4027 copies the frame's list of missing paths. No marker is drawn.

**11.7 Controls: each rule with its near miss.**

| rule | holds | near miss, same data |
|---|---|---|
| L1 the cumulative level | level L draws prims[0] + ... + prims[L-1] from index 0 (the summing loop 0x1428BD2C0); the sizes sum to Num Triangles on every shape of the three cells | each level draws only its own range: only the 0x80 fade pass; level 1 the finest: the default mode is 3, mesh LOD off forces 3, dist > d1 gives 1 |
| L2, L4 the choice | dist > d1 x s ? 1 : dist > d2 x s ? 2 : 3, setting x fMeshLODFadeScalar, the preset's exterior pair | fixed 3500 / 2000 distances: only the compiled defaults; bMeshLODRenderAllLevels as an override: only the starting level |
| L6 merged models | one BSFadeNode per merged shape, bit 12 copied | one level per packed object: no object node or bound at run time |
| L6 against R9b | the game draws 579,105 / 666,203 / 3,920,059 triangles at distance 0 (two programs) | BMT at `0c1ad9c3e` 498,884 / 535,666 / 2,724,721 at every distance |
| the per-reference census | level 3, within d2 x s, draws every segment, (0, 0, n) shapes included; all 6,189 mesh-LOD models store root flag 0x1000 | BMT's sibling rule drops 3,151,539 triangles in 2,995 models; coplanar far copies: the segments are complementary parts |
| X2 a missing `_OC.NIF` | no handle, no log, no marker; zero handles cancel the load | Marker_Error for a missing `_OC.NIF`: the Exists gate comes first |
| X4 the attach | the key list drives load and attach | the pairs' keys drive it: never read there; the references shown again: no caller tests the art |
| X5 Exists | an index lookup of names found: an absent path is always false | true for an absent loose path: names enter only from archives and scans of files that exist |
| M3 a missing model file | nothing drawn; the marker only for an indexed file that loads 0 top-level objects | the marker for a missing file, or bForbidNifErrorMarkers = 0 turning it on: the setting has no reader |
| M4 the marker | an 84-vertex upright disc 235 x 57 in Fallout 4, Fallout 3, New Vegas and Skyrim | a tombstone: no block or string names one, the outline is round with no base |

**11.8 Open after the second read.**

- The Steam transfer of CreateData, DoOnCollectionFinished, the BSModelDB::Demand body, the queued
  BSModelDB::QueuedHandles::AddRequest and BSBatchRenderer::Draw (the other functions of this section were confirmed in
  S).
- That the point ComputeFadeAmount receives is the camera; that 0x146721B9C is the cross-fade's frame delta.
- Whether the launcher copies the preset's [Display] LOD distances into Fallout4Prefs.ini, and so the effective
  thresholds of a given install.
- Whether a BSMergeInstancedTriShape draws exactly the triangle set per level of the plain path; that a merged shape's
  run-time bound radius equals its stored one.
- That the BSFadeNode wrap of a per-reference NiNode root keeps bit 12; which fade node a geometry's shader property
  +0x48 holds.
- The R9b kept and left-out split per cell and the median d2 x s: the document's and the investigator's, not re-counted
  by the verifier.
- Two or more missing keys in one cell (CreateData reads past the handles; not reached by Fallout4.esm with the base
  archives); 0000D886 with DLCCoast - Main.ba2 mounted; the DLC plugins' cells, for example DLCNukaWorld's 527 keys with
  no NIF.
- What the shader samples for a missing texture.
- Fallout 3: who sets model request flag 0x10. Fallout 3's and Oblivion's lowercase marker_error.nif node. Oblivion:
  whether a missing file reaches the model constructor. New Vegas and Skyrim Steam code (encrypted): Inferred.
