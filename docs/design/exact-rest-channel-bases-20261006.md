# Exact rest with explicit channel bases (SceneLinearTrs)

- **Status:** accepted. Slice S1 (Shared Core) is integrated in canonical Shared: Bethesda's `09183f66` merged unchanged as `b5ac32c6` (34 files), recorded by `5440b32e` (`docs/validation/exact-rest-integration-20261007.json` in Shared). Slice B1 (this repository's NIF reader, section 13) follows with the Shared pin bump. The exact writer carriers S2 and S3 and the raw-amplitude rotation slice S4 are separate claims (section 0).
- **Date:** 2026-10-06 (design); this repository copy 2026-10-07.
- **Origin:** this is the winning design of the exact-rest design round, "engine-faithful linear-slot components", with the judge's grafts applied. Section 19 lists each blocker and how it is resolved. The drafting worktree, the designs it chose between and every receipt cited below are under `TestOutput/exact-rest-*` (gitignored, local to the BMT checkout).

## 0. Rulings and changes since the design

This copy keeps the design as written and records here what overtook it. Where a later section conflicts with this one, this one holds.

**Owner ruling 4, 2026-10-06 (answers to the design's questions):**
- Writers carry the exact rest: a GLB parent-side helper pair, and a Blender direct parent-inverse with a Blender package version bump ("a version update" is fine).
- Approximated writer rows, where any remain, use the size-relative 2^-11 rest-extent budget (question 1 of section 20).
- Raw-amplitude rotation samples: yes, as a slice after the Core form (question 3).
- Layer mixing on the new node form: per property; the stored slot is the rotation rest only under partial rotation weight (question 9).

**The slices therefore read** (the Shared mailbox records the same names, `INTER-SESSION.md`, BMT notes of 2026-10-06 and 2026-10-07):
- **S1:** the Shared Core form, validation, evaluator and analyses, the writer-side measurement `SceneLinearRestFidelity` and the direct-path GLB guard (section 15). Integrated.
- **B1:** the BMT reader (section 13) with its tests, after S1 and a pin bump.
- **S2:** the EXACT GLB carrier, the design's section 10.3 (two parent-side helpers and clip-scoped STEP resets). The design called it "Stage 2".
- **S3:** the EXACT Blender carrier, the design's section 11.2 (a direct parent-inverse, package version bump). The design called it "Stage 2".
- **S4:** raw-amplitude rotation samples on `SceneTransformTrack`, the design's "Part B" (section 20, question 3).
- **B2:** the BMT writer assertions after S2 and S3.

The approximate "Stage 1" writers of sections 10.2 and 11.1 are **superseded**: no slice builds them. They stay below as the record of the approach the ruling replaced, and every "Stage 1" statement elsewhere is superseded where it conflicts. `SceneLinearRestFidelity` stays: it measures and reports what any writer still approximates, under the 2^-11 budget.

**RE numbering.** The engine facts this design cites as RE-26 are recorded as **RE-29** in `docs/formats/nif-animation-engine-behavior-20260925.md`: RE-26 to RE-28 were assigned to the XnGine engine reads (`docs/formats/xngine-display-chirality-20261006.md`). This copy writes RE-29; the drafts' receipts say RE-26 (question 8 of section 20).

**The integrated API** (canonical Shared main; read the sources there, this list is a summary):
- `Slfx77.Multitool.Core.Models.SceneLinearTrs`: the constructor `SceneLinearTrs(Vector3 translation, Matrix4x4 rotationSlot, Vector3 scale)` checks translation, then the slot, then scale, and names the first failing parameter; `Translation`, `RotationSlot`, `Scale`, `ToMatrix()`, `ComposeWith(translation, scale)`. As section 5.1, with that refinement.
- `SceneNode(string name, SceneLinearTrs transform, ...)` and `SceneNode.LocalLinearTrs`, as section 5.2; `SceneComponentBase` (internal), as section 5.3.
- `Slfx77.Multitool.Core.Models.Export.SceneLinearRestFidelity`: `MaximumAngleDegrees`, `MaximumExtentRatio`, `Targets`, `WrittenComponents`, `Measure`, `CreateRows`; `SceneLinearRestMeasurement` and `SceneLinearRestNode`, as section 5.4, with two refinements: `ExtentRatio` is zero for a zero displacement even at a zero extent, and a slot-replacing clip is exact for its node only when the writer composes each sampled rotation with the source's own scale (a reflected slot's written scale is negated, so such a writer keys the stored scale).

**Measured since the design.** Shared's measurement composes the written local with `SceneTrs.ToMatrix`, which builds the rotation in Float32. On that path the slaughterfish rest ratio is 4.3614e-4 at Bip01 Tail2 (0.041989 units) against the 4.3611e-4 of section 3.3, which rounds a binary64 rotation matrix once; the normalized-static control is 5.0737e-4 on both paths, over the budget (`TestOutput/exact-rest-b1-20261007/receipts/linear-rest-census-receipt.json`).

**Corrected 2026-10-07 (first retail run).** The document under test composes the stored words only for the linear-slot pelvis; its other 25 nodes (E <= 1e-5) carry the cut-1a TRS rule's rebuilt matrices, and Shared defines the exact rest by the document's own local transforms. Its rest extent is therefore 96.2749546 units, not the 96.2748419 that composing every node's stored words gives (the whole 1.127e-4 is in Y: Bip01 Tail2, the Y minimum, moves by -1.149e-4). On the Float32 path the ratio is 4.36139e-4 (0.0419892 units), the normalized-static control 5.07372e-4; still within and over 2^-11 respectively. The census sample was corrected to these values; diagnosis and both reproductions in `TestOutput/exact-rest-extent-diagnosis-20261007/`.

**B1 as staged** (`TestOutput/exact-rest-b1-20261007/`; section 13 holds the design): `NifModelTransform.Resolve` returns the stored components for the Matrix kind (`NifModelTransformResult.Linear`); `NifModelNodeReader.CreateNode` builds the linear-slot node; `NifModelLinearSlotDiagnostics` reports `bmt.nif.linear-slot-clip-start` for the free-running clip only. The census rows of section 3.1 are pinned in `tests/BethesdaMultitool.Tests/Core/Modeling/Samples/cut2-nif-linear-rest-census.jsonl`, derived from the census by a script that re-reads every word from the archives.


## 1. Owner ruling

> "Exact in Shared: add a Shared node form that keeps the exact stored matrix and gives the animated channels explicit base values. The document stays exact; each writer reports its own approximation." (owner, 2026-10-06)

The ruling rules out two alternatives:
- O1: refusing the channel.
- O2: a reader-side TRS approximation.

This design adds no reader-side decomposition and no second decoder. BMT keeps one decode path.

## 2. The case

**Source.** Oblivion `meshes/creatures/slaughterfish/skeleton.nif`: 20.0.0.4/uv11/bs11, 21,581 B, sha256 `acbbcfdedbe2771975e554e0acef51e40a4d399b26a6ef62d30621106f7b9fc7`.

**The node.** Block 16 is NiNode 'Bip01 Pelvis'. It stores a Matrix33 that is not orthonormal:
- E = max|R R^T - I| = 1.3561577e-3
- singular values 1.0000000046, 0.9989972127, 0.9989972037
- det 0.997995
- scale 1.0
- translation (-1.9672584e-6, 14.63418, 11.217001)

**The driver.** NiTransformController 19 drives it through NiTransformInterpolator 20 and NiTransformData 21:
- 14 quaternion TBC keys.
- Translation and scale statics are the -FLT_MAX sentinel (0xFF7FFFFF).
- The static rotation is a valid but non-unit quaternion.

**Why it is red today.**
- BMT's cut-1a TRS rule (`NifModelTransform.Resolve`, tolerance 1e-5) makes the node matrix-only.
- Shared then refuses the clip at `SceneAnimationValidation.cs:61`: "Transform channels require explicit authored base components; matrix decomposition is not implicit."
- The K1 row fails at `Cut2NifK1CoverOracleTests.cs:106` (`SceneValidation.ValidateStructure`).

## 3. Evidence

### 3.1 Census (measured)

**Method.**
- Script: `TestOutput/exact-rest-census-20261006/exact_rest_census.py` (sha256 `dea4d7c7...`). It imports `nif_feature_probe.py` unmodified (sha256 `e3c298ad...`).
- Matrix-only means E > 1e-5. E is computed in double with `NifModelTransform.OrthonormalityError`'s expression order, and every node with E > 1e-6 is re-checked with the scalar function (0 mismatches).
- The supplement row uses a second, separate instrument: K1/K2's nif.xml walker.

| Population (instrument) | Files walked | Declined | NiAVObjects | Matrix-only | Driven, embedded keyed | Driven, paired .kf keyed |
|---|---|---|---|---|---|---|
| Oblivion, 10 BSAs (probe, cut2) | 2,899 | 8,986 | 3,991 | 1 | 1 | 1 |
| FNV PC, 11 archives (probe, cut1b then cut2) | 25,205 | 0 | 140,598 | 0 | 0 | 0 |
| FO3 PC, 6 archives (probe) | 20,594 | 0 | 110,685 | 1 (undriven) | 0 | 0 |
| FNV X360 (probe, big-endian) | 19,039 | 0 | 102,407 | 0 | 0 | 0 |
| FNV PS3 (probe, big-endian) | 18,967 | 0 | 102,531 | 0 | 0 | 0 |
| Oblivion probe-declined .nif (nif.xml walker, supplement) | 8,321 | 656 | 68,795 | 580 | 404 | 227 |

**In-scope hits: 2 of 460,212 finite NiAVObjects.**
- The slaughterfish pelvis. It is driven by embedded controller 19 and named by 18 paired .kf.
- FO3 `weapons/2handhandle/minigunshellcasing.nif` block 2 'Root' (4,303 B, sha256 `6d8f160c4a7d0df9c91ec2d3b46e29b71dfa6cade806d9ab83138c0d26bdb9a7`, 20.2.0.7/uv11/bs34).
  - Rows (0,1,0), (-1,0,0), (0,0,0.6); E 0.64; det 0.6.
  - Undriven: no controller, no sequence, no .kf.

**E distribution in the probe corpus.**
- It is bimodal: 460,209 nodes are at or below 1e-6.
- One node is in (1e-6, 1e-5]: slaughterfish 'Bip01 Tail' at 5.79e-6. It stays TRS.
- None is in (1e-5, 1e-3), so the 1e-5 tolerance is robust there.
- Every FNV node on all three platforms is at or below 1e-6.

**Supplement.**
- 580 matrix-only nodes in 22 files, all driven: 570 by keyed drivers, 10 by constant-only drivers.
- E reaches 7.50e-3. 38 further nodes sit in (1e-6, 1e-5].
- Minimum singular value 0.99607; every hit has det > 0 and scale 1.0 (one is 1.000001).
- The Shivering Isles grummite `skeleton.nif` holds 61 driven bones. Only its 20.0.0.5 key keeps it out of BMT.

**Drivers of the 581 driven matrix-only nodes: 13,996 transform drivers.**
- Rotation is never notDriven: 7,849 keyed, 2,462 keyed+fallback, 3,685 constant.
- 12,502 of them drive translation and/or scale; among those, rotation is keyed in 9,550 and constant in 2,952.
- So every measured clip replaces the rotation slot. The slot-retaining branch of section 6 is exercised only by synthetic tests.

**Pelvis drivers.**
- Embedded: rotation keyed (14 TBC); translation and scale notDriven.
- 18 paired .kf:
  - Rotation is keyed in 17 and constant in `swimturnright.kf`.
  - Translation is keyed in `specialidle__jump.kf` (LINEAR) and `swimhandtohandattackequip.kf` (B-spline).
  - Scale is keyed only in `specialidle__jump.kf`.

**Controls.** Each one discriminates:
- Misaligned read: reading the nine words 2 words early (census) or 3 words early (supplement) pushes 460,212 of 460,212 and 68,795 of 68,795 NiAVObjects over 1e-5, against 2 and 580 for the true read. A hit list alone could not show the read is aligned.
- Convention: using R^T R or float32 arithmetic flips 0 nodes.
- Cross-instrument: on the 597 Oblivion files both walkers read, all 3,991 NiAVObjects have bit-identical words and equal E.

**Unmeasured.**
- 656 Oblivion .nif files are read by neither instrument.
- 9 Oblivion .kf were declined, including endgame `entry.kf` and `battle.kf`.
- Skyrim LE/SE were not read.
- Two NaN-translation 'PipBoyArm' nodes per Fallout population still make `NifModelTransform.Resolve` throw. That is a separate path and is unchanged.

### 3.2 Engine RE, numbered RE-29

The request called this item RE-25 and the drafts RE-26. RE-25 is the NiBillboardNode section of `docs/formats/nif-animation-engine-behavior-20260925.md` and RE-26 to RE-28 are the XnGine engine reads, so the item is recorded there as RE-29 (section 0).
- Investigator receipts: `TestOutput/exact-rest-re-20261006/`
- Independent verifier receipts: `TestOutput/exact-rest-re-verify-20261006/`

| ID | Finding | Label | Verifier |
|---|---|---|---|
| Q1a-Q1d | NiAVObject::LoadBinary reads translation, the NiMatrix3 and the uniform scale raw, in file order. The 3x3 is any 3x3, read with integer or bit-preserving moves. Nothing normalizes. Addresses: X360 0x82E23A90 (NiMatrix3::LoadBinary 0x82E20DC0); FNV PC 0xA5A510; FO3 0xC87CF0; Oblivion 1.2.0.416 0x707F00; Remaster 0x14670B850 | read from code | confirmed (wording: "no floating-point arithmetic") |
| Q1e | The scale is loaded raw with its sign and never folded into the matrix. The animation path stores fabs(scale): X360 0x82D899B8, FNV PC 0xA367A3, Oblivion 0x6C3D62, FO3 0xCE0BD8, Skyrim 0xC0F1DF | read from code | confirmed with correction: gameplay NiAVObject::SetScale callers exist (X360 0x82284C88) |
| Q1f | A clone copies m_kLocal bit for bit (X360 NiAVObject::CopyMembers 0x82E23870) | read from code | confirmed |
| Q2a-Q2c | World = parent.world * local through NiTransform::operator*, using the stored 3x3 verbatim, child offsets included (FNV PC 0x62C250, Oblivion 0x53D7A0, FO3 0x613320). Emulated 320/320 at PC24 (binary32) and PC53 (binary64 intermediates); controls fail | read from code, emulated | confirmed |
| Q3a | NiTransformController::Update writes translation when t.x != -FLT_MAX. It writes all nine slot entries through ToRotation(q) when q.x != -FLT_MAX, replacing the stored matrix wholesale. It writes fabs(scale) when s != -FLT_MAX. It writes nothing else. Addresses: X360 0x82D896E0; FNV PC 0xA36680; FO3 0xCE0960; Oblivion 0x6C3C40; Skyrim 0xC0F0F0 | read from code | confirmed |
| Q3b | ToRotation is the plain formula with no normalization: ToRotation(k u) = (1 - k^2) I + k^2 R(u). Addresses: FNV PC 0x4F0180, Oblivion 0x47C600, X360 0x82330CC8 | read from code, emulated 364/364 | confirmed |
| Q3c | A .kf writes through the same Update. NiBlendTransformInterpolator::StoreSingleValue normalizes a valid rotation exactly and passes translation and scale through. When there is no value, nothing is written. Addresses: FNV PC 0xA40B30 -> 0xA38560; X360 0x82DA00A0; Oblivion 0x6CBDF0 -> 0x715340 | read from code | confirmed |
| Q3d | An unkeyed channel outputs the raw static. A -FLT_MAX sentinel leaves the node component bit for bit; a valid static is written on every update. Addresses: FNV PC 0xA3FDB0, X360 0x82D9D9A8, Oblivion 0x6D60B0 | read from code | confirmed |
| Q3e | X360 and Oblivion setters drop NaN or infinite samples. FNV PC NiTransformInterpolator::Update has no such filter | read from code | confirmed (scope note) |
| Q3f | Binding a .kf replaces the embedded interpolator with a blend interpolator (FNV PC StoreTargets 0xA32C70) | read from code | confirmed |
| Q4 | When translation or scale is driven and rotation is the sentinel, ToRotation is never called, so the stored non-orthonormal matrix stays for the whole clip. A valid static rotation with no keys counts as driven | read from code | confirmed |
| Q5a, Q5b | Stop and Deactivate restore nothing; nodes keep their last values | read from code | confirmed |
| Q5c | Rest is the load or clone state until each component's first write; there is no return to rest | inferred | consistent |
| Q6a | Nothing on the load, link, clone, channel-write or update path orthonormalizes or decomposes. Among 193,778 X360 PDB records there is no NiMatrix3 orthonormalize routine | read from code | confirmed |
| Q6b, Q6c | Bone LOD does not touch transforms. NiSkinData loads verbatim; X360 skinning uses a general inverse | read from code | confirmed (Q6b with correction) |
| Q6d | FromRotation (X360 0x82E46A70) runs only on runtime paths. These include NiPathInterpolator, NiLookAtInterpolator and BSRotAccumTransfInterpolator during clips | read from code | confirmed with correction |
| Q6e | The engine's FromRotation of the pelvis matrix round-trips with a 2.594e-3 element error | emulated | confirmed |
| M1 | The stored pelvis matrix equals ToRotation of the interpolator's non-unit static quaternion (\|q\|^2 0.9993215) within 2.934e-8, with 6 of 9 words bit-equal. Controls miss by 6.785e-4 (normalized static or key 0) and 1.04 (transpose) | measured (one record) | confirmed |
| M2 | The static is the engine's own t = 0 sample: FastNormalize(FastNormalize(key 0)) within 1 to 2 ulp. 17 animated nodes store ToRotation(static) within 5.96e-8. The embedded path has no jump at clip start; a .kf binding normalizes and departs about 6.8e-4 from the stored rest | measured (one file) | confirmed with corrections (17 nodes, not 18; the .kf path departs) |
| RE-21 (existing) | Multi-sequence blending: ComputeNormalizedWeights (FNV PC 0x00A37260) normalizes the weights. BlendValues (0x00A40C10) takes weighted means of translation and scale over the entries that supply them and normalizes the sign-aligned weighted quaternion sum | read from code | confirmed (RE-21) |

Open RE items:
- X360 VMX128 fused rounding.
- x87 precision control during play.
- FNV/FO3 NiAVObject flag 0x200.
- Havok writers: hktoNiTransform, SetBipTransform, and the bhkBlendCollisionObject early return on Havok state 3.
- PC NiTransform::Invert.
- Non-finite statics.
- When an actor's embedded clip plays before a .kf binds.

### 3.3 Design measurements (measured, this round)

`TestOutput/exact-rest-final-design-20261006/verify_pelvis_rest.py` and `.json` recompute these from the committed K1 record `tests/.../Samples/cut2-nif-k1-keyed-expectations.jsonl` (file sha256 `9a53b288...`). Peak working set was 33.3 MiB, and the memory gate was checked before each run.

**Written polar rotation:**
- XYZW (-0.48887292, 0.5107113, -0.48887292, 0.5110582)
- bits `befa4d8d 3f02bdfa befa4d8d 3f02d4b6`

**Rest linear residual and bounds:**
- Max element 6.784e-4.
- Spectral ||A B^-1 - I|| = 1.0028e-3 for vectors and ||A^-T B^T - I|| = 1.0038e-3 for normals. The angle bound is 0.0575 degrees.
- The exact maximum direction change of the polar factor is 0.0287 degrees.

**Polar characterization:**
- slot * written^T is symmetric within 7.2e-8, with smallest eigenvalue 0.999.
- Control: the normalized interpolator static breaks symmetry by 7.1e-4.

**Rest positions (26 skeleton node origins):**
- Extent 96.2748 units, which is 1.37554 m at BMT's 69.9904 units per meter.
- Worst displacement: Bip01 Tail2 (block 46), 0.041986 units = 0.5999 mm.
- Direct children: 0.01228 to 0.01235 units (0.175 to 0.176 mm).
- Ratio 4.3611e-4 against 2^-11 = 4.8828e-4, a 10.7 percent margin.

**Position controls:**
- Writing the normalized static instead moves Bip01 Tail2 by 0.048847 units (0.6979 mm), ratio 5.0737e-4. That is above 2^-11, so the extent bound distinguishes the polar choice.
- The transposed slot moves it by 73.5 units.

**Clip start** (writer-exactness receipt `pelvis_writer_bounds.json`):
- The document's '(controllers)' first frame departs from the exact rest by 6.785e-4 per element.
- Children move 0.0143 units (0.205 mm).

**Judge recheck:**
- The exact GLB carrier's (S2, the design's "Stage 2") helper factors reproduce the rest within 9.2e-8 relative.
- A polar TRS without helpers misses it by 6.784e-4.

## 4. Decision

Shared gains one node form, `SceneNode(string, SceneLinearTrs, ...)`. It stores a node the way Gamebryo stores it: the stored translation, the stored rotation slot exactly as written (any finite 3x3), and the stored scale.

**Rest and the existing representations:**
- `LocalTransform` is their element-wise composite, so the rest is the stored matrix bit for bit.
- `LocalTrs` stays null, so every consumer not yet taught the form keeps refusing it with its existing message (fail closed).

**Channels replace components as `NiTransformController::Update` does (Q3a, Q3d, Q4):**
- A driven quaternion or Euler rotation replaces the whole slot.
- A driven translation or scale replaces only its own component.
- Every undriven component keeps its stored value, the non-orthonormal slot included.

**Layers and writers:**
- Layers keep Shared's per-property mixing. The stored slot is the rotation's rest under partial weights.
- **Superseded (section 0):** writers that cannot hold the exact rest beside component channels write the node as stored translation and scale with the slot's polar rotation. They report shared, identical rows (Stage 1).
- Exact writer carriers are specified as Stage 2. **Since owner ruling 4 they are the writers: S2 (GLB, section 10.3) and S3 (Blender, section 11.2).**

**BMT** emits the form wherever the unchanged cut-1a rule returns Matrix (E > 1e-5).

**Slaughterfish K1 row:** it turns green with slice S1 (Shared Core), the BMT reader slice, and a pin bump. K1 neither evaluates poses nor runs writers.

## 5. Contract

All new Shared files follow the newer Core convention:
- an SPDX `// SPDX-License-Identifier: 0BSD` header;
- a file-scoped namespace;
- one type per file;
- XML docs on public and internal members;
- no partial types;
- the surrounding file's brace style.

### 5.1 `SceneLinearTrs` (A `src/Slfx77.Multitool.Core/Models/SceneLinearTrs.cs`)

```csharp
/// <summary>Stored local components whose rotation slot is the source's stored linear matrix, kept exactly as stored.</summary>
/// <remarks>
///     Models a source that stores translation, a 3x3 rotation slot and scale separately and animates by replacing whole
///     slots, such as a Gamebryo NiAVObject (NiPoint3, NiMatrix3 and a uniform float scale). The slot may be any finite
///     3x3, including a non-orthonormal, reflected, sheared or singular one; it is never decomposed, normalized or
///     orthonormalized. Rest composes scale, then the slot, then translation for row vectors, element by element. A
///     quaternion or Euler rotation channel replaces the whole slot with its rotation matrix; translation and scale
///     channels replace their own components; every undriven component keeps its stored value. Properties are get-only,
///     so no with-expression can produce an unchecked value; the default value is invalid and is rejected by
///     <see cref="SceneNode" />.
/// </remarks>
public readonly record struct SceneLinearTrs
{
    /// <summary>Retains finite stored components without decomposition, normalization or rounding.</summary>
    /// <param name="translation">The stored local translation, the translation channel's base.</param>
    /// <param name="rotationSlot">The stored rotation slot in row-vector form (v' = v * slot): any finite upper 3x3, a
    ///     zero translation row and the fourth column (0, 0, 0, 1). For a column-vector source matrix R this is R transposed.</param>
    /// <param name="scale">The stored scale, the scale channel's base, including zero and negative components; a uniform
    ///     source scale repeats on every axis.</param>
    /// <exception cref="ArgumentException">A component is not finite, or the slot is not a pure linear matrix.</exception>
    public SceneLinearTrs(Vector3 translation, Matrix4x4 rotationSlot, Vector3 scale);

    /// <summary>The stored local translation.</summary>
    public Vector3 Translation { get; }

    /// <summary>The stored rotation slot exactly as authored; it need not be a rotation.</summary>
    public Matrix4x4 RotationSlot { get; }

    /// <summary>The stored local scale.</summary>
    public Vector3 Scale { get; }

    /// <summary>Composes the stored components into the exact rest matrix.</summary>
    /// <returns>Upper element (r, c) is the Float32 product Scale[r] * RotationSlot[r, c]; the translation row is copied,
    ///     signed zero included; the fourth column is (0, 0, 0, 1). A product that overflows Float32 yields an infinite
    ///     element, which scene validation rejects ("Node transforms must be finite affine matrices.").</returns>
    public Matrix4x4 ToMatrix();

    /// <summary>Composes sampled translation and scale with the unchanged stored slot, for clips that leave rotation undriven.</summary>
    /// <param name="translation">The sampled translation, or <see cref="Translation" /> when undriven.</param>
    /// <param name="scale">The sampled scale, or <see cref="Scale" /> when undriven.</param>
    /// <returns>The row-vector local matrix under the element rule of <see cref="ToMatrix" />.</returns>
    public Matrix4x4 ComposeWith(Vector3 translation, Vector3 scale);

    /// <summary>The element rule shared by rest, slot-retaining clips and partially weighted slots.</summary>
    internal static Matrix4x4 Compose(Vector3 translation, in Matrix4x4 slot, Vector3 scale);

    /// <summary>Validates even a default value before a consuming node retains it.</summary>
    /// <exception cref="ArgumentException">"Linear-slot components require a finite translation and scale and a finite
    ///     rotation slot whose translation row is zero and whose fourth column is (0, 0, 0, 1)."</exception>
    internal static void Validate(in SceneLinearTrs value, string argumentName);
}
```

Validation details:
- The slot comparisons are exact: M14, M24 and M34 are 0, M41, M42 and M43 are 0, and M44 is 1. A -0.0 passes as zero.
- The constructor does not check the composite. That keeps BMT's existing overflow report, which carries the Scale offset (`NifModelNodeReader.ReadFacts`), as the first failure.

Why the element rule matters:
- `CreateScale * slot * CreateTranslation` is equal in value but rewrites -0.0 as +0.0. It changed 4 of 4 negative zeros on a synthetic slot (`exact-rest-design-engine-components-20261006/design_checks.json`, check B).
- A Float32 product equals the exact double product rounded once. So the element rule is bit-identical to BMT's `NifModelTransform.ComposeMatrix`, which also builds the NiSkinData inverse binds.

### 5.2 `SceneNode` (M `src/Slfx77.Multitool.Core/Models/SceneNode.cs`)

```csharp
/// <summary>Retains stored components whose rotation slot is the exact source matrix, for channels that replace whole slots.</summary>
/// <param name="name">The source label, which need not be unique.</param>
/// <param name="transform">The stored translation, rotation slot and scale; never decomposed or normalized.</param>
/// <param name="children">Ordered child node indices.</param>
/// <param name="meshIndex">An optional reusable mesh index.</param>
/// <param name="extrasJson">Optional object-shaped source metadata.</param>
/// <param name="skinIndex">An optional skin index bound to this mesh instance.</param>
/// <param name="presentation">Optional camera-dependent presentation inherited by descendants.</param>
/// <param name="morphWeights">Optional complete rest weights overriding the mesh defaults for this placement.</param>
/// <param name="cameraIndex">An optional authored camera definition placed by these components.</param>
/// <exception cref="ArgumentException">The components are invalid, including a default value.</exception>
/// <remarks><see cref="LocalTransform" /> is <see cref="SceneLinearTrs.ToMatrix" />, so rest is the stored matrix;
///     <see cref="LocalTrs" /> stays null, so a consumer that requires quaternion components keeps refusing this node.
///     Transform, Euler and basis channels may target it.</remarks>
public SceneNode(string name, SceneLinearTrs transform, IEnumerable<int>? children = null,
    int? meshIndex = null, string? extrasJson = null, int? skinIndex = null,
    SceneNodePresentation? presentation = null, IEnumerable<float>? morphWeights = null, int? cameraIndex = null)
    : this(name, LinearRest(transform), children, meshIndex, extrasJson, skinIndex, presentation, morphWeights, cameraIndex)
{
    LocalLinearTrs = transform;
}

/// <summary>Stored components with a general linear rotation slot, or null for TRS, Granny 2 and matrix-only nodes.</summary>
/// <remarks>Exclusive with <see cref="LocalTrs" /> and <see cref="Granny2Transform" /> by construction, and
///     <see cref="LocalTransform" /> equals <see cref="SceneLinearTrs.ToMatrix" /> bit for bit. A translation or scale
///     channel replaces that component and keeps the stored slot; a quaternion or Euler channel replaces the whole slot;
///     a transform basis multiplies after the composed components; undriven components keep these values.</remarks>
[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
public SceneLinearTrs? LocalLinearTrs { get; }   // declared directly after LocalTrs

/// <summary>Validates the components, then composes the exact rest matrix.</summary>
private static Matrix4x4 LinearRest(in SceneLinearTrs transform);
```

The `LocalTrs` summary becomes: "Explicit authored quaternion components, or null for a matrix-only, linear-slot or Granny 2 node."

### 5.3 `SceneComponentBase` (A `src/Slfx77.Multitool.Core/Models/SceneComponentBase.cs`, internal)

```csharp
/// <summary>Reads a node's explicit component base without decomposing a matrix-only node.</summary>
internal static class SceneComponentBase
{
    /// <summary>Whether the node declares explicit component bases: authored TRS or linear-slot components.</summary>
    internal static bool Has(SceneNode node);

    /// <summary>The components a clip or layer starts from: authored TRS, or the stored translation and scale with an
    ///     identity placeholder rotation that composition reads only after a rotation sample has replaced it.</summary>
    internal static SceneTrs Seed(SceneNode node);

    /// <summary>Composes sampled components: authored TRS nodes and replaced slots use SceneTrs.ToMatrix (bit for bit
    ///     the TRS-node arithmetic); a retained slot uses SceneLinearTrs.ComposeWith(translation, scale).</summary>
    internal static Matrix4x4 Compose(SceneNode node, in SceneTrs components, bool slotReplaced);
}
```

### 5.4 Shared writer measurement (A, `src/Slfx77.Multitool.Core/Models/Export/`, public)

These types are public because `Media.Blender` references Core but not Media, and only `Core.Tests` sees Core internals. Both writers must report identical numbers. `SceneBillboardSourceScaleFidelity` is the precedent: a public Core class whose dotted reason codes both writers emit.

```csharp
/// <summary>Measures and reports how a writer that writes linear-slot nodes as translation, rotation and scale
///     approximates their exact rest; the document is never changed.</summary>
public static class SceneLinearRestFidelity
{
    /// <summary>The accepted direction change of any local vector or normal, in degrees (the writers' rotation budget).</summary>
    public const double MaximumAngleDegrees = 0.1;

    /// <summary>The accepted rest position displacement as a fraction of the rest extent: 2^-11, about 0.94 px of a
    ///     1,920 px frame the model fills (precedent: BlendFidelityBounds.SkinDisplacementExtentRatio).</summary>
    public const double MaximumExtentRatio = 1d / 2048;

    /// <summary>Lists, ascending, every node with SceneNode.LocalLinearTrs that a driven transform channel, an Euler
    ///     channel or a transform basis of any clip targets. Matrix channels do not count.</summary>
    public static IReadOnlyList<int> Targets(ModelDocument document, CancellationToken cancellationToken = default);

    /// <summary>The components a TRS-only writer writes: the stored translation, the slot's proper polar rotation and the
    ///     stored scale. For a reflected slot it uses the proper factor of the negated slot with every scale component
    ///     negated; for a singular slot, a proper completion. Deterministic, so every writer writes the same bits.</summary>
    public static SceneTrs WrittenComponents(SceneLinearTrs components);

    /// <summary>Measures every target and the rest displacement of writing all targets with their written components.</summary>
    /// <exception cref="InvalidDataException">The document is not a validated single-parent forest.</exception>
    public static SceneLinearRestMeasurement Measure(ModelDocument document, CancellationToken cancellationToken = default);

    /// <summary>One row per target and one document row; Approximated within budget, else Degraded. Never a writer
    ///     limitation: the writer writes and reports.</summary>
    /// <param name="outputMetersPerSourceUnit">The writer's declared unit factor times its scale, for text only; null when
    ///     the document declares no units.</param>
    public static IEnumerable<ModelFidelityRow> CreateRows(SceneLinearRestMeasurement measurement,
        double? outputMetersPerSourceUnit, CancellationToken cancellationToken = default);
}

/// <summary>One linear-slot target's written components and its pose-independent local bounds.</summary>
public sealed record SceneLinearRestNode(int NodeIndex, SceneTrs WrittenComponents,
    IReadOnlyList<double> SingularValues, double MaximumElementError, double AngleBoundDegrees,
    double PolarDirectionDegrees, IReadOnlyList<int> SlotReplacingClips);

/// <summary>The measured rest approximation of writing every target with its written components.</summary>
public sealed record SceneLinearRestMeasurement(IReadOnlyList<SceneLinearRestNode> Nodes,
    double MaximumDisplacement, int? WorstNode, double RestExtent, string? Limitation)
{
    /// <summary>MaximumDisplacement / RestExtent; null when unmeasured or the extent is zero.</summary>
    public double? ExtentRatio { get; }
    /// <summary>True when there is no limitation, every node angle is within budget and the ratio is within budget.</summary>
    public bool IsWithinLimits { get; }
}
```

Internal helpers, one type per file:
- `SceneLinearSlotPolar` (A, internal): a binary64 one-sided Jacobi SVD of a 3x3, with a fixed cyclic sweep order, at most 32 sweeps, and a stop when every normalized column dot product is below 2^-52. It provides the polar factor, singular values and the spectral norm.
  - Core has no SVD today. Media's `ModelGltfAffineFactorization` is internal to Media and unreachable from `Media.Blender`.
- `SceneLinearRestPositions` (A, internal): composes rest worlds in binary64 from the Float32 local coefficients, once exact and once with every target's `WrittenComponents(...).ToMatrix()`.
  - It compares every scene-reachable node origin, every scene-reachable mesh instance at its default morph weights (rigid: v * W), and every skinned instance (InverseBind: sum of w * v * IB * W; JointLocalIdentity: sum of w * v * W).
  - Bounds follow `ModelGltfAffineMeasurement`: 65,536 nodes, 2^21 vertices, 2^25 deformation work.
  - Absolute morph targets, Granny 2 frames, rigid palette bindings, non-standard world composition or an exceeded bound return a `Limitation` and never a partial number.
  - RestExtent is the bounding-box diagonal of every scene-reachable node origin and drawn exact-rest position. Node origins are included so that a skeleton without geometry has an extent.

### 5.5 Invariants

1. At most one of `LocalTrs`, `Granny2Transform` and `LocalLinearTrs` is non-null, by construction (one constructor each, get-only properties).
2. `LocalTransform == LocalLinearTrs.ToMatrix()` bit for bit.
3. The slot is finite and pure linear, and translation and scale are finite. The slot is never required to be orthonormal or invertible; Shared does not import BMT's 1e-5 tolerance.
4. `WorldComposition` is Standard and `RigidSkinBinding` is null (validated, section 7).
5. Core semantics never decompose or orthonormalize the slot. Only the writer-side measurement factors it, and only to write and report an approximation.

## 6. Semantics

**Notation.**
- Shared row vectors: v' = v M.
- S(s) = `CreateScale(s)`, Q(q) = `CreateFromQuaternion(q)`, T(t) = `CreateTranslation(t)`, and C(t, A, s) is the element rule of 5.1.
- The base is (t0, L, s0) = `LocalLinearTrs`.
- For a NIF:
  - L = R^T, where R is the stored NiMatrix3 and file word 3r+c = R[r][c] (RE-20 convention).
  - s0 = (s, s, s), with the stored sign.
  - t0 is the stored translation.
  - Gamebryo's column form is x_parent = t + s R x.

**Rest.**
- L_rest = C(t0, L, s0) = `LocalTransform`. For s = 1, every element is a stored word bit for bit.
- Engine (read from code, verified): NiAVObject::LoadBinary loads t, R and s raw (Q1a-Q1d), a clone copies them bit for bit (Q1f), and nothing orthonormalizes (Q6a).

**One clip c at time tau.** Times pass through the clip and controller clocks as today.
- Driven components:
  - D_T: a translation track whose state is Keyed or Constant.
  - D_S: the same for scale.
  - D_R: a rotation track whose state is Keyed or Constant, or any Euler track.
  - NotDriven tracks drive nothing.
- t = D_T ? sample : t0, and s = D_S ? sample : s0.
- local = D_R ? `SceneTrs(t, q(tau), s).ToMatrix()` : C(t, L, s).
  - The first case is bit for bit the arithmetic of a TRS node.
- With a transform basis Post in c: local = local * Post.
- A clip with no transform, Euler or basis driver on the node leaves `LocalTransform` exactly.
- A matrix channel's sample is the local; it stays exclusive with component channels and bases.
- World = local * parentWorld, Standard composition only.

**Engine mapping** (Q3a, Q3d, Q4, read from code and verified):
- A driven rotation replaces all nine slot entries with ToRotation(q).
- An undriven sentinel channel leaves the node component bit for bit; a valid static writes every update. That is exactly the difference between NotDriven and Constant.
- Translation-only or scale-only driving never calls ToRotation, so the stored non-orthonormal matrix stays. That is the C(t, L, s) branch.
- Q(q) in row form equals ToRotation(q) transposed. A Float32 model of both formulas agrees on 20,002 of 20,002 quaternions, including the pelvis static; the untransposed control agrees on 1 (identity only), and the (1 - a) - b diagonal control on 5,069 (`design_checks.json`, check A; not run on .NET).
- Measured scope: every corpus clip replaces the slot (section 3.1). The slot-retaining branch rests on Q4 and on synthetic tests.

**Quaternion normalization** is unchanged Shared policy: `ScenePoseChannel.NormalizeRotation` normalizes every sample in double. RE-17 and RE-24 settle what the engine does:
- The .kf path normalizes exactly before SetRotate (Q3c), so sequence clips match the engine up to float-versus-double last bits.
- The embedded non-manager path passes FastNormalize output, unnormalized, to ToRotation. The RE-17 verifier bounds that as a non-rotation within scale 1 +- 9.7e-4. A unit channel cannot hold it.
- For the pelvis:
  - The document's embedded clip departs from the exact rest by 6.785e-4 per element at its first frame (children 0.205 mm).
  - The engine's embedded path does not depart (M2, measured on one file).
  - The engine's .kf path departs by about 6.8e-4 (M2, verifier correction 4).
- BMT reports this per node (section 13). S4, the design's Part B (section 20), would remove it.

**Layers** (graft from design 3; Shared policy, not an engine replica):
- Linear-slot nodes stay on the per-property path: translation and scale accumulate as today, and rotations slerp sequentially as for TRS nodes. A full-weight crossfade therefore never shrinks the node, whereas elementwise matrix averaging would scale its linear part by cos(theta/2).
- With total weights w_T, w_R and w_S:
  - t = w_T in (0, 1) ? lerp(t0, t_mix, w_T) : (w_T >= 1 ? t_mix : t0), and s likewise.
  - If w_R >= 1: local = `SceneTrs(t, q_mix, s).ToMatrix()`.
  - If 0 < w_R < 1: local = C(t, (1 - w_R) L + w_R Q(q_mix), s). The slot blend is elementwise in double and rounded once (the existing BlendScalar).
  - If w_R = 0: local = C(t, L, s).
- Consequences:
  - The result is continuous with the exact rest as weights approach zero; there is no 6.785e-4 jump, unlike slerp toward a decomposed base quaternion.
  - A single full-weight layer equals `EvaluateClip` bit for bit.
- Transform bases keep today's complete-affine route for every node they mark. A linear-slot layer contributes Compose(node, layer components, rotation sampled in this layer) * Post.
- Engine contrast (RE-21, read from code): normalized weights, weighted means of translation and scale, and a normalized sign-aligned weighted quaternion sum. Shared does not model it, for TRS nodes or this form.

**Between clips.**
- Shared evaluates each clip from rest; that is a Shared policy.
- The engine restores nothing (Q5a and Q5b, read from code). Rest equals load state is Q5c, inferred.

**Not modeled:**
- fabs on scale-channel writes (Q1e; owner question).
- Flag 0x200.
- Havok writers.
- x87 and VMX128 last bits. Shared composes Float32 4x4 with s folded per row, while the engine composes (R, t, s) separately.
- Path, look-at and rotation-accumulation interpolators. BMT leaves them untyped (section 13).

## 7. Validation

**Refused, with the exact messages:**
- `SceneLinearTrs` constructor and `SceneNode(name, SceneLinearTrs, ...)`: ArgumentException with the 5.1 message. This covers default values, NaN or infinite components, a non-zero M14/M24/M34/M41/M42/M43, and M44 != 1.
- A composite that overflows Float32 hits the existing check "Node transforms must be finite affine matrices." (`SceneValidation.ValidateHierarchy`). `SceneValidation.cs` is not edited: exclusivity and shape hold by construction, as they do for `SceneGranny2Frame`.
- `SceneNodeSourceValidation`: $"Node {index} mixes linear-slot components with another world-composition policy." This mirrors the Granny 2 rule.
- `SceneRigidSkinValidation`: `LocalLinearTrs is not null` joins the refusal condition. The message is unchanged: "Rigid node {index} requires an unskinned mesh and an identity matrix-only local transform."
- `SceneAnimationValidation:61` and `:92`, and `SceneCurveTrackValidation:29`, now test `!SceneComponentBase.Has(node)`. Their messages are unchanged, so a plain matrix-only node is refused exactly as today:
  - "Transform channels require explicit authored base components; matrix decomposition is not implicit."
  - "Transform bases require explicit authored base components; matrix decomposition is not implicit."
  - "Euler channels require explicit authored base components; matrix decomposition is not implicit."
- These rules apply unchanged: "A clip cannot drive both a full matrix and a transform component on one node.", "A clip cannot drive both a full matrix and a transform basis on one node.", and the repeated-target messages.

**Admitted:**
- Keyed transform channels of every validated interpolation, including GamebryoSquad, counter-warped nlerp, TBC, B-spline, LINEAR, STEP and Hermite.
- Constant channels (3,685 constant-rotation drivers in the census).
- NotDriven channels, Euler channels, transform bases, and matrix channels under the exclusivity rule.
- Any finite slot: singular, reflected, sheared or non-uniform.

`ScenePoseLayerValidation` is unchanged.

## 8. Evaluator, layer mixer and bounds

**`ScenePoseEvaluator` (M):**
- Constructor: precomputes `_replacedSlots`, one immutable set per clip of the linear-slot nodes whose slot that clip replaces (a non-NotDriven rotation track or any Euler track), or null. The cost is bounded by the track count. `HasTransformBases`, `BaseBufferBytes` and `ScenePoseWorkspace` are unchanged.
- `Reset` (line 470): `state.Components[node] = SceneComponentBase.Seed(node)`. This fixes the silent collapse: `default(SceneTrs)` has zero scale and a zero quaternion. `LocalMatrices` stays `LocalTransform`.
- `ApplyClip` (lines 487-533): every transform and Euler write recomposes with `SceneComponentBase.Compose(node, components, _replacedSlots[clip] contains node)`, and bases compose `Compose(...) * PostTransform`.
  - The last recompose of a node follows all its component writes, so the placeholder rotation never reaches a published local.
  - Matrix tracks, world composition, skins and publication are unchanged.
- The `EvaluateLayers` remarks gain one sentence on linear-slot rest.

**`ScenePoseLayerMixer` (M):**
- `PrepareLayerComponents` (line 109) seeds with `SceneComponentBase.Seed`.
- A new bit, `LayerRotationSampled = 32`, is free: bits 1, 2, 4, 8 and 16 are taken. `SampleLayerTransform` (rotation) and the basis branch of `ApplyEuler` set it.
- `CompleteLayerTransforms` composes with `SceneComponentBase.Compose(..., (LayerTargets & LayerRotationSampled) != 0)` and clears `LayerSampleReady | LayerRotationSampled`.
- `Complete` (line 361) gains a linear-slot branch with the per-property formulas of section 6, plus a `BlendLinear` helper over the nine linear elements.
- TRS behavior is bit-identical.

**Bounds.** `SceneSourcePoseBounds`, `SceneOrdinaryTrsSourceBounds`, `SceneTrsLocalMotion` and `SceneSourcePoseTaylor` keep refusing LocalTrs-null nodes with their existing named messages. They run only inside the GLB hierarchy proof and the Blender native phase, which require Granny SRT targets or non-standard composition. Those are excluded for this form (invariant 4, plus the writer limitation in 10.2). No foundation-active bounds file is edited.

**Analyses (M):**
- `SceneTransformOrientation`:
  - A non-NotDriven rotation track on a linear-slot node whose slot sign is not reliably +1 sets the node's local sign to 0, because replacement makes det(slot) +1. Euler, basis and matrix already give 0.
  - `PreservesScale` reads `LocalTrs?.Scale ?? LocalLinearTrs?.Scale`.
- `SceneBillboardSourceScaleAnalysis`: a driven rotation or any Euler track on a linear-slot node marks animated source scale, because replacement changes the singular values (1, 0.999, 0.999 become 1, 1, 1). A TRS node with a rotation stays unmarked.
- `ScenePresentationWorkspace`:
  - `signedScale` (line 686) also reads a negative `LocalLinearTrs.Scale` component, mirroring the TRS rule.
  - `changesBasis` (line 657) is already right: translation keeps the slot, and rotation, scale, Euler and basis change it.

**Renderers** (`WinUI.Direct3D12`, `PreparedScene`, capture) read the evaluator's published matrices and inherit all of this.

## 9. Dump and JSON

- `SceneNode.LocalLinearTrs` carries `[JsonIgnore(WhenWritingNull)]` and is declared after `LocalTrs`, so a linear-slot node dumps `..., "localTrs": null, "localLinearTrs": {...}, "restPoseProvenance": ...` and every other node omits the key.
- `schemaVersion` stays 1. The member is additive and omitted when null, following the `granny2Transform` and `rigidSkinBinding` precedent. Every existing dump stays byte-identical, and a test pins that.
- `ModelDumpJsonContext.cs` (M) registers `[JsonSerializable(typeof(SceneLinearTrs))]` next to the `SceneGranny2Frame` registration (line 141).
- The existing converters cover the values: Vector3 `[x,y,z]` and Matrix4x4 as 16 row-major numbers. Finite Float32 values round-trip, signed zero included.

Pelvis values, as shortest round-trip Float32 written with the existing converters' spelling:

```
"localLinearTrs": {"translation": [-1.9672584e-06, 14.63418, 11.217001],
  "rotationSlot": [0.0006785203, -0.99836797, -0.04364443, 0, 0, 0.04432298, -0.99836797, 0,
                   0.99932146, 0, 0.00067850994, 0, 0, 0, 0, 1],
  "scale": [1, 1, 1]}
```

`localTransform` holds the same nine linear numbers.

**Where the dump appears:**
- Blender packages embed the dump as `source/model-document.json`, so the member reaches packages with no package change.
- GLB has no exact-document carrier, so its rows say the exact slot remains in the source.
- Dump bytes change only for files that contain the form. In scope that is two files: slaughterfish `skeleton.nif` and FO3 `minigunshellcasing.nif`.

**Docs (M):**
- `docs/model-dump-json.md`: a paragraph on the node member.
- `docs/neutral-scenes.md` line 29: "standard transform channels require an explicitly authored `LocalTrs` base or linear-slot components (`LocalLinearTrs`) whose slot is the stored matrix", plus the replacement sentence and the export paragraph.
- `docs/scene-pose.md` (rest and mixing paragraphs).

## 10. GLB writer

### 10.1 Direct-path guard (slice S1)

`ModelGltfAnimationMetadata.RequireLegacyAdmission` (M) is the "direct-path carrier" admission. `SceneGltfBuilder.BuildCore` calls it after `SceneValidation.Validate` and before `CreateHierarchy` (canonical main lines 107, 108 and 117).

**The guard.** It throws `NotSupportedException` for any target from `SceneLinearRestFidelity.Targets`:
- Message: $"Node {node} keeps an exact linear-slot rest beside component, Euler or basis channels; a glTF node cannot hold that matrix beside TRS channels. The model GLB writer lowers it and reports the approximation."
- It covers `SceneGltfBuilder.Build` and `BuildWithGrannyAnimation`.
- The model writer's prepared document has no linear-slot node, so it is never refused.

**Why it must ship with S1.** Without the guard, the S1 validator would admit the channels while `CreateHierarchy` writes `matrix`, because SharpGLTF admits the pelvis matrix. Khronos rejects that as ANIMATION_CHANNEL_TARGET_NODE_MATRIX, and SharpGLTF does not check it.

**Why not `SceneGltfBuilder.cs`.** The foundation changed it at 04:16 today (`66b7e286`, shared GLB image payloads), so it is not claimed.

### 10.2 Stage 1 model writer (superseded; the design's slice S2)

**Superseded by owner ruling 4 (section 0):** S2 is the exact carrier of section 10.3. This section records the approximate writer the ruling replaced; nothing builds it.

**Admission (`ModelGltfAdmission`, M):**
- `targets = SceneLinearRestFidelity.Targets(source)`.
- They are unioned with `ModelGltfGrannySrtAnimation.Targets(source)` (a call only; that file is not edited) and passed as `animatedNodes` to `ModelGltfAffineLowering.Plan`. An animated slot therefore never gets the static two-TRS helper, which would keep applying during clips.
- The per-node `RequiresLowering` row loop skips targets.
- If the hierarchy proof is engaged (Granny SRT targets or non-standard composition) and targets exist, it adds the limitation "The GLB hierarchy proof does not certify linear-slot nodes."
- Rows come from `SceneLinearRestFidelity.CreateRows(Measure(source), source.Units is null ? null : coordinates.RoundedFactor)`.

**Plan (`ModelGlbPlan`, M):** carries `LinearRestTargets`.

**Lowering (`ModelGltfLowering.Nodes`, M):**
- A target becomes `new SceneNode(name, SceneLinearRestFidelity.WrittenComponents(linear), ...)`: the stored t0 and s0 bits with the polar rotation. Visible, WorldComposition and RigidSkinBinding are copied as today.
- Any other linear-slot node already takes the existing matrix branch, exact.

**Layers (`ModelGltfLayers.CopyNode`, M):** gains the fourth branch, so the form survives layer selection. Copy sites that run after `Nodes` never see the form: `ModelGltfAffineLowering.Apply`, `ModelGltfReflectedFaces.Rebind` and `ModelGltfCoordinates`.

**Clips:**
- Rotation channels replace `node.rotation` exactly as the source replaces the slot; the existing Squad, nlerp and B-spline rows apply.
- Undriven translation and scale stay at the stored bits, which are exact.
- The approximation exists only at rest, in clips that leave the node untouched, and in slot-retaining clips (none in the corpus).

**Rows** (shared with Blender, dotted codes):

| Target | Feature | Reason | Outcome | Bounds |
|---|---|---|---|---|
| Node(i) | `transform/linear-rest` | `transform.linear-rest-polar` / `transform.linear-rest-unbounded` | Approximated within 0.1 degrees, else Degraded | ("direction change of any local vector or normal where the written rotation stands in for the stored slot", "degrees", 0.1, AngleBoundDegrees) |
| Document | `transform/linear-rest-positions` | `transform.linear-rest-positions-measured` / `-exceeded` / `-unmeasured` | Approximated within 2^-11 of the rest extent, else Degraded; unmeasured carries the limitation text and no bound | ("rest position displacement / rest extent", "ratio", 1/2048, ExtentRatio) |

The row texts state:
- the singular values;
- the clips that replace the slot and are exact for the node;
- every other pose, in which each offset under the node turns by at most the angle bound and moves by at most the spectral norm times its length;
- the worst node, its displacement in source units (and in meters when units are declared), and the extent;
- that the exact slot remains in the source document.

Degraded rows are written and reported; the writer is never refused for them.

**Slaughterfish result:**
- Node row Approximated: 0.0575 degrees.
- Document row Approximated: 4.361e-4 of 96.27 units, 0.600 mm at Bip01 Tail2.
- The K1 clip drives the pelvis rotation, so every clip frame is exact for the pelvis.
- An undriven slot such as minigun Root is written as the stored glTF matrix with no new row. That is unchanged.

### 10.3 Exact carrier, slice S2 (the design's "Stage 2"; graft from design 3, topology A')

This is slice S2 since owner ruling 4 (section 0). Its files are claimed in the Shared mailbox before any edit.

**Structure.**
- Node P keeps its index, name, mesh, skin, camera, children and channels. Its static TRS is (0, q_w, s0), where q_w is the written polar rotation.
- Two parent-side helpers sit between P and its parent:
  - inner helper `multitool exact-rest/<i>/rotation` = (0, U_K, 1);
  - outer helper `multitool exact-rest/<i>` = (t0 bits, V_K^T, Sigma_K).
  - Here K = Q(q_w)^T L, computed in double and factored with `ModelGltfAffineFactorization.TryFactor`.
- Rest identity: S Q(q_w) Q(q_w)^T L T(t0) = S L T(t0).
- Helpers are appended after any static affine helpers.

**Clip-scoped STEP channels**, single-key at t = 0 and appended:
- (a) A clip that replaces the slot: inner and outer are reset to identity (or to the factors of Post when a basis exists). P gains a STEP translation of t0 when its translation is undriven.
- (b) A slot-retaining clip: a driven translation channel is retargeted unchanged onto the outer helper's translation. With a basis, the helpers hold factors of K * Post_lin, and the outer translation keys are t * Post_lin + Post_t.
- Clips that do not drive P add nothing.

**Accuracy.** The design-3 identities are 3.8e-15 / 0 / 2.7e-15 in double over 500 random slots. The judge's recheck gives Float32 helper factors at 9.2e-8 relative against a 1e-5 budget.

**Rows and carrier.**
- Node row Approximated (helper rounding).
- Static-positions row measured.
- Per-clip rows Converted.
- Carrier `multitoolExactRestTransforms`, with the synthetic helper-channel identities following the Granny SRT precedent, which lives in foundation-active `ModelGltfGrannySrtAnimation.cs`.

## 11. Blender writer

### 11.1 Stage 1 (superseded; the design's slice S3)

**Superseded by owner ruling 4 (section 0):** S3 is the exact layout of section 11.2. This section records the approximate writer the ruling replaced; nothing builds it.

There is no package version change and no `import_model.py` change.

**Manifest:**
- `BlenderPackageManifestBuilder.MapNodes` (M, line ~230) writes `trs = WrittenComponents(linear)` for targets. `localMatrix` stays the exact `LocalTransform`, and no `directMatrix` is declared.
- `BlenderPackageNodeManifest.cs` (M, XML doc only) says `trs` may be the writer's reported components for a linear-slot target.

**Importer behavior.** The importer then takes its ordinary TRS path:
- `_node_local` (line 4272) uses `trs` with an identity residual.
- The v4 direct-matrix rule (line 4381) applies only when `trs` is None.
- v13-17 `_animation_native_layout` (line 6695) requires `directMatrix` only for trs-less nodes.
- `_animation_rest_trs` accepts the unit polar quaternion.
- Undriven components get rest keys from the object values (t0, s0).
- `mt_local_matrix` keeps the exact matrix, and `source/model-document.json` keeps the exact document.

**Admission:**
- `BlendAnimationAdmission.OrdinaryReason` (M, line ~80) refuses only when `LocalTrs` and `LocalLinearTrs` are both null. The message is unchanged: "Animated native components require an authored local TRS basis."
- `BlendAdmission` (M):
  - `Plan` adds `SceneLinearRestFidelity.CreateRows(Measure(document), document.Units is null ? null : rootScale)` next to the `SceneBillboardSourceScaleFidelity` rows (line 79).
  - `AddNodeRows` skips `TransformRow` for targets. Its matrix branch would describe a direct or shear-residual layout the importer does not build.
  - Untargeted linear-slot nodes keep today's exact rows (`node-matrix`, `node-shear-parent-inverse`).

**Untouched layouts.** Native layouts apply to raw Granny sources only (`BlendNativeAdmission.HasRawSource`). Camera-facing linear-slot nodes keep the conservative held-at-rest rule (`BlendAnimationPresentationAdmission`).

**Skins.** Pose bones copy the joint object's world, which uses the polar rest; inverse binds stay exact. The skinned rest displacement equals the substituted-document skinning, so the document row covers it.

**Docs.** `docs/blender-native-animation.md` (M) gains one paragraph.

### 11.2 Exact layout, slice S3 (the design's "Stage 2"; graft from design 3 with a version bump)

This is slice S3 since owner ruling 4 (section 0); the package version bump is approved. Its files are claimed in the Shared mailbox before any edit.

**Rest.** The node is a direct-matrix object: identity basis, with `matrix_parent_inverse` = `LocalTransform`. This is bit-exact in Float32.

**Clips:**
- A clip that replaces the slot keys location (the channel or t0), rotation, scale (the channel or s0), and all 16 parent-inverse lanes to identity (or to Post).
- A slot-retaining clip keys scale and the parent inverse to the stored slot, with the translation channel retargeted onto lanes 12 to 14.
- Undriven rotation with a basis is a per-clip Degraded row (no producer exists).

**Package changes:**
- A new manifest member `exactRest` {translation, linear, scale}.
- `packageVersion` 18, following the per-feature ladder. Every applicable `(13, 14, 15, 16, 17)` tuple in `import_model.py` must be extended.
- Importer per-clip default overrides.

**Validation.** The importer change must be validated by the owner running Blender; agents never run Blender.

## 12. Other consumers

| Consumer | Change | Reason |
|---|---|---|
| `Composition/ModelCompositionBuilder.Node` (line 131) | M: fourth copy branch keeping every init member | reached by BMT scene convert and .kf composition |
| `Export/SceneSkinLaneDisplacement` PoseProxy (line ~451) | M: fourth branch | GLB signed lanes and Blender skin-lane displacement re-evaluate the original clips through it; dropping the form would fail `ValidatePose` |
| `ModelGltfLayers.CopyNode`, `ModelGltfLowering.Nodes` | M (S2) | section 10.2 |
| `ModelGltfAffineLowering.Apply`, `ModelGltfReflectedFaces.Rebind`, `ModelGltfCoordinates` | unchanged | run after lowering and never see the form |
| `ModelGltfGrannySrtAnimation`, `ModelGltfGranny2NormalCorrection`, `ModelGltfGranny2StaticLowering`, `ModelGltfHierarchy*`, `ModelGltfWritten*`, `SceneHierarchy*` | unchanged (foundation-active) | Granny or native only; a dropped form fails closed with the standard message |
| `GlbGeometryReader`, `GlbNativeNodeReader` | unchanged | a Stage-1 GLB (superseded) reads back as TRS; the row states the exact slot is not in the GLB |
| `BlendNativeAdmission`, `BlendNativeHierarchyLayout`, `BlendNativeHierarchyPhase`, `BlendGrannyHierarchyProof`, `BlendOrdinaryLocalDestinationBounds`, `BlendArmatureNativePreparation` | unchanged | raw Granny sources only |
| `SceneTrs`, `SceneTransformTrack`, `ScenePoseChannel`, `ScenePoseState`, `ScenePoseWorkspace`, `ScenePoseLayerValidation`, `ModelCompositionAnimation`, `SceneGltfAnimationBuilder`, `ModelGltfCarriers`, `BlenderPackageSourceSnapshot`, `BlendAnimationCurves`, Media.Processing, ControlGallery, neutral-scene-consumer, `tools/blender/readback.py` | unchanged | no node-form dependency, or inherit the evaluator |
| `SceneTransformBasis` | M (XML doc only) | "components" now includes linear-slot components |
| `Inspection/ModelInspectionSourcePresentation` | optional, not claimed | could show the components |

**Fail-closed property.** Every copy site not taught the form rebuilds the node matrix-only with the exact `LocalTransform`. A channel on that node then hits the unchanged validation message. Nothing is silently approximated.

## 13. BMT reader

**When the form is emitted.** Exactly where the unchanged cut-1a rule (E > 1e-5) yields `NifModelTransformKind.Matrix`, whether or not anything drives the node.
- Driving is cross-file: the actor records choose the skeleton and the .kf set. A .kf composed later must find bases already present.
- In the census that is exactly 2 nodes: the slaughterfish pelvis (driven) and FO3 minigun Root (undriven, written as an exact static matrix).
- The 580 supplement nodes get the same form with no further reader change once their keys are admitted.

**Code:**
- `NifModelTransform.Resolve` (M), matrix branch:
  ```csharp
  var linear = new SceneLinearTrs(translation, RowVectorSlot(rowMajorRotation), new Vector3(scale, scale, scale));
  return new NifModelTransformResult(NifModelTransformKind.Matrix, null, linear.ToMatrix(), error, determinant, null, linear);
  ```
  - `RowVectorSlot` copies the stored floats with no arithmetic: Matrix4x4(r0, r3, r6, 0, r1, r4, r7, 0, r2, r5, r8, 0, 0, 0, 0, 1).
  - There is no sign folding. The stored s repeats on every axis even when det < 0, because the engine keeps s and R separately (Q1e).
  - `ComposeMatrix` stays as it is (graft adjusted): it serves `NifSkinTransformView.ToMatrix`, which deliberately keeps non-finite skin transforms for a coverage refusal (`NifSkinTransformView.cs:11`, `NifModelSkinReader.cs:490`). Delegating to the validating `SceneLinearTrs` constructor would turn that refusal into an ArgumentException.
  - A parity test pins `SceneLinearTrs.ToMatrix()` against `ComposeMatrix` bit for bit over finite inputs instead (section 14). The two arithmetics are therefore one in value, and the Matrix kind's result matrix is the node's `LocalTransform` by construction.
- `NifModelTransformResult` (M): a trailing `SceneLinearTrs? Linear = null`, non-null exactly for the Matrix kind. The only two constructions are in `NifModelTransform`.
- `NifModelTransformKind` (M, doc only): Matrix is "explicit linear-slot components (stored translation, transposed stored rotation, uniform stored scale)". The name and its "Matrix" string stay, so native-state rows and `NifModelFieldComparisons` do not churn.
- `NifModelNodeReader.CreateNode` (M, line 195): Trs gives the TRS constructor; Linear gives `new SceneNode(facts.Name, linear, children, meshIndex, skinIndex:, cameraIndex:) { Role, Billboard, RestPoseProvenance }`; otherwise the matrix constructor.
  - `WithPlacements` and `WithCameras` reuse `CreateNode`.
  - Every NIF graph goes through `NifModelNodeReader.Read`: scene graphs, legacy graphs and the .kf skeleton graph at `NifModelAnimationStreamReader.cs:289`. So .kf documents carry the same bits with no change to the animation reader trio.
- Cameras:
  - A camera frame resolves through the same rule on R P (`NifModelCameraBasis`, line 87).
  - The camera reader already refuses a camera node whose rotation a clip drives (`CameraAnimatedFrameReason`). That node stays an ordinary node, and replacement then matches the engine.
- `NifModelLinearSlotDiagnostics` (A) is called from `NifModelReader` (M, one line next to `NifModelBillboardScaleSign.Report`). It emits `bmt.nif.linear-slot-clip-start` for each linear-slot node whose rotation the '(controllers)' clip (`NifModelAnimationReader.ControllersClipName`) drives.
  - It reports E and the departure max|Q(normalize(first stored rotation)) - slot|, for keys, a constant static or the first B-spline control point. The pelvis value is 6.785e-4.
  - The text cites RE-29 M2: the engine's embedded path does not depart, and a .kf does.
  - This graft reports the RE-17 residual until S4 (the design's Part B) lands.
- Decomposing interpolators: NiPathInterpolator, NiLookAtInterpolator and BSRotAccumTransfInterpolator stay untyped (coverage reasons `PathLookAt` and `RotationAccumulation`). So no channel can reach a linear slot through them (Q6d, Q6e). A future reader that types them must refuse linear-slot targets until RE settles them.
- Unchanged: `NifModelAnimationReader`, `NifModelAnimationStreamReader`, `NifModelAnimationSource`, `NifModelNativeState`, `NifModelCameraBasis`, `NifModelCameraReader`, `NifSkinTransformView`, `BethesdaModelWorkflow`, and `NifCurveEvalHarness` (which still skips non-TRS targets).
- Pin: bump `shared/Multitool.Shared` from `6183627c` to the latest canonical main that contains S1. The BMT working tree's submodule sits at `46afcbc5` as another stream's uncommitted pin, so coordinate the bump with that stream.

## 14. Tests

Every test can fail, and every control names the wrong reading it rejects. Shared fixtures are synthetic. The pelvis-shaped slot is ToRotation(k u)^T with k^2 = 0.99932, which gives E of about 1.36e-3 without retail bits; children sit at 14.7 and 52 units.

### 14.1 Shared Core.Tests (S1; namespace `Slfx77.Multitool.Core.Tests`; files under `tests/Slfx77.Multitool.Core.Tests/Models/`)

| Class (planned cases) | Asserts | Control (wrong reading rejected) |
|---|---|---|
| `SceneLinearTrsTests` (14) | element rule bits (signed zero, scale rows, translation row); ComposeWith keeps slot bits; refusals (default via SceneNode, NaN, infinity, M14, M41, M44); singular, reflected and sheared slots accepted; overflow yields infinity and validation rejects it with the existing message | the product form rewrites 4 signed zeros (rejects "compose with Matrix4x4 products"); accepting a singular slot rejects "the slot must be a rotation" |
| `SceneLinearTrsValidationTests` (10) | keyed rotation, constant rotation, Euler and basis are admitted on the form; matrix plus component conflict; non-standard composition and rigid binding are refused | the same document with the node rebuilt matrix-only (equal `LocalTransform`) throws the unchanged message, so admission follows the declaration, not the matrix value |
| `ScenePoseLinearTrsTests` (11) | rest is exact bits; translation-only keeps the slot bits; rotation-only gives `SceneTrs(t0, q, s0).ToMatrix()` bits; scale-only scales slot rows; track order is irrelevant; constant rotation; NotDriven-only and unrelated clips leave rest; basis alone and with rotation; the seed keeps t0 and s0 | a polar TRS rest differs by >= 6e-4; a quaternion-base reading differs by about 6.8e-4 on translation-only clips (the case Q4 decides); M0 * Q and Q * M0 differ by >= 1e-3; default-seeded components give zero scale (the blocker) |
| `ScenePoseLayerLinearTrsTests` (7) | one full layer equals EvaluateClip bits (rotation-driven and slot-retaining); w_R = 1e-6 is within 1e-6 * \|R - L\| of rest; w_R = 0.5 blends the slot elementwise; two full layers at +-60 degrees stay orthonormal; a translation-only layer keeps the slot; a basis layer | slerp toward a decomposed base jumps 6.785e-4; complete-affine averaging gives singular values (1, 0.5, 0.5) |
| `SceneLinearTrsAnalysisTests` (7) | reflected slot plus rotation gives orientation 0; positive slot plus rotation keeps the sign; translation-only keeps the rest sign; PreservesScale reads the base scale; billboard source scale marks rotation but not translation; presentation signedScale | a TRS node with a rotation stays unmarked (rejects "every rotation marks scale") |
| `SceneLinearTrsCopySiteTests` (3) | `ModelSceneComposer` keeps the form and validates; `SceneSkinLaneDisplacement.Measure` runs on a skinned mesh under a driven linear-slot node | a copy that drops the form fails `ValidatePose` with the standard message |
| `Export/SceneLinearRestFidelityTests` (11) | Targets; WrittenComponents is the polar factor (slot * written^T symmetric <= 1e-6, positive definite; algorithm-independent); reflected slot negates scale; singular slot gets a proper completion and a Degraded node row; closed-form bounds; positions equal an independent test-side double computation for origins, a rigid mesh and a skinned mesh; rows Approximated, Degraded, unmeasured and zero-extent | the normalized static breaks symmetry (about 7.1e-4) and increases the chain displacement; the transposed slot moves origins by tens of units; an over-budget fixture is Degraded |
| `ModelDocumentJsonWriterTests` (M, +2) | the linear node dumps `localLinearTrs` after `localTrs: null` with exact bits | a TRS-and-matrix document is byte-identical to the pinned string (rejects "always write null"); the existing line 176 test stays |

Regression classes that must stay green unchanged:
- `SceneFidelityValidationTests` ("matrix-only-base")
- `SceneCurveTrackValidationTests` (line 52)
- `SceneTransformBasisValidationTests`
- `SceneTransformBasisTests`
- `ScenePoseLayerTests`
- `ScenePoseLayerPublicationTests`
- `SceneTransformOrientationTests`
- `SceneSkinLaneDisplacementTests`
- `SceneOrdinaryTrsSourceBoundsTests` (line 185)

### 14.2 Shared Media.Tests and Media.Blender.Tests

| Class (slice, planned cases) | Asserts | Control |
|---|---|---|
| `Media.Tests.Models.ModelGltfLinearSlotDirectPathTests` (S1, 3) | `SceneGltfBuilder.Build` throws the guard message for an animated linear-slot node; an undriven one writes the exact matrix | without the guard the graph would hold a matrix plus TRS channels (rejects "admitted by validation means writable") |
| `Media.Tests.Models.ModelGltfLinearRestTests` (S2, 6) | the target is written as TRS (stored t and s bits, polar q) with no `matrix` and its rotation channel present; rows equal `SceneLinearRestFidelity.CreateRows`; the affine plan skips the target; an undriven slot is written as the exact matrix with no linear-rest row; layer copy keeps the form; an engaged hierarchy proof adds the limitation | an undriven slot that fails SharpGLTF still gets its affine helper; a target is never given a `transform/matrix` Degraded row |
| `Media.Blender.Tests.BlendLinearRestAdmissionTests` (S3, 5) | manifest `trs` is the WrittenComponents bits, `localMatrix` is the exact bits, `directMatrix` is null; shared rows present; no `transform` row for the target; OrdinaryReason admits the clip | a plain matrix-only animated node is still refused with "Animated native components require an authored local TRS basis."; an untargeted slot keeps its `node-matrix` or `node-shear-parent-inverse` row |

Regression classes:
- `ModelGltfAffineLoweringTests`
- `BlendAdmissionTests`
- `BlendAdmissionImporterParityTests`
- `BlendOrdinaryLocalDestinationBoundsTests` (line 215)
- `BlendNativeHierarchyLayoutTests` (line 58)

### 14.3 BMT

| Class | Asserts | Control |
|---|---|---|
| `Core.Modeling.Nif.NifModelTransformTests` (M, +5) | pelvis words give Kind Matrix, Trs null and Linear with slot[r,c] bits = stored[3c+r], scale bits (s,s,s), translation bits; `Linear.ToMatrix()` bits = `ComposeMatrix` bits over signed zeros, s = -1.5, s = 0, subnormal products and Float32 overflow | Bip01 Tail words (E 5.79e-6) stay TRS (threshold neighbor); s = -1.5 on a non-orthonormal R keeps -1.5 (rejects a TrsNegatedScale analog); a non-symmetric R rejects a missing transpose |
| `Core.Modeling.Nif.NifModelReaderNodeTests` (M, line 192) | the sheared static node gains `LocalLinearTrs`, bit-exact | `LocalTrs` stays null |
| `Core.Modeling.Nif.NifModelLinearSlotReaderTests` (A, 4) | a synthetic sheared node with an embedded NiTransformController (rotation keys) validates and carries the form and the clip-start diagnostic with its departure; a .kf over the same skeleton carries identical bits and no diagnostic; PathLookAt and RotationAccumulation stay untyped | the same file with an orthonormal node gives TRS and no diagnostic |
| `Core.Modeling.Nif.Cut2NifK3SkeletonComparisonTests` (M, +5) | each synthetic defect yields its own problem: polar TRS replacement (O2), matrix-only demotion, transposed slot, scale folded into the slot (s = 2: slot 2R^T with scale 1), form on an orthonormal node | the folded scale has an equal `LocalTransform`, so only the component check sees it; a composite check alone cannot |
| `RealAsset.Cut2NifK3SkeletonComparisons` (M) | `CompareLinearComponents`: presence iff E > 1e-5 from the stored words; translation, scale and slot bits; affine column; composite equals the element rule. Problem strings ": linear-slot ..." | evaluated from the expectation words, never from `NifModelTransform` |
| `RealAsset.Cut2NifK1KeyedControls` (M; runs inside the existing slaughterfish row of `Cut2NifK1CoverOracleTests`) | (a) demotion makes `ValidateStructure` throw the original message; (b) a polar TRS pelvis is reported as a TRS representation problem; (c) a transposed slot is reported; (d) rest evaluation over `Cut1bAnimationStage.Assemble` gives the stored bits; (e) at the '(controllers)' clip start the pelvis translation row equals the stored bits and the departure is pinned at 6.785e-4 +- 2e-6 (Part A policy) | (b) and (c) reject O2 and a transposed reader |
| `RealAsset.Cut1bAnimationStage` (M) | `Assemble` keeps the form (fourth branch) | without it, validation of assembled clips would fail |
| `RealAsset.Cut2NifLinearRestCensusTests` (A, Bucket B, 5) + `Cut2NifLinearRestCensusExpectations` (A) + `Samples/cut2-nif-linear-rest-census.jsonl` (A: the two in-scope census rows with sha256s and provenance hashes) | slaughterfish: exactly one form node, bit-exact; '(controllers)' drives the pelvis rotation (Keyed GamebryoSquad PcFloat32, translation and scale NotDriven); diagnostic present. Every admitted paired slaughterfish .kf read over the pinned skeleton carries `LocalLinearTrs` bit-identical to the skeleton document's (graft; pin the admitted count on first run). FO3 minigun Root carries the form with no tracks. `SceneLinearRestFidelity.Measure` on the slaughterfish gives ratio 4.3611e-4 +- 1e-8 at Bip01 Tail2 | a clip-derived base would differ across the .kf (constant rotation in swimturnright.kf); an expectation with rotation words shifted two words must fail (misaligned-read control); Bip01 Tail stays TRS; a test-side computation with the normalized static gives 5.0737e-4, above 2^-11, so the bound discriminates |

Unchanged, turning green:
- `Cut2NifK1CoverOracleTests`
- `Cut2NifK1KeyedComparisons`
- `Cut2NifK1KeyedExpectations`
- `cut2-nif-k1-keyed-expectations.jsonl` (sha256 `9a53b288...`)

## 15. Shared file claim

Paths are relative to the worktree. A = add, M = modify.

The check: none of these paths changed between `6d0fa80f` and canonical `8d35fbcd`. None is in the canonical checkout's uncommitted set:
- `INTER-SESSION.md`, `WORKING-STATE.md`, `docs/bethesda-session-handoff.md`
- two granny2 JSON receipts
- the WinUI license and lock files

Deliberately not claimed:
- `SceneGltfBuilder.cs` (foundation, `66b7e286`, 04:16 today)
- `SceneTransformTrack.cs` (`d31cde86` today)
- `SceneValidation.cs`, `ScenePoseChannel.cs`, `ScenePoseWorkspace.cs`, `ScenePoseLayerValidation.cs`
- `import_model.py`, `BlenderPackageManifest.cs`, `BlendReasonCodes.cs`
- `ModelGltfAffineLowering.cs`, `ModelGltfReflectedFaces.cs`
- `ModelGltfGrannySrtAnimation.cs` (only `Targets` is called)
- `ModelGltfHierarchy*`, `ModelGltfWritten*`, `ModelGltfGranny2*`
- `SceneHierarchy*`, `SceneSourcePoseTaylor.cs`, `SceneTrsLocalMotion.cs`, `SceneOrdinaryTrsSourceBounds.cs`

**S1: Core plus the direct-path guard**
- A `src/Slfx77.Multitool.Core/Models/SceneLinearTrs.cs`
- A `src/Slfx77.Multitool.Core/Models/SceneComponentBase.cs`
- M `src/Slfx77.Multitool.Core/Models/SceneNode.cs`
- M `src/Slfx77.Multitool.Core/Models/SceneAnimationValidation.cs`
- M `src/Slfx77.Multitool.Core/Models/SceneCurveTrackValidation.cs`
- M `src/Slfx77.Multitool.Core/Models/SceneNodeSourceValidation.cs`
- M `src/Slfx77.Multitool.Core/Models/SceneRigidSkinValidation.cs`
- M `src/Slfx77.Multitool.Core/Models/SceneTransformBasis.cs` (XML doc only)
- M `src/Slfx77.Multitool.Core/Models/ScenePoseEvaluator.cs`
- M `src/Slfx77.Multitool.Core/Models/ScenePoseLayerMixer.cs`
- M `src/Slfx77.Multitool.Core/Models/SceneTransformOrientation.cs`
- M `src/Slfx77.Multitool.Core/Models/SceneBillboardSourceScaleAnalysis.cs`
- M `src/Slfx77.Multitool.Core/Models/ScenePresentationWorkspace.cs`
- M `src/Slfx77.Multitool.Core/Models/Composition/ModelCompositionBuilder.cs`
- M `src/Slfx77.Multitool.Core/Models/Export/SceneSkinLaneDisplacement.cs`
- M `src/Slfx77.Multitool.Core/Models/Inspection/Dump/ModelDumpJsonContext.cs`
- A `src/Slfx77.Multitool.Core/Models/Export/SceneLinearRestFidelity.cs`
- A `src/Slfx77.Multitool.Core/Models/Export/SceneLinearRestMeasurement.cs`
- A `src/Slfx77.Multitool.Core/Models/Export/SceneLinearRestNode.cs`
- A `src/Slfx77.Multitool.Core/Models/Export/SceneLinearSlotPolar.cs`
- A `src/Slfx77.Multitool.Core/Models/Export/SceneLinearRestPositions.cs`
- M `src/Slfx77.Multitool.Media/Models/ModelGltfAnimationMetadata.cs`
- M `docs/model-dump-json.md`, M `docs/neutral-scenes.md`, M `docs/scene-pose.md`
- A tests: `tests/Slfx77.Multitool.Core.Tests/Models/{SceneLinearTrsTests, SceneLinearTrsValidationTests, ScenePoseLinearTrsTests, ScenePoseLayerLinearTrsTests, SceneLinearTrsAnalysisTests, SceneLinearTrsCopySiteTests}.cs`, `tests/Slfx77.Multitool.Core.Tests/Models/Export/SceneLinearRestFidelityTests.cs`, `tests/Slfx77.Multitool.Media.Tests/Models/ModelGltfLinearSlotDirectPathTests.cs`
- M test: `tests/Slfx77.Multitool.Core.Tests/ModelDocumentJsonWriterTests.cs`

**S2: GLB Stage 1 (superseded by the exact carrier, section 0; S2 claims its own files)**
- M `src/Slfx77.Multitool.Media/Models/ModelGltfAdmission.cs`
- M `src/Slfx77.Multitool.Media/Models/ModelGlbPlan.cs`
- M `src/Slfx77.Multitool.Media/Models/ModelGltfLowering.cs`
- M `src/Slfx77.Multitool.Media/Models/ModelGltfLayers.cs`
- A `tests/Slfx77.Multitool.Media.Tests/Models/ModelGltfLinearRestTests.cs`

**S3: Blender Stage 1 (superseded by the exact layout, section 0; S3 claims its own files)**
- M `src/Slfx77.Multitool.Media.Blender/Package/BlenderPackageManifestBuilder.cs`
- M `src/Slfx77.Multitool.Media.Blender/Package/BlenderPackageNodeManifest.cs` (XML doc only)
- M `src/Slfx77.Multitool.Media.Blender/BlendAdmission.cs`
- M `src/Slfx77.Multitool.Media.Blender/BlendAnimationAdmission.cs`
- M `docs/blender-native-animation.md`
- A `tests/Slfx77.Multitool.Media.Blender.Tests/BlendLinearRestAdmissionTests.cs`

Recent commits on claimed files are Bethesda's own or older foundation work. Rebase and re-diff each file before editing:
- `ScenePoseEvaluator` `79d8199a` (10-05)
- `ScenePresentationWorkspace` `3c9d8c74` (10-05)
- `ModelGltfLayers` `7fc6ca3d` (10-05)
- `BlenderPackageManifestBuilder` `d8a48348` (10-05)
- `BlendAdmission` `acf279c7` (10-05)
- `ModelGltfAdmission` and `ModelGltfLowering` `8ca8c5e2` (10-04)
- `ModelGltfAnimationMetadata` `d3ea9ec8` (10-01)

## 16. BMT files

**B1** (needs S1 on canonical main):
- M `src/BethesdaMultitool/Core/Modeling/Nif/NifModelTransform.cs`
- M `.../NifModelTransformResult.cs`
- M `.../NifModelTransformKind.cs` (doc)
- M `.../NifModelNodeReader.cs`
- A `.../NifModelLinearSlotDiagnostics.cs`
- M `.../NifModelReader.cs` (one call)
- M `shared/Multitool.Shared` (gitlink to the latest canonical main containing S1)
- M `docs/formats/nif-animation-engine-behavior-20260925.md` (the RE-29 section from the investigator and verifier receipts)
- A `docs/design/exact-rest-channel-bases-20261006.md` (this document)
- Tests: M `tests/BethesdaMultitool.Tests/Core/Modeling/Nif/NifModelTransformTests.cs`, M `NifModelReaderNodeTests.cs`, A `NifModelLinearSlotReaderTests.cs`, M `Cut2NifK3SkeletonComparisonTests.cs`; M `RealAsset/Cut2NifK3SkeletonComparisons.cs`, M `RealAsset/Cut2NifK1KeyedControls.cs`, M `RealAsset/Cut1bAnimationStage.cs`, A `RealAsset/Cut2NifLinearRestCensusTests.cs`, A `RealAsset/Cut2NifLinearRestCensusExpectations.cs`, A `Samples/cut2-nif-linear-rest-census.jsonl`
- Optional: M `docs/design/cut1a-nif-reader-plan-20260924.md` (a TRS-rule note)

**B2** (after S2 and S3 are merged): M `shared/Multitool.Shared` (latest main) and M `RealAsset/Cut2NifLinearRestCensusTests.cs`, adding writer assertions:
- the minigun's static GLB matrix is exact, with no linear-rest row;
- the slaughterfish GLB and Blender carriers reproduce the exact rest as in 10.3 and 11.2 (the rows of 10.2 and 11.1 are superseded).

**Unchanged:**
- The animation reader trio, `NifModelNativeState`, the camera files, `NifSkinTransformView`, `BethesdaModelWorkflow`, `NifCurveEvalHarness`.
- The K1 tests and their expectation file, which turn green.

## 17. Slicing

1. **S1 (Shared):** the form, validation, evaluator seed and composition, mixer, analyses, the two Core copy sites, dump registration, the shared writer measurement, the direct-path GLB guard, docs and tests.
   - It builds and tests alone.
   - Writers fail closed with existing messages. The GLB model writer drops the form at `Nodes` and the final `SceneValidation.Validate` throws the standard message. Blender refuses with "Animated native components require an authored local TRS basis.".
   - The validator change, the Reset seed and the GLB guard land in this one slice, never apart.
2. **B1 (BMT):** after S1 is merged, pin the latest canonical main and land the reader, diagnostics and tests. The K1 slaughterfish row turns green; K1 runs no writers.
3. **S2 (Shared exact GLB carrier)** and **S3 (Shared exact Blender carrier):** independent; either order. Each builds and tests alone. (The design wrote "Stage 1" here; superseded, section 0.)
4. **B2 (BMT):** pin the latest main and add the writer assertions.
5. **S4 (the design's Part B):** raw-amplitude rotation samples, a separate claim after S1 (approved by owner ruling 4). The design's "Stage 2" is now S2 and S3.

## 18. Risks

See the `risks` list returned with this design. In brief:
- Stage 1 approximations at rest (superseded by the exact carriers; kept for any writer that still approximates). The slaughterfish passes 2^-11 by 10.7 percent on the design's arithmetic and by 10.68 percent on Shared's Float32 path (section 0); under an absolute 0.5 mm budget its document row would be Degraded.
- The clip-start step: 6.785e-4 per element, 0.205 mm.
- The Q4 branch is unexercised by the corpus.
- Copy-site drift.
- Interim fail-closed states between slices.
- Supplement growth, where Degraded node rows are estimated above E of about 2.4e-3.
- Mixer policy versus RE-21.
- Unmodeled engine paths.
- Dump byte changes for two files.
- Foundation churn: canonical main moved 25 commits during this round.
- Blender importer behavior is not run for this case.

## 19. Blockers resolved

| Blocker | Resolution |
|---|---|
| Design 2's reader-computed polar base in the document (reopens O2) | The document keeps the exact stored slot (`SceneLinearTrs`). Polar factors exist only in the writer-side measurement and in written output, and are reported. |
| Design 2's semantics contradict Q4 (rotation-undriven clips filled from a base quaternion) | Replacement semantics: a slot-retaining clip composes C(t, L, s) with the stored slot (section 6). There are no reader refusals for translation-only or scale-only clips. |
| Design 2 refuses exports with drawn or skinned dependents | `SceneLinearRestPositions` measures origins, rigid and skinned drawn positions. Writers write and report Degraded rows instead of refusing. |
| Validation would land without the Reset seed (silent collapse) | S1 carries the validator change, `SceneComponentBase.Seed` in `Reset` and `PrepareLayerComponents`, and the mixer branch together. `ScenePoseLinearTrsTests` pins t0 and s0 against the zero-scale reading. |
| glTF matrix beside TRS channels | The guard ships in S1 (`ModelGltfAnimationMetadata.RequireLegacyAdmission`, which every `SceneGltfBuilder` build calls before `CreateHierarchy`). `SceneGltfBuilder.cs` itself is foundation-active and is not claimed. |
| Unlabeled "Gamebryo normalizes sequence weights" | Replaced by the RE-21 statement labeled read from code (FNV PC 0x00A37260, 0x00A40C10). Shared mixing is labeled Shared policy. |
| Judge graft "ComposeMatrix delegates" | Adjusted with a reason (section 13): delegation would change the non-finite NiSkinData refusal path. Bit parity is pinned by a test instead, so the two paths have one arithmetic in value. |

## 20. Open questions

**Owner:**
1. Stage 1 position budget: keep the scale-relative 2^-11 of the rest extent (slaughterfish Approximated at 4.36e-4, 0.600 mm), or use the absolute 0.5 mm (slaughterfish Degraded, still written)? **Answered: 2^-11 for any approximated row (owner ruling 4).**
2. Fund the Stage 2 exact carriers now, or after Stage 1 lands? These are GLB topology A' and Blender exact layout at package version 18, with an owner-run Blender hop. **Answered: exact carriers, as slices S2 and S3; Stage 1 is not built (owner ruling 4).**
3. Part B: add a raw-amplitude rotation flag on `SceneTransformTrack` so that embedded non-manager clips reproduce ToRotation(FastNormalize(...))? The slaughterfish clip would then start at its rest within 2.7e-7. It changes every embedded clip's pose and touches a file the foundation changed today. **Answered: yes, as slice S4 after the Core form (owner ruling 4).**
4. Naming: `SceneLinearTrs` and `LocalLinearTrs`, or a "channel base" name? **Integrated under these names (section 0).**
5. Emit the form for undriven matrix nodes too (FO3 minigun Root), as proposed? It changes that file's dump but not its export. **B1 does (section 0).**
6. Should Shared model fabs on scale-channel writes (Q1e)? Measure negative retail scale keys first.
7. Keep the cut-1a 1e-5 TRS tolerance, as proposed? **B1 keeps it.**
8. Confirm the RE-26 numbering. **Overtaken: RE-26 was assigned to FALL.EXE, so the item is RE-29 (section 0).**
9. Confirm the per-property mixing policy with the stored slot as rotation rest, rather than refusing partial weights on this form. **Answered: per property (owner ruling 4).**

**Foundation:**
1. Agree the section 15 claim and no concurrent edits until merge. Note that the guard sits in `ModelGltfAnimationMetadata`, not in `SceneGltfBuilder.cs`. **Resolved by the S1 integration (`b5ac32c6`).**
2. Agree the public API: `SceneLinearTrs`, `SceneNode.LocalLinearTrs` and its constructor, and `SceneLinearRestFidelity` with its two records. **Integrated (section 0).**
3. Agree that refusal messages stay unchanged for plain matrix-only nodes. **Integrated unchanged.**
4. Merge S1 promptly, so BMT can pin the latest main. **Merged as `b5ac32c6`.**
5. For the exact GLB carrier (S2, the design's Stage 2): should helper STEP reset channels reuse the `ModelGltfGrannySrtAnimation` identity pattern through a shared helper the foundation owns?
6. Allocate package version 18 and the 34 importer version tuples for the exact Blender layout (S3, the design's Stage 2 Blender).
7. Timing for S4 (the design's Part B) relative to the key-time sharing in `SceneTransformTrack` (`d31cde86`).

## 21. Receipts

- Census: `TestOutput/exact-rest-census-20261006/` (`summary.json`, `hits.json`, `all-hits.json`, `supplementary-summary.json`, `crosscheck-summary.json`, `gate.log`).
- RE: `TestOutput/exact-rest-re-20261006/` and `TestOutput/exact-rest-re-verify-20261006/`.
- Surface survey: `TestOutput/exact-rest-surface-20261006/`.
- Designs: `TestOutput/exact-rest-design-engine-components-20261006/`, `exact-rest-design-minimal-contract-20261006/`, `exact-rest-design-writer-exactness-20261006/`.
- Judge: `TestOutput/exact-rest-design-judge-20261006/`.
- This design's recheck: `TestOutput/exact-rest-final-design-20261006/` (`verify_pelvis_rest.py`, `verify_pelvis_rest.json`, `receipts.txt`; peak 33.3 MiB; memory gate recorded per run).
