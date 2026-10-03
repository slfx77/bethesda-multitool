# NiLight census and engine reading (cut 2, measured 2026-10-03)

Population: every record of the cut-1a census (`C:/dev/Multitool-worktrees/bmt-material-preparation-20260912/TestOutput/cut1a-cover2-20260923/*.jsonl`,
96,694 records) whose block-type table lists an NiLight-family block or a light controller: **218 census records, 156
distinct SHA-256** (FNV loose 64, FNV Steam 42, X360 42, PS3 42, FO3 28; keys bs34/LE 85 files, bs34/BE 71 files).
Light blocks in the 156 distinct files: **271 NiPointLight and 40 NiAmbientLight**; 421 and 49 over census records.
Light controllers: **43 NiLightColorController and 7 NiLightDimmerController** (52 and 8 over records). The census
holds **no** NiDirectionalLight, NiSpotLight, NiLightIntensityController, NiLightRadiusController or NiTextureEffect
(Measured: `measure/census_types.txt`).

Walk: every one of the 59,860 distinct SHA-256 of the census was re-read from its archive and walked once (the lights
are a by-product of the full walk that cut2-markers-census-20261003.md also uses): 53,992 from the six archive sources and 5,868 loose
records from the Steam DLC and patch archives whose bytes reproduce the census SHA-256 (LonesomeRoad 1,790,
OldWorldBlues 1,685, HonestHearts 1,069, DeadMoney 1,068, GunRunnersArsenal 163, Update.bsa 79, the four packs 14; the
census's loose directory holds one file today); the other 36,834 census records are byte-identical copies of walked
files (17,395 in the archive sources, 19,439 loose); 0 records not reproduced, 0 anomalies, 0 walk errors, 3 declined
keys (3.3.0.13, 4.2.1.0, 20.0.0.4 scene graph; none holds a light). The independent byte
re-read of every light tail (dimmer, three colors, attenuation) agrees with the probe on 311/311 lights (Measured:
`measure/lm_walk.log`, `measure/lm_lights.jsonl`).

Rules obeyed: read-only; Python one process at a time (peak working set 256 MB in the walk, `lm_walk.stdout.txt`); no
build, no dotnet, no BMT executable, no Blender, no Ghidra, no game launch, no git write; writes only under this
directory. The walk imports the probe's own parsers (`tools/scripts/nif_feature_probe.py`, sha256
`53eb5952ddaf236d0bd5e5f2faf7e0802ae9ab4bb34246574c5e82baa173c25f`, scope `cut1b`, payloads on for light files).
Engine reading: the FNV PC runtime image (`fnv-runtime-dump-20260927/FalloutNV_runtime_image.bin`, image base
0x400000, capstone x86) and the X360 MemDebug build, whose PE (`Fallout_Release_MemDebug.exe`, machine 0x1F2, image
base 0x82000000) sits unencrypted beside its PDB, so named PowerPC listings were read with capstone PPC
(`measure/x360_disasm.py`; VA = 0x82250000 + section-4 offset).

Receipts (all under `TestOutput/cut2-lights-markers-20261003/measure/` (local receipts, gitignored)): `census_types.py/.txt`; `lm_walk.py` (+ `memguard.py`) -> `lm_lights.jsonl`,
`lm_files.jsonl`, `lm_copies.jsonl`, `lm_walk.log`; `lm_tab_lights.py` -> `tables_lights.md`, `lights_files.csv`;
`esm_models.py` -> `esm_models.json` (which master records name each .nif); `ligh_findlight.py/.txt`; `lm_cover.py` ->
`lights_cover.json`, `cover.log`; PC: `pc_lights.py/.txt`, `pc_light_ctrl_update.py/.txt`, `pc_light_rtti_xrefs.py/.txt`,
`rt_strings.py/.tsv`; X360: `pdb_commands.txt`, `pdb_light_*.txt`, `pdb_dynamiceffect_fieldlist.txt`,
`x360_light_loadbinary.txt`, `x360_light_engine.txt`, `x360_ligh_gendynamic.txt`, `x360_ligh_findlight.txt`,
`x360_light_callers.txt`, `x360_findlight_callers.txt`, `x360_light_rtti_xrefs.txt`, `x360_shader_lights.txt`,
`x360_misc_light.txt`, `x360_light_updateworld.txt`, `x360_axis_convention.txt`, `x360_lookup_helper.txt`.

## 1. The blocks: layout and engine reading

nif.xml (`src/BethesdaMultitool/Core/Formats/Nif/nif.xml`) at 20.2.0.7: `NiDynamicEffect` (9285) adds Switch State
(bool, since 10.1.0.106), Num Affected Nodes and Affected Nodes (`Ptr<NiNode>` list, since 10.1.0.0); `NiLight` (9316)
adds Dimmer (float, default 1.0, "scales the overall brightness of all light components"), Ambient Color, Diffuse Color,
Specular Color (Color3); `NiPointLight` (11464) adds Constant, Linear (default 1.0), Quadratic Attenuation;
`NiSpotLight` (12279) adds Outer Spot Angle, Inner Spot Angle (since 20.2.0.5), Exponent (default 1.0);
`NiAmbientLight` (10142) and `NiDirectionalLight` (10676) add nothing. Light flags default to 0x8000E at FO3 streams
(9191-9193). Controllers: `NiLightColorController` (9762, Target Color `LightColor`: 0 LC_DIFFUSE, 1 LC_AMBIENT, enum
4703), `NiLightDimmerController` (9726), `NiLightIntensityController` (12050, "Unknown controller"),
`NiLightRadiusController` (18730, FO4/FO76 only). Read.

**FNV PC 1.4.0.525 (Read: `pc_lights.txt`).** RTTI vtables: NiDynamicEffect 0x109C174, NiLight 0x109CE4C, NiPointLight
0x109DD0C, NiSpotLight 0x10A01CC, NiAmbientLight 0x10A12CC, NiDirectionalLight 0x109D7B4, NiLightColorController
0x1098DD4, NiLightDimmerController 0x1098CCC. Slot 0x13 (LoadBinary):

| class | LoadBinary | engine reading, in order | nif.xml |
|---|---|---|---|
| NiDynamicEffect | 0xA68EA0 | NiAVObject::LoadBinary 0xA5A510; if version >= 0x0A010066 (10.1.0.102): 1 byte, `setne` -> +0x9C (m_bOn); if version < 4.1.0.0: count + legacy pointers; if version >= 0x0A00010E (10.0.1.14): 0xA64670 = count + that many link IDs (the affected-node list) | same fields; thresholds 10.1.0.106 / 10.1.0.0 |
| NiLight | 0xA72080 | parent; 4 bytes -> +0xC4 (dimmer); NiColor::LoadBinary 0xA59BE0 -> +0xC8 ambient, +0xD4 diffuse, +0xE0 specular | same order |
| NiPointLight | 0xA7D840 | parent; 4 bytes each -> +0xF0, +0xF4, +0xF8 (constant, linear, quadratic) | same order |
| NiSpotLight | 0xA94E40 | parent; 4 bytes -> +0x108 (outer); if version >= 20.2.0.5: 4 bytes -> +0x10C (inner); 4 bytes -> +0x110 (exponent) | same |
| NiAmbientLight, NiDirectionalLight | 0xA75C00 (shared) | `jmp` NiLight::LoadBinary | no own fields |
| NiLightColorController | 0xA4D530 | parent 0xA57C70; if version < 10.0.1.2: flags = (controller flags >> 5) & 0x3F; else 2 bytes -> +0x38 (m_uFlags, bit 0 = ambient); if version < 10.1.0.104: one link ID (old data ref) | Target Color since 10.1.0.0, Data until 10.1.0.103 |
| NiLightDimmerController | 0xA4CF40 | `jmp` parent (no own fields) | same |

**X360 cross-check (Read: `pdb_light_fieldlists.txt`, `pdb_dynamiceffect_fieldlist.txt`, `x360_light_loadbinary.txt`).**
PDB members: NiDynamicEffect (240 bytes) m_bOn +192, m_ucEffectType +193, m_iIndex +196, m_kAffectedNodeList +208,
m_kUnaffectedNodeList +220; NiLight (288) m_fDimmer +240, m_kAmb +244, m_kDiff +256, m_kSpec +268,
m_pvRendererData +280; NiPointLight (304) m_fAtten0 +288, m_fAtten1 +292, m_fAtten2 +296; NiSpotLight (336)
m_kWorldDir +304, m_fOuterSpotAngle +316, m_fInnerSpotAngle +320, m_fSpotExponent +324; NiDirectionalLight (304)
m_kWorldDir +288. The PPC LoadBinary functions (`NiDynamicEffect::LoadBinary` [0004:00BEF5C8], `NiLight::LoadBinary`
[0004:00BFF268], `NiPointLight::LoadBinary` [0004:00C14570], `NiSpotLight::LoadBinary` [0004:00C54728],
`NiAmbientLight::LoadBinary` = `NiDirectionalLight::LoadBinary` [0004:00C050A8], `NiLightColorController::LoadBinary`
[0004:00B6D250]) store into exactly these members in the same order with the same version tests. The PC members sit
36 bytes lower (PC NiAVObject is 0x9C bytes, X360 192) and keep the X360 order, so file order = member order =
nif.xml order on both platforms; Atten0/1/2 are constant/linear/quadratic.

## 2. Field census (light blocks in the 156 distinct files; `tables_lights.md` section 2)

| field | NiPointLight (271) | NiAmbientLight (40) |
|---|---|---|
| NiAVObject flags | 0x8000E x258, 0x80006 x10 (`nvdlc04_silo-elevator-shaft_lights*`), 0x80010 x3 (`terminalinterface01.nif` LE); hidden bit 0 set on none | 0x8000E x40 |
| Switch State (m_bOn) | 1 x268, **0 x3** (`dlcpitt_cauldron01.nif`, all three keys) | 1 x40 |
| affected nodes / extra data / properties / collision | 0 / 0 / 0 / null on all | same |
| scale | 1.0 | 1.0 |
| local rotation | `[[0,1,0],[0,0,-1],[-1,0,0]]` (file order) on **271/271** | identity 40/40 |
| local translation | zero 266, non-zero 5 (`vaultemergencylight01.nif` (-42.05, 53.775, -0.354); four 1e-8 residues on `fxwashelvtrshaftlight01.nif`) | zero 40/40 |
| name | null 170, object0 51, object1 13, object2 11, object3 11, object4 6, object5 6, Omni01 3 | null 24, object1 8, object0 6, object2 2 |
| Dimmer | 19 values: 1.0 (3F800000) x81, 2.016 (40010625) x45, 0.5 x29, 0.25 x26, 0.75 x24, 1.6 x16, 2.37 x6, 3.0 x6, 4.0 x6, 2.0 x6, 1.5 x6, 1.4 x4, 0.9999 (3F7FF972) x4, 0.8 x3, 2.5 x2, 2.2 x2, 1.2 x2, 0.3 x2, 0.2 x1. **>1 on 101, <1 on 89** | 1.0 x40 |
| Ambient Color | (0,0,0) on 271/271 | 4 values: 0.988235 grey (3F7CFCFE) x22, (0.003922, 0.031373, 0.047059) x7, 0.078431 grey x7, (1,1,1) x4 |
| Diffuse Color | 36 values in [0, 1]; (0,0,0) x24; **(0, -0.001541, -0.001541)** (BAC9EF00) x4 (`nukacolavendlightblink.nif`) | (0,0,0) x40 |
| Specular Color | **bit-identical to Diffuse on 271/271** | (0,0,0) x40 |
| Attenuation (c, l, q) | **(1, 0, 0) x268**; (0, 0.02, 0) (3CA3D70A) x3 (`dlcpitt_cauldron01.nif`) | n/a |
| dimmer x max(diffuse) | > 1 on 49 | n/a |

Every color component is <= 1; the only negative values are the 4 tiny diffuse components above. Measured:
`tables_lights.md` section 2 (every value with its binary32 bits).

## 3. Placement (`tables_lights.md` section 3)

- **Every light is an ordinary child.** 311/311 have exactly one parent through a `children` list (NiPointLight under
  NiNode 271; NiAmbientLight under BSFadeNode 14, NiNode 26); none is a footer root; the root is a BSFadeNode in all
  156 files. Depth below the root: point 2 x63, 3 x101, 4 x96, 5 x8, 6 x3; ambient 1 x14, 2 x26. Measured.
- **No effect scoping exists in the corpus.** 0 of the 156 files has a non-empty NiNode `effects` list and 0 of the 311
  lights has an affected node. Measured. So BMT's children-only node walk (`NifModelNodeReader.cs:3-20`) reaches every
  light, and a scope field has no retail value to carry.
- Referrers: the parent's `children`, `NiDefaultAVObjectPalette.objs[].avObject` (219 point and 26 ambient lights; the
  BE files carry null own names, so the palette supplies the name, as for cameras), and `target` of the 50 light
  controllers. Nothing else references a light. Measured.
- Point-light basis: the local rotation `[[0,1,0],[0,0,-1],[-1,0,0]]` on 271/271 is the exporter's basis for an omni
  helper; for a point light orientation has no visual effect, so it only matters for consistent node transforms. Parent
  names show the 3ds Max origin (`Omni01` x41, `Omni02` x30, `Omni03` x26, `Key`, `Rim01`, `Fill01`). Measured.
- LE/BE twins: 38 of 39 multi-file paths carry bit-identical light fields; the one difference,
  `terminals/playerfacelights01.nif`, is FO3 content against FNV content (FO3: three dimmer-3.0 lights with other
  colors), not a platform change. Measured (`tables_lights.md` section 6).

## 4. Light controllers (`tables_lights.md` section 4)

- All 50 controllers target an **NiPointLight**; NiLightColorController Target Color = **DIFFUSE 43/43**; flags 0x6C
  (cycle CLAMP, active, manager-controlled, bit 6 set) 50/50, frequency 1, phase 0. Their own interpolators are blend interpolators
  (NiBlendPoint3Interpolator 43, NiBlendFloatInterpolator 7); the keys live in the NiControllerManager's sequences.
  Measured.
- Sequence controlled blocks that drive a light: color 65 (LOOP 36, CLAMP 29) as NiPoint3Interpolator + NiPosData, dimmer
  11 (LOOP 7, CLAMP 4) as NiFloatInterpolator + NiFloatData, all **QUADRATIC (Hermite)** keys, static value -FLT_MAX
  (the "use the data" sentinel) everywhere, 2 to 54 keys. Color key values span **[-0.001541, 1.0]**; dimmer key values
  span **[0.2, 3.5]** (`nvdlc03_forbiddenzonelight01off.nif`). Controller start times include -0.033333 (8 blocks,
  `fxlightelectricarc01/02.nif`), 46.666668 (`ppurityfxtankfog01.nif`) and 40.0 (`nvdlc04_rockslidelightanim.nif`).
  Sequence names: Idle, SpecialIdle, Forward, Backward, Left, and the casino/terminal sets. Measured.

**Engine (Read: PC `pc_light_ctrl_update.txt`; X360 `x360_light_engine.txt`).**
- `NiLightColorController::Update` (PC vtable slot 0x25 = 0xA4D240; X360 [0004:00B6CC30]): after the time test and
  `interpolator->Update`, each component is **clamped to [0, 1]** (PC `fldz`/`fld1` compares; X360 constants 0.0 at
  0x82000FA0 and 1.0 at 0x82001AFC); the target is `DynamicCast<NiLight>`; if `m_uFlags & 1` (ambient) the ambient
  color takes the value and the diffuse color is set to `NiColor::BLACK`, otherwise the diffuse takes the value and the
  ambient is set to BLACK; each write bumps the light's revision ID.
- `NiLightDimmerController::Update` (PC 0xA4CFA0; X360 [0004:00B6C728]): writes the interpolated float into the dimmer
  (PC +0xC4, X360 +0xF0) **unclamped** and bumps the revision.

## 5. Who consumes the NIF lights (roles)

Roles come from the master records that name each file (`esm_models.py` over the FNV Steam master and DLC masters and
the FO3 Steam master and DLC masters) and from interface paths hardcoded in the runtime image (`rt_strings.tsv`): eight
light-bearing interface meshes are literal strings there (`Meshes\Terminals\LockInterface01.NIF`,
`Terminals\TerminalInterface01.NIF`, `Meshes\Terminals\PlayerFaceLights01.NIF`, `Babybook02`, `BarberInterface01`,
`PlasticSurgeryInterface01`, `NV_reflectron_UI`, `NV_Caravan-Table`). Measured.

| consumer | distinct files | lights | engine path (Read) |
|---|---|---|---|
| LIGH record (light meshes) | 66 | 66 point (45 controlled), 12 ambient | `TESObjectLIGH::GenDynamic` |
| CSNO record (casino tables) | 41 | 133 point | menu code, `ShadowSceneNode::AddAllLightsFromNode_Recurse` |
| interface mesh hardcoded in the runtime image | 21 | 51 point, 7 ambient | same menu path |
| ACTI only (`racesexinterface01.nif`) | 2 | 6 point | `FORenderedMenuRaceSex` (same menu path) |
| no master record, not hardcoded (`nv_reflectron*`, `nv_blackjack-tablet`, `lamplightnetspherelight`) | 6 | 15 point, 1 ambient | not established |
| STAT only (lamplight chandeliers, `*off` lamps, `nvdlc04urockectsilo`) | 16 | 16 ambient | none: never added (below) |
| MSTT only (`dlc03ppurityfxtankrun`, `nvdlc04urockectsiloms`) | 4 | 4 ambient | none: never added |

**Menu path (Read: X360 `x360_light_engine.txt`, `x360_light_callers.txt`; PC `pc_light_rtti_xrefs.txt`).**
`ShadowSceneNode::AddAllLightsFromNode_Recurse(node, radius)` (X360 [0004:007F7FB0]; PC 0xB5CA70, `ret 8`) walks the
children: nodes recurse; an NiLight-kind child is passed to `AddLight(light, 1)`, updated, and **if it is an
NiPointLight its specular color is overwritten with (radius, 0, 0)** (PC: `mov [eax+0xE0], radius`, 0.0 to +0xE4/+0xE8;
X360 stores to +0x10C..+0x114) and its revision bumped. Its only callers are 3D menus: BlackJackMenu, CaravanMenu,
HUDMainMenu, LockPickMenu, LoveTesterMenu, RouletteMenu, SlotMachineMenu, SPECIALBookMenu, FORenderedMenuRaceSex,
FORenderedTerminal (12 direct call sites plus its own recursion). `ShadowSceneNode::AddLight` (X360 [0004:007F7DF0]; PC 0xB5C940) **returns 0 unless
`GetRTTI()` is exactly NiDirectionalLight or exactly NiPointLight**: NiAmbientLight and NiSpotLight are never added.
INI candidates for the radius argument are `fScreenLightRadius:InterfaceFX` and `fScreenLightRadius:RenderedTerminal`
(runtime strings; Assumed, the call-site arguments were not traced).

**LIGH path (Read: `x360_ligh_gendynamic.txt`, `x360_ligh_findlight.txt`, `x360_fixedstrings_xrefs.txt`).**
`TESObjectLIGH::GenDynamic` [0004:000FC288] looks up the node named by `FixedStrings::pAttachLight` ("AttachLight")
through GetObjectByName, searches that node (or the root when absent) with `FindLight` [0004:000FC0F0] (depth-first in
child order, first NiLight-kind child), and creates and attaches a new NiPointLight when none is found. It then
**overwrites** the light: ambient := `NiColor::BLACK`; diffuse := the LIGH color (negated for negative lights);
specular := (r, r, r) with r the LIGH radius or `TESObjectREFR::GetRadius`; attenuation through `SetLightAttenuation`
[0004:000FBD20] from the `[LightAttenuation]` INI settings (`fConstantValue`, `fLinearValue`, `fQuadraticValue`,
`uLinearMethod`, `uQuadraticMethod`, `fLinearRadiusMult`, `fQuadraticRadiusMult`, `bUseLinear`, `bUseQuadratic`,
`bOutQuadInLin`; runtime strings); dimmer := the LIGH fade value; then `ShadowSceneNode::AddLight`. Emulated on the
corpus, FindLight returns an **NiPointLight in 66/66** LIGH files (29 under an AttachLight node, 37 at the root; the
12 ambient lights are never found first) (Measured: `ligh_findlight.txt`). The NIF's own NiLightColorController and
NiLightDimmerController keep running on that light, so the authored animation still drives the LIGH-colored light's
diffuse and dimmer (Assumed: update order after GenDynamic not traced).

So in game the authored NIF values reach the screen only on the menu path, and there only dimmer and diffuse (the
radius comes from the caller); on the LIGH path every static light field is replaced and only the animation survives;
STAT/MSTT-only lights (all ambient) do nothing.

## 6. What the engine does with each field

| field | engine use | evidence |
|---|---|---|
| Dimmer | `BSShaderLightingProperty::SetLight` dispatches on one renderer state value to `SetPointLight3x` / `SetDirectionalLight3x`, else to `SetLight1x2x` (not read). In `SetPointLight3x`, with its float argument f: f < 1 gives the constant `NiColorA::BLACK`; otherwise light color = diffuse x dimmer x f x ShadowSceneLight.fLODDimmer (+0xD0), alpha = fShadowLODDimmer (+0xD4), and the dimmer is first **clamped to at most 1 unless `BSShaderManager::bHDR`** is set (X360 data byte 0x8325B095, initial value 1). LIGH path: replaced by the LIGH fade. | Read: `SetLight` [0004:0080F680], `SetPointLight3x` [0004:0080F500] (`x360_shader_lights.txt`); names from globals.txt [0007:0004AC95], [0007:001174F8] and the ShadowSceneLight field list |
| Diffuse | the light color `SetPointLight3x` hands to `Lighting30Shader::SetLight` (constant slots 0x832BB978+0x150 color, +0x160 position and radius, 32 bytes per light); `ShadowSceneLight::GetLuminanceAtPoint` uses dimmer x diffuse | Read: same listing; `x360_light_engine.txt` |
| Specular | **not a color**: component r is the light **radius**. Read as the radius by `ShadowSceneLight::BoundWithinLightRadius` (distance minus scaled bound radius < spec.r), `GetLuminanceAtPoint` (falloff 1 - clamp(d / spec.r, 0, 1)^2) and the shader constant (position.w = spec.r). Overwritten by both consumers before use. | Read: `x360_light_engine.txt`, `x360_shader_lights.txt` |
| Ambient | not read by the point-light constant setup; GenDynamic and the color controller set it to black; NiAmbientLight blocks are refused by AddLight. ShadowSceneLight records `bAmbientLight` (IsKindOf NiAmbientLight). | Read: SetLight [0004:0083A548], AddLight |
| Attenuation (c, l, q) | **not read** by the light-constant setup (no +0x120..+0x128 load in SetPointLight3x); written for LIGH lights by SetLightAttenuation from INI. Other NiPointLight RTTI users are only Gamebryo's generic `NiD3DShaderConstantMap`, `SetLightAttenuation`, `FORenderedMenu::CreateMenuLight` and the light code above. | Read: `x360_light_rtti_xrefs.txt`, `x360_ligh_gendynamic.txt` |
| Spot angles, exponent | no consumer: NiSpotLight's NiRTTI is referenced only by its own class functions, and AddLight refuses NiSpotLight (exact RTTI). ShadowSceneLight's `fSpotlightFOV`/`fSpotlightFalloff` are separate shadow-spotlight members. | Read: `x360_light_rtti_xrefs.txt`, `pdb_light_fieldlists.txt` |
| Direction (directional, spot) | **local +X**: `NiDirectionalLight::UpdateWorldData` and `NiSpotLight::UpdateWorldData` copy world-rotation column 0 into m_kWorldDir (X360 NiMatrix3 keeps 16-byte columns: `NiMatrix3::GetCol(i)` reads base + 16 i); `NiCamera::GetWorldDirection/UpVector/RightVector` read columns 0/1/2 the same way. | Read: `x360_light_updateworld.txt`, `x360_axis_convention.txt` |
| Switch State (m_bOn) | not read by any function listed here; runtime effect not established | open item |
| Affected-node list, NiNode effects list | the Bethesda path scopes lights by ShadowSceneLight geometry lists (`lGeomList`, `BSShaderLightingProperty::AttachLight`), not by Gamebryo affected nodes; no retail file carries either list | Read: PDB member names; Measured: section 3 |

By-product for the camera team: the X360 listings settle the camera census's open item 2 (look axis): NiCamera looks
along local +X with +Y up and +Z right (columns 0/1/2), Read on X360 (`x360_axis_convention.txt`), PC not read.

## 7. Mapping to glTF and Blender

**KHR_lights_punctual** (Read: https://github.com/KhronosGroup/glTF/tree/main/extensions/2.0/Khronos/KHR_lights_punctual,
README and `schema/light.schema.json`, fetched 2026-10-03): types `directional`, `point`, `spot`; directional and spot
emit along local -Z; point and spot are placed at the node's world location, rotation and scale ignored otherwise;
`color` linear RGB, schema range [0, 1], default [1, 1, 1]; `intensity` >= 0, default 1, **candela (lm/sr) for point
and spot, lux (lm/m^2) for directional**; `range` > 0, point and spot only, "when undefined, range is assumed to be
infinite", within range "attenuation should follow the inverse square law as closely as possible", recommended
`max(min(1 - (d/range)^4, 1), 0) / d^2`, and engines "ignore the light beyond this range"; spot `innerConeAngle`
default 0, >= 0 and < outer, `outerConeAngle` default pi/4, <= pi/2, recommended angular attenuation
`saturate(cd * scale + offset)^2` with `scale = 1/max(0.001, cos(inner) - cos(outer))`; "Light properties are
unaffected by node transforms"; **no ambient type**. The vendored SharpGLTF writes it (`PunctualLight`), but its `Color`
setter **clamps silently to [0, 1]** and `Intensity` to its minimum
(`shared/Multitool.Shared/third_party/SharpGLTF/upstream/src/SharpGLTF.Core/Schema2/PunctualLight.cs:117-131`,
`_Extensions.Nullables.cs:51-59`), so a writer must validate before handing values over. Read.

**Blender** (Read: Blender 5.1's bundled glTF add-on, `scripts/addons_core/io_scene_gltf2/blender/imp/light.py` and
`blender/exp/lights.py`, `light_spots.py`, `blender/com/conversion.py`; docs.blender.org refused the fetch with HTTP
403): light types POINT, SPOT, SUN (and AREA); the importer maps point/spot candela to **W = cd / 683 x 4 pi** (`SPEC`
mode, `PBR_WATTS_TO_LUMENS = 683`), sun lux to W/m^2 = lux / 683, `spot_size = 2 x outer`, `spot_blend = 1 - inner /
outer`, and **ignores `range`** ("# TODO range"); the exporter writes `range` from `use_custom_distance` +
`cutoff_distance` and folds `temperature_color` into `color`. Blender has no ambient light object (the World color is
scene-global). Assumed (recalled, not checked here): Cycles light node trees can build an exact 1/(c + l d + q d^2)
falloff with the Light Falloff node; EEVEE has no light node trees.

| source fact (corpus count) | GLB (KHR_lights_punctual + `multitoolLight`) | Blender package |
|---|---|---|
| point light position (271) | node world location, Exact | light object under the node, Exact |
| point light type (271) | `point`, Exact | POINT, Exact |
| spot / directional (0) | `spot` / `directional`; direction needs the node basis +X -> -Z (child rotation R_y(-90 deg), as the camera census's G), Converted | SPOT / SUN, same basis, Converted |
| ambient light (40) | no carrier: Degraded, exact values in root `multitoolLights` | no light type; World color is scene-global: Degraded |
| diffuse color, all components in [0, 1] (267 of 271; dimmer 0.2 to 4.0, never negative) | color = diffuse, intensity = dimmer x S (S the declared photometric scale): Converted (binary64 rounding); no split by the max component is needed, so color and dimmer tracks map independently | color and energy with the Blender scale: Converted |
| negative diffuse component (4: `nukacolavendlightblink.nif` in four byte versions, X360, PS3 and two PC; dimmer 1.0) | clamped to 0, Approximated, bound 0.001541 x dimmer (= 0.001541) | same |
| dimmer > 1 (101), dimmer x diffuse > 1 (49) | intensity is unbounded: Exact; the game clamps the dimmer to 1 without HDR (Metadata note) | same |
| specular == diffuse (271) | one KHR color drives diffuse and specular: Exact | Exact |
| ambient color of point lights all zero (271) | nothing to carry: Exact | Exact |
| attenuation (1, 0, 0) (268) | KHR has inverse square only: **Degraded, no finite bound** (constant against 1/d^2 differs without bound as d -> 0 or d -> infinity); c, l, q exact in `multitoolLight` | inverse square in EEVEE/Cycles: Degraded (Cycles light-node falloff: Assumed exact) |
| attenuation (0, 0.02, 0) (3) | Degraded, no finite bound (1/(0.02 d) against 1/d^2) | Degraded |
| attenuation (0, 0, q > 0) (0 retail) | intensity / q, inverse square: Converted (intensity scales by f^2 under a unit factor f) | Converted |
| runtime radius (not in the NIF; LIGH or menu supplies it) | `range` = radius x f when a scene reader supplies it; the engine's falloff 1 - (d/r)^2 against KHR's (1 - (d/r)^4)/d^2 has no finite bound near d = 0: Degraded | `cutoff_distance`: Degraded |
| switch state off (3) | no KHR enable flag: definition kept, node attachment omitted, Dropped with reason; value in `multitoolLight` | light object hidden (`hide_render`/`hide_viewport`): Exact |
| spot cone, exponent e (0 retail) | outer/inner half-angles direct if outer <= pi/2; falloff t^e against KHR's t^2: Exact when e = 2 (Assumed D3D9-style spot law), else Approximated with bound max over t in [0,1] of abs(t^e - t^2) | `spot_size`, `spot_blend` by the importer's rule: Approximated |
| affected nodes, effects lists (0 retail) | no scoping: Degraded if present | light linking (Assumed): Converted |
| color controller (43 / 65 sequence blocks), keys in [0, 1] after the engine clamp | KHR_animation_pointer on `.../lights/i/color`, Hermite -> CUBICSPLINE: Converted; keys below 0 (one path, `nukacolavendlightblink.nif`): Approximated, bound 0.001541 | color F-curves with a Limits modifier [0, 1]: Exact |
| dimmer controller (7 / 11), keys up to 3.5 | pointer on `.../intensity` x S: Converted | energy F-curve: Converted |

## 8. Cover (`measure/lights_cover.json`)

Class tuple = (key, light-type multiset, controller set, consumer class), the consumer class as in section 5. Every
file carries exactly one tuple; there are **31 tuples** over the 156 files, a lower bound. Edge items added on top: the
three dimmer classes, dimmer x diffuse > 1, switch state 0, the (0, 0.02, 0) attenuation, flags 0x80006 and 0x80010,
negative diffuse, a translated light, an ambient light directly under the root, depths 5 and 6, a light under an
AttachLight node, palette-named lights with null and with own names, unnamed lights outside a palette, LOOP and CLAMP
light sequences, a negative controller start, dimmer keys above 1, color keys below 0, files with 18 sequences, FO3-only
bytes and files reachable only through DLC or Update archives (56 items in all). The exact minimum (scipy milp/HiGHS,
status Optimal) is **33 files, 2,479,190 bytes**. Pins (SHA-256 of the walked bytes; every census copy of the same bytes
is listed in the JSON):

| # | path | key | bytes | sha256 | tuple / edges |
|---|---|---|---|---|---|
| 1 | meshes/clutter/questitems/monumentlight01.nif | bs34/BE | 3819 | 3fa81c1fee0978e0bd03f044d8d9462eba40b4296f94af6d4acff92f0190ca1f | Point, color+dimmer, LIGH |
| 2 | meshes/clutter/questitems/monumentlight01.nif | bs34/LE | 4055 | fb3f01b32e4669393e9d0940f4a72a703115fb924295482f3f0c039e4de3b618 | Point, color+dimmer, LIGH; own name in palette |
| 3 | meshes/dlc03/effects/dlc03ppurityfxtankrun.nif | bs34/BE | 49926 | f671be1db4620acd8a4c371455feb8f3b7166c9bb5955d0922875adb04889466 | Ambient, MSTT only |
| 4 | meshes/dlc03/effects/dlc03ppurityfxtankrun.nif | bs34/LE | 76652 | 78493f678ba59cef651fd57b55b8354e57aa477c4181fc5473f7e3b9ea1c8e85 | Ambient, MSTT only |
| 5 | meshes/dlcpitt/clutter/cauldron/dlcpitt_cauldron01.nif | bs34/BE | 148967 | 9ebc66e63ef4f3906c70aec7a226bcb4de04bae47db5fc509185a5d3bb794be8 | Point, LIGH; (0, 0.02, 0); switch 0; depth 6; dimmer > 1 |
| 6 | meshes/dungeons/caves/lamplight/lamplightchandelier.nif | bs34/BE | 96976 | 80c82b1df6ed81d779d8e9bef65165cfae8211b71acd31f655f91917d8724c01 | Ambient, STAT only |
| 7 | meshes/dungeons/caves/lamplight/lamplightcool.nif | bs34/LE | 4087 | dac917add7aae9e23f2d6aeaca2d89e750d6e1dfb7cbdaa73ba3f9996fa5ad06 | Ambient+Point, color, LIGH; FO3-only |
| 8 | meshes/dungeons/caves/lamplight/lamplightnetspherelight.nif | bs34/LE | 54906 | cea1e220e4dc241782864ca537e8bec8518f64c3872a34c7600057a7347f3e02 | Ambient, no record; ambient under the root; FO3-only |
| 9 | meshes/dungeons/caves/lamplight/lamplightspherelight.nif | bs34/LE | 57655 | e2b85de973523c26d5626ac22605eac8c51f59a5ad7c33d8afb9c7ec64e9378f | Ambient, STAT only; FO3-only |
| 10 | meshes/dungeons/caves/lamplight/lamplightwarm.nif | bs34/BE | 3602 | b233f86f567d218131c1b76cd8c51218fd183a72f856feae910c7c56e2837223 | Ambient+Point, color, LIGH |
| 11 | meshes/dungeons/vault/lights/vaultemergencylight01.nif | bs34/LE | 3844 | f082b231c3c5559fee55029707d91aa93400472f959565c0a990aedda1b767f6 | Point, LIGH; translated light; FO3-only |
| 12 | meshes/lights/fxlightelectricarc01.nif | bs34/BE | 8697 | f0cf53fde530bcf57349e5cc232e5776427385d016cd6969720aeadbaef7f666 | Point, color, LIGH; negative controller start |
| 13 | meshes/lights/nukacolavendlightblink.nif | bs34/LE | 10276 | e6ed3e3b800ad07b7978af1092f3576cc5013cc91472c3c352d44a327fad8b3b | Point, color, LIGH; negative diffuse; color keys < 0; under AttachLight |
| 14 | meshes/lights/strobe01.nif | bs34/LE | 6560 | a102eaaf149bb10a69c634ea225e4c00e990702dcc16fdbbf1ad1457d5b9d9c0 | Point, color, LIGH; depth 5; under AttachLight |
| 15 | meshes/nvdlc03/dungeons/forbiddenzone/nvdlc03_forbiddenzonelight01.nif | bs34/LE | 4445 | 9dfb0d50ec971e71afa7a00d45afd83074b3b135fd1726081ac1510e0d2067a1 | Point, dimmer, LIGH; LOOP and CLAMP; DLC archive only |
| 16 | meshes/nvdlc04/dungeons/silo/silo_elevator/nvdlc04_silo-elevator-shaft_lights06.nif | bs34/LE | 24345 | fc0c3afdef2dc3ad6f7c9168baaacd86e78bfa6071675914b3bfa829b15c0c5b | Point, no controller, LIGH; flags 0x80006; DLC archive only |
| 17 | meshes/nvdlc04/dungeons/utemple/nvdlc04_rocketsilo-light.nif | bs34/LE | 8548 | 7a46dae7579463904858b4a96c82cfc4eeb11bca42ba64df77f3eeef14cb2eaf | Ambient+Point, color+dimmer, LIGH; dimmer keys > 1 |
| 18 | meshes/terminals/babybook02.nif | bs34/BE | 157418 | 6cc0f2090ea49a74bf22f3e87bb278e30adf72fefba7d08e8bb083fec34e1191 | Point, hardcoded interface; 18 sequences |
| 19 | meshes/terminals/babybook02.nif | bs34/LE | 152379 | e16950b57bb70124e4fac8e18f8172a0e7a2055489522d4048b732e31f6b09f9 | Point, hardcoded interface; 18 sequences |
| 20 | meshes/terminals/barberinterface01.nif | bs34/BE | 41735 | 584ff032d04f608488b811ed1d8c73d923d33841953612b49cf99a8f05356144 | 3 Point, hardcoded interface |
| 21 | meshes/terminals/lockinterface01.nif | bs34/BE | 36799 | b9b3e13615fb1680a27d0dd5ccaa8ef853b93f0c77dbb6853b25f15837ccf1d4 | Ambient+2 Point, hardcoded interface |
| 22 | meshes/terminals/lockinterface01.nif | bs34/LE | 55730 | 779c1ec0d44386c62fc84e388683f2d7e9c8ea95d3d0d75bdbc177f73ce84212 | Ambient+2 Point, hardcoded interface; FO3-only |
| 23 | meshes/terminals/nv_blackjack/nv_blackjack-tableg.nif | bs34/BE | 148994 | e74e265c8cd305226a791f70fa1e4fe5f483338be73ad4a23bad0bb76aa4d62c | 3 Point, CSNO |
| 24 | meshes/terminals/nv_blackjack/nv_blackjack-tableg.nif | bs34/LE | 244594 | f68d074c434d175391fd61fad8abd40ced13a0e7b9f7a20fe9616b31bc0a76da | 3 Point, CSNO |
| 25 | meshes/terminals/nv_blackjack/nv_blackjack-tablet.nif | bs34/LE | 244197 | e615d75c4fafd3bb133f15facfe1145e750b8615d6b15715f572de8cfa2a9dc7 | 3 Point, no record |
| 26 | meshes/terminals/nv_reflectron_ani.nif | bs34/BE | 89218 | 586d2ad680a581cfa00eda6a2afce9446f4da0d82623b0f71d40e0a95747d8cf | 3 Point, no record |
| 27 | meshes/terminals/nv_slotmachine/nv_slotmachine-minigame-generic.nif | bs34/LE | 369420 | 9cf193425235f7dcace84e839335a364e9cf148a74a7bde156f5eaed30d91541 | 4 Point, CSNO |
| 28 | meshes/terminals/nv_slotmachine/nv_slotmachine-minigame-gom.nif | bs34/BE | 235935 | d51da36f31df36f8c3ac8b826ad9130a4222a44944d1508d42f14d36b437a66d | 4 Point, CSNO |
| 29 | meshes/terminals/playerfacelights01.nif | bs34/BE | 1240 | 00641817a579d6d56f54d277397c0ef4fe409763ae2aeb037267b3ffe3cd286e | Ambient+3 Point, hardcoded interface; ambient under the root |
| 30 | meshes/terminals/playerfacelights01.nif | bs34/LE | 1288 | 90696c231d844649dd9343154e15f17e863fe93a5c9cdc9f2e44bd210ad5d1c9 | Ambient+3 Point, hardcoded interface |
| 31 | meshes/terminals/racesexinterface01.nif | bs34/BE | 41396 | 88e302469598dcf4a4197091c9ea71b1a11f5535b8ce89d5369b174b2c9dcd41 | 3 Point, ACTI only |
| 32 | meshes/terminals/racesexinterface01.nif | bs34/LE | 61420 | e1de4850e83a46d194b025ff00053495697c68834f0cdd95ba4f941ee10e187d | 3 Point, ACTI only |
| 33 | meshes/terminals/terminalinterface01.nif | bs34/LE | 30067 | e9e55d5a550d7fc9437b259035da3760b5efb292bb9e909425e1d48390f2fc6f | 3 Point, hardcoded interface; flags 0x80010 |

Synthetic fixtures must pin what no retail file carries: NiSpotLight (both angles, exponent other than 1 and 2),
NiDirectionalLight (direction through a rotated node), a non-empty affected-node list and NiNode effects list, an
attenuation of (0, 0, q), an ambient-targeting NiLightColorController, a negative dimmer, and a hidden (flag bit 0) light.

## 9. What the reader can do with this (cut 2 mapping, for the design's light row)

- Today (Read: `NifModelNodeReader.cs:319-338`, `NifModelCoverage.cs:158, 373-375`, `NifModelAnimationCoverage.cs:177-180`):
  each light is a SceneNode with Role Helper and its transform kept; the block is NativeOnly "later-cut(2): cameras and
  lights" with its fields in `bmt.nif.block`; the two controllers are NativeOnly with the same reason.
- With the proposed `SceneLight` (cut2-light-marker-contracts-proposal-20261003.md): NiPointLight -> Kind Point, Color = Diffuse, Intensity = Dimmer,
  AmbientColor, SpecularColor, Attenuation (c, l, q) Authored, Range null with the evidence "the NIF carries no radius;
  the LIGH record or the menu supplies it and overwrites the specular color with it", Enabled = Switch State; NiAmbientLight
  -> Kind Ambient. The light node gets `LightIndex`; no basis change is needed for point and ambient lights (311/311),
  and directional or spot lights take the +X -> -Z child rotation.
- NiLightColorController -> a `LightColor` (or `LightAmbientColor`) property track with OutputClamp [0, 1] and the
  "other color goes black" note in native state; NiLightDimmerController -> `LightIntensity`, unclamped.
- A scene reader (placed LIGH references) is the place that knows the radius, the LIGH color and fade, the negative
  flag and the INI attenuation: it fills Range and replaces the static values with provenance ReverseEngineered, which is
  how "Gamebryo radius falloff, negative and default-off lights" from the design (`model-document-design-20260923.md:899`)
  reach `multitoolLight`.

## 10. Open items

1. The lighting shaders' own falloff curve (ShadowLightShader pixel shaders) was not read; the 1 - (d/r)^2 law is the
   CPU estimate in `ShadowSceneLight::GetLuminanceAtPoint`.
2. Switch State (m_bOn): no consumer found in the functions read; a scan for loads of +0x9C (PC) / +0xC0 (X360) on
   lights would settle it.
3. The menu radius argument (13 call sites of AddAllLightsFromNode_Recurse) and the per-pass fade factor of
   SetPointLight3x were not traced.
4. PC equivalents of the X360-only readings (SetPointLight3x, GetLuminanceAtPoint, GenDynamic, the +X direction rule) were
   not located; PC confirms LoadBinary, both controller Updates, AddLight's exact-type test and the radius write.
5. The six light files with neither a master record nor a hardcoded path (`nv_reflectron*`, `nv_blackjack-tablet`,
   `lamplightnetspherelight`) have no established consumer.
