# Oblivion PSP placed objects, read from the EBOOT (2026-10-19)

**Sources.**
- **Investigator:** `TestOutput/oblivion-psp-placed-objects-re-20261016/REPORT.txt` (20 claims, with `scripts/` and `out/`).
- **Binding verifier:** `TestOutput/oblivion-psp-placed-objects-re-20261016-verify/VERDICT.txt`: 15 confirmed, 5 corrected, 0 refuted, 0 unverified, one sub-question left open. Its corrections C1 to C7 (lines 217 to 232) and its section 5 (lines 255 to 353, "What BMT should implement") are the rule set below; where the investigator and the verifier differ, the verifier is binding. Line numbers below are VERDICT.txt's.
- **Implementation:** package `TestOutput/psp-placed-objects-20261019/` (NOTES.md: bases, decisions, approximations, open questions). `receipts/` there holds this package's own Python replica of section 5 over the verifier's readers (`vf_pack`, `vf_rw`, `vf_placed`), which reproduces the verifier's d02, d11, d13 and d17 tables exactly and adds the figures the verifier did not count (lit atomics, the model additions).
- **Labels**, the verifier's: [READ] disassembly read; [EMULATED] an own unicorn run; [MEASURED] counted from the six retail packs; [INFERRED] read values plus public GE semantics. "Assumed" marks a rule BMT states without a read.
- Addresses are 2007-1-31 absolute (`PSP_GAME/SYSDIR/EBOOT.BIN`) unless a build is named. Builds: 2006-6-9, 2006-11-21, 2007-1-11, 2007-1-31, 2007-2-1, 2007-4-27.

**Verdict.** A zone entity of a drawn class attaches a clone of its model and adds it to the zone's world; the world pass draws each atomic with the GE model matrix equal to its LTM, which the attach and command 1 make `Lc x E`; Bethesda's atomic plugin 0xA06 chooses between an in-place draw and a deferred list flushed after the world with depth writes off, blending additively for most effects. BMT draws that in the zone's one model document, after the render world, on the adapter's one decode path. Code: `Core/Worlds/OblivionPsp/OblivionPspPlacementRules`, `-PlacedObjectSet`, `-PlacedObjectModel`, `-PlacedObjectNativeState`, `-AtomicDrawClass`, `-ZoneTextures`, `-MatFxUvTransform`; `Core/Formats/Travels/OblivionPsp/OblivionPspRwsStream`, `-ClumpPlugins`, `-TextureNameComparer`; `RwClumpReader` with `RwClumpNormalPolicy`.

## 1. Which entities draw, and which model [READ]

Claims 1 and 2 (lines 35 to 60), section 5.2 and 5.3; `OblivionPspPlacementRules`.

- **Drawn classes** (slot 3 is the base clump attach 0x42B78 or an override calling it, and the activation adds the clone to the CZone's first world through RpWorldAddClump 0x1E72A0): CSceneObject, CStaticObject, CContainerBehaviour, CDoor, CRotator, CPathFollower, CStyledSceneObject, CPhysicsObject, CSolidObject, CAnimatedStaticObject, CSmashableObject, CFogEffect, CFogEffectGround. The loader calls the +0x40 interface (attach +0x20, activation +0x10), whose entries are those slots for every drawn class (correction C7).
- **Data only:** AreaTriggerBox, ZoneTrigger, CPatrolPoint and CZone have the frame-only 0x4343C; their attached CLUMP is never drawn (25 AreaTriggerBox CLUMP attachments in 2007-1-31). **CSkyDome** is drawn by the sky path (0x62474), camera-centered and first: not a placed object (section 5.7); BMT draws it as the sky path does (section 11).
- **Model:** the FIRST command-0 attachment whose resource type is `rwID_CLUMP` (0x182FA0 stops at the first match), cloned; else the FIRST `rwID_RWS` attachment and the first CLUMP inside it (0x17134); else nothing. Later attachments of the same type are ignored. Only 4 CSceneObjects a build (from 2006-11-21 on) attach two models, both RWS, so the data cannot discriminate the rule; the read decides.

## 2. Hidden at load [READ, EMULATED, MEASURED]

Claim 4 and correction C1 (lines 71 to 87, 219 and 220), section 5.3.

- **System command 4** (its first data word): visible iff the value is 0 (0x42C3C case 4, `sltiu` at 0x42CF8); 0x42BE4 clears rpATOMICRENDER on every atomic otherwise. Emulated: 0 keeps the atomic flags 0x05, 0xFFFFFFFF and 1 give 0x01.
- ⛔ **CDoor, CRotator and CPathFollower ignore it** (correction C1): their command reader 0x4C518 handles only command 1 and never calls 0x42C3C. Every other drawn class honors it.
- **CSceneObject command 0** (its own section): 1 or -1 read as 1, 0 as 0 (0x45E00); the activation 0x4600C hides the clone when it is 0.
- Commands apply in stream order, so the last occurrence decides (Assumed; retail carries one of each, so no retail count depends on it; the verifier's enumeration tests any occurrence). The synthetic test that pins it is labeled as pinning the assumption.
- Retail: hidden 0 / 0 / 0 / 22 / 22 / 40, every one a CContainerBehaviour with command 4 = 0xFFFFFFFF. The rival polarity "0 hides" would hide 1,426 of 1,448 placements in 2007-1-31.
- **Stored atomic flags:** the world render draws only atomics with rpATOMICRENDER (0x04; 0x1E43DC, claim 3), the bit the hide helper 0x15457C clears. Every retail atomic stores 5 (rpATOMICCOLLISIONTEST | rpATOMICRENDER; verifier d11), so only the hidden placements' atomics lose it, at load.
- **BMT:** a hidden placement is drawn only in the default-off `scene.editor` layer set (its node and its atomics' nodes), which the Oblivion PSP adapter opens turned off (`OblivionPspWorldDocumentSource.HiddenLayerSets`, registered in `ClassicWorldAdapters`), as Daggerfall's unloaded models are. So is an atomic whose STORED flags lack 0x04 (`OblivionPspPlacedAtomic.IsRendered`; its node only, the diagnostic `not-rendered`, the atomic row's `atomicFlags`); none in retail.

## 3. RWS payloads [READ]

Claim 14 (lines 157 to 172), correction C2, section 5.1; `OblivionPspRwsStream`.

- An `rwID_RWS` payload is a run of top-level chunks `{u32 type, u32 size, u32 library}` tiling it exactly: `0x29` group start (a u32 and a STRING with the group's name), `0x2A` group end (empty), `0x23` the stream's own PI texture dictionary, `0x24` table of contents, `0x2B` UV-animation dictionary, `0x1B` animation, `0x10` CLUMP, `0xA04` / `0xA0A` effect chunks, `0x809`.
- The loader skips the group markers and FORCES `0x23` to "no handler" and skips it, in every build (2006-6-9 0xC93E8..0xC93F4, 2006-11-21 0xAEE68..0xAEE74, 2007-1-11 0xB5598..0xB55A4, 2007-1-31 0xADD80..0xADD8C, 2007-2-1 0xADDFC..0xADE08, 2007-4-27 0xF5590..0xF559C).
- The model is the FIRST `0x10` chunk. Every placed RWS of the six builds holds one.
- ⛔ **The PI dictionary is never a texture source.** It is counted for inspection only (native rows). Its copy of a shared name differs in pixels on about a fifth of the names (2007-1-31: 213 identical, 50 different, 5 different in size) and carries 7 or 8 levels where the native raster has 1; no placed name resolves only in a PI dictionary.

## 4. Transform [READ, EMULATED, MEASURED]

Claims 7 and 8 (lines 96 to 127), section 5.2.

- The attach stores the CLONE's root frame as the object's frame (SetFrame 0x43434) and resets it to the identity (RwFrameSetIdentity 0x2143A0 at 0x42B4C); command 1 copies the 16 stored words into that root's modeling matrix (0x183554 -> 0x183570). The node body loads each atomic's LTM into the GE model matrix as is (0x1F205C..0x1F20AC; the gum stack top is the identity).
- So, with row vectors: **`world(v) = [v, 1] x Lc x E`**. `Lc` = M(atomic frame) x M(parent) x ... x M(child of the root), STOPPING BEFORE the root: the root frame's stored matrix is DISCARDED (an atomic on the root has `Lc = I`). `E` = the first command 1's rows (right, up, at, position) with the fourth column forced to (0, 0, 0, 1). Scale and shear in `E` are kept; nothing is transposed and no axis changes.
- Emulated end to end (e02): the game's rule within 1e-6; root kept 3.75 away; hierarchy ignored 3.00; order swapped 30.95; `E` transposed 2.82. Contact control (translated roots only; rotation-only roots and 2006-6-9 do not discriminate): containers 26 / 9 (2006-11-21), 38 / 12 (2007-1-11, 2007-1-31), 3 / 0 (2007-4-27), game against root kept.
- Retail pin (2007-1-31 Hub_4, entity 14, a CContainerBehaviour whose root carries (0, 0.446, -0.033); atomic 0 on frame 2 under frame 1): vertex 0 (0.7294, 0, -0.3873) lands at (-44.8673, 5.8991, 43.1429); the root kept (-44.8339, 6.3452, 43.1429); the order swapped (-44.8339, 5.8991, 43.1762); `E` transposed (-45.5751, 5.8991, 41.6840).
- Retail: frame 0 is the only root of every placed clump and every atomic's parent chain reaches it; no placement has a negative determinant; the largest scale is 75.68 (RhaltaOb_7, correction C5).
- **BMT:** one node per placement at `E`, its drawn atomics as child nodes at `Lc`, each mesh in the clump's stored model coordinates: the document's own composition gives `Lc x E`.

## 5. Draw class per atomic [READ, EMULATED, MEASURED]

Claims 5 and 16 and corrections C3 and C4 (lines 88 to 92, 176 to 191, 223 to 225), section 5.4; `OblivionPspAtomicDrawClass`, `OblivionPspClumpPlugins`.

Atomic plugin `0xA06` `{i32 a, i32 b}` (read 0x158438), `0xA07` `{i32 index}` (read 0x16668C), geometry `0xA03` `{u32 defer}`:

| Words | Callback | Drawn | Cull |
|---|---|---|---|
| no 0xA06, or b with bit 31 set | the default callback (correction C3: the `blez` at 0x158504) | in place | inherited |
| b = 0, no deferral | 0x157EB4 (a > 0) or 0x157D20 | in place, depth writes on, zone fog on | CULLNONE iff a > 0 |
| b = 0, 0xA03 non-zero or a material alpha below 255 | the same, deferring | deferred through table entry 0 | CULLNONE iff a != 0 |
| 1 <= b <= 0xFFFF | 0x1580C8 | deferred through table entry b (b past 6 reads 0) | CULLNONE iff a != 0; entry 4 CULLBACK |
| 0x10000 <= b <= 0x7FFFFFFF | 0x157F8C | in place through table entry b & 0xFFFF | as the flush |
| 0xA07 index >= 0 | the emitter callback 0x157958 (wins) | never its mesh (particles only) | |

The deferred flush 0x158124 runs after the world pass with depth writes OFF (0x1581A4), fog off, in reverse push order (the sort hook 0x15811C is empty). Table 0x2E38B0: 1 SRCALPHA / INVSRCALPHA, 2 SRCALPHA / ONE (additive), 3 SRCALPHA / ONE then 0x227050(4, 0), 4 ONE / ZERO with CULLBACK (opaque), 5 and 6 libgu blends (6 also sets ZWRITEENABLE; both unused); entries 1 to 4 set their state and draw without restoring it. 0xA07 indices run -1 and 0..5 (correction C4).

⚠ **Entry 0 sets NO blend** (read 2026-10-19 by the package review with the verifier's own `scripts/vf.py`: `words 2e38b0 8`, `dis 1586ac 158930`, `func 158124`, `func 157ac0`). Entry 0 (0x1586AC..0x1586C4) only calls the draw 0x157AC0, which makes no render-state call; entries 1, 2 and 3 set state 0xA (SRCBLEND) = 5 and state 0xB (DESTBLEND) = 6 / 2 / 2. Per item the flush sets only CULLMODE (0x158210..0x158244), then the UV update 0x1561B8 (0x158248) and the entry (0x15828C); it saves the blend before its loop (0x158168, 0x15817C), restores it only after (0x158314..0x15838C) and then forces SRCALPHA / INVSRCALPHA (0x158390..0x1583B4). So a table-0 item draws with the SRC / DEST blend the previously flushed item left, an additive one's or a particle item's included, and only the first item of a flush draws under the state the flush began with. Which item precedes it follows the frame's push order, so it cannot be stated statically: every table-0 atomic (210 / 240 / 240 / 240 in 2006-11-21 / 2007-1-11 / 2007-1-31 / 2007-2-1, none in 2006-6-9 or 2007-4-27) sits in a clump with no other blend-setting deferred atomic, so its predecessor is another placement's item or a particle item (`receipts/out/s18_table0_clumps.txt`). This corrects VERDICT 5.4's "blend table 0 = inherited SRCALPHA / INVSRCALPHA" (lines 181 and 311 to 312), which can describe that first item only.

Per placed atomic, the verifier's d11 labels (`out/d11_drawclass_<build>.json`; "hidden" for every atomic of a hidden placement, "skinned / " for a skinned geometry; reproduced exactly by `OblivionPspPlacedObjectsRetailTests`):

| Class | 2006-6-9 | 2006-11-21 | 2007-1-11 | 2007-1-31, 2007-2-1 | 2007-4-27 |
|---|---|---|---|---|---|
| CLUMP hidden | | | | 22 | 40 |
| CLUMP in place CULLNONE | 7 | 77 | 150 | 159 | 8 |
| CLUMP in place CULLBACK | | 10 | 3 | 3 | |
| CLUMP no 0xA06 (default callback) | | 85 | 62 | 62 | 3 |
| CLUMP skinned / in place CULLNONE | | | 29 | 39 | |
| CLUMP skinned / deferred alpha (b = 1) | | | | 2 | |
| RWS emitter | 6 | 264 | 128 | 128 | 12 |
| RWS in place CULLNONE | 4 | 36 | 52 | 51 | 87 |
| RWS in place CULLBACK | 1 | 6 | 14 | 14 | |
| RWS deferred alpha (b = 1) | 5 | 187 | 155 | 163 | 10 |
| RWS deferred additive (b = 2) | 117 | 1,790 | 2,892 | 2,923 | 265 |
| RWS deferred additive + GU (b = 3) | | 14 | 7 | 8 | |
| RWS deferred table 0 (material alpha) | | 210 | 240 | 240 | |
| Placed atomics | 140 | 2,679 | 3,732 | 3,814 | 425 |

No retail atomic falls in the b >= 0x10000, b < 0 or table-4 classes.

**BMT's portable alpha** (`OblivionPspPlacedObjectModel.AlphaMode`, since psp-zone-export through `OblivionPspBlendTableRules`): a deferred atomic draws by its table entry: Additive for entries 2, 3 and 5 (Shared's `SceneAlphaMode.Additive`: SRCALPHA / ONE, depth writes off), Opaque for entry 4, Blend for 0, 1 and 6 (depth writes off, as the flush); an in-place-table atomic likewise, but through entry 0 the world's classes; an in-place atomic takes the world's classes (Blend, Mask or Opaque by which alpha sources can be partial, `OblivionPspWorldAlpha`, with the GEOMETRY's flags). Two-sided iff the cull is CULLNONE.
⚑ **Additive (tables 2, 3 and the unused 5) draws additively since psp-zone-export** (Read and Emulated: entries 2 and 3 emit ALPHA(ADD, SRC_ALPHA, FIX) with DFIX 0xFFFFFF; the rule, its June 2006 column and its stated approximations are docs/formats/oblivion-psp-blend-tables-20261028.md). The `bmt.oblivionpsp.objects.additive` diagnostic is information now, and the native rows `blend/additive-equation` and `blend/additive-domain` replace `blend/additive`. 2,931 drawn atomics in 2007-1-31. Export: `scene convert` writes each zone's 3D-view document; the GLB writer lowers Additive to transmission or the brightness-alpha fallback.
⚠ **Table-0 atomics are drawn as Blend** over their own alpha (the approximated native row `blend/table0-inherited`: 0 / 210 / 240 / 240 / 240 / 0 in the six builds), where the game draws them with the previously flushed item's blend (above).
⚠ **In-place Blend loses its depth write:** an in-place or default-callback atomic is drawn during the world pass with depth writes on (VERDICT 5.4), but one whose material lowers to Blend writes no depth in Shared, which ties the depth write to the alpha mode (the approximated native row `depth/in-place-blend`, one per such atomic).

## 6. Textures and samplers [READ, MEASURED]

Claims 14 and 15 and correction C2 (lines 157 to 175, 221 and 222), section 5.5; `OblivionPspZoneTextures`, `OblivionPspTextureNameComparer`.

- ⛔ **Names compare case-insensitively**: the find 0x218E6C -> 0x21963C compares with 0x218DE0, which upper-cases ASCII a..z on both sides (Latin-1 letters above 0x7F are not folded, so this is not `OrdinalIgnoreCase`). Correction C2 replaces "exact name" everywhere, the world's rule included. Measured 2026-10-19: folding changes no retail resolution, world or placed, and makes no name ambiguous.
- Search the zone entry's own native dictionaries first, in stored order, then the loose `NAME.txd` (June 2006); a name must match ONE raster; a texture is named by its raster's own name and resolved and decoded once per zone, shared with the world (one image per raster name in the document).
  ⛔ Superseded 2026-10-26 (docs/formats/oblivion-psp-texture-binding-20261026.md): names bind through the zone's texture chain, the world's: the zone's own dictionaries, last stored first, then for 2006-11-21 and 2007-1-11 the persistent boot streams newest first, then the loose `NAME.txd`; the first match binds and there is no ambiguity refusal (the game has none; no retail zone dictionary repeats a folded name). Assumed for placed objects: no class or UI stream loaded after the persistent ones, and no dictionary created between the zone's own and the model, holds the name (the approximated native row `textures/persistent-binding`).
- ⚠ **Cross-entry names are reported, not bound** (Assumed, world rule A10: the game walks every live dictionary, newest first; open question 3). Distinct (entry, resource, name) keys over every placement:

| Build | CLUMP own / not | RWS own / not | Bound raster words |
|---|---|---|---|
| 2006-6-9 | 2 / 0 | 21 / 0 | all 0x1102 (the loose dictionaries) |
| 2006-11-21 | 216 / 8 | 252 / 15 | CLUMP 0x1102 216; RWS 0x1102 238, 0x2102 14 |
| 2007-1-11 | 382 / 37 | 306 / 16 | CLUMP 0x1102 382; RWS 0x1102 290, 0x2102 16 |
| 2007-1-31, 2007-2-1 | 596 / 31 | 317 / 9 | CLUMP 0x1102 596; RWS 0x1102 301, 0x2102 16 |
| 2007-4-27 | 20 / 0 | 35 / 0 | all 0x1102 |

  The 2007-1-31 CLUMP names not in the own entry are CharTestSix's (other entries only); 2006-11-21's 8 are 1 in another entry and 7 nowhere (Mgd_prop_fleshypod01_01).
  ⛔ Since 2026-10-26 the 2006-11-21 and 2007-1-11 rows read through the persistent tail (docs/formats/oblivion-psp-texture-binding-20261026.md section 4): 2006-11-21 CLUMP 216 / 8, RWS 255 / 12 (SFX_Flame_003, SFX_Glow_017 and SFX_Blue_Flame bind Effects, all 0x1102: RWS 0x1102 241, 0x2102 14); 2007-1-11 CLUMP 419 / 0 (CharTestSix's 37 armor keys bind BipedArmour, all 0x1102), RWS 307 / 15 (SFX_Blue_Flame binds Effects2, 0x1102: RWS 0x1102 291, 0x2102 16). Names held only by other zones stay unbound: the game has released and purged those zones before this one loads. The other builds' rows are unchanged; with 2007-1-11's list 2007-1-31 and 2007-2-1 would bind CharTestSix's 31 CLUMP keys and SFX_Blue_Flame (a what-if: their lists are not read).
  ⛔ Since 2026-10-27 every build reads through its persistent tail (docs/formats/oblivion-psp-texture-binding-20261026.md section 4): 2007-1-31 and 2007-2-1 CLUMP 627 / 0 (CharTestSix's 31 armor keys bind BipedArmour), RWS 318 / 8 (SFX_Blue_Flame binds Effects2; the 8 other RWS keys, held only by other zones, draw untextured as in the game); 2006-6-9 and 2007-4-27 unchanged (2006-6-9's keys bind in G, searched as on a fresh entry).
- **Sampler** from the bound raster's +0x68 word through the world mapping (`OblivionPspWorldSampler`): retail placed words 0x1102 and 0x2102, one level each, linear / linear, repeat.
- A texture binds only when the geometry carries texture coordinates (flags 0x84), as the immediate path's 0x1F22DC clears the UV nibble otherwise (claim 12).

## 7. Lighting and vertex colors [READ, MEASURED; GE arithmetic INFERRED]

Claim 13 (lines 149 to 156), section 5.6; `OblivionPspWorldLights.GatherAtomic`, `OblivionPspWorldShading.Shade`.

- **Unlit** unless the GEOMETRY's flags carry 0x20 (0x1F2128): material x prelit, the world's unlit branch with geometry flags.
- **Lit:** the light set is reset (0x1E9480), the zone's lights whose flags carry rpLIGHTLIGHTATOMICS (`flags & 1`; CBaseLight flags enum 0 -> 3, 1 -> 1, 2 -> 2) gathered: global ambients accumulate (clamped to 1), global directionals are hardware lights (L = -at of the light frame); a local light counts when `|C - P|^2 < (r + R)^2`, C and r the geometry's morph-0 sphere through the atomic's world matrix (r times the largest row length unless the LTM is orthonormal, type bits 3; BMT does not model that branch, and no retail decision depends on it: with every lit-capable atomic's radius left unscaled, no point-light tie and no lit decision changes in any build, `receipts/s16_review_checks.py`), P the light frame's position, R its radius; at most 4 hardware lights, globals first. The game also requires a world sector tied to both: BMT tests the spheres alone (approximation). Lit iff something was gathered and an ambient or a hardware light exists (0x1E93E8).
- **Registers** as the world formulas with GEOMETRY flags (CMAT = flags & 0x08, MOD = flags & 0x40): `rgb = min(1, Pp + EMC + sum of DMC x light x lambert)`, `EMC = trunc(255 x ka x A [x M with 0x40]) / 255`, `DMC = trunc(255 x kd [x M with 0x40]) / 255`, Pp the prelit RGB (0 without 0x08), ka and kd the material's ambient and diffuse coefficients, A the gathered ambient, M the material color. Normals go through the atomic's world matrix and are renormalized (the GE's renormalization under scale is not established: approximation).
- Rival "mask 2" (the world mask): the masks are read (0x1F2174, 0x1F21D8) and the sets differ (68 against 5 directionals in 2007-1-31).

| Build | Atomic lights: directional / point / ambient | Zones: ambient / directional only / point only | Lit non-emitter atomics, hidden placements' included / excluded (replica) |
|---|---|---|---|
| 2006-6-9 | 4 / 0 / 0 | 0 / 2 / 0 | 7 / 7 |
| 2006-11-21 | 35 / 68 / 6 | 6 / 18 / 37 | 412 / 412 |
| 2007-1-11 | 65 / 83 / 7 | 7 / 43 / 21 | 514 / 514 |
| 2007-1-31, 2007-2-1 | 68 / 86 / 11 | 11 / 41 / 20 | 557 / 535 |
| 2007-4-27 | 3 / 0 / 3 | 3 / 0 / 0 | 67 / 27 |

The first figure is what the document lights (the hidden containers' atomics are lit too, in the default-off editor set) and what the native summary's `counts.lit` and `OblivionPspPlacedObjectsRetailTests` report; the second is what the game draws lit (`receipts/s16_review_checks.py`; also pinned). No point-light overlap lies within 1e-4 of its threshold in any build, so float32 and float64 agree on every tie.

## 8. MatFX [READ; the GE input convention INFERRED]

Claim 17 (lines 192 to 199), section 5.7; `OblivionPspMatFxUvTransform`.

- Effect 5 (UVTRANSFORM, 0x1C11F4 -> 0x1C126C): TMAP 0xC0000101 and twelve TMATRIX words from the MatFX matrix, so `u' = u right.x + v up.x + pos.x`, `v' = u right.y + v up.y + pos.y`. Effect 6 (DUALUVTRANSFORM) draws its first pass the same way; its second pass (0x1C1E60, the matrix at data+0x30) is not drawn (native row, diagnostic).
- **Stated state (approximate):** 0x1C11F4 draws with no texture matrix while the material's MatFX matrix pointer is null, until a UV-animation interpolator writes one. BMT draws every MatFX material at that state, the identity, which is not a time of the animation: every 0xA06 callback runs the UV update 0x1561B8 (-> 0x1BFF08) before it draws (0x157D50, 0x157E0C, 0x157EE4, 0x157FA0, the flush's 0x158248), and every retail placed MatFX material slot carries a UV animation (all 47 / 948 / 1,340 / 1,342 / 1,342 / 88; `receipts/out/s14_checks.txt`).
- Against the time-0 keyframes (2007-1-31: 315 over every node of the placed RWS dictionaries' animations, all of type 0x1C1; `receipts/out/s17_uvanim_t0_detail.txt`), the identity equals 258. Of the remaining 57, 45 differ in scale and translation only. The other 12 belong to `Water_drip_planes` in six Rhalta zones. Each pair has one node within 1e-7 of identity and one at a quarter turn with scales (-0.316, 1.083) and translation (0.416, -0.083).
- The December 11 executable check traces 0x1BFF08 to the MatFX pointer setter. The 0x1C1 scheme table registers the parameter-to-matrix routine at 0x2769DC and key interpolation at 0x276AC4. The matrix callback writes scale, shear and translation, then uses the two half-unit pivots and rotation about +Z. Rhalta_1 and Rhalta_2 contain 21 moving tracks across 18 animations, with identical stored keyframes and material references on January 31 and February 1. The same animation name can carry different curves in different RWS dictionaries. BMT's rendered texture coordinates continue to use identity. [Original motion evidence](../../TestOutput/mobile-20261111/row12-s2-retail-20261210/psp-rhalta-uv/RESULT.md)

## 9. What BMT draws, and the native rows

- **Document:** node 0 the render world (as before), then one root per placement (labeled `Class 'name' ordinal`), its drawn atomics as children (`... atomic i`), a mesh per atomic (a clump placed twice is two meshes: its colors are lit per placement), triangles with a repeated corner left out, materials shared by name, image, sampler, mode and sidedness. The world's materials and images come first.
- **Diagnostics** (`bmt.oblivionpsp.objects.*`): `texture-unresolved`, `model-unread`, `subtractive` (June 2006 entry 3), `uv-animation`, `dual-pass`, `skin-bind-pose`, `fog-volume`, `nonfinite-normals`, `sampler-undefined` (warnings); `additive` (since psp-zone-export), `hidden-at-load`, `emitters`, `not-rendered` (information). Since 2026-10-26 also `texture-unbound` (information: a name no dictionary live when the zone loads holds, untextured as the game draws it) and `texture-binding-uncertain` (a warning: a binding past a part of the chain that does not read); docs/formats/oblivion-psp-texture-binding-20261026.md section 5.
- **Native rows:** `bmt.oblivionpsp.objects` (the rules with their provenance, counts, the model holders not drawn here, the approximated and uncarried lists), `bmt.oblivionpsp.objects.placements` and `bmt.oblivionpsp.objects.atomics` (paged 256: E, the determinant, the groups and PI counts of an RWS, the stored atomic flags, the 0xA06 / 0xA07 / 0xA03 words, the class, the lighting, the world sphere and each material slot's texture, raster word, MatFX effect and UV-animation bindings). The summary's counts cover every placement whose model reads, the hidden ones' atomics included (its `countsNote` says so): `meshAtomics` are the non-emitter atomics, and `deferred`, `additive`, `inPlace`, `defaultCallback`, `lit` and `unrendered` count among them.
- **Strict reading, one relaxation:** `RwClumpReader` reads every placed clump strictly, with `RwClumpNormalPolicy.AllowNonfinite`: Hub_1's effect clump (2006-11-21 to 2007-2-1) carries 5 NaN normals of 8 in its geometry 3 of 6 (flags 0x1001F, unlit) and is the one placed clump the strict reader refuses; its normals are kept as stored and named in the clump's diagnostics.

Retail model additions (replica; `OblivionPspPlacedObjectsRetailTests` pins 2007-1-31):

| Build | Placements (hidden) | Drawn (CLUMP / RWS) | Atomic nodes | Primitives | Triangles | Images beyond the world's |
|---|---|---|---|---|---|---|
| 2006-6-9 | 56 (0) | 56 (7 / 49) | 134 | 134 | 3,464 | 13 (world 129) |
| 2006-11-21 | 956 (0) | 956 (172 / 784) | 2,415 | 2,908 | 117,273 | 372 (world 1,594) |
| 2007-1-11 | 1,394 (0) | 1,394 (236 / 1,158) | 3,604 | 4,336 | 152,609 | 564 (world 3,044) |
| 2007-1-31, 2007-2-1 | 1,448 (22) | 1,426 (257 / 1,169) | 3,686 | 4,601 | 173,276 | 738 (world 3,085) |
| 2007-4-27 | 148 (40) | 108 (11 / 97) | 413 | 525 | 21,610 | 37 (world 218) |

Every drawn atomic has at least one triangle to draw, so meshes equal atomic nodes. Rhalta_2 (2007-1-31): 74 placements, 164 atomics, 206 primitives, 16 lit, 18 images beyond the world's 64.

⛔ 2026-10-27: 2007-1-31 and 2007-2-1 carry 769 images beyond the world's, not 738 (CharTestSix's armor adds 30 raster names and RhaltaOb_1's SFX_Blue_Flame 1, once their persistent lists are read); the other columns do not change.

## 10. Not drawn yet, and open

- Not drawn: fog (zone fog on in-place atomics, and the sky path's; 0x623E0), particles of the emitters, the MatFX dual passes, the CFogEffect / CFogEffectGround layer atomics and their draw override 0x6D040 (A6; the clone is drawn), skinned poses (bind pose drawn: CharTestSix, Seven and Eight, 41 atomics in 2007-1-31), RWS animations and 0xA0B frame constraints at rest (open question 6).
- Approximated (each a native row): additive drawn additively over linear values in an sRGB target where the GE adds 8-bit values, and under ADD where a subtractive particle flushed before would leave the equation subtractive (psp-zone-export); table-0 atomics as Blend over their own alpha (the game inherits the previously flushed item's blend); the deferred list's order (the viewer sorts its own transparent draws); table 4 (none in retail) writes depth where the game does not; in-place Blend atomics write no depth where the game does (Shared ties depth writes to the alpha mode); point lights by the sphere test alone; normals under scaled placements; the UV transform at the identity rather than a time of the animation.
  ⛔ Also, since 2026-10-26, the bindings through the persistent tail (`textures/persistent-binding`) and, since 2026-10-27, those in G as on a fresh entry (`textures/zonetxd-fresh-entry`, 2006-6-9 only).
- Not modeled, no retail effect: the world sphere's orthonormal branch (section 7).
- Assumed: own-entry texture binding (cross-entry names reported); the entry's own CZone as each entity's zone (open question 1, the writer of [entity+8]); last-wins for repeated hide words. ⛔ Since 2026-10-26 own-entry binding is Assumed only for the four builds whose persistent stream lists are not read; for 2006-11-21 and 2007-1-11 the chain is read (docs/formats/oblivion-psp-texture-binding-20261026.md), and a placed name bound through the persistent tail assumes no class or UI stream loaded after the persistent ones holds it.
  ⛔ Since 2026-10-27 the own-entry binding is Assumed only for a pack outside the table (none in the corpus): every build's chain is read.
- ⚠ VERDICT 5.5 is not consistent with itself on cross-entry names: its first bullet searches "the other entries' native dictionaries" after the own entry, its third reports unresolved names "not in the own entry ... not guessed". BMT keeps the world's rule (own entry, then the loose `NAME.txd`, cross-entry names reported, never bound), the `textures` row's provenance Assumed, until the verifier or the owner reconciles the two.
  ⛔ Reconciled 2026-10-26 for 2006-11-21 and 2007-1-11 by the texture binding RE (docs/formats/oblivion-psp-texture-binding-20261026.md): the game searches the persistent boot streams after the zone's own dictionary (the first bullet's "other entries", restricted to those streams), never another zone, which it has released and purged before this one loads (the third bullet's "not guessed" stands for those). The `textures` row's provenance stays Assumed for the class and UI stream part.
  ⛔ Reconciled 2026-10-27 for every build: the persistent tail binds what a zone misses (2007-1-31 and 2007-2-1: CharTestSix's 31 CLUMP keys and SFX_Blue_Flame), names only other zones hold stay unbound, and 2006-6-9's keys bind in G.
- Open (VERDICT section 7): the [entity+8] writer, the fog-volume layers, which dictionary binds cross-entry names (answered 2026-10-26 for 2006-11-21 and 2007-1-11, and 2026-10-27 for the other four builds, whose persistent stream lists are read now), the 0x2D92BC list (drawn with depth writes off, unfogged), the MatFX dual pass arithmetic and the GE texture-matrix input convention, 0xA0B constraints and activation animations, the skinned bone palette, the 2006-6-9 atomic plugin 0x7FE.

## 11. Sky domes [READ, MEASURED]

Claim 18, section 5.7; `OblivionPspPlacedObjectSet.SkyDomes`, `OblivionPspPlacedObjectModel.SkyDrawOrder`.

- **Rule (READ):** each CSkyDome's model is chosen as a drawn class's (section 1) and drawn by the sky path 0x62474 every frame: RwFrameTranslate 0x2142D0 -> 0x20AC00 with combine 0 sets the clone's root frame to the camera's translation (identity rotation, so the entity's command-1 matrix is discarded), ZWRITEENABLE 0, fog on, reset 0x159B98, RpClumpRender (in-place atomics drawn as its walk reaches them, deferred ones pushed), fetch and immediate flush 0x158124 (last in, first out), fog off, ZWRITEENABLE 1.
- **What BMT draws:** each dome as a scene root at the identity carrying Shared's camera-centered sky presentation (the camera's translation added, drawn first, depth test and writes off: the game writes no depth there and draws it right after the frame clear), its atomics as children at Lc in the sky path's order, every material and approximation as for placed objects (section 9), unlit (a lit dome would be lit at the camera; none is), no fog, the CSimpleAnimation section every dome carries not applied. **Order (READ 2026-10-26, one reader, `TestOutput/psp-sky-dome-20261026/RE-walk-order.md`):** the dome is the RWS clump's clone (RpClumpClone 0x1D7F0C at 0x17220); the stream reader adds each atomic at the head of the read clump's list (RpClumpAddAtomic 0x1D8178, loop 0x1D8EE8), and the clone walks that list from the head adding each copy at the head again (0x1D797C, callback 0x1D6090), so the clone's list is in stream order; RpClumpRender 0x1D78E8 walks it from the head. In-place atomics draw in stream order, the deferred ones in reverse (the LIFO flush 0x158124).
- **Retail (MEASURED, `TestOutput/psp-sky-dome-20261026/census`, the verifier's own readers):** domes 0 / 10 / 20 / 22 / 22 / 2 in 2006-6-9 / 2006-11-21 / 2007-1-11 / 2007-1-31 / 2007-2-1 / 2007-4-27, every one an RWS with one CLUMP; atomics 0 / 65 / 157 / 169 / 169 / 2, none an emitter, none lit, every one storing flags 5; of the 562, 434 deferred alpha, 114 deferred additive (tables 2 and 3, drawn Additive since psp-zone-export, with the zone fog on in the game) and 14 in place; 200 materials carry a UV animation (drawn at rest); every dome's command 4 is 0; 53 of the 76 entity matrices rotate, which the sky path discards. 2007-1-31's domes: AnticlereOb_1, AnticlereOb_6, Anticlere_6, the eight CharTest zones, DaggerfallOb_1 to 5, GlenpointOb_1, Hub_1, Hub_2, Hub_6, Rhalta_5, rhalta_7.

## 12. The viewer's split scene (psp-map-and-picking, 2026-10-28)

The whole-zone document of sections 4 to 11 (the model key `oblivion-psp/zone/<key>`) is unchanged and stays what `scene info|convert` exports and the tests read. The viewer's scene draws the same zone as instance 0 (the render world and the sky domes, `oblivion-psp/zone/<key>/world`, element `GeometryElement`) plus one instance per drawn placement, each carrying its entity marker's identity and its E, its document's root at the identity (the composed world Lc x I x E = Lc x E). Lit placements own their document (`.../entity/<ordinal>`), unlit ones share theirs by resource, hidden state and ceiling membership (`.../model/<GUID N>[/hidden][/ceiling]`). Sky-dome models held by ordinary scene objects (a drawn material naming a texture containing "sky") join the default-on `scene.ceilings` set, which the 2D map's top view hides. The rules, the measurements and the stated approximations: docs/formats/oblivion-psp-zone-instances-20261028.md.
