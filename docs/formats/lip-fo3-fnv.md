# Fallout 3 / New Vegas and original Skyrim LIP inspection

`lip inspect voice.lip --json --samples` decodes the verified revision-one,
compressed, little-endian profiles: Fallout 3/New Vegas flags `0x01` and original
Skyrim flags `0x0D` with sixteen stored phonemes. Without `--samples`, JSON
contains metadata and track identities; without either output option, the
command prints a short text report. `--samples` also implies JSON output.
Malformed or unsupported inputs return a nonzero exit code and a diagnostic on
stderr. The inspector never writes a game file.

In the Windows dialogue audio pane, select an original voice source and choose
**Inspect LIP**. The dialog reports missing or ambiguous companions explicitly.
For a unique readable companion it shows source provenance, metadata and a
frame selector with the thirty-three stored weights. Reads retain the Explore
snapshot and compare the returned path, source and size with the catalog;
replacing the source closes the dialog. Only one frame's UI rows are created,
so long files do not produce a control for every sample.

Inspection produces a source-weight timeline. It retains signed values and
values above one, and gives each row a time relative to the first sample at
30 Hz. The inspector does not apply an actor's facial morphs, engine
interpolation, head modifier settings or audio synchronization. Decoding the
original Skyrim profile does not establish its actor/morph binding or Special
Edition compatibility. FO4, big-endian, uncompressed and legacy headerless
variants are not claimed by this decoder.

## Verified layout

The 12-byte file header contains little-endian uint32 revision, declared size,
and flags. The accepted revision is `1`; supported flags are `0x01` and `0x0D`.
Both profiles use the same compressed byte grammar. The
remaining bytes form a byte stream: a nonzero byte is literal; a zero byte is
followed by a little-endian uint16 count of zero bytes. Runs may end inside a
float. In particular, `00 11 00` means **seventeen zero bytes**, not a float
marker or a curve tag. Compression starts at byte 12, including the frame
count and starting-frame fields.

The expanded body begins with a uint32 frame count and an int32 starting frame.
For flags `0x0D`, a uint32 stored phoneme count follows at body offset 8; this
decoder accepts exactly sixteen. That count is header data, not the first
weight. Original Skyrim frame counts must be between one and one million,
subject also to the 64 MiB expanded-size limit. Each row contains sixteen
phoneme float32 values and seventeen modifier float32 values, all little endian.
The 19,405 inspected FO3/FNV files use the first shape; the pinned original
Skyrim witness below uses the second:

```text
FO3/FNV expanded body bytes          =  8 + frameCount * 33 * 4
Original Skyrim expanded body bytes  = 12 + frameCount * 33 * 4
Declared size, either profile        = expanded body bytes + 16
```

The declared size is not the compressed file length or a time quantity. Its
sixteen-byte bias is retained as an observed profile constraint, not given an
invented semantic name. The reader validates both equalities, consumes exactly
one complete input, rejects non-finite weights and bounds encoded/expanded
allocation at 5 MiB / 64 MiB. Unknown profiles fail explicitly. Signature
scanning remains disabled because there is no unique file magic.

| Indices | Group | Names in source order |
| --- | --- | --- |
| 0–15 | Phoneme | Aah, BigAah, BMP, ChJSh, DST, Eee, Eh, FV, I, K, N, Oh, OohQ, R, Th, W |
| 16–32 | Modifier | BlinkLeft, BlinkRight, BrowDownLeft, BrowDownRight, BrowInLeft, BrowInRight, BrowUpLeft, BrowUpRight, LookDown, LookLeft, LookRight, LookUp, SquintLeft, SquintRight, HeadPitch, HeadRoll, HeadYaw |

## Evidence and limits

The primary public header reference is
[Nukem9 FaceFXWrapper, revision 85a0f2a](https://github.com/Nukem9/FaceFXWrapper/blob/85a0f2ac041f55653afbd7c70614f62c1b2bc1a4/FFXW32/LipSynchAnim.h).
Its wrapper source is MIT-labelled, while its bundled Creation Kit resources
have separate Bethesda terms. Neither source code nor bundled engine resources
were imported. The header facts were independently confirmed in the private
New Vegas PDB. The
[OpenFaceFX experimental writer, revision 7333dc2](https://github.com/OpenFaceFX/OpenFaceFX/blob/7333dc2ffa844e8b3efdecdcfdc813162aea673a/src/openfacefx/export_lip.py)
was investigated under its
[MIT license](https://github.com/OpenFaceFX/OpenFaceFX/blob/7333dc2ffa844e8b3efdecdcfdc813162aea673a/LICENSE).
Its float-token and provisional slot hypotheses were not adopted: the byte
codec above handles non-word-sized runs present in the Fallout corpus.

The matching private July 2010 New Vegas PDB names `LipSynchAnim.iNumFrames`,
`iStartingFrame`, `ppPhonemes`, and `ppModifiers` in type `0x1f8ac` / field list
`0x1f8ab`. Its phoneme and modifier enums (`0xbb9e` and `0xbba0`) supply the
indexed names. The matching executable's `Scatter` routine (section 4,
offset `0x11e1f0`, length `0x1f0`) loads the first sixteen floats into the
phoneme row and the next seventeen into the modifier row. This establishes
ordering independently of similarities between curves. It also applies
settings to the final three head modifiers; the inspector preserves their
original stored values.

`ApplyToNode` (section 4, offset `0x11dff8`, length `0x1a4`) submits both rows
through `AddPhonemeKeyframe` / `AddModifiersKeyframe` using the float32 constant
`0x3d088889` (1/30 second) at virtual address `0x82016180`. A negative starting
frame is separately used to derive a reset delay, capped at 0.2 seconds in
that routine. The raw signed starting frame is therefore preserved, and
reported relative sample times deliberately do not assert an audio origin.
One example has 124 rows while its OGG lasts 2.618958 seconds; deriving the
frame rate from audio duration would be wrong. Actor playback and retargeting
have separate application contracts; raw inspection does not establish them.

Private research input hashes (SHA-256; assets and disassembly are not tracked):

| Input | SHA-256 |
| --- | --- |
| July 2010 `Fallout.pdb`, 124808192 bytes | `c2893c7b5377d76d7d5c7fe6b05d9b1cbe1084b63b9d3b695db92473a55c1d6b` |
| Matching unpacked `Fallout.exe`, 18388480 bytes | `f3579c4fd04f7e6432d0154fcc5bebac6854a8c3445977ba7c2e0ccd046faf52` |
| FNV `radionewvegas_rnvnewsintro_0014dfb7_1.lip`, 4412 bytes | `96812756df0ae03c6cbdbbbd094ed97c7792011865b6ca95ee817e79f4ab5586` |
| FO3 `audioholot_ffraidercamp07h_00029f5f_1.lip` | `f3932429e7cf7839dde522edcdda48167850abf92ac1c95aed00c5e823aad322` |

An independent Python byte decoder validated 181 FNV MrNewVegas companions
and 19,224 FO3 MenuVoices companions. Every file used revision/flags `1/1`,
expanded to the exact shape above, and contained finite values. Combined
sample range was -0.07256102 to 1.2409476; frame count reached 817 and signed
starting frame ranged from -37 to 23. This verifies codec and stored layout
coverage, not every game release, actor morph application or in-game playback.
Local evidence is in shared `TestOutput/lip-research/`; proprietary fixtures
are not part of the test suite or packages.

The exact names and engine timebase are verified against New Vegas symbols and
code. Applying those identities to FO3 is an inference from its matching stored
layout; this pass did not independently inspect a FO3 engine symbol set.

The shared repository's dependency-free `tools/validation/lip/inspect_corpus.py` reproduces the
FO3/FNV independent byte decoder from explicit `--root`, `--directory` and `--output`
arguments. It skips linked directories and files and reports rejected inputs
as failures. Its generated manifest includes every input hash. Set
`BMT_LIP_CORPUS_ROOT` and semicolon-separated `BMT_LIP_CORPUS_MANIFESTS` to run
`LipCorpusTests.MatchesIndependentManifest` against those exact files; absent
explicit inputs are reported as a skip, never a successful corpus check.

## New Vegas head-target consumer boundary

The matching August 22, 2010 Xbox 360 MemDebug image and PDB establish the
head target separately from the July codec evidence above. The PE CodeView and
PDB identity agree: GUID `97dea974-924d-46fa-84f0-8907fb7a1384`, age `1`.
The image is PowerPC (`0x01F2`); PDB section 4 maps to `.text` at `0x82250000`.

`Actor::CreateRagdollInstance` (`0x826CC148`, length `0x828`) calls
`BGSBodyPartData::BuildIKPartList` at `0x826CC3EC`. That helper
(`0x82423290-0x824232F0`) includes body parts with HasIKData flag bit 1.
The actor loop tests headtracking flag bit 5 at `0x826CC4CC-0x826CC4D8`, then
passes that part's `+0x14` string to `InitLookIK` at `0x826CC510`. The exact
PDB `BGSBodyPart` field list (`0x187C7`) names this field `IKStartNodeName`;
`BGSBodyPart::Load` recognizes literal `BPNI` and assigns the same field at
`0x82422334-0x8242237C`. Thus the target is the selected authored BPTD/BPNI
node, not a fixed head label or a guess from the mesh name.

`InitLookIK` (`0x82B23770`) calls `InitBoneParams` (`0x82B1E338`) with role 1.
The latter resolves the supplied name through `hkaSkeletonUtils::findBoneWithName`
(`0x82B92AA0`) and stores its index at controller `+0x104 + 0x50*role`, hence
`+0x154` for the head. `Actor::UpdateRagdollAnimState`
(`0x826C47A0`, length `0x600`) invokes animation virtual slot `+0x9C` at
`0x826C4CA4`; its table entry at `0x82065A48` points to the symbol-proved
`GetModifierValuesAsRotation` (`0x8247C4D0`). It copies returned WXYZ into
controller XYZW at `+0xD0..+0xDC`. `DoLookAtIK` (`0x82B20418`) obtains the
current head through `hkaPose::accessBoneModelSpace` (`0x82B900A0`) using
that `+0x154` index and consumes the stored offset quaternion.

In this same image, `Scatter` (`0x8231DF60`, length `0x200`) multiplies each
stored head row before queue ingestion by `fDialogueHeadPitchExaggeration:Audio`,
`fDialogueHeadRollExaggeration:Audio` and `fDialogueHeadYawExaggeration:Audio`.
Their setting objects are at `0x83227A28`, `0x83227A34` and `0x83227A40`;
each initialized Float32 value is `2.0`. The exact PDB symbols type them as
`SettingT<INISettingCollection>`, not plugin GMST. Original INI capture and an
explicitly labelled engine-default profile are different provenance; the
ordered `fSpeechDelay` GMST inventory cannot silently substitute for either.

`GetModifierValuesAsRotation` (`0x8247C4D0`, length `0x174`) replaces positive
`FLT_MAX` with zero, clamps each current head modifier to `[-pi/2,+pi/2]`,
and calls `NiQuaternion::FromEulerAnglesXYZ` (`0x82E47190`, length `0x1B4`)
with arguments `(Yaw, Roll, Pitch)`. That exact implementation uses half-angles
`a=-Yaw/2`, `b=Roll/2`, `c=-Pitch/2` and writes WXYZ as follows (`ca=cos(a)`,
`sa=sin(a)`, and likewise for b/c):

```text
w = ca*cb*cc + sa*sb*sc
x = sa*cb*cc - ca*sb*sc
y = ca*sb*cc + sa*cb*sc
z = ca*cb*sc - sa*sb*cc
```

The minus signs and axis order must not be replaced with a generic
`CreateFromYawPitchRoll` call. Source-range SHA-256 values are
`ebcce5b5ff91526a580a6b676e580472eb9ed4ebde6cf8c40a00112051251870`
for Scatter,
`e60ec5b0f5f7af0f98a4bf5c5505c2ee55e301525fa743e7ecd657646a0b12e8`
for the modifier consumer and
`e24a36982f223f41aa29fb707304c5c5fed6fca6295520b670e525ddd8701196`
for the Euler conversion. These are matched Xenon facts; the PC counterpart
has not been proved, so generic New Vegas game identification alone cannot
authorize this native profile.

The 88-byte composition block `0x82B204B8-0x82B20510` loads speech offset
`S = controller[+0xD0]` and the current head model-space quaternion `P`.
Its four `vpermwi128` instructions have immediates `0x63`, `0x87`, `0x87`,
`0x63`, selecting YZXW/ZXYW lanes. At `0x82B20508`, `vrlimi128` has mask
`1`, rotation `0`: it replaces only W. Expanding the actual instructions gives
Hamilton product `P * S`, expressed in XYZW lanes as:

```text
result.xyz = P.w*S.xyz + S.w*P.xyz + cross(P.xyz, S.xyz)
result.w   = P.w*S.w - dot(P.xyz, S.xyz)
```

The ordinary vector multiply-add at `0x82B20500` forms the first vector sum;
the destination-reusing `vmaddfp128` at `0x82B20504` adds `P*S.w`. The final
store at `0x82B2050C` replaces only that head pose's quaternion. Translation
and scale lanes are not written by this block. The following
`0x82B20510-0x82B207FC` code walks the pose's parent-index/flag arrays,
updates dependent pose entries and clears cached pose-state flags; this is
not an instruction to rotate an isolated rendered head mesh while leaving
its skeleton descendants unchanged. The base `P` is obtained after any
preceding `BoneTrack` call in this routine, not from a constant rest rotation.

The missing local Ghidra operands were resolved using primary Xenia source,
revision `95a5c3ee250f80c3b9d139658649d9ffb6db3eec`:
[`VX128_P` / `VX128_4` bit fields](https://github.com/xenia-project/xenia/blob/95a5c3ee250f80c3b9d139658649d9ffb6db3eec/src/xenia/cpu/ppc/ppc_instr.h)
and [instruction semantics](https://github.com/xenia-project/xenia/blob/95a5c3ee250f80c3b9d139658649d9ffb6db3eec/src/xenia/cpu/ppc/ppc_emit_altivec.cc).
The exact fetched source SHA-256 values are
`3e55256543874c53745a130a29cc551252cc51326738d1e275d1abc64d6312bf` and
`da7584e000f2965a49c8ccbc2e6989da7afc54dca2979fedf327415305dde943`,
respectively. No decoder source or proprietary payload was imported.

This establishes the matched FNV target and model-space quaternion product,
not bit-exact VMX rounding, live viewer integration, gesture binding, FO3
consumer equivalence or TESV node-composition transfer. A native adapter must
resolve the authored source-qualified bone and compose over the current
animation pose, propagate descendants, and preserve retirement and reset
semantics before enabling head channels.

| Private input or byte range | SHA-256 |
| --- | --- |
| August 22 MemDebug `Fallout_Release_MemDebug.exe`, 20815360 bytes | `ff2188b9dc168d49a765d01cb8ed0376ac06b5cce0846b6c521cf8923cdd2312` |
| Matching `Fallout_Release_MemDebug.pdb`, 104729600 bytes | `d7564dc593ef7fa442ee3aca9212f913df4901cbe69691c130a9008538db2721` |
| `Actor::UpdateRagdollAnimState`, VA `0x826C47A0`, `0x600` bytes | `9357c36ec830d9b0785582b529b5441ff4daba0c20912dd9733384f147c96fca` |
| Composition block, VA `0x82B204B8`, `0x58` bytes, file offset `0xB154B8` | `d655fd566770e2903a59e09ab00660a893c5d42cd6fe1e6802209674833e7a41` |

## Original Skyrim evidence and scope

The matching original Skyrim `TESV.exe` and map identify `LoadFromStream`
at `0x004BB7C0`, `Scatter` at `0x004BBB20`, `Decompress` at `0x004BBE70` and
`ApplyToNode` at `0x004BBF60`. The loader and scatter path establish the
conditional stored phoneme count and seventeen modifiers for flags `0x0D`.
These are independent reads of that original image, not an inference from New
Vegas, a Special Edition profile or a head-bone transform.

`GetStartingDelay` (`0x004BC120`) rounds the negative integer start divided by
30 at the final float32 store: `q = float32(max(-s, 0) / 30)`. It does not
multiply by an already rounded float32 `1/30`; for `s = -3`, the original lead
has bits `0x3DCCCCCD`, while the legacy preview policy produces `0x3DCCCCCE`.
For the admitted finite, nonnegative, source-resolved `fSpeechDelay` value `d`,
`SpeakSoundFunction` (`0x007BA5B4`) keeps the sum until the millisecond product
is stored: `A = trunc(float32((float64(q) + float64(d)) * 1000)) / 1000` seconds.
The queue time relative to the first decoded audio sample is `position + A`;
this does not measure device latency or substitute a default for `d`.

`ApplyToNode` clears the old queues and elapsed time. A positive initial
neutral transition `r = min(q, float32(0.2))` retains current weights while
moving toward neutral; otherwise current values are cleared. Each source row
then receives a float32 `1/30`-second duration, and both traced voice callers
request a float32 `0.2`-second neutral tail. `UpdateKeyframes` (`0x0063BBC0`)
stores elapsed updates as float32, consumes a head only when elapsed time is
strictly greater than its duration, and repeatedly blends from the current
weights toward the remaining target. Exact equality retains that head at full
weight; it does not advance to the next target.

[`LipSpeechSchedule.CreateOriginalSkyrim`](../../src/BethesdaMultitool/Core/Media/Audio/Lip/LipSpeechSchedule.cs)
uses this explicit policy with the existing cursor. The default creation policy
retains the FO3/FNV preview behavior. Replay starts from neutral at a declared
cadence; cross-utterance state, bit-identical x87/frame timing, native audio
acceptance, live actor admission and head-transform binding remain separate.

| Original Skyrim input | SHA-256 |
| --- | --- |
| `TESV.exe`, 20807680 bytes | `311e71737b597ddc02a8d26d83bb5b0b2896c9041a69f580e1b4de875c4bb8bd` |
| Matching map | `fed7f0b964ea752fe677f4c413c37c97b5cad21541755c69c701a66423b288b2` |
| Original FUZ voice witness | `704cdd1ce8c86e621d41772ba2cfda3019c620ec55177df52046c42360e471ba` |
| Its embedded LIP, 5140 bytes | `49420e013ca9c56a43b0880892cc1e05ccd3b5e8a9f4ccabec73f36740a368fa` |

The witness is
`sound\voice\skyrim.esm\malecommoneraccented\dgintimidatequest__0003ff66_1.fuz`
in the original `Skyrim - Voices.bsa`. Independent byte expansion found revision
`1`, flags `0x0D`, declared size `17980`, 136 rows, starting frame `-4` and stored
phoneme count `16`. Its expanded extent is exactly `17964 = 12 + 136 * 132`, so
the declared-size-minus-sixteen relationship holds for this witness too.
The existing opt-in
[`OriginalSkyrimLipMatchesIndependentGridWitness` test](../../tests/BethesdaMultitool.Tests/Core/Media/Audio/Fuz/FuzReaderRetailTests.cs)
pins these values and source hashes. It does not establish a complete Skyrim
corpus census, native codec playback or actor binding. Synthetic decoder tests
cover the literal count boundary, signed weights, malformed counts and extents,
truncation, trailing bytes, cancellation and inspection flags without retail
inputs. Those fixture contracts do not replace platform or actor acceptance.

### Original Skyrim actor admission

Original TESV's `PrepareHeadPart` calls `BGSHeadPart::GetFormEditorID`
(`0x005C9820`, stored EDID string at `+0x94`) before looking up the existing
baked child at `0x005ED60A`. The adapter uses the literal ASCII HDPT EDID,
physical selected record owner, authored role-1 expression TRI, exact reachable
shape-to-data block and complete oriented topology. Several authored carriers
may share a generic kind; their poses and destinations retain separate immutable
part identities. RACE defaults with no matching baked child stay inactive.
No base FaceGen shape is applied a second time.

The dialogue path conditionally admits the same prepared FUZ's embedded timeline
only for the selected INFO/response and explicitly selected NPC's authored VTCK
voice type. It validates every timeline row and every active mapped carrier
before attachment. Nonzero unsupported facial mappings, ambiguous/statistical
mappings without a proved actor domain, missing declared carriers, and any
nonzero head-transform track cause refusal. FO3/FNV admission remains unchanged.
The original male-commoner FUZ witness does not establish Lydia's female voice;
matching-source native playback and replacement/seek acceptance remain open.

### Original Skyrim head binding limits

In the same original TESV image, `TESNPC::AttachHead` obtains the fixed head
name at `0x005EDD81` and resolves it with `BSUtilities::GetObjectByName`.
The fixed-string constructor at `0x004A52EC` initializes that slot from the
literal `NPC Head [Head]` at `0x013913A0`. This establishes the NIF attachment
name; it does not establish the active speech controller's head-bone index.

The controller pose at `+0x54` is constructed from the scene-graph skeleton
at `0x00EDBEC8`. `GetSGPoseLocalSpace` converts the original NIF local transforms
at `0x00EDC26C`, writes them into that pose, and synchronizes model space at
`0x00EDC2AE`. `NI2HK` (`0x00EE14D0`) converts the rotation matrix to a quaternion,
copies its X/Y/Z/W components and normalizes; it performs no rotational axis
swap. `DoLookAtIK` multiplies the current model-space head quaternion by the
stored speech offset at `0x00ED9789`, propagates the changed pose, and resets
the offset. The bounded call/write inspection did not establish how the active
head index at controller `+0x148` is initialized. The attachment name and pose
basis therefore do not admit head tracks; nonzero head-transform refusal stays
in force until that runtime binding is proved.

## Complexity and verification

For C compressed bytes and D expanded bytes, decode takes O(C + D) time and
O(D) memory, with explicit allocation bounds. Random sample access and time
lookup take O(1) time and space. File reading adds filesystem I/O costs and
O(C) storage. JSON sample output takes O(frameCount × 33) time plus stream I/O;
the writer flushes periodically to bound its buffer. The fixed track table
has constant cost. These are source-level bounds, not empirical throughput
claims. Cancellation is checked while expanding, interpreting samples and
writing sample rows. Synthetic tests cover partial-float zero runs, source
identities, signed/above-one values, truncation, trailing bytes, malformed
runs, allocation bounds, row counts, non-finite values, unsupported profiles,
encoded-length accounting, cancellation and JSON stream ownership.

The historical September 9 FO3/FNV validation run passed eleven synthetic tests plus the explicit
19,405-file C# differential corpus test (12 passed, zero failed or skipped).
The portable and combined Windows app builds passed with zero warnings or errors. Process-scoped
UI Automation verified the real FNV companion's 124 rows, 33 tracks, 30 Hz,
starting frame -5, 4412 encoded bytes and declared size 16392; setting frame
index 30 displayed 1.000000 seconds and thirty-three weight rows. Dialog
closure and subsequent source replacement passed. Local Windows evidence is
`TestOutput/actor-explore-smoke/dialogue-lip-ui.log` and
`dialogue-lip-windows-build.log` in the app worktree; the shared workspace's
`TestOutput/bmt-lip-tests/` contains the test report. FO3 and FNV real-file CLI
JSON was also checked independently. Unsupported profiles and malformed
input were checked on both binaries for nonzero exit status, empty stdout and
concise diagnostics without unhandled exception stacks. Final portable evidence
is in shared `TestOutput/bmt-lip-cli-build-final.log` and
`TestOutput/lip-research/final-portable-cli-checks.json`.
