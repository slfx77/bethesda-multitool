# Settled: Fallout 4 and Fallout 76

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
These topics are settled: do not re-derive what they record. New settled topics for this area go
here, and CLAUDE.md gets only their name.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## From DO NOT RE-INVESTIGATE

- **Localized strings in record views, Fallout 4 / Fallout 76 / Skyrim** (2026-10-29, `f85904c27`;
  docs/formats/localized-strings-record-views-20261029.md holds the loader classes, counts and open items; Read in the
  2019 Fallout4.exe 1.10.155 with its PDB and verified independently; the Fallout 76 and Skyrim kinds are Inferred from
  it and agree on every value). A localized field reads its table by LOADER CLASS, not by signature: INFO NAM1 reads
  .ILSTRINGS; TESDescription's DESC, BOOK CNAM and QUST CNAM read .DLSTRINGS; every other lstring reads .STRINGS (FULL,
  LSCR DESC, DOOR CNAM/ONAM, QUST NNAM/NAM1, INFO RNAM; TERM DESC too, Inferred). A plugin resolves against its OWN
  tables, never a master's; id 0 is "", an id no table holds shows "LOOKUP FAILED! (.<EXT> 0x<ID8>)". ⛔ Near misses: the
  kind by signature (Fallout 4 359 values move, Fallout 76 593) and a master's tables for an override. BMT:
  LStringFieldKinds and SchemaRecordDecoder (Value the text, RawValue the id, DecodedNode.StringTable the table). Since
  package QUEST-LOG-NESTED the decoder walks a group's unsigned arrays and structs in Skyrim, Fallout 4 and Fallout 76
  (DecodeOneGroup; Oblivion, Fallout 3 and New Vegas keep the signed-children walk), so the lstrings nested there
  resolve: quest log entries QUST CNAM (.DLSTRINGS; Skyrim.esm 771, Fallout4.esm 921, SeventySix.esm 2,841, every
  one in its table; the Xbox 360 master's 771 big-endian), INNR WNAM and Fallout 76 QUST PEWR (.STRINGS), and
  QuestProfile's Stages rows show each log entry's text (records-actors-dialogue.md). ⛔ The walk change reaches
  other trees of the three games too: the moved subrecords now sit in the nested member that declares them (stage
  conditions, objective targets, menu buttons, terminal items, AVIF perk tree connections, Fallout 76 leveled list
  entry conditions), where they were top-level raw nodes or bound to a wrong top-level member (an AVIF connection read
  as its Skill Category); no subrecord that had a node loses it (localized-strings-record-views-20261029.md section 9).
  ⚠ Still raw: non-localized plugins. ⚠ Not walked: a group whose array element is a union of unsigned structs (QUST
  aliases): their subrecords get no node, before and after. Bucket B: LocalizedNestedStringRetailTests. Qualified by
  the foundation (2026-11-11,
  `007a3f02c`, together with the profiles below): both builds, the focused tests and 20 original-asset cases; not yet
  checked in the GUI. GMST DATA (2026-11-20, `e880cbfc8`, package VIEWS-FO4-REST; before, every Fallout 4 and Fallout 76
  game setting, numbers included, read "<4 bytes>"): Fallout 4 and Fallout 76 take xEdit's wbGMSTUnionDecider by the
  EDID's first character, case-sensitive ('s' the lstring, read from the plugin's own .STRINGS; 'f' Float; 'b' Bool,
  U32; 'u' U32 in Fallout 76 and S32 in Fallout 4, as xEdit; 'i' and anything else S32), on a 4-byte DATA only, and a
  string setting only with the plugin's tables (without them raw, as before); Skyrim takes the same decider since
  SK-VIEWS-2 (records-actors-dialogue.md), the older games keep GMST DATA
  raw, and Starfield keeps its own decider (its "wbGMSTUnionDecider" case in SchemaRecordDecoder; the Fallout 4 and
  Fallout 76 one is TrySelectGameSettingVariant). Measured: Fallout4.esm 2,039 settings (1,207 's': 1,156 resolved, 51
  id 0, none missing), SeventySix.esm 2,824 (1,791 's': 1,728 resolved, 63 id 0, none missing). Tests:
  Fallout4GameSettingDecodeTests (default suite), Fallout4PackageTopicRetailTests (opt-in, Fallout4.esm). Not yet looked
  at in the app window.
- **Fallout 4 / Fallout 76 record profiles** (2026-10-29, `f85904c27`; docs/formats/fallout4-record-profiles-20261029.md
  holds the offsets, addresses, counts and open items; Fallout 4 1.10.155 symbol exe and 1.11.240 Steam exe, read and
  verified independently). The quest, weapon, armor and NPC profiles read Fallout 4's own layouts: QUST DNAM 12 B (u16
  flags +0, u8 priority +2, f32 delay +4, u8 type +8); WEAP DNAM 132 B (ammo +0, speed +4, capacity u16 +52, type +54 by
  the PDB's WEAPON_TYPE names, "Gun (9)", secondary damage +55, weight +59, value +63, base damage u16 +67; the
  Secondary Damage row only for type 9 without ammo); DAMA = (DMGT FormID, u32 value) pairs, 8 B in Fallout 4 and 12 B
  in Fallout 76; ARMO DATA 12 B (value, weight, health) and FNAM u16 rating; NPC_ ACBS 20 B, where template-use flag n
  takes TPTA entry n when nonzero, else TPLT (the profile names the rows a template replaces and resolves nothing).
  Armor shows Male and Female World Model from MOD2 and MOD4 (the foundation's integration correction; ARMA MODL stays a
  reference). BMT: Fallout4ProfileFields and a Fallout 4 / Fallout 76 branch at the top of each profile's Build (no
  other game reaches it). ⚠ Fallout 76 takes Fallout 4's reading only where the stored layout is measured unchanged (the
  three DNAM quests, ARMO DATA/FNAM, ACBS, CRDT) and otherwise shows what is stored (QUST DATA and DAMA as hex, the
  170-byte WEAP DNAM as "Data (stored)"). Bucket B: Fallout4ProfileRetailTests. Qualified by the foundation with the
  localized strings above (2026-11-11, `007a3f02c`); not yet checked in the GUI.
  PACK and DIAL (2026-11-20, `e880cbfc8`, package VIEWS-FO4-REST; Fallout4PackageTopicFields, by xEdit's
  wbDefinitionsFO4 and wbDefinitionsFO76, no executable read). Before, both games took New Vegas's reading: every
  package's type read "Unknown (18)", Repeatable and Linked Start "No", the schedule Sunday at hour 0 (Fallout 76: hour
  0 and duration 0) and a data input's PLDT as the primary location; every topic read Type "Topic", no quest (both games
  store QNAM, not QSTI) and Flags 0x00, with Speaker, Journal Index and Dummy Prompt rows of fields they do not store.
  Now PKDT (12 bytes in every package): General Flags u32 by xEdit's wbPackageFlags names, Type u8 (18 Package, 19
  Package Template: the only values either master stores), Interrupt Override and Preferred Speed by the game's schema,
  Interrupt Flags u16 (and Fallout 76's Package Specific Flags u16); PSDT as stored numbers (⚠ Month holds only -1 and
  0, and 0 on 1,872 of 3,828 Fallout 4 and 2,659 of 2,708 Fallout 76 packages: never name 0 January); Duration in
  minutes; QNAM Owner Quest; PKCU's Package Template and Data Input Count. ⛔ The Combat Style is only a CNAM BEFORE the
  first PKCU (18 Fallout 4 and 13 Fallout 76 packages store one): a later CNAM is a data input's value (3,616 and 2,627
  packages carry such CNAMs), which the decoder reads as a Combat Style FormID. DIAL: DATA Topic Flags u8 (bit 0 Do All
  Before Repeating), Category u8 by the game's schema (Fallout 76's category 7, on 81 topics, shows the schema's
  "Unknown 7"), Subtype u16 as stored (xEdit's names are Skyrim's, and 84 of Fallout 4's 116 subtype values carry more
  than one SNAM code), SNAM the four-letter subtype code (a u32 in Fallout 76), PNAM priority, QNAM quest, BNAM branch,
  KNAM keyword, TIFC the stored info count; `show` prints the same view (RecordDetailBuilders.BuildDialogTopic).
  Measured: Fallout4.esm 3,828 packages (type 18 on 3,720, 19 on 108) and 35,443 topics, every one with a QNAM;
  SeventySix.esm 2,708 packages and 40,182 topics. Neither game has a CREA record (neither schema declares one, neither
  master stores one; their creatures are NPC_ records): documented and pinned, nothing read. Not shown: a package's data
  inputs, conditions, procedure tree and OnBegin, OnEnd and OnChange events. Tests: Fallout4PackageTopicViewTests
  (default suite; New Vegas's reading, Oblivion's flag names and a data input's CNAM read as a combat style as near
  misses), Fallout4PackageTopicRetailTests (opt-in, Fallout4.esm: the string settings, the package and topic censuses
  and the `show` lookup; 1 of 1 passed when `e880cbfc8` was built). Not yet looked at in the app window.
  Names (2026-12-02, package FO4-OBJECT-TEMPLATE-NAMES; the layout Read from xEdit's wbObjectTemplate and the
  Fallout4.pdb symbol names, the counts Measured): a record's name is its own FULL. The subrecords from OBTE to the
  STOP that closes it are its object templates (OBTE the count; per entry OBTF "editor only", FULL, OBTS; Fallout4.pdb
  names BGSMod::Template::Items::Load and Item::SetName, CopyNameTo and QFullNameEditorOnly, bodies not read), so a
  FULL there names one template ("Default", "Random Epic", "3 Arm: Standard"). Weapons and armor store their own FULL
  before OBTE, actors after the STOP (Fallout4.esm 195 of the 202 actors with templates, SeventySix.esm 1,082 of
  1,176); only OBTE opens a run. Near misses: the last FULL (the reading before; it titled Fallout4.esm's 10mm "Random
  Epic", 92 weapons, 71 armor pieces and 1 actor in all, SeventySix.esm 868, 602 and 64, NW.esm 8 and 43), the first
  FULL (EncProtectron03Legendary "Default"), "the FULL before OBTE" (every actor with templates loses its name) and a
  template FULL recognized only by an OBTF before it (4 Fallout4.esm template FULLs have none: Machete's "Kremvh's
  Tooth"). A record whose only FULLs are its templates' has no name and shows its editor ID: Fallout4.esm 4 weapons,
  11 armor pieces and DN049_LvlMrHandy_Outlet, SeventySix.esm 13 weapons, 25 armor pieces and 64 actors (50 of those
  actors hold a template name not marked editor only, such as LvlDeathclawScorched_Workshop's "Scorched Deathclaw").
  Starfield stores the same block (starfield.md). BMT: SchemaDrivenRecordParser.ParseRecord (the tree, the title, the
  Name row and the display names that links and lists read; the stored subrecords keep every template FULL). A
  non-localized plugin's display names still come first from the scanner's first FULL (PrePopulateFullNames in
  RecordParserContext), so there an actor with templates, or a record whose only FULLs are its templates', links by
  its first template's name: not fixed here (Fallout 4's 16 shipped plugins are all localized). Tests:
  ObjectTemplateNameTests (default suite), ObjectTemplateNameRetailTests (opt-in, Fallout4.esm and NW.esm). Not yet
  looked at in the app window.
- **Fallout 76 object LOD** (2026-10-29, `88f7cefb9`; docs/formats/fallout76-object-lod-20261029.md holds the layouts,
  counts and open items; data Measured and independently verified; selection Read and Emulated in Fallout 4 1.10.155,
  Inferred for Fallout 76). Blocks are named by their SW cell aligned to the .lod ORIGIN, not cell 0. ⚠ Read a
  Matrix44's 16 floats in FILE order (nif.xml's names are column-major); world = node translation + m[12..14], m[15] the
  REFR scale; resource-ID hashes are CRC-32, initial 0, NO final complement; the selection runs in float32. ⛔ Never pair
  a copy with a REFR by nearest position. BMT: Core/WorldData/ObjectLod, `world lod`, and NifDistantObjectInstances (the
  model reader expands a .bto through retained mesh companions). An expanded block converts to a Blender package
  (`07da73559`: its signed BC5 normals are decoded, never dropped or read as unsigned) and to GLB (`64d224071`: a
  scalar companion keeps its own size in a separate alpha image); no native Assets or world LOD drawing;
  texture-array binding open. Bucket B: ObjectLodRetailTests, NifDistantObjectInstancesRetailTests. Qualified by the
  foundation (2026-11-11): both builds, the focused suites, and one original three-tree block saved each way, then
  reopened and rendered in Blender 5.3 (static saved files, not game shading); not yet checked in the GUI.
- **Fallout 4 BSLightingShader materials** (2026-10-29, `de66dc303`;
  docs/formats/fallout4-bslighting-materials-20261029.md; Fallout4.exe 1.10.155 + PDB, confirmed in 1.11.240, +
  Shaders011.fxp, Read): the renderer resolves through Fallout4MaterialPrecedence; the model reader shares its helpers
  (binding, t, EyeCubeMap). A resolved .bgsm REPLACES the block: its WHOLE texture set (string i to engine slot
  [0,1,7,3,4,2,6,5,8]; ⛔ no per-slot block fallback; empty _s = White, empty cube = EyeCubeMap.dds), opacity, specular
  switch, env (byte 57), decal, Double_Sided (⛔ never OR). Alpha: discard a < t, t = f32(f32(ref x 0x3B808081) +
  0x3B80802C), plus 0x3B808081 at ref 4, whatever the stored function, with or without a .bgsm; the D3D12 decoder
  compares GEQUAL against float t, the submesh keeps the byte form (GREATER against the largest discarded byte). ⚠ A
  back face negates only the decoded z (B is NOT flipped). The light is fo4_lighting.hlsli under texture-state bit 23;
  approximated: forward, the sun only, BMT's ambient, shadows and emission, firefly bound kept (SA-1 to SA-20). Model
  tile rule v4 and decoded mesh cache v105: stored tiles and meshes rebuild. Qualified by the foundation (2026-11-11):
  both builds, 372 of 374 focused cases passed (two unrelated Starfield cases skipped), five original Fallout 4 and
  three WARP cases, two 1920 px native CLI captures (metal highlights, a darker roof); no game-frame, export or GUI
  equivalence; the census not rerun; not yet checked in the GUI.
  Default textures (2026-11-11, FO4-DEFAULT-DIFFUSE; 1.10.155 and 1.11, verified independently, settled in part; the
  format document's R12 to R18, SA-4 and O-3). An empty slot 0 binds DefaultTexture_DiffuseMap: 1 x 1, 1 mip, DXGI 28
  R8G8B8A8_UNORM, NOT sRGB, stored 0xffff0080 (memory 80 00 FF FF), sampled (0.501961, 0, 1, 1), a violet; abSRGB = 1
  picks it, not the slot number (slots 0 and 3), on the .bgsm route and (SA-18, Inferred link) the block route. ⚠
  DFPrePass PS 0x3 takes it undecoded while real diffuse files are sRGB-decoded: carry linear (0.501961, 0, 1), or bytes
  (188, 0, 255) beside sRGB textures uploaded as UNORM and never decoded. ⛔ Never the BGRA reading (1, 0, 0.502): the
  NormalMap control refutes it. ⚠ The raw value occurs 7 times in the 1.10 code; only its store is unique. The 11 shapes
  once counted are the power-armor `*Decal_Blank.BGSM` blanks (Alpha 0.0, blended, Decal; OMOD records and 3 load-screen
  STATs): very likely invisible (two links Inferred). Census (Measured): 226,009 NIFs, 1,180,038 lighting shapes, 56
  with an empty slot 0 (14 .bgsm, 28 empty block string, 14 no texture set); 733 more name a file no archive holds
  (Open). BMT since `ca0876149` (R18) binds the default for an empty resolved slot 0 on every path that resolves the
  Fallout 4 surface. ⚠ Bytes (188, 0, 255) (DefaultDiffusePreviewPixel) on the native, GPU sprite and CPU sprite paths,
  which never decode sRGB; linear (128/255, 0, 1) (DefaultDiffuseLinear) in GLB and model-reader base colors: never
  swap them. ⚠ A slot naming a file that fails to load is NOT empty (UsesDefaultDiffuse is false): it keeps BMT's
  missing-texture fallback (white on the native path). The blanks keep their Alpha 0.0 (a blended draw's alpha is
  texel x material alpha), so BMT draws them at alpha 0. Fallout 4 model tiles rebuild once
  (fallout4-default-diffuse/v1); the decoded mesh cache keeps its version. The integrator's native church capture is
  byte-identical before and after: no visual benefit claimed.
- **Fallout 4 HDR image space** (2026-10-29, `575b80b96`; docs/formats/fallout4-hdr-imagespace-20261029.md): a Fallout 4
  night is NOT dark in its light inputs; eye adaptation lights it. ⚠ The exposure clamps to HDR[5] (AutoExposureMin)
  FIRST, then HDR[4] (AutoExposureMax), though HDR[4] is named TARGET_LUMINANCE_MIN (14 IMGS invert them); luma is a box
  mean, not a log average; k = 1 - powf(1 - 0.01 speed, 30 dt), no minimum step. ⚠ fDaytimeColorExtension is a
  GameSetting: Fallout4.esm authors 2.0 (exe 0.5; the override is Inferred); BMT reads it through RecordParser's schema
  bridge, which keeps Fallout 4's typed GMSTs (without the GMST, 0.5 h). BMT: GpuTonemapMode.EngineFallout4,
  Fallout4ImageSpaceReference; expected to draw the emulated R2 (night E 4.5, wall 8,12,15; R1 keeps the sky raw);
  HDR[7] 0 drawn as 1 (SA-10). No bloom, color table (LUT) or fade is DRAWN yet. Since `8ceb7e939` (FO4-BLOOM-LUT,
  slices S1 and S2) the pieces exist and change no picture: the CPU reference of the game's bloom chain and
  color-table stage (Fallout4BloomReference, Fallout4ColorLookupTable with the game's acceptance test and identity,
  the library and the upload planner), and four named table slots with weights in GpuTonemapSettings.Fallout4Luts,
  filled by WeatherImageSpaceEvaluator in the game's order and never renormalized. The draw, bloom on and the GUI
  and command-line wiring are slice S3 (open). ⛔ A named table that no archive holds, or that the loader refuses, draws
  as the identity in the game with its slot's weight, silently (RD-1; Read in 1.10.155 and in the shipped executable):
  on retail data six names are held by no archive, and seven add-on interiors (DLC03Nucleus, DLC06VaultWorkshop, five
  Nuka-World cells) reach one (Measured once). Bucket B: Fallout4NightImageSpaceRetailTests. Qualified by the foundation
  (2026-11-11) with the focused cases (Fallout4ImageSpaceReferenceTests) and the five original Fallout 4 cases; not yet
  checked in the GUI.
  Second read and RD-1 (2026-11-11 and 2026-11-12, FO4-IMGSPACE2 and its follow-up; 1.10.155 and the shipped exe, each
  verified independently, settled in part; section 8 of the format document holds the addresses, tables and open items
  O-12 to O-19). Bloom (Read): a 4x4 box of the linear scene into RT 0x46 (ceil(W/4)), a per-channel bright pass max(D -
  HDR[2], 0) x HDR[3] with a 15-tap vertical Gaussian (sigma 3.5) into RT 0x44, 15 horizontal taps into RT 0x45
  (floor(W/4); all R11G11B10_FLOAT), ADDED to the scene with weight 1 before the exposure and the curve. ⛔ HDR[1]
  BLOOM_BLUR_RADIUS scales nothing in the bloom (the radius is the constant 7; HDR[1] is the curve's E), and HDR[3] is
  no composite weight. Color table (Read): its own pass (effect 0x0F, every world frame) after the tonemap, tint and
  fade; it reads the R11G11B10_FLOAT tonemap target, encodes g = c^(1/2.2) without a saturate, samples uvw = g x 15/16 +
  1/32 in up to four 16^3 volumes (from a 256 x 16 RGB24 strip: u = x mod 16 red, v = y green, w = x div 16 blue;
  linear, clamp) and sums them with their raw weights (the weather's w_A T and w_B T, the outgoing weather's (1 - T) w_A
  and (1 - T) w_B; a cell or room image space one slot of weight 1; an empty name the identity); no gamma follows. ⚠ A
  room transition (smoothstep over 3.0 s) blends the base data old to new but the tables REVERSED (old t, new 1 - t,
  then the new alone); a still shows the destination. Gamma is the literal 1/2.2: no setting, no INI key. ⛔ An interior
  without XCIM or a room image space takes 0x167 DefaultImageSpace, never 0x160 DefaultImageSpaceInterior (1,014 live
  interiors; Read in both executables); BMT already draws 0x167's values there and draws no room image space.
- **Fallout 4 directional ambient** (2026-11-13; Fallout4.exe 1.10.155 with its PDB, whose addresses these are unless
  marked shipped, the shipped Fallout4.exe and its Fallout4 - Shaders.ba2; read by an investigator and verified
  independently, whose labels and corrections are kept). A weather's eight DALC bands live at TESWeather + 0xE78, 32
  bytes each: six u32 colors (low byte red), the specular color at +0x18 and the fresnel power (a float) at +0x1C.
  TESWeather::GetDirectionalAmbientLightingColor 0x1406581E0 reads [weather + 0xE78 + 4 x (8 x band + face)] and the
  fresnel power sits at +0xE94 + 32 x band (Read; a 16- or 24-byte stride is refuted by the x 8 dword index). The
  loader's band order and its fill when fewer than eight bands are stored are NOT CHECKED in Fallout 4.
  Sky::SetDirectionalAmbientBlend 0x140652F30 (one caller, 0x14064F7F4 in Sky::UpdateColors) multiplies each byte by
  0.003921569 (1/255) with no decode, reads +0xE78 with the band index shifted by 5, writes the six colors to
  Sky + 0x3B8, the specular color to + 0x400 and the fresnel power to + 0x40C, and passes them to
  BSShaderManager::SetDirectionalAmbientColors (Read); its four weights, and that its two weathers are the current and
  the previous one, are Inferred. SetDirectionalAmbientColors (0x1427D64D0; shipped 0x142182770; Emulated in both with a
  unit impulse per face, identical) packs QDirectionalAmbientTransform 0x146721C30 (columns X, Y, Z and T, w = 1.0 at
  +0x3C, the specular color and fresnel power at +0x80..+0x8C; the raw colors copied to 0x146722030): a(n) = T + 0.5
  [n.x (C1 - C0) + n.y (C3 - C2) + n.z (C5 - C4)], T the mean of the six, C0..C5 in record order X+, X-, Y+, Y-, Z+, Z-.
  ⚠ A face takes the color stored for the OPPOSITE direction (a +Y normal takes T + 0.5 (Y- - Y+)) and the weights are
  LINEAR in n; the CPU calls no pow. Shaders (Measured): 91 deferred ambient pixel programs carry a three-row dp4 of
  cb2[6..8] with (n, 1) followed by a log, and one compute program the same on cb0[4..6] (92); one read whole decodes
  the G-buffer's view-space normal (xy x 4 - 2, z = -(1 - f / 2)), sets w = 1, takes the three dp4, then log, x 2.2, exp
  (Read). That the CPU folds view-to-world into the rows is Inferred. That the ambient is linearized alone and added to
  a sun the CPU already raised to 2.2 is the investigator's reading (the verifier re-read only the ambient's pow). ⛔
  Near misses: squared weights (a six-face lookup) and '+Y takes Y+': refuted by the emulated signs and the shader's
  three linear dp4. NOT CHECKED: the forward BSLightingShader use of constant 4, the exterior and interior branches of
  Sky::UpdateColors, the DFLight optional light branch and the LOD terrain's Local matrix. BMT at HEAD: Fallout 4 draws
  the flat mean T: AtmosphereState.Resolve sets the ambient to the sampled cube's Mean and
  AuthoredSkyArchitecture.SelectDirectionalAmbientForUpload returns no cube for Fallout 4 by default, so the shaders
  take AmbientColor; that equals the game's rule only for a normal-independent ambient. BMT also sums ambient and sun in
  gamma and raises the sum to 2.2 in the composite, where the game linearizes the ambient alone (the investigator's
  reading; the verifier did not re-read the composite order). SkyrimDirectionalAmbientTransform.Create builds exactly
  this matrix (x = 0.5 (X- - X+), T = sum / 6); TryCreate admits Skyrim only.
- **Fallout 76 exterior ambient** (2026-11-13; Fallout 76's dumped running image, addresses at its preferred base
  0x140000000, its shipped SeventySix - Shaders.ba2 and SeventySix.esm; three reads, each verified independently, the
  verifiers' corrections written; settled in part). Fallout 76 loads, blends and packs the DALC cube with Fallout 4's
  arithmetic (Read): 0x1409D13E2..0x1409D1404 stores DALC i at weather + 0xE88 + 32 i in record order, and 0x1409D0F46
  fills bands 4 to 7 only when fewer than eight are read (band 4, + 0xF08, the byte mean of bands 0 and 3); the blend
  0x140B4D500 reads [weather + 0xE88 + 4 idx] of up to three weathers, scales by 1/255 and writes Sky + 0x3C8; it has
  TWO callers, 0x140B4FE34 (only when [Sky + 0x36C] = 3) and 0x140B539FA (a stub from 0x140B539D0 that tail-jumps to the
  packer); the packer 0x143468BC0 builds Fallout 4's columns (0.5 at 0x144109778, 1/6 at 0x144109DD8, w = 1) and
  0x143475DF0 copies the 64 bytes to render-state slot + 0x150 (slot = 0x146D6E970 + 0x1B0 x index). A second,
  non-weather path packs too: a six-color stack loop 0x140B4FE90..0x140B5011C reaches the packer at 0x140B5011C
  (interiors or templates: Inferred). Its SHADERS do not evaluate it (Measured on the shipped package: 3,446 programs,
  2,667 pixel and 133 compute, no RDEF): no program of any three-row class evaluates a normal followed by a power, as
  Fallout 4's 92 do (one representative per class Read, programs 5, 42, 56, 63, 96, 2485, 2605, 2628, 2920 and 2924, all
  position, shadow or projection transforms; the rest Inferred); the package's own 358 constant names hold no 'mbient';
  'DirectionalAmbient' and 'AmbientSpecularTintAndFresnelPower' occur 0 times in the image (ASCII or UTF-16) and once in
  each Fallout 4 executable. The positive: 450 pixel programs carry both L1 spherical-harmonic basis literals 0.2820948
  and 0.4886025, matching 450 EnvironmentSH name entries (Fallout 4: 0 programs). EnvironmentSH 0x146D70BC0 is written
  by 0x1434C74C0 from a read-back cubemap of the sky and reads the slot only at + 0x2C: the cube, its projection, its
  consumers and its settings are the next topic, Fallout 76 sky light. The Enlighten exterior archives hold
  4,193,662,672 + 4,193,336,444 + 1,753,159,805 = 10,140,158,921 bytes (the interior ones 4.18 GB and 0.68 GB;
  Measured). ⚠ NOT PROVEN that nothing reads slot + 0x150: the accessor 0x143475A50 has 0 calls and 0 pointers (at the
  preferred base and at the dump's real base 0x7FF71A4B0000), the 25 direct getter calls (22 to 0x143475A00, 3 to
  0x143475CC0) and the 168 RIP-relative references into the slot block use other fields or the static initializer
  0x1403135D5, and no 16-byte load at +0x150 (339, 43 not from the stack) is proven to come from the slot; but getter
  site 0x1434CF718 stores the slot pointer as member 0 of an object whose constructor 0x1434CF700 has 62 call sites,
  which no call-site scan follows, and 200 code pages of the dump are encrypted. One observation settles it: the pixel
  constant buffers of one lit (or deferred) draw in a daytime exterior, searched for the 3 x 4 values 0x143468BC0 builds
  from the current DALC (absent means unused); statically, a decompile of that object's users. NewWeatherClear_i at
  12:00 (the Day band unblended, sun 220 from (0.187, -0.544, 0.818), plain Lambert, dimmer 1; Emulated, linear): under
  Fallout 4's rule a north wall (+Y) gets (0.166, 0.073, 0.289) with no sun and a south wall ambient (0.006, 0.324,
  0.074), total (0.399, 0.717, 0.467), so the green would sit on sunlit south walls; until `1b808f354` BMT drew the
  north wall (0.000, 0.511, 0.049) and the south wall (0.671, 0.817, 0.972). BMT's GUI lights every Fallout 76
  exterior with the climate default (WorldView3DControl.ResolveClimateDefaultWeather, the first WLST entry without a
  global; region weather runs only for Fallout 3 and New Vegas): APPALACHIA's CNAM 76Climate 0x0000727D lists one
  weather, NewWeatherClear_i 0x004398AE, at the startup hour 12:00 with its Day band unblended (Measured, its DALC
  cube: X+ (97, 113, 130), X- (75, 93, 111), Y+ (5, 188, 65), Y- (93, 113, 132), Z+ (42, 52, 62), Z- (101, 133, 169)).
  ⚠ That Y+ face is the master's only strongly green face among its 984 cubes (G > 1.5 max(R, B) and G > 60: the Day
  cube of 24 of the 123 weathers and all eight of ATX_Weather_RainbowLightRain; Fallout4.esm has none); the other five
  faces lean blue. From `ba5035b83` (2026-08-31) to `1b808f354`
  AuthoredSkyArchitecture.SelectDirectionalAmbientForUpload uploaded the six faces for Skyrim and Fallout 76 and
  SkyrimDirectionalAmbientTransform.TryCreate took Skyrim alone, so AtmosphereLight in terrain_textured.frag.hlsl and
  reference.frag.hlsl gave a Fallout 76 surface the face its normal points to, weighted by the squared component (the
  game's rule under neither reading), and sun-less north-facing surfaces turned green; the weather choice, the band
  layout, the image space and the tone step were ruled out; the flat mean (AtmosphereState.Resolve's ambient, which
  AtmosphereConstants12.From uploads as AmbientColor, the value water_fo4.frag.hlsl adds under FO76_WATER_OPTICS)
  carried the same face. ⛔ Since `1b808f354` BMT lights a Fallout 76 exterior whose weather has NAM0 colors (all 123 of
  the master's) from neither the DALC cube nor its mean, unless FALLOUT_VIEWER_AUTHORED_SKY=1 (below):
  Fallout76ExteriorAmbient evaluates the sky light's no-Enlighten-data state (next topic), the dome alone, in closed
  form. A weather without NAM0 colors (plugins only) gets no sky term and no rows (AppliesTo is false) and is lit by
  the flat mean of its DALC cube where it has one, no longer by its six faces; in a transition where one side alone
  has NAM0 colors the term is formed from sky colors lerped with the other side's placeholder palette. Ambient
  (linear, relative to BMT's sun) = 0.6 x 1.2 / 0.85 x K x sum lin(C_i) (alpha_i + beta_i n.z) over Horizon, Sky-Lower
  and Sky-Upper (NAM0 rows 8, 7, 0; lin = (byte / 255)^2.2), with alpha (0.0437, 0.6563, 0.2989) and beta (-0.0006,
  -0.4008, 0.4002) the sums of the dome's moments above and below the horizon (next topic;
  Fallout76AuthoredAtmosphereRetailTests.DomeMomentsMatchTheRetailNif re-derives the four moment vectors from the
  game's file within 0.001 under RUN_BUCKET_B=1) and no ground square. K = Sky Scale x float 11 / Sunlight Scale, each
  float blended by weight over the hour's image spaces of the weather's own bands (current and outgoing weather; the
  GUI's image-space list, a grade preview, does not change it), is the level relative to BMT's sun, which stays
  Sunlight / 255; 1.2 / 0.85 is the composite's ratio, carried on the ambient. The term goes up through the mode-1
  rows, Row0 to Row2 = (0, 0, s1 - s0, s0) with s0 and s1 the stored value at a wall and facing up (exact there;
  between and below, the line through the two), and as AmbientColor = s0, which water adds; AtmosphereState.Resolve
  alone sets that flat value at the default slot, and the 3D view (Fallout76SkyLightResolver, then
  Fallout76ExteriorAmbient.Apply) applies the hour's scales. VALIDITY: a field is used when finite and not negative
  and a weight when finite and positive (a weight of 0 or below is skipped silently, a nonfinite one sets Invalid); a
  missing field takes the engine's default slot (Sunlight 1, Sky 0.15, float 11 2: Measured; their use for a missing
  field Inferred) and an invalid one the same with Invalid; a contribution that names no IMGS, or an IMGS without
  these floats, takes all three defaults with NoImageSpace; no contribution gives the defaults (NoImageSpace); a
  blended Sunlight Scale of 0 gives the defaults with ZeroSunlight (no ratio to BMT's sun exists, so the valid fields
  are dropped); K is formed in float as (Sky Scale x float 11) / Sunlight Scale, so a product that alone overflows
  gives the defaults with Invalid even where the quotient would be finite (no retail record comes near it); a zero Sky
  Scale or float 11 stays zero; nothing is clamped. The 3D view logs one `[FO76SkyLight]` line whenever the
  contributing (weather, band, IMGS) records, the image-space dictionary (by reference) or the fallback flags change.
  The new rows and flat value are never NaN or infinite; that promise covers no other atmosphere field. ⚠
  MiscEnvironmentHandler reads Fallout 76 IMGS floats 6, 7 and 11 into ImageSpaceRecord.Fallout76SkyLighting through a
  Fallout 76 ENAM arm ahead of the Skyrim / Fallout 4 packed arm, from 32 bytes on (float 11 from 48; the master's
  ENAM are 48, 52 and 68 bytes), so the 143 IMGS with a 68-byte ENAM no longer yield a Fallout 4 ModernHdr (cinematic
  and tint still come from CNAM and TNAM). Without an ENAM the first FNAM, GNAM or HNAM of the record supplies floats
  6 and 7 (Inferred from the schema's shared prefix; the game's loader and its order are unread; an HNAM still yields
  its ModernHdr too), and float 11 takes the default 2 (the reader would take byte 44 of one at 48 bytes or more; the
  schema gives FNAM and GNAM 44 bytes, HNAM 36): invisible in the 96 FNAM slots (12 FX weathers whose sky is black in
  those bands), and K doubled against an authored 1.0 in FXNukeWeather's 8 HNAM and DefaultWeather's 6 GNAM slots.
  FALLOUT_VIEWER_AUTHORED_SKY=1 uploads the cube's six faces and withholds the rows (a diagnostic, not the old look);
  0 equals unset for Fallout 76; no setting restores the old look. APPROXIMATIONS: no Enlighten light (where the game
  has data it lights terrain from its lightmap instead of the sky term; BMT draws none); the dome seen from its origin
  (the Sky node's placement is unread); the composite's floor not carried (it is in exposed units, and the exposure is
  unread); one factor for terrain and objects (the game gives objects plain EnvSH, so BMT's objects get 0.6 of it);
  ambient and sun added in stored units, not in linear light. Predicted for NewWeatherClear_i at 12:00, not game
  parity: up-facing ambient to sun 0.1253 (luminance, linear), the low end of the next topic's Emulated terrain range
  with the composite, 0.125 to 0.135. A Fallout 76 command-line capture shows none of it:
  WorldAtmosphereCaptureContext refuses --hour for every game but Fallout 3, New Vegas and Fallout 4, and without it
  the capture binds neutral lighting constants (BethesdaViewerFrameConstants12). ⚠ Its Resolve calls
  AtmosphereState.ResolveWeatherTransition and never Fallout76ExteriorAmbient.Apply: admitting --hour for Fallout 76
  must add the resolver and Apply there, or the capture would show the default-slot flat value and no rows. ⚠ No test
  runs the upload (AtmosphereConstants12.From and the world view's block compile only in the Windows build; the tests
  stop at SelectDirectionalAmbientRowsForUpload): rows that do not reach the GPU leave every normal on the flat s0, so
  down-facing surfaces read the wall value, while north walls look the same either way. Capture telemetry's
  directionalAmbientUploaded reads false for Fallout 76 although the rows are uploaded (it reads
  SelectDirectionalAmbientForUpload alone), and its resolvedAmbientMeanColor is s0.
- **Fallout 76 sky light** (2026-11-13; Fallout 76's dumped running image at its preferred base 0x140000000, its shader
  package, SeventySix.esm and meshes\sky\atmosphere.nif; two reads, each verified independently, the second partly on a
  decompilation REA wrote of a reduced copy of the image, used as a lead and checked against the bytes; where they
  differ the later verifier's word is written; settled in part). What lights an exterior where Enlighten holds no
  prepared light data. CUBE (Read): 0x1434BBED0 (one caller, 0x1434BA8D0) steps a state at [0x14560F3FC]: -2 or -1
  render all six faces (mask 0x3F), then 6; 0 to 5 render face k (mask 1 << k) through 0x1434C6720, one face a frame; 6
  copies to staging (0x1430E5990); 7 maps the copy, projects it (0x1434C74C0, into the mean 0x146D70BB0 and
  EnvironmentSH 0x146D70BC0), uploads each face (0x1434BB150) and goes to 8; 10 restarts at 0 (8 and 9 NOT CHECKED).
  0x1434BF6E0 forces 10 when game time moves more than 2 x uExternalEmittanceUpdateThresholdGameTime (180). A face is 16
  x 16 ([0x145610488]), DXGI 0xA (R16G16B16A16_FLOAT) when byte [0x14560F3F8] is set, else 0x43; the projector always
  decodes halves (0x1434C7620). With bEnableSkyEmittance 0, 0x143476670 true or node flag +0xD0 bit 0 the texels, the
  mean and EnvironmentSH are zeroed (state 9): no sky ambient at all. The cube camera sits at the camera's world
  position (0x1434C68D4..0x1434C68EC, camera + 0xA0), frustum (-1, 1, 1, -1), near 1, far 2048
  (0x143532B3E..0x143532B8F; the sky programs write z = w); per face the rows dir; up; right are 0 +X;+Y;-Z, 1 -X;+Y;+Z,
  2 +Y;-Z;+X, 3 -Y;+Z;+X, 4 +Z;+Y;+X, 5 -Z;+Y;-X, the D3D cube table in world axes, so face 4 looks at world up (rows,
  not columns: 0x1434B1150 builds the draw matrix with the stored rows as the images of the local axes); that nothing is
  mirrored is Inferred. Draw list (Read): per face 0x1434C6720 sets draw flag 42 on the node, pushes the node itself,
  ShadowSceneNode children[0], the BSMultiBoundNode "Sky" [0x145D79530] = Sky + 0x30 that parents the atmosphere node,
  then the ground square, only where the Enlighten grid holds data (0x1434C6801..0x1434C6896). What else under the node
  is drawn (clouds, sun, moons, stars) is Open; the target, the clear and the depth state are NOT CHECKED. DOME: the
  colors at Sky + 0x138, + 0x12C and + 0xD8 (NAM0 types 8, 7 and 0, Horizon, Sky-Lower and Sky-Upper, the names Inferred
  from the type numbering) go to the sky vertex program as BlendColor 0, 1 and 2 (0x140B41B9F..0x140B41C63); SetColor
  0x140B4CCB0 takes bytes x 1/255, blends in CIE Lab and stores sRGB, so one weather's slot is byte / 255; the sky setup
  raises them to 2.2 (0x143559963..0x143559A70) and ps 8 multiplies by PParams.y = slot + 0x1C (Sky Scale) with no
  exposure (ps 8 Inferred). Sky vs 0: color = v.r BlendColor0 + v.g BlendColor1 + v.b BlendColor2, v the vertex color of
  atmosphere.nif (302 vertices, 600 triangles, identity transforms, z -30 to 255, radius up to 498.4) (Read). Its
  moments from the NIF origin per weight (Horizon, Sky-Lower, Sky-Upper), the sphere fraction alpha and the z moment
  beta times the band factor 2/3 (Measured, 40,000 rays): upper half alpha (0.0164, 0.1843, 0.2983), beta (0.0013,
  0.0973, 0.4003); lower half alpha (0.0273, 0.4720, 0.0006), beta (-0.0019, -0.4981, -0.0001): the mesh closes below
  the horizon in the Sky-Lower color. So the dome alone gives EnvSH(n) = K sum (alpha + beta n.z) pow(C / 255, 2.2) over
  both halves, K = Sky Scale x float 11 (the moments applied; it reproduces the verifier's dome-alone up value below).
  GROUND (Read): a square, vertices (+-1, +-1, 0) at scale 12288, at the camera less
  fEnlightenSkyCubemapTerrainGroundOffset 1500 in z (0x1434C676C..0x1434C67A2), covering below -6.96 degrees at the
  sides and -4.93 at the corners; Sky ps 12: L = tex(uv x 10) x cb6[3].x x (lerp(lerp(C0', C1', sat(v.z + 0.75)), C2',
  sat(1.9 v.z + 0.35)) + max(cb5[1].z, 0) x cb5[2]), Ci' = Sky Scale x pow(Ci, 2.2), cb6[3].x = slot + 0x40 =
  fEnlightenSkyCubemapTerrainAlbedoContribution 0.25 (cb6 built at 0x143559DFC), v the unit vector from EyePosition; cb5
  (0x1434B3DF0) is the sun, color pow(light + 0x15C, 2.2) x [light + 0x16C] x slot + 0x18 and direction
  -[light + 0x180]. ⚠ Its tenth argument would renormalize that color to unit length and the sky call passes 0
  (0x143559F09): the lit term is the full 216.8 (177.3 at noon). The texture is Open; that property type 9 (0x1434B9801)
  selects this technique (flag bit 11, 0x143559DE5) is Inferred. PROJECTION (Read and Emulated): each texel x
  slot + 0x2C (image-space float 11, the only multiplier), weight 4 / (1 + u^2 + v^2)^1.5, the sum normalized by 4 pi /
  sum(w), the bands x (1, 2/3, 2/3, 2/3) (0x1434C78AE..0x1434C78F6), XMSHEvalDirection 0x1435AC4E0 (0.282095, -0.4886 y,
  0.4886 z, -0.4886 x), three float4 (R, G, B): already cosine-convolved and divided by pi (a uniform 1 gives 1 for
  every normal; an upper-half 1 gives 1.0 up, 0.5 on walls, 0 down). Fallback: 0x146D70BB0 is the plain texel mean;
  LightProbeFallbackColor = fEnlightenExteriorScale (1.0) x mean with w = 1, or 0 when bEnableNodataFallback is 0
  (0x1434BC510); its consumers read only .w, as the switch to EnvSH (LightProbe#1 cb2[3].w, Effect#360 cb0[36].w). CAP
  (Read): PParams.y = min(slot + 0x1C, [0x146DA51AC]) when the cap is above 0 (0x14355986E, its only reader); the cap is
  0 unless the sky mode [Sky + 0x36C] is 2 (0x140B526BA; in mode 2 the cached image space's + 0x1C, 0x140B52752). Mode 2
  is an interior with cell flag 0x80 and not 0x100, or an exterior whose worldspace has an interior lighting template
  and DATA bit 5 clear (with bit 5 set, mode 1; TESWorldSpace + 0x280 = LTMP, stored at 0x1409D7D44, DATA at + 0xD8;
  that [TES + 0x88] is the worldspace is Inferred); 0 of the 56 WRLD records carry LTMP (Measured), so outdoors is mode
  3 and Sky Scale is uncapped. CONSUMERS (Read): DFPrePass#800 to #803, the terrain prepass, take 0.6 x EnvSH(n) of the
  world normal where the cell has no Enlighten lightmap (cb7[9] clear; else 0.6 x the lightmap t34), no clamp, then the
  exposure cb12[54]; their near field (EnlightenParams.y = 1.0 without a binding x fEnlightenExteriorScale 1.0,
  0x1434DAB00..0x1434DAC16; fades at 4096, 6144, 34000 and 48000) leaves exactly 0.6 x EnvSH at every distance.
  LightProbe#1 to #6 blend the probes toward plain EnvSH(n) (EnlightenParams.y x LightProbeAdjustParams.x =
  fEnlightenExteriorScale x fGlobalProbeScale, both 1); 440 Effect programs carry it too (cb0[37]). COMPOSITE (Read,
  DFComposite#33): out = albedo x max(t12, w) x m x y + t7 x m x z + emissive, m = min(AO, SSAO), with cb12[55] =
  (fAmbientOcclusionUndersideShadowInfluence 1.0, fCompositeAmbientOcclusionIndirectLightingInfluence 1.2,
  fCompositeAmbientOcclusionDirectLightingInfluence 0.85, fCompositeAmbientOcclusionMaximumIrradiance 0.0758) for
  exteriors (_Exterior:LightingModel) and (0.7636 or 1, 1.0, 0.8, 0.0864) for interiors, written by 0x1430E0670 (floats
  220 to 223: Emulated) and chosen by [0x146D6F130 + 0x201] (0 = exterior Inferred from the names); the floor 0.0758 is
  in exposed units; that t7 is the direct light is Inferred. SUN (Read): [light + 0x16C] = 1.0 (Sun constructor
  0x140B5CE20), the Sun update copies Sky + 0x108 (the Sunlight row) to the light (0x140B5E4CE..0x140B5E504), LightColor
  = pow(Sunlight, 2.2) x 1.0 x slot + 0x18 (0x14350ED3E..0x14350EDF6); DFLight#2: albedo x LightColor x max(N.L, 0) x
  shadow; AdaptativeLightParameters (0, 0.8333 / 2^6, 0.8333 / 2^2, flag) against the ambient's clamp cb12[54].z,w
  = 0.8333 x 2^-(ENAM floats 4 and 5, 6 and 2 here): the sun's exposure equals the ambient's. Ambient and sun add in
  linear HDR. SCALES: slot + 0x18 Sunlight Scale = IMGS ENAM float 6 (300 in NewWeather_ClearDAY_i 004398A1),
  slot + 0x1C Sky Scale = float 7 (100), slot + 0x2C = float 11 (1.0; 0.7 to 3.4 over the Clear bands): Measured (the
  slot defaults match the 499 retail ENAM float by float) and Read (bEnableEnlighten = 1 writes four settings over
  slot + 0x34..+0x40, ENAM floats 13 to 16, 0x143479000..0x143479038); the IMGS loader is not found. Settings (current =
  default; of the INI lines read only bEnableEnlighten = 1 sets one): bEnableSkyEmittance 1, bEnableNodataFallback 1,
  bEnableEnlighten 1 (also in Fallout76.ini), fEnlightenExteriorScale 1.0, fEnlightenSkyCubemapScale 1.0 (bound only in
  356 Water programs; it does not touch EnvSH). LEVEL, NewWeatherClear_i at 12:00 (Emulated, game linear units; sun
  216.8, 177.34 on an up face): with the ground's texture at 0 (the texture is Open) EnvSH up (16.34, 28.39, 60.94),
  wall (10.08, 16.59, 33.37), down (3.83, 4.80, 5.82), at 0.2 wall (14.74, 21.55, 38.88) and down (13.66, 15.28, 17.43);
  the dome alone (no grid data, no ground) up (14.98, 26.43, 57.60). Up-facing ambient against the sun (luminance):
  terrain 0.089 to 0.095, probe-lit 0.148 to 0.159; with the composite's 1.2 and 0.85, 0.125 to 0.135 and 0.209 to
  0.224; blue in linear light. ⛔ Near misses: a black ground (the square is lit and sky-tinted); a disk (a square); a
  column reading of the face matrix (column 2 also gives six faces; the rows are Read); the cap as 'the three-color
  atmosphere' (that is sky TYPE 2, property + 0xB8); (0.8, 1, 1, 1) as cb12[55] (it is cb12[56], floats 224 to 227; the
  floor would be 1.0); a weather or time sun dimmer (none in the Sky code); the ground's sun at unit length (flag 0);
  0x1434B9040's (0.6, 0, 0, 0.6) as an intensity (probe normal-shift settings). Open: where the Sky node sits against
  the camera (Sky::Init zeroes its translate at 0x140B4E112, and the sky shader's World is the geometry's world
  transform minus the frame origin, so it matters: seen from the bound center, z 112.5, terrain would be 0.0755 to
  0.0814); the dome against ground draw order (both z = w, the ground pushed second); the ground's texture; t7; 115
  stores to light + 0x16C in the image, none in the Sky code but the Sun constructor's, unclassified. One read settles
  the placement: the per-frame writer of the Sky node's translate (a caller of NiAVObject::Update on [0x145D79530] or
  Sky + 0x30 outside Sky::Init), or one daytime frame's DFPrePass#802 cb2[5..7]. BMT draws no sky cube and no Enlighten
  data, and its Fallout 76 grade still takes no image space by default (GpuTonemapSettings.ForGame gives
  ClampDefaults, the plain clamp, unless FALLOUT_VIEWER_MODERN_IMAGESPACE is set; GammaAcesDefaults until the owner
  ruling of December 17, 2026 removed GammaAces); since `1b808f354` Fallout76ExteriorAmbient
  evaluates this topic's no-Enlighten-data state, the dome alone, in closed form from IMGS floats 6, 7 and 11 (the
  previous topic says how).
- **Fallout 4 precombined geometry** (`f97edbbcd`; docs/formats/fallout4-precombined-geometry-20261029.md; Fallout4.exe
  1.10.155, verified). A REFR its cell's XCRI lists draws no 3D (not an ACHR or item base); each mesh key draws
  PreCombined\<cell>_<key>_OC.NIF (a cell a DLC plugin defines names its plugin's folder), whose Data Size 0 shapes take
  vertices from <plugin> - Geometry.csg by (Ba2PathHash(stem), INFLATED-stream offset). XCRI's second count is DWORDS,
  not pairs. Instance = s (F p) + t; F's nine file floats are column-vector rows (row-vector M[r][c] = f[3c + r]);
  Fallout 76's Matrix44 file order is row-vector rows: never share the readers. Since `69df4ce08`, as the engine does,
  a listed reference hides whether or not its key's NIF exists, and an absent _OC.NIF draws nothing. BMT's guards: no
  reference hides without a mounted .csg (view and capture publish the art before any bake); ⚠ a key whose NIF
  resolves in no mount keeps its references drawing (and a cell that draws no key then draws all of its listed
  references) unless it is KNOWN absent: no mount holds it ambiguously or failed its check, the once-per-set names
  snapshot of the unmounted .ba2/.bsa in the mounts' folders is complete (strict enumeration and name tables; every
  mesh name read must survive the tolerant index) and lacks it, and no loose copy is in a mount folder no loose mount
  covers (Linux: segments matched case-insensitively, two matches = unknown). An archive outside the mounts' folders is
  never seen. Each key has a mesh origin the decode subtracts. The
  shape builder bounds every vertex field to its descriptor's stride. `render world` buckets placements by position but
  keeps a selected cell's XCRI-listed references with that cell; an owner outside the selection leaves its references
  drawn one by one. Qualified by the foundation (2026-11-11) with the focused cases (PrecombinedShapeBuilderTests,
  WorldReferenceCombinedCaptureCellsTests, WorldCombinedArtPublicationTests) and the 19 selected original-data cases,
  among them PrecombinedRetailTests, Fallout4CombinedObjectRetailTests, Fallout4CombinedObjectDlcRetailTests and
  BsVertexDataDecoderRetailTests; not yet checked in the GUI. Merged models switch (PERF-P1, `25271ec10`): Settings >
  Performance > Merged models, default on; its key Viewer.Detail.MergedModels (workflows.json) is stored only where the
  value differs from the active preset's, so under Faithful only as off; off draws every listed reference from its own
  model, and a 3D view holding a Fallout 4 world reloads its assets at once (RefreshResidentAssets).
  ⚠ UseCombinedObjects is set before SetCombinedArt: changing it alone never rebakes a baked cell. Presets (PERF-P2,
  `8ceb7e939`; on the card from P3): Merged models is on under Faithful and Performance, off under Quality;
  Viewer.Detail.Preset stores performance or quality (absent = Faithful); GameRead stays true under every preset.
  `render world` draws Faithful unless --detail says otherwise (quality draws the listed references one by one; only
  saved reads workflows.json) and prints a detail receipt line (detail.mergedModels with its value and source, preset or
  changed); the 3D view's window captures carry the same fields, and a build whose Merged models is off logs "Merged
  models off ({preset}); ... unlike render world.". Value model (PERF-P3a, `664f7e2d2`): three more keys,
  Viewer.Detail.DrawDistance (low, best, or 4 to 200 cells), Viewer.Detail.LodDistance (game, never, or 4 to 200
  cells) and Viewer.Detail.CellLods (on or off), after Viewer.Detail.MergedModels, each stored only where it differs
  from the active preset; words are exact (no trimming, no other case), numbers invariant with up to two decimals, a
  number outside 4 to 200 is clamped with one log line and any other text gives the preset's value with one log line.
  Faithful is best / game / on, Performance low / game / on, Quality best / never / off. The game numbers
  (GameDetailValues) are the preset files' fBlockMaximumDistance (Fallout 4 100,000 / 250,000, Read; Fallout 76 the
  same numbers, Inferred; Skyrim 75,000 / 250,000, ValueOnly), fBlockLoadDistance in Fallout 3 and New Vegas (125,000
  in every file, ValueOnly) and Oblivion's uGridDistantCount 25 read as cells (102,400, Inferred); Morrowind and
  Starfield take 16 cells (Ours), as LOD distance "game" does in every game. Fallout 76's ground follows none of them,
  and Cell LODs applies to no game (no game's far models are drawn). Every detail receipt prints the three rows as
  detail.drawDistance, detail.lodDistance and detail.cellLods (PERF-P3b, `d0a159719`); render world and render
  world-terrain resolve them for an orthographic capture, where they never apply (the frame of
  `render world-terrain --view perspective`, `6cccb3d98`, resolves them for a perspective view). The 3D view
  resolves them for a
  perspective view (`8e76923ef`): full detail R = min(L, D) in cells of the open world, 16 cells under Faithful and
  Performance in every game, set when a world loads (a new world, or a new cell size) and when the rows change,
  never on a worldspace switch or an asset refresh inside the same world. The view's 800,000-unit limit and the
  memory policy's temporary limit still decide what is drawn, and nothing saves that limit; the log prints
  "[Performance] {game}: full detail {R} cells ({R} units); draw distance {D} cells ({D} units)", ending in "; the
  view stops at {drawn} units" when the view draws less than R. The owner took the preset table and both
  recommendations on November 13. The card (`8e76923ef`): Preset (Faithful, Performance, Quality, and Use preset
  values under a line that counts the rows changed); View (Draw distance: Game best, Game low or Custom; LOD
  distance: Game, Custom or Never; no Cell LODs row), with the open world's cells and a word per row; Detail
  (Merged models; since `1582ee471` also Ground detail, for Fallout 76 only: the Fallout 76 terrain LOD topic). The
  card shows the saved settings, never a distance a memory limit draws. Page Up and Page Down
  in the 3D view step the requested distance by 1.25 (never the drawn one) and save it as a row change: LOD
  distance = c inside the draw distance; a step that reaches the draw distance from below stops there first (LOD
  distance Never, Draw distance kept, so a preset's Draw distance row stays); only a press from the draw distance
  saves LOD distance Never and Draw distance = c. It is logged as "[Performance] Page Up: full detail {c} cells;
  saved LodDistance = {c}"; without loaded settings, in a game the rows do not apply to, or before a new world's
  rows apply, a press is unsaved as before. The 3D settings panel shows full detail as a read-only line. Not yet
  checked in the GUI.
  Second read (2026-11-11; Fallout4.exe 1.10.155 and 1.11.240, verified independently, settled in part; section 11 of
  the format document holds the addresses, tables and open items). ⚠ A BSMeshLODTriShape's three sizes are CUMULATIVE:
  level L draws triangles [0, 3 x (prims[0] + ... + prims[L-1])), so level 3 is everything and the NEAREST; L = dist >
  d1 x s ? 1 : dist > d2 x s ? 2 : 3 (dist from the fade node's bound center, s = 1.2^log2(r/256), mesh LOD off forces
  3), chosen per merged shape (a BSMergeInstancedTriShape the same); BSTriShape and BSSubIndexTriShape draw everything.
  ⛔ "(0, 0, n) is far-only" is backwards: those pieces draw only up close; BMT applied R9b and the sibling far rule
  (3,151,539 triangles in 2,995 models) until `753d372bd` (the next topic). d1/d2 are settings x
  fMeshLODFadeScalar: compiled 3500/2000 exterior, 2600/1950 interior, 2844/2048 trees; the presets set the exterior
  pair (Low 4000/1600, Medium 6000/3000, High 8000/4000, Ultra 9999999/9999999). A missing _OC.NIF gets no handle,
  marker or log; zero handles cancel the cell's load; the key list drives load and attach; the references stay hidden
  (the 38 of SA-15 in every case, and their cells are empty with the base game; BMT hides them too since `69df4ce08`;
  in the official Load Order with every archive, 22 of the references listed under absent keys exist in the cell that
  lists them, in 14 exterior cells). A missing model file draws NOTHING; Marker_Error.NIF (an 84-vertex upright disc
  in Fallout 4, Fallout 3, New
  Vegas and Skyrim, never a tombstone) replaces only a file the index holds that loads 0 top-level objects, and by
  default that index takes loose files only under STRINGS\ and MESHES\DEBRIS\. BMT at `0c1ad9c3e` draws no marker.
- **Fallout 4 mesh detail steps** (`753d372bd`, FO4-MESHLOD-1; the rule Read in Fallout4.exe 1.10.155, Steam 1.11.240 in
  part, FO4-PRECOMBINE2; section 11 of docs/formats/fallout4-precombined-geometry-20261029.md holds the addresses). A
  BSMeshLODTriShape's three sizes are CUMULATIVE steps: level L draws the first 3 x (sizes[0] + ... + sizes[L - 1])
  indices; level 3, everything, is the NEAREST. BMT draws level 3 everywhere: per reference
  (NifSubmeshExtractor.ExtractBsTriShape takes the first min(sum, Num Triangles) triangles; a sum of 0 draws nothing;
  on retail data the sum equals Num Triangles on every shape) and in merged models (every instance, every segment).
  ⛔ No far rule, no sibling drop, no copy rule, no far flag: each stood in for the unread rule and dropped detail the
  game draws up close. The model reader keeps every stored triangle and its 'lod' fact says the game draws the sum
  (drawnLevel 3, Read). The game picks L = dist > d1 x s ? 1 : dist > d2 x s ? 2 : 3, s = 1.2^log2(r/256); the presets
  set only the exterior pair (Ultra 9999999, so level 3 outdoors except for tree-class models, which use 2844/2048 and
  are not yet identified), interiors 2600/1950. BMT draws no distance step (a later Performance row). ⚠ The decoded-mesh
  disk cache version moved with it (every game's decoded meshes re-decode once: the version is global), and a Fallout
  4-only model tile marker (fallout4-mesh-lod-level3/v1) makes stored Fallout 4 tiles rebuild once while other games
  keep theirs. `export nif`: the 475 far-only models move from the native GLB writer to the shared neutral writer; the
  2,995 mixed models already used it and now carry the regained pieces. BMT now also draws the exact-duplicate triangles the
  copy rules dropped (161 in 0000E095's merged models, 1,073 per reference in Fallout4 - Meshes.ba2) and every far-only
  merged instance at its near twin's transform (complementary detail of the same model, not a copy), as the game does at
  level 3. Open: the tree-class fade nodes, the shadow and reflection passes' level, the BSMergeInstancedTriShape set
  per level, and whether the game's depth test shows the coplanar exact duplicates, MetalIntCeilingA1x1Mid01's coplanar
  panels and workshop_Res01ModernRubble02B's floor slab flickering (a capture in 0000E095 is owed). Bucket B: MeshLodRetailTests, PrecombinedRetailTests,
  BsVertexDataDecoderRetailTests. Not yet checked in the GUI.
- **Fallout 76 terrain LOD** (`76cdbf5a5`; Appalachia.btd Measured; the game's rule Read in the Fallout 76 runtime image
  on 2026-11-12 by two reads, each verified independently, settled in part:
  TestOutput/re-wave-20261029-newgen/FO76-RT-SCOUT and FO76-CLIPMAP; section 8 of
  docs/formats/fallout76-object-lod-20261029.md holds the addresses, tables and open items): BTD levels are NESTED,
  level l is level 0 every 2^l samples (spacing 32 << l); no terrain LOD mesh or texture ships. ⛔ The .lod quadtree
  draws NO land in Fallout 76: its six root updates pass masks without the land bit 0 (0xE2, 2, 2, 0x22,
  2 + (byte << 5), 0xE2; Fallout 4 passes 0x87 and 0xA7 at the matching sites), so it serves object stand-ins only,
  whose reach fBlockMaximumDistance bounds (the multiplier m Open); neither H1 nor H2 describes the game. The ground is
  BGSLODTerrain's clipmap: five levels of 1,024 texels, a texel every 32 << L units; level L holds BTD level L (the
  level-4 base merged with stored levels 3 down to L), color only for L >= 2, ground cover only for L = 0; each level's
  center snaps to the NEAREST 1 / 2 / 4 / 8 / 32 cells. The drawn level is ring membership with a hard switch and level
  0 drawn whole, so the same clipmap draws the loaded cells' ground (that no other land renderer exists is Open): for a
  camera at the center of cell (0,0) the level edges lie 16,384 / 34,816 / 63,488 / 120,832 units out along +x and the
  end at 268,288 (Emulated; the edges move with the snap; by the investigator's derivation the end lies 48 to 80 cells
  out along an axis). Level 4 never draws its column and row 63, so its drawn end there lies 260,096 units out along
  +x (Read + Emulated, FO76-EDGE-READS row 2). ⚠ Patch 31 (+x and +y) samples level L + 1 on every boundary vertex;
  all four outer sides are limited to factor 8 or less, so their vertices sit on even texels, which hold level L + 1's
  samples, and each outer edge runs straight between them (Read, FO76-EDGE-READS row 7). A reader that draws every
  texel must put an outer edge's odd vertices on that line (the mean of their two even neighbors), on all four sides.
  Tessellation follows the projected error at a fixed 960 x 540; which setting is its threshold is NOT SETTLED.
  BGSLODTerrain reads none of the block, tree and split distance settings (the role of fDistantLODFadeRadiusInner and
  Outer is Open). ⚠ The .lod origin (-190, -221) is not the BTD's; its five fields are (-190, -221, 512, 4, 32), and the
  clipmap's coarsest snap step is max(16, the fifth) cells (32 here). ⚠ TERRAIN FILE ORIGIN: cell c's first level-0
  sample is res/2 + 128c (12,864 + 128c in Appalachia), Read at three sites (0x073A245, 0x0735C2D, 0x074F350), never
  128 (c - CellMin): the gap res/2 + 128 CellMin is 64 samples (2,048 units) in Appalachia (201 cells a side) and 0 in
  EXM1PittWorldspace (50). The control for any origin is the file's own per-cell (min, max), the exact range of the
  cell's in-file 129 x 129 samples (Measured): level-4 base, 0 of 40,401 cells outside against 35,601 under
  128 (c - CellMin); level 0 on 406 cells, 0 against 370; 241 placed plants, median 5.6 units off the ground against
  525.1 (the survey's own reader). ⛔ BMT mapped a cell at 128 (c - CellMin), half a cell off on both axes for the near
  and the far ground (heights, texture layers and sets, ground cover, colors), until `2feedf974` (FO76-BTD-ORIGIN):
  since then BtdFile.CellOriginSampleX/Y give res/2 + 128c and every per-cell accessor reads in sample space; the
  per-cell range table is indexed by cell and never moves; a Fallout 76 file whose resolution is not a multiple of 128
  is refused (BMT's refusal, not a game rule). Outside the file every read is 0 (the game's zero fill of a request, Read
  by the investigator only; a request partly past the file is clamped and zero-filled, and its patches are drawn when
  in view, so the game draws that ground at minH, -700 here: Read, FO76-EDGE-READS rows 3 and 6): BMT draws the outer
  half of Appalachia's east and north border cells flat at -700, a wall up to about 35,000 units where the border is
  high. A quadrant past the map
  (index 2 x cells, 402 in Appalachia) has no texture-set entry (16 bytes 0xFF, no ground-cover mask bits): BMT's
  choice, not read. Starfield keeps 128 (c - CellMin) (Starfield.exe not read; its tables fit it). Bucket B:
  BtdCellOriginRetailTests (Appalachia and the Pitt); at `2feedf974` it and the repinned TerrainLodRetailTests passed 31
  of 31 cases, and Fallout76LazyTerrainLayerTests on the original SeventySix.esm 2 of 2 (the integrator's record,
  docs/complexity/sf-terrain-20261112.json); no picture of the moved ground was compared. ⛔ Since `1582ee471`
  (FO76-GROUND; design TestOutput/re-wave-20261029-newgen/FO76-CLIPMAP-DRAW/r2/design/DESIGN.md with its three addenda
  of 2026-11-15 in ../k2/design) BMT draws the game's five grids, and the November 11 lane (the quadtree patches of
  `76cdbf5a5` and `4fe01788f`: Fallout 4's split rule, node L drawing BTD level log2(L) - 1, the fold and the drawn set)
  is removed; of Core/WorldData/TerrainLod only TerrainLodWorldSupport stays (the Starfield-style refusal). In every
  perspective frame of a Fallout 76 world whose loose Terrain\<world>.btd and .lod BMT can use, the grids draw the whole
  ground, the near cells included, in color, sun shadows and the water mirror, and the near cell renderer is not called
  (one renderer draws the ground, so nothing is drawn twice and no exit margin is passed). Each level is held as GPU
  textures in the game's planes (height R16_UNORM, normal R8G8_SNORM, the stored land-texture word R16_UNORM) addressed
  with wrap-around, and every listed patch is one fixed 17 x 17-vertex patch moved in the vertex program
  (fo76_clipmap.vert.hlsl); the snap, the windows, the rings and the level-4 clamp are the read rule
  (TerrainClipmapLayout, TerrainClipmapFrame, TerrainClipmapRings). Each pass builds its own patch list: the live color
  pass, the water mirror and the GUI and profiler captures from their own camera, aspect and far plane
  (TerrainClipmapViewCut: the game's outline rule and level-4 circle); the sun shadow pass lists every patch of the
  drawn set inside the rings and the level-4 clamp, with no cut by the light's frustum (the GPU clips what falls outside
  a cascade). A level whose center steps is refilled a strip at a time from the file (BtdFile.ReadLevelWindow) through
  the store's 4 MiB staging ring, in the live color frame only, and switches when its strips are in and the drawn
  windows nest (TerrainClipmapResidency); a level refilled whole is hidden until it switches, and the next coarser drawn
  level draws its area, so no drawn level shows half-copied texels. A strip step that does not fit the ring's share of a
  frame for three frames in a row (the ring's generations in flight) is refilled whole instead, hidden meanwhile. The
  file is read on the render thread, in the frame that copies the bands: each level keeps the decoded blocks one band
  row of its window touches (TerrainClipmapLevelData's block cache, Ours), and the bands of a level refilled whole stop
  for the frame once its read budget is spent (TerrainClipmapBandPacing: the near terrain's 2.0 ms, scaled by the frame
  time up to 8.0 ms), while a strip level released for a frame is always copied whole in it. A world BMT cannot use (no
  loose .btd or .lod, a Starfield-style file, a .lod fifth field that is not a power of two up to 512), or whose
  game-width grids fail to be created, keeps the near cell ground, with one log line naming the reason. `world lod
  --terrain` prints the same grids for a camera at a cell's center, without the view cut (commands-general.md). Bucket
  B: TerrainClipmapRetailTests.
  BMT's own, not the game's (D1 to D17 of the design): every texel is a vertex (the game tessellates by projected
  error, its threshold not settled), with the game's heights wherever the game has a vertex; besides patch 31, patch
  30's east and north edges take level L + 1 (Ours: the one place BMT is coarser than the game); the far plane is
  BMT's, from the render distance and the grids' farthest drawn patch corner (the game's is not read), so the level-4
  circle cuts nothing and the outer edge can show more of the same ground than the game, never other ground; the cut
  keeps every patch the outline touches (the game's row rounding is not read: patch counts can differ, the picture
  should not, Inferred); every level always takes its after-load window and reads 0 past the file (the game freezes a
  level whose new strip lies wholly past the file, so while the camera walks toward the edge BMT shows more of the
  plain); normals are central differences of the level's heights; the land textures are mixed per texel from the
  stored word and the quadrant's texture set with the near ground's 3-bit weights (the game's height blend is not
  read), which on a synthetic cell agrees with the near ground's weights at 961 of 1,089 vertices and differs on the
  cell's two midlines and its north and east edges (Fallout76ClipmapMixTests; in the 3D view the near ground also
  sums the neighbor cells on its west and south edges, Inferred); no BTD color tint; past the map BMT's untextured
  terrain color; lighting and fog are the near ground's.
  Where a level's ring hole is not whole patches of that level, the cut's kept patches overlap the finer window: the
  drawn pairs (0, 3), (0, 4) and (1, 4), so at 16 to 64 cells of Ground detail, or while hidden levels leave level 0
  next to level 3 or 4, or level 1 next to level 4 (at the game's width two or more consecutive hidden levels; at 8
  cells level 2 alone) (Arithmetic; every other pair, the game's width with every level drawn included, is whole for any
  camera and refill). There the coarser level's pixel program drops each of its samples inside the finer window, tested
  at that sample, and writes the rest as its coverage (Ours, `f9d2e0f35`; TerrainClipmapFrame.FinerClipLevel,
  fo76_clipmap.frag.hlsl); elsewhere no level clips. Before `f9d2e0f35` every level after the first drawn one discarded
  whole pixels by their centers, which under 4x multisampling left 1 or 2 of 4 samples at the clear color along every
  level edge. That an output coverage mask is ANDed with the rasterizer's coverage and also gates depth writes is read
  from the D3D11.3 functional specification (sections 16.9.4 and 16.12), not measured for depth. Tests:
  TerrainClipmapFinerClipTests (default suite), and on WARP TerrainClipmapCoverageGpuTests with the shader compile
  gate's TerrainClipmapShaderCompileTests, 20 of 20. The commit was built and tested by the Bethesda session in its own
  build clone (at `15f240509` with the Shared pin `883b8248` and its eight packages applied together; build.ps1 -Full
  -AnalyzerProfile Development, both targets, 0 errors; the default suite 42,316 tests, 32,588 passed, 0 failed, 9,728
  skipped), not by the integrator; the Full analyzer profile was not run. No picture of the corrected ground has been
  captured or looked at, and the per-sample path's frame time is not measured.
  Ground detail (Settings > Performance > Detail; Fallout 76's perspective view only; key Viewer.Detail.GroundDetail,
  game or 8, 16, 32 or 64, stored only where it differs from the preset; receipt field detail.groundDetail, last): As
  the game is the game's 1,024-texel level 0, about 4 cells of full detail (Read); 8 to 64 cells widen level 0 to cells
  x 256 texels, 2,048 to 16,384 (Ours, "Our choice beyond the game's value"); levels 1 to 3 that a wider level 0 covers
  are not drawn, level 4 always is, and past the row's width the coarser grids still draw. A level is drawn only inside
  the next coarser drawn level's window (Ours): the windows nest at every width but 64 cells, where level 0 can pass
  level 4's window by up to 16 cells on one or two sides and is cut at its edge, so at 64 cells the full-detail ground
  ends at the coarsest grid's edge on the sides where it would pass it. Faithful and Performance keep the game's width,
  Quality takes 64 cells; a change on the card applies to an open view at once. A wider level 0 is a second, whole set
  beside the game-width set, which stays loaded while the world is: level textures (Arithmetic,
  TerrainClipmapMemoryPlan) 30 MiB at the game's width and 42 / 108 / 390 / 1,542 MiB more at 8 / 16 / 32 / 64 cells,
  plus patch lists sized by the width.
  Memory (GpuTerrainClipmapStore12, with its own GeometryMemoryAdmission and staging ring; outside the GUI build gate,
  so its tests run on WARP): at world load the game-width set, its quadrant map and texture-set table, its patch lists
  and the ring (4,194,304 bytes, the ring's minimum) are created with the live memory hold off and charged at their
  device-reported sizes; everything wider is admitted live, a refused growth is pending (never a failure) while the
  game-width set draws, strips are copied only from the ring's existing capacity, and a charge returns only after its
  native release succeeds. A failed creation of the game-width set is a failure, not pending work: the world keeps the
  near cell ground until it is loaded again. When memory runs short a second FullDetailMemoryPolicy, with its own demand
  revision and reset, steps the width down 64, 32, 16, 8 cells to the game's, saves nothing and shows "Memory limit:
  ground full to {N} cells" on the 3D view's status line; the game-width set draws while the wider set retires, and a
  narrower set is created only when admission passes. A step needs a complete census of the ground (a frame that drew
  the grids at the width the policy gives, with the grids' demand revision unchanged since the frame before, so not a
  frame that adopts a new camera step) and waits only for retirements that return a charge: the grids' textures, lists,
  ring and failed native releases (MemoryChargeRetirementPending: never the ring's band copies in flight) and the shared
  texture resolver's. So the width can step down while a wider set fills or the camera moves. The radius policy never
  shrinks for the ground's own held work and is never held by the grids' band copies; under sustained Shed each policy
  steps on its own dwell, so one pressure episode can halve the radius and the ground width together. A wider set the
  device refuses to create falls back to the drawn width with one log line only: the ground policy is not limited, so
  the status line says nothing. Capture gate: in frames where the grids draw, the near terrain's stats are null
  (TerrainClipmapViewPolicy .NearGateStats) and the grids' stats take their place;
  WorldRenderStats.TerrainClipmapLevelsPending (was TerrainLodPatchesPending) counts, for the capture's own camera, the
  levels of the requested width whose drawn center is not that camera's target, and also all of them before its first
  switch, every hidden level and, while a refill is in flight, every level that refill moves
  (TerrainClipmapResidency.LevelsPendingFor): so a capture waits for the live frames' refill even when its camera is
  back at the drawn centers, and does not pass while the set asked for is unfinished or hidden. While the width asked
  for is wider than the game's and its set is not yet the one the live frame draws (the settle frames below
  included), the count is at least 1 (TerrainClipmapGatePending), so a capture never takes the game-width fallback
  for a wider request.
  Limits (Arithmetic, not measured): through the ring a full level-0 fill takes at least about 5 frames at the game's
  width and about 19, 73, 289 and 1,171 at 8, 16, 32 and 64 cells (the ring's share of each frame alone; the game-width
  ground is drawn meanwhile). Reading the terrain file for those bands is a cost on the render thread, bounded by the
  block cache and, for a level refilled whole, by the frame's read budget, so a fill can take more frames than the
  ring's count; none of it is timed. A teleport or a world load draws no grid ground for at least about 23 to 26 frames
  at the game's width (23 with no row padding, about 26 with the copies' 256-byte row pitch; every level refills, and
  the near ground does not draw then either), and a hidden level 4 ends the ground at level 3's window while it refills.
  At 32 and 64 cells every one-cell step is larger than the ring, so the game-width set is drawn for at least about 5
  and 9 frames a step, and the wider set shows again only once it has drawn whole for three live frames in a row
  (TerrainClipmapViewPolicy.WiderSetSettleFrames, the ring's generations in flight; Ours): while the camera crosses
  cells faster than that, the game's width is drawn throughout rather than the wider ground blinking on for single
  frames. At 16 cells a diagonal step does the same, at 8 cells no step. While a wider set fills, the game-width set
  shares the ring with it, so a game-width step that does not fit its share is drawn at its old center for two
  frames and in the third is refilled whole, its area drawn by the next coarser grid until it switches. The sun
  shadow pass draws its whole list in every cascade, again whenever the drawn ground's content changes: up to 16,257
  patches a cascade at the game's width
  and 1,051,521 at 64 cells (Arithmetic). In frames that draw the grids the HUD's cell count is the wireframe's (the
  grids' patches are on its Ground line) and the near renderer's stats line is not shown; the frame profile's
  VisibleTerrain is the grids' patch count, and its dirty-frame count does not see their pending levels (it receives
  their stats in the near slot). Near cells made resident in earlier projection frames stay resident while the grids
  draw, until the world changes. Projection modes, the 3D export, the 2D map (which keeps the near ground's texture mix,
  so it and the 3D view differ at texture borders) and the orthographic captures of `render world-terrain` and
  `render world` keep the near cell ground. The command line draws the grids too since `6cccb3d98`:
  `render world-terrain --view perspective`, one perspective frame in the live frame's order, gated by
  StreamingQuiescence over the grids' stats and refused when the width asked for is not the width drawn
  (render-and-capture.md, Fallout 76 world captures and the fitted camera). In Fallout 76 perspective frames Page
  Up and Page Down change how far full models are drawn, not the ground.
  Not measured: frame time and memory at each width, the cost of the reads and of the shadow pass, and how long the
  memory step takes under real pressure. Open: the game's far plane, its row rounding, the walk freeze, the seams'
  agreement and filter, the game's layer blend and normal build, the look of the plain past the file, the tint, far
  water.
- **Fallout 4 and 76 material swaps** (`973031435`, then the game's own rule; BMT's code Read; Fallout 4's rule Read in
  Fallout4.exe 1.10.155 with its PDB: BGSMaterialSwap::Load, GetSwapMaterial and GetColorRemappingIndex,
  WildCard::Match, BGSModelMaterialSwap::Apply; Inferred for Fallout 76, whose program is not read; the integrator's
  first record docs/complexity/fo76-material-swap-callable-cost-20261113.json). An MSWP holds BNAM (original material) then SNAM
  (replacement) pairs, both read as paths below `materials\` (MaterialSwapRecord.NormalizeMaterialPath). A placement
  takes its REFR's XMSP (read only as a 4-byte MSWP FormID), else its base object's MODS (in Fallout 4, 76 and Starfield
  a bare MSWP FormID: RecordCollection.BaseMaterialSwapFormIds); a present XMSP always wins, a zero one included
  (WorldRenderCache, shared by the 3D world view and `render world`). Placed references take swaps, and the worn
  clothes of an actor preview take the one of their ARMA (MO2S male, MO3S female); Model Tools, Assets and `render model`
  draw a NIF's own materials. MaterialSwapTable looks a name up as the game does: the exact name first; then every pair
  whose BNAM holds a wildcard (`*` any run, `?` one character, no case). What each star matched goes to the star at the
  same place of the SNAM; a SNAM without a star is taken as it is; a name that matches but does not split at the first
  occurrence of each written piece (a?b*.bgsm on a1b2.bgsm) is left to the next pair. A later pair with the same BNAM replaces
  the earlier one. ⚠ When two wildcards match one name, the game takes the first in the order of its hash table, BMT the
  first in the record. CNAM is the palette row of that material (exact name only; the largest float means none): it wins
  over the model's own row (MODC for a base object, MO2C / MO3C for worn clothes), and a pair may carry a row alone
  (BNAM equal to SNAM). An armor's own set (object template, OBTS) may add swaps (property 13; operation 0 replaces,
  1 removes, 2 adds): they go on after the one of the ARMA, and every swap looks at the name the NIF stores, so the last
  that names a material wins (BGSModelMaterialSwap::SwapMaterials and Apply). The game picks one set at random among
  those not marked as default, else among the defaults (BGSMod::Template::Items::CreateInstanceDataForObjectAndExtra;
  Read; that outfits go through it is Inferred); BMT takes the first. Of 250 armors with sets in Fallout4.esm, 133 change
  the look and 75 of those have one answer; 36 of the people drawn wear one (ClothesPreWarDressBlue, Captain Kells).
  ⚠ Not read: swaps and models that the set's mods (OMOD) add, such as the miner's helmet, whose ARMA model is an empty
  frame with a connect point, and armature indices above 0. Counted in Fallout 4's seven master files: 3,937 records, 9,065 pairs, 127 of them with a star
  in BNAM and 950 with a row; no star in any swap that clothes use. Five ARMA hold both a skin texture set (NAM0 / NAM1) and a
  swap for one sex (SynthGen2HandsDirty, SynthGen2BodyDirty, AAArmorBoSKnightUnderarmorOfficer, NakedTorsoDirty,
  NakedHandsDirty): the swap goes first, then the skin textures (next item). A shape of either game (BS 130
  to 155) whose original material is a .bgsm or .bgem and whose swapped material resolves to nothing (missing,
  unparseable or an ambiguous selected source) keeps its ORIGINAL material whole, as the game does: path, textures,
  alpha, two-sided, specular, emission and glow (NifGeometryExtractor; Fallout76MaterialSwapFallbackTests cover .bgsm
  only, the .bgem case is the code's); a read that throws, or a cancellation, still propagates, and an original that
  also resolves to nothing stays an unresolved material. Retail (the integrator's, in SeventySix.esm): CELL 002635CE's
  REFR 00791944, base STAT 001A9777 (ECliffGrass_Str01), has no XMSP; the base's MODS 0017F1AB (LAND_ForestGrass01) maps
  TEMP_GroundTexture01*.bgsm to ForestGrass01*.BGSM, and the island STAT 001A976D uses the same MSWP. ecliffgrassstr01's
  NIF names TEMP_GroundTexture01 at geometry 10 / shader 11, whose shipped 512 px BC3 texture is purple, and the
  exact-only lookup before `973031435` missed the pair (MSWP 002568AD, the MODS of STAT 001A9785 that the first
  identification named, holds the same pair and is the parser tests' source). In the integrator's one-cell
  `render world` capture of Appalachia (-16, -64) at `973031435` the output lists ForestGrass01.bgsm and its diffuse,
  normal and specular DDS read from the original install, and no TEMP_GroundTexture01 read: BMT's selection, not the
  game's activation; not the game's look, not checked in the GUI or in exports. Skyrim and the
  earlier games have no MSWP.
- **Fallout 4 clothes on people** (2026-12-15; Read in Fallout4.exe 1.10.155 with its PDB; every fixed person of
  Fallout4.esm Counted against it; pictures of nineteen people looked at by the integrator). The body is dressed on 32
  slots (BipedAnim::InitNaked, then each worn ARMO: TESObjectARMO::AddToBiped, TESObjectARMA::AddToBiped,
  BipedAnim::SetBipedPart; BMT: Fallout4BodySlots). The outfit is put on in its order, and a piece takes off every
  earlier one whose ARMO shares a slot with its own (Actor::AddWornItem), so the later one wins; the stored order of
  an outfit is Inferred to be the order the game equips. An ARMA fits a race it names, or the race's armor race (RACE
  RNAM, followed on: ghouls wear human clothes); one that does not fit is left off without a message
  (TESObjectARMA::UseModel). A woman wears the male model, with the male texture set and swap, where MOD3 is empty. A
  piece is drawn from the lowest slot that its ARMA and ARMO both have. Where two ARMAs share only a mesh slot, the
  higher DNAM priority keeps it and an equal one leaves the earlier piece on. A slot keeps the last skin texture set it
  was given (NAM0 / NAM1) when its piece is taken off (BipedAnim::RemovePart), so clothes without a set of their own
  show the skin of their wearer: ghoul, child, old or dirty. After the swap the set replaces the textures of the
  surfaces whose material has the skin tint bit, and nothing else of them (DoAdjustSkinComplexion); a set that names a
  material file takes the first eight textures of that file only (BGSTextureSet::GetTexturesFromMaterial). An armor is
  worn with its armatures (MODL after INDX) of index 0 and of its own index (FNAM bytes 2-3), of those that fit the race;
  where none of its own index fits, also with those of the highest index below it (TESObjectARMO::AddToBiped; the
  index is the armor's own where no object modification gives another, InitWornFunctor; 2026-12-17). ⚠ Not done:
  object modifications are not applied, and the game's one exception
  to the equal-priority rule (the earlier ARMA has a skin swap list, NAM2 / NAM3) is left out: only three arms of the
  synth armor have such a list.
- **Fallout 76 clothes on people** (2026-12-15; Counted in SeventySix.esm and its meshes; the program is mostly not
  read, so the rules are Inferred). A woman wears the male model, with the male texture set and swap, where MOD3 is
  empty (2026-12-17, Read in Fallout76.exe: the armature's model for a sex at 0x1407F4D80, the same code as
  TESObjectARMA::GetBipedTESModel of Fallout4.exe with its models 0x58 bytes apart; TESObjectARMO::AddToBiped and
  TESObjectARMA::UseModel lie in code the program decrypts when it runs and are not read). The armatures an armor is
  worn with are chosen as in Fallout 4 (2026-12-17, Inferred from Fallout 4's program and the shared record layout): of
  those that fit the race, directly or through its armor race (RNAM), the ones of index 0 and of the armor's own
  index; an armature for another race is passed over, so a person whose goggles also have an armature for dogs
  (AA_Dog_Goggles) is dressed (before, 453 of 6,810 people were refused for such an armature alone). The dressing of Fallout 4 does not carry over as
  it is: an outfit's ARMO has only slot 57
  (BOD2 0x08000000) and lists the naked hands as a piece of its own, which share no slot with it. BMT therefore keeps
  its older choice of pieces (a piece hides the body part whose ARMA slots it covers; overlapping clothes refused). The
  skin does carry over: 65 of 3,110 ARMA have a skin texture set, and the ghouls, the children and the Lost each wear
  human clothes over a naked body with a set of its own, so a piece without a set takes that of the body part on the
  lowest slot that both have. A set replaces the textures of skin surfaces only: every body and hand mesh of the 65
  has the skin tint byte, and the gloves among them that show no skin have none (before, they were drawn as bare
  hands).
- **Fallout 4 and 76 creatures and caps** (2026-12-17; Read in Fallout4.exe 1.10.155 with its PDB; Counted in the
  meshes of both games; pictures of a dog and a deathclaw looked at by the integrator). A person has a baked FaceGen
  head only where the race's DATA flags have bit 0x2 (TESRace::GetFaceGenHead; QueuedCharacter::QueueModels queues
  the head only then), so a dog, a deathclaw or a mirelurk is all skin and clothes (before, BMT asked every person for
  a facegeom file and drew no creature). Every skinned shape of a worn piece, the skin included, loses the
  sub-segments whose user index is 100 to 102 (BipedAnim::AttachSkinnedObject calls BipedAnim::HideShowSkinParts):
  the head cap, the body cap and the cripple caps that only dismemberment shows. They are common: Fallout 4's
  deathclaw, mirelurks, mirelurk king and queen, molerat broodmother and raider dog have them, and so do the human
  neck gore models. Fallout 76's models mark their caps with the same numbers (its deathclaw: BodyMeatCap 101,
  DeathclawCrippleCaps 102); its program's code for this is encrypted, so there the rule is Inferred. The .ssf file
  beside a model (BSGeometrySegmentSharedData::LoadSSF) is used by the game only when a limb is cut; BMT does not read
  it. ⚠ Not done: a creature stands in its skeleton's pose. Its idle is chosen by its own behavior graph (the
  deathclaw's is DeathclawRootBehavior.hkx, beside DeathClaw_Idle.hkx), which BMT does not read for Fallout 4 and 76.
- **Fallout 4 and 76 outfits from leveled lists** (2026-12-17; Read in Fallout4.exe 1.10.155 with its PDB; Counted
  over every person of Fallout4.esm and SeventySix.esm). An outfit (OTFT INAM) may name a leveled item list beside
  its armors. When the game dresses a person it rolls each such list once, for one item, at the person's level
  (Actor::InitDefaultWornImpl hands TESActorBaseData::GetLevel to TESObjectREFR::AddOutfitFunctor, which calls
  TESLeveledList::CalculateCurrentFormList and then TESObjectREFR::AddObjectsAsLeveledItem). The level is ACBS bytes
  6-7, or under ACBS flag 0x80 the player's level times those bytes in thousandths, held at the lowest value (bytes
  8-9) and the highest (bytes 10-11) where those are not zero (TESActorBaseData::GetLevel). A person whose stats come
  from a template (template flag 0x2) takes all four from it (TESNPC::CopyFromTemplateForms). BMT rolls with the rules
  it uses for Skyrim's lists, starting from the person's FormID so that a picture stays the same, with the player at
  level 1 unless a level is given (BMT: LeveledPicks). Fallout 76's program is encrypted there and its records have the
  same fields, so for Fallout 76 the rule is Inferred. People drawn without a refusal: Fallout 4 1,046 → 1,846 of
  3,015, Fallout 76 2,650 → 3,509 of 6,810. ⚠ Not done: a chance of nothing that a global sets (LVLG) is not read, and
  918 Fallout 76 people stay refused for one of 84 lists in which an entry has a chance of its own to be left out
  (LVOV) or takes one from a global (LVOC); how the game rolls those lies in its encrypted code.
- **Fallout 4 and 76 leveled templates** (2026-12-17; Read in Fallout4.exe 1.10.155 with its PDB; Counted over every
  person of Fallout4.esm and SeventySix.esm; pictures of nine people looked at by the integrator). A person's template
  (TPLT, or a group's own in TPTA) may be a leveled list of people (LVLN). The game chooses one person from it for each
  placed person and keeps that choice for every group it takes from the list (TESActorBaseData::CalcTemplateForRef
  keeps one choice per list), at the level of the place: its encounter zone's, else the world's level for the cell,
  else the player's, and at least 1 (TESLeveledList::CalculateCurrentFormListForRef, TESObjectREFR::GetCalcLevel).
  BMT chooses with LeveledPicks at the player's level (1 unless a level is given), the same person for the face, the
  level and the outfit; before, it refused every such person. People drawn without a refusal: Fallout 4 1,846 → 2,751
  of 3,015, Fallout 76 3,509 → 4,591 of 6,810. A worn piece with no shapes of its own, such as a power armor helmet
  (ArmorPAHead.nif) that a raider's list can give, is refused rather than drawn without its look. Fallout 76's program
  is encrypted there, so for Fallout 76 the rule is Inferred. ⚠ Not done: 218 Fallout 76 people stay refused only for
  a template list that BMT does not read, of 33 such lists, whose entries take their level from a global (LVOG) or a
  curve table (LVLT), or that names nobody usable.
- **Fallout 4 and 76 rigs** (2026-12-17; Read in Fallout4.exe 1.10.155 with its PDB and in the Havok files of both
  games; Counted over the archives of both games). A person's standing idle is bound to the rig the game loads. The
  race's behavior project (RACE NAM3, the MODL after MNAM or FNAM) is chosen by the animation sex
  (BGSAnimationSystemUtils::GetProjectForActor, Actor::GetAnimationSex): the person's sex, flipped by ACBS flag
  0x80000, and always the man's where RACE DATA offset 88 has flag 0x200 (TESRace::QIsUngendered, set for the robots).
  The project names one character file (hkbProjectStringData characterFilenames), and that file names the rig
  (hkbCharacterStringData rigName), each written relative to the project's folder; the files write ".HKT" where the
  archives hold ".hkx". Before, BMT took the skeleton.hkx beside the race's skeleton. That is the same file for every
  Fallout 4 skeleton, but eight Fallout 76 skeletons have none beside them; the Scorched's character names the human
  rig (..\Character\CharacterAssets\skeleton.HKT), so the Scorched now stand in their idle instead of the skeleton's
  pose. The tables: Fallout 4's 2014.1 project table is 128 bytes (four lists, then six paths), Fallout 76's 2015.1 one
  112 (no animation list); the character table is 224 bytes in both, its rig name at 168. They were read from the
  2015.1 type bodies, which name each member and its offset, and from the 2014.1 fixups of RaiderProject.hkx and
  RaiderCharacter.hkx. Fallout 76's program is encrypted there, so for Fallout 76 the choice of project is Inferred.
- **Fallout 4 and 76 cloth on a standing person** (2026-12-17; Read in the Havok files of both games, Counted over
  their archives; the game's choice of state is Inferred). A model's BSClothExtraData holds a u32 length and a Havok
  file: a 2014.1 64-bit packfile in Fallout 4, a 2015.1 tag file in Fallout 76, each with one skeleton and one or more
  hclClothData. Every cloth has a "Simulate" and an "Animate" state; Animate is the one that does not simulate: it
  skins the cloth's mesh to the body (object-space or, in Fallout 76 only, bone-space SkinPN), copies or gathers it
  into the simulated cloth's buffer, and sets each cloth bone from one triangle of it (SimpleMeshBoneDeform: the frame
  is the first two corners less the centroid, their cross product and the centroid; bone = local × frame). Of 145
  Fallout 4 cloths 143 have such a state (the two Far Harbor TrapperHunter outfits have only "Default"); of 533
  Fallout 76 cloths 521 do (12 simulate inside Animate: the July 4th flag dress, vintage coat, scout girl and
  Valentine's Day dress). Valorous Alistair's outfit sets its bones before it copies their buffer, so the state runs
  twice. Run on each file's skeleton at its reference pose, the bones land on their reference transforms: Mrs. Claus's
  apron within 0.002 units and skirt within 0.08, Nick Valentine's duster within 0.001, the lab coat 0.004, long hair
  0.0002; Valentine's belt sits 0.9 off because its stored pose sits a uniform 1.01 off its skinned mesh. Before, BMT
  moved each cloth bone rigidly with the body bone it shares the most weight with (FalloutLooseBones), so a crouching
  Scorched's knee came through Mrs. Claus's skirt. BMT: HavokClothReader (the 2014.1 layouts were read from the fixups
  of Fallout 4's packfiles: operator members start at 32, not 64; four object-space block kinds, not eight; simulated
  triangles at 88, not 352), HavokClothPose, FalloutClothBones; a cloth it cannot run keeps the carry, with a note.
  Tests: HavokClothPoseTests (default suite), HavokClothRetailTests, FalloutClothBonesRetailTests.
- **Fallout 76 surface light** (2026-12-15; Read in the shipped shaders012.fxp, the census Counted over the 26,284 .bgsm
  of the archives). A surface is lit by two textures, not by the numbers of its .bgsm. `_r` (file string 6, texture slot
  8; inline slot 9) is the reflectance F0, decoded by its stored format: BC1 sRGB in 8,778 files, BC4 in 16,665, where the
  one channel stands for gray; the 47 hair programs read none and take 0.01. `_l` (string 7, slot 9; inline slot 10) holds the smoothness in red and the occlusion in
  green. 25,699 materials name both, 384 neither, 8 one of them, 193 were not readable by the count's own walker.
  Surface (DFPrePass 0416): color x (1 - F0); g = lerp(0.25, 0.99, red), r = 1 - g, a = r^2, k = a / 2. Sun
  (DFLight 0002) and lamps (DFLight 0018, DFTLLighting 0000): E = light x NL x shadow; color x E; highlight E F D V / 4 with F = F0 + (1 - F0)
  2^(-12.537889 VH), D = a^2 / (pi (NH^2 (a^2 - 1) + 1)^2), V = 1 / ((NL (1 - k) + k)(NV (1 - k) + k)). (DFLight 0003 is a
  variant with a color of 0.5 and F0 = 0.) Composite (DFComposite 0032, 0020, 0029): min(occlusion, SSAO) x (color x
  surroundings x 1.2 + the lit color x 0.85) + highlight + reflection, the reflection eight samples of the probe cubes, each
  F VH NR V / NH times sat(1 + 1.3 N.R)^2, times sat((NV + o)^2 + o - 1); reflection, its occlusion, highlight and the rest
  each go through an exponent of cb12[56], not read and taken as 1.
  BMT: RenderableSubmesh.LightingMapTexturePath beside SpecularMapTexturePath, Specular.w -2, fo76_lighting.hlsli. ⚠
  Approximations: BMT has no probe cubes, so the ambient light toward the reflected direction stands for them (a chrome
  surface shows no picture of its surroundings); the eight samples are a fitted pair of weights (root mean square 0.014);
  BMT's diffuse light is still summed as encoded values, the shine is added in linear light; no SSAO, no screen
  reflections, no wetness. Not done: the blue channel of `_l`, which only some surface programs read, the light through
  thin surfaces, and the bit that chooses between the 95 programs with a colored F0 and those that take its red for all
  three channels (BMT keeps the colors of the file). Hair's second highlight along the strands (0.04 F0, fHairPrimSpec*)
  stays under a thousandth of the light and is left out.
  Materials without both textures keep the older light from the numbers of the file.
  Measured with tools/validation/shader_compare on 16,384 made-up pixels, the game's programs against fo76_lighting.hlsli:
  sun and hair diffuse light and the final color equal; highlights 0.00001 apart on average, 0.011 at most; the reflection
  of even surroundings 0.005 apart on average and up to 0.2 at grazing angles, the fit's share.
- **Fallout 4 standard head parts** (2026-12-15; Read in the files, Measured on five stored heads). A RACE holds one
  list of standard head parts per sex: NAM0, then MNAM or FNAM, then pairs of INDX and HEAD. A person whose record
  names no hair (Nat, most children, Sylvia Cooper) has the standard hair of the race in the stored head, as a shape
  with that HDPT's EditorID. It takes the person's hair color like any own part: HCLF of the NPC_, or the race's (two
  FormIDs, men then women) where the record names none (TESNPC::GetHairColor, 1.10.155, Read; no NPC_ of Fallout4.esm
  stores the separate beard color, BCLF, that the game also knows). BMT keeps these parts apart
  (NpcHeadPartSource.IsRaceDefaultOnly), because a head holds them only where the record names none of that kind.
- **Fallout 76 hair color** (2026-12-15; Measured on all 2,068 stored heads of people in SeventySix.esm). Each surface
  that names a palette row has the row of the person's HCLF (CLFM CNAM, a remapping index), the beard too; where the
  record names none it has the race's for that sex, as in Fallout 4. The one other value is the Fisherman, whose race
  names a color for women only. So a preview draws the head as stored. ⚠ 62 men name a beard color (BCLF) other than
  their hair color; the stored beard does not have it, so a preview refuses them.
- **Fallout 4 scenes as data** (2026-11-17, `74d14a717`; "rule n" is a checked Fallout 4 rule of
  DIALOGUE-SYSTEM-RE/L4-F4, scout-verify section 4, rules 1 to 18, and round2-verify section 6, rules 19 to 42; the
  layout is xEdit's wbDefinitionsFO4; counts measured on the installed Fallout4.esm, 330,776,576 bytes, SHA-256
  a3fa1e66...ee1d9, by TestOutput/matrix-plan-20261116/F4-SCENE-READ/scripts/f4_scene_read.py, out/scene-read.txt, equal
  to the design's f4_measure.py and f4_rev2.py and the review's rv_e40.py where they count the same thing). A Fallout 4
  conversation is a scene (rules 1 to 7). For Fallout 4 ALONE (`BethesdaGame.Fallout4`, never a family)
  SchemaDrivenRecordParser reads every SCEN into `RecordCollection.Scenes` (`SceneRecord`: FNAM, PNAM quest, phases,
  actions) through `Fallout4SceneReader`, and each action's alias name from its quest (QUST ALST, ALLS or ALCS, then
  ALID). Fallout 76 runs the same INFO extractor and the same scene reader, but its program is not read; what it shares
  is under "Fallout 76 dialogue" and "Fallout 76 scenes as data" below (Fallout4SceneGateTests: the same bytes under
  both games). The layout read: the
  scene FNAM; the phases, each between an HNAM pair (NAM0, the start conditions, NEXT, the completion conditions, NEXT,
  WNAM, FNAM); the actor list; the actions, each between an ANAM pair (the opening ANAM holds the type, the closing
  ANAM ends the action); PNAM. Inside an action each field is its first occurrence: a Timer's second SNAM is its
  seconds, not its
  start phase. The slot 4CCs give the slot (rule 8): PTOP NTOP NETO QTOP and NPOT NNGT NNUT NQUT are slots 0 to 3,
  positive, negative, neutral, question. An NPC Response action stores its own topics in PTOP to QTOP (all 437 do; none
  stores the NPOT group). ⚠ The phase FNAM is TWO bytes (u16) in the master: a four-byte-only read finds no walk-away
  phase (216). ⚠ The closing ANAM ends an action: taking every ANAM as a new action doubles the actions. ⚠ Start
  conditions come before a phase's first NEXT, completion conditions after it (rules 5 and 6 test them apart). ⚠ The
  order of actions that start in one phase is NOT read (rule 7 starts them together; BMT keeps the stored order). ⚠ A
  player dialogue scene is scene FNAM bit 5 (0x20): 18 scenes with a Player Dialogue action lack it, and the 245 with it
  hold none. The INFO, for Fallout 4 alone, also keeps (`DialogueRecord.Fallout4`, `Fallout4InfoData`): the whole ENAM
  word and its reset word (as stored: xEdit reads hours = value / 2730; the unit is not read in Fallout4.exe, and rules
  21 and 26 name only the reset word), the record's form flags (0x40 an INFO group, 0x20 deleted), GNAM, TSCE, INTV
  (absent stays null; the game reads absent as phase 0) and INCC; RNAM goes into `PromptText` (the option's button text,
  rule 31) and DNAM into `SharedInfoFormId`. The DIAL keeps its SNAM subtype (`Subtype4CC`, rule 12) and its DATA flag
  byte (`TopicFlags`; bit 0 the topic's Do All Before Repeating). `InfoFlags` keeps the earlier three-bit remap (0x02,
  0x04, 0x20), so every surface that reads the model's flags is unchanged. The ENAM bits by Fallout4.exe's names
  (scout-verify item 6), in `Fallout4InfoFlags`: 0x01 Start Scene On End, 0x02 Random, 0x04 Say Once, 0x08 Require
  Player Activation, 0x10 Info Refusal, 0x20 Random End, 0x40 End Running Scene (QEndRunningScene), 0x80 Force Greet For
  Scene, 0x100 Group Tracks Data, 0x200 Group Force Random, 0x400 Can Move While Greeting, 0x800 read INVERTED (on a
  group, clear means Do All Before Repeating), 0x2000 Owns Custom Output Model, 0x4000 heard (a stored bit is cleared at
  load, rule 27), 0x8000 said once before repeat. Counts (November 17, 2026): 3,568 SCEN; 1,419 with a Player Dialogue
  action; 2,422 Player Dialogue actions; actions by type Dialogue 10,288, Package 2,391, Timer 854, Player Dialogue
  2,422, Start Scene 687, NPC Response 437, Radio 1,748; 15,974 phases, 216 walk-away, 1,452 with start conditions, 843
  with completion conditions; 554 phases where two or more speaking actions (Dialogue, Player Dialogue, NPC Response)
  start (block sizes: 1 in 11,634 phases, 2 in 412, 3 in 56, 4 in 23, 5 in 7, 6 in 13, 7 in 32, 8 in 8, 9 in 2, 10 in
  1); 78,087 INFOs, 4,150 groups, 21,155 members, 3,841 Do All Before Repeating groups, 2,609 force random, 3,680 groups
  with 0x100; INFOs with 0x40 2,512, 0x80 347, 0x400 507, 0x01 2,183; DNAM 6,958, 6,113 of them without NAM1 text; RNAM
  12,513; TSCE 6,788; INTV 1,916; INCC 632; 31,958 DIAL with SNAM SCEN; 170 DIAL with the topic Do All Before Repeating
  bit. Not read, and stated wherever it shows: what a line with 0x40 does when it is spoken (QEndRunningScene
  0x14042D080 and its callers are the reading that would close it); the order of actions that start in one phase;
  whether a phase's or an INFO's conditions hold (TESCondition::IsTrue not read for Fallout 4); the Optional actor flag
  where rule 13's exception could hold; that Fallout 4 speaks a DNAM line's borrowed words (Skyrim's rule); the use of
  0x80 and 0x400. Not read either: a templated scene (TNAM, 469 in the master) may have rule 13's bits 5 and 6 read from
  its template (TESTopicInfo::StartScene reads scene +0xB0 when that is set, else +0xB8; whether +0xB0 is TNAM is not
  read; 35 scenes differ from their template on bit 5, 2 on bit 6): the model holds the scene's own FNAM only. Rule 13
  is marked "Both (detail One)"; that an interrupted scene ends is rule 14. In a load order the rebaser moves every
  FormID of the scene model (EsmFormIdPropertyRegistry: FormId, QuestFormId, TopicFormId, and since `74d14a717`
  PlayerTopicFormIds, NpcTopicFormIds, StartSceneFormIds, GroupFormId, StartSceneFormId). `Scenes` is not a record list
  of RecordCollectionRecordLists, so the load order's winner filter and its deleted-record filter do not touch it:
  MergeWith lets a later plugin's scene replace an earlier one by FormID, but a scene that a later plugin deletes, or
  one the winner rule would drop, stays in the list. That is for a later Fallout 4 package (F4-2) to settle before the
  window shows scenes; `dialogue scene` reads one plugin. `dialogue scene <plugin> <scene>` (FormID in hex, or editor
  ID) prints one scene as plain lines: the header (FormID, editor ID, quest, FNAM), each phase ("Phase n" and, two
  spaces after it, the phase's name; a walk-away phase "If the player walks away (phase n)", "only if" and "ends when"
  with the stored conditions), under it the actions that START in it in stored order, with "At the same time; order not
  read." once when two or more speaking actions start there. A Player Dialogue action prints its four slots: the slot
  word and the button text (rule 31: the prompt, else the group's prompt, else the slot word; both versions when a sex
  pair's prompts differ), the speech challenge level (INCC), every player INFO ("You:", "You [M]:", "You [F]:", other
  conditions as "if ..."), every NPC INFO, and where each answer leads: "(no answer), then phase n" (rule 32 ends the
  action only), "asks again (TSCE ... INTV n)" for this scene at the action's own phase, "goes to phase n" for another
  phase, "ends this scene and starts ..." or "starts ...; this scene gets the speaker's Dialogue Pause or End" by scene
  FNAM bit 5 of both scenes (rule 13), "; not if the speaker is Optional in this scene (not read)" where rule 13's
  exception could hold, the 0x40 line "Ends the running scene (the line's flag; what the game does then is not read)" in
  place of "then phase n", else "then phase n" (the next phase that is not walk-away). [M] and [F] come from a GetIsSex
  condition on the player as stored (subject in a player slot, target elsewhere, or PlayerRef 00000014); the command
  decides no condition. A condition parameter prints in decimal when the condition table classifies it as a number
  (ConditionFunctionTable.TryClassifyParam with the type byte, Run On and parameter #1, as the app's other condition
  texts), else its eight hex digits: "GetStageDone(00003648, 35) == 1". Rule 13's category is the subtype table's (rule
  12): only subtype SCEN is category 2, never the DIAL DATA byte (628 SCEN topics store 0 there). A line's flag words
  follow it: Start Scene On End, Random, Say Once, Require Player Activation, Info Refusal, Random End, Force Greet For
  Scene, Can Move While Greeting. Another game is refused with one line naming it as the app does ("this file is Fallout
  76."), a file with no game "this file is not a Fallout 4 plugin.", a memory dump before it is loaded ("a memory dump
  holds no scenes here"). Measured with the command's model (f4_scene_read.py, out/table-000A183C.txt):
  001_CodsworthPostWarIntro prints 116 lines; its NQUT answer 000A182F (TSCE 0001E650, both scenes FNAM 0x1024) reads
  "ends this scene and starts 0001E650 005_CodsworthPostWarSpeechChallenge"; 0000583D phase 1's negative answer 0001DACA
  (ENAM 0x0040, no TSCE) reads the 0x40 line. What the Fallout 4 topic view shows of DNAM and RNAM:
  records-actors-dialogue.md ("Fallout 4's shared lines and button texts"). Tests: Fallout4SceneReaderTests,
  Fallout4InfoReadTests, Fallout4SceneGateTests, Fallout4SceneWindowChangeTests, DialogueSceneCommandTests,
  Fallout4PromptReachTests and Fallout4SceneRebaseTests (default suite); the opt-in Fallout4SceneRetailTests. Nobody has
  read the command's output against the master by eye. In the app window on November 20, 2026 a UI Automation look saw a
  Fallout 4 row's shared note and its "Lines stored in" Details row; the button texts were not looked at.
- **Fallout 76 dialogue** (2026-12-15; Measured on the installed SeventySix.esm, 944,844,151 bytes, by a reader of its
  own, TestOutput/matrix-plan-20261116/FO76-MASTER-TEST/oracle; no program was read). 40,860 DIAL and 66,386 INFO with
  Fallout 4's subrecords. RNAM is the player's prompt (11,226, every one with text), DNAM a shared INFO (5,335), TRDA
  20 bytes with the response number at 4 and the sound at 5. ⛔ ANAM names a VTYP 11,626 times and an NPC_ 6,720 times:
  only Fallout 76 does this (Skyrim's 223 and Fallout 4's 2,555 are all people). BMT keeps such a voice type as
  `SpeakerFormId` too (`SpeakerIsVoiceType`), so the lists by speaker keep the line: of the 589 voice types named, 199
  belong to one NPC_ or TACT and 280 to none. ⚠ ENAM is 8 bytes from form version 153 on (a u32 of flags), 4 before
  (86 INFOs); the bits of Random, Say Once and Random End are Fallout 4's, but from bit 8 on xEdit gives them other
  names, so `DialogueRecord.Fallout4` stays null. ⚠ DIAL DATA's category list is the game's own: 4 is Detection and 5
  Miscellaneous where Fallout 4 has Favor and Detection (DialogTopicCategories; categories 0 to 7 hold 819, 11,
  36,895, 878, 439, 1,737, 0 and 81 topics). ⛔ In Skyrim, Fallout 4 and Fallout 76 alike a GetIsID, GetInFaction,
  GetIsRace or GetIsVoiceType names the speaker only when it runs on the subject: reading the others gave 719 Fallout
  4, 149 Skyrim and 49 Fallout 76 INFOs somebody else as their speaker. Tests: Fallout76DialogueSpeakerTests,
  DialogTopicCategoriesTests (default suite); the opt-in Fallout76MasterRetailTests compares every record's type,
  EditorID and name and every topic, INFO and line.
- **Fallout 76 scenes as data** (2026-12-15; the layout is xEdit's wbDefinitionsFO76, the counts from the same outside
  reader, scen.py, leads.py and scene76.py beside it; no program was read). SeventySix.esm holds 4,812 SCEN with 15,947
  phases and 18,254 actions, in Fallout 4's layout: HNAM pairs, ANAM pairs, the phase FNAM in two bytes, PNAM the quest
  (phases and actions also store SPPI, SPPT, SDCT and ALSO, not read). Actions: Dialogue 11,056, Package 2,047, Timer
  492, Player Dialogue 3,453, Start Scene 311, Radio 895, no NPC Response. ⛔ A Player Dialogue action has NO four slots
  (PTOP to NQUT are nowhere in the master): it stores 0 to 17 choices as ESCE and ESCS pairs (12,541, always in that
  order; `SceneAction.Fallout76Choices`). ESCS is the choice: its topic's INFO holds the player's words (RNAM), the
  NPC's line and the scene that starts, so there is no INFO of the player's own line. ESCE is the exit topic, with no
  INFO in 12,385 of them. An INFO's link is TSCE (13,168) with the PHASE'S NAME in NAM0: 11,486 name a phase of that
  scene, 143 name none of it; INTV is stored with 5,659 of them and always is that phase's index (5 links have INTV and
  no name).
  `DialogueRecord.Fallout76` keeps ENAM's flags (u32), the form flags, GNAM, TSCE, NAM0 and INTV as stored; nothing
  simulates them, and what flag 0x40 does is not read. `dialogue scene` prints a scene's choices with their words and
  links; no view of the app shows scenes. Tests: Fallout76SceneTests (default suite), Fallout76MasterRetailTests.
- **Fallout 4 texture detail by distance** (2026-12-15; Read in Fallout4.exe 1.10.163 with its PDB, not verified
  independently). TextureUpdateStage gives every shape a level, the number of {800, 1500} its distance exceeds, where the
  distance is |shape center - viewer| less the shape's radius (GetDesiredDegradeLevel 0x140D6A5A0). Level L leaves out
  the texture's L largest mips (CreateDeferredTextureCopyRequested 0x141D4AA90). Only a texture with a side of 512 or
  more and more than one mip takes part (CanTextureDegrade 0x141D36390). A round runs every 1.5 s (fUpdateTextureTime);
  of several users the nearest decides (0x140D6B390); at a viewer speed of 600 or more nothing regains detail
  (fTextureUpgradeDisabledMinSpeed). ⛔ Not 600 and 1200 on the way back: iTextureUpgradeDistance0/1 are registered and
  copied (0x145AC65B0), but nothing reads the copies, so both directions use 800 and 1500. The distances are the exe's
  defaults; the game's inis do not set them. BMT: Fallout4TextureDegradePolicy (the rule), ReferenceTextureLevels12 (the
  rounds) and GpuTextureCache12.RequestLevel (the swap: the file is read again in the background and the old texture
  draws until then). The live 3D view alone follows it; the map overlay, 3D export and CLI captures ask for level 0 and
  wait for it. ⚠ BMT's own limits: cube maps, texture arrays and a block-compressed texture whose next level is not a
  multiple of four texels keep their size. ⚠ Not carried over: the player flag at +0xE00 that forces level 2, and the
  forced update that sends *_n.dds and *_s.dds straight to the last level. Other games are Open: the rule was read in
  Fallout 4 only. Measured in Boston on 2026-12-15 (hour 7, 2 cells): streamed textures 4.39 to 0.64 GB, graphics memory
  peak 6,301 to 2,736 MB, process peak 11.7 to 7.9 GB; against the picture with every texture at full size 0.02% of the
  pixels differ by more than 8 of 255. Tests: Fallout4TextureDegradePolicyTests, StreamingQuiescenceTests (default
  suite); the opt-in GpuTextureCacheLevelIntegrationTests.
