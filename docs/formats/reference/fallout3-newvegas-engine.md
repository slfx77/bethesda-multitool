# Settled: Fallout 3 and New Vegas engine rules

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
These topics are settled: do not re-derive what they record. New settled topics for this area go
here, and CLAUDE.md gets only their name.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## From DO NOT RE-INVESTIGATE

- **Fallout 3 / New Vegas skinned draw** (2026-10-08, read in the X360 MemDebug, the FNV PC 1.4 runtime image and the
  FO3 PC exe and independently verified; blending and specular 2026-10-27, `1488957c8`;
  docs/formats/fnv-skinned-draw-20261008.md): a skinned shape drawn with a Bethesda shader is placed by
  `sum_i w_i (BoneWorld_i * SkinToBone_i) v` and its normals by `normalize(sum_i w_i (s_i R_i) n)`; NiSkinData's overall
  transform and the shape's own world never move a vertex. The native viewer blends those matrices LINEARLY for
  Fallout 3 and New Vegas positions, normals, tangents and bitangents, in the dynamic pose and in the static pose
  materializer (BethesdaViewerSkinPose12.UsesLinearSkinning; BethesdaViewerFalloutSkinningTests): rigid joint matrices
  never authorize dual-quaternion blending. Other games keep their earlier rule (the Oblivion case is a compatibility
  check, not an engine claim). Scope: the Bethesda hardware-skinned draw; the PC Standard fallback is untraced (Open)
  and the CPU sprite extractors are unchanged. ⚠ The rule follows the scene's game: actor scenes carry theirs, but a raw
  NIF scene names its game only from BS 130 (Fallout 4) up (NifBrowserService.DetectViewerGame; the model receipts'
  captures log game=Unknown), so Model Tools, Explore > Assets and `render model` still blend Fallout 3 and New Vegas
  skinned models as dual quaternions wherever every joint matrix is rigid. Specular (Read in both FNV images, section
  10): `Toggles.z` (c27.z) is the material's `m_fShine` (NiMaterialProperty +0x38), 30 without a material; the ordinary
  directional `LightColors` (c3) is light diffuse x dimmer x forced darkness x LOD dimmer, with no material specular
  RGB. Tiles stored before `1488957c8` miss: the actor tile recipe was revision 14 (15 since `4a3a14b99`, 16 since
  `c5c423b5b`, 17 since `b8f8ecebf`; 18 since `66046e482`: Oblivion's sheathed weapons; every game's
  stored actor tile is drawn again once, only Oblivion's pictures change) and the model tile rule v3.
- **Fallout 3 / New Vegas moon and fog by blend class** (2026-10-28, `8415f3437`;
  docs/formats/fnv-moon-and-fog-by-blend-class-20261028.md; Read in the X360 2010-8-22 MemDebug, the FNV PC 1.4 runtime
  image and Fallout3_PC.exe, the pixel math Emulated over 48 shader packages). The moon is one +-iMasserSize quad (GMST
  85, executable default 94) at local (0, 512, 0) after Rx(-pi/2), with no glare quad: the halo is masser_*.dds's own
  alpha (Moon::Initialize X360 0x8246A4F8, PC 1.4 0x634E20, builds that quad twice, the Moon Mesh and the Shadow Mesh).
  It draws SRC_ALPHA / ONE: flags 0x200D plus SkyShader::SetupGeometryConstants' per-geometry SetAlphaBlendFunc(6, 0)
  for soType 0 and 6 (X360 0x82A921F8, restored in PostGeometry 0x82A92258; PC 0xB8A14B; FO3 0xBA6704). SKYTEX: rgb =
  texel x white [x pLUMRamp[0] under HDR in packages 010-019, not drawn: SA-M1], a = texel.a x visibility, linear: ⛔ no
  exponent (BMT's 2.2 and FALLOUT_VIEWER_MOON_HALO are gone, in every game; outside FO3/FNV the linear alpha is unread,
  SA-M5). Visibility is Moon::GetMoonVisibility over theta = 90 + 15 h with the masters' fade GMSTs 35 / 20 (executable
  55 / 45): 1 at 03:00, 2/3 at 20:00 and 04:00, culled at 19:00. The Shadow Mesh draws (ZERO, ONE): no color (BMT omits
  it, SA-M3). ⚠ On a pure black sky INV_SRC_ALPHA and ONE give the same pixels, so only a lit sky (28% of halo texels at
  (1, 1, 2) / 255) shows the blend. ⚠ BMT's DXT5 decoder rounds the interpolants: masser_full.dds has 10,281 opaque /
  154,596 halo texels by the format's truncating decode and 11,294 / 153,583 through BMT's (FalloutMoonRetailTests pins
  both). BMT: SkyMoonProfile.MoonBlend (FO3/FNV Additive) selects SkyBillboardRenderer12's additive PSO;
  CompositeMoonTexel states the draw on the CPU. Fog in the same games: BSShaderNoLighting sets Toggles.x / y from the
  NiAlphaProperty destination nibble ONE / SRC_COLOR with NO blend-enable test (X360 0x82ABDE08) and fogs c(1 - f) and
  lerp(c, 1, saturate(1.5 f)), else lerp(c, F, f); Lighting30's SM3000-023 group fogs c(1 - f) and lerp(c, 1, f), its
  `_Opt` setter gating the toggles on blend enable; ShadowLightShader has no blend-class branch (it lerps toward its fog
  input); the additive path is lerp(c, 0, f), fog not disabled. BMT (ClassicFogRule; vEnvMap.w bits 0-1 the blend
  equation, 2-3 the family, 4 / 5 the toggles; decoded mesh cache v102): BSShaderNoLightingProperty shapes take the
  NoLighting rule (that the property binds BSShaderNoLighting is Inferred, SA-F0) and every other FO3/FNV draw the
  Lighting30 form with the `_Opt` gate (SA-F1; which family draws a mesh is Open, B5; SM3037, SM3042 and SM3043 lerp for
  every class and are drawn with the toggles, SA-F2); other games keep BMT's own rule on the equation alone. Open: the
  quad's roll against BMT's camera-facing basis (O-M2), the stars mask and the moon's order against the clouds (O-M3): ⚠
  stars behind the FO3/FNV moon disc show through it in BMT (the stars draw first and the disc adds over them; SA-M6),
  where the engine's BSSM_SKY_MOON_STARS_MASK pass is named for masking them, mechanism Open; the FO3/FNV sun base,
  which the same (6, 0) override covers (O-S1, an owner call). Not yet checked in the GUI.
- **New Vegas daylight** (2026-10-28, `7cb7139cc`; docs/formats/fnv-daylight-20261028.md; X360 MemDebug 2010-8-22 + PDB
  and the PC 1.4 runtime image, both read; live controls in both April X360 dumps): the NAM0 colors at hour h come from
  Sky::FillColorBlend (0x8246E040 / PC 0x0063B630) over windows widened by fDaytimeColorExtension 0.5 h (a Setting, no
  GMST in any retail master), ambient type 3 and sunlight type 4; a float32 model reproduces both dumps' SkyColor[0..9],
  30 of 30 channels. Sun::Update copies them into the sun light UNSCALED (0x82475748..0x824757C0; never x the disc
  alpha). ⚠⚠ The LIGHT is not the sun DISC: the disc sits at (x, Y, |X| - |x|), but the light's direction is
  normalize(-x, fSunYExtreme, fSunZExtreme), and Lighting30Shader::SetupGeometryConstants_Lights negates it into model
  space (fneg 0x82AAD1BC; PC FCHS 0x00BBC3A9 in the 0x00BBC39C loop over 0x01201C90), so a surface is lit from
  normalize(x, 100, 100) under FalloutNV.esm's 800 / -100 / -100 (compiled defaults -400 / 25 / -100; Fallout3.esm
  carries the same three). Jacobstown's live PSLightDir[0] = -m_kWorldDir exactly. ⛔ normalize(disc) misses the live
  vector by 1.76 / 1.59. The night legs run the same code, so the light keeps shining with the night band: Inferred (no
  dump runs at night). The land PS shares c1 / c3 / c18 with the meshes and saturates N.L (dp3_sat; the text disassembly
  drops _sat). At most 19 point lights a draw (iMaxLights 20), no per-cell or camera cut. BMT:
  FalloutNewVegasSunLight.Direction (SkySunProfile.ResolveNewVegasLightDirection), AtmosphereProfile.FalloutNewVegas
  (unscaled color, extended NAM0 windows, clouds on the authored windows: CloudColorUsesExtendedWindows false,
  Clouds::Update unread), fSunZExtreme read; without an authored Sunlight row the placeholder keeps its fade (A-12); New
  Vegas exterior cells take the 64-light frame budget (PlacedLightFrameBudget.ExteriorCellCap); `render world(-terrain)
  --hour` uploads the viewer's b3 (AtmosphereConstants12, moved out of Frame.cs). Fallout 3 runs the same code
  (FO3-SUN 2026-12-01, Fallout3_PC.exe: Sun::Update 0x6C92D0, FillColorBlend 0x6C2DD0 over 0x6C3130 / 0x6C31A0, the
  Lighting30 negation 0xBDAABC; fnv-daylight-20261028.md section 4) and takes the same rules
  (AtmosphereProfile.Fallout3); ⚠ its four NAM0 bands have no high noon, and no retail Fallout 3 weather authors one.
  Open: the live fSunlightDimmer 1.21's source, X360 microcode saturation, which 19 lights
  survive and the pass split beyond them, the water shader's sun vector, the IMAD weights' windows. Qualified by the
  foundation (2026-10-29) only in two `render world --hour` captures (the --hour entry under `render world-terrain`);
  not yet checked in the GUI.

- **Fallout 3 identity sweep** (2026-10-28, `9d4eef496`; docs/formats/fallout3-identity-20261028.md; Fallout3_PC.exe
  1.7.0.4 against the FNV PC 1.4 runtime image, independent verifier): Fallout 3 runs New Vegas's code for the ADAPT
  easing (UpdateParams 0xBBD210 = FNV 0xBAE560: TimingData.z = clamp(15 dt, 0, 1), HDRParam.z = EyeAdaptSpeed; the 42
  ISHDR*/ISBPBLUR* programs byte-identical), its dt (timer slot 1, 0 while 0x8FB8B0 holds; FNV 0x702360) and its
  binding, so a dt = 0 frame snaps the adapted value in BOTH games and cannot explain an FO3-only snap; the HDR render
  sequence (call level); SkyShaderProperty::GetRenderPasses' pass ids (0xBA9230 / 0xBAE7B0; the accumulator's order NOT
  compared); the LIP clock (ApplyToNode 0x62CFB0, Scatter 0x62D510 at most 1,000,000 frames, actors' x87 start 0x7F55F7,
  fSpeechDelay 0.17 in both masters, where the x87 and float32 forms agree on every retail lead); the speech head path
  (2.0 x3, clamp 0x5EBC80, FromEuler 0xC8A8F0 and the inline P x S 0x9E3DF0, both bit-identical to FNV on 2,000 of
  2,000), whose target is the HIGHEST of slots 0..14 with part flags 2 and 0x20 (the IK list is built AddHead: FO3
  0x58ED20, FNV 0x5E5320 + 0x5AE3D0), which BMT drives since `9d4eef496` (the HEAD MOTION block under `dialogue speak`);
  the LINEAR rotation chain (GenInterp 0xCD25C0, Slerp 0xC8B380, FillDerivedVals 0xCD23E0, StoreSingleValue inline in
  0xCED430): FO3's SSE equals the binary32 model exactly, the FNV x87 binary only at precision 24 (CONST Inferred). ⚠
  The script command table is NOT New Vegas's: 568 game commands (0x1000-0x1237, names equal; five take one parameter
  where BMT's FNV table gives two: EnableFastTravel, AddPerk, SetGlobalTimeMultiplier, RemovePerk, HasPerk) and 204
  console commands, where FO3 inserts SetCameraFOV at 0x0138 (New Vegas's game opcode 0x1246), so its 0x0139..0x01CB are
  New Vegas's 0x0138..0x01CA; New Vegas adds 72 opcodes. BMT decodes FO3's SCPT, TERM, INFO and PACK scripts through
  Fallout3ScriptFunctionTable (generated by tools/extract_fo3_condition_functions.py, which re-checks every row; that
  the console compiler reads that array is Inferred); the ESM source-coverage diagnostic, runtime script blocks and
  ScriptComparer's name map keep New Vegas's. That no retail FO3 decompile changes is Inferred (C13's site scan and
  D-6's SCTX name scans; no SCDA scan for console opcodes 0x0138-0x01CC);
  Fallout3ScriptCommandTableRetailTests.Fallout3Masters_DecompileIdenticallyUnderEitherTable measures it (no run
  reported). Open: the accumulator order, the HDR callee bodies, the 0x132054D setters, what 0x8FB8B0 means, the D3D9
  x87 precision. Bucket B: Fallout3ScriptCommandTableRetailTests, Fallout3ImageSpaceDefaultsRetailTests,
  Fallout3SpeechClockRetailTests. Qualified by the foundation (2026-10-29): 171 synthetic and 15 original-asset cases
  and the affected builds; the owner's HDR snap report is not yet re-checked in the GUI.
- **Fallout 3 / New Vegas screen effects: None, Bloom and HDR, and which games lack Bloom** (2026-11-13; Read statically
  by an investigator and an independent verifier, whose virtual addresses these are; nothing was run): both games have
  Oblivion's three modes (oblivion-engine.md). Fallout 3 (Fallout3.exe 16,855,040 B, Fallout3Launcher.exe 1,605,624 B;
  Read): launcher dialog 109, group 'Screen Effects' (1098), AUTORADIO None 1032, Bloom 1033 and HDR 1014; handlers
  0x40E2B4..0x40E303 (Bloom: bloom flag 0x425F32 = 1, HDR flag 0x42516B = 0), 0x40E357 (0, 1) and 0x40E2A1 (0, 0); the
  load 0x4118EB calls GetPrivateProfileIntW (default 0), then setne 0x425F32, and 0x411CC9 clears bloom when HDR is set
  (cmovne 0x411CD8); the save 0x412A8D..0x412A9D calls 0x4147F0, whose WritePrivateProfileStringW is at 0x414914.
  Settings {vtbl 0xF40F3C, value, name}: bDoHighDynamicRange at 0x1104B20 and bUseBlurShader at 0x1104A90, both 1; the
  blur value has exactly one absolute code reference, 0x6BA77A (Measured). The game's switch 0x6BA63B: HDR value && byte
  0x1223BC6 gives the HDR byte 0x131A3D0 = 1 and the bloom byte 0x131A3D4 = 0 (0x6BA67E); else 0x6BA77A sets 0x131A3D0
  = 0 and 0x131A3D4 = (blur != 0) (0x6BA7BA). ⚠ Both default to 1 and HDR wins: no bloom under HDR. Unlike Oblivion,
  this HDR branch does not test bImageSpaceEffects. 0x131A3D4 feeds the "Bloom lighting" report line (0x6BAC01, push
  0xF65900). Fallout_default.ini (20,224 B): bDoHighDynamicRange=1, bUseBlurShader=1, bImageSpaceEffects=1,
  iLastHDRSetting=-1; of the two keys the presets hold only bDoHighDynamicRange (0 in low.ini), so the Low preset gives
  Bloom (Inferred: the INI layering plus the Read rule). New Vegas: the rule is Read in the X360 2010-8-22
  Fallout_Release_MemDebug.exe (20,815,360 B, with its PDB symbols): 0x823203C0..0x82320508 stores
  BSShaderManager::bBlurShader (0x832B3697) = !(Renderer::bHighDynamicRange 0x83227E08 != 0) &&
  (Renderer::bUseBlurShader 0x83227D00 != 0), the store at 0x82320508. The PC 1.4 FalloutNV.exe (16,549,704 B;
  FNVpatch-modified; FalloutNV_backup.exe is encrypted too) and FalloutNVLauncher.exe (2,074,440 B) are encrypted on
  disk (.text entropy 8.00), so the PC code is Inferred; Read on PC: dialog 109, control for control Fallout 3's; the
  strings bUseBlurShader:BlurShader 0x1021C34, bDoHighDynamicRange:BlurShaderHDR 0x1021EAC and "Bloom lighting"
  0x10212C1; Fallout_default.ini (19,959 B) HDR 1, blur 1, bImageSpaceEffects 1, low.ini HDR 0. ⚠ The launcher holds
  each key string three times where Fallout 3's holds it once: only its dialog is Fallout 3's. The symbols name a
  separate ImageSpaceEffectBloom (IsActive, Setup, UpdateParams, iBlurTexSize, fBlurRadius, fAlphaAddInterior,
  fAlphaAddExterior; EFFECT_BLOOM = 1) beside ImageSpaceEffectHDR: Inferred until its use is read (the leaf 0x82A9BD18,
  bBlurShader && [r3+0x58] != 0, has the IsActive shape). Shaders: all 16 Fallout 3 packages hold ISBLUR (8 pso, 8 vso),
  ISBPBLUR and ISHDR (ADAPT, BLENDINSHADER, CIN, CINAM, BLUR, BRIGHT, DOWN, DS16ADAPT, DS16LUMCLAMP, DS4ADAPT,
  DS4LUMCLAMP, LUMCLAMP). The 16 New Vegas packages hold the same set (Measured). Open: the New Vegas PC 1.4 code; the
  Bloom chain itself (ImageSpaceEffectBloom and ISBLUR: named, not reversed). Games WITHOUT such a mode: Skyrim (2011),
  no bloom-mode setting names in 1.1.21 or Steam 1.9.32 (Measured), and BSShaderManager::bBlurShader (0x01759815) forced
  to 0 at 0xE20908, its only other reference the "Bloom lighting" line 0xE20F72 (Read in TESV.exe 1.1.21, 20,807,680 B
  with TESV.map; 1.9.32 Inferred); Skyrim Special Edition, Fallout 4, Fallout 76 and Starfield, none by their setting
  names and INIs (Measured; their bloom names are HDR parameters or scales; the Fallout 76 and Starfield in-game menus
  not read); Morrowind, neither HDR nor bloom (Measured); the classic titles not searched (Brotherhood of Steel and the
  Oblivion PSP prototypes: Open). Near misses: Skyrim 1.1.21, Special Edition and Fallout 4 carry bDoTestHDR:Display (no
  code reads its value in 1.1.21, Measured; whether it acts in Special Edition and Fallout 4: Open); Skyrim, Special
  Edition, Fallout 4 and Fallout 76 carry BSImagespaceShaderNonHDRBlur classes that no setting selects (what drives
  them: Open); the Skyrim, Special Edition and Fallout 4 launchers keep the two key strings with no Bloom label. BMT
  (its video settings per game are recorded here): VideoSettingsProfile.ForGame offers the Bloom choice
  (HasClassicHdrTriple) only for Oblivion, Fallout 3 and New Vegas, since `8ac3b36d1` (the data) and `261ca36dd` (the
  panel's TonemapBloomRadio visibility and the fallback at LoadData), both 2026-08-19; Skyrim (and Special Edition),
  Fallout 4 and Fallout 76 offer HDR / None only, and Morrowind, Starfield and the classic titles no selector. A Bloom
  choice made earlier falls back to HDR when a game without it loads (WorldView3DControl, at LoadData; the choice is not
  saved between sessions). The Bloom state maps to GpuTonemapMode.ClassicSdrBloom (unless a display-operator override is
  set), a stated stand-in (the classic reduction, adaptation and bright pass, then an SDR composite with the bloom
  added), not the games' chain.
- **Fallout 3 / New Vegas actor pose rotations are normalized** (2026-11-16, `1c054b670`; Read in the
  New Vegas Xbox 360 MemDebug program of 2010-8-22 by the Bethesda session, from the disassembly, Ghidra 12.0.2
  headless, read-only; Fallout 3 and Oblivion by inference): the game builds a bone's matrix from the NORMALIZED
  interpolated rotation. NiQuaternion::Slerp's result goes through 0x82DC1D40, a four-component normalize in place by a
  reciprocal square root estimate, and NiBlendTransformInterpolator::StoreSingleValue and ::BlendValues pass the
  rotation through 0x82B19A98, the same normalize refined by one Newton step, before SetRotate; NiQuaternion::ToRotation
  assumes unit length. That every actor bone passes through the blend interpolator is Inferred. So the app normalizes
  every pose rotation before use, in the static pose of every Fallout 3, New Vegas and Oblivion actor
  (NifSceneGraphWalker.ComposePoseOverrideLocal, also NpcSkeletonLoader.ApplyPoseOverride) as in the clip evaluator.
  Measured: New Vegas mtidle.kf's first Bip01 Spine key (w, x, y, z) = (-0.493619, 0.497989, 0.497678, 0.509897),
  squared length 0.999331. Stills, tiles and GLB exports made before `1c054b670` built the matrix from
  the key as stored and differ by up to 0.00068 a matrix element: under a pixel at the gallery tile size and at
  `generate-actor-thumbnails`' default 512, about 2.7 pixels at `render npc`'s 4096 maximum (arithmetic, not measured).
  No rule version or recipe revision changed, but every stored tile's identity includes the composing code
  (ActorTilePersistentKeys.CodeIdentity: the module version ids of BethesdaMultitool, DDXConv and Shared's core, written
  first in each tile's manifest identity), so a tile stored before `1c054b670` is not reused: it is drawn again when
  asked for. A PNG `generate-actor-thumbnails` wrote before stays as drawn, since an existing output is skipped, until
  `--force` replaces it; `--force` is not a cache bypass and may still take a tile the current code stored
  (ActorThumbnailBatch).
- **New Vegas placed-object idle** (2026-12-07; read in the X360 MemDebug 2010-8-22 with `ppc_dump.py`, evidence and
  scripts in `TestOutput/takeover-20261207/evidence/slot-machine-idle/`): `TESObjectREFR::InitAnimation` (0x823B4C00)
  looks up the controller sequences named exactly `Idle` and `SpecialIdle` on a placed object and starts each one
  found, `Idle` only when its cycle type is loop (else it logs "Idle animation must be looping"). That function
  exempts no model, and the casino scripts only call ShowSlotMachineMenuParams when the player activates a machine.
  In `slot_machine01tops.nif` that Idle pulls the Handle and turns Reel01 to Reel03; in `slot_machine01.nif` the
  Handle keys are constant and only the reels turn. Seen in the running game on 2026-12-14 (Mod Organizer 2 debug
  instance, Tops casino; recordings in `TestOutput/takeover-20261207/slot-game-run/`): the vTopsSlot01 activators play
  that Idle with no one at them, reels and lights changing, while the static machines beside them do not move: their
  models (Slot_Machine01StaticTOPS, Slot_Machine04B, Slot_Machine05B and the others) carry no controller; of the 29
  slot machine models in `Fallout - Meshes.bsa` only four do (slot_machine01, 01b, 01gomorrah and 01tops). Since then
  Maps plays the whole Idle; the slot machine special case of 2026-12-03 (CollectWorldIdle) is gone.
  Known gap: BMT plays the first sequence whose name contains "idle" (NifControllerSequenceTrackCollector), not the
  engine's two exact names.
- **New Vegas material glow over time** (2026-12-15; read in the X360 MemDebug 2010-8-22 with `ppc_dump.py`; censuses
  in `TestOutput/takeover-20261207/evidence/animated-glow/`): `NiMaterialColorController::Update` (0x82DB90F8) limits
  each color component to 0..1 and writes it over the material's emission (target 3) or specular color (target 2);
  targets 0 and 1 do nothing. `BSMaterialEmittanceMultController::Update` (0x82AB7158) writes the sampled value over
  the emission multiplier, without a limit. Both replace the stored value. Under a controller manager both skip
  `NiTimeController::ComputeScaledTime` (0x82E47950): the sequence's clock alone counts, not the controller's own
  window, cycle or active flag. Outside a manager a controller plays only while its active flag is set (0x82A06570).
  After the cycle is folded in, the time is limited to the stop time, so a play-once controller holds its last moment.
  On a placed object the material glow therefore plays by itself in two cases: driven by the Idle or SpecialIdle of
  the item above, or by an active controller of its own. In the PC `Fallout - Meshes.bsa` that is up to 218 of 325 New
  Vegas models with a changing glow and up to 110 of 158 in Fallout 3; the rest wait for a script or a switch. BMT
  follows this since 2026-12-15 (`NifMaterialGlowCollector`). Seen in the running game (PC, 2026-12-17): signs that play
  once hold their last key. The tubes of `nv_acessign.nif`, `nv_tops_cashier_sign.nif` and `nv_tops_diner_sign.nif` in
  the Tops casino stand still, those of the Aces sign for 4.3 s against a window of 3.5 s; the diner sign was seen to
  flicker once and not again.
- **Lamps that flicker** (seen in the same run): the wall and the cards around the Aces sign waver about five times a
  second, the card behind the C by 17 %, while the tubes keep within 1 %. The cause is not the sign but the lamp beside
  it: `OffBlinkingNeon` (reference 00129688, 29 units away), whose LIGH flags hold 0x8 (Flicker). The other two signs
  have no such lamp near them and waver by less than 1 %. BMT follows the rule below since 2026-12-17 (`LampFlicker`);
  seen that day in the 3D view of the casino: the light around the sign flickers, and stops with the Animations switch.
  With the switch off a lamp holds one moment of its flicker (`PlacedLight.AtRest`) and a play-once glow its last key
  (`NifControllerClock.RestTime`): the set brightness and the first key together drew the wall brighter than the game
  ever shows it.
- **The rule of flickering and pulsing lamps** (Read from `TESObjectLIGH::Update`, MemDebug 2010-8-22 VA 0x8234C708,
  its movement in `GenDynamic` 0x8234C288; Fallout3.exe 0x0072D8C0 is the same; Oblivion.exe around 0x004B1A77;
  TESV.exe 2013 0x004DF1A0; SkyrimSE.exe RVA 0x274BF0; Fallout4.exe RVA 0x3216A0). It runs for every lamp of a loaded
  cell each frame, dt the frame time. The light's three attenuation fields hold three phases. With u a new even random
  number from 0 to 1 each time: a += dt (1.1 + 12 u), b += dt (1.2 + 12 u), c += dt (1.3 + 18 u); Oblivion has 6, 6
  and 9 in place of 12, 12 and 18; Flicker Slow halves dt. A phase above 2 pi loses 2 pi, so the sines below jump
  there. A = a + 1.7, B = b + 0.5, C = c + 0.3.
- **Flicker, brightness**: v = clamp((sin 1.1A + 1)(sin 1.3B + 1) / 12 + 0.2 sin 3C, -1, 1), brightness = fade x (0.8
  + 0.2 v), which stays between 0.76 and 0.907 of the fade. **Movement**: (x, y, z) = (sin 2A, sin 1.7B, sin 2.6C), s
  = 8 x y / 2 (0 when 8 + s <= 0), offset = s (x, y, z) in the light node's own space; the 8 is the INI's
  `fFlickerMovement:bLightAttenuation`. Skyrim SE and Fallout 4 use the lamp's own numbers (LIGH DATA: speed +28,
  stored as 1 / period; amount K +32; movement M +36): dt x speed, brightness = fade x (1 - K/2 + K/2 v), (x, y, z) =
  (sin A, sin B, sin C), M in place of 8; they never test Flicker Slow.
- **Pulse** (only without Flicker). Oblivion to New Vegas: the brightness walks 0.1 a second (Pulse Slow 0.05) toward
  a target; within one step of it the next target is fade / 4 if the last was above 0.5, else fade. So a fade of 0.5
  or less stays at the fade, one above 2 stays at a quarter, and no light moves. Skyrim SE and Fallout 4: p += dt x
  speed, brightness = fade x (1 - K/2 + K/2 cos p), offset = M (cos p, sin p, sin p cos p). TESV.exe of 2013
  multiplies p's step by 2 pi / 1000, so it barely pulses.
- Checked against the recording: the formula's fastest wave turns 4.9 times a second and swings 17 %, the card behind
  the C was measured at 4.8 and 17 %. Not read: Morrowind, Fallout 76, Starfield. Placed lamps with one of the four
  flags: 925 of 8,376 in FalloutNV.esm, 444 of 12,162 in Fallout3.esm.
- **Lamps and rooms** (2026-12-17; read in the X360 MemDebug 2010-8-22, names from its PDB). No wall blocks a lamp;
  rooms do. `ShadowSceneNode::UpdateQueuedLight` (0x82A48BE0) gives a lamp to a room (`BSMultiBoundRoom`) only when the
  lamp's place lies in the room's shape or its sphere (place and radius) touches the shape or one joined to it
  (`BSMultiBoundRoom::CheckBound`, 0x829B8BF8, 0 = miss). Objects in no room, the node of every portal and the
  always-render nodes get every lamp. Within what a lamp reaches, `ShadowSceneLight::AddObject` (0x82A8D410) tests each
  object against the radius. A lamp whose flag bit 1 (NiLight +48) is set, or whose value at +240 is below 0.05, lights
  nothing; by the class layout these are the app-culled bit and the dimmer, which was not checked.
- **How an object gets its room**: `TESObjectCELL::TestObjectAgainstMultibounds` (0x82393500) tries the cell's rooms in
  the order of the cell's room map, and `TESObjectCELL::TestObjectAgainstRoom` (0x82392DA0) asks each whether the center
  of the object's world bound lies in it (`QPointWithin`). Its second pass, which asks whether the bound touches the
  room, never runs for a placed object: every caller passes 0 for it except `Actor::UpdateActor3DPosition`. A placed
  object therefore belongs to the first room that holds its center and to no other. Then the room's portals are asked
  with the object's bound sphere (`BSOcclusionPlane::TestIntersection`, 0x829B0E20): crossing none, the object hangs
  under the room's node; crossing one, under that portal's node; crossing two, on the always-render list. Not read:
  where an object in no room hangs when it crosses no portal.
- **Room boxes and portals in the data**: a room's box comes from the marker's primitive.
  `BGSPrimitiveBox::MakeMultiBoundShape` (0x822F3DE8) makes a `BSMultiBoundAABB` of the half extents when every angle
  of the marker is within 0.01, else a `BSMultiBoundOBB` turned by `NiMatrix3::FromEulerAnglesXYZ` of the angles. A
  portal is a placed reference of the built-in base 0x00000020, which has no record in the master (`show`, `esm cell
  objects` and cells.csv name it PortalMarker since 2026-12-17; the load-order path and the GUI browser do not): XPRM type 3 holds the rectangle's half sizes in its x and z
  (`BGSPrimitivePlane::MakePortal`, 0x822F3848; local Y is the normal), XPOD its two rooms. `FalloutNV.esm` has 677
  room markers in interiors (73 turned, all by 90, 180 or 270 degrees about Z; no XRMR, no XLRM) and 851 portals.
  `Fallout3.esm` has 671 room markers (320 XLRM links on 265 of them, each answered by the other room; a linked
  room's box counts for the room in `CheckBound`) and 577 portals.
- **Measured in the Tops casino** (`TOPSCasino`, 0010D2D4): seven `RoomMarker` references, each a box without rotation
  (XMBO half extents, XPRM type 1), no XRMR, and nine portals. The lamp 00129688 (radius 384) lies in room 0014C4B0 and
  is 208 above room 0014C4B9, the floor below, so it reaches both. The game therefore also lights the ceiling pieces
  behind the wall of the Aces Theater doors (`NVTOPSCeiling03LowB`, 00111FFD), where the player cannot look; BMT's 3D
  view shows it from behind. BMT has no room step. It could differ from the game only for an object whose center lies in
  a room the sphere misses while its bound still reaches into the sphere.
- **What a room step would change** (2026-12-17; counted from `esm reports` and the markers' own fields, with each
  record's OBND box standing in for the model's bound): of the lamp and object pairs BMT lights in the interiors with
  rooms, 425 of 97,120 in New Vegas (67 cells) and 281 of 128,212 in Fallout 3 (71 cells) have their object in a room
  the lamp misses. In 345 and 227 of them the object crosses a portal of its room and so gets every lamp. BMT
  therefore lights 80 New Vegas and 54 Fallout 3 pairs that the game leaves dark (106 and 67 with a tighter bound
  sphere), 15 and 18 of them at half the lamp's light or more at their nearest point: mostly effect models, stains
  and litter at room borders. BMT has no room code for this. Fallout 3 was counted by the New Vegas rule, its
  executable not read. No look in the running game yet.
- **Which placed objects New Vegas animates, and on what time** (2026-12-15; read in the X360 MemDebug 2010-8-22, names
  from its PDB): `TESObjectCELL::AttachReference3D` (0x823970C0) puts a placed object on the cell's animated list when
  its model has a `BSXFlags` block with the Animated bit and `TESObjectREFR::HasTimeControllers` (0x823A1A50) finds a
  controller on a node or a property. A model without `BSXFlags` is not on the list; in the retail archives those with
  an active glow, fade or texture controller are worn gear and creatures, which the actor updates.
  `TES::UpdateCellAnimations` (0x822A8EC0) adds each frame's time to one running total and gives that total to every
  object. A controller with the APP_TIME type therefore does not start when the object appears: one that plays once is
  already at its stop time. `NiAlphaController::Update` (0x82DCB390) writes the value over the material's opacity.
  Not seen in the running game: the light stands of `nv_thetops-casino04.nif`, whose added glow ends at zero this way.
