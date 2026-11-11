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
  `c5c423b5b`, 17 since `b8f8ecebf`) and the model tile rule v3.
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
  --hour` uploads the viewer's b3 (AtmosphereConstants12, moved out of Frame.cs). Fallout 3 keeps the disc rule
  (Fallout3.exe unread). Open: the live fSunlightDimmer 1.21's source, X360 microcode saturation, which 19 lights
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
