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
  - **Upper layers drawn (Part B `fbdc9b496`, part-b2 `69fc14d0c`, SF-PLANTS-STILL `12eb562b2`; the game: the
    document's section 16).** BMT draws the merge on opaque and cut-out 2/3/4LayerStandard models, and since `12eb562b2`
    on VegetationStandard2Layer plants standing still, on the Deferred route at the game's count, in the world view,
    Model Tools, Assets (previews, tiles) and render model: StarfieldBlenderParameterMap; 5,893 of 8,756 roots (5,643 on
    meshes with a second UV set; StarfieldBlenderParameterMapRetailTests). As the game does (Read): white paint on a
    mesh without colors, (0, 1) for UV Two without the set. Today's look stays, its reason logged and counted
    (Diagnostics `starfield-layer-stacks`): single-layer roots, BodySkin2Layer (translucency rows), other models, UV
    Two on a mesh that has the set, scrolling, Mirror,
    CharacterCombine, the texture budget, exports. A stack naming no color draws black or tinted, never white.
  - ⚠ **Asset routes and the family gate (SF-FAMILY-GATE, `2feedf974`).** Until `2feedf974` Model Tools, Assets and
    render model drew NO stack: their scene build adds the .mat's own slot-1 normal request for the GLB preview
    (NifBrowserService.AddStarfieldNormalMapRequests), StarfieldMaterialNormalPolicy called it authored, and the family
    gate (bump without a derived normal) sent each such draw to the generic program at stack index 0 (SF-NOPIXEL). A
    normal path equal to the .mat's own slot-1 request is derived, never authored. Acceptance: upper layers shown in a
    render model picture (the neon cap's size and direction). Not the game's look; the GUI views and their tiles are not
    yet checked. The world view's use of the layer shader is not yet seen in a run. The line `[Starfield layers] <path>:
    drew N layers` is written when the stack is prepared, not when a frame draws it: it certifies preparation only.
  - **Coordinates (SF-E3: Read both ends; Emulated (half)).** Every layer, the base included, samples at its own stream:
    u x h(s.x) + h(o.x), v x h(s.y) + h(o.y), binary16 round to nearest even; a mask at its blender's. Channel Two reads
    .zw: +112 bit i for layer i, +216 bit i - 1 for its mask, and the detail mask has its own switch, the CME +48 word
    (SF-VS-STANDARD: Read in 0x806).
  - **Absent textures (SF-E3: Read).** The CPU binds a generated constant, never heap index 0: an absent color on a
    layer with a texture set is black (without one, white); an absent mask is white (the document's section 12).
  - **Space (SF-E3: Read; Measured; the view SF-TINT-DETAIL: Read, Emulated).** A material texture is a TYPELESS
    resource viewed in the file's own format (DXGI 29, 72, 78 and 99 keep their sRGB view; 28, 71, 77 and 98 their UNORM
    one): an sRGB color file samples linear light, so the game mixes linear color with linear tints; its color constants
    and 12,321 of 12,581 color files are sRGB. The strip to UNORM runs only under a request flag that material slots
    never set; a request that carries an existing resource takes that resource's view (Open). ⚠ BMT maps each sRGB BC
    format to its UNORM partner's payload and every payload to a UNORM format (DdsGpuTexturePayloadParser,
    GpuTextureFormatHelpers12.ToDxgiFormat): it samples stored values, and only its layer stack decodes them (after
    filtering).
  - **Constant tint (SF-TINT-DETAIL: Read; the pow Emulated; the document's section 19).** The tint word (CME +140 + 4k)
    is round_even(255 x clamp(exact sRGB decode(clamp(c)))) per RGB (the game's pow exact on the retail data; MXCSR
    Assumed), alpha round_even(255 x clamp(a)), B in byte 0. The single-layer programs (0x04000806, 0x20000807) give
    albedo = Multiply or Lerp (layer +28 bit 0; an absent mode is Lerp) of the texel as viewed (LINEAR if sRGB) with the
    word / 255, or with the polynomial decode of COLOR.rgb and raw COLOR.a under +136 bit 0, times the instance color
    and a factor, with no encode. ⚠ BMT's single-layer paths (the constant Multiply stream, tags -2, -3, -5 and -6)
    compute in stored values: darker than the game on 5,397 of the 5,872 tinted single-layer materials (median 30 steps
    of albedo at mid-gray). Only the stack path (EncodeConstantTint) equals the game's formula.
  - ⚠ **Detail mask (SF-TINT-DETAIL: Read in 0x806 and 0x807; counts Measured).** Active when a blender of the root sets
    ParamBool 7 (CME +32 = 1): one plain Sample (s14, implicit mip) of the root's DetailBlendMask (+36) in its own view,
    on its own stream's pair (+48 nonzero, channel Two, takes TEXCOORD0.zw), through binary16 scale and offset (+40,
    +44); flags 3 multiply COLOR.rgba by the detail RGBA, flag 2 alone multiplies m by its red; with no path, a UNORM
    constant of the Replacement color (byte / 255, no decode); inactive, (1, 1, 1, 1). The single-layer programs never
    sample it. 499 blenders on 435 roots: 365 with a path, 70 without, 56 of them authoring no Replacement (their
    constant, the code root's, is Open). ⚠ BMT draws no detail mask (435 roots): its stack passes (1, 1, 1, 1); the neon
    cap's game weight at paint 112 averages 0.70, BMT's is 1.0.
  - **Count (SF-E4: Read).** For category 6 the game draws min(L, B + 1, 4) layers (CME +0x6C; the loop takes at most
    5): L counts the LayerID slots 0..4 whose layer has a nonzero MaterialID, nothing else tested; B the nonempty
    BlenderID slots 0..3. BMT's DrawnCount is not this count (the document's section 13).
  - **Program (SF-E4, corrected by SF-PARTB-SIX: Read; the two roots Measured).** 1/2/3/4LayerStandard, BaseMaterial and
    Terrain1Layer are category 6, key type 6: StandardMaterial 0x806, or 0x04000806 when the count is exactly 1, so the
    2LayerStandard roots 0x10A and 0x6727 draw 0x04000806. ⚠ Not LayeredMaterial 0x807 / 0x20000807 as SF-E4 wrote: the
    same merge code (1,513 of 1,571 normalized lines), a layer cap of 4 (UMin 4, 0x807's 5), a fixed bias register.
    Run on 0x806 too (SF-VS-STANDARD: Emulated): 0x806 equals 0x807 bit for bit for 2 to 4 layers and 0x04000806
    equals 0x20000807 (five runs); the merge differs only at a count of 5, which the CPU never writes; outside it,
    the bias row moves only SampleBias arguments and 0x807's tail (-2.0 albedo scale, +136 bit-9 flip) is absent
    from 0x806. VegetationStandard2Layer is category 8 (Vegetation programs, pixel programs byte-identical to 0x807's
    and 0x20000807's); BodySkin2Layer is category 0 with translucency: LayeredMaterial's bit-26 rows, cap 6 (the
    document's sections 16 and 18).
  - ⚠ **Plants (VegetationStandard2Layer; SF-PLANTS: Read, Emulated, Measured, Inferred; the document's section 17).**
    The Vegetation vertex program 50bce251 is LayeredMaterial's 06abca93 plus one insert: WIND, writing the position
    only (normals, tangents, UVs and color untouched), one wind vector per OBJECT from its translation (up to 8 forces,
    a noise volume, the time and four material floats Inferred to be VegetationSettings), the vertex color R weighing
    the leaf flutter, G the phase and 1 - B the branch. ⚠ The rest pose is the stored mesh bit for bit only for zero
    summed wind or past the fade distance: any wind adds a time-independent lean, and with inert material floats x still
    moves 1 ulp. The shadow, depth and motion-vector programs with id bit 29 carry it too. Key bit 25 is
    TranslucencySettingsComponent (byte 0: 0 off, 1 Thin, else 2): no plant sets it (0 of 98), so none draws 0x22000808.
    ⚠ The per-object switch to technique 13 is found written only for landscape grass, dynamic LOD blocks and the star
    map surface (roles Inferred from names; a write that bypasses the accessor is not excluded): a model drawn on its
    own keeps technique 6, 7 or 8. At rest a plant is the stored mesh with 0x807's pixel program 8903b289. Since
    `12eb562b2` BMT draws both layers of a plant as the game draws a plant drawn on its own in still air (distant
    stand-ins, LOD materials and the fade constants r2968.x and .y are not read), and draws no wind: the log line and,
    in Assets and Model Tools, a short line beside a model with layered bark say so (leaves and grass, which have no
    bark layers, stand still with no line). Measured 2026-11-15 (render model, 1,024 x 1,024, four trees, before and
    after `12eb562b2`): each tree's log reads "drew 2 layers" for its bark and 2,865 to 9,841 pixels change; a model
    with no plant material does not change. Not drawn or not done (the integrator's check of that day): wind, the
    second layer's roughness and occlusion, and both layers in exports (they write the base layer).
  - **A static cut-out's opacity texture (`d1738b341`; the integrator's correction).** Until then the opacity slot of
    an admitted static cut-out kept its authored `Data\Textures` prefix while the other slots lost theirs, so every
    archive lookup of that texture missed (the log's "texture not found" for `<material>|sfmat-opacity`) and leaves
    drew as whole cards. MaterialTexturePathResolver.ResolveStarfieldOpacitySlot now normalizes the slot like the
    others; the opacity role's persistent cache key and the Starfield tile rule changed (`starfield-layer-stack/v3`),
    so only that role's cached misses and Starfield's model tiles are made again. Measured 2026-11-15 by the
    integrator on the same four trees (render model, 1,024 x 1,024): no opacity miss in any log, cut-out leaf shapes
    in place of the cards, 69,333 to 106,640 pixels changed against the bark-only renders, a model without a
    cut-out unchanged.
  - **Single layer (SF-E4: Read; redone, checked).** 0x20000807's layer-0 code is 0x807's line for line (223 normalized
    lines): its own binary16 UV stream, the same samplers, the tint after the sample, no decode after the color sample.
    Category 6's 0x04000806 lies in 0x806 line for line (411 of 411) and shares that layer-0 code with 0x20000807 (381
    lines in common).
  - **Black class (SF-E4; O3 Read in SF-PARTB-SIX).** 0x2AA7 and 0x340D draw albedo 0 everywhere and keep the base
    normal exactly: their blenders' chains end at the code root 3.
  - **No color (SF-E4: PARTIAL, the rule Read; counts Measured, one program).** A material that names no color is built
    and drawn, tint over black (over white without a texture set): 150 single-layer category-6 roots name no layer-0
    color, 101 black and 49 tinted; 0x14290CA80 is a cache acquire, not a cull (SF-PARTB-SIX: Read); draw-side culling
    Open (the document's sections 13 and 16).
  - **Roots (SF-PARTB-SIX: Read, Emulated, Measured).** The database's dbIDs 2..7 ARE the code-built roots (HasData 0,
    matched by persistent id, CRC-32s of the directory, stem and extension of `Data\Materials\Layered\Root\<name>.mat`;
    never allocated): every component starts as a copy of its nearest ancestor's, else default-constructed, and the
    stored DIFF is read over it. Unset blender fields take the Blenders root's values (Linear; floats 0, 0.05, 0.5, 1,
    1; bools 1,1,1,1,1,0,1,0; white mask); an Enabled-only replacement inherits, else the TextureSets or Blenders root
    table.
  - ⚠ **Absent vertex streams (SF-MESH-STREAMS: Read; Emulated).** Every `.mesh` file (creator 0x142935B70) and every
    geometry stored inline in a NIF (0x142935D90, 0x142935850) is created through 0x14292DB00: an absent second UV set
    reads (0, 1) and absent vertex colors read WHITE (1, 1, 1, 1), never zero, never the first set, never a refusal;
    only the morph machinery's 0x14292F0B0 gives zeros (whether a morphed actor draws it: Inferred). Stream type 2 is
    the first UV array, 3 the second (TEXCOORD0.zw), 4 the colors; a zero count registers nothing, so the default
    stays. Category 6's vertex program 947082cf decodes both as LayeredMaterial's 06abca93 does (SF-VS-STANDARD: Read,
    Emulated; identical dataflow): the second set's low half to z, high half to w, no scale, offset or flip; the color
    bytes 2, 1, 0, 3 (BGRA in memory, R from bits 16-23) each MULTIPLIED by float32(1/255), 255 giving exactly 1.0.
    ⚠ That is not b / 255: 126 of 256 bytes are 1 ulp apart, and BMT's UNorm vertex color is b / 255 (Inferred).
    Under white paint a paint-weighed mixer has k = m and PositionContrast gives f = 1; a channel-Two layer on a
    mesh without the set samples one texel.
  - **BMT.** StarfieldMaterialDatabase.ResolveLayerStack (layers, tints, UV streams and each blender's AUTHORED values
    with presence, never interpreted; each float and bool slot from the NEAREST authoring object of the base chain, and
    an unreadable nearest component makes the slot unresolved, never the base's value: null, a malformed: issue and
    IsResolved false; a slot no object authored is null with no issue; an indexed DIFF that changes no field (0xFFFF
    first) authors nothing, the base's value kept (the format's rule, not read in Starfield.exe); the census counts
    unresolved PositionContrast floats apart (ReadPositionContrastUnresolvedFloats, not measured on retail); DrawnCount
    min(L & 15, 5)), StarfieldLayerMergeRules (the float32 CPU statement), starfield_layer_stack.hlsli (the same merge,
    `precise`). ⚠ Both write the reoriented normal's normalizations as 1 / sqrt, two roundings, not the game's one
    Rsqrt (Rsqrt, SfReoriented): the normal's xy is 1 to 2 ulp off on 4 of the 10 stacks run against 0x806, the albedo
    equal (the document's section 18). Since Part B the renderer draws the upper layers (the bullet above). Tests:
    StarfieldLayerMergeRulesTests (default suite, the verifier's model's bits),
    StarfieldLayerStackShaderTests (ShaderCompile; Gpu: WARP against the CPU rules), Bucket B
    StarfieldLayerStackRetailTests (census at materialsbeta.cdb SHA-256 dffdfff8..., BMT's own inheritance rules: 21,998
    blenders, 8,756 multi-layer roots, 18,222 read slots + 105 empty, 3,686 without a mask path). Qualified by the
    foundation (2026-11-11) with the focused cases (StarfieldLayerMergeRulesTests, StarfieldLayerStackDatabaseTests) and
    the layer census case (StarfieldLayerStackRetailTests); not yet checked in the GUI.
- **Starfield record layouts** (2026-11-11, `575b80b96`; docs/formats/starfield-record-layouts-20261029.md holds the
  forms, gate, pins and open items; xEdit SF1 e0e529a2 is a format oracle; Starfield.exe was read only for the eight
  undeclared keys, below). StarfieldSchema.g.cs comes from `emit wbDefinitionsSF1.pas` (⛔ never emit-all; every SF1
  generator form is gated on Game "SF1": GeneratorIdentityRealFileTests), through Starfield-only factory methods (each
  call builds fresh objects; the seven other games emit as before). Only StarfieldSchemaGate's 121 types decode; others
  list by name. Starfield-only decoder: a signed array holds every element of its one subrecord; BFCB blocks take their
  variant by the next signature and DATA/DAT2 by the BFCB name; members match in record order; GMST DATA by EDID prefix;
  GPOF's Type Dependent Data by its group's TNAM (0 Bool, 1 Float; no guess otherwise); a SECH Echo group opens on its
  leading ECHO or ECHD marker. ⛔ The Fallout 76 layouts fail on 106 keys. Held: WTHR, PERS, PCCC (STDT,
  PNDT), and KYWD, ARMA, ARMO, WEAP, PERK (the eight keys below: read from Starfield.exe, not declared in BMT yet).
  VMAD is read by VmadReader under Starfield's own layout (Fallout 4's shape plus TMLM; 9,044 Starfield.esm and 3,813
  other-master VMADs read to the last byte; `de98f8e60`) and shown on every listed Starfield record, the
  name-only ones included. The Starfield walk hands every VMAD to it too, never to xEdit's struct (SF-VMAD-WALK: a node
  counting the scripts and fragments; a VMAD it stops in is Leftover and shown raw), so INFO, NPC_, LVLI, LVLN, PACK
  and TMLM are gated (273,490 gated records in Starfield.esm and 348,141 over the 14, counted outside BMT by
  oracle/sf_counts.py). Their panels show the decoded fields: no presentation profile but DIAL's reads a Starfield
  record (SA-2). Nobody has looked at it in the app.
  Bucket B: StarfieldSchemaParseIntegrationTests. Qualified by the foundation (2026-11-11) with the generator cases
  (Sf1GeneratorFormsTests, Sf1SchemaEmitterSharingTests, Sf1DefinitionsRealFileTests: 202 records, 0 failures), the
  decoder cases (StarfieldSchemaDecoderTests), the 20 original GPOF and SECH records and both the 14-master gate and the
  small-master case; not yet checked in the GUI.
  Names (2026-12-02, package FO4-OBJECT-TEMPLATE-NAMES; the rule in fallout4-fallout76.md, record profiles): a
  record's name is its own FULL, never one between OBTE and the STOP that closes it (an object template's name).
  Starfield.esm stores the own FULL before OBTE on weapons and armor: 102 weapons (Razorback was "Simple") and 46
  armor pieces were titled by a template, and 85 more armor pieces showed their editor ID because their last template
  FULL is an id no table holds (Spacesuit_Trait_KidStuff_Backpack_NoBoostPack, "High School Backpack"); all 233 now
  show their own name. STOP also closes other groups (1,121 actors, Player among them, hold one before their own
  FULL), so only OBTE opens a run. Measured outside BMT; no test loads Starfield.esm.
  - **The eight undeclared keys** (SF-KEYS8: read in Starfield.exe, SHA-256 7e9adb14...; verified; the format document's
    section 9, its C18 to C25). 9,470 instances over the 14 masters (8,529 is Starfield.esm alone). BMT does not decode
    them yet: the five types stay held out until a package declares the keys and passes R-G2.
    - ARMA FLLD: u32 x6, one per model slot MOD2..MOD7, all 1; skipped by load 0x140A77370 (models keep the default 1).
    - ARMA XFLG: u8, editor copy of the following MOnF (380 of 380); skipped; the game reads MOnF into TESModel+0x1D.
    - ARMO XFLG: u8, always 0x02, copy of MO2F or MO4F (71 of 71); skipped by load 0x140A7C5D0.
    - PERK PRUC: u32 per rank, the cost to reach that rank (the Powers menu never reads rank 1's); default
      floor(DefaultQuantumEssenceUpgradeCost_DO) or 2.
    - ARMO QUPA: OMOD FormID[size/4] in BGSQualityUpgrade_Component, entry j = tier j+1, zeros skipped (0x140371DE0).
    - WEAP QUPA: the same (6 or 4 entries); a tier past a nonempty array gives no mod, not the LGDI table.
    - KYWD WFIR: 4 x u8 [enable (runtime), start, end, strength <= 8], default 00 02 03 01: the fire trigger.
    - KYWD WAIM: the same layout for the aim trigger (load 0x14036C220: WFIR at +8, WAIM at +0xC).
    - ⚠ xEdit's WEAP WAIM and WFIR structs (Aim, Firing) must NOT be applied to KYWD: there both are 4 bytes of adaptive
      trigger data. ⚠ FLLD and XFLG on ARMA and ARMO are skipped by the game's loaders: the game keeps the light layer 1
      and reads the flags from MOnF. Bit names (xEdit's), the currency and the trigger names stay Inferred.

## Starfield dialogue in the Steam master

Measured on the 1,457,098,709-byte `Starfield.esm` (SHA-256
`1dabed00c3f4282dd3bb54d2e9601e40b577d8742d078b7ccef203adbfef0da7`) and its English localization archive.

- Each of the 126,347 INFO records is physically inside a topic group. All 68,154 DIAL records carry a QNAM pointing to an existing QUST. They belong to 1,375 of the 2,077 quests. DIAL.TIFL is the authored order. Its membership always agrees with the group, but its order differs in 7,516 topics. DIAL.DATA stores flags at byte 0, category at byte 1 and a two-byte subtype. SNAM supplies the subtype code.
- The 130,284 TRDA/NAM1 pairs store an emotion keyword FormID, a Wwise media ID and an emotion blend-out float alongside a localized line. The master's English ILSTRINGS resolves all 130,276 nonzero NAM1s. Eight store zero. STRINGS resolves all 23 INFO.RNAM prompts and 297 DIAL.FULL names. Of 4,295 INFO.DNAM links, 4,088 point to spoken responses and 207 end at an INFO with no line.
- The INFOs hold 43,292 conditions. ANAM names a specific NPC on 2,547 lines. Another 3,082 contain a required, positive subject GetIsID that identifies one NPC. An alternative, a faction, a voice type and a quest alias each carry different evidence from an individual speaker.
- QUST uses 16-bit unsigned stage and objective indices. Its 202 dialogue conditions precede NEXT. The other 12,324 conditions belong to Story Manager, aliases, stage entries, objectives' targets or rewards. Quest names and objective text use STRINGS. Stage log text uses DLSTRINGS.
- All 7,613 scenes refer to a quest. Their 32,879 phases contain authored start and completion conditions. The 36,290 actions include 5,379 player-dialogue actions with 20,797 ordered player/NPC topic pairs. These actions store up to 21 choices. Every one of the 31,602 nonnegative action actor IDs resolves to a named alias in the owning quest. A phase listing shows stored actions and alternatives. Runtime condition selection, alias filling and audio playback require separate evidence.

## Starfield's Papyrus scripts: PEX 3.12 (2026-12-17, SF-PEX)

- All 5,708 `.pex` in the archives (Starfield - Misc.ba2 4,740, ShatteredSpace - Main01.ba2 363, SFBGS050 311,
  SFBGS00D 293, SFBGS047 1) are little-endian, version 3.12, game 4. Their layout is Fallout 4's (debug property groups
  and struct orders, const flags, structs) with one addition: after an object's variables, its guards (a u16 count,
  then string-table references to their names). With it every object ends at its declared size less 4 and every file
  at its last object (SF-PEX oracle/pexsf.py, an independent Python reader).
- Opcodes 47 to 50: ArrayGetAllMatchingStructs (Fallout 76's, 12 uses), LockGuards (294) and UnlockGuards (326), a
  count and that many guards, and TryLockGuards (2), a result, then the count and guards. The names and argument
  shapes are the Creation Kit's Papyrus assembler's (PapyrusAssembler.exe: "G+" and "SG+"); the compiler's keywords
  are guard, lockguard, endlockguard, trylockguard, elsetrylockguard, endtrylockguard (PCompiler.dll). 83 objects
  declare 124 guards.
- The decompiler lists the guards as `Guard <name>` and shows LockGuards and UnlockGuards as VM comments; a
  TryLockGuards result reads `TryLockGuards(<guards>)`. LockGuard blocks are not rebuilt: the compiler unlocks before
  each Return inside one too.

## Starfield's sounds: Wwise `.wem` (2026-12-15, SF-WWISE-AUDIO)

Measured December 15, 2026 on the Steam install (Starfield.exe 1.16.244.0) with Python and C readers written apart from
the app; the code is `Core/Formats/Audio/Wwise/`. No Wwise tool, library or source was used: the layout comes from the
files and the Vorbis I specification.

- **The population.** The archives hold 382,013 `.wem` files (29 GB), stored unpacked in BA2 archives. Each is a RIFF
  WAVE with an exact RIFF length, `data` as its last chunk, and one of two format chunks. Vorbis: tag 0xFFFF, 66 bytes,
  362,085 files (349,118 mono, 12,967 stereo). 16-bit PCM: tag 0xFFFE, 24 bytes, 19,928 files (10,783 mono, 9,145
  stereo). ⚠ Tag 0xFFFE is also the standard's extensible format, whose chunk has 40 bytes: the length tells them apart.
- **The Vorbis format chunk**, little-endian, by its own offsets: 24 frames (u32); 28 and 32 the loop's byte offsets
  (u32); 36 and 38 the frames to drop at the loop's ends (u16); 40 the seek table's length (u32); 44 the first audio
  packet's offset (u32); 48 the largest packet's length (u16); 50 the frames to drop from the last packet (u16); 52 and
  56 decoder memory sizes (u32); 60 a number for the setup header (u32); 64 and 65 the block sizes as powers of two
  (u8; always 8 and 11).
- **The data chunk** is the seek table, the setup packet, then the audio packets, each after its length (u16), to the
  last byte. The packets' block sizes add up to the stated frames, less the frames to drop, on 362,085 of 362,085.
- **What Wwise drops and the rebuild puts back.** In the setup header: the codebooks (a 10-bit number each instead), the
  time domain transforms, the floor and mapping types, a mode's window and transform types, and the upper 14 bits of a
  residue's type. In an audio packet: the type bit and, from a long block, the two bits for its neighbors' sizes. The
  game uses 18 setup headers.
- **The codebooks are in the game's program, not in the app.** Starfield.exe and its CreationKit.exe hold the same 598
  in one run of 71,991 bytes (file offsets 62,014,176 and 147,634,704), found by the first book's eight bytes and taken
  only when all 598 are complete prefix codes. ⚠ A packed book takes `bits / 8 + 1` bytes, one more than its bits need
  when they end on a byte boundary. The app reads them at run time from the program nearest above the sound's archive or
  file; without it a Vorbis sound does not play and the message names the file. PCM needs no program.
- **Checks.** 324 sounds rebuilt in Python decode in FFmpeg without a message to exactly their frames. The Windows
  speech recognizer, given the subtitles of 40 decoded English voice lines to choose from, named the right one for 20,
  a wrong one for none, and gave no answer for 20. `StarfieldWwiseAudioRetailTests` pins two sounds per setup header to
  the byte.
- **Voice lines** are `sound/voice/<plugin>/<voice type>/<media ID as 8 hex digits>.wem`; the media ID is the one the
  INFO's TRDA stores. The Dialogue tab does not play them yet.
- **Sound banks** (`.bnk`, all 38 of version 140): chunks of a four-byte tag and a u32 length that fill the file;
  `DIDX` lists the embedded media (id, offset into the payload of `DATA`, length; u32 each). Five banks embed 372
  media, no id twice in a bank. Bank 2858723854 holds 97 sounds in the Vorbis form above, none of them also loose; the
  patch archive repeats it (another file with the same 97 ids). The other three (2286754810 in two archives and
  3545111303) hold 178 entries of reverb plugin data, no RIFF file; the other 33 banks embed nothing (`HIRC` objects
  and events alone). Explore > Assets opens a bank whose second chunk is `DIDX` as an archive of `<id>.wem` members,
  and its sounds play. The tree reads a bank's first 80 bytes where they lie in the BA2 (all five are stored
  unpacked; a packed BA2 file is still read whole within the 4 MiB sniff limit), so the 44,285,985-byte bank is offered
  too. A bank opened out of an archive is a copy in a temporary
  folder, so Starfield.exe is looked for above the member it came from too. `StarfieldSoundBankRetailTests` checks
  every bank against SF-BANKS oracle/banks.py.
- **Not read:** the seek table, loops (a sound plays once), and a bank's `HIRC` (which sounds an event plays).
