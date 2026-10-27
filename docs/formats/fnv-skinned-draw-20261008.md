# FO3/FNV skinned draw: NiSkinData's overall transform and the shape world never position a vertex (2026-10-08)

Question: when Fallout 3 and Fallout: New Vegas draw a skinned shape, does NiSkinData's overall transform (the
"skin transform", O) or the shape's own world enter the vertex position, as Gamebryo's CPU path
`WorldToSkin * BoneWorld * SkinToBone` suggests? BMT keeps O as metadata and writes joint world times inverse bind
(`BoneWorld_i * SkinToBone_i`), so the answer decides whether every skinned export is right or off by the factor
`C = ShapeWorld * O * inverse(RootParentWorld)`.

Answer, read and independently verified: **no**. A skinned shape drawn with a Bethesda shader is positioned as

```
P_world = sum_i w_i (BoneWorld_i * SkinToBone_i) v
n_world = normalize(sum_i w_i (s_i R_i) n)        (s_i R_i = the 3x3 of BoneWorld_i * SkinToBone_i, scale included)
```

The vertex shader then applies only View * Proj. Neither O, nor the shape's world, nor the inverse shape world enters.

| Stage | Source | Status |
|---|---|---|
| Investigator | `TestOutput/fnv-skin-overall-transform-re-20261008/REPORT.md` (scripts and receipts beside it, `receipts/scripts-sha256.txt`) | answered |
| Independent verifier | `TestOutput/fnv-skin-overall-transform-re-20261008-verify/VERIFY.md` (its own harness: PE and flat-image mapping, a capstone PPC and x86 harness, an MSVC RTTI vtable finder, a taint census of every FNV PC `.vso`, its own BSA v104 and NIF 20.2.0.7 reader; no investigator script imported or run) | all four claims CONFIRMED, with additions |
| Hop R | `tools/scripts/gate1a/hop_r.py`, receipts `TestOutput/hop-r-skin-rule-20261008/receipts/readonly-run/` | the 7 gate 1a samples that waited on this now pass |

Binaries: X360 MemDebug (`Sample/DebugSymbols/Fallout - New Vegas (X360)/2010-8-22 Fallout_Release_MemDebug/`, names
from RE-29's PDB symbol list `TestOutput/exact-rest-re-verify-20261006/x360_syms.tsv`); the FNV PC 1.4.0.525 runtime
image (`TestOutput/fnv-runtime-dump-20260927/FalloutNV_runtime_image.bin`, flat at 0x400000; see
`fnv-pc-framebuffer-and-mirror-cull-20260927.md` for its provenance); FO3 PC
`Sample/ReverseEngineering/Fallout 3 (PC)/Fallout3_PC.exe`; the FNV PC shader packages `Data/Shaders/*.sdp` through
`tools/scripts/sdp_disasm.py`. Python only (capstone); no Ghidra launch, no game run.

## 1. The draw path

**X360.** `BSBatchRenderer::RenderPassImmediately` (0x82A791A0) tests the geometry's skin instance (geometry+0xE0, at
0x82A79220) and hands skinned geometry to `RenderPassImmediately_Skinned` (0x82A78BB0; the call at 0x82A7923C is the
only `bl` to it in .text). `_Skinned` refuses a shape without a partition ("Render Error : Skin instance is NULL"
0x82A78C98, "Skin partition is NULL" 0x82A78CC8, "Skin partition array is NULL" 0x82A78CF8). Per partition it calls the
shader's vtable +0x64, `SetupBoneMatrices` (bctrl at 0x82A78E38), with kWorld = geometry+0x80 (the NiAVObject world on
X360). It never calls +0x60, `NiD3DShader::SetupTransformations` (0x828B1DD8). Its other vtable calls are +0x78, +0x7C,
+0x80, +0x84, +0x118, +0x88, +0x6C and +0x8C. +0x6C (`PrepareGeometryForRendering`) reaches `PackSkinnedGeometryBuffer`
and `PackSkinnedVB`, which only copy (no transform callee); the renderer's +0x170 `Do_DrawPartition` only calls
`D3DDevice_DrawIndexedVertices`.

**FNV PC.** 0x00B99110 has the same structure: `[vtable+0x64]` at 0xB9920B with the eighth pushed argument
`lea eax,[edi+0x68]` (the geometry world on PC), slots +0x78, +0x7C, +0x80, +0x84, +0x110, +0x88, +0x6C and +0x8C, no
+0x60; its draw callee 0xE6D310 only loops `IDirect3DDevice9::DrawIndexedPrimitive`.

**FO3 PC.** The batch loop 0x00BCFB60 calls +0x64 at 0xBCFC5E with geometry+0x68 and never +0x60.

**Slot 25 (+0x64) implementations.** X360: `ShadowLightShader::SetupBoneMatrices` 0x82A66340, shared by HairShader,
ParallaxShader, ShadowLightShader, SkinShader and SpeedTreeBranchShader; `Lighting30Shader` 0x82AAE2E0;
`BSShaderNoLighting` 0x82ABDF00; `GeometryDecalShader` 0x82AC0DE0; the other 19 shader classes carry the NiShader stub.
PC: every vtable that inherits slot 24 0xE807D0 has slot 25 equal to the stub 0xA8F3F0 (`xor eax,eax; ret 0x20`) or to
0xB7A2C0 (5 vtables), 0xBBD000, 0xBC8F20 or 0xBCB460.

## 2. bWorldSpaceBones = 1 skips WorldToSkin and kWorld

`NiXenonRenderer::CalculateBoneMatrices` (0x828623B0) computes `M = kWorld * WorldToSkin` (0x82862664), per bone
`B_i = BoneWorld_i (bone+0x80) * SkinToBone_i (skinData+0x50, stride 0x60)` (0x82862720), and applies `B_i = M * B_i`
only when bWorldSpaceBones is 0: `lbz r8,0xc6f(r1); cmpwi; bne 0x82862790` skips the multiply at 0x8286273C. The
3-register layout stores transpose(sR) and `t - NiRenderer::PosAdjust` (0x83327554). `GetWorldToSkinTransform`
(0x82878658) is `RootParentToSkin (skinData+0x10, = O) * Invert(rootParent->world)` (Invert 0x826AB070; its only caller
is CalculateBoneMatrices +0x2A4).

The flag passed, at every Bethesda call site:

| Binary | Function | Bethesda sites (all bWorldSpaceBones = 1, 3 registers, transpose 0) | Controls in the same binary |
|---|---|---|---|
| X360 | 0x828623B0 | `li r8,1; li r7,3; li r6,0` at 0x82A663A0, 0x82AAE340, 0x82ABDF24, 0x82AC0E24 | `NiD3DShader::SetupTransformations` passes 0 (`li r8,0` 0x828B1E20); `NiXenonFragmentShader::SetupTransformations` 0x828A8080 passes 1,3,1 |
| FNV PC | 0x00E6FE30 | push 1,3,0 at 0xB7A307, 0xBBD04C, 0xBC8F43, 0xBCB496 | `NiD3DShader::SetupTransformations` pushes 0,4,0 at 0xE807F7; `NiDX9FragmentShader::SetupTransformations` pushes 1,3,1 at 0xE8D286 |
| FO3 PC | 0x00D44E40 | push 1,3,0 at 0xB86183, 0xBD91A8, 0xBE88B2, 0xBEE9F5 | `NiD3DShader` slot 24 0xD652E0 at 0,4,0; `NiDX9FragmentShader` slot 24 0xD6DE30 at 1,3,1 |

PC 0xE6FE30 (tracking esp: the fifth argument sits at [esp+0xD8] after `sub esp,0xB4` and four pushes):
`cmp byte [esp+0xD8],0; jne 0xE70038` skips `operator*` at 0xE7001E (ecx = M at esp+0x5C); the translation subtracts
[0x11F474C]. `operator*` 0x62C250 is this o other: `R = this.R o.R`, `t = this.t + this.s this.R o.t`, `s = this.s o.s`.
FO3 0xD44E40 (ebp frame, flag at [ebp+0x18]): `cmp byte [ebp+0x18],0; jne 0xD45767` at 0xD454DE skips the inlined SSE
`M * B` block 0xD45527..0xD45762. The per-frame bone cache keys on the register count, not the flag, and no path asks
for 3 registers with the flag 0, so the two readings never share a cache entry.

## 3. The skinned vertex shader's world is the identity

Predefined constant ids, read from both init functions: World 0x05, SkinWorldViewProj 0x1D (family 0x1D..0x20),
SkinWorld 0x60..0x63.

| Binary | SkinWorldViewProj | SkinWorld | World (control) |
|---|---|---|---|
| X360 (`SetDefinedConstant` 0x828B72C0, jump table 0x828B733C) | 0x828B7B1C: skin != NULL, then `D3DXMatrixMultiply(View +0x7D0, Proj +0x810)` | not traced | 0x828B76C8 copies +0x790 |
| FNV PC (`SetupDefinedConstantValue` 0xE85D10; byte table 0xE869D8, jump table 0xE86968) | 0xE86104: skin != NULL, the identity, then View (+0x980) * Proj (+0x9C0) | 0xE861CB: the identity | 0xE85E2F copies +0x940 |

X360 ShadowLightShader registers `WorldViewProjTranspose` at c0 (0x82A6B288), `SkinWorldViewProjTranspose` at c1
(0x82A6B2C0) and `BoneMatrix3` at c44 with 54 registers (AddEntry 0x82A6B734; `NiD3DVertexShader::SetShaderConstantArray`
0x828D0B20); Lighting30 registers the same. `BSShaderNoLighting::SetupGeometryConstants` sets the model transform to the
identity with translation PosAdjust when the shape is skinned (X360 0x82ABEC78..0x82ABECD0, PC 0xBC9AA9..0xBC9ADD), and
`GetD3DFromNi` subtracts PosAdjust (X360 0x8287AEE4), so that world is the identity too.

FNV PC shader census (verifier's taint analysis of every `.vso`): 1,671 vertex shaders declare a bone constant, and every
one's position output taints from the bones and the blend weights:

| Shaders | Final transform | Bones | Registered at (PC) |
|---|---|---|---|
| 1,152 | SkinModelViewProj c1..c4 | c44..c97 | 0xB7E4FC, 0xBCC462 |
| 360 (SM3) | c20..c23 | c52..c105 | 0xBBF670 |
| 31 | c4..c7 | c14..c67 | 0xB7F7EB, 0xBC0124 |
| 128 (NOLIGHT008..015) | "ModelViewProj" c0..c3, the identity world above | c64..c117 | (NoLighting) |

`shaderpackage019.sdp SLS2003.vso` (the reference program): `w3 = 1 - (w0 + w1 + w2)`, position = sum of the weighted
bone rows (dp4) on (v, 1), then c1..c4; normal, tangent and binormal = `nrm(sum w dp3 rows)` on the stored vector, which
is `normalize(sum_i w_i (s_i R_i) n)`: the bone 3x3 with its scale, no inverse transpose. The X360 microcode was not
disassembled; its constant tables are the same.

## 4. Where O and the shape world do enter (none positions a Bethesda-shaded vertex)

- The Gamebryo default path: bWorldSpaceBones = 0, `NiD3DShader::SetupTransformations`, 4 registers, reached through
  `NiXenonRenderer::DrawSkinnedPrimitive` (0x82867B08; it calls +0x60 at 0x82867E2C and +0x64 at 0x82867F40) from
  `Do_RenderShape` / `Do_RenderTristrips` (0x82863770). The PC Gamebryo skinned draw 0xE718A0 calls +0x60 at 0xE71A44.
- CPU `NiSkinInstance::Deform` (0x82E6C818 / 0x82E6FC70): `WorldToSkin * BoneWorld * SkinToBone * v`, drawn with the
  shape world, which is `C * P_world`. Called only by decal creation and `PackUntransformedVB`.
- `UpdateModelBound` (0x82E71770): the culling bound, offset by C.
- `NiPSysMeshEmitter::DeformBySkin`: particle emission from a skinned mesh.

## 5. Controls and near misses

Read controls: opposite flags in one binary (the Gamebryo default passes 0 and is never called from the batch loop,
only the Bethesda overrides, passing 1, are); opposite cases in one function (World reads the model matrix, SkinWorld
never does, on both platforms); the X360 registers match the PC constant tables; `this+0x38` is the pass index (bones
computed on pass 0, reused).

Data, over the gate 1a samples (36 skinned shapes in the 4 PC files, 51 in all 7 files; both stages read the NIFs with
their own readers, SHA-256 equal to the gate manifest):

| Candidate | Status | Score |
|---|---|---|
| The read rule (C excluded) | adopted | BMT's package palettes `JW * IBM` equal `BoneWorld * SkinToBone` within 4.2e-5 on 51 of 51 shapes; GLB positions within 3.6e-5 of `Root * A` on the 36 PC shapes |
| C applied (bWorldSpaceBones = 0, or CPU Deform) | refuted by the flag at all 12 Bethesda sites and by the branch | differs from the read rule on exactly the 7 shapes with C != I (one per sample), by 1.491, 0.930, 0.103, 5.709, 1.491, 1.889 and 5.710 units; elsewhere within 1.1e-5 |
| Shape world after the bones | refuted (SkinWorldViewProj = I V P, SkinWorld = I, the NoLighting identity world) | off by 12.2 to 322.9 units on 18 of the 36 PC shapes; on 12 of those the read rule matches the scene rest within 1e-4 and this candidate on 0 |
| Overall applied to the vertex | refuted (the shader reads raw v0; O enters only through M, which is skipped) | off by 12.2 to 321.9 units on the same 18, matching the scene rest on 0 |

The static files cannot choose between "C excluded" and "C applied" (27 vs 28 of 36 shapes match the scene rest; on
misterhandy's body applying C reproduces the shape node's static placement to 2.1e-5 while the read rule is 5.71 away:
the shape node moved after binding). The code decides it.

The 7 shapes with C != I, as both stages and hop R measured them:

| Sample | C translation | Rotation | Max offset if C applied |
|---|---|---|---|
| FO3 PC giantant.nif | (1.4909, 0, 0) | 0 | 1.491 |
| FO3 PC radscorpion.nif | (0.2753, -0.8881, 0) | 0 | 0.930 |
| FNV PC nv_mongrel.nif (MouthVicious:0) | (0, 0.1006, 0.0213) | 0 | 0.103 |
| FO3 PC misterhandy.nif | (0, -4.1773, 0.0911) | 2.50 degrees | 5.709 (mean 1.443) |
| FNV PS3 giantant.nif | equal to PC | 0 | 1.491 |
| FNV PS3 barkscorpion.nif (block 44) | (1.2283, 1.4345, 0) | 0 | 1.889 |
| FNV PS3 misterhandy.nif | equal to PC | 2.50 degrees | 5.710 |

## 6. The verifier's additions

1. **BSDismember palette reuse.** A partition that does not start a new bone set reuses the previous palette: the inner
   loop draws it with +0x6C only, without a +0x64 call (X360 0x82A78FAC..0x82A7903C, PC 0xB992F4..0xB9934A). The palette
   it reuses was computed the same way, so the rule is unchanged.
2. **The PC hardware-skinning predicate 0xE72C20** routes to `_Skinned`; the X360 has no such predicate (section 7).
3. **Register families** of the 1,671 skinned shaders (the table in section 3); the investigator's "c1..c4 / c44..c97"
   fits 1,152 of them.
4. **FO3's world-space branch traced** at 0xD454DE (the investigator had read only FO3's call arguments).
5. **0xE8D286 named**: `NiDX9FragmentShader::SetupTransformations` (RTTI), passing 1,3,1.

Not verified: the X360 `operator*` VMX body (the PC equivalent and the data agree with it), the X360 shader microcode,
PS3 code, `UpdateModelBound` (only its caller), the decal offset claim, and the PC Standard fallback.

## 7. The PC Standard fallback: when it could apply

The FNV PC batch loop calls the predicate at 0xB9957F and calls `_Skinned` (0xB99110) only when it returns true
(0xB99584..0xB9959D); otherwise the skinned shape takes the "Standard" path at 0xB9959F, which was not traced.
0xE72C20 (thiscall on the renderer; geometry and shader arguments):

1. geometry data (geometry+0xB8) +0x34 must be 0, else false;
2. the skin instance (geometry+0xBC) and its partition (skin+0x0C) must be non-null, else false;
3. true when the first partition's +0x28 is non-zero;
4. else true when the renderer's vtable +0xA0 returns bit 2;
5. else true when the renderer's vertex shader version ([+0x6F0]) exceeds 0xFFFE0000 and the shader's vtable +0xD4
   returns true, or when the renderer byte +0x5D5 is set and the shader's current pass (vtable +0xBC) answers its +0xA8
   with true;
6. else false.

Which of these a file decides:

- **No partition** (step 2) is a file property: an NiSkinInstance whose NiSkinPartition link is null. Unless the engine
  builds a partition at load (not read), such a shape takes the Standard path on PC, and on X360 `_Skinned` refuses it
  ("Skin partition is NULL").
- **Geometry data +0x34 non-zero** (step 1) is runtime state. In the X360 PDB layout of NiGeometryData
  (`src/BethesdaMultitool/Core/Formats/Esm/Runtime/pdb_layouts.json`) +0x30 is `m_spAdditionalGeomData` and +0x34
  `m_pkBuffData`, the renderer's buffer data; the PC layout is assumed equal, not read. Read that way, a geometry data
  block that already carries renderer buffers (from an earlier pack outside the hardware-skinned path) leaves the
  hardware path.
- **Steps 3 to 5** are renderer, hardware and shader state: the partition's buffer data (+0x28; Gamebryo's Partition
  layout would put `m_pkBuffData` there, not established), a renderer flag, and the vertex shader route. The version
  comparison passes for any vertex shader model above 0.0 (vs_1_1 encodes as 0xFFFE0101); the shader's +0xD4 test is
  untraced.

The gate samples: every skinned shape of the gate 1a corpus carries an NiSkinPartition with at least one partition and
a Bethesda shader property (129 shape bindings in the packages of the 20 samples with skins, and 75 more in the Default
GLBs that exist beside them), so none can reach the Standard path through the only trigger a file shows. The runtime triggers cannot be excluded from a file;
hop R keeps refusing a C != I shape without a partition and names this fallback.

## 8. Open

- The PC Standard path itself (0xB9959F onward) and whether the engine builds a missing partition at load.
- `Do_RenderShape` (0x82863770) and its vtable callers: which geometry, if any, the game draws through the Gamebryo
  default path.
- `UpdateModelBound` (0x82E71770), its VMX body: the culling bound offset by C.
- The decal path: the two `BSTempEffectGeometryDecal::InitializeUsing*` (CPU Deform, so a decal on a C != I mesh is
  probably offset by C; inferred).
- PS3: not read. Hop R carries the rule to PS3 samples as it carries RE-29's PC composition rule to both consoles.
- The X360 skinned shader microcode (the constant tables match PC) and the X360 `operator*` VMX body.
- Oblivion and Skyrim: not read; hop R proves their skinned shapes only where C is the identity.

## 9. What it means for BMT

- **Position matrix construction: no change.** BMT writes joint world times inverse bind, which is
  `BoneWorld_i * SkinToBone_i`; the engine draws exactly that. NiSkinData's overall transform stays metadata.
  The choice of blending those matrices is addressed by the native correction below.
- **The shape's own transform**, for a skinned shape, matters only for the culling bound, CPU-built decals and the
  non-Bethesda Gamebryo path; it does not move a drawn vertex.
- **Normals**: the engine uses `normalize(sum_i w_i (s_i R_i) n)`, not the inverse transpose. Where a rest pose differs
  from the bind pose, a consumer that blends inverse transposes differs; hop R measured the largest such spread on the
  gate 1a outputs at 0.059 (chord of unit vectors, about 3.4 degrees) on `clutter/flags/nv_ncr_flag.nif` and 0.028 on
  `creatures/centaur/nv_centaur_evolved.nif`. Recorded, not gated: the glTF consumer's skinned-normal rule is not part
  of the engine proof.
- **Hop R** (`tools/scripts/gate1a/hop_r.py`) proves a C != I binding where this draw is established from the file (an
  FO3/FNV header, a Bethesda shader property, an NiSkinPartition), checks skinned normals under the read rule, and keeps
  the refuted "C applied" rule for its self-check. Over the existing receipts gate 1a moves from 178 pass / 44 unproved
  to 185 pass / 37 unproved (the 37 are collision objects), gate 1c stays 32 / 0, Starfield 67 / 0 and Shadowkey
  22 / 9 unproved (zone placement).

### Native skin blending correction — October 27, 2026

The matrix construction above is correct, but does not authorize replacing the
weighted matrix sum with dual-quaternion blending when each joint is rigid. The
native static materializer and dynamic actor pose now select linear blending for
FO3/FNV positions, normals, tangents and bitangents. Seven independent numerical
cases cover unequal bone weights, direction normalization after bone scale,
changed-frame refresh, and retention of Oblivion's previous behavior. That last
case is a compatibility check, not an Oblivion engine-fidelity claim.

The engine proof remains scoped to the Bethesda hardware-skinned draw described
above; the untraced PC Standard fallback is still open. Legacy CPU sprite
extractors are outside this native-rendering correction.

## 10. FNV specular CPU binding — October 27, 2026

Read-only disassembly of the PC runtime image and the named Xbox 360 image closes
the CPU bindings behind the installed `SLS2047.pso` specular equation:

- PC: `TestOutput/rea-trial-20261026/FalloutNV_1.4_runtime.exe`, SHA256
  `59d8b98c48e2d3ffa8ee7da076d302749e35807b57073568e2248a2542fa0de9`.
- Xbox 360: `Sample/DebugSymbols/Fallout - New Vegas (X360)/2010-8-22 Fallout_Release_MemDebug/Fallout_Release_MemDebug.exe`
  with its matching PDB, SHA256
  `ff2188b9dc168d49a765d01cb8ed0376ac06b5cce0846b6c521cf8923cdd2312`.

### Gloss exponent

PC registration `0x00B7F0B7..0x00B7F0D7` binds `Toggles` (`c27`) to
`0x011FA2D0`. Function `0x00C02D90` reads `material + 0x38` at `0x00C02DE8`
and stores it into `c27.z` (`0x011FA2D8`) at `0x00C02E09`. Its null-material
fallback at `0x01018F5C` is 30.0f. Named Xbox function
`ShadowLightShader::UpdateTogglesConstant` (`0x82AF2E80`) matches: the read at
`0x82AF2EF0` uses `apMat + 0x38`, with fallback 30 at `0x8200D8F0`.
PDB `NiMaterialProperty` field list `0xF684` identifies offset 56 as `m_fShine`.

Thus `Toggles.z = material.m_fShine`, or 30 without a material. The Deathclaw's
authored gloss 30 is supported directly, not an estimate of an unknown global.

### Light color

PC registration `0x00B7EF64..0x00B7EF87` binds `LightColors` (`c3`) to
`0x011FA0D0`. Writer `0x00B70820` corresponds to named Xbox
`BSShaderLightingProperty::SetLight1x2x` (`0x82A5EC00`). Its ordinary directional
branch computes:

`LightColors[i].rgb = NiLight.diffuse * dimmer * geometryForcedDarkness * lightLODDimmer`

The dimmer is capped at 1 without HDR; exterior HDR additionally applies the
engine sunlight dimmer. Other render-pass-specific multipliers exist, so this
equation is not a claim about every lighting pass. PC reads diffuse RGB at
`NiLight + 0xD4/0xD8/0xDC` and stores at `0x00B70D31..0x00B70D57`. The Xbox
PDB identifies `NiLight + 0x100` as `m_kDiff`, `+0xF0` as `m_fDimmer`,
`ShadowSceneLight + 0xD0` as `fLODDimmer`, and shader property `+0x74` as
`fForcedDarkness`.

Material specular RGB is absent from this ordinary binding. Suppressing the
Deathclaw highlight with its black material tint would contradict this path.
Its original DXT1 normal texture has fully opaque alpha, so there is also no
missing alpha mask to restore. Current skinned normals, studio-light inputs
versus game lighting, and final compositing remain separate appearance checks;
these bindings alone do not establish full visual parity.
