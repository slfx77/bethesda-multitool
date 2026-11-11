# Starfield CE2 layered materials: how the shader mixes layers (2026-10-29)

Lane SF-LAYERS (RE-SF1 redone; the October 13 read was lost). Investigator and independent verifier, then the design
and its review. BMT's implementation is section 11. Section 12 records SF-E3 (2026-11-11): layer coordinates, samplers,
replacements and absent textures, read in Starfield.exe with an independent verifier.

Labels: **Read** (traced in bytecode or code, with the offset), **Emulated** (run over real inputs, with counts),
**Measured** (counted over the retail files), **Inferred**, **Assumed**, **Open**. Only claims the verifier CONFIRMED
are stated as facts. Claims it marked PARTIAL or UNVERIFIED appear in section 9 as approximations or open questions.

## 1. Sources

| Item | Identity |
| --- | --- |
| Retail shader package | `Data/Starfield - Shaders.ba2`, SHA-256 `3dfc997e7e40b561e3bb3a4ad84687fe9f2c44565392c4cc4fac995189da8ba7`; one GNRL entry `shadersfx/shaderspc_dx12_105.fxp` at BA2 offset 68, 95,438,088 B, stored |
| Beta shader package (control) | `Data/CreationKit - Shaders.ba2`, SHA-256 `7d55f31e...bc52a54b6`; `shaderspc_dx12_105_beta.fxp` at offset 68, 109,961,769 B |
| Executables | `Starfield.exe` and `CreationKit.exe` 1.16.244.0 (Steam build 23518663), image base 0x140000000, read with capstone 5.0.6 |
| Compiled material database | `Data/Starfield - Materials.ba2` entry `materials/materialsbeta.cdb`, 105,037,616 B, SHA-256 `dffdfff899945cc836a373028e917a9561d730dee10a2b7e8d7a90e383bbad1d` |
| Editor material sources | `Tools/ContentResources.zip`, 48,459 `.mat` JSON files (one unparsable) |
| Disassembler | Windows SDK 10.0.26100 `dxc.exe -dumpbin` (programs built by dxc 1.7.0.4021, ps_6_6) |

Program pins (retail, BA2 offsets):

| Permutation | BA2 offset | Size (B) | SHA-256 |
| --- | --- | --- | --- |
| `LayeredMaterial-MO_GBUFFER-` 0x807 | 1,501,310 | 20,712 | `8903b289e962579dc5e2e8b23a051b0b2576f050c9793332bc87dcdb81c7d71b` |
| `...-SINGLE_LAYER` 0x20000807 | 1,524,010 | 11,880 | `9972bf335a0deb0ba65329dd4519e09f33c8a15d6a0f7cf9ca7cefef549546d6` |
| `...-EMISSIVE` 0x8000807 | 1,769,142 | 22,344 | `d3f27bef209eb1a0b9657c445e3c121e472e98de154f65b3291ba2330936c110` |

The design review re-hashed the package and the three ranges independently. No test re-hashes them: a test gated on
the package's hash could not fail on the ranges inside it (review finding D3), so the pins live here.

## 2. The shader package index (Read; both builds tile exactly)

- Header: u32 32, a 32-character hash, 8 bytes, u32 technique count (236 retail, 249 beta).
- Technique: u32 name length (with its NUL), the name, u32 technique id, u32 body size, then 10 stage blocks. Stage
  0 is VS, 1 HS, 2 DS, 4 PS and 5 CS; stages 3 and 6 to 9 are always empty.
- Stage block: u32 program count. When nonzero, the programs follow, then u32 map count and that many
  (u64 permutation id, u32 program index) rows.
- Program: marker 0x11223344, u64 0, u32 0, u32 DXIL size, u32 root signature size, the DXIL container, the root
  signature container.
- A 4-byte zero trailer ends the file. Retail: 2,897 programs and 5,382 map rows, the walk ending at 95,438,084.
  Beta: 3,453 programs and 6,744 rows.
- Control: every technique's 10 stage blocks consume exactly its stored body size (236 of 236, 249 of 249).

## 3. Permutation names (Measured)

Starfield.exe holds 140 `LayeredMaterial-...` names, all with technique byte 0x07. Bits 31 (WIREFRAME) and 32
(TWOSIDED) must be masked before matching an id against the map rows: masked, 140 of 140 names have a VS row and 127 a
PS row. The 13 without a PS row are the HEIGHTFIELD and RP_SHADOWMAP permutations (depth-only, Inferred from the
names). Near misses: exact ids match 62 VS and 55 PS rows; bit 31 masked alone 76 and 69; bit 32 alone 112 and 99.

⚠ Ids do not pair across builds: CreationKit.exe names 0x40000807 `SINGLE_LAYER` and 0x20000807 `DEBUG_VISUALIZE`.

## 4. The merge loop (Read, Emulated)

`MergeMaterialLayers` is inlined in 9 of the 54 retail LayeredMaterial pixel programs. In the retail GBUFFER program:

- Layer count: n = UMin(CommonMaterialEntry +108 & 15, 5) (listing lines 330-332).
- Layer 0 is the base. For i = 1 to n - 1, layer i is MaterialLayerEntry index +116 + 4i, and the blender that mixes
  it is the MaterialBlenderEntry index in slot +224 + 4(i - 1) (lines 665-668): an explicit slot array.
- MaterialBlenderEntry is 32 B. The 30 programs that bind it load only offsets 0, 4, 8, 12, 20, 24 and 28; +16 is
  never read, so a blender carries no layer index.
- A count of 16 gives n = 0: only layer 0 is drawn.

Emulated over the whole program from its inputs (buffers as bytes, constant textures, the COLOR input), 400 randomized
runs each on retail GBUFFER, retail TRANSLUCENCY (cap 6) and beta GBUFFER: the rule matches 1,200 of 1,200. Near
misses, out of 1,200: "the blender in slot i mixes layer i" 263; slot array ignored 752; +16 names the layer 315;
the other cap 891; no cap 909.

## 5. Inputs and per-channel operators (Read, Emulated)

Blender entry: +0 flags, +4 mode, +8 mask heap index, +12 intensity, +20 channel bits, +24 and +28 the two
PositionContrast parameters (written P and C below).

- Mask m = sample(mask).r x intensity. Flag bit 1 alone multiplies m by the detail mask's red. Bits 0 and 1 together
  multiply the vertex color vector by the detail RGBA (detail texture index at CommonMaterialEntry +36, behind a
  present word at +32).
- Flag bit 0 selects the vertex color channel UMin(2-bit field, 3): k = vc x m and h = vc. Without it k = m and
  h = 0.5. The 2-bit field is not in the blender entry: layer i reads bits 2(i - 1) and 2(i - 1) + 1 of the one
  CommonMaterialEntry +212 word, so the selector is keyed by layer position and stays with the layer when the slot
  array permutes the blender entries (emulated with shuffled slots and random +212 words in the 1,200 loop runs of
  section 4).
- Channel bits: 0, 1, 3, 4, 5 select the five blended channels (mask 59 equal to 0 skips the blender); bit 2 makes
  Linear and PositionContrast normals use the reoriented blend.

Operators, with b the running value and l the layer's value:

| Mode | Color | Normal | +12 channel | +8 channel | +16 channel |
| --- | --- | --- | --- | --- | --- |
| 1 Linear | lerp(b, l, sat k) | bit 2: RNM(k), else lerp(sat k) | lerp | lerp | lerp |
| 2 Additive | b + l k (no clamp) | RNM(k) | b + l k | b + l k | b + l k |
| 3 PositionContrast | lerp(b, l, f) | bit 2: RNM(f), else lerp(f) | lerp(f) | lerp(f) | lerp(f) |
| 4 CharacterCombine | overlay | RNM(k) | overlay | linear light | multiply |
| 5 Skin | unchanged | RNM(k) | unchanged | unchanged | multiply |
| 6 / 7 / 8 | multiply / overlay / linear light on every channel |  |  |  |  |
| 0, 9 and above | unchanged |  |  |  |  |

- multiply = b(1 + k(l - 1)); overlay = sat(2b(0.5 + k(l - 0.5))); linear light = lerp(b, sat(s + l), k) with
  s = b - 1 when l < 0.5, else b.
- RNM(w): each input's z = sqrt(1 - sat(x^2 + y^2)); t = (b.xy, b.z + 1); u = (-l.xy, l.z); r = t (t . u) / t.z - u;
  normalized; then normalize(lerp(b, r, w)); xy kept. Only Linear saturates its weight.
- Emulated over the whole program: 38,400 runs x 8 outputs on retail GBUFFER, EMISSIVE, TRANSLUCENCY and beta
  GBUFFER (modes 0 to 9, flags 0 to 3, channel masks 59 and 63, intensities to 1.3): 307,200 of 307,200 values
  bit-exact on each. Near misses, out of 2,304 runs: Additive with a saturated weight 2,286; Additive clamped 2,214;
  Linear unsaturated 2,286; overlay on every scalar 2,088; Skin as CharacterCombine 2,088; PositionContrast without
  the position stage 2,272; normals always lerped 1,152; Linear normals RNM without bit 2 2,016.
- ⚠ The names of the three scalar channels (+8 metalness with bit 3, +12 roughness with bit 4, +16 ambient occlusion
  with bit 5) are **Inferred**: the bitcode has no field names. The operators per channel slot are not in doubt.

## 6. PositionContrast (Read, Emulated)

Read in four copies (color, normal, roughness and the +16 channel; constants 0.999 and 0.001):

1. hi = min(2P, 1); lo = clamp(2P - 1, 0, 0.999); w = max(hi - lo, 0.001).
2. t = clamp(h - lo, 0, w) / w.
3. m2 = sat(m - 1 + 2t).
4. c = lo + w/2; half = C w / 2.
5. hi2 = clamp(c + half, 0.001, 1); lo2 = clamp(c - half, 0, 0.999); w2 = max(hi2 - lo2, 0.001).
6. f = clamp(m2 - lo2, 0, w2) / w2.

C is a window width: 1 is the softest edge, 0 a step. Emulated through the whole program over the editor `.mat`
parameter sets (base 0, layer 1, tolerance 0.5/255):

| Population | Sets | Points | Read rule | Third-party cubic | Plain window | Raw mask |
| --- | --- | --- | --- | --- | --- | --- |
| A: explicit P and C | 738 | 8,118 | 8,118 | 6,505 (5,294 exact) | 4,046 | 1,206 |
| B: defaults P 0.5, C 1 (Assumed) | 913 | 10,043 | 10,043 | 8,335 | 5,453 | 1,602 |
| C: owns the BlendModeComponent | 14 | 154 | 154 | 146 | 126 | 52 |
| D: vertex color, 11 masks x 5 vc | 387 | 21,285 | 21,285 | 10,609 | | |

In D, the read rule with the vertex color ignored matches 10,482. The model equals the shader on any input, so the
near-miss scores, not the read rule's, are what discriminates. The October summary's 1,744 of 2,970 is not
reproducible: no population here has 270 or 297 sets, and its sample definition did not survive.

## 7. Layer tint and the vertex color decode

- **Read (C11), Measured:** when CommonMaterialEntry +136 bit i is set, layer i's tint is the COLOR input (signature
  element 4) decoded as ((((a x + b) x + c) x + d) x + e) x + f, times min(1, 99,999.99 x) (lines 472-511 and
  542-581). The listing's constants, as float32 bit patterns: a = 0x3DA0AFC8 (0.0784603), b = 0xBE93EEBD
  (-0.288931), c = 0x3F27E468 (0.655829), d = 0x3F054C1E (0.520693), e = 0x3D080968 (0.0332121), f = 0x3A62EED3
  (0.000865680), and 99,999.99 = 0x47C34FFF. ⚠ The decimals are rounded for reading: float32 of each differs from
  the listing's constant, and the polynomial they give differs on 253 of 256 byte values (review finding D1), so an
  implementation takes the bit patterns. Bytes 1, 64, 128 and 255 decode to 0x3A8397AD, 0x3D522052, 0x3E5D0467 and
  0x3F800439. Its largest difference from the exact sRGB decode over the 256 byte values is 0.000700 (at byte 1);
  the near miss x^2.2 differs by up to 0.008507. The alpha is used as stored.
- **Reviewer-Read, not verified:** the SINGLE_LAYER program (retail 0x20000807) carries the same decode for layer 0:
  it loads +136 (listing `r_LayeredMaterial_4_20000807.ll` line 286), tests bit 0 (376-379), applies the same six
  constants and 99,999.99 (381-420) and otherwise decodes the RGBA8 word at +140 (423-438). Which authored value
  sets +136 bit i (BMT reads the layer material's ParamBool slot 0) is CPU packing and Inferred.
- **Designer-Read, not verified:** otherwise the tint is the RGBA8 word at +140 + 4i, R from bits 16 to 23, G 8 to
  15, B 0 to 7, A 24 to 31, each x 1/255. MaterialLayerEntry +28 bit 0 clear multiplies the color texture by the tint
  RGB; set, it is lerp(texture, tint.rgb, tint.a). The verifier's runs used a white tint with +28 = 0, so only the
  multiply branch was executed.
- **Read (SF-E3 verifier), not executed:** a texture whose heap index is 0 samples as 0: color, normal, scalars and mask
  (SF-E3 listing lines 446-466, 563-581, 584-646, 705-742). It never decides an absent slot: the CPU binds a generated
  constant's index there, never 0 (section 12).
- **Read, not discriminated:** each layer's normal xy is multiplied by its normal intensity (layer entry +32); the
  verifier's runs left the intensity at 1.0, so no run could tell the multiply from its absence.
- **Designer-Read, not verified:** after the loop the normal's z is rebuilt as sqrt(1 - saturate(x^2 + y^2)). The
  verifier's rig stops at the block that starts this rebuild, so neither it nor the back-face handling that follows
  was executed.

## 8. The engine's enum and the beta control (Read)

- Starfield.exe 0x140225260 to 0x1402253B7 registers `BSMaterial::BlendMode` (name at 0x144D79908), entries 0x30 B
  apart: Height 0, Linear 1, Additive 2, PositionContrast 3, CharacterCombine 4, Skin 5. The shader's mode numbers
  equal these ordinals (3 is the window, 5 touches only the normal and the +16 channel). That the CPU writes the
  ordinal unchanged is Inferred.
- CreationKit.exe 0x1406A1380 registers `BSMaterial::BlenderView` with, in order: BlendMode, UseVertexColor,
  VertexColorChannel, BlendMask, MaskIntensity, BlendMaskUVStream, UseDetailBlendMask, BlendTexture {Albedo, Metal,
  Roughness, Ao, Normal, AdditiveNormal}, HeightBlendThreshold, HeightBlendFactor, Position, Contrast. How these map
  to MaterialParamFloat and ParamBool indices was not traced (Open).
- Beta control: after renaming SSA values and labels, the retail and beta function bodies are identical for GBUFFER
  0x807 (1,686 lines), SINGLE_LAYER (retail 0x20000807 against beta 0x40000807, 459), EMISSIVE (1,876) and
  TRANSLUCENCY (1,742). Executed, the beta GBUFFER matches all 307,200 synthetic values and all 400 loop runs. Not
  trivially: beta 0x20000807 (DEBUG_VISUALIZE) has 1,869 lines and does not match the retail single-layer program.

## 9. What is not settled

- **Which program merges (PARTIAL).** The 9 merging programs are GBUFFER, EMISSIVE and four THIN_GBUFFER programs
  (CommonMaterialEntry, cap 5) and GBUFFER-TRANSLUCENCY plus two THIN translucency programs
  (EyeMouthTranslucencyMaterialEntry, 368 B, cap 6). The verifier also read that 18 alpha-tested depth, shadow and
  highlight programs and 2 THIN ALPHATEST SINGLE_LAYER programs evaluate an opacity weight from the blender at
  CommonMaterialEntry +280 (the PositionContrast window with h = TEXCOORD0.z in mode 3, else mask x h), and that
  EMISSIVE-SINGLE_LAYER scales emissive by blender slot 0's mask and intensity. No second party checked those reads.
- **Eyes and mouth.** The Eyes and Mouth techniques run no merge and bind no blender buffer. Eyes reads layer slots
  0, 1 and 2 (the normal texture and normal intensity only for 1 and 2). The October "6 layers on eye and mouth
  materials" is not supported: Eye1Layer authors 3 layers and 2 blenders, EyeWetness1Layer 1 and 0, 1LayerMouth 1
  and 0. The 6-layer cap belongs to the translucency merges.
- **CPU packing (UNVERIFIED; the SF-E2 question).** Which authored MaterialParamFloat is P and which is C, which
  ParamBool is the vertex-color flag and which the channel bits, how blender and layer slots are packed, which
  authored value sets the tint-source bit +136 bit i, the normal intensity's source, and the constructor defaults of an
  unauthored blender. Read since SF-E3 (section 12): the offsets the packer 0x1429EEFF0 writes (AC-E1) and what the CPU
  binds for an absent texture.
  Plausible from placement (Measured, editor sources): effective floats 2 and 3 sit mostly on PositionContrast
  blenders (3,199 and 9,052 times; elsewhere 57 and 29) and vary over [0, 1], while floats 0 and 1 occur only there
  and hold the constant 0.5 (6,886 and 6,891 own occurrences). Nothing in the files says which of 2 and 3 is P.
- **Root defaults.** The compiled database's root blender object (dbID 3, `materials\layered\root\blenders.mat`)
  owns none of the blender components (Measured), so an unauthored field takes the reflection class's constructor
  default, which no file holds. For TextureReplacement the code sets root values that differ from its constructor's
  {false, (0, 0, 0, 1)}, the Blenders root mask {false, (1, 1, 1, 1)} among them; which one an unset color takes is Open
  (section 12).
- **Other routes.** The Skin5Layer technique (all 28 six-layer editor roots inherit it), the LayeredEffect merge, the
  contents of the sampler table s0..s9 are unread; the sampler switch at constant register 2958.z is Read (section 12).

## 10. Census of the retail sources

Compiled database (Measured, `cdb_blenders.py`; whole-component inheritance down the base chain). Re-derived with
BMT's own rules (review finding D6; the parent-resource fallback, which changes no retail object, the texture-path
replay and roots keyed by resource): every count below is unchanged but the mask count, noted in its line.

- 21,998 blender objects are referenced by a BlenderID, all inheriting from the root blender object.
- Effective modes: PositionContrast 13,572, unauthored 4,320, CharacterCombine 3,473, Linear 438, Skin 133,
  Additive 62.
- 48,749 file-backed `.mat` roots, of which 8,756 have two or more layers (layer slots 0 to L-1 on all 8,756) and 30
  more than five.
- The blenders the merge reads (slots 0 to min(L, 5) - 2 of those roots): 18,222, plus 105 empty slots. Modes:
  PositionContrast 13,511, CharacterCombine 3,473, unauthored 629, Linear 425, Skin 123, Additive 61. 519 roots have
  an unauthored mode in a read slot.
- 703 multi-layer roots have a layer on a UV channel other than One, 18 a blender. 3,634 of their 18,253 blenders
  have no mask texture component; with BMT's texture-path replay (a TextureFile fills only an empty path, an empty
  MRTextureFile path clears an inherited one), 3,686 have no mask path.
- Near miss of the read-slot count: taking the blender in slot i (not i - 1) for layer i reads 9,541 slots and leaves
  8,786 empty.
- BlendParamFloat: 18 components; BlendParamBool is not a class in the database.

Editor sources (Measured by the verifier): 21,832 distinct blender IDs reachable from any object's BlenderID (21,769
from file roots alone); 21,782 chains end at the absent `Root/Blenders.mat`; 1,402 distinct (mode, P, C, intensity,
vertex flag) sets, whose 50,908 color points the whole program reproduces bit for bit. Layer counts over the 48,458
roots, 0 to 7 layers: 32, 39,743, 2,948, 1,990, 3,698, 17, 28, 2.

## 11. BMT (SF-LAYERS Part A)

- `StarfieldMaterialDatabase.ResolveLayerStack` (Core/Formats/Nif/Materials) resolves a `.mat` root's whole stack:
  the LayerID slots 0..L-1 (a gap stops the list), each layer's six texture-set slots, color policy, flipbook flag
  and UV stream through the layer-0 chain, and for each layer j + 1 the BlenderID slot j with its AUTHORED components
  (BlendModeComponent mapped by name to the section 8 ordinals, MaterialParamFloat 0..4 and ParamBool 0..7 with
  presence, the mask, ColorChannelTypeComponent, UV stream), none interpreted (section 9). Each float and bool slot
  comes from the NEAREST object of the blender's base chain that authored it: a readable component gives its value
  (a valid child over a malformed base is valid); an unreadable one (a truncated payload, in packed or indexed form,
  or a DIFF whose first field word is neither 0 nor the 0xFFFF terminator) leaves the slot unresolved, never the base's value: null, a `malformed:` issue naming the blender slot, the class,
  the index and the object holding the component, and `IsResolved` false; a slot no object authored is null with no
  issue. A DIFF that changes no field (only the 0xFFFF terminator) authors nothing: the base's value stays in
  force: the format's DIFF rule (a DIFF names only the fields it changes); how Starfield.exe applies a fieldless MaterialParamFloat or ParamBool DIFF is not read (Inferred). Within one object the later component of a (class, slot) wins,
  readable or not (a DIFF that changes no field excepted). `DrawnCount` is
  min(L & 15, 5), `TranslucencyDrawnCount` min(L & 15, 6). `BuildLayerStackCensus` counts section 10 with BMT's
  rules (StarfieldLayerStackRetailTests pins it on the database above; a read PositionContrast blender whose float 2
  or 3 is unresolved is counted apart from the presence buckets, a count the retail run has not yet reported).
- `StarfieldLayerMergeRules` states sections 4 to 7 on the CPU in float32, one rounding per operation in the
  listing's order, FMad unfused; `starfield_layer_stack.hlsli` states them in HLSL (`precise` intermediates).
  StarfieldLayerMergeRulesTests pins the CPU rules to the verifier's model, and a WARP test compares the two.
- Not drawn yet: the renderer still draws layer 0. The draw route (SF-LAYERS Part B) waits for the CPU packing above
  and for the renderer files other packages hold.
- Stated approximations for Part B: no detail mask (detail = 1, the shader's own result with the present word 0);
  an absent mask or color texture reads 0 (refuted by section 12: the game binds a constant, a mask white and a color
  black on a layer with a texture set, else white); layers 1..4 take normal intensity 1.0; the post-loop z rebuild is
  Designer-Read; BMT's forward lighting, not the engine's deferred lighting, lights the merged values.

## 12. Coordinates, samplers, replacements and absent textures (Read, Emulated, Measured)

Lane SF-E3 (2026-11-11) answers what sections 7, 9 and 11 assumed or left open: how a layer gets its texture coordinates
and sampler, what a replacement, an unset replacement color and an absent slot become, whether a mask's coordinates can
be animated, and in which space the layer colors mix. It read Starfield.exe (SHA-256 7e9adb14...9d28) and the retail
programs of section 1. An independent verifier, whose verdict binds, reproduced the pixel program pin 8903b289 and the
material database pin dffdfff8 with its own readers; its verdict is settled-in-part. Only what it confirmed is stated as
fact, each row with its label word for word; a PARTIAL row only in its confirmed part. Shader lines are in the
verifier's listing of the GBUFFER 0x807 pixel program (`ps/LayeredMaterial_4_807.ll`); CME is CommonMaterialEntry. BMT
is unchanged by this: it reads the stack (section 11) and draws layer 0.

- **Coordinates.** Every layer, the base included, samples all its slots at u x h(s.x) + h(o.x) and v x h(s.y) + h(o.y):
  the layer's own stream, binary16 round to nearest even, FMad in float32, on TEXCOORD0.xy or .zw. Masks do the same
  with the blender's stream. Label: Read both ends; Emulated (half).
  - Shader: layer 0 at lines 400-425 loads two dwords at CME +168 and computes u' = FMad(u, f16(w0 >> 16), f16(w1 >>
    16)) and v' = FMad(v, f16(w0 & 0xFFFF), f16(w1 & 0xFFFF)); layer i at lines 786-815 uses bit i of +112 and +168 +
    8i. Every sample of a layer takes these coordinates (lines 457, 574, 599, 620, 641 for layer 0; 857, 1153, 1450,
    1598, 1746 for upper layers). Mask c, lines 697-722: bit c of +216, the words at +240 + 8c.
  - CPU: 0x142907ED0 fills the descriptor from the getters of BSMaterial::Scale (desc +0/+4), BSMaterial::Offset (desc
    +8/+0xC), BSMaterial::Channel (desc +0x14) and BSMaterial::TextureAddressModeComponent (desc +0x10, after the remap
    0x142907FB8..0x142907FEE). 0x142906C94 and 0x14290E613 stage it at layer object +0x140, which the packer 0x1429EEFF0
    passes at 0x1429EF0E9 for every layer, layer 0 included. 0x1429DB0C0 stores `[rdx] = h(f0) << 16 | h(f1)` and
    `[rdx+4] = h(f2) << 16 | h(f3)`. The float-to-half routine 0x1402AA050, emulated on the game's bytes, equals IEEE
    binary16 round-to-nearest-even on 6,015 of 6,015 inputs (truncation matches 3,284).
  - Near miss: swapped halves, offset first, float32, base left raw: all refuted. On a retail pair, scale (1.1, 1.2) and
    offset (0.96, 0.9585) at uv (0.5, 0.25), the game gives (1.50977, 1.25854); swapped halves (1.5585, 1.2350); offset
    first (1.6060, 1.4502); float32 (1.5100, 1.2585); base left raw (0.5, 0.25).
- **Channel Two.** One bit per layer (+112) and per mask (+216); Two reads .zw, a second half2 vertex stream. Label:
  Read; the stream's identity Inferred.
  - The pixel program indexes the pair {x, z} / {y, w} by those bits. The vertex program (its listing lines 288-291,
    405-470) fills .xy from the half2 stream at geometry block +4 and .zw from the one at +8. VertexUVChannel is One 0
    and Two 1 (0x140224E61, 0x140224E89); the packer ORs the channel byte in through `[r15+0x10] << r12d`.
  - Inferred: that the +8 stream is the mesh's second UV set. Measured: 1,610 Channel components in the whole database
    are DIFFs to Two, a count of components, not of drawn layers.
  - Near miss: one channel per material, refuted.
- **Nothing authored.** Scale (1,1), offset (0,0), channel One, Wrap. Label: Read (descriptor init 0x14290CC35).
  - The init 0x14290CC35..0x14290CC51 writes desc +0 = 1.0, +4 = 1.0, +8 = 0, +0xC = 0, +0x10 = 0 (Wrap) and +0x14 = 0
    (One). The UVStreams root setter at 0x1424D2A0E was not checked. Measured: 219 full (OBJT) streams in the database
    hold Scale (1, 1), Offset (0, 0) and Wrap. No near miss was scored.
- **Address mode and sampler.** 2 bits per layer at +208 and per mask at +220; remap Wrap/Border 0, Mirror 1, Clamp 2;
  color and normal use s(5+f); scalars and masks use s(2+f), or s(5+f) when the setting (default off) is on. Label:
  Read; s0..s9 contents Open.
  - CPU: the enum (0x140226E40) is Wrap 0, Clamp 1, Mirror 2, Border 3, and the remap 0x142907FB8 turns these into 0, 2,
    1, 0. The packer stores obj +0x160 << 2k into CME +0xD0 (0x1429EF18C..0x1429EF198, stored at 0x1429EF366) and MB
    +0x6C << 2c into CME +0xDC (0x1429EF305, stored at 0x1429EF36C). Register 2958.z is written at 0x14292244E from the
    byte at 0x145FA2970, the setting bLayeredMaterialAllSamplersForceUseAnisotropic (registered at 0x14026BF17, default
    0).
  - Shader: color and normal sample s(5 + field) (lines 450-455, 847-855, 1135-1150); the three scalars and the mask
    sample s((2958.z ? 5 : 2) + field) (lines 588-597, 609-618, 630-639, 723-731, 1430-1446).
  - Not read: s0..s9 are a SAMPLER descriptor table (root parameter 2) filled from the heap, so their filters and
    address modes are Open. The static samplers are s14/s15/s16, linear Wrap/Clamp/Mirror, and s17/s18/s19, anisotropic
    x4 Wrap/Mirror/Clamp, in the remap's order. The investigator's inference (base 2 linear, base 5 anisotropic, each
    Wrap, Mirror, Clamp) is consistent with them but Inferred.
  - Near miss: raw ordinal as the index, refuted by the remap.
- **Replacements.** A generated 4x4 texture bound by heap index: color slot SRGB, normal R8G8_SNORM, other slots UNORM
  (slot 10 SNORM); a mask reads the authored R, rounded. Label: Read.
  - 0x142906A20 calls 0x142905770 for all 31 slots (0x142906B00..0x142906BF3) with a format code that the jump table of
    0x1429CFDE0 maps to DXGI: slots 0 and 21 0x28 (29, R8G8B8A8_UNORM_SRGB), slot 1 0x0F (51, R8G8_SNORM), the other
    slots 0x24 (28, R8G8B8A8_UNORM), slot 10 0x25 (31, R8G8B8A8_SNORM).
  - Packing (0x142908120): B in byte 0 and R in byte 2. The normal slots 1 and 10 (table 0x144A5B0A0) take x 2 - 1, a
    clamp to [-1, 1] and x 127 truncated (vcvttps2dq); the others a clamp to [0, 1] and x 255 rounded (vcvtps2dq). The
    generator 0x142905550 sends codes 0x24, 0x25 and 0x28 to 0x142905672, which exchanges bytes 0 and 2, so the texel is
    (R, G, B, A), and 0x0F to 0x1429055AB, which writes (byte 2, byte 1), that is (R, G).
  - Mask (0x142900823..0x14290086B): the same clamp, x 255, rounding and shuffle 0xC6, and white 0xFFFFFFFF when the
    replacement is disabled, so mask.r = round(255 x clamp(authored R)) / 255. A color-slot replacement is sampled
    through sRGB (format 29): an authored gray 0.5 samples as about 0.214 linear.
  - Near miss: a constant packed into the entry, refuted; stored byte 2, refuted by the exchange.
- **Unset replacement color** (an enabled replacement with no authored color). Inherit reading: the root value (mask
  white, color black, normal flat, AO white). Default-construct reading: (0,0,0,1). Label: roots and constructor Read;
  loader Open; inherit favored by Measured plausibility (1,027 normals would read (-1,-1)).
  - Read: the getter 0x1425387B0 starts from {false, (0, 0, 0, 1)} (0x14253881C..0x14253882B) and copies the nearest
    owner's whole 20 bytes (0x1425388F8..0x14253890C). The Blenders root setter 0x142539F80 (caller 0x1424D28DB) sets
    slot 0 to {false, (1, 1, 1, 1)} (bytes 0x145923DA0). The TextureSets root loop 0x1424D2990..0x1424D29F4 sets slot j
    to table 0x144A59BD0[j] for j = 0..20, all disabled: slot 0 (0, 0, 0, 1), slot 1 (0.5, 0.5, 1, 1), slots 2, 5 and 19
    white, slots 9, 11, 14, 15, 16 and 20 gray 0.5, the rest black. The reflection constructor of
    BSMaterial::TextureReplacement, 0x142531790 (registered at 0x1424FE0AF, size 0x14), writes {false, (0, 0, 0, 1)}.
  - Measured: the database stores TextureReplacement as DIFFs naming only the fields they set: Enabled only 12,966
    (10,718 with Enabled = 1), Color only 4,481, both 19,393, full OBJT 26. Of the 10,718 that only enable, 10,592 have
    no color anywhere on their base chain; by slot, normal (1) 1,027, slot 2 820, slot 5 3,167, color (0) 255, slot 4
    4,697. dbID 176560 '2LayerStandard_TextureSet2' holds the code table's 21 values exactly.
  - Open: whether the loader seeds such a DIFF from the inherited component or a default-constructed one.
    Default-constructed, the 1,027 normal replacements would read (-1, -1) and 3,987 slot-2 and slot-5 replacements 0
    where the root says 1, and a mask would read 0; inherited, they read a flat normal and white, and a mask white. No
    near miss was scored: this is the verdict's weakest link.
- **Absent textures** (no path, or a failed load, and no enabled replacement). With a texture set: black / flat / 0 / 0
  / 1. Without one: white / (0,0) / 0. While loading: checker / flat / 0 / 1 / 1. Label: Read.
  - CPU: a generated 4x4 constant in the color 0x142908120 packs. With a TextureSetID it is the table 0x144A59BD0 entry
    for the file slot, not the getter's value (0x1429082CA..0x1429082DF); 0x142908000's jump table maps CPU slots 0, 1,
    7, 8, 9, 10, 18, 21 to file slots 0, 1, 4, 3, 5, 11, 2, 7, so entry +0 is black (0, 0, 0), +4 a flat normal, +8 0,
    +12 0 and +16 1. With no TextureSetID (0x142900437 skips 0x142908120) the init values stand: slot 0 0xFFFFFFFF
    (white), every other slot 0, so the normal is (0, 0) and the scalars 0. An absent mask is white (the mask constant
    above).
  - Shader: heap index 0 skips the sample and gives 0 for color, normal, scalars and mask (lines 446-466, 563-581,
    584-646, 705-742), but the CPU writes the constant's index, never 0, for an absent slot.
  - While loading (the verifier's correction: not the checker in every slot), the layer writer 0x1429E7C10 substitutes a
    per-slot default created at 0x142A0F6C8..0x142A0F83C: +0 color and +36 0x145F9F090 (data 0x144DBA080, code 0x24, a
    4x4 checker); +4 normal 0x145F9F098 (data 0x144DBA040, code 0x25, texels 00 00 7F 7F = (0, 0, 1, 1), flat); +8 and
    +24 0x145F9F0A0 (data 0x144DBA000, 000000FF, 0); +12, +16 and +20 0x145F9F0A8 (data 0x144DB9F80, FFFFFFFF, 1). The
    blender mask takes 0x145F9F090. The game draws these defaults; it does not wait.
  - Near miss: heap index 0 gives 0, true in the shader but never bound for an absent slot.
- **Mask scrolling.** Yes: offset and scale overrides per blender slot substitute the stream words; 89 BlenderUVOffset
  nodes in retail (indexes 0/1/2: 63/14/12). Label: Read; Measured.
  - RTTI `MaterialLayerUVOffsetBinding<BlenderUVStreamAccessor>` has its type descriptor at 0x145CC27F0 and its vtable
    at 0x144D79780 (slots 0x1424F8130 and 0x1424F8030). The getter 0x1424F8030 reads record `[[0x145975068]+0xF8]+0x3C8`
    plus 0x80 x n at +0x40 + 4c when bit c of +0x54 is set (c < 4). The scale binding (vtable 0x144D796B8, getter
    0x1424F8500) reads +0x30 + 4c under +0x50; the layer offset binding (vtable 0x144D78EC8, getter 0x1424F89D0) reads
    +0x14 + 4k under +0x2C (k < 5).
  - Both packer callers pass that record as [rsp+0x28] (0x1429DDCEE..0x1429DDD0E, 0x1429EFD19..0x1429EFD2F). The packer
    turns its bits into 0x1429DB0C0's override flags (layers +0x28 for scale and +0x2C for offset, blenders +0x50 and
    +0x54), and 0x1429DB0C0 replaces the scale words (0x1429DB12E) or the offset words (0x1429DB144). The index c is the
    blender slot, so "LayerIndex 0" names blender 0, the one that mixes layer 1.
  - Measured: no BlenderUVScale node; OpacityBlenderUVOffset with index 1 or 2: 16 (the verifier's count, which corrects
    the investigator's 6); OpacityBlenderUVScale: 4. Which eligible roots carry them is not measured. No near miss was
    scored.
- **Sampling space.** Generated color constants are sRGB; 12,321 of 12,581 color files are stored sRGB; constant and
  vertex tints are linear. Label: Read; Measured; loaded view Inferred.
  - Read: the generated color constants use code 0x28, DXGI 29 (R8G8B8A8_UNORM_SRGB); the program feeds the sample
    straight into tint x texel or the lerp (lines 457-461, 541-556); the vertex tint goes through the section 7
    polynomial (lines 472-511); the constant tint is decoded from sRGB on the CPU (an earlier verifier's read).
  - Measured (13 archives): the `_color` files are BC1_UNORM_SRGB 11,974, R8G8B8A8_UNORM_SRGB 346, BC7_UNORM 258,
    BC7_UNORM_SRGB 1, one R8G8B8A8_UNORM and one B8G8R8A8_UNORM; normals are BC5_SNORM (8,527) plus 63 of DXGI format
    31.
  - Inferred: that the view of a loaded DDS uses the resource's own format (no SRV creation code was read). If so, the
    merge mixes linear color with linear tints. No near miss was scored.
- **The verifier's added claims** (numbered as in its structured result; the truncation VERDICT.md numbers AC-E7 is
  under Replacements):
  - AC-E1 (Read): the CME packer's 11 written offsets are exactly the pixel program's reads: +112, +116+4k, +136,
    +140+4k, +168+8k, +208, +212, +216, +220, +224+4c and +240+8c (the caller 0x1429DDB90 also writes +0xA0, read at
    line 320). Its two callers hand the entry to 0x1429E92A0, which uploads 0x120 bytes at index x 288, the stride the
    program uses for the CommonMaterialEntry buffer (line 306).
  - AC-E2 (Read): the defaults used while a texture loads are per slot (above), not one magenta texture.
  - AC-E3 (Read): the TextureReplacement reflection constructor 0x142531790 gives {false, (0, 0, 0, 1)}; under it an
    unset normal replacement would be (-1, -1), because the slot-1 path applies x 2 - 1 and a truncated x 127.
  - AC-E4 (Measured): Enabled-only DIFFs 12,966 (10,718 enabled), 10,592 of them with no color anywhere on their chain;
    dbID 176560 holds the code table's 21 values exactly.
  - AC-E5 (Read): a color-slot replacement constant is R8G8B8A8_UNORM_SRGB, so its authored value is decoded as sRGB
    when sampled.
  - AC-E6 (Read): layer color, normal and scalar samples are SampleBias with the space-3 bias, register (135 + 7k).z,
    only when layer entry +28 bit 1 is set (lines 443-445, 835-837); the mask always takes it (line 737).
  - AC-E7 (Read): the root signature declares s0..s9 (space 2) as a sampler-heap table and s14 to s19 as static
    samplers; the anisotropic order equals the remap order.
  - AC-E8 (Measured), whole-database UV components: Scale 10,070 (9,301 fully authored and not (1, 1), 3,549 with x !=
    y, 402 not exact in binary16); Offset 474 (246 non-zero, 148 not exact in binary16); TextureAddressMode 13,232
    (Clamp 12,999, Mirror 10, Border 3, Wrap 219 (OBJT) plus one Clamp); Channel 1,620 (Two 1,610). Nothing in these
    counts makes the read rules implausible.
- **Open** (the verifier's list):
  1. How the database loader seeds a DIFF component, inherited or default-constructed. It decides the unset replacement
     color: white or black masks, flat or (-1,-1) normals.
  2. The contents of the sampler-heap table s0..s9 (filter and address mode).
  3. The SRV format the engine creates for a loaded DDS.
  4. Whether any default texture can sit at heap index 0.
  5. Which of the 5,569 eligible roots carry blender UV-offset or UV-scale bindings driven by controllers.
  6. Which mesh stream feeds geometry block +8, that is TEXCOORD0.zw.
  7. The per-root counts (3,305; 3,303 / 2; 84 / 10 / 7) (investigator, not re-measured).
- **Later counts** (2026-11-11: a census of the material database, re-counted by an independently written reader;
  it follows SF-E3 and corrects two of its figures):
  - OpacityBlenderUVOffset nodes number 14 and OpacityBlenderUVScale nodes 2, all with LayerIndex 65535. The 16 and 4
    above are the Name and Binding strings of the 8 and 2 DIFF nodes among them, each followed by a DIFF field index.
  - The 12,581 color files are file entries: 12,468 distinct paths plus 113 entries that a second base archive
    repeats.
  - Open item 7 is re-measured and holds: 3,305 roots with an absent upper-layer color, 3,303 of them on a texture
    set and 2 without; 84 masks, 10 colors and 7 normals with an unset replacement color.
  - Open item 5: of the 5,569 roots it names, none carries a blender (mask) UV binding, and one (0x7274) carries a
    layer UV binding that no controller drives.
