# Settled: Starfield

Written on 2026-11-11, when the code these notes describe was committed (`575b80b96`); they were never in
CLAUDE.md. These topics are settled: do not re-derive what they record. New settled topics for this area go
here, and CLAUDE.md gets only their name.

## Settled topics

- **Starfield CE2 layered materials** (2026-10-29, `575b80b96`; read from `Starfield - Shaders.ba2` (SHA-256
  3dfc997e...89da8ba7) shaderspc_dx12_105.fxp with dxc, emulated over the whole program from its inputs by an
  independent verifier; docs/formats/starfield-ce2-layered-shading-20261029.md).
  - **Package.** The .fxp index: name, u32 technique id, u32 body, 10 stage blocks (0 VS, 1 HS, 2 DS, 4 PS, 5 CS), (u64
    permutation, u32 program) rows. LayeredMaterial is technique byte 0x07. Mask bits 31 and 32 of the Starfield.exe ids
    before matching a row. ⚠ CreationKit ids differ (0x40000807 is CK's SINGLE_LAYER).
  - **The loop.** MergeMaterialLayers: n = min(count & 15, 5) (6 only in the translucency merges). Layer i is mixed by
    the blender in SLOT i - 1 of an explicit slot array (+224 + 4 (i - 1)), and a blender entry has no layer field (+16
    is never loaded). Mask = sample.r x intensity. Flag bit 0: k = vc x m and h = vc for the selected channel, 2 bits a
    LAYER in the CommonMaterialEntry +212 word (layer i bits 2 (i - 1); never carried by the blender entry), else k = m
    and h = 0.5; flag bit 1 alone scales m by the detail red, bits 0 and 1 the vertex color by the detail RGBA. Channel
    bits 0 color, 1 normal, 2 reoriented normals for Linear and PositionContrast, 3 +8, 4 +12, 5 +16; the +8/+12/+16
    names (metalness, roughness, occlusion) are Inferred.
  - **Modes.** The ordinals of Starfield.exe's BlendMode (0x140225260): 0 Height (nothing), 1 Linear (lerp, weight
    saturated), 2 Additive (b + l k, unclamped, weight not saturated), 3 PositionContrast (two windows from P and C,
    constants 0.999 and 0.001, on every channel), 4 CharacterCombine (overlay color and +12, linear light +8, multiply
    +16), 5 Skin (+16 multiply and the normal only); the shader also has 6 multiply, 7 overlay, 8 linear light. Normals
    use a reoriented blend. ⚠ Not StarfieldMaterialAlphaBlenderMode (AlphaSettings: Linear 0): never cast between them.
  - **Tint.** A vertex color used as a layer tint goes through a 5th-order polynomial times min(1, 99,999.99 x), within
    0.0007 of the exact sRGB decode. ⚠ Use the listing's float32 constants (0x3DA0AFC8, 0xBE93EEBD, 0x3F27E468,
    0x3F054C1E, 0x3D080968, 0x3A62EED3; 0x47C34FFF): float32 of the rounded decimals differs on 253 of 256 bytes.
  - **Scores.** 307,200 of 307,200 values bit-exact per program (retail GBUFFER, EMISSIVE, TRANSLUCENCY, beta GBUFFER);
    1,200 of 1,200 loop runs; the authored PositionContrast sets reproduce 8,118 of 8,118 where a third-party cubic gets
    6,505. The October "1,744 of 2,970" is not reproducible.
  - ⚠ **Not verified by execution** (Designer-Read; the intensity multiply Read, not discriminated): a texture with heap
    index 0 samples 0 (the mask included; Read (SF-E3), not executed; never bound for an absent slot); the normal
    intensity multiply (runs kept it at 1); the post-loop z rebuild sqrt(1 - sat(x^2 + y^2)) and the back-face handling
    (the rig stops before them); the RGBA8 constant tint and its Lerp branch (runs used white, +28 = 0).
  - ⚠ **UNVERIFIED: the CPU packing (SF-E2).** Which MaterialParamFloat is P or C, which ParamBool is which flag or
    channel, which value sets the tint-source bit (+136), and the unauthored defaults (the root blender object dbID 3,
    materials\layered\root\blenders.mat, owns no blender component).
  - **Coordinates (SF-E3: Read both ends; Emulated (half)).** Every layer, the base included, samples at its own stream:
    u x h(s.x) + h(o.x), v x h(s.y) + h(o.y), binary16 round to nearest even; a mask at its blender's.
  - **Absent textures (SF-E3: Read).** The CPU binds a generated constant, never heap index 0: an absent color on a
    layer with a texture set is black (without one, white); an absent mask is white (the document's section 12).
  - **Space (SF-E3: Read; Measured; loaded view Inferred).** The game mixes linear color if a loaded DDS is viewed in
    its own format (Inferred): its color constants and 12,321 of 12,581 color files are sRGB, its tints linear.
  - **Count (SF-E4: Read).** For category 6 the game draws min(L, B + 1, 4) layers (CME +0x6C; the loop takes at most
    5): L counts the LayerID slots 0..4 whose layer has a nonzero MaterialID, nothing else tested; B the nonempty
    BlenderID slots 0..3. BMT's DrawnCount is not this count (the document's section 13).
  - **Program (SF-E4: Read; the two roots Measured).** 1/2/3/4LayerStandard, BaseMaterial and Terrain1Layer are category
    6: 0x807, or 0x20000807 (SINGLE_LAYER) when the count is exactly 1, so the 2LayerStandard roots 0x10A and 0x6727
    draw SINGLE_LAYER; other ShaderModel names not compared.
  - **Single layer (SF-E4: Read).** 0x20000807's layer-0 code is 0x807's line for line (223 normalized lines): its own
    binary16 UV stream, the same samplers, the tint after the sample, no decode after the color sample.
  - **Black class (SF-E4: CONFIRMED conditional on O3 (Inferred, strengthened)).** 0x2AA7 and 0x340D draw albedo 0
    everywhere and keep the base normal exactly, if the database's roots 2..7 are the roots the code creates (O3).
  - **No color (SF-E4: PARTIAL, the rule Read; counts Measured, one program).** A material that names no color is built
    and drawn, tint over black (over white without a texture set): 150 single-layer category-6 roots name no layer-0
    color, 101 black and 49 tinted; draw-side culling Open (the document's section 13).
  - **BMT.** StarfieldMaterialDatabase.ResolveLayerStack (layers, tints, UV streams and each blender's AUTHORED values
    with presence, never interpreted; each float and bool slot from the NEAREST authoring object of the base chain, and
    an unreadable nearest component makes the slot unresolved, never the base's value: null, a malformed: issue and
    IsResolved false; a slot no object authored is null with no issue; an indexed DIFF that changes no field (0xFFFF
    first) authors nothing, the base's value kept (the format's rule, not read in Starfield.exe); the census counts
    unresolved PositionContrast floats apart (ReadPositionContrastUnresolvedFloats, not measured on retail); DrawnCount
    min(L & 15, 5)), StarfieldLayerMergeRules (the float32 CPU statement), starfield_layer_stack.hlsli (the same merge,
    `precise`). The renderer still draws layer 0 (the draw waits for the CPU packing and for renderer files other work
    holds). Tests: StarfieldLayerMergeRulesTests (default suite, the verifier's model's bits),
    StarfieldLayerStackShaderTests (ShaderCompile; Gpu: WARP against the CPU rules), Bucket B
    StarfieldLayerStackRetailTests (census at materialsbeta.cdb SHA-256 dffdfff8..., BMT's own inheritance rules: 21,998
    blenders, 8,756 multi-layer roots, 18,222 read slots + 105 empty, 3,686 without a mask path). Qualified by the
    foundation (2026-11-11) with the focused cases (StarfieldLayerMergeRulesTests, StarfieldLayerStackDatabaseTests) and
    the layer census case (StarfieldLayerStackRetailTests); not yet checked in the GUI.
- **Starfield record layouts** (2026-11-11, `575b80b96`; docs/formats/starfield-record-layouts-20261029.md holds the
  forms, gate, pins and open items; xEdit SF1 e0e529a2 is a format oracle, no Starfield.exe read). StarfieldSchema.g.cs
  comes from `emit wbDefinitionsSF1.pas` (⛔ never emit-all; every SF1 generator form is gated on Game "SF1":
  GeneratorIdentityRealFileTests), through Starfield-only factory methods (each call builds fresh objects; the seven
  other games emit as before). Only StarfieldSchemaGate's 115 types decode; others list by name. Starfield-only decoder:
  a signed array holds every element of its one subrecord; BFCB blocks take their variant by the next signature and
  DATA/DAT2 by the BFCB name; members match in record order; GMST DATA by EDID prefix; GPOF's Type Dependent Data by its
  group's TNAM (0 Bool, 1 Float; no guess otherwise); a SECH Echo group opens on its leading ECHO or ECHD marker. ⛔ The
  Fallout 76 layouts fail on 106 keys. Held: VMAD types, WTHR, PERS, PCCC (STDT, PNDT), KYWD. Bucket B:
  StarfieldSchemaParseIntegrationTests. Qualified by the foundation (2026-11-11) with the generator cases
  (Sf1GeneratorFormsTests, Sf1SchemaEmitterSharingTests, Sf1DefinitionsRealFileTests: 202 records, 0 failures), the
  decoder cases (StarfieldSchemaDecoderTests), the 20 original GPOF and SECH records and both the 14-master gate and the
  small-master case; not yet checked in the GUI.
