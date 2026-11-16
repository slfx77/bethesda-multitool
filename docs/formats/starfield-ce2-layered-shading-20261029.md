# Starfield CE2 layered materials: how the shader mixes layers (2026-10-29)

Lane SF-LAYERS (RE-SF1 redone; the October 13 read was lost). Investigator and independent verifier, then the design and
its review. BMT's implementation is sections 11 (Part A, the stack) and 15 (Part B, the draw). Section 12 records SF-E3
(2026-11-11): layer coordinates, samplers, replacements and absent textures, read in Starfield.exe with an independent
verifier. Section 13 records SF-E4 (2026-11-11): the layer count, the program choice, the single-layer program and
materials that name no color, read the same way. Section 14 records SF-E2a (2026-11-11), the CPU side. Section 16
records two later reads (2026-11-12), SF-PARTB-SIX and SF-MESH-STREAMS: what the game does for the six owner choices
Part B follows, the vertex streams, and the program of category 6, which corrects section 13.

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
  with bit 5) are **Inferred**: the bitcode has no field names. The operators per channel slot are not in doubt. On the
  CPU side the confirmed ParamBool order backs the names: ParamBool 1 (Metal) sets bit 3, 2 (Roughness) bit 4 and 6
  (Ao) bit 5 (Read + Emulated, section 14 row 7); the shader end stays Inferred.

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
- **Read (SF-E4 verifier), not executed:** the SINGLE_LAYER program (retail 0x20000807) carries the same decode for
  layer 0: SF-E4's verifier found its layer-0 code identical to the GBUFFER program's, 223 normalized lines
  (SINGLE_LAYER 317-555 against GBUFFER 408-646; section 13), the tint under +136 bit 0 included. In the reviewer's line
  numbers, it tests bit 0 (listing `r_LayeredMaterial_4_20000807.ll` lines 376-379), applies the same six constants and
  99,999.99 (381-420) and otherwise decodes the RGBA8 word at +140 (423-438). **Reviewer-Read, not verified:** it loads
  +136 at line 286, outside the verifier's range. The authored value that sets +136 bit i is the layer material's
  ParamBool 0 (Read, SF-E2a: section 14 row 17).
- **Designer-Read, not verified:** otherwise the tint is the RGBA8 word at +140 + 4i, R from bits 16 to 23, G 8 to
  15, B 0 to 7, A 24 to 31, each x 1/255. MaterialLayerEntry +28 bit 0 clear multiplies the color texture by the tint
  RGB; set, it is lerp(texture, tint.rgb, tint.a). The verifier's runs used a white tint with +28 = 0, so only the
  multiply branch was executed. For layer 0, SF-E4's verifier Read in both programs R in bits 16-23, A in bits 24-31, x
  1/255, and multiply when +28 bit 0 is clear, else lerp(tex, tint, a), not executed (section 13).
  Read again in category 6's 0x04000806 by SF-TINT-DETAIL's verifier, not executed (section 19): R from bits 16-23, each
  byte / 255 (lines 393-410), the multiply at lines 421-424 and (tint - texel) x a + texel at 426-434; the word is the
  exact sRGB decode of the authored color rounded to a byte, and an sRGB color file's texel, which it meets, is linear
  light (the file is viewed in its own format).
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
- **CPU packing and root defaults.** Read since SF-E2a, with the layer count since SF-E4 (section 13): section 14 states
  which MaterialParamFloat and ParamBool feeds which field, how blender and layer slots are packed, the tint source and
  the normal intensity, and the values an unauthored blender takes. The two points it left open are Read since section
  16: those values are the code root's (O3: the database's roots 2..7 are the code-built roots), and an Enabled-only
  TextureReplacement inherits from its nearest ancestor, else the root table.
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
  StarfieldLayerMergeRulesTests pins the CPU rules to the verifier's model, and a WARP test compares the two. One
  statement departs from the listing: both write the reoriented blend's two normalizations as 1 / sqrt, two
  roundings, where the program has one Rsqrt (`StarfieldLayerMergeRules.Rsqrt`, `SfReoriented`; section 18).
- Drawn since SF-LAYERS Part B (`fbdc9b496`): section 15. The assumptions Part A listed here for Part B are replaced by
  what Part B reads (sections 12 to 14: the game's constants for absent textures, each layer's normal intensity) and
  by the approximations section 15 states (no detail mask, BMT's forward lighting, among them).

## 12. Coordinates, samplers, replacements and absent textures (Read, Emulated, Measured)

Lane SF-E3 (2026-11-11) answers what sections 7, 9 and 11 assumed or left open: how a layer gets its texture coordinates
and sampler, what a replacement, an unset replacement color and an absent slot become, whether a mask's coordinates can
be animated, and in which space the layer colors mix. It read Starfield.exe (SHA-256 7e9adb14...9d28) and the retail
programs of section 1. An independent verifier, whose verdict binds, reproduced the pixel program pin 8903b289 and the
material database pin dffdfff8 with its own readers; its verdict is settled-in-part. Only what it confirmed is stated as
fact, each row with its label word for word; a PARTIAL row only in its confirmed part. Shader lines are in the
verifier's listing of the GBUFFER 0x807 pixel program (`ps/LayeredMaterial_4_807.ll`); CME is CommonMaterialEntry. BMT
draws by these rules since Part B (section 15). Category 6 draws StandardMaterial 0x806 (section 16), whose code
matches 0x807's on 1,513 of 1,571 normalized lines; the listings here are 0x807's. Section 18 reads the same rules
in 0x806 and in StandardMaterial's vertex program 947082cf, with their own line numbers.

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
  Read; the stream's identity Inferred here, Read in section 16 (stream type 3, the `.mesh` file's second UV array).
  - The pixel program indexes the pair {x, z} / {y, w} by those bits. The vertex program (its listing lines 288-291,
    405-470) fills .xy from the half2 stream at geometry block +4 and .zw from the one at +8. VertexUVChannel is One 0
    and Two 1 (0x140224E61, 0x140224E89); the packer ORs the channel byte in through `[r15+0x10] << r12d`.
  - Inferred here: that the +8 stream is the mesh's second UV set. Read in section 16: it is stream type 3 (slot 2), the
    `.mesh` file's second UV array, and a `.mesh` file or inline NIF geometry without one reads the default (0, 1).
    Measured: 1,610 Channel components in the whole database are DIFFs to Two, a count of components, not of drawn
    layers.
  - Read in category 6's own programs (SF-VS-STANDARD, section 18): 0x806 switches layer 0 on +112 bit 0, layer i
    on +112 bit i and the mask of blender slot c = i - 1 on +216 bit c, as above. Added: the detail mask has its own
    switch, the CME +48 word (nonzero selects .zw). StandardMaterial's vertex program 947082cf fills .zw from the +8
    stream exactly as 06abca93 does.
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
  loader Open here, Read in section 16: the inherit reading holds. Here the inherit reading was favored by Measured
  plausibility (1,027 normals would read (-1,-1)).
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
  - Open here, Read in section 16: the loader seeds such a DIFF from a copy of the nearest ancestor's component (the
    code roots included), else a default-constructed one, and reads the DIFF over it; every rootless replacement DIFF
    sits on a code root that sets the slot. Default-constructed, the 1,027 normal replacements would have read (-1, -1)
    and 3,987 slot-2 and slot-5 replacements 0 where the root says 1, and a mask 0; inherited, as the game does, they
    read a flat normal and white, and a mask white. No near miss was scored here: this was the verdict's weakest link.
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
  vertex tints are linear. Label: Read; Measured; loaded view Inferred here, Read and Emulated in section 19.
  - Read: the generated color constants use code 0x28, DXGI 29 (R8G8B8A8_UNORM_SRGB); the program feeds the sample
    straight into tint x texel or the lerp (lines 457-461, 541-556); the vertex tint goes through the section 7
    polynomial (lines 472-511); the constant tint is decoded from sRGB on the CPU (an earlier verifier's read).
  - Measured (13 archives): the `_color` files are BC1_UNORM_SRGB 11,974, R8G8B8A8_UNORM_SRGB 346, BC7_UNORM 258,
    BC7_UNORM_SRGB 1, one R8G8B8A8_UNORM and one B8G8R8A8_UNORM; normals are BC5_SNORM (8,527) plus 63 of DXGI format
    31.
  - Inferred here: that the view of a loaded DDS uses the resource's own format (no SRV creation code was read). Read
    and Emulated in section 19: a new material texture is a typeless resource viewed in the file's own format, so an
    sRGB color file samples linear light and the merge mixes linear color with linear tints (a request that carries an
    existing resource is Open there). No near miss was scored here.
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
  1. How the database loader seeds a DIFF component, inherited or default-constructed: Read in section 16, inherited
     (the nearest ancestor's copy, the code roots included). So unset replacement masks are white and normals flat.
  2. The contents of the sampler-heap table s0..s9 (filter and address mode).
  3. The SRV format the engine creates for a loaded DDS: Read and Emulated in section 19 (the file's own format on a
     typeless resource; a request that carries an existing resource is Open).
  4. Whether any default texture can sit at heap index 0.
  5. Which of the 5,569 eligible roots carry blender UV-offset or UV-scale bindings driven by controllers.
  6. Which mesh stream feeds geometry block +8, that is TEXCOORD0.zw: Read in section 16 (stream type 3, the `.mesh`
     file's second UV array; (0, 1) where a `.mesh` file or inline geometry has none).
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

## 13. Layer count, program choice and materials without a color (Read, Measured, Inferred)

Lane SF-E4 (2026-11-11) answers what decides how many layers the game draws, which program draws them, whether the
single-layer program treats layer 0 as the layered program does, and what a material that names no color becomes. It
read Starfield.exe, the retail programs of section 1 and the material database. An independent verifier, whose verdict
binds, checked the pins with its own scripts: the material database dffdfff8...ad1d, 105,037,616 bytes, and the programs
8903b289 (0x807), 9972bf33 (0x20000807) and 06abca93 (VS), whose SF-E3 listings it read without changing them (listing
lines below are the 0x807 listing's unless named). Its verdict is settled-in-part. Only what it confirmed is stated as
fact, with its label as the verdict gives it; a PARTIAL row only in its confirmed part; what it did not check is said to
be not checked. CME is CommonMaterialEntry and MBE MaterialBlenderEntry. BMT draws by the count below since Part B
(section 15) and keeps today's look on a count-1 stack (`one-layer:`). Section 16 corrects the program: category 6
draws StandardMaterial 0x806 and 0x04000806, not LayeredMaterial 0x807 and 0x20000807; the statements below say
where.

- **Executable.** Starfield.exe, SHA-256 `7e9adb1414a8e1b325e5e1f097b9b17b78deb7eebeda37a333351a43a60f9d28`
  (7e9adb14...9d28, the executable section 12 read); the verifier checked the mapping at 0x14022527B, which loads
  "BSMaterial::BlendMode".
- **Variant numbers.** In "_4_807", the 4 is the package stage and 0x807 the permutation id (technique byte 7, pass bits
  from 8 up). No id carries a layer count. Technique 7 (LayeredMaterial) of the retail package has 54 pixel programs
  over 55 rows and 39 vertex programs over 62 rows (the verifier's index walk and the investigator's); 0x807 and
  0x20000807 use the same VS, 06abca93. Label: CONFIRMED (Read, Measured); the pass and feature names (DEPTH, DITHER,
  THIN) are Inferred.
  - CPU: 0x1429E1280 sets bit 0x19, bit 26, bit 27, bit 29 and bit 32 and ORs in 0x807 for pass 4; it ORs 0x207/0x607,
    0x407, 0xC07, 0x40A07, 0xE07 and 0x1007 for the other passes.
  - Near miss: "4 layers" or "one variant per layer count": no 2- or 3-layer id exists.
- **The count.** n = min(CME +0x6C & 15, 5). CME +0x6C = min(+0x38A, 5); +0x38A = min(L, B+1, 4), where L counts layers
  with a nonzero MaterialID and B counts nonempty BlenderIDs. Label: CONFIRMED (Read); the Measured exceptions are the
  verifier's, corrected from the investigator's.
  - Program: n = UMin(CME +108 & 15, 5), and the loop is entered when n > 1 (listing 644-649). In category 6's 0x806 the
    cap is UMin(.., 4) (section 16); +0x38A is at most 4, so n is the same.
  - CPU: both packer callers write `+0x6C & 15 = min(+0x38A, 5)` (0x1429DDC4A..0x1429DDC65, 0x1429EFC6E..0x1429EFC95).
    +0x38A is copied from desc +0x10B4 (0x142905B30). The layer reader 0x1429001B0 increments +0x10B4 for each LayerID
    slot 0..4 whose layer has a nonzero MaterialID (0x14290029D, 0x1429002A3) and tests nothing else. The blender reader
    increments +0x10B5 for each nonzero BlenderID slot 0..3 (0x1429006DD, 0x1429006E3, loop bound 0x142900CD2).
    0x142901360 cuts the count to min(L, B+1, 4) (0x1429013E7..0x14290140C).
  - Type globals: "Layer" is 0x1461FA274 and "Material" is 0x1461FA260 (registered at 0x1424D217D and 0x1424D21AB), the
    ids the getters 0x1424E0900 and 0x142535A40 use.
  - Measured (the census below; two programs): n equals the model's number except on 12 roots. Two are 0x10A and 0x6727
    (L 1, B 1, n 1); 10 are BaseMaterial roots with no layer at all (n 0: 0x98F, 0x12C9, 0x16F4, 0x25B3, 0x40E3, 0x7D64,
    0x974D, 0x9776, 0xAD10, 0xB765). A third program finds the slot 1 layer of 0x10A and 0x6727 with MaterialID 0. The
    verifier's correction: the investigator counted 7. The investigator's "five BaseMaterial roots with two layers and
    no blender" draw n = 1, which equals BaseMaterial's expected count, so they are not exceptions.
  - Read (the verifier's added claim 1): the count rule counts by LayerID slot, but per-layer data is stored by slot
    index (r15 = desc + slot x 0x260 at 0x14290036E), and the builder walks 0..count-1. A root with an empty slot before
    a filled one would pack the wrong layer. Measured (two programs): no category-6 root has one.
  - Near miss: "counts layers with content", refuted: 0x2AA7's layer 1 has no texture, color or tint authored, and it
    counts.
- **Program choice.** The ShaderModel name gives category 6 for 1-4LayerStandard, Terrain1Layer and BaseMaterial.
  Corrected by section 16: category 6 writes key type 6 and draws technique 6, StandardMaterial; a count of exactly 1
  gives 0x04000806, any other count 0x806 (SF-E4 wrote 0x20000807 (SINGLE_LAYER) and 0x807, the LayeredMaterial ids that
  key type 7 draws). The category and the count-1 key bit stand as the verifier confirmed them. Label: CONFIRMED (Read).
  The verifier compared no other ShaderModel name; section 16 reads all 21.
  - CPU: 0x1429094E0 maps the ShaderModel name to a category; for these six names the string globals
    0x14852E680/690/6A0/6B0/6C0/710 lead to `mov esi,6`. Jump table 0x14290A9A0: category 6 goes to 0x14290A437, then
    0x142901360, then the builder at 0x14290A8D6 with desc = rbp+0x40. 0x142901360 sets key byte 2 bit 0x40 exactly when
    the cut count is 1 (0x142901493..0x1429014D6). 0x1429E1EE0 dispatches to 0x1429E1280 at 0x1429E22CC. In pass 4,
    0x1429E1497 `test r8b,0x40` then `bts r9,0x1D` gives 0x20000807; otherwise the id is 0x807.
    Corrected by section 16: 0x1429E1280 is the program choice of key type 7 (LayeredMaterial). Key type 6 goes through
    table 0x1429E2508 to 0x1429E1790 (technique 6), which in pass 4 gives 0x806 and sets bit 26 when key byte 2 has 0x40
    (0x1429E18F9..0x1429E1921): 0x04000806.
  - The verifier's correction: in 0x1429E3420 the key is read at object +0x330/+0x338/+0x33A (0x1429E3541..0x1429E3567),
    the same frame offsets the builder writes (0x142905AFA..0x142905B29, rbp+0x330/0x338/0x33A); the investigator's
    "+0x310" counts from the sub-object at rbp+0x20.
  - Measured: 0x10A and 0x6727 are 2LayerStandard roots that draw the single-layer program (0x04000806, section 16).
    Near miss: "the model name sets the count", refuted by them.
- **The single-layer program.** LayeredMaterial 0x20000807, chosen by key bit 0x40 (count 1), with the same VS. Its
  layer-0 code equals the GBUFFER layer-0 code: 223 normalized lines are identical, from the channel select to the
  merge, including all 5 SampleBias samples. Label: CONFIRMED (Read). This comparison was made against the wrong program
  for category 6, whose count-1 materials draw StandardMaterial 0x04000806 (section 16). Redone against it in section 16
  (checked): 0x04000806 lies in 0x806 line for line (411 of 411) and shares its layer-0 sampling, UV and tint code with
  0x20000807 (381 lines in common), so what this bullet states about layer 0 holds for category 6 too.
  - That covers the TEXCOORD .xy/.zw choice by +112 bit 0; FMad(u, h(+168 high), h(+172 high)) and FMad(v, low halves);
    the sampler s(5 + (+208 & 3)) for color and normal and s((2958.z ? 5 : 2) + field) for the scalars; the bias only
    under entry +28 bit 1; the tint, either the vertex polynomial under +136 bit 0 or the +140 word (R in bits 16-23, A
    in bits 24-31, x 1/255); multiply when +28 bit 0 is clear, else lerp(tex, tint, a); and no decode after the color
    sample.
  - The only difference is that SINGLE_LAYER rebuilds the normal (Dot2) where GBUFFER enters the UMin loop. Added:
    GBUFFER samples the detail mask before layer 0 and SINGLE_LAYER does not; this affects only blenders. Evidence: the
    verifier's layer0_compare.txt, GBUFFER lines 408-646 against SINGLE_LAYER 317-555 (the investigator's normalization
    found 207 identical lines); the single-layer listing's lines 313-457 show the reads.
  - Not checked by the verifier: that the +140 tint is decoded from sRGB on the CPU (it rests on SF-E2A). Read in
    section 19: the exact decode rounded to a byte; the DDS view format is the file's own (Read and Emulated there), and
    0x04000806 multiplies or lerps the texel as viewed (linear for an sRGB file) with the word / 255, with no encode
    before the target.
  - Near miss: "another family, untiled, display-space", refuted by technique byte 7 and the identical code.
- **Tests before mixing layer i.** Shader: the loop bound; MBE +20 & 59 == 0 skips the blender (listing 684-686); a mask
  heap index of 0 gives m = 0 (phi at line 742); the mode switch; a texture heap index of 0 samples 0. There is no
  presence bit and no enable word. Label: PARTIAL: the shader end CONFIRMED (Read); the CPU end NOT CHECKED by the
  verifier, which relies on the SF-E2A verdict for it: the packer's zero fill after the count (0x1429EF1D0, 0x1429EF340)
  and the MBE writer 0x1429E7F60.
  - Near miss: "a weight of 0 marks a layer absent": nothing in the program tests it.
- **The black class (0x2AA7 Shotty_Suppressor, 0x340D StarbornTempleRings02).** Count 2, program 0x806 (section 16;
  SF-E4 wrote 0x807), albedo 0 everywhere, base normal kept exactly, +8 = 0, +12 = 0, +16 = 1. Label: CONFIRMED
  conditional on O3 (Inferred, strengthened here): the program and CPU rules are Read, the inputs Measured, and the
  unauthored blender values depend on O3, that the database's roots 2..7 are the roots the code creates. O3 is Read in
  section 16, where both blenders' chains end at code root 3: the class draws black.
  - Layer 1's color is the black constant from the texture-set table, O3-independent (SF-E3). The tint is root (1,1,1,0)
    Lerp, so the color is 0. Blender: authored Linear and ParamBool 4 = true; the rest come from the code root
    (intensity 1.0, bools 0-3 and 6 true, bool 5 and 7 false, so channels 63, flags 0) with a white mask. So k = 1 and
    albedo = 0 everywhere. RNM over a flat layer normal returns the base normal exactly. The +8 and +12 channels become
    0 and +16 becomes 1.
  - Measured (the verifier's cdb_dump.txt): 0x2AA7: BlenderID[0] 0x22333 (Linear, ParamBool[4] true) over 0xBF0A
    (PositionContrast, ParamBool[4] false) over 0x3. LayerID[1] 0x22335 ("Layers") has MaterialID 0x5E938 (owns nothing;
    base 0xBF15, whose TextureSetID is 0xBF16, owns only a name) and an explicit UVStreamID 0. 0x340D: BlenderID 0x2665E
    has the same two authored values over 0xBF0A. LayerID[1] 0x26660 has MaterialID 0x2666A with TextureSet 0x2666C over
    0xBF16, owning no file. Objects 0x2..0x7 own no component. The verifier also dumped 0x293D, 0x1E79, 0x218, 0x2649,
    0x2AAF, 0x3530, 0x3BDF, 0x4122, 0x52E, 0x4233, 0xB329.
  - O3 (PARTIAL, strengthened here; Read in section 16: the loader matches the stored dbIDs 2..7 to the code roots by
    persistent id and never allocates them). Read: MaterialDB's component database is constructed with start id 1
    (0x1424D1F8D `mov
    [rsp+0x40],1`, then 0x1424D1FA6 calls 0x1424059F0, which stores [r14] into +0x458 at 0x142406120..0x142406123). The
    allocator returns the value before the increment (0x142406243 `lock xadd [rdi+0x458],esi` then `mov [r14],esi`),
    after an empty-free-list check. MaterialDB and the six roots are created in order through 0x1424CD4A0, which calls
    0x1424061E0. So MaterialDB gets 1 and Materials..LayeredMaterials get 2..7, exactly the database ids (no id 1 in the
    database).
  - Still unread here: (i) that nothing allocates between 0x1424D1FA6 and 0x1424D22E7 (calls 0x1427BAAA0 and
    0x14251E9F0) or inside the vtable call at 0x1424D24D3; (ii) how the database loader maps stored dbIDs to runtime
    objects. Code-derived objects get fresh ids (0x1424CD570 calls 0x1424061E0), so the loader must keep or remap ids.
    (ii) is Read in section 16: an object whose HasData byte is 0 (exactly dbIDs 2..7) is only looked up by its
    persistent id, the CRC-32s of the code root's path (directory, stem and extension hashed apart), and never
    allocated.
  - Root values (Read in 0x1424D1EC0): Blenders root floats 0..4 = (0, 0.05, 0.5, 1.0, 1.0) (0x144F05D00 plus
    0x144F044E8); bools = 1,1,1,1,1,0,1,0 (0x1424D291F..0x1424D2927); mode setter byte 1 (0x1424D2876). Materials root
    color (1,1,1,0) (0x144B086B0). Layers root ids 0 (0x1424D2AAC, 0x1424D2ABF).
  - The rival, that layer 1 is not merged, needs the database's roots 2..7 to be separate objects from the code roots;
    then the authored bool 4 alone gives channels 4, and 4 & 59 = 0, so the blender would be skipped. Refuted in section
    16: the loader never allocates those roots, and every component starts as a copy of its nearest ancestor's. Here it
    was not refuted: its consequence (about 18,000 of 18,222 blenders blend nothing, the investigator's estimate) was
    implausible, but implausible is not proof; the database loader's object creation, which section 16 reads, settled
    it.
  - Measured (the verifier's added claims 3 and 4): 0x2AA7's layer 1 object is 0x22335, named "Layers" (the root's
    name), with UVStreamID explicitly 0. 0x340D's layer 1 object reuses the layer-0 object's name. Both look like
    unconfigured duplicates; the authors nevertheless set the blender to Linear with AdditiveNormal. The medium LOD
    material of 0x2AA7 (0x22336) also names no color. Over category-6 roots with a LOD0 material: path/path 1,252,
    path/none 43, repl/repl 160, none/none 65 (lod_census.txt, one program); this is not a broad pattern.
- **A material that names no color.** It is drawn: the category-6 path never reads a color slot. The base color is the
  tint over the black constant (texture set present) or over white (none). Label: PARTIAL: the rule CONFIRMED (Read);
  the counts corrected; draw-side culling Open.
  - CPU: the only early exit of 0x142909E00 is 0x142909F22, taken when 0x14290CA80 returns other than 1 (not read here;
    Read in section 16: 0x14290CA80 is the material cache acquire, and a result other than 1 hands back the cached
    object, so it is no cull); 0x142901360 reads no color.
  - 0x218, 0x1E79 and 0x293D are black. 0x2649 is (16, 51, 255)/255 = (0.0627, 0.2, 1.0) from layer 2's alpha-255 tint,
    under O3.
  - Measured (the verifier's census.txt, one program; a root names no color when it has no path and no enabled
    replacement): of 11,852 n = 1 roots, 150 name no layer-0 color. 101 are black (63 1LayerStandard, 22 Terrain1Layer,
    16 BaseMaterial) and 49 are tinted (43 1LayerStandard, 6 BaseMaterial). The verifier's correction: the investigator
    reported 154, with 20 BaseMaterial black.
  - Near miss: "the game skips them": no such test in the build path.
- **Other routes to visible or black.** GBUFFER has no alpha test (ALPHATEST only in other passes); category 6 never
  gets EMISSIVE, TRANSLUCENCY or HAIR; root ParamBool 0 gives TWOSIDED. Label: CONFIRMED (Read). The pass tests below
  were read in 0x1429E1280, the program choice of key type 7; category 6's key type 6 goes to 0x1429E1790 (section 16),
  where they were not re-read.
  - AlphaSettings sets desc +0x1060 bit 0 (0x14290A383), which becomes key byte 8 bit 0. Pass 4 never tests it, so
    GBUFFER has no alpha test; pass 0 adds 0x20000. For category 6, key byte 0 is 0 and key byte 2 bits 0x01 and 0x08
    are never set, so there is no TRANSLUCENCY, HAIR or EMISSIVE GBUFFER program. Root ParamBool 0 (getter 0x1424E3680,
    slot 0) gives key bit 0x02, and so TWOSIDED.
  - Added: key byte 8 bit 1 would make pass 4 return no program (0x1429E1442 leads to r10 = 0). The category-6 path
    clears it (0x14290A1C8 `and al,0xfc`) and nothing in that path sets it.
  - Near miss: "an emissive route lights the black object": not through the GBUFFER family.
- **Count 0** (the verifier's added claim 2, Measured, two programs). 10 category-6 BaseMaterial file roots have no
  layer (count 0). They draw 0x806 (section 16; SF-E4 wrote 0x807) with CME count 0. What a count of 0 does (the
  readiness helper 0x142900100) is Open.
- **BMT's census count.** Part B draws the game's count (section 15). Part A's DrawnCount, min(L & 15, 5) over the
  contiguous slots, is a census figure and not the game's count: computed from that rule by a third program, it is 2
  where the game gives 1 on 0x10A and 0x6727 (slot 1's layer has no material) and on the BaseMaterial roots 0x35B3,
  0x549E and 0x5DAC (two layers, no blender). Those
  three are the ones it walked of the five BaseMaterial roots it lists with more material layers than blenders + 1;
  0x8F5B and 0xACC2 were not walked. Measured, one program.
- **The verifier's corrections**, each stated above: the count exceptions are 12, not 7; the single-layer roots that
  name no color are 150, not 154; the key is read at +0x330/+0x338/+0x33A, not +0x310; the pass and feature names are
  Inferred. Its added claims 1 to 4 and the key byte 8 bit 1 claim are stated above too.
- **Corrected by section 16** (SF-PARTB-SIX's verifier, checked against this section): the program. Category 6 draws
  StandardMaterial 0x806, and 0x04000806 for a count of 1, not LayeredMaterial 0x807 and 0x20000807. Of the checks
  above, the single-layer comparison was made against the wrong program (redone in section 16: what it states about
  layer 0 holds for 0x04000806), and the pass tests of "Other routes" were read in the type-7 program choice
  0x1429E1280. The count rule, the black class, the no-color rule and the rest stand as the verifier confirmed them; O3
  and the meaning of 0x14290CA80's result are Read there.

Census of the category-6 roots (Measured; the verifier's census.txt, reproduced by a second program): of 48,755 `.mat`
file roots (48,749 outside the layered root directory, the count of section 10, plus 6 inside it), 17,677 are category-6
roots. The 12 exceptions are the same in both; a third program also gives 0x10A and 0x6727 a count of 1. The count n by
ShaderModel:

| ShaderModel | n | Roots |
| --- | --- | --- |
| 1LayerStandard | 1 | 9,661 |
| 2LayerStandard | 1 | 2 |
| 2LayerStandard | 2 | 2,342 |
| 3LayerStandard | 3 | 867 |
| 4LayerStandard | 4 | 2,606 |
| BaseMaterial | 0 | 10 |
| BaseMaterial | 1 | 1,803 |
| Terrain1Layer | 1 | 386 |

- **Not settled** (the verdict's Open list and what the verifier did not check):
  1. O3's loader mapping (the weakest link): Read in section 16 (dbIDs 2..7 are the code roots, matched by persistent
     id). Not read: the calls 0x1427BAAA0, 0x14251E9F0 and the vtable call at 0x1424D24D3.
  2. NOT CHECKED: the packer's zero fill (0x1429EF1D0, 0x1429EF340) and the MBE writer 0x1429E7F60.
  3. NOT CHECKED here: the CPU sRGB decode of the +140 tint (it rests on SF-E2A). Read in section 19 (the pow Emulated,
     the rounding mode Assumed).
  4. The meaning of 0x14290CA80's result (the only early exit of 0x142909E00): Read in section 16 (the material cache
     acquire and its states). Any draw-side culling stays Open.
  5. What a count of 0 does (10 layerless BaseMaterial roots; readiness helper 0x142900100).
  6. The SRV format of a loaded DDS (SF-E3 Open 3): Read and Emulated in section 19 (a request that carries an existing
     resource is Open).
  7. The names of the +8, +12 and +16 scalar channels.
  8. What ShaderModel names other than the six of category 6 give (not compared by the verifier): Read in section 16
     (0x1429094E0 maps 21 names; plants are category 8, body skin category 0).

## 14. The CPU side (SF-E2a, read)

Lane SF-E2a (2026-11-11) read in Starfield.exe 1.16.244.0 (SHA-256 7e9adb14...9d28) and CreationKit.exe
(ed54e490...4020) how the CPU turns a material's authored blender and layer values into the entries the programs of
sections 4 to 7 read.
An independent verifier, whose verdict binds, re-read every row and emulated rows 1, 2 and 7 on the game's bytes; its
verdict is settled-in-part. MBE is the 32-byte MaterialBlenderEntry, CME the CommonMaterialEntry, "root" the Blenders
root object the code creates (0x1424D1EC0). Labels are the verdict's; where a later lane (SF-E3, section 12; SF-E4,
section 13; SF-PARTB-SIX, section 16) read more, the row says so.

| # | Shader input | Source and transform | Unauthored value | Label and addresses |
| --- | --- | --- | --- | --- |
| 1 | MBE +0 bit 0 (vertex-color flag) | ParamBool 5 (VertexAlpha; CK UseVertexColor) != 0 | root false | Read + Emulated 4 of 4: 0x142900A07, writer 0x1429E7FC4..0x1429E7FCA |
| 2 | MBE +0 bit 1 (detail-mask flag) | ParamBool 7 (BlendUseDualBlendMask; CK UseDetailBlendMask) != 0 | root false | Read + Emulated: 0x142900A4C, writer 0x1429E7FB7..0x1429E7FBF |
| 3 | MBE +4 operator | the BlendModeComponent ordinal (section 8); a stored Height 0 becomes Linear 1 | Linear | Read: 0x142900AD5..0x142900AD9, root setter 0x142539D00, writer 0x1429E7FD0 |
| 4 | MBE +8 mask | MRTextureFile slot 0; an absent path or a failed load binds a generated 4 x 4 RGBA8 constant in the TextureReplacement color when it is enabled, else white (mask.r 1, so m = intensity) | white | Read: 0x142905770, 0x142905A3A ('NEGT'), 0x142905550, 0x142905672; a non-white replacement's channel order was Inferred here and is Read in SF-E3 (section 12: the mask reads the authored R, rounded) |
| 5 | MBE +12 intensity | MaterialParamFloat 4 (MaskIntensity), raw | root 1.0 | Read: 0x1429008B5, writer 0x1429E7FE8 |
| 6 | MBE +16 | the ColorChannelTypeComponent byte; no program reads it | Red 0 | Read: 0x1429E7FD8 |
| 7 | MBE +20 channel bits | ParamBool 0, 3, 4, 1, 2, 6 to bits 0..5 (albedo, normal, additive normal, metal, roughness, AO) | root 63 | Read + Emulated: 0x142900AE1..0x142900C6D; the rule matches 64 of 64 inputs on the game's bytes, the rival "bool k to bit k" 8 of 64 |
| 8 | MBE +24 P | MaterialParamFloat 2 (PositionBlend), raw | root 0.5 | Read: 0x14290097D, writer 0x1429E7FF3 |
| 9 | MBE +28 C | MaterialParamFloat 3 (ContrastBlend), raw; the CK displays 1 - value | root 1.0 | Read: 0x1429009C1; CK `vsubss` at 0x14089ECB8 |
| 10 | none | MaterialParamFloat 0 and 1 (the height pair) are never uploaded | root 0, 0.05 | Read for the GPU writer (0x1429E7F60 reads MB +0x34 and +0x38 only); other CPU readers not searched |
| 11 | CME +212 field 2c (vertex channel of layer c + 1) | the ColorChannelType of blender c, shifted 2c | 0 (Red) | Read: packer 0x1429EF2F8..0x1429EF302 |
| 12 | CME +220 field 2c (mask sampler) | the blender UV stream's TextureAddressMode, remapped 0 to 0, 1 to 2, 2 to 1, other to 0 | 0 | Read: 0x142907FB8..0x142907FEE, 0x1429EF305..0x1429EF30B |
| 13 | CME +224 + 4c (slot array) | the GPU index of blender c; -1 becomes 0; c >= count gives 0 | entry 0 | Read: 0x1429EF245..0x1429EF258, tail 0x1429EF340..0x1429EF350, builder 0x142905BC0..0x142905C04 |
| 14 | CME +216 bit c, +240 + 8c (mask UV) | the UVStream's Channel, Scale and Offset | scale (1, 1), offset (0, 0), channel One | the inputs (0x142907ED0) and the init (0x144F05490) Read; the packing PARTIAL here, Read on both ends and Emulated in SF-E3 (section 12) |
| 15 | layer entry +32 (normal intensity) | the layer material's TextureSet MaterialParamFloat 0, clamped to [0, 1] | 1.0 (also without a TextureSetID) | Read: 0x14290042C..0x142900483, init 0x14290CD35, writer 0x1429E7EAF |
| 16 | CME +140 + 4k (layer tint) | the layer material's Color: rgb decoded from sRGB on the CPU, alpha raw, clamp, x 255, BGRA | root (1, 1, 1, 0) | Read: 0x1429002D5..0x142900383 (lane mask 0x144A47570), packer 0x1429EF16C..0x1429EF1A7 |
| 17 | CME +136 bit k (tint source) | the layer material's ParamBool 0 | root false | Read: 0x1429003F1, packer 0x1429EF173..0x1429EF1A7 |
| 18 | an empty BlenderID slot inside the count (a gap) | the descriptor keeps its initial values: Additive, channels 0x3B, intensity 1, P = C = 0, the vertex flag on with channel Red, a white mask; the last set slot is dropped | n/a | Read: init 0x142909F61..0x142909FAB; the vertex flag is the verifier's correction (AC4) |
| 19 | every unauthored default | rests on the code root `Data\Materials\Layered\Root\Blenders.mat` being what the database's dbID 3 chains reach | n/a | the path Read (format `%s%s\%s.mat`, 0x1424D1B85..0x1424D1B9B, AC3); the binding Inferred (O3) here, strengthened by SF-E4 (section 13), Read in SF-PARTB-SIX (section 16: dbID 3 is the code root, matched by persistent id) |

- Table (A), the CreationKit BlenderView property order, is refuted: the CK registration binds view offsets, not slots,
  and both executables read literal slot numbers with equal enum ordinals (AC2; Starfield.exe BlendParamFloatType at
  0x14022033B, BlendParamBoolType at 0x1402207FB).
- **R-1** (Designer-Read, the investigator's listing of 0x142909E00, lines 85..99). The gap descriptor's 0x60 bytes are
  zeroed by three `vmovups` at 0x142909F65..0x142909F6F before the stores, so desc +0x47 (the detail flag) is 0: the
  gap blender's flags word is 1; desc +0x3E (the channel) is 0, Red. Consistent with row 18.
- **R-2** (Designer-Read, the verifier's listing of 0x1429001B0, lines 61..83). Row 16's decode compares
  `0.04045 < x` (`vcmpltps` at 0x142900308: the linear branch when x equals 0.04045), raises ((x + 0.055) x 0.9478673)
  to 2.4 through the call 0x14374DD60 (its precision unread here; Emulated in section 19: exact on the retail data),
  multiplies the linear branch by 0.07739938, clamps to [0, 1] before and after, multiplies by 255, converts with
  `vcvtps2dq` (0x142900361: round to nearest even under the default MXCSR, Assumed) and packs with saturation.
- **Open** (the verdict's list, with what later lanes settled):
  1. O1, the content of GPU entry 0, which a layer past the blender count would read. Moot for category 6: the CPU cuts
     the count to min(L, B + 1, 4) (SF-E4, section 13), so no such layer is drawn.
  2. O2, the global texture bound while a texture loads. Read in SF-E3: per-slot defaults (section 12).
  3. O3, that the database loader binds dbID 3 to the code-created root. The path is Read (AC3); the binding, Inferred
     and strengthened by SF-E4 (section 13), is Read in SF-PARTB-SIX (section 16): dbIDs 2..7 are the code roots.
  4. O4, the CK's own root defaults (the CK view's pre-fill values are overwritten by getter results: AC7).
  5. O5, the internals of 0x1429DB0C0. Read in SF-E3: binary16 halves (section 12).
  6. O6, the root's MRTextureFile value: set from the empty static string through 0x142539EA0 (Inferred empty).
  7. O7, the +0x249 descriptor write: no reader found. AC5 narrows it: a CharacterCombine blender's channel byte reaches
     the layer writer 0x1429E7C10, whose bits 0x1, 0x8 and 0x10 swap the layer's textures for ones at layer +0xD0,
     +0xE0 and +0xD8 (0x1429E7DDD..0x1429E7E91); the swapped textures are not identified.
  8. O8, the gap census (one root, 0xB09): the investigator's count, not re-measured by the verifier.
  9. The format code 0x24 and a non-white replacement's channel order: Read in SF-E3 (section 12).
  10. E6 and E7 (the investigator's database counts) were not re-measured by the verifier; the census below
      re-measured E7's figure.
- **Census** (the material database of section 10, BMT's inheritance rules). Under the getter fallbacks (unset fields
  0, so intensity 0 and channels 0) 18,073 of the 18,222 read blenders blend nothing (channel bits & 59 = 0) and 13,722
  read layers get normal intensity 0; under the root values 138 blend nothing (Linear 61, PositionContrast 54,
  CharacterCombine 16, Additive 7) and no layer gets 0 (Measured and verified; the investigator's 18,074 of 18,223
  counts 0xB09's dropped slot-1 blender). 104 read slots in 67 roots lie past the blender count (Measured and
  verified); one root has a true gap (0xB09). These count Part A's authored slots (section 10); under the game's count
  (section 13) descriptor 0 of 0x10A, 0x6727 and 0x92BE is not read, so the first two figures may move by up to 3. The
  verifier's placement counts: floats 2 (P) and 3 (C) are authored 3,199 and 9,052 times on PositionContrast; float 4
  (intensity) on every mode (PositionContrast 5,570, CharacterCombine 475, Linear 288, unauthored mode 150, Additive
  24, Skin 6); bool 5 (the vertex flag) is true 2,061 times and false 99 times; bool 4 (additive normal) true 9,455
  times and false 6,343; floats 0 and 1 (6,886 and 6,891 authored, the constant 0.5, PositionContrast only) are the
  height pair, never uploaded.

## 15. BMT (SF-LAYERS Part B)

BMT draws the upper layers of Starfield's 2-, 3- and 4-layer standard materials by the rules of sections 4 to 7 and 12
to 14 (Part A's merge and the three CPU-side reads): in the world view (Explore > Maps) since `fbdc9b496` (its use of
the layer shader not yet seen in a run), and in Model Tools, Explore > Assets (preview and thumbnails) and render model
since `2feedf974` (upper layers shown in a render model picture: the neon cap's size and direction). In the integrator's
seven paired windowless render model captures at 1920 x 1920, from a build before the fix and the integration candidate
committed as `2feedf974` (Measured with the package's d2_compare.py under its unchanged thresholds;
docs/complexity/sf-terrain-20261112.json and its comparison receipt), the neon cap changed by at least 8 steps on every
covered pixel (share 1.0) toward its upper layer's tinted mean (direction cosine 0.9977), the cave rock (0.92 of its
pixels by at least 6 steps), the asteroid and the veiny rock (0.99 each by at least 8) changed, which can include
base-layer effects, the floor passed both of its clauses (0.25 of its pixels changed by at least 3 steps and 0.75 stayed
within one: a partial change of the predicted size, not its place), and the wire and the spare stayed within one step on
every pixel; before-and-after pictures establish neither the game's look nor correct spatial weighting, the logs settle
the program choice only for these seven one-part models, and the GUI views and their thumbnail cache were not part of
the run. Before `2feedf974` those three drew no stack (the Route bullet below). Nothing here is parity with the game:
the light, the samplers and the cases below are BMT's, and the six choices it follows were BMT's own recommendations
when it was built; the owner asked that each be read from the game. Section 16 reads what the game does for each: 8.1 a
(choice 1), 8.8 (choice 5) and 8.10 (choice 7) match the game; 8.6 (choice 4) draws the core list, so body skin is not
drawn, and plants draw standing still since `12eb562b2` (the owner's answer of November 13): the game moves their
positions in the wind (Read; section 17) and BMT draws the stored mesh. Since `69fc14d0c` (SF-LAYERS part-b2) 8.9
(choice 6) and 8.4 (choice 3) follow the game's reads: a
mesh without vertex colors draws its stack with white paint, and a layer or mask on channel Two of a mesh without the
second UV set samples the game's constant (0, 1); a mesh that has the set still keeps the base layer, because BMT does
not carry the set yet (a stated difference, section 16). In the integrator's five paired windowless render model
captures at 1920 x 1920, from a build before the change and the integration candidate committed as `69fc14d0c` (Measured
with the same d2_compare.py under the thresholds the package stated before any run;
docs/complexity/starfield-layer-defaults-review-20261113.json), a wall whose stack weighs its masks by the vertex color
on a mesh without colors changed by at least 8 steps on every covered pixel (share 1.0; its log line went from
`no-vertex-colors:` to `drew 3 layers`), a pilot seat, three of whose materials put a layer on channel Two, changed by
at least 3 steps on 0.030 of its covered pixels and stayed within one step on 0.970 (their lines went from `uv-channel:`
to `drew 3 layers` with the note that channel Two reads the game's default (0, 1)), and the three controls were
pixel-identical with unchanged coverage: a floor whose stack was drawn before and after, a single-layer wire, and a
console one of whose materials puts a layer on channel Two of a mesh that has the second UV set (its line went from
`uv-channel:` to `uv-second-set:`, still the base layer). The pictures show that the two rules reach the picture in
these models from the command line; they establish neither the game's look nor the GUI views and their thumbnails, and
no game capture was compared.

- **Route.** At extraction, `StarfieldBlenderParameterMap.TryBuild` (Core/Formats/Nif/Materials) turns Part A's stack
  (section 11) into a draw for every `.mat` whose authored stack has two or more layers, or refuses it with a reason;
  the draw or the refusal travels with the submesh through the decoded-mesh cache (version 108) to the world view's
  `ReferenceRenderer12` and the viewer's `BethesdaViewerStaticRenderer12`. Each drawn stack gets one 448-byte record per
  frame (`StarfieldLayerStackRecordTable`, root slot 13, `t11`), which the Starfield diffuse-lit pixel shader evaluates
  (`starfield_layer_stack_draw.hlsli` over Part A's merge). GLB and Blender exports and the CPU sprite routes keep
  layer 0. A stack draws only where the family gate (`ModernStandardOpaqueShaderPolicy`) picks the Starfield program,
  and the gate refuses bump without a derived normal. The asset routes (Model Tools, Explore > Assets, render model) add
  the `.mat`'s own slot-1 normal request before decode (`NifBrowserService.AddStarfieldNormalMapRequests`, written for
  the GLB preview); until `2feedf974` `StarfieldMaterialNormalPolicy` called it authored, so those routes drew every
  such model with the generic program and no stack (SF-NOPIXEL). Since `2feedf974` a normal path equal to the `.mat`'s
  own request is derived, with the world route's tangent guard (a mesh without tangent arrays keeps no normal on both
  routes, as before; one whose tangent arrays are present but where no vertex has a usable tangent and bitangent
  together, both finite with a squared length above 1e-6, now draws as the world route draws it, with no normal map,
  through the Starfield program); any other normal path stays authored, so an authored `_n.dds` still keeps a draw off
  the Starfield program. Plants and cut-outs on the asset routes moved to the Starfield program with it, with the same
  coverage rule by reading (not measured; plants draw their layers since `12eb562b2`), and stack-only (no-color)
  submeshes, which the
  viewer skipped while the gate failed, now draw there. The world route's decision did not change, and the exports and
  the CPU sprite routes never ask this policy (its one caller is `ReferenceMeshCache12`).
- **What a drawn stack does.** n = the game's count (section 13): min(layers with a material, nonempty BlenderID slots
  0..3 + 1, 4) for the three listed models; a layer past it is not drawn (the game's cut, Read). Blender inputs by
  section 14, unauthored fields the root's values (owner choice 1; the game's rule, Read in section 16), a gap slot the
  descriptor's initial values. Every layer, the base included, and every mask samples at its own binary16 stream with
  its own address mode (Wrap and Border wrap, Clamp clamps; section 12). An absent slot is the game's constant and a
  replacement a record constant (section 12); an unset replacement component takes the root's value (owner choice 5, the
  inherit reading; the game's rule, Read in section 16). Each layer takes its tint by the CPU rule (row 16, a byte per
  channel) and its normal intensity (row 15). Colors stored in an sRGB DXGI format (29, 72, 75, 78, 91, 93, 99 in the
  DX10 header) and color constants are decoded to linear, mixed and tinted in linear light, and re-encoded for BMT's
  gamma-encoded scene before the light (B23; the game views a loaded DDS in its own format, Read in section 19). The
  alpha test stays layer 0's opacity at the raw UV0. The z of the merged normal is rebuilt as in section 7 and
  lit by BMT's forward light (AtmosphereLight). Since `69fc14d0c` (part-b2), a layer or mask on channel Two of a mesh
  without the second UV set samples the game's constant (0, 1) through its own transform: its coordinate is (h(o.x),
  h(s.y) + h(o.y)) for the whole draw, with zero derivatives (layer flags bit 10, blender word bit 5;
  `SfStackCoordinate` in the include's evaluation half, its CPU mirror `StarfieldBlenderParameterMap.LayerCoordinate`).
  The stack's UV transform is `precise` (multiply, then add), which can move a channel-One coordinate by one unit in the
  last place where the earlier code was fused. A mesh without colors draws its stack with white paint (1, 1, 1, 1) from
  the vertex buffer, as the game's default buffer reads (section 16): a paint-weighed mixer then has k = m and h = 1,
  PositionContrast covers fully for P below 1 (0.974 to 0.99999 at P = 1 exactly), and the vertex tint of white is
  1.000129 (0x3F800439, the decode BMT already applies).
- **What keeps today's look**, each with the first failed check as its reason, written once per material to the GUI log
  and counted in the Diagnostics tab (`starfield-layer-stacks` for the world view, `starfield-layer-stacks-viewer` for
  Model Tools, Assets and tiles): an unresolved stack or Part A's `layer-gap:`, `blend-mode-unknown:` or `malformed:`
  issues (Part A still raises `uv-channel:` for every slot; since `69fc14d0c` the check below decides from the drawn
  layers and masks alone); `no-blender:`; `one-layer:` (the game counts one layer with a material and draws its
  single-layer program: 0x10A and 0x6727); `layer-slots:`; `shader-model:` (every model but 2LayerStandard,
  3LayerStandard and 4LayerStandard on the Deferred route, owner choice 4; since `12eb562b2` VegetationStandard2Layer
  draws there too, standing still, its draws noted `wind: not drawn, ...`, and like every model it is refused off the
  Deferred route; every model outside category 6, BodySkin2Layer among them (the game draws body skin with its
  translucency rows), `is not a model BMT draws through the layered merge`; 1LayerStandard, BaseMaterial and
  Terrain1Layer `is category 6 but off the list (a count above 1 is not measured for it)` (12 retail roots); a core
  model off the Deferred route `is on the <route> route; only its Deferred draw is read`; section 16); `uv-animation:`
  and `uv-base:`; `uv-channel:` (a drawn layer or mask on channel Zero or Three, whose source is not read; 0 retail
  roots) and `uv-second-set:` (a drawn layer or mask on channel Two of a mesh that has the second UV set, which BMT does
  not carry yet; a mesh without it reads the game's default (0, 1), above); `address-mirror:`; `character-combine:` (a
  texture swap, O7 above); `vertex-colors:` (a COLOR stream that does not hold 4 bytes for every vertex, or a shape that
  is not a BSGeometry; since `69fc14d0c` a BSGeometry with no COLOR stream draws white paint); `budget:` (the descriptor
  reserve of one eighth or local video memory above 80% of the budget; BMT policy). Single-layer materials are
  unchanged.
- **Fallback.** In Model Tools and Explore > Assets, a stack candidate draws its base layer as before while its textures
  load; in the world view (Explore > Maps) the reference appears once its base and stack textures are all ready, as it
  waits for its base textures today. In heatmap and mirror frames and in the opt-in static packet, a stack candidate
  draws its base layer exactly as before (its raw UV0, its display-space tint, its walked base color), with two new tags
  for a Multiply tint (-5 constant, -6 vertex). A stack drawn for a material with no color in any layer (owner choice 7;
  the game builds and draws it too, Read in section 16) is drawn only as its stack, with the game's constants (black, or
  the tint over black or white), and draws nothing in those frames; a refused one keeps today's skip (`no-draw:`).
- **Notes** of a drawn stack name what rests on an inference: `defaults:` (O3), `past-count:`, `tint-mode:`, `base-uv:`,
  `uv-binding:` (a run-time UV binding drawn static), `replacement-default:`, `absent-color:`, `defaults-only-layer:` (a
  template's empty layer, black over the albedo: 0x2AA7 and 0x340D, CONFIRMED conditional on O3, section 13),
  `linear-merge:` and `no-color:`. Section 16 reads O3 and the unset replacement color, so what `defaults:`,
  `replacement-default:` and `defaults-only-layer:` name is now the game's rule, Read; the note texts are as committed.
  The line that carries them, `[Starfield layers] <path>: drew N layers`, is written and the Diagnostics Hits count
  moves when the stack is prepared (`ReferenceMeshCache12`), not when a frame draws it: both certify preparation only
  (before `2feedf974` the asset routes wrote that line for stacks that never drew).
- **Stated approximations.** BMT's forward light, not the deferred light, and the +8 / +12 / +16 channels neither
  sampled nor merged; no detail mask (1, 1, 1, 1), where the game multiplies the paint or the mask by the root's detail
  texture whenever a blender sets ParamBool 7 (435 roots, section 19); no mip bias; BMT's own samplers (anisotropic wrap
  and clamp); a failed load settles on BMT's placeholder; the stack waits for every texture instead of drawing the
  game's checker; the
  decode after filtering; the switch from the fallback can move, rescale or darken the base; the merged color is
  re-encoded and lit unclamped, though an Additive merge or a LinearLight or Multiply intensity above 1 can leave 0 to 1
  (the game's G-buffer target, its format and any clamp are not read: Open). The merge BMT evaluates is
  LayeredMaterial's (0x807, sections 4 to 7); the game draws these models with StandardMaterial 0x806, the same merge
  code with a layer cap of 4, which BMT's count applies (section 16); section 18 repeats the bit-exact run on 0x806:
  0x806 equals 0x807 for 2 to 4 layers, and BMT's merge matches 0x806's albedo while its reoriented normal differs in
  the last bits on 4 of the 10 stacks. Since `69fc14d0c` owner choices 3 and 6 (8.4, 8.9) follow the game for drawn
  stacks, except on a mesh that has the second UV set (`uv-second-set:`: BMT does not carry the set yet). Still BMT's: a
  single-layer material and a drawn stack's own fallback treat a missing COLOR stream as no tint, where the game reads
  white paint there too (its single-layer program 0x04000806 under white paint gives a Lerp tint of 0x3F800439,
  1.000129, and a Multiply tint of the texel x 1.000129: Emulated in section 18; on the material side 189 roots with
  fewer than 2 layer slots and 30 with 2 or more take their base tint from the vertex color, 0 of them drawn stacks; not
  bound to meshes); a head or body on the game's morph path (its zero creator) is drawn white like any other `.mesh`,
  since BMT does not tell it apart; a base layer on channel Two samples (0, 1) in the stack while the cut-out test keeps
  its raw UV0 (which coordinate the game's alpha test reads there is Open; 0 retail roots); at the constant coordinate
  BMT's anisotropic samplers (mip bias 0) blend the texels around that point, and the game's sampler state there is not
  read.
- **Stated approximations against StandardMaterial** (section 18; Emulated in float32, one rounding per operation).
  0x806 merges as 0x807 bit for bit for 2 to 4 layers, and given the game's texels, masks, COLOR and coordinates, the
  albedo BMT's merge computes equals 0x806's on every stack run. Not the normal: BMT writes the reoriented blend's
  normalizations as 1 / sqrt, two roundings, where 0x806 has one Rsqrt, so the merged normal's xy moves by 1 to 2 units
  in the last place on 4 of the 10 stacks (`SfReoriented` in `starfield_layer_stack.hlsli`, its CPU statement
  `StarfieldLayerMergeRules.Rsqrt`). The vertex color reaches BMT through the R8G8B8A8_UNorm input
  (`GpuMeshBufferFactory12.InputElements`), b / 255 (Inferred), where the game multiplies by float32(1/255): 126 of 256
  byte values are 1 unit in the last place apart, which reached the merge exit on 15 of 256 bytes with a paint-weighed
  Linear blender and on none in the PositionContrast stack run at byte 120. BMT applies no sample bias where 0x806 takes
  the fixed register c135.z (its contents not read); the mip level the game samples a channel-Two constant coordinate at
  is Inferred (mip 0), and since `69fc14d0c` BMT samples that coordinate through its own anisotropic samplers on a mesh
  without the second UV set (the bullet above).
- **Retail figures** (the database side; meshes not read): since `12eb562b2` 5,893 of the 8,756 multi-layer roots draw
  on a mesh without the second UV set and 5,643 on a mesh with it (5,795 and 5,545 before it, the 98
  VegetationStandard2Layer plants then held back; one program, the part-b2 design's `d_counts.py` over the census
  reader, its "ALT plants in" rows; BMT's Bucket-B test StarfieldBlenderParameterMapRetailTests is the second count
  and pins both; the 5,545 equals Part B's checked figure); first refusals `malformed:` 132, B1 b 46, `shader-model:`
  2,678 (12 category-6 roots off the core list among them; 2,776 before `12eb562b2`; BodySkin2Layer has 21 multi-layer
  roots), `uv-animation:`
  2, `uv-second-set:` 0 or 250, `uv-channel:` 0, `address-mirror:` 5, `character-combine:` 0. 1,335 drawn stacks
  (1,331 on a mesh with the second set; 4 of the 1,335 also use channel Two) have a mixer that reads the vertex color
  and draw with white paint on a mesh without colors (one program; at Part B the 1,331 kept the base layer there); 250
  have a drawn layer or mask on channel Two (245 a layer, 17 a mask) and draw on a mesh without the set.
  Of Part B's 5,545, 18 name no color (checked, from the material files) and some black is visible on 41 (one
  program); neither figure was recounted over the 250 that part-b2 adds. Which models carry these materials is not
  counted (no NIF binding census).
- **Tests.** Default suite: StarfieldBlenderParameterMapTests (the parameter map, the count, the refusals, the
  constants, the UV rule and the linear merge, with their near misses), StarfieldLayerStackRecordTableTests and
  StarfieldLayerStackRecordLayoutTests (the record and the stack-or-fallback choice), StarfieldLayerStackBudgetTests,
  StarfieldLayerStackDiagnosticsTests, DdsStoredColorEncodingTests and the cache tests; since `2feedf974` four new
  StarfieldMaterialNormalPolicyTests cases (the own request derived; another material's request and a normal beside a
  diffuse that is not a `.mat` kept authored; a tangentless mesh equal on both routes),
  StarfieldMaterialNormalRouteTests (new, six cases: the real producer, decoder, normal policy and family gate on the
  asset and the world route, the Windows-only fact builder mirrored with seven of its fields fixed at the viewer's and
  the cache's values), StarfieldMaterialNormalBindingSourceContractTests (the viewer's three fact lines) and
  AssetModelThumbnailPersistenceTests (the `starfield-layer-stack/v2` tile marker and the read answer string the
  identity carries). Since `69fc14d0c` (part-b2) also: StarfieldLayerMergeRulesTests (white and zero paint, the tint of
  white), new StarfieldBlenderParameterMapTests cases (paint readers without a COLOR stream, channel Two with and
  without the second set, `LayerCoordinate`, plants held back (drawn standing still since `12eb562b2`), the read
  answer string),
  StarfieldLayerStackRecordTableTests and StarfieldLayerStackRecordLayoutTests (the two channel-Two bits),
  ReferenceDecodedMeshDiskCache12Tests (the channel-Two bytes, version 108), StarfieldMeshFileTests (the mesh's
  second-set fact), RenderableSubmeshClonerTests and NifNeutralFidelityCensusTests. Opt-in: the shader compile
  (`RUN_SHADER_COMPILE_TESTS=1`) and a WARP run of the shader against the CPU rules (`RUN_GPU_TESTS=1`; since
  `69fc14d0c` also `SfStackCoordinate` bit for bit); Bucket B StarfieldBlenderParameterMapRetailTests on the database of
  section 10 (since `69fc14d0c` two runs, a mesh without and with the second UV set).

## 16. The six owner choices and the program of category 6, read in the game (Read, Emulated, Measured, Inferred)

Two lanes read Starfield.exe after Part B was staged (2026-11-12), each an investigator and an independent verifier
whose corrections win: what is written here is the verifiers' final tables, a correction stated as the corrected value.
SF-PARTB-SIX read the six owner choices section 15 follows and found the program of category 6; its investigator worked
on REA's exported decompilation and its own scripts. SF-MESH-STREAMS read which geometry creator serves a `.mesh` file,
the stream types and the defaults as the vertex program samples them, and counted the meshes; its investigator worked on
a second export and its own scripts. Both verifiers used only their own scripts: a PE loader with capstone, a
shader-package walker and dxc listings, and for SF-PARTB-SIX also unicorn and a material database reader (the
SF-MESH-STREAMS verifier wrote no `.cdb` resolver). Inputs: Starfield.exe 7e9adb14...9d28 (the executable of sections 12
to 14), the material database dffdfff8...ad1d, the shader package of section 1 and, for the census, all 88 `.ba2` name
tables. Both verdicts are settled-in-part. Receipts: `TestOutput/re-wave-20261029-newgen/SF-PARTB-SIX/` and
`.../SF-MESH-STREAMS/` (`re/`, `verify/`, `verify/VERDICT.md`). Labels as in section 12; "checked" means two
independently written programs agree, "one program" that one program made the count. The owner choices carry section
15's numbers with the owner call: choice 1 (8.1 a), 3 (8.4), 4 (8.6), 5 (8.8), 6 (8.9) and 7 (8.10).

- **Roots and unset blender fields (choice 1, 8.1 a).** The database's roots 2..7 ARE the code-built roots; every
  component is seeded from its nearest ancestor, else default-constructed, and the stored DIFF is read over it. So an
  unset blender field takes the code root's value. Label: CONFIRMED (Read, Emulated, Measured). This settles O3
  (sections 13 and 14).
  - Read, the object phase 0x142CD0310..0x142CD036E: an object record whose HasData byte (record +0x25) is 0 is only
    looked up by persistent id at [DB]+0x418 (0x14240FE50), never allocated. With HasData 1 a fresh id (0x1424061E0,
    registered at 0x142409C80) is allocated only for a zero persistent id or a failed lookup.
  - Read, the root path: 0x1424D1970 formats `Data\Materials\Layered\` `%s%s\%s.mat` with `Root`. The hash (0x1427D7580,
    0x1422CCA70) is CRC-32 with table 0x144D58D70, byte for byte the standard reflected table, initial value 0 and no
    final xor; directory, stem and extension are hashed apart. Emulated: the six code-root paths give exactly the
    persistent ids stored for dbIDs 2..7: Materials 7d1e021b, Blenders 8ebe84ff, TextureSets 06f52154, UVStreams
    4298bb09, Layers 574a4cf3, LayeredMaterials 7ea3660c (directory 1d95562f, extension 0074616d). The stored triple is
    in the order (file, extension, directory), though the CLAS names the fields Dir, File, Ext.
  - Measured (one program, all 500,403 objects): HasData is 0 on exactly 6 objects, dbIDs 2..7, which own no component;
    there is no dbID 1.
  - Read, the seed (0x1424D3D3E..0x1424D3ED2): the parent comes from the edge map (key id << 32 | [0x1461FA208] |
    0x10000, at 0x1424D3D7E); 0x1424CB360 walks the ancestors through the B-tree at +0x268 (key type << 48 | id << 16 |
    index) and the parent edge again (0x1424CB3B0..0x1424CB49B); the nearest ancestor's component is copied (0x1427B41E0
    at 0x1424D3DF3), else the class's vtable slot 0 default-constructs it (0x1424D3EC0); then the stored OBJT or DIFF is
    read over the result (vtable +0x20, 0x1424D3ED2).
  - Measured (one program): of 1,408,308 DIFF components, 982,282 have a file ancestor with the same (type, index), and
    that ancestor loads first in all 982,282 (after in 0). The other 426,026 have no file ancestor, and every chain ends
    at dbIDs 2..7 (root 4: 246,272; 3: 64,985; 7: 52,980; 5: 33,686; 2: 22,564; 6: 5,539).
  - Read, the Blenders root's values: floats (0, 0.05, 0.5, 1.0) at 0x144F05D00 and 1.0 at 0x144F044E8; bools
    1,1,1,1,1,0,1,0 (0x01010101 and 0x00010001 stored at 0x1424D291F and 0x1424D2927); mask {false, (1, 1, 1, 1)} at
    0x145923DA0; mode Linear. Through section 14 that is intensity 1, P 0.5, C 1, channels 63, flags 0 and a white mask.
  - Measured (the black class): 0x2AA7's blender 0x22333 (Linear, ParamBool[4] true) lies over 0xBF0A (PositionContrast,
    ParamBool[4] false) over code root 3; 0x340D's 0x2665E has the same chain. The blender keeps the root's channels 63
    and flags 0 and mixes: the class draws black, as section 13 derived (through 0x806, below).
  - Near misses: "fresh roots with the class constructor's values" (then the black class's blender is skipped and about
    18,000 mixers mix nothing) is refuted: the HasData-0 branch allocates nothing and the hashes match. "Zero fill" is
    refuted by the copy at 0x1424D3DF3.
- **Unset replacement colors (choice 5, 8.8).** An Enabled-only TextureReplacement inherits from its nearest ancestor,
  else the TextureSets or Blenders root table: section 12's inherit reading. Label: CONFIRMED (Read, Measured).
  - Read: the seed rule above. The TextureSets root table 0x144A59BD0 holds 20-byte {Enabled, Color} records, all
    disabled: slot 0 (0, 0, 0, 1), slot 1 (0.5, 0.5, 1, 1), slots 2, 5 and 19 white, slots 9, 11, 14, 15, 16 and 20 gray
    0.5 with alpha 1, the other slots (0, 0, 0, 1). The Blenders root mask (0x145923DA0) is white.
  - Measured (one program): 36,840 DIFF and 26 OBJT TextureReplacement components; 12,966 Enabled-only DIFFs, 10,718 of
    them with Enabled = 1; the 32,367 DIFFs with no file ancestor all sit on root 4 (slots 0..20) or on root 3 slot 0
    (69).
  - Near miss: "default-construct" ((-1, -1) normals, black masks) is refuted by the seed copy.
- **No color in any layer (choice 7, 8.10).** 0x14290CA80 is the material cache acquire, not a cull: such a material is
  built and drawn with the constants (section 13). Label: CONFIRMED in structure (Read); draw-side culling NOT CHECKED
  (Open).
  - Read: 0x14290CA80 copies the 12-byte key built by 0x142903250 (0x14290CB0B..0x14290CB18), inserts through
    0x1427D42C0, returns 8 when there is no object and otherwise 0x1427D4AE0(object, 0x20000000). 0x142909E00 builds
    only on 1 (0x142909EFE); any other result hands back the cached object (0x142909F03..0x142909F13). Nothing in the
    key is a color input.
  - Read (SF-MESH-STREAMS, both readers), the states of 0x1427D4AE0: busy (bit 31) waits (spin, then WaitOnAddress) and
    retries when bits 28-30 are 0x10000000, else returns 6; state 0 or 0x50000000 is claimed by a CAS to (state &
    0x07FFFFFF) | argument and returns 1; 0x30000000 or 0x40000000 returns 0; 0x70000000 calls 0x1427D3D90 and retries;
    anything else returns 6. 0x20000000 is the claim value the CAS writes.
  - Near misses: "a result other than 1 culls a no-color material" (the key holds no color input) and "0x20000000 means
    built" (it is the claim value): both refuted.
- **The vertex record and its default buffers (choices 3 and 6, 8.4 and 8.9).** An absent stream never stays unset:
  every geometry creator binds a default buffer in each slot before the present streams are written. Under 0x14292DB00
  an absent second UV set reads (0, 1) and absent colors white; under 0x14292F0B0 every slot reads 0. Label: Read,
  Emulated.
  - Read: the vertex program (06abca93, the LayeredMaterial VS) reads a 52-byte record at +4 (the first UV), +8 (the
    second) and +12 (the color) with no presence test (its only branch is the wave scalarization loop). A word w
    addresses heap[(w & 0x3FFF) | 0x8000] at byte ((w >> 6) & 0xFFFF00) + 4v. The record writer 0x1429309A0 copies
    geometry +0x60..+0x78 into record +0..+0x18 (0x142930A1C..0x142930A5C), at [M + 0x48] + [M] x i, with M =
    [0x145FC2D80] and i = geometry +0xB4.
  - Read, the slots: table 0x144AC3850 gives each stream type a class byte and 0x142A8C600 maps the class to a slot:
    type 2 to slot 1, type 3 to slot 2, types 4 and 14 to slot 3. 0x14292F760 skips types 2 and 3; 0x142930100 writes
    them.
  - Read: the geometry constructor 0x142930D50 writes 0xFFFFFFFF in all eight stream words, but each of its seven call
    sites (0x142931FE2, 0x1429327B7, 0x14293589D, 0x142935AED, 0x142935C5C, 0x142935D4F, 0x142935E2F) is followed by
    code that overwrites all eight: five by 0x14292DB00 (one through a tail jump), 0x1429327B7 by 0x14292F0B0, and
    0x142935D4F by 0x14292FBE0, which copies a source geometry's eight words (0x14292FCEE).
  - Read, the three buffers 0x14292B180 creates: 0x145FC2D68, 0x5FFFA bytes of 0 (0x14292B41C), its word at 0x145924004;
    0x145FC2D70, 0x3FFFC bytes of 0xFF (0x14292B554..0x14292B562), its word at 0x145924D34; 0x145FC2D78, 0xFFFF dwords
    of 0x3C000000 (rep stosd, 0x14292B6C4..0x14292B6CE), its word at 0x145925578 (the words stored at 0x14292B3AC,
    0x14292B591 and 0x14292B6FA). Emulated (unicorn on 0x14292DD1B..0x14292E117 with marker values): 0x14292DB00 gives
    slot 2 the 0x3C000000 buffer's word, slot 3 the 0xFF buffer's and every other slot the zero buffer's. Read:
    0x14292F0B0 gives all eight slots the zero buffer's word (0x14292F227..0x14292F29D).
  - Near misses (the SF-PARTB-SIX investigator's reading): "an absent stream keeps 0xFFFFFFFF and reads heap 0xBFFF,
    zero if that descriptor is null" is refuted: the words are overwritten on every creation path found. "Only slot 6
    gets a default" read 0x14292F760 alone.
- **Which creator serves which geometry.** A retail `.mesh` file and geometry stored inline in a NIF are both created
  through 0x14292DB00; the all-zero creator is reached only from the morph machinery. Label: CONFIRMED for files and
  inline geometry (Read; that no other pointer reaches the wrappers Measured, one program); PARTIAL for morphed actors
  (Inferred).
  - Read: BSGeometry's vtable 0x144EF0380 slot 42 is 0x142BD9DD0, which tests [geometry + 0x118] bit 9
    (0x142BD9F92..0x142BD9F9F). Set (inline): 0x142BDA710 parses with 0x142BFC670, registers streams with 0x142929FD0
    and hands off through 0x142931B40 to 0x142931C20. Clear (a file): the name gets `geometries\` (0x142BDA28B) and goes
    to the BSCPUMeshDB load 0x1424BB840, which reaches the `.mesh` parser 0x142BFBA00; 0x142931620 calls 0x1424BB840
    (0x1429316DF) and then 0x142934620 (0x142931776). 0x142931620 is called from 0x1429AE0B0 (MeshLOD, and the
    UpgradeMeshes and DegradeMeshes states of ScreenSizeBasedLOD), 0x140626790 (grass), 0x14242AF10 (a scene visitor)
    and 0x142931A40 (called only from the morph function 0x1429AF690).
  - Read (RTTI): each creator is also entered through a frameless tail-jump stub that is slot 1 of a
    `BSService::Detail::TCmd` vtable, which its submitter loads together with the creator's wrapper; the RTTI names the
    parameters. Measured (one program): no 8-byte pointer to any 0x1429362xx wrapper exists, and their 4-byte RVAs occur
    only in `.pdata`.

| Creator | Stub (its jmp) | TCmd vtable | Parameters (RTTI) | Submitter | Slot defaults |
| --- | --- | --- | --- | --- | --- |
| 0x142935B70 | 0x142935B60 (0x142935B68) | 0x144DAA880 | `DBHandle<BSCPUMeshDB, DBResourceStreamPolicy>`, `DBHandle<MeshDB>` (a `.mesh` file) | 0x142934620 and 0x1429317C0 | 0x14292DB00 |
| 0x142935D90 | 0x142935B50 (0x142935B54) | 0x144DAA8A0 | `MeshDB::CreateParams` (inline NIF geometry) | 0x142931C20 | 0x14292DB00 |
| 0x142935850 | 0x142935740 (0x142935744) | 0x144DAA800 | `MeshDB::CreateParams` (inline NIF geometry) | 0x142931C20 | 0x14292DB00 |
| 0x142935A10 | 0x142935A00 (0x142935A04) | 0x144DAA920 | `DBHandleBase`, `DBHandle<MeshDB>` | 0x142934B90 (from 0x1429AF690) | 0x14292DB00 |
| 0x142931F60 | 0x1429359F0 (0x1429359F8) | 0x144DAA8C0 | `DBHandle<MeshDB>` | 0x142931D90 (from 0x142BF96C0) | 0x14292DB00 |
| 0x142935CB0 | 0x142935B40 (0x142935B44) | 0x144DAA900 | `MeshDB::CreateSubMeshParams` (a copy) | 0x1429349F0 (from 0x1429328A0, 0x1429AFF20) | 0x14292FBE0 (the source's words) |
| 0x142932510 | 0x1429359D0 (0x1429359DC) | 0x144DAA8E0 | `DBHandle<MeshDB>`, `DBHandle<MeshDB>` | 0x142932390 (from 0x1429AFA30) | 0x14292F0B0 (zero) |

- Read, the zero creator: 0x142932390 has one caller, 0x1429AFA30, reached from 0x1429AF690 and from 0x1429B3680 (slot 1
  of `CallbackNode<lambda, DBHandle<MeshDB>, DBHandle<MeshLODDB>>`, vtable 0x144DB50B0, loaded only in 0x1429B3B60,
  which only 0x1429AF690 calls). 0x1429AF690 is also reached through 0x1429B3640 (slot 1 of `CallbackNode<lambda,
  DBHandle<BSCPUMeshDB>, DBHandle<MeshLODDB>>`, vtable 0x144DB5060, loaded only in 0x1429B3D50, which only 0x1429AF010
  calls). Every path starts in 0x1429AF010, called only from 0x142BD7460 and 0x142BD7A10, whose callers carry
  `%s\Morph.dat`, CreateMorphModel@BSModelDB, ApplyLayeredMorphWeightsNode@BSFaceGenUtils,
  RequestHeadPartResourcesNode@BSFaceDB, ChargenMenu and HumanCrowdRace. 0x142932510 zero-fills arrays of the SOURCE's
  stream types (0x142932680..0x142932737), then constructs and calls 0x14292F0B0 (0x1429327C8).
- Inferred: that a morphed actor's head or body draws this zero geometry; the rival, that it draws a 0x14292FBE0 copy of
  a 0x14292DB00 geometry, is not refuted (0x1429AFF20 and the TlsGetValue gate in 0x1429AF690 are not read). Terrain and
  particles: no path to these creators was found, NOT CHECKED.
- Near misses: "`.mesh` files take the zero creator, because the callback 0x1429B3680 leads to 0x142932390" is refuted:
  that node is built only for the morph function. "Each creator has exactly one direct caller" missed the TCmd stubs.
- **The streams and the `.mesh` arrays.** Stream type 1 is the positions, 2 the first UV array, 3 the SECOND UV array
  (slot 2, TEXCOORD0.zw), 4 the colors (slot 3), 5 the normals and 6 the tangents; each of 2 to 6 is registered only
  when its array is present, so a zero count keeps the creator's default. Label: CONFIRMED (Read).
  - Read, the `.mesh` file parser 0x142BFBA00 (the inline parser 0x142BFC670 writes the same offsets: 0x142BFC93C,
    0x142BFC948, 0x142BFCB47, 0x142BFCB53): u32 version, refused above 2 (0x142BFBAEE); indices through 0x142BFD470 into
    +0x50; f32 scale, refused unless above 0 (0x142BFBB45); weights per vertex through 0x142BFD410 into +8; u32 position
    count into +0 (the vertex count), 6 bytes each into +0x18; the first UV array through 0x142BFD5A0 into +0x20
    (0x142BFBD6C); the second into +0x28 (0x142BFBD78); colors, a u32 count and 4 bytes each, into +0x30
    (0x142BFBDCC..0x142BFBE13); normals +0x38 and tangents +0x40 (0x142BFD5A0); weights +0x48 (0x142BFD6D0); then LOD
    indices, meshlets and cull data. The struct is zeroed first (0x142BFBA6B..0x142BFBAA2) and the array helper
    allocates nothing for a count of 0 (0x142BFD5FC..0x142BFD5FE): an absent array is a null pointer.
  - Read, 0x142929FD0 (through 0x14292A5F0, whose only callers are these six): type 1, the positions (+0x18, count x 6
    bytes), always (0x14292A04C..0x14292A05C); then, each only when its pointer is not null (0x14292A065, 0x14292A085,
    0x14292A0A5, 0x14292A0C5, 0x14292A0E5) and each vertex count x 4 bytes: 2 = +0x20, 3 = +0x28, 4 = +0x30, 5 = +0x38,
    6 = +0x40. The color stream is registered at vertex count x 4 bytes, not at the color count.
  - Read as data, table 0x144AC3850 (the bit widths by emulating the jump table of 0x14291A8E0): type 1 format 69, 48
    bits; type 2 format 54, 32 bits, class 1; type 3 format 54, 32 bits, class 2; type 4 format 36, 32 bits, class 3;
    type 14 format 80, 64 bits, class 3. So types 4 and 14 share slot 3 as a 32-bit and a 64-bit color; no `.mesh` path
    produces type 14, whose producer is Open.
  - Near misses: "type 2 is the second set" (+0x20 is read first and gets 2), "colors are type 14" (+0x30 gets 4) and "a
    zero-length stream replaces the default" (nothing is registered): all refuted.
- **The defaults as sampled.** The vertex program decodes a UV word as (f16 of the low half, f16 of the high half) and a
  color word as bytes 2, 1, 0, 3, each times float32(1/255) (BGRA in memory). So under 0x14292DB00 an absent second
  set is (0, 1) for every vertex and an absent color white (1, 1, 1, 1); under 0x14292F0B0, (0, 0) and (0, 0, 0, 0).
  No fallback to the first set and no refusal. Label: CONFIRMED (Read, Emulated).
  - Read, VS 06abca93 (LayeredMaterial 0x807 and 0x20000807 share it): record words +4, +8 and +12; the second UV is
    f16(word & 0xFFFF), f16(word >> 16) (listing lines 435-437; the first likewise, 423-425); through the loop phis
    TEXCOORD0 (signature id 0) = (UV1.u, UV1.v, UV2.u, UV2.v) (stores 1019-1022). COLOR (signature id 4) takes bits
    16-23, 8-15, 0-7 and 24-31, each times float32(1/255) (lines 447-460, stores 1032-1035).
  - Emulated: 0x3C000000 gives (u, v) = (0.0, 1.0); 0xFFFFFFFF gives the color (1, 1, 1, 1) exactly (255 x
    float32(1/255) = 1.0); 0 gives (0, 0) and (0, 0, 0, 0).
  - Read: the default buffers are indexed by (SV_VertexID & 0xFFFF) x 4, and the (0, 1) and white buffers hold 0xFFFF
    dwords, so only vertex index 65535 would read past them. Measured: the largest vertex count in any retail `.mesh` is
    65,080.
  - Near misses: halves swapped would give (1, 0); RGBA byte order would take R from bits 0-7. The listing refutes both.
  - Read and Emulated in section 18 (SF-VS-STANDARD): StandardMaterial's vertex program 947082cf, which category 6
    (the models BMT draws) uses, decodes the second set and the color as 06abca93 does (identical dataflow) and gives
    (0, 1) and white on these buffers. The default buffers are bound per geometry on the CPU (Read), whatever the
    program.
- **What the defaults do to a stack.** Label: Emulated; the constant coordinate's mip Inferred. Section 18 runs
  channel Two, white paint with PositionContrast and the vertex tint on 0x806, and the tints and channel Two on
  0x04000806: they hold (zero paint on a mixer and the 0x14292F0B0 coordinate were not rerun).
  - Channel Two on a mesh without the set: each layer or mask on channel Two samples one texel for the whole draw, at (0
    x h(s.x) + h(o.x), 1 x h(s.y) + h(o.y)) under 0x14292DB00 and at (h(o.x), h(o.y)) under 0x14292F0B0, with zero
    derivatives, so mip 0 (Inferred from the constant coordinate).
  - White paint and a paint-weighed mixer (section 5: k = vc x m, h = vc): k = m and h = 1. For every mode but
    PositionContrast that is the unflagged weight; PositionContrast with h = 1 gives f = 1 at all 9,261 points over m, P
    and C in 0..1, so the upper layer covers fully and the mask is ignored. Near miss: "white paint equals the unflagged
    rule for every mode" fails on PositionContrast, where the unflagged h = 0.5 gives f = m at P 0.5, C 1.
  - Zero paint (0x14292F0B0): k = 0, so the other modes mix nothing; PositionContrast with h = 0 gives f = 0 only for m
    <= 1, and with an intensity above 1, m = 1.3 gives f = 0.3 (the verifier's correction of "nothing mixes").
  - Vertex tint (section 7): byte 255 decodes to 0x3F800439 = 1.000129, so a Multiply tint leaves the texture x 1.000129
    and a Lerp tint (alpha 1) gives white. Under zero paint Multiply gives black and Lerp the texture.
- **The program of category 6 (correction to section 13).** Category 6 (1-4LayerStandard, BaseMaterial, Terrain1Layer)
  writes key type 6 and draws technique 6, StandardMaterial: pixel program 0x806, and 0x04000806 for a count of 1;
  vertex program 947082cf. Not LayeredMaterial 0x807 and 0x20000807 as section 13 (SF-E4) said. Label: CONFIRMED (Read,
  Measured).
  - Read, 0x1429094E0 maps the 21 ShaderModel names (strings through their globals): category 6 1-4LayerStandard,
    Terrain1Layer and BaseMaterial; 7 Experimental and TerrainEmissive1Layer; 8
    `Vegetation{Translucent,Standard,Emissive}{1,2}Layer`; 4 Eye1Layer and EyeWetness1Layer; 5 1LayerMouth; 0xE Water; 1
    Invisible; 2 Occlusion; 0x17 StarmapBodyEffect; every other name 0 (`xor esi,esi`), `BodySkin*`, `Character*`,
    `*PlanetDecal` and `*Emissive*` among them.
  - Read: the category table 0x14290A9A0 sends 6 to 0x14290A437 and then 0x142901360, which writes type 6 (0x142901412);
    8 to 0x14290A70D and then 0x142902070, which writes type 8 (0x1429021C2); 0 to 0x14290A772. The builder copies desc
    +0x1062 to key +0x33A (0x142905B22, the only word store at +0x33A in `.text`).
  - Read, the dispatch: 0x1429E3420 copies the key (0x1429E3541..0x1429E3567) and passes it to 0x1429E1EE0 (through
    0x1429E28D0), which indexes table 0x1429E2508 by type - 1: type 6 takes type 2's case and calls 0x1429E1790
    (technique 6), type 7 calls 0x1429E1280 and type 8 0x1429E0FC0. A per-object flag (0x1429E35E4; bit 0 of the byte at
    [[0x145975068] + 0x148] + 0x3C8) turns types 6, 7 and 8 into 13 (MeshInstancePatch, 0x1429E15A0); only the landscape
    grass, BGSDynamicLODBlock and StarMap surface paths are found to write that bit (Read; their roles Inferred; a write
    that bypasses the accessor is not excluded; section 17). Measured (the package walk): technique 6 is
    StandardMaterial, 7 LayeredMaterial, 8 Vegetation.
  - Read, 0x1429E1790 in pass 4: 0x806, with bit 26 set when key byte 2 has 0x40, the count-1 bit
    (0x1429E18F9..0x1429E1921): 0x04000806. Measured: the rows 0x806 (program 56180cec) and 0x04000806 (0e220651) exist;
    the StandardMaterial vertex program is 947082cf, not 06abca93.
  - Measured (dxc listings, normalized lines in order): 0x806 matches 0x807 on 1,513 of 1,571 / 1,545 lines. The
    differences: the layer loop caps at UMin(.., 4), not 5; the layer bias register is a fixed c135, not 135 + 7k; two
    resource bindings are dropped; the output tail differs. Section 13's count rule already cuts category 6 to 4 layers.
    Section 18 runs the bias and reads the tail: the bias register changes only SampleBias arguments (the mip level),
    and the tail is 0x807's -2.0 albedo scale (CME +160) and its +136 bit-9 normal flip, both absent from 0x806.
  - Measured (the single layer; checked: the SF-MESH-STREAMS investigator and verifier agree): 0x04000806 (411
    normalized lines) lies in 0x806 in order, 411 of 411, as 0x20000807 (437) lies in 0x807, 437 of 437. 0x04000806
    against 0x20000807: 381 lines in common; the hunks are two bindings, the bias register (fixed c135 against 135 + 7 x
    cb0.y), a 29-line normal-transform block that sits elsewhere in LayeredMaterial and a 47-line tail. The layer-0
    sampling, UV and tint code is common, so section 13's single-layer statements about layer 0 hold for 0x04000806 (the
    SF-PARTB-SIX verifier's own normalizer: 382 of 438 / 412).
  - Repeated in section 18 (SF-VS-STANDARD, Emulated): 0x806 against 0x807 on ten stacks of 2 to 4 layers, every
    paired statement, the merge exit and all three targets equal bit for bit; 0x04000806 against 0x20000807 on five
    runs, equal. The runs of sections 4 to 7 themselves were made on 0x807 and LayeredMaterial's other merges.
  - Near misses: "category 6 draws LayeredMaterial 0x807 / 0x20000807" (SF-E4) is refuted by the type-6 dispatch;
    "StandardMaterial has no single-layer row" (the SF-PARTB-SIX investigator) is refuted: 0x04000806 exists and is
    chosen for a count of 1; "category 6's single layer has its own layer-0 code" is refuted by the 411 of 411.
- **Plants and body skin (choice 4, 8.6).** VegetationStandard2Layer draws the Vegetation technique, whose pixel
  programs are LayeredMaterial's and whose vertex program adds a wind displacement of the position only (section 17);
  BodySkin2Layer draws LayeredMaterial's translucency rows with a cap of 6. Label: CONFIRMED (Read, Measured); the
  code-root values behind BodySkin2Layer's route Inferred.
  - Vegetation: category 8, key type 8 (0x1429021C2), dispatched to 0x1429E0FC0, which gives 0x20000808, and 0x30000808
    for a count of 1 (Read). Measured (hashes): Vegetation 4_20000808 is 8903b289, LayeredMaterial's 4_807, and
    4_30000808 is 9972bf33, its 4_20000807; the Vegetation vertex program is 50bce251.
  - Read in section 17 (SF-PLANTS; settled-in-part): 50bce251 is LayeredMaterial's vertex program 06abca93 plus one
    insert (748 of 764 lines in order), a wind displacement that writes the position only; with zero summed wind or past
    the fade distance a plant is the stored mesh drawn with pixel program 8903b289. Key bit 25 (program 0x22000808) is
    the TranslucencySettings component, which none of the 98 VegetationStandard2Layer materials sets. The per-object
    switch to technique 13 is found written only on the landscape grass, BGSDynamicLODBlock and StarMap surface paths
    (roles Inferred from names; a write that bypasses the accessor is not excluded), so a plant drawn on its own keeps
    technique 8. Still open (section 17, items 9 to 16): the wind's CPU writers and values, the noise volume, the time
    input, the copy of the four material floats into the GPU record, the instanced programs' pixel equality, id bit 31,
    the GPU's multiply-add fusing and sin, cos, frc and rsqrt precision, and writes that bypass the per-object accessor.
    Since `12eb562b2` BMT draws plants' layers standing still and draws no wind.
  - Body skin, Read, the category-0 route 0x142902340: DecalSettings.IsDecal goes to 0x142901520; otherwise
    HairSettings.Enabled gives type 7 with key flags 3 or 0x43; otherwise TranslucencySettings.Enabled goes to
    0x142901D00, which writes type 7 (0x142901D26); otherwise route byte 3 (the first byte of ShaderRouteComponent, from
    0x1424E33A0) gives type 0xE and anything else type 7. The type globals are named by their registration strings:
    0x1461FA2C4 Decal, 0x1461FA288 Hair, 0x1461FA2B4 Translucency, 0x1461FA2CC ShaderRoute. So the category-0 models
    that are neither decals nor water (`Character*`, `BodySkin*`) draw LayeredMaterial.
  - Measured (one program): 21 BodySkin2Layer objects, Translucency Enabled true on all 21, inherited from 0x3928; no
    Hair, Decal or ShaderRoute component on any chain, so the code roots' values apply (Inferred: off, and route 0).
  - Read (by the SF-MESH-STREAMS verifier, upgraded from Inferred): 0x142901D00 stores byte 0 = 1 + (component byte +4
    == 0), always 1 or 2 (0x142901F9A..0x142901FA4), at desc +0x1058 (0x142902048); the builder copies desc +0x1058 to
    key +0x330 (0x142905AFA..0x142905B01); the dispatch loads key +0x330 (0x1429E3541). 0x1429E1280 sets bit 26 in pass
    4 when that byte is not 0 (0x1429E146B..0x1429E1470), and in pass 7 bit 28 and, for a nonzero byte, bits 26 and 28
    (0x1429E1504..0x1429E1511) before 0xE07 (0x1429E155E). So body skin takes 0x04000807, 0x14000E07 and 0x14020E07.
  - Measured (dxc, UMin over the count): cap 6 in 0x04000807, 0x14000E07 and 0x14020E07; cap 5 in 0x807, 0x08000807,
    0x10000E07, 0x10020E07, 0x18000E07 and 0x18020E07; cap 4 in StandardMaterial 0x806; cap 3 in 0x02000807 (and
    0x22000807, the same program 1b10d455).
  - Near misses: "Vegetation has its own merge" (it is the same file) and "body skin is category 6 and opaque" (it is
    category 0 with translucency): both refuted.

**Census** (Measured over every `.mesh` entry, found through the name tables of all 88 archives; checked: the two
readers agree on every figure). Every first-UV count is nonzero, every nonzero second-UV or color count equals the
vertex count, all entries are version 2 and none fails to parse:

| Archive | `.mesh` entries | with a second UV array | with colors |
| --- | ---: | ---: | ---: |
| Starfield - Meshes01 | 288,231 | 104,685 | 136,175 |
| Starfield - Meshes02 | 62,685 | 22,735 | 29,395 |
| Starfield - MeshesPatch | 324,491 | 117,353 | 154,963 |
| Starfield - FaceMeshes | 4,832 | 0 | 1,816 |
| ShatteredSpace - Main01 | 23,570 | 5,064 | 13,215 |
| SFBGS050 - Main | 12,923 | 6,602 | 5,573 |
| SFBGS00D - Main | 3,460 | 1,291 | 1,533 |
| SFBGS003 - Main | 474 | 75 | 133 |
| SFBGS004 - Main | 150 | 119 | 117 |
| SFBGS047 - Main | 79 | 68 | 63 |
| SFBGS008 - Main | 62 | 0 | 46 |

- 720,957 `.mesh` entries in 11 archives (the investigator wrote 12; its own table has 11 rows); 257,992 entries with a
  second UV array and 343,029 with colors (the verifier's figures). The largest vertex count is 65,080.
- Unique paths: 399,638, of which 140,292 have a second UV array and 187,748 colors (any copy, and also last copy wins:
  no path's second-UV presence differs between copies); the three base archives alone 356,585 / 127,921 / 166,212. An
  earlier sample (the SF-PARTB-SIX investigator, the first 4,000 files of Meshes01; NOT CHECKED by its verifier): 1,440
  with a second set.
- Material counts (the SF-MESH-STREAMS investigator, one program, its own resolver; NOT CHECKED by the verifier, which
  wrote no `.cdb` chain resolver): 79,005 LayeredMaterial objects; 8,772 with a drawn count of 2 or more, of which 706
  use channel Two on an upper layer or mask (18 on a mask) and 1,425 have a paint-weighed mixer (ParamBool 5); the core
  2-4LayerStandard with a count of 2 or more: 5,878, of which 250, 17 and 1,378. They are not bound to meshes (that
  needs each BSGeometry's `.mat` id and `.mesh` names from the NIFs). Its 8,772 differs from BMT's 8,756 (section 10) by
  the count rule; the cause is not traced.

**BMT against the game, at `fbdc9b496` and since `69fc14d0c` (SF-LAYERS part-b2).** The owner answer string was
`8.1a=root;8.4=refuse;8.6=core;8.8=inherit;8.9=keep;8.10=draw` at `fbdc9b496`, was
`8.1a=root;8.4=default01;8.6=core;8.8=inherit;8.9=white;8.10=draw` from `69fc14d0c` and is
`8.1a=root;8.4=default01;8.6=core+veg2;8.8=inherit;8.9=white;8.10=draw` since `12eb562b2` (plants standing still, the
owner's answer of November 13); at `fbdc9b496` no code changed for
these reads, and two code comments name 0x806. Nothing here is parity with the game or an owner's approval:

| Choice (owner call) | BMT at `fbdc9b496` | BMT since `69fc14d0c` | The game | Against the game |
| --- | --- | --- | --- | --- |
| 1 (8.1 a) | unset blender fields take the code root's values | unchanged | the same: the database's roots 2..7 are the code roots | matches |
| 3 (8.4) | a layer or mask on channel Two keeps the base layer (`uv-channel:`) | a drawn layer or mask on channel Two of a mesh without the second UV set samples the constant (0, 1); a mesh with the set keeps the base layer (`uv-second-set:`); channel Zero or Three keeps it (`uv-channel:`, 0 retail roots) | samples the mesh's second UV array (stream type 3, TEXCOORD0.zw), or the constant (0, 1) where the mesh has none | matches on a mesh without the set; a stated difference on a mesh with it, until BMT carries the set |
| 4 (8.6) | the core list: 2/3/4LayerStandard draw; VegetationStandard2Layer and BodySkin2Layer keep the base layer (`shader-model:`) | the core list; VegetationStandard2Layer was held back because BMT does not draw its vertex displacement, and since `12eb562b2` draws standing still (the owner, November 13); BodySkin2Layer and every other model keep the base layer (`shader-model:`; section 15 lists the texts) | category 6 draws StandardMaterial (the same merge, cap 4); plants draw LayeredMaterial's pixel programs, and their vertex program adds a wind displacement of the position only (section 17); body skin its translucency rows, cap 6 | the core list draws, and plants at rest since `12eb562b2`; plants' wind and body skin are not drawn |
| 5 (8.8) | an unset replacement component takes the inherited, else the root's value | unchanged | the same: inherited from the nearest ancestor, else the root table | matches |
| 6 (8.9) | a mixer or tint that reads the vertex color keeps the base layer on a mesh without colors (`no-vertex-colors:`) | the stack draws with white paint (1, 1, 1, 1) from the vertex buffer; the refusal is gone | white paint (1, 1, 1, 1) for every `.mesh` and inline geometry | matches for drawn stacks; single-layer materials and a stack's own fallback still read no tint there (section 15) |
| 7 (8.10) | drawn as its stack, with the game's constants | unchanged | built and drawn; draw-side culling Open | matches |

- BMT evaluates LayeredMaterial's merge (sections 4 to 7) for the core list; the game's StandardMaterial merge is the
  same code with a cap of 4, which BMT's count (section 13: min(L, B + 1, 4)) applies; the bit-exact run was repeated on
  0x806 in section 18: the albedo matches on every stack run, and the reoriented normal's xy differs by 1 to 2 units in
  the last place on 4 of the 10 (section 15's stated approximations).
- The notes `defaults:`, `replacement-default:` and `defaults-only-layer:` (section 15) name what is now Read: O3 and
  the inherit reading.
- Since `69fc14d0c`: the game's decode on which BMT's defaults rest (the second set in TEXCOORD0.zw; each color byte
  times float32(1/255), so 255 gives exactly 1.0; BMT's own input is UNorm, b / 255, section 18) was read in
  LayeredMaterial's 06abca93 (above) and, on November 13, in StandardMaterial's own 947082cf, which category 6 uses
  (SF-VS-STANDARD, section 18: the same dataflow, no scale, offset or flip on the second set, (0, 1) and white on the
  default buffers). The second set is not carried to the vertex buffer yet; plants draw at rest since `12eb562b2`,
  because BMT does not draw their vertex side (section 17); key bit 25 and the per-object switch to technique 13
  (MeshInstancePatch) are read
  in section 17: no plant sets bit 25 (0 of 98), and the switch is found written only on the landscape grass, dynamic
  LOD block and star map surface paths (a write that bypasses the accessor is not excluded: item 16), which BMT's
  single-model routes do not draw.

**Open after the two reads:**

  1. Whether a morphed actor's head or body draws the zero geometry of 0x14292F0B0 or a 0x14292FBE0 copy of a
     0x14292DB00 geometry (0x1429AFF20 and the TlsGetValue gate in 0x1429AF690 are not read). One runtime read decides
     it for an actor: its geometry's +0x68 and +0x6C against the dwords at 0x145925578 and 0x145924D34 ((0, 1) and
     white) or 0x145924004 (zero).
  2. Terrain and particle geometry: their creators and stream defaults (NOT CHECKED).
  3. The producer of stream type 14 (a 64-bit color in slot 3) and the vertex program that decodes it.
  4. The material counts behind each switch (706 / 18 / 1,425; core 250 / 17 / 1,378): one program, not re-counted;
     their binding to meshes through the NIFs.
  5. Draw-time culling of a material with no color in any layer.
  6. The code-root values of DecalSettings, HairSettings and ShaderRoute behind BodySkin2Layer's route (Inferred: off,
     route 0).
  7. For a runtime reader: the internal walk of the component B-tree and the edge map's location. Read: S =
     [0x1461FA280] (RVA 0x61FA280), MaterialDB's root id at S + 0x608, the component database at S + 0x90, its B-tree at
     +0x268 and the persistent-id map at [DB] + 0x418.
  8. The decode of StandardMaterial's vertex program 947082cf (category 6), and a bit-exact run of 0x806 and 0x04000806:
     Read and Emulated in section 18 (the same decode as 06abca93; 0x806 equals 0x807 for 2 to 4 layers, 0x04000806
     equals 0x20000807 on five runs). What stays open is section 18's items 17 to 22.

## 17. Plants: wind, key bit 25 and technique 13, read in the game (Read, Emulated, Measured, Inferred)

Lane SF-PLANTS (2026-11-12) read the three points section 16 left about plants: what the Vegetation vertex program's
insert does, which component sets key bit 25 (program 0x22000808), and which objects the per-object switch to technique
13 (MeshInstancePatch) takes. An investigator and an independent verifier, whose corrections win: what is written here
is the verifier's final table, a correction stated as the corrected value, a PARTIAL row only in its confirmed part.
Both read statically, with Python only: the retail Starfield.exe through a PE loader with capstone (the file the
SF-PARTB-SIX verifier read, section 16: 7e9adb14...9d28, the same path, as the lane's loader says; the lane's reports
state no hash of their own), the shader package of section 1 through each reader's own walk and dxc 10.0.26100 listings,
and the material database dffdfff8...ad1d through each reader's own `.cdb` reader. The verifier also executed the dxc
listing text in float32 with its own interpreter. BMT was read at `f42ae727f`. The verdict is settled-in-part. Receipts:
`TestOutput/re-wave-20261029-newgen/SF-PLANTS/` (`re/`, `verify/`, `verify/VERDICT.md`). Listing lines are those of the
Vegetation vertex program 50bce251 unless named; CME is CommonMaterialEntry; q, T and s are the GeometryBlock's
quaternion (+16), translation (+32, the object's) and scale (+44); rows are SPerSceneConstants rows.

- **The insert.** 50bce251 is LayeredMaterial's vertex program 06abca93 plus one insert, lines 828-1876 (748 of 764
  lines in order, the verifier's diff). It is a wind displacement of the position. Label: Read, with the verifier's
  corrections; the time and the material floats Inferred; the CPU writers of the wind data NOT CHECKED (Open).
  - Inputs. WindData: rows 164-166 a header, row 164.x the force count (an int) and 11 floats; then a fixed array of 8
    forces (`[8 x Force]`, listing type line 169), 18 rows each, force k from row 167 + 18k: row 167 the direction and,
    in .w, an alignment flag; row 168 the shape (0 box, 1 cylinder, 2 sphere, 3 everywhere) and its extents; rows
    169-171 a 3x3 direction matrix; rows 172-174 a 3x4 matrix into the shape frame; row 175.x the strength; row 176.z
    and .w the angle range and the noise speed; rows 177-184 a 32-entry falloff table. Rows 2968.x and .y: the fade
    constants. The camera position. FrameData row 1.x: the time (Inferred from use). Texture3D t28 (space 2). SBounds, a
    stride-32 buffer indexed per object (instance >> 2): the object's bounds center at +0, extents at +16. The
    GeometryBlock's q, T and s. CME +76, +80, +84 and +88 (written mat76 to mat88). The vertex: its local position, its
    local normal and its color R (leaf flutter), G (phase) and B (1 - B weighs the branch). The values the insert takes
    from earlier code are the handles and these only: no alpha, no UV, no tangent (CONFIRMED).
  - The four material floats (Inferred, structurally supported). CME +76..+96 are six consecutive floats (listing type
    line 156) and VegetationSettings holds six floats in its stored class layout (LeafFrequency, LeafAmplitude,
    BranchFlexibility, TrunkFlexibility and two DEPRECATED); 0x142902070 copies the component's lanes 1 to 3 and its
    +0x10 dword to desc +0x1034..+0x1040 (0x1429020DC..0x1429020FF, Read). The copy from the descriptor into the GPU
    record is not found: 10 instructions in `.text` use displacement 0x1034 and none copies into a record. Plant dbID
    0x9E holds 10, 0.02, -0.002 and 15.

**The displacement, in listing order** (Read, with the verifier's corrections applied):

1. Fade (837-864): fade = 1 - sat((|c - cam| - max(e) x s - r2968.x) x r2968.y), c and e the SBounds center and extents.
   Past the fade distance (branch %565) the vertex keeps its stored bits.
2. Rotate and scale (867-905): p = the q rotation of (position x s).
3. Sum the forces, for k below row 164.x, evaluated at the OBJECT position T (%568..%570, lines 935-946), not at the
   vertex: one wind vector w per object. Each force is its shape's falloff with its 32-entry table, times its strength
   (row 175.x), along its direction turned about Z by an angle built from (2n - 1) and the angle range, where n =
   t28.SampleLevel((T.x / 4, T.y / 4, time x speed / 4), 0) (1216-1221); when row 167.w is 1 an alignment branch runs;
   then the 3x3 of rows 169-171.
4. Header terms (1630-1714): m = |w| / s; the leaf gain mat80 x (1 + max(m - r166.z, 0) x r166.w); w' = w with its xy
   scaled by r164.y and soft-limited by r164.z; two object-phased sines at frequency 0.4 / (1 + r165.y / r165.z) + 0.2,
   with amplitudes lerped between r166.x and r166.y, give the oscillation osc on the axis w' rotated by (r164.w, r165.x)
   (1674-1682).
5. With zero summed wind (branch %1315, line 1724) the vertex keeps its stored bits. Otherwise P = p x r165.y; phase =
   G + 2 (T.x + T.y + T.z); t1 = t2 = time + (P.x + P.y + P.z) x phase and t3 = t4 = time + phase; A = 0.6 x |w' + osc|;
   four triangle waves (1722-1793) tri_i = |2 frc(A x mat76 x (2 frc(t_i x m_i) - 1) + 0.5) - 1| with m_i = 1.975,
   0.793, 0.375 and 0.193.
6. Leaf and branch: P.xy += n.xy x R x gain x (tri1 + tri2), where n is the LOCAL, unrotated normal (%480 and %481,
   lines 1797-1798) while P is in the rotated frame; P.z += mat84 x (1 - B) x (tri3 + tri4).
7. Main bend (1806-1813): b = (mat88 x 0.1 x |w| x 2 x P.z)^2, and P.xy += (w + 50 osc) x mat88 x 0.1 x b.
8. Keep the length (1814-1830): normalize(the bent P) x |P of step 5| / r165.y.
9. Back to the object (1831-1870): the displacement is multiplied by s (1835-1837), rotated back by the conjugate
   (q.xyz, -q.w), multiplied by the fade and added to the local position. That result (%1461..%1463) is used once, at
   lines 1915-1917, where it is scaled by s again; every line after it equals 06abca93's, so normals, tangents, UVs and
   the color are untouched (CONFIRMED). When GeometryBlock flag 0x4000000 marks +44 as two halves (1889-1909), the
   insert still uses the raw 32-bit float.

- **The rest pose.** With zero summed wind or past the fade distance the position is the stored mesh bit for bit: no
  static bend and no scale. Label: CONFIRMED (Read, Emulated), refined by the verifier. ⚠ With nonzero wind and all four
  material floats 0, the length round trip still moves x by 1 ulp (0x418BFFFF against 0x418C0000): "the stored mesh"
  needs zero summed wind or the fade, not inert material. ⚠ Under any wind there is a time-independent lean as well as
  the sway: with only the bend term active (mat76 = mat80 = mat84 = 0, r166.xy = 0) the times 0, 0.37 and 5 give the
  same bits 0x419BE2E9 0xC0D71592 0x42D155FC.
- **Emulated bits** (CONFIRMED: the verifier's interpreter executes the dxc listing text and reproduces the
  investigator's bits). Inputs: the investigator's CHOSEN wind constants and noise texel, plant dbID 0x9E's material
  floats, the vertex (17.5, -7, 105). Past the fade distance, with wind, at time 1 (rounded apart): 0x418C0000
  0xC0E00000 0x42D20000, the stored bits. ⚠ The low bits depend on whether the GPU fuses multiply-add and on its sin,
  cos, frc and rsqrt precision (both Open; the emulation rounds each operation correctly), and the wind values are
  chosen, not the game's, so the size of the sway the game shows is not known.

| Case | Each multiply and add rounded apart | Fused multiply-add |
| --- | --- | --- |
| no force, or one force of strength 0 | 0x418C0000 0xC0E00000 0x42D20000 (the stored bits) | the same |
| wind, time 0 | 0x419FC256 0xC0D718F7 0x42D0EC53 | 0x419FC1BE 0xC0D718F7 0x42D0EC54 |
| wind, time 1 | 0x41AA91CD 0xC0D99B54 0x42D0B1D8 | 0x41AA9168 0xC0D99B54 0x42D0B1D8 |
| wind, time 2.5 | 0x41A0C42F 0xC0DE9D21 0x42D0FDEB | 0x41A0C397 0xC0DE9D22 0x42D0FDEB |

- **Other passes** (CONFIRMED, Measured: the verifier's walk of all 39 Vegetation vertex programs; the pass roles
  Inferred from the outputs). Every id with bit 29 carries the same block: once in the depth- and shadow-shaped programs
  (0x20000208, 0x20000408, 0x20000608, 0x20000C08 and variants), twice in the motion-vector programs 0x...0008 (the
  current and the previous position; row 164 read 4 times). 0x408, 0x20408, 0x80408, 0xA0408, 0x2020408 and 0x20A0408,
  the 0xE08 group and 0x1008 / 0x2001008 carry none (0x1429E123D clears bit 29 for the last).
- **The color decode** (the verifier's added claim; Read, Measured). 50bce251 decodes COLOR with an exact divide by
  255.0 (lines 506-516) where 06abca93 multiplies by float32(1/255) (`fmul fast`, its lines 450-460). In IEEE float32,
  126 of the 256 byte values come out 1 ulp apart (0, 1 and 255 agree); on a GPU both are within D3D's division
  tolerance.
- Near misses: "the insert feeds the normals" (an earlier design's reading), refuted: the result is used only at lines
  1915-1917 and every later line equals 06abca93's; "the stride-32 buffer is per-vertex wind data", refuted: it is
  SBounds, indexed per object; "a static bend at time 0", refuted only for zero wind (the lean); "shadows use the
  undisplaced mesh", refuted for the bit-29 depth programs; "one wind vector per vertex", refuted: the falloff and the
  alignment read T.
- **Key byte 0 and key bit 25.** The component is BSMaterial::TranslucencySettingsComponent: key byte 0 is 0 when it is
  not Enabled, 1 when Thin, else 2, and a plant with a nonzero byte 0 would draw 0x22000808. Label: CONFIRMED (Read);
  the layout Measured (CLAS).
  - Read: the getter 0x1424E1440 keys on type global 0x1461FA2B4 (0x1424E14EF, section 16's Translucency global),
    registered with the string BSMaterial::TranslucencySettingsComponent at 0x14251EC5B..0x14251EC73. Without the
    component the getter gives (0x1424E14AA..0x1424E14DF) Enabled 0, Thin, FlipBackFaceNormalsInViewSpace and UseSSS 0,
    then 0.025, 0.5, 0.05, 0.03, 0.55 and 1.2.
  - Layout (CLAS, Measured): Enabled +0, Thin +4, FlipBackFaceNormalsInViewSpace +5, UseSSS +6, then the floats
    SSSWidth, SSSStrength, TransmissiveScale (+0x10), TransmittanceWidth (+0x14), SpecLobe0RoughnessScale and
    SpecLobe1RoughnessScale, and TransmittanceSourceLayer at +0x20; the verifier's reader places the floats inside a
    nested TranslucencySettings at +4.
  - Read, the rule in category 8's builder 0x142902070 (0x14290224C..0x142902275): Enabled 0 gives byte 0 = 0, Thin 1,
    else 2. In the same block FlipBackFaceNormalsInViewSpace goes to key byte 3 bit 0, and TransmissiveScale and
    TransmittanceWidth to desc +0xF38 and +0xF3C. It is a material component, not a mesh flag or a record.
  - Near miss: "VegetationSettings or a mesh flag decides bit 25", refuted: VegetationSettings is the getter 0x1424E2570
    (type 0x1461FA2A4) and drives key byte 2 bit 0x10 (technique-13 id bit 27), not byte 0.
- **Which materials set it** (Measured, the verifier's own reader over the objects with data whose shader model is their
  own or inherited through Parent; PARTIAL: the plant count CONFIRMED by a third program, the other models' counts the
  verifier's corrections). VegetationStandard2Layer: 98 objects, translucency on none, so no plant draws 0x22000808; 97
  of the 98 resolve VegetationSettings Enabled. The database holds hashes, not names: the 98 are listed by dbID
  (`verify/w16_cdb_census.txt`). These count the material component, not key byte 0 (for category 6 section 13 reads key
  byte 0 as 0). Other models:

| ShaderModel | Translucency Enabled |
| --- | --- |
| VegetationTranslucent2Layer | 19,684 of 19,684, all Thin |
| VegetationTranslucent1Layer | 19,930, all Thin (the investigator counted 102) |
| TranslucentTwoSided1Layer | 107 of 108 |
| TranslucentThin1Layer | 47 of 50 |
| Skin5Layer | 30 |
| BodySkin2Layer | 21 |
| BodySkin1Layer | 20 |
| EyeWetness1Layer | 3 |
| 1LayerMouth | 3 of 4 |
| 1LayerStandard | 3, all Thin (the investigator missed them) |
| Eye1Layer | none (the component is present on 10) |

- **What 0x22000808 changes** (CONFIRMED: Read, Measured). Vertex 549ba93b against 50bce251: 1,743 of 1,749 lines in
  order; the only differences are the material record (t11, stride 368, instead of t9, stride 288) and the floats read
  at +44..+56: the same displacement. Pixel 08461b90 against 8903b289: 1,545 of 1,571 lines in order; the layer cap 5
  becomes 6 (lines 331/344 and 647/677); a SampleBias of the texture at record +36 is added to the layer UVs (456-475,
  1173-1174, 1764-1765); SV_Target0.w is a packed 4 + 4-bit value of record +288 and +292 instead of 0 (2037 against
  2094); a new SV_Target3 = (+304, +308, +300, +296 x 0.5 x tex) (2068-2106). 08461b90 equals LayeredMaterial 0x04000807
  (815f4f36), body skin's translucency program (section 16), on 1,625 of 1,625 normalized lines. The merge arithmetic is
  the same; its inputs (the cap, the UV offset, the record layout) and its outputs are not. No plant takes it. Near
  miss: "bit 25 is an extra layer or a different alpha rule", refuted.
- **The per-object switch** (CONFIRMED, Read at 0x1429E35B1..0x1429E3669). t = [[0x145975068] + 0x148]; i = [[t +
  0x40] + (handle & 0xFFFFFF) x 4]; the byte is [[t + 0x3C8] + i x 4 + 2]. With bit 0 set, key types 6, 7 and 8 become
  13 through 0x14241D000(&key, 0xD) and key byte 3 bits 2-3 take the byte's bits 1-2; every other type becomes 1.
  Otherwise bit 3 with type 0x22 sets key byte 7 bit 2.
- **Who writes the byte** (Read; the roles Inferred from RTTI class names and strings; the investigator had left it
  Open). 0x14290FB90 is an accessor that returns &column[i] (0x14290FC12..0x14290FC23), not a copier of whole elements,
  and its three call sites write byte 2:
  - 0x14062660C `or [rax+2],3`, with bit 2 from [x + 0x31], in 0x140625D40, which references `landscape\grass\` and
    `meshes\landscape\cellgrass\`: landscape grass sets bits 0 and 1.
  - 0x14242B353 `(b & ~2) | 5` in 0x14242AF10 (section 16's scene visitor), run by the lambda (vtable 0x144D6BBA0) that
    0x14242AE40 visits with. 0x14242AE40 is called from 0x140369860 (called by 0x1403DF5F0, slot 10 of the
    BGSDynamicLODBlock vtable) and from 0x141424100 (called by 0x14141C420, slot 1 of
    StarMap::SurfaceMap3DScene::Scene): dynamic LOD blocks and the star map's surface scene set bits 0 and 2 and clear
    bit 1.
  - 0x140E4A887 `or [rax+2],8` in 0x140E4A700, which references `SkinnedDecal`: bit 3 only, not bit 0.
  - Measured (linear register tracking): of the 377 functions that load 0x145975068, only these paths write the column.
    A write that bypasses the accessor is not excluded (item 16).
- **Ids and programs** (PARTIAL: the id formula Read at 0x1429E16D0..0x1429E1730, the programs Measured). The pass-4 id
  is 0x80D plus bit 25 from key byte 0, bits 26 and 28 from key byte 2 & 0x28, bit 27 from key byte 2 & 0x10
  (VegetationSettings Enabled), bit 31, bits 29 and 30 from key byte 3 bits 2-3 (the per-object bits 1 and 2) and
  bit 33. The writers always set bit 1 or bit 2 with bit 0, so a technique-13 id always has bit 29 (grass) or bit 30
  (dynamic LOD blocks, the star map); "a plant gets 0x0800080D" is refuted. The programs are in the table below.
  - f4e467a9 is 44d3aee0 plus one per-instance half float (instance +28) that multiplies three color channels (its lines
    1794-1798).
  - 44d3aee0 against 0x806 (56180cec): 1,343 normalized lines in order; against 0x807: 1,338. COLOR0 becomes TEXCOORD4
    in the same register, and 0x806's (flags & 3) == 3 block (its lines 715-740) is deleted (what that block multiplies
    by is NOT CHECKED here; section 19 reads it: the vertex color times the detail texture's RGBA). Pixel equality
    with 0x806 and 0x807: Open.
  - The grass plant vertex program b7ca1f10 has a different wind (the verifier's reading): an instance record (a
    half-float quaternion, a position, a packed scale), a gate on the squared camera distance below r2968.z, the same
    force loop, an amplitude of CME +80 times the scaled height, the length kept with the vertex alpha times |p|, and a
    distance sink (r2967.y and .z) that lowers z. Its color decode is the multiply by 1/255, and without a color stream
    it reads 1.0.
  - Near miss: "only plants are switched", refuted: types 6 and 7 are switched alike.

| Objects | Id | Pixel program | Vertex program |
| --- | --- | --- | --- |
| a plant (key type 8) drawn as grass | 0x2800080D (0x6800080D) | f4e467a9 | b7ca1f10 (6b836d9f) |
| a plant in a dynamic LOD block or the star map | 0x4800080D | 44d3aee0 | 4184c932 |
| key type 6 drawn as grass | 0x2000080D | f4e467a9 | 0b0cf1f7 |
| key type 6 in a dynamic LOD block or the star map | 0x4000080D | 44d3aee0 | 932b16f7 (no wind) |

- **A model drawn on its own** (CONFIRMED, decidable statically in part: the writer census tracks registers linearly,
  item 16; the investigator had called it not decidable). A placed reference of key type 6, 7 or 8 is switched to
  technique 13 only when it is drawn as landscape grass, inside a BGSDynamicLODBlock or in the StarMap surface scene;
  otherwise it keeps its own technique (6, 7 or 8, section 16). BMT's single-model routes (Model Tools, Explore >
  Assets, render model) draw none of those three, so the models its layer stack admits (key type 6) are unaffected
  there.

**BMT against the game** (the verifier's table, rows a1 to d). Since `12eb562b2` BMT admits VegetationStandard2Layer at
rest (StarfieldBlenderParameterMap): plants draw both layers standing still, and it has no Starfield vertex
displacement: its only
wind is the Fallout and Oblivion SpeedTree and tall-grass wind of ReferenceRenderer12 (read at `f42ae727f`). Nothing
here is parity with the game or an owner's approval:

| Question | The game | BMT | Label |
| --- | --- | --- | --- |
| A plant at rest (zero summed wind, or past the fade distance), technique 8 | the stored mesh, drawn with pixel program 8903b289, which is LayeredMaterial's 0x807 | the stored mesh; BMT's layer stack (the world view since `fbdc9b496`, its use of the layer shader not yet seen in a run; the asset routes since `2feedf974`) evaluates 0x807's merge, the listing this program is, and plants draw their layers since `12eb562b2`, as the game draws a plant drawn on its own in still air (distant stand-ins not read) | CONFIRMED (Read, Emulated) |
| A plant under wind | the positions move: a time-independent lean and the sway; normals, tangents, UVs and color unchanged | the stored mesh: BMT draws no wind | Read with the verifier's corrections; time and the material floats Inferred; the wind writers Open |
| Shadow, depth and motion-vector passes | the bit-29 programs carry the same displacement | no displacement in any pass | CONFIRMED (Measured, 39 programs) |
| Key bit 25 | no plant sets it (0 of 98), so 0x22000808 is never drawn for a plant | not used: no plant sets it, and BMT has no translucency program for plants | CONFIRMED (Read, Measured) |
| Technique 13 | only on the landscape grass, dynamic LOD block and star map surface paths; key type 6 unaffected elsewhere | the single-model routes draw none of those | writers Read; roles Inferred |
| Tint and detail mask in the plant pixel program | 8903b289 against 0x806: the merge region is identical; the hunks are lines 236-263, the cap 4 against 5 (306/331, 618/647), the camera-row index (369/394), 1904-1933 and a branch at 1979 taken when a value equals -2.0 | 0 of 98 plants use a detail mask; elsewhere BMT's stack draws no detail mask (section 15's stated approximations) | Measured |
| To draw the sway | WindData rows 164-310 and their values, the time, the t28 volume, the CME +76..+88 floats, SBounds, the GeometryBlock transform and the vertex color R, G and B | BMT has none of them for Starfield | the inputs Read; their values Open |

**Open after this read** (the verifier's list, numbered on from section 16's; item 16 from its report):

  9. The CPU writers of WindData (rows 164-310) and their values, NOT CHECKED by the verifier. The investigator followed
     the weather update 0x140D6D013..0x140D6D07E: it computes values from fWindLowestFrequency (0.5, setting
     0x145ED6B30) and fWindHighestFrequency (4, 0x145ED6B50) and stores five floats at 0x145E91A18..0x145E91A28 through
     0x14083C880 (dirty bit 0x80 at 0x145E610D8); the copy into the constant buffer was not found. Settles it: one frame
     capture of those rows under known weather.
  10. The Texture3D bound at t28 (space 2). Settles it: the descriptor in a capture.
  11. That FrameData row 1.x is the time (Inferred from use). Settles it: two captures one second apart, or its CPU
      writer.
  12. The copy of desc +0x1034..+0x1040 into CME +76..+88 (Inferred, structurally supported). Settles it: capture plant
      0x9E's t9 record and expect 10, 0.02, -0.002 and 15 at +76.
  13. Whether the technique-13 pixel programs 44d3aee0 and f4e467a9 draw the same pixels as 0x806 and 0x807: emulate
      both on one input.
  14. What [rbp] & 2 (id bit 31) is in 0x1429E15A0.
  15. Whether the GPU fuses multiply-add, and its sin, cos, frc and rsqrt precision (the investigator's point), which
      set the low bits of the emulated sway.
  16. Whether any write to the per-object column bypasses the accessor 0x14290FB90 (the scan tracks registers linearly).
      Settles it: log the byte at 0x1429E35E4 for one frame on a planet with flora.

**Evidence** (under `TestOutput/re-wave-20261029-newgen/SF-PLANTS/`): the investigator's `re/REPORT-from-journal.md`,
its scripts p01 to p21 and its listings under `re/shaders/`; the verifier's `verify/VERDICT.md` and
`verify/REPORT-from-journal.md`, its loader `w_pe.py` and database reader `w_cdb.py`, `w10_insert_compact.txt` (the
insert), `w12_interp.py` and `w12_interp.txt` (the executed listing and the bits), `w13_allveg_vs.txt` (the 39
programs), `w16_cdb_census.txt` (the counts and the 98 dbIDs), `w03_table148.txt`, `w04_callers_*.txt`, `w05_func_*.txt`
and `w06_tab148_funcs.txt` (the per-object writers), `w08_vs_lm_veg.txt`, `w15_*.txt` and `w18_*.txt` (the program
diffs), `w19_ps_806_plant.txt` (the plant pixel program against 0x806), `w11_color_unpack.txt` (the color decode) and
the dxc listings under `verify/shaders/`, all in `verify/`.

## 18. StandardMaterial's vertex decode and the category-6 merge, read in the game (Read, Emulated, Measured)

Lane SF-VS-STANDARD (2026-11-13) read what sections 12 and 16 took from LayeredMaterial's listings for category 6
(section 16's Open item 8): how StandardMaterial's vertex program decodes the second UV set and the vertex color,
which bits of the category-6 pixel programs pick the second set, and whether 0x806 merges as 0x807 does. An
investigator and an independent verifier, whose corrections win: what is written here is the verifier's final table,
a correction stated as the corrected value. Both read statically with their own scripts: a walk of the shader package
of section 1 (the verifier's: the one stored entry, 236 techniques, the walk tiling to 4 bytes of the end), dxc
listings (Windows Kits 10.0.26100, dxcompiler 1.9.2602.17) and each its own float32 interpreter of the listing text
(the verifier's semantics: one rounding per operation, FMad unfused, a dot product as rounded products summed left
to right, Rsqrt one rounding, derivatives 0, textures functions of their heap index and coordinates). No executable
was opened. BMT's code was read as committed before this read: `starfield_layer_stack.hlsli` as added in
`575b80b96`, `starfield_layer_stack_draw.hlsli`, `StarfieldLayerMergeRules` and `StarfieldBlenderParameterMap` as
last changed in `fbdc9b496`, `GpuMeshBufferFactory12` in `ba5035b83`. The verdict is settled-in-part: every row is
settled but BMT's normals, which is corrected. Receipts: `TestOutput/re-wave-20261029-newgen/SF-VS-STANDARD/`
(`re/`, `verify/`, `verify/VERDICT.md`). Listing lines are the verifier's (they match the investigator's):
947082cf's for the vertex side, 0x806's (56180cec) for the pixel side, unless named. CME is CommonMaterialEntry.

- **The programs.** 947082cf (12,664 B) is the only vertex program of 0x806 and 0x04000806: both stage-0 rows are
  program 5 of StandardMaterial's 20 (27 stage-0 rows; 23 stage-4 rows over 20 programs), no hull, domain or compute
  row exists for either id, and they are the only StandardMaterial rows with low bits 0x806. Pixel programs 56180cec
  (0x806) and 0e220651 (0x04000806); 06abca93 serves six LayeredMaterial ids. Label: Measured (the verifier's walk;
  the investigator's agrees). That category 6 asks for these two ids is section 16's read (0x1429E1790), not re-read
  here. Near miss: a separate count-1 vertex program, refuted by the one program index and hash.
- **Stream addressing** (Read). The only input is SV_VertexID. MeshBlock (52 B) words +4 (the first UV), +8 (the
  second) and +12 (the color) address heap[(w & 0x3FFF) | 0x8000] at byte ((w >> 6) & 0xFFFF00) + 4 (vid & 0xFFFF)
  (lines 11, 232-234, 922-930, 937-944, 951-958), as section 16 read in 06abca93. Added: the record index is
  WaveReadLaneFirst of SDrawParams[cb0[0].x + (vid >> 16)].word0 (233-240, 916). The type names come from type
  annotations: Inferred names, Read uses.
- **The second UV set** (Read, Emulated). TEXCOORD0.zw = (f16 of the low half, f16 of the high half) of the +8 word,
  with no scale, offset or flip (lines 948-950, through the phis to the stores 1005-1006); .xy is the +4 word the
  same way (934-936, stores 1003-1004). Emulated: the word 0x3E003400 gives zw = (0x3E800000, 0x3FC00000) = (0.25,
  1.5). Near miss: swapped halves would give (1.5, 0.25), refuted.
- **The vertex color** (Read, Emulated, Measured). COLOR0 = bytes 2, 1, 0, 3 (bits 16-23, 8-15, 0-7, 24-31), each
  MULTIPLIED (`fmul fast`) by float32(1/255) = 0x3B808081, which the listing spells as the double 0x3F70101020000000
  (lines 962-975, stores 1016-1019): LayeredMaterial's form, not the Vegetation program's division (section 17's
  color decode). The probe word 0x80402010 gives (0x40, 0x20, 0x10, 0x80) x float32(1/255). Over the 256 byte values
  947082cf equals b x float32(1/255) on all 256 and correctly rounded b / 255 on 130; the other 126 are 1 unit in the
  last place apart; bytes 0, 1, 64, 128 and 255 agree, and 255 gives exactly 1.0 (0x3F800000).
- **The same decode as 06abca93** (Read, Emulated). The dataflow trees of all eight outputs (TEXCOORD0.xyzw and
  COLOR0.xyzw) are identical in 947082cf and 06abca93; 06abca93's block under bit 26 (its lines 784-811 and the f16
  pairs at 804-968) reaches no UV or color output (that it scales positions is Inferred). The verifier's correction:
  the decode slices do not match line for line in order (36 of 47 / 52: 06abca93 hoists its record loads), so the
  proof is the dataflow, not a line match. The whole programs match on 638 of 763 / 747 normalized lines in order
  (15 hunks: the decode moved into a third wave loop, the uint output, and the bit-26 block). The uint is TEXCOORD2
  in 947082cf and 0x806's pixel input, TEXCOORD1 in 06abca93 and 0x807's: each pair links to its own program.
- **The defaults** (Emulated: whole-program runs of 947082cf, 06abca93 and 50bce251). On 0x14292DB00's buffers
  (section 16) TEXCOORD0.zw = (0x00000000, 0x3F800000), that is (0, 1), and COLOR0 = 0x3F800000 four times, white; on
  0x14292F0B0's every output is 0. TEXCOORD0.xy is unaffected (0x3C003800 gives (0.5, 1.0)).
- **Channel Two in the category-6 pixel programs** (Read; Emulated for the mask and for 0x04000806). A set bit selects
  .zw (u from the pair {x, z}, v from {y, w}): layer 0 on CME +112 bit 0 (lines 379-396); layer i on +112 bit i, its
  words at +168 + 8i (765-786); the mask of blender slot c = i - 1 on +216 bit c, its words at +240 + 8c (668-693,
  the sample at 708). Added to sections 12 and 13: the detail mask has its own switch, the CME +48 word (nonzero
  selects .zw; lines 287-288, 332-342), beside its present word +32 (282-283, 331), its index +36 (337, 354) and its
  transform words +40 and +44 (284-286, 344-353); it is a plain Sample through s14 (357), not a SampleBias.
  0x04000806 has layer 0 only, on +112 bit 0. Emulated: a slot-1 mask on channel Two of a mesh without the set
  samples at (0.125, 3.25) = (0 x 2 + 0.125, 1 x 3 + 0.25), and 0x04000806's layer 0 at (0.25, 3.5). Near miss: the
  mask bit keyed by the layer i, refuted (line 668 shifts +216 by i - 1, line 765 shifts +112 by i).
- **The vertex color in 0x806** (Read, Emulated). It enters only the vertex tint (section 7's polynomial with the same
  constants, then the alpha as stored), the detail product (flags & 3 == 3) and the selector
  UMin((+212 >> 2(i - 1)) & 3, 3) (lines 443-475, 507, 720-723, 735-738, 844-876, 909); the weights are section 5's:
  k = vc[sel] x m under flag bit 0, else m, and PositionContrast's h = vc[sel], else 0.5, with m2 from m. A whole run
  under white paint gives the tint's rgb 0x3F800439 for layer 0 and layer i, alpha 0x3F800000; PositionContrast (P
  0.45, C 0.7) gives h = 1.0 and f = 1.0 exactly, and paint 0.5 gives f bit-equal to the unflagged h = 0.5. 0x04000806
  under white paint: a Lerp tint 0x3F800439, a Multiply tint the texel x 1.000129; under zero paint the texel and 0.
  So section 16's "What the defaults do to a stack" holds for both category-6 programs where it was run.
- **0x806 against 0x807** (Emulated with the verifier's interpreter; Read for the differences). On ten stacks of 2 to
  4 layers (two layers of PositionContrast with and without the paint flag, under white, 0.5 and byte-120 paint, with a
  vertex tint; three layers with a mask or a layer on channel Two, with and without the set; four layers of Linear
  with the reoriented normal, Additive and LinearLight under white and colored paint, and of CharacterCombine, Skin
  and a reoriented PositionContrast), every paired value statement, the merge exit (0x806 lines 1854-1861, 0x807
  1883-1890) and SV_Target0 to 2 are equal bit for bit (657 to 868 statements a stack). The control, a count word of
  5 that the CPU never writes, differs (409 of 786 equal) through the cap: UMin(.., 4) at 0x806's lines 306 and 618
  against UMin(.., 5) at 0x807's 331 and 647. The bias register (0x806's fixed c135.z at 369; 0x807's
  c(135 + 7 cb(space5)[0].y).z at 394-399) differs only in SampleBias arguments: with camera index 1, 0x807's take
  row 142 (0.75 in the run) while 0x806's stay at row 135 (0.25), the mip level only, never merge arithmetic. 0x807's
  tail is Read: CME +160 == -2.0 multiplies the albedo by cb(space2)[1].z (1979-1993), and +136 bit 9 makes the
  normal's z -|z| (1994-2016); 0x806 has neither. 0x04000806 against 0x20000807, value by value on five runs (both
  tints, zero paint, channel Two, colored paint with a normal intensity of 0.7): every paired statement and all three
  targets equal. Near miss: "0x806 merges differently from 0x807", refuted; the count-5 control shows that the rig
  sees a difference.
  - Kept out of every run: the detail mask (0x806 lines 282-368 and 715-730) and the constant Multiply tint's color
    space (485-500 and 886-902, applied at 513 and 915). Both are read in section 19 (item 20).
- **BMT against 0x806** (Read, Emulated: a float32 model of `starfield_layer_stack.hlsli` and
  `starfield_layer_stack_draw.hlsli`, fed the game's texels, masks and COLOR0; the verdict's row is PARTIAL: the albedo
  CONFIRMED, the normals refuted).
  - The albedo BMT's merge computes equals 0x806's on every stack when the model is given the coordinates and the
    paint the game reads: a mesh without colors run with white paint, a channel-Two mask without the set at (0, 1).
  - ⚠ The reoriented normal: BMT writes 1.0 / sqrt(x), two roundings (`SfReoriented`, `starfield_layer_stack.hlsli`
    lines 128 and 135; its CPU statement `StarfieldLayerMergeRules.Rsqrt`, `Div(1f, MathF.Sqrt(x))`), where 0x806 and
    0x807 use one dx.op Rsqrt (0x806 lines 1182, 1196, 1240, 1254, 1316, 1330). The normal's xy differs by 1 to 2
    units in the last place on 4 of the 10 stacks (S1: 0xBEC9E076 0xBDB1B518 in the game, 0xBEC9E078 0xBDB1B519 in
    BMT; S4: 0x3EC76448 0x3F0207FF against 0x3EC76449 0x3F020801); a stack without a reoriented blend shows none,
    and S2b, S3c, S4b and S4c, which have one, show none either. Modeled with one rounding, BMT equals 0x806 on
    all ten. The two forms differ on 46,130 of 200,000 random float32 inputs (23.07%). On a device both are
    approximations (item 17).
  - ⚠ The vertex color: BMT's is the R8G8B8A8_UNorm input (`GpuMeshBufferFactory12.InputElements`), modeled as b /
    255 (Inferred: the format is declared, no conversion text was read), where the game multiplies by float32(1/255).
    How far the 1-unit gap reaches depends on the stack: not at all in a PositionContrast stack under byte-120 paint,
    whose window gives f = 0; with a paint-weighed Linear blender a b / 255 model differs at the merge exit on 15 of
    256 bytes, and fed the game's COLOR0 on none.
  - BMT follows 0x807 only where it cannot matter: its cap of 5 (`starfield_layer_stack.hlsli` lines 17 and 331,
    `starfield_layer_stack_draw.hlsli` line 222) is unreachable, because BMT's count for category 6 is
    min(L, B + 1, 4) (`StarfieldBlenderParameterMap`, line 233); with a count of 5 BMT's exit is 0x807's, with 4
    0x806's. Its header cites 0x807. BMT applies no sample bias and has neither of 0x807's tail statements, so there
    it matches 0x806 by omission.
  - At `fbdc9b496`, the code this read compared, BMT did not take the game's defaults: a mixer or tint that reads the
    vertex color on a mesh without a COLOR stream kept the base layer (`no-vertex-colors:`), and a layer or mask on
    channel Two kept it whether or not the mesh has the set (`uv-channel:`), where the game reads white paint and
    samples .zw, or (0, 1) without the set (sections 15 and 16). Since `69fc14d0c` (SF-LAYERS part-b2) BMT draws a stack
    with white paint on a mesh without colors and samples (0, 1) for channel Two on a mesh without the set; on a mesh
    that has the set it still keeps the base layer (`uv-second-set:`). It draws no detail mask (section 15).

**Open after this read** (the verifier's list, numbered on from section 17's):

  17. Device-level last bits: the game's statements are `fast` (a driver may contract them and approximate the divide
      and Rsqrt) and BMT's `precise`, and Rsqrt and sqrt-then-divide are both hardware approximations (as item 15 for
      the sway). Every bit-exact statement of this section holds under one rounding per operation, FMad unfused.
  18. BMT's R8G8B8A8_UNorm vertex-color conversion, modeled as correctly rounded b / 255 (Inferred): it decides
      whether the 126 one-unit bytes show on a device.
  19. The mip level of a channel-Two constant coordinate (mip 0, Inferred in section 16) and the sample bias: BMT
      applies none; the game takes c135.z in 0x806, or the per-view row in 0x807; the register contents are not read.
  20. The detail mask (0x806 lines 282-368 and 715-730) and the constant Multiply tint's color space (485-500 and
      886-902, applied at 513 and 915), kept out of every run: read in section 19 (the detail rule Read in 0x806 and
      0x807, the tint word Read with the pow Emulated, the loaded view Read and Emulated). Neither is run through a
      whole program by an interpreter, and what stays open is section 19's items 23 to 31.
  21. For category-6 objects on the MeshInstancePatch route (technique 13): section 17 names the programs
      (0x2000080D and 0x4000080D; pixel f4e467a9 and 44d3aee0, vertex 0b0cf1f7 and 932b16f7) and item 13 asks for
      their pixel equality; how 0b0cf1f7 and 932b16f7 decode the second UV set and the color was not read.
  22. The CPU choice of 0x806 and 0x04000806 for category 6 (section 16, 0x1429E1790) was not re-read in this lane.

**Evidence** (under `TestOutput/re-wave-20261029-newgen/SF-VS-STANDARD/`): the investigator's
`re/REPORT-from-journal.md`, its scripts w01 to w09 with their outputs and its listings under `re/shaders/`; the
verifier's `verify/VERDICT.md` and `verify/REPORT-from-journal.md`, `v01_pkg.txt` (the package walk and the program
index), `v02_lldiff.txt` (the line diffs), `v03_interp.py` (the interpreter), `v04_vs_tree.txt` (the dataflow trees),
`v05_vs_emu.txt` (the vertex runs and the byte sweep), `v06_ps_runs.txt` (0x806 against 0x807 and the BMT model),
`v07_debug_s3c.py`, `v08_extra.txt` (white paint, 0x04000806 and the bias), `v09_paint_sweep.txt` (the 15 of 256),
`v10_single_vs_807.txt` (0x04000806 against 0x20000807) and the dxc listings under `verify/shaders/`
(`SM_vs_806.ll`, `SM_ps_806.ll`, `SM_ps_4000806.ll`, `LM_vs_807.ll`, `LM_ps_807.ll`, `LM_ps_20000807.ll`,
`VG_vs_20000808.ll`), all in `verify/`.

## 19. Constant tints, single-layer program and detail mask, read in the game (Read, Emulated, Measured, Inferred)

Lane SF-TINT-DETAIL (2026-11-13) read the two things section 18 kept out of its runs (item 20), the constant tint's
color space and the detail mask: in which color space Starfield applies a layer's constant tint, how the engine views a
loaded color texture (section 12's Open item 3), what its single-layer program computes, and how a blender's detail mask
weighs a layer. An investigator and an independent verifier, whose corrections win: what is written here is the
verifier's final table, a correction stated as the corrected value, a PARTIAL row only in its confirmed part. Both read
statically with their own scripts, the verifier importing none of the investigator's: Starfield.exe (7e9adb14...9d28,
the file of sections 12 to 17) through a PE mapper with capstone, some of its routines emulated in unicorn on the game's
own bytes; the material database dffdfff8...ad1d (105,037,616 bytes) through BA2 and `.cdb` readers with Parent-chain
inheritance (the verifier's own; the investigator's the SF-GATE-READS verifier's, copied unchanged); and the programs
0x806 (56180cec), 0x04000806 (0e220651), 0x807 (8903b289) and 0x20000807 (9972bf33), re-extracted by each reader's own
package walk and listed with dxc -dumpbin. The Vegetation program 0x20000808 is 8903b289 byte for byte, so plants run
0x807's code. No executable was run, and no Ghidra, REA or game was used. The investigator's unicorn runs of the tint
conversion failed on VEX instructions over xmm8 and above, as it states: the words those runs gave are an emulator
failure, never data; it read that conversion instruction by instruction, and the verifier emulated the game's pow, which
is legacy SSE. The verifier read BMT at `69fc14d0c`; this section's BMT statements were re-read at `971034142`, where
none of the files they name differs. The verdict is settled-in-part. Receipts:
`TestOutput/re-wave-20261029-newgen/SF-TINT-DETAIL/` (`re/`, `verify/`, `verify/VERDICT.md`). Listing lines are the
verifier's; CME is CommonMaterialEntry and MB MaterialBlenderEntry.

- **The loaded view.** A material's color texture is a TYPELESS resource viewed in the file's own format: an sRGB file
  samples linear light, a UNORM file its stored values. Label: CONFIRMED for a new resource (Read; the format routines
  Emulated); one creator sub-path Open.
  - Read, the streamer: the getter 0x1428F8420 returns &[0x1461FAC18], and only three code sites store to that slot:
    0x1428F8451 (the lazy default 0x14852D8C8, vtable 0x144DA8E20, TextureDB::ErrorStreamer), 0x14189A0F7 (it registers
    0x1482F9138) and 0x14248E646 (it stores 0); all 62 calls of the getter were checked. At registration 0x14189A0E3
    writes the ManagerBase vtable 0x144D72C08 (slot 1 the import thunk 0x143663148), and eight instructions later
    0x14189A140/0x14189A147 overwrite it with the Manager vtable 0x144D72B48, whose slot 1 is 0x14248F610; 0x14248E6C3
    writes the same vtable at object +0x14B8. So a material request reaches 0x14248F610. The verifier's correction: this
    rests on reading the vtable stores, not on the RTTI layout the investigator named as its weakest link.
  - Read, the request byte: 0x142905770 builds the request with word +0x14 = 0x100 (0x1429057FA), so byte +0x14 is 0
    whatever the arguments; 0x14248F811 reads it; 0x1424C2126/0x1424C212A store it at texture +0xD5; 0x1424C22DC passes
    texture +0xD5 as the 10th argument of 0x1428FAF60, which stores it at local +0x16 (0x1428FB20A/0x1428FB211). The
    load request's block +0xF0/+0xF4/+0xF6, copied as a unit at 0x142A0B141..0x142A0B16F, has that local's layout (+0x10
    float, +0x14 word, +0x16 byte), so local +0x16 reaching request +0xF6 is Inferred from the layout; every store on
    the way is Read. The strip gate `cmp byte [r15+0xF6], 0` at 0x1428FD0F6 skips the strip 0x142A06DC0.
  - Emulated on the game's bytes, every DXGI value 0 to 115: file format to code 0x142A05530, the strip 0x142A06DC0,
    code to DXGI 0x1429CFDE0, the resource switch 0x142AFEEFE and the view switch 0x142A1121D; the view is created
    through `call [rax+0x90]` at 0x142A113B3.

| DXGI file format | 0x142A05530 code | strip 0x142A06DC0 | resource (0x142AFEEFE) | view (0x142A1121D) |
| --- | --- | --- | --- | --- |
| 29 R8G8B8A8_UNORM_SRGB | 0x28 | 0x24 | 27 | 29 |
| 72 BC1_UNORM_SRGB | 0x6C | 0x6B | 70 | 72 |
| 78 BC3_UNORM_SRGB | 0x70 | 0x6F | 76 | 78 |
| 99 BC7_UNORM_SRGB | 0x78 | 0x77 | 97 | 99 |
| 28, 71, 77 and 98 (UNORM) | its own code | unchanged | typeless | its own format |

- Near misses of the view: a strip table exists, but it runs only under request +0xF6, which material slots never set;
  "a typeless resource with a UNORM view" is refuted by the view column. Added by the verifier: the resource keeps the
  typed format only when [device+0x15C] and request flag 0x40000 are both set (0x142AFEEE8..0x142AFEEF8), and the view
  is unaffected; with a nonzero 5th argument the slot loader calls 0x1428FC150 instead of the streamer (0x1429057BD), a
  cache lookup of a texture loaded elsewhere, whose view is that loader's: a layer slot passes layer desc +0x24A there
  (0x142906B5F), the detail and texture-set slots pass 0.
- Open (the loaded view): when the load request carries an existing resource (rdi = request +0x40 at 0x1428FD110, taken
  when request +0x70 is 0), the creator takes the view format from that resource's own description
  (0x142A106E8..0x142A1072D, later 0x142A10F21); when +0x40 is set and what format that resource has are not read. A
  typeless BC resource could not be viewed that way, so this path is not that of a new resource. NOT CHECKED: the loose
  TinyDDS check at 0x142A07173.
- BMT at `971034142` (the loaded view): `DdsGpuTexturePayloadParser` (Rendering/Gpu/D3D12) maps each UNORM and sRGB pair
  (71 and 72, 74 and 75, 77 and 78, 98 and 99) to one payload, and `GpuTextureFormatHelpers12.ToDxgiFormat` maps the
  payload to a UNORM format (`GpuTexturePayloadFormat.BC1 => Format.BC1_UNorm`); no sRGB DXGI format occurs under
  Rendering/Gpu. So BMT samples stored values; only its layer stack decodes them, after filtering (section 15).
- **The tint word** (CME +140 + 4k). Label: CONFIRMED (Read; the pow Emulated; the rounding mode Assumed).
  - Read: 0x1429002D5 calls the Color getter 0x142536BB0, then 0x1429002DA..0x14290037D clamps to [0, 1]; tests
    `vcmpltps` 0.04045 < x; takes pow((x + 0.055) x 0.9478673, 2.4) through 0x14374DD60, a jmp to 0x143750900, else x x
    0.07739938; takes the alpha raw through the lane mask 0x144A47570 (FFFFFFFF three times, then 0); clamps, multiplies
    by 255, shuffles with `vshufps 0xC6` (byte 0 B, 1 G, 2 R, 3 A), converts with `vcvtps2dq` and packs with saturation;
    the word is stored at layer desc +0x240 (0x1429003A3). The CME +0x8C + 4k store reads holder +0x164
    (0x1429EF1A1..0x1429EF1A7); the copy from the descriptor to the holder rests on section 14's row 16.
  - So word = round_even(255 x clamp(decode(clamp(c)))) for each of R, G and B, decode the exact piecewise sRGB decode,
    and alpha = round_even(255 x clamp(a)); round to nearest even is the default MXCSR, Assumed.
  - Emulated, the pow (the verifier's correction: no longer Open): 0x143750900 is legacy SSE and touches no xmm8 or
    above in its first 0x700 bytes, so unicorn runs it; 0.5^2.4 gives 0.18946455; on 16,000 random bases 214 differ from
    a correctly rounded float32 pow, by at most 1 unit in the last place. Applied to all 117,066 pow-branch channels of
    the 39,764 single-layer constant tints, it changes no byte (9 channels lie within 1e-3 of a tie): the game's pow is
    exact on the retail data.
  - Read, the getter's default: with no Color component anywhere in the chain 0x142536BB0 returns (0, 0, 0, 1)
    (0x142536C1F..0x142536C26). The database never reaches it: the code roots, dbIDs 2..7, carry no component there, and
    an absent color is the code root's (1, 1, 1, 0) (section 14, row 16; Inferred here from the earlier lanes).

| Material | Color | Game word | RGBA | BMT's stack | BMT's single-layer RGB |
| --- | --- | --- | --- | --- | --- |
| asteroid, layer 0 | (0.766765 x 3, 0) | 0x008C8C8C | (140, 140, 140, 0) | the same | the same |
| veiny rock, layer 0 | (1, 0.793075, 0.691011, 0) | 0x00FF976F | (255, 151, 111, 0) | the same | the same |
| neon cap, layer 1 | (0.457114, 0.471071, 0.480095, 1) | 0xFF2D3032 | (45, 48, 50, 255) | the same | the same |

- Measured (the verifier's model, the 39,764 single-layer constant tints): BMT's
  `StarfieldBlenderParameterMap.EncodeConstantTint` matches every channel. It packs R in the low byte, not the game's
  BGRA order, and `StarfieldLayerStackRecordTable` unpacks it in that order (`UnpackRgba8`, each byte / 255) into the
  record's tint. The single-layer quartic (`StarfieldMaterialColorPolicy.SrgbExpand`, then `ToUnorm8`) is 1 step off on
  644 and equal elsewhere; over a 1e-6 grid of [0, 1] it differs from the exact decode by 1 step on 76,598 of 1,000,001
  inputs. The single-layer paths refuse a color outside [0, 1] where the game clamps (no single-layer material has one),
  and their Lerp weight is the raw float where the game's is the byte / 255.
- **The single-layer program.** Label: CONFIRMED for the formula (Read); PARTIAL for its size (the counts Measured by
  both readers; the sample on texture means NOT CHECKED).
  - Read in 0x04000806 (the verifier's listing) and in the same structure in 0x20000807: the color is a SampleBias of
    layer entry +0 (line 337; a missing color index gives 0). The tint is section 7's vertex polynomial times min(1,
    99,999.99 x), with COLOR.a as the alpha, when CME +136 bit 0 is set (lines 344-387), else the +140 word, R from bits
    16-23, each byte / 255 (lines 393-410). Layer entry +28 bit 0 clear gives tint x texel (lines 421-424); set, (tint -
    texel) x a + texel (lines 426-434). SV_Target0.rgb = albedo x (1/255) x %318 x the instance color byte (lines
    635-646), where %318 includes a sampled term (lines 549-567). No transfer function sits between the sample and the
    store: the only Log and Exp pair (lines 616-618) is the roughness term. Neither single-layer program loads CME
    +32..+48, so neither samples the detail mask.
  - Read: an absent mode is Lerp, as in BMT: the getter 0x142536A10 starts from `mov dil, 1` (0x142536A7D), Lerp being
    1; BMT's `StarfieldMaterialDatabase.ResolveLayerColorPolicy` defaults the mode to
    `StarfieldMaterialColorOverrideMode.Lerp` and the color to (1, 1, 1, 0).
  - So albedo = (+28 bit 0 ? lerp : multiply)(decode_sRGB(t), word / 255) in linear light, decode_sRGB being done by the
    view (above); a vertex tint is the program's polynomial decode of COLOR.rgb with raw COLOR.a; the result is
    multiplied by the instance color byte / 255 and the %318 factor, with no encode before the target.
  - Measured (the verifier's model, n = min(L, B + 1, 4); equal to the investigator's to the unit): of 48,755 roots with
    a `.mat` persistent id, 39,953 have n = 1. Of these, 33,426 are Lerp with weight 0 and 466 Multiply with a tint that
    quantizes to white; 3,024 are Lerp with a weight above 0 and 2,848 Multiply tinted, so 5,872 single-layer materials
    carry a constant tint that changes the picture; 189 take the vertex tint (34 Lerp, 155 Multiply).
- **The detail mask.** Label: CONFIRMED (Read in 0x806 and 0x807, the CPU writer and the source Read), with two of the
  investigator's counts corrected and one item Open.
  - Read in 0x806 (lines 281-368, 712-747) and 0x807 (lines 307-382, 730-757): CME +32 is the present word and +36 the
    heap index (one `i8 3` load); +40 and +44 are binary16 scale and offset (u from the high halves); the +48 word
    selects the pair: nonzero takes the second, TEXCOORD0.zw, else .xy. One plain Sample (implicit mip) through sampler
    s14 in space 2, whose address mode the verifier did not read. With +32 equal to 0 the detail is (1, 1, 1, 1). Flags
    & 3 == 3: vc' = detail.rgba x COLOR.rgba, m unchanged; flag 2 alone: m x detail.r; flag 1 alone: unchanged. Plants
    run 0x807's bytes.
  - Read, the CPU writer 0x1429EF3F0: it loops over the root's B blenders ([rdx+0x38B], the slot order from r8) testing
    holder +0x74; the flags packer 0x1429E7FB7..0x1429E7FCA makes MB +0 bit 1 from source +0x54, holder +0x74, and
    ParamBool 7 is fetched at 0x142900A23..0x142900A58 (index 7, stored at desc +0xC27; the copy offsets from the
    descriptor to the holder were not traced by the verifier). If any blender is flagged: +32 = 1; +40 and +44 the
    binary16 of object +0x20..+0x2C (0x1402AA050); +48 the byte at object +0x30; +36 the texture at object +0x350 once
    it has loaded, else the default texture [0x145F9F0A8] (read at 0x1429EF516). If none is: +32 = 0, +36 the default,
    +40, +44 and +48 0.
  - Read, the source: 0x142901010, called at 0x14290A3C5 with desc +0x10B0, the root id the layer reader uses at
    0x142900223, reads a component whose field layout equals the CLAS of BSMaterial::DetailBlenderSettings (the name
    Inferred from that match): the path at +8, to desc +0xFF4; the Replacement color at +0x14, clamped, x 255, BGRA,
    with NO sRGB decode, to desc +0x1000; the UV stream id at +0x28, through 0x142907ED0 to desc +0x1070.
    IsDetailBlendMaskSupported (+0) is not read there. 0x142905A90 copies desc +0x1070 (scale and offset) and +0x1084
    (Channel) to the object only when a path is set (0x1429066F6..0x14290672F). With no path the slot loader jumps to
    0x142905A3A, which makes a generated constant texture (0x142905550) keyed by the Replacement color with code 0x24,
    DXGI 28 R8G8B8A8_UNORM, so the constant reads byte / 255.
  - So both come from the root's one DetailBlenderSettings: +36 is its DetailBlendMask texture in the file's own view,
    or the Replacement constant when there is no path, and +48 is that stream's own Channel (Two gives TEXCOORD0.zw).
    With no path, scale, offset and channel keep the object's initial values (not read).
  - Measured (the verifier's model): 499 blenders set ParamBool 7 (389 with flags 3, 110 with flags 2) on 435 roots, all
    with n >= 2, equal to the investigator's. The verifier's correction: 365 of the 435 have an effective
    DetailBlendMask path and 70 do not (the investigator counted 329 and 106); of the 365, 55 author the path on the
    root's own component and 310 inherit it (128 the whole component, 182 an own DIFF that leaves the path to the
    parent). Of the 70, 10 author the Replacement (0.6, 0.6, 0.6, 1), a detail of 153/255; 4 author only Enabled; 56
    author no Replacement anywhere in the chain, so their constant is the code root's, which is not in the database
    (Open: a black default would zero the blend). 4 roots put the detail on channel Two. The verifier's layered set is
    8,710 roots with n >= 2, or 8,752 with L >= 2, against the investigator's 8,756; the difference does not touch these
    counts.
  - Measured, the neon cap of section 15 (root dbID 39828, PaintedMetalScratchedRusty01Gray01): one PositionContrast
    blender, P 0.17, C the root's 1.0, intensity 1.0, ParamBool 5 and 7 set (flags 3), channel Red by default; mask
    MaskGrainSpeck01_mask.DDS and detail paintpeeling01_rough.dds, both BC4_UNORM 1024 x 1024, so the detail samples as
    (r, 0, 0, 1); neither UV stream carries a Scale, Offset or Channel, so both take the defaults and the same
    coordinate. Per texel at mip 0 the game's weight at paint 112 has mean 0.7041 (sd 0.3708, median 0.9567; 48.0% of
    texels at 1, 10.6% at 0), and at paint 255 mean 0.9996; BMT gives 1.0 at both. These are the investigator's numbers
    on texel pairs the streams' defaults justify; filtering and the mesh's own UVs are not modeled.

**BMT against the game at `971034142`** (the verifier's table, with the members re-read; nothing here is parity with the
game). t is the stored texel, decode the exact sRGB decode, word the game's tint word above, and polynomial section 7's
vertex decode. The two entries of `reference.frag.hlsl` are its Starfield diffuse-lit entry (lines 759-767) and its
shared entry (lines 835-855):

| Path | Where | What BMT computes | The game | Against the game |
| --- | --- | --- | --- | --- |
| Constant Multiply stream (a single-layer Multiply constant) | `StarfieldMaterialColorPolicy.ResolveSupportedVertexColors` writes `ToUnorm8(SrgbExpand(c))` as every vertex's color, and the shader multiplies the sample by it | t x the byte / 255, a decoded tint on a stored texel; no tint for a color outside [0, 1] | decode(t) x word / 255 | different |
| -5 (a stack candidate's fallback, constant Multiply) | `ResolveLayerStackFallbackState`; lines 763-764 and 851-855 | the same as the constant Multiply stream | decode(t) x word / 255 | different |
| -2 (constant Lerp) | `TryResolveConstantLerp`; lines 759-760 and 841-845 | lerp(t, `SrgbExpand(c)` as a linear float, the raw weight) | lerp(decode(t), word / 255, the alpha byte / 255) | different |
| -3 (vertex Lerp) | `ResolveRenderState` with the raw COLOR from `ResolveSupportedVertexColors`; lines 761-762 and 846-850 | lerp(t, raw COLOR.rgb, COLOR.a) | lerp(decode(t), polynomial(COLOR.rgb), COLOR.a) | different for 0 < a < 1 |
| -6 and the default arm (vertex Multiply) | lines 765-767; the shared entry's `vertexRgb` | t x raw COLOR.rgb | decode(t) x polynomial(COLOR.rgb) | close, not equal |
| The stack | `StarfieldBlenderParameterMap.EncodeConstantTint`, `StarfieldLayerStackRecordTable` (`UnpackRgba8`), `SfApplyLayerTint` in `starfield_layer_stack_draw.hlsli` | decode(t), decoded after filtering, times or lerped with the word / 255 in linear light, then re-encoded for BMT's scene | the same formula | equal to the game's formula |

- Detail mask: BMT draws none. `starfield_layer_stack_draw.hlsli` passes (1, 1, 1, 1) to `SfMergeLayers` (line 186); its
  merge (`SfApplyBlender` in `starfield_layer_stack.hlsli`, the CPU statement `StarfieldLayerMergeRules`) carries both
  detail branches and `StarfieldBlenderParameterMap.PackFlags` sets flag bit 1 from ParamBool 7, so on the 435 roots
  flags 3 keep the raw paint and flag 2 the raw mask where the game multiplies them by the detail. How many of the 435
  are among the stacks BMT admits is NOT CHECKED (item 31).
- ⚠ The size of the single-layer difference (Measured by the verifier at the three texels; at texel 128 the
  investigator's figures are the same): the absolute difference between BMT's single-layer path and the game, the
  largest channel, in 8-bit steps of albedo under an sRGB encode, at three uniform texels. This is albedo, not a lit
  pixel.

| Texel | Median | p90 | Largest |
| --- | --- | --- | --- |
| 64 | 13.70 | 68.27 | 73.77 |
| 128 | 29.99 | 68.27 | 73.77 |
| 192 | 44.93 | 68.27 | 73.77 |

- The game is brighter on 5,397 of the 5,872. At texel 128 Multiply has median 30.04 and largest 34.22, and Lerp median
  29.56 and largest 73.77 (the investigator's values); the five largest at 128, all Lerp, are roots 0x353B, 0x7227,
  0x5EAF, 0xB39D and 0x5BD5, and at weight 1 the difference does not depend on the texel. The asteroid at texel 128: the
  game 96.60 against BMT 70.27. NOT CHECKED by the verifier, which wrote no BC7 decoder: the investigator's sample of
  200 materials on their own texture means (item 30); the texel sweep brackets it.

**Open after this read** (the verifier's list, numbered on from section 18's):

  23. The constant of the 56 detail roots that author neither a DetailBlendMask path nor a Replacement: the code root's
      replacement color, which is not in the database (a black default would zero the blend).
  24. The creator's existing-resource path (request +0x40 at 0x1428FD110; the view format from that resource's
      description, 0x142A106E8..0x142A1072D): when it runs and what format it gives. NOT CHECKED: the loose TinyDDS
      check at 0x142A07173.
  25. The sources of the %318 output factor (a sampled term among them) and of the instance color.
  26. The G-buffer target's format.
  27. The address mode of the detail sampler s14.
  28. The copies from the descriptor to the holder of ParamBool 5 and 7 and of the tint word, which rest on the earlier
      lanes (section 14).
  29. The MXCSR rounding mode (Assumed: round to nearest even).
  30. NOT CHECKED: the investigator's sample of 200 materials (seed 20261113, 197 decoded) on their own texture means,
      median 33.20, p90 67.95, largest 73.44.
  31. NOT CHECKED: the counts among the stacks BMT admits (the investigator's 419 roots with 481 detail blenders, 389
      with flags 3 and 92 with flags 2, under its own admission of 5,560 roots against BMT's 5,545).

**Evidence** (under `TestOutput/re-wave-20261029-newgen/SF-TINT-DETAIL/`): the investigator's
`re/REPORT-from-journal.md`, its scripts t01 to t36 with their outputs (t20's words are the emulator failure), its
function listings `re/f_*.asm.txt` and its program listings under `re/ps/`; the verifier's `verify/VERDICT.md` and
`verify/REPORT-from-journal.md`, its readers `vpe.py`, `vba2.py`, `vcdb.py` and `vmodel.py`, `v01_tint.txt` (the
conversion), `v04_tint_model.txt` (the worked values), `v05_pow_emu.txt` (the pow), `v09_vtables.txt` and
`v10_streamer_writers.txt` (the streamer), `v11_formats.txt` (the format routines), `v17_single_layer.txt` (the
single-layer census and the sizes), `v18_ties.txt` (the ties), `v19_detail_census.txt`, `v20_detail_paths.txt` and
`v24_nopath_replacement.txt` (the detail counts), `v21_neoncap.txt` and `v23_neon_weight.txt` (the neon cap), the
function listings under `verify/asm/` and the dxc listings under `verify/ps/`, all in `verify/`. The extracted database
was deleted after the runs; `v06_cdb_probe.py` regenerates it.
