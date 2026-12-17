# Settled: original Skyrim speech and actors

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
These topics are settled: do not re-derive what they record. New settled topics for this area go
here, and CLAUDE.md gets only their name.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## From DO NOT RE-INVESTIGATE

- **Original Skyrim speech** (2026-10-24; the symbol TESV.exe + TESV.map, SHA-256 311e7173.../fed7f0b9...;
  docs/formats/lip-fo3-fnv.md): a voice line is a .fuz with an embedded LIP (flags 0x0D; layout under `lip inspect`,
  pairing under `dialogue audio-catalog`). Clock READ: GetStartingDelay 0x004BC120 q = float32(max(-s, 0) / 30),
  rounded once (s = -3 gives 0x3DCCCCCD where the FO3/FNV clock's float32 1/30 product gives 0x3DCCCCCE);
  SpeakSoundFunction 0x007BA5B4 starts the audio trunc(float32((float64(q) + float64(d)) x 1000)) ms after the queue, d
  the source-resolved fSpeechDelay GMST (never a default); a neutral min(q, 0.2) transition, one float32 1/30 s keyframe
  a row and a 0.2 s neutral tail; UpdateKeyframes 0x0063BBC0 consumes a head only when elapsed > duration. BMT:
  LipSpeechSchedule.CreateOriginalSkyrim for every Skyrim records game (ActorSpeechPlayback), pinned by
  LoadOrderSpeechSettingsTests (39 ms where the FO3/FNV clock gives 38). The dialogue audio pane plays the FUZ's own RIFF
  (XWMA) undecoded; lip sync then needs the FUZ's plugin, INFO, response number and voice type to match the selected
  response and the speaker's VTCK (ValidateOriginalSkyrimVoice), one Face HDPT with one authored role-1 expression TRI,
  and each declared expression HDPT found as the baked FaceGen NIF child named by its literal ASCII EDID (TESV
  PrepareHeadPart; a RACE default without that child stays inactive); morphs are deltas over that baked face.
  Head tracks 30-32 (modifiers 14-16, HeadPitch, HeadRoll and HeadYaw; `b8438b816`; Read in the shipped 1.9.32 runtime
  dump, TestOutput/skyrim-le-runtime-dump-20261026/verify V1 and V5): the lip loader 0x00484410, the counterpart of the
  map's LipSynchAnim::Scatter (name Inferred), doubles them before interpolation (the three `fDialogueHead*Exaggeration`
  Audio defaults, 2.0 each; an INI override is not inferred), and their only by-name consumer, the .tri morph binding
  0x005A7870, binds them by name like every modifier; none of the 569 shipped .tri files names them, so in vanilla they
  move nothing, and never a bone (the variable-index reader survey is not exhaustive). BMT: profile
  skyrim-le-1.9.32-head-defaults-2.0; a head track that no part's TRI names (every part Missing) is a no-op, and one a
  modded TRI names plays on its carriers like a facial morph. ⚠ Refused before playback, the voice still playing: any
  nonzero track whose carriers are incomplete (none, as for an unmapped facial track; a part with an ambiguous or
  statistical match; a carrier with no attached destination)
  (ActorSpeechScenePreparation.ValidateOriginalSkyrimTimeline).
- **Original Skyrim actors** (2026-10-24/25; the same TESV.exe + map, so equivalence to the SteamStub-encrypted retail
  exe and to SkyrimSE.exe is not established; docs/formats/skyrim-tesv-shader-semantics-20261012.md sections 8 to 10;
  pinned Lydia 000A2C8E, Addvar 00013255). ⚠ The skeleton and EVERY head, body, armor and weapon NIF must be
  20.2.0.7/12 little-endian with ONE BS version, the skeleton's: 83 (the original release) or, since `e622d4cfb`, 100
  (Special Edition); a part or companion of the other version is REFUSED (SkyrimActorSource.Require). A Special
  Edition actor is also REFUSED when an armature's alternate textures name a texture set, when ammunition would be
  attached, or when its sheathed weapon is not a rigid one-hand sword or dagger (NpcExportSceneBuilder,
  NpcCompositionExportAdapter, OriginalSkyrimWeaponAttachment). ⚠ Its weight blend is NOT the original release's
  below (`3b8321270`; SkyrimSeBodyMorph; read from SkyrimSE.exe, shader semantics doc section 11): w = float32(weight
  x 0.01f), t = float32(1 - w), p = float32(float32(p t) + float32(q float32(1 - t))), children paired by ORDINAL,
  each partition map walked in stored order READING both files' buffers and writing a copy, so a vertex two maps
  share takes its LAST pair's blend and is never blended again; admitted only for paired static BSTriShape parts
  with equal, nonzero partition counts and equal vertex layouts (dynamic geometry or another layout is REFUSED).
  Otherwise a Special Edition actor goes through the same composition code; nothing below is established for
  SkyrimSE.exe. Looked at, each as a still thumbnail from the command line and neither compared with the game:
  Lydia, and Addvar (five weight-blended models, his outfit, baked head and sheathed dagger, prepared in
  SkyrimSeActorSourceRetailTests; his portrait crop shows head and shoulders only). READ: the head IS the baked
  FaceGen NIF
  `meshes\actors\character\facegendata\facegeom\<plugin>\<FormID>.nif` (no EGM/EGT, no HDPT base mesh re-emitted; it
  keeps its own slot 6 tint and slot 3 detail, d^2 + 2 d tint (1 - d), times (detail + (1/255, 0, 1/255)) x 3.984375
  after TESV's p800c07, and never takes QNAM); skin = NPC WNAM, else RACE WNAM; skeleton = the RACE ANAM for the sex; an
  empty female ARMA model falls back to the male one only (GetBipedTESModel 0x004E4DC0), with that sex's material;
  HideShowSkinParts 0x0049EB30 maps 130-161 and 230-261 to 30-61, and clothing hides the occupied model's BSDismember
  partitions, never a whole ARMA mask; a shield parents to the literal Shield node through its Prn, local TRS kept (flag
  0x200 refused); body tint = QNAM x 255 truncated, read back x float32 1/255; a biped TXST reaches only
  Facegen/FacegenRGBTint shapes, shader slots -> TX [00,01,03,04,05,02,06,07]. A skin material requires its diffuse and
  normal maps, slot 2 (soft lighting) only for a baked FaceGen head or SLSF2 bit 25 and slot 7 (specular) only for
  model-space normals (in tangent space the specular mask is the normal alpha: shader semantics doc rows 1 and 8), so
  tangent-space scar shapes compose (`844cb9ba5`; OriginalSkyrimSkinMaterialPolicy; pinned heads 000A2C90 and 00044237).
  ARMA weight 0 or 100 takes the `_0` or `_1` model; between, `CreateBody(_0, _1, t = float32(1 - w))`, w =
  float32(weight / 100), moves POSITIONS only (p = float32(float32(p t) + float32(q (1 - t)))), children paired by
  ORDINAL and every skin-partition map walked in stored order over the buffer being written, so a vertex two maps share
  is blended again (⚠ never dedupe them; packed geometry is refused, the exe's packed branch applying no morph;
  OriginalSkyrimBodyMorph). Clothing texture swaps (`e924967ae`; OriginalSkyrimAlternateTexturePolicy): the effective
  sex's ARMA MO2S (male) or MO3S (female), one complete list or a preparation issue; entry i names the i-th NiGeometry
  in depth-first child order, hidden ones counted (0047C330), and the last entry for an index wins; FormID 0 is skipped,
  00000028 (CreateNullTextureSet 0056B737) hides the shape, any other TXST replaces all nine slots with the shader flags
  kept (CreateShaderTextureSet 0056B1B0); after the weight morph, before the skin material selection. Templates
  (TESNPC::CopyFromTemplateForm 0x005EAC70): Use Stats 0x0002 and Use Inventory 0x0100 resolve SEPARATELY up direct
  `NPC_` TPLT parents (at most 16, a cycle refused); ⚠ Use Inventory REPLACES CNTO, DOFT, SOFT and the geared count, an
  empty parent included; Use Stats copies class, level, PC-level match, calc min/max, speed, the HMS offsets, both skill
  arrays and the bleedout override, NOT DNAM's health/magicka/stamina. Armor templates (`b8f8ecebf`;
  SkyrimNpcSourceResolver.ResolveArmorSources): TESObjectARMO::InitItem initializes an ARMO's TNAM template before
  CopyFromTemplate replaces the child's biped slots, equipment slot and ordered armatures (no merge, the child's
  identity kept; read in TESV, the resolver's remarks), so BMT follows TNAM from the selected ARMO (at most 16 records,
  a cycle refused; in a templated chain each record must be a qualified ARMO, not deleted, record flag 0x20) and takes
  the LAST record's slots, ETYP and armatures while the equipped item keeps the selected FormID (a skin WNAM armor too);
  the asset uses record each link as armor-template (TNAM) then armor-template-source (NpcAssetUseFactory), and a Skyrim
  ARMO with a TNAM and no appearance of its own is kept (ArmorRecordScanner). Pinned: Brelyna 0001C196, robe 0010D670 ->
  0010CEE4 and hood 0010DD3B -> 0010D2B5, her StaffLightningBolt hidden while sheathed (OriginalSkyrimStaffRetailTests);
  captured windowless full body and portrait, and seen in the Actors gallery (2026-10-29). ⚠ A FULL is an lstring ONLY
  when the plugin's TES4 flag 0x80 is set (never judged by its length; no STRINGS, no name). ⚠ OTFT stores ALL its items
  in ONE INAM (PlayerHousecarlOutfit: 4 FormIDs in 16 bytes): SchemaRecordDecoder splits Skyrim's only (Fallout 4 and 76
  OTFT share the schema shape and are not split). Weapons sheathe on WeaponUtils::GetWeaponBoneName 004ED890's mount for
  WEAP DNAM byte 0 (1 WeaponSword, 2 WeaponDagger, 3 WeaponAxe, 4 WeaponMace, 5 and 6 WeaponBack, 7 WeaponBow; crossbow
  and drawn refused): the NIF's one Prn root names it; types 1 to 6 are rigid, their one Scb object reparented straight
  to the mount (since `9b33bb900` all six, before only swords and daggers), and a bow (`e924967ae`) is skinned to its
  OWN nodes (no Scb, no controller) and stands in its private character's startup pose (next bullet); a staff (8,
  `c5c423b5b`) has no mount and is NOT drawn: TESV AttachToParent 0049993A..00499981 overrides its root Prn with Weapon
  and culls it while sheathed, even with no Weapon node, so BMT validates a complete LE rigid model (one unique string
  Prn; no controller, BGED, skin, Scb, ##NifRound or ##LightOn child, 0x200 flag or node effect) and composes nothing
  (OriginalSkyrimStaffRetailTests: staff01.nif, Prn WeaponStaff08); the preview takes the highest DATA damage x DNAM
  speed (BMT's policy: no combat style, never hand-to-hand or DNAM +40 flag 0x40). Ammunition (`4a3a14b99`;
  OriginalSkyrimAmmunitionResolver, OriginalSkyrimAmmunitionAttachment): with a visible bow, the first positive AMMO of
  the unchanged base CNTO in stored order (GetBestAmmo replaces only on a strict improvement) hangs from QUIVER through
  its root's Prn, the root's TRS reset to identity (LoadAndAttachAddOn), its MODS swaps applied as clothing's (a null
  set 00000028 only hides a shape, so an arrow the count shows again keeps its own textures); AdjustArrowsInQuiver
  007EDD30 then, under the first ArrowQuiver, unculls Arrow:0 and culls Arrow1..19 at index >= count
  (OriginalSkyrimQuiverVisibility). ⚠ A bow with a generated inventory, a positive LVLI stack, a duplicated AMMO stack
  or an iMaxArrowsInQuiver GMST other than 20, or a skinned, controller-bearing or 0x200 ammunition model, REFUSES the
  actor (NpcCompositionExportAdapter); a bow with no AMMO draws no quiver. Pinned: Faendal 00013480, his clothes' swap
  (ARMA 0006C1D4), hunting bow 00013985 and steel arrows 0001397F (OriginalSkyrimBowRetailTests). Actor tiles redraw
  (ActorThumbnailRecipe revision 15, `4a3a14b99`; 16 since `c5c423b5b`, 17 since `b8f8ecebf`; 18 since
  `66046e482`: Oblivion's sheathed weapons; every game's stored actor tile is drawn again once, only
  Oblivion's pictures change). Hair, brows and hairlines that BLEND with no alpha test draw ordinary blending, not
  alpha-to-coverage, and keep BLEND in a GLB (BSBatchRenderer turns coverage off for untested batches;
  NifAlphaClassifier, `19fbf2cba`). WEAP MODS swaps are not read.
- **Skyrim people from their records** (2026-12-16; TESV.exe with TESV.map, checked on Special Edition's files). The
  template flags stand at ACBS offset 18 (Fallout 3: 22); 3,651 of Skyrim.esm's 5,118 people have a template. Race,
  sex, head, skin, weight and outfit each come from the record that owns them; a leveled list gives one fixed outcome per
  person; a later piece takes off an earlier one on the same slot; a race wears the clothes of its armor race.
  Head hiding (TESNPC::FixDisplayedHeadParts 5EC660, BipedAnim::HideShowSkinParts): RACE DATA holds the head slot at
  offset 68, the hair slot at 72 and the shield slot at 80 (int32, -1 = none). A worn ARMO on the head slot hides the
  whole face node. One on the hair slot switches off the hair part's partition numbered slot + 30 (a hair without
  partitions is hidden whole), and every further slot that the same ARMA fills switches off slot + 30 on all head shapes
  (141 long hair, 143 ears). Partition numbers 130-161 count as number - 100, 230-261 as number - 200.
  Bones: a skin's bone is looked up by name in the skeleton; one that the skeleton lacks is attached to the actor's root
  (BipedAnim::AttachSkinnedObject 49E0B0; the horker). A clip may leave bones out; they keep the skeleton's reference
  pose. Special Edition's skinned shapes keep their vertices in NiSkinPartition, and a partition may hold collapsed
  triangles that the shape's own list lacks (DragonTundra.nif).
  Not read: crossbows on the back, MWGT bone scales, inventory armor of people without an outfit, the tail's own motion.
- **Color strips of effect surfaces** (2026-12-16; Special Edition's shaders011.fxp, pixel shaders 0x80043 and 0x180043).
  BSEffectShaderProperty stores a Greyscale Texture after the soft falloff depth. Shader Flags 1 bit 4 takes the color
  from it: strip(texture.g, BaseColor.r x vertex.r) x BaseColorScale; bit 5 the opacity: strip(texture.a, BaseColor.a x
  vertex.a x view falloff x material alpha).a (SkyrimEffectLook). Flames, spriggan leaves and glows are gray without it.
- **Original Skyrim actor pose** (2026-10-25/27; the same TESV.exe; docs/formats/nif-animation-engine-behavior-20260925.md
  "Explicit original-Skyrim HKX clip binding"). Havok2010PackfileReader reads ONLY packfile v8 "hk_2010.2.0-r1", in
  the little-endian layouts 04 01 00 01 (32-bit, the original release's on the PC; its big-endian twin 04 00 00 01 is
  under "Skyrim on Xbox 360" below) and 08 01 00 01 (64-bit, Special Edition's: the animation and
  skeleton classes since `d21bbaf52`, the 25 behavior, project and character classes it knows since `300edcd5b`, each
  at its own 64-bit offsets; a class it does not know keeps only its identity). Since December 16,
  2026 OriginalSkyrimInitialPosePreparation takes any 64-bit project, character file and pose file, for every sex and
  weapon type (16 files known by their SHA-256 before); a project whose files belong to different editions is
  REFUSED. Until `08a0b86d5` a 64-bit
  start was a static pose only. Since then the neutral playback of two starts (sword and shield; the male project's
  dagger) is admitted from a FRESH start with frozen actor inputs: at
  first only before the first idle event (the idle leaf fires PickNewIdle 2 s before its 9.133333 s end, at
  7.133333206176758 s), and since `446af3f7b` past it, for that EXACT request only (MatchesFrozenIdleRequest: the idle
  graph e431ca25..., its clip and trigger addresses and one of the two idle animations). The proof is Special
  Edition's own, not the original release's (shader semantics doc section 12): PickNewIdleHandler 1407CE130 only
  sets two AI-process request flags and touches no clip clock, and none of the 365 selected transitions matches the
  event. Any other or altered event keeps its finite stop. ⚠ Its clip clock is NOT the original release's
  (SkyrimClipClockProfile; SkyrimSE.exe 140BF61F0): every subtraction, addition and division is rounded to float32,
  where the original release stores one extended-precision expression; either clock on the other release is wrong.
  Not qualified: what the AI does with the request, restored counters, live game motion, export. Since `12d66668c`
  `render npc --gpu --animation-frames` writes such a playback as PNG frames (frame 0, then one per
  `--animation-step`, a fixed camera, a timeline.csv; it refuses a nonempty folder: docs/actor-animation-capture.md).
  One ten-second sequence of Lydia was captured that way (321 frames, steps of 1/32 s) and four of its frames were
  inspected; nothing is compared with the game's motion. The start
  pose rules and the raw modifier offsets were read from the 32-bit TESV.exe. The reader REFUSES any other version
  or layout, external imports or exports, and a known class with another signature; layouts checked against
  serde-hkx, MIT. Its spline sampler reproduces the retained raw runtime samples of the original release's
  mt_idle.hkx (275 times: TRS within 4 ULP, scale and float tracks bit-exact). Binding
  READ: bones map BY NAME (BShkbUtils::CreateBoneMapping 0xD5B460, ASCII case folded: HKX Shield = NIF SHIELD), never by
  rest transform; an empty track map is ordinal in HKX SKELETON order; the sampled rotation (normalized) and translation
  replace the NIF LOCAL, which keeps its own uniform scale (female hands 0.85168 against HKX 1). ⛔ Never apply the HKX
  scale or substitute HKX worlds for NIF worlds. A written `hkVis:<target>` float culls its node at 0, other written
  float controllers are refused, an unwritten slot keeps the engine's sentinel 0x7F7FFFEE (never 0). The actor viewer's
  Browse button (`3842b1a7e`; "Load animation" before, and Select Skyrim HKX stays in its menu) opens an Animations
  dialog for such a pair, for the preview only (exports and tiles unchanged): under a search box it lists the animation
  references of the actor's authored character project (NpcBrowserService.ResolveAuthoredHavokProject, resolved while
  the dialog is open; an original Skyrim plugin actor, never a dump) by file name (the authored path when two share a
  name), and Load takes the chosen reference's path with the project's rig path; its Enter paths expander takes the two
  typed virtual paths instead, as before; a failed discovery says "No discovered animations available." and leaves the
  typed paths. A listed reference is a lexically resolved path, not proof that the asset exists or binds: how many of an
  actor's listed animations bind is not measured, and the dialog is not yet checked in the GUI. ⚑ The Actors 3D
  view, gallery tiles, the Assets actor preview and `render npc --gpu` (not a dump, Bind Pose or head-only) stand in the
  INITIAL POSE of a fresh third-person behavior graph (OriginalSkyrimInitialPosePreparation; TESV getStartState D92D10,
  variable links D96270/D8CF30, actor init 7AAB50; at most 512 generators and 32 sources; the static pose takes no
  events, transitions, clock or world IK): the project is the RACE NAM3 section's MNAM/FNAM MODL for the side ACBS bit 0
  XOR bit 19 (Actor::PopulateGraphProjectsToLoad; Lydia, ACBS 0x000808B1, takes DefaultMale.hkx); weapAdj =
  clamp(weight / 100 x fBodyMorphWeaponAdjustMult + the occupied slots' ARMA adjustments, 0, 1), the GMST from the
  WINNING source of a complete GMST inventory (absent everywhere: the native 0.5; a malformed or duplicated winner
  refuses); the right hand empty or one sheathed WEAP of DNAM type 1 to 8 (iRightHandType = the type; swords and
  daggers, then war axes, maces and both two-handed types since `9b33bb900`, the bow since `e924967ae` and the staff
  since `c5c423b5b`; the retail graph's selector sends types 2 to 6 to the sword's child,
  OriginalSkyrimInitialPoseRetailTests; a staff needs the graph's IsCastingRight authored false (a noncasting start),
  and its BSBoneSwitchGenerator's RHStaffOnly mask lays StaffRight_Idle's translation and rotation over the Weapon and
  NPC R MagicNode bones alone, scales and floats kept: OriginalSkyrimStaffRetailTests, both left hands), the left-hand
  shield context (10) only when the armor's EQUP closure meets DOBJ LHEQ. A bow's private character (`e924967ae`;
  OriginalSkyrimInitialPosePreparation.PreparePrivate): the bow root's one 9-byte BSBehaviorGraphExtraData BGED with
  ControlsBaseSkeleton 0 names its project; one rig, no retargeting mapper (TESV D8AA43), no actor inputs, a complete
  ordinal pose without float tracks, a looping clip at its crop start or a user-controlled one (mode 2) at crop start +
  fraction x the cropped duration, with no clock (D875A0/D88BF4); it is bound beside the actor's pose under the unique
  WeaponBow node and kept with the initial pose, its neutral playback or an explicit HKX
  (BethesdaViewerHavokAnimation.WithFixedAttachment), not under Bind Pose; draw events are not evaluated. ⚠ Anything
  else refuses with its reason (no idle or bind-pose fallback; Bind Pose draws the actor), and an initial-pose scene, or
  one holding a bow's fixed rig, does not export to GLB (BethesdaViewerSceneGlbAdapter). ⚠ The dialogue pane's speaking
  actor (NpcBrowserService.BuildSpeechScene) takes no initial pose and, in Skyrim, no weapon. Since 2026-10-27
  (`54fd705f2`, `52285f1dc`) the actor viewer also offers "Neutral pose" (only with no other clip and no speech; no
  seeking), which the Actors view starts by itself since `96a527a4e`, once, when the actor's native scene is first ready
  (a paused actor stays paused; not for head-only, Bind Pose, an HKX selection or a creature; capture, tiles and the
  dialogue pane's speaking actor keep the static pose; accepted by the foundation in the GUI on Faendal and Lydia,
  2026-10-29), and `render npc --gpu --animation-step` replays it by explicit update deltas: each clip runs its own
  looping clock (getFutureTime 0xF438B0; never elapsed time modulo), a startup state with transitions or enter events
  plays only where OriginalSkyrimNeutralStateQualification lists it by graph SHA-256, and playback never enters the
  first clip trigger (PickNewIdle): the viewer starts a fresh preview there while its Loop toggle (on by default) is
  set, else stops; an annotated clip, an undecoded or unqualified trigger, an event due at activation or a blender sync
  master withholds it (the scene notes "Timed neutral preview unavailable"). Bucket B:
  OriginalSkyrimInitialPoseRetailTests, SkyrimActorBehaviorProjectRetailTests; Havok2010SplineSamplerRetailTests and
  BethesdaViewerHavokAnimationRetailTests also need BMT_HAVOK2010_ORACLE_DIR (a folder holding
  meshes\actors\character\animations\female\mt_idle.hkx, meshes\actors\character\character assets
  female\skeleton_female.hkx and hkxcmd-raw-samples-r3.bin; unset = skipped).
- **Skyrim on Xbox 360: Havok files, shader flags and actors** (2026-12-15; the disc of September 27, 2011 against the
  PC disc of October 6, file by file, with readers written outside the app; no program was read). Both
  `Skyrim - Animations.bsa` hold the same 6,145 .hkx names. The Xbox files are the PC's in the layout 04 00 00 01:
  header byte 17 is 0 for big-endian, and 6,132 twins have the same size, sections and fixups, every class with the
  same offsets. ⚠ The spline-compressed data is a byte stream with ONE byte order: all 4,969 spline animations with
  equal headers store the same bytes on both discs, so it is never swapped. The other 13 files are paired kill moves
  with other data. ⛔ A NIF's Shader Flags 1 and 2 are ONE 64-bit value on the Xbox, its high word first: all 66,282
  properties that both discs hold (BSLightingShaderProperty 62,257, BSEffectShaderProperty 3,962,
  BSSkyShaderProperty 35, BSWaterShaderProperty 28) have the two words exchanged. Read in stored order, every model
  gets the other word's flags (Skinned for Double Sided, and so on). The only other difference is bit 8 of the second
  word, which the Xbox sets on 51,838 properties and the PC on none of its own: the converter clears it. The effect
  shader's packed byte word is a plain 32-bit number and needs nothing.
  With both in place the Xbox disc's people are composed and posed by the PC's code and equal the PC disc's, part by
  part: SkyrimXboxActorTwinRetailTests, Havok2010XboxTwinRetailTests (all 6,145 files) and NifSkyrimXboxShaderFlagTests.
  What the PC build cannot draw, this one cannot either (creatures, beast races, children).
- **Skyrim on Xbox 360: the text of its dialogue** (2026-12-17, SK-X360-LINES). The master's 34,427 responses (all in
  the response halves of the 28,042 split INFO; the 3,423 single INFO hold none) name their text by a big-endian NAM1
  id, and every id is in `strings\skyrim_english.ilstrings` of `Skyrim - Interface.bsa` (a little-endian table, stored
  uncompressed in an archive of flags 0x43). The Dialogue view's text equals an independent Python read of the master
  and the archive (ConsoleSplitInfoRetailTests; TestOutput/matrix-plan-20261116/SK-X360-LINES/oracle/lines.py).
  Read little-endian, no id is in the table.
