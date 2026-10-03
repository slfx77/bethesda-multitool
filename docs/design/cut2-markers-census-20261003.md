# Marker census and engine reading (cut 2, measured 2026-10-03)

Population: the same full walk as cut2-lights-census-20261003.md: all 96,694 records of the cut-1a census
(`C:/dev/Multitool-worktrees/bmt-material-preparation-20260912/TestOutput/cut1a-cover2-20260923/*.jsonl`), **59,860
distinct SHA-256 walked**, 0 not reproduced, 0 anomalies, 0 walk errors, 3 declined (Measured: `measure/lm_walk.log`).
Every marker-like block was re-read byte by byte from the block and agrees with the probe (or, for the three
BSMultiBound blocks the probe skips by size, with the header's block size) on 100% of the blocks (`tables_markers.md`
section 1). Rules, tools and the X360/PC method are the ones stated at the top of cut2-lights-census-20261003.md.

Receipts (all under `TestOutput/cut2-lights-markers-20261003/measure/` (local receipts, gitignored)): `lm_walk.py` -> `lm_markers.jsonl` (every marker-like block with its owner and
values), `lm_files.jsonl` (per file: BSXFlags values, runtime-image node names, NiStringExtraData names),
`lm_agg.json` (node-name census, NiStringExtraData (name, value) census, BSXFlags census, owners);
`lm_tab_markers.py` -> `tables_markers.md`; `rt_strings.py` -> `rt_strings.tsv` (every ASCII string of the PC image with
its .text reference count); `lm_cover.py` -> `markers_cover.json`; PC: `pc_markers.py/.txt`, `pc_furniture.py/.txt`;
X360: `x360_fixedstrings_map.py/.tsv`, `x360_fixedstrings_xrefs.txt`, `x360_fixedstrings_initsdm.txt`,
`x360_literal_node_xrefs.txt`, `x360_marker_rtti_xrefs.txt`, `x360_furniture.txt`, `x360_furniture_strings.txt`,
`x360_editormarkers.txt`, `x360_editormarkers_callers.txt`, `x360_bsbound.txt`, `x360_multibound.txt`,
`x360_headtrack_xrefs.txt`, `x360_ligh_gendynamic.txt`, `x360_findlight_callers.txt`, `x360_ligh_findlight.txt`.

## 1. What "markers" means here

- Design: "Added in cut 2: cameras, lights, markers, ..." (`docs/design/model-document-design-20260923.md:127`); the
  scene CLI takes `--include lights,markers,collision,editor,terrain` (:368); text keys become Blender timeline
  "Markers" (:869), which is a different, already covered thing (cut 1b `SceneAnimationEvent`). Read.
- Shared already has `SceneNodeRole.Marker`, "a source marker retained independently of whether it has geometry"
  (`shared/Multitool.Shared/src/Slfx77.Multitool.Core/Models/SceneNodeRole.cs:15-16`); the GLB writer suppresses such a
  node's own mesh (`ModelGltfDrawSelection.cs:264-277`, reason `draw.node-role-suppressed`) and writes no role into the
  file; the Blender importer stores it as `mt_role` and the node's extras as `mt_extras` on the node's empty
  (`Python/import_model.py:4369-4381`). No reader sets `Marker` today (grep over `src` and `tests`). Read.
- BMT's reader: BSFurnitureMarker is NativeOnly "markers (later-cut 2)"; BSXFlags, NiString/Integer/Float/Binary
  extra data, BSBound, BSDecalPlacementVectorExtraData and BSWArray are "other extra data"; the BSMultiBound family is
  "multibound culling data" (`src/BethesdaMultitool/Core/Modeling/Nif/NifModelCoverage.cs:161-167, 434-449`;
  `docs/design/cut1a-nif-reader-plan-20260924.md:536-537`). Their native rows target the **document**, not the owner node,
  because extra data feeds no node, mesh, material, image, skin or LOD (`NifModelNativeState.cs:485-502`,
  `NifModelReader.cs:468-492`). BSValueNode, BSOrderedNode and BSMultiBoundNode are typed nodes (`NifModelCoverage.cs:189`).
  Read.
- Other readers wait for the same contract: Shadowkey's `zon`, `pth`, `stn`, `sta` (triggers, paths, spawn points) are
  NativeOnly "markers wait for the cut-2 marker contract" (`docs/design/cut2-shadowkey-reader-plan-20260928.md:316, 428`).
  Read.

So a marker is a positioned, typed, non-rendering source entity: an attach or spawn point, an interaction position, a
volume (bounds, trigger, culling), a placement point set, or editor-only content. This census measures every such
construct in the FNV/FO3 NIFs.

## 2. Population (`tables_markers.md` section 1)

| construct | blocks in distinct files | distinct files | census records |
|---|---|---|---|
| BSMultiBound -> BSMultiBoundAABB / Sphere | 8,934 -> 8,932 / 2 | 8,934 | 14,262 |
| BSValueNode (addon nodes) | 1,414 | 401 | 587 |
| BSFurnitureMarker | 460 | 460 | 650 |
| BSOrderedNode | 251 | 251 | 333 |
| NiFloatExtraData ("HeadTrack") | 248 | 210 | 303 |
| BSDecalPlacementVectorExtraData ("DVPG") | 196 | 196 | 248 |
| BSBound ("BBX") | 189 | 189 | 247 |
| NiIntegerExtraData ("SkeletonID") | 170 | 170 | 217 |
| NiBinaryExtraData (BS 14 tangent space) | 6 | 6 | 40 |
| BSWArray ("BSW") | 4 | 4 | 5 |
| NiStringExtraData "Prn" | 1,564 | 1,564 | (see section 8) |
| BSXFlags | 37,184 files with one | | 47,351 blocks over records |
| engine-looked-up node names (section 7) | e.g. EditorMarker 1,020, ProjectileNode 797, ##SightingNode 341 | | |

**Absent from all 96,694 records:** BSInvMarker, BSFurnitureMarkerNode, BSBoneLODExtraData (all three are Skyrim and
later per nif.xml 18359, 18429, 18374), BSMultiBoundOBB, NiBooleanExtraData, NiVectorExtraData, NiIntegersExtraData,
NiFloatsExtraData, NiStringsExtraData (Measured: `census_types.txt`). The FNV PC image has no BSInvMarker RTTI either
(Read: `rt_strings.tsv`).

## 3. BSFurnitureMarker (`tables_markers.md` section 2)

Layout: NiExtraData Name, Num Positions (uint), Positions (FurniturePosition: Offset Vector3, Orientation ushort, Position
Ref 1 byte, Position Ref 2 byte at BS <= 34) (nif.xml 10076, 6883). Read.

- 460/460 are named **"FRN"** and sit in the extra-data list of the **BSFadeNode footer root**. Positions per marker: 1
  x188, 2 x126, 3 x109, 4 x21, 5 x8, 6 x8 (939 positions). Measured.
- **Orientation is a heading in milliradians**: 21 values, all in [0, 6283]: 0 x177, 1570/1571 x196, 3141/3142 x290,
  4712 x211, 6283 x9 and 14 others (24, 87, 785, 969, 1047, 1299, 1311, 1797, 2417, 2967, 3166, 3228, 5226, 5245).
  Measured. Engine (Read: `pc_furniture.txt`): the PC position reader 0xC545D0 (called by `BSFurnitureMarker::LoadBinary`
  0xC540A0 per position) reads Offset (+0), Orientation (+0xC), Ref 1 (+0xE) and **reads Ref 2 into a stack local and
  drops it**; when the orientation read as a signed short is negative it converts it to radians (/1000.0, double
  constant at 0x1017B70) and calls 0xC54550, which wraps the angle into [0, 2 pi) and stores round(angle x 1000) back:
  the stored unit is milliradians in [0, 2 pi x 1000).
- **Position Ref 1 == Ref 2 on 939/939** positions; IDs used: 1-7 (sleep), 10-20 and 26 (sit), 21-23 (neither), the
  classes being `TESFurniture::IsSleepMarker` (id < 10) and `TESFurniture::IsSitMarker` (10..20 or 26) (Read:
  `x360_furniture.txt`). The 22 IDs used are exactly the 22 marker definition files present,
  `meshes/markers/furnituremarkerNN.nif` for NN in 1-7, 10-23, 26 (Measured). The runtime holds 40
  `FurnitureMarkerNN` names (`FurnitureMarker01` is referenced from `TESDataHandler::GenerateDefaultObjects`) and 4 x 40 INI settings
  `fFurnitureMarkerNNDeltaX/DeltaY/DeltaZ/HeadingDelta` that `TESFurniture::GetMarkerTargetOffset` and
  `GetMarkerHeadingOffset` read per ID (Read: `rt_strings.tsv`, `x360_furniture.txt`, `x360_furniture_strings.txt`).
  The FURN record's own 32-bit mask enables positions (`TESFurniture::GetMarkerEnabled`, bit index < 32). Read.
- Offsets: zero x113, general x826; x in [-141.3, 152.1], y in [-139.7, 198.7], z in [-83.6, 18.8]. Measured.
- Records naming the files: FURN 258, FURN+STAT 116, STAT 69, ACTI+FURN 6, FURN+MSTT+STAT 4, ACTI+FURN+STAT 4, none 3.
  Measured (`esm_models.json`).
- The marker definition NIFs themselves carry `MarkerSource` (64 files) and `MarkerTarget` (48 files) nodes, strings
  the runtime declares as FixedStrings but uses nowhere else in this build (section 9).

## 4. Volumes: BSBound and the BSMultiBound family (`tables_markers.md` sections 3, 6)

- **BSBound** (nif.xml 10064: Center, Dimensions): 189/189 named **"BBX"**, owned by the footer root (BSFadeNode 172,
  NiNode 17), non-zero center 189/189, every dimension >= 0 (ranges 7.5 to 205.0, 7.5 to 269.0, 5.0 to 354.5); 163 of the
  189 files are named `skeleton.nif` (creatures), the rest are skeleton variants (9), heads (14) and a hat (3); records
  naming the files: BPTD+CREA 148, CREA 16,
  RACE 12, BPTD+CREA+GMST+NPC_ 4, ARMO 3, none 6. Measured. Engine: **Dimensions are half-extents**:
  `TESObjectREFR::GetBoundMin` = Center - Dimensions and `GetBoundMax` = Center + Dimensions (X360 listings at 0x823A3828,
  0x8239C5EC, 0x823A3930 in `x360_bsbound.txt`); `BSBound::pTag` ("BBX") consumers: `MobileObject::Load3D`,
  `TESObjectREFR::GetBoundMin/Max`, `ShadowSceneLight::ComputeWeightedShadowLight`, `MTSetupFrustumDepthMap` (Read:
  `x360_marker_rtti_xrefs.txt`). PC LoadBinary 0xC54E30: NiExtraData, then two NiPoint3 at +0xC and +0x18 (Read:
  `pc_markers.txt`).
- **BSMultiBound**: 8,934 files, data BSMultiBoundAABB 8,932 or BSMultiBoundSphere 2; owned through
  `BSMultiBoundNode.multiBound` by the root (8,897, all `landscape/lod/*`) or a non-root node (37: `water_placeable` 35,
  `effects/tests` 2); every AABB extent positive. Measured. Engine: `BSMultiBoundAABB::QMultiBoundRadius` =
  sqrt(ex^2 + ey^2 + ez^2), so **Extent is a half-extent vector**; the sphere's radius is its own field; consumers are
  culling (`TES::UpdateMultiBoundVisibility`, `TESWaterSystem::IsWaterNodeVisible`, `Script::ToggleCellNode` for the
  "MultiBound" node name) (Read: `x360_multibound.txt`, `x360_marker_rtti_xrefs.txt`, `x360_literal_node_xrefs.txt`).
  These are culling volumes, not authored markers, but they are positioned volumes with the same shape vocabulary.

## 5. Placement point sets: BSDecalPlacementVectorExtraData (`tables_markers.md` section 4)

nif.xml 16092, 7701: NiIntegerExtraData + Num Vector Blocks (ushort) + blocks of (Num Vectors ushort, Points, Normals).
196/196 are named **"DVPG"**, owned by the root (BSFadeNode 185, NiNode 11), integer data 0, **1 block (16) or 3
blocks (180) of exactly 7 vectors** (556 blocks), all 3,892 normals unit length (|n| - 1 <= 1e-3, min = max = 1.0);
families: weapons (1handmelee 78, 2handmelee 52, nvdlc05 29, ...); records STAT+WEAP 111, WEAP 35, STAT 24, ARMA 10,
PROJ 4, none 8. Measured. Engine: `FixedStrings::pDVPG` consumers `Actor::CreateBloodOnWeapon`,
`BipedAnim::AttachSkinnedObject`, `BipedAnim::LoadAndAttachAddOn`,
`BipedAnim::RecursivelyRemoveAllDecalPlacementVectorDataFromWeaponBone` (blood decals on weapons) (Read:
`x360_fixedstrings_xrefs.txt`); PC LoadBinary 0xC64270 reads the counts and both arrays (Read: `pc_markers.txt`).
12 files also carry `DecalPlacementVectorGroup` nodes (24 blocks), a string the PC image references twice.

## 6. Addon nodes: BSValueNode (`tables_markers.md` section 7)

nif.xml 16126/16120: NiNode + Value (uint) + Value Node Flags (byte: bit 0 BillboardWorldZ, bit 1 UsePlayerAdjust).
1,414 blocks in 401 files (vehicles 551, effects 201, effects/tests 112, ...); names null 715, `AddOnNodeN` 699, of
which **the name's number equals Value on 646**, the other 53 being exporter duplicates such as `AddOnNode0@#3` whose
Value is the suffix; (value, flags) most often (0, 0) x404, (2, 0) x273, (14, 0) x119; 82 BSValueNodes nest a BSValueNode.
Measured. Engine: `BSValueNode::ms_RTTI` consumers are `ModelLoader::LoadAddons`, `TESObjectREFR::AddAddonNodes`,
`HasAddonNodes`, `RemoveAddonNodes`, `AddMasterParticleAddonNodes`, `RemoveMasterParticleAddonNodes`,
`UpdateAddonNodeSoundsRecursive`, `BGSSceneInfo::CollectSceneDataRecursive` (Read: `x360_marker_rtti_xrefs.txt`); BSXFlags
bit 4 ("Addon") is set in 401 files. Value is the addon (ADDN) index: Assumed from the consumer names and the 646/699
name match (the ADDN lookup itself was not read).

## 7. Named nodes the engine looks up (`tables_markers.md` section 10)

Method: every NUL-terminated ASCII string of the PC image with at least one 4-byte reference from .text (16,075
strings, `rt_strings.tsv`) was intersected with every node name in the corpus (87,443 distinct names): 316 names match,
most of them generic (single letters, menu button names). The X360 build names the consumers: the engine keeps its
node-name constants in `FixedStrings::p*` globals initialized by `FixedStrings::InitSDM` [0004:000B12D8] (50 of 54 paired
with their strings, `x360_fixedstrings_map.tsv`), and each global's users were found by scanning lis/addi and lis/load
pairs (`x360_xrefs.py`). Lookups go through `NiGlobalStringTable::AddString` and then either the NiControllerManager's
object palette or GetObjectByName (`x360_lookup_helper.txt`, helper 0x829CF990); `RemoveEditorMarkers` compares with
`_stricmp`. Read.

| name (distinct corpus files carrying it; nodes where they differ) | engine consumer (X360) | role |
|---|---|---|
| `EditorMarker` (1,020 files, NiNode), `EditorMarker:0` (1,019, NiTriStrips), `EditorMarker:2` (10), `EditorMarker:1` (0) | `RemoveEditorMarkers` from `Model::InitModel`: checks BSXFlags bit 5, compares names case-insensitively, formats `EditorMarker:%i`, warns "Invalid marker trishape name" | editor-only geometry, removed at model load |
| `ProjectileNode` (788 files, 797 nodes), `##ProjectileNode` (23) | `TESObjectWEAP::GetFireNode`, `Actor::GetFireNode`, `CombatUtilities::IsTargetWithinStrikeAngle`, `PlayerCharacter::AddGunWobble` | muzzle / projectile origin |
| `##SightingNode` (341) | `Actor::SetIronSights` | iron-sights alignment |
| `##NifRound` (22) | `MiddleHighProcess::ForceWeaponDrawnSheathed`, `PlayerCharacter::DropObject` | round mesh toggled with the weapon state |
| `##LightOn` (30), `##LightOff` (2) | `TESObjectREFR::SetLight` (sets or clears AppCulled bit 0: LightOn shown when lit, LightOff when unlit); `##LightOn` also in `Projectile::CheckExplosion`, `ForceWeaponDrawnSheathed` | light-state visibility switches |
| `AttachLight` (38) | `TESObjectLIGH::GenDynamic` (cut2-lights-census-20261003.md section 5) | light placement |
| `BlastRadiusNode` (218) | `Explosion::Init3D` | explosion radius reference |
| `ShellCasingNode` (0 in the corpus) | `TESObjectWEAP::ExpelShellCasing` | casing ejection point (no retail node) |
| `LaserSight` (36), `AimSight` (0) | `TESObjectWEAP::Fire` | weapon sight attachments |
| `Weapon` (130), `Backpack` (70) | `BipedAnim::AttachToParent`, `Actor::SetHavokWeapon`, `RemoveBipedWeapon`, `TESObjectREFR::RemoveWeapon` | weapon bones |
| `Camera1st` (9), `Camera3rd` (25) | `PlayerCharacter::Load3D`, `PlayerCharacter::Setup3rdPerson3D` | camera anchors (the camera census's nodes) |
| `AttachSound` (66) | `TESObjectACTI::Activate` | sound emitter position |
| `ModelSwapNode` (17) | `BGSDestructibleObjectForm::FindModelSwapNodes` | destruction model swap point |
| `pipboyon` (114 files, 118 nodes), `pipboyoff` (117, 120) | `BipedAnim::AttachSkinnedObject` | Pip-Boy arm variants |
| `MarkerSource` (64), `MarkerTarget` (48), `Arrow:0` (1), `EntryPoint`, `Sound Marker`, `FaceGenEars`, `skin` (0 each) | only `InitSDM` and its matching kill function in this build | declared, unused |
| `magicNode` (0), `Bip01 Head` (1,435), other `Bip01 *` bones | Actor and animation code | skeleton joints (cut 1b joints, not markers) |
| `Head`, `Torso` | `HUDMainMenu::Create`; `UpperBody` (198): `TESNPC::FixNPCNormals` | interface and body parts |

Case: 36 corpus names differ from a runtime string only in case (e.g. `PipBoyOff` 88 files against `pipboyoff`,
`Bip01 R Forearm` 1,231 against `Bip01 R ForeArm`), so a reader must not resolve these roles case-sensitively
(Measured: `lm_agg.json` runtimeCaseInsensitiveOnly; `tables_markers.md` section 10 prints the first 30).

## 8. Keyed extra data (`tables_markers.md` sections 5, 8, 9)

- **NiStringExtraData "Prn"** (1,564 files, owned by the root 1,564/1,564): Value = the parent node an attachment model
  is placed under: `Weapon` 724, `Bip01 Head` 472, `Bip01 R Hand` 92, `Bip01 L Hand` 65 and 43 other names (47
  distinct). Measured. Engine: `BipedAnim::AttachToParent` reads it through `NiStringExtraData` and `FixedStrings::pPrn`
  (Read). It is an attach directive that names a node of **another** model (the skeleton), so it cannot be resolved
  inside the file.
- **NiStringExtraData "UPB"** (88,199 blocks, 35,963 files, 917 values: `Unyielding = 0`, `sgoKeep=1`,
  `ColGroupInfo = 1 ...`, `zMode10`, `BSPriority#30#`): the 3ds Max user property buffer; one PC code reference and the X360
  `BipedAnim::AttachToParent` read it. **NiStringED000..005** (`NiOptimizeKeep`, `sgoKeep`): exporter keep flags. Measured
  / Read. Annotation, not a marker.
- **NiIntegerExtraData "SkeletonID"** (170 files, root) and **NiFloatExtraData "HeadTrack"** (248 blocks, 210 files;
  0.0 x233, 100.0 x15; on NiTriShape 119, NiNode 116, roots 13): neither name exists as a string in the PC or X360 image
  (Measured: `x360_headtrack_xrefs.txt`, `rt_strings.tsv`), so the runtime does not look them up by name (Read).
- **BSWArray "BSW"**: 4 files, all `projectiles/libertyprimeprojectile.nif`, on an NiTriStrips, 210 items all 0. Measured.
- **NiBinaryExtraData**: 6 files (BS 14, `interface/testloadanim*`), "Tangent space (binormal & tangent vectors)"; geometry
  data, not a marker. Measured.
- **BSXFlags** (37,184 files, 43 values; owner root 36,712 / NiNode root 395 / non-root NiNode 77): bit counts 0 Animated
  6,517, 1 Havok 33,981, 2 Ragdoll 173, 3 Complex 4,605, **4 Addon 401**, **5 EditorMarker 1,073**, 6 Dynamic 4,496,
  7 Articulated 648, 9 ExternalEmit 1,460 (names are nif.xml's, 10769). **Every file with a node whose name contains
  "EditorMarker" sets bit 5** (1,040 of 1,040: 1,020 with the exact name, 20 with variants only, such as
  EditorMarker01, EditorMarker@#0, EditorMarker1, C_EditorMarker01); 33 files set bit 5 without one; 0 the other way.
  Measured (`tables_markers.md` section 9, `lm_agg.json` nodeNames).

## 9. Mapping to glTF and Blender

- **glTF**: core glTF has no marker object. A node with `extras` is portable (the spec allows extras on every object;
  Blender's importer maps node extras to custom properties). `KHR_xmp_json_ld` is metadata about the asset (packets on
  asset, scene, node, mesh, material, image, animation; JSON-LD with an `@context`; "Metadata has no normative effect on
  the glTF asset appearance and rendering"): built for attribution and licensing, not for typed engine parameters (Read:
  https://github.com/KhronosGroup/glTF/tree/main/extensions/2.0/Khronos/KHR_xmp_json_ld, fetched 2026-10-03). A vendor
  extension (for example `MULTITOOL_markers`) would be stricter but is unknown to every consumer, so it buys nothing over
  a reserved extras object, which is the house style already (`multitoolNodePresentation`, `multitoolNodeMatrices`:
  `SceneGltfBuilder.cs:205-230, 815-855`). Recommended: a child node per marker with a reserved
  `extras.multitoolMarker` object; node-annotation markers put it on the existing node.
- **Blender**: an Empty object per marker parented to the node object, display type by shape (PLAIN_AXES or ARROWS for
  a point or oriented frame, CUBE scaled to the half-extents for a box, SPHERE for a sphere), with custom properties; the
  importer already stores node extras as `mt_extras` and the role as `mt_role` (`import_model.py:4369-4381`). Point sets
  (decal vectors) become one empty per point oriented along its normal.
- Fidelity: markers are non-visual, so both writers classify them **Metadata** (exact values retained); shapes drawn as
  empties are a presentation aid, not geometry. EditorMarker geometry is real geometry and should stay geometry in a
  default-off layer set (the existing `SceneLayerSet` path) rather than be dropped.

## 10. Cover (`measure/markers_cover.json`)

Items are (key, construct class) pairs: each block type with its sub-classes (furniture position count, sleep/sit/other
ID, non-cardinal heading, zero offset; BSBound and DVPG owners and block counts; HeadTrack value and owner; SkeletonID
owner; BSWArray; NiBinaryExtraData; multibound shape and owner; BSValueNode value, flags and nesting; BSOrderedNode static
bound), the engine-looked-up node names of section 7 (bones excluded), Prn and the exporter keep keys, and BSXFlags bits 4
and 5 (bit 5 with and without EditorMarker nodes). 133 items over 13,460 candidate files; the exact minimum (scipy
milp/HiGHS, Optimal) is **68 files, 13,393,746 bytes**. Pins:

| # | path | key | bytes | sha256 | covers |
|---|---|---|---|---|---|
| 1 | meshes/architecture/mojaveoutpost/nv_mojoutpost_statue01.nif | bs34/BE | 1713830 | b5ac49691e39a5c7d7d1a7fbe1e28159b92c2217d2aa6c6ae4d24f27217269db | HeadTrack 100 on NiNode |
| 2 | meshes/architecture/mojaveoutpost/nv_mojoutpost_statue01.nif | bs34/LE | 2921203 | a3af484d69e8dc9793977306f59e758e0d30566adea5e4f33e5d48f5295b98a2 | same, LE |
| 3 | meshes/armor/headgear/legionhelmets/legionwollfhead_go.nif | bs34/BE | 62413 | f99cb559dd2b934337fd02b8958e949e86abacfba653bad7ff5b5e6c8a2afc05 | HeadTrack on the root |
| 4 | meshes/armor/headgear/littlelamplight/hatlittlelamplightboy.nif | bs34/LE | 151749 | d0d50dfd20ed4b1cf04e7c2255a8a09bbbbd9aca9ecb4a0c7d0d515ddd84d25c | BSBound on an NiNode root |
| 5 | meshes/armor/lingerie/outfitm.nif | bs34/BE | 215329 | 3d7e6f440efbdd2e15c26cff17d45b17e48ee4463d186c08ef0a4e81993d7ce5 | pipboyon/off; HeadTrack on NiTriShape |
| 6 | meshes/armor/robcojumpsuit/outfitm.nif | bs34/LE | 425986 | eed595ab82f9965394f336147b0cd4f6943ea84f93e09ff2321b39ebe8b68606 | same, LE |
| 7 | meshes/characters/_1stperson/skeleton.nif | bs34/BE | 487307 | 0a912e490ffdc97ee055f3a3bc919f137bfd8d3de20abd68b8fbdf9ab7a1da6a | SkeletonID; Bip; Camera1st; Weapon |
| 8 | meshes/characters/_1stperson/skeleton.nif | bs34/LE | 487321 | 3fe5a3ef9718c8bff773b328c93bf6e522e85b16afd0de1b9af33cfba550b121 | same, LE |
| 9 | meshes/characters/_male/skeleton.nif | bs34/BE | 191202 | f5d973808944723f06852d517d0b1f431df29323e95ca340ddf1ad374a600ec8 | BSBound; SkeletonID; HeadTrack; Camera3rd; HeadAnims:0; Weapon |
| 10 | meshes/characters/_male/skeleton.nif | bs34/LE | 191216 | d02c20aace9c16097b9b89306c7d2008c51bac76589344da3a9f551f3779e168 | same, LE |
| 11 | meshes/characters/head/headold.nif | bs34/BE | 135870 | e6035cf4bc841855559237e63357767f1f94fde0445468547a300478565b5eec | BSBound on an NiNode root |
| 12 | meshes/clutter/barrel02firelight.nif | bs34/BE | 11780 | e641da5a8216f9e42102ed53afafa7460fd6bae291b9c8240bdd56a06de632bc | addon node; AttachLight; EditorMarker; bits 4, 5 |
| 13 | meshes/clutter/fusiongenerator/fusiongeneratorhulk01.nif | bs34/BE | 51745 | 94e7b70ae66dd1062f8805edb525baeb0ffe15079ab1b9a0ca883767a7a5c222 | nested addon nodes |
| 14 | meshes/clutter/fusiongenerator/fusiongeneratorhulk01.nif | bs34/LE | 84516 | fe4e4f5884439ee69c194bc3694478a37fda4fd8ce3e7cdaab3d75bbd0738c00 | same, LE |
| 15 | meshes/clutter/questitems/monumentlight01.nif | bs34/LE | 4055 | fb3f01b32e4669393e9d0940f4a72a703115fb924295482f3f0c039e4de3b618 | EditorMarker:2 |
| 16 | meshes/clutter/signs/robcosignsarrow.nif | bs34/LE | 1961 | d63e4034eeb6e54fa7a5ec96b44b973ff4a9df023d02584559f478bf639eabe7 | Arrow:0 |
| 17 | meshes/clutter/supermutantcamp/supermutantbedding01.nif | bs34/BE | 11589 | 4f6b215d4df63ca43db65921ee90566862278a99bc3b309e1e4085463fb76150 | 2 sleep positions; bit 5 without EditorMarker |
| 18 | meshes/clutter/supermutantcamp/supermutantbedding01.nif | bs34/LE | 16752 | 408d8287849a9240a9fac93e0da9ce70fdadd4e6ff26ef9f2ab5b2ace24d5e1c | same, LE |
| 19 | meshes/dlc04/effects/dlc04fxdoorframecrash.nif | bs34/BE | 15363 | ccf1ba583fa5761c969b4af7fa6e0b0080d3e207c3713416f600af648dc7d0e9 | BlastRadiusNode; EditorMarker; keep keys; BSOrderedNode |
| 20 | meshes/dlc05/dungeons/mz/accessories/dlc05alienklaxon.nif | bs34/BE | 89169 | ebd6158f3bfb1f1ad439c9783c2aaf4f8cd11b204042afbccac8fc3d69c4b478 | BSOrderedNode static bound 0 |
| 21 | meshes/dlcanch/clutter/gastanks/dlcanchgastankhulk01.nif | bs34/BE | 231609 | b416a247f8cfc6213431d895520c8f2f9b40c89e31d7e4dc09403319cf462934 | addon nodes value 0, flags 0/1, nested |
| 22 | meshes/dlcanch/clutter/gastanks/dlcanchgastankhulk01.nif | bs34/LE | 361284 | fdcdc3061742c8279ed3dd9099d0d9a2ed3c917260e49f1e009d4db974f7cc05 | same, LE |
| 23 | meshes/dungeons/caves/lamplight/lamplightwarm.nif | bs34/BE | 3602 | b233f86f567d218131c1b76cd8c51218fd183a72f856feae910c7c56e2837223 | EditorMarker:2 (BE) |
| 24 | meshes/dungeons/vault/roomu/klaxon.nif | bs34/LE | 16843 | dbf286dc087038e9a1f1cda418ebca06d644d79e0a40e788164501a02728a4b3 | BSOrderedNode static bound 0 (LE) |
| 25 | meshes/effects/impactflameburst.nif | bs34/BE | 660 | f6d4737ab68dfd1e8dd1d2f0873437735c1d292ad12a5e658ae5528fcf40026d | addon node flags 1 |
| 26 | meshes/effects/impactflameburst.nif | bs34/LE | 695 | 335f3c7f86e9fa9fbe98abe1c81b457e18c19d0a05a1b735f72c80b9fbb4645a | same, LE |
| 27 | meshes/effects/tests/testmultiboundyes.nif | bs34/BE | 7637 | 3f45f907e68903b3b8aee0132bfec762dacaa5f081e8350694e38ad9a132b215 | BSMultiBoundSphere |
| 28 | meshes/effects/tests/testmultiboundyes.nif | bs34/LE | 10271 | 44a7ed81210fe00a673d8f25aa17a1ecc7ec00718755d38974613d4e5d588b12 | same, LE |
| 29 | meshes/furniture/bedheart.nif | bs34/LE | 51160 | cae303562bec21e1e3ae6f837237144d163b89deaec382f63e4ad5338cd587f1 | 3 sleep positions, non-cardinal heading |
| 30 | meshes/furniture/bench02.nif | bs34/LE | 32064 | 4722755e05c6c67798d9ca47fb058600a6c10886b87ffae178531b3dec9b94e4 | 6 sit positions |
| 31 | meshes/furniture/benchmuseum01.nif | bs34/BE | 19993 | c4599eb6331ea83deaf6de7817068dcb5e40201efc53601ed20a907154ab7fd2 | 6 sit positions, non-cardinal |
| 32 | meshes/furniture/benchsuburban01.nif | bs34/BE | 29729 | ffea0f0e87089cdd928131dc95e5ab9f8c0256653a632808f45cb1eade29779d | 3 sit positions |
| 33 | meshes/furniture/dinerbooth01.nif | bs34/LE | 67834 | f5977d42157e89d4299089726157b182fd4e25edc4bfe129275c23c6de397a25 | 5 positions |
| 34 | meshes/furniture/dinerbooth03.nif | bs34/BE | 40756 | 7b3e1f7a290ad694174da4531e5a065e3f0a78b2141052481245d6fece2aa661 | 5 positions (BE) |
| 35 | meshes/furniture/nv_blackjacktablegambler.nif | bs34/BE | 84976 | f955c1d65da0fe9c5f65faddd8a5987f569a68421321d146a0d593ace2231021 | 4 positions; EditorMarker |
| 36 | meshes/furniture/nv_blackjacktablegambler.nif | bs34/LE | 139699 | e4db837c0498f56db8d7ac1e3243dbbd6a67e678ae9805009f8bbe11e89de833 | same, LE |
| 37 | meshes/furniture/officeruined/desk01corner.nif | bs34/BE | 33707 | f1073094303fa5dfb47c2334f2191cd5dc6daa840f7daadbb2cd474ca7bf53d1 | AttachSound |
| 38 | meshes/interface/testloadanim04b.nif | bs14/LE | 4409 | d3c7f3696a931f3ded96f30e9c8601e6ac9ca3ac9389c1028af2b6ad186cad0a | NiBinaryExtraData |
| 39 | meshes/landscape/lod/nvdlc04dividevistaworld/nvdlc04dividevistaworld.level4.x-4.y-12.nif | bs34/LE | 46797 | fffee4a28d26ade64e3f648d71dcb6763db75d9f88a5252a105ce216bc9ef248 | AABB on the root |
| 40 | meshes/landscape/lod/wastelandnv/blocks/wastelandnv.level4.x-16.y-28.nif | bs34/BE | 98285 | fffc9a94330237b0de9637722dbf155b4096538b693e0d7addbae71edb85aafe | AABB on the root (BE) |
| 41 | meshes/lights/strobe01.nif | bs34/LE | 6560 | a102eaaf149bb10a69c634ea225e4c00e990702dcc16fdbbf1ad1457d5b9d9c0 | AttachLight; bit 5 |
| 42 | meshes/markers/furnituremarker23.nif | bs34/BE | 39040 | 51c66c215e95dac75f1dd1c3c8ca140e274ff03cf13828200809e5e592e373fd | ID 23 (other); zero offset; MarkerSource/Target |
| 43 | meshes/markers/furnituremarker23.nif | bs34/LE | 66309 | 3514f6d7acf613bfdcff61f497f6eb02515b2e8174414f8c64335c5603570194 | same, LE |
| 44 | meshes/nvdlc01/creatures/ghosts/nvdlc01_ghostbreathe.nif | bs34/LE | 12125 | f062aa65b83c8efe81e17908c7860419c247ff7a1fbabe48bcac3e692de3bd36 | HeadTrack on an NiNode root; Prn; keep keys |
| 45 | meshes/nvdlc04/armor/markedmen/nvdlc04markedmenfacelessgo.nif | bs34/LE | 84104 | cde531f6369a7202e7158c2791b7959c71fb1335b24900f00cffc3699af706a5 | HeadTrack on the root (LE) |
| 46 | meshes/nvdlc04/effects/nvdlc04_wastelandnukeexp.nif | bs34/LE | 80703 | fb1c9bee9182ae4b7b68eb4a1da7b8004a42c2063abb62ae9786be43eb2d1b85 | BlastRadiusNode; EditorMarker; BSOrderedNode (LE) |
| 47 | meshes/nvdlc04/weapons/hand2hand/nvdlc04industrialhand.nif | bs34/LE | 457566 | c47a1d650e3afe3aba721e716fcbfed1726afbec2adf3eade86b3d1117aab8f4 | DVPG 3 blocks on an NiNode root; Prn |
| 48 | meshes/nvdlc05/weapons/2handmelee/nvdlc05weapnvbaseballbatcustom3.nif | bs34/LE | 45073 | a921bc4424281c8363f9c28eba5b802eaef03da35b05ba47201e102010d2f8f9 | DVPG 1 block; DecalPlacementVectorGroup; Weapon |
| 49 | meshes/projectiles/libertyprimeprojectile.nif | bs34/BE | 11332 | 569b8333f29860353d75b4f792cc0eca2b20880cec33c4fee6ad2f1f7454d24e | BSWArray |
| 50 | meshes/projectiles/libertyprimeprojectile.nif | bs34/LE | 15568 | b637d6a59404bf653df758552c2057e576f1da4272ffce41cffadb0d097170db | BSWArray (LE) |
| 51 | meshes/triggers/trigplayerwall02.nif | bs21/LE | 8758 | f49a10db1b388645ef5bf7a364416844a387eed8a17af661deb01223fb120939 | EditorMarker at BS 21 |
| 52 | meshes/vehicles/bf1anim01.nif | bs34/LE | 976811 | 66d3eaa7291bc9708dff0951b851f61d00f6e3b074dbaead9069b45dc2fb2e4c | addon nodes; AttachSound; EditorMarker; ModelSwapNode |
| 53 | meshes/vehicles/bushulk01.nif | bs34/LE | 413163 | 1d5614853efe302590b671720f780794f4797c477f01e29e300a41aab0b3c8f2 | nested addon nodes, flags 1 |
| 54 | meshes/vehicles/truckhulk02.nif | bs34/BE | 317932 | f74430fef958b24563fc785720d7ebd3ced2a208c45c03dd61416ae04b43d022 | nested addon node (BE) |
| 55 | meshes/water_placeable/waterp1x3.nif | bs34/BE | 1682 | ee639d70216f9e9c9a0620e1ee6c79e5d4b5d070a2e6a392a086096a1e889261 | AABB on a non-root node |
| 56 | meshes/water_placeable/waterp1x3.nif | bs34/LE | 1518 | ed27b14b3242c9f4c1dd77196f960d245c7dba27a27177800d2fdf5eaa544b8e | same, LE |
| 57 | meshes/weapons/1handmelee/1stpersonstraightrazor.nif | bs34/LE | 43470 | facb4a340f34c7217efb359390e3ff78613c56ca8eff3ecab2bd99feffc76b79 | DVPG 3 blocks; Prn |
| 58 | meshes/weapons/1handmelee/chineseofficersword.nif | bs34/BE | 73482 | f08f29089630c3bf71929c2dc9daf02f3f637ead50c4c436c21fc8f175e6c2c3 | DVPG 3 blocks (BE) |
| 59 | meshes/weapons/1handminedrop/c4.nif | bs34/BE | 80129 | 87ee36a9e2dcbc51ada37c20bd49d30bbcb51625e4abd16613a51775ac186d9a | ##LightOn |
| 60 | meshes/weapons/1handminedrop/c4.nif | bs34/LE | 117378 | 3b08a1e246d42e2bbab7f642330e72ad0e8c2970270875001ca41a523efb0770 | ##LightOn, ##LightOff |
| 61 | meshes/weapons/1handpistol/10mmpistolallmods.nif | bs34/BE | 118808 | b8f4f7d3681052f87e82393a468353f2f4aaa320c5a76fd17941dffb5b76568b | ProjectileNode; ##SightingNode; LaserSight; Prn |
| 62 | meshes/weapons/1handpistol/10mmpistollasersight.nif | bs34/LE | 166576 | be5ea7ae19b2c29861cf6e4823e8b32121a3094498b15be4c5b287a17662ff56 | same set (LE) |
| 63 | meshes/weapons/1handpistol/dartgun.nif | bs34/LE | 259221 | b6776e9084f28457216596eb855626fbacf8625bd6399363db9c0256091932cc | ##NifRound; ProjectileNode |
| 64 | meshes/weapons/2handhandle/lasergatlingfocusopticscfframe.nif | bs34/BE | 337595 | e5b66f779ac6d74c93156ee8f07390bdd080bbdc0f1810f60d62fd17a4c8186c | ##ProjectileNode; Backpack |
| 65 | meshes/weapons/2handhandle/lasergatlingfocusopticscfframe.nif | bs34/LE | 551107 | c3628a9f1682f74b5767cf55054dab9d010b5c9d50b704a88076fe72e7e6d167 | same, LE |
| 66 | meshes/weapons/2handlauncher/fatman.nif | bs34/BE | 250279 | c6c975c7f9f22db5dc38fce9865281b8c29df3135aa07194eb733006162ee27f | ##NifRound (BE) |
| 67 | meshes/weapons/hand2hand/bladedguantlet.nif | bs34/BE | 111344 | d3886938188b63a8fc1d7c8a44c2e14e6628815b0c4968d7f39fecc43f048d81 | DVPG 1 block on an NiNode root |
| 68 | meshes/weapons/hand2hand/bladedguantlet2.nif | bs34/LE | 193747 | e923a132248ccc4feffbd7f7c60c89a86eb637f66151c7f35b603b44462afdf4 | same (LE) |

Every pick's item list and every census copy of its bytes are in `markers_cover.json`. Synthetic fixtures must pin what no retail file carries: BSInvMarker and
BSFurnitureMarkerNode (Skyrim layouts: heading float, animation type, entry flags), BSMultiBoundOBB, a negative
orientation word (the engine's normalization path), a furniture position whose two refs differ, and an `EditorMarker:1`.

## 11. Open items

1. The ADDN lookup by BSValueNode Value (section 6) and the semantics of BSValueNode flags were not read.
2. `MarkerSource`/`MarkerTarget`, `EntryPoint` and `Sound Marker` have no consumer in this X360 build; the PC was not
   searched for their FixedStrings globals' users.
3. The PC equivalents of the X360 consumer list were located only for the furniture and tag readers (`pc_markers.txt`,
   `pc_furniture.txt`).
4. UPB's one PC reference (0x4AE250) and its meaning for `BSPriority#N#` were not read.
